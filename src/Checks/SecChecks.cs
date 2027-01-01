// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // Security checkup: defensive only. It reads this PC's settings and looks at YOUR network and YOUR sites.
    // It never tries a password, never exploits anything, never scans beyond your own router. Every fix is a
    // hand-off: a click opens the Windows screen where you change it yourself. No admin needed for any check.
    // A row: { level, title, value, advice, evidence, action } - level 0 good, 1 worth a look, 2 risky, 3 can't tell / info.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1861", Justification = "result rows and small lists, built once per check")]
    static class Security
    {
        public sealed class Check { public string Id, Group, Title; public Func<Monitor, List<string>, List<string[]>> Run; }
        // 19 Dec (T10-3): where each answer came from - the checks that ask the network themselves are "measured", the rest
        // are what Windows (its settings, registry, WMI, files) said
        static readonly HashSet<string> Asked = new HashSet<string>(StringComparer.Ordinal) { "DHCP server", "Router UPnP", "Router admin page", "Router old services" };
        static string[] R(int lv, string title, string val, string adv, string fix) { return new[] { lv.ToString(CultureInfo.InvariantCulture), title, val, adv, Asked.Contains(title) ? "m" : "w", fix == null ? "" : "fix:" + fix }; }
        static List<string[]> One(int lv, string title, string val, string adv, string fix) { return new List<string[]> { R(lv, title, val, adv, fix) }; }
        static string I(long n) { return n.ToString(CultureInfo.InvariantCulture); }

        static object Reg(RegistryHive hive, string path, string name)
        {
            try { using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)) using (var k = b.OpenSubKey(path)) return k != null ? k.GetValue(name) : null; }
            catch (System.Security.SecurityException) { return null; } catch (UnauthorizedAccessException) { return null; } catch (IOException) { return null; }
        }
        static int RegInt(RegistryHive h, string p, string n, int def) { var v = Reg(h, p, n); try { return v == null ? def : Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch (FormatException) { return def; } catch (InvalidCastException) { return def; } catch (OverflowException) { return def; } }
        static bool KeyExists(string path) { try { using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var k = b.OpenSubKey(path)) return k != null; } catch (System.Security.SecurityException) { return false; } }
        const RegistryHive LM = RegistryHive.LocalMachine, CU = RegistryHive.CurrentUser;
        /* 19 Dec (T141-1): one place says whether another firewall is registered and on - null when Security Center couldn't be read */
        public static string OtherFirewallOn()
        {
            var third = Wmi(@"root\SecurityCenter2", "SELECT displayName, productState FROM FirewallProduct");
            if (third == null) return null;
            return string.Join(", ", third.Where(x => ((Convert.ToInt64(x["productState"] ?? 0, CultureInfo.InvariantCulture) >> 12) & 0xF) == 1).Select(x => x["displayName"]));
        }
        // 22 Dec (numbers): why the last question on this thread got no answer - "Windows doesn't say" was also our own 10 seconds running out
        const int WmiSec = 10; [ThreadStatic] static bool wmiLate;
        static string NoAnswer(string otherwise) { return NoAnswer(wmiLate, otherwise); }
        internal static string NoAnswer(bool late, string otherwise) { return late ? "Windows didn't answer within " + WmiSec + " seconds" : otherwise; }
        // 26 Dec: three checks ask the same question within a second or two: asked once, the answer shared for 20 seconds
        static readonly Dictionary<string, KeyValuePair<long, List<Dictionary<string, object>>>> wmiKept = new Dictionary<string, KeyValuePair<long, List<Dictionary<string, object>>>>(StringComparer.Ordinal);
        static List<Dictionary<string, object>> Wmi(string scope, string query)
        {
            string key = scope + "|" + query; KeyValuePair<long, List<Dictionary<string, object>>> had; long now = Clock.Mono.Ticks;
            lock (wmiKept) { if (wmiKept.TryGetValue(key, out had) && now - had.Key < (Share ? 20 : 3) * TimeSpan.TicksPerSecond   /* a check someone presses never gets an answer from before they changed something */) { wmiLate = false; return had.Value; } if (wmiKept.Count > 8) wmiKept.Clear(); }
            var l = WmiAsk(scope, query); if (l != null) lock (wmiKept) wmiKept[key] = new KeyValuePair<long, List<Dictionary<string, object>>>(Clock.Mono.Ticks, l);
            return l;
        }
        static List<Dictionary<string, object>> WmiAsk(string scope, string query)
        {
            var l = new List<Dictionary<string, object>>(); wmiLate = false; var took = Stopwatch.StartNew();
            try
            {
                var bz = Busy.Asking(); try {
                using (var s = new System.Management.ManagementObjectSearcher(new System.Management.ManagementScope(scope, new System.Management.ConnectionOptions { Timeout = TimeSpan.FromSeconds(WmiSec) }), new System.Management.ObjectQuery(query))) { s.Options.Timeout = TimeSpan.FromSeconds(WmiSec); foreach (System.Management.ManagementBaseObject o in s.Get()) using (o) { var d = new Dictionary<string, object>(); foreach (var p in o.Properties) d[p.Name] = p.Value; l.Add(d); } }   /* review: a connect timeout too - a stuck WMI never holds PC Care on "Checking..." */
                } finally { bz.End(); }
            }
            catch (System.Management.ManagementException e) { wmiLate = e.ErrorCode == System.Management.ManagementStatus.Timedout || took.Elapsed.TotalSeconds >= WmiSec - 0.5; return null; } catch (UnauthorizedAccessException) { return null; } catch (System.Runtime.InteropServices.COMException) { wmiLate = took.Elapsed.TotalSeconds >= WmiSec - 0.5; return null; }
            return l;
        }
        internal static string Run(string exe, string args, int ms)
        {
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.Default, WorkingDirectory = Environment.SystemDirectory };   /* 19 Dec (T7-2): never the launch folder; stderr drained too */
                var bz = Busy.Begin(Busy.Label(psi.FileName, args)); try { using (var p = Process.Start(psi)) { Job.Add(p); var t = Job.Drain(p.StandardOutput, Job.MaxOutput); Job.Drain(p.StandardError, 64 * 1024); if (!p.WaitForExit(ms)) { try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } try { p.WaitForExit(3000); } catch (InvalidOperationException) { } return null; } return t.Wait(10000) ? t.Result : null; } } finally { bz.End(); }   /* hang hunt 13 Dec: the output gets 10 s after the exit, the helper shows in the footer, a killed one is reaped */
            }
            catch (System.ComponentModel.Win32Exception) { return null; } catch (InvalidOperationException) { return null; }
        }
        static bool TcpOpen(IPAddress a, int port, int ms)
        {
            using (var c = new TcpClient(a.AddressFamily)) { try { return c.ConnectAsync(a, port).Wait(ms) && c.Connected; } catch (AggregateException) { return false; } }
        }
        static IPAddress Gateway(Monitor m) { string g; lock (m.L) g = m.Gateway; IPAddress a; return IPAddress.TryParse((g ?? "").Trim(), out a) ? a : null; }
        static bool Company(Monitor m) { return Lab.Company(m); }

        // ================================================================== THIS PC
        static List<string[]> Antivirus(Monitor m, List<string> s)
        {
            var av = Wmi(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
            if (av == null) return One(3, "Antivirus", NoAnswer("Windows doesn't say here (Security Center isn't on servers)"), "", "windowsdefender://threat");
            if (av.Count == 0) return One(2, "Antivirus", "none registered", "Turn on Microsoft Defender Antivirus in Windows Security.", "windowsdefender://threat");
            var rows = new List<string[]>();
            bool anyOn = av.Any(a => ((Convert.ToInt64(a["productState"] ?? 0, CultureInfo.InvariantCulture) >> 12) & 0xF) == 1);   /* review 1.1.6 P3 #14 */
            foreach (var a in av)
            {
                long st = Convert.ToInt64(a["productState"] ?? 0, CultureInfo.InvariantCulture); bool on = ((st >> 12) & 0xF) == 1, fresh = ((st >> 4) & 0xF) == 0;
                rows.Add(R(!on ? (anyOn ? 3 : 2) : !fresh ? 1 : 0, "Antivirus", a["displayName"] + (on ? " · on" : " · off") + (fresh ? " · up to date" : " · OUT OF DATE"), !on && anyOn ? "Off because another antivirus is on - that's normal." : !on ? "No antivirus is reported as on. Turn on real-time protection in Windows Security." : !fresh ? "Update it in Windows Security (or your antivirus)." : "", "windowsdefender://threat"));
            }
            return rows;
        }
        /* 19 Dec (T144-1, T144-2): the network types Windows Firewall is off for - policy first, then its own value; one reader for every page */
        public static List<string> FirewallOff()
        {
            const string b = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\", pb = @"SOFTWARE\Policies\Microsoft\WindowsFirewall\";
            var off = new List<string>();
            if (RegInt(LM, @"SYSTEM\CurrentControlSet\Services\MpsSvc", "Start", 2) == 4) return new List<string> { "work (domain)", "private", "public" };   /* T150-1: the firewall service turned off - every profile is off whatever it says */
            foreach (var p in new[] { new[] { "DomainProfile", "work (domain)" }, new[] { "StandardProfile", "private" }, new[] { "PublicProfile", "public" } })
            {
                int pol = RegInt(LM, pb + p[0], "EnableFirewall", -1), own = RegInt(LM, b + p[0], "EnableFirewall", -1);
                if ((pol >= 0 ? pol : own) == 0) off.Add(p[1]);
            }
            return off;
        }
        static List<string[]> Firewall(Monitor m, List<string> s)
        {
            const string b = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\", pb = @"SOFTWARE\Policies\Microsoft\WindowsFirewall\";
            var off = FirewallOff();
            int known = 0; foreach (var p2 in new[] { "DomainProfile", "StandardProfile", "PublicProfile" }) if (RegInt(LM, pb + p2, "EnableFirewall", -1) >= 0 || RegInt(LM, b + p2, "EnableFirewall", -1) >= 0) known++;
            if (known == 0) return One(3, "Firewall", "Windows didn't say (the firewall settings couldn't be read here)", "Windows Security › Firewall & network protection shows it.", "windowsdefender://network");
            string other = OtherFirewallOn(); bool thirdUnread = other == null; if (other == null) other = "";   /* registered AND on */
            if (off.Count == 0) return One(0, "Firewall", "Windows Firewall on for every network type", "", "windowsdefender://network");
            if (thirdUnread) return One(3, "Firewall", "Windows Firewall OFF for " + string.Join(", ", off) + " networks · couldn't tell if another firewall is on", "Windows Security › Firewall & network protection shows which firewall is in charge.", "windowsdefender://network");   /* 19 Dec (T138-1): an unread Security Center isn't "no other firewall" */
            return One(other != "" ? 3 : off.Contains("public") ? 2 : 1, "Firewall", "Windows Firewall OFF for " + string.Join(", ", off) + " networks" + (other != "" ? " · " + other + " is on instead" : ""), other != "" ? "Another firewall is in charge - fine if it's on." : "Turn it back on in Windows Security › Firewall & network protection.", "windowsdefender://network");
        }
        static List<string[]> BitLocker(Monitor m, List<string> s)
        {
            int v = -1;
            try
            {
                var t = Type.GetTypeFromProgID("Shell.Application"); object sh = Activator.CreateInstance(t);
                object ns = t.InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { Path.GetPathRoot(Environment.SystemDirectory) }, CultureInfo.InvariantCulture);
                object self = ns.GetType().InvokeMember("Self", System.Reflection.BindingFlags.GetProperty, null, ns, null, CultureInfo.InvariantCulture);
                object p = self.GetType().InvokeMember("ExtendedProperty", System.Reflection.BindingFlags.InvokeMethod, null, self, new object[] { "System.Volume.BitLockerProtection" }, CultureInfo.InvariantCulture);
                if (p != null) v = Convert.ToInt32(p, CultureInfo.InvariantCulture);
            }
            catch (Exception e) { if (!(e is System.Runtime.InteropServices.COMException || e is System.Reflection.TargetInvocationException || e is ArgumentException || e is NullReferenceException || e is FormatException || e is InvalidCastException || e is MissingMethodException || e is NotImplementedException)) throw; }
            string drive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
            // System.Volume.BitLockerProtection: 1 on, 2 off, 3 encrypting, 4 decrypting, 5 suspended, 6 on (locked), 8 waiting for activation
            if (v == 1 || v == 3 || v == 6) return One(0, "Drive encryption", "BitLocker on for " + drive + (v == 3 ? " (encrypting now)" : ""), "", null);
            if (v == 5 || v == 8) return One(1, "Drive encryption", "BitLocker " + (v == 5 ? "SUSPENDED" : "waiting for activation") + " for " + drive, "The drive is encrypted but the key isn't protected right now - anyone who has the PC can read it. Resume protection in Control Panel › BitLocker.", "ms-settings:deviceencryption");
            if (v == 2 || v == 4) return One(1, "Drive encryption", "BitLocker OFF for " + drive, "A lost or stolen PC gives away everything on it. Home editions may have Device encryption instead (Settings › Privacy & security).", "ms-settings:deviceencryption");
            return One(3, "Drive encryption", "Windows doesn't say for " + drive, "Settings › Privacy & security › Device encryption, or BitLocker in Control Panel.", "ms-settings:deviceencryption");
        }
        static List<string[]> SecureBoot(Monitor m, List<string> s)
        {
            int v = RegInt(LM, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", -1);
            return v == 1 ? One(0, "Secure Boot", "on", "", null) : v == 0 ? One(1, "Secure Boot", "off", "Secure Boot stops tampered start-up code. It's turned on in the PC's firmware (UEFI) settings - ask IT on a company PC.", null) : One(3, "Secure Boot", "not supported, or an older BIOS start-up", "", null);
        }
        static List<string[]> Uac(Monitor m, List<string> s)
        {
            const string p = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
            int lua = RegInt(LM, p, "EnableLUA", 1), cp = RegInt(LM, p, "ConsentPromptBehaviorAdmin", 5), sd = RegInt(LM, p, "PromptOnSecureDesktop", 1);
            if (lua == 0) return One(2, "User Account Control", "OFF", "Every program runs with full rights without asking. Turn it back on.", "UserAccountControlSettings.exe");
            if (cp == 0) return One(2, "User Account Control", "never asks (elevates silently)", "Programs can take admin rights without you seeing it.", "UserAccountControlSettings.exe");
            return One(sd == 0 ? 1 : 0, "User Account Control", sd == 0 ? "on, but the prompt isn't on the secure desktop" : "on", sd == 0 ? "Other programs could click the prompt for you; the default (dimmed screen) is safer." : "", "UserAccountControlSettings.exe");
        }
        // the newest installed update's date (shared with "Is this PC secure?"), MinValue when Windows doesn't say
        internal static DateTime LastHotfix() { bool late; return LastHotfix(out late); }
        static readonly object fixLock = new object(); static DateTime fixKept; static long fixAt;
        internal static DateTime LastHotfix(out bool late)
        {
            /* a 4-second question, asked by three checks: one answer serves a background run (15 min) or one pressed Checkup (1 min) */
            lock (fixLock) if (fixAt != 0 && Clock.Mono.Ticks - fixAt < (Share ? 15 : 1) * TimeSpan.TicksPerMinute) { late = false; return fixKept; }
            var hf = Wmi(@"root\cimv2", "SELECT InstalledOn FROM Win32_QuickFixEngineering"); late = hf == null && wmiLate;
            DateTime last = DateTime.MinValue;
            if (hf != null) foreach (var h in hf) { DateTime d; var t = Convert.ToString(h["InstalledOn"], CultureInfo.InvariantCulture); if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || DateTime.TryParse(t, CultureInfo.CurrentCulture, DateTimeStyles.None, out d))   /* WMI writes M/d/yyyy whatever the PC's language (Get-HotFix's known trap) - so invariant first */ if (d > last && d <= DateTime.Now.AddDays(1)) last = d; }
            if (last != DateTime.MinValue) lock (fixLock) { fixKept = last; fixAt = Clock.Mono.Ticks; }
            return last;
        }
        static List<string[]> Updates(Monitor m, List<string> s)
        {
            bool late; DateTime last = LastHotfix(out late);
            bool pending = KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") || KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            return UpdatesSay(last, DateTime.Now, pending, late);
        }
        internal static List<string[]> UpdatesSay(DateTime last, DateTime now, bool pending, bool late)
        {
            int days = last == DateTime.MinValue ? -1 : PcMore.DaysAgo(last, now);
            /* 1 Jan 2027: the same rule as "Is this PC secure?" - fixes come on the second Tuesday, so 37 days since the last one can be right on time */
            int lv = 3; if (days >= 0) { int.TryParse(PcSecure.PatchRow(now, last, new List<PcSecure.Kev>(), false)[0], out lv); if (lv == 3) lv = 0; } if (pending && lv == 0) lv = 1;
            return One(lv, "Windows Update", (days < 0 ? "last update unknown - " + NoAnswer(late, "Windows didn't say") : "last update installed " + PcMore.DaysText(last, now) + " (" + last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ")") + (pending ? " · RESTART NEEDED to finish updating" : ""), lv >= 1 ? "Security fixes come every month; a restart is what actually installs them." : "", "ms-settings:windowsupdate");
        }
        // end of security fixes, from Microsoft's lifecycle pages as of this release: build -> { name, Home/Pro end, Enterprise/Education end }
        static readonly string[][] Life = {
            new[] { "19045", "Windows 10 22H2", "2025-10-14", "2025-10-14" }, new[] { "22000", "Windows 11 21H2", "2023-10-10", "2024-10-08" }, new[] { "22621", "Windows 11 22H2", "2024-10-08", "2025-10-14" },
            new[] { "22631", "Windows 11 23H2", "2025-11-11", "2026-11-10" }, new[] { "26100", "Windows 11 24H2", "2026-10-13", "2027-10-12" }, new[] { "26200", "Windows 11 25H2", "2027-10-12", "2028-10-10" },
            new[] { "26300", "Windows 11 26H2", "2028-10-10", "2029-10-09" }, new[] { "28000", "Windows 11 26H1", "2028-03-14", "2029-03-13" } };   /* 21 Dec: Microsoft's Windows 11 release information page, updated 12 Dec 2026 */
        public static List<string[]> Version(Monitor m, List<string> s)
        {
            const string p = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string build = Convert.ToString(Reg(LM, p, "CurrentBuild"), CultureInfo.InvariantCulture) ?? "", ed = Convert.ToString(Reg(LM, p, "EditionID"), CultureInfo.InvariantCulture) ?? "", dv = Convert.ToString(Reg(LM, p, "DisplayVersion"), CultureInfo.InvariantCulture) ?? "";
            return VersionVerdict(build, ed, dv, DateTime.Today);
        }
        public static List<string[]> VersionVerdict(string build, string edition, string dv, DateTime today)
        {
            bool ent = Regex.IsMatch(edition ?? "", "^(Enterprise|Education|IoTEnterprise)", RegexOptions.IgnoreCase)   /* EditionID: "ProfessionalEducation" (Pro Education) follows Home/Pro dates */, ltsc = (edition ?? "").IndexOf("LTSC", StringComparison.OrdinalIgnoreCase) >= 0 || (edition ?? "").EndsWith("S", StringComparison.Ordinal) && ent;
            var row = Life.FirstOrDefault(r => r[0] == build);
            if (Regex.IsMatch(edition ?? "", "^Server", RegexOptions.IgnoreCase)) return One(3, "Windows version", "Windows Server build " + build, "Server editions have their own, longer support dates.", "ms-settings:windowsupdate");   /* 22 Dec: Server 2025 shares build 26100 with Windows 11 24H2 and was called out of support */
            if (ltsc) return One(3, "Windows version", "Windows LTSC build " + build, "Long-term servicing editions have their own, longer support dates.", "ms-settings:windowsupdate");
            if (row == null)
            {
                int b; if (!int.TryParse(build, out b)) b = 0;
                if (b > 26300) return One(3, "Windows version", "build " + build + " - newer than this release knows", "Its support dates aren't built in yet - Windows Update › Windows release information shows them.", "ms-settings:windowsupdate");
                return One(b > 0 && b < 19045 ? 2 : 3, "Windows version", (b > 0 ? "build " + build : "unknown build") + (dv != "" ? " (" + dv + ")" : ""), b > 0 && b < 19045 ? "No longer gets security fixes - update to a supported version." : "", "ms-settings:windowsupdate");
            }
            var end = DateTime.Parse(ent ? row[3] : row[2], CultureInfo.InvariantCulture); int left = (int)(end - today).TotalDays;
            return One(left < 0 ? 2 : left < 90 ? 1 : 0, "Windows version", row[1] + (ent ? " (Enterprise / Education)" : "") + (left < 0 ? " · security fixes ENDED " + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : " · fixes until " + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                left < 0 ? (row[1].StartsWith("Windows 10", StringComparison.Ordinal) ? "Upgrade to Windows 11, or enrol in Extended Security Updates if you have them." : "Update to the newest Windows 11 version in Windows Update.") : left < 90 ? "Plan the feature update before then." : "", "ms-settings:windowsupdate");
        }
        static List<string[]> Smb1(Monitor m, List<string> s)
        {
            int cl = RegInt(LM, @"SYSTEM\CurrentControlSet\Services\mrxsmb10", "Start", -1), sv = RegInt(LM, @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "SMB1", -1);
            bool client = cl >= 0 && cl != 4, server = sv == 1;
            if (!client && !server) return One(0, "SMBv1 (WannaCry's protocol)", "off", "", null);
            return One(2, "SMBv1 (WannaCry's protocol)", "ON" + (client ? " (client)" : "") + (server ? " (server)" : ""), "SMBv1 is 30 years old and was how WannaCry spread. Turn off \"SMB 1.0/CIFS File Sharing Support\" unless an old NAS or printer needs it.", "optionalfeatures.exe");
        }
        static List<string[]> SmbSign(Monitor m, List<string> s)
        {
            int build; int.TryParse(Convert.ToString(Reg(LM, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild"), CultureInfo.InvariantCulture), out build);
            int def = build >= 26100 ? 1 : 0;   /* hunters17: Windows 11 24H2 requires signing when nothing is set - an absent value isn't "off" there */
            int c = RegInt(LM, @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters", "RequireSecuritySignature", def), v = RegInt(LM, @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "RequireSecuritySignature", def);
            return One(c == 1 ? 0 : 3, "SMB signing", (c == 1 ? "required when this PC opens shares" : "not required when this PC opens shares") + (v == 1 ? " · required for its own shares" : ""), c == 1 ? "" : "Signing stops someone on the network from changing file-share traffic. Windows 11 24H2 requires it by default; on older PCs it's set by policy (IT).", null);
        }
        static List<string[]> Rdp(Monitor m, List<string> s)
        {
            int deny = RegInt(LM, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections", 1), nla = RegInt(LM, @"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp", "UserAuthentication", 1);
            if (deny == 1) return One(0, "Remote Desktop", "off", "", "ms-settings:remotedesktop");
            return One(nla == 1 ? (Company(m) ? 3 : 1) : 2, "Remote Desktop", "ON" + (nla == 1 ? " · sign-in required first (NLA)" : " · WITHOUT network-level sign-in"), nla == 1 ? (Company(m) ? "Usually set by IT on company PCs." : "Fine if you use it - turn it off if you don't; RDP is a favourite target.") : "Without NLA anyone can reach the Windows sign-in screen over the network. Turn on \"Require devices to use Network Level Authentication\".", "ms-settings:remotedesktop");
        }
        static List<string[]> RemoteAssist(Monitor m, List<string> s)
        {
            int v = RegInt(LM, @"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0);
            return One(v == 1 ? 3 : 0, "Remote Assistance", v == 1 ? "invitations allowed" : "off", v == 1 ? "Only matters if someone gets an invitation file from you. Off if you never use it." : "", "SystemPropertiesRemote.exe");
        }
        static List<string[]> NameServices(Monitor m, List<string> s)
        {
            bool llmnr = RegInt(LM, @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", 1) != 0, mdns = RegInt(LM, @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters", "EnableMDNS", 1) != 0;
            // bug-hunt L-31: every connected adapter, not just the main one - NetBIOS on any of them answers
            bool nb = false; int nbO = 2; NetworkInterface[] nics; bool nicsUnread = false; try { nics = AdeeboMeter.Nics.All(); } catch (NetworkInformationException) { nics = new NetworkInterface[0]; nicsUnread = true; }
            foreach (var nic in nics.Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback && x.NetworkInterfaceType != NetworkInterfaceType.Tunnel))
            { int o = RegInt(LM, @"SYSTEM\CurrentControlSet\Services\NetBT\Parameters\Interfaces\Tcpip_" + nic.Id, "NetbiosOptions", 0); if (o != 2) { nb = true; if (nbO != 1) nbO = o; } }   /* 0: the DHCP server decides */
            var on = new List<string>(); if (llmnr) on.Add("LLMNR"); if (nb) on.Add(nbO == 0 ? "NetBIOS (as the DHCP server says - usually on)" : "NetBIOS"); if (mdns) on.Add("mDNS");
            if (nicsUnread && on.Count == 0) return One(3, "Name broadcasts", "LLMNR and mDNS off; NetBIOS couldn't be checked (Windows didn't list the adapters)", "", null);   /* 19 Dec (T127-3) */
            return One(on.Count == 0 ? 0 : 3, "Name broadcasts", on.Count == 0 ? "LLMNR, NetBIOS and mDNS all off" : string.Join(", ", on) + " on · this PC answers to \"" + Environment.MachineName + "\" on the local network", on.Count == 0 ? "" : "Handy at home; on public Wi-Fi an attacker can answer these name questions falsely and catch sign-in attempts. Companies often turn LLMNR and NetBIOS off by policy.", "ncpa.cpl");
        }
        static List<string[]> Wpad(Monitor m, List<string> s)
        {
            /* 19 Dec (T147-3): with ProxySettingsPerUser = 0 (policy) the PC-wide settings apply, not yours */
            bool perMachine = RegInt(LM, @"SOFTWARE\Policies\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxySettingsPerUser", 1) == 0;
            var v = Reg(perMachine ? LM : CU, @"Software\Microsoft\Windows\CurrentVersion\Internet Settings\Connections", "DefaultConnectionSettings") as byte[];
            bool auto = v != null && v.Length > 8 && (v[8] & 0x08) != 0;
            return One(auto ? 3 : 0, "Automatic proxy detection (WPAD)", auto ? "on - Windows looks for a proxy script on every network" : "off", auto ? "On company networks this is how the proxy is found. On public Wi-Fi a false WPAD answer could route your web traffic through someone else - turn it off if you're not on a company network." : "", "ms-settings:network-proxy");
        }
        static readonly int[] WinPorts = { 135, 139, 445, 5040, 5357, 7680, 2869, 5353, 5355 };
        static readonly Dictionary<int, string> Servers = new Dictionary<int, string> { { 21, "FTP" }, { 22, "SSH" }, { 23, "Telnet" }, { 80, "web" }, { 443, "web" }, { 3389, "Remote Desktop" }, { 5985, "WinRM" }, { 5986, "WinRM" }, { 5900, "VNC" }, { 3306, "MySQL" }, { 1433, "SQL Server" }, { 8080, "web" }, { 8443, "web" }, { 5432, "PostgreSQL" }, { 6379, "Redis" }, { 27017, "MongoDB" } };
        static List<string[]> OpenPorts(Monitor m, List<string> s)
        {
            IPEndPoint[] ls; try { ls = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(); } catch (NetworkInformationException) { return One(3, "Open to the network", "Windows didn't say", "", null); }
            var open = ls.Where(e => !IPAddress.IsLoopback(e.Address) && !WinPorts.Contains(e.Port) && e.Port < 49152).Select(e => e.Port).Distinct().OrderBy(p => p).ToList();
            if (open.Count == 0) return One(0, "Open to the network", "nothing beyond Windows' own file sharing and services", "", null);
            var named = open.Select(p => { string n; return Servers.TryGetValue(p, out n) ? p + " (" + n + ")" : I(p); }).ToList();
            bool server = open.Any(p => Servers.ContainsKey(p));
            return One(server ? 1 : 3, "Open to the network (TCP)", string.Join(", ", named.Take(20)) + (open.Count > 20 ? " …" : ""), (server ? "A server runs on this PC and listens on every network. " : "") + "The firewall may still block it from outside - Toolbox › What's listening shows which program each one is.", "windowsdefender://network");
        }
        static readonly string[] Interceptors = { "fiddler", "charles", "mitmproxy", "burp", "portswigger", "zscaler", "netskope", "fortinet", "fortigate", "palo alto", "blue coat", "bluecoat", "sophos", "kaspersky", "avast", "avg ", "eset", "bitdefender", "cisco umbrella", "forcepoint", "websense", "superfish" };
        static List<string[]> Roots(Monitor m, List<string> s)
        {
            var mine = new List<X509Certificate2>(); var lm = new HashSet<string>(); var lmHits = new List<string>(); var lmOwn = new List<string>(); bool listRead = true;
            try   /* bug-hunt L-29: the user-store certificates are let go however this ends */
            {
                try
                {
                    using (var st = new X509Store(StoreName.Root, StoreLocation.LocalMachine)) { st.Open(OpenFlags.ReadOnly); foreach (var c in st.Certificates) { lm.Add(c.Thumbprint); if (Interceptors.Any(n => c.Subject.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)) lmHits.Add(c.GetNameInfo(X509NameType.SimpleName, false)); else if (c.NotAfter > DateTime.Now) { bool rd; if (!Inspection.PublicRoot(c, out rd)) lmOwn.Add(Draw.Trunc(c.GetNameInfo(X509NameType.SimpleName, false), 50)); listRead &= rd; } c.Dispose(); } }
                    using (var st = new X509Store(StoreName.Root, StoreLocation.CurrentUser)) { st.Open(OpenFlags.ReadOnly); foreach (var c in st.Certificates) mine.Add(c); }
                }
                catch (System.Security.Cryptography.CryptographicException) { return One(3, "Trusted root certificates", "couldn't read the stores", "", "certmgr.msc"); }
                var extra = mine.Where(c => !lm.Contains(c.Thumbprint)).ToList();
                var hits = extra.Where(c => Interceptors.Any(n => c.Subject.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                // 1 Jan 2027: a root for everyone that isn't on Windows' own list is named, whatever it's called (told by its fingerprint)
            var own = extra.Count == 0 || lmOwn.Count > 0 ? RootsOwn(Lab.Company(m), lmOwn, listRead, lmHits, extra.Select(c => c.GetNameInfo(X509NameType.SimpleName, false)).ToList()) : null; if (own != null) return own;
            // a traffic-reading root in the machine store is there for every user (an antivirus, a company proxy, or something worse)
                if (extra.Count == 0 && lmHits.Count > 0)
                {
                    return One(Lab.Company(m) ? 3 : 1, "Trusted root certificates", "for everyone on this PC: " + string.Join("; ", lmHits.Distinct().Take(5)), "It belongs to a tool that can read your encrypted web traffic (an antivirus web shield, a company proxy or a debugging tool). Expected if your company or your antivirus put it there; otherwise remove it in certlm.msc.", "certlm.msc");
                }
                /* 19 Dec (T127-1): a traffic-reading root for everyone is still named when a user root is there too */
                if (extra.Count > 0 && lmHits.Count > 0 && hits.Count == 0)
                    return One(Lab.Company(m) ? 3 : 1, "Trusted root certificates", "for everyone on this PC: " + string.Join("; ", lmHits.Distinct().Take(5)) + " · and " + extra.Count + " added just for you: " + string.Join("; ", extra.Take(3).Select(c => c.GetNameInfo(X509NameType.SimpleName, false))), "One belongs to a tool that can read your encrypted web traffic (an antivirus web shield, a company proxy). Fine if you know it; otherwise remove it in certmgr.", "certmgr.msc");
                var res = extra.Count == 0 ? One(0, "Trusted root certificates", "no extra roots, and none from tools that read encrypted traffic", "", "certmgr.msc")
                    : One(hits.Count > 0 ? 1 : 3, "Trusted root certificates", extra.Count + " added just for you: " + string.Join("; ", extra.Take(5).Select(c => c.GetNameInfo(X509NameType.SimpleName, false))), hits.Count > 0 ? "One belongs to a tool that reads your encrypted web traffic (a debugging proxy or an antivirus's web shield). Fine if you installed it on purpose; otherwise remove it in certmgr." : "Added roots let whoever owns them make certificates your PC trusts. Remove any you don't recognise.", "certmgr.msc");
                return res;
            }
            finally { foreach (var c in mine) c.Dispose(); }
        }
        internal static List<string[]> RootsOwn(bool company, List<string> own, bool listRead, List<string> tools, List<string> yours)
        {
            if (own.Count == 0) return null;
            string more = (tools.Count > 0 ? " · and from tools that can read encrypted traffic: " + string.Join("; ", tools.Distinct().Take(3)) : "") + (yours.Count > 0 ? " · and " + yours.Count + " added just for you: " + string.Join("; ", yours.Take(3)) : "");
            string names = string.Join("; ", own.Distinct().Take(5)) + (own.Distinct().Count() > 5 ? " ..." : "");
            if (!listRead) return One(3, "Trusted root certificates", "couldn't compare with Windows' own list (it isn't on this PC yet) - not in AdeeboMeter's list: " + names + more, "Roots you know are fine. Remove any you don't recognise in certlm.msc.", "certlm.msc");
            return One(company ? 3 : 1, "Trusted root certificates", "for everyone on this PC, not one of Windows' own: " + names + more, company ? "Your company's own root looks like this - expected. Ask IT if you want to be sure." : "Whoever owns such a root can make certificates this PC trusts. An antivirus, an e-signature program, a PC maker's tool, a developer tool or a company puts one there. If you don't know it, find out what installed it, or remove it in certlm.msc.", "certlm.msc");
        }
        static readonly string[] BigSites = { "microsoft.com", "windowsupdate.com", "office.com", "office365.com", "live.com", "google.com", "googleapis.com", "apple.com", "amazon.com", "paypal.com", "facebook.com", "github.com", "bank" };
        static List<string[]> Hosts(Monitor m, List<string> s)
        {
            string f = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts"); string[] lines;
            try { lines = File.ReadLines(f).Take(500001).ToArray(); }   /* 19 Dec (T101-1): the whole file is judged (up to 500,000 lines) - a redirect appended after a big block list counts */ catch (IOException) { return One(3, "Hosts file", "couldn't read it", "", null); } catch (UnauthorizedAccessException) { return One(3, "Hosts file", "couldn't read it", "", null); }
            return HostsSay(lines, lines.Length > 500000);
        }
        // names whose sign-in page is worth faking, and the ones Windows Update needs
        static readonly string[] MoneySites = { "microsoftonline.com", "icloud.com", "outlook.com", "gmail.com", "chase.com", "td.com", "rbc.com", "cibc.com", "bmo.com", "citi.com", "hsbc.com", "wellsfargo.com", "capitalone.com", "americanexpress.com", "interac.ca" };
        static readonly string[] UpdateSites = { "windowsupdate.com", "update.microsoft.com", "delivery.mp.microsoft.com", "windowsupdate.microsoft.com" };
        static bool Under(string h, IEnumerable<string> sites) { return sites.Any(b => h.Equals(b, StringComparison.OrdinalIgnoreCase) || h.EndsWith("." + b, StringComparison.OrdinalIgnoreCase)); }
        static bool BigName(string h, bool outside)
        {
            return Under(h, BigSites.Where(b => b != "bank")) || Under(h, MoneySites) || Regex.IsMatch(h, @"(^|\.)bank|bank\.", RegexOptions.IgnoreCase) || outside && Regex.IsMatch(h, @"^(login|signin|accounts?|auth|sso|secure|online)\.", RegexOptions.IgnoreCase);
        }
        // a name only a home or company network has: nas, printer.local, host.docker.internal - giving those an address is what the file is for
        static bool OwnName(string h) { return h.IndexOf('.') < 0 || Regex.IsMatch(h, @"\.(local|localdomain|localhost|lan|home|internal|corp|intranet|private|test|example|invalid|arpa)$", RegexOptions.IgnoreCase); }
        // 1 Jan 2027: every public name sent elsewhere is listed, not only the big ones; a blocked update name is said too
        internal static List<string[]> HostsSay(string[] lines, bool cut)
        {
            var redirect = new List<string>(); var other = new List<string>(); var noUpdate = new List<string>(); int blocked = 0, own = 0;
            foreach (var l in lines)
            {
                int hash = l.IndexOf('#'); var t = (hash >= 0 ? l.Substring(0, hash) : l).Trim(); if (t == "") continue; var p = t.Split((char[])null, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 2) continue;
                bool sink = p[0] == "0.0.0.0" || p[0].StartsWith("127.", StringComparison.Ordinal) || p[0] == "::1" || p[0] == "::";
                IPAddress to; if (!IPAddress.TryParse(p[0], out to)) continue; bool outside = AdeeboMeter.Watch.IsPublic(p[0]);
                foreach (var h in p.Skip(1)) { if (sink) { blocked++; if (Under(h, UpdateSites)) noUpdate.Add(h); } else if (BigName(h, outside)) redirect.Add(h + " -> " + p[0]); else if (OwnName(h)) own++; else other.Add(h + " -> " + p[0]); }
            }
            if (redirect.Count == 0 && other.Count == 0 && noUpdate.Count == 0 && cut) return One(3, "Hosts file", "nothing big redirected in the first 500,000 lines - the rest wasn't read", "A hosts file this long is unusual; open it in Notepad and look at the end.", null);
            if (redirect.Count > 0) return One(2, "Hosts file", "sends " + string.Join(", ", redirect.Take(5)) + " elsewhere", "Malware does this to fake sign-in pages or block updates. Unless you added it for testing, remove those lines (Notepad as administrator).", null);
            if (noUpdate.Count > 0) return One(1, "Hosts file", "blocks Windows Update: " + string.Join(", ", noUpdate.Distinct().Take(3)) + " point" + (noUpdate.Distinct().Count() == 1 ? "s" : "") + " at nothing", "Some blocking lists do this, and so does malware. This PC may get no Windows updates until those lines are removed (Notepad as administrator).", null);
            if (other.Count > 0) return One(1, "Hosts file", "sends " + other.Count + " name" + (other.Count == 1 ? "" : "s") + " to an address of its own: " + string.Join(", ", other.Take(5)) + (other.Count > 5 ? " ..." : ""), "Fine if you, a developer tool or your company added " + (other.Count == 1 ? "it" : "them") + ". If you don't know " + (other.Count == 1 ? "it" : "them") + ", remove those lines (Notepad as administrator).", null);
            return One(0, "Hosts file", blocked > 0 ? blocked + " names blocked (pointed at nothing), nothing redirected" : own > 0 ? own + " name" + (own == 1 ? "" : "s") + " for your own network, nothing else redirected" : "clean", blocked > 0 ? "Blocking lists (ad blockers) do this - fine if you added it." : "", null);
        }
        static List<string[]> Proxy(Monitor m, List<string> s)
        {
            const string p = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
            bool machine = RegInt(LM, @"SOFTWARE\Policies\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxySettingsPerUser", 1) == 0;   /* one proxy for the whole machine */
            var hv = machine ? LM : CU; string pp = machine ? @"SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings" : p;
            int en = RegInt(hv, pp, "ProxyEnable", 0); string srv = Convert.ToString(Reg(hv, pp, "ProxyServer"), CultureInfo.InvariantCulture) ?? "", pac = Convert.ToString(Reg(hv, pp, "AutoConfigURL"), CultureInfo.InvariantCulture) ?? "";
            bool policy = Reg(LM, @"SOFTWARE\Policies\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxySettingsPerUser") != null || Reg(CU, @"Software\Policies\Microsoft\Internet Explorer\Control Panel", "Proxy") != null;
            if (en == 0 && pac == "") return One(0, "Proxy", "none - straight to the internet", "", "ms-settings:network-proxy");
            string what = (en != 0 ? "proxy " + srv : "") + (pac != "" ? (en != 0 ? " · " : "") + "script " + pac : "");
            bool local = Regex.IsMatch(srv + " " + pac, @"\b127\.[0-9]+\.[0-9]+\.[0-9]+|localhost|\[::1\]");
            return One(policy || Company(m) ? 3 : local ? 1 : 1, "Proxy", what, policy || Company(m) ? "Set by your company - expected." : local ? "A program on this PC sees your web traffic first (a debugging tool, an antivirus, or adware). Fine if you know which." : "Your web traffic goes through this server. If you didn't set it, remove it.", "ms-settings:network-proxy");
        }
        static List<string[]> Startup(Monitor m, List<string> s)
        {
            var items = new List<Tuple<string, string>>(); var offSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   /* switched off in Task Manager */
            // the 64-bit Run keys, and LM's 32-bit one (WOW6432Node) where 32-bit programs register themselves
            foreach (var hv in new[] { Tuple.Create(CU, RegistryView.Registry64), Tuple.Create(LM, RegistryView.Registry64), Tuple.Create(LM, RegistryView.Registry32) } /* HKCU isn't split for 32-bit apps: one view, or every entry counts twice */)
                foreach (var sub in new[] { "Run", "RunOnce" })   /* hunters17: RunOnce starts things too */
                try { using (var b = RegistryKey.OpenBaseKey(hv.Item1, hv.Item2)) using (var k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\" + sub)) if (k != null) foreach (var n in k.GetValueNames()) { items.Add(Tuple.Create(n, Convert.ToString(k.GetValue(n), CultureInfo.InvariantCulture) ?? "")); if (HwSpecs.Disabled(hv.Item1 == CU ? Registry.CurrentUser : Registry.LocalMachine, hv.Item1 == LM && hv.Item2 == RegistryView.Registry32 ? "Run32" : "Run", n)) offSet.Add(n); } }
                catch (System.Security.SecurityException) { }
            foreach (var d in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) })
                try { if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d).Where(f => !f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))) { items.Add(Tuple.Create(Path.GetFileName(f), f)); if (HwSpecs.Disabled(d == Environment.GetFolderPath(Environment.SpecialFolder.Startup) ? Registry.CurrentUser : Registry.LocalMachine, "StartupFolder", Path.GetFileName(f))) offSet.Add(Path.GetFileName(f)); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
            var unsigned = new List<string>(); int winOwn = 0;
            foreach (var it in items.Where(z => !offSet.Contains(z.Item1)))   /* R2-039: only what really starts - the unsigned tally included the switched-off ones */
            {
                string exe = StartExe(it.Item2); if (exe == null) continue;
                if (string.Equals(Path.GetFileName(exe), "AdeeboMeter.exe", StringComparison.OrdinalIgnoreCase)) continue;   /* this app: unsigned, and you chose to start it */
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows); if (win != "" && exe.StartsWith(win.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) { winOwn++; continue; }   /* Windows' own (catalog-signed, which this check can't read) */
                try { using (X509Certificate.CreateFromSignedFile(exe)) { } if (Signed.Name(exe) == "") unsigned.Add(it.Item1 + " (" + Path.GetFileName(exe) + ", its signature isn't valid)"); } catch (System.Security.Cryptography.CryptographicException) { unsigned.Add(it.Item1 + " (" + Path.GetFileName(exe) + ")"); }
            }
            var all = AdeeboMeter.Startup.List().Where(z => z.Name != "").ToList(); int off = all.Count(z => z.Off), on = all.Count - off;   /* QA-015: the same count as Start-up; RunOnce entries are checked above but start once, not every time */   /* R2-039: both counts from one list   // the tool run, 22 Nov: counted the ones switched off in Task Manager too (13 here, 15 there) - one count everywhere now */
            return One(unsigned.Count == 0 ? 0 : 1, "Programs that start with Windows", on + " start automatically (Store apps too)" + (off > 0 ? " (" + off + " more switched off in Task Manager)" : "") + (unsigned.Count > 0 ? " · " + unsigned.Count + " without a valid publisher's signature: " + string.Join(", ", unsigned.Take(5)) : " · the .exe programs outside the Windows folder are signed" + (winOwn > 0 ? " (" + winOwn + " in the Windows folder weren't checked - Windows signs those in a way this check can't read)" : ""))   /* bug-hunt ML-106 */, unsigned.Count > 0 ? "Unsigned isn't proof of harm (small tools often aren't signed), but malware usually isn't signed either. Turn off any you don't recognise in Startup apps." : "", "ms-settings:startupapps");
        }
        // the program a Run / Startup entry starts: "quoted path", C:\Program Files\app.exe unquoted (the longest
        // path ending in .exe that exists), or a bare name Windows finds on the PATH. null when it isn't an .exe here.
        internal static string StartExe(string cmd)
        {
            string c = Environment.ExpandEnvironmentVariables(cmd ?? "").Trim();
            var q = Regex.Match(c, "^\"([^\"]+)\""); if (q.Success) { string f = q.Groups[1].Value; return f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(f) ? f : null; }
            string best = null; int at = -1;
            while ((at = c.IndexOf(".exe", at + 1, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                int end = at + 4; if (end < c.Length && !char.IsWhiteSpace(c[end])) continue;
                string f = c.Substring(0, end); if (f.IndexOfAny(Path.GetInvalidPathChars()) >= 0) break;
                if (f.IndexOf('\\') < 0) { foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Concat(new[] { Environment.SystemDirectory })) { try { if (d.Trim() != "" && File.Exists(Path.Combine(d.Trim(), f))) { best = Path.Combine(d.Trim(), f); break; } } catch (ArgumentException) { } } if (best != null) break; continue; }
                if (File.Exists(f)) best = f;   /* keep going: a longer one ("C:\a b.exe c.exe") wins */
            }
            return best;
        }
        static List<string[]> Tasks(Monitor m, List<string> s)
        {
            var o = Run("schtasks.exe", "/query /fo csv /v", 25000);
            if (o == null) return One(3, "Scheduled tasks", "couldn't list them", "", "taskschd.msc");
            var bad = new List<string>(); int n = 0;
            foreach (var l in o.Split('\n'))
            {
                var c = Regex.Matches(l, "\"((?:[^\"]|\"\")*)\"").Cast<Match>().Select(x => x.Groups[1].Value.Replace("\"\"", "\"")).ToList(); if (c.Count < 9 || c[1] == "TaskName") continue; n++;   /* L-34: "" inside a field is one quote */
                if (c.Count > 11 && Regex.IsMatch(c[11], "^(Disabled|Deaktiviert|Désactivé|Desactivado|Disabilitato|Desabilitado|Uitgeschakeld|Wyłączone|Отключено|無効|已禁用|사용 안 함)", RegexOptions.IgnoreCase)) continue;   /* L-34: a disabled task doesn't run */
                string run = Environment.ExpandEnvironmentVariables(c[8]).ToLowerInvariant();   /* %TEMP%\x.exe is still Temp */
                if (Regex.IsMatch(run, @"\\(temp|downloads)\\|\\appdata\\roaming\\[^\\]+\.exe|\\users\\public\\|\\programdata\\[^\\]+\.(exe|bat|cmd|ps1|vbs|js)\b") && !bad.Contains(c[1])) bad.Add(c[1]);   /* hunters17: a program loose in ProgramData (any user can write there) too */
            }
            if (n == 0) return One(3, "Scheduled tasks", "couldn't list them - schtasks gave no task list", "", "taskschd.msc");   /* 19 Dec (T180-2): every Windows has tasks - none read means it failed, not "none suspicious" */
            return One(bad.Count == 0 ? 0 : 1, "Scheduled tasks", bad.Count == 0 ? "none run from Temp, Downloads or other folders anyone can write to" : bad.Count + " run from a folder anyone can write to: " + string.Join(", ", bad.Take(4)), bad.Count > 0 ? "A common trick to keep malware running. Check them in Task Scheduler; delete any you don't recognise." : "", "taskschd.msc");
        }
        static List<string[]> Lsa(Monitor m, List<string> s)
        {
            int ppl = RegInt(LM, @"SYSTEM\CurrentControlSet\Control\Lsa", "RunAsPPL", 0);
            var dg = Wmi(@"root\Microsoft\Windows\DeviceGuard", "SELECT SecurityServicesRunning FROM Win32_DeviceGuard");
            if ((dg == null || dg.Count == 0) && ppl < 1) return One(3, "Sign-in secrets protection", "LSA protection off · Credential Guard: " + NoAnswer("Windows doesn't say"), "", null);   /* 19 Dec (T135-1): unread isn't "off" */
            var arr = dg != null && dg.Count > 0 ? dg[0]["SecurityServicesRunning"] as Array : null;   /* WMI gives uint32[]; read any number type */
            var run = arr == null ? Array.Empty<int>() : arr.Cast<object>().Select(x => Convert.ToInt32(x, CultureInfo.InvariantCulture)).ToArray();
            bool cg = run.Contains(1);
            return One(ppl >= 1 || cg ? 0 : 1, "Sign-in secrets protection", (ppl >= 1 ? "LSA protection on" : "LSA protection off") + " · " + (cg ? "Credential Guard on" : "Credential Guard off"), ppl >= 1 || cg ? "" : "These stop password-stealing tools from reading sign-in secrets from memory. Windows Security › Device security › Core isolation (LSA protection).", "windowsdefender://devicesecurity");
        }
        static List<string[]> Hvci(Monitor m, List<string> s)
        {
            int v = RegInt(LM, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", -1);
            if (v == 1)
            {   /* 19 Dec (T147-1): switched on isn't running - Windows says which security services actually run (2 = memory integrity) */
                var dg = Wmi(@"root\Microsoft\Windows\DeviceGuard", "SELECT SecurityServicesRunning FROM Win32_DeviceGuard");
                var arr = dg != null && dg.Count > 0 ? dg[0]["SecurityServicesRunning"] as Array : null;
                if (arr != null && !arr.Cast<object>().Any(x => Convert.ToInt32(x, CultureInfo.InvariantCulture) == 2))
                    return One(1, "Memory integrity", "switched on, but not running yet", "Restart the PC; if it still isn't running, an old driver is blocking it - Windows Security › Device security › Core isolation lists it.", "windowsdefender://coreisolation");
            }
            if (v != 1)
            {   /* 21 Dec: switched on by policy or by Windows itself, this value is missing - what runs decides, not the value */
                var dg = Wmi(@"root\Microsoft\Windows\DeviceGuard", "SELECT SecurityServicesRunning FROM Win32_DeviceGuard");
                var arr = dg != null && dg.Count > 0 ? dg[0]["SecurityServicesRunning"] as Array : null;
                if (arr != null && arr.Cast<object>().Any(x => Convert.ToInt32(x, CultureInfo.InvariantCulture) == 2)) v = 1;
                if (arr == null && v < 0) return One(3, "Memory integrity", "not known - Windows didn't say", "Windows Security › Device security › Core isolation shows it.", "windowsdefender://devicesecurity");   /* 1 Jan 2027: no value and no answer isn't "off" */
            }
            return One(v == 1 ? 0 : 1, "Memory integrity", v == 1 ? "on" : "off", v == 1 ? "" : "Stops malicious drivers loading. Windows Security › Device security › Core isolation; an old driver can block it - Windows lists which.", "windowsdefender://devicesecurity");
        }
        // 20 Dec: tools a scanner looks for. Wireshark: an old one can be crashed by a bad packet (LiveCapture.WsSafe)
        static List<string[]> Wireshark(Monitor m, List<string> s)
        {
            string v = LiveCapture.WiresharkVersion; if (v == null) return One(0, "Wireshark", "not installed", "", null);
            return LiveCapture.WsOld(v) ? One(2, "Wireshark", v + " - out of date", "Wireshark's packet readers get crash fixes every few weeks; a bad packet on the network or in a file can crash an old one. Install the newest from wireshark.org.", "url:https://www.wireshark.org/download.html")
                : One(0, "Wireshark", v, "", null);
        }
        // Npcap installed without "Restrict Npcap driver's access to Administrators only" (CVE-2026-33921 is one installer that did
        // that): any program can record this PC's traffic and send raw packets. It's also how capture works without admin, so
        // fine on a home PC; Strict flags it (Harder)
        static List<string[]> NpcapAccess(Monitor m, List<string> s)
        {
            if (Reg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\npcap", "ImagePath") == null && !LiveCapture.Npcap) return One(0, "Packet capture driver (Npcap)", "not installed", "", null);
            int admin = RegInt(LM, @"SYSTEM\CurrentControlSet\Services\npcap\Parameters", "AdminOnly", 0);
            return admin == 1 ? One(0, "Packet capture driver (Npcap)", "administrators only", "", null)
                : One(0, "Packet capture driver (Npcap)", "open to every program on this PC", "Any program can record this PC's traffic and send raw packets. That's also what lets capture tools (AdeeboMeter's live capture too) work without admin. To close it, reinstall Npcap with \"Restrict Npcap driver's access to Administrators only\" ticked.", "url:https://npcap.com/#download");
        }
        static List<string[]> SmartScreen(Monitor m, List<string> s)
        {
            int pol = RegInt(LM, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", -1); string own = Convert.ToString(Reg(LM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled"), CultureInfo.InvariantCulture) ?? "";
            bool off = pol == 0 || (pol < 0 && own.Equals("Off", StringComparison.OrdinalIgnoreCase));
            return One(off ? 1 : 0, "SmartScreen", off ? "off for downloaded programs" : "on", off ? "SmartScreen warns before you run a program known to be bad or never seen before." : "", "windowsdefender://appbrowser");
        }
        static List<string[]> AutoPlay(Monitor m, List<string> s)
        {
            int dis = RegInt(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay", 0), nd = RegInt(LM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun", 0x91);
            bool off = dis == 1 || (nd & 0x04) != 0 && (nd & 0x10) != 0 && nd == 0xFF;
            return One(0, "AutoPlay", off ? "off" : "on - Windows offers what to do when a USB drive goes in", off ? "" : "Windows no longer runs programs from USB drives by itself; AutoPlay only asks. Turning it off removes the temptation.", "ms-settings:autoplay");
        }
        static List<string[]> AdminDaily(Monitor m, List<string> s)
        {
            int t = Native.ElevationType();
            bool admin; using (var id = WindowsIdentity.GetCurrent()) admin = t == 3 || t == 2 || new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            return One(admin ? (Company(m) ? 3 : 1) : 0, "Everyday account", admin ? "you sign in as an administrator" : "a standard account", admin ? "Malware you run by mistake gets admin rights after one click on Yes. A standard account for every day, and admin only when needed, is safer." : "", "netplwiz.exe");
        }
        // bug-hunt L-33: 90 seconds is "1.5 min", not "1 min"; under a minute stays in seconds
        static string Idle(int sec) { return sec < 60 ? sec + " s" : sec % 60 == 0 ? sec / 60 + " min" : (sec / 60.0).ToString("0.#", CultureInfo.CurrentCulture) + " min"; }
        static List<string[]> ScreenLock(Monitor m, List<string> s)
        {
            int pol = RegInt(LM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "InactivityTimeoutSecs", 0);
            int act = Convert.ToInt32(Convert.ToString(Reg(CU, @"Control Panel\Desktop", "ScreenSaveActive"), CultureInfo.InvariantCulture) == "1" ? 1 : 0), sec = Convert.ToString(Reg(CU, @"Control Panel\Desktop", "ScreenSaverIsSecure"), CultureInfo.InvariantCulture) == "1" ? 1 : 0;
            int to; if (!int.TryParse(Convert.ToString(Reg(CU, @"Control Panel\Desktop", "ScreenSaveTimeOut"), CultureInfo.InvariantCulture), out to)) to = 0;
            if (pol > 0) return One(pol <= 900 ? 0 : 1, "Screen lock", "locks after " + Idle(pol) + " idle (company policy)", "", "ms-settings:lockscreen");
            if (act == 1 && sec == 1 && to > 0) return One(to <= 900 ? 0 : 1, "Screen lock", "locks after " + Idle(to) + " idle", to > 900 ? "15 minutes or less is the usual advice." : "", "ms-settings:lockscreen");
            return One(3, "Screen lock", "no idle lock set here", "Windows may still lock on sleep (Settings › Accounts › Sign-in options › \"If you've been away\"). Win+L locks it when you walk away.", "ms-settings:signinoptions");
        }
        static List<string[]> OpenWifi(Monitor m, List<string> s)
        {
            // Windows' own profile store (XML, the same in every language) - netsh's labels are translated
            int profUnread; var prof = WlanApi.Profiles(out profUnread);
            if (prof == null) return One(3, "Saved Wi-Fi networks", "no Wi-Fi here, or Windows didn't list them", "", "ms-settings:network-wifisettings");
            var names = prof.Select(p => p.Item1).ToList();
            var open = prof.Where(p => p.Item2 && p.Item3).Select(p => p.Item1).ToList();
            return One(open.Count == 0 ? (profUnread > 0 ? 3 : 0) : 1, "Saved Wi-Fi networks", names.Count + " saved" + (open.Count > 0 ? " · " + open.Count + " OPEN and join by themselves: " + string.Join(", ", open.Take(5)) : profUnread > 0 ? " · none open among those read (" + profUnread + " couldn't be read)" : " · none open and auto-joining"), open.Count > 0 ? "Anyone can set up a hotspot with the same name and your PC will join it. Untick \"Connect automatically\" or forget them." : "", "ms-settings:network-wifisettings");
        }
        // ---------- 1.1.8 plan S1: the settings "Is this PC secure?" adds (no admin, nothing downloaded)
        static List<string[]> DefSig(Monitor m, List<string> s)
        {
            var st = Wmi(@"root\Microsoft\Windows\Defender", "SELECT AntivirusSignatureLastUpdated, AntivirusEnabled FROM MSFT_MpComputerStatus");
            DateTime at = DateTime.MinValue;
            // Defender switched off (another antivirus is in charge): its old definitions date isn't a risk - "doesn't show" instead of a red row
            if (st != null && st.Count > 0 && st[0]["AntivirusEnabled"] is bool && !(bool)st[0]["AntivirusEnabled"]) return DefVerdict(DateTime.MinValue, DateTime.Now);
            if (st != null && st.Count > 0 && st[0]["AntivirusSignatureLastUpdated"] != null) at = DefTime(Convert.ToString(st[0]["AntivirusSignatureLastUpdated"], CultureInfo.InvariantCulture));
            if (!(st != null && st.Count > 0 && st[0]["AntivirusEnabled"] is bool))
            {   /* 19 Dec (T141-2): Defender's own status unread - if another antivirus is on, Defender's old date isn't a risk */
                var av = Wmi(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
                if (av != null && av.Any(a => ((Convert.ToInt64(a["productState"] ?? 0, CultureInfo.InvariantCulture) >> 12) & 0xF) == 1 && Convert.ToString(a["displayName"], CultureInfo.InvariantCulture).IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0)) return DefVerdict(DateTime.MinValue, DateTime.Now);
            }
            if (at == DateTime.MinValue)
            {   /* the registry keeps the same time as a FILETIME */
                var b = Reg(LM, @"SOFTWARE\Microsoft\Windows Defender\Signature Updates", "SignaturesLastUpdated") as byte[];
                if (b != null && b.Length == 8) try { at = DateTime.FromFileTimeUtc(BitConverter.ToInt64(b, 0)).ToLocalTime(); } catch (ArgumentOutOfRangeException) { }
            }
            return DefVerdict(at, DateTime.Now);
        }
        internal static DateTime DefTime(string wmi)
        {   /* WMI CIM_DATETIME: 20261130081500.000000-300 */
            DateTime d; if (wmi != null && wmi.Length >= 14 && DateTime.TryParseExact(wmi.Substring(0, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return DateTime.MinValue;
        }
        internal static List<string[]> DefVerdict(DateTime at, DateTime now)
        {
            if (at == DateTime.MinValue) return One(3, "Defender definitions", "Windows doesn't show their age here (another antivirus, or it needs admin)", "", "windowsdefender://threat");
            int days = PcMore.DaysAgo(at, now);   /* days of the calendar: "today" is today */
            int lv = days > 7 ? 2 : days > 2 ? 1 : 0;
            return One(lv, "Defender definitions", days <= 0 ? "updated today" : days == 1 ? "updated yesterday" : "updated " + days + " days ago", lv == 0 ? "" : "Defender learns new threats several times a day. Windows Security › Virus & threat protection › Protection updates › Check for updates.", "windowsdefender://threat");
        }
        static List<string[]> UpdPause(Monitor m, List<string> s)
        {
            const string ux = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
            string until = Later(Convert.ToString(Reg(LM, ux, "PauseUpdatesExpiryTime") ?? "", CultureInfo.InvariantCulture), Convert.ToString(Reg(LM, ux, "PauseQualityUpdatesEndTime") ?? "", CultureInfo.InvariantCulture));
            int noAuto = RegInt(LM, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", 0);
            if (UpdateBreak.WuStart() == 4) return One(Company(m) ? 3 : 1, "Updates paused", "the Windows Update service is turned off - no updates arrive", Company(m) ? "Often IT's choice - they update the PC their own way." : "Something turned it off. Services › Windows Update › Startup type: Manual brings it back.", "ms-settings:windowsupdate");   /* 19 Dec (T156-1) */
            return PauseVerdict(until, noAuto == 1, DateTime.UtcNow);
        }
        // the later of two pause end times: an old, expired PauseUpdatesExpiryTime must not hide a security-update pause that is still on
        internal static string Later(string a, string b)
        {
            DateTime x, y; bool hx = DateTime.TryParse(a ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out x), hy = DateTime.TryParse(b ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out y);
            return !hx ? (hy ? b : "") : !hy || x >= y ? a : b;
        }
        internal static List<string[]> PauseVerdict(string until, bool noAuto, DateTime nowUtc)
        {
            if (noAuto) return One(1, "Updates paused", "automatic updates are turned off by a policy", "Fine on a managed work PC (IT installs them). At home, security fixes stop coming.", "ms-settings:windowsupdate");
            DateTime u;
            if (!string.IsNullOrEmpty(until) && DateTime.TryParse(until, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out u) && u > nowUtc)
                return One(1, "Updates paused", "paused until " + u.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Paused updates mean no security fixes either. Settings › Windows Update › Resume updates.", "ms-settings:windowsupdate");
            return One(0, "Updates paused", "no - updates come as usual", "", "ms-settings:windowsupdate");
        }
        static List<string[]> TlsOld(Monitor m, List<string> s)
        {
            return TlsOldSay(OldClient("TLS 1.0"), OldClient("TLS 1.1"), OldClient("SSL 3.0"), Build());
        }
        static int Build() { int b; return int.TryParse(Convert.ToString(Reg(LM, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild"), CultureInfo.InvariantCulture), out b) ? b : 0; }
        // Windows' setting for an old protocol, as a client: 1 turned on, 0 turned off, -1 nothing set (its own default)
        static int OldClient(string v)
        {
            string p = @"SYSTEM\CurrentControlSet\Control\SecurityProviders\SCHANNEL\Protocols\" + v + @"\Client"; int en = RegInt(LM, p, "Enabled", -1), off = RegInt(LM, p, "DisabledByDefault", -1);
            return en == 0 || (en < 0 && off > 0) ? 0 : en != -1 || off == 0 ? 1 : -1;
        }
        // Microsoft's own table (Protocols in TLS/SSL): TLS 1.0 and 1.1 are on for clients by default up to Windows 11 24H2;
        // later versions are to leave them off, so there only a setting is judged. SSL 3.0 is off by default everywhere this app runs.
        internal const int LastOldTlsBuild = 26100;
        internal static List<string[]> TlsOldSay(int t10, int t11, int s30, int build)
        {
            var on = new List<string>(); if (t10 == 1) on.Add("TLS 1.0"); if (t11 == 1) on.Add("TLS 1.1"); if (s30 == 1) on.Add("SSL 3.0");
            if (on.Count == 0 && (t10 < 0 || t11 < 0) && build > 0 && build <= LastOldTlsBuild) return One(3, "Old encryption (TLS 1.0/1.1)", "still allowed for older programs - this Windows version comes that way", "Browsers refuse it on their own. Nothing to do unless your company asks for it to be off.", null);
            return on.Count == 0 ? One(0, "Old encryption (TLS 1.0/1.1)", t10 == 0 && t11 == 0 ? "turned off" : "not turned on by any setting", "", null)
                : One(1, "Old encryption (TLS 1.0/1.1)", string.Join(", ", on) + " turned on by a setting", "Someone switched an old, breakable protocol back on (usually for an old device). Remove it if nothing needs it.", null);
        }
        static List<string[]> Guest(Monitor m, List<string> s)
        {
            var u = Wmi(@"root\cimv2", "SELECT SID, Disabled FROM Win32_UserAccount WHERE LocalAccount=True");
            if (u == null) return One(3, "Guest account", NoAnswer("Windows didn't say"), "", "netplwiz.exe");
            var g = u.FirstOrDefault(x => Convert.ToString(x["SID"], CultureInfo.InvariantCulture).EndsWith("-501", StringComparison.Ordinal));
            if (g == null) return One(0, "Guest account", "none", "", null);
            bool off = Convert.ToBoolean(g["Disabled"] ?? true, CultureInfo.InvariantCulture);
            return off ? One(0, "Guest account", "off", "", null) : One(2, "Guest account", "ON", "Anyone can sign in to this PC without a password. Turn it off in Computer Management › Local Users (or ask IT).", "netplwiz.exe");
        }
        static List<string[]> Ps2(Monitor m, List<string> s)
        {
            string v = Convert.ToString(Reg(LM, @"SOFTWARE\Microsoft\PowerShell\1\PowerShellEngine", "PowerShellVersion") ?? "", CultureInfo.InvariantCulture);
            return v.StartsWith("2.", StringComparison.Ordinal) ? One(1, "PowerShell 2.0", "installed", "The old PowerShell skips today's script logging and malware scanning - attackers use it for that. Turn it off: Windows Features › Windows PowerShell 2.0.", "optionalfeatures.exe")
                : One(0, "PowerShell 2.0", "not installed", "", null);
        }
        static List<string[]> PsPolicy(Monitor m, List<string> s)
        {
            string p = Convert.ToString(Reg(LM, @"SOFTWARE\Policies\Microsoft\Windows\PowerShell", "ExecutionPolicy") ?? Reg(CU, @"Software\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy") ?? Reg(LM, @"SOFTWARE\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy"), CultureInfo.InvariantCulture) ?? "Restricted (Windows' default)";
            bool loose = p.Equals("Unrestricted", StringComparison.OrdinalIgnoreCase) || p.Equals("Bypass", StringComparison.OrdinalIgnoreCase);
            return One(loose ? 1 : 0, "PowerShell script policy", p, loose ? "Any script runs without a warning. RemoteSigned is the common middle ground. (This policy is a seat belt, not a security wall.)" : "", null);
        }

        // ================================================================== YOUR NETWORK
        static List<string[]> WifiSec(Monitor m, List<string> s)
        {
            var o = Run("netsh.exe", "wlan show interfaces", 8000);
            // the label in any language Windows writes it in (LinkInfo knows the translations); the connected adapter's block only
            string v; var f = o == null ? null : LinkInfo.Fields(LinkInfo.ActiveBlock(o));
            if (f == null || !f.TryGetValue("Authentication", out v) || v.Trim() == "") return One(3, "This Wi-Fi's security", "not on Wi-Fi, or Windows doesn't show it", "", null);
            bool open = Regex.IsMatch(v, "^(Open|None|Ouvert|Ouvrir|Offen|Abierta|Abierto|Aperto|Aberto|Aberta|Open systeem|Otwarte|Открыт|オープン|开放|開放|개방|Açık|مفتوح)", RegexOptions.IgnoreCase), wep = v.IndexOf("WEP", StringComparison.OrdinalIgnoreCase) >= 0 || (f.ContainsKey("Cipher") && f["Cipher"].IndexOf("WEP", StringComparison.OrdinalIgnoreCase) >= 0), wpa3 = v.IndexOf("WPA3", StringComparison.OrdinalIgnoreCase) >= 0;
            if (v.IndexOf("OWE", StringComparison.OrdinalIgnoreCase) >= 0 || v.IndexOf("Enhanced Open", StringComparison.OrdinalIgnoreCase) >= 0) return One(0, "This Wi-Fi's security", v, "Enhanced Open (OWE): no password, but each device's traffic is encrypted.", null);   /* hunters17 NET-L9: not "old WPA" */
            return One(open || wep ? 2 : wpa3 ? 0 : (v.IndexOf("WPA2", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1), "This Wi-Fi's security", v, wep ? "WEP can be broken in minutes - change the router to WPA2 or WPA3." : open ? "An open network: anyone nearby can see unencrypted traffic. Websites with https are still private; use a VPN for the rest." : wpa3 ? "" : v.IndexOf("WPA2", StringComparison.OrdinalIgnoreCase) >= 0 ? "Good. WPA3 is better if your router and devices support it." : "Old WPA (TKIP) is weak - use WPA2 or WPA3.", "ms-settings:network-wifi");
        }
        static List<string[]> DnsHijack(Monitor m, List<string> s)
        {
            string dns; lock (m.L) dns = m.DnsServer; IPAddress srv;
            if (!IPAddress.TryParse((dns ?? "").Split(',')[0].Trim(), out srv)) return One(3, "DNS honesty", "no DNS server to ask", "", null);
            var rows = new List<string[]>();
            string fake = "adeebometer-check-" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".com";
            var r = Toolkit.Query(srv, fake, 1, true);
            if (r == null) rows.Add(R(3, "DNS honesty", "your DNS server didn't answer", "", null));
            else if (r.Rcode != 0 && r.Rcode != 3) rows.Add(R(3, "DNS honesty", "couldn't check - your DNS server answered with an error (code " + r.Rcode + ")", "", null));   /* hunt 19 T118-1: SERVFAIL or REFUSED says nothing about rewriting */
            else { var ans = r.Rrs.Where(x => x.Section == 1 && x.Type == "A").Select(x => x.Data).ToList(); rows.Add(ans.Count > 0 ? R(1, "DNS honesty", "a name that doesn't exist got an answer (" + string.Join(", ", ans.Take(2)) + ")", "Your DNS server (often your provider's) sends mistyped addresses to its own page. Usually harmless, but it means your DNS server changes answers - encrypted DNS avoids it (Windows Settings › Network & internet › your connection › DNS server assignment).", "ms-settings:network-status") : R(0, "DNS honesty", "names that don't exist get \"doesn't exist\" - no rewriting", "", null)); }
            if (!Online.On) { rows.Add(R(3, "DNS vs an encrypted resolver", "not compared - online lookups are off", "Turn on online lookups (Settings) to compare your DNS with Cloudflare's encrypted DNS.", null)); return rows; }
            string why; var w = Toolkit.Query(srv, "www.microsoft.com", 1, true); var d = Toolkit.QueryDoh(new Uri("https://cloudflare-dns.com/dns-query"), "www.microsoft.com", 1, out why);
            if (w == null || d == null || w.Rcode != 0 || d.Rcode != 0) { rows.Add(R(3, "DNS vs an encrypted resolver", w == null || d == null ? "one of them didn't answer" : "couldn't compare - " + (w.Rcode != 0 ? "your DNS" : "Cloudflare") + " answered with an error (code " + (w.Rcode != 0 ? w.Rcode : d.Rcode) + ")", "", null)); return rows; }   /* hunt 19 T118-1 */
            Func<Toolkit.Msg, List<string>> names = x => x.Rrs.Where(z => z.Section == 1 && z.Type == "CNAME").Select(z => z.Data.TrimEnd('.').ToLowerInvariant()).ToList();
            bool same = names(w).Intersect(names(d)).Any() || w.Rrs.Where(z => z.Type == "A").Select(z => z.Data).Intersect(d.Rrs.Where(z => z.Type == "A").Select(z => z.Data)).Any();
            rows.Add(same ? R(0, "DNS vs an encrypted resolver", "the same answer for www.microsoft.com", "", null) : R(1, "DNS vs an encrypted resolver", "different answers for www.microsoft.com", "Can be normal (company DNS, a content network picking a nearer server); suspicious if you're on home or public Wi-Fi.", null));
            return rows;
        }
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5359", Justification = "only looks at who signed the certificate - nothing is sent over this connection")]
        static List<string[]> TlsIntercept(Monitor m, List<string> s)
        {
            if (!Online.On) return One(3, "Encrypted traffic inspected?", "not checked - online lookups are off", "Turn on online lookups (Settings) to check whether something on the way decrypts your https traffic.", null);
            string root = null, badKind = ""; byte[] leafRaw = null; var tlsErr = System.Net.Security.SslPolicyErrors.None;
            try
            {
                using (var c = new TcpClient())
                {
                    if (!c.ConnectAsync("www.microsoft.com", 443).Wait(5000)) return One(3, "Encrypted traffic inspected?", "couldn't reach www.microsoft.com", "", null);
                    using (var ssl = new SslStream(c.GetStream(), false, (o, cert, ch, e) => { tlsErr = e; badKind = TlsWhy.Of(cert, ch, e, "www.microsoft.com").Kind; if (cert != null) leafRaw = cert.GetRawCertData(); if (ch != null && ch.ChainElements.Count > 0) root = ch.ChainElements[ch.ChainElements.Count - 1].Certificate.Subject; return true; }))
                    {
                        var hs = System.Threading.Tasks.Task.Factory.StartNew(() => ssl.AuthenticateAsClient("www.microsoft.com"));
                        if (!hs.Wait(8000)) { c.Close(); try { hs.Wait(1000); } catch (AggregateException) { } return One(3, "Encrypted traffic inspected?", "no TLS answer in 8 s", "", null); }
                    }
                }
            }
            catch (AggregateException) { return One(3, "Encrypted traffic inspected?", "couldn't check", "", null); }
            catch (SocketException) { return One(3, "Encrypted traffic inspected?", "couldn't reach www.microsoft.com", "", null); }
            // review 1.1.6 P3 #2: a certificate Windows doesn't trust (or for another name) is the worst case - something answered for
            // www.microsoft.com with its own key - never a green "public authority"
            /* 1 Jan 2027: this PC's wrong clock, or a sign-in page not accepted yet, does the same - asked first */
            if (tlsErr != System.Net.Security.SslPolicyErrors.None) { string ours = TlsWhy.OursNow(badKind); if (ours != "") { var o = Picks.HttpsOurs(ours); return One(int.Parse(o[0], CultureInfo.InvariantCulture), "Encrypted traffic inspected?", "can't tell yet - " + o[1].Replace("couldn't tell - ", ""), o[2], null); } }
            if (tlsErr != System.Net.Security.SslPolicyErrors.None) return One(2, "Encrypted traffic inspected?", "YES - something on the way answered for www.microsoft.com with a certificate Windows doesn't trust (" + tlsErr + ")", "Treat this network as unsafe: don't sign in to anything until you're on another one (or on your VPN).", null);
            if (root == null) return One(3, "Encrypted traffic inspected?", "couldn't see the chain", "", null);
            // the same thumbprint test as everywhere else - a name like "DigiCert Inc" can be borrowed by any root (round-2 hunt M9)
            string by = ""; bool sure = false; if (leafRaw != null) using (var leaf = new System.Security.Cryptography.X509Certificates.X509Certificate2(leafRaw)) by = Inspection.InspectedBy(leaf, out sure);
            if (by == "" && !sure) return One(3, "Encrypted traffic inspected?", "can't tell - www.microsoft.com's certificate chain doesn't reach a root this PC knows", "", null);   /* 19 Dec (T4-5) */
            bool known = by == "";
            if (!known) { var cn = Regex.Match(root, "CN=([^,]+)").Groups[1].Value; root = "CN=" + (cn != "" ? cn : by); }
            return known ? One(0, "Encrypted traffic inspected?", "no - www.microsoft.com's certificate comes from a public authority", "", null)
                : One(Company(m) ? 3 : 1, "Encrypted traffic inspected?", "YES - signed by \"" + Regex.Match(root, "CN=([^,]+)").Groups[1].Value + "\", not a public authority", Company(m) ? Voice.P("Your company is inspecting HTTPS. Not a fault - just good to know when a site misbehaves.", "Your company's web filter decrypts HTTPS to inspect it - common and expected at work.") : "Something with a root certificate on this PC (an antivirus web shield, a debugging tool, or worse) opens your https traffic. Find out what installed that root.", "certmgr.msc");
        }
        static List<string[]> ArpSpoof(Monitor m, List<string> s)
        {
            List<Arp.Entry> t; bool arpFailed; try { t = Arp.Table(out arpFailed); } catch (DllNotFoundException) { return One(3, "ARP (who's who on the LAN)", "couldn't read the table", "", null); }
            if (arpFailed) return One(3, "ARP (who's who on the LAN)", "couldn't read the table - Windows returned an error", "", null);   /* T123-1 */
            var gw = Gateway(m); string gws = gw != null ? gw.ToString() : "";
            var dup = t.Where(e => e.Dynamic).GroupBy(e => e.Mac).Where(g => g.Select(x => x.Ip).Distinct().Count() > 1).ToList();
            var gwDup = dup.FirstOrDefault(g => g.Any(x => x.Ip == gws));
            if (gwDup != null) return One(1, "ARP (who's who on the LAN)", "your router's MAC " + gwDup.Key + " is also claimed by " + string.Join(", ", gwDup.Select(x => x.Ip).Where(x => x != gws).Take(3)), "Most often it's the same router with several addresses, or one that answers for others on a guest network. Someone pretending to be the router looks like this too: on a network you don't control, use a VPN.", null);
            if (dup.Count > 0) return One(3, "ARP (who's who on the LAN)", dup.Count + " devices answer for more than one IP", "Usually a router, a virtual machine host or a printer with two addresses.", null);
            return One(0, "ARP (who's who on the LAN)", t.Count + " neighbours, one address each" + (gws != "" ? " · router " + gws + " = " + (t.Where(x => x.Ip == gws).Select(x => x.Mac).FirstOrDefault() ?? "not in the table yet") : ""), "", null);
        }
        static List<string[]> SecondDhcp(Monitor m, List<string> s)
        {
            NetworkInterface nic; lock (m.L) nic = m.Primary; if (nic == null) return One(3, "DHCP server", "no active adapter", "", null);
            var lease = nic.GetIPProperties().DhcpServerAddresses.Select(x => x.ToString()).ToList();
            if (lease.Count == 0) return One(3, "DHCP server", "this adapter has a fixed address", "", null);
            // the same guard as the Toolbox: on a company network nothing is sent without the deliberate tick there
            if (Policy.NoLab) return One(3, "DHCP server", "your lease is from " + string.Join(", ", lease) + " · a second question is turned off by your IT team (AdeeboMeter.policy)", "", null);
            if (Lab.Company(m)) return One(3, "DHCP server", "your lease is from " + string.Join(", ", lease) + " · a second question was skipped on this company network", "Toolbox › DHCP options asks it, with the \"my own network\" tick.", null);
            var opts = Lab.DhcpOptions(m, "yes"); var id = opts.FirstOrDefault(r => r[1].StartsWith("DHCP server", StringComparison.Ordinal));
            if (id == null) return One(3, "DHCP server", "your lease is from " + string.Join(", ", lease) + " · the server didn't answer a second question", "", null);
            bool same = lease.Contains(id[2].Trim());
            return One(same ? 0 : 1, "DHCP server", same ? "one server (" + id[2] + ") - the one you got your lease from" : "your lease came from " + string.Join(", ", lease) + " but " + id[2] + " answered now", same ? "" : "Two devices are handing out addresses. Often it's an extra home router plugged in the wrong way. Find out what " + id[2] + " is.", null);
        }
        static List<string[]> Upnp(Monitor m, List<string> s)
        {
            var gw = Gateway(m); if (gw == null || gw.AddressFamily != AddressFamily.InterNetwork) return One(3, "Router UPnP", "no router to ask", "", null);
            if (Lab.Company(m)) return One(3, "Router UPnP", "skipped on this company network - its router isn't yours to probe", "", null);
            bool on = false;
            try
            {
                using (var u = new UdpClient(AddressFamily.InterNetwork))
                {
                    var q = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n");
                    u.Send(q, q.Length, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900)); u.Client.ReceiveTimeout = 500; var until = DateTime.UtcNow.AddSeconds(2);
                    while (DateTime.UtcNow < until && !on) { try { var ep = Toolkit.AnyEp(u); u.Receive(ref ep); if (ep.Address.Equals(gw)) on = true; } catch (SocketException) { } }
                }
            }
            catch (SocketException) { return One(3, "Router UPnP", "couldn't ask", "", null); }
            return One(on ? 1 : 0, "Router UPnP", on ? "ON - programs on your network can open ports in the router by themselves" : "the router didn't answer UPnP (off, or not offered)", on ? "Games and consoles use it, and so can malware. If nothing needs it, turn UPnP off in the router's settings." : "", on ? "url:http://" + gw + "/" : null);
        }
        static List<string[]> RouterAdmin(Monitor m, List<string> s)
        {
            var gw = Gateway(m); if (gw == null) return One(3, "Router admin page", "no router", "", null);
            if (Lab.Company(m)) return One(3, "Router admin page", "skipped on this company network - its router isn't yours to probe", "", null);
            bool h80 = TcpOpen(gw, 80, 800), h443 = TcpOpen(gw, 443, 800) && TlsAnswers(gw, 443, 3000);   /* hunters17 NET-L5: an open 443 counts only if it speaks TLS */
            if (!h80 && !h443) return One(0, "Router admin page", "not on the usual web ports (or not reachable from here)", "", null);
            bool redirect = false;
            if (h80) try { var q = (HttpWebRequest)WebRequest.Create("http://" + gw + "/"); q.AllowAutoRedirect = false; q.Timeout = 3000; q.Proxy = null; using (var r = (HttpWebResponse)q.GetResponse()) redirect = ((int)r.StatusCode >= 300 && (int)r.StatusCode < 400 && (r.Headers["Location"] ?? "").StartsWith("https", StringComparison.OrdinalIgnoreCase)); } catch (WebException e) { var r = e.Response as HttpWebResponse; if (r != null) using (r) redirect = (int)r.StatusCode >= 300 && (int)r.StatusCode < 400 && (r.Headers["Location"] ?? "").StartsWith("https", StringComparison.OrdinalIgnoreCase); }
            if (!h80 || redirect) return One(0, "Router admin page", "https" + (redirect ? " (plain http sends you to https)" : ""), "", "url:https://" + gw + "/");
            return One(1, "Router admin page", "plain http (no encryption)" + (h443 ? " - https also offered" : ""), "Anyone on this network could read the router's password as you type it in. Use https://" + gw + " if offered, and don't sign in to it over shared Wi-Fi.", "url:http://" + gw + "/");
        }
        // a TLS handshake completes on that port (a router's own certificate is accepted: only "does it speak TLS" is asked)
        static bool TlsAnswers(IPAddress a, int port, int ms)
        {
            try
            {
                using (var c = new TcpClient(a.AddressFamily))
                {
                    if (!c.ConnectAsync(a, port).Wait(ms)) return false;
                    c.ReceiveTimeout = c.SendTimeout = ms;
                    using (var ssl = new SslStream(c.GetStream(), false, (snd, cert, ch, err) => true))
                    { var t = ssl.AuthenticateAsClientAsync(a.ToString()); return t.Wait(ms) && ssl.IsAuthenticated; }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return false; }
        }
        static readonly int[][] OldPorts = { new[] { 21, 2 }, new[] { 23, 2 }, new[] { 7547, 1 }, new[] { 8080, 3 }, new[] { 22, 3 } };
        static List<string[]> RouterOld(Monitor m, List<string> s)
        {
            var gw = Gateway(m); if (gw == null) return One(3, "Router old services", "no router", "", null);
            if (Lab.Company(m)) return One(3, "Router old services", "skipped on this company network - its router isn't yours to probe", "", null);
            var open = OldPorts.Where(p => TcpOpen(gw, p[0], 700)).ToList();
            var bad = open.Where(p => p[1] < 3).ToList();
            string names = string.Join(", ", open.Select(p => p[0] == 21 ? "FTP (21)" : p[0] == 23 ? "Telnet (23)" : p[0] == 7547 ? "TR-069 (7547)" : p[0] == 8080 ? "web (8080)" : "SSH (22)"));
            return One(bad.Count == 0 ? (open.Count == 0 ? 0 : 3) : bad.Any(p => p[1] == 2) ? 2 : 1, "Router old services",   /* hunters17: 8080 or 22 open is worth knowing, not a green tick */ open.Count == 0 ? "no FTP, Telnet or remote-management port open toward you" : names + " open on " + gw, bad.Any(p => p[0] == 23 || p[0] == 21) ? "These send passwords unprotected. Turn them off in the router's settings." : bad.Count > 0 ? "Your provider uses this (TR-069) to manage its routers. It is normal there, but it shouldn't answer from inside your home." : "", null);
        }
        static List<string[]> PublicV6(Monitor m, List<string> s)
        {
            NetworkInterface nic; lock (m.L) nic = m.Primary; if (nic == null) return One(3, "Public IPv6 address", "no adapter", "", null);
            var g = nic.GetIPProperties().UnicastAddresses.Select(u => u.Address).Where(a => a.AddressFamily == AddressFamily.InterNetworkV6 && (a.GetAddressBytes()[0] & 0xE0) == 0x20).ToList();
            return One(3, "Public IPv6 address", g.Count == 0 ? "none - only local IPv6" : "yes (" + g.Count + ") - this PC has an address reachable from the internet", g.Count == 0 ? "" : "Normal. Your router's IPv6 firewall should block incoming connections, and Windows Firewall does too - keep both on.", null);
        }
        static List<string[]> DnsLeak(Monitor m, List<string> s)
        {
            bool vpn; string dns; lock (m.L) { vpn = m.VpnUp; dns = m.DnsServer; }
            if (!vpn) return One(3, "DNS while on VPN", "no VPN on right now", "Run the checkup again while connected to your VPN.", null);
            var vnics = AdeeboMeter.Nics.All().Where(n => n.OperationalStatus == OperationalStatus.Up && Monitor.IsVpn(n)).ToList();
            var vdns = new HashSet<string>(vnics.SelectMany(n => n.GetIPProperties().DnsAddresses.Select(a => a.ToString())));
            string first = (dns ?? "").Split(',')[0].Trim();
            if (first == "") return One(3, "DNS while on VPN", "couldn't tell - no DNS server recorded for this network yet", "", null);
            if (vdns.Count == 0) return One(3, "DNS while on VPN", "the VPN didn't set its own DNS servers", "Your names are asked of " + first + " - fine if that's reached through the VPN.", "ms-settings:network-vpn");
            bool inside = vdns.Contains(first);
            return One(inside ? 0 : 1, "DNS while on VPN", inside ? "Windows is set to ask the VPN's DNS (" + first + ")" : "Windows is set to ask " + first + " first, not the VPN's DNS (" + string.Join(", ", vdns.Take(2)) + ")", inside ? "" : "Read from the settings, not measured. If names really go there, it's a DNS leak: the network you're on can see which sites you visit. Split-tunnel VPNs do this on purpose for local names - check with IT.", "ms-settings:network-vpn");
        }
        static List<string[]> NewDevices(Monitor m, List<string> s)
        {
            List<string[]> j; lock (Devices.Joined) j = Devices.Joined.ToList();
            var week = j.Where(r => r.Length > 3).ToList();   /* the list holds this session's joins (stored as "ddd HH:mm") */
            return One(week.Count == 0 ? 0 : 3, "New devices", week.Count == 0 ? "none joined while AdeeboMeter was running this session" : week.Count + " joined this session: " + string.Join(", ", week.Take(6).Select(r => r[2])), week.Count == 0 ? "AdeeboMeter notices devices only while it runs." : "Do you recognise them? History › What's happened lists each with its time. The tool Name of a device asks one what it's called.", null);
        }

        // ================================================================== YOUR SITES
        public static string HostOf(string site)
        {
            string t = Toolkit.OneSlash(site); if (t == "") return null; if (!t.Contains("://")) t = "https://" + t;
            Uri u; return Uri.TryCreate(t, UriKind.Absolute, out u) && Regex.IsMatch(u.Host, @"^(?!-)[a-z0-9-]{1,63}(?<!-)(\.(?!-)[a-z0-9-]{1,63}(?<!-))*\.[a-z]{2,}$", RegexOptions.IgnoreCase)   /* L-35: no leading dot or hyphen, no empty labels */ ? u.Host.ToLowerInvariant() : null;
        }
        static List<string[]> PerSite(List<string> sites, string title, Func<string, string[]> f)
        {
            var all = sites.Select(HostOf).Where(h => h != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); var hosts = all.Take(10).ToList();
            if (hosts.Count == 0) return One(3, title, "no sites to check", "Type your website or mail domain in the box above, or pin sites in My Internet › Check a destination.", null);
            var res = hosts.Select(f).ToList();
            if (all.Count > 10) res.Add(R(3, title, (all.Count - 10) + " more sites not checked - 10 at a time (typed ones first, then pins)", "", null));   /* 19 Dec (T59-2): the cut is said */
            return res;
        }
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5359", Justification = "reads the certificate to report on it - nothing is sent")]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5397", Justification = "asking whether a site still accepts old TLS is the point of the check")]
        static X509Certificate2 SiteCert(string host, SslProtocols proto, out string err) { System.Net.Security.SslPolicyErrors pe; return SiteCert(host, proto, out err, out pe); }
        static X509Certificate2 SiteCert(string host, SslProtocols proto, out string err, out System.Net.Security.SslPolicyErrors trust)
        {
            err = ""; X509Certificate2 got = null; var pe0 = System.Net.Security.SslPolicyErrors.None; trust = pe0;
            try
            {
                using (var c = new TcpClient())
                {
                    if (!c.ConnectAsync(host, 443).Wait(5000)) { err = "no answer on 443"; return null; }
                    using (var ssl = new SslStream(c.GetStream(), false, (o, cert, ch, e) => { pe0 = e; if (cert != null) got = new X509Certificate2(cert); return true; }))
                    {
                        var t = System.Threading.Tasks.Task.Factory.StartNew(() => ssl.AuthenticateAsClient(host, null, proto, false));
                        if (!t.Wait(8000)) { c.Close(); try { t.Wait(1000); } catch (AggregateException) { } err = "no TLS answer"; if (got != null) got.Dispose(); return null; }   /* bug-hunt ML-32 */   /* close first: the stuck handshake ends before the stream is disposed */
                    }
                }
            }
            catch (AggregateException e) { err = e.InnerException != null ? e.InnerException.Message : e.Message; if (got != null) got.Dispose(); return null; }
            catch (SocketException e) { err = e.Message; if (got != null) got.Dispose(); return null; }
            trust = pe0; return got;
        }
        static string SiteFault(X509Certificate2 c, System.Net.Security.SslPolicyErrors trust, string h) { var f = TlsWhy.Read(c, null, trust, h); return f.Bad ? f.Say : "not trusted by Windows"; }
        static List<string[]> CertExpiry(Monitor m, List<string> sites)
        {
            return PerSite(sites, "Certificate", h =>
            {
                string err; System.Net.Security.SslPolicyErrors trust; var c = SiteCert(h, SslProtocols.Tls12 | (DestCheck.Tls13Client() ? (SslProtocols)12288 : 0), out err, out trust);   /* 20 Dec: TLS 1.3 only where Windows has it - asked for on Windows 10, every handshake failed */
                if (c == null) return R(3, "Certificate · " + h, "couldn't check - " + Draw.Trunc(err, 60), "", null);
                if (trust != System.Net.Security.SslPolicyErrors.None) { using (c) { var f = TlsWhy.Read(c, null, trust, h); string ours = TlsWhy.OursNow(f.Kind); return R(ours == TlsWhy.SignInFirst || ours == TlsWhy.PcClock ? 3 : 2, "Certificate · " + h, SiteFault(c, trust, h) + " - " + TlsWhy.WhoSees(f.Kind, ours), ours == "" || ours == TlsWhy.PcClockMaybe ? f.Do : "", null); } }   /* 1 Jan 2027: this PC's clock and a sign-in page are asked before the site is blamed */   /* review 1.1.6 P3 #9 */
                using (c) { int d = DateTime.Now > c.NotAfter ? -1 : (int)(c.NotAfter - DateTime.Now).TotalDays; /* expired is expired, even 12 hours ago */ int soon = Limits.CertLv(c.NotBefore, c.NotAfter, DateTime.Now); return R(d < 0 ? 2 : soon, "Certificate · " + h, d < 0 ? "EXPIRED " + c.NotAfter.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d + (d == 1 ? " day left (" : " days left (") + c.NotAfter.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ")", d < 0 || soon > 0 ? "Renew it before visitors get a warning." : "", null); }
            });
        }
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5397", Justification = "asking whether a site still accepts old TLS is the point of the check")]
        static List<string[]> OldTls(Monitor m, List<string> sites)
        {
            return PerSite(sites, "Old TLS", h =>
            {
                string e1, e2; var a = SiteCert(h, SslProtocols.Tls, out e1); var b = SiteCert(h, (SslProtocols)768, out e2);   /* L-36: both versions are tried, so both are named */
                bool old = a != null || b != null; if (a != null) a.Dispose(); if (b != null) b.Dispose();
                if (!old) { string e3; var c12 = SiteCert(h, SslProtocols.Tls12, out e3); if (c12 == null) return R(3, "Old TLS · " + h, "couldn't check - the site didn't answer over TLS at all (" + Draw.Trunc(e3, 50) + ")", "", null); c12.Dispose(); }   /* unreachable isn't "refused" */
                if (!old) { bool may = Build() <= LastOldTlsBuild && Build() > 0, c10 = OldClient("TLS 1.0") != 0 && (OldClient("TLS 1.0") == 1 || may), c11 = OldClient("TLS 1.1") != 0 && (OldClient("TLS 1.1") == 1 || may); if (!c10 || !c11) return R(3, "Old TLS · " + h, "can't tell from this PC - its own Windows may not use " + (!c10 && !c11 ? "TLS 1.0 or 1.1" : !c10 ? "TLS 1.0" : "TLS 1.1") + " any more, so the site can't be asked", "", null); }   /* 1 Jan 2027: this PC's refusal isn't the site's */
                return R(old ? 1 : 0, "Old TLS · " + h, old ? "TLS " + (a != null && b != null ? "1.0 and 1.1" : a != null ? "1.0" : "1.1") + " still accepted" : "TLS 1.0 and 1.1 refused", old ? "Browsers dropped TLS 1.0 and 1.1 in 2020; servers should too." : "", null);
            });
        }
        static List<string[]> Headers(Monitor m, List<string> sites)
        {
            return PerSite(sites, "Security headers", h =>
            {
                try
                {
                    var q = (HttpWebRequest)WebRequest.Create("https://" + h + "/"); q.Timeout = 10000; q.Method = "GET"; q.UserAgent = "AdeeboMeter/" + Program.Version; q.AllowAutoRedirect = false;   /* bug-hunt M-1: this site's own answer, never the one it redirects to */
                    HttpWebResponse r; try { r = (HttpWebResponse)q.GetResponse(); } catch (WebException e) { r = e.Response as HttpWebResponse; if (r == null) return R(3, "Security headers · " + h, "couldn't load https://" + h, "", null); }
                    using (r)
                    {
                        var miss = new List<string>(); var hd = r.Headers; int sc = (int)r.StatusCode; string moved = sc >= 300 && sc < 400 && hd["Location"] != null ? " (" + h + " answers with a redirect - these are its own headers, not the next site's)" : "";
                        /* 19 Dec (T123-2): an error page (a bot wall's 403, a 404 default page, a 500) isn't the site - its headers aren't judged */
                        if (sc >= 400) return R(3, "Security headers · " + h, "couldn't check - the site answered " + sc + " (" + r.StatusDescription + ") to AdeeboMeter, so these would be the error page's headers", "", null);
                        if (hd["Strict-Transport-Security"] == null) miss.Add("HSTS"); if (hd["Content-Security-Policy"] == null) miss.Add("CSP");
                        if (hd["X-Content-Type-Options"] == null) miss.Add("X-Content-Type-Options"); if (hd["X-Frame-Options"] == null && (hd["Content-Security-Policy"] ?? "").IndexOf("frame-ancestors", StringComparison.OrdinalIgnoreCase) < 0) miss.Add("framing protection");
                        if (hd["Referrer-Policy"] == null) miss.Add("Referrer-Policy");
                        return R(miss.Count == 0 ? 0 : miss.Contains("HSTS") || miss.Count >= 3 ? 1 : 3, "Security headers · " + h, (miss.Count == 0 ? "all five common ones present" : "missing: " + string.Join(", ", miss)) + moved, miss.Count == 0 ? "" : "These tell browsers to refuse downgrades, script injection and framing. Your web host or CMS can add them.", null);
                    }
                }
                catch (NotSupportedException) { return R(3, "Security headers · " + h, "couldn't check", "", null); }
            });
        }
        // 21 Dec: where a name's DMARC record can be: its own, else the domains above it, down to two labels (RFC 7489 6.6.3)
        internal static List<string> DmarcNames(string d)
        {
            var p = (d ?? "").Trim('.').Split('.'); var l = new List<string> { string.Join(".", p) };
            for (int i = Math.Max(1, p.Length - 4); i <= p.Length - 2; i++) l.Add(string.Join(".", p.Skip(i)));
            return l;
        }
        // the policy a record sets: p=, or for a name under its domain sp= when there is one; "" when it sets none
        internal static string DmarcPolicy(string rec, bool under)
        {
            var sp = under ? Regex.Match(rec ?? "", @"(?:^|;)\s*sp\s*=\s*(\w+)", RegexOptions.IgnoreCase) : Match.Empty;   /* p=, never the sp= / np= in front of it */
            return (sp.Success ? sp : Regex.Match(rec ?? "", @"(?:^|;)\s*p\s*=\s*(\w+)", RegexOptions.IgnoreCase)).Groups[1].Value.ToLowerInvariant();
        }
        static readonly string[] Selectors = { "selector1", "selector2", "google", "default", "k1", "s1", "s2", "dkim", "mail" };
        static List<string[]> Mail(Monitor m, List<string> sites)
        {
            string dns; lock (m.L) dns = m.DnsServer; IPAddress srv;
            if (!IPAddress.TryParse((dns ?? "").Split(',')[0].Trim(), out srv)) return One(3, "Mail protection", "no DNS server to ask", "", null);
            return PerSite(sites, "Mail protection", h =>
            {
                string d = h.StartsWith("www.", StringComparison.Ordinal) ? h.Substring(4) : h;
                bool noAnswer = false;
                Func<string, List<string>> txt = n => { var r = Toolkit.Query(srv, n, 16, true); if (r == null || (r.Rcode != 0 && r.Rcode != 3)) { noAnswer = true; return new List<string>(); }   /* 19 Dec (T120-3): SERVFAIL / REFUSED is no answer, not "no record" */ return r.Rrs.Where(x => x.Section == 1 && x.Type == "TXT").Select(x => x.Data).ToList(); };
                var spf = txt(d).FirstOrDefault(x => x.IndexOf("v=spf1", StringComparison.OrdinalIgnoreCase) >= 0); if (spf != null) spf = spf.ToLowerInvariant();   /* L-195: mechanisms aren't case-sensitive ("-ALL") */ 
                string dm = null, dmAt = d; foreach (var n in DmarcNames(d)) { dm = txt("_dmarc." + n).FirstOrDefault(x => x.IndexOf("v=DMARC1", StringComparison.OrdinalIgnoreCase) >= 0); dmAt = n; if (dm != null || noAnswer) break; }   /* 21 Dec: mail.example.com is covered by example.com's record */
                string pol = dm != null ? DmarcPolicy(dm, dmAt != d) : "";
                bool spfDmNo = noAnswer; noAnswer = false;   /* only SPF and DMARC must answer: a slow DKIM selector just means "not found" */
                string dk = Selectors.FirstOrDefault(sel => txt(sel + "._domainkey." + d).Any(x => Regex.IsMatch(x, @"(?:^|;)\s*p\s*=\s*[A-Za-z0-9+/]")));   /* an empty p= is a revoked key (RFC 6376) */
                noAnswer = spfDmNo;
                if (noAnswer) return R(3, "Mail protection · " + d, "couldn't check - your DNS server didn't answer every question", "", null);
                var miss = new List<string>(); if (spf == null) miss.Add("SPF"); if (dm == null) miss.Add("DMARC");
                string val = (spf != null ? "SPF " + (spf.Contains("-all") ? "strict (-all)" : spf.Contains("~all") ? "soft (~all)" : "set") : "no SPF") + " · " + (dm != null ? "DMARC p=" + pol + (dmAt != d ? " (from " + dmAt + ")" : "") : "no DMARC") + " · " + (dk != null ? "DKIM found (" + dk + ")" : "DKIM not found under common selectors");
                bool plusAll = spf != null && Regex.IsMatch(spf, @"(^|\s)\+all\b");   /* "+all": anyone on the internet may send as this domain */
                if (plusAll) val = val.Replace("SPF set", "SPF +all (lets anyone send)");
                if (dm != null && pol == "") val = val.Replace("DMARC p=", "DMARC without a policy (no p=)");
                int lv = miss.Count > 0 ? (miss.Count == 2 ? 2 : 1) : pol == "none" || pol == "" || plusAll ? 1 : 0;   /* no p= at all is invalid (RFC 7489): not protection */
                return R(lv, "Mail protection · " + d, val, lv == 0 ? "" : "Without SPF and DMARC (p=quarantine or reject) anyone can send email that looks like it's from " + d + ". Your mail provider's admin page has the records to add.", null);
            });
        }

        public static readonly List<Check> All = new List<Check>
        {
            C("av", "pc", "Antivirus", Antivirus), C("fw", "pc", "Firewall", Firewall), C("bitlocker", "pc", "Drive encryption", BitLocker), C("secureboot", "pc", "Secure Boot", SecureBoot),
            C("uac", "pc", "User Account Control", Uac), C("updates", "pc", "Windows Update", Updates), C("version", "pc", "Windows version still supported", Version), C("smb1", "pc", "SMBv1", Smb1),
            C("smbsign", "pc", "SMB signing", SmbSign), C("rdp", "pc", "Remote Desktop", Rdp), C("ra", "pc", "Remote Assistance", RemoteAssist), C("names", "pc", "Name broadcasts (LLMNR, NetBIOS, mDNS)", NameServices),
            C("wpad", "pc", "Automatic proxy detection (WPAD)", Wpad), C("ports", "pc", "Open to the network", OpenPorts), C("roots", "pc", "Trusted root certificates", Roots), C("hosts", "pc", "Hosts file", Hosts),
            C("proxy", "pc", "Proxy", Proxy), C("startup", "pc", "Programs that start with Windows", Startup), C("tasks", "pc", "Scheduled tasks", Tasks), C("lsa", "pc", "Sign-in secrets protection", Lsa),
            C("hvci", "pc", "Memory integrity", Hvci), C("smartscreen", "pc", "SmartScreen", SmartScreen), C("autoplay", "pc", "AutoPlay", AutoPlay), C("admin", "pc", "Everyday account", AdminDaily),
            C("lock", "pc", "Screen lock", ScreenLock), C("openwifi", "pc", "Saved open Wi-Fi networks", OpenWifi), C("pspolicy", "pc", "PowerShell script policy", PsPolicy),
            C("defsig", "pc", "Defender definitions", DefSig), C("updpause", "pc", "Updates paused", UpdPause), C("tlsold", "pc", "Old encryption (TLS 1.0/1.1)", TlsOld), C("guest", "pc", "Guest account", Guest), C("ps2", "pc", "PowerShell 2.0", Ps2),
            C("wireshark", "pc", "Wireshark", Wireshark), C("npcap", "pc", "Packet capture driver (Npcap)", NpcapAccess),
            C("wifisec", "net", "This Wi-Fi's security", WifiSec), C("dnshijack", "net", "DNS honesty", DnsHijack), C("tlsint", "net", "Encrypted traffic inspected?", TlsIntercept), C("arp", "net", "ARP spoofing signs", ArpSpoof),
            C("dhcp2", "net", "A second DHCP server", SecondDhcp), C("upnp", "net", "Router UPnP", Upnp), C("routeradmin", "net", "Router admin page over http", RouterAdmin), C("routerold", "net", "Router old services", RouterOld),
            C("v6pub", "net", "Public IPv6 address", PublicV6), C("dnsleak", "net", "DNS leak on VPN", DnsLeak), C("newdev", "net", "New devices", NewDevices),
            C("certexp", "sites", "Certificate expiring", CertExpiry), C("oldtls", "sites", "Old TLS still accepted", OldTls), C("headers", "sites", "Security headers", Headers), C("mailsec", "sites", "SPF, DKIM and DMARC", Mail)
        };
        static Check C(string id, string g, string t, Func<Monitor, List<string>, List<string[]>> f) { return new Check { Id = id, Group = g, Title = t, Run = f }; }
        // Home / Strict (1.1.9, Adeeb 19 Dec): the same answers, judged harder - what's fine on a home PC and a locked-down one would
        // turn off. Only this PC's settings, only upwards, and only an answer that was read: "Windows doesn't say" stays unknown.
        // Not a standard and never called one. What is kept, and every other page, stays at the Home level
        static readonly Dictionary<string, string[]> Harder = new Dictionary<string, string[]>(StringComparer.Ordinal) {   /* check id -> the level, then how its value starts (*: what it has in it) */
            { "bitlocker", new[] { "2", "BitLocker OFF", "BitLocker SUSPENDED", "BitLocker waiting" } }, { "secureboot", new[] { "2", "off" } }, { "rdp", new[] { "2", "ON" } }, { "hvci", new[] { "2", "off" } },
            { "ra", new[] { "1", "invitations allowed" } }, { "smbsign", new[] { "1", "not required" } }, { "names", new[] { "1", "* on · this PC answers" } }, { "wpad", new[] { "1", "on - " } },
            { "autoplay", new[] { "1", "on - " } }, { "lock", new[] { "1", "no idle lock" } }, { "admin", new[] { "1", "you sign in as an administrator" } }, { "npcap", new[] { "1", "open to every program" } } };
        public static List<string[]> Judge(string id, List<string[]> rows, bool strict)
        {
            string[] h; if (!strict || rows == null || !Harder.TryGetValue(id, out h)) return rows;
            return rows.Select(r =>
            {
                if (r.Length < 3 || r[0] == "2" || r[0] == h[0] || !h.Skip(1).Any(p => p[0] == '*' ? (r[2] ?? "").IndexOf(p.Substring(1), StringComparison.Ordinal) >= 0 : (r[2] ?? "").StartsWith(p, StringComparison.Ordinal))) return r;
                var c = (string[])r.Clone(); c[0] = h[0]; return c;
            }).ToList();
        }
        // 26 Dec (Adeeb: "one reading, shown in multiple places"): in the background run PC security, Unwanted programs and My Security
        // ask many of the same checks (Windows Update and the task list take about 4 seconds each) - read once, used by all three.
        // Only on the background run's own threads: a check someone presses is always read fresh
        [ThreadStatic] internal static bool Share;
        static readonly Dictionary<string, KeyValuePair<long, List<string[]>>> shared = new Dictionary<string, KeyValuePair<long, List<string[]>>>(StringComparer.Ordinal);
        internal static void Unshare() { lock (shared) shared.Clear(); lock (wmiKept) wmiKept.Clear(); lock (fixLock) fixAt = 0; }
        public static List<string[]> RunOne(Check c, Monitor m, List<string> sites)
        {
            KeyValuePair<long, List<string[]>> had; long now = Clock.Mono.Ticks;
            if (Share && sites == null) lock (shared) if (shared.TryGetValue(c.Id, out had) && now - had.Key < 15 * TimeSpan.TicksPerMinute) return had.Value.Select(z => (string[])z.Clone()).ToList();
            try
            {
                var r = c.Run(m, sites ?? new List<string>()); if (r == null || r.Count == 0) return One(3, c.Title, "no result", "", null);
                if (Share && sites == null && !r.Any(z => z[0] == "3" || z.Length > 4 && z[4] == "u")) lock (shared) shared[c.Id] = new KeyValuePair<long, List<string[]>>(Clock.Mono.Ticks, r.Select(z => (string[])z.Clone()).ToList());   /* "couldn't read it" is asked again */
                return r;
            }
            catch (Exception e) { Program.Log("security " + c.Id + ": " + e); return One(3, c.Title, "couldn't check - " + Draw.Trunc(e.Message, 80), "", null); }
        }
    }
}
