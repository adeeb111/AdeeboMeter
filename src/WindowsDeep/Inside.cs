// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== Inside Windows: who started whom, what each one does right now
    // Everything here is read-only and works without admin. Where Windows keeps a system process to itself, we say so.
    static class ProcTree
    {
        public sealed class P { public int Pid, Parent; public string Name = "", Path = ""; public int Threads; public List<P> Kids = new List<P>(); public bool Orphan; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32 { public int dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID; public int th32ModuleID, cntThreads, th32ParentProcessID, pcPriClassBase, dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(int flags, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32 e);

        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        static long Started(int pid)
        {
            if (pid <= 4) return 0; IntPtr h = Native.OpenProcess(0x1000 /*query limited*/, false, pid); if (h == IntPtr.Zero) return 0;
            try { long c, e, k, u; return GetProcessTimes(h, out c, out e, out k, out u) ? c : 0; } finally { Native.CloseHandle(h); }
        }
        // every process with its parent; roots are processes whose parent is gone (Windows reuses ids, so a parent must also be older)
        public static List<P> Snapshot(out Dictionary<int, P> byPid)
        {
            byPid = new Dictionary<int, P>(); var all = new List<P>();
            IntPtr h = CreateToolhelp32Snapshot(2, 0);
            if (h == IntPtr.Zero || h == new IntPtr(-1)) return all;
            try
            {
                var e = new PROCESSENTRY32 { dwSize = Marshal.SizeOf(typeof(PROCESSENTRY32)) };
                if (Process32FirstW(h, ref e))
                    do { var p = new P { Pid = e.th32ProcessID, Parent = e.th32ParentProcessID, Name = e.szExeFile, Threads = e.cntThreads }; all.Add(p); byPid[p.Pid] = p; }
                    while (Process32NextW(h, ref e) && all.Count < 50000);   /* T143-1: a guard against a broken snapshot, far past any real PC */
            }
            finally { Native.CloseHandle(h); }
            // Windows reuses process ids: a "parent" that started after its child is a newcomer with the old parent's id
            var born = new Dictionary<int, long>();
            foreach (var p in all) { long t = Started(p.Pid); if (t > 0) born[p.Pid] = t; }
            var roots = new List<P>();
            foreach (var p in all)
            {
                P par; long tp, tc;
                bool older = !born.TryGetValue(p.Parent, out tp) || !born.TryGetValue(p.Pid, out tc) || tp <= tc;
                if (p.Pid != p.Parent && p.Pid != 0 && older && byPid.TryGetValue(p.Parent, out par)) par.Kids.Add(p);
                else { p.Orphan = p.Pid > 4; roots.Add(p); }
            }
            // anything still not reachable from a root sits in a loop of reused ids: break it there, never lose a process
            var seen = new HashSet<P>(); var stack = new Stack<P>(roots);
            while (stack.Count > 0) { var x = stack.Pop(); if (!seen.Add(x)) continue; foreach (var k in x.Kids) stack.Push(k); }
            foreach (var p in all.Where(z => !seen.Contains(z)).ToList())
            {
                if (seen.Contains(p)) continue;
                P par; if (byPid.TryGetValue(p.Parent, out par)) par.Kids.Remove(p);
                p.Orphan = true; roots.Add(p);
                stack.Push(p); while (stack.Count > 0) { var x = stack.Pop(); if (!seen.Add(x)) continue; foreach (var k in x.Kids) stack.Push(k); }
            }
            return roots;
        }
        static bool StartsThis(P p, string where)
        {
            int sep = where.IndexOf('\u0001'); string cmd = sep >= 0 ? where.Substring(sep + 1) : "";
            string path; try { path = Native.ExePath(p.Pid); } catch (Exception e) { if (e is OutOfMemoryException) throw; path = ""; }
            if (path == "" || cmd.IndexOf('\\') < 0) return true;   /* can't compare: the name is all there is */
            string ex; try { ex = Environment.ExpandEnvironmentVariables(cmd); } catch (ArgumentException) { ex = cmd; }
            return ex.IndexOf(path, StringComparison.OrdinalIgnoreCase) >= 0;
        }
        // "Started by explorer.exe (you, from the Start menu or taskbar)" etc.
        public static string WhyStarted(P p, Dictionary<int, P> by, Dictionary<string, string> startup)
        {
            string n = (p.Name ?? "").ToLowerInvariant(); P par; by.TryGetValue(p.Parent, out par);
            string pn = par != null ? par.Name.ToLowerInvariant() : "";
            /* 19 Dec (T16-6): the startup entry counts only when it points at this file (when both paths are known) */
            string where; if (startup != null && startup.TryGetValue(n, out where) && StartsThis(p, where)) return "It's set to start with Windows (added in " + where.Split('\u0001')[0] + ") - that's the likely start; it can also have been opened by hand.";   /* PC-063: the setting, not proof of this launch */
            if (pn == "services.exe") return "A Windows service - started by the Service Control Manager (services.exe).";
            if (pn == "svchost.exe") return "Started by a Windows service (svchost) - often a scheduled task or a background helper.";
            if (pn == "explorer.exe") return "You started it (Start menu, taskbar, a shortcut or a double-click) - Explorer is its parent.";
            if (pn == "winlogon.exe" || pn == "userinit.exe") return "Part of signing in to Windows.";
            if (pn == "wininit.exe" || pn == "smss.exe") return "Part of Windows starting up.";
            if (pn == "taskeng.exe" || pn == "taskhostw.exe") return "A scheduled task.";
            if (par != null) return "Started by " + par.Name + ".";
            /* these always outlive the program that started them - "its parent has exited" said nothing */
            if (n == "explorer.exe") return "Part of signing in to Windows."; if (n == "winlogon.exe" || n == "wininit.exe" || n == "csrss.exe") return "Part of Windows starting up.";
            return p.Pid <= 4 ? "Part of Windows itself." : "Its parent has already exited.";
        }
    }

    // ---------- disk reads and writes per program (PROCESS_QUERY_LIMITED_INFORMATION, no admin)
    static class ProcIo
    {
        [StructLayout(LayoutKind.Sequential)] struct IO_COUNTERS { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
        [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out IO_COUNTERS c);
        // total bytes read and written since the program started, or null when Windows says no
        public static ulong[] Of(int pid)
        {
            IntPtr h = Native.OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
            try { IO_COUNTERS c; return GetProcessIoCounters(h, out c) ? new[] { c.ReadBytes, c.WriteBytes } : null; }
            finally { Native.CloseHandle(h); }
        }
    }

    // ---------- Windows services and the process each one lives in (Service Control Manager, enumerate rights only)
    static class Svc
    {
        public sealed class S { public string Name = "", Display = ""; public int Pid, State; }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManager(string machine, string db, int access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool EnumServicesStatusEx(IntPtr sc, int level, int type, int state, IntPtr buf, int size, out int needed, out int count, ref int resume, string group);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
        public static List<S> List()
        {
            var r = new List<S>();
            IntPtr sc = OpenSCManager(null, null, 0x0004 /* ENUMERATE_SERVICE */); if (sc == IntPtr.Zero) return r;
            try
            {
                int need, count, resume = 0;
                EnumServicesStatusEx(sc, 0, 0x30 /* WIN32 */, 3 /* all */, IntPtr.Zero, 0, out need, out count, ref resume, null);
                if (need <= 0) return r;
                IntPtr buf = Marshal.AllocHGlobal(need + 4096);
                try
                {
                    resume = 0;
                    if (!EnumServicesStatusEx(sc, 0, 0x30, 3, buf, need + 4096, out need, out count, ref resume, null)) return r;
                    int sz = IntPtr.Size == 8 ? 56 : 44;   /* ENUM_SERVICE_STATUS_PROCESS: two string pointers + SERVICE_STATUS_PROCESS (9 DWORDs), padded to pointer size */
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr e = buf + i * sz;
                        r.Add(new S { Name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e)), Display = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e + IntPtr.Size)), State = Marshal.ReadInt32(e + IntPtr.Size * 2 + 4), Pid = Marshal.ReadInt32(e + IntPtr.Size * 2 + 28) });
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { CloseServiceHandle(sc); }
            return r;
        }
        // service name → what it's for, for the ones people meet in svchost (the knowledge pack has the long stories)
        static readonly Dictionary<string, string> what = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "wuauserv", "Windows Update - downloads and installs updates" }, { "BITS", "Background transfers - downloads updates gently in the background" },
            { "DoSvc", "Delivery Optimization - shares update pieces with other PCs" }, { "Dnscache", "DNS Client - remembers names it has looked up" },
            { "Dhcp", "DHCP Client - gets your IP address from the router" }, { "WlanSvc", "WLAN AutoConfig - joins and keeps your Wi-Fi" },
            { "NlaSvc", "Network Location Awareness - decides 'Home' vs 'Public' network" }, { "netprofm", "Network List - names your networks" },
            { "LanmanWorkstation", "Workstation - lets you open shared folders" }, { "LanmanServer", "Server - shares this PC's folders" },
            { "EventLog", "Event Log - Windows' diary" }, { "Schedule", "Task Scheduler - runs scheduled tasks" }, { "Winmgmt", "WMI - lets tools ask Windows about itself" },
            { "AudioSrv", "Windows Audio" }, { "AudioEndpointBuilder", "Audio devices" }, { "Spooler", "Print Spooler - printing" },
            { "CryptSvc", "Cryptographic Services - checks signatures and certificates" }, { "WinHttpAutoProxySvc", "Finds your proxy settings (WPAD / PAC)" },
            { "iphlpsvc", "IP Helper - IPv6 transition tech and tunnels" }, { "SysMain", "SysMain (Superfetch) - preloads apps you use often" },
            { "WSearch", "Windows Search - indexes files for search" }, { "TokenBroker", "Web Account Manager - signs apps in to Microsoft 365" },
            { "mpssvc", "Windows Defender Firewall" }, { "BFE", "Base Filtering Engine - the firewall's rule engine" }, { "Wcmsvc", "Connection Manager - picks Wi-Fi vs cable" },
            { "WinDefend", "Microsoft Defender Antivirus" }, { "RasMan", "Remote Access - VPN connections" }, { "IKEEXT", "IKE and AuthIP - IPsec VPN keys" },
            { "dot3svc", "Wired AutoConfig - 802.1X sign-in on network ports" }, { "Themes", "Themes - the look of Windows" }, { "UsoSvc", "Update Orchestrator - schedules updates" },
            { "CDPSvc", "Connected Devices Platform - phone link, nearby sharing" }, { "DPS", "Diagnostic Policy - detects and fixes problems" }, { "lmhosts", "NetBIOS name helper (old Windows networking)" },
            { "SSDPSRV", "SSDP Discovery - finds media devices on your network" }, { "FDResPub", "Publishes this PC on the network" }, { "PlugPlay", "Plug and Play - devices" },
            { "Power", "Power - sleep, battery" }, { "ProfSvc", "User Profile - your account's files and settings" }, { "Appinfo", "Application Information - the 'Run as administrator' prompt" },
        };
        public static string What(string name) { string w; return what.TryGetValue(name ?? "", out w) ? w : ""; }
    }

    // ---------- what starts with Windows, and who put it there (read-only)
    static class Startup
    {
        public sealed class Item { public string Name = "", Command = "", Where = "", Exe = "", Bucket = ""; public bool User, Off; public string Key { get { return (User ? "U" : "M") + "|" + Bucket + "|" + Name; } } }   /* PC-055: scope, list and name */
        // what every "N start with Windows" counts, said in one place
        internal const string Counts = "The Run lists, the Startup folders and Microsoft Store apps' start-up tasks that are switched on. Windows' services and scheduled tasks aren't in it.";
        // 22 Dec (numbers): Microsoft Store apps start through their own tasks (nine more on a PC that said 13). Windows keeps each
        // one's switch for you: State 2 on, 4 on by policy; 0, 1 and 3 off. Read-only; a removed app's or an old version's task is left out
        const string AppModel = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel";
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, System.Text.StringBuilder text, int size, IntPtr reserved);
        // "Name_1.2.3.0_x64__hash" -> "Name_hash" ("" when it isn't a package's full name)
        internal static string FamilyOf(string full) { var p = (full ?? "").Split('_'); return p.Length < 5 ? "" : p[0] + "_" + p[p.Length - 1]; }
        internal static bool StoreOn(int state) { return state == 2 || state == 4; }
        // is the task still the app's? null: its description couldn't be read
        internal static bool? TaskIn(List<string> manifests, string id) { if (manifests.Count == 0) return null; return manifests.Any(t => t.IndexOf("TaskId=\"" + id + "\"", StringComparison.OrdinalIgnoreCase) >= 0); }
        static string StoreName(string full, string shown)
        {
            string name = full.Split('_')[0];
            if (!string.IsNullOrWhiteSpace(shown) && !shown.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return Program.Plain(shown).Trim();
            if (!string.IsNullOrEmpty(shown))
            {
                string key = shown.Substring(12), uri = key.StartsWith("//", StringComparison.Ordinal) ? shown : "ms-resource://" + name + (key.IndexOf('/') >= 0 ? "/" + key.TrimStart('/') : "/Resources/" + key);
                var sb = new System.Text.StringBuilder(260); try { if (SHLoadIndirectString("@{" + full + "?" + uri + "}", sb, sb.Capacity, IntPtr.Zero) == 0 && sb.Length > 0 && sb[0] != '@') return Program.Plain(sb.ToString()).Trim(); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            }
            return PcKnows.AppOf(name, false);
        }
        internal static List<Item> StoreTasks()
        {
            var r = new List<Item>();
            try
            {
                var packs = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);   /* family -> its installed packages: full name, folder, shown name */
                using (var k = Registry.CurrentUser.OpenSubKey(AppModel + @"\Repository\Packages"))
                    if (k != null) foreach (var full in k.GetSubKeyNames()) { string fam = FamilyOf(full); if (fam == "") continue; List<string[]> l; if (!packs.TryGetValue(fam, out l)) packs[fam] = l = new List<string[]>(); l.Add(new[] { full, null, null }); }
                using (var root = Registry.CurrentUser.OpenSubKey(AppModel + @"\SystemAppData"))
                    if (root != null) foreach (var fam in root.GetSubKeyNames())
                    {
                        List<string[]> mine; if (!packs.TryGetValue(fam, out mine)) continue;
                        using (var f = root.OpenSubKey(fam))
                        {
                            var tasks = new List<KeyValuePair<string, int>>(); if (f == null) continue;
                            foreach (var id in f.GetSubKeyNames()) using (var t = f.OpenSubKey(id)) { object v = t == null ? null : t.GetValue("State"); if (v is int) tasks.Add(new KeyValuePair<string, int>(id, (int)v)); }
                            if (tasks.Count == 0) continue;
                            var manifests = new List<string>();
                            foreach (var p in mine)
                            {
                                using (var pk = Registry.CurrentUser.OpenSubKey(AppModel + @"\Repository\Packages\" + p[0])) if (pk != null) { p[1] = pk.GetValue("PackageRootFolder") as string; p[2] = pk.GetValue("DisplayName") as string; }
                                try { string mf = string.IsNullOrEmpty(p[1]) ? "" : Path.Combine(p[1], "AppxManifest.xml"); if (mf != "" && File.Exists(mf) && new FileInfo(mf).Length < 4 << 20) manifests.Add(File.ReadAllText(mf)); } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
                            }
                            tasks.RemoveAll(t => TaskIn(manifests, t.Key) == false); if (tasks.Count == 0) continue;
                            string name = StoreName(mine[0][0], mine.Select(p => p[2]).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "");
                            foreach (var t in tasks) r.Add(new Item { Name = tasks.Count == 1 ? name : name + " (" + t.Key + ")", Bucket = "Store", User = true, Off = !StoreOn(t.Value), Where = "a Microsoft Store app's start-up task" + (StoreOn(t.Value) ? "" : " · switched off") });
                        }
                    }
            }
            catch (System.Security.SecurityException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return r;
        }
        public static List<Item> List()
        {
            var r = new List<Item>();
            Action<RegistryKey, string, string, string> reg = delegate(RegistryKey root, string path, string label, string bucket)
            {
                try
                {
                    using (var k = root.OpenSubKey(path))
                        if (k != null) foreach (var n in k.GetValueNames()) { string cmd; try { cmd = Convert.ToString(k.GetValue(n), CultureInfo.InvariantCulture); } catch (Exception ve) { if (!(ve is System.Security.SecurityException || ve is IOException || ve is UnauthorizedAccessException)) throw; cmd = "(couldn't read)"; } r.Add(new Item { Name = n, Command = cmd, Where = label, Exe = ExeOf(cmd), Bucket = bucket, User = root == Registry.CurrentUser }); }
                }
                catch { }
            };
            reg(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "your Run list (HKCU) - you or an app you installed", "Run");
            reg(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "the PC's Run list (HKLM) - an installer or IT", "Run");
            reg(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "the PC's Run list (32-bit apps)", "Run32");
            foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) })
                try { if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase))) r.Add(new Item { Name = Path.GetFileNameWithoutExtension(f), Command = f, Bucket = "StartupFolder", User = dir == Environment.GetFolderPath(Environment.SpecialFolder.Startup), Where = dir.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase) ? "your Startup folder" : "the shared Startup folder", Exe = Path.GetFileName(f) }); }
                catch { }
            // whether Windows' own Startup apps switch is off for it (Task Manager → Startup apps)
            // Run, the 32-bit Run list (Run32) and the Startup folder (StartupFolder, by file name with its extension) each have their own list
            // PC-062: the switch for an entry lives in its own scope (HKCU or HKLM) and its own list - never another entry's
            foreach (var it in r)
            {
                // only a Startup-folder entry is a file; a Run entry is a command line ("C:\...\x.exe" --tray), and its quotes
                // make Path.GetFileName throw - which stopped the whole Inside Windows page loading on a real PC
                string file = ""; if (it.Bucket == "StartupFolder") try { file = Path.GetFileName(it.Command ?? ""); } catch (ArgumentException) { }
                try
                {
                    using (var k = (it.User ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + it.Bucket))
                    {
                        var v = k == null ? null : (k.GetValue(it.Bucket == "StartupFolder" ? file : it.Name) as byte[]);
                        it.Off = v != null && v.Length > 0 && (v[0] & 1) == 1;
                    }
                }
                catch (System.Security.SecurityException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (it.Off) it.Where += " · switched off in Task Manager";
            }
            r.AddRange(StoreTasks());
            return r;
        }
        internal static string ExeOf(string cmd)
        {
            string exe = PathOf(cmd); int cut = Math.Max(exe.LastIndexOf('\\'), exe.LastIndexOf('/'));
            return cut >= 0 ? exe.Substring(cut + 1) : exe;
        }
        // the program's full path, as the command names it (env variables expanded) - 21 Dec PC test: the Start-up page checked
        // the bare file name for a signature, so every program there said "file not found"
        internal static string PathOf(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return "";
            // PC-064: unquoted, the program ends at ".exe" followed by a space or the end - not at a folder called "x.exe.backup"
            // 21 Dec PC test: ASUS pads its Run value with NULs - Trim() leaves them, and the name came out as "Program"
            cmd = cmd.Replace('\0', ' ').Trim(); var me = System.Text.RegularExpressions.Regex.Match(cmd, @"^(.*?\.exe)(?=\s|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            string exe = cmd.StartsWith("\"", StringComparison.Ordinal) ? cmd.Substring(1, Math.Max(0, cmd.IndexOf('"', 1) - 1)) : me.Success ? me.Groups[1].Value : cmd.Split(' ')[0];   /* unquoted "C:\Program Files\...\x.exe -s": up to the .exe */
            // a stray quote or tab in a Run value must not hide it (and every entry after it)
            exe = exe.Trim('"', ' ', '\t');
            try { exe = Environment.ExpandEnvironmentVariables(exe); } catch (ArgumentException) { }
            return exe;
        }
        // exe name (lower case) → where it's started from, for "why did it start?"
        public static Dictionary<string, string> ByExe()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in List()) if (it.Exe != "" && !it.Off && !d.ContainsKey(it.Exe.ToLowerInvariant())) d[it.Exe.ToLowerInvariant()] = it.Where + "\u0001" + (it.Command ?? "");   /* T16-6: the command rides along, so a same-named exe elsewhere isn't credited */   /* PC-063: a switched-off entry didn't start anything */
            return d;
        }
    }
}
