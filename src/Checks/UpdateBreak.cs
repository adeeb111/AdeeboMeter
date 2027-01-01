// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // ================================================================== What did Windows Update break?
    // Windows' own log of installed updates and drivers, set against AdeeboMeter's History (ping and outages per day):
    // the three days before each change against the three days after it. Says "started the day after ... and stayed",
    // never "the update caused it" - a provider can have a bad week that starts the same day. Read-only, nothing sent.
    static class UpdateBreak
    {
        public sealed class Change { public DateTime T; public string What = "", Kind = ""; }
        internal static string Undo(string kind) { return kind == "driver" ? L.T("Device Manager › the device › Driver › Roll Back Driver.") : kind == "app" ? L.T("Settings › Apps › Installed apps › the app › Uninstall.") : L.T("Settings › Windows Update › Update history › Uninstall updates."); }
        /* one change per day, naming everything that installed that day (shared by the tool and the background line) */
        internal static IEnumerable<Change> ByDay(List<Change> ch) { return ch.GroupBy(c => c.T.Date).Select(gr => new Change { T = gr.First().T, What = string.Join(", ", gr.Select(c => c.What).Distinct().Take(3)) + (gr.Select(c => c.What).Distinct().Count() > 3 ? " " + string.Format(L.T("and {0} more"), gr.Select(c => c.What).Distinct().Count() - 3) : "") /* T142-1: counted after the dedupe */, Kind = gr.Any(c => c.Kind == "driver") ? "driver" : gr.All(c => c.Kind == "app") ? "app" : "update" }); }   /* 1 Jan 2027: a Store app isn't in Windows' own list of updates */
        public sealed class DayStat { public DateTime D; public double Ping = double.NaN, Gw = double.NaN, Cpu = double.NaN, DiskMs = double.NaN; public int Drops, Minutes; }   /* 21 Dec: the PC's day too - its usual processor use and disk time */
        public sealed class Finding { public Change C; public double PingBefore = double.NaN, PingAfter = double.NaN, DropsBefore, DropsAfter, CpuBefore = double.NaN, CpuAfter = double.NaN, DiskBefore = double.NaN, DiskAfter = double.NaN; public string Pc = ""; public bool Strong, Stayed, Step; public int Lv = 3; public string Text = ""; }

        static readonly Dictionary<DateTime, DayStat> dayCache = new Dictionary<DateTime, DayStat>(); static readonly object k = new object();
        public static void Forget() { lock (k) dayCache.Clear(); }   /* hunters17: Delete all saved history leaves nothing behind in memory */
        public static List<DateTime> ChangeDays = new List<DateTime>();   /* for the week heatmap: days something was installed */
        public static string Strong = "";                                  /* one line for the Overview when a match is strong (empty = none) */

        public static string LastErr = "";
        public static List<Change> Changes(int days)
        {
            var l = new List<Change>(); string err; LastErr = "";
            foreach (var e in EvLog.Recent("System", "Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and EventID=19", days * 24, 800, out err)   /* 19 Dec (T99-2): room past a fortnight of Defender and Store events - the cap came before the filter */.Where(x => x.Text.IndexOf("Installation Successful", StringComparison.OrdinalIgnoreCase) >= 0 || EvLog.Field(x.Xml, "updateTitle") != ""))
            {
                string t = EvLog.Field(e.Xml, "updateTitle");
                if (Defender(t)) continue;   /* Defender's definitions arrive every day: they'd match any bad week, and they don't touch networking */
                string app = StoreApp(t);   /* 28 Nov: Microsoft Store apps arrive through the same event - "9NKSQGP7F2NH-5319275A.WhatsAppDesktop" */
                l.Add(new Change { T = e.T, What = app != null ? string.Format(L.T("{0} (Microsoft Store app)"), app) : t != "" ? Short(t) : L.T("a Windows update"),   /* i18n ML-4: what was installed, in the app's language */ Kind = app != null ? "app" : "update" });
            }
            if (!string.IsNullOrEmpty(err)) LastErr = err;   /* review 1.1.6 P3 #15 */
            foreach (var e in EvLog.Recent("System", "Provider[@Name='Microsoft-Windows-UserPnp'] and EventID=20001", days * 24, 600, out err))   /* T99-2: USB plugs don't crowd out a network driver */
            {
                // a driver that installed (status 0x0) for a device that can matter to the connection - not a USB stick,
                // a phone, a printer or a mouse being plugged in
                string text = Regex.Replace(e.Text ?? "", @"\s+", " ");
                if (!Regex.IsMatch(text, @"status:?\s*0x0+\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(text, @"\b0x0+\.")) continue;   /* L-267: 0x00000000 too */
                if (Regex.IsMatch(text, @"\b(USBSTOR|WPDBUSENUM|SWD\\WPDBUSENUM|HID|STORAGE|SCSI|USBPRINT|MONITOR|DISPLAY|BTHLEDEVICE|BTHENUM)\\", RegexOptions.IgnoreCase)) continue;
                l.Add(new Change { T = e.T, What = string.Format(L.T("driver: {0}"), Draw.Trunc(text, 90)), Kind = "driver" });
            }
            if (!string.IsNullOrEmpty(err) && LastErr == "") LastErr = err;
            return l.OrderBy(c => c.T).ToList();
        }
        // a Store package title -> the app's name: "9NKSQGP7F2NH-5319275A.WhatsAppDesktop" -> "WhatsAppDesktop", "9NBLGGH10PG8-MICROSOFT.PEOPLE" -> "People"; null when it isn't one
        public static string StoreApp(string t)
        {
            var m = Regex.Match(t ?? "", @"^[0-9A-Z]{12}-(?:[^.\s]+\.)?([A-Za-z0-9][A-Za-z0-9.]*)$"); if (!m.Success) return null;
            string n = m.Groups[1].Value; int dot = n.LastIndexOf('.'); if (dot >= 0 && dot < n.Length - 1) n = n.Substring(dot + 1);
            if (n == n.ToUpperInvariant()) n = n.Substring(0, 1) + n.Substring(1).ToLowerInvariant();
            return n;
        }
        public static bool Defender(string t) { return Regex.IsMatch(t ?? "", "Security Intelligence|Defender Antivirus|KB2267602|KB2461484", RegexOptions.IgnoreCase); }
        // "2026-11 Cumulative Update for Windows 11 Version 24H2 for x64-based Systems (KB5046617)" -> "KB5046617 (Cumulative Update)"
        public static string Short(string t)
        {
            var kb = Regex.Match(t, @"KB\d{6,8}"); string kind = Regex.IsMatch(t, "Cumulative", RegexOptions.IgnoreCase) ? "Cumulative Update" : Regex.IsMatch(t, "Defender|Security Intelligence", RegexOptions.IgnoreCase) ? "Defender definitions" : Regex.IsMatch(t, "\\.NET", RegexOptions.IgnoreCase) ? ".NET update" : Regex.IsMatch(t, "driver", RegexOptions.IgnoreCase) ? "driver" : "";
            return kb.Success ? kb.Value + (kind != "" ? " (" + kind + ")" : "") : Draw.Trunc(t, 80);
        }
        // one day from History: typical ping to the internet and to the router, and the outages that started that day
        // 22 Dec: the outages are the Outages page's own list (yours, sleep and a quiet router left out), read apart from the kept day so "That was me" counts at once
        public static DayStat Day(DateTime d) { var s = Kept(d); s.Drops = DropsOn(d.Date); return s; }
        static readonly object outK = new object(); static List<Outages.O> outs; static DateTime outsAt; static int outsDays;
        static int DropsOn(DateTime d)
        {
            int n = Math.Max(35, (int)(DateTime.Today - d).TotalDays + 1);
            lock (outK)
            {
                if (outs == null || outsDays < n || Math.Abs((DateTime.UtcNow - outsAt).TotalSeconds) > 60) { outs = Outages.Last(null, n); outsDays = n; outsAt = DateTime.UtcNow; }
                return outs.Count(o => o.From.Date == d);
            }
        }
        static string dayNet = "";
        static DayStat Kept(DateTime d)
        {
            string key = Brain.NetKey;   /* 1 Jan 2027: only this network, outside a VPN - days at a cottage or on a hotspot looked like an update's damage */
            lock (k) { if (key != dayNet) { dayCache.Clear(); dayNet = key; } DayStat c; if (d < DateTime.Today && dayCache.TryGetValue(d, out c)) return c; }
            var s = new DayStat { D = d };
            try
            {
                var day = History.Load(d);
                var here = day.M.Where((r, i) => IspReport.OnLine(day, i, key)).ToList(); var net = here.Where(r => r.Length > 6 && !double.IsNaN(r[6])).Select(r => r[6]).ToList(); var gw = here.Where(r => r.Length > 5 && !double.IsNaN(r[5])).Select(r => r[5]).ToList();
                s.Minutes = day.M.Count; if (net.Count >= 30) s.Ping = Journey.Median(net); if (gw.Count >= 30) s.Gw = Journey.Median(gw);
                var cpu = day.M.Where(r => r.Length > 2 && !double.IsNaN(r[2])).Select(r => r[2]).ToList(); if (cpu.Count >= 30) s.Cpu = Journey.Median(cpu);
                var dm = day.Pc.Where(r => r.Length > 0 && !double.IsNaN(r[0])).Select(r => r[0]).ToList(); if (dm.Count >= 30) s.DiskMs = Journey.Median(dm);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("update break day: " + e.Message); }
            lock (k) { if (d < DateTime.Today && s.Minutes > 0 && key == dayNet) dayCache[d] = s; }
            return s;
        }
        // the three days before a change against the three days after it (the day itself is mixed, so it's left out)
        public static Finding Compare(Change c, Func<DateTime, DayStat> day)
        {
            var f = new Finding { C = c }; var d0 = c.T.Date;
            var before = Enumerable.Range(1, 3).Select(i => day(d0.AddDays(-i))).Where(s => !double.IsNaN(s.Ping)).ToList();
            var after = Enumerable.Range(1, 3).Select(i => day(d0.AddDays(i))).Where(s => s.D <= DateTime.Today && !double.IsNaN(s.Ping)).ToList();
            if (before.Count < 2 || after.Count < 1) { f.Text = string.Format(L.T("not enough History around it to compare ({0} day(s) before, {1} after)"), before.Count, after.Count); return f; }
            f.PingBefore = Journey.Median(before.Select(s => s.Ping).ToList()); f.PingAfter = Journey.Median(after.Select(s => s.Ping).ToList());
            f.DropsBefore = before.Average(s => s.Drops); f.DropsAfter = after.Average(s => s.Drops);
            bool pingUp = f.PingAfter >= f.PingBefore * 2 && f.PingAfter - f.PingBefore >= 10, dropsUp = f.DropsAfter >= f.DropsBefore + 2;
            bool someUp = (f.PingAfter >= f.PingBefore * 1.4 && f.PingAfter - f.PingBefore >= 6) || f.DropsAfter >= f.DropsBefore + 1;
            // "stayed": the newest day with data is still as bad - a one-day blip isn't a broken update
            var last = Enumerable.Range(0, 3).Select(i => day(DateTime.Today.AddDays(-i))).FirstOrDefault(s => !double.IsNaN(s.Ping));
            // a real step at the change: the day before it was still fine and the day after it was already worse. Without
            // that, an update installed after things went bad (or two days before) would be blamed.
            var dPrev = day(d0.AddDays(-1)); var dNext = day(d0.AddDays(1));
            bool prevOk = !double.IsNaN(dPrev.Ping) && dPrev.Ping < f.PingBefore * 1.4 + 3 && dPrev.Drops < f.DropsBefore + 1.5;
            bool nextBad = !double.IsNaN(dNext.Ping) && dNext.D <= DateTime.Today && ((pingUp && dNext.Ping >= f.PingBefore * 1.6) || (dropsUp && dNext.Drops >= f.DropsBefore + 1.5));
            f.Step = prevOk && nextBad;
            f.Strong = (pingUp || dropsUp) && after.Count >= 2 && f.Step;
            f.Stayed = last != null && last.D > d0 && f.Step && ((pingUp && last.Ping >= f.PingBefore * 1.6) || (dropsUp && last.Drops >= f.DropsBefore + 1));
            if (!f.Step && (pingUp || dropsUp)) { pingUp = false; dropsUp = false; someUp = true; }   /* worse around then, but it didn't start with this change */
            f.Lv = f.Strong ? 2 : pingUp || dropsUp || someUp ? 1 : 0;
            // 21 Dec (diagnosis): the PC's side - its usual processor use and disk time, the same three days each way
            Func<List<DayStat>, Func<DayStat, double>, double> med = (l, sel) => { var x = l.Select(sel).Where(v => !double.IsNaN(v)).ToList(); return x.Count >= 2 || (x.Count == 1 && l == after) ? Journey.Median(x) : double.NaN; };
            f.CpuBefore = med(before, z => z.Cpu); f.CpuAfter = med(after, z => z.Cpu); f.DiskBefore = med(before, z => z.DiskMs); f.DiskAfter = med(after, z => z.DiskMs);
            var pcp = new List<string>();
            if (!double.IsNaN(f.CpuBefore) && !double.IsNaN(f.CpuAfter) && f.CpuAfter >= f.CpuBefore + 12) pcp.Add(string.Format(L.T("processor {0}% → {1}%"), Math.Round(f.CpuBefore), Math.Round(f.CpuAfter)));
            if (!double.IsNaN(f.DiskBefore) && !double.IsNaN(f.DiskAfter) && f.DiskAfter >= f.DiskBefore * 2 && f.DiskAfter - f.DiskBefore >= 8) pcp.Add(string.Format(L.T("disk {0} ms → {1} ms"), Math.Round(f.DiskBefore), Math.Round(f.DiskAfter)));
            if (pcp.Count > 0) f.Pc = string.Join(" · ", pcp);
            Func<double, string> ms = v => v.ToString("0", CultureInfo.CurrentCulture) + " ms"; Func<double, string> dr = v => v.ToString("0.#", CultureInfo.CurrentCulture);
            // i18n ML-4: the verdict in the app's language - each sentence is one table line with the numbers as {0}
            string nums = string.Format(L.T("ping {0} → {1} · drops a day {2} → {3}"), ms(f.PingBefore), ms(f.PingAfter), dr(f.DropsBefore), dr(f.DropsAfter));
            f.Text = f.Lv == 0 ? string.Format(L.T("no change after it - {0}"), nums)
                   : string.Format(f.Strong ? L.T("things got clearly worse starting the day after - {0}") : f.Step ? L.T("a little worse after it - {0}") : L.T("worse around then, but it didn't start with this change - {0}"), nums) + (f.Stayed ? L.T(" - and it's still like that") : f.Strong ? L.T(" - since then it has settled") : "");
            if (f.Pc != "") { f.Text = f.Lv == 0 ? string.Format(L.T("the network didn't change, but this PC got slower after it - {0}"), f.Pc) + " · " + nums : f.Text + " · " + string.Format(L.T("this PC too: {0}"), f.Pc); if (f.Lv == 0) f.Lv = 1; }
            return f;
        }

        // the strongest match; among equals the EARLIEST change - the newest one can't have started something that was already
        // there. The Doctor's suspect uses this too, so the two pages never blame different changes (QA 29 Nov CORE-M1).
        public static Finding Worst(IEnumerable<Finding> fs)
        {
            return fs.Where(f => f != null && (f.Lv == 1 || f.Lv == 2)).OrderByDescending(f => f.Lv).ThenByDescending(f => f.Stayed).ThenBy(f => f.C.T).FirstOrDefault();
        }

        public static List<string[]> Run()
        {
            var rows = new List<string[]>();
            var ch = Changes(14);
            if (!Cfg.History)
            {
                rows.Add(R(3, "History is off", L.T("AdeeboMeter needs a few days of History to compare before and after. Turn it on in Settings › History & data. Until then, this only lists what was installed."), "", "i"));
                foreach (var c in ch.OrderByDescending(c => c.T).Take(20)) rows.Add(R(3, c.T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture), c.What, "", "w"));
                return rows;
            }
            if (ch.Count == 0 && LastErr != "") { rows.Add(R(3, "Verdict", L.T("couldn't read the Windows event log, so this can't tell what was installed"), LastErr, "w")); return rows; }
            if (ch.Count == 0)
            {   /* review: "nothing installed" is Fine only when updates are known to run - a turned-off or unreadable Windows Update service says nothing */
                int lv = NothingLevel(WuStart());
                rows.Add(lv == 0 ? R(0, "Verdict", L.T("nothing was installed in the last 14 days - if things got worse, it wasn't Windows Update"), "", "w")
                                 : R(3, "Verdict", L.T("nothing was installed in the last 14 days - couldn't tell if updates run"), L.T("The Windows Update service is turned off or couldn't be read."), "w"));
                return rows;
            }
            // one finding per day (several updates often land together)
            var byDay = ByDay(ch).OrderByDescending(c => c.T).ToList();
            var fs = byDay.Select(c => Compare(c, Day)).ToList();
            var worst = Worst(fs);
            int alsoStrong = worst != null && worst.Strong ? fs.Count(f => f.Strong && f != worst && Math.Abs((f.C.T.Date - worst.C.T.Date).TotalDays) <= 2) : 0;
            if (worst == null && fs.All(f => f.Lv == 3)) rows.Add(R(3, "Verdict", L.T("not enough History yet to compare - AdeeboMeter needs about two days before and one day after an install"), L.T("Come back in a few days."), "w"));   /* review 1.1.6 P3 #6 */
            else if (worst == null && fs.Any(f => f.Lv == 3)) rows.Add(R(0, "Verdict", string.Format(L.T("{0} of {1} install days could be compared: none changed your connection. The rest have too little History around them"), fs.Count(f => f.Lv != 3), byDay.Count), L.T("Compared with AdeeboMeter's History: three days before each install against three days after."), "w"));
            else if (worst == null) rows.Add(R(0, "Verdict", string.Format(L.T("none of the {0} install days changed your connection - ping and drops stayed the same before and after"), byDay.Count), L.T("Compared with AdeeboMeter's History: three days before each install against three days after."), "w"));
            else rows.Add(R(worst.Lv, "Verdict", string.Format(worst.Strong ? L.T("Things got worse starting the day after {0} ({1}): {2}") : L.T("A small change after {0} ({1}): {2}"), worst.C.What, worst.C.T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture), worst.Text), (alsoStrong > 0 ? L.T("Something else was installed within two days of it too, so it could be either.") + " " : "") + string.Format(L.T("It started then - that's not proof it's the cause (your provider can have a bad week too). To test it: {0} If it gets better, that was it."), Undo(worst.C.Kind)), "w"));
            foreach (var f in fs) rows.Add(R(f.Lv, f.C.T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture) + " · " + (f.C.Kind == "driver" ? L.T("driver") : f.C.Kind == "app" ? L.T("app") : L.T("update")), f.C.What + " - " + f.Text, "", "w"));
            rows.Add(R(3, "How", L.T("Typical ping to the internet and outages per day from History, three days before each install against three days after. The install day itself is left out."), "", "i"));
            return rows;
        }
        // in the background, at most once an hour: the install days for the week heatmap, and a line for the Overview when a match is strong and still there
        static DateTime lastBg = DateTime.MinValue; static volatile bool bgBusy;
        public static void Background()
        {
            if (bgBusy || (DateTime.UtcNow - lastBg).TotalMinutes < 60) return; bgBusy = true; lastBg = DateTime.UtcNow;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    var ch = Changes(14); ChangeDays = ch.Select(c => c.T.Date).Distinct().ToList();
                    string s = "";
                    if (Cfg.History)
                        foreach (var c in ByDay(ch).OrderBy(x => x.T))   /* earliest first; 19 Dec (T64-1): every change of that day is named, not only the first */
                        { var f = Compare(c, Day); if (f.Strong && f.Stayed) { s = string.Format(L.T("Your connection got worse the day after {0} installed ({1}) and stayed that way"), c.What, c.T.ToString(AdeeboMeter.Draw.Loc("ddd"), CultureInfo.CurrentCulture)); break; } }
                    Strong = s;
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("update break: " + e.Message); }
                finally { bgBusy = false; }
            });
        }
        // the Windows Update service's start type (2 automatic, 3 manual, 4 off), -1 when it can't be read - no admin needed
        internal static int WuStart()
        {
            try
            {
                using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)) using (var k = b.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\wuauserv"))
                { var v = k == null ? null : k.GetValue("Start"); return v is int ? (int)v : -1; }
            }
            catch (System.Security.SecurityException) { return -1; } catch (UnauthorizedAccessException) { return -1; } catch (System.IO.IOException) { return -1; }
        }
        internal static int NothingLevel(int wuStart) { return wuStart == 2 || wuStart == 3 ? 0 : 3; }   /* updates run: automatic or manual (Windows starts it when needed) */
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
    }
}
