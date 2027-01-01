// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My PC › Security, the picture (1.1.8, Adeeb's go on the 2 Dec mockup; moved here from PC Care the same day - "it should be
// in security, and merge both"): a ring with one segment per Windows lock, the 12 locks as chips, the last three months of
// Windows fixes as blocks and apps with attacked flaws. It is filled by the security checkup's own run - the locks are
// read from its answers, nothing is checked twice - and the things to fix stay in the checkup's one list below it.
// Nothing is changed here; the numbers are counts with a shape, never a score that claims the PC is safe.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        // id, short name, glyph - in PcSecure's order (each id is a check in Security.All)
        static readonly string[][] SecLocks = {
            new[] { "av", "Antivirus", "shield" }, new[] { "defsig", "Definitions", "book" }, new[] { "fw", "Firewall", "firewall" },
            new[] { "updpause", "Updates", "win" }, new[] { "secureboot", "Secure Boot", "lock" }, new[] { "bitlocker", "BitLocker", "encrypt" },
            new[] { "uac", "Admin prompt", "key" }, new[] { "rdp", "Remote Desktop", "laptop" }, new[] { "smb1", "Old file sharing", "cabinet" },
            new[] { "tlsold", "Old TLS", "cert" }, new[] { "guest", "Guest account", "users" }, new[] { "ps2", "PowerShell 2", "tool" } };

        internal sealed class SecVisualData
        {
            public int[] Locks = Enumerable.Repeat(3, SecLocks.Length).ToArray();   /* 0 fine · 1 worth a look · 2 to fix · 3 couldn't check */
            public DateTime LastFix = DateTime.MinValue; public string[] Patch;
            public List<string[]> Apps = new List<string[]>();
            public List<Tuple<string, string[]>> Fix = new List<Tuple<string, string[]>>();   /* the lock's id (or "" for fixes and apps), the row */
            public int Risky;   /* the risky ones at the Home level - what other pages go by */
            public DateTime At; public bool Waiting;   /* Windows fixes and apps not read in yet */
        }
        static volatile SecVisualData secVis;
        internal static SecVisualData SecVisualNow { get { var v = secVis; return v == null || v.Waiting || Clock.Age(v.At).TotalDays > 7 ? null : v; } }   /* the last security checkup's picture, for the decisions (Decide.cs) */

        // the circle and the locks from the checks' answers alone - nothing is read, so the page can open with it
        internal static SecVisualData SecLocksOnly(Func<string, List<string[]>> rowsOf)
        {
            var d = new SecVisualData { Waiting = true };
            for (int i = 0; i < SecLocks.Length; i++)
            {
                var rows = rowsOf(SecLocks[i][0]); if (rows == null) continue; d.Risky += rows.Count(o => o.Length > 2 && o[0] == "2"); rows = Security.Judge(SecLocks[i][0], rows, Cfg.SecStrict);
                /* 19 Dec (T15-15): fine only when every part was - one fine part beside one that couldn't be checked is unknown */
                var lvs = rows.Where(o => o.Length >= 3 && o[0] != "-1").Select(o => { int v; return int.TryParse(o[0], out v) ? v : 3; }).ToList();
                int lv = lvs.Count == 0 ? 3 : Levels.Combine(lvs);
                d.Locks[i] = lv;
                foreach (var o in rows.Where(o => o.Length > 2 && (o[0] == "2" || o[0] == "1"))) d.Fix.Add(Tuple.Create(SecLocks[i][0], o));
            }
            d.At = DateTime.Now; return d;
        }
        // after the checkup's run, on its thread: the locks from its answers (rowsOf: a check's rows, or null when it didn't
        // run), then this month's Windows fixes and the apps with attacked flaws - the only parts the checkup doesn't have
        internal static SecVisualData SecVisual(Func<string, List<string[]>> rowsOf)
        {
            var d = SecLocksOnly(rowsOf);
            DateTime at; var kev = PcSecure.Load(out at); bool have = kev.Count > 0;
            bool late; d.LastFix = Security.LastHotfix(out late); d.Patch = PcSecure.PatchRow(DateTime.Now, d.LastFix, kev, have, late);
            if (d.Patch[0] == "2" || d.Patch[0] == "1") d.Fix.Add(Tuple.Create("", d.Patch));
            try { d.Apps = PcSecure.AppRows(PcSecure.Installed(), kev, DateTime.Now, have); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("security apps: " + e.Message); d.Apps = new List<string[]> { new[] { "3", "Apps with attacked flaws", "couldn't list the installed apps", "", "u" } }; }   /* 19 Dec (T14-3): a failed read is said, never "None found" */
            foreach (var o in d.Apps.Where(o => o[0] == "2" || o[0] == "1")) d.Fix.Add(Tuple.Create("", o));
            d.Risky += d.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "2"); d.Fix = d.Fix.OrderByDescending(t => t.Item2[0]).ToList();
            d.At = DateTime.Now; d.Waiting = false; return d;
        }

        // 22 Dec: the page's own circle and locks beside the last kept Windows fixes and apps (asking Windows for its last fix, and
        // matching every installed app, takes seconds: the soft run does it - PageKeep, "page:secpic")
        static PageKeep.SecPic secPic; static DateTime secPicAt = DateTime.MinValue;
        SecVisualData SecWith(PageKeep.SecPic p, DateTime at)
        {
            var d = SecLocksOnly(SecRowsOf); if (p == null || p.Patch == null || p.Patch.Length < 3) return d;
            d.LastFix = p.LastFix; d.Patch = p.Patch; d.Apps = p.Apps; d.Waiting = false; d.At = at;
            foreach (var o in new[] { p.Patch }.Concat(p.Apps)) if (o.Length > 2 && (o[0] == "2" || o[0] == "1")) d.Fix.Add(Tuple.Create("", o));
            d.Risky += d.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "2"); d.Fix = d.Fix.OrderByDescending(t => t.Item2[0]).ToList(); return d;
        }
        void SecPicKeep(SecVisualData d) { var p = PageKeep.Of(d); if (p == null) return; secPic = p; secPicAt = d.At; KeepOwn("secpic", p, 0); }
        // the kept answers and the kept picture into the shared view; false: no answer yet
        bool SecFromKept()
        {
            SecUseRead(); if (!ToolMemory.Ready) { ToolMemory.Warm(); return false; }
            SecLoad(); DateTime newest; lock (secRes) { if (secRes.Count == 0) return false; newest = secWhen.Count == 0 ? DateTime.MinValue : secWhen.Values.Max(); }
            DateTime at; if (!PageKeep.Testing) { var p = KeptNew<PageKeep.SecPic>("secpic", secPicAt, out at); if (p != null && p.Patch != null) { secPic = p; secPicAt = at; } }
            if (secVis != null && secVisAt >= newest && (secPic == null || !secVis.Waiting && secVis.At >= secPicAt)) return true;
            secVis = SecWith(secPic, secPicAt); secVisAt = newest; return true;
        }

        // Home or Strict picked: the circle and the locks from the same answers at once - nothing is checked again
        void SecJudge(bool strict)
        {
            if (Cfg.SecStrict == strict) return; Cfg.SecStrict = strict; Cfg.Save(); var old = secVis;
            if (old != null)
            {
                var d = SecLocksOnly(SecRowsOf); d.LastFix = old.LastFix; d.Patch = old.Patch; d.Apps = old.Apps; d.Waiting = old.Waiting; d.At = old.At; d.Risky += old.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "2");
                d.Fix = d.Fix.Concat(old.Fix.Where(t => t.Item1 == "")).OrderByDescending(t => t.Item2[0]).ToList(); secVis = d;
            }
            secCanvas.Invalidate();
        }
        List<string[]> SecRowsOf(string id) { List<string[]> r; lock (secRes) return secRes.TryGetValue(id, out r) ? r : null; }
        // the switch over the summary: two pills and what the picked one means
        float PaintSecLevel(Graphics g, float x, float y, float w, Brush muted)
        {
            var a = MkPill(g, L.T("Home PC"), x, y, !Cfg.SecStrict); Act(secCanvas, a, delegate { SecJudge(false); }, L.T("Home PC"));
            var b = MkPill(g, L.T("Strict"), a.Right + 8 * S, y, Cfg.SecStrict); Act(secCanvas, b, delegate { SecJudge(true); }, L.T("Strict"));
            using (var nf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                Draw.Str(g, Cfg.SecStrict ? L.T("Also flags what a locked-down PC would turn off.") : "", Draw.fSmall, muted, new RectangleF(b.Right + 12 * S, y + 8 * S, x + w - b.Right - 12 * S, 20 * S), nf);
            return y + 44 * S;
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

        internal static string SecTally(int bad, int of) { return string.Format(L.T("{0} of {1} checks to fix"), bad, of); }
        // the picture on the Security page, under the summary card; returns where it ends
        float PaintSecVisual(Graphics g, float x, float y, float w, SecVisualData d, Brush ink, Brush sub, Brush muted)
        {
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
            {
                bool wide = w > 820 * S; float gap = 12 * S, bh = 214 * S;
                float w1 = wide ? 200 * S : w, w3 = wide ? Math.Max(260 * S, (w - w1 - 2 * gap) * 0.42f) : w, w2 = wide ? w - w1 - w3 - 2 * gap : w;
                if (wide && w2 <= 520 * S) bh = 48 * S + (SecLocks.Length + 1) / 2 * 34 * S + 8 * S;   /* 1.1.9: two columns need six rows - they ran out of the box */
                var b1 = new RectangleF(x, y, w1, wide ? bh : 190 * S);
                var b2 = wide ? new RectangleF(b1.Right + gap, y, w2, bh) : new RectangleF(x, b1.Bottom + gap, w, w > 520 * S ? 210 * S : 48 * S + (SecLocks.Length + 1) / 2 * 34 * S + 8 * S);   /* R119 pages: two columns are six rows here too */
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
                string nn = fine + "/" + d.Locks.Length; var ns = g.MeasureString(nn, Draw.fCardNum); Draw.Str(g, nn, Draw.fCardNum, ink, cx - ns.Width / 2, cy - 8 * S);
                string lf = L.T("locks fine"); var ls = g.MeasureString(lf, Draw.fSmall); Draw.Str(g, lf, Draw.fSmall, muted, cx - ls.Width / 2, cy - 8 * S + ns.Height - 4 * S);
                { int cf, cl; if (SecCounts(out cf, out cl)) { bad = cf; look = cl; } }   /* the headline's counts, not the findings inside them */
                bool more = SecFixes().GroupBy(t => t.Item1).Any(z => z.Key == "" || z.Count() > 1);   /* more findings than checks: "14 of 34 checks" would be untrue */
                string tally = bad + look == 0 ? L.T("Nothing to fix") : string.Join(" · ", new[] { bad > 0 ? string.Format(L.T("{0} to fix"), bad) : "", look > 0 ? string.Format(L.T("{0} worth a look"), look) : "" }.Where(z => z != ""));
                int of; lock (secRes) of = secRes.Count; if (!more && bad > 0 && look == 0 && of >= bad && of > d.Locks.Length) tally = SecTally(bad, of);   /* 22 Dec: "12/12" over "4 to fix" read as a contradiction - the ring is Windows' locks, this line is every check */
                using (var tb = new SolidBrush(bad > 0 ? Theme.LvText(d.Locks.Contains(2) || SecFixes().Any(t => t.Item2[0] == "2") ? 2 : 1) : look > 0 ? Theme.LvText(1) : Theme.LvText(0))) using (var ctr = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit | (L.RunsRtl(tally) ? StringFormatFlags.DirectionRightToLeft : 0) })
                    Draw.Str(g, tally, Draw.fBodyB, tb, new RectangleF(b1.X + 8 * S, cy + rr + 12 * S, b1.Width - 16 * S, Math.Max(22 * S, Math.Min(44 * S, b1.Bottom - 4 * S - (cy + rr + 12 * S)))), ctr);

                // ---- the locks: chips, a click checks that one again
                Kit.Box(g, b2, 14 * S);
                Draw.Str(g, L.T("Windows' locks"), Draw.fBodyB, sub, b2.X + 16 * S, b2.Y + 14 * S);
                int cols = b2.Width > 520 * S ? 3 : 2; float cg = 8 * S, chw = (b2.Width - 32 * S - (cols - 1) * cg) / cols, chh = 34 * S;
                int rows = (SecLocks.Length + cols - 1) / cols; float avail = b2.Height - 48 * S - 12 * S; if (rows * (chh + cg) - cg > avail) chh = Math.Max(26 * S, (avail + cg) / rows - cg);
                for (int i = 0; i < SecLocks.Length; i++)
                {
                    var r = new RectangleF(b2.X + 16 * S + (i % cols) * (chw + cg), b2.Y + 44 * S + (i / cols) * (chh + cg), chw, chh); int lv = d.Locks[i];
                    Theme.Fill(g, r, 9 * S, lv == 1 || lv == 2 ? Color.FromArgb(Theme.Dark ? 40 : 20, Theme.Lv(lv)) : Theme.Card);
                    Theme.Stroke(g, r, 9 * S, lv == 1 || lv == 2 ? Color.FromArgb(110, Theme.Lv(lv)) : Theme.Line, 1);
                    Glyphs.Draw(g, SecLocks[i][2], new RectangleF(r.X + 8 * S, r.Y + (r.Height - 18 * S) / 2, 18 * S, 18 * S), Theme.BlueText);
                    Draw.Str(g, L.T(SecLocks[i][1]), Draw.fSmall, ink, new RectangleF(r.X + 32 * S, r.Y + (r.Height - Draw.fSmall.GetHeight(g)) / 2, r.Width - 54 * S, Draw.fSmall.GetHeight(g) + 2), nowrap);
                    Draw.LvDot(g, lv, r.Right - 16 * S, r.Y + r.Height / 2 - 4 * S, 8 * S, 8 * S);
                    string id = SecLocks[i][0]; ActNamed(secCanvas, r, delegate { SecRun(id); }, L.T(SecLocks[i][1])); Hint(secCanvas, r, "sec." + id);
                }

                // ---- Windows fixes: the months as blocks, then apps with attacked flaws
                Kit.Box(g, b3, 14 * S);
                float tx = b3.X + 16 * S, tw = b3.Width - 32 * S, ty = b3.Y + 14 * S;
                Draw.Str(g, L.T("Windows fixes"), Draw.fBodyB, sub, tx, ty); ty += 26 * S;
                var mo = CareMonths(DateTime.Now, d.LastFix); float mg = 6 * S, mw = (tw - (mo.Count - 1) * mg) / mo.Count;
                for (int i = 0; i < mo.Count; i++)
                {
                    var r = new RectangleF(tx + i * (mw + mg), ty, mw, 22 * S); int st = mo[i].Item2;
                    if (st == -1) { Theme.Stroke(g, r, 6 * S, Theme.Line, 1); using (var hp = new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.WideUpwardDiagonal, Theme.Line, Theme.Card)) { var c2 = g.Clip; g.SetClip(r); g.FillRectangle(hp, r); g.Clip = c2; c2.Dispose(); } Theme.Stroke(g, r, 6 * S, Theme.Line, 1); }
                    else Theme.Fill(g, r, 6 * S, st == 3 ? Theme.Line : Theme.Lv(st));
                    string ml = st == -1 ? mo[i].Item1.ToString(Draw.Loc("d MMM"), CultureInfo.CurrentCulture) : mo[i].Item1.ToString("MMM", CultureInfo.CurrentCulture); var mls = g.MeasureString(ml, Draw.fSmall);
                    Draw.Str(g, ml, Draw.fSmall, muted, r.X + (r.Width - mls.Width) / 2, r.Bottom + 3 * S);
                }
                ty += 22 * S + 24 * S;
                int plv = d.Patch != null ? int.Parse(d.Patch[0], CultureInfo.InvariantCulture) : 3;
                if (d.Patch != null) using (var pb = new SolidBrush(plv == 1 || plv == 2 ? Theme.LvText(plv) : Theme.Sub)) Draw.Str(g, d.Patch[2], Draw.fSmall, pb, new RectangleF(tx, ty, tw, 2 * Draw.fSmall.GetHeight(g) + 1), two);
                ty += 2 * Draw.fSmall.GetHeight(g) + 10 * S;
                Draw.Str(g, L.T("Apps with attacked flaws"), Draw.fBodyB, sub, tx, ty); ty += 24 * S;
                var badApps = d.Apps.Where(o => o[0] == "2" || o[0] == "1").Take(2).ToList();
                foreach (var o in badApps)
                {
                    int alv = int.Parse(o[0], CultureInfo.InvariantCulture); Draw.LvDot(g, alv, tx, ty + 5 * S, 8 * S, 8 * S);
                    Draw.Str(g, o[1], Draw.fSmall, ink, new RectangleF(tx + 16 * S, ty, tw - 16 * S, 18 * S), nowrap); ty += 20 * S;
                }
                var none = d.Apps.FirstOrDefault(o => o[1] == "Apps with attacked flaws");
                bool unlisted = none != null && none[0] == "3" && none[2] == "couldn't list the installed apps";
                if (d.Waiting) Draw.Str(g, L.T("Checking..."), Draw.fSmall, muted, tx, ty);   /* never "None found" before the list is in */
                else if (badApps.Count == 0 && unlisted) { Draw.LvDot(g, 3, tx, ty + 5 * S, 8 * S, 8 * S); Draw.Str(g, L.T("Couldn't list the installed apps"), Draw.fSmall, ink, tx + 16 * S, ty); }
                else if (badApps.Count == 0 && none != null && none[0] == "3")
                {
                    // 2 Dec: this link opened Settings' first page and left you to find the switch - it opens the setting itself now
                    string on = L.T("Turn on Security lists to check your apps") + " ›"; var os2 = g.MeasureString(on, Draw.fSmall); var orr = new RectangleF(tx, ty, Math.Min(tw, os2.Width), 18 * S);
                    using (var lb = new SolidBrush(Theme.BlueText)) Draw.Str(g, on, Draw.fSmall, lb, orr, nowrap);
                    if (!Policy.NoOnline) Act(secCanvas, orr, delegate { OpenSettingsAt("Privacy & online lookups"); }, L.T("Turn on Security lists to check your apps"));
                }
                else if (badApps.Count == 0) { Draw.LvDot(g, 0, tx, ty + 5 * S, 8 * S, 8 * S); Draw.Str(g, L.T("None found"), Draw.fSmall, ink, tx + 16 * S, ty); }
                return Math.Max(b1.Bottom, Math.Max(b2.Bottom, b3.Bottom)) + 14 * S;
            }
        }
    }
}
