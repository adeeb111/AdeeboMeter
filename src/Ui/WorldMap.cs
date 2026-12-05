// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// One world map for the whole app (My Internet, 5 Dec, blueprint step 1): the outline (knowledge/net-world.txt, read once), its
// projection, and the base drawing of every country into a bitmap. Outages, the My Internet tab and the Live Explorer each draw
// their own marks on top - one geometry, separate overlays. Moved here from FullView.WorldOut.cs unchanged.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    static class WorldMap
    {
        // ---------- the world outline (knowledge/net-world.txt), read once: each country's rings in degrees
        internal sealed class Land { public string Cc, Name; public float Lon, Lat; public List<PointF[]> Rings = new List<PointF[]>(); }
        static List<Land> lands; static readonly object landK = new object();
        public static List<Land> Lands()
        {
            lock (landK)
            {
                if (lands != null) return lands; var l = new List<Land>();
                foreach (var line in Knowledge.RawText("net-world").Split('\n'))
                {
                    if (line.StartsWith("#", StringComparison.Ordinal)) continue; var f = line.TrimEnd('\r').Split('\t'); float lo, la;
                    if (f.Length < 5 || f[1] == "Antarctica" || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out lo) || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out la)) continue;
                    var c = new Land { Cc = f[0], Name = f[1], Lon = lo, Lat = la };
                    foreach (var ring in f[4].Split(';'))
                    {
                        var pts = new List<PointF>(); int ax = 0, ay = 0;
                        foreach (var p in ring.Split(' ')) { var xy = p.Split(','); int dx, dy; if (xy.Length != 2 || !int.TryParse(xy[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out dx) || !int.TryParse(xy[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out dy)) continue; ax += dx; ay += dy; pts.Add(new PointF(ax / 10f, ay / 10f)); }
                        if (pts.Count >= 3) c.Rings.Add(pts.ToArray());
                    }
                    l.Add(c);
                }
                return lands = l;
            }
        }
        public const float Top = 83, Bottom = -58;   /* the inhabited band: no Antarctica, no empty Arctic */
        public static PointF Proj(float lon, float lat, RectangleF r) { return new PointF(r.X + (lon + 180) / 360f * r.Width, r.Y + (Top - lat) / (Top - Bottom) * r.Height); }
        public static float HeightFor(float w) { return w * (Top - Bottom) / 360f; }   /* the map's height for a width (the band's own shape) */
        public static Land Find(string cc) { return string.IsNullOrEmpty(cc) ? null : Lands().FirstOrDefault(c => c.Cc.Equals(cc, StringComparison.OrdinalIgnoreCase)); }

        // every country into the bitmap, each in the colour fill gives it, with the card colour as the border between countries
        public static void Paint(Bitmap bmp, Func<Land, Color> fill) { Paint(bmp, fill, new RectangleF(0, 0, bmp.Width, bmp.Height)); }
        // world: where the whole map lies in the bitmap's pixels - bigger than the bitmap and shifted when zoomed and panned (the Explorer)
        public static void Paint(Bitmap bmp, Func<Land, Color> fill, RectangleF world)
        {
            using (var bg = Graphics.FromImage(bmp))
            {
                bg.SmoothingMode = SmoothingMode.AntiAlias; bg.Clear(Theme.Card); var rr = world;
                using (var edge = new Pen(Theme.Card, 0.6f))
                    foreach (var c in Lands())
                        using (var fb = new SolidBrush(fill(c)))
                            foreach (var ring in c.Rings)
                            {
                                bool wrap = false; for (int i = 1; i < ring.Length && !wrap; i++) if (Math.Abs(ring[i].X - ring[i - 1].X) > 180) wrap = true;
                                // a ring across the date line (Russia's far east, Fiji): unwrapped east of 180, drawn twice - once off the
                                // right edge, once shifted a whole map to the left - and the bitmap keeps only what's on it
                                var pts = ring.Select(p => Proj(wrap && p.X < 0 ? p.X + 360 : p.X, p.Y, rr)).ToArray();
                                bg.FillPolygon(fb, pts); bg.DrawPolygon(edge, pts);
                                if (wrap) { var left = pts.Select(p => new PointF(p.X - rr.Width, p.Y)).ToArray(); bg.FillPolygon(fb, left); bg.DrawPolygon(edge, left); }
                            }
            }
        }
    }
}
