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
            { "Intelligence", new[] { "ai", "learn", "Who should answer in Ask?" } },
            { "Weather", new[] { "outlook", "home", "Weather on the buddy and the widget?" } },
            { "Companion", new[] { "mood", "mine", "How should the buddy talk?" } },
            { "Navigation", new[] { "layout", "learn", "How do you want to get around?" } },
            { "Background checks", new[] { "speed", "time", "How much should it watch?" } },
            { "Gaming", new[] { "game", "gamer", "Do you play online games?" } },
            { "Streaming & trading", new[] { "app", "stream", "Do you stream or trade?" } },
            { "Alerts", new[] { "report", "q.break", "When should it tell you?" } },
            { "History & data", new[] { "time", "q.keys", "What should it remember?" } },
            { "Privacy & online lookups", new[] { "lock", "q.padlock", "What may it ask the internet?" } },
            { "My Machines", new[] { "devices", "care", "Do you have more than one computer?" } },
            { "Capture & advanced", new[] { "traffic", "q.traffic", "For engineers: capture limits" } }
        };
        static string[] SetQLookOf(string sec) { string[] l; return SetQLook.TryGetValue(sec, out l) ? l : new[] { "settings", "home", sec }; }
        // the settings shown as big cards on a question's page (the rest go under Fine-tune)
        static string[] BigOnes(string sec)
        {
            switch (sec)
            {
                case "General": return new[] { "View", "Theme" };
                case "Intelligence": return new[] { "Ask answers with" };
                case "Weather": return new[] { "Weather" };
                case "My Machines": return new[] { "My Machines" };
                case "Companion": return new[] { "Mood" };
                case "Navigation": return new[] { "Layout" };
                case "Gaming": return new[] { "Game ping in the background" };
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
                    Draw.Str(g, L.T(look[2]), Draw.fBodyB, ink, new RectangleF(r.X + 58 * S, r.Y + 20 * S, r.Width - 70 * S, 40 * S));
                    float under = Kit.LinesOf(g, L.T(look[2]), Draw.fBodyB, r.Width - 70 * S, 2) * Draw.fBodyB.GetHeight(g) + 4 * S;   /* right under its question, one line or two */
                    using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
                        Draw.Str(g, SecSummary(sec, items), Draw.fSmall, m, new RectangleF(r.X + 58 * S, r.Y + 20 * S + under, r.Width - 70 * S, 2 * Draw.fSmall.GetHeight(g) + 1), two);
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
            using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, L.T(it.Label), Draw.fTiny, m, x, y + 2 * S); y += 22 * S;
            int n = it.Opts.Length, cur = it.Cur(), cols = Math.Max(1, Math.Min(n, Math.Min(4, (int)(w / (150 * S))))); bool theme = it.Label == "Theme"; float cw = (w - (cols - 1) * 10 * S) / cols, ch = (theme ? 82 : 58) * S;   /* a theme's colours sit under its name, never over it */
            for (int i = 0; i < n; i++)
            {
                var r = new RectangleF(x + (i % cols) * (cw + 10 * S), y + (i / cols) * (ch + 10 * S), cw, ch); bool on = i == cur;
                Theme.Fill(g, r, 12 * S, on ? Kit.Soft(acc) : Theme.Card); Theme.Stroke(g, r, 12 * S, on ? Kit.Accent(acc) : Theme.Line, on ? 2 : 1);
                if (on) Kit.Icon(g, "check", new RectangleF(r.Right - 26 * S, r.Y + 10 * S, 16 * S, 16 * S), Kit.Accent(acc));
                if (theme) ThemeSwatch(g, new RectangleF(r.X + 14 * S, r.Y + 46 * S, 56 * S, 22 * S), i - 1);
                using (var b = new SolidBrush(on ? Kit.Ink(acc) : Theme.Ink)) using (var sf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    string ot = L.T(it.Opts[i]); float ow = r.Width - (on ? 44 : 22) * S; var of = g.MeasureString(ot, Draw.fHead).Width <= ow ? Draw.fHead : Draw.fBodyB;   /* "Gamer + Streamer" was cut */
                    Draw.Str(g, ot, of, b, new RectangleF(r.X + 14 * S, theme ? r.Y + 14 * S : r.Y + (ch - 22 * S) / 2, ow, 24 * S), sf);
                }
                int k = i; var set = it.Set; ActNamed(settingsCanvas, r, delegate { set(k); settingsCanvas.Invalidate(); }, L.T(it.Opts[i]));
            }
            y += ((n + cols - 1) / cols) * (ch + 10 * S);
            string help = L.T(it.Help()); float hh = Draw.Measure(help, Draw.fSmall, (int)w).Height;
            using (var m = new SolidBrush(Theme.Sub)) Draw.Str(g, help, Draw.fSmall, m, new RectangleF(x, y + 2 * S, w, hh + 4)); y += hh + 18 * S;
            return y;
        }
        // ---------- first run: one question on Home, Skip any time (new installs only) - what the PC is for. It shows only the pages
        // that person needs (the rest stay one switch away in Settings › Navigation) and picks the pace; the widget's look, the pace
        // and the buddy were three more questions until 2.0 - they start with what suits the answer, and Settings changes them.
        readonly HashSet<string> setupUses = new HashSet<string>(Cfg.SetupUses.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);   /* and its picks (QA 29 Nov CORE-ML3) */
        internal static readonly string[][] SetupUses = { new[] { "check", "Everyday", "house" }, new[] { "calls", "Work calls", "phone" }, new[] { "game", "Gaming", "game" }, new[] { "stream", "Streaming", "play" }, new[] { "trade", "Trading", "chart" }, new[] { "fix", "Advanced diagnostics", "tool" } };
        // what the first answer does: the sections that fit, calls on if chosen, every tool for troubleshooters
        internal static void ApplyUses(ICollection<string> uses, Action<string> setMode)
        {
            if (uses.Count == 0) return;   /* nothing picked: leave everything shown */
            Cfg.SetOff("stream", !uses.Contains("stream")); if (!uses.Contains("stream")) Cfg.SetOff("sports", true);   /* one section since 25 Dec: either of the two keeps it showing */ Cfg.SetOff("trade", !uses.Contains("trade")); Cfg.SetOff("gamer", !uses.Contains("game"));
            if (uses.Contains("calls")) Cfg.Call = true;
            if (uses.Contains("fix") && setMode != null) setMode("pro");
        }
        // the pace that suits the answer: games want Gamer, a light PC Penny, everything else Balanced
        internal static string SuggestedPreset(ICollection<string> uses) { return SuggestedPreset(uses, Program.LowEnd); }
        internal static string SuggestedPreset(ICollection<string> uses, bool lowEnd) { return uses.Contains("game") && !lowEnd ? "gamer" : lowEnd ? "penny" : "balanced"; }   /* 25 Dec: Everyday and Skip are the same - an internet check every 5 minutes missed the short drops */   /* 1.1.8: a light PC is suggested Penny */
        // ---------- the welcome (28 Nov, a user review: "hard to use for non-networking audiences"): four short cards on Home after
        // setup - what it does, getting around, changing things, when something's wrong. Next / Back / Skip on every card; each
        // links to its Learn lesson. Once only (Settings › General › "Show the welcome again" brings it back).
        static readonly string[][] Welcome = {
            new[] { "use-what", "What AdeeboMeter does", "Five dots follow your connection from this PC to the internet: this PC, Wi-Fi or cable, your provider, DNS, the internet. Green is fine, amber worth a look, red is where the problem is. Rest the mouse on the corner widget to see them." },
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
            using (var m = new SolidBrush(Kit.Ink("home"))) Draw.Str(g, string.Format(L.T("Welcome · {0} of 4"), st + 1), Draw.fTiny, m, x + pad, y);
            string sk = L.T("Skip"); var ss = g.MeasureString(sk, Draw.fBodyB); var skr = new RectangleF(x + w - ss.Width - pad, y - 4 * S, ss.Width + 4, 24 * S);
            using (var b = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, sk, Draw.fBodyB, b, skr.X, skr.Y);
            Act(overviewCanvas, skr, delegate { Cfg.WelcomeStep = 4; Cfg.Save(); WelcomeDone(); });
            y += 22 * S;
            using (var ink = new SolidBrush(Theme.Ink)) Draw.Str(g, L.T(c[1]), Draw.fTitle, ink, x + pad, y); y += 38 * S;
            using (var sub = new SolidBrush(Theme.Sub)) Draw.Str(g, L.T(c[2]), Draw.fBody, sub, new RectangleF(x + pad, y, tw, th + 4)); y += th + 18 * S;
            if (fonts) y = PaintFontChoice(overviewCanvas, g, x + pad, y, tw, null) + 12 * S;
            // design 1 (go all, 2 Dec): a four-part bar - the parts done and this one filled, the rest grey (was dots)
            { float bw = Math.Min(160 * S, w * 0.3f), sw = (bw - 3 * 4 * S) / 4, dx = x + pad; for (int i = 0; i < 4; i++) { Theme.Fill(g, new RectangleF(dx, y + 14 * S, sw, 4 * S), 2 * S, i <= st ? Kit.Accent("home") : Theme.Line); dx += sw + 4 * S; } }
            float bx = x + w - pad;
            string nt = L.T(st == 3 ? "Done" : "Next"); var ns = g.MeasureString(nt, Draw.fBtn); var nr = new RectangleF(bx - ns.Width - 32 * S, y, ns.Width + 32 * S, 34 * S);
            Theme.Fill(g, nr, 10 * S, Theme.Blue); using (var b = new SolidBrush(Theme.OnBlue)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Draw.Str(g, nt, Draw.fBtn, b, nr, cf);
            Act(overviewCanvas, nr, delegate { Cfg.WelcomeStep = st + 1; Cfg.Save(); if (Cfg.WelcomeStep >= 4) WelcomeDone(); else overviewCanvas.Invalidate(); });
            bx = nr.X - 10 * S;
            if (st > 0)
            {
                string bt = L.T("Back"); var bs = g.MeasureString(bt, Draw.fBtn); var br = new RectangleF(bx - bs.Width - 28 * S, y, bs.Width + 28 * S, 34 * S);
                Kit.Btn(g, br, false);
                using (var b = new SolidBrush(Theme.Ink)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Draw.Str(g, bt, Draw.fBtn, b, br, cf);
                Act(overviewCanvas, br, delegate { Cfg.WelcomeStep = st - 1; Cfg.Save(); overviewCanvas.Invalidate(); });
                bx = br.X - 10 * S;
            }
            string lt = L.T("More in Learn ›"); var ls = g.MeasureString(lt, Draw.fBody); var lr = new RectangleF(bx - ls.Width - 8 * S, y + 7 * S, ls.Width + 4, 22 * S);
            using (var b = new SolidBrush(Theme.BlueText)) Draw.Str(g, lt, Draw.fBody, b, lr.X, lr.Y);
            string lid = c[0]; Act(overviewCanvas, lr, delegate { tab = "learn"; ShowTab(); SyncNav(); learnSel = "topic:" + lid; learnPkts = null; learnList.Invalidate(); learnInfo.Invalidate(); });
            return card.Bottom + 16 * S;
        }
        float PaintSetup(Graphics g, float x, float y, float w)
        {
            float cw = Math.Min(w, 780 * S), gap = 14 * S; int cols = cw > 520 * S ? 3 : 2, lines = (SetupUses.Length + cols - 1) / cols; float tw = (cw - (cols - 1) * gap) / cols, th = 104 * S; bool rtl = L.IsRtl;
            string q = L.T("What do you use this PC for?"), sub = L.T("Pick all that fit. You can change it any time in Settings.");
            float qh = Draw.Measure(q, Draw.fHero, (int)cw).Height, sh = Draw.Measure(sub, Draw.fBody, (int)cw).Height, all = 56 * S + 14 * S + qh + 8 * S + sh + 24 * S + lines * (th + gap) + 14 * S + 44 * S;
            x += (w - cw) / 2; y = Math.Max(y, (overviewCanvas.ClientSize.Height - all) / 2);   /* alone on the page, in its middle */
            Func<RectangleF, RectangleF> mir = r => rtl ? new RectangleF(2 * x + cw - r.X - r.Width, r.Y, r.Width, r.Height) : r;
            Theme.Logo(g, mir(new RectangleF(x, y, 56 * S, 56 * S)), true); y += 70 * S;
            using (var b = new SolidBrush(Theme.Ink)) using (var f = Reads(q)) Draw.Str(g, q, Draw.fHero, b, new RectangleF(x - 4 * S, y, cw + 8 * S, qh + 4), f); y += qh + 8 * S;
            using (var b = new SolidBrush(Theme.Sub)) using (var f = Reads(sub)) Draw.Str(g, sub, Draw.fBody, b, new RectangleF(x, y, cw, sh + 4), f); y += sh + 24 * S;
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0) })
                for (int i = 0; i < SetupUses.Length; i++)
                {
                    var u = SetupUses[i]; bool on = setupUses.Contains(u[0]); var r = mir(new RectangleF(x + (i % cols) * (tw + gap), y + (i / cols) * (th + gap), tw, th)); Color c = on ? Theme.BlueText : Theme.Ink;
                    Theme.Fill(g, r, Kit.CardRad, on ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, r, Kit.CardRad, on ? Theme.Blue : Theme.Line, on ? 2 * S : 1);
                    Glyphs.Draw(g, u[2], new RectangleF(r.X + (r.Width - 30 * S) / 2, r.Y + 22 * S, 30 * S, 30 * S), c);
                    if (on) Kit.Icon(g, "check", new RectangleF(rtl ? r.X + 10 * S : r.Right - 28 * S, r.Y + 10 * S, 18 * S, 18 * S), c);
                    using (var b = new SolidBrush(c)) Draw.Str(g, L.T(u[1]), Draw.fHead, b, new RectangleF(r.X + 6 * S, r.Y + 62 * S, r.Width - 12 * S, Draw.fHead.GetHeight(g) + 2), mid);
                    string id = u[0]; ActNamed(overviewCanvas, r, delegate { if (!setupUses.Remove(id)) setupUses.Add(id); Cfg.SetupUses = string.Join(",", setupUses); Cfg.Save(); overviewCanvas.Invalidate(); }, on ? L.T(u[1]) + ", " + L.T("On") : L.T(u[1]));
                }
            y += lines * (th + gap) + 14 * S;
            string sk = L.T("Skip"), go = L.T("Start"); float gw = g.MeasureString(go, Draw.fBtn).Width + 64 * S, kw = g.MeasureString(sk, Draw.fBtn).Width; var gr = mir(new RectangleF(x + cw - gw, y, gw, 44 * S)); var kr = mir(new RectangleF(x, y, kw + 12 * S, 44 * S));
            using (var b = new SolidBrush(Kit.Btn(g, gr, true))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Draw.Str(g, go, Draw.fBtn, b, gr, cf);
            using (var b = new SolidBrush(Theme.BlueText)) Draw.Str(g, sk, Draw.fBtn, b, kr.X + (rtl ? 10 * S : 0), kr.Y + (44 * S - Draw.fBtn.GetHeight(g)) / 2);
            ActNamed(overviewCanvas, gr, delegate { SetupFinish(setupUses); }, go); ActNamed(overviewCanvas, kr, delegate { setupUses.Clear(); SetupFinish(setupUses); }, sk);
            return y + 44 * S;
        }
        // the answer given (or skipped: Everyday), then straight to Home - nothing else to click through
        void SetupFinish(ICollection<string> uses)
        {
            SetupApply(uses); Cfg.SetupUses = string.Join(",", uses); M.Nudge(); Cfg.Save(); AfterView(); Invalidate(true);
        }
        internal static void SetupApply(ICollection<string> uses)
        {
            Views.Switch(uses.Count == 0 ? "everyday" : Views.FromUses(uses)); ApplyUses(uses, m => Cfg.Mode = m);
            Cfg.ApplyPreset(SuggestedPreset(uses)); if (uses.Contains("calls")) Cfg.Call = true;   /* the pace never undoes the answer; not picking calls leaves the pace's own choice, as Skip does */
            Cfg.SetupDone = true; Cfg.WelcomeStep = 4; Cfg.SeenTip = true; Policy.Apply();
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
