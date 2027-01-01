// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 2 Dec ("put the 245 tools to work in every section"): what a page says from the tools' kept answers (ToolMemory).
    // Nothing runs here - a page reads what was last found, with its age, and a tool that never ran is Unknown, never fine.
    // Pure functions over a lookup, so the self-test can feed made-up answers.
    static class SectionSay
    {
        public sealed class Tile
        {
            public string Id = "", Title = "", Icon = "", Color = "", Run = ""; public string[] Tools = new string[0];
            public bool Known, Info, Failed; public int Lv = 3;   /* Info: checked, but only information came back (no battery, not enough history); Failed: every answer was "couldn't check" (all "u") - still Unknown */ public string Line = "", From = ""; public DateTime At;
        }
        // PC Care's eight areas: the tools each one is made of (the first is the one Check runs when nothing is kept)
        public static readonly string[][] PcAreas = {
            new[] { "storage", "Storage", "database", "#378ADD", "disk", "endurance", "disklat", "space", "diskspeed" },
            new[] { "speed", "Speed", "pc", "#1D9E75", "pressure", "fullspeed", "bg", "gpu", "leaks", "handles", "cpuheld", "pcwhy" },
            new[] { "battery", "Battery and sleep", "bolt", "#BA7517", "battery", "charger", "woke", "wakeup", "laptop" },
            new[] { "devices", "Devices", "board", "#7F77DD", "drivers", "usbtree", "pcie", "edid", "bluetooth", "usb" },
            new[] { "windows", "Windows", "win", "#378ADD", "winupdate", "svcfail", "changed", "hidden" },
            new[] { "stability", "Stability", "pulse", "#E24B4A", "crash", "bsod", "events" },
            new[] { "security", "Security", "shield", "#D4537E", "pcsecure", "unwanted", "browserext" },
            new[] { "startup", "Start-up", "clock", "#888780", "startup", "tidy" } };

        // one area from the kept answers of its tools (7 days): the worst answer leads; nothing kept = Unknown
        public static Tile Area(string[] def, Func<string, ToolMemory.Res> get)
        {
            var t = new Tile { Id = def[0], Title = def[1], Icon = def[2], Color = def[3], Tools = def.Skip(4).ToArray(), Run = def[4] };
            ToolMemory.Res worst = null; int wl = -1;
            // review: an answer a day older than the area's newest one is left out - Check again clears an old problem
            var got = t.Tools.Select(id => get(id)).Where(r => r != null).ToList();
            var room = Checkups.SpaceSeen(); if (room != null) got = got.Select(r => WithSpace(r, room)).ToList();   /* 22 Dec: free space as it is now - a red Storage stayed after the space was back */
            if (!t.Tools.Contains("disk") && get("disk") != null) got = got.Select(NoSpace).ToList();   /* R119: a nearly full drive is Storage's finding - Quick tidy (Start-up) and the hidden causes (Windows) list it too, and one fact made three problems */
            if (got.Count > 0 && got.All(ToolMemory.OnlyUnknown)) { t.Failed = true; t.Line = "Couldn't check"; return t; }   /* review: only "couldn't check" rows - Unknown, not Checked */
            /* review r2: the newest answer is found before the failed ones are dropped - a re-check that failed never brings back a days-old answer */
            DateTime newest = got.Count == 0 ? DateTime.MinValue : got.Max(r => r.At);
            got = got.Where(r => r.At >= newest.AddHours(-24)).ToList();
            if (got.Count > 0 && got.All(ToolMemory.OnlyUnknown)) { t.Failed = true; t.Line = "Couldn't check"; return t; }
            // hunt 19 H5-2: any check of the area that just failed (PC Care runs unwanted for Security, bsod beside crash) - not only the first
            bool mainFailed = got.Any(r => ToolMemory.OnlyUnknown(r) && r.At >= newest.AddMinutes(-30));   /* review r3: the area's own check didn't answer */
            got = got.Where(r => !ToolMemory.OnlyUnknown(r)).ToList();
            if (mainFailed && !got.Any(r => { int l = ToolMemory.Level(r); return l == 1 || l == 2; })) { t.Failed = true; t.Line = "Couldn't check"; return t; }   /* ...so another tool's "fine" never stands in for it; a problem another tool found still shows */
            foreach (var r in got)
            {
                t.Known = true; if (r.At > t.At) t.At = r.At;
                int lv = ToolMemory.Level(r); int rank = lv == 3 ? 0 : lv + 1;   /* info-only answers rank below fine */
                if (rank > wl) { wl = rank; worst = r; }
            }
            // hunt 19 H4-2: Fine needs the area's own check (the first tool); others alone can show a problem, never make it Fine
            if (worst != null && ToolMemory.Level(worst) == 0 && !got.Any(r => r.Id == t.Run)) { t.Known = false; t.Lv = 3; t.Line = "Not checked yet"; t.From = ""; return t; }
            // review: answers that judge nothing (no battery, not enough history yet) are "Checked" - never Fine, never "not checked"
            if (worst != null && ToolMemory.Level(worst) == 3) { t.Info = true; t.Lv = 0; t.Line = ToolMemory.Line(worst); t.From = worst.Id; }
            else if (worst != null) { t.Lv = ToolMemory.Level(worst); t.Line = ToolMemory.Line(worst); t.From = worst.Id; }
            return t;
        }
        // an answer without the drive's free space: its own row, and the "hidden cause" verdict (made from the worst row, which is
        // then said by its own name). An answer that has no such row is given back as it is
        internal static ToolMemory.Res WithSpace(ToolMemory.Res r, List<string[]> room)
        {
            if (r.Id != "disk") return r; var rows = r.Rows; Func<string[], bool> space = x => x.Length > 1 && x[1].StartsWith("Space on ", StringComparison.Ordinal); if (!rows.Any(space)) return r;
            return new ToolMemory.Res { Id = r.Id, Key = r.Key, At = r.At, Rows = rows.Where(x => !space(x)).Concat(room).ToList() };
        }
        internal static ToolMemory.Res NoSpace(ToolMemory.Res r)
        {
            Func<string[], bool> space = x => x.Length > 1 && (x[1].StartsWith("Space on ", StringComparison.Ordinal) || x[1].StartsWith("Free space on ", StringComparison.Ordinal));
            if (!r.Rows.Any(space)) return r;
            return new ToolMemory.Res { Id = r.Id, Key = r.Key, At = r.At, Rows = r.Rows.Where(x => !space(x) && !(x.Length > 2 && x[1] == "Verdict" && x[2].StartsWith("The likeliest hidden cause: ", StringComparison.Ordinal))).ToList() };
        }
        public static List<Tile> PcTiles(Func<string, ToolMemory.Res> get) { return PcAreas.Select(a => Area(a, get)).ToList(); }
        // the ring: how many areas are fine, worth a look, a problem, unknown
        // fine, worth a look, a problem, not checked, checked with nothing to judge
        public static int[] Count(List<Tile> ts) { return new[] { ts.Count(t => t.Known && !t.Info && t.Lv == 0), ts.Count(t => t.Known && t.Lv == 1), ts.Count(t => t.Known && t.Lv == 2), ts.Count(t => !t.Known), ts.Count(t => t.Known && t.Info) }; }
        public static string RingVerdict(List<Tile> ts)
        {
            // polish 2 Dec (Adeeb: "too much writing"): the head and counts only - each tile says its own finding
            var c = Count(ts);
            if (c[3] == ts.Count) return L.T("Not checked yet");
            if (c[4] == ts.Count) return L.T("Checked");   /* only information came back everywhere: not "All fine" */
            string head = c[2] > 0 ? "Needs attention" : c[1] > 0 ? "Mostly fine" : c[3] > 0 || c[4] > 0 ? "Fine so far" : "All fine";   /* hunt 19 H5-3: "All fine" only when every area was judged fine */
            var parts = new List<string>();
            if (c[2] > 0) parts.Add(string.Format(L.T(c[2] == 1 ? "{0} problem" : "{0} problems"), c[2]));
            if (c[1] > 0) parts.Add(string.Format(L.T("{0} worth a look"), c[1]));
            if (c[3] > 0) parts.Add(string.Format(L.T("{0} not checked"), c[3]));
            return L.T(head) + (parts.Count > 0 ? " · " + string.Join(" · ", parts) : "");
        }
        // 2 Dec (Adeeb: "give all short wording"): a finding in a few words for a tile, a card or Home - the tool's own page
        // keeps the full sentence. Known long ones get their own words; the rest keep their main clause, at most ~40 letters.
        // 2 Dec Windows test (the tiles were English in every language): the known ones are page words - each is an L.T text
        // with {0}, {1}... for the pattern's groups, and its own text when the count (group 1) is 1. Pattern, text, text for 1.
        internal static readonly string[][] Briefs = {
            new[] { @"^Things got worse starting the day after (KB\d+)", "Slower since update {0}", null },
            new[] { @"^Back online after waking - ([\d.,]+ s)", "Slow back from sleep ({0})", null },
            new[] { @"^(\d+) small things? to look at", "{0} things to look at", "1 thing to look at" },
            new[] { @"^Devices with a problem - (\d+)", "{0} devices with a problem", "1 device with a problem" },
            new[] { @"^(?:Intel\(R\) )?(.+?)(?: \(\d+\).*?)? - [\d.]+ · .*\(([\d.,]+) years old\)", "{0}: driver {1} years old", null },
            new[] { @"^(?:Microsoft )?(.+?)(?: Service)? - \d+× · last .* · stopped unexpectedly", "{0} stopped unexpectedly", null },   /* 26 Dec: the tile gave only the service's name */
            new[] { @"^(\d+) blue screens?\b", "{0} blue screens in 30 days", "1 blue screen in 30 days" },
            new[] { @"^no blue screens · (\d+) sudden restarts?", "{0} sudden restarts in 30 days", "1 sudden restart in 30 days" },
            new[] { @"^Start-up took ([^·]+?) ·", "Start-up took {0}", null },
            new[] { @"^(\d+) apps? starts? with Windows", "{0} apps start with Windows", "1 app starts with Windows" },
            new[] { @"^Memory read back from disk", "Memory full - Windows is using the disk", null },
            new[] { @"^Committed memory - .*\((\d+)%\)", "Memory almost at its limit ({0}%)", null },
            new[] { @"^(?:Disk latency|Latency now) - ([\d.,]+) ms per request", "Disk slow - {0} ms per request", null },
            new[] { @"^Space on ([A-Za-z]:) - ([\d.,]+ [KMGT]?B) free of ([\d.,]+ [KMGT]?B)", "{0} {1} free of {2}", null },
            new[] { @"^Space on ([A-Za-z]:) - ([\d.,]+ [KMGT]?B) free \((\d+)%\)", "{0} {1} free ({2}%)", null },
            new[] { @"^Battery - this PC has no battery", "No battery in this PC", null },
            new[] { @"^Battery health[^-]* - (\d+)% of its design capacity", "Battery holds {0}% of its first charge", null },
            new[] { @"^History is off\b", "History is off", null },
            new[] { @"^Updates paused", "Updates paused", null },
            new[] { @"^Processor speed\D*?([\d.,]+)% of its rated speed", "Processor at {0}% of its rated speed", null },
            new[] { @"^Processor speed", "Processor speed", null },
            new[] { @"^(\d+) parts? (?:is|are) running slower than", "{0} parts slower than they could be", "1 part slower than it could be" },
            new[] { @"^the charger or its cable can't keep up", "The charger can't keep up", null },
            new[] { @"^woke (\d+) times? at night by itself", "Woke {0} times at night by itself", "Woke once at night by itself" } };
        internal static readonly string[][] BriefTemplates = {
            new[] { "Things got worse starting the day after {0} ({1}): {2}", "Slower since update {0}" },
            new[] { "A small change after {0} ({1}): {2}", "A small change after {0}" } };
        static readonly System.Text.RegularExpressions.Regex[] BriefRx = Briefs.Select(b => new System.Text.RegularExpressions.Regex(b[0], System.Text.RegularExpressions.RegexOptions.CultureInvariant)).ToArray();   /* built once */
        // Crashes and hangs: "VLC.Universal.exe - 3 times this week · last ..." (the event's program file)
        static readonly System.Text.RegularExpressions.Regex CrashRx = new System.Text.RegularExpressions.Regex(@"^(.+?)( \(hang\))? - (\d+) times?(?: \(at least\))? this week", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        internal static readonly string[] CrashSays = { "{0} crashed once this week", "{0} crashed {1} times this week", "{0} froze once this week", "{0} froze {1} times this week" };
        static readonly Dictionary<string, string> AppNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "VLC.Universal", "VLC" }, { "vlc", "VLC" }, { "Microsoft.Photos", "Photos" }, { "WindowsTerminal", "Terminal" }, { "notepad", "Notepad" }, { "Spotify", "Spotify" },
            { "Discord", "Discord" }, { "steam", "Steam" }, { "Acrobat", "Acrobat" }, { "AcroRd32", "Adobe Reader" }, { "mspaint", "Paint" } };   /* product names only - they read the same in every language */
        // a program file in plain words: "VLC.Universal.exe" is VLC, "msedge.exe" is Edge; unknown ones lose the ".exe"
        internal static string AppName(string exe)
        {
            string n = (exe ?? "").Trim(); if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            if (n == "" || n == "a program") return L.T("A program");
            string f; if (AppNames.TryGetValue(n, out f)) return f;
            f = Monitor.Friendly(n); if (f != n) return f;
            foreach (var tail in new[] { ".Universal", ".App", ".Desktop" }) if (n.Length > tail.Length && n.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) return n.Substring(0, n.Length - tail.Length);
            return n;
        }
        public static string Brief(string s)
        {
            s = (s ?? "").Trim(); if (s == "") return "";
            // 5 Dec (Hunt5 left this in FullView.CareLine, which the tiles stopped calling): Windows Update's "not enough History"
            // verdict was cut to "not enough History yet to compare" - in English or in the language it was checked in
            if (s.StartsWith("not enough History yet to compare", StringComparison.Ordinal) || s == L.T("not enough History yet to compare - AdeeboMeter needs about two days before and one day after an install")) return L.T("Needs 2 days of history");
            // 19 Dec (T1-6): verdicts a tool keeps in the app's language are matched by their own template, in English and in the
            // language now - so the short words come in French too
            foreach (var bt in BriefTemplates)
                foreach (var t in new[] { bt[0], L.T(bt[0]) }.Distinct())
                {
                    var rx = "^" + System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Escape(t), @"\\\{(\d)}", "(.+?)") + "$";
                    var tm = System.Text.RegularExpressions.Regex.Match(s, rx, System.Text.RegularExpressions.RegexOptions.Singleline);
                    if (tm.Success && tm.Groups.Count > 1) return L.F(bt[1], tm.Groups[1].Value);
                }
            for (int i = 0; i < Briefs.Length; i++)
            {
                var m = BriefRx[i].Match(s); if (!m.Success) continue;
                var g = m.Groups.Cast<System.Text.RegularExpressions.Group>().Skip(1).Select(x => (object)x.Value).ToArray();
                return L.F(Briefs[i][2] != null && g.Length > 0 && (string)g[0] == "1" ? Briefs[i][2] : Briefs[i][1], g);   /* L.F: "380 GB" stays one piece in Arabic */
            }
            var c = CrashRx.Match(s);
            if (c.Success) { bool hang = c.Groups[2].Success, once = c.Groups[3].Value == "1"; return L.F(CrashSays[(hang ? 2 : 0) + (once ? 0 : 1)], AppName(c.Groups[1].Value), c.Groups[3].Value); }
            s = Tidy(s);
            int d = s.IndexOf(" - ", StringComparison.Ordinal); if (d >= 12) s = s.Substring(0, d);
            if (s.Length > 42) { int sp = s.LastIndexOf(' ', 40); s = (sp > 20 ? s.Substring(0, sp) : s.Substring(0, 40)).TrimEnd(' ', ',', '-') + "…"; }
            return s;
        }
        // a tool's sentence made fit for a tile: the main clause only - no " · " extras, no "(...)" asides
        public static string Tidy(string s)
        {
            s = (s ?? "").Trim(); int i = s.IndexOf(" · ", StringComparison.Ordinal); if (i > 8) s = s.Substring(0, i);
            int p = s.IndexOf(" (", StringComparison.Ordinal); if (p > 8) s = s.Substring(0, p);
            return s.TrimEnd(' ', '-', ':', ',', '.');
        }
        static string Short(string s) { s = s ?? ""; return s.Length > 60 ? s.Substring(0, 57).TrimEnd() + "…" : s; }

        // Home's PC line (Home judged only the network: "All good" while the drive failed). Restart nudge after 14 days up.
        public sealed class Say { public int Lv = 3; public string Text = "", Go = ""; }
        public static Say HomePc(Func<string, ToolMemory.Res> get, double upDays)
        {
            var ts = PcTiles(get); var s = new Say();
            var bad = ts.Where(t => t.Known && t.Lv >= 1).OrderByDescending(t => t.Lv).ThenBy(t => Array.FindIndex(PcAreas, a => a[0] == t.Id)).FirstOrDefault();
            bool long_ = upDays >= 14;
            int more = ts.Count(t => t.Known && t.Lv >= 1) - 1;
            if (bad != null) { s.Lv = bad.Lv; s.Text = L.T("This PC") + " · " + L.T(bad.Title) + " · " + L.T(bad.Lv == 2 ? "needs attention" : "worth a look") + " (" + Checkups.Ago(bad.At) + ")" + (more > 0 ? " · " + string.Format(L.T("+{0} more"), more) : ""); s.Go = "care"; }   /* 19 Dec: an old problem says how old */
            else if (ts.Count(t => t.Known && !t.Info) * 2 >= ts.Count) { s.Lv = 0;   /* hunt 19 H5-3: half the areas or more judged fine, not one of eight */ s.Text = L.T("This PC") + " · " + L.T("fine when last checked") + " (" + Checkups.Ago(ts.Where(t => t.Known && !t.Info).Min(t => t.At)) + ")"; s.Go = "care"; }   /* 1 Jan 2027: as old as the oldest of them */
            else if (ts.Any(t => t.Known)) { s.Lv = 3; s.Text = L.T("This PC") + " · " + string.Format(L.T("{0} not checked"), ts.Count(t => !t.Known)); s.Go = "care"; }
            else { s.Lv = 3; s.Text = L.T("This PC") + " · " + L.T("not checked yet"); s.Go = "ck:healthy"; }
            if (long_) { s.Text += " · " + string.Format(L.T("last restart {0} days ago"), PcMore.DaysAgo(DateTime.Now.AddDays(-upDays), DateTime.Now)); if (s.Lv == 0 || s.Lv == 3) { s.Lv = 1; if (bad == null) s.Go = "tool:hidden"; } }
            return s;
        }

        // a section's "ready?" card: the kept answer of its check tool, else Unknown with the button that runs it
        public static Tile Ready(string id, string title, string icon, string run, string[] tools, Func<string, ToolMemory.Res> get, double maxHours)
        {
            /* hunt 19 H5-1: every judging tool's kept answer counts - a problem from any of them shows; Fine still needs the card's own check (Area) */
            var t = Area(new[] { id, title, icon, "" }.Concat(tools).ToArray(), x => { var r = get(x); return r != null && Clock.Age(r.At).TotalHours <= maxHours ? r : null; });
            // the check's first row is its verdict under its own name ("Ready to play?  1 thing could spoil the match"): say the thing itself
            var from = t.Known && !t.Info && t.Lv > 0 ? get(t.From) : null; var why = from == null || from.Rows == null ? null : from.Rows.Skip(1).FirstOrDefault(r => r.Length > 2 && r[0] == t.Lv.ToString(CultureInfo.InvariantCulture) && r[2] != "");
            if (why != null && from.Rows[0][0] == why[0]) t.Line = why[2];
            t.Run = run; return t;
        }
    }
}
