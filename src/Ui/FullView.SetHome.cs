// Settings as questions (Adeeb, 14 Nov): the home is a card per question with what's set now; a question opens into big
// choice cards for its main setting and every other setting under Fine-tune. Nothing is dropped or renamed - search still
// finds every row, and each section keeps its own page.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AdeeboMeter
{
    partial class FullView
    {
        // section -> icon, accent, the question
        static readonly Dictionary<string, string[]> SetQLook = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "General", new[] { "settings", "home", "How should the app look and start?" } },
            { "Widget", new[] { "app", "dest", "How should the corner widget look?" } },
            { "Weather", new[] { "time", "home", "Weather on the buddy and the widget?" } },
            { "Companion", new[] { "mood", "mine", "How should the buddy talk?" } },
            { "Navigation", new[] { "layout", "learn", "How do you want to get around?" } },
            { "Background checks", new[] { "speed", "time", "How much should it watch?" } },
            { "Gamer Zone", new[] { "game", "gamer", "Do you play online games?" } },
            { "Streaming & trading", new[] { "app", "stream", "Do you stream or trade?" } },
            { "Alerts", new[] { "report", "q.break", "When should it tell you?" } },
            { "History & data", new[] { "time", "q.keys", "What should it remember?" } },
            { "Privacy & online lookups", new[] { "lock", "q.padlock", "What may it ask the internet?" } },
            { "Capture & advanced", new[] { "traffic", "q.traffic", "For engineers: capture limits" } }
        };
        static string[] SetQLookOf(string sec) { string[] l; return SetQLook.TryGetValue(sec, out l) ? l : new[] { "settings", "home", sec }; }
        // the settings shown as big cards on a question's page (the rest go under Fine-tune)
        static string[] BigOnes(string sec)
        {
            switch (sec)
            {
                case "General": return new[] { "View", "Theme" };
                case "Weather": return new[] { "Weather" };
                case "Companion": return new[] { "Mood" };
                case "Navigation": return new[] { "Layout" };
                case "Gamer Zone": return new[] { "Game ping in the background" };
                case "Streaming & trading": return new[] { "Notice streams", "Your broker" };
                case "Alerts": return new[] { "Alerts" };
                case "History & data": return new[] { "History", "Keep history for" };
                default: return Array.Empty<string>();
            }
        }
        // what's set now, in a few words: the first two settings of the section as they are
        static string SecSummary(string sec, List<SetItem> items)
        {
            if (sec == "Widget") { int i = Array.IndexOf(WStyleIds, Cfg.WidgetStyle); return L.T(i >= 0 ? WStyle[i] : "Auto") + (Draw.SpeedStyle ? " · " + (Cfg.WUnits == "bytes" ? "MB/s" : "Mb/s") : ""); }
            if (sec == "Background checks") return L.T(Cfg.Preset == "penny" ? "Penny" : Cfg.Preset == "custom" ? "Your own mix" : Cfg.Preset == "gamer" ? "Gamer" : "Balanced") + " · ~" + (Cfg.JobsPerMinute() + Cfg.GameJobsPerMinute()) + " " + L.T("checks a minute");   /* carry-over: the game pings count too, as the Settings page says */
            if (sec == "Companion") return Voice.Serious ? L.T("Plain - no jokes") : L.T(Lines.MoodName(Lines.Mood)) + " · " + L.T(Lines.PersonaName(Lines.Persona));
            // Review-1: "Sidebar · Off" read as the sidebar being off - the layout, then how many pages are hidden
            if (sec == "Navigation") { int hid = items.Count(i => i.Sec == sec && i.Label.StartsWith("Show ", StringComparison.Ordinal) && i.Cur() == 1); return L.T("Layout") + ": " + L.T(Cfg.Layout == "sidebar" ? "Sidebar" : "Classic") + (hid > 0 ? " · " + hid + " " + L.T(hid == 1 ? "page hidden" : "pages hidden") : ""); }
            var l = items.Where(i => i.Sec == sec).Take(2).Select(i => { int c = i.Cur(); return c >= 0 && c < i.Opts.Length ? L.T(i.Label) + ": " + L.T(i.Opts[c]) : ""; }).Where(t => t != "").ToList();   /* "Alerts: On", not a bare "On" - General too (bug-hunt L-334: "View: Everyday · Language: English") */
            return string.Join(" · ", l);
        }
        float PaintSettingsHome(Graphics g, float x, float y, float w, List<SetItem> items)
        {
            int cols = w > 900 * S ? 3 : w > 560 * S ? 2 : 1; float cw = (w - (cols - 1) * 12 * S) / cols, ch = 108 * S; int k = 0;   /* Review-1: room for a two-line summary */
            foreach (var sec in SetSections)
            {
                var look = SetQLookOf(sec); var r = new RectangleF(x + (k % cols) * (cw + 12 * S), y + (k / cols) * (ch + 12 * S), cw, ch); k++;
                string s2 = sec; ActNamed(settingsCanvas, r, delegate { setSec = s2; settingsCanvas.AutoScrollPosition = Point.Empty; settingsCanvas.Invalidate(); }, L.T(sec));
                if (Kit.Off(g, r)) continue;
                Kit.Card(g, r, look[1], false);
                Theme.Fill(g, new RectangleF(r.X + 14 * S, r.Y + 20 * S, 34 * S, 34 * S), 9 * S, Kit.Soft(look[1]));   /* square with round corners, like every other tile */
                Kit.Icon(g, look[0], new RectangleF(r.X + 22 * S, r.Y + 28 * S, 18 * S, 18 * S), Kit.Accent(look[1]));
                using (var ink = new SolidBrush(Theme.Ink)) using (var m = new SolidBrush(Theme.Muted)) using (var sf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.DrawString(L.T(look[2]), Draw.fBodyB, ink, new RectangleF(r.X + 58 * S, r.Y + 20 * S, r.Width - 70 * S, 40 * S));
                    float under = Kit.LinesOf(g, L.T(look[2]), Draw.fBodyB, r.Width - 70 * S, 2) * Draw.fBodyB.GetHeight(g) + 4 * S;   /* right under its question, one line or two */
                    using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
                        g.DrawString(SecSummary(sec, items), Draw.fSmall, m, new RectangleF(r.X + 58 * S, r.Y + 20 * S + under, r.Width - 70 * S, 2 * Draw.fSmall.GetHeight(g) + 1), two);
                }
            }
            return y + ((k + cols - 1) / cols) * (ch + 12 * S) + 10 * S;
        }
        // a theme's colours in a little pill: its background, a card, its accent, its text (Follow Windows shows light and dark)
        static void ThemeSwatch(Graphics g, RectangleF r, int theme)
        {
            string[] bg, card, acc, ink;
            if (theme >= 2 && theme - 2 < Theme.Palettes.Length) { var v = Theme.PaletteColors[Theme.Palettes[theme - 2]]; bg = new[] { v[0] }; card = new[] { v[1] }; acc = new[] { v[12] }; ink = new[] { v[6] }; }
            else if (theme == 1) { bg = new[] { "#111316" }; card = new[] { "#181B20" }; acc = new[] { "#1155E0" }; ink = new[] { "#EEF1F5" }; }
            else if (theme == 0) { bg = new[] { "#F1F3F6" }; card = new[] { "#FFFFFF" }; acc = new[] { "#1155E0" }; ink = new[] { "#16191E" }; }
            else { bg = new[] { "#F1F3F6", "#111316" }; card = new[] { "#FFFFFF", "#181B20" }; acc = new[] { "#1155E0" }; ink = new[] { "#16191E" }; }
            Theme.Fill(g, r, r.Height / 2, Theme.C(bg[0]));
            if (bg.Length > 1) { var st = g.Save(); g.SetClip(new RectangleF(r.X + r.Width / 2, r.Y, r.Width / 2, r.Height)); Theme.Fill(g, r, r.Height / 2, Theme.C(bg[1])); g.Restore(st); }
            Theme.Stroke(g, r, r.Height / 2, Theme.Line, 1);
            float d = r.Height - 8 * S;
            using (var b = new SolidBrush(Theme.C(card[0]))) g.FillEllipse(b, r.X + 6 * S, r.Y + 4 * S, d, d);
            using (var b = new SolidBrush(Theme.C(acc[0]))) g.FillEllipse(b, r.X + 6 * S + d * 0.8f, r.Y + 4 * S, d, d);
            using (var b = new SolidBrush(Theme.C(ink[0]))) g.FillEllipse(b, r.X + 6 * S + d * 1.6f, r.Y + 4 * S, d, d);
        }
        // one setting as big cards: its options side by side, the chosen one marked, its help underneath
        float PaintBigChoice(Graphics g, float x, float y, float w, SetItem it, string acc)
        {
            using (var m = new SolidBrush(Theme.Muted)) g.DrawString(L.T(it.Label), Draw.fTiny, m, x, y + 2 * S); y += 22 * S;
            int n = it.Opts.Length, cur = it.Cur(), cols = Math.Max(1, Math.Min(n, Math.Min(4, (int)(w / (150 * S))))); bool theme = it.Label == "Theme"; float cw = (w - (cols - 1) * 10 * S) / cols, ch = (theme ? 82 : 58) * S;   /* a theme's colours sit under its name, never over it */
            for (int i = 0; i < n; i++)
            {
                var r = new RectangleF(x + (i % cols) * (cw + 10 * S), y + (i / cols) * (ch + 10 * S), cw, ch); bool on = i == cur;
                Theme.Fill(g, r, 12 * S, on ? Kit.Soft(acc) : Theme.Soft); Theme.Stroke(g, r, 12 * S, on ? Kit.Accent(acc) : Theme.Line, on ? 2 : 1);
                if (on) Kit.Icon(g, "check", new RectangleF(r.Right - 26 * S, r.Y + 10 * S, 16 * S, 16 * S), Kit.Accent(acc));
                if (theme) ThemeSwatch(g, new RectangleF(r.X + 14 * S, r.Y + 46 * S, 56 * S, 22 * S), i - 1);
                using (var b = new SolidBrush(on ? Kit.Ink(acc) : Theme.Ink)) using (var sf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(L.T(it.Opts[i]), Draw.fHead, b, new RectangleF(r.X + 14 * S, theme ? r.Y + 14 * S : r.Y + (ch - 22 * S) / 2, r.Width - 44 * S, 24 * S), sf);
                int k = i; var set = it.Set; ActNamed(settingsCanvas, r, delegate { set(k); settingsCanvas.Invalidate(); }, L.T(it.Opts[i]));
            }
            y += ((n + cols - 1) / cols) * (ch + 10 * S);
            string help = L.T(it.Help()); float hh = Draw.Measure(help, Draw.fSmall, (int)w).Height;
            using (var m = new SolidBrush(Theme.Sub)) g.DrawString(help, Draw.fSmall, m, new RectangleF(x, y + 2 * S, w, hh + 4)); y += hh + 18 * S;
            return y;
        }
        // ---------- first run: four questions on Home, big cards, Skip any time (new installs only). The first one - what the
        // internet is for - shows only the pages that person needs (the rest stay one switch away in Settings › Navigation).
        int setupStep { get { return Cfg.SetupStep; } set { Cfg.SetupStep = value; } }   /* kept in the settings file: closing mid-setup comes back to the same question */ readonly HashSet<string> setupUses = new HashSet<string>(Cfg.SetupUses.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);   /* and its picks (QA 29 Nov CORE-ML3) */
        internal static readonly string[][] SetupUses = {
            new[] { "calls", "Work calls", "Teams, Zoom, Meet - notices a call and watches closer", "dest" },
            new[] { "game", "Gaming", "Your game servers' ping and whose lag it is", "gamer" },
            new[] { "stream", "Streaming", "Netflix, YouTube, IPTV - why it buffered", "stream" },
            new[] { "trade", "Markets", "Currencies, commodities, world markets, your broker line", "trade" },
            new[] { "fix", "Troubleshooting", "Every tool: ping, trace, DNS, Wi-Fi, certificates", "toolbox" },
            new[] { "check", "Just checking", "Is it me or the network? - the light version", "home" } };
        // what the first answer does: the sections that fit, calls on if chosen, every tool for troubleshooters
        internal static void ApplyUses(ICollection<string> uses, Action<string> setMode)
        {
            if (uses.Count == 0) return;   /* nothing picked: leave everything shown */
            Cfg.SetOff("stream", !uses.Contains("stream")); Cfg.SetOff("trade", !uses.Contains("trade")); Cfg.SetOff("gamer", !uses.Contains("game"));
            if (uses.Contains("calls")) Cfg.Call = true;
            if (uses.Contains("fix") && setMode != null) setMode("pro");
        }
        // the pace that suits the answer: games want Gamer, a light look wants Penny
        internal static string SuggestedPreset(ICollection<string> uses) { return SuggestedPreset(uses, Program.LowEnd); }
        internal static string SuggestedPreset(ICollection<string> uses, bool lowEnd) { return uses.Contains("game") && !lowEnd ? "gamer" : lowEnd || uses.Count > 0 && uses.All(u => u == "check") ? "penny" : "balanced"; }   /* 1.1.8: a light PC is suggested Penny */
        // ---------- the welcome (28 Nov, a user review: "hard to use for non-networking audiences"): four short cards on Home after
        // setup - what it does, getting around, changing things, when something's wrong. Next / Back / Skip on every card; each
        // links to its Learn lesson. Once only (Settings › General › "Show the welcome again" brings it back).
        static readonly string[][] Welcome = {
            new[] { "use-what", "What AdeeboMeter does", "Five dots follow your connection from this PC to the internet: this PC, Wi-Fi, your router, your provider, the internet. Green is fine, amber worth a look, red is where the problem is. Rest the mouse on the corner widget to see them." },
            new[] { "use-around", "Getting around", "Home shows what's happening now. My Internet finds where a connection breaks. My PC covers this PC's hardware and Wi-Fi. The Toolbox has every tool. Can't find something? Press Ctrl+K and type it." },
            new[] { "use-change", "Changing things", "Settings is at the bottom of the left side: language, theme, the buddy, the corner widget, quiet hours. The widget never takes your clicks - to move it, rest on it until the dashed outline shows, then drag." },
            new[] { "use-wrong", "When something's wrong", "A red dot shows where. Open What's wrong? for the next step. If the problem keeps coming back, Report for my provider collects the measurements and writes a message you can paste." } };
        // the welcome finished or skipped: the next onboarding card (the Esc tip) may show now - one at a time
        void WelcomeDone() { if (TipDue(Cfg.SetupDone, Cfg.WelcomeStep, Cfg.SeenTip) && tipBar == null) BuildTipBar(); overviewCanvas.Invalidate(); }
        // 2 Dec (Windows test: "--view settings" on a profile whose onboarding wasn't done showed the Esc tip at once): the one rule
        // for the tip, on every page and every path - setup answered, the welcome done, the tip not yet seen
        internal static bool TipDue(bool setupDone, int welcomeStep, bool seenTip) { return setupDone && welcomeStep >= 4 && !seenTip; }
        // the most lines any of these second lines takes at this width (1 to 3) - a card row is as tall as its longest
        static int SubLines(Graphics g, IEnumerable<string> texts, float w) { int n = 1; foreach (var t in texts) n = Math.Max(n, Kit.LinesOf(g, L.T(t), Draw.fSmall, w, 3)); return n; }
        float PaintWelcome(Graphics g, float x, float y, float w)
        {
            int st = Math.Max(0, Math.Min(3, Cfg.WelcomeStep)); var c = Welcome[st];
            // Classic has no left side: there Settings is in the ⋯ menu (QA 29 Nov CORE-L8)
            if (c[0] == "use-change" && Cfg.Layout != "sidebar") c = new[] { c[0], c[1], "Settings is in the ⋯ menu at the top right: language, theme, the buddy, the corner widget, quiet hours. The widget never takes your clicks - to move it, rest on it until the dashed outline shows, then drag." };
            float top = y, pad = 20 * S, tw = w - 2 * pad;
            float th = g.MeasureString(L.T(c[2]), Draw.fBody, (int)tw).Height;
            bool fonts = c[0] == "use-change" && FontChoiceShown();   /* 19 Dec (Adeeb): the type is offered where Settings are explained */
            var card = new RectangleF(x, y, w, 150 * S + th + (fonts ? 48 * S : 0));
            Theme.Fill(g, card, 14 * S, Theme.Card); Theme.Stroke(g, card, 14 * S, Kit.Accent("home"), 1.5f * S);
            y += 16 * S;
            using (var m = new SolidBrush(Kit.Ink("home"))) g.DrawString(string.Format(L.T("Welcome · {0} of 4"), st + 1), Draw.fTiny, m, x + pad, y);
            string sk = L.T("Skip"); var ss = g.MeasureString(sk, Draw.fBodyB); var skr = new RectangleF(x + w - ss.Width - pad, y - 4 * S, ss.Width + 4, 24 * S);
            using (var b = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(sk, Draw.fBodyB, b, skr.X, skr.Y);
            Act(overviewCanvas, skr, delegate { Cfg.WelcomeStep = 4; Cfg.Save(); WelcomeDone(); });
            y += 22 * S;
            using (var ink = new SolidBrush(Theme.Ink)) g.DrawString(L.T(c[1]), Draw.fTitle, ink, x + pad, y); y += 38 * S;
            using (var sub = new SolidBrush(Theme.Sub)) g.DrawString(L.T(c[2]), Draw.fBody, sub, new RectangleF(x + pad, y, tw, th + 4)); y += th + 18 * S;
            if (fonts) y = PaintFontChoice(overviewCanvas, g, x + pad, y, tw, null) + 12 * S;
            // design 1 (go all, 2 Dec): a four-part bar - the parts done and this one filled, the rest grey (was dots)
            { float bw = Math.Min(160 * S, w * 0.3f), sw = (bw - 3 * 4 * S) / 4, dx = x + pad; for (int i = 0; i < 4; i++) { Theme.Fill(g, new RectangleF(dx, y + 14 * S, sw, 4 * S), 2 * S, i <= st ? Kit.Accent("home") : Theme.Line); dx += sw + 4 * S; } }
            float bx = x + w - pad;
            string nt = L.T(st == 3 ? "Done" : "Next"); var ns = g.MeasureString(nt, Draw.fBtn); var nr = new RectangleF(bx - ns.Width - 32 * S, y, ns.Width + 32 * S, 34 * S);
            Theme.Fill(g, nr, 10 * S, Theme.Blue); using (var b = new SolidBrush(Theme.OnBlue)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(nt, Draw.fBtn, b, nr, cf);
            Act(overviewCanvas, nr, delegate { Cfg.WelcomeStep = st + 1; Cfg.Save(); if (Cfg.WelcomeStep >= 4) WelcomeDone(); else overviewCanvas.Invalidate(); });
            bx = nr.X - 10 * S;
            if (st > 0)
            {
                string bt = L.T("Back"); var bs = g.MeasureString(bt, Draw.fBtn); var br = new RectangleF(bx - bs.Width - 28 * S, y, bs.Width + 28 * S, 34 * S);
                Kit.Btn(g, br, false);
                using (var b = new SolidBrush(Theme.Ink)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(bt, Draw.fBtn, b, br, cf);
                Act(overviewCanvas, br, delegate { Cfg.WelcomeStep = st - 1; Cfg.Save(); overviewCanvas.Invalidate(); });
                bx = br.X - 10 * S;
            }
            string lt = L.T("More in Learn ›"); var ls = g.MeasureString(lt, Draw.fBody); var lr = new RectangleF(bx - ls.Width - 8 * S, y + 7 * S, ls.Width + 4, 22 * S);
            using (var b = new SolidBrush(Theme.BlueText)) g.DrawString(lt, Draw.fBody, b, lr.X, lr.Y);
            string lid = c[0]; Act(overviewCanvas, lr, delegate { tab = "learn"; ShowTab(); SyncNav(); learnSel = "topic:" + lid; learnPkts = null; learnList.Invalidate(); learnInfo.Invalidate(); });
            return card.Bottom + 16 * S;
        }
        float PaintSetup(Graphics g, float x, float y, float w)
        {
            if (setupStep == 0) return PaintSetupUses(g, x, y, w);
            string[] qs = { "How should the corner widget look?", "How much should it watch?", "How should the buddy talk?" };
            string[][][] opts = {
                new[] { new[] { "speed", "Speed only", "Just the speeds, like DU Meter" }, new[] { "speedstatus", "Speed + status", "Speeds plus OK / Busy / Problem" }, new[] { "everyday", "Everyday", "The verdict, dots, CPU and speed" }, new[] { "auto", "Auto", "Changes for games and calls" } },
                new[] { new[] { "penny", "Penny", "The lightest touch" }, new[] { "balanced", "Balanced", "Notices trouble in seconds" }, new[] { "gamer", "Gamer", "Plus your game servers" } },
                new[] { new[] { "surprise", "Surprise me", "A new personality each day" }, new[] { "none", "Chill", "Easy-going, no character" }, new[] { "plain", "Plain", "Just the facts, no jokes" } } };
            int st = Math.Max(0, Math.Min(2, setupStep - 1)); string sugg = SuggestedPreset(setupUses);
            var card = new RectangleF(x, y, w, 10); float top = y;
            y += 16 * S;
            using (var m = new SolidBrush(Kit.Ink("home"))) g.DrawString(string.Format(L.T("Step {0} of 4"), st + 2), Draw.fTiny, m, x + 18 * S, y);
            string sk = L.T("Skip"); var ss = g.MeasureString(sk, Draw.fBodyB); var skr = new RectangleF(x + w - ss.Width - 20 * S, y - 4 * S, ss.Width + 4, 24 * S);
            using (var b = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(sk, Draw.fBodyB, b, skr.X, skr.Y);
            Act(overviewCanvas, skr, delegate { Cfg.SetupDone = true; if (Cfg.Mode == "") Cfg.Mode = "simple"; Cfg.Save(); overviewCanvas.Invalidate(); });   /* no fifth question after the four (review 24 Nov) */
            y += 22 * S;
            using (var ink = new SolidBrush(Theme.Ink)) g.DrawString(L.T(qs[st]), Draw.fTitle, ink, x + 18 * S, y); y += 38 * S;
            var o = opts[st]; int cols = Math.Min(o.Length, w > 760 * S ? 4 : 2); float cw = (w - 36 * S - (cols - 1) * 10 * S) / cols, ch = st == 0 ? 112 * S : 70 * S;
            int nl = SubLines(g, o.Select(z => z[2]), cw - 28 * S); float lh = Draw.fSmall.GetHeight(g), extra = (nl - 1) * lh; ch += extra;   /* 2 Dec: a second line wraps (taller cards) instead of ending in "…" */
            for (int i = 0; i < o.Length; i++)
            {
                var r = new RectangleF(x + 18 * S + (i % cols) * (cw + 10 * S), y + (i / cols) * (ch + 10 * S), cw, ch);
                Theme.Fill(g, r, 12 * S, Theme.Card); Theme.Stroke(g, r, 12 * S, Theme.Line, 1);
                using (var ink = new SolidBrush(Theme.Ink)) using (var m = new SolidBrush(Theme.Muted)) using (var sf = new StringFormat { FormatFlags = nl > 1 ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap, Trimming = nl > 1 ? StringTrimming.EllipsisWord : StringTrimming.EllipsisCharacter })
                {
                    g.DrawString(L.T(o[i][1]), Draw.fHead, ink, r.X + 14 * S, r.Y + 12 * S);
                    if (st == 1 && o[i][0] == sugg) { string rt = L.T("Suits you"); var rs = g.MeasureString(rt, Draw.fTiny); var rr = new RectangleF(r.Right - rs.Width - 26 * S, r.Y + 12 * S, rs.Width + 14 * S, 20 * S); Theme.Fill(g, rr, 10 * S, Kit.Soft("home")); using (var rb = new SolidBrush(Kit.Ink("home"))) g.DrawString(rt, Draw.fTiny, rb, rr.X + 7 * S, rr.Y + (20 * S - rs.Height) / 2); }
                    g.DrawString(L.T(o[i][2]), Draw.fSmall, m, new RectangleF(r.X + 14 * S, r.Y + 36 * S, r.Width - 28 * S, Math.Max(18 * S, nl * lh + 2)), sf);
                }
                if (st == 0) { var pic = WPic(o[i][0], false); if (pic != null) { float k = Math.Min(1f, (r.Width - 28 * S) / pic.Width); g.DrawImage(pic, new RectangleF(r.X + 14 * S, r.Y + 62 * S + extra, pic.Width * k, pic.Height * k)); } }
                string id = o[i][0]; int step = st;
                Act(overviewCanvas, r, delegate
                {
                    if (step == 0) Cfg.WidgetStyle = id;
                    else if (step == 1) { Cfg.ApplyPreset(id); if (setupUses != null && setupUses.Count > 0) Cfg.Call = setupUses.Contains("calls"); Policy.Apply(); M.Nudge(); }   /* 19 Dec (T8-9): the pace never undoes the first answer - calls stay as picked there */
                    else { if (id == "plain") Voice.Serious = true; else { Voice.Serious = false; Lines.Persona = id; Lines.Mood = "chill"; } }
                    if (step == 2) { Cfg.SetupDone = true; if (Cfg.Mode == "") Cfg.Mode = "simple"; } else { setupStep = step + 2; Cfg.Save(); }   /* Simple unless step 1 chose Troubleshooting: no fifth question */
                    Cfg.Save(); Invalidate(true);
                });
            }
            y += ((o.Length + cols - 1) / cols) * (ch + 10 * S) + 10 * S;
            using (var m = new SolidBrush(Theme.Muted)) g.DrawString(L.T("All of this can be changed any time in Settings."), Draw.fSmall, m, x + 18 * S, y); y += 26 * S;
            card.Height = y - top; Theme.Stroke(g, card, 14 * S, Kit.Accent("home"), 1.5f * S);
            return y + 14 * S;
        }
        float PaintSetupUses(Graphics g, float x, float y, float w)
        {
            var card = new RectangleF(x, y, w, 10); float top = y; y += 16 * S;
            using (var m = new SolidBrush(Kit.Ink("home"))) g.DrawString(string.Format(L.T("Step {0} of 4"), 1), Draw.fTiny, m, x + 18 * S, y);
            string sk = L.T("Skip"); var ss = g.MeasureString(sk, Draw.fBodyB); var skr = new RectangleF(x + w - ss.Width - 20 * S, y - 4 * S, ss.Width + 4, 24 * S);
            using (var b = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(sk, Draw.fBodyB, b, skr.X, skr.Y);
            Act(overviewCanvas, skr, delegate { Cfg.SetupDone = true; if (Cfg.Mode == "") Cfg.Mode = "simple"; /* review 1.1.6 U2 #8 */ Views.EnsureStarted(); Cfg.Save(); AfterView(); overviewCanvas.Invalidate(); });
            y += 22 * S;
            using (var ink = new SolidBrush(Theme.Ink)) g.DrawString(L.T("What do you use your internet for?"), Draw.fTitle, ink, x + 18 * S, y); y += 34 * S;
            using (var m = new SolidBrush(Theme.Sub)) g.DrawString(L.T("Pick all that fit. You'll only see the pages you need - the rest stay one switch away in Settings."), Draw.fBody, m, x + 18 * S, y); y += 30 * S;
            int cols = w > 900 * S ? 3 : 2; float cw = (w - 36 * S - (cols - 1) * 10 * S) / cols, ch = 66 * S;
            int nl = SubLines(g, SetupUses.Select(z => z[2]), cw - 28 * S); float lh = Draw.fSmall.GetHeight(g); ch += (nl - 1) * lh;   /* 2 Dec: a second line wraps (taller cards), not "watches cl..." */
            for (int i = 0; i < SetupUses.Length; i++)
            {
                var u = SetupUses[i]; bool on = setupUses.Contains(u[0]);
                var r = new RectangleF(x + 18 * S + (i % cols) * (cw + 10 * S), y + (i / cols) * (ch + 10 * S), cw, ch);
                Theme.Fill(g, r, 12 * S, on ? Kit.Soft(u[3]) : Theme.Card); Theme.Stroke(g, r, 12 * S, on ? Kit.Accent(u[3]) : Theme.Line, on ? 2 : 1);
                if (on) Kit.Icon(g, "check", new RectangleF(r.Right - 26 * S, r.Y + 10 * S, 16 * S, 16 * S), Kit.Accent(u[3]));
                using (var ink = new SolidBrush(on ? Kit.Ink(u[3]) : Theme.Ink)) using (var m = new SolidBrush(Theme.Muted)) using (var sf = new StringFormat { FormatFlags = nl > 1 ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap, Trimming = nl > 1 ? StringTrimming.EllipsisWord : StringTrimming.EllipsisCharacter })
                {
                    g.DrawString(L.T(u[1]), Draw.fHead, ink, r.X + 14 * S, r.Y + 11 * S);
                    g.DrawString(L.T(u[2]), Draw.fSmall, m, new RectangleF(r.X + 14 * S, r.Y + 38 * S, r.Width - 28 * S, Math.Max(18 * S, nl * lh + 2)), sf);
                }
                string id = u[0]; Act(overviewCanvas, r, delegate { if (!setupUses.Remove(id)) setupUses.Add(id); Cfg.SetupUses = string.Join(",", setupUses); Cfg.Save(); overviewCanvas.Invalidate(); });
            }
            y += ((SetupUses.Length + cols - 1) / cols) * (ch + 10 * S) + 6 * S;
            string go = setupUses.Count == 0 ? L.T("Show me everything") : L.T("Next"); var gs = g.MeasureString(go, Draw.fBodyB); var gr = new RectangleF(x + 18 * S, y, gs.Width + 36 * S, 36 * S);
            Kit.Btn(g, gr, true); using (var b = new SolidBrush(Theme.OnBlue)) g.DrawString(go, Draw.fBodyB, b, gr.X + 18 * S, gr.Y + (36 * S - gs.Height) / 2);
            Act(overviewCanvas, gr, delegate
            {
                // the view that fits (one main use), or a view of their own made from what they picked
                string vid = Views.FromUses(setupUses);
                Views.Switch(vid);
                ApplyUses(setupUses, SetModeTo);
                setupStep = 1; Cfg.Save(); AfterView(); Invalidate(true);
            });
            y = gr.Bottom + 12 * S;
            using (var m = new SolidBrush(Theme.Muted)) g.DrawString(L.T("All of this can be changed any time in Settings."), Draw.fSmall, m, x + 18 * S, y); y += 26 * S;
            card.Height = y - top; Theme.Stroke(g, card, 14 * S, Kit.Accent("home"), 1.5f * S);
            return y + 14 * S;
        }
        // self-test: every setting lives under a question, every big card names a real setting, every question has a summary
        internal string QuestionCheck()
        {
            var bad = new List<string>(); var items = SetItems();
            foreach (var it in items) if (!SetSections.Contains(it.Sec)) bad.Add(it.Label + " has no question (" + it.Sec + ")");
            foreach (var sec in SetSections) { if (!SetQLook.ContainsKey(sec)) bad.Add(sec + " has no question"); foreach (var b in BigOnes(sec)) if (!items.Any(i => i.Sec == sec && i.Label == b)) bad.Add(sec + ": big card '" + b + "' isn't a setting"); if (string.IsNullOrWhiteSpace(SecSummary(sec, items))) bad.Add(sec + " has no summary"); }   /* 19 Dec (T61-4): the summary is checked, not thrown away */
            if (SetSections[0] != "General" || SetSections[1] != "Widget") bad.Add("General first, Widget second");
            // every Toolbox tool sits under a question (or is shown through one), so question view can always reach it
            foreach (var t in Tools2()) if (QuestionOf(t) == "" && !Questions.Any(q => q[3].Split('|').Contains(t.Id))) bad.Add("tool " + t.Id + " (" + t.Group + ") has no question");
            foreach (var q in Questions) if (ToolsOf(q[0]).Count == 0) bad.Add("question " + q[0] + " shows no tools");
            return string.Join("; ", bad);
        }
    }
}
