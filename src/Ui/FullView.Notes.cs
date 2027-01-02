// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // History > What's happened (13 Dec mockup, Adeeb: "a notification pops up, I go to the app and there's nothing"; then
    // "hold all the history of this PC for 7 days... if it bounces, show it once and mention the times"): the last 7 days of
    // this PC and its network, grouped by day, newest first. A notification's bold line is the balloon's title and the grey
    // line its text - the same words. A hollow dot is one Windows never showed (the reason under it). Something that happened
    // again within 3 hours is one line: "3 times" and when. Open goes where the balloon's click went; Details shows the how-to.
    sealed partial class FullView
    {
        readonly HashSet<Notes.N> noteOpen = new HashSet<Notes.N>(); DateTime noteClearAsk = DateTime.MinValue; int noteShow = 60;   /* rows drawn; Show more adds 60 */
        string noteFilter = "all";   /* 20 Dec: All / Major / Minor / Patterns / Changes - filters on this page, no new tabs */
        static readonly string[] NoteFilters = { "all", "major", "minor", "patterns", "changes" }, NoteFilterNames = { "All", "Major", "Minor", "Patterns", "Changes" };
        static readonly string[] NoteChangeKinds = { "change", "net", "wifi", "update", "power", "fix", "startup", "security", "disk", "app" };
        // Patterns: the same thing (numbers aside) 3 or more times in the 7 days - its newest line, with the count over all of them
        internal static List<Notes.N> NotePatterns(List<Notes.N> every)
        {
            return every.Where(n => n.Lv == 1 || n.Lv == 2).GroupBy(n => Notes.Fold(n)).Where(gr => gr.Sum(n => n.Count) >= 3).Select(gr => gr.OrderByDescending(n => n.T).First()).OrderByDescending(n => n.T).ToList();
        }
        internal static List<Notes.N> NoteFilter(List<Notes.N> every, string f)
        {
            return f == "major" ? every.Where(n => n.Sev == "M").ToList() : f == "minor" ? every.Where(n => n.Sev != "M").ToList() : f == "patterns" ? NotePatterns(every) : f == "changes" ? every.Where(n => NoteChangeKinds.Contains(n.Kind) && n.Lv != 2).ToList() : every;
        }

        // the time's column fits the widest one as it's written here ("12:29 AM" needs more than "00:29")
        internal static float NoteTimeW(Graphics g, IEnumerable<Notes.N> list)
        {
            return Math.Max(58 * S, list.Select(n => g.MeasureString(n.T.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), Draw.fMonoS).Width).DefaultIfEmpty(0).Max() + 6 * S);
        }
        float PaintNotes(Graphics g, float x, float y, float w)
        {
            var all7 = Notes.Recent();
            /* 22 Dec: the days before 1.1.9 kept this list (an upgrade from 1.1.8) come from the history folder's own lines */
            var was = Ledger.OldNotes(delegate { try { if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)delegate { if (changesCanvas != null && !changesCanvas.IsDisposed) changesCanvas.Invalidate(); }); } catch (InvalidOperationException) { } });
            if (was.Count > 0) all7 = all7.Concat(was).OrderByDescending(n => n.T).ToList();
            var every = NoteFilter(all7, noteFilter); var list = every.Take(noteShow).ToList();
            float fy = 50 * S;   /* the filter pills' row under the title */
            float pad = 18 * S, timeW = NoteTimeW(g, list), dotW = 24 * S, btnW = 92 * S;
            float tx = x + pad + timeW + dotW, tw = Math.Max(120 * S, w - (tx - x) - pad - btnW - 12 * S);
            // the layout first (heights), then the card, then the rows
            var hs = new List<float>(); var heads = new List<bool>(); DateTime? day = null;
            foreach (var n in list)
            {
                bool head = day == null || n.T.Date != day.Value; day = n.T.Date; heads.Add(head);
                float h = Draw.Measure(EventShown(n.Title), Draw.fBodyB, (int)tw).Height;
                if (n.Text != "") h += Draw.Measure(n.Text, Draw.fBody, (int)tw).Height + 2 * S;
                if (n.Held != "") h += 20 * S;
                if (n.Count > 1) h += Draw.Measure(Times(n), Draw.fSmall, (int)tw).Height + 4 * S;
                if (NoteDeep(n) != "" && noteOpen.Contains(n.Of ?? n)) h += Draw.Measure(NoteDeep(n), Draw.fSmall, (int)tw).Height + 8 * S;
                hs.Add(Math.Max(30 * S, h) + 14 * S);
            }
            float body = list.Count == 0 ? 34 * S : hs.Sum() + heads.Count(b => b) * 30 * S + (every.Count > list.Count ? 44 * S : 0);
            var card = new RectangleF(x, y, w, 58 * S + fy + body + 10 * S);
            Kit.Box(g, card, 14 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            {
                string title = SideLook ? "" : L.T("What's happened"); Draw.Str(g, title, Draw.fHead, ink, x + pad, y + 16 * S);   /* 25 Dec: the tab says it */
                float ttw = title == "" ? -10 * S : g.MeasureString(title, Draw.fHead).Width;
                Draw.Str(g, string.Format(CultureInfo.CurrentCulture, L.T("Everything on this PC and network in the last 7 days · {0}"), every.Count), Draw.fSmall, muted, x + pad + ttw + 10 * S, y + 16 * S + Kit.Drop(Draw.fHead, Draw.fSmall));
                if (list.Count > 0)
                {
                    bool asking = (DateTime.UtcNow - noteClearAsk).TotalSeconds < 5;
                    string ct = asking ? L.T("Clear all?") : L.T("Clear");
                    var cr = Pill(g, ct, x + w - pad, y + 14 * S, asking);
                    Action wipe = delegate { noteClearAsk = DateTime.MinValue; noteOpen.Clear(); Notes.Clear(); Ledger.Clear(); Daily.Forget(); changesCanvas.Invalidate(); }; HoldAct(changesCanvas, cr, wipe);
                    Act(changesCanvas, cr, delegate
                    {
                        if ((DateTime.UtcNow - noteClearAsk).TotalSeconds < 5) wipe();   /* 20 Dec: the year's log and summaries go too */
                        else noteClearAsk = DateTime.UtcNow;   /* a second press within 5 s clears: one stray click never empties 7 days */
                        changesCanvas.Invalidate();
                    }, ct);
                }
                // the filters, left to right, each with its count
                float px = x + pad;
                for (int fi = 0; fi < NoteFilters.Length; fi++)
                {
                    string fid = NoteFilters[fi]; int cnt = NoteFilter(all7, fid).Count;
                    string ft = L.T(NoteFilterNames[fi]) + (fid == "all" ? "" : " " + cnt.ToString(CultureInfo.CurrentCulture));
                    float pw2 = g.MeasureString(ft, Draw.fSmall).Width + 20 * S; var pr = Pill(g, ft, px + pw2, y + 54 * S, noteFilter == fid, true); px = pr.Right + 8 * S;
                    Act(changesCanvas, pr, delegate { noteFilter = fid; noteShow = 60; changesCanvas.Invalidate(); }, ft);
                }
                float ry = y + 58 * S + fy;
                if (list.Count == 0) { Draw.Str(g, all7.Count == 0 ? L.T("Nothing yet. What happens on this PC and network in the next 7 days shows here.") : L.T("Nothing here in the last 7 days."), Draw.fBody, muted, x + pad, ry + 4 * S); return y + card.Height + 20 * S; }
                for (int i = 0; i < list.Count; i++)
                {
                    var n = list[i];
                    if (heads[i])
                    {
                        string dl = n.T.Date == DateTime.Today ? L.T("Today") : n.T.Date == DateTime.Today.AddDays(-1) ? L.T("Yesterday") : n.T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture);
                        Draw.Str(g, Kit.Sent(dl.ToUpper(CultureInfo.CurrentCulture)), Draw.fTiny, muted, x + pad, ry + 8 * S);
                        ry += 30 * S;
                    }
                    float top = ry + 4 * S;
                    Draw.Str(g, n.T.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), Draw.fMonoS, muted, x + pad, top + 1 * S);
                    NoteDot(g, n, x + pad + timeW, top + 3 * S, 12 * S);
                    float ty = top;
                    var th = Draw.Measure(EventShown(n.Title), Draw.fBodyB, (int)tw).Height;
                    using (var tb = new SolidBrush(n.Lv == 2 && n.Held == "" ? Theme.LvText(2) : Theme.Ink)) Draw.Str(g, EventShown(n.Title), Draw.fBodyB, tb, new RectangleF(tx, ty, tw, th + 2 * S));
                    ty += th;
                    if (n.Count > 1)
                    {
                        string tt = Times(n); var h4 = Draw.Measure(tt, Draw.fSmall, (int)tw).Height;
                        using (var cb = new SolidBrush(Theme.LvText(n.Lv == 2 ? 2 : 1))) Draw.Str(g, tt, Draw.fSmall, n.Lv >= 1 && n.Lv <= 2 ? cb : muted, new RectangleF(tx, ty + 2 * S, tw, h4 + 2 * S));
                        ty += h4 + 4 * S;
                    }
                    if (n.Text != "") { var h2 = Draw.Measure(n.Text, Draw.fBody, (int)tw).Height; Draw.Str(g, n.Text, Draw.fBody, sub, new RectangleF(tx, ty + 2 * S, tw, h2 + 2 * S)); ty += h2 + 2 * S; }
                    if (n.Held != "") { Draw.Str(g, n.Held, Draw.fSmall, muted, tx, ty + 3 * S); ty += 20 * S; }
                    if (NoteDeep(n) != "" && noteOpen.Contains(n.Of ?? n))
                    {
                        var h3 = Draw.Measure(NoteDeep(n), Draw.fSmall, (int)tw).Height; var mr = new RectangleF(tx - 8 * S, ty + 4 * S, tw + 16 * S, h3 + 6 * S);
                        Theme.Fill(g, mr, 8 * S, Theme.Soft); Draw.Str(g, NoteDeep(n), Draw.fSmall, sub, new RectangleF(tx, ty + 7 * S, tw, h3 + 2 * S));
                    }
                    // the buttons, right: Open (where the balloon's click went), Details (the longer how-to)
                    float bx = x + w - pad, by = top - 2 * S;
                    if (n.Act != "")
                    {
                        string go = n.Act; var r = Pill(g, L.T("Open"), bx, by, false); bx = r.X - 6 * S;
                        Act(changesCanvas, r, delegate { FixGo(go); }, L.T("Open") + ": " + n.Title);
                    }
                    if (NoteDeep(n) != "")
                    {
                        var nn = n.Of ?? n; bool open = noteOpen.Contains(nn);   /* 19 Dec PC review: Recent hands out copies - "open" is kept by the live line */
                        var r = Pill(g, open ? L.T("Hide") : L.T("Details"), bx, by, open);
                        Act(changesCanvas, r, delegate { if (!noteOpen.Remove(nn)) noteOpen.Add(nn); changesCanvas.Invalidate(); }, L.T("Details") + ": " + n.Title);
                    }
                    ry += hs[i];
                    if (i + 1 < list.Count && !heads[i + 1]) g.DrawLine(line, tx, ry - 4 * S, x + w - pad, ry - 4 * S);
                }
                if (every.Count > list.Count)
                {
                    string more = string.Format(CultureInfo.CurrentCulture, L.T("Show more ({0} left)"), every.Count - list.Count);
                    var mr = Pill(g, more, x + pad + g.MeasureString(more, Draw.fSmall).Width + 20 * S, ry + 8 * S, false);
                    Act(changesCanvas, mr, delegate { noteShow += 60; changesCanvas.Invalidate(); }, more);
                }
                var live = new HashSet<Notes.N>(every.Select(e => e.Of ?? e)); noteOpen.RemoveWhere(o => !live.Contains(o));   /* cleared or rolled off */
            }
            return y + card.Height + 20 * S;
        }
        // what Details opens: every time it happened when the line only counts them, then the longer how-to
        static string NoteDeep(Notes.N n) { return (n.Count > 5 && n.Times.Count > 1 ? TimesAll(n) + (n.More != "" ? "\r\n" : "") : "") + n.More; }
        // "4 times: 09:12, 09:40, 10:05, 10:31" - the times it happened, oldest first (the newest 40 are kept)
        static string Times(Notes.N n)
        {
            /* 25 Dec: 34 times filled three lines - past five, how many and from when to when */
            if (n.Count > 5 && n.Times.Count > 1 && n.Times.Max().ToString("HHmm", CultureInfo.InvariantCulture) == n.Times.Min().ToString("HHmm", CultureInfo.InvariantCulture)) return string.Format(CultureInfo.CurrentCulture, L.T("{0} times at {1}"), n.Count, n.Times.Max().ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture));
            if (n.Count > 5 && n.Times.Count > 1) return string.Format(CultureInfo.CurrentCulture, L.T("{0} times, {1} to {2}"), n.Count, n.Times.Min().ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), n.Times.Max().ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture));
            return TimesAll(n);
        }
        static string TimesAll(Notes.N n)
        {
            string ts = string.Join(", ", n.Times.Select(t => t.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)));
            if (n.Count > n.Times.Count) ts = string.Format(CultureInfo.CurrentCulture, L.T("{0} earlier"), n.Count - n.Times.Count) + ", " + ts;
            return string.Format(CultureInfo.CurrentCulture, L.T("{0} times: {1}"), n.Count, ts);
        }
        // a small rounded button drawn right-aligned at (right, y); returns where it is
        // pick: a filter (a pill); without it an action (a small button)
        RectangleF Pill(Graphics g, string text, float right, float y, bool on, bool pick = false)
        {
            float tw = g.MeasureString(text, Draw.fSmall).Width + 20 * S; var r = new RectangleF(right - tw, y, tw, 26 * S);
            using (var b = new SolidBrush(pick ? Kit.Pick(g, r, on) : Kit.Btn(g, r, false))) using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Draw.Str(g, text, Draw.fSmall, b, r, c);
            return r;
        }
        // red with a bar = a problem, amber with a tick = worth a look, green = fine, blue = your phone; hollow = not shown
        static void NoteDot(Graphics g, Notes.N n, float x, float y, float d)
        {
            Color c = n.Kind == "phone" ? Theme.Blue : Theme.Lv(n.Lv);
            if (n.Held != "") { using (var p = new Pen(c, 2 * S)) g.DrawEllipse(p, x + S, y + S, d - 2 * S, d - 2 * S); return; }
            if (n.Kind == "phone") { using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, d, d); return; }
            Draw.LvDot(g, n.Lv, x, y, d, d);
        }
    }
}
