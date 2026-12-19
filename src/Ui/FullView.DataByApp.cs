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
        int dbaDays = 1; bool dbaAll; int dbaVer = -1;   /* 0 today, 1 seven days, 2 thirty days; every app shown */
        static readonly string[] DbaNames = { "Today", "7 days", "30 days" };

        float PaintDataByApp(Graphics g, float x, float y, float w)
        {
            var v = AppBytes.Current; var rows = v.Days[dbaDays]; bool two = w > 700 * S; float px = x + 16 * S, pw = w - 32 * S, gap = 28 * S, cw = two ? (pw - gap) / 2 : pw, rh = 36 * S;
            int shown = dbaAll ? Math.Min(rows.Count, 40) : Math.Min(rows.Count, two ? 8 : 5), lines = two ? (shown + 1) / 2 : shown;
            var fresh = v.Days[1].Where(r => r.New).Select(r => r.Name).ToList();
            string foot = L.T("Counted by Windows for this connection. It can run up to an hour behind."); 
            bool list = v.State == AppBytes.State.Ready && rows.Count > 0; float fh = list ? Draw.Measure(foot, Draw.fSmall, (int)pw).Height : 0; bool narrow = w < 560 * S;
            float top = narrow ? 90 * S : 58 * S, h = top + (list ? lines * rh + 4 * S : 30 * S) + (list && rows.Count > (two ? 8 : 5) ? 26 * S : 0) + (list && fresh.Count > 0 ? 26 * S : 0) + (v.State == AppBytes.State.Refused ? 26 * S : 0) + fh + 14 * S;
            var card = new RectangleF(x, y, w, h); Kit.Box(g, card, 14 * S); float py = y + top;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var lb = new SolidBrush(Theme.BlueText)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                // the title with the total, then the three lengths of time
                float bx = px; if (!narrow) { bx = x + w - 16 * S; for (int i = 2; i >= 0; i--) bx -= g.MeasureString(L.T(DbaNames[i]), Draw.fBody).Width + 28 * S + (i < 2 ? 8 * S : 0); }
                float pillX = bx, pillY = narrow ? y + 46 * S : y + 13 * S;
                string title = L.T("Data by app"); var ts = g.MeasureString(title, Draw.fHead); g.DrawString(title, Draw.fHead, ink, px, y + 16 * S);
                if (list)
                {
                    string sum = Storage.Size(rows.Sum(r => r.All)) + (v.Net != "" ? " · " + v.Net : ""); float sx = px + ts.Width + 8 * S, sw = (narrow ? px + pw : pillX - 10 * S) - sx;
                    if (sw > 60 * S) g.DrawString(sum, Draw.fSmall, mut, new RectangleF(sx, y + 21 * S, sw, 20 * S), nf);
                }
                for (int i = 0; i < 3; i++)
                {
                    int d = i; var r = MkPill(g, L.T(DbaNames[i]), pillX, pillY, dbaDays == i); pillX = r.Right + 8 * S;
                    Act(mynetCanvas, r, delegate { dbaDays = d; dbaAll = false; AppBytes.Refresh(); mynetCanvas.Invalidate(); }, L.T("Data by app") + " · " + L.T(DbaNames[i]));
                }
                if (!list)
                {
                    string t = v.State == AppBytes.State.Offline ? L.T("Not connected. The counts are for the connection in use.") : v.State == AppBytes.State.Refused ? L.T("Windows didn't give the counts on this PC.") : v.State == AppBytes.State.Idle ? L.T("Asking Windows...") : L.T("Nothing counted yet");
                    g.DrawString(t, Draw.fBody, mut, new RectangleF(px, py, pw, 24 * S), nf); py += 30 * S;
                    if (v.State == AppBytes.State.Refused)
                    {
                        string o = L.T("Open Windows' own list") + " ›"; var os = g.MeasureString(o, Draw.fBody); var or = new RectangleF(px, py, os.Width, os.Height); g.DrawString(o, Draw.fBody, lb, px, py);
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
                        g.DrawString(name, Draw.fSmall, unnamed ? mut : ink, new RectangleF(cx, cy, nw, 20 * S), nf);
                        if (r.New)
                        {
                            float tx = cx + Math.Min(nw, g.MeasureString(name, Draw.fSmall).Width) + 4 * S; Theme.Fill(g, new RectangleF(tx, cy, tagW, 18 * S), 6 * S, Theme.BlueSoft); g.DrawString(tag, Draw.fSmall, lb, tx + 6 * S, cy);
                        }
                        g.DrawString(meta, Draw.fSmall, mut, cx + cw - ms.Width, cy);
                        Theme.Fill(g, new RectangleF(cx, cy + 21 * S, cw, 5 * S), 2.5f * S, Theme.Track);
                        Theme.Fill(g, new RectangleF(cx, cy + 21 * S, Math.Max(5 * S, (float)(cw * (r.All / (double)most))), 5 * S), 2.5f * S, unnamed ? Theme.Grey : Theme.Blue);
                    }
                    py += lines * rh + 4 * S;
                    if (rows.Count > (two ? 8 : 5))
                    {
                        string o = dbaAll ? L.T("Show less") : string.Format(L.T("More apps: {0}"), rows.Count - shown) + " · " + Storage.Size(rows.Skip(shown).Sum(r => r.All)) + " ›"; var os = g.MeasureString(o, Draw.fSmall);
                        g.DrawString(o, Draw.fSmall, lb, px, py); Act(mynetCanvas, new RectangleF(px, py - 2 * S, os.Width, 22 * S), delegate { dbaAll = !dbaAll; mynetCanvas.Invalidate(); }, o); py += 26 * S;
                    }
                    if (fresh.Count > 0) { g.DrawString(L.T("New this week") + ": " + string.Join(", ", fresh.Take(5)) + (fresh.Count > 5 ? " +" + (fresh.Count - 5).ToString(CultureInfo.CurrentCulture) : ""), Draw.fSmall, ink, new RectangleF(px, py, pw, 20 * S), nf); py += 26 * S; }
                }
                if (list) g.DrawString(foot, Draw.fSmall, mut, new RectangleF(px, py, pw, fh + 4));
            }
            return card.Bottom + 16 * S;
        }
    }
}
