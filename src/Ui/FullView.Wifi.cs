// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Your Wi-Fi: the advisor, Wi-Fi health (works with location off), look-alike networks and the way to Walk my home.
    sealed partial class FullView
    {
        WifiAdvisor.Extra linkExtra;
        float PaintWifiExtras(Graphics g, LinkSnap ls, float x, float y, float w)
        {
            var ex = linkExtra; if (ex == null) return y;
            // advisor
            var adv = ex.Advice.Select(a => new[] { a[0] == "3" ? "Location off" : a[0] == "0" ? "All good" : "Try this", a[1], a[0] }).ToList();   /* 17 Dec: "Location off" is unknown (grey), not the green of "All good" */
            y = TextCard(g, "WI-FI ADVISOR", adv, "link.ADVISOR", x, y, w);
            // health score (always; the only Wi-Fi view when location is off)
            var hcard = new RectangleF(x, y, w, 70 * S + ex.Health.Count * 22 * S);
            Kit.Box(g, hcard);
            int lv = ex.Score < 0 ? 3 : ex.Score >= 80 ? 0 : ex.Score >= 55 ? 1 : 2;
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("WI-FI HEALTH  ·  FROM WHAT WINDOWS NEVER HIDES (WORKS WITH LOCATION OFF)"), Draw.fTiny, mb, x + 14 * S, y + 12 * S);
            Hint(linkCanvas, new RectangleF(x, y, w, 26 * S), "link.HEALTH");
            using (var b = new SolidBrush(Theme.LvText(lv))) { g.DrawString(ex.Score < 0 ? "-" : ex.Score + " / 100", Draw.fBig, b, x + 14 * S, y + 30 * S); g.DrawString(L.T(ex.ScoreText), Draw.fBodyB, b, x + 120 * S, y + 36 * S); }
            float ry = y + 66 * S, lw = Math.Min(260 * S, w * 0.45f);
            using (var muted = new SolidBrush(Theme.Muted))
                foreach (var r in ex.Health)
                {
                    g.DrawString(L.T(r[0]), Draw.fBody, muted, x + 14 * S, ry);
                    using (var vb = new SolidBrush(r[2] != "0" ? Theme.LvText(int.Parse(r[2], CultureInfo.InvariantCulture)) : Theme.Ink)) g.DrawString(r[1], Draw.fBodyB, vb, x + 14 * S + lw, ry);
                    ry += 22 * S;
                }
            y += hcard.Height + 16 * S;
            if (ex.Twins.Count > 0) y = TextCard(g, "LOOK-ALIKE NETWORKS NEARBY", ex.Twins.Select(t => new[] { t[0] + "  ·  " + t[1], t[2], "1" }).ToList(), "link.TWINS", x, y, w);
            return PaintWalkCard(g, x, y, w);   /* 1.1.9: the walk test became Walk my home (FullView.HomeWalk.cs) */
        }
        // a card of { label, text, level } rows where the text wraps
        float TextCard(Graphics g, string title, List<string[]> rows, string key, float x, float y, float w)
        {
            float tw = w - 160 * S; rows = rows.Select(r => new[] { L.T(r[0]), L.T(r[1]), r[2] }).ToList();   /* 19 Dec (T26-4): fixed words in your language (a composed one was translated where it was made) */
            var hs = rows.Select(r => Draw.Measure(r[1], Draw.fBody, (int)tw).Height + 10 * S).ToList();
            var card = new RectangleF(x, y, w, 40 * S + hs.Sum());
            Kit.Box(g, card);
            using (var mb = new SolidBrush(Theme.Ink)) g.DrawString(Kit.Sent(title), Draw.fBodyB, mb, x + 14 * S, y + 12 * S);   /* 24 Nov: sentence case */
            Hint(linkCanvas, new RectangleF(x, y, w, 26 * S), key);
            float ry = y + 34 * S;
            for (int i = 0; i < rows.Count; i++)
            {
                int l; int.TryParse(rows[i][2], NumberStyles.Integer, CultureInfo.InvariantCulture, out l);
                using (var lb = new SolidBrush(Theme.LvText(l))) g.DrawString(rows[i][0], Draw.fBodyB, lb, new RectangleF(x + 14 * S, ry, 130 * S, 20 * S));
                using (var ink = new SolidBrush(Theme.Ink)) g.DrawString(rows[i][1], Draw.fBody, ink, new RectangleF(x + 146 * S, ry, tw, hs[i]));
                ry += hs[i];
            }
            return y + card.Height + 16 * S;
        }
    }
}
