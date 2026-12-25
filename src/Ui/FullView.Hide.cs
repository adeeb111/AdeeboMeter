// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== hiding a problem on Home (Adeeb, 23 Nov: "some PCs are
    // always problematic"). Hiding only quiets Home's card: the status strip and the corner widget always tell the truth.
    //   for today            - back tomorrow, or sooner if it gets worse
    //   while it stays like this - back when it gets about 5 points worse, the level rises, or something new breaks
    //   never for this kind  - Home never leads with this kind again
    // While a problem is hidden, Home's card carries one "Show again" button - the way back for every mode (review 24 Nov).
    sealed partial class FullView
    {
        // the live verdict in a few words, for the pages that would otherwise say "calm", "ready" or "fine" (2 Dec UX fix: the
        // sidebar, Home's weather line, Gamer and Outages said all-quiet while the headline named a problem). "" = calm or still checking.
        string LiveIssue(out int lv)
        {
            var s = snap; lv = 0;
            if (s == null || s.Waiting || s.Level < 1 || s.Level > 2) return "";
            lv = s.Level; string h = (s.Headline ?? "").Trim();
            /* review r3: the Chinese, Bengali and Arabic stops too - and Chinese says a lot in few characters, so a short first part counts */
            int min = h.Any(c => c >= 0x3000 && c <= 0x9FFF) ? 2 : 8;
            foreach (var cut in new[] { " - ", ". ", "; ", " (", ", ", ": ", "\u3002", "\uFF0C", "\uFF08", "\uFF1B", "\uFF1A", "\u0964", "\u060C ", "\u061B " }) { int i = h.IndexOf(cut, StringComparison.Ordinal); if (i > min) h = h.Substring(0, i); }
            h = h.TrimEnd('.', ' ', '\u3002', '\u0964');
            return h == "" ? L.T("Problem - see What's wrong?") : Draw.Trunc(h, 44);
        }
        // the problem Home leads with, as a kind and the number that measures it (NaN when there's no single number)
        internal static string ProblemKind(Snap s, out double val)
        {
            val = double.NaN;
            if (s == null || s.Level < 1 || s.Level > 2) return null;
            bool netOk = true; for (int i = 1; i < s.Path.Length; i++) if (s.Path[i] == 1 || s.Path[i] == 2) netOk = false;
            if (s.Path.Length > 0 && (s.Path[0] == 1 || s.Path[0] == 2) && netOk)
            {
                /* 22 Dec: the judge's own finding - "never show processor warnings" was offered for a full drive */
                var pf = s.Sit == null ? null : s.Sit.Worst(Situation.Part.Pc);
                if (pf != null) switch (pf.K)
                {
                    case Situation.Kind.Space: return "pc.space";   /* no number: it comes back when the level rises */
                    case Situation.Kind.Disk: val = pf.Pct; return "pc.disk"; case Situation.Kind.Driver: val = pf.Pct; return "pc.driver";
                    case Situation.Kind.Held: return "pc.held"; case Situation.Kind.Graphics: val = pf.Pct; return "pc.gpu";
                }
                bool mem = !double.IsNaN(s.Mem) && s.Mem >= 85 && (double.IsNaN(s.Cpu) || s.Mem - 85 >= s.Cpu - 85);
                val = mem ? s.Mem : s.Cpu; return mem ? "pc.mem" : "pc.cpu";
            }
            for (int i = 1; i < s.Path.Length; i++) if (s.Path[i] == 1 || s.Path[i] == 2)
            {
                /* 19 Dec (T16-3): each network kind carries its own number, so "comes back if it gets worse" can come true */
                val = i == 1 ? s.GwSteady : i == 2 ? s.PingSteady : i == 3 ? s.DnsSteady : !double.IsNaN(s.LossSteady) && s.LossSteady > 0 ? 1000 + s.LossSteady : s.PingSteady;
                return "net." + i.ToString(CultureInfo.InvariantCulture);
            }
            return "other";
        }
        static string KindName(string kind)
        {
            switch (kind)
            {
                case "pc.mem": return L.T("memory warnings"); case "pc.cpu": return L.T("processor warnings");
                case "pc.space": return L.T("full drive warnings"); case "pc.disk": return L.T("slow disk warnings"); case "pc.driver": return L.T("driver warnings");
                case "pc.held": return L.T("processor speed warnings"); case "pc.gpu": return L.T("graphics card warnings");
                case "net.1": return L.T("router and Wi-Fi warnings"); case "net.2": return L.T("VPN and provider warnings");
                case "net.3": return L.T("DNS warnings"); case "net.4": return L.T("internet warnings");
                default: return L.T("this kind of warning");
            }
        }
        /* 19 Dec (T102-2): the path legs that are bad now, as "1234"-style digits - a leg that wasn't bad when the warning was hidden brings it back */
        static string BadLegs(Snap s) { var sb = new System.Text.StringBuilder(); if (s != null && s.Path != null) for (int i = 0; i < s.Path.Length; i++) if (s.Path[i] == 1 || s.Path[i] == 2) sb.Append((char)('0' + i)); return sb.ToString(); }
        // is Home's lead problem hidden right now?
        static bool ProblemHidden(Snap s)
        {
            double v; string k = ProblemKind(s, out v); if (k == null) return false;
            if (("," + (Cfg.HideNever ?? "") + ",").Contains("," + k + ",")) return true;
            /* 19 Dec (T103-7): one hide per kind (";" between them) - hiding a second warning never brings back the first */
            var entry = (Cfg.HideProblem ?? "").Split(';').FirstOrDefault(e => e.StartsWith(k + "|", StringComparison.Ordinal)); if (entry == null) return false;
            var p = entry.Split('|'); if (p.Length < 5 || p[0] != k) return false;
            int lv; double was; int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv);
            if (s.Level > lv) return false;
            if (double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out was) && !double.IsNaN(v) && (k.StartsWith("pc.", StringComparison.Ordinal) ? v > was + 5 : v > was * 1.5 + 5)) return false;   /* ms: half as slow again (and 5 ms) is worse */
            if (p[1] == "day" && p[4] != DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)) return false;
            if (p.Length >= 6 && BadLegs(s).Any(ch => p[5].IndexOf(ch) < 0)) return false;   /* something new broke */
            return true;
        }
        bool pcHidden { get { double v; var k = ProblemKind(snap, out v); return k != null && k.StartsWith("pc.", StringComparison.Ordinal) && ProblemHidden(snap); } }
        void HideProblemFor(string mode)
        {
            double v; string k = ProblemKind(snap, out v); if (k == null) return;
            if (mode == "never") Cfg.HideNever = string.Join(",", (Cfg.HideNever ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Concat(new[] { k }).Distinct());
            else Cfg.HideProblem = string.Join(";", (Cfg.HideProblem ?? "").Split(';').Where(e => e != "" && !e.StartsWith(k + "|", StringComparison.Ordinal)).Concat(new[] { k + "|" + mode + "|" + (double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture)) + "|" + snap.Level.ToString(CultureInfo.InvariantCulture) + "|" + DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "|" + BadLegs(snap) }).Where(e => { var f = e.Split('|'); return f.Length < 5 || f[1] != "day" || f[4] == DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture); }));   /* T102-2: which legs were bad when hidden; yesterday's day-hides dropped */
            Cfg.Save(); if (overviewCanvas != null) overviewCanvas.Invalidate();
        }
        void UnhideProblem()
        {
            double v; string k = ProblemKind(snap, out v);
            Cfg.HideProblem = k == null ? "" : string.Join(";", (Cfg.HideProblem ?? "").Split(';').Where(e => e != "" && !e.StartsWith(k + "|", StringComparison.Ordinal))); if (k != null) Cfg.HideNever = string.Join(",", (Cfg.HideNever ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Where(z => z != k));
            Cfg.Save(); if (overviewCanvas != null) overviewCanvas.Invalidate();
        }
        // the buttons on Home's card when it leads with a problem: Hide ▾ · See what's running (a PC problem) · Investigate.
        // measure = true only works out the width; returns the width used, right-aligned at "right"
        float PaintVerdictActs(Graphics g, float right, float y, bool measure)
        {
            double v; string k = ProblemKind(snap, out v); bool pc = k != null && k.StartsWith("pc.", StringComparison.Ordinal);
            var items = new System.Collections.Generic.List<Tuple<string, int>>();
            if (ProblemHidden(snap)) items.Add(Tuple.Create(L.T("Show again"), 3));   /* the way back from every Hide, "never" included */
            else
            {
                items.Add(Tuple.Create(L.T("Hide") + "  ▾", 0));
                if (pc) items.Add(Tuple.Create(L.T("See what's running"), 1));
                if (snap.Flow != "" || pc) items.Add(Tuple.Create(L.T("Investigate"), 2));
            }
            if (k == null) { items.Clear(); items.Add(Tuple.Create(L.T("Full checkup"), 4)); }   /* 25 Dec: nothing wrong - the tile offers the look at everything */
            float x = right, h = 34 * Draw.S, total = 0;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var it = items[i]; float tw = g.MeasureString(it.Item1, Draw.fBtn).Width + 26 * Draw.S; x -= tw; total += tw + (i > 0 ? 8 * Draw.S : 0);
                if (!measure)
                {
                    var r = new RectangleF(x, y, tw, h); bool prim = it.Item2 == 2 || it.Item2 == 4;
                    Theme.Fill(g, r, h / 2, prim ? OvInk : Kit.Mix(OvPlate, OvInk, 0.18f)); if (Theme.HighContrast) Theme.Stroke(g, r, h / 2, Theme.Line, 1);   /* on the blue plate: white for the main one */
                    using (var b = new SolidBrush(prim ? OvPlate : OvInk)) g.DrawString(it.Item1, Draw.fBtn, b, r.X + 13 * Draw.S, r.Y + (h - Draw.fBtn.GetHeight(g)) / 2);
                    int kind = it.Item2; var rr = r;
                    ActNamed(overviewCanvas, r, delegate
                    {
                        if (kind == 0) ShowHideMenu(overviewCanvas, new Point((int)rr.X, (int)(rr.Bottom + 4 * Draw.S) + overviewCanvas.AutoScrollPosition.Y));
                        else if (kind == 1) { tab = "procs"; ShowTab(); }
                        else if (kind == 3) UnhideProblem(); else if (kind == 4) StartCheckup();
                        else { string fl = snap.Flow; tab = "guide"; ShowTab(); if (fl != "") StartGuide(fl, false); }
                    }, it.Item1.Replace("  ▾", ""));
                }
                x -= 8 * Draw.S;
            }
            return total;
        }
        void ShowHideMenu(Control on, Point at)
        {
            double v; string k = ProblemKind(snap, out v); if (k == null) return;
            var m = Menus.Make();
            Menus.Add(m, L.T("Hide for today"), L.T("Comes back tomorrow, or sooner if it gets worse"), delegate { HideProblemFor("day"); });
            Menus.Add(m, L.T("Hide while it stays like this"), L.T("Comes back if it gets worse or something new breaks"), delegate { HideProblemFor("while"); });
            m.Items.Add(new ToolStripSeparator());
            Menus.Add(m, L.T("Never show") + " " + KindName(k) + " " + L.T("here"), L.T("The widget still shows it. Show again undoes this."), delegate { HideProblemFor("never"); });
            m.Closed += delegate { try { if (!IsDisposed) BeginInvoke((Action)m.Dispose); else m.Dispose(); } catch (InvalidOperationException) { m.Dispose(); } };   /* review 1.1.6 U1 #11 */ m.Show(on, at);
        }
    }
}
