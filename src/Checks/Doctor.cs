// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // Network Doctor (PLAN-1.1.7 D1 + D6, 28 Nov): "it broke after something changed". What changed on this PC (Windows
    // updates, drivers, hardware coming and going, restarts and crashes, and a daily snapshot of the network settings,
    // apps, services, startup items and scheduled tasks), lined up against how each day went (typical ping, drops). The
    // change that lines up best is named as a SUSPECT with its evidence - never as a fact. No admin rights: what Windows
    // hides is simply not in the snapshot. Everything stays on this PC, and only while History is on.
    static class Doctor
    {
        public sealed class Item { public DateTime T; public string Kind = "", What = ""; public UpdateBreak.Finding F; public bool DayOnly; public DateTime Since; }   /* DayOnly: a daily-snapshot difference - the day is known, the time isn't (QA AM-CG-117-010); Since: the snapshot before it (the change landed after that one) */
        public sealed class Result
        {
            public List<UpdateBreak.DayStat> Days = new List<UpdateBreak.DayStat>();
            public List<Item> Changes = new List<Item>();
            public Item Suspect; public string Why = ""; public bool Capped;   /* T99-6: a read hit its cap - counts are "at least" */
            public string WhyT; public int DataDays;   /* 28 Nov: Why with {0} in place of the day count - the page translates this one (Why stays English for reports) */
            public DateTime At = DateTime.Now; public int Snapshots;
            public bool LogErr;   /* QA 29 Nov CORE-ML11: a Windows event log read failed, so the changes list may be short */
        }

        static string Dir { get { return Path.Combine(Program.DataDir, "doctor"); } }
        public static void ClearSnapshots() { try { if (Directory.Exists(Dir)) foreach (var f in Directory.GetFiles(Dir, "snap-*.txt")) File.Delete(f); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("doctor clear: " + e.Message); } }   /* hunters17: they're history too */
        static string SnapFile(DateTime d) { return Path.Combine(Dir, "snap-" + d.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".txt"); }

        // ---------- the daily snapshot ("Windows Git"): one sorted text file a day, "section | key | value"
        public static List<string> Snapshot()
        {
            var l = new List<string>(); missed = new HashSet<string>(StringComparer.Ordinal);   /* 19 Dec (T12-10): sections that couldn't be read whole */
            Action<string, string, string> add = (sec, key, val) => { key = Clean(key); if (key != "") l.Add(sec + " | " + key + " | " + Clean(val)); };
            try
            {
                foreach (var ni in AdeeboMeter.Nics.All())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var p = ni.GetIPProperties();
                    add("Adapter", ni.Description, ni.OperationalStatus + (ni.Speed > 0 ? " " + (ni.Speed / 1000000).ToString(CultureInfo.InvariantCulture) + " Mb/s" : ""));
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var g in p.GatewayAddresses) add("Router", ni.Description, g.Address.ToString());
                    foreach (var d in p.DnsAddresses) add("DNS", ni.Description + " " + d.ToString(), "in use");
                }
            }
            catch (Exception e) { if (!(e is NetworkInformationException || e is InvalidOperationException)) throw; missed.Add("Adapter"); missed.Add("Router"); missed.Add("DNS"); }
            Reg("Proxy", Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", (k, n, v) => { if (n == "ProxyEnable" || n == "ProxyServer" || n == "AutoConfigURL") add("Proxy", n, v); });
            try { string hosts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts"); if (File.Exists(hosts)) foreach (var line in File.ReadLines(hosts).Where(z => z.Trim() != "" && !z.TrimStart().StartsWith("#", StringComparison.Ordinal)).Take(300)) {   /* hunters17: a blocklist hosts file (100,000 lines) stays a few hundred lines in a snapshot */ var t = line.Trim(); if (t != "" && !t.StartsWith("#", StringComparison.Ordinal)) add("Hosts file", t, "entry"); } }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; missed.Add("Hosts file"); }   /* 20 Dec: the same name as its lines ("Hosts" never matched, so a hosts file that couldn't be read looked unchanged) */
            foreach (var prof in new[] { "DomainProfile", "StandardProfile", "PublicProfile" })
                Reg("Firewall", Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + prof, (k, n, v) => { if (n == "EnableFirewall") add("Firewall", prof.Replace("Profile", "") == "Standard" ? "Private" : prof.Replace("Profile", ""), v == "1" ? "on" : "off"); });
            /* 19 Dec (T144-2): the policy values win over the PC's own - a change there is a change too */
            Reg("Proxy", Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CurrentVersion\Internet Settings", (k, n, v) => { if (n == "ProxyEnable" || n == "ProxyServer" || n == "AutoConfigURL" || n == "ProxySettingsPerUser") add("Proxy", n + " (policy)", v); });
            Reg("Proxy", Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\CurrentVersion\Internet Settings", (k, n, v) => { if (n == "ProxyEnable" || n == "ProxyServer" || n == "AutoConfigURL") add("Proxy", n + " (policy)", v); });
            foreach (var prof in new[] { "DomainProfile", "StandardProfile", "PublicProfile" })
                Reg("Firewall", Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\WindowsFirewall\" + prof, (k, n, v) => { if (n == "EnableFirewall") add("Firewall", (prof.Replace("Profile", "") == "Standard" ? "Private" : prof.Replace("Profile", "")) + " (policy)", v == "1" ? "on" : "off"); });
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (var path in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                    Subkeys("App", root, path, k => { string n = Convert.ToString(k.GetValue("DisplayName", ""), CultureInfo.InvariantCulture); object sc = k.GetValue("SystemComponent"); if (n != "" && !(sc is int && (int)sc == 1))   /* T12-10: present-but-0 is an app, as in Unwanted */ add("App", n, Convert.ToString(k.GetValue("DisplayVersion", ""), CultureInfo.InvariantCulture)); });
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                Reg("Starts with Windows", root, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", (k, n, v) => add("Starts with Windows", n, Path.GetFileName(Regex.Match(v ?? "", "^\"?([^\"]+?\\.exe)").Groups[1].Value)));
            // services, from the registry (no extra library, no admin): Win32 services only (Type 0x10 / 0x20), with how they start
            Subkeys("Service", Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services", k =>
            {
                int type, start; try { type = Convert.ToInt32(k.GetValue("Type", 0), CultureInfo.InvariantCulture); start = Convert.ToInt32(k.GetValue("Start", 3), CultureInfo.InvariantCulture); } catch (FormatException) { return; } catch (InvalidCastException) { return; } catch (OverflowException) { return; }
                if ((type & 0x30) == 0) return;
                string dn = Convert.ToString(k.GetValue("DisplayName", ""), CultureInfo.InvariantCulture); if (dn == "" || dn.StartsWith("@", StringComparison.Ordinal)) dn = Path.GetFileName(k.Name);
                add("Service", dn, start == 2 ? "automatic" : start == 3 ? "manual" : start == 4 ? "disabled" : "boot");
            });
            // scheduled tasks: the task folder lists the ones this user may read (no admin) - only names, never their contents
            // - and the subfolders too, where nearly all of them live ("Microsoft\Windows\..."), one folder at a time so a folder
            // this user can't read is skipped, not the rest (QA 29 Nov CORE-M2)
            string tdir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\Tasks");
            var tq = new Stack<string>(); tq.Push(tdir); int tasks = 0;
            while (tq.Count > 0 && tasks < 5000)
            {
                string dir = tq.Pop();
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.EnumerateFiles(dir)) { if (++tasks > 5000) break; add("Scheduled task", f.Substring(tdir.Length).TrimStart('\\'), "present"); }
                    foreach (var sub in Directory.EnumerateDirectories(dir)) tq.Push(sub);
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)) throw; missed.Add("Scheduled task"); }
            }
            if (tasks >= 5000) missed.Add("Scheduled task");   /* cut at 5,000: a later day's list isn't comparable */
            foreach (var mz in missed) l.Add("~unread | " + mz + " | ");
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l.Distinct().ToList();
        }
        static string Clean(string s) { return Regex.Replace(s ?? "", @"[\r\n|]+", " ").Trim(); }
        [ThreadStatic] static HashSet<string> missed;
        static void Reg(string sec, RegistryKey root, string path, Action<RegistryKey, string, string> each)
        {
            try { using (var k = root.OpenSubKey(path)) if (k != null) foreach (var n in k.GetValueNames()) each(k, n, Convert.ToString(k.GetValue(n), CultureInfo.InvariantCulture)); }
            catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; if (missed != null) missed.Add(sec); }
        }
        static void Subkeys(string sec, RegistryKey root, string path, Action<RegistryKey> each)
        {
            try { using (var k = root.OpenSubKey(path)) if (k != null) foreach (var n in k.GetSubKeyNames()) { try { using (var s = k.OpenSubKey(n)) if (s != null) each(s); } catch (Exception e2) { if (!(e2 is System.Security.SecurityException || e2 is UnauthorizedAccessException || e2 is IOException)) throw; if (missed != null) missed.Add(sec); } } }
            catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; if (missed != null) missed.Add(sec); }
        }
        // once a day while History is on (the Doctor page asks too); 30 days kept
        public static void SnapToday()
        {
            if (!Cfg.History) return;
            try
            {
                string f = SnapFile(DateTime.Today); if (File.Exists(f)) return;
                Directory.CreateDirectory(Dir); SafeFile.WriteText(f, string.Join("\n", Snapshot()));
                foreach (var old in new DirectoryInfo(Dir).GetFiles("snap-*.txt").Where(x => x.LastWriteTime < ClockGuard.Cut(DateTime.Now.AddDays(-30)))) old.Delete();
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("doctor snapshot: " + e.Message); }
        }
        public static List<DateTime> SnapDays() { try { return Directory.Exists(Dir) ? new DirectoryInfo(Dir).GetFiles("snap-*.txt").Select(f => { DateTime d; return DateTime.TryParseExact(f.Name.Substring(5, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue; }).Where(d => d > DateTime.MinValue).OrderBy(d => d).ToList() : new List<DateTime>(); } catch (IOException) { return new List<DateTime>(); } }
        public static List<string> Load(DateTime d) { try { string f = SnapFile(d); return File.Exists(f) ? File.ReadAllLines(f).Where(z => z != "").ToList() : null; } catch (IOException) { return null; } }
        // a diff: "+ line" new, "- line" gone, "~ section | key | old -> new" changed
        public static List<string> Diff(List<string> a, List<string> b)
        {
            var out1 = new List<string>(); if (a == null || b == null) return out1;
            // 19 Dec (T12-10): a section either day couldn't read whole is left out of the comparison - its gaps aren't changes
            var skip = new HashSet<string>(a.Concat(b).Where(z => z.StartsWith("~unread | ", StringComparison.Ordinal)).Select(z => z.Substring(10).Split(new[] { " | " }, StringSplitOptions.None)[0]), StringComparer.Ordinal);
            Func<string, bool> keep = z => { if (z.StartsWith("~unread | ", StringComparison.Ordinal)) return false; int bar = z.IndexOf(" | ", StringComparison.Ordinal); return bar < 0 || !skip.Contains(z.Substring(0, bar)); };
            a = a.Where(keep).ToList(); b = b.Where(keep).ToList();
            Func<string, string> key = s => { int i = s.LastIndexOf(" | ", StringComparison.Ordinal); return i > 0 ? s.Substring(0, i) : s; };
            Func<string, string> val = s => { int i = s.LastIndexOf(" | ", StringComparison.Ordinal); return i > 0 ? s.Substring(i + 3) : ""; };
            // QA data ML-4: an adapter's negotiated link speed (Wi-Fi steps 866 -> 433 Mb/s with the signal) isn't a setting
            // anyone changed - adapters are compared without it
            Func<string, string> cmp = s => s.StartsWith("Adapter | ", StringComparison.Ordinal) ? key(s) + " | " + Regex.Replace(val(s), @" \d+ Mb/s$", "") : s;
            // a key can carry several lines (an adapter with two routers): one value each way is a change, otherwise each line
            // that came or went is listed (QA 29 Nov CORE-ML10 - only the first line used to be compared)
            var ka = a.GroupBy(key).ToDictionary(g => g.Key, g => g.ToList()); var kb = b.GroupBy(key).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var kv in kb)
            {
                List<string> old; if (!ka.TryGetValue(kv.Key, out old)) { foreach (var s in kv.Value) out1.Add("+ " + s); continue; }
                var oc = old.Select(cmp).ToList(); var nc = kv.Value.Select(cmp).ToList();
                var gone = old.Where(s => !nc.Contains(cmp(s))).ToList(); var came = kv.Value.Where(s => !oc.Contains(cmp(s))).ToList();
                if (gone.Count == 1 && came.Count == 1) out1.Add("~ " + kv.Key + " | " + val(gone[0]) + " -> " + val(came[0]));
                else { foreach (var s in came) out1.Add("+ " + s); foreach (var s in gone) out1.Add("- " + s); }
            }
            foreach (var kv in ka) if (!kb.ContainsKey(kv.Key)) foreach (var s in kv.Value) out1.Add("- " + s);            return out1.OrderBy(z => z.Substring(2), StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static string Plain(string d)
        {
            if (d.Length < 3) return d; var p = d.Substring(2).Split(new[] { " | " }, StringSplitOptions.None);
            string sec = p.Length > 0 ? p[0] : "", what = p.Length > 1 ? p[1] : "", v = p.Length > 2 ? p[2] : "";
            return d[0] == '+' ? sec + " added: " + what + (v != "" && v != "present" && v != "entry" && v != "in use" ? " (" + v + ")" : "")
                 : d[0] == '-' ? sec + " removed: " + what
                 : sec + " changed: " + what + " - " + v;
        }

        // of two readings of one change: the one with a step at it, else the stronger one, else the later day (as before)
        // nothing found: said only when everything was read and every change is old enough to compare (1 Jan 2027)
        internal static string NoSuspect(bool drops, bool logErr, bool fresh)
        {
            if (drops) return "Things went wrong, but no change came just before it. This can't tell the Wi-Fi, the router and the line apart.";
            if (logErr) return "Can't tell yet: the Windows event log couldn't be read, so a change may be missing from this list.";
            return fresh ? "Can't tell yet: the newest change is too recent to compare the days before and after it. Look again in two days." : "No change lines up with a worse network - nothing to suspect.";
        }
        internal static UpdateBreak.Finding Likelier(UpdateBreak.Finding early, UpdateBreak.Finding late)
        {
            if (early == null) return late; if (late == null) return early;
            if (early.Step != late.Step) return early.Step ? early : late;
            Func<UpdateBreak.Finding, int> lv = f => f.Lv == 1 || f.Lv == 2 ? f.Lv : f.Lv == 0 ? 0 : -1;
            return lv(early) > lv(late) ? early : late;
        }
        // ---------- everything put together, off the window thread
        public static Result Analyse(int days)
        {
            var r = new Result();
            for (int i = days - 1; i >= 0; i--) r.Days.Add(UpdateBreak.Day(DateTime.Today.AddDays(-i)));
            foreach (var c in UpdateBreak.Changes(days)) r.Changes.Add(new Item { T = c.T, Kind = c.Kind, What = c.What });
            string err; bool logErr = UpdateBreak.LastErr != "";
            // restarts and crashes: 6005 the event log started (a boot), 6008 the shutdown before it wasn't clean, 41 power lost
            var crashEv = EvLog.Recent("System", "EventID=6008 or EventID=41", days * 24, 40, out err); r.Capped |= crashEv.Capped;
            foreach (var e in crashEv) r.Changes.Add(new Item { T = e.T, Kind = "crash", What = e.Id == 41 ? "the PC lost power or stopped responding" : "the PC didn't shut down cleanly" });
            logErr |= !string.IsNullOrEmpty(err);
            var bootEv = EvLog.Recent("System", "EventID=6005", days * 24, 60, out err); r.Capped |= bootEv.Count > 40;
            int boots = 0; foreach (var e in bootEv) { boots++; if (boots <= 40) r.Changes.Add(new Item { T = e.T, Kind = "restart", What = "Windows started" }); }
            logErr |= !string.IsNullOrEmpty(err);
            // hardware arriving or leaving (Kernel-PnP 410/430 configure, UserPnp 20003 driver for a new device)
            var pnpEv = EvLog.Recent("System", "Provider[@Name='Microsoft-Windows-UserPnp'] and EventID=20003", days * 24, 40, out err); r.Capped |= pnpEv.Capped;
            foreach (var e in pnpEv) r.Changes.Add(new Item { T = e.T, Kind = "hardware", What = "new device: " + Draw.Trunc(Regex.Replace(e.Text ?? "", @"\s+", " "), 90) });
            logErr |= !string.IsNullOrEmpty(err); r.LogErr = logErr;
            // what the daily snapshots say changed, day to day
            var sd = SnapDays().Where(d => d >= DateTime.Today.AddDays(-days)).ToList(); r.Snapshots = sd.Count;
            for (int i = 1; i < sd.Count; i++)
            {
                var prev = Load(sd[i - 1]); var diff = Diff(prev, Load(sd[i]));
                // a snapshot from before the subfolders were listed (CORE-M2) has no "folder\task" lines: the day they first
                // appear isn't a change on this PC
                if (prev != null && !prev.Any(z => z.StartsWith("Scheduled task | ", StringComparison.Ordinal) && z.IndexOf('\\') >= 0))
                    diff = diff.Where(z => !(z.StartsWith("+ Scheduled task | ", StringComparison.Ordinal) && z.IndexOf('\\') >= 0)).ToList();
                foreach (var grp in diff.GroupBy(z => (z.Length > 2 ? z.Substring(2) : z).Split(new[] { " | " }, StringSplitOptions.None)[0]))
                {
                    var list = grp.ToList(); string sec = grp.Key;
                    r.Changes.Add(new Item { T = sd[i], Since = sd[i - 1], DayOnly = true, Kind = "settings", What = list.Count == 1 ? Plain(list[0]) : sec + ": " + list.Count + " changes (" + string.Join(", ", list.Take(3).Select(Plain)) + (list.Count > 3 ? ", +" + (list.Count - 3) + " more" : "") + ")" });   /* hunters17 LAB17-L1: the group, not its alphabetically-first change */
                }
            }
            r.Changes = r.Changes.OrderByDescending(c => c.T).ToList();
            // the suspect: a change after which things got worse, starting the day after (UpdateBreak's before/after rule). Restarts
            // are context, not suspects.
            // QA data ML-5: a snapshot difference may have landed on the earlier snapshot's day (after it was taken) - both days are
            // tried, and the one where things changed is kept
            foreach (var c in r.Changes.Where(z => z.Kind != "restart"))
            {
                c.F = UpdateBreak.Compare(new UpdateBreak.Change { T = c.T, What = c.What, Kind = c.Kind }, UpdateBreak.Day);
                if (c.Since != DateTime.MinValue) c.F = Likelier(UpdateBreak.Compare(new UpdateBreak.Change { T = c.Since, What = c.What, Kind = c.Kind }, UpdateBreak.Day), c.F);
            }
            var worst = UpdateBreak.Worst(r.Changes.Where(c => c.F != null && c.F.Step).Select(c => c.F));   /* QA 29 Nov CORE-M1: the same pick as the Update Break tool - among equals the earliest */
            r.Suspect = worst == null ? null : r.Changes.First(c => c.F == worst);            int dataDays = r.Days.Count(d => !double.IsNaN(d.Ping)); r.DataDays = dataDays;
            const string fewDays = "Not enough history yet: {0} of the 4 days it needs. The Doctor compares a few days before and after a change.";
            if (Cfg.History && dataDays < 4) r.WhyT = fewDays;
            bool drops = r.Days.Skip(Math.Max(0, r.Days.Count - 3)).Any(d => d.Drops > 0), fresh = r.Changes.Any(c => c.Kind != "restart" && (DateTime.Now - c.T).TotalDays < 2);
            r.Why = !Cfg.History ? "History is off, so there's nothing to compare changes with. Turn it on in Settings › History & data."
                  : dataDays < 4 ? fewDays.Replace("{0}", dataDays.ToString(CultureInfo.InvariantCulture))
                  : r.Suspect == null ? NoSuspect(drops, r.LogErr, fresh)
                  : "";
            return r;
        }
    }
}
