// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// PC Care › Security (1.1.8, Adeeb's go on the 2 Dec mockup): "Is this PC secure?" drawn instead of listed - a ring with
// one segment per Windows lock, the 12 locks as chips, the last three months of Windows fixes as blocks, apps with
// attacked flaws, and at most three things to fix first, each with the button that opens the Windows page. Nothing is
// changed here; the numbers are counts with a shape, never a score that claims the PC is safe.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        // id, short name, glyph - in PcSecure's order
        static readonly string[][] SecLocks = {
            new[] { "av", "Antivirus", "shield" }, new[] { "defsig", "Definitions", "book" }, new[] { "fw", "Firewall", "firewall" },
            new[] { "updpause", "Updates", "win" }, new[] { "secureboot", "Secure Boot", "lock" }, new[] { "bitlocker", "BitLocker", "encrypt" },
            new[] { "uac", "Admin prompt", "key" }, new[] { "rdp", "Remote Desktop", "laptop" }, new[] { "smb1", "Old file sharing", "cabinet" },
            new[] { "tlsold", "Old TLS", "cert" }, new[] { "guest", "Guest account", "users" }, new[] { "ps2", "PowerShell 2", "tool" } };

        internal sealed class CareSecData
        {
            public int[] Locks = Enumerable.Repeat(3, SecLocks.Length).ToArray();   /* 0 fine · 1 worth a look · 2 to fix · 3 couldn't check */
            public DateTime LastFix = DateTime.MinValue; public string[] Patch;
            public List<string[]> Apps = new List<string[]>();
            public List<Tuple<string, string[]>> Fix = new List<Tuple<string, string[]>>();   /* the lock's id (or "" for fixes and apps), the row */
            public DateTime At;
        }
        static CareSecData careSec;
        internal static CareSecData CareSecNow { get { return careSec; } }   /* PC Care's last security look, for the decisions (Decide.cs) */

        // on PC Care's own thread, after the cards: the same checks as "Is this PC secure?"
        internal static CareSecData CareSecRun(Monitor m)
        {
            var d = new CareSecData();
            for (int i = 0; i < SecLocks.Length; i++)
            {
                var c = Security.All.FirstOrDefault(x => x.Id == SecLocks[i][0]); if (c == null) continue;
                List<string[]> rows;
                try { rows = Security.RunOne(c, m, null) ?? new List<string[]>(); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care security " + c.Id + ": " + e.Message); continue; }
                int lv = 3; foreach (var o in rows) { if (o.Length < 3) continue; if (o[0] == "2") lv = 2; else if (o[0] == "1" && lv != 2) lv = 1; else if (o[0] == "0" && lv == 3) lv = 0; }
                d.Locks[i] = lv;
                foreach (var o in rows.Where(o => o.Length > 2 && (o[0] == "2" || o[0] == "1"))) d.Fix.Add(Tuple.Create(c.Id, o));
            }
            DateTime at; var kev = PcSecure.Load(out at); bool have = kev.Count > 0;
            d.LastFix = Security.LastHotfix(); d.Patch = PcSecure.PatchRow(DateTime.Now, d.LastFix, kev, have);
            if (d.Patch[0] == "2" || d.Patch[0] == "1") d.Fix.Add(Tuple.Create("", d.Patch));
            try { d.Apps = PcSecure.AppRows(PcSecure.Installed(), kev, DateTime.Now, have); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care apps: " + e.Message); }
            foreach (var o in d.Apps.Where(o => o[0] == "2" || o[0] == "1")) d.Fix.Add(Tuple.Create("", o));
            d.Fix = d.Fix.OrderByDescending(t => t.Item2[0]).ToList();
            d.At = DateTime.Now; return d;
        }

        // the three months before the latest Patch Tuesday and the next one: installed (0), missing (2), still due (3), next (-1)
        internal static List<Tuple<DateTime, int>> CareMonths(DateTime today, DateTime lastFix)
        {
            var l = new List<Tuple<DateTime, int>>(); var pt = PcSecure.LatestPatchTuesday(today);
            for (int k = 2; k >= 0; k--)
            {
                var b = pt.AddMonths(-k); var p = PcSecure.PatchTuesday(b.Year, b.Month);
                int st = lastFix == DateTime.MinValue ? 3 : lastFix.Date >= p ? 0 : (today.Date - p).TotalDays <= 7 ? 3 : 2;
                l.Add(Tuple.Create(p, st));
            }
            var n = pt.AddMonths(1); l.Add(Tuple.Create(PcSecure.PatchTuesday(n.Year, n.Month), -1));
            return l;
        }

        // the section, from y; returns where it ends
        float PaintCareSec(Graphics g, float x, float y, float w, SolidBrush ink, SolidBrush sub, SolidBrush muted, StringFormat nowrap, StringFormat two)
        {
            var d = careSec; float top = y;
            g.DrawString(L.T("Security"), Draw.fHead, ink, x, y);
            float hw = g.MeasureString(L.T("Security"), Draw.fHead).Width;
            string when = d == null ? (careBusy ? L.T("Checking...") : L.T("Not checked yet")) : L.T("checked") + " " + d.At.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture);
            g.DrawString(when, Draw.fSmall, muted, x + hw + 10 * S, y + 6 * S);
            string full = L.T("Full security checkup") + " ›"; var fs = g.MeasureString(full, Draw.fSmall); var fr = new RectangleF(x + w - fs.Width, y + 6 * S, fs.Width, fs.Height);
            using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(full, Draw.fSmall, lb, fr.X, fr.Y);
            Act(careCanvas, fr, delegate { OpenNav("security"); }); careCanvas.Acc.Add(Tuple.Create(full, Rectangle.Round(fr), (Action)delegate { OpenNav("security"); }));
            y += 34 * S;
            if (d == null) { careRects["sec"] = new RectangleF(x, top, w, y - top); return y + 8 * S; }

            bool wide = w > 820 * S; float gap = 12 * S, bh = 214 * S;
            float w1 = wide ? 200 * S : w, w3 = wide ? Math.Max(260 * S, (w - w1 - 2 * gap) * 0.42f) : w, w2 = wide ? w - w1 - w3 - 2 * gap : w;
            var b1 = new RectangleF(x, y, w1, wide ? bh : 190 * S);
            var b2 = wide ? new RectangleF(b1.Right + gap, y, w2, bh) : new RectangleF(x, b1.Bottom + gap, w, 4 * 40 * S + 50 * S);
            var b3 = wide ? new RectangleF(b2.Right + gap, y, w3, bh) : new RectangleF(x, b2.Bottom + gap, w, bh);

            // ---- the ring: one segment per lock
            Kit.Box(g, b1, 14 * S);
            int fine = d.Locks.Count(v => v == 0), bad = d.Locks.Count(v => v == 2) + d.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "2"), look = d.Locks.Count(v => v == 1) + d.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "1");
            float rr = 56 * S, cx = b1.X + b1.Width / 2, cy = b1.Y + 18 * S + rr;
            var sm = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float seg = 360f / d.Locks.Length;
            for (int i = 0; i < d.Locks.Length; i++)
                using (var p = new Pen(d.Locks[i] == 3 ? Theme.Line : Theme.Lv(d.Locks[i]), 9 * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                    g.DrawArc(p, cx - rr, cy - rr, 2 * rr, 2 * rr, -90 + i * seg + 5, seg - 10);
            g.SmoothingMode = sm;
            Glyphs.Draw(g, "shield", new RectangleF(cx - 13 * S, cy - 36 * S, 26 * S, 26 * S), Theme.BlueText);
            string nn = fine + "/" + d.Locks.Length; var ns = g.MeasureString(nn, Draw.fCardNum); g.DrawString(nn, Draw.fCardNum, ink, cx - ns.Width / 2, cy - 8 * S);
            string lf = L.T("locks fine"); var ls = g.MeasureString(lf, Draw.fSmall); g.DrawString(lf, Draw.fSmall, muted, cx - ls.Width / 2, cy - 8 * S + ns.Height - 4 * S);
            string tally = bad + look == 0 ? L.T("Nothing to fix") : string.Join(" · ", new[] { bad > 0 ? string.Format(L.T("{0} to fix"), bad) : "", look > 0 ? string.Format(L.T("{0} worth a look"), look) : "" }.Where(z => z != ""));
            using (var tb = new SolidBrush(bad > 0 ? Theme.LvText(2) : look > 0 ? Theme.LvText(1) : Theme.LvText(0))) using (var ctr = new StringFormat(nowrap) { Alignment = StringAlignment.Center })
                g.DrawString(tally, Draw.fBodyB, tb, new RectangleF(b1.X + 8 * S, cy + rr + 14 * S, b1.Width - 16 * S, 22 * S), ctr);

            // ---- the locks: chips, a click checks that one again on the Security page
            Kit.Box(g, b2, 14 * S);
            g.DrawString(L.T("Windows' locks"), Draw.fBodyB, sub, b2.X + 16 * S, b2.Y + 14 * S);
            int cols = b2.Width > 520 * S ? 3 : 2; float cg = 8 * S, chw = (b2.Width - 32 * S - (cols - 1) * cg) / cols, chh = 34 * S;
            int rows = (SecLocks.Length + cols - 1) / cols; float avail = b2.Height - 48 * S - 12 * S; if (rows * (chh + cg) - cg > avail) chh = Math.Max(26 * S, (avail + cg) / rows - cg);
            for (int i = 0; i < SecLocks.Length; i++)
            {
                var r = new RectangleF(b2.X + 16 * S + (i % cols) * (chw + cg), b2.Y + 44 * S + (i / cols) * (chh + cg), chw, chh); int lv = d.Locks[i];
                Theme.Fill(g, r, 9 * S, lv == 1 || lv == 2 ? Color.FromArgb(Theme.Dark ? 40 : 20, Theme.Lv(lv)) : Theme.Card);
                Theme.Stroke(g, r, 9 * S, lv == 1 || lv == 2 ? Color.FromArgb(110, Theme.Lv(lv)) : Theme.Line, 1);
                Glyphs.Draw(g, SecLocks[i][2], new RectangleF(r.X + 8 * S, r.Y + (r.Height - 18 * S) / 2, 18 * S, 18 * S), Theme.BlueText);
                g.DrawString(L.T(SecLocks[i][1]), Draw.fSmall, ink, new RectangleF(r.X + 32 * S, r.Y + (r.Height - Draw.fSmall.GetHeight(g)) / 2, r.Width - 54 * S, Draw.fSmall.GetHeight(g) + 2), nowrap);
                Draw.LvDot(g, lv, r.Right - 16 * S, r.Y + r.Height / 2 - 4 * S, 8 * S, 8 * S);
                string id = SecLocks[i][0]; Act(careCanvas, r, delegate { OpenNav("security"); SecRun(id); });
            }

            // ---- Windows fixes: the months as blocks, then apps with attacked flaws
            Kit.Box(g, b3, 14 * S);
            float tx = b3.X + 16 * S, tw = b3.Width - 32 * S, ty = b3.Y + 14 * S;
            g.DrawString(L.T("Windows fixes"), Draw.fBodyB, sub, tx, ty); ty += 26 * S;
            var mo = CareMonths(DateTime.Now, d.LastFix); float mg = 6 * S, mw = (tw - (mo.Count - 1) * mg) / mo.Count;
            for (int i = 0; i < mo.Count; i++)
            {
                var r = new RectangleF(tx + i * (mw + mg), ty, mw, 22 * S); int st = mo[i].Item2;
                if (st == -1) { Theme.Stroke(g, r, 6 * S, Theme.Line, 1); using (var hp = new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.WideUpwardDiagonal, Theme.Line, Theme.Card)) { var c2 = g.Clip; g.SetClip(r); g.FillRectangle(hp, r); g.Clip = c2; } Theme.Stroke(g, r, 6 * S, Theme.Line, 1); }
                else Theme.Fill(g, r, 6 * S, st == 3 ? Theme.Line : Theme.Lv(st));
                string ml = st == -1 ? mo[i].Item1.ToString(Draw.Loc("d MMM"), CultureInfo.CurrentCulture) : mo[i].Item1.ToString("MMM", CultureInfo.CurrentCulture); var mls = g.MeasureString(ml, Draw.fSmall);
                g.DrawString(ml, Draw.fSmall, muted, r.X + (r.Width - mls.Width) / 2, r.Bottom + 3 * S);
            }
            ty += 22 * S + 24 * S;
            int plv = d.Patch != null ? int.Parse(d.Patch[0], CultureInfo.InvariantCulture) : 3;
            if (d.Patch != null) using (var pb = new SolidBrush(plv == 1 || plv == 2 ? Theme.LvText(plv) : Theme.Sub)) g.DrawString(d.Patch[2], Draw.fSmall, pb, new RectangleF(tx, ty, tw, 2 * Draw.fSmall.GetHeight(g) + 1), two);
            ty += 2 * Draw.fSmall.GetHeight(g) + 10 * S;
            g.DrawString(L.T("Apps with attacked flaws"), Draw.fBodyB, sub, tx, ty); ty += 24 * S;
            var badApps = d.Apps.Where(o => o[0] == "2" || o[0] == "1").Take(2).ToList();
            foreach (var o in badApps)
            {
                int alv = int.Parse(o[0], CultureInfo.InvariantCulture); Draw.LvDot(g, alv, tx, ty + 5 * S, 8 * S, 8 * S);
                g.DrawString(o[1], Draw.fSmall, ink, new RectangleF(tx + 16 * S, ty, tw - 16 * S, 18 * S), nowrap); ty += 20 * S;
            }
            var none = d.Apps.FirstOrDefault(o => o[1] == "Apps with attacked flaws");
            if (badApps.Count == 0 && none != null && none[0] == "3")
            {
                string on = L.T("Turn on Security lists to check your apps") + " ›"; var os2 = g.MeasureString(on, Draw.fSmall); var orr = new RectangleF(tx, ty, Math.Min(tw, os2.Width), 18 * S);
                using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(on, Draw.fSmall, lb, orr, nowrap);
                Act(careCanvas, orr, delegate { OpenNav("settings"); });
            }
            else if (badApps.Count == 0) { Draw.LvDot(g, 0, tx, ty + 5 * S, 8 * S, 8 * S); g.DrawString(L.T("None found"), Draw.fSmall, ink, tx + 16 * S, ty); }
            y = Math.Max(b1.Bottom, Math.Max(b2.Bottom, b3.Bottom)) + gap;

            // ---- fix first: at most three, each with the Windows page it needs
            var fx = d.Fix.Take(3).ToList();
            if (fx.Count > 0)
            {
                float rowH = 58 * S; var fc = new RectangleF(x, y, w, fx.Count * rowH); Kit.Box(g, fc, 14 * S); float ry = y;
                using (var lp = new Pen(Theme.Line2))
                    for (int i = 0; i < fx.Count; i++)
                    {
                        var o = fx[i].Item2; int lv = int.Parse(o[0], CultureInfo.InvariantCulture);
                        string f = o.Length > 5 && o[5].StartsWith("fix:", StringComparison.Ordinal) ? o[5].Substring(4) : ""; float bw = 0;
                        if (f != "")
                        {
                            string bt = f.StartsWith("url:", StringComparison.Ordinal) ? L.T("Open the router") : L.T("Open setting"); var bs = g.MeasureString(bt, Draw.fBtn);
                            var br = new RectangleF(x + w - 16 * S - bs.Width - 28 * S, ry + (rowH - 34 * S) / 2, bs.Width + 28 * S, 34 * S); bw = br.Width + 16 * S;
                            Theme.Fill(g, br, 10 * S, Theme.Card); Theme.Stroke(g, br, 10 * S, Theme.Line, 1);
                            using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(bt, Draw.fBtn, bb, br.X + 14 * S, br.Y + (34 * S - bs.Height) / 2);
                            string f2 = f; Act(careCanvas, br, delegate { SecFix(f2); }); careCanvas.Acc.Add(Tuple.Create(bt + ": " + o[1], Rectangle.Round(br), (Action)delegate { SecFix(f2); }));
                        }
                        Draw.LvDot(g, lv, x + 18 * S, ry + 15 * S, 8 * S, 8 * S);
                        float lx = x + 38 * S, lw = w - 38 * S - 20 * S - bw;
                        g.DrawString(o[1] + (o[2] != "" ? " - " + o[2] : ""), Draw.fBodyB, ink, new RectangleF(lx, ry + 10 * S, lw, 20 * S), nowrap);
                        if (o[3] != "") g.DrawString(o[3], Draw.fSmall, muted, new RectangleF(lx, ry + 32 * S, lw, 18 * S), nowrap);
                        ry += rowH; if (i + 1 < fx.Count) g.DrawLine(lp, x + 16 * S, ry, x + w - 16 * S, ry);
                    }
                y = fc.Bottom + 8 * S;
            }
            string note = L.T("Finds known risks - no check can prove a PC is safe. Nothing is changed: each button opens the Windows page.");
            float nh = Draw.Measure(note, Draw.fSmall, (int)w).Height; g.DrawString(note, Draw.fSmall, muted, new RectangleF(x, y, w, nh + 2)); y += nh + 8 * S;
            careRects["sec"] = new RectangleF(x, top, w, y - top);
            return y + 14 * S;
        }
    }
}
