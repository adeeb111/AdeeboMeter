// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // Terminal, the "look at the machine" half (Adeeb, 22 Nov: "the go-to place for every Linux user to see disk and everything
    // as they do from the command line"): df du free ps top uptime ip ifconfig ss netstat lsblk lscpu nproc id who watch, /proc as
    // files, and the text tools people pipe into (cut tr sed awk xargs). All of it only reads - nothing here changes Windows,
    // stops a program or starts one.
    //
    // Shell scrutiny (22 Nov): numbers are measured, not dressed up - where Windows has no exact twin of a Linux figure the
    // nearest honest one is used and the help says which (load average, %CPU, "free" memory). Units, column order and spellings
    // follow the Linux tools, so scripts that parse them keep working.
    sealed partial class FullView
    {
        // 21 Dec (a timeout everywhere): a disconnected network drive makes IsReady wait for Windows' own timeout (20 s and more) -
        // df, lsblk and mount ask it on a thread of their own, 2 s at most; local drives answer at once and are asked directly
        static bool DriveReady(DriveInfo d)
        {
            if (d.DriveType != DriveType.Network) return d.IsReady;
            var t = System.Threading.Tasks.Task.Factory.StartNew(() => { try { return d.IsReady; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } });
            return t.Wait(2000) && t.Result;
        }
        int SysCmd(string cmd, List<string> a, ShCtx c)
        {
            switch (cmd)
            {
                case "df": return Df(a, c);
                case "du": return Du(a, c);
                case "free": return Free(a, c);
                case "uptime": if (a.Any(z => Regex.IsMatch(z, @"^\d+$"))) return ToolAs("uptime", a, c, "the Toolbox's internet uptime report, for that many days (plain  uptime  is this PC's)"); OL(c, UptimeLine()); return 0;
                case "ps": return Ps(a, c);
                case "top": case "htop": return ShTop(a, c);
                case "ip": return Ip(a, c);
                case "ifconfig": case "ipconfig": return IpAddr(c, null, a.Contains("-s") || cmd == "ifconfig", false, "");
                case "route": { var dest = a.FirstOrDefault(z => !z.StartsWith("-", StringComparison.Ordinal) && z != "print"); if (dest != null) return ToolAs("route", new List<string> { dest }, c, null); return IpRoute(c, false); }   /* route 8.8.8.8: the Toolbox's "which route does this take?" */
                case "ss": return Ss(a, c, false);
                case "netstat": return Ss(a, c, true);
                case "lsblk": return Lsblk(c);
                case "lscpu": return Lscpu(c);
                case "gpustat": return GpuStat(a, c);   /* 21 Dec: the GPU page as a command */
                case "hwinfo": return HwInfo(a, c);   /* 21 Dec: the Hardware page as a command */
                case "nproc": OL(c, (a.Contains("--all") ? Environment.ProcessorCount : UsableCpus()).ToString(CultureInfo.InvariantCulture)); return 0;   /* #85 */
                case "id": return Id(c);
                case "who": case "w": return Who(cmd == "w", c);
                case "watch": return ShWatch(a, c);
                case "cut": return Cut(a, c);
                case "tr": return Tr(a, c);
                case "sed": return Sed(a, c);
                case "awk": case "gawk": return Awk(a, c);
                case "xargs": return Xargs(a, c);
                case "rev": { var l = InStream(Files(a), c); if (l == null) return 1; foreach (var x in l) { var si = StringInfo.GetTextElementEnumerator(x); var els = new List<string>(); while (si.MoveNext()) els.Add(si.GetTextElement()); els.Reverse(); OL(c, string.Concat(els)); } return 0; }   /* #71: characters, not UTF-16 halves */
                case "nl": { var l = InStream(Files(a), c); if (l == null) return 1; int n = 0; foreach (var x in l) OL(c, (x.Trim() == "" ? "" : (++n).ToString(CultureInfo.InvariantCulture)).PadLeft(6) + (x.Trim() == "" ? "" : "\t" + x)); return 0; }
                case "shuf":   /* Hunt3: -n N (shuf -n 1 file read "1" as a file name) */
                    {
                        a = new List<string>(a); int take; string nv = OptVal(a, "-n", OptVal(a, "--head-count", null)); if (nv == null) take = int.MaxValue; else if (!int.TryParse(nv, NumberStyles.None, CultureInfo.InvariantCulture, out take)) { Err(c, "shuf: -n " + nv + ": a number of lines"); return 1; }
                        var l = InLines(Files(a), c); if (l == null) return 1; var rnd = new Random(); foreach (var x in l.OrderBy(z => rnd.Next()).Take(take)) OL(c, x); return 0;
                    }
                case "yes": { string w = a.Count > 0 ? string.Join(" ", a) : "y"; for (int i = 0; i < 10000 && !c.Job.Cancel; i++) OL(c, w); return 0; }
                case "base64": return B64(a, c);
                case "md5sum": case "sha1sum": case "sha256sum": case "sha512sum": return HashSum(cmd, a, c);
                // the Linux names for AdeeboMeter's own tools - #89: their arguments land where they belong, or the command says no
                case "traceroute": case "tracert": case "tracepath": { var h = a.LastOrDefault(z => !z.StartsWith("-", StringComparison.Ordinal)); if (h == null) { Err(c, cmd + ": which address?"); return 2; } return ToolAs("mtr", new List<string> { h, "1" }, c, "traceroute here is MTR for a minute: every hop, its loss and its delay"); }
                case "nslookup": case "host": return Lookup(cmd, a, c);
                case "curl": case "wget": return Curl(cmd, a, c);
                case "arp": return ToolAs("arp", new List<string>(), c, null);
            }
            return MoreCmd(cmd, a, c);   /* 29 Nov: the deeper commands (FullView.ShellMore.cs) */
        }
        int ToolAs(string id, List<string> args, ShCtx c, string note)
        {
            var t = shTools.FirstOrDefault(x => x.Id == id); if (t == null) { Err(c, id + ": not in this build"); return 127; }
            if (note != null && c.Out.Screen) OL(c, note, ShDim);
            return RunTool(t, args, c);
        }
        int Lookup(string cmd, List<string> a, ShCtx c)
        {
            string type = null; var plain = new List<string>();
            for (int i = 0; i < a.Count; i++)
            {
                string w = a[i];
                if (w == "-t" && i + 1 < a.Count) { type = a[++i]; continue; }
                if (w.StartsWith("-type=", StringComparison.OrdinalIgnoreCase) || w.StartsWith("-query=", StringComparison.OrdinalIgnoreCase) || w.StartsWith("-q=", StringComparison.OrdinalIgnoreCase)) { type = w.Substring(w.IndexOf('=') + 1); continue; }
                if (w.StartsWith("-", StringComparison.Ordinal)) { Err(c, cmd + ": " + w + " isn't supported here - name and -t TYPE (or -type=TYPE)"); return 2; }
                plain.Add(w);
            }
            if (plain.Count == 0) { Err(c, "usage: " + cmd + " name [-t MX]"); return 2; }
            if (plain.Count > 1) { Err(c, cmd + ": asking a chosen server (" + plain[1] + ") isn't supported here - dig " + plain[0] + " " + (type ?? "A") + " asks your own"); return 2; }
            return ToolAs("dig", new List<string> { plain[0], type ?? "A" }, c, null);
        }
        int Curl(string cmd, List<string> a, ShCtx c)
        {
            var takesValue = new HashSet<string> { "-o", "-O", "-H", "-d", "-X", "-A", "-u", "-e", "-w", "--output", "--header", "--data", "--request", "--user-agent", "--user", "--proxy-user", "-U", "--referer", "-T", "--upload-file", "-F", "--form", "-b", "--cookie", "-c", "--cookie-jar", "--max-time", "-m", "--connect-timeout", "-x", "--proxy" };
            string url = null; var ignored = new List<string>();
            for (int i = 0; i < a.Count; i++)
            {
                string w = a[i];
                if (cmd == "curl" && (w == "-O" || w == "--remote-name")) { ignored.Add(w); continue; }   /* QA 29 Nov: curl's -O takes no value (wget's -O file does) - the address after it is the address */
                if (takesValue.Contains(w)) { string val = i + 1 < a.Count ? a[++i] : ""; bool hidden = w == "-u" || w == "--user" || w == "--proxy-user" || w == "-U" || w == "-H" || w == "--header" || w == "-b" || w == "--cookie" || w == "-d" || w == "--data" || w == "-F" || w == "--form"; ignored.Add(w + (hidden ? " ****" : " " + val)); continue; }   /* review 1.1.6 (security #7): a password, header, cookie or body is never echoed */
                if (w.Length > 2 && w[0] == '-' && "uUbdHF".IndexOf(w[1]) >= 0) { ignored.Add(w.Substring(0, 2) + " ****"); continue; }   /* hunt 19 H7-4: a joined secret (-uuser:pass, -bSESSION=x) is left out as ****, never echoed */
                if (w.StartsWith("--", StringComparison.Ordinal) && w.Contains("=") && ShScrub(w) != w) { ignored.Add(ShScrub(w)); continue; }
                if (w.StartsWith("-", StringComparison.Ordinal)) { if (w != "-I" && w != "-s" && w != "-L" && w != "-v" && w != "-i" && w != "-sS" && w != "--head" && w != "--silent" && w != "--location") ignored.Add(w); continue; }
                if (url == null) url = w; else ignored.Add(w);
            }
            if (url == null) { Err(c, cmd + ": which address? (" + cmd + " https://example.com)"); return 2; }
            if (ignored.Count > 0) Err(c, cmd + ": here it looks at the answer (status, headers, TLS, timing) and downloads nothing - left out: " + string.Join(" ", ignored));
            return ToolAs("http", new List<string> { url }, c, ignored.Count == 0 ? cmd + " here looks at the answer - status, headers, TLS, timing - and downloads nothing" : null);
        }
        static string Human(double bytes)
        {
            string[] u = { "B", "K", "M", "G", "T", "P" }; int i = 0; while (bytes >= 1024 && i < u.Length - 1) { bytes /= 1024; i++; }
            return (i == 0 ? bytes.ToString("0", CultureInfo.InvariantCulture) : bytes < 10 ? bytes.ToString("0.0", CultureInfo.InvariantCulture) : bytes.ToString("0", CultureInfo.InvariantCulture)) + u[i];
        }
        static string MntOf(DriveInfo d) { return "/mnt/" + d.Name.Substring(0, 1).ToLowerInvariant(); }
        void Table(ShCtx c, List<string[]> rows, Color head, params bool[] right)
        {
            if (rows.Count == 0) return; int n = rows.Max(r => r.Length); var w = new int[n];
            foreach (var r in rows) for (int i = 0; i < r.Length; i++) w[i] = Math.Max(w[i], (r[i] ?? "").Length);
            for (int k = 0; k < rows.Count; k++)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < rows[k].Length; i++) { string v = rows[k][i] ?? ""; bool rt = i < right.Length && right[i]; if (i == rows[k].Length - 1 && !rt) sb.Append(v); else sb.Append(rt ? v.PadLeft(w[i]) : v.PadRight(w[i])).Append("  "); }
                OL(c, sb.ToString().TrimEnd(), k == 0 ? head : ShFg);
            }
        }

        // ---------- the machine's own counters: CPU busy and idle time (GetSystemTimes), a Linux-style load average
        // #4: Windows keeps no load average. This one is CPU demand (busy share × logical CPUs), sampled every 5 s from the first
        // time the shell needs it and averaged with Linux's own 1/5/15-minute decay - three different numbers, honestly made.
        // RG-7: the sampler stops by itself 15 minutes after the shell last asked (it's started again on the next ask) - the app
        // runs when pressed, not a counter forever
        static readonly object loadLock = new object(); static Timer loadTimer; static double[] loadAvg; static long loadIdle0, loadTotal0; static DateTime loadAsked;
        static double[] LoadAvg()
        {
            lock (loadLock)
            {
                loadAsked = DateTime.UtcNow;
                if (loadTimer == null)
                {
                    long i0, k0, u0; if (Native.GetSystemTimes(out i0, out k0, out u0)) { loadIdle0 = i0; loadTotal0 = k0 + u0; }
                    loadAvg = new[] { double.NaN, double.NaN, double.NaN };
                    loadTimer = new Timer(delegate
                    {
                        long i1, k1, u1; if (!Native.GetSystemTimes(out i1, out k1, out u1)) return;
                        lock (loadLock)
                        {
                            if (DateTime.UtcNow - loadAsked > TimeSpan.FromMinutes(15)) { if (loadTimer != null) { loadTimer.Dispose(); loadTimer = null; } return; }
                            long di = i1 - loadIdle0, dt = (k1 + u1) - loadTotal0; loadIdle0 = i1; loadTotal0 = k1 + u1; if (dt <= 0) return;
                            double now = Math.Max(0, 1 - (double)di / dt) * Environment.ProcessorCount; var e = new[] { Math.Exp(-5.0 / 60), Math.Exp(-5.0 / 300), Math.Exp(-5.0 / 900) };
                            for (int k = 0; k < 3; k++) loadAvg[k] = double.IsNaN(loadAvg[k]) ? now : loadAvg[k] * e[k] + now * (1 - e[k]);
                        }
                    }, null, 5000, 5000);
                }
                return loadAvg.ToArray();
            }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetVolumeInformationW(string root, IntPtr name, int nameLen, out uint serial, out uint maxLen, out uint flags, IntPtr fs, int fsLen);
        // SH-S11: a volume Windows marks read-only (FILE_READ_ONLY_VOLUME) - a locked SD card, a write-protected stick, a mounted ISO
        static bool ReadOnlyVol(string root) { uint sn, ml, fl; try { return GetVolumeInformationW(root, IntPtr.Zero, 0, out sn, out ml, out fl, IntPtr.Zero, 0) && (fl & 0x00080000) != 0; } catch (EntryPointNotFoundException) { return false; } }
        static string LoadText(string sep) { var l = LoadAvg(); return string.Join(sep, l.Select(v => double.IsNaN(v) ? "-" : v.ToString("0.00", CultureInfo.InvariantCulture))); }
        static DateTime BootTime() { try { return DateTime.Now - TimeSpan.FromMilliseconds(Native.GetTickCount64()); } catch (EntryPointNotFoundException) { return DateTime.Now; } }

        // ---------- sessions (who, w, uptime's user count) - #17: real sessions and real logon times, from Windows' own list
        // 29 Nov: the W entry point here too - the default ANSI one gave station names as bytes, read as UTF-16 (who showed 潃獮汯e for Console)
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "WTSEnumerateSessionsW")] static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr info, out int count);
        // SH-S8: the Unicode entry point, always - without it .NET binds the ANSI one, whose names are bytes and whose WTSINFOA puts
        // LogonTime at 160, not 200. WTSINFOW: 8 ints (32) + WinStationName[32] (64) + Domain[17] (34) + UserName[21] (42) = 172,
        // padded to 176: ConnectTime 176, DisconnectTime 184, LastInputTime 192, LogonTime 200, CurrentTime 208 - 216 bytes
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "WTSQuerySessionInformationW")] static extern bool WTSQuerySessionInformation(IntPtr server, int session, int cls, out IntPtr buf, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        sealed class Sess { public string User, Station, State; public DateTime Logon; }
        static List<Sess> Sessions()
        {
            var l = new List<Sess>(); IntPtr info; int n; int ptr = Marshal.SizeOf(typeof(IntPtr));
            try
            {
                if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out info, out n)) return l;
                try
                {
                    int size = ptr == 8 ? 24 : 12;   /* WTS_SESSION_INFO: id, station name pointer, state */
                    for (int i = 0; i < n; i++)
                    {
                        IntPtr row = info + i * size; int id = Marshal.ReadInt32(row), st = Marshal.ReadInt32(row, ptr == 8 ? 16 : 8);
                        string station = Marshal.PtrToStringUni(Marshal.ReadIntPtr(row, ptr == 8 ? 8 : 4)) ?? "";
                        IntPtr b; int bytes; string user = "";
                        if (WTSQuerySessionInformation(IntPtr.Zero, id, 5, out b, out bytes)) { user = Marshal.PtrToStringUni(b) ?? ""; WTSFreeMemory(b); }   /* WTSUserName */
                        if (user == "") continue;
                        DateTime logon = DateTime.MinValue;
                        if (WTSQuerySessionInformation(IntPtr.Zero, id, 24, out b, out bytes)) { try { if (bytes >= 216) { long ft = Marshal.ReadInt64(b, 200); if (ft > 0) logon = DateTime.FromFileTime(ft); } } finally { WTSFreeMemory(b); } }   /* WTSSessionInfo: LogonTime */
                        l.Add(new Sess { User = user.ToLowerInvariant(), Station = station == "" ? "session" + id : station.ToLowerInvariant(), State = st == 0 ? "active" : st == 4 ? "disconnected" : "other", Logon = logon });
                    }
                }
                finally { WTSFreeMemory(info); }
            }
            catch (Exception e) { if (!(e is DllNotFoundException || e is EntryPointNotFoundException)) throw; }
            return l;
        }
        string UptimeLine()
        {
            var up = DateTime.Now - BootTime(); int users = Math.Max(1, Sessions().Count);
            return " " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " up " + (up.Days > 0 ? up.Days + " day" + (up.Days == 1 ? "" : "s") + ", " : "") + up.Hours.ToString("00", CultureInfo.InvariantCulture) + ":" + up.Minutes.ToString("00", CultureInfo.InvariantCulture) + ",  " + users + " user" + (users == 1 ? "" : "s") + ",  load average: " + (LoadAvg().All(double.IsNaN) ? "not measured yet (counting starts now - ask again in 5 s)" : LoadText(", "));   /* 22 Dec: it said 0.00 under a busy processor */
        }
        int Who(bool w, ShCtx c)
        {
            var s = Sessions(); if (s.Count == 0) s.Add(new Sess { User = ShUser, Station = "console", State = "active", Logon = DateTime.MinValue });
            if (w) OL(c, UptimeLine());
            foreach (var x in s) OL(c, x.User.PadRight(12) + x.Station.PadRight(14) + (x.Logon == DateTime.MinValue ? "-" : x.Logon.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)) + (x.State != "active" ? "  (" + x.State + ")" : ""));
            return 0;
        }
        // #41: uid, gid and groups are numbers (the last part of each Windows SID), with their names
        int Id(ShCtx c)
        {
            using (var me = System.Security.Principal.WindowsIdentity.GetCurrent())
            {
                Func<System.Security.Principal.SecurityIdentifier, string> rid = sid => sid.Value.Substring(sid.Value.LastIndexOf('-') + 1);
                Func<System.Security.Principal.IdentityReference, string> name = r => { try { var n = r.Translate(typeof(System.Security.Principal.NTAccount)).Value; return n.Substring(n.IndexOf('\\') + 1); } catch (Exception e) { if (!(e is System.Security.Principal.IdentityNotMappedException || e is SystemException)) throw; return r.Value; } };
                var groups = (me.Groups ?? new System.Security.Principal.IdentityReferenceCollection()).OfType<System.Security.Principal.SecurityIdentifier>().Take(24).ToList();
                var prim = groups.FirstOrDefault(g => g.Value.EndsWith("-513", StringComparison.Ordinal)) ?? groups.FirstOrDefault();
                OL(c, "uid=" + rid(me.User) + "(" + ShUser + ")" + (prim != null ? " gid=" + rid(prim) + "(" + name(prim) + ")" : "") + " groups=" + string.Join(",", groups.Select(g => rid(g) + "(" + name(g) + ")")));
                if (c.Out.Screen) OL(c, "(Windows: " + me.Name + " · the numbers are the last part of each SID)", ShDim);
            }
            return 0;
        }
        static int UsableCpus() { try { using (var p = Process.GetCurrentProcess()) { long m = p.ProcessorAffinity.ToInt64(); int n = 0; while (m != 0) { n += (int)(m & 1); m = (long)((ulong)m >> 1); } return Math.Max(1, n); } } catch (Exception e) { if (!(e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is NotSupportedException)) throw; return Environment.ProcessorCount; } }

        // ---------- disks
        // #75/#76: like GNU - 1K blocks unless -h, the Filesystem column one word (C:), Use% = used / (used + avail) rounded up
        int Df(List<string> a, ShCtx c)
        {
            string fl = Flags(a); bool h = fl.Contains('h'), m = fl.Contains('m'), typ = fl.Contains('T');
            string unitHead = h ? "Size" : m ? "1M-blocks" : "1K-blocks";
            var rows = new List<string[]> { typ ? new[] { "Filesystem", "Type", unitHead, "Used", "Avail", "Use%", "Mounted on" } : new[] { "Filesystem", unitHead, "Used", "Avail", "Use%", "Mounted on" } };
            // hunt-5: df path... shows only the drives those paths are on
            HashSet<string> only = null; int ex = 0;
            foreach (var pth in Files(a)) { string r = Real(Abs(pth)); if (r == null || (!File.Exists(r) && !Directory.Exists(r))) { Err(c, "df: " + pth + ": no such file or folder on a disk"); ex = 1; continue; } if (only == null) only = new HashSet<string>(StringComparer.OrdinalIgnoreCase); only.Add(Path.GetPathRoot(r).TrimEnd('\\')); }
            if (only == null && ex != 0) return ex;
            foreach (var d in DriveInfo.GetDrives())
            {
                if (only != null && !only.Contains(d.Name.TrimEnd('\\'))) continue;
                long tot, avail, free; string fs;
                try { if (!DriveReady(d)) continue; tot = d.TotalSize; avail = d.AvailableFreeSpace; free = d.TotalFreeSpace; fs = d.DriveFormat; } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                long used = tot - free; Func<long, string> f = v => h ? Human(v) : m ? (v / 1048576).ToString(CultureInfo.InvariantCulture) : (v / 1024).ToString(CultureInfo.InvariantCulture);
                string pct = used + avail > 0 ? Math.Ceiling(100.0 * used / (used + avail)).ToString("0", CultureInfo.InvariantCulture) + "%" : "-";
                string name = d.Name.TrimEnd('\\');
                rows.Add(typ ? new[] { name, fs.ToLowerInvariant(), f(tot), f(used), f(avail), pct, MntOf(d) } : new[] { name, f(tot), f(used), f(avail), pct, MntOf(d) });
            }
            Table(c, rows, ShBlue, false, typ, true, true, true, true);
            return ex;
        }
        // #13/#14/#83/#84: disks, then their own partitions under them (Windows' disk → partition → drive-letter links); drives that
        // aren't on a fixed disk (DVD, card reader, network) listed by themselves; a missing physical-disk half says so
        int Lsblk(ShCtx c)
        {
            var rows = new List<string[]> { new[] { "NAME", "SIZE", "TYPE", "FSTYPE", "LABEL", "MOUNTPOINT", "MODEL" } }; var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string wmiErr = null;
            try
            {
                using (var q = Native.Searcher("SELECT DeviceID, Index, Model, Size FROM Win32_DiskDrive"))
                    using (var wmiSet1 = q.Get()) foreach (var disk in wmiSet1.Cast<System.Management.ManagementObject>().OrderBy(o => Convert.ToInt32(o["Index"], CultureInfo.InvariantCulture)))
                        using (disk)
                        {
                            ulong sz = 0; try { sz = Convert.ToUInt64(disk["Size"] ?? 0UL, CultureInfo.InvariantCulture); } catch (FormatException) { }
                            string dn = "disk" + disk["Index"];
                            rows.Add(new[] { dn, Human(sz), "disk", "", "", "", Convert.ToString(disk["Model"], CultureInfo.InvariantCulture).Trim() });
                            int rows0 = rows.Count; var placed0 = new HashSet<string>(placed, StringComparer.OrdinalIgnoreCase);   /* review F2: a half-listed disk is undone before the fallback lists it */
                            try   /* 1.1.6 PC test: one disk WMI can't follow (a card reader, a virtual disk: "Not found") no longer hides the others */
                            {
                            using (var pq = Native.Searcher("ASSOCIATORS OF {Win32_DiskDrive.DeviceID='" + Convert.ToString(disk["DeviceID"], CultureInfo.InvariantCulture).Replace("\\", "\\\\") + "'} WHERE AssocClass = Win32_DiskDriveToDiskPartition"))
                            {
                                var parts = pq.Get().Cast<System.Management.ManagementObject>().OrderBy(p => Convert.ToInt32(p["Index"], CultureInfo.InvariantCulture)).ToList();
                                for (int i = 0; i < parts.Count; i++)
                                    using (var part = parts[i])
                                    {
                                        bool last = i == parts.Count - 1; ulong psz = 0; try { psz = Convert.ToUInt64(part["Size"] ?? 0UL, CultureInfo.InvariantCulture); } catch (FormatException) { }
                                        string letter = "", fs = "", label = "";
                                        using (var lq = Native.Searcher("ASSOCIATORS OF {Win32_DiskPartition.DeviceID='" + Convert.ToString(part["DeviceID"], CultureInfo.InvariantCulture) + "'} WHERE AssocClass = Win32_LogicalDiskToPartition"))
                                            using (var wmiSet2 = lq.Get()) foreach (System.Management.ManagementObject ld in wmiSet2) using (ld) { letter = Convert.ToString(ld["DeviceID"], CultureInfo.InvariantCulture); fs = Convert.ToString(ld["FileSystem"], CultureInfo.InvariantCulture).ToLowerInvariant(); label = Convert.ToString(ld["VolumeName"], CultureInfo.InvariantCulture); }
                                        if (letter != "") placed.Add(letter);
                                        rows.Add(new[] { (last ? "└─" : "├─") + dn + "p" + (i + 1), Human(psz), "part", fs, label, letter != "" ? "/mnt/" + letter.Substring(0, 1).ToLowerInvariant() : "", "" });
                                    }
                            }
                            }
                            catch (System.Management.ManagementException pe)
                            {
                                // 1.1.6 test (Intel RST RAID): the old Win32 links answer "Not found" - Windows' Storage view still knows the partitions
                                rows.RemoveRange(rows0, rows.Count - rows0); placed.Clear(); placed.UnionWith(placed0);
                                int n = 0; try { n = Convert.ToInt32(disk["Index"], CultureInfo.InvariantCulture); } catch (FormatException) { }
                                var sp = new List<string[]>();
                                try
                                {
                                    using (var sq = Native.Searcher(@"\\.\root\Microsoft\Windows\Storage", "SELECT PartitionNumber, Size, DriveLetter FROM MSFT_Partition WHERE DiskNumber = " + n))
                                        using (var wmiSet3 = sq.Get()) foreach (System.Management.ManagementObject o in wmiSet3) using (o)
                                        {
                                            ulong psz = 0; try { psz = Convert.ToUInt64(o["Size"] ?? 0UL, CultureInfo.InvariantCulture); } catch (FormatException) { }
                                            string dl = Convert.ToString(o["DriveLetter"], CultureInfo.InvariantCulture).Trim('\0', ' '), fs = "", lab = "";
                                            if (dl != "") { placed.Add(dl + ":"); try { var di = new DriveInfo(dl); if (DriveReady(di)) { fs = di.DriveFormat.ToLowerInvariant(); lab = di.VolumeLabel; } } catch (IOException) { } catch (ArgumentException) { } }
                                            sp.Add(new[] { Convert.ToString(o["PartitionNumber"], CultureInfo.InvariantCulture), Human(psz), fs, lab, dl == "" ? "" : "/mnt/" + dl.ToLowerInvariant() });
                                        }
                                }
                                catch (Exception se) { if (!(se is System.Management.ManagementException || se is UnauthorizedAccessException || se is COMException)) throw; sp.Clear(); }
                                if (sp.Count == 0) wmiErr = (wmiErr == null ? "" : wmiErr + "; ") + dn + ": " + pe.Message;
                                sp = sp.OrderBy(z => { int k; int.TryParse(z[0], out k); return k; }).ToList();
                                for (int i = 0; i < sp.Count; i++) rows.Add(new[] { (i == sp.Count - 1 ? "└─" : "├─") + dn + "p" + sp[i][0], sp[i][1], "part", sp[i][2], sp[i][3], sp[i][4], "" });
                            }
                        }
            }
            catch (Exception e) { if (!(e is System.Management.ManagementException || e is UnauthorizedAccessException || e is COMException)) throw; wmiErr = e.Message; }
            foreach (var d in DriveInfo.GetDrives().Where(d => !placed.Contains(d.Name.Substring(0, 2))))
            {
                string fs = "", lab = ""; long sz = 0; bool ready = false;
                try { ready = DriveReady(d); if (ready) { fs = d.DriveFormat.ToLowerInvariant(); lab = d.VolumeLabel; sz = d.TotalSize; } } catch (IOException) { }
                string type = d.DriveType == DriveType.CDRom ? "rom" : d.DriveType == DriveType.Network ? "net" : d.DriveType == DriveType.Removable ? "removable" : d.DriveType == DriveType.Ram ? "ram" : "volume";
                rows.Add(new[] { d.Name.Substring(0, 2).ToLowerInvariant(), ready ? Human(sz) : "-", type, fs, lab, ready ? MntOf(d) : "(not ready)", "" });
            }
            Table(c, rows, ShBlue, false, true);
            if (wmiErr != null) Err(c, "lsblk: Windows didn't list the physical disks (" + wmiErr.Trim() + ") - only drive letters are shown");
            return 0;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetCompressedFileSizeW(string name, out uint high);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out ByHandleInfo info);
        [StructLayout(LayoutKind.Sequential)] struct ByHandleInfo { public uint Attrs, CLo, CHi, ALo, AHi, WLo, WHi, Volume, SizeHi, SizeLo, Links, IdxHi, IdxLo; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLinkW(string link, string target, IntPtr sec);
        // the self-test: one 64 KB file with two names is 64 for du, 128 for du -l (null = right)
        internal string TestDuLinks()
        {
            string dir = Path.Combine(Path.GetTempPath(), "am-du-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllBytes(Path.Combine(dir, "a.bin"), new byte[65536]);
                if (!CreateHardLinkW(Path.Combine(dir, "b.bin"), Path.Combine(dir, "a.bin"), IntPtr.Zero)) return null;   /* a disk without hard links: nothing to check */
                var o = new ShOut { Cap = new StringBuilder(), Job = new ShJob() }; var c = new ShCtx { Job = o.Job, Out = o, Script = true };
                Du(new List<string> { "-s", "--apparent-size", dir }, c); string one = o.Cap.ToString().Trim(); o.Cap.Clear();
                Du(new List<string> { "-sl", "--apparent-size", dir }, c); string both = o.Cap.ToString().Trim();
                return one.StartsWith("64 ", StringComparison.Ordinal) && both.StartsWith("128 ", StringComparison.Ordinal) ? null : "a hard-linked 64 KB file gave '" + one + "' and with -l '" + both + "'";
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        // a file with more than one name (a hard link): its volume and file number, so du counts it once like GNU du; null for an ordinary file
        static string LinkId(string f)
        {
            try { return LinkId1(f); } catch (DllNotFoundException) { return null; } catch (EntryPointNotFoundException) { return null; }
        }
        static string LinkId1(string f)
        {
            using (var hd = CreateFileW(f, 0x80 /* read attributes */, 7, IntPtr.Zero, 3 /* existing */, 0x02000000 | 0x00200000 /* backup semantics, the link itself */, IntPtr.Zero))
            {
                ByHandleInfo bi; if (hd.IsInvalid || !GetFileInformationByHandle(hd, out bi) || bi.Links < 2) return null;
                return bi.Volume.ToString("x8", CultureInfo.InvariantCulture) + ":" + bi.IdxHi.ToString("x8", CultureInfo.InvariantCulture) + bi.IdxLo.ToString("x8", CultureInfo.InvariantCulture);
            }
        }
        // #16/#75/#77/#78: GNU-style - 1K blocks unless -h (or -m), space actually taken on disk (compressed and sparse files count
        // what they use; --apparent-size gives the lengths), junctions never followed, and every folder it couldn't read named.
        // A hard-linked file counts once, wherever its first name is (-l / --count-links: every name)
        int Du(List<string> a, ShCtx c)
        {
            string fl = Flags(a); bool sum = fl.Contains('s'), h = fl.Contains('h'), mb = fl.Contains('m'), apparent = a.Contains("--apparent-size") || fl.Contains('b'), allLinks = fl.Contains('l') || a.Contains("--count-links"); int depth = sum ? 0 : int.MaxValue;
            foreach (var x in a) { var m = Regex.Match(x, @"^(?:--max-depth=|-[a-zA-Z]*d)(\d+)$"); if (m.Success && !int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out depth)) depth = int.MaxValue; }   /* Hunt3: -hd1 too; -d99999999999 was an overflow crash */
            int di = a.FindIndex(z => Regex.IsMatch(z, "^-[a-zA-Z]*d$")); if (di >= 0) { if (di + 1 >= a.Count || !int.TryParse(a[di + 1], out depth) || depth < 0) { Err(c, "du: -d needs a number of levels, like -d 1"); return 1; } }   /* hunters11 shell L-22 */
            var paths = a.Where((z, i) => !z.StartsWith("-", StringComparison.Ordinal) && !(i > 0 && i - 1 == di)).DefaultIfEmpty(".").ToList();
            int files = 0, denied = 0; var sw = Stopwatch.StartNew(); bool ex1 = false;
            Func<long, string> unit = v => h ? Human(v) : mb ? ((v + 1048575) / 1048576).ToString(CultureInfo.InvariantCulture) : ((v + 1023) / 1024).ToString(CultureInfo.InvariantCulture);
            Func<string, long> fileSize = f => { if (!apparent) { uint hi; uint lo = GetCompressedFileSizeW(f, out hi); if (!(lo == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0)) return ((long)hi << 32) | lo; } try { return new FileInfo(f).Length; } catch (IOException) { return 0; } };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            Func<string, long> once = f => { if (!allLinks) { string id = LinkId(f); if (id != null && !seen.Add(id)) return 0; } return fileSize(f); };
            Func<string, string, int, long> walk = null;
            walk = (dir, shown, level) =>
            {
                long t = 0; if (c.Job.Cancel || files > 1000000) return 0;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir)) { files++; t += once(f); }
                    foreach (var d in Directory.EnumerateDirectories(dir)) { if (IsLink(d)) continue; t += walk(d, shown.TrimEnd('/') + "/" + Path.GetFileName(d), level + 1); }
                }
                catch (UnauthorizedAccessException) { denied++; if (denied <= 5) Err(c, "du: cannot read '" + shown + "': permission denied"); ex1 = true; }
                catch (IOException e) { denied++; if (denied <= 5) Err(c, "du: cannot read '" + shown + "': " + e.Message.Trim()); ex1 = true; }
                if (level <= depth && level > 0) OL(c, unit(t).PadRight(8) + shown);
                if (c.Out.Screen && !c.Job.Bg && sw.ElapsedMilliseconds > 400) { sw.Restart(); int f0 = files; Ui(delegate { term.Live(new List<List<TermView.Seg>> { new List<TermView.Seg> { new TermView.Seg("du  ", ShCyan), new TermView.Seg(f0.ToString("N0", CultureInfo.CurrentCulture) + " files counted · Ctrl+C stops", ShDim) } }); }); }
                return t;
            };
            foreach (var p in paths)
            {
                string r = Real(Abs(p)); if (r == null || (!Directory.Exists(r) && !File.Exists(r))) { Err(c, "du: " + p + ": not a folder or file on a disk"); ex1 = true; continue; }
                if (File.Exists(r)) { OL(c, unit(once(r)).PadRight(8) + p); continue; }   /* review NH-6: a file named twice (or a hard link of one) counts once, like the walk */
                long total = walk(r, p, 0);
                if (c.Out.Screen && !c.Job.Bg) Ui(delegate { term.EndLive(); });
                OL(c, unit(total).PadRight(8) + p, ShCyan);
            }
            if (denied > 5) Err(c, "du: " + denied + " folders couldn't be read in all - the totals leave them out");
            if (files > 1000000) Err(c, "du: stopped counting at 1,000,000 files - the totals are partial");
            return c.Job.Cancel ? 130 : ex1 ? 1 : 0;
        }

        // ---------- memory, processor
        // #39: the Linux columns - free is memory nothing holds (Windows' free + zeroed pages), buff/cache what the standby cache
        // holds and gives back on demand, available both together; used is the rest
        static long FreePages()
        {
            try { using (var pc = new PerformanceCounter("Memory", "Free & Zero Page List Bytes", true)) return (long)pc.NextValue(); }
            catch (Exception e) { if (!(e is InvalidOperationException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception || e is FormatException)) throw; return -1; }
        }
        int Free(List<string> a, ShCtx c)
        {
            var ms = new Native.MEMORYSTATUSEX(); if (!Native.GlobalMemoryStatusEx(ms)) { Err(c, "free: Windows didn't say"); return 1; }
            string fl = Flags(a);
            Func<ulong, string> f = v => fl.Contains('b') ? v.ToString(CultureInfo.InvariantCulture) : fl.Contains('m') ? (v / 1048576).ToString(CultureInfo.InvariantCulture) : fl.Contains('g') ? (v / 1073741824).ToString(CultureInfo.InvariantCulture) : fl.Contains('h') ? Human(v) : (v / 1024).ToString(CultureInfo.InvariantCulture);
            long fp = FreePages(); ulong avail = ms.ullAvailPhys, free = fp >= 0 ? Math.Min(avail, (ulong)fp) : avail, cache = avail - free;
            ulong swapT = ms.ullTotalPageFile > ms.ullTotalPhys ? ms.ullTotalPageFile - ms.ullTotalPhys : 0, swapF = ms.ullAvailPageFile > ms.ullAvailPhys ? Math.Min(swapT, ms.ullAvailPageFile - ms.ullAvailPhys) : 0;
            Table(c, new List<string[]> {
                new[] { "", "total", "used", "free", "shared", "buff/cache", "available" },
                new[] { "Mem:", f(ms.ullTotalPhys), f(ms.ullTotalPhys - avail), f(free), "-", fp >= 0 ? f(cache) : "-", f(avail) },
                new[] { "Swap:", f(swapT), f(swapT - swapF), f(swapF) } }, ShBlue, false, true, true, true, true, true, true);
            if (c.Out.Screen) OL(c, "buff/cache is Windows' standby list (given back on demand) · Swap is the page file beyond the RAM", ShDim);
            return 0;
        }
        int Lscpu(ShCtx c)
        {
            string name = "", mhz = "";
            try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) if (k != null) { name = Convert.ToString(k.GetValue("ProcessorNameString"), CultureInfo.InvariantCulture).Trim(); mhz = Convert.ToString(k.GetValue("~MHz"), CultureInfo.InvariantCulture); } }
            catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; }
            Action<string, string> kv = (k, v) => { O(c, (k + ":").PadRight(24), ShBlue); OL(c, v); };
            string arch = (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "").ToUpperInvariant();
            kv("Architecture", arch == "AMD64" ? "x86_64" : arch == "ARM64" ? "aarch64" : arch == "X86" ? "i686" : arch.ToLowerInvariant());   /* #79 */
            kv("CPU(s)", Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture)); kv("On-line CPU(s) usable", UsableCpus().ToString(CultureInfo.InvariantCulture));
            var hs = HwLive.Specs();   /* 21 Dec (duplicate reads): the same processor facts as My PC › Hardware */
            { int bm = HwLive.BaseMhz(hs, HwLive.Get(600)); if (bm > 0) mhz = bm.ToString(CultureInfo.InvariantCulture); }   /* 22 Dec: the one base speed, as My PC › Hardware */
            kv("Model name", name == "" ? "-" : name); if (mhz != "") kv("CPU rated MHz", mhz + "  (the rated speed - it boosts and throttles around it)");
            if (hs != null) { if (hs.Cores > 0) kv("Core(s)", hs.Cores.ToString(CultureInfo.InvariantCulture)); if (hs.L2Kb > 0) kv("L2 cache", hs.L2Kb + " KiB"); if (hs.L3Kb > 0) kv("L3 cache", hs.L3Kb + " KiB"); if (hs.Virt >= 0) kv("Virtualization", hs.Virt == 1 ? "enabled" : "disabled"); }
            kv("Identifier", Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "-");
            return 0;
        }

        // ---------- processes: what's running, what it costs (read only - nothing is stopped from here)
        // #12: %CPU like Linux - 100 = one whole core (a busy 4-thread program can show 400). ps: since it started (CPU time ÷
        // time alive, as ps does); top: over its own refresh window, timed per process (#46). #42: TIME is [D-]HH:MM:SS.
        sealed class PsRow { public int Pid, Threads; public string Name; public long Mem; public double Cpu = double.NaN; public TimeSpan Time; }
        static string PsTime(TimeSpan t) { return (t.Days > 0 ? t.Days + "-" : "") + t.Hours.ToString("00", CultureInfo.InvariantCulture) + ":" + t.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + t.Seconds.ToString("00", CultureInfo.InvariantCulture); }
        static bool ProcErr(Exception e) { return e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is NotSupportedException; }
        List<PsRow> PsLifetime()
        {
            var l = new List<PsRow>(); var now = DateTime.Now;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    var r = new PsRow { Pid = p.Id };
                    try { r.Name = p.ProcessName; r.Mem = p.WorkingSet64; r.Threads = p.Threads.Count; } catch (Exception e) { if (!ProcErr(e)) throw; if (r.Name == null) continue; }
                    try { r.Time = p.TotalProcessorTime; double alive = (now - p.StartTime).TotalSeconds; if (alive > 0.5) r.Cpu = 100 * r.Time.TotalSeconds / alive; } catch (Exception e) { if (!ProcErr(e)) throw; }
                    l.Add(r);
                }
            return l;
        }
        // a window: every process timed at both ends of it with its own clock; the whole machine's busy share from the same window
        List<PsRow> PsWindow(int ms, ShCtx c, out double machine)
        {
            var first = new Dictionary<int, KeyValuePair<TimeSpan, long>>(); var procs = Process.GetProcesses(); machine = double.NaN;
            try
            {
                long i0, k0, u0; bool st = Native.GetSystemTimes(out i0, out k0, out u0);
                foreach (var p in procs) try { first[p.Id] = new KeyValuePair<TimeSpan, long>(p.TotalProcessorTime, Stopwatch.GetTimestamp()); } catch (Exception e) { if (!ProcErr(e)) throw; }
                var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms && !c.Job.Cancel) Thread.Sleep(50);
                long i1, k1, u1; if (st && Native.GetSystemTimes(out i1, out k1, out u1) && (k1 + u1) - (k0 + u0) > 0) machine = 100 * Math.Max(0, 1 - (double)(i1 - i0) / ((k1 + u1) - (k0 + u0)));
                var l = new List<PsRow>();
                foreach (var p in procs)
                {
                    var r = new PsRow { Pid = p.Id };
                    try { r.Name = p.ProcessName; r.Mem = p.WorkingSet64; r.Threads = p.Threads.Count; } catch (Exception e) { if (!ProcErr(e)) throw; if (r.Name == null) continue; }
                    try { p.Refresh(); var t = p.TotalProcessorTime; long now = Stopwatch.GetTimestamp(); r.Time = t; KeyValuePair<TimeSpan, long> t0; if (first.TryGetValue(p.Id, out t0)) { double win = (now - t0.Value) / (double)Stopwatch.Frequency; if (win > 0.05) r.Cpu = Math.Max(0, 100 * (t - t0.Key).TotalSeconds / win); } } catch (Exception e) { if (!ProcErr(e)) throw; }
                    l.Add(r);
                }
                return l;
            }
            finally { foreach (var p in procs) p.Dispose(); }
        }
        int Ps(List<string> a, ShCtx c)
        {
            string sort = a.FirstOrDefault(z => z.StartsWith("--sort", StringComparison.Ordinal)) ?? ""; var l = PsLifetime();
            IEnumerable<PsRow> s = sort.Contains("cpu") ? l.OrderByDescending(r => double.IsNaN(r.Cpu) ? -1 : r.Cpu) : sort.Contains("mem") || sort.Contains("rss") ? l.OrderByDescending(r => r.Mem) : l.OrderBy(r => r.Pid);
            var rows = new List<string[]> { new[] { "PID", "%CPU", "RSS", "THR", "TIME", "COMMAND" } };
            foreach (var r in s) rows.Add(new[] { r.Pid.ToString(CultureInfo.InvariantCulture), double.IsNaN(r.Cpu) ? "-" : r.Cpu.ToString("0.0", CultureInfo.InvariantCulture), (r.Mem / 1024).ToString(CultureInfo.InvariantCulture), r.Threads.ToString(CultureInfo.InvariantCulture), PsTime(r.Time), r.Name });
            Table(c, rows, ShBlue, true, true, true, true, true);
            return 0;
        }
        List<List<TermView.Seg>> TopFrame(List<PsRow> l, double machine, int n, double secs)
        {
            var f = new List<List<TermView.Seg>>(); var ms = new Native.MEMORYSTATUSEX(); Native.GlobalMemoryStatusEx(ms);
            Func<string, Color, List<TermView.Seg>> one = (t, col) => new List<TermView.Seg> { new TermView.Seg(t, col) };
            f.Add(one("top - " + UptimeLine().Trim(), ShFg));
            f.Add(one("Tasks: " + l.Count + " total · threads " + l.Sum(r => r.Threads), ShFg));
            f.Add(one("%Cpu(s): " + (double.IsNaN(machine) ? "?" : machine.ToString("0.0", CultureInfo.InvariantCulture)) + " used of " + Environment.ProcessorCount + " CPUs, over the same " + secs.ToString("0.#", CultureInfo.InvariantCulture) + " s as the rows", ShFg));
            f.Add(one("MiB Mem: " + (ms.ullTotalPhys / 1048576) + " total, " + (ms.ullAvailPhys / 1048576) + " available, " + ((ms.ullTotalPhys - ms.ullAvailPhys) / 1048576) + " used (" + ms.dwMemoryLoad + "%)", ShFg));
            f.Add(one("", ShFg));
            f.Add(one("    PID   %CPU      RES  THR      TIME  COMMAND", ShBlue));
            foreach (var r in l.OrderByDescending(r => double.IsNaN(r.Cpu) ? -1 : r.Cpu).ThenByDescending(r => r.Mem).Take(n))
                f.Add(one(r.Pid.ToString(CultureInfo.InvariantCulture).PadLeft(7) + (double.IsNaN(r.Cpu) ? "-" : r.Cpu.ToString("0.0", CultureInfo.InvariantCulture)).PadLeft(7) + Human(r.Mem).PadLeft(9) + r.Threads.ToString(CultureInfo.InvariantCulture).PadLeft(5) + PsTime(r.Time).PadLeft(10) + "  " + r.Name, r.Cpu >= 90 ? ShRed : r.Cpu >= 25 ? ShAmber : ShFg));
            f.Add(one("%CPU: 100 = one core · every " + secs.ToString("0.#", CultureInfo.InvariantCulture) + " s · Ctrl+C to leave (reads only - nothing is stopped from here)", ShDim));
            return f;
        }
        int ShTop(List<string> a, ShCtx c)
        {
            /* 19 Dec (T70-8): "-n 5" and "-n5" (and -d the same way), as procps takes them */
            Func<string, string> opt = f => { int i = a.IndexOf(f); if (i >= 0 && i + 1 < a.Count) return a[i + 1]; var j = a.FirstOrDefault(z => z.StartsWith(f, StringComparison.Ordinal) && z.Length > f.Length); return j != null ? j.Substring(f.Length) : null; };
            int iters = 0; string nv = opt("-n"); if (nv != null) int.TryParse(nv, NumberStyles.Integer, CultureInfo.InvariantCulture, out iters);
            double delay = 2; string dv = opt("-d"); if (dv != null && !double.TryParse(dv, NumberStyles.Float, CultureInfo.InvariantCulture, out delay)) delay = 2; delay = Math.Max(0.5, Math.Min(60, delay));
            double machine;
            if (!c.Out.Screen || c.Job.Bg || a.Contains("-b")) { var once = PsWindow((int)(delay * 1000), c, out machine); foreach (var row in TopFrame(once, machine, 30, delay)) { foreach (var sg in row) O(c, sg.T, sg.C); O(c, "\n", ShFg); } return 0; }   /* #86: the footer says the window */
            for (int i = 0; !c.Job.Cancel && (iters <= 0 || i < iters); i++) { var l = PsWindow((int)(delay * 1000), c, out machine); if (c.Job.Cancel) break; var fr = TopFrame(l, machine, 25, delay); Ui(delegate { term.Live(fr); }); }
            Ui(delegate { term.EndLive(); }); return 0;
        }
        // #87: every N seconds from one start to the next (not after the command plus N); -n 5, -n5 and --interval=5
        int ShWatch(List<string> a, ShCtx c)
        {
            double every = 2; int k = 0;
            while (k < a.Count && a[k].StartsWith("-", StringComparison.Ordinal))
            {
                string v; if ((a[k] == "-n" || a[k] == "--interval") && k + 1 < a.Count) { v = a[k + 1]; k += 2; } else if (a[k].StartsWith("-n", StringComparison.Ordinal) && a[k].Length > 2) { v = a[k].Substring(2); k++; } else if (a[k].StartsWith("--interval=", StringComparison.Ordinal)) { v = a[k].Substring(11); k++; } else { Err(c, "watch: " + a[k] + ": this watch knows -n SECONDS"); return 2; }
                if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out every)) { Err(c, "watch: " + v + ": not a number of seconds"); return 2; }
            }
            string line = string.Join(" ", a.Skip(k).Select(z => z.Contains(" ") ? ShQuote(z) : z)); every = Math.Max(0.5, Math.Min(3600, every));
            if (line == "") { Err(c, "usage: watch [-n secs] command"); return 2; }
            if (!c.Out.Screen || c.Job.Bg) { Err(c, "watch: needs the screen - not in a pipe or the background"); return 1; }
            var env = Env.Clone();
            while (!c.Job.Cancel)
            {
                var start = DateTime.UtcNow; var cap = new ShOut { Cap = new StringBuilder(), Job = c.Job }; cap.ErrCap = cap.Cap;
                var saved = tEnv; tEnv = env.Clone(); try { ShRunText(line, new ShCtx { Job = c.Job, Out = cap, Args = c.Args, Yes = c.Yes, Script = true }); } finally { tEnv = saved; }
                var fr = new List<List<TermView.Seg>> { new List<TermView.Seg> { new TermView.Seg("Every " + every.ToString("0.#", CultureInfo.InvariantCulture) + "s: " + line, ShCyan), new TermView.Seg("    " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " · Ctrl+C to leave", ShDim) }, new List<TermView.Seg>() };
                foreach (var l in SplitLines(cap.Cap.ToString()).Take(60)) fr.Add(new List<TermView.Seg> { new TermView.Seg(l, ShFg) });
                Ui(delegate { term.Live(fr); });
                var until = start.AddSeconds(every); while (!c.Job.Cancel && DateTime.UtcNow < until) Thread.Sleep(50);
            }
            Ui(delegate { term.EndLive(); }); return 0;
        }

        // ---------- network: addresses, routes, sockets
        int Ip(List<string> a, ShCtx c)
        {
            /* 22 Dec: an option it doesn't have is said; it was passed over and -j gave text */
            bool json = a.Remove("-j") | a.Remove("-json") | a.Remove("--json"); string fam = a.Remove("-4") ? "inet" : a.Remove("-6") ? "inet6" : ""; string bad = a.FirstOrDefault(z => z.StartsWith("-", StringComparison.Ordinal) && z != "-s" && z != "-c" && z != "-color");
            if (bad != null) { Err(c, "ip: " + bad + " isn't here - this ip knows -s, -4, -6 and -j (JSON)"); return 2; }
            bool stats = a.Contains("-s"); string sub = a.FirstOrDefault(z => !z.StartsWith("-", StringComparison.Ordinal)) ?? "addr";
            switch (sub) { case "a": case "addr": case "address": return IpAddr(c, null, stats, json, fam); case "l": case "link": return IpAddr(c, "link", stats, json, fam); case "r": case "route": case "ro": if (fam == "inet6") { Err(c, "ip route: only IPv4 routes are read here"); return 3; } return IpRoute(c, json); case "n": case "neigh": case "neighbour": case "neighbor": if (json || fam != "") { Err(c, "ip neigh: no -j, -4 or -6 here - arp --json gives the same list as JSON"); return 2; } return ToolAs("arp", new List<string>(), c, null); }
            Err(c, "ip: try  ip a · ip -s link · ip route · ip neigh"); return 2;
        }
        // #80: the MTU from IPv6 when there's no IPv4, link/none for an interface with no hardware address, counters only with -s
        int IpAddr(ShCtx c, string mode, bool stats, bool json, string fam)
        {
            int n = 0; var all = new List<object>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                IPInterfaceProperties ip; try { ip = ni.GetIPProperties(); } catch (NetworkInformationException) { continue; }
                int idx = -1, mtu = 0;
                try { var v4 = ip.GetIPv4Properties(); if (v4 != null) { idx = v4.Index; mtu = v4.Mtu; } } catch (NetworkInformationException) { }
                if (mtu <= 0) try { var v6 = ip.GetIPv6Properties(); if (v6 != null) { if (idx < 0) idx = v6.Index; mtu = v6.Mtu; } } catch (NetworkInformationException) { }
                bool up = ni.OperationalStatus == OperationalStatus.Up; var hw = ni.GetPhysicalAddress().GetAddressBytes(); string mac = string.Join(":", hw.Select(b => b.ToString("x2")));
                if (json)
                {
                    bool lo = ni.NetworkInterfaceType == NetworkInterfaceType.Loopback; var d = new Dictionary<string, object> { { "ifindex", idx >= 0 ? (object)(double)idx : null }, { "ifname", ni.Name }, { "flags", (up ? new[] { "UP", "LOWER_UP" } : new string[0]).Cast<object>().ToList() }, { "mtu", mtu > 0 ? (object)(double)mtu : null }, { "operstate", up ? "UP" : "DOWN" }, { "link_type", lo ? "loopback" : hw.Length == 0 ? "none" : "ether" }, { "address", lo ? "00:00:00:00:00:00" : mac }, { "description", ni.Description } };
                    if (mode != "link") d["addr_info"] = ip.UnicastAddresses.Where(ua => fam == "" || (ua.Address.AddressFamily == AddressFamily.InterNetworkV6) == (fam == "inet6")).Select(ua => (object)new Dictionary<string, object> { { "family", ua.Address.AddressFamily == AddressFamily.InterNetworkV6 ? "inet6" : "inet" }, { "local", ua.Address.ToString().Split('%')[0] }, { "prefixlen", (double)PrefixOf(ua) }, { "scope", ua.Address.IsIPv6LinkLocal ? "link" : IPAddress.IsLoopback(ua.Address) ? "host" : "global" } }).ToList();
                    if (stats) try { var st = ni.GetIPStatistics(); d["stats64"] = new Dictionary<string, object> { { "rx", new Dictionary<string, object> { { "bytes", (double)st.BytesReceived }, { "packets", (double)st.UnicastPacketsReceived }, { "errors", (double)st.IncomingPacketsWithErrors }, { "dropped", (double)st.IncomingPacketsDiscarded } } }, { "tx", new Dictionary<string, object> { { "bytes", (double)st.BytesSent }, { "packets", (double)st.UnicastPacketsSent }, { "errors", (double)st.OutgoingPacketsWithErrors }, { "dropped", (double)st.OutgoingPacketsDiscarded } } } }; } catch (NetworkInformationException) { d["stats64"] = null; }
                    all.Add(d); continue;
                }
                O(c, (++n) + ": ", ShFg); O(c, ni.Name, ShCyan); OL(c, ": <" + (up ? "UP,LOWER_UP" : "DOWN") + ">" + (mtu > 0 ? " mtu " + mtu : "") + " state " + (up ? "UP" : "DOWN") + "  (" + ni.NetworkInterfaceType + (idx >= 0 ? ", if " + idx : "") + ")", up ? ShFg : ShDim);
                OL(c, "    " + (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ? "link/loopback 00:00:00:00:00:00" : hw.Length == 0 ? "link/none" : "link/ether " + mac) + "  " + ni.Description, ShDim);
                if (mode != "link")
                    foreach (var ua in ip.UnicastAddresses)
                    {
                        bool v6 = ua.Address.AddressFamily == AddressFamily.InterNetworkV6; int pl = PrefixOf(ua); if (fam != "" && v6 != (fam == "inet6")) continue;
                        O(c, "    " + (v6 ? "inet6 " : "inet "), ShFg); OL(c, ua.Address.ToString().Split('%')[0] + "/" + pl + (ua.Address.IsIPv6LinkLocal ? " scope link" : IPAddress.IsLoopback(ua.Address) ? " scope host" : " scope global"), v6 ? ShFg : ShGreen);
                    }
                if (stats) { try { var st = ni.GetIPStatistics(); OL(c, "    RX: " + st.BytesReceived + " bytes  " + st.UnicastPacketsReceived + " packets  " + st.IncomingPacketsDiscarded + " dropped  " + st.IncomingPacketsWithErrors + " errors", ShDim); OL(c, "    TX: " + st.BytesSent + " bytes  " + st.UnicastPacketsSent + " packets  " + st.OutgoingPacketsDiscarded + " dropped  " + st.OutgoingPacketsWithErrors + " errors", ShDim); } catch (Exception e) { if (!(e is NetworkInformationException || e is PlatformNotSupportedException)) throw; } }
            }
            if (json) OL(c, AdeeboMeter.Json.Write(all)); return 0;
        }
        static int PrefixOf(UnicastIPAddressInformation ua) { try { return ua.PrefixLength; } catch (NotImplementedException) { return ua.IPv4Mask != null ? ua.IPv4Mask.GetAddressBytes().Sum(b => Convert.ToString(b, 2).Count(ch => ch == '1')) : 0; } }
        [StructLayout(LayoutKind.Sequential)] struct ShFwdRow { public uint Dest, Mask, Policy, NextHop, IfIndex, Type, Proto, Age, NextHopAs, M1, M2, M3, M4, M5; }
        [DllImport("iphlpapi.dll")] static extern int GetIpForwardTable(IntPtr table, ref int size, bool sort);
        int IpRoute(ShCtx c, bool json)
        {
            var all = new List<object>();
            var names = new Dictionary<uint, string>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()) try { var v4 = ni.GetIPProperties().GetIPv4Properties(); if (v4 != null) names[(uint)v4.Index] = ni.Name; } catch (NetworkInformationException) { }
            int size = 0; GetIpForwardTable(IntPtr.Zero, ref size, true); if (size <= 0) { Err(c, "ip route: Windows didn't hand over the routing table"); return 1; }
            IntPtr b = Marshal.AllocHGlobal(size);
            try
            {
                if (GetIpForwardTable(b, ref size, true) != 0) { Err(c, "ip route: Windows didn't hand over the routing table"); return 1; }
                int n = Marshal.ReadInt32(b), rs = Marshal.SizeOf(typeof(ShFwdRow));
                var rows = new List<ShFwdRow>(); for (int i = 0; i < n; i++) rows.Add((ShFwdRow)Marshal.PtrToStructure(b + 4 + i * rs, typeof(ShFwdRow)));
                foreach (var r in rows.OrderBy(r => r.M1).ThenBy(r => (uint)IPAddress.NetworkToHostOrder((int)r.Dest)))
                {
                    int pl = Convert.ToString(r.Mask, 2).Count(ch => ch == '1'); string dest = r.Dest == 0 && r.Mask == 0 ? "default" : new IPAddress(r.Dest) + "/" + pl;
                    if (pl == 32 && (new IPAddress(r.Dest).ToString().EndsWith(".255", StringComparison.Ordinal))) continue;   /* the broadcast host routes Windows adds - noise */
                    string dev; names.TryGetValue(r.IfIndex, out dev);
                    if (json) { var d = new Dictionary<string, object> { { "dst", dest } }; if (r.NextHop != 0 && r.NextHop != r.Dest) d["gateway"] = new IPAddress(r.NextHop).ToString(); d["dev"] = dev ?? "if" + r.IfIndex; d["metric"] = (double)r.M1; if (r.Type == 3) d["scope"] = "link"; all.Add(d); continue; }
                    OL(c, dest + (r.NextHop != 0 && r.NextHop != r.Dest ? " via " + new IPAddress(r.NextHop) : "") + " dev " + (dev ?? "if" + r.IfIndex) + " metric " + r.M1 + (r.Type == 3 ? " scope link" : ""), dest == "default" ? ShGreen : ShFg);
                }
            }
            finally { Marshal.FreeHGlobal(b); }
            if (json) OL(c, AdeeboMeter.Json.Write(all)); return 0;
        }
        // #43: ss spells states the way ss does (ESTAB, TIME-WAIT...); netstat keeps netstat's (ESTABLISHED, TIME_WAIT)
        static string SsState(string s)
        {
            switch (s) { case "ESTABLISHED": return "ESTAB"; case "TIME_WAIT": return "TIME-WAIT"; case "FIN_WAIT1": return "FIN-WAIT-1"; case "FIN_WAIT2": return "FIN-WAIT-2"; case "CLOSE_WAIT": return "CLOSE-WAIT"; case "LAST_ACK": return "LAST-ACK"; case "SYN_SENT": return "SYN-SENT"; case "SYN_RCVD": return "SYN-RECV"; case "BOUND": case "CLOSED": return "UNCONN"; case "DELETE_TCB": return "CLOSED"; }
            return s;
        }
        // #5 #15 #44 #81 #82: UDP with the address it's really bound to, this PC talking to itself included, -p honoured, -a and
        // -u include UDP; netstat says tcp6/udp6
        int Ss(List<string> a, ShCtx c, bool netstat)
        {
            string fl = Flags(a);
            if (netstat && fl.Contains('r')) return IpRoute(c, false);   /* 29 Nov: netstat -r is the route table, not the connections */
            bool listen = fl.Contains('l'), all = fl.Contains('a'), udpF = fl.Contains('u'), tcpF = fl.Contains('t'), proc = fl.Contains('p');
            bool tcp = tcpF || !udpF, udp = udpF || (!tcpF && (all || listen));
            var names = new Dictionary<int, string>(); foreach (var p in Process.GetProcesses()) using (p) try { names[p.Id] = p.ProcessName; } catch (InvalidOperationException) { }
            var head = netstat ? new List<string> { "Proto", "Local Address", "Foreign Address", "State" } : new List<string> { "Netid", "State", "Local Address:Port", "Peer Address:Port" };
            if (proc) head.Add(netstat ? "PID/Program name" : "Process");
            var rows = new List<string[]> { head.ToArray() };
            Func<string, int, string> pr = (nm, pid) => netstat ? pid + "/" + nm : "users:((\"" + nm + "\",pid=" + pid + "))";
            if (tcp)
            {
                List<Conn> l; try { l = Tables.Tcp(true, names, true); } catch (InvalidOperationException e) { Err(c, (netstat ? "netstat: " : "ss: ") + e.Message); return 1; }
                foreach (var x in l.Where(x => listen ? x.State == "LISTEN" : all || (x.State != "LISTEN" && x.State != "BOUND")).OrderBy(x => x.State).ThenBy(x => x.LocalPort))
                {
                    bool v6 = x.Proto == "TCP6"; string st = netstat ? x.State : SsState(x.State), peer = x.State == "LISTEN" || x.State == "BOUND" ? (v6 ? "[::]:*" : "0.0.0.0:*") : x.Remote;
                    var row = netstat ? new List<string> { v6 ? "tcp6" : "tcp", x.Local, peer, st } : new List<string> { "tcp", st, x.Local, peer };
                    if (proc) row.Add(pr(x.Proc ?? "", x.Pid)); rows.Add(row.ToArray());
                }
            }
            if (udp)
                foreach (var u in Tables.UdpFull().OrderBy(u => u.Port))
                {
                    string nm; names.TryGetValue(u.Pid, out nm); string local = u.V6 ? "[" + u.Addr + "]:" + u.Port : u.Addr + ":" + u.Port, peer = u.V6 ? "[::]:*" : "0.0.0.0:*";
                    var row = netstat ? new List<string> { u.V6 ? "udp6" : "udp", local, peer, "" } : new List<string> { "udp", "UNCONN", local, peer };
                    if (proc) row.Add(pr(nm ?? "", u.Pid)); rows.Add(row.ToArray());
                }
            Table(c, rows, ShBlue);
            // SH-S28: GNU's bare ss lists only connected UDP sockets (ESTAB) - Windows doesn't say which UDP sockets are connected,
            // so none are guessed; where to find them is said instead
            if (!udp && !tcpF && !netstat) OL(c, "(UDP sockets: ss -ua - Windows doesn't say which ones are connected, so bare ss leaves them out)", ShDim);
            return 0;
        }

        // ---------- /proc: this PC as files (cat /proc/meminfo) - #4 #36 #37 #38: every number measured
        static readonly string[] ProcFiles = { "cpuinfo", "meminfo", "uptime", "version", "mounts", "loadavg" };
        string ProcFile(string name)
        {
            var sb = new StringBuilder(); var ms = new Native.MEMORYSTATUSEX(); Native.GlobalMemoryStatusEx(ms);
            switch (name)
            {
                case "meminfo":
                    {
                        long fp = FreePages(); ulong avail = ms.ullAvailPhys, free = fp >= 0 ? Math.Min(avail, (ulong)fp) : avail;
                        ulong swapT = ms.ullTotalPageFile > ms.ullTotalPhys ? ms.ullTotalPageFile - ms.ullTotalPhys : 0, swapF = ms.ullAvailPageFile > ms.ullAvailPhys ? Math.Min(swapT, ms.ullAvailPageFile - ms.ullAvailPhys) : 0;
                        Action<string, ulong> kb = (k, v) => sb.AppendLine((k + ":").PadRight(16) + (v / 1024).ToString(CultureInfo.InvariantCulture).PadLeft(10) + " kB");
                        kb("MemTotal", ms.ullTotalPhys); kb("MemFree", free); kb("MemAvailable", avail); kb("Cached", avail - free); kb("SwapTotal", swapT); kb("SwapFree", swapF); kb("CommitLimit", ms.ullTotalPageFile); kb("Committed_AS", ms.ullTotalPageFile - ms.ullAvailPageFile);
                        break;
                    }
                case "uptime":
                    {
                        long idle, k0, u0; double idleSecs = Native.GetSystemTimes(out idle, out k0, out u0) ? idle / 1e7 : 0;   /* idle time summed over every CPU, as Linux counts it */
                        sb.AppendLine((DateTime.Now - BootTime()).TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " " + idleSecs.ToString("0.00", CultureInfo.InvariantCulture)); break;
                    }
                case "version": sb.AppendLine("Windows " + Environment.OSVersion.Version + " (" + Environment.OSVersion + ") · Terminal " + Program.Version); break;
                case "loadavg":
                    {
                        int count = 0, newest = 0; DateTime newestAt = DateTime.MinValue;
                        foreach (var p in Process.GetProcesses()) using (p) { count++; try { var s0 = p.StartTime; if (s0 > newestAt) { newestAt = s0; newest = p.Id; } } catch (Exception e) { if (!ProcErr(e)) throw; } }
                        int runnable = 0; try { using (var pc = new PerformanceCounter("System", "Processor Queue Length", true)) runnable = (int)pc.NextValue(); } catch (Exception e) { if (!(e is InvalidOperationException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception)) throw; }
                        sb.AppendLine(LoadText(" ") + " " + runnable + "/" + count + " " + newest); break;
                    }
                case "mounts":
                    foreach (var d in DriveInfo.GetDrives()) { string fs = "-"; try { if (DriveReady(d)) fs = d.DriveFormat.ToLowerInvariant(); } catch (IOException) { } sb.AppendLine(d.Name.TrimEnd('\\') + " " + MntOf(d) + " " + fs + " " + (d.DriveType == DriveType.CDRom || ReadOnlyVol(d.Name) ? "ro" : "rw") + " 0 0"); }
                    break;
                case "cpuinfo":
                    {
                        string model = ""; try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) if (k != null) model = Convert.ToString(k.GetValue("ProcessorNameString"), CultureInfo.InvariantCulture).Trim(); } catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; }
                        for (int i = 0; i < Environment.ProcessorCount; i++) sb.AppendLine("processor\t: " + i).AppendLine("model name\t: " + model).AppendLine();
                        break;
                    }
                default: return null;
            }
            return sb.ToString();
        }

        // ---------- text tools
        // #60: fields come out in the line's own order, each once
        int Cut(List<string> a, ShCtx c)
        {
            string d = "\t", f = null, ch = null, od = null; bool onlyDelim = false, comp = false, opts = true; var files = new List<string>();
            for (int i = 0; i < a.Count; i++)
            {
                string w = a[i]; if (!opts || w.Length < 2 || w[0] != '-') { files.Add(w); continue; }
                if (w == "--") { opts = false; continue; }
                if (w == "--complement") { comp = true; continue; } if (w == "--only-delimited") { onlyDelim = true; continue; }
                var lo = Regex.Match(w, "^--(delimiter|fields|characters|bytes|output-delimiter)=(.*)$", RegexOptions.Singleline);
                if (lo.Success) { string v = lo.Groups[2].Value; switch (lo.Groups[1].Value) { case "delimiter": d = v; break; case "fields": f = v; break; case "output-delimiter": od = v; break; default: ch = v; break; } continue; }
                if (w == "-d" && i + 1 < a.Count) { d = a[++i]; continue; } if (w.StartsWith("-d", StringComparison.Ordinal)) { d = w.Substring(2); continue; }
                if (w == "-f" && i + 1 < a.Count) { f = a[++i]; continue; } if (w.StartsWith("-f", StringComparison.Ordinal)) { f = w.Substring(2); continue; }
                if ((w == "-c" || w == "-b") && i + 1 < a.Count) { ch = a[++i]; continue; } if (w.StartsWith("-c", StringComparison.Ordinal) || w.StartsWith("-b", StringComparison.Ordinal)) { ch = w.Substring(2); continue; }
                if (w == "-s") { onlyDelim = true; continue; }
                Err(c, "cut: " + w + ": not an option cut here knows (-d -f -c -b -s --complement --output-delimiter=)"); return 2;
            }
            if (f == null && ch == null) { Err(c, "usage: cut -d ',' -f 1,3   or   cut -c 1-10"); return 2; }
            if (d.Length != 1) { Err(c, "cut: the delimiter must be one character"); return 2; }
            /* hunters11 shell L-8: GNU's errors, not empty lines */
            foreach (var part in (f ?? ch).Split(','))
            {
                var mm = Regex.Match(part, @"^([0-9]*)-?([0-9]*)$"); int x0, y0;
                if (!mm.Success || part == "" || part == "-") { Err(c, "cut: '" + part + "' isn't a field or character number (1, 2-4, 3-)"); return 2; }
                if (part == "0" || part.StartsWith("0-", StringComparison.Ordinal)) { Err(c, "cut: fields and characters are numbered from 1"); return 2; }
                if (mm.Success && ((mm.Groups[1].Value != "" && !int.TryParse(mm.Groups[1].Value, out x0)) || (mm.Groups[2].Value != "" && !int.TryParse(mm.Groups[2].Value, out y0)))) { Err(c, "cut: " + part + ": a field or character number too large"); return 2; }   /* QA 29 Nov: never an overflow, never skipped in silence */
                if (mm.Success && int.TryParse(mm.Groups[1].Value, out x0) && int.TryParse(mm.Groups[2].Value, out y0) && part.Contains("-") && y0 < x0) { Err(c, "cut: invalid decreasing range " + part); return 2; }
            }
            var l = InStream(files, c); if (l == null) return 1; var kept = new Dictionary<int, List<int>>();   /* the same number of fields: the same picks, worked out once */
            Func<string, int, List<int>> pick = (spec, max) => { List<int> got; if (kept.TryGetValue(max, out got)) return got; if (kept.Count > 2000) kept.Clear(); var r = new SortedSet<int>(); foreach (var part in spec.Split(',')) { var m = Regex.Match(part, @"^(\d*)-(\d*)$"); int x, y; if (m.Success) { x = m.Groups[1].Value == "" ? 1 : int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); y = m.Groups[2].Value == "" ? max : int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); for (int k = x; k <= Math.Min(y, max); k++) r.Add(k); } else if (int.TryParse(part, out x)) r.Add(x); } return kept[max] = comp ? Enumerable.Range(1, max).Where(k => !r.Contains(k)).ToList() : r.ToList(); };
            foreach (var x in l)
            {
                if (ch != null) { OL(c, string.Concat(pick(ch, x.Length).Where(k => k >= 1 && k <= x.Length).Select(k => x[k - 1]))); continue; }
                var parts = x.Split(d[0]); if (parts.Length == 1) { if (!onlyDelim) OL(c, x); continue; }
                OL(c, string.Join(od ?? d, pick(f, parts.Length).Where(k => k >= 1 && k <= parts.Length).Select(k => parts[k - 1])));
            }
            return 0;
        }
        /* sed's replacement as a .NET one: \1-\9 groups, & the match, \& a literal &, \n \t, \\ a backslash, $ literal */
        internal static string SedRep(string r)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < r.Length; i++)
            {
                char c = r[i];
                if (c == '\\' && i + 1 < r.Length)
                {
                    char d = r[++i];
                    if (d >= '0' && d <= '9') sb.Append("${").Append(d).Append('}');
                    else if (d == 'n') sb.Append('\n'); else if (d == 't') sb.Append('\t'); else if (d == '$') sb.Append("$$"); else sb.Append(d);
                }
                else if (c == '&') sb.Append("$0");
                else if (c == '$') sb.Append("$$");
                else sb.Append(c);
            }
            return sb.ToString();
        }
        static string TrSet(string s)
        {
            s = s.Replace("[:upper:]", "A-Z").Replace("[:lower:]", "a-z").Replace("[:digit:]", "0-9").Replace("[:alpha:]", "A-Za-z").Replace("[:alnum:]", "A-Za-z0-9").Replace("[:space:]", " \t\n\r\f\v").Replace("[:punct:]", "!-/:-@[-`{-~").Replace("[:blank:]", " \t").Replace("[:xdigit:]", "0-9A-Fa-f").Replace("[:graph:]", "!-~").Replace("[:print:]", " -~").Replace("[:cntrl:]", "\u0000-\u001F\u007F");   /* round 6 D2-20: all of POSIX's classes */
            s = Regex.Replace(s, @"\\(?:([0-3]?[0-7]{1,2})|(.))", m => m.Groups[1].Success ? (Convert.ToInt32(m.Groups[1].Value, 8) == 92 ? "\\\\" : ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString()) : m.Value == "\\a" ? "\a" : m.Value == "\\b" ? "\b" : m.Value, RegexOptions.Singleline);   /* \012 is a new line */
            s = ShUnesc(s, true);   /* 19 Dec (T110-2): read left to right - '\\n' is backslash and n */
            var sb = new StringBuilder(); for (int i = 0; i < s.Length; i++) { if (i + 2 < s.Length && s[i + 1] == '-' && s[i] <= s[i + 2]) { for (char x = s[i]; x <= s[i + 2]; x++) sb.Append(x); i += 2; } else sb.Append(s[i]); }
            return sb.ToString();
        }
        // #30: -c (complement), -d, -s and their mixes (-cd, -ds); a third word is refused - tr reads only from a pipe
        int Tr(List<string> a, ShCtx c)
        {
            a = a.Select(z => z == "--delete" ? "-d" : z == "--squeeze-repeats" ? "-s" : z == "--complement" ? "-c" : z).ToList();
            string fl = string.Concat(a.Where(z => Regex.IsMatch(z, "^-[cCds]+$")).Select(z => z.Substring(1))); bool comp = fl.IndexOf('c') >= 0 || fl.IndexOf('C') >= 0, del = fl.Contains('d'), sq = fl.Contains('s');
            var sets = a.Where((z, i) => !Regex.IsMatch(z, "^-[cCds]+$") && !(z == "--" && a.IndexOf("--") == i)).ToList();
            int want = del && !sq ? 1 : sq && !del && sets.Count == 1 ? 1 : 2;
            if (sets.Count == 0) { Err(c, "usage: tr 'a-z' 'A-Z'  ·  tr -d '\\r'  ·  tr -s ' '  ·  tr -cd '0-9'"); return 2; }
            if (sets.Count > 2 || (sets.Count > want && del && !sq)) { Err(c, "tr: extra operand '" + sets[want] + "' - " + (del && !sq ? "-d takes one set" : "tr takes two sets at most") + "; tr reads only what's piped in (cat file | tr ...)"); return 2; }   /* hunters11 L-9: an extra set isn't a file */
            string s1 = TrSet(sets[0]), s2 = sets.Count > 1 ? TrSet(sets[1]) : null;
            Func<char, bool> inS1 = x => (s1.IndexOf(x) >= 0) != comp;
            if (NoInput(c)) return 1;
            string t = c.Stdin; var sb = new StringBuilder(); char last = '\0'; bool lastSq = false;
            foreach (char x in t)
            {
                char o = x; bool member = inS1(x);
                if (del && member) continue;
                if (!del && member && s2 != null && s2.Length > 0) o = comp ? s2[s2.Length - 1] : s2[Math.Min(s1.IndexOf(x), s2.Length - 1)];
                bool sqMember = sq && (del ? (s2 != null && s2.IndexOf(o) >= 0) : s2 != null ? s2.IndexOf(o) >= 0 : inS1(o));
                if (sqMember && lastSq && o == last) continue;
                sb.Append(o); last = o; lastSq = sqMember;
            }
            O(c, sb.ToString(), ShFg); return 0;
        }
        // #27 #66: each expression compiled once; basic regular expressions unless -E; addresses timed out like the rest; -i edits
        // the file itself (its encoding and line endings kept, written whole, then swapped in)
        // hunt-5: commands split on ';' and new lines the way sed does - never inside s/../../ or /re/ (a ';' there is text)
        static IEnumerable<string> SedSplit(string prog)
        {
            var sb = new StringBuilder(); int i = 0;
            Func<char, bool> delimited = d => { while (i < prog.Length) { char ch = prog[i]; sb.Append(ch); i++; if (ch == '\\' && i < prog.Length) { sb.Append(prog[i]); i++; continue; } if (ch == d) return true; } return false; };
            while (i < prog.Length)
            {
                char ch = prog[i];
                if (ch == ';' || ch == '\n') { yield return sb.ToString(); sb.Clear(); i++; continue; }
                if (ch == 's' && Regex.IsMatch(sb.ToString().Trim(), @"^((\d+|\$|/(?:[^/\\]|\\.)*/I?)(,(\d+|\$|/(?:[^/\\]|\\.)*/I?))?)?\s*!?$") && i + 1 < prog.Length) { char d = prog[i + 1]; sb.Append(ch).Append(d); i += 2; delimited(d); delimited(d); continue; }
                if (ch == '/' && (sb.ToString().Trim() == "" || sb.ToString().TrimEnd().EndsWith(",", StringComparison.Ordinal))) { sb.Append(ch); i++; delimited('/'); continue; }   /* an address pattern, first or after the comma */
                sb.Append(ch); i++;
            }
            if (sb.Length > 0) yield return sb.ToString();
        }
        // one address: N, $ or /re/ (with I) - its length, and the line number it names (0 = a pattern, -1 = the last line)
        static Func<string, int, int, bool> SedAddr(string s, int at, bool ere, out int len, out int num, out string err)
        {
            len = 0; num = 0; err = null;
            var m = Regex.Match(s.Substring(at), @"^(?:(\d+)|(\$)|/((?:[^/\\]|\\.)*)/(I?))");
            if (!m.Success || m.Length == 0) return null;
            len = m.Length;
            if (m.Groups[1].Success) { int v; if (!int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out v) || v < 1) { err = "line numbers start at 1"; return null; } num = v; return (x, n, tot) => n == v; }
            if (m.Groups[2].Success) { num = -1; return (x, n, tot) => n == tot; }
            if (m.Groups[3].Value == "") { err = "an empty // (the last pattern again) isn't here - write the pattern out"; return null; }
            Regex rx; try { rx = new Regex(ReToNet(m.Groups[3].Value.Replace("\\/", "/"), ere, true), m.Groups[4].Value == "I" ? RegexOptions.IgnoreCase : RegexOptions.None, TimeSpan.FromSeconds(2)); }
            catch (ArgumentException) { err = m.Groups[3].Value + ": not a pattern"; return null; }
            return (x, n, tot) => rx.IsMatch(x);
        }
        static Func<string, int, int, bool> SedRange(ref string pr, bool ere, out string err)
        {
            int l1, n1; var a1 = SedAddr(pr, 0, ere, out l1, out n1, out err); if (err != null) return null;
            if (a1 == null) return (x, n, tot) => true;
            string rest = pr.Substring(l1);
            if (!rest.StartsWith(",", StringComparison.Ordinal)) { pr = rest.TrimStart(); return a1; }
            int l2, n2; var a2 = SedAddr(rest, 1, ere, out l2, out n2, out err); if (err != null) return null;
            if (a2 == null) { err = "a range needs an end after the comma (2,5 or 2,/re/ or 2,$)"; return null; }
            pr = rest.Substring(1 + l2).TrimStart();
            bool on = false; int endNum = n2;
            return (x, n, tot) =>
            {
                if (n == 1) on = false;   /* a new file */
                if (!on)
                {
                    if (!a1(x, n, tot)) return false;
                    int end = endNum == -1 ? tot : endNum;
                    on = endNum == 0 || end > n;   /* a pattern end is looked for from the next line; a number at or before here: this line only */
                    return true;
                }
                if (endNum == 0) { if (a2(x, n, tot)) on = false; return true; }
                int e2 = endNum == -1 ? tot : endNum; if (n >= e2) on = false; return n <= e2;
            };
        }
        int Sed(List<string> a, ShCtx c)
        {
            var progs = new List<string>(); var files = new List<string>(); bool quiet = false, ere = false, inPlace = false; string backup = null;
            for (int i = 0; i < a.Count; i++) { string w = a[i]; if (w == "--quiet" || w == "--silent") w = "-n"; else if (w == "--regexp-extended") w = "-E"; else if (w == "--in-place") w = "-i"; else if (w == "-s" || w == "--separate" || w == "-u" || w == "--") continue; if ((w == "-e" || w == "--expression") && i + 1 < a.Count) { progs.Add(a[++i]); continue; } if (w.StartsWith("--expression=", StringComparison.Ordinal)) { progs.Add(w.Substring(13)); continue; } if (Regex.IsMatch(w, "^-[nEri]+$")) { quiet |= w.Contains("n"); ere |= w.Contains("E") || w.Contains("r"); inPlace |= w.Contains("i"); continue; } var bk = Regex.Match(w, @"^-([nEr]*)i([.~_\-A-Za-z0-9]{1,12})$"); if (bk.Success) { quiet |= bk.Groups[1].Value.Contains("n"); ere |= bk.Groups[1].Value.Contains("E") || bk.Groups[1].Value.Contains("r"); inPlace = true; backup = bk.Groups[2].Value; continue; }   /* hunters11 L-6: -i.bak keeps a copy */ if (w.Length > 1 && w[0] == '-') { Err(c, "sed: " + w + ": not an option sed here knows (-n -E -r -e -i -i.bak)"); return 2; } if (progs.Count == 0) progs.Add(w); else files.Add(w); }
            if (progs.Count == 0) { Err(c, "usage: sed 's/old/new/g' [file]   ·   sed -n '2,5p'   ·   sed '/re/d'   ·   sed -i 's/a/b/' file"); return 2; }
            var steps = new List<Func<string, int, int, string>>();   /* (line, number, total) -> the line, null = deleted, "\u0000p" in front = print it too, "\u0000q" = the last one */ int quitAt = -1, quitCode = 0;
            foreach (var pr0 in progs.SelectMany(z => SedSplit(z)).Select(z => z.Trim()).Where(z => z != ""))
            {
                string pr = pr0;
                // an address in front of the command - N, $, /re/ (I), or a range of two: 2,5  2,/re/  /a/,/b/  /a/,$ (hunters11 L-6).
                // GNU's way: from the first line the start matches through the first later line the end matches; a number at or
                // before the start line makes it that one line
                string aerr; var inAddr = SedRange(ref pr, ere, out aerr);
                if (aerr != null) { Err(c, "sed: " + aerr); return 2; }
                if (pr.StartsWith("!", StringComparison.Ordinal)) { var was = inAddr; pr = pr.TrimStart('!', ' '); inAddr = (x, n, tot) => !was(x, n, tot); }   /* 2!d: every line but that one */
                var sm = Regex.Match(pr, @"^s(.)((?:\\.|(?!\1).)*)\1((?:\\.|(?!\1).)*)\1([gipI0-9]*)$");   /* 20 Dec: a \ pair is one escaped char - s/\\/x/ was read wrong */
                if (sm.Success)
                {
                    string sep = sm.Groups[1].Value, flags = sm.Groups[4].Value, pat = sm.Groups[2].Value.Replace("\\" + sep, sep);
                    if (pat == "") { Err(c, "sed: an empty pattern (the last one again) isn't here - write the pattern out"); return 2; }
                    Regex rx; try { rx = new Regex(ReToNet(pat, ere, true), flags.IndexOf('i') >= 0 || flags.IndexOf('I') >= 0 ? RegexOptions.IgnoreCase : RegexOptions.None, TimeSpan.FromSeconds(2)); } catch (ArgumentException) { Err(c, "sed: " + pat + ": not a pattern"); return 2; }
                    string rep = SedRep(sm.Groups[3].Value.Replace("\\" + sep, sep));   /* 19 Dec (T110-3): read left to right, as GNU sed does */
                    foreach (Match gm in Regex.Matches(rep, @"(?<!\$)(?:\$\$)*\$\{(\d)\}")) if (int.Parse(gm.Groups[1].Value, CultureInfo.InvariantCulture) >= rx.GetGroupNumbers().Length) { Err(c, "sed: \\" + gm.Groups[1].Value + " in the replacement, but the pattern has no group " + gm.Groups[1].Value); return 2; }
                    bool g = flags.Contains("g"), p = flags.Contains("p"); int nth = 0; string nd = Regex.Match(flags, @"\d+").Value;
                    if (nd != "" && (!int.TryParse(nd, out nth) || nth < 1)) { Err(c, "sed: s///" + nd + ": the number picks which match - 1 or more, and not that big"); return 2; }   /* hunters17 shell L12: as GNU sed (0 is refused) */
                    var only = inAddr; steps.Add((x, n, tot) => { if (!only(x, n, tot)) return x; string y; if (nth > 1) { int k = 0; y = rx.Replace(x, m => ++k == nth || (g && k > nth) ? m.Result(rep) : m.Value); if (k < nth) return x; } else y = rx.Replace(x, rep, g ? -1 : 1); return p && (y != x || (nth < 2 && rx.IsMatch(x))) ? "\u0000p" + y : y; });   /* 2g: the second and every one after */
                    continue;
                }
                var qm = Regex.Match(pr, @"^([qQ])\s*(\d{0,3})$");   /* 22 Dec: 2q, /re/q, q5 - stop here (q prints this line, Q doesn't) */
                if (qm.Success) { bool cap = qm.Groups[1].Value == "Q"; int qc = qm.Groups[2].Value == "" ? 0 : int.Parse(qm.Groups[2].Value, CultureInfo.InvariantCulture) & 255; var only = inAddr; steps.Add((x, n, tot) => { if (!only(x, n, tot)) return x; quitAt = n; quitCode = qc; return cap ? null : "\u0000q" + x; }); continue; }
                if (pr == "d" || pr == "p") { bool del = pr == "d"; var only = inAddr; steps.Add((x, n, tot) => only(x, n, tot) ? (del ? null : "\u0000p" + x) : x); continue; }
                Err(c, "sed: this sed knows s/old/new/[g i p N], d, p and q, after an address N, $, /re/ or a range of two (2,/re/) - not '" + pr0 + "'"); return 2;
            }
            if (inPlace && files.Count == 0) { Err(c, "sed -i: which file?"); return 2; }
            foreach (var target in inPlace ? files : new List<string> { null })
            {
                // RG-1: sed -i reads the file the way it will write it back (its own encoding, BOM, CRLF) - an ANSI é stays é
                TextShape shape = null; IEnumerable<string> l;
                if (target != null)
                {
                    string rp = Real(Abs(target)); if (rp == null || !File.Exists(rp)) { Err(c, "sed -i: " + target + ": not a file on a disk"); return 1; }
                    shape = new TextShape(); try { l = SplitLines(ReadShaped(rp, shape)); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "sed -i: " + target + ": " + e.Message); return 1; }
                }
                else { l = InStream(files, c); if (l == null) return 1; }   /* 17 Dec: line by line, any size ($ is known one line ahead) */
                var outp = new StringBuilder(); long written = 0;
                try
                {
                    using (var en = l.GetEnumerator())
                    {
                        bool more = en.MoveNext(); int n = 0;
                        while (more)
                        {
                            string x = en.Current; more = en.MoveNext(); n++; int tot = more ? int.MaxValue : n; bool print = false;
                            foreach (var st in steps) { x = st(x, n, tot); if (x == null) break; if (x.StartsWith("\u0000p", StringComparison.Ordinal)) { print = true; x = x.Substring(2); } else if (x.StartsWith("\u0000q", StringComparison.Ordinal)) { x = x.Substring(2); break; } }
                            if (x == null) { if (quitAt == n) break; continue; }
                            if (!quiet) outp.Append(x).Append('\n'); if (print) outp.Append(x).Append('\n');
                            if (quitAt == n) break;
                            if (written + outp.Length > ShMaxCap) throw new ShTooBig();
                            if (target == null && outp.Length > 65536) { written += outp.Length; O(c, outp.ToString(), ShFg); outp.Clear(); }
                        }
                    }
                }
                catch (RegexMatchTimeoutException) { Err(c, "sed: the pattern took too long - stopped"); return 2; }
                if (target == null) { O(c, outp.ToString(), ShFg); continue; }
                string r = Real(Abs(target)); if (!Writable(r, target, "sed -i", c)) return 1;
                if (backup != null) { string bp = Real(Abs(target + backup)); if (bp == null || !Writable(bp, target + backup, "sed -i", c)) return 1; try { File.Copy(r, bp, true); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "sed -i: " + target + backup + ": " + e.Message); return 1; } }
                try { WriteShaped(r, outp.ToString(), shape); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "sed -i: " + target + ": " + e.Message); return 1; }
            }
            return quitCode;
        }
        int Xargs(List<string> a, ShCtx c)
        {
            // 29 Nov: GNU's options before the command - -n N / -nN, -I {} (one run per input line, {} replaced), -i, -0, -d X, -t, -r
            int per = 0; string repl = null, delim = null; bool trace = false, noRun = false;
            while (a.Count > 0 && a[0].Length > 1 && a[0].StartsWith("-", StringComparison.Ordinal))
            {
                string o = a[0]; string v = null;
                if ((o == "-n" || o == "-I" || o == "-d" || o == "-P") && a.Count > 1) { v = a[1]; a.RemoveRange(0, 2); }
                else if (o.Length > 2 && (o.StartsWith("-n", StringComparison.Ordinal) || o.StartsWith("-P", StringComparison.Ordinal) || o.StartsWith("-I", StringComparison.Ordinal) || o.StartsWith("-d", StringComparison.Ordinal))) { v = o.Substring(2); o = o.Substring(0, 2); a.RemoveAt(0); }
                else if (o == "-i" || o == "-0" || o == "--null" || o == "-t" || o == "--verbose" || o == "-r" || o == "--no-run-if-empty") { if (o == "-r" || o == "--no-run-if-empty") noRun = true; a.RemoveAt(0); }
                else break;
                if (o == "-n") { if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out per) || per < 1) { Err(c, "xargs: -n needs a number"); return 2; } }
                else if (o == "-P") { }   /* how many at once: here one after another (parallel runs several) */
                else if (o == "-I") repl = v; else if (o == "-i") repl = "{}"; else if (o == "-d") delim = v == "\\n" ? "\n" : v; else if (o == "-0" || o == "--null") delim = "\0"; else if (o == "-t" || o == "--verbose") trace = true;
            }
            // round 6 D2-21: GNU's input rules - "a b" and 'a b' are one item, \ escapes the next character
            var items = new List<string>(); { var cur = new StringBuilder(); bool have = false; char q = '\0'; string inp = c.Stdin ?? "";
              for (int i = 0; i < inp.Length; i++) { char ch = inp[i];
                if (q != '\0') { if (ch == q) q = '\0'; else cur.Append(ch); continue; }
                if (ch == '"' || ch == '\'') { q = ch; have = true; continue; }
                if (ch == '\\' && i + 1 < inp.Length) { cur.Append(inp[++i]); have = true; continue; }
                if (char.IsWhiteSpace(ch)) { if (have) { items.Add(cur.ToString()); cur.Clear(); have = false; } continue; }
                cur.Append(ch); have = true; }
              if (q != '\0' && repl == null && delim == null) { Err(c, "xargs: unmatched " + (q == '"' ? "double" : "single") + " quote"); return 1; }   /* 19 Dec (T70-4): with -I, -d or -0 the input is whole lines/pieces - a quote is just a character there */
              if (have) items.Add(cur.ToString()); }
            // -I and -d read whole lines (or pieces between the delimiter), not blank-separated words
            if (repl != null || delim != null) items = (c.Stdin ?? "").Split(new[] { delim ?? "\n" }, StringSplitOptions.None).Select(z => z.TrimEnd('\r')).Where(z => z != "").ToList();
            // QA 29 Nov: no input runs the command once with nothing after it, as GNU - unless -r (or -I, which needs an item)
            if (items.Count == 0 && (noRun || repl != null)) return 0;
            var cmd = a.Count == 0 ? new List<string> { "echo" } : a; int worst = 0;
            if (repl != null) per = 1;
            foreach (var chunk in items.Count == 0 ? new[] { items } : per > 0 ? items.Select((v, i) => new { v, i }).GroupBy(z => z.i / per).Select(g => g.Select(z => z.v).ToList()) : new[] { items })
            {
                if (c.Job.Cancel) return 130;
                var line = repl != null ? string.Join(" ", cmd.Select(w => ShQuote(w.Replace(repl, chunk[0])))) : string.Join(" ", cmd.Concat(chunk).Select(ShQuote));
                if (trace) Err(c, line);
                int rc = (InSub(() => { try { return ShRunText(line, new ShCtx { Job = c.Job, Out = c.Out, Args = c.Args, Yes = c.Yes, Script = c.Script, Sub = true }); } catch (ShFlow fl) { if (fl.Kind == "exit") return fl.Code; throw; } })); worst = rc == 0 ? worst : rc == 255 ? 124 : rc >= 126 ? Math.Max(worst, rc) : Math.Max(worst, 123);   /* round 6: GNU's 123 for a failed command; hunt-5: the command runs in its own copy - echo /data | xargs cd moves nothing */
            }
            return worst;
        }
        // #70: wrapped at 76 like GNU (-w 0: one line)
        int B64(List<string> a, ShCtx c)
        {
            bool dec = a.Contains("-d") || a.Contains("--decode"); int wrap = 76; int wi = a.IndexOf("-w"); if (wi >= 0 && wi + 1 < a.Count) int.TryParse(a[wi + 1], out wrap);
            { var wm = a.Select(z => Regex.Match(z, @"^(?:-w|--wrap=)(\d+)$")).FirstOrDefault(m => m.Success); if (wm != null) int.TryParse(wm.Groups[1].Value, out wrap); }   /* Hunt3: base64 -w0 (one line) - the joined form was ignored and it wrapped at 76 */
            var f = a.Where((z, i) => !z.StartsWith("-", StringComparison.Ordinal) && !(i > 0 && a[i - 1] == "-w")).FirstOrDefault();
            byte[] data;
            if (f != null && f != "-") { string r = Real(Abs(f)); if (r == null || !File.Exists(r)) { Err(c, "base64: " + f + ": no such file"); return 1; } if (new FileInfo(r).Length > 20 * 1048576) { Err(c, "base64: over 20 MB"); return 1; } data = File.ReadAllBytes(r); }
            else data = Encoding.UTF8.GetBytes(c.Stdin ?? "");
            if (!dec) { string s = Convert.ToBase64String(data); if (wrap > 0) { var sb = new StringBuilder(); for (int i = 0; i < s.Length; i += wrap) sb.Append(s, i, Math.Min(wrap, s.Length - i)).Append('\n'); O(c, sb.ToString(), ShFg); } else OL(c, s); return 0; }
            try { O(c, Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Replace(Encoding.UTF8.GetString(data), @"\s", ""))), ShFg); return 0; }
            catch (FormatException) { Err(c, "base64: that isn't base64"); return 1; }
        }
        // #11: -c really checks - every listed file is hashed and compared, OK / FAILED each, exit 1 if any failed
        int HashSum(string cmd, List<string> a, ShCtx c)
        {
            Func<System.Security.Cryptography.HashAlgorithm> mk = () => cmd == "md5sum" ? (System.Security.Cryptography.HashAlgorithm)System.Security.Cryptography.MD5.Create() : cmd == "sha1sum" ? (System.Security.Cryptography.HashAlgorithm)System.Security.Cryptography.SHA1.Create() : cmd == "sha512sum" ? (System.Security.Cryptography.HashAlgorithm)System.Security.Cryptography.SHA512.Create() : System.Security.Cryptography.SHA256.Create();
            Func<string, string> ofFile0 = r => { using (var h = mk()) using (var fs = new FileStream(r, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) return BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "").ToLowerInvariant(); };
            Func<string, string> ofFile = r => { try { return ofFile0(r); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } };   /* 20 Dec: a file another program holds locked is "can't read", not the end of the command */
            var files = Files(a); bool check = Flags(a).Contains('c') || a.Contains("--check"), quiet = a.Contains("--quiet");
            if (check)
            {
                /* 19 Dec (T70-2): every sums file named is checked, not only the first (an unreadable one fails the run) */
                int bad = 0, missing = 0, ok = 0, unread = 0;
                var srcs = files.Count == 0 ? new List<string> { "-" } : files;
                foreach (var src in srcs)
                {
                string sums = src == "-" ? c.Stdin ?? "" : ReadAll(src, c); if (sums == null) { unread++; continue; }
                string baseDir = src == "-" ? "" : (src.Contains("/") ? src.Substring(0, src.LastIndexOf('/') + 1) : "");
                foreach (var line in SplitLines(sums).Where(z => z.Trim() != ""))
                {
                    var m = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{32,128})\s+\*?(.+)$"); if (!m.Success) { Err(c, cmd + ": a line that isn't 'hash  name': " + line); bad++; continue; }
                    string name = m.Groups[2].Value.Trim(), r = Real(Abs(name.StartsWith("/", StringComparison.Ordinal) ? name : baseDir + name));
                    if (r == null || !File.Exists(r)) { OL(c, name + ": FAILED open or read", ShRed); missing++; continue; }
                    string got = ofFile(r); if (got == null) { OL(c, name + ": FAILED open or read", ShRed); missing++; continue; }
                    bool same = string.Equals(got, m.Groups[1].Value, StringComparison.OrdinalIgnoreCase);
                    if (same) { ok++; if (!quiet) OL(c, name + ": OK", ShGreen); } else { bad++; OL(c, name + ": FAILED", ShRed); }
                }
                }
                if (bad > 0) Err(c, cmd + ": WARNING: " + bad + " computed checksum" + (bad == 1 ? " did" : "s did") + " NOT match");
                if (missing > 0) Err(c, cmd + ": WARNING: " + missing + " listed file" + (missing == 1 ? "" : "s") + " could not be read");
                if (ok + bad + missing == 0) { Err(c, cmd + ": no checksum lines found"); return 1; }
                if (unread > 0) return 1;
                return bad + missing > 0 ? 1 : 0;
            }
            if (files.Count == 0 || (files.Count == 1 && files[0] == "-")) { using (var h = mk()) OL(c, BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(c.Stdin ?? ""))).Replace("-", "").ToLowerInvariant() + "  -"); return 0; }
            int ex = 0;
            foreach (var f in files) { string r = Real(Abs(f)); if (r == null || !File.Exists(r)) { Err(c, cmd + ": " + f + ": no such file"); ex = 1; continue; } string hv = ofFile(r); if (hv == null) { Err(c, cmd + ": " + f + ": can't read it (another program has it open?)"); ex = 1; continue; } OL(c, hv + "  " + f); }
            return ex;
        }
    }
}
