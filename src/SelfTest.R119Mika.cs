using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 1.1.9: what a bored 15-year-old got the app to say (Mika, 22 Dec) - one check per kind of fix
    static partial class SelfTest
    {
        static partial void R119MikaTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            T("r119 mika: a failed or stopped run never gets a success picture", () =>
            {
                var bad = new List<string>();
                using (var v = new FullView(SystemIcons.Application, M)) bad.AddRange(v.MikaPictures());
                end(bad);
            });
            T("r119 mika: a flow with nothing to run says so", () =>
            {
                var bad = new List<string>(); string name = "mika-empty-test"; string f = Flows.FileOf(name);
                try
                {
                    Flows.Save(name, new Flows.Meta(), "# only a note\n");
                    using (var v = new FullView(SystemIcons.Application, M)) { string why = v.FlowStart(name, "test", "", false, null); if (why != L.T("Nothing to run yet - add a step first.")) bad.Add("ran: " + (why ?? "(started)")); if (Flows.IsRunning(name)) bad.Add("left as running"); }
                    Flows.Ran(name, 0, "all fine"); if (Flows.StateOf(name) == null) bad.Add("a run wasn't kept"); Flows.ForgetState(name); if (Flows.StateOf(name) != null) bad.Add("a deleted flow left its last run behind");
                }
                finally { try { System.IO.File.Delete(f); } catch (System.IO.IOException) { } }
                end(bad);
            });
            T("r119 mika: a caption goes to a language and back as the same words", () =>
            {
                var bad = new List<string>(); string was = L.Code;
                try
                {
                    using (var p = new Panel()) using (var b = new Label { Text = "Ask" })
                    {
                        L.Use("en"); p.Controls.Add(b);
                        foreach (var c in new[] { "fr", "ar", "en", "zh", "es", "bn", "en" }) { var back = L.Reverse(); L.Use(c); FullView.Relabel(p, back); if (b.Text != L.T("Ask")) bad.Add(c + ": " + b.Text); }
                    }
                    /* a caption made while French was on has no English kept: the capital one wins */
                    L.Use("fr"); using (var b = new Label { Text = L.T("Ask") }) { var back = L.Reverse(); L.Use("en"); FullView.Relabel(b, back); if (b.Text != "Ask") bad.Add("made in French: " + b.Text); }
                    foreach (var c in new[] { "fr", "es", "ar", "bn", "zh" }) { L.Use(c); if (L.T("Using AdeeboMeter") == "Using AdeeboMeter") bad.Add(c + ": Using AdeeboMeter in English"); }
                }
                finally { L.Use(was); }
                bad.AddRange(FullView.MikaTables()); end(bad);
            });
            T("r119 mika: search - a silly line isn't a dropping line, a worried one gets an answer", () =>
            {
                var bad = new List<string>(); Func<string, string> go = q => { var r = FullView.FixMatch(q); return r == null ? "" : r[1]; };
                foreach (var q in new[] { "DROP TABLE users; never gonna give you up never gonna let you down", "drop table" }) if (go(q) != "") bad.Add(q + " -> " + go(q));
                foreach (var q in new[] { "drops", "it drops", "my internet drops every evening after dinner", "the wifi keeps dropping when i am upstairs", "disconnect" }) if (go(q) != "guide:drops") bad.Add(q + " -> " + go(q));
                foreach (var q in new[] { "is my mum spying on me", "someone is watching me on this laptop", "i got hacked" }) if (go(q) != "secview") bad.Add(q + " -> " + go(q));
                end(bad);
            });
            T("r119 mika: painted text - the time fits its column, emoji never an empty box", () =>
            {
                var bad = new List<string>(); var at = new DateTime(2026, 12, 22, 0, 29, 0); var n = new Notes.N { T = at };
                using (var bmp = new Bitmap(10, 10)) using (var g = Graphics.FromImage(bmp))
                {
                    float need = g.MeasureString(at.ToString(Draw.Loc("HH:mm"), System.Globalization.CultureInfo.CurrentCulture), Draw.fMonoS).Width;
                    if (FullView.NoteTimeW(g, new[] { n }) < need) bad.Add("time column narrower than the time");
                }
                if (Draw.Plain("party \uD83E\uDD84\uD83C\uDFFD.txt") != "party (emoji).txt" || Draw.Plain("caf\u00E9 \u2713") != "caf\u00E9 \u2713") bad.Add("emoji: " + Draw.Plain("party \uD83E\uDD84\uD83C\uDFFD.txt"));
                end(bad);
            });
        }
    }
    sealed partial class FullView
    {
        // every tool picture with a run that failed and one that was stopped: none, or (the file lock) one that says it didn't work
        internal List<string> MikaPictures()
        {
            var bad = new List<string>(); EnsureToolbox(); var h = Handle;
            using (var bmp = new Bitmap(920, 900)) using (var g = Graphics.FromImage(bmp))
                foreach (var id in Pictured.Concat(Pictured3).Concat(Pictured4).Concat(Pictured5).Concat(Pictured6).Concat(Pictured7).Distinct().Where(z => !IsCalc(z) && !VisOwnWords.Contains(z)))
                    foreach (var row in new[] { new[] { "2", "It didn't finish", "couldn't finish: the connection timed out", "", "" }, new[] { "1", "Stopped", "stopped by you before it finished", "", "m" } })
                    {
                        SelectTool(id); var ex = Examples.Get(id); tbRows = new List<string[]> { row }; tbShown = ex == null ? new string[0] : ex.In; tbBusy = false;
                        if (PaintToolVisual(g, 10, 10, 900) > 11) bad.Add(id + " drew a picture for \"" + row[1] + "\"");
                    }
            foreach (var id in new[] { "encrypt", "decrypt" })
                foreach (var ok in new[] { false, true })
                {
                    SelectTool(id); tbShown = new[] { @"C:\x\a.txt", "code" }; tbBusy = false;
                    tbRows = new List<string[]> { ok ? new[] { "0", id == "encrypt" ? "Encrypted" : "Opened", "a.txt.adeebo - saved", "", "" } : new[] { "2", "File", "couldn't read it", "", "" } };
                    /* told apart by the green a success is drawn in */
                    using (var bmp = new Bitmap(920, 300)) using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Theme.Card); PaintToolVisual(g, 10, 10, 900); int green = 0; var gr = Theme.Green;
                        for (int x = 30; x < 900; x += 3) for (int y = 40; y < 220; y += 3) { var p = bmp.GetPixel(x, y); if (Math.Abs(p.R - gr.R) + Math.Abs(p.G - gr.G) + Math.Abs(p.B - gr.B) < 12) green++; }
                        if (ok ? green < 20 : green > 0) bad.Add(id + (ok ? ": a success without its green" : ": a failure drawn in green") + " (" + green + ")");
                    }
                }
            return bad.Take(12).ToList();
        }
        // texts kept for the whole run stay in English: they're translated where they're painted
        internal static List<string> MikaTables()
        {
            var bad = new List<string>(); string was = L.Code;
            try { foreach (var c in new[] { "fr", "en" }) { L.Use(c); foreach (var t in LabViewTiles.SelectMany(z => new[] { z[1], z[2] }).Concat(Symptoms.Select(z => z[1])).Concat(HealthPoints)) if (t.Any(ch => ch > 0x24F) || (c == "fr" && L.T(t) == t && t.Contains(" "))) bad.Add("kept or untranslated: " + t); } }
            finally { L.Use(was); }
            return bad.Take(6).ToList();
        }
    }
}
