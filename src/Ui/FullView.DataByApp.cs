// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet > Internet traffic, the first card: data by app (1.1.9). What ate my internet - Windows' own counts (AppBytes.cs),
// a bar per app, today / 7 days / 30 days, and the apps that are new this week. Information only: no alert, nothing blocked.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        int dbaDays = 1; bool dbaAll; int dbaVer = -1; AppBytes.View dbaKept;   /* dbaKept: Windows' last counts, this run's or the soft run's */   /* 0 today, 1 seven days, 2 thirty days; every app shown */
        static readonly string[] DbaNames = { "Today", "7 days", "30 days" };

        // the newest real counts: this run's or the kept ones (22 Dec: this run's older ones hid what the soft run had read since)
        internal static AppBytes.View DbaPick(AppBytes.View now, AppBytes.View kept) { return kept != null && (now.State != AppBytes.State.Ready || kept.At > now.At) ? kept : now; }
        float PaintDataByApp(Graphics g, float x, float y, float w)
        {
            /* 20 Dec (Arabic): laid out left to right, then mirrored in the card - text, pills, bars and the "new" tags, as My apps does */
            Func<RectangleF, RectangleF> M = r => AppsM(r, x, w);
            Action<string, Font, Brush, RectangleF, StringFormat> T = (t, f, b, r, sf) => DbaText(g, t, f, b, M(r), sf);
            var v = DbaPick(AppBytes.Current, dbaKept); var rows = v.Days[dbaDays]; bool two = w > 700 * S; float px = x + 16 * S, pw = w - 32 * S, gap = 28 * S, cw = two ? (pw - gap) / 2 : pw, rh = 36 * S;
            int shown = dbaAll ? Math.Min(rows.Count, 40) : Math.Min(rows.Count, two ? 8 : 5), lines = two ? (shown + 1) / 2 : shown;
            var fresh = v.Days[1].Where(r => r.New).Select(r => r.Name).ToList();
            string foot = L.T("Up to an hour behind."); 
            bool list = v.State == AppBytes.State.Ready && rows.Count > 0; float fh = list ? Draw.Measure(foot, Draw.fSmall, (int)Math.Max(60 * S, pw - 28 * S - g.MeasureString(L.T("App data limits") + " ›", Draw.fSmall).Width - g.MeasureString(L.T("Check again"), Draw.fSmall).Width)).Height : 0; bool narrow = w < 560 * S;
            float top = narrow ? 90 * S : 58 * S, h = top + (list ? lines * rh + 4 * S : 30 * S) + (list && rows.Count > (two ? 8 : 5) ? 26 * S : 0) + (list && fresh.Count > 0 ? 26 * S : 0) + (v.State == AppBytes.State.Refused ? 26 * S : 0) + fh + 14 * S;
            var card = new RectangleF(x, y, w, h); Kit.Box(g, card, 14 * S); float py = y + top;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var lb = new SolidBrush(Theme.BlueText)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                // the title with the total, then the three lengths of time
                float bx = px; if (!narrow) { bx = x + w - 16 * S; for (int i = 2; i >= 0; i--) bx -= g.MeasureString(L.T(DbaNames[i]), Draw.fBody).Width + 28 * S + (i < 2 ? 8 * S : 0); }
                float pillX = bx, pillY = narrow ? y + 46 * S : y + 13 * S;
                string title = L.T("Data by app"); var ts = g.MeasureString(title, Draw.fHead); T(title, Draw.fHead, ink, new RectangleF(px, y + 16 * S, ts.Width + 2, ts.Height), null);
                if (list)
                {
                    string sum = Storage.Size(rows.Sum(r => r.All)) + (v.Net != "" ? " · " + v.Net : "") + " · " + KeptText(v.At, AppBytes.Busy, DateTime.Now); float sx = px + ts.Width + 8 * S, sw = (narrow ? px + pw : pillX - 10 * S) - sx;
                    if (sw > 60 * S) T(sum, Draw.fSmall, mut, new RectangleF(sx, y + 21 * S, sw, 20 * S), nf);
                }
                for (int i = 0; i < 3; i++)
                {
                    int d = i; var r = DbaPill(g, L.T(DbaNames[i]), pillX, pillY, dbaDays == i, x, w); pillX = r.Right + 8 * S; r = M(r);
                    Act(mynetCanvas, r, delegate { dbaDays = d; dbaAll = false; mynetCanvas.Invalidate(); }, L.T("Data by app") + " · " + L.T(DbaNames[i]));
                }
                if (!list)
                {
                    string t = v.State == AppBytes.State.Offline ? L.T("Not connected. The counts are for the connection in use.") : v.Slow ? L.T("Windows is slow to answer right now. Check again in a minute.") : v.State == AppBytes.State.Refused ? L.T("Windows didn't give the counts on this PC.") : v.State == AppBytes.State.Idle ? L.T("Asking Windows...") : v.At.Date < DateTime.Today && v.At != DateTime.MinValue ? KeptText(v.At, AppBytes.Busy, DateTime.Now) : L.T("Nothing counted yet");
                    /* 22 Dec: an empty or refused answer needs Check again most */
                    string ag0 = L.T(AppBytes.Busy ? "Reading..." : "Check again"); var as0 = g.MeasureString(ag0, Draw.fBody); var ar0 = new RectangleF(px + pw - as0.Width - 2, py, as0.Width + 2, 24 * S);
                    T(t, Draw.fBody, mut, new RectangleF(px, py, Math.Max(40 * S, ar0.X - px - 12 * S), 24 * S), nf); T(ag0, Draw.fBody, AppBytes.Busy ? mut : lb, ar0, null);
                    if (!AppBytes.Busy) Act(mynetCanvas, M(ar0), delegate { AppBytes.Refresh(true); mynetCanvas.Invalidate(); }, L.T("Data by app") + " · " + ag0);
                    py += 30 * S;
                    if (v.State == AppBytes.State.Refused && !v.Slow)
                    {
                        string o = L.T("Open Windows' own list") + (L.IsRtl ? " ‹" : " ›"); var os = g.MeasureString(o, Draw.fBody); var or = new RectangleF(px, py, os.Width + 2, os.Height); T(o, Draw.fBody, lb, or, null); or = M(or);
                        Act(mynetCanvas, or, delegate { SecFix("ms-settings:datausage"); }, L.T("Open Windows' own list")); py += 26 * S;
                    }
                }
                else
                {
                    long most = Math.Max(1, rows[0].All);
                    for (int i = 0; i < shown; i++)
                    {
                        var r = rows[i]; float cx = px + (two && i >= lines ? cw + gap : 0), cy = py + (two ? i % lines : i) * rh; bool unnamed = r.Name == "";
                        string meta = Storage.Size(r.All) + (r.Up > r.Down && r.All > 10 << 20 ? " · " + L.T("mostly sent") : ""); var ms = g.MeasureString(meta, Draw.fSmall);
                        string name = unnamed ? L.T("Windows doesn't say which app") : r.Name; float nw = cw - ms.Width - 8 * S, tagW = 0; string tag = L.T("new");
                        if (r.New) { tagW = g.MeasureString(tag, Draw.fSmall).Width + 12 * S; nw -= tagW + 4 * S; }
                        T(name, Draw.fSmall, unnamed ? mut : ink, new RectangleF(cx, cy, nw, 20 * S), nf);
                        if (r.New)
                        {
                            float tx = cx + Math.Min(nw, g.MeasureString(name, Draw.fSmall).Width) + 4 * S; Theme.Fill(g, M(new RectangleF(tx, cy, tagW, 18 * S)), 6 * S, Theme.BlueSoft); T(tag, Draw.fSmall, lb, new RectangleF(tx + 6 * S, cy, tagW - 6 * S, 18 * S), null);
                        }
                        T(meta, Draw.fSmall, mut, new RectangleF(cx + cw - ms.Width, cy, ms.Width + 2, 20 * S), null);
                        Theme.Fill(g, M(new RectangleF(cx, cy + 21 * S, cw, 5 * S)), 2.5f * S, Theme.Track);
                        Theme.Fill(g, M(new RectangleF(cx, cy + 21 * S, Math.Max(5 * S, (float)(cw * (r.All / (double)most))), 5 * S)), 2.5f * S, unnamed ? Theme.Grey : Theme.Blue);
                        if (!unnamed) { string an = r.Name; Act(mynetCanvas, M(new RectangleF(cx, cy - 2 * S, cw, 30 * S)), delegate { OpenPassportByName(an); }, name); }   /* 21 Dec: the app's passport */
                    }
                    py += lines * rh + 4 * S;
                    if (rows.Count > (two ? 8 : 5))
                    {
                        string o = dbaAll ? L.T("Show less") : string.Format(L.T("More apps: {0}"), rows.Count - shown) + " · " + Storage.Size(rows.Skip(shown).Sum(r => r.All)) + (L.IsRtl ? " ‹" : " ›"); var os = g.MeasureString(o, Draw.fSmall);
                        T(o, Draw.fSmall, lb, new RectangleF(px, py, os.Width + 2, 20 * S), null); Act(mynetCanvas, M(new RectangleF(px, py - 2 * S, os.Width, 22 * S)), delegate { dbaAll = !dbaAll; mynetCanvas.Invalidate(); }, o); py += 26 * S;
                    }
                    if (fresh.Count > 0) { T(L.T("New this week") + ": " + string.Join(", ", fresh.Take(5)) + (fresh.Count > 5 ? " +" + (fresh.Count - 5).ToString(CultureInfo.CurrentCulture) : ""), Draw.fSmall, ink, new RectangleF(px, py, pw, 20 * S), nf); py += 26 * S; }
                }
                if (list)
                {
                    string lim = L.T("App data limits") + (L.IsRtl ? " ‹" : " ›"); var lsz = g.MeasureString(lim, Draw.fSmall); var lr = new RectangleF(px + pw - lsz.Width - 2, py, lsz.Width + 2, 20 * S);
                    string ag = L.T(AppBytes.Busy ? "Reading..." : "Check again"); var asz = g.MeasureString(ag, Draw.fSmall); var ar = new RectangleF(lr.X - asz.Width - 16 * S, py, asz.Width + 2, 20 * S);
                    T(foot, Draw.fSmall, mut, new RectangleF(px, py, ar.X - px - 12 * S, fh + 4), null);
                    using (var agb = new SolidBrush(AppBytes.Busy ? Theme.Muted : Theme.BlueText)) T(ag, Draw.fSmall, agb, ar, null);
                    if (!AppBytes.Busy) Act(mynetCanvas, M(ar), delegate { AppBytes.Refresh(true); mynetCanvas.Invalidate(); }, L.T("Data by app") + " · " + ag);
                    using (var limb = new SolidBrush(Theme.BlueText)) T(lim, Draw.fSmall, limb, lr, null);
                    Act(mynetCanvas, M(lr), DbaLimits, lim);
                }
            }
            return card.Bottom + 16 * S;
        }
        /* 21 Dec (My Security): a limit per app, GB in 30 days - a line in History at 80% and 100%, nothing blocked */
        void DbaLimits()
        {
            var v = AiAsk(L.T("App data limits"), L.T("One per app, GB in 30 days - for example: Chrome=50; OneDrive=20. A line goes into History at 80% and 100%. Nothing is blocked."), SecWatch.CapsText(SecWatch.Caps(Cfg.AppCaps)));
            if (v == null) return; Cfg.AppCaps = SecWatch.CapsText(SecWatch.Caps(v)); Cfg.Save(); mynetCanvas.Invalidate();
        }
        /* text in an already-mirrored box: Arabic reads from its right edge */
        static void DbaText(Graphics g, string t, Font f, Brush b, RectangleF r, StringFormat sf)
        {
            if (!L.IsRtl) { if (sf != null) g.DrawString(t, f, b, r, sf); else g.DrawString(t, f, b, r); return; }
            using (var rf = sf != null ? (StringFormat)sf.Clone() : new StringFormat()) { rf.Alignment = StringAlignment.Near; rf.FormatFlags |= StringFormatFlags.DirectionRightToLeft; g.DrawString(t, f, b, r, rf); }
        }
        /* a pill drawn where the mirrored layout puts it; the box it returns is the unmirrored one, for laying out the next */
        RectangleF DbaPill(Graphics g, string t, float px, float py, bool on, float x, float w)
        {
            if (!L.IsRtl) return MkPill(g, t, px, py, on);
            float width = g.MeasureString(t, Draw.fBody).Width + 28 * S; var m = AppsM(new RectangleF(px, py, width, 1), x, w);
            var r = MkPill(g, t, m.X, py, on); return new RectangleF(px, r.Y, r.Width, r.Height);
        }
    }
}
