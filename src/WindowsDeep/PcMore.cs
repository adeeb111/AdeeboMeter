// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 2 Dec ("put the 245 tools to work", PC Care's Start-up and Stability tiles): three tools that were missing.
    // All read-only and without admin: the Run lists and Start-up folders, the System log, and the printer list.
    static class PcMore
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }

        // ================================================================== startup: what starts with Windows, and how long start-up took
        // Boot timing is in a log Windows usually keeps for admins only - then it says so and gives the last start instead.
        public static List<string[]> Startup()
        {
            var rows = new List<string[]>();
            var items = AdeeboMeter.Startup.List();
            var on = items.Where(i => !i.Off).ToList(); var gone = on.Where(i => Missing(PathOf(i))).ToList();
            double boot = double.NaN, main = double.NaN; string err;
            var evs = EvLog.Recent("Microsoft-Windows-Diagnostics-Performance/Operational", "EventID=100", 24 * 30, 5, out err);
            if (evs.Count > 0) { boot = Ms(EvLog.Field(evs[0].Xml, "BootTime")) / 1000; main = Ms(EvLog.Field(evs[0].Xml, "MainPathBootTime")) / 1000; }
            DateTime last = DateTime.MinValue; try { last = DateTime.Now - TimeSpan.FromMilliseconds(Native.GetTickCount64()); } catch (EntryPointNotFoundException) { }
            int lv = StartupLevel(on.Count, boot, gone.Count);
            rows.Add(R(lv, "Verdict", StartupVerdict(on.Count, boot, gone.Count), lv > 0 ? "Turn off what you don't need right away: Task Manager › Startup apps. Nothing here is changed for you." : "", "w"));
            rows.Add(R(3, "Start-up took", !double.IsNaN(boot) ? Secs(boot) + (!double.IsNaN(main) && main > 0 ? " · " + Secs(main) + " before the desktop" : "") : "not readable without admin on this PC",
                       double.IsNaN(boot) ? "Windows keeps start-up timing in a log only admins can read here." : "", "w"));
            if (last > DateTime.MinValue) rows.Add(R(3, "Last start", PcKnows.Fmt(last, "ddd d MMM HH:mm") + " · " + DaysText(last, DateTime.Now), "", "w"));
            rows.Add(R(3, "What is counted", on.Count(i => i.Bucket != "Store") + " from the Run lists and Startup folders · " + on.Count(i => i.Bucket == "Store") + " from Microsoft Store apps", AdeeboMeter.Startup.Counts, "i"));
            rows.Add(R(-1, "STARTS WITH WINDOWS (" + on.Count + ")", "", "", ""));
            foreach (var i in on.OrderBy(x => x.User ? 0 : 1).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Take(40))
            {
                bool miss = gone.Contains(i);
                rows.Add(R(miss ? 1 : 3, i.Name, miss ? "points at a file that's gone" : i.Bucket == "Store" ? "Microsoft Store app" : PublisherSaid(Publisher(PathOf(i))), miss ? "Left behind by an app that was removed - safe to turn off." : i.Where, "w"));
            }
            var off = items.Where(i => i.Off).ToList();
            if (off.Count > 0) rows.Add(R(3, "Switched off", off.Count + ": " + string.Join(", ", off.Select(x => x.Name).Take(8)) + (off.Count > 8 ? "…" : ""), "", "w"));
            return rows;
        }
        // the program's full path from its command line ("%ProgramFiles%\x\x.exe" --tray, "C:\a b\x.exe" -m); "" when it isn't
        // a full path (rundll32 x.dll, a shortcut in the Start-up folder) - those are never called missing
        internal static string PathOf(AdeeboMeter.Startup.Item i)
        {
            if (i == null || i.Bucket == "StartupFolder" || i.Bucket == "Store") return "";
            string cmd = (i.Command ?? "").Trim(); try { cmd = Environment.ExpandEnvironmentVariables(cmd); } catch (ArgumentException) { }
            string exe;
            if (cmd.StartsWith("\"", StringComparison.Ordinal)) { int e = cmd.IndexOf('"', 1); exe = e > 1 ? cmd.Substring(1, e - 1) : ""; }
            else { var m = Regex.Match(cmd, @"^(.*?\.exe)(?=\s|$)", RegexOptions.IgnoreCase); exe = m.Success ? m.Groups[1].Value : ""; }
            return Regex.IsMatch(exe, @"^([A-Za-z]:\\|\\\\)") && exe.IndexOfAny(new[] { '<', '>', '|', '"', '\0' }) < 0 ? exe : "";   /* a Windows full path: a drive or a share */
        }
        // review: a share (\\server\x) or a mapped network drive is never looked at - off the VPN File.Exists waits long, and
        // "not there" only means "not reachable now": unknown, never "left behind"
        internal static bool IsUnc(string exe) { return (exe ?? "").StartsWith("\\\\", StringComparison.Ordinal) || (exe ?? "").StartsWith("//", StringComparison.Ordinal); }
        static readonly Dictionary<string, KeyValuePair<DateTime, bool>> driveSeen = new Dictionary<string, KeyValuePair<DateTime, bool>>(StringComparer.OrdinalIgnoreCase);
        static bool OnNetwork(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return false; if (IsUnc(exe)) return true;
            try
            {
                string root = Path.GetPathRoot(exe); if (string.IsNullOrEmpty(root)) return true;
                lock (driveSeen) { KeyValuePair<DateTime, bool> c; if (driveSeen.TryGetValue(root, out c) && (DateTime.UtcNow - c.Key).TotalSeconds < 30) return c.Value; }   /* review r3: each drive asked once per list, not twice per item (a sleeping CD drive spins up each time) */
                var d = new DriveInfo(root); bool away = d.DriveType == DriveType.Network || d.DriveType == DriveType.NoRootDirectory || !d.IsReady;
                lock (driveSeen) driveSeen[root] = new KeyValuePair<DateTime, bool>(DateTime.UtcNow, away);
                return away;
            }   /* review r2: a mapped drive not restored, an unplugged USB drive - not here now, unknown, never "gone" */
            catch (Exception e) { if (e is OutOfMemoryException) throw; return true; }   /* can't tell: treated as network - unknown, never "gone" */
        }
        static bool Missing(string exe) { try { return !string.IsNullOrEmpty(exe) && !OnNetwork(exe) && Path.IsPathRooted(exe) && !File.Exists(exe); } catch (ArgumentException) { return false; } }
        static string Publisher(string exe)
        {
            try { if (string.IsNullOrEmpty(exe)) return ""; if (OnNetwork(exe)) return "on a network drive - not checked"; if (!File.Exists(exe)) return ""; var v = FileVersionInfo.GetVersionInfo(exe); return (v.CompanyName ?? "").Trim() != "" ? v.CompanyName.Trim() : "no publisher named"; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return ""; }
        }
        // 22 Dec: a shortcut or a program with no publisher to read is a reading, not a sensor that is missing (Trust calls an empty value that)
        internal static string PublisherSaid(string who) { return string.IsNullOrEmpty(who) ? "publisher not given" : who; }
        static double Ms(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        static string Secs(double s) { return s >= 90 ? (int)(s / 60) + " min " + (int)(s % 60) + " s" : Math.Round(s) + " s"; }
        // 1 = worth a look: many apps, a slow start (over 90 s), or an entry left behind. A slow start is never "a problem" alone.
        // 22 Dec (numbers): "today", "yesterday" and "N days ago" are days of the calendar - counted in 24-hour spans, last night's
        // update was "today" and one from 20 Dec still "yesterday" on 22 Dec
        internal static int DaysAgo(DateTime at, DateTime now) { return Math.Max(0, (int)Math.Round((now.Date - at.Date).TotalDays)); }
        internal static string DaysText(DateTime at, DateTime now) { int d = DaysAgo(at, now); return d == 0 ? "today" : d == 1 ? "yesterday" : d.ToString(CultureInfo.CurrentCulture) + " days ago"; }
        internal static int StartupLevel(int on, double bootSec, int gone) { return on > Limits.StartApps || (!double.IsNaN(bootSec) && bootSec > 90) || gone > 0 ? 1 : 0; }
        internal static string StartupVerdict(int on, double bootSec, int gone)
        {
            var parts = new List<string>();
            if (!double.IsNaN(bootSec)) parts.Add("start-up took " + Secs(bootSec));
            parts.Add(on + (on == 1 ? " app starts" : " apps start") + " with Windows");
            if (gone > 0) parts.Add(gone + " left behind by removed apps");
            string s = string.Join(" · ", parts); return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        // ================================================================== bsod: blue screens and sudden restarts (30 days)
        // 1001 BugCheck (the blue screen and its code), 41 Kernel-Power (restarted without shutting down cleanly)
        public static List<string[]> BlueScreens()
        {
            var he = HwErrors.Get();   /* 21 Dec: the one hardware-error reader - the same counts as My PC › Hardware */
            if (he == null || !he.Read) return new List<string[]> { R(3, "System log", he == null ? "couldn't be read" : he.Err, "", "w") };
            return BsodRows(he.Bsod.OrderByDescending(e => e.Item1).ToList(), he.Capped);
        }
        // pure, for the self-test: (when, event id, code text) newest first -> rows
        internal static List<string[]> BsodRows(List<Tuple<DateTime, int, string>> evs, bool capped = false)
        {
            var rows = new List<string[]>();
            var blue = evs.Where(e => e.Item2 == 1001).Select(e => Tuple.Create(e.Item1, Code(e.Item3))).ToList();
            // review: a 41 with a code but no 1001 near it is a blue screen whose report wasn't written (no dump) - still counted
            foreach (var e in evs.Where(e => e.Item2 == 41 && Code(e.Item3) != 0))
                if (!blue.Any(b => Math.Abs((b.Item1 - e.Item1).TotalMinutes) <= 15)) blue.Add(Tuple.Create(e.Item1, Code(e.Item3)));
            blue = blue.OrderByDescending(b => b.Item1).ToList();
            // a 41 with a bug check code is the same blue screen seen again after the restart; only the ones with none are sudden power-offs
            var cut = evs.Where(e => e.Item2 == 41 && (Code(e.Item3) == 0)).Select(e => e.Item1).ToList();
            var same = blue.GroupBy(b => b.Item2).Where(g => g.Count() >= 2).OrderByDescending(g => g.Count()).FirstOrDefault();
            int lv = Math.Max(Limits.BlueScreens(blue.Count), cut.Count > 0 ? 1 : 0);
            string v = blue.Count == 0 && cut.Count == 0 ? "No blue screens and no sudden restarts in 30 days"
                     : (blue.Count > 0 ? blue.Count + (blue.Count == 1 ? " blue screen" : " blue screens") : "no blue screens") + (cut.Count > 0 ? " · " + cut.Count + " sudden " + (cut.Count == 1 ? "restart" : "restarts") + " (power lost or held power button)" : "") + " in 30 days"
                       + (same != null ? " - the same code " + same.Count() + " times: " + Name(same.Key) : "");
            if (capped) v = "at least " + v + " (the newest 500 hardware records were read)";   /* T96-3: the log read stops at 500 (HwErrors) */
            rows.Add(R(lv, "Verdict", v, same != null ? Hint(same.Key) : blue.Count > 0 ? Hint(blue[0].Item2) : cut.Count > 0 ? "Restarts without a blue screen: power cut, a loose cable, or a battery or power supply that gives up under load." : "", "w"));
            foreach (var b in blue.Take(12)) rows.Add(R(Limits.BlueScreens(blue.Count), PcKnows.Fmt(b.Item1, "ddd d MMM HH:mm"), Name(b.Item2), Hint(b.Item2), "w"));
            if (blue.Count > 12) rows.Add(R(3, "Earlier blue screens", "+" + (blue.Count - 12).ToString(CultureInfo.InvariantCulture) + " more, the oldest on " + PcKnows.Fmt(blue[blue.Count - 1].Item1, "ddd d MMM"), "", "w"));   /* T95-5: the rest are said, with the first one */
            foreach (var c in cut.Take(6)) rows.Add(R(1, PcKnows.Fmt(c, "ddd d MMM HH:mm"), "restarted without shutting down", "", "w"));
            if (cut.Count > 6) rows.Add(R(3, "Earlier sudden restarts", "+" + (cut.Count - 6).ToString(CultureInfo.InvariantCulture) + " more, the oldest on " + PcKnows.Fmt(cut[cut.Count - 1], "ddd d MMM"), "", "w"));
            return rows;
        }
        // "0x0000009f (0x0000000000000003, ...)" or a decimal "159" -> 0x9F
        internal static long Code(string s)
        {
            s = (s ?? "").Trim(); if (s == "") return 0;
            var m = Regex.Match(s, @"^0x([0-9a-fA-F]+)"); long v;
            if (m.Success) return long.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? v : 0;
            return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
        static readonly Dictionary<long, string[]> Codes = new Dictionary<long, string[]> {
            { 0x0A, new[] { "IRQL_NOT_LESS_OR_EQUAL", "driver" } }, { 0x1A, new[] { "MEMORY_MANAGEMENT", "memory" } }, { 0x1E, new[] { "KMODE_EXCEPTION_NOT_HANDLED", "driver" } },
            { 0x3B, new[] { "SYSTEM_SERVICE_EXCEPTION", "driver" } }, { 0x50, new[] { "PAGE_FAULT_IN_NONPAGED_AREA", "memory" } }, { 0x7A, new[] { "KERNEL_DATA_INPAGE_ERROR", "disk" } },
            { 0x7E, new[] { "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "driver" } }, { 0x9F, new[] { "DRIVER_POWER_STATE_FAILURE", "sleep" } }, { 0xC2, new[] { "BAD_POOL_CALLER", "driver" } },
            { 0xD1, new[] { "DRIVER_IRQL_NOT_LESS_OR_EQUAL", "driver" } }, { 0xEF, new[] { "CRITICAL_PROCESS_DIED", "windows" } }, { 0x101, new[] { "CLOCK_WATCHDOG_TIMEOUT", "hardware" } },
            { 0x116, new[] { "VIDEO_TDR_FAILURE", "graphics" } }, { 0x124, new[] { "WHEA_UNCORRECTABLE_ERROR", "hardware" } }, { 0x133, new[] { "DPC_WATCHDOG_VIOLATION", "driver" } },
            { 0x139, new[] { "KERNEL_SECURITY_CHECK_FAILURE", "driver" } }, { 0x1000007E, new[] { "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "driver" } }, { 0x1000008E, new[] { "KERNEL_MODE_EXCEPTION_NOT_HANDLED", "driver" } } };
        internal static string Name(long c) { string[] n; return (Codes.TryGetValue(c, out n) ? n[0] + " " : "") + "(0x" + c.ToString("X", CultureInfo.InvariantCulture) + ")"; }
        internal static string Hint(long c)
        {
            string[] n; string kind = Codes.TryGetValue(c, out n) ? n[1] : "";
            switch (kind)
            {
                case "driver": return "Usually a driver. Drivers, device problems and USB history shows what changed around that day.";
                case "memory": return "Often memory (or a driver using it badly) - Windows Memory Diagnostic tests the memory at the next restart.";
                case "disk": return "Windows couldn't read from the drive - Disk: who, health, space checks the drive's health.";
                case "sleep": return "A device didn't wake up or go to sleep in time - often a Wi-Fi, USB or graphics driver.";
                case "graphics": return "The graphics driver stopped answering - update it from the maker's site (NVIDIA, AMD, Intel).";
                case "hardware": return "The hardware reported the error itself - heat, overclocking, or a failing part.";
                case "windows": return "A Windows process ended unexpectedly - often damaged system files or a bad update.";
                default: return "Search the code with the maker's name of your PC - the same code twice points at one cause.";
            }
        }

        // ================================================================== printer: why it won't print
        public sealed class Prn { public string Name = "", Port = ""; public bool Default, Offline, Network; public int Status, Error, Jobs, StuckJobs; }
        public static List<string[]> Printers()
        {
            var list = new List<Prn>(); string spooler = "";
            try
            {
                using (var s = Native.Searcher("SELECT Name, Default, PrinterStatus, DetectedErrorState, WorkOffline, PortName, Network FROM Win32_Printer"))
                    using (var col = s.Get()) foreach (System.Management.ManagementObject o in col) using (o)
                        list.Add(new Prn { Name = Convert.ToString(o["Name"], CultureInfo.InvariantCulture) ?? "", Port = Convert.ToString(o["PortName"], CultureInfo.InvariantCulture) ?? "", Default = o["Default"] is bool && (bool)o["Default"],
                                           Offline = o["WorkOffline"] is bool && (bool)o["WorkOffline"], Network = o["Network"] is bool && (bool)o["Network"], Status = I(o["PrinterStatus"]), Error = I(o["DetectedErrorState"]) });
                using (var s = Native.Searcher("SELECT Name, JobStatus, StatusMask, TimeSubmitted FROM Win32_PrintJob"))
                    using (var col = s.Get()) foreach (System.Management.ManagementObject o in col) using (o)
                    {
                        string n = Convert.ToString(o["Name"], CultureInfo.InvariantCulture) ?? ""; int c = n.LastIndexOf(','); var p = list.FirstOrDefault(x => c > 0 && x.Name == n.Substring(0, c)); if (p == null) continue;
                        p.Jobs++; if (Stuck(o["StatusMask"] == null ? 0 : I(o["StatusMask"]), Convert.ToString(o["JobStatus"], CultureInfo.InvariantCulture))) p.StuckJobs++;
                    }
                using (var s = Native.Searcher("SELECT State FROM Win32_Service WHERE Name='Spooler'"))
                    using (var col = s.Get()) foreach (System.Management.ManagementObject o in col) using (o) spooler = Convert.ToString(o["State"], CultureInfo.InvariantCulture) ?? "";
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("printers: " + e.Message); if (list.Count > 0 && spooler == "") spooler = "unread";   /* 19 Dec (T25-4): the queue or the Spooler wasn't read - no "nothing stuck" */ if (list.Count == 0) return new List<string[]> { R(3, "Printers", "Windows didn't list them: " + e.Message, "", "w") }; }
            var reach = new Dictionary<string, bool>(); var until = DateTime.UtcNow.AddSeconds(8);   /* review: at most 5 printers, 8 s in all */
            foreach (var p in list.Where(x => !Virtual(x.Name)).OrderByDescending(x => x.Default).Take(5))
            {
                if (DateTime.UtcNow > until) break;
                string ip = PortIp(p.Port); if (ip == "" || reach.ContainsKey(p.Name)) continue;
                bool ok = false, all3 = true; foreach (int port in new[] { 9100, 631, 515 }) { if (DateTime.UtcNow > until) { all3 = false; break; } if (Tcp(ip, port)) { ok = true; break; } }
                if (ok || all3) reach[p.Name] = ok;   /* a printer not fully tried in time isn't called unreachable */
            }
            return PrinterRows(list, spooler, reach);
        }
        // a job that won't print by itself. The words are in Windows' own language, so its number comes first: 1 paused, 2 error, 32 offline, 512 blocked
        internal static bool Stuck(int mask, string words)
        {
            string st = (words ?? "").ToLowerInvariant(); return (mask & (1 | 2 | 32 | 512)) != 0 || st.Contains("error") || st.Contains("paused") || st.Contains("blocked") || st.Contains("offline");
        }
        static int I(object o) { try { return o == null ? 0 : Convert.ToInt32(o, CultureInfo.InvariantCulture); } catch (FormatException) { return 0; } catch (InvalidCastException) { return 0; } catch (OverflowException) { return 0; } }
        static bool Tcp(string ip, int port)
        {
            try { using (var c = new TcpClient()) { var t = c.BeginConnect(ip, port, null, null); bool ok; var twh = t.AsyncWaitHandle; bool fin = twh.WaitOne(1200); ok = fin && c.Connected; if (fin || !Toolkit.OnMono) twh.Close(); try { if (ok) c.EndConnect(t); } catch (SocketException) { ok = false; } return ok; } }
            catch (SocketException) { return false; } catch (ObjectDisposedException) { return false; }
        }
        // the printer's own address in its port name: "IP_192.168.1.40", "192.168.1.40", "192.168.1.40_1" (WSD and USB ports have none)
        internal static string PortIp(string port)
        {
            var m = Regex.Match(port ?? "", @"(?<![\d.])(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})(?![\d.])"); System.Net.IPAddress a;
            return m.Success && System.Net.IPAddress.TryParse(m.Groups[1].Value, out a) ? m.Groups[1].Value : "";
        }
        internal static bool Virtual(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("pdf") || n.Contains("xps") || n.Contains("onenote") || n == "fax" || n.StartsWith("fax ", StringComparison.Ordinal) || n.Contains("send to ");
        }
        static readonly string[] Errs = { "", "", "", "low on paper", "out of paper", "low on toner", "out of toner", "a door is open", "paper jam", "offline", "asks for service", "output tray full" };
        // pure, for the self-test
        internal static List<string[]> PrinterRows(List<Prn> list, string spooler, Dictionary<string, bool> reach)
        {
            var rows = new List<string[]>(); var real = list.Where(p => !Virtual(p.Name)).OrderByDescending(p => p.Default).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            bool unread = spooler == "unread"; if (unread) spooler = "";
            bool spOk = spooler == "" || spooler.Equals("Running", StringComparison.OrdinalIgnoreCase);
            var probs = new List<Tuple<Prn, string>>();
            foreach (var p in real)
            {
                bool r; string why = Problem(p, reach.TryGetValue(p.Name, out r) ? (bool?)r : null);
                probs.Add(Tuple.Create(p, why));
            }
            var first = !spOk ? null : probs.FirstOrDefault(x => (PrnLv(x.Item2) == 1 || PrnLv(x.Item2) == 2) && x.Item1.Default) ?? probs.FirstOrDefault(x => PrnLv(x.Item2) == 1 || PrnLv(x.Item2) == 2)
                        ?? probs.FirstOrDefault(x => PrnLv(x.Item2) == 3 && x.Item1.Default);
            string verdict = !spOk ? "The print service (Spooler) is " + spooler.ToLowerInvariant() + " - nothing prints until it runs"
                           : real.Count == 0 ? "No printer is set up on this PC (only PDF and similar)"
                           : first != null ? first.Item1.Name + ": " + first.Item2 : (real.Any(p => p.Default) ? real.First(p => p.Default).Name + " is ready" : "Printers look ready") + " - nothing stuck";
            if (unread && spOk && first == null) verdict = (real.Any(p => p.Default) ? real.First(p => p.Default).Name : "Printers") + ": no problem found - but the print queue or the Spooler couldn't be read";
            rows.Add(R(!spOk ? 2 : first != null ? PrnLv(first.Item2) : unread ? 3 : 0, "Verdict", verdict, !spOk ? "Restart the PC, or Services › Print Spooler › Start (may need IT)." : first != null ? Fix(first.Item2) : "", "w"));
            /* T96-6: the printer the verdict names is always in the list, and the rest are counted */
            var shown = probs.Take(10).ToList(); if (first != null && !shown.Contains(first)) { shown.RemoveAt(shown.Count - 1); shown.Insert(0, first); }
            if (probs.Count > shown.Count) rows.Add(R(3, "Printers", probs.Count + " in all - " + shown.Count + " shown, problems first", "", "w"));
            foreach (var x in shown)
                rows.Add(R(PrnLv(x.Item2), x.Item1.Name + (x.Item1.Default ? " (default)" : ""), x.Item2 != "" ? x.Item2 : "ready" + (x.Item1.Jobs > 0 ? " · " + x.Item1.Jobs + " waiting" : ""), "", "w"));
            int virt = list.Count - real.Count; if (virt > 0) rows.Add(R(3, "Not real printers", virt + " (PDF, XPS, OneNote) - left out", "", "w"));
            return rows;
        }
        static bool Minor(string why) { return why.StartsWith("low on", StringComparison.Ordinal); }   /* low paper or toner still prints */
        const string UnkWhy = "Windows can't tell its state - print a test page to be sure";
        static int PrnLv(string why) { return why == "" ? 0 : why == UnkWhy ? 3 : Minor(why) ? 1 : 2; }
        static string Problem(Prn p, bool? reachable)
        {
            if (p.StuckJobs > 0) return p.StuckJobs + (p.StuckJobs == 1 ? " document is stuck" : " documents are stuck") + " in the queue";
            if (p.Offline) return "set to Use printer offline";
            if (p.Error >= 3 && p.Error < Errs.Length && Errs[p.Error] != "") return Errs[p.Error];
            if (p.Status == 7) return "offline";
            if (p.Status == 6) return "stopped printing (Windows says so)";   /* 19 Dec (T94-1) */
            if (reachable == false) return "doesn't answer on the network";
            if (p.Status == 1 || p.Status == 2 || p.Error == 1) return UnkWhy;   /* "other" / "unknown": not shown as ready */
            return "";
        }
        static string Fix(string why)
        {
            if (why.Contains("stuck")) return "Settings › Bluetooth & devices › Printers › the printer › Open print queue › Cancel all, then print again.";
            if (why.Contains("Use printer offline")) return "Open the print queue › Printer menu › untick Use printer offline.";
            if (why.Contains("network")) return "Is it switched on and on the same network? A printer that got a new address needs its port updated (or re-add it).";
            if (why.Contains("paper") || why.Contains("toner") || why.Contains("jam") || why.Contains("door") || why.Contains("tray")) return "The printer itself needs a hand - its own screen says which.";
            return "Turn the printer off and on, then print a test page.";
        }
    }
}
