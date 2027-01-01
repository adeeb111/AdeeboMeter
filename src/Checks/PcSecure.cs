// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// "Is this PC secure?" (1.1.8, plan S, agreed 30 Nov): one check, verdict first, a few rows, each with a Fix that opens the
// right Windows page.
//   S1 Settings  - the Security checkup's own PC checks that matter most (offline, no admin)
//   S2 Patches   - has this PC got this month's Windows security update? (Patch Tuesday, offline) + how many of the
//                  missing month's Windows flaws are being attacked (CISA's list, when downloaded)
//   S3 Apps      - installed apps named on CISA's Known Exploited Vulnerabilities list (flaws used in real attacks)
//   S4 Certificates - the Home reminder (Sectors.CertsDue) now counts this PC's own certificates too
// Downloads: CISA's public list only (about 1.5 MB), weekly or daily, OFF until you turn it on (Settings > Privacy &
// online lookups). Nothing about this PC is ever sent. Without the list S1 and S2 still work and S3 says "no list yet".
// Not used: Microsoft's MSRC CVRF documents - one month is ~20 MB of JSON (outside the penny budget), and the Patch
// Tuesday date plus the installed-update date answer the same question ("missing this month's fixes?") offline.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdeeboMeter
{
    static class PcSecure
    {
        public sealed class Kev { public string Cve = "", Vendor = "", Product = "", Name = ""; public DateTime Added; public bool Ransom; }
        public sealed class App { public string Name = "", Version = "", Publisher = ""; public DateTime Installed; }
        public const string KevUrl = "https://www.cisa.gov/sites/default/files/feeds/known_exploited_vulnerabilities.json";
        static string KevFile { get { return Path.Combine(Program.DataDir, "kev.json"); } }
        public static bool Applies { get { return (Cfg.SecLists == "weekly" || Cfg.SecLists == "daily") && !Policy.NoOnline; } }
        static readonly string[] S1 = { "av", "defsig", "fw", "updpause", "secureboot", "bitlocker", "uac", "rdp", "smb1", "tlsold", "guest", "ps2" };

        // ================================================================== CISA's list
        public static List<Kev> Parse(string json)
        {
            var l = new List<Kev>();
            var d = Json.Parse(json ?? "") as Dictionary<string, object>; object v; var seenCve = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (d == null || !d.TryGetValue("vulnerabilities", out v) || !(v is List<object>)) return l;
            foreach (var o in (List<object>)v)
            {
                var e = o as Dictionary<string, object>; if (e == null) continue;
                Func<string, string> s = k => { object x; return e.TryGetValue(k, out x) && x != null ? Convert.ToString(x, CultureInfo.InvariantCulture) : ""; };
                DateTime a; if (!DateTime.TryParseExact(s("dateAdded"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out a)) continue;
                if (a > DateTime.Today.AddDays(2)) continue;   /* 19 Dec (T121-1): a date in the future isn't a real entry */
                string cve0 = s("cveID"); if (cve0 != "" && !seenCve.Add(cve0)) continue;   /* T134-1: one entry per CVE - counts are flaws, not rows */
                if (l.Count >= 5000) break;                    /* the real list is ~1,500 - 5,000 is room to grow, never 100,000 to match against every app */
                l.Add(new Kev { Cve = Draw.Trunc(s("cveID"), 24), Vendor = Draw.Trunc(s("vendorProject"), 60), Product = Draw.Trunc(s("product"), 80), Name = Draw.Trunc(s("vulnerabilityName"), 120), Added = a, Ransom = s("knownRansomwareCampaignUse").Equals("Known", StringComparison.OrdinalIgnoreCase) });
            }
            return l;
        }
        static readonly object k = new object(); static List<Kev> cache; static DateTime cacheStamp;
        // the saved list and when it was fetched (MinValue = none); read again only when the file changed
        public static List<Kev> Load(out DateTime at)
        {
            at = DateTime.MinValue;
            try
            {
                var fi = new FileInfo(KevFile); if (!fi.Exists || fi.Length > 16 * 1048576) return new List<Kev>();
                at = fi.LastWriteTime;
                lock (k) { if (cache == null || cacheStamp != fi.LastWriteTimeUtc) { cache = Parse(File.ReadAllText(KevFile)); cacheStamp = fi.LastWriteTimeUtc; } return cache; }
            }
            catch (IOException e) { Program.Log("kev: " + e.Message); return new List<Kev>(); }
            catch (UnauthorizedAccessException e) { Program.Log("kev: " + e.Message); return new List<Kev>(); }
        }
        static volatile bool fetching; static DateTime lastTry = Program.LastTried("kev");
        // from the app's slow tick (about once an hour): fetches only when it's on and the saved list is older than its period.
        // The look happens off the UI thread (the first read of the saved list parses ~1.5 MB); a saved list that doesn't read
        // (a damaged file) counts as none; a failed fetch (offline, a portal page) is tried again after 6 hours, not every hour.
        public static void Tick()
        {
            if (!Applies || fetching || Clock.Since(lastTry).TotalHours < 6) return;
            fetching = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    DateTime at; int had = Load(out at).Count; if (had > 0 && Clock.Age(at).TotalDays < (Cfg.SecLists == "daily" ? 1 : 7)) return;
                    lastTry = DateTime.UtcNow; Program.MarkTried("kev");
                    string j = HttpSmall.Get(KevUrl, 32768, null, null) ?? "";   /* 19 Dec (H10-16): room to grow (1.5 MB today) - a cap hit is said in the log and in Settings' note */
                    int got = Parse(j).Count;
                    /* 19 Dec (T181-1): the list only grows - an answer much shorter than the one kept is a cut-down copy, not an update */
                    if (got < 100 || got < had * 9 / 10) { Program.Log("kev: the list didn't look right (" + got + " entries, kept " + had + ") - kept the old one"); return; }   /* never replace a good list with a broken answer */
                    string tmp = Program.TmpFor(KevFile); File.WriteAllText(tmp, j); Program.ReplaceFile(tmp, KevFile);
                    Program.Log("kev: list updated (" + (j.Length >> 10) + " KB)");
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("kev: " + Draw.Trunc(e.Message, 80)); }
                finally { fetching = false; }
            });
        }

        // ================================================================== S2: this month's Windows fixes
        // Microsoft's security updates come on the second Tuesday of each month
        public static DateTime PatchTuesday(int y, int m) { var d = new DateTime(y, m, 1); while (d.DayOfWeek != DayOfWeek.Tuesday) d = d.AddDays(1); return d.AddDays(7); }
        public static DateTime LatestPatchTuesday(DateTime today) { var p = PatchTuesday(today.Year, today.Month); if (p > today.Date) { var b = today.AddMonths(-1); p = PatchTuesday(b.Year, b.Month); } return p; }
        static bool IsWindowsKev(Kev k) { return k.Vendor.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(k.Product, @"^(Windows|Win32k|Microsoft Windows|Internet Explorer|MSHTML|Common Log File System|Kernel|SmartScreen|Mark of the Web)", RegexOptions.IgnoreCase); }
        public static string[] PatchRow(DateTime today, DateTime lastInstalled, List<Kev> kev, bool haveList, bool late = false)
        {
            var pt = LatestPatchTuesday(today); string month = pt.ToString("MMMM", CultureInfo.InvariantCulture);
            if (lastInstalled == DateTime.MinValue) return R(3, "Windows security fixes", Security.NoAnswer(late, "Windows didn't say when it last installed an update"), "Settings › Windows Update shows it.", "i", "fix:ms-settings:windowsupdate");
            if (lastInstalled.Date >= pt) return R(0, "Windows security fixes", "updated since " + month + "'s fixes came out (" + pt.ToString("d MMM", CultureInfo.InvariantCulture) + ")", "An update was installed on " + lastInstalled.ToString("d MMM", CultureInfo.InvariantCulture) + ". Settings › Windows Update › Update history says which.", "i", "fix:ms-settings:windowsupdate");
            if ((today.Date - pt).TotalDays <= 7 && lastInstalled.Date < LatestPatchTuesday(pt.AddDays(-1))) return PatchRow(pt.AddDays(-1), lastInstalled, kev, haveList, late);   /* 1 Jan 2027: the week's grace is for this month's fixes - a PC that also missed the months before is still behind */
            if ((today.Date - pt).TotalDays <= 7) return R(3, "Windows security fixes", month + "'s update came out " + pt.ToString("d MMM", CultureInfo.InvariantCulture) + " - Windows usually installs it within a week", "", "i", "fix:ms-settings:windowsupdate");
            // which months are missing: every Patch Tuesday after the last install
            var first = pt; int months = 1;
            while (true) { var b = first.AddMonths(-1); var p = PatchTuesday(b.Year, b.Month); if (lastInstalled.Date >= p) break; first = p; months++; if (months > 24) break; }
            int attacked = kev.Count(k => IsWindowsKev(k) && k.Added >= first.AddDays(-1));
            string val = months == 1 ? "missing " + month + "'s fixes (out " + pt.ToString("d MMM", CultureInfo.InvariantCulture) + ")" : "missing " + months + " months of fixes (since " + first.ToString("MMMM yyyy", CultureInfo.InvariantCulture) + ")";
            if (haveList && attacked > 0) val += " · " + attacked + (attacked == 1 ? " Windows flaw" : " Windows flaws") + " from those months being attacked (CISA)";
            int lv = months > 1 || attacked > 0 ? 2 : 1;
            return R(lv, "Windows security fixes", val, "Settings › Windows Update › Check for updates, then restart.", "i", "fix:ms-settings:windowsupdate");
        }

        // ================================================================== S3: apps on CISA's list
        public static List<App> Installed()
        {
            var l = new List<App>(); var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (var path in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                    try
                    {
                        using (var k = root.OpenSubKey(path)) if (k != null) foreach (var s in k.GetSubKeyNames().Take(20000))   /* 19 Dec (T105-3): every installed app is compared, not the first 3,000 */
                                    using (var a = k.OpenSubKey(s))
                                    {
                                        if (a == null) continue; string n = Convert.ToString(a.GetValue("DisplayName", ""), CultureInfo.InvariantCulture).Trim(); if (n == "" || n.Length > 200) continue;
                                        DateTime t; DateTime.TryParseExact(Convert.ToString(a.GetValue("InstallDate", ""), CultureInfo.InvariantCulture), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
                                        string wait, ver = Storage.InUse(a.GetValue("DisplayIcon") as string, Convert.ToString(a.GetValue("DisplayVersion", ""), CultureInfo.InvariantCulture).Trim(), out wait);
                                        if (seen.Add(n + "|" + ver)) l.Add(new App { Name = n, Version = ver, Installed = t, Publisher = Convert.ToString(a.GetValue("Publisher", ""), CultureInfo.InvariantCulture).Trim() });   /* 19 Dec (T53-1): a second copy at another version is its own entry - an old one can't hide behind the new */
                                    }
                    }
                    catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; Program.Log("pcsecure apps: " + e.Message); }
            return l;
        }
        // "fixed in" versions for common apps whose flaws are on CISA's list - only these can say "update needed" for sure;
        // any other match says "check the version" (app names don't map cleanly to the list's products)
        static readonly string[][] Fixed = { new[] { "winrar", "7.13", "CVE-2025-8088" }, new[] { "winrar", "6.23", "CVE-2023-38831" }, new[] { "7-zip", "24.09", "CVE-2025-0411" } };
        // the list's product names that an app name can carry (Chrome's flaws are filed under Chromium)
        static readonly Dictionary<string, string[]> Alias = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) {
            { "chromium", new[] { "google chrome", "microsoft edge", "brave", "opera", "vivaldi" } }, { "chromium v8", new[] { "google chrome", "microsoft edge", "brave", "opera", "vivaldi" } },
            { "acrobat and reader", new[] { "adobe acrobat" } }, { "firefox", new[] { "mozilla firefox" } } };
        internal static int VerCmp(string a, string b)
        {
            var pa = Regex.Matches(a ?? "", @"\d+").Cast<Match>().Select(m => long.Parse(m.Value.Length > 9 ? m.Value.Substring(0, 9) : m.Value, CultureInfo.InvariantCulture)).ToList();
            var pb = Regex.Matches(b ?? "", @"\d+").Cast<Match>().Select(m => long.Parse(m.Value.Length > 9 ? m.Value.Substring(0, 9) : m.Value, CultureInfo.InvariantCulture)).ToList();
            for (int i = 0; i < Math.Max(pa.Count, pb.Count); i++) { long x = i < pa.Count ? pa[i] : 0, y = i < pb.Count ? pb[i] : 0; if (x != y) return x.CompareTo(y); }
            return 0;
        }
        // 26 Dec: words any maker uses - "Core" (Drupal's) blamed Python's Core Interpreter, "Client" and "Server" (TrueConf's) VMware and SQL
        static readonly HashSet<string> AnyMakers = new HashSet<string>(StringComparer.Ordinal) { "core", "client", "server", "framework", "platform", "manager", "desktop", "reader", "player", "viewer", "browser", "agent", "studio", "tools", "toolkit", "runtime", "engine", "library", "driver", "drivers", "kernel", "service", "services", "console", "portal", "gateway", "connect", "remote", "backup", "monitor", "updater", "installer", "plugin", "suite", "workspace", "security", "antivirus", "firewall", "router", "mobile", "cloud", "office", "mail", "messenger" };
        static bool ByMaker(App a, Kev k)
        {
            string v = Regex.Split(k.Vendor.ToLowerInvariant().Trim(), @"[\s,]+")[0]; return v.Length > 1 && Regex.IsMatch((a.Name + " " + a.Publisher).ToLowerInvariant(), @"\b" + Regex.Escape(v) + @"\b");
        }
        internal static bool Names(App a, Kev k)
        {
            string n = a.Name.ToLowerInvariant(), p = k.Product.ToLowerInvariant().Trim();
            string[] al; if (Alias.TryGetValue(p.StartsWith("chromium", StringComparison.Ordinal) ? "chromium" : p, out al)) return al.Any(x => n.StartsWith(x, StringComparison.Ordinal));   /* every "Chromium ..." part (V8, Mojo, Skia, ANGLE) is Chrome's and Edge's too */
            if (p == "microsoft") return false;   /* 26 Dec: the list filed an Exchange Server flaw under the product "Microsoft" - OneDrive and Visual J# were blamed for it */
            if (p.Length < 4 || p == "windows" || k.Vendor.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) && (p.StartsWith("windows", StringComparison.Ordinal) || p.StartsWith("win32k", StringComparison.Ordinal))) return false;   /* Windows itself is S2 */
            if (AnyMakers.Contains(p) && !ByMaker(a, k) || p == "sql server" && n.Contains("compact")) return false;
            for (int i = n.IndexOf(p, StringComparison.Ordinal); i >= 0; i = n.IndexOf(p, i + 1, StringComparison.Ordinal))   /* a whole word: "zoom" in "Zoom Workplace", not in "Zoomify" - no regex, 3,000 apps x the year's list */
            {
                bool start = i == 0 || n[i - 1] == ' ' || n[i - 1] == '(', end = i + p.Length == n.Length || n[i + p.Length] == ' ' || n[i + p.Length] == '(' || char.IsDigit(n[i + p.Length]);
                if (start && end) return true;
            }
            return false;
        }
        public static List<string[]> AppRows(List<App> apps, List<Kev> kev, DateTime today, bool haveList)
        {
            var rows = new List<string[]>();
            foreach (var f in Fixed)
            {
                var a = apps.Where(x => x.Name.ToLowerInvariant().StartsWith(f[0], StringComparison.Ordinal) && x.Version != "").Aggregate((App)null, (p, q) => p == null || VerCmp(q.Version, p.Version) < 0 ? q : p);   /* 20 Dec: the oldest copy - with two installed, the new one hid the old one's flaw */
                if (a != null && VerCmp(a.Version, f[1]) < 0 && !rows.Any(r => r[1] == a.Name))
                    rows.Add(R(2, a.Name, "version " + a.Version + " has " + f[2] + ", a flaw used in real attacks - fixed in " + f[1], "Update it from the maker's website (it doesn't update itself).", "i", ""));
            }
            if (!haveList) { rows.Add(R(3, "Apps with attacked flaws", kev.Count > 0 ? "no list from the last six weeks - the one kept is too old to vouch for anything; Security lists (Settings › Privacy & online lookups) fetches a new one" : "no list yet - turn on Security lists (Settings › Privacy & online lookups) to compare your apps with CISA's list", "", "i", "settings")); return rows; }   /* hunt 19 T4-1 */
            var recent = kev.Where(k => (today - k.Added).TotalDays <= 365).ToList();
            /* 19 Dec (T130-1): every app is compared; the ones to check (amber) come before the ones updated after (grey), and past 12 rows the rest are counted */
            var found = new List<string[]>();
            foreach (var a in apps)
            {
                if (rows.Any(r => r[1] == a.Name) || found.Any(r => r[1] == a.Name)) continue;
                var hit = recent.Where(k => Names(a, k)).OrderByDescending(k => k.Added).ToList(); if (hit.Count == 0) continue;
                var last = hit[0]; bool after = a.Installed != DateTime.MinValue && a.Installed >= last.Added;
                found.Add(after ? R(3, a.Name, hit.Count + (hit.Count == 1 ? " flaw" : " flaws") + " on CISA's list this year - installed or updated " + a.Installed.ToString("d MMM", CultureInfo.InvariantCulture) + ", after the newest one was listed", "That date alone doesn't prove the fix is in - check it's the maker's latest version.", "i", "")   /* final check: an install date isn't the fixed version */
                    : R(1, a.Name, hit.Count + (hit.Count == 1 ? " flaw" : " flaws") + " on CISA's list this year (newest " + last.Cve + ", " + last.Added.ToString("d MMM", CultureInfo.InvariantCulture) + ") - check you have the latest version", found.Any(r => r[0] == "1") ? "" : "Most apps update from their own Help › About page or the maker's website.", "i", ""));
            }
            var ordered = found.OrderBy(r => r[0] == "1" ? 0 : 1).ToList(); int room = Math.Max(0, 12 - rows.Count);
            rows.AddRange(ordered.Take(room));
            if (ordered.Count > room) rows.Add(R(ordered.Skip(room).Any(r => r[0] == "1") ? 1 : 3, "More apps", "+" + (ordered.Count - room) + " more on CISA's list this year", "", "i", ""));
            if (apps.Count == 0) { rows.Add(R(3, "Apps with attacked flaws", "your installed apps couldn't be read - nothing was compared", "", "u", "")); return rows; }   /* gaps4: "none of your 0 apps" was green */
            if (rows.Count == 0) rows.Add(R(0, "Apps with attacked flaws", "none of your " + apps.Count + " apps is on CISA's list this year", "", "i", ""));
            return rows;
        }

        // ================================================================== the tool
        static string[] R(int lv, string name, string val, string adv, string ev, string act) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val ?? "", adv ?? "", ev ?? "", act ?? "" }; }
        static int Lv(string[] r) { int l; return r != null && int.TryParse(r[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out l) ? l : 3; }
        public static List<string[]> Run(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>();
            if (run != null) run.Status = L.T("Reading this PC's security settings...");
            rows.Add(R(-1, "SETTINGS", "", "", "", ""));
            foreach (var id in S1)
            {
                if (run != null && run.Stop) break;
                var c = Security.All.FirstOrDefault(x => x.Id == id); if (c == null) continue;
                rows.AddRange(Security.RunOne(c, m, null));
            }
            DateTime at; var kev = Load(out at); bool have = kev.Count > 0 && Clock.Age(at).TotalDays <= 45;   /* hunt 19 T4-1: a list over six weeks old vouches for nothing this year */
            if (run != null) run.Status = L.T("Checking this month's Windows fixes...");
            rows.Add(R(-1, "WINDOWS FIXES", "", "", "", ""));
            bool late; var fix = Security.LastHotfix(out late); rows.Add(PatchRow(DateTime.Now, fix, kev, have, late));
            if (run == null || !run.Stop) { if (run != null) run.Status = L.T("Comparing your apps with CISA's list..."); rows.Add(R(-1, "APPS", "", "", "", "")); rows.AddRange(AppRows(Installed(), kev, DateTime.Now, have)); }
            rows.Add(R(3, "CISA's list", kev.Count > 0 ? kev.Count + " flaws, fetched " + at.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + (have ? "" : " - too old to compare") : Applies ? "on its way - it comes with the next hourly look" : "off - nothing is downloaded", "", "i", "settings"));
            return Verdict(rows, run != null && run.Stop);
        }
        internal static List<string[]> Verdict(List<string[]> rows, bool stopped)
        {
            var bad = rows.Where(r => Lv(r) == 1 || Lv(r) == 2).OrderByDescending(Lv).ToList();
            // review 2 Dec: three answers, never "secure" - nothing risky found, some of it not checked, or things to fix. A check
            // finds known risks; it can't prove a PC is safe.
            // 19 Dec PC review: a list turned off is a choice, not a part that couldn't be checked; the "CISA's list" row only
            // describes the list - the apps row already counts a missing or too-old one (it was counted twice)
            bool listOff = rows.Any(r => r.Length > 2 && r[1] == "CISA's list" && r[2].StartsWith("off", StringComparison.Ordinal));
            int unk = rows.Count(r => Lv(r) == 3 && r.Length > 2 && r[1] != "CISA's list" && !r[2].StartsWith("off", StringComparison.Ordinal) && !(listOff && r[2].StartsWith("no list yet", StringComparison.Ordinal))
                && ((r.Length > 4 && r[4] == "u") || r[2].IndexOf("too old", StringComparison.Ordinal) >= 0 || r[2].StartsWith("no list", StringComparison.Ordinal) || r[2].IndexOf("couldn't", StringComparison.OrdinalIgnoreCase) >= 0 || r[2].IndexOf("didn't say", StringComparison.Ordinal) >= 0 || r[2].IndexOf("didn't answer", StringComparison.Ordinal) >= 0));
            int must = bad.Count(r => Lv(r) == 2);   /* 26 Dec: "10 things to fix" counted eight that only ask for a look */
            string v = bad.Count == 0 && stopped ? "Stopped early - nothing risky in what was checked, but not every part ran"   /* 19 Dec (T15-12) */
                : bad.Count == 0 ? (listOff ? "Nothing risky found in its settings or its Windows fixes - your apps aren't compared with CISA's list (Security lists is off)" : "Nothing risky found in its settings, its Windows fixes or your apps") + (unk > 0 ? " - but " + unk + (unk == 1 ? " part couldn't be checked" : " parts couldn't be checked") : "")
                : Lv(bad[0]) == 2 ? must + (must == 1 ? " thing to fix" : " things to fix") + (bad.Count > must ? ", " + (bad.Count - must) + " to look at" : "") + " - the most important: " + bad[0][1] + ": " + bad[0][2]
                : bad.Count + (bad.Count == 1 ? " small thing" : " small things") + " to look at - first: " + bad[0][1] + ": " + bad[0][2];
            var top = new List<string[]>();
            if (stopped) top.Add(R(3, "Stopped", "the check was stopped before it finished - the rows below are what it had", "", "i", ""));
            top.Add(R(bad.Count == 0 ? (unk > 0 || stopped ? 3 : 0) : Lv(bad[0]), "Verdict", v, bad.Count > 0 ? "Each row's Fix opens the Windows page where you change it." : "It looks for known risks - no check can prove a PC is safe.", "i", bad.Count > 0 ? bad[0][5] : ""));
            top.AddRange(rows); return top;
        }
    }
}
