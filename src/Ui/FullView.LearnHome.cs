// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Learn, two ways (like the Toolbox): By goal - cards for each part, with your progress - or All, the whole list beside
    // the reading pane with filter chips. Cfg.LearnView keeps the choice.
    sealed partial class FullView
    {
        FlowLayoutPanel learnBar; TableLayoutPanel learnSplit; PillButton learnViewG, learnViewA; readonly List<PillButton> learnChips = new List<PillButton>(); Label learnTip;
        string learnGroup = "", learnFilter = "all";
        static readonly Dictionary<string, string> LearnIcons = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "using", "home" }, { "basics", "star" }, { "protocol", "traffic" }, { "provider", "route" }, { "mobile", "phone" }, { "crypto", "lock" }, { "windows", "windows" },
            { "apps", "app" }, { "streaming", "app" }, { "investing", "traffic" }, { "labs", "speed" }, { "games", "game" }, { "check", "check" }, { "paths", "go" } };
        static readonly string[][] LearnCards = {
            new[] { "using", "Using AdeeboMeter", "What it does, getting around, changing things, and what to do when something is wrong." },
            new[] { "basics", "Start here", "How apps use the internet - in plain words." },
            new[] { "protocol", "How your packets talk", "DNS, DHCP, TCP, TLS, Wi-Fi... two lines and a picture each." },
            new[] { "provider", "Inside the internet", "BGP, OSPF and IS-IS, MPLS, L3VPNs, multicast TV, how Netflix and live football reach you." },
            new[] { "mobile", "Inside the mobile network", "Towers, the 4G and 5G cores (MME, AMF, SMF, UPF), attach, sessions, NSA vs SA." },
            new[] { "crypto", "Locks and keys", "Hashes, keys, signatures, certificates and the padlock - why HTTPS works, and why it breaks." },
            new[] { "windows", "Inside Windows", "What all those processes and services are for." },
            new[] { "apps", "Teams and office apps", "What a call or a sync really does on the network." },
            new[] { "streaming", "Streaming", "How video reaches you, why it buffers, and which part is slow - with three games." },
            new[] { "investing", "Money & investing", "Bull and bear markets, orders and spreads, dividends, bonds, crypto, inflation, compound growth, budgets and scams - learning, never advice. Seven games." },
            new[] { "labs", "Labs", "Play with how networks behave, with your own numbers." },
            new[] { "games", "Games", "An escape room, catch the thief, packet detective, quick-fire rounds." },
            new[] { "check", "Check yourself", "One question per topic - right first time earns." },
            new[] { "paths", "Learning paths", "Home, gamer, engineer: a route through the lot." } };

        void AddLearnViewButtons(FlowLayoutPanel bar)
        {
            learnViewG = new PillButton("By goal", PillButton.K.Chip) { Margin = new Padding(0, Sc(3), Sc(4), 0) }; learnViewG.Click += delegate { SetLearnView("goal"); };
            learnViewA = new PillButton("All", PillButton.K.Chip) { Margin = new Padding(0, Sc(3), Sc(14), 0) }; learnViewA.Click += delegate { SetLearnView("all"); };
            bar.Controls.Add(learnViewG); bar.Controls.Add(learnViewA);
        }
        void AddLearnChips(FlowLayoutPanel bar)
        {
            foreach (var c in new[] { new[] { "all", "Everything" }, new[] { "topics", "Topics" }, new[] { "labs", "Labs" }, new[] { "games", "Games" }, new[] { "terms", "Terms" } })
            {
                string id = c[0]; var b = new PillButton(c[1], PillButton.K.Chip) { Margin = new Padding(Sc(4), Sc(3), 0, 0), Tag = id };
                b.Click += delegate { learnFilter = id; SyncLearnView(); learnList.AutoScrollPosition = Point.Empty; learnList.Invalidate(); };
                learnChips.Add(b); bar.Controls.Add(b);
            }
        }
        void SetLearnView(string v) { Cfg.LearnView = v; Cfg.Save(); if (v == "goal") { learnGroup = ""; learnSel = ""; } SyncLearnView(); learnInfo.AutoScrollPosition = Point.Empty; learnList.Invalidate(); learnInfo.Invalidate(); }
        void SyncLearnView()
        {
            bool all = Cfg.LearnView == "all";
            if (learnViewG != null) { learnViewG.Selected = !all; learnViewA.Selected = all; }
            foreach (var c in learnChips) { c.Visible = all; c.Selected = (string)c.Tag == learnFilter; }
            if (learnTip != null) learnTip.Visible = all && !SideLook;
            if (learnBar != null && learnSearch != null)   /* one search box: in the list's own row, or in the middle of Learn's page */
            {
                learnBar.Visible = all;
                if (all && learnSearch.Parent != learnBar) { learnBar.Controls.Add(learnSearch); learnBar.Controls.SetChildIndex(learnSearch, 2); learnSearch.Size = new Size(Sc(300), learnSearch.Height); learnSearch.Visible = true; }
                else if (!all && learnInfo != null && learnSearch.Parent != learnInfo) { learnSearch.Visible = false; learnInfo.Controls.Add(learnSearch); }
            }
            if (learnSplit != null && learnSplit.ColumnStyles.Count == 2)
            {
                learnSplit.SuspendLayout();
                learnSplit.ColumnStyles[0].Width = all ? 34 : 0; learnSplit.ColumnStyles[1].Width = all ? 66 : 100; learnList.Visible = all;
                learnSplit.ResumeLayout();
            }
            LessonSync();
        }

        // ---------- By goal: the cards, or one card's page
        static int LearnDone(string card, out int all)
        {
            var t = Knowledge.Learn();
            switch (card)
            {
                case "labs": all = Labs.Length + 1; return (LabLink.AllSeen(Points.Me) ? 1 : 0) + Labs.Count(   /* review 1.1.6 U2 #10: Network Lab counts too */l => l[0] == "quiz" ? Points.Me.Has("quiz.10") : Points.Me.Has("lab." + l[0]));   /* the same tick as the Labs page */
                case "games": { var k = LearnGames.Keys().ToList(); all = k.Count; return k.Count(Points.Me.Has); }
                case "check": { var c = t.Where(x => x["check"] != "").ToList(); all = c.Count; return c.Count(x => Points.Me.Has("check." + x.Id) || Points.Me.Tried("check." + x.Id) || Points.Me.Right("check." + x.Id)); }   /* T94-4: answered is answered - a wrong first try no longer caps the progress */
                case "paths": all = Paths.Length; return Paths.Count(p => Points.Me.Has("path." + p.Id));
                default: { var l = LearnItems(card); all = l.Count; return l.Count(x => x[3] == "1"); }   /* 19 Dec (T21-2): the same list the card shows - its games count too */
            }
        }
        // a track's lessons, with the ones done
        static List<string[]> LearnItems(string card)   /* key, title, tag, done ("1" / "") */
        {
            var l = new List<string[]>();
            switch (card)
            {
                case "labs": l.Add(new[] { "lab:netlab", "Network Lab", "Draw your network, see the path, break one thing.", LabLink.AllSeen(Points.Me) ? "1" : "" }); foreach (var lab in Labs) l.Add(new[] { "lab:" + lab[0], lab[1], lab[2], Points.Me.Has("lab." + lab[0]) || (lab[0] == "quiz" && Points.Me.Has("quiz.10")) ? "1" : "" }); break;
                case "games": foreach (var gm in LearnGames.All) { string pre = GamePrefix(gm[0]); l.Add(new[] { "game:" + gm[0], gm[1], L.T(gm[2]) + " · " + L.T(gm[3]), LearnGames.Keys().Where(k => k.StartsWith(pre, StringComparison.Ordinal)).All(Points.Me.Has) ? "1" : "" }); } break;
                case "check": foreach (var t in Knowledge.Learn().Where(t => t["check"] != "")) l.Add(new[] { "topic:" + t.Id, t["title"], CheckParts(t["check"])[0], Points.Me.Has("check." + t.Id) ? "1" : "" }); break;
                default:
                    foreach (var t in Knowledge.Learn().Where(t => t["kind"] == card)) l.Add(new[] { "topic:" + t.Id, t["title"], t["tag"], LessonDone(t.Id) ? "1" : "" });
                    if (card == "investing") l.Add(new[] { "game:years", L.T("Ten years of money") + " (" + L.T("game") + ")", L.T("Crashes, a recession, inflation and surprise bills - where does your money go?"), Points.Me.Has("game.years") ? "1" : "" });
                    foreach (var gm in LearnRounds.Games.Where(z => z[3] == card)) l.Add(new[] { "game:" + gm[0], gm[1] + " (" + L.T("game") + ")", gm[2], Points.Me.Has("game.rounds." + gm[0]) ? "1" : "" });
                    break;
            }
            return l;
        }
        float BackLink(Graphics g, string t, float x, float y, Action a)
        {
            // the big Back button, in Learn's colour (the "‹ " callers pass is dropped - the button draws its own arrow)
            if (t.StartsWith("‹ ", StringComparison.Ordinal)) t = t.Substring(2);
            var r = Kit.Back(g, t, x, y, "learn", false);
            ActNamed(learnInfo, r, delegate { a(); learnInfo.AutoScrollPosition = Point.Empty; learnInfo.Invalidate(); }, t);
            return r.Bottom + 14 * S;
        }
        // the games in the All list
        float PaintGameList(Graphics g, float x, float y, float w, Brush ink, Brush muted, StringFormat nowrap, Func<string, bool> hit)
        {
            var list = LearnGames.All.Where(z => hit(z[1]) || hit(z[2]) || hit("game")).ToList(); if (list.Count == 0) return y;
            g.DrawString(Kit.Sent("GAMES - PLAY TO LEARN"), Draw.fTiny, muted, x, y + 6 * S); y += 26 * S;
            foreach (var z in list) y = LearnRow(g, "game:" + z[0], L.T(z[1]), L.T(z[2]), x, y, w, ink, muted, nowrap);
            return y + 8 * S;
        }
    }
}
