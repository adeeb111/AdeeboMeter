// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 25 Dec (Adeeb: "even learn page, it should follow tinyhops like style"): Learn the TinyHops way - one narrow column, one question,
    // one next thing to do, tracks that open in place; and a lesson is a few short steps, one idea each, with one big Next. Nothing is
    // locked and nothing has to be answered. The whole list beside the reading pane is still there ("Everything in one list").
    sealed partial class FullView
    {
        DB lessonBar; int lessonStep, lessonMsg = 1; string lessonOf = ""; DateTime lessonAt; float lessonFly = 1; Timer lessonTimer; DateTime lessonFlyAt;
        static readonly string[] LessonTracks = { "basics", "using", "protocol", "provider", "mobile", "crypto", "windows", "apps", "streaming", "investing" }, LessonPlay = { "labs", "games", "check", "paths" };
        static bool LessonDone(string id) { return Points.Me.Has("learn." + id) || Points.Me.Right("learn." + id); }   /* read to the end, with Points on or off */
        Knowledge.Rec LessonNow { get { return Cfg.LearnView == "all" || !learnSel.StartsWith("topic:", StringComparison.Ordinal) ? null : Knowledge.Topic(learnSel.Substring(6)); } }

        // ---------- the bar under a lesson: back, and Next
        DB BuildLessonBar()
        {
            lessonBar = new DB { Name = "lessonBar", Dock = DockStyle.Bottom, Height = Sc(68), BackColor = Theme.Page, Visible = false };
            lessonBar.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, lessonBar, () => PaintLessonBar(e.Graphics)); }; Wire(lessonBar); return lessonBar;
        }
        void LessonSync()
        {
            var t = LessonNow; if (learnSel != lessonOf) { lessonOf = learnSel; lessonStep = 0; lessonMsg = 1; lessonFly = 1; lessonAt = DateTime.Now; }
            if (lessonBar != null) { bool on = t != null; if (lessonBarOn != on) { lessonBarOn = on; try { if (IsHandleCreated) BeginInvoke((Action)delegate { if (!lessonBar.IsDisposed) lessonBar.Visible = lessonBarOn; }); else lessonBar.Visible = on; } catch (InvalidOperationException) { } } else if (on) lessonBar.Invalidate(); }
            if (learnSel != "") PlaceSearch(Rectangle.Empty);
        }
        bool lessonBarOn, searchAsked; Rectangle searchAt;
        // the search box on Learn's page is a real control: it is moved, shown and hidden after the painting, never inside it
        void PlaceSearch(Rectangle r)
        {
            searchAt = r; if (learnSearch == null || searchAsked || !IsHandleCreated || learnSearch.Parent != learnInfo || (r.IsEmpty ? !learnSearch.Visible : learnSearch.Visible && learnSearch.Bounds == r)) return;
            searchAsked = true;
            try { BeginInvoke((Action)delegate { searchAsked = false; if (IsDisposed || learnSearch.IsDisposed || learnSearch.Parent != learnInfo) return; if (searchAt.IsEmpty) { learnSearch.Visible = false; return; } learnSearch.Bounds = searchAt; learnSearch.Visible = true; }); }
            catch (InvalidOperationException) { searchAsked = false; }
        }
        internal static List<string> LessonSteps(Knowledge.Rec t)
        {
            var l = new List<string> { "idea" }; if (LessonMsgs(t["ladder"]).Count > 0) l.Add("pic"); if (t["pic"] != "") l.Add("money"); if (t["more"] != "") l.Add("more"); if (t["breaks"] != "") l.Add("breaks"); if (CheckParts(t["check"]).Length >= 3) l.Add("check"); return l;
        }
        // the ladder's messages: { from, to, words }
        internal static List<string[]> LessonMsgs(string spec)
        {
            var l = new List<string[]>();
            foreach (var part in (spec ?? "").Split('|')) { int c = part.IndexOf(':'); if (c < 0) continue; var e = part.Substring(0, c).Split('>'); if (e.Length == 2) l.Add(new[] { e[0].Trim(), e[1].Trim(), part.Substring(c + 1).Trim() }); }
            return l;
        }
        static RectangleF LessonCol(float x, float w) { float cw = Math.Min(w, 640 * S); return new RectangleF(x + (w - cw) / 2, 0, cw, 0); }
        void PaintLessonBar(Graphics g)
        {
            Begin(lessonBar); var t = LessonNow; if (t == null) return; var col = LessonCol(20 * S, lessonBar.ClientSize.Width - 40 * S); float h = 46 * S, y = (lessonBar.ClientSize.Height - h) / 2; var steps = LessonSteps(t); int st = Math.Min(lessonStep, steps.Count - 1);
            using (var p = new Pen(Theme.Line)) g.DrawLine(p, 0, 0, lessonBar.ClientSize.Width, 0);
            bool first = st == 0; float bx = col.X;
            if (!first) { var br = new RectangleF(bx, y, 60 * S, h); Theme.Fill(g, br, 14 * S, Theme.Card); if (Theme.HighContrast || !Theme.Dark) Theme.Stroke(g, br, 14 * S, Theme.Line, 1); LessonArrow(g, new PointF(br.X + br.Width / 2, br.Y + h / 2), true); ActNamed(lessonBar, br, LessonBack, L.T("Back")); bx = br.Right + 12 * S; }
            string say = L.T(st == steps.Count - 1 ? "Finish" : first ? "Begin" : "Next"); var nr = new RectangleF(bx, y, col.Right - bx, h); Theme.Fill(g, nr, 14 * S, Theme.Blue); ActNamed(lessonBar, nr, LessonGo, say);
            using (var b = new SolidBrush(Theme.OnBlue)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Txt(g, say, Draw.fHead, b, nr, cf);
        }
        static void LessonArrow(Graphics g, PointF c, bool back)
        {
            float d = back ? -1 : 1; using (var p = new Pen(Theme.Ink, 2 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) { g.DrawLine(p, c.X - 7 * S, c.Y, c.X + 7 * S, c.Y); g.DrawLines(p, new[] { new PointF(c.X + 1 * S * d, c.Y - 6 * S), new PointF(c.X + 7 * S * d, c.Y), new PointF(c.X + 1 * S * d, c.Y + 6 * S) }); }
        }
        void LessonGo()
        {
            var t = LessonNow; if (t == null) return; var steps = LessonSteps(t); string at = steps[Math.Min(lessonStep, steps.Count - 1)];
            if (at == "pic" && lessonMsg < LessonMsgs(t["ladder"]).Count) { lessonMsg++; LessonSend(); return; }   /* the next message goes on its way before the next page */
            if (lessonStep < steps.Count - 1) { lessonStep++; lessonMsg = 1; LessonShow(); if (steps[lessonStep] == "pic") LessonSend(); return; }
            string key = "learn." + t.Id; if (!LessonDone(t.Id) || Cfg.Points && !Points.Me.Has(key)) { if (Cfg.Points && (DateTime.Now - lessonAt).TotalSeconds >= 15) EarnPts(key, true, true); else Points.Me.MarkRight(key); }
            learnGroup = t["kind"]; learnSel = ""; LessonShow();
        }
        void LessonBack()
        {
            var t = LessonNow; if (t == null) return; var steps = LessonSteps(t);
            if (steps[Math.Min(lessonStep, steps.Count - 1)] == "pic" && lessonMsg > 1) { lessonMsg--; lessonFly = 1; learnInfo.Invalidate(); return; }
            if (lessonStep > 0) { lessonStep--; lessonMsg = steps[lessonStep] == "pic" ? LessonMsgs(t["ladder"]).Count : 1; lessonFly = 1; LessonShow(); }
        }
        void LessonShow() { learnInfo.AutoScrollPosition = Point.Empty; learnInfo.Invalidate(); lessonBar.Invalidate(); }
        // one message on its way, once, when Next is pressed - nothing moves by itself, and nothing at all with Windows' animations off
        void LessonSend()
        {
            lessonFly = Motion.On ? 0 : 1; learnInfo.Invalidate(); if (lessonFly == 1) return; lessonFlyAt = DateTime.UtcNow;
            if (lessonTimer == null) { lessonTimer = new Timer { Interval = 33 }; Disposed += delegate { lessonTimer.Dispose(); }; lessonTimer.Tick += delegate { double p = (DateTime.UtcNow - lessonFlyAt).TotalMilliseconds / 650; if (p >= 1 || tab != "learn" || !Visible) { p = 1; lessonTimer.Stop(); } lessonFly = (float)(1 - Math.Pow(1 - p, 3)); if (tab == "learn" && !RedrawSpots(learnInfo, "lesson.pic")) learnInfo.Invalidate(); }; }
            lessonTimer.Start();
        }

        // ---------- a lesson
        float PaintLesson(Graphics g, Knowledge.Rec t, float x0, float y, float w0)
        {
            var col = LessonCol(x0, w0); float x = col.X, w = col.Width; var steps = LessonSteps(t); int st = lessonStep = Math.Max(0, Math.Min(lessonStep, steps.Count - 1)); string at = steps[st];
            var bk = Kit.Back(g, L.T("All lessons"), x0, y, "learn", false); string kind = t["kind"]; ActNamed(learnInfo, bk, delegate { learnGroup = kind; learnSel = ""; LessonShow(); }, L.T("All lessons")); y = bk.Bottom + 14 * S;
            float gap = 5 * S, sw = (w - (steps.Count - 1) * gap) / steps.Count; for (int i = 0; i < steps.Count; i++) Theme.Fill(g, new RectangleF(x + i * (sw + gap), y, sw, 5 * S), 2.5f * S, i == st ? Theme.Blue : i < st ? Kit.Mix(Theme.Page, Theme.Blue, 0.5f) : Theme.Track); y += 30 * S;
            string head = at == "idea" ? L.T(t["title"]) : L.T(at == "pic" ? "See it happen" : at == "money" ? "In a picture" : at == "more" ? "How it works" : at == "breaks" ? "If it goes wrong" : "Do you remember?");
            y = LessonText(g, head, at == "idea" ? Draw.fHero : Draw.fBig, Theme.Ink, x, y, w) + 12 * S;
            if (at == "idea") { y = LessonCover(g, t, x, y + 4 * S, w) + 20 * S; if (t["tag"] != "") y = LessonText(g, L.T(t["tag"]), Draw.fTitle, Theme.BlueText, x, y, w) + 12 * S; if (t["line"] != "" && !SaysSame(t["tag"], t["line"])) y = LessonText(g, L.T(t["line"]), Draw.fHead, Theme.Sub, x, y, w) + 14 * S; }
            else if (at == "pic") { float py = y, ph = LessonPicH(t, w); PaintLessonPic(g, t, x, py, w); LiveSpot(learnInfo, "lesson.pic", new RectangleF(x, py, w, ph), learnInfo.BackColor, gg => PaintLessonPic(gg, t, x, py, w)); y += ph + 18 * S; if (t["live"] != "") y = PaintLearnLive(g, t, x, y, w); }
            else if (at == "money") y = MoneyPic(g, t["pic"], x, y, w);
            else if (at == "check") y = PaintCheck(g, t, x, y, w);
            else y = LessonText(g, L.T(t[at]), Draw.fHead, Theme.Sub, x, y, w) + 14 * S;
            return y + 20 * S;
        }
        // the first page's picture: who the lesson is about, on the same blue plate Home answers on
        float LessonCover(Graphics g, Knowledge.Rec t, float x, float y, float w)
        {
            var card = new RectangleF(x, y, w, 168 * S); Theme.Fill(g, card, 20 * S, OvPlate); if (Theme.HighContrast) Theme.Stroke(g, card, 20 * S, Theme.Line, 1);
            var ms = LessonMsgs(t["ladder"]); var who = ms.SelectMany(m => new[] { m[0], m[1] }).Distinct().Take(4).ToList(); string icon; if (!LearnIcons.TryGetValue(t["kind"], out icon)) icon = "learn"; int n = Math.Max(1, who.Count); float cw = (w - 40 * S) / n, d = 72 * S, cy = who.Count > 0 ? card.Y + 66 * S : card.Y + card.Height / 2;
            using (var ink = new SolidBrush(OvInk)) using (var dot = new Pen(OvSoftInk, 2 * S) { DashStyle = DashStyle.Dot }) using (var cf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                for (int i = 0; i < n; i++)
                {
                    float cx = card.X + 20 * S + (L.IsRtl ? n - 1 - i : i) * cw + cw / 2; var r = new RectangleF(cx - d / 2, cy - d / 2, d, d); Theme.Fill(g, r, 20 * S, Kit.Mix(OvPlate, OvInk, 0.16f)); SayIcon(g, who.Count > 0 ? LessonIcon(who[i]) : icon, RectangleF.Inflate(r, -18 * S, -18 * S), OvInk);
                    if (i < n - 1) { float s = L.IsRtl ? -1 : 1; g.DrawLine(dot, cx + s * (d / 2 + 10 * S), cy, cx + s * (cw - d / 2 - 10 * S), cy); }
                    if (who.Count > 0) g.DrawString(L.T(who[i]), Draw.fBodyB, ink, new RectangleF(cx - cw / 2 + 3 * S, r.Bottom + 8 * S, cw - 6 * S, 40 * S), cf);
                }
            return card.Bottom;
        }
        static float LessonText(Graphics g, string s, Font f, Color c, float x, float y, float w) { float h = Draw.Measure(s, f, (int)w).Height; using (var b = new SolidBrush(c)) using (var sf = Reads(s)) g.DrawString(s, f, b, new RectangleF(x, y, w, h + 4), sf); return y + h; }
        // the picture: who talks to whom, one message at a time. The ones before stay, grey; the one on its way is blue
        static float LessonPicH(Knowledge.Rec t, float w) { var ms = LessonMsgs(t["ladder"]); float top = 74 * S + LessonNameH(ms, w); return top + ms.Count * 30 * S + 26 * S + ms.Max(m => Draw.Measure(L.T(m[2]), Draw.fHead, (int)(w - 48 * S)).Height) + 34 * S; }
        static float LessonNameH(List<string[]> ms, float w) { var who = ms.SelectMany(m => new[] { m[0], m[1] }).Distinct().ToList(); float cw = (w - 32 * S) / who.Count; return who.Max(z => Draw.Measure(L.T(z), Draw.fSmall, (int)(cw - 6 * S)).Height); }
        void PaintLessonPic(Graphics g, Knowledge.Rec t, float x, float y, float w)
        {
            var ms = LessonMsgs(t["ladder"]); var who = ms.SelectMany(m => new[] { m[0], m[1] }).Distinct().ToList(); int n = Math.Max(1, Math.Min(lessonMsg, ms.Count)); float h = LessonPicH(t, w), nh = LessonNameH(ms, w), cw = (w - 32 * S) / who.Count; var card = new RectangleF(x, y, w, h); Kit.Box(g, card, 18 * S);
            Func<int, float> cx = i => x + 16 * S + (L.IsRtl ? who.Count - 1 - i : i) * cw + cw / 2; float iy = y + 16 * S, top = iy + 44 * S + 6 * S + nh + 8 * S, end = top + ms.Count * 30 * S; var cur = ms[n - 1];
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var cf = new StringFormat { Alignment = StringAlignment.Center }) using (var lane = new Pen(Theme.Track, 2 * S))
            {
                for (int i = 0; i < who.Count; i++)
                {
                    bool on = who[i] == cur[0] || who[i] == cur[1]; var r = new RectangleF(cx(i) - 22 * S, iy, 44 * S, 44 * S); Theme.Fill(g, r, 13 * S, on ? Theme.BlueSoft : Theme.Soft); SayIcon(g, LessonIcon(who[i]), RectangleF.Inflate(r, -11 * S, -11 * S), on ? Theme.BlueText : Theme.Muted);
                    g.DrawString(L.T(who[i]), Draw.fSmall, on ? ink : mut, new RectangleF(cx(i) - cw / 2 + 3 * S, r.Bottom + 6 * S, cw - 6 * S, nh + 4), cf); g.DrawLine(lane, cx(i), top, cx(i), end);
                }
                for (int k = 0; k < n; k++)
                {
                    float ly = top + k * 30 * S + 15 * S, a = cx(who.IndexOf(ms[k][0])), b = cx(who.IndexOf(ms[k][1])); bool now = k == n - 1; float to = now ? a + (b - a) * lessonFly : b; Color c = now ? Theme.Blue : Theme.Muted;
                    if (a == b) { using (var d = new SolidBrush(c)) g.FillEllipse(d, a - 6 * S, ly - 6 * S, 12 * S, 12 * S); continue; }
                    using (var p = new Pen(c, (now ? 2.4f : 1.6f) * S)) g.DrawLine(p, a, ly, to, ly);
                    if (now) Theme.Fill(g, new RectangleF(to - 8 * S, ly - 8 * S, 16 * S, 16 * S), 5 * S, c); else { float d = b > a ? 1 : -1; using (var br = new SolidBrush(c)) g.FillPolygon(br, new[] { new PointF(b, ly), new PointF(b - 8 * S * d, ly - 4.5f * S), new PointF(b - 8 * S * d, ly + 4.5f * S) }); }
                }
                string say = L.T(cur[2]); using (var sf = Reads(say)) { sf.Alignment = StringAlignment.Center; g.DrawString(say, Draw.fHead, ink, new RectangleF(x + 24 * S, end + 14 * S, w - 48 * S, card.Bottom - end - 44 * S), sf); }
                g.DrawString(string.Format(CultureInfo.CurrentCulture, L.T("{0} of {1}"), n, ms.Count), Draw.fSmall, mut, new RectangleF(x, card.Bottom - 28 * S, w, 20 * S), cf);
            }
        }
        static string LessonIcon(string who)
        {
            string s = who.ToLowerInvariant();
            return s.Contains("router") || s.Contains("gateway") ? "cpe" : s.Contains("dns") || s.Contains("resolver") ? "dns" : s.Contains("wi-fi") || s.Contains("access point") ? "wifi" : s.Contains("tower") || s.Contains("gnb") || s.Contains("enb") ? "tower" : s.Contains("phone") ? "phone" : s == "you" || s.Contains("person") || s.Contains("people") ? "users" : s.Contains("pc") || s.Contains("laptop") || s.Contains("browser") || s.Contains("app") ? "laptop"
                : s.Contains("internet") || s.Contains("web") || s.Contains("site") || s.Contains("provider") ? "internet" : s.Contains("switch") ? "switch" : s.Contains("key") || s.Contains("cert") || s.Contains("authority") ? "key" : s.Contains("disk") || s.Contains("database") ? "database" : s.Contains("mail") ? "mail" : s.Contains("firewall") ? "firewall" : "server";
        }

        // ---------- Learn's own page
        float PaintLearnHome(Graphics g, float x0, float y, float w0)
        {
            var col = LessonCol(x0, w0); float x = col.X, w = col.Width; y += 22 * S; y = LessonText(g, L.T("What do you want to know?"), Draw.fHero, Theme.Ink, x, y, w) + 14 * S;
            var fb = Rectangle.Round(new RectangleF(x, y + learnInfo.AutoScrollPosition.Y, w, learnSearch.Height)); PlaceSearch(fb); y += learnSearch.Height + 16 * S;
            string q = learnSearch.Box.Text.Trim();
            if (q != "")
            {
                Func<string, bool> hit = s => (s ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || L.Code != "en" && !string.IsNullOrEmpty(s) && L.T(s).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                var found = Knowledge.Learn().Where(t => hit(t["title"]) || hit(t["tag"]) || t.Keys.Any(hit)).Select(t => new[] { "topic:" + t.Id, t["title"], t["tag"], LessonDone(t.Id) ? "1" : "" }).Concat(LearnItems("labs").Concat(LearnItems("games")).Where(i => hit(i[1]) || hit(i[2])))
                    .Concat(Explain.AllTerms.Where(e => hit(e.Friendly) || hit(e.Tag)).Select(e => new[] { "term:" + e.Friendly, e.Friendly, e.Tag, "" })).OrderBy(i => hit(i[1]) ? 0 : 1).Take(30).ToList();
                if (found.Count == 0) return LessonText(g, L.T("Nothing found. Try a shorter word."), Draw.fBody, Theme.Muted, x, y, w) + 20 * S;
                foreach (var i in found) y = LessonRow(g, i, x, y, w); return y + 20 * S;
            }
            // one next thing to do: the first lesson not read yet, in the tracks' order
            var next = LessonTracks.SelectMany(k => Knowledge.Learn().Where(t => t["kind"] == k)).FirstOrDefault(t => !LessonDone(t.Id)); bool any = Knowledge.Learn().Any(t => LessonDone(t.Id));
            if (next != null)
            {
                string go = any ? L.F("Next: {0}", L.T(next["title"])) : L.T("Start your first lesson"); var r = new RectangleF(x, y, w, 50 * S); Theme.Fill(g, r, 14 * S, Theme.Blue); string id = next.Id; ActNamed(learnInfo, r, delegate { LessonOpen("topic:" + id); }, go);
                using (var b = new SolidBrush(Theme.OnBlue)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) g.DrawString(go, Draw.fHead, b, r, cf); y = r.Bottom + 10 * S;
                string note = L.T("A minute or two. Nothing is locked."); using (var b = new SolidBrush(Theme.Muted)) using (var cf = new StringFormat { Alignment = StringAlignment.Center }) g.DrawString(note, Draw.fSmall, b, new RectangleF(x, y, w, 20 * S), cf); y += 32 * S;
            }
            foreach (var k in LessonTracks) y = LessonTrack(g, k, x, y, w);
            y += 24 * S; y = LessonText(g, L.T("Or learn by playing"), Draw.fBig, Theme.Ink, x, y, w) + 8 * S; foreach (var k in LessonPlay) y = LessonTrack(g, k, x, y, w);
            string all = L.T("Everything in one list") + " \u203a"; var az = g.MeasureString(all, Draw.fBody); var ar = new RectangleF(x, y + 16 * S, az.Width, az.Height); using (var b = new SolidBrush(Theme.BlueText)) g.DrawString(all, Draw.fBody, b, ar.X, ar.Y); ActNamed(learnInfo, ar, delegate { SetLearnView("all"); }, all);
            return ar.Bottom + 24 * S;
        }
        void LessonOpen(string key) { learnSel = key; learnPkts = null; learnErr = ""; LessonSync(); LessonShow(); }
        // a track: its name and how many lessons, a click opens them under it
        float LessonTrack(Graphics g, string id, float x, float y, float w)
        {
            var c = LearnCards.FirstOrDefault(z => z[0] == id); if (c == null) return y; int all, done = LearnDone(id, out all); bool open = learnGroup == id && id != "paths"; string icon; if (!LearnIcons.TryGetValue(id, out icon)) icon = "learn"; var r = new RectangleF(x, y, w, 66 * S);
            using (var p = new Pen(Theme.Line)) g.DrawLine(p, x, r.Bottom, x + w, r.Bottom);
            SayIcon(g, icon, new RectangleF(x + 4 * S, y + 21 * S, 24 * S, 24 * S), Theme.BlueText); float tx = x + 46 * S, tw = w - 46 * S - 34 * S;
            string sub = id == "games" || id == "labs" || id == "paths" || id == "check" ? L.T(c[2]) : Count1(all, "One lesson", "{0} lessons") + (done > 0 ? "  \u00b7  " + string.Format(CultureInfo.CurrentCulture, L.T("{0} read"), done) : "");
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) { g.DrawString(L.T(c[1]), Draw.fHead, ink, new RectangleF(tx, y + 12 * S, tw, Draw.fHead.GetHeight(g) + 2), GameNoWrap); g.DrawString(sub, Draw.fSmall, mut, new RectangleF(tx, y + 36 * S, tw, Draw.fSmall.GetHeight(g) + 2), GameNoWrap); }
            float ax = r.Right - 14 * S, ay = y + 33 * S, d = open ? -1 : 1; using (var p = new Pen(Theme.Muted, 1.8f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(p, new[] { new PointF(ax - 6 * S, ay - 3 * S * d), new PointF(ax, ay + 3 * S * d), new PointF(ax + 6 * S, ay - 3 * S * d) });
            ActNamed(learnInfo, r, delegate { if (id == "paths") { GoTab("points"); return; } learnGroup = open ? "" : id; learnInfo.Invalidate(); }, L.T(c[1])); y = r.Bottom + 1;
            if (open) { y += 6 * S; foreach (var i in LearnItems(id)) y = LessonRow(g, i, x + 20 * S, y, w - 20 * S); y += 12 * S; } return y;
        }
        // one lesson, game or word: a tick when it's done
        float LessonRow(Graphics g, string[] i, float x, float y, float w)
        {
            var r = new RectangleF(x, y, w, 54 * S); bool done = i[3] == "1"; string key = i[0], name = L.T(i[1]); ActNamed(learnInfo, r, delegate { LessonOpen(key); }, name + (done ? ", " + L.T("read") : "")); if (Kit.Off(g, r)) return r.Bottom;
            var dot = new RectangleF(x + 2 * S, y + 16 * S, 22 * S, 22 * S); Theme.Fill(g, dot, 11 * S, done ? Theme.LvSoft(0) : Theme.Track); if (done) Kit.Icon(g, "check", RectangleF.Inflate(dot, -4 * S, -4 * S), Theme.LvText(0));
            float tx = x + 38 * S, tw = w - 38 * S - 24 * S; using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) { g.DrawString(name, Draw.fBodyB, ink, new RectangleF(tx, y + 8 * S, tw, Draw.fBodyB.GetHeight(g) + 2), GameNoWrap); g.DrawString(L.T(i[2]), Draw.fSmall, mut, new RectangleF(tx, y + 28 * S, tw, Draw.fSmall.GetHeight(g) + 2), GameNoWrap); }
            return r.Bottom;
        }
    }
}
