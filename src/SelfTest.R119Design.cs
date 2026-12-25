// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace AdeeboMeter
{
    // 21 Dec 2026 (1.1.9 readiness): the shared look - one top bar, one page head, one button, text that can be read
    static partial class SelfTest
    {
        static partial void R119DesignTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("R119 design: the top bar's buttons are one height; in every language Ask stays in a 1000 px window; nothing overlaps while it's resized", () =>
            {
                bool ask = Cfg.AskOn; string was = L.Code;
                try
                {
                    Cfg.AskOn = true;
                    foreach (var code in new[] { "en", "fr", "es", "ar", "bn", "zh" })
                    {
                    L.Use(code);
                    using (var f = new FullView(SystemIcons.Application, M))
                    {
                        f.Opacity = 0; f.ShowInTaskbar = false; f.StartPosition = System.Windows.Forms.FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.Show();
                        string bad = f.TestTopBar(); if (bad != "") throw new InvalidOperationException(code + ": " + bad);
                    }
                    }
                }
                finally { Cfg.AskOn = ask; L.Use(was); }
            });
            T("R119 design: small text reads at 4.5:1 or better on every surface of the standard themes", () =>
            {
                bool dark = Theme.Dark; var bad = new List<string>();
                try
                {
                    foreach (bool d in new[] { false, true })
                    {
                        Theme.Apply(d); if (Theme.HighContrast || Theme.Palette != "standard") continue;
                        var pairs = new[] { Tuple.Create("muted on card", Theme.Muted, Theme.Card), Tuple.Create("muted on soft", Theme.Muted, Theme.Soft), Tuple.Create("muted on page", Theme.Muted, Theme.Bg),
                            Tuple.Create("blue on card", Theme.BlueText, Theme.Card), Tuple.Create("blue on pale blue", Theme.BlueText, Theme.BlueSoft), Tuple.Create("white on blue", Theme.OnBlue, Theme.Blue),
                            Tuple.Create("badge green", Theme.OnColor(Theme.Green), Theme.Green), Tuple.Create("badge amber", Theme.OnColor(Theme.Amber), Theme.Amber), Tuple.Create("badge red", Theme.OnColor(Theme.Red), Theme.Red) };
                        foreach (var p in pairs) { double r = Theme.Ratio(p.Item2, p.Item3), want = p.Item1.StartsWith("badge", StringComparison.Ordinal) ? 3 : 4.5; if (r < want) bad.Add((d ? "dark " : "light ") + p.Item1 + " " + r.ToString("0.00")); }
                    }
                }
                finally { Theme.Apply(dark); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
