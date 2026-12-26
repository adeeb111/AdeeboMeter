// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== points dashboard
    // One place for every feature: your rank, how to earn, and every tool, Learn topic and page as a row with its points
    // and a Go that takes you straight there (a tool opens with its Example). The Adeebo button in the header opens it.
    sealed partial class FullView
    {
        Panel pointsPage; DB pointsCanvas; RoundBox pointsSearch; DateTime pointsFlashUntil; string pointsFlash = "";
        string learnSeen = ""; DateTime learnAt; bool learnTimed;

        sealed class PtItem { public string Key = "", Title = "", Tag = "", Group = ""; public bool Replay; public int Value; public Action Go; }
        List<PtItem> ptItems; static readonly char[] Space = { ' ' };

        // the pages: points key, tab, name, what it is
        static readonly string[][] PtPages =
        {
            new[] { "page.guide", "guide", "What's wrong?", "answers in plain words, step by step" },
            new[] { "page.dest", "dest", "Check a destination", "is it me, the path or the site?" },
            new[] { "page.health", "health", "PC health", "memory, disk, heat and crashes" },
            new[] { "page.conn", "conn", "Connections", "every app's connections right now" },
            new[] { "page.link", "link", "Wi-Fi and link", "signal, channel and roams" },
            new[] { "page.procs", "procs", "Apps", "which app uses the network" },
            new[] { "page.security", "security", "Security scorecard", "what's open and exposed on this PC" },
            new[] { "page.gamer", "gamer", "Gamer Zone", "add a game and watch its ping" },
            new[] { "page.travel", "travel", "Packet journey", "one conversation, packet by packet" },
            new[] { "page.replay", "replay", "History", "replay any minute of a day you recorded" },
            new[] { "page.changes", "changes", "What's happened", "everything on this PC and network for 7 days" },
            new[] { "page.windows", "windows", "Windows inside", "what Windows runs, explained" },
            new[] { "page.live", "live", "Live capture", "who's talking on your network, packet by packet" },
        };

        Panel BuildPointsPage()
        {
            pointsPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            pointsCanvas = new DB { Name = "pointsCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            pointsCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintPoints(e.Graphics); }; Wire(pointsCanvas);
            var top = new Panel { Dock = DockStyle.Top, Height = Sc(56), BackColor = Theme.Page, Padding = new Padding(Sc(24), Sc(12), Sc(24), Sc(8)) };
            pointsSearch = new RoundBox(Sc(420), Draw.fInput, "Find a feature... mtr, dns, wifi, certificate") { Dock = DockStyle.Left };
            pointsSearch.Box.TextChanged += delegate { pointsCanvas.AutoScrollPosition = Point.Empty; pointsCanvas.Invalidate(); };
            pointsSearch.Box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var f = PtFiltered().FirstOrDefault(); if (f != null) f.Go(); } };
            top.Controls.Add(pointsSearch);
            pointsPage.Controls.Add(pointsCanvas); pointsPage.Controls.Add(top); pointsPage.Controls.Add(HeadStrip("star", "Points"));
            return pointsPage;
        }

        List<PtItem> PtAll()
        {
            if (ptItems != null) return ptItems;
            var l = new List<PtItem>();
            foreach (var t in Tools2())
            {
                string id = t.Id, sec = SectionOf(t); var term = Explain.Term("tb." + id);
                l.Add(new PtItem
                {
                    Key = id, Title = t.Title, Tag = term != null ? term.Tag : "", Group = sec == "health" ? "The PC" : SectionName(sec), Replay = Points.Replay.Contains(id), Value = Points.Value(id),
                    Go = delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); SelectTool(id); ShowExample(); }   /* THE PC tools too: their Example first, never a whole-disk scan straight away */
                });
            }
            foreach (var t in Knowledge.Learn())
            {
                string id = t.Id;
                Action go = delegate { tab = "learn"; ShowTab(); learnSel = "topic:" + id; learnPkts = null; learnInfo.AutoScrollPosition = Point.Empty; learnList.Invalidate(); learnInfo.Invalidate(); };
                l.Add(new PtItem { Key = "learn." + id, Title = t["title"], Tag = t["tag"], Group = "Learn", Value = Points.Value("learn." + id), Go = go });
                if (t["check"] != "") l.Add(new PtItem { Key = "check." + id, Title = t["title"], Tag = CheckParts(t["check"])[0], Group = "Check yourself", Value = Points.Value("check." + id), Go = go });
            }
            // lab challenges, subnetting streaks, the packet journey
            foreach (var lab in Labs)
            {
                string id = lab[0]; Action go = delegate { tab = "learn"; ShowTab(); learnSel = "lab:" + id; learnInfo.AutoScrollPosition = Point.Empty; learnList.Invalidate(); learnInfo.Invalidate(); };
                if (id == "quiz") { l.Add(new PtItem { Key = "quiz.5", Title = "Subnetting: 5 in a row", Tag = "network, broadcast, hosts - without a slip", Group = "Challenges", Value = Points.Value("quiz.5"), Go = go }); l.Add(new PtItem { Key = "quiz.10", Title = "Subnetting: 10 in a row", Tag = "the same, twice as long", Group = "Challenges", Value = Points.Value("quiz.10"), Go = go }); continue; }
                string goal; LabGoals.TryGetValue(id, out goal);
                l.Add(new PtItem { Key = "lab." + id, Title = lab[1], Tag = goal ?? "", Group = "Challenges", Value = Points.Value("lab." + id), Go = go });
            }
            l.Add(new PtItem { Key = "journey.explain", Title = "Explain a packet journey", Tag = "capture one of your own connections and press Explain", Group = "Challenges", Value = Points.Value("journey.explain"), Go = delegate { tab = "travel"; ShowTab(); } });
            // Learn › Games: each scenario, case, puzzle and quick-fire round once
            foreach (var key in LearnGames.Keys())
            {
                string k2 = key, gid = key.StartsWith("game.quick.", StringComparison.Ordinal) ? key.Substring(11) : key.Split('.')[1];
                var gd = LearnGames.All.FirstOrDefault(z => z[0] == gid); string sub = key.Substring(key.LastIndexOf('.') + 1);
                var f = LearnGames.Faults.FirstOrDefault(z => "game.room." + z.Id == key);
                string title = gd == null ? key : gid == "room" && f != null ? gd[1] + ": " + f.Name : gid == "detective" ? gd[1] + " #" + sub : gid == "thief" ? gd[1] + ": " + sub : gd[1];
                l.Add(new PtItem { Key = k2, Title = title, Tag = gd != null ? gd[2] : "", Group = "Games", Value = Points.Value(k2), Go = delegate { tab = "learn"; ShowTab(); learnSel = "game:" + gid; learnInfo.AutoScrollPosition = Point.Empty; learnList.Invalidate(); learnInfo.Invalidate(); } });
            }
            // 1.1.6 Network Lab: each fault watched to the end in Break it (read back from the lab window's storage)
            foreach (var fl in LabLink.Faults) l.Add(new PtItem { Key = "nlab." + fl[0], Title = "Network Lab: " + fl[1], Tag = "Break it - watch the packet to where it fails", Group = "Challenges", Value = Points.Value("nlab." + fl[0]), Go = delegate { OpenLab(null, true); } });
            foreach (var pg in PtPages) { string tb = pg[1]; l.Add(new PtItem { Key = pg[0], Title = pg[2], Tag = pg[3], Group = "Pages", Value = Points.Value(pg[0]), Go = delegate { tab = tb; ShowTab(); } }); }
            foreach (var pa in Paths) { var p2 = pa; l.Add(new PtItem { Key = "path." + pa.Id, Title = pa.Title, Tag = pa.Tag, Group = "Learning paths", Value = Points.Value("path." + pa.Id), Go = delegate { tab = "points"; ShowTab(); pointsSearch.Box.Text = ""; pointsCanvas.AutoScrollPosition = Point.Empty; pointsCanvas.Invalidate(); } }); }
            return ptItems = l;
        }

        // ---------- the Adeebo Award card (500 points): a picture you send yourself - AdeeboMeter sends nothing
        string awardFile = "", awardCode = "", awardName = "", awardDate = ""; int awardTotal; DateTime awardCopied;
        void MakeAwardCard()
        {
            int total = Points.Me.Total; if (total < Points.AwardAt) return;
            string name = AskName(awardName); if (name == null) return; name = HallOfFame.CleanName(name);
            // a name of only emoji or symbols cleans to nothing: the card would show "A network detective" but its code would be for an
            // empty name - a card nobody could ever claim. Ask again instead.
            while (name == "" || HallOfFame.MixedScript(name)) { AskCard.Show(this, name == "" ? L.T("Your name needs at least one letter or number - emoji and symbols alone can't go on the card.") : L.T("One word in your name mixes Latin letters with Cyrillic or Greek look-alikes - type it in one alphabet."), "AdeeboMeter", MessageBoxButtons.OK, MessageBoxIcon.Information); name = AskName(""); if (name == null) return; name = HallOfFame.CleanName(name); }
            string date = HallOfFame.Date(DateTime.Now), code = HallOfFame.Code(HallOfFame.Key, name, total, date);
            var all = PtAll(); var toolIds = new HashSet<string>(Tools2().Select(t => t.Id));
            var st = new HallOfFame.Stats
            {
                ToolsAll = toolIds.Count(id => Points.Value(id) > 0), Tools = toolIds.Count(id => Points.Value(id) > 0 && Points.Me.Has(id)),
                TopicsAll = Knowledge.Learn().Count, Topics = Knowledge.Learn().Count(t => Points.Me.Has("learn." + t.Id)), Checks = Knowledge.Learn().Count(t => Points.Me.Has("check." + t.Id)),
                LabsAll = Labs.Length - 1, Labs = Labs.Count(l => Points.Me.Has("lab." + l[0])), Paths = Paths.Where(p => Points.Me.Has("path." + p.Id)).Select(p => p.Title).ToArray()
            };
            using (var d = new SaveFileDialog { Title = L.T("Save your Adeebo Award card"), Filter = "PNG picture (*.png)|*.png", FileName = "Adeebo-Award-" + (name == "" ? "card" : name.Replace(' ', '-')) + ".png", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), OverwritePrompt = true, AddExtension = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { using (var bmp = HallOfFame.Card(name, total, date, code, st)) bmp.Save(d.FileName, System.Drawing.Imaging.ImageFormat.Png); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("award card: " + e.Message); pointsFlash = L.T("Couldn't save the card") + " - " + e.Message; pointsFlashUntil = DateTime.Now.AddSeconds(8); SyncPointsBtn(); return; }
                awardFile = d.FileName; awardCode = code; awardName = name; awardTotal = total; awardDate = date;
                try { Clipboard.SetText(HallOfFame.Text(name, total, date, code)); awardCopied = DateTime.Now; } catch (Exception ce) { CopyFailed(ce); }
                Program.Log("award card saved (" + (code != "" ? "official" : "unofficial build") + ")");
            }
            pointsCanvas.Invalidate();
        }
        // what to do with the card now
        float PaintAwardSent(Graphics g, float x, float y, float w, Brush ink, Brush sub, Brush blue)
        {
            var box = new RectangleF(x, y, w, 128 * S); Theme.Fill(g, box, 14 * S, Theme.Soft);
            g.DrawString(L.T("Your card is saved") + " - " + System.IO.Path.GetFileName(awardFile) + (awardCode != "" ? "  ·  " + awardCode : ""), Draw.fBodyB, ink, x + 18 * S, y + 14 * S);
            g.DrawString(awardCode != "" ? L.T("Send it to the Hall of Fame: the claim code is checked and you're added automatically - no account needed.") : L.T("This copy of AdeeboMeter was built from the source, so the card has no claim code and can't go in the Hall of Fame. The download from the website can."), Draw.fSmall, sub, new RectangleF(x + 18 * S, y + 40 * S, w - 36 * S, 40 * S));
            float bx = x + 18 * S;
            foreach (var b in new[] { new[] { "Send it to the Hall of Fame ›", HallOfFame.Form }, new[] { "The Hall of Fame page ›", HallOfFame.Page }, new[] { "Show the picture", "" } })
            {
                if (awardCode == "" && b[1] == HallOfFame.Form) continue;
                var sz = g.MeasureString(L.T(b[0]), Draw.fBodyB); var r = new RectangleF(bx, y + 86 * S, sz.Width + 4 * S, 26 * S);
                g.DrawString(L.T(b[0]), Draw.fBodyB, blue, bx, y + 88 * S); string url = b[1];
                ActNamed(pointsCanvas, r, delegate { if (url == HallOfFame.Form) SendCard(); else if (url != "") Crash.OpenUrl(url); else try { Program.Explorer("/select,\"" + awardFile + "\""); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("award card: " + e.Message); } }, L.T(b[0]));
                bx += sz.Width + 28 * S;
            }
            return box.Bottom + 18 * S;
        }
        // a small box for the name on the card
        string AskName(string start)
        {
            using (var f = new Form { Text = L.T("Your Adeebo Award card"), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(Sc(460), Sc(170)), BackColor = Theme.Card, ForeColor = Theme.Ink, ShowInTaskbar = false })
            {
                var lb = new Label { Text = L.T("Your name as it should appear in the Hall of Fame. Letters, numbers, spaces and . - _ ' - up to 32."), Font = Draw.fBody, Location = new Point(Sc(18), Sc(14)), Size = new Size(Sc(424), Sc(44)) };
                var tb = new TextBox { Text = start ?? "", Font = Draw.fInput, Location = new Point(Sc(18), Sc(64)), Width = Sc(424), MaxLength = 40 };
                var ok = new Button { Text = L.T("Make the card"), DialogResult = DialogResult.OK, Location = new Point(Sc(250), Sc(118)), Size = new Size(Sc(110), Sc(32)) };
                var no = new Button { Text = L.T("Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(Sc(368), Sc(118)), Size = new Size(Sc(74), Sc(32)) };
                f.Controls.AddRange(new Control[] { lb, tb, ok, no }); f.AcceptButton = ok; f.CancelButton = no;
                Kit.Polish(f); return f.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
            }
        }

        // ---------- learning paths: a short list in a sensible order; finishing one is +10, once
        sealed class PathDef { public string Id, Title, Tag; public string[] Keys; }
        static readonly PathDef[] Paths =
        {
            new PathDef { Id = "home", Title = "Home user", Tag = "why the internet is slow", Keys = new[] { "learn.osi", "learn.open-website", "learn.dns", "learn.dhcp", "learn.wifi", "learn.speed-vs-delay", "learn.background-chatter", "page.guide", "speedtest", "hotel", "usb", "winupdate", "lab.airtime" } },
            new PathDef { Id = "gamer", Title = "Gamer", Tag = "ping, jitter and lag", Keys = new[] { "learn.udp", "learn.speed-vs-delay", "learn.streaming-vs-calls", "page.gamer", "ping", "lag", "bloat", "gamecompare", "lab.bloat", "lab.jitter", "lab.game" } },
            new PathDef { Id = "engineer", Title = "Network engineer", Tag = "TCP, routing and subnets", Keys = new[] { "learn.tcp", "learn.mtu", "learn.nat", "learn.ipv6", "learn.bgp", "mtr", "mtu", "subnet", "vlsm", "lab.tcp", "lab.mtu", "lab.route", "quiz.10", "journey.explain" } },
        };
        public static IEnumerable<string> PathKeys { get { return Paths.SelectMany(p => p.Keys); } }   /* the self-test checks every one exists */
        // is this a points key something on the Points page can earn? (the self-test runs every path step through it)
        public static bool PtKeyKnown(string k)
        {
            if (k.StartsWith("learn.", StringComparison.Ordinal)) return Knowledge.Topic(k.Substring(6)) != null;
            if (k.StartsWith("check.", StringComparison.Ordinal)) { var t = Knowledge.Topic(k.Substring(6)); return t != null && t["check"] != ""; }
            if (k.StartsWith("lab.", StringComparison.Ordinal)) return LabGoals.ContainsKey(k.Substring(4)) && k != "lab.quiz";
            if (k.StartsWith("page.", StringComparison.Ordinal)) return PtPages.Any(p => p[0] == k);
            if (k.StartsWith("game.", StringComparison.Ordinal)) return LearnGames.Known(k);
            if (k.StartsWith("nlab.", StringComparison.Ordinal)) return LabLink.KnownFault(k);   /* 1.1.6 Network Lab: Break it, one fault watched to the end */
            if (k == "quiz.5" || k == "quiz.10" || k == "journey.explain") return true;
            if (k.StartsWith("path.", StringComparison.Ordinal)) return Paths.Any(p => "path." + p.Id == k);
            return Explain.Term("tb." + k) != null && Points.Value(k) > 0;
        }
        void CheckPaths()
        {
            if (!Cfg.Points) return;
            foreach (var p in Paths) if (!Points.Me.Has("path." + p.Id) && p.Keys.All(Points.Me.Has)) EarnPts("path." + p.Id, true, true);
        }
        // "question | right answer | wrong | wrong | wrong"
        static string[] CheckParts(string s) { return (s ?? "").Split('|').Select(x => x.Trim()).ToArray(); }
        IEnumerable<PtItem> PtFiltered()
        {
            string q = pointsSearch == null ? "" : pointsSearch.Box.Text.Trim();
            if (q == "") return PtAll();
            var words = q.Split(Space, StringSplitOptions.RemoveEmptyEntries);
            return PtAll().Where(i => words.All(wd => (i.Title + " " + L.T(i.Title) + " " + i.Tag + " " + i.Group + " " + L.T(i.Group) + " " + i.Key).IndexOf(wd, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        // award once, flash it on the header button; returns the line to show ("+2 points", "+2 replay bonus" or "")
        string EarnPts(string id, bool opened, bool completed)
        {
            if (!Cfg.Points || !completed) return "";
            bool had = Points.Me.Has(id); int before = Points.Me.Total, n = Points.Me.Award(id, opened, true, DateTime.UtcNow);
            if (n <= 0) return "";
            Program.Log("adeebo points: " + id + " +" + n + " (total " + Points.Me.Total + ")");
            string line = had ? "+" + n + " " + L.T("replay bonus") : id.StartsWith("path.", StringComparison.Ordinal) ? "+" + n + " " + L.T("path finished") : "+" + n + " " + L.T("Points");
            pointsFlash = line; pointsFlashUntil = DateTime.Now.AddSeconds(5);
            if (before < Points.AwardAt && Points.Me.Total >= Points.AwardAt) { pointsFlash = L.T("You got the Adeebo Award!"); pointsFlashUntil = DateTime.Now.AddSeconds(12); Program.Log("adeebo points: the Adeebo Award"); }
            SyncPointsBtn();
            if (!id.StartsWith("path.", StringComparison.Ordinal)) CheckPaths();
            if (pointsCanvas != null && tab == "points") pointsCanvas.Invalidate();
            return line;
        }
        void SyncPointsBtn()
        {
            // bug-hunt ML-77: the Adeebo page opens from the ⋯ menu; the old header button was made but never placed, so it's gone
            if (dotsBtn == null) return;
            bool dot = DateTime.Now < pointsFlashUntil; if (dotsBtn.Dot != dot) { dotsBtn.Dot = dot; dotsBtn.Invalidate(); }   /* points just earned: a gold dot on the ⋯ button */
        }
        // "first use" means doing something there - a click or a key on the page - not just opening the tab
        readonly HashSet<string> useWatched = new HashSet<string>();
        void WatchUse(string tabId)
        {
            if (tabId == "gamer" || tabId == "replay" || useWatched.Contains(tabId) || !PtPages.Any(p => p[1] == tabId)) return;
            var pages = new Dictionary<string, Control> { { "guide", guidePage }, { "dest", destPage }, { "live", livePage }, { "health", healthPage }, { "conn", connPage }, { "link", linkPage }, { "procs", procPage }, { "security", securityPage }, { "travel", travelPage }, { "changes", changesPage }, { "windows", insidePage } };
            Control page; if (!pages.TryGetValue(tabId, out page) || page == null) return;
            useWatched.Add(tabId); string id = tabId;
            Action<Control> hook = null;
            // a real action only: a button, a switch, Enter in a box (clicks on painted actions count in Wire) - never a click on empty space
            hook = c => { if (c is ButtonBase || c is PillButton) c.Click += delegate { PageUsed(id); }; var tb = c as TextBox; if (tb != null) tb.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) PageUsed(id); }; foreach (Control k in c.Controls) hook(k); };
            hook(page);
        }
        // a page's first real use (Gamer Zone: a game added; History: a real day on screen; the others: a click or a key there)
        void PageUsed(string tabId)
        {
            if (!Cfg.Points) return;
            var pg = PtPages.FirstOrDefault(p => p[1] == tabId); if (pg == null || Points.Me.Has(pg[0])) return;
            if (tabId == "gamer" && Games.MonitoredCount() == 0) return;
            if (tabId == "replay" && (replayData == null || replayExample || replayData.M.Count == 0)) return;
            EarnPts(pg[0], true, true);
        }
        // a Learn topic read to the end: its end on screen, after 15 s on it
        void LearnRead(float end)
        {
            if (!Cfg.Points || !learnSel.StartsWith("topic:", StringComparison.Ordinal)) return;
            if (learnSel != learnSeen) { learnSeen = learnSel; learnAt = DateTime.Now; learnTimed = false; }
            string key = "learn." + learnSel.Substring(6); if (Points.Me.Has(key)) return;
            bool atEnd = -learnInfo.AutoScrollPosition.Y + learnInfo.ClientSize.Height >= end - 30 * S;
            if (atEnd && (DateTime.Now - learnAt).TotalSeconds >= 15) EarnPts(key, true, true);
        }
        bool LearnPending { get { return Cfg.Points && tab == "learn" && learnSel.StartsWith("topic:", StringComparison.Ordinal) && !Points.Me.Has("learn." + learnSel.Substring(6)); } }

        // the badge wall (PLAN 11.5): one badge per group - in colour once every item in it is done, a ring for how far along, grey before
        static readonly Dictionary<string, string> BadgeIcons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Network", "route" }, { "Devices", "devices" }, { "Traffic Lab", "traffic" }, { "Engineer", "tool" }, { "Hardware nerds", "cpu" }, { "The PC", "cpu" },   /* bug-hunt ML-89: every Toolbox section has its own; the old "Security" group is gone */ { "Windows", "windows" }, { "Learn", "learn" },
            { "Games", "game" }, { "Challenges", "star" }, { "Check yourself", "check" }, { "Learning paths", "go" }, { "Pages", "home" } };
        string ptOpen = ""; bool ptShow;   /* the badge whose features are listed; ptShow: just picked, so bring its list into view */
        float PaintBadges(Graphics g, float x, float y, float w)
        {
            var groups = PtAll().Where(i => i.Group != "" && !Points.NoEarn.Contains(i.Key) && !Points.Me.Tried(i.Key)).GroupBy(i => i.Group).ToList();   /* 26 Dec: a badge opens its own list under the page - all of them at once were 700 rows; T91-3: tools that earn nothing never count against a badge */ if (groups.Count == 0) return y;
            using (var muted = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("BADGES"), Draw.fBodyB, muted, x, y); y += 26 * S; float x0 = x, y0 = y, w0 = w; x += 12 * S; w -= 24 * S; y += 12 * S;
            float bw = 104 * S, bh = 128 * S; int per = Math.Max(1, (int)((w + 10 * S) / (bw + 10 * S))); int k = 0; Kit.Box(g, new RectangleF(x0, y0, w0, ((groups.Count + per - 1) / per) * (bh + 10 * S) + 10 * S));   /* two lines for a name: "Hardware nerds" was cut to "Hardware ner…" (1.1.6 walk) */
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                foreach (var gr in groups)
                {
                    int all = gr.Count(), done = gr.Count(i => Points.Me.Has(i.Key)); bool full = done == all && all > 0, some = done > 0;
                    var r = new RectangleF(x + (k % per) * (bw + 10 * S), y + (k / per) * (bh + 10 * S), bw, bh);
                    var c = new RectangleF(r.X + (bw - 56 * S) / 2, r.Y + 6 * S, 56 * S, 56 * S);
                    string gk = gr.Key; bool open = gk == ptOpen; if (open) Theme.Fill(g, new RectangleF(r.X + 2 * S, r.Y, bw - 4 * S, bh), 14 * S, Theme.BlueSoft);
                    ActNamed(pointsCanvas, r, delegate { ptOpen = gk == ptOpen ? "" : gk; ptShow = ptOpen != ""; pointsCanvas.Invalidate(); }, L.T(gk) + " " + done + " / " + all);
                    using (var fb = new SolidBrush(full ? Theme.LvSoft(1) : some ? Kit.Soft("learn") : Theme.Soft)) g.FillEllipse(fb, c);
                    using (var tp = new Pen(full ? Theme.Amber : Theme.Track, 3 * S)) g.DrawEllipse(tp, c);
                    if (some && !full) using (var ap = new Pen(Kit.Accent("learn"), 3 * S)) g.DrawArc(ap, c, -90, 360f * done / all);
                    string icon; if (!BadgeIcons.TryGetValue(gr.Key, out icon)) icon = "star";
                    Kit.Icon(g, icon, new RectangleF(c.X + 16 * S, c.Y + 16 * S, 24 * S, 24 * S), full ? Theme.Amber : some ? Kit.Accent("learn") : Theme.Muted);
                    g.DrawString(L.T(gr.Key), Draw.fSmall, some ? ink : muted, new RectangleF(r.X, c.Bottom + 6 * S, bw, 36 * S), center);
                    g.DrawString(done + " / " + all, Draw.fTiny, muted, new RectangleF(r.X, c.Bottom + 44 * S, bw, 16 * S), center);
                    k++;
                }
            return y + ((k + per - 1) / per) * (bh + 10 * S) + 12 * S;
        }
        void PaintPoints(Graphics g)
        {
            g.TranslateTransform(pointsCanvas.AutoScrollPosition.X, pointsCanvas.AutoScrollPosition.Y); Begin(pointsCanvas);
            CheckPaths();   /* a path finished before 1.1.5 (or in another window) is paid the first time this page is drawn */
            float x = 24 * S, y = 8 * S, w = pointsCanvas.ClientSize.Width - 48 * S;
            float top = -pointsCanvas.AutoScrollPosition.Y, bottom = top + pointsCanvas.ClientSize.Height;
            int total = Points.Me.Total, left; string rank = Points.Rank(total), next = Points.Next(total, out left);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted)) using (var line = new Pen(Theme.Line2))
            using (var blue = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) using (var green = new SolidBrush(Theme.Green))
            using (var nowrap = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                bool searching = pointsSearch.Box.Text.Trim() != "";
                if (!searching)
                {
                    // the rank card
                    bool award = total >= Points.AwardAt;
                    var card = new RectangleF(x, y, w, 96 * S); Theme.Fill(g, card, 14 * S, award ? Theme.LvSoft(1) : Theme.BlueSoft);
                    if (award) Theme.Stroke(g, card, 14 * S, Theme.Amber, 2);
                    g.DrawString(award ? "★  " + L.T("You got the Adeebo Award") + "  ·  " + total + " " + L.T("Points") : L.T(rank) + "  ·  " + total + " " + L.T(total == 1 ? "Adeebo Point" : "Points"), Draw.fTitle, ink, x + 18 * S, y + 14 * S);
                    if (award)
                    {
                        // the award card: make it, then send it to the Hall of Fame
                        string mk = L.T(awardFile == "" ? "Make my award card" : "Make it again"); var ms = g.MeasureString(mk, Draw.fBodyB); var mr = new RectangleF(card.Right - ms.Width - 46 * S, y + 16 * S, ms.Width + 28 * S, 34 * S);
                        Theme.Fill(g, mr, Kit.RBtn * S, Theme.Amber); using (var wb = new SolidBrush(Theme.OnColor(Theme.Amber))) g.DrawString(mk, Draw.fBodyB, wb, mr.X + 14 * S, mr.Y + (34 * S - ms.Height) / 2);
                        ActNamed(pointsCanvas, mr, delegate { MakeAwardCard(); }, mk);
                    }
                    if (!Cfg.Points) g.DrawString(L.T("Earning is off (Settings › General). Your points are kept."), Draw.fSmall, sub, x + 18 * S, y + 46 * S);
                    else
                    {
                        float bw = Math.Min(360 * S, w - 36 * S), frac = next == "" ? 1f : 1f - (float)left / Math.Max(1, left + total - RankFloor(total));
                        var bar = new RectangleF(x + 18 * S, y + 54 * S, bw, 10 * S); Theme.Fill(g, bar, 5 * S, Theme.Track);
                        if (frac > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(10 * S, bw * Math.Min(1f, frac)), bar.Height), 5 * S, Theme.Blue);
                        g.DrawString(next == "" ? L.T("The top rank - about half of everything AdeeboMeter can teach, tried and understood. Well done.") : left + " " + L.T("to") + " " + L.T(next), Draw.fSmall, sub, bar.Right + 12 * S, y + 50 * S);
                    }
                    y += card.Height + 18 * S;
                    if (award && awardFile != "") y = PaintAwardSent(g, x, y, w, ink, sub, blue);
                    y = PaintBadges(g, x, y, w);
                    // how to earn
                    g.DrawString(Kit.Sent("HOW TO EARN"), Draw.fBodyB, muted, x, y); y += 26 * S; var ways = new[] { new[] { "Try a tool's example, then run it", "+2, +4" }, new[] { "Run it again after 10 minutes", "+2" /* T94-3: Points.ReplayPts */ }, new[] { "Finish a Learn topic", "+2" }, new[] { "Answer its question first try", "+2" }, new[] { "Solve a lab challenge", "+4" }, new[] { "Get 5 or 10 subnets in a row", "+3, +5" }, new[] { "Explain a packet journey", "+3" }, new[] { "Open a page for the first time", "+2" }, new[] { "Finish a learning path", "+10" }, new[] { "Reach " + Points.AwardAt, "the Adeebo Award" } };
                    int wcols = w >= 640 * S ? 2 : 1, wrows = (ways.Length + wcols - 1) / wcols; float ww = (w - 36 * S - (wcols - 1) * 32 * S) / wcols;   /* 26 Dec (Adeeb: "looks cluttered"): short, and in two columns */
                    Kit.Box(g, new RectangleF(x, y, w, wrows * 28 * S + 22 * S)); y += 12 * S;
                    for (int hi = 0; hi < ways.Length; hi++)
                    {
                        var h = ways[hi]; float hx = x + 18 * S + (hi / wrows) * (ww + 32 * S), hy = y + (hi % wrows) * 28 * S; string pt = L.T(h[1]); float hw = g.MeasureString(pt, Draw.fBodyB).Width;
                        g.DrawString(L.T(h[0]), Draw.fBody, ink, new RectangleF(hx, hy, ww - hw - 10 * S, 22 * S), nowrap); g.DrawString(pt, Draw.fBodyB, green, hx + ww - hw, hy);
                    }
                    y += wrows * 28 * S + 28 * S;
                    // learning paths: progress for each
                    g.DrawString(Kit.Sent("LEARNING PATHS"), Draw.fBodyB, muted, x, y); y += 26 * S;
                    var byKey = PtAll().GroupBy(i => i.Key).ToDictionary(gr => gr.Key, gr => gr.First());
                    float pw = Math.Max(220 * S, (w - 28 * S) / 3);
                    for (int i = 0; i < Paths.Length; i++)
                    {
                        var pa = Paths[i]; int got = pa.Keys.Count(Points.Me.Has); bool fin = Points.Me.Has("path." + pa.Id) || got == pa.Keys.Length;
                        float px = w >= 700 * S ? x + i * (pw + 14 * S) : x, py = w >= 700 * S ? y : y + i * 96 * S; var pc = new RectangleF(px, py, w >= 700 * S ? pw : w, 84 * S);
                        if (fin) Theme.Fill(g, pc, Kit.RLg * S, Theme.LvSoft(0)); else Kit.Box(g, pc);
                        g.DrawString((fin ? "✓ " : "") + L.T(pa.Title), Draw.fBodyB, ink, pc.X + 14 * S, pc.Y + 10 * S);
                        g.DrawString(L.T(pa.Tag), Draw.fSmall, sub, new RectangleF(pc.X + 14 * S, pc.Y + 32 * S, pc.Width - 28 * S, 20 * S), nowrap);
                        var pb = new RectangleF(pc.X + 14 * S, pc.Y + 60 * S, pc.Width - 100 * S, 8 * S); Theme.Fill(g, pb, 4 * S, Theme.Track);
                        if (got > 0) Theme.Fill(g, new RectangleF(pb.X, pb.Y, Math.Max(8 * S, pb.Width * got / pa.Keys.Length), pb.Height), 4 * S, fin ? Theme.Green : Theme.Blue);
                        g.DrawString(got + " / " + pa.Keys.Length + (fin ? "" : "  · +10"), Draw.fTiny, fin ? green : muted, pb.Right + 10 * S, pb.Y - 4 * S);
                        // Go: the first step not done yet
                        var nextKey = pa.Keys.FirstOrDefault(k2 => !Points.Me.Has(k2)); PtItem nx;
                        if (nextKey != null && byKey.TryGetValue(nextKey, out nx)) { var go = nx.Go; ActNamed(pointsCanvas, pc, delegate { go(); }, L.T(pa.Title) + " " + got + " / " + pa.Keys.Length); }
                    }
                    y += (w >= 700 * S ? 84 * S : Paths.Length * 96 * S) + 22 * S;
                }
                // every feature, grouped
                x += 14 * S; w -= 28 * S;   /* each group is a card as wide as the ones above */
                if (!searching && ptOpen == "") { g.DrawString(L.T("Pick a badge above, or search, to see its features."), Draw.fBody, sub, x - 14 * S, y); Need(pointsCanvas, y + 34 * S); return; }
                if (ptShow) { ptShow = false; float at = y - 8 * S; BeginInvoke((Action)delegate { if (!pointsCanvas.IsDisposed) pointsCanvas.AutoScrollPosition = new Point(0, (int)at); }); }
                var items = PtFiltered().Where(i => searching || i.Group == ptOpen).ToList(); float rh = 30 * S, tagX = x + Math.Min(300 * S, w * 0.34f), ptsX = x + w - 150 * S;
                if (items.Count == 0) { g.DrawString(L.T("Nothing matches - try another word."), Draw.fBody, sub, x, y); y += 30 * S; }
                foreach (var grp in items.GroupBy(i => i.Group))
                {
                    var all = PtAll().Where(i => i.Group == grp.Key && !Points.NoEarn.Contains(i.Key) && !Points.Me.Tried(i.Key))   /* T94-4: a question answered wrong first time can't pay - not in the count */.ToList(); int done = all.Count(i => Points.Me.Has(i.Key));
                    y += 6 * S; g.DrawString(L.T(grp.Key), Draw.fTiny, muted, x, y);
                    string dn = all.Count == 0 ? L.T("no points") : done + " " + L.T("of") + " " + all.Count + " " + L.T(grp.Key == "Learn" ? "read" : "done"); var ds = g.MeasureString(dn, Draw.fTiny);
                    g.DrawString(dn, Draw.fTiny, muted, x + w - ds.Width, y); y += 22 * S; Kit.Box(g, new RectangleF(x - 14 * S, y - 4 * S, w + 28 * S, grp.Count() * rh + 8 * S));
                    foreach (var it in grp)
                    {
                        if (y + rh >= top && y <= bottom)
                        {
                            bool has = Points.Me.Has(it.Key), rep = it.Replay && Points.Me.Replayed(it.Key);
                            var rr = new RectangleF(x - 6 * S, y, w + 12 * S, rh);
                            using (var dot = new SolidBrush(has ? Theme.Green : Theme.Line)) g.FillEllipse(dot, x, y + 10 * S, 10 * S, 10 * S);
                            g.DrawString(it.Title, Draw.fBodyB, ink, new RectangleF(x + 18 * S, y + 5 * S, tagX - x - 26 * S, 22 * S), nowrap);
                            g.DrawString(it.Tag, Draw.fSmall, sub, new RectangleF(tagX, y + 7 * S, ptsX - tagX - 10 * S, 22 * S), nowrap);
                            string pts = it.Value == 0 ? L.T("no points") : (has ? "✓ " : "") + "+" + it.Value + (it.Replay ? (rep ? "  ·  " + L.T("replay") + " ✓" : "  ·  " + L.T("replay") + " +" + Points.ReplayPts) : "")   /* L-167 */;
                            g.DrawString(pts, Draw.fSmall, it.Value == 0 ? muted : has ? green : ink, ptsX, y + 7 * S);
                            g.DrawString(L.T("Go") + " ›", Draw.fBodyB, blue, x + w - 34 * S, y + 5 * S);
                            var go = it.Go; ActNamed(pointsCanvas, rr, delegate { go(); }, it.Title + " " + pts);
                            g.DrawLine(line, x, y + rh, x + w, y + rh);
                        }
                        y += rh;
                    }
                    y += 8 * S;
                }
            }
            Need(pointsCanvas, y);
        }
        static int RankFloor(int total) { int f = 0; foreach (var t in Points.Floors) if (total >= t) f = t; return f; }
    }
}
