// "Search anything" (PLAN 11.11a): Ctrl+K, "/" or the big pill. One box finds tools, pages, settings, Learn topics, terms,
// programs, today's events and sites, grouped, with icons and colours. Forgives a typo, remembers the last few searches,
// pins a result to your own tab (Ctrl+P), and never comes back empty-handed without a word.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed class PalItem
    {
        public string Group, Title, Sub = "", Icon = "star", Acc = "toolbox", Pin, Words; public Action Go;
        public bool Sure;   /* Ask knows where this sentence leads: no guess is put above it */
        public bool Header; public int Rank; internal string Low;   /* the title in lower case, made once */
        public Ask.Reply Answer;   /* Ask's card: drawn taller, with the numbers behind the answer */
        public override string ToString() { return (Title ?? "") + (string.IsNullOrEmpty(Sub) ? "" : " - " + Sub); }   /* 19 Dec (H6-11): what a screen reader says for the row */
    }

    partial class FullView
    {
        internal static readonly string[] SearchGroups = { "Ask", "Investigate", "Tools",   /* hunt 19 H1-1: Ask and Investigate are shown first - they were filtered out */
             "Pages", "Fix a problem", "Settings", "Learn", "Terms", "Programs", "Today", "Sites" };
        internal static readonly string[] SearchExamples = { "port 443", "why is my game lagging", "wifi channel", "github.com", "dns", "mtu", "speed test", "who is on my network" };

        static readonly Dictionary<string, string> PageWords = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "health", "hardware cpu processor memory ram disk ssd drive storage battery temperature heat fan gpu graphics specs usb bottleneck slow pc" },
            { "gpu", "gpu graphics card video card vram" }, { "flows", "my checks flow flows schedule automate" }, { "secview", "my security details what changed while you were away new programs" },
            { "procs", "apps programs processes running task manager what is using bandwidth upload download usage" },
            { "conn", "connections ports sockets who is my pc talking to netstat open ports" },
            { "link", "wifi wi-fi wireless signal channel router band 5ghz 2.4ghz ethernet cable adapter" },
            { "live", "capture packets wireshark pcap sniff traffic" },
            { "security", "firewall antivirus defender locks safe vpn exposed" },
            { "outages", "outage outages down map world provider ioda compare connections wifi cable hotspot" },
            { "mynet", "data by app data usage used my data eating ate internet gb per app new apps my internet internet traffic who talks connections countries map apps world atlas explorer live" },
            { "storage", "my storage disk space drive full free space c: big files large files old files folders size cleanup clean up recycle bin downloads treemap games virtual machines old files age" },
            { "apps", "my apps applications programs installed software uninstall app size cache data logs appdata running signed publisher crashes startup" },
            { "break", "where's the break where is the break no internet down layer layers tcp ip osi link router provider dns path mtu transport full check" },
            { "dest", "check site website destination ping trace dns https certificate reach network story app server" },
            { "shell", "terminal command line cmd powershell console script" },
            { "lab", "lab simulate draw network diagram break playground" },
            { "replay", "history yesterday replay time machine past" }, { "changes", "what changed drivers updates since" },
            { "travel", "packet journey layers wireshark" }, { "windows", "inside windows services startup processes explained" },
            { "care", "pc care maintenance fix repair clean cleanup temp files cache space disk full slow pc startup apps explorer taskbar frozen dns flush store reset sfc dism drivers crashes battery health" },
            { "doctor", "doctor network doctor what changed broke after update driver crash restart suspect windows update correlation hardware change history startup scheduled tasks registry compare snapshot" },
            { "guide", "problem fix wrong help broken troubleshoot" }, { "overview", "home today status" }
        };
        List<PalItem> SearchItems()
        {
            var l = new List<PalItem>();
            Action<string, string, string, string, string, string, Action> add = (grp, title, sub, icon, acc, pin, go) =>
                l.Add(new PalItem { Group = grp, Title = title ?? "", Sub = sub ?? "", Icon = icon, Acc = acc, Pin = pin, Go = go, Words = ((title ?? "") + " " + L.T(title ?? "") + " " + (sub ?? "")).ToLowerInvariant() });
            foreach (var id in NavIds())
            {
                if (Cfg.NavOff(id)) continue;   /* a section first-run setup (or Settings) hid stays out of search too (review 24 Nov) */
                string nid = id; add("Pages", L.T(NavName(id)), "", NavIcon(id), NavAccent(id), "nav:" + id, delegate { OpenNav(nid); });
            }
            foreach (var kv in tabNames)
            {
                string t = kv.Key; if (NavInfo.ContainsKey(t)) continue;
                string sec = SecOf(t); string where = sec != "" && sec != t ? L.T(NavName(sec)) : "";
                add("Pages", L.T(kv.Value[0]), where, "go", sec == "" ? "home" : NavAccent(sec), null, delegate { tab = t; ShowTab(); SyncNav(); });
                // 28 Nov (Adeeb: "even I couldn't find the hardware section"): the words people actually type find the page
                string extra; if (PageWords.TryGetValue(t, out extra)) l[l.Count - 1].Words += " " + extra;
            }
            add("Pages", L.T("Settings"), "", "settings", "reports", null, delegate { tab = "settings"; ShowTab(); SyncNav(); });
            add("Pages", L.T("About"), "", "star", "home", null, delegate { tab = "about"; ShowTab(); SyncNav(); });
            add("Pages", L.T("Community and support"), L.T("Settings"), "star", "reports", null, OpenSupport);   /* review 5 Dec: the heart is in Settings now - Ctrl+K finds it too */
            foreach (var f in Investigate.All) { string id = f.Id; add("Fix a problem", L.T(f.Title), "", "question", "home", null, delegate { GoGuide(id); }); }
            foreach (var it in SetItems().Where(i => i.Show == null || i.Show()))
            {
                var si = it; add("Settings", L.T(si.Label), L.T(si.Sec), "settings", "reports", "set:" + si.Label, delegate { OpenSettingsAt(si.Sec); if (settingsSearch != null) settingsSearch.Box.Text = si.Label; });
                l[l.Count - 1].Words += " " + (si.Keys ?? "").ToLowerInvariant();
            }
            foreach (var t in Knowledge.Learn()) { string id = t.Id; add("Learn", t["title"], "", "learn", "learn", null, delegate { tab = "learn"; ShowTab(); SyncNav(); learnSel = "topic:" + id; learnPkts = null; learnList.Invalidate(); learnInfo.Invalidate(); }); }
            foreach (var e in Explain.AllTerms) { if (e.Friendly == null || e.Friendly == "") continue; string f = e.Friendly; add("Terms", f, e.Tag, "question", "learn", null, delegate { tab = "learn"; ShowTab(); SyncNav(); learnSel = "term:" + f; learnList.Invalidate(); learnInfo.Invalidate(); }); }
            List<AppStat> apps; lock (M.L) apps = M.Apps.ToList();
            foreach (var a in apps.OrderBy(a => a.Name)) { var aa = a; add("Programs", a.Name, "", "app", "home", null, delegate { tab = "procs"; ShowTab(); SyncNav(); RefreshProcs(); SelectProc(aa); }); }
            foreach (var ev in M.Events.Recent(60)) add("Today", ev.Text, ev.T.ToString("t", CultureInfo.CurrentCulture), "time", "time", null, delegate { OpenNav("time"); });
            foreach (var p in Cfg.Pins) { string pin = p; add("Sites", p, L.T("Check a destination"), "dest", "dest", "site:" + p, delegate { tab = "dest"; ShowTab(); SyncNav(); destBox.Box.Text = pin; StartDest(); }); }
            return l;
        }
        static string[] NavIds() { return Cfg.NavIds.Concat(new[] { "machines" }).ToArray(); }

        void OpenPalette()
        {
            HidePopups();
            var items = SearchItems(); var tools = Tools2();
            Func<string, List<PalItem>> toolHits = q => MatchesScored(q).Take(8)   /* not Matches: this runs beside the window, and its kept answer is the Toolbox's */
                .Select(t =>
            {
                string id = t.Id, qq = QuestionOf(t);
                return new PalItem { Group = "Tools", Title = t.Id == "snmp" ? L.T("SNMP - ask a switch or router") : L.T(t.Title), Sub = qq != "" ? L.T(Questions.First(z => z[0] == qq)[1]) : "", Icon = QIcon(qq), Acc = QAccent(qq), Pin = "tool:" + id, Go = delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); SyncNav(); OpenTool(id); } };
            }).ToList();
            // the words a typo is fixed towards: tool names, the everyday words and every title
            var vocab = new HashSet<string>(StringComparer.Ordinal);
            foreach (var w in Synonyms.Keys) vocab.Add(w.ToLowerInvariant());
            foreach (var t in tools) foreach (var w in (t.Id + " " + t.Title).ToLowerInvariant().Split(TitleSplit, StringSplitOptions.RemoveEmptyEntries)) vocab.Add(w);
            foreach (var it in items) foreach (var w in it.Words.Split(TitleSplit, StringSplitOptions.RemoveEmptyEntries)) if (w.Length > 2) vocab.Add(w);
            // the front door: a problem in your own words opens a case ("teams keeps freezing" -> Calls freeze), above the tools
            Func<string, List<PalItem>> hits = q =>
            {
                var l = toolHits(q); var ask = AppWont(q) ? null : AskRows(q);
                if (ask != null) { l.InsertRange(0, ask); if (ask[0].Answer != null || ask[0].Sure) return l; }   /* a sure answer replaces the case guess below: its first step is that case */
                var sym = CaseOf(q);
                if (sym != null) { string sid = sym[0]; l.Insert(0, new PalItem { Group = "Investigate", Title = L.T("Investigate") + ": " + L.T(sym[1]), Sub = L.T("Runs the checks that fit, then a report you can keep"), Icon = "question", Acc = "home", Pin = "", Words = sym[3], Go = delegate { OpenCase(sid, "search", "", null, null); } }); }
                else { var fm = FixMatch(q); if (fm != null) { string fg = fm[1]; l.Insert(0, new PalItem { Group = "Investigate", Title = L.T("Sounds like") + " " + L.T(fm[2]), Sub = L.T("I'll check") + " " + L.T(fm[3]), Icon = "question", Acc = "home", Pin = "", Words = q, Go = delegate { FixGo(fg); } }); } }   /* the words Home's old describe box knew ("laptop is hot", "disk is full") */
                return l;
            };
            if (openPal != null && !openPal.IsDisposed) { openPal.Activate(); return; }
            // not modal (Adeeb, 22 Nov: "search doesn't close unless I click on it"): a click anywhere else in the window closes it
            var pal = new Palette(items, hits, vocab, PinToMine); openPal = pal;
            pal.StartPosition = FormStartPosition.Manual;
            var wa = Screen.FromControl(this).WorkingArea;   /* bug-hunt L-157: kept on the screen, whatever the window's position */
            pal.Size = new Size(Math.Min(pal.Width, wa.Width - Sc(16)), Math.Min(pal.Height, wa.Height - Sc(16)));   /* 19 Dec (H6-5): smaller on a small screen - its foot is never below the taskbar */
            pal.Location = new Point(Math.Max(wa.Left, Math.Min(Left + (Width - pal.Width) / 2, wa.Right - pal.Width)), Math.Max(wa.Top, Math.Min(Top + Sc(90), wa.Bottom - pal.Height)));
            pal.FormClosed += delegate { openPal = null; var go = pal.Chosen; try { if (IsDisposed || Disposing || !IsHandleCreated) { pal.Dispose(); return; } BeginInvoke((Action)delegate { pal.Dispose(); if (go != null && !IsDisposed) go(); }); } catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; pal.Dispose(); } };   /* R2-054: closing with the app */
            if (pal.Handle != IntPtr.Zero) Reveal.Open(pal, false); pal.Show(this);
        }
        Palette openPal;
        // Rosa 4: "the internet is broken", "no internet" went to "The internet is slow" on the word internet alone
        internal static string[] CaseOf(string q)
        {
            if (AppWont(q)) return null;   /* FixMatch knows it */
            var s = Cases.Match(q); if (s == null) return s; string f0;
            /* 26 Dec: a video call is a call, a VPN that drops is the VPN - each has two kinds of words */
            if ((s[0] == "buffer" || s[0] == "drops") && (f0 = (FixMatch(q) ?? new[] { "", "" })[1]) != "") return f0 == "guide:calls" && s[0] == "buffer" ? Cases.Of("calls") : f0 == "guide:vpn" ? Cases.Of("vpn") : s;
            if (s[0] != "slow") return s;
            var f = FixMatch(q); return f != null && f[1] == "guide:whats" ? null : s;
        }

        // Ask (8 Dec): a question - three words or more, or ending in "?" - answered from the live numbers, above the results.
        // English only: in another language (or another script) one plain line says so, and the search below works as always
        internal List<PalItem> AskRows(string q)
        {
            q = (q ?? "").Trim(); int n = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
            /* a check by its own name, or something to be done: that, never a diagnosis (22 Dec, round 3) */
            if (n >= 2) { var byName = ToolNamed(q); if (byName != null) return byName; if (n < 3 && !q.EndsWith("?", StringComparison.Ordinal) && AskDo.Request(q.ToLowerInvariant())) { var done = Command(AskDo.Leads(q, M, null), q); if (done != null) return done; } }
            if (n < 3 && !(n >= 2 && q.EndsWith("?", StringComparison.Ordinal))) return null;
            if (AskDo.Foreign(q))   /* 22 Dec: it was "few of these words are in ask.txt", and plain English questions were told they weren't English */
                return L.Code == "en" && !q.Any(c => char.IsLetter(c) && c >= 128) && !q.EndsWith("?", StringComparison.Ordinal) ? null :   /* 19 Dec (H1-21): a question mark says it's a question - the note shows in English too */ new List<PalItem> { new PalItem { Group = "Ask", Title = L.T("I only understand questions in English"), Sub = L.T("Search still works below"), Icon = "mood", Acc = "q.keys" } };
            var g = AdeeboMeter.Ask.Understand(q); string lead = AskDo.Leads(q, M, null);
            /* a page, a setting or a check by what it does, in a whole sentence: straight there */
            if (lead.StartsWith("page:", StringComparison.Ordinal)) { string pg = lead.Substring(5); string[] nm; return new List<PalItem> { new PalItem { Group = "Ask", Title = pg == "settings" || !tabNames.TryGetValue(pg, out nm) ? L.T("Settings") : L.T(nm[0]), Icon = "go", Acc = "home", Words = q, Sure = true, Go = delegate { FixGo(pg); } } }; }
            if (lead.StartsWith("set:", StringComparison.Ordinal))
            {
                string lb = lead.Substring(4); var all = SetItems(); var si = all.FirstOrDefault(i => i.Label == lb) ?? all.FirstOrDefault(i => i.Label.StartsWith(lb, StringComparison.OrdinalIgnoreCase));
                if (si != null) return new List<PalItem> { new PalItem { Group = "Ask", Title = L.T(si.Label), Sub = L.T("Settings"), Icon = "settings", Acc = "reports", Words = q, Sure = true, Go = delegate { OpenSettingsAt(si.Sec); if (settingsSearch != null) settingsSearch.Box.Text = si.Label; } } };
            }
            if (lead.StartsWith("check:", StringComparison.Ordinal))
            {
                string cid = lead.Substring(6); var tl = Tools2().FirstOrDefault(x => x.Id == cid);
                if (tl != null) return new List<PalItem> { new PalItem { Group = "Ask", Title = L.T(tl.Title), Icon = "go", Acc = "home", Words = q, Sure = true, Go = delegate { FixGo("tool:" + cid); } } };
            }
            var act = Command(lead, q); if (act != null) return act;
            bool own = lead == "ask:now" || lead.StartsWith("ask:no:", StringComparison.Ordinal);   /* another time, one program, or something that can't be done: AskGate's answer, never the numbers of now */
            /* Ask off: no answers here, only where it is - the page that shows it (22 Dec, round 3) */
            if (!Cfg.AskOn && lead.StartsWith("ask:", StringComparison.Ordinal)) { string at = lead == "ask:now" ? "changes" : AskDo.PageOf(lead.Substring(4)); return at == "" ? new List<PalItem> { AskOnRow(q) } : new List<PalItem> { PageRow(at, q), AskOnRow(q) }; }
            if (Cfg.AskOn && (own || lead.StartsWith("ask:", StringComparison.Ordinal))) { string q2 = q; return new List<PalItem> { new PalItem { Group = "Ask", Title = L.T("Ask about this"), Sub = q, Icon = "question", Acc = "home", Words = q, Sure = true, Go = delegate { AskWindow.AskNow(M, q2); } } }; }
            if (!g.Sure || (!Cfg.AskOn && AdeeboMeter.Ask.IsTopic(g.Intent))) return !Cfg.AskOn && (g.Sure || q.EndsWith("?", StringComparison.Ordinal)) ? new List<PalItem> { AskOnRow(q) } : null;   /* a question about the app (flows, a page, connecting an assistant) is Ask's; with Ask off the search has it */
            /* option A (15 Dec): the search only knows it is a problem; Ask reads it with MindBot (which problem, the live
               numbers, the check to offer), so there is one reader, and the search stays light (no browser until chosen) */
            string q1 = q;
            if (Cfg.AskOn) return new List<PalItem> { new PalItem { Group = "Ask", Title = L.T("Ask about this"), Sub = q, Icon = "question", Acc = "home", Words = q, Go = delegate { AskWindow.AskNow(M, q1); } } };
            /* with Ask off (Settings > General): the checks and pages for that problem, no answer */
            double ug, un; Baseline.Usual(Brain.NetKey, out ug, out un); var r = AdeeboMeter.Ask.Answer(g.Intent, M.Latest, ug, un, 0, false);
            var rows = new List<PalItem>(); foreach (var a in r.Acts) { string go = a[1]; rows.Add(new PalItem { Group = "Ask", Title = L.T(a[0]), Icon = "go", Acc = "home", Words = q, Go = delegate { FixGo(go); } }); }
            if (rows.Count == 0) rows.Add(PageRow("guide", q)); rows.Add(AskOnRow(q)); return rows;
        }
        // Ask is off from the start (22 Dec): a question typed here is where it is missed, so one press turns it on and asks it
        PalItem AskOnRow(string q) { return new PalItem { Group = "Ask", Title = L.T("Turn on Ask (pilot)"), Sub = L.T("It answers in words, on this PC."), Icon = "question", Acc = "home", Words = q, Go = delegate { Cfg.AskOn = true; Cfg.Save(); AskSwitched(); AskWindow.AskNow(M, q); } }; }
        internal void AskSwitched() { PlaceTop(); }
        PalItem PageRow(string pg, string q) { string[] nm; return new PalItem { Group = "Ask", Title = pg == "settings" || !tabNames.TryGetValue(pg, out nm) ? L.T("Settings") : L.T(nm[0]), Icon = "go", Acc = "home", Words = q, Sure = true, Go = delegate { FixGo(pg); } }; }
        // "flush my dns", "check example.com": the thing itself. What changes something goes to Ask, where its card waits for your Yes
        List<PalItem> Command(string lead, string q)
        {
            if (!lead.StartsWith("act:", StringComparison.Ordinal)) return null; string call = lead.Substring(4), title, page, host = AskDo.HostIn(q.ToLowerInvariant()); string[] nm; bool ask = Cfg.AskOn; Action go = null;
            switch (call)
            {
                case "flush_dns": title = L.T("Empty Windows' name cache (flush DNS)"); page = "care"; break;
                case "whats_wrong": title = L.T("What's wrong?"); page = "guide:whats"; ask = false; break;
                case "where_is_the_break": title = L.T("Where's the break?"); page = "break"; ask = false; break;
                case "pc_report": title = L.T("Check this PC"); page = "care"; break;
                case "check_destination": title = tabNames.TryGetValue("dest", out nm) ? L.T(nm[0]) : host; page = "dest"; ask = false; if (host != "") go = delegate { CheckSite(host); }; break;
                case "pin_destination": case "unpin_destination": title = tabNames.TryGetValue("dest", out nm) ? L.T(nm[0]) : host; page = "dest"; break;
                case "mark_timeline": title = L.T("Put a note on the timeline"); page = "changes"; break;
                default: return null;
            }
            if (go == null) go = ask ? (Action)delegate { AskWindow.AskNow(M, q); } : delegate { FixGo(page); };
            return new List<PalItem> { new PalItem { Group = "Ask", Title = title, Sub = host, Icon = "go", Acc = "home", Words = q, Sure = true, Go = go } };
        }
        // a check's own name, with or without "run", "tool", "test": that check
        static string BareName(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s.ToLowerInvariant(), @"\([^)]*\)|[?!.,]", " ").Trim(); s = System.Text.RegularExpressions.Regex.Replace(s, @"^(?:(?:please|can you|run|start|do|open|launch|show|me|a|an|the|my) )+|(?: (?:tool|now|please|for me))+$", "").Trim(); return System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ");
        }
        List<PalItem> ToolNamed(string q)
        {
            string want = BareName(q); if (want.Length < 3) return null; Func<string, string> less = x => System.Text.RegularExpressions.Regex.Replace(x, @" (?:check|test|tool)$", ""); var all = Tools2();
            var t = all.FirstOrDefault(x => BareName(x.Title) == want || BareName(L.T(x.Title)) == want) ?? all.FirstOrDefault(x => x.Id == want.Replace(" ", "") || x.Id == less(want)); if (t == null && less(want).Contains(' ')) t = all.FirstOrDefault(x => less(BareName(x.Title)) == less(want)); if (t == null) return null; string id = t.Id;
            return new List<PalItem> { new PalItem { Group = "Ask", Title = L.T(t.Title), Icon = "go", Acc = "home", Words = q, Sure = true, Go = delegate { FixGo("tool:" + id); } } };
        }
        internal void CheckSite(string site) { tab = "dest"; ShowTab(); SyncNav(); destBox.Box.Text = site; StartDest(); }

        // one word against the vocabulary: the closest word one letter away (two for long words), or null
        internal static string Fix(string w, HashSet<string> vocab)
        {
            // bug-hunt L-158: three letters too ("dsn" -> "dns", one letter away at most); a word with a dot is a site or an address, never "fixed"
            if (w.Length < 3 || vocab.Contains(w) || w.All(char.IsDigit) || w.Contains('.')) return null;
            string best = null; int bd = w.Length >= 7 ? 3 : 2;
            foreach (var v in vocab)
            {
                if (Math.Abs(v.Length - w.Length) >= bd) continue;
                int d = EditDist(w, v, bd); if (d < bd) { bd = d; best = v; if (d == 1 && v[0] == w[0]) break; }
            }
            return best;
        }
        // Damerau-Levenshtein (a swap counts as one), stopping early past the limit
        internal static int EditDist(string a, string b, int limit)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int rowMin = int.MaxValue;
                for (int j = 1; j <= b.Length; j++)
                {
                    int c = a[i - 1] == b[j - 1] ? 0 : 1;
                    int v = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + c);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) v = Math.Min(v, d[i - 2, j - 2] + 1);
                    d[i, j] = v; if (v < rowMin) rowMin = v;
                }
                if (rowMin >= limit) return limit;
            }
            return d[a.Length, b.Length];
        }
        // how well one item matches the words: 0 = not at all
        internal static int Score(PalItem it, string[] words)
        {
            string title = it.Low ?? (it.Low = it.Title.ToLowerInvariant()); int total = 0;
            foreach (var w in words)
            {
                int best = 0;
                if (title.StartsWith(w, StringComparison.Ordinal)) best = 30;
                else if (HasWord(title, w, false)) best = 20;
                else if (title.Contains(w)) best = 8;
                else if (HasWord(it.Words, w, false)) best = 4;
                if (best == 0) return 0;
                total += best;
            }
            return total;
        }
    }

    // the search window: a box, grouped results, a hint line
    sealed class Palette : Form
    {
        static readonly char[] Space = { ' ' };
        readonly List<PalItem> all; readonly Func<string, List<PalItem>> toolHits; readonly HashSet<string> vocab; readonly Action<string> pin;
        readonly RoundBox box; readonly ListBox list; readonly Label foot; string fixedNote = "";
        public Action Chosen; public string Pinned;
        int pressRow = -1;   /* the row a left press began on; -1 when the press began elsewhere */
        internal static bool Opens(MouseButtons button, int pressRow, int row) { return button == MouseButtons.Left && row >= 0 && row == pressRow; }
        static float S { get { return Draw.S; } }
        static readonly StringFormat TitleFmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter }, SubFmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, Alignment = StringAlignment.Far };
        public Palette(List<PalItem> items, Func<string, List<PalItem>> toolHits, HashSet<string> vocab, Action<string> pin)
        {
            all = items; this.toolHits = toolHits; this.vocab = vocab; this.pin = pin;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; KeyPreview = true; BackColor = Theme.Card;
            if (SelfTest.Running) Opacity = 0;   /* 21 Dec: a test run in the background put its pop-ups on the screen of the person at the PC */
            Size = new Size((int)(680 * S), (int)(500 * S)); Padding = new Padding((int)(14 * S));
            string ex = FullView.SearchExamples[DateTime.Now.Minute % FullView.SearchExamples.Length];
            box = new RoundBox((int)(650 * S), Draw.fInput, L.T("Search anything... try") + " \"" + ex + "\"") { Dock = DockStyle.Top };
            list = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Card, ForeColor = Theme.Ink, Font = Draw.fBody, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawVariable };
            list.MeasureItem += delegate(object s, MeasureItemEventArgs e) { var it = (PalItem)list.Items[e.Index]; e.ItemHeight = (int)((it.Answer != null ? AnswerH(it.Answer) : it.Header ? 30 : 40) * S); };
            list.DrawItem += DrawRow;
            foot = new Label { Dock = DockStyle.Bottom, Height = (int)(26 * S), ForeColor = Theme.Muted, Font = Draw.fSmall, TextAlign = ContentAlignment.MiddleLeft, Text = L.T("↑↓ move · Enter open · Ctrl+P pin to your tab · Esc close") };
            var gap = new Panel { Dock = DockStyle.Top, Height = (int)(8 * S), BackColor = Theme.Page };
            Controls.Add(list); Controls.Add(foot); Controls.Add(gap); Controls.Add(box);
            box.Box.TextChanged += delegate { Typed(); }; pause.Tick += delegate { pause.Stop(); Search(); };
            Disposed += delegate { pause.Dispose(); };
            list.MouseDown += delegate(object s, MouseEventArgs e) { pressRow = e.Button == MouseButtons.Left ? list.IndexFromPoint(e.Location) : -1; };
            list.MouseUp += delegate(object s, MouseEventArgs e) { int i = list.IndexFromPoint(e.Location), p = pressRow; pressRow = -1; if (Opens(e.Button, p, i) && !((PalItem)list.Items[i]).Header) { list.SelectedIndex = i; Pick(); } };
            list.SelectedIndexChanged += delegate { if (list.SelectedIndex >= 0 && ((PalItem)list.Items[list.SelectedIndex]).Header) Step(1); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (shown == Said()) Pick(); else { enter = true; pause.Stop(); Search(); } }   /* Enter before the answer: it opens what these words find, never the list of the words before */
                else if (e.KeyCode == Keys.P && e.Control) { e.SuppressKeyPress = true; PinSel(); }
                else if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; Step(1); }   /* hunters10 L-4: suppressed, so a focused list doesn't move a second time */
                else if (e.KeyCode == Keys.Up) { e.SuppressKeyPress = true; Step(-1); }
            };
            Deactivate += delegate { Close(); };
            Shown += delegate { box.Box.Focus(); };
            Typed();
        }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using (var p = new Pen(Theme.Line)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }

        void DrawRow(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return; var it = (PalItem)list.Items[e.Index]; var g = e.Graphics; var b0 = e.Bounds;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            using (var bg = new SolidBrush(Theme.Card)) g.FillRectangle(bg, b0);
            if (it.Header)
            {
                using (var m = new SolidBrush(it.Acc == "" ? Theme.Muted : Kit.Ink(it.Acc))) Draw.Str(g, it.Title, Draw.fTiny, m, b0.X + 6 * S, b0.Bottom - 20 * S);
                return;
            }
            bool sel = (e.State & DrawItemState.Selected) != 0;
            var r = new RectangleF(b0.X + 2 * S, b0.Y + 2 * S, b0.Width - 4 * S, b0.Height - 4 * S);
            if (it.Answer != null) { DrawAnswer(g, it, r, sel); return; }
            if (sel) Theme.Fill(g, r, 8 * S, Kit.Soft(it.Acc));
            var ic = new RectangleF(r.X + 8 * S, r.Y + (r.Height - 26 * S) / 2, 26 * S, 26 * S);
            using (var cb = new SolidBrush(sel ? Theme.Card : Kit.Soft(it.Acc))) g.FillEllipse(cb, ic);
            Kit.Icon(g, it.Icon, new RectangleF(ic.X + 6 * S, ic.Y + 6 * S, 14 * S, 14 * S), Kit.Accent(it.Acc));
            float tx = ic.Right + 10 * S, right = r.Right - 8 * S;
            if (sel && it.Pin != null) { string ph = "Ctrl+P"; var ps = g.MeasureString(ph, Draw.fTiny); using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, ph, Draw.fTiny, m, right - ps.Width, r.Y + (r.Height - ps.Height) / 2); right -= ps.Width + 10 * S; }
            float subW = 0;
            if (it.Sub != "") { subW = Math.Min(g.MeasureString(it.Sub, Draw.fSmall).Width + 4, (right - tx) * 0.45f); using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, it.Sub, Draw.fSmall, m, new RectangleF(right - subW, r.Y + (r.Height - 18 * S) / 2, subW, 18 * S), SubFmt); }
            using (var ink = new SolidBrush(Theme.Ink)) Draw.Str(g, it.Title, Draw.fBody, ink, new RectangleF(tx, r.Y + (r.Height - 20 * S) / 2, right - tx - subW - 10 * S, 22 * S), TitleFmt);
        }

        // Ask's card: the answer, the line under it, three numbers with a bar each, the step Enter takes. English, like a tool's rows
        static float AnswerH(Ask.Reply a) { return 66 + a.Facts.Count * 30 + 26; }
        void DrawAnswer(Graphics g, PalItem it, RectangleF r, bool sel)
        {
            var a = it.Answer;
            Theme.Fill(g, r, 10 * S, sel ? Kit.Soft(it.Acc) : Theme.Soft);
            Draw.LvDot(g, a.Lv, r.X + 12 * S, r.Y + 15 * S, 12 * S, 12 * S);
            float tx = r.X + 34 * S, tw = r.Right - tx - 12 * S, y = r.Y + 9 * S;
            using (var ink = new SolidBrush(Theme.Ink)) Draw.Str(g, a.Title, Draw.fBodyB, ink, new RectangleF(tx, y, tw, 22 * S), TitleFmt);
            using (var muted = new SolidBrush(Theme.Muted))
            {
                if (a.Sub != "") Draw.Str(g, a.Sub, Draw.fSmall, muted, new RectangleF(tx, y + 23 * S, tw, 18 * S), TitleFmt);
                y = r.Y + 56 * S;
                using (var ink = new SolidBrush(Theme.Ink))
                using (var right = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far })
                    foreach (var f in a.Facts)
                    {
                        Kit.Icon(g, f.Icon, new RectangleF(tx, y + 1 * S, 14 * S, 14 * S), Theme.Muted);
                        Draw.Str(g, f.Name, Draw.fSmall, ink, new RectangleF(tx + 20 * S, y, tw * 0.5f, 18 * S), TitleFmt);
                        string us = f.Usual != "" ? "  · " + f.Usual : ""; float uw = us != "" ? g.MeasureString(us, Draw.fSmall).Width : 0;
                        if (us != "") Draw.Str(g, us, Draw.fSmall, muted, new RectangleF(r.Right - 12 * S - uw, y, uw + 2, 18 * S), right);
                        Draw.Str(g, f.Value, Draw.fSmall, ink, new RectangleF(tx, y, tw - uw, 18 * S), right);
                        var bar = new RectangleF(tx + 20 * S, y + 19 * S, tw - 20 * S, 4 * S);
                        Theme.Fill(g, bar, 2 * S, Theme.Line);
                        if (f.Lv != 3) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(4 * S, bar.Width * f.Frac), bar.Height), 2 * S, Theme.Lv(f.Lv));
                        y += 30 * S;
                    }
                Draw.Str(g, L.T("Enter") + " · " + it.Sub + "   ·   " + L.T("live numbers, nothing sent"), Draw.fTiny, muted, new RectangleF(tx, y + 4 * S, tw, 16 * S), TitleFmt);
            }
        }

        void Step(int dir)
        {
            int n = list.Items.Count, i = list.SelectedIndex;
            for (int k = 0; k < n; k++)
            {
                i += dir; if (i < 0 || i >= n) return;
                if (!((PalItem)list.Items[i]).Header) { list.SelectedIndex = i; return; }
            }
        }

        // Rosa 2: typing never waits for the search. A letter only restarts a short pause; then one search runs beside the window
        // (never two at once), and its answer is shown only if the box still says the same
        readonly System.Windows.Forms.Timer pause = new System.Windows.Forms.Timer { Interval = 140 };
        string shown, looking; bool enter;   /* what the list answers; what is being searched (null: nothing); Enter pressed while it was */
        string Said() { return box.Box.Text.Trim().ToLowerInvariant(); }
        void Typed()
        {
            enter = false; pause.Stop(); string q = Said(); if (q == shown) return;
            if (q == "") { fixedNote = ""; Show(Rows(q)); shown = q; return; }   /* the pages: ready at once */
            pause.Start();
        }
        void Search()
        {
            string q = Said(); if (looking != null || q == shown || IsDisposed) return;   /* one is running: its end starts the next */
            looking = q;
            System.Threading.Tasks.Task.Factory.StartNew(delegate
            {
                List<PalItem> rows = null;
                try { rows = Rows(q); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("search \"" + q.Length + " letters\": " + e); }
                try { BeginInvoke((Action)delegate { Found(q, rows); }); } catch (InvalidOperationException) { }   /* closed meanwhile */
            });
        }
        void Found(string q, List<PalItem> rows)
        {
            looking = null; if (IsDisposed) return;
            if (q != Said()) { if (Said() != "" && !pause.Enabled) Search(); return; }   /* stale: dropped */
            if (rows != null) Show(rows); shown = q;
            if (enter) { enter = false; if (rows != null) Pick(); }
        }
        // what the self-test reads: typing, then the answer
        internal string TestShown { get { return shown; } }
        internal void TestType(string s) { box.Box.Text = s; }
        internal void TestEnter() { OnKeyDown(new KeyEventArgs(Keys.Enter)); }
        internal List<string> TestRows() { return list.Items.Cast<PalItem>().Select(i => i.Title).ToList(); }
        List<PalItem> Rows(string q)
        {
            var words = q.Split(Space, StringSplitOptions.RemoveEmptyEntries);
            var rows = new List<PalItem>(); fixedNote = "";
            if (words.Length == 0)
            {
                var recent = (Cfg.Searches ?? "").Split('|').Where(x => x.Trim() != "").Take(6).ToList();
                if (recent.Count > 0)
                {
                    rows.Add(new PalItem { Header = true, Title = L.T("Recent searches"), Acc = "" });
                    foreach (var r0 in recent) { string rr = r0; rows.Add(new PalItem { Title = rr, Icon = "search", Acc = "home", Go = delegate { box.Box.Text = rr; box.Box.SelectionStart = rr.Length; } }); }
                }
                rows.Add(new PalItem { Header = true, Title = L.T("Pages"), Acc = "" });
                rows.AddRange(all.Where(i => i.Group == "Pages").Take(12));
                return rows;
            }
            var hits = Find(words);
            if (hits.Count == 0)
            {
                // a typo? fix each word towards a word we know
                var fixd = words.Select(w => FullView.Fix(w, vocab) ?? w).ToArray();
                if (!fixd.SequenceEqual(words)) { hits = Find(fixd); if (hits.Count > 0) fixedNote = string.Join(" ", fixd); }
            }
            // looks like a site name: offer to check it
            if (words.Length == 1 && q.Contains('.') && !q.EndsWith(".", StringComparison.Ordinal) && q.Length < 120)
            {
                string site = q;
                hits.Add(new PalItem { Group = "Sites", Title = L.T("Check") + " " + site, Sub = L.T("Check a destination"), Icon = "dest", Acc = "dest", Pin = "site:" + site, Go = delegate { var fv = FindForm<FullView>(); if (fv != null) fv.CheckSite(site); } });
            }
            if (fixedNote != "") rows.Add(new PalItem { Header = true, Title = L.T("Showing results for") + " \"" + fixedNote + "\"", Acc = "q.keys" });
            foreach (var grp in FullView.SearchGroups)
            {
                var gl = hits.Where(h => h.Group == grp).ToList(); if (gl.Count == 0) continue;
                int cap = grp == "Tools" ? 8 : grp == "Ask" ? 10 : 5;   /* bug-hunt L-156: "5 of 12" when more matched than are shown */
                rows.Add(new PalItem { Header = true, Title = L.T(grp) + "  ·  " + (gl.Count > cap ? cap + " " + L.T("of") + " " + gl.Count : gl.Count.ToString(CultureInfo.CurrentCulture)), Acc = "" });
                rows.AddRange(gl.Take(cap));
            }
            if (rows.Count == 0)
            {
                rows.Add(new PalItem { Header = true, Title = L.T("Nothing by that name"), Acc = "" });
                rows.Add(new PalItem { Title = Buddy.NotFound(), Icon = "mood", Acc = "q.keys" });
                rows.Add(new PalItem { Title = L.T("Browse every tool"), Icon = "tool", Acc = "toolbox", Go = delegate { var fv = FindForm<FullView>(); if (fv != null) fv.OpenNav("toolbox"); } });
            }
            return rows;
        }
        List<PalItem> Find(string[] words)
        {
            var hits = toolHits(string.Join(" ", words));
            foreach (var it in all) { int sc = FullView.Score(it, words); if (sc > 0) { it.Rank = sc; hits.Add(it); } }
            return hits.Select((h, i) => new { h, i }).OrderBy(x => Array.IndexOf(FullView.SearchGroups, x.h.Group)).ThenByDescending(x => x.h.Group == "Tools" ? -x.i : x.h.Rank).Select(x => x.h).ToList();
        }
        static T FindForm<T>() where T : Form { return Application.OpenForms.OfType<T>().FirstOrDefault(f => f.Visible) ?? Application.OpenForms.OfType<T>().FirstOrDefault(); }   /* review 1.1.6 U2 #4: never the hidden phone-runner view */
        void Show(List<PalItem> rows)
        {
            list.BeginUpdate(); list.Items.Clear(); foreach (var r in rows) list.Items.Add(r); list.EndUpdate();
            Step(1);
        }
        void Remember()
        {
            string q = box.Box.Text.Trim().Replace("|", " "); if (q.Length < 2 || q.Length > 60) return;
            var l = (Cfg.Searches ?? "").Split('|').Where(x => x.Trim() != "" && !string.Equals(x, q, StringComparison.OrdinalIgnoreCase)).ToList();
            l.Insert(0, q); Cfg.Searches = string.Join("|", l.Take(6)); Cfg.Save();
        }
        void Pick()
        {
            if (list.SelectedIndex < 0) return; var it = (PalItem)list.Items[list.SelectedIndex]; if (it.Header || it.Go == null) return;
            if (it.Icon == "search") { it.Go(); return; }   /* a recent search fills the box */
            Remember(); Chosen = it.Go; Close();
        }
        void PinSel()
        {
            if (list.SelectedIndex < 0) return; var it = (PalItem)list.Items[list.SelectedIndex]; if (it.Header || it.Pin == null) return;
            pin(it.Pin); Pinned = it.Pin; Remember();
            foot.Text = L.T("Pinned to your tab") + ": " + it.Title; foot.ForeColor = Kit.Ink("mine");
        }
    }

    // the few plain words when a search finds nothing (the moods take these over in the companion wave)
    static class Buddy
    {
        static readonly string[] Lines = { "Nothing here by that name. Fewer words usually find it.", "Nothing found. Say what is wrong in a few words, like \"my internet is slow\".", "Not a thing I have. Yet. Try another word?", "Searched every drawer. Try a shorter word." };
        static int last = -1; static readonly Random rnd = new Random();
        public static string NotFound() { int i; do i = rnd.Next(Lines.Length); while (i == last && Lines.Length > 1); last = i; return L.T(Lines[i]); }
    }
}
