// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // Hunt4 (2 Dec): the widget, the window's shell and its speed - the first minute's graph, the page tabs' look, the disk
    // numbers through one PDH query.
    static partial class SelfTest
    {
        static partial void Hunt4Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("ui: widget graph - a short history sits at the right, never stretched over the whole width", () =>
            {
                var r = Draw.RightAlign(new[] { 5.0, 7.0 }, 30);
                if (r.Length != 30 || !double.IsNaN(r[0]) || !double.IsNaN(r[27]) || r[28] != 5 || r[29] != 7) throw new InvalidOperationException("2 samples not right-aligned: " + string.Join(",", r.Select(v => double.IsNaN(v) ? "-" : v.ToString(System.Globalization.CultureInfo.InvariantCulture))));
                var l = Draw.RightAlign(Enumerable.Range(0, 60).Select(i => (double)i).ToArray(), 30);
                if (l.Length != 30 || l[0] != 30 || l[29] != 59) throw new InvalidOperationException("a long history keeps its last 30");
                if (Draw.RightAlign(null, 4).Length != 4 || !Draw.RightAlign(null, 4).All(double.IsNaN)) throw new InvalidOperationException("no history = gaps only");
                // the graph drawn from 2 samples leaves the left of the plot empty
                using (var bmp = new Bitmap(120, 40))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    Theme.Spark(g, Draw.RightAlign(new[] { 50.0, 50.0 }, 60), new RectangleF(0, 0, 120, 40), Color.Black, 55, true);
                    var px = bmp.GetPixel(20, 30);
                    if (px.R != 255 || px.G != 255 || px.B != 255) throw new InvalidOperationException("the first minute drew a full-width block: " + px);
                }
            });
            T("ui: a page tab is its words - no box when hovered, a 2.5 px line under the open one", () =>
            {
                using (var b = new PillButton("Connections", PillButton.K.Tab))
                {
                    b.BackColor = Color.White;
                    float S = Draw.S;
                    foreach (bool sel in new[] { false, true })
                    {
                        b.TestState(true, sel);
                        using (var bmp = new Bitmap(b.Width, b.Height))
                        {
                            b.DrawToBitmap(bmp, new Rectangle(0, 0, b.Width, b.Height));
                            // left of the words, inside where the old hover pill was: plain background
                            var px = bmp.GetPixel(Math.Max(3, (int)(5 * S)), b.Height / 2);
                            if (px.ToArgb() != Color.White.ToArgb()) throw new InvalidOperationException("hovered tab (selected=" + sel + ") has a fill/box: " + px);
                            var top = bmp.GetPixel(b.Width / 2, 2);
                            if (top.ToArgb() != Color.White.ToArgb()) throw new InvalidOperationException("tab has a top edge: " + top);
                            var under = bmp.GetPixel(b.Width / 2, b.Height - (int)Math.Ceiling(1.75f * S));
                            bool line = under.ToArgb() != Color.White.ToArgb();
                            if (line != sel) throw new InvalidOperationException(sel ? "the open tab has no line under it" : "a closed tab has a line under it");
                        }
                    }
                }
            });
            T("ui: disk numbers come from one PDH query (or the counters fall back)", () =>
            {
                DiskPdh q;
                try { q = DiskPdh.Open(); }
                catch (DllNotFoundException) { sb.AppendLine("      (no pdh.dll here - the counters are used)"); return; }
                catch (EntryPointNotFoundException) { sb.AppendLine("      (no PDH here - the counters are used)"); return; }
                if (q == null) { sb.AppendLine("      (PDH has no disk counters on this PC - the PerformanceCounter fallback is used)"); return; }
                using (q)
                {
                    System.Threading.Thread.Sleep(120);
                    double idle, rd, wr;
                    if (!q.Read(out idle, out rd, out wr)) throw new InvalidOperationException("second collect gave no values");
                    if (idle < 0 || idle > 1000 || rd < 0 || wr < 0) throw new InvalidOperationException("odd disk numbers: idle " + idle + " read " + rd + " write " + wr);
                }
            });
        }
    }
}
