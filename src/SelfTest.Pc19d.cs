// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 19 Dec PC review fixes - Home, Wi-Fi page, Settings/Markets text, website
    static partial class SelfTest
    {
        static partial void Pc19dTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("pc19: Home's headline never says \"nothing to fix\" over an amber or red PC line or a filling drive", () =>
            {
                var bad = new List<string>();
                string quiet = Voice.P("All quiet. Nothing to fix - go get coffee.", "All quiet.");
                if (FullView.HomeHead(quiet, 0, 2, false) == quiet) bad.Add("red PC line kept all quiet");
                if (FullView.HomeHead(quiet, 0, 1, false) == quiet) bad.Add("amber PC line kept all quiet");
                if (FullView.HomeHead(quiet, 0, 0, true) == quiet) bad.Add("a nearly full drive kept all quiet");
                if (FullView.HomeHead(quiet, 0, 0, false) != quiet) bad.Add("a quiet PC lost all quiet");
                if (FullView.HomeHead(quiet, 0, 3, false) != quiet) bad.Add("a PC never checked isn't a problem");
                if (FullView.HomeHead("The network is a little slow or losing replies. Your PC looks fine.", 1, 2, true) != "The network is a little slow or losing replies. Your PC looks fine.") bad.Add("a network problem's headline replaced");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Home's disk line forecasts no further than My storage (five years)", () =>
            {
                var bad = new List<string>();
                if (FullView.HomeDiskForecast(1000) != "") bad.Add("230 months forecast");
                if (FullView.HomeDiskForecast(261) != "") bad.Add("past 260 weeks");
                if (FullView.HomeDiskForecast(double.NaN) != "") bad.Add("NaN");
                if (FullView.HomeDiskForecast(100) == "" || FullView.HomeDiskForecast(3) == "") bad.Add("a near forecast dropped");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Wi-Fi page judges jitter from 10 router answers or more, never 3", () =>
            {
                var bad = new List<string>();
                if (LinkInfo.JitterJudged(40, 3)) bad.Add("3 pings judged");
                if (LinkInfo.JitterJudged(40, 9)) bad.Add("9 pings judged");
                if (!LinkInfo.JitterJudged(40, 10)) bad.Add("10 pings not judged");
                if (LinkInfo.JitterJudged(double.NaN, 30)) bad.Add("no jitter judged");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Wi-Fi page judges loss from 10 pings sent - none answered is still said", () =>
            {
                var bad = new List<string>();
                if (LinkInfo.LossJudged(3, 2)) bad.Add("1 lost of 3 judged");
                if (!LinkInfo.LossJudged(10, 9)) bad.Add("10 sent not judged");
                if (!LinkInfo.LossJudged(3, 0)) bad.Add("a silent router not said");
                if (LinkInfo.LossJudged(0, 0)) bad.Add("nothing sent judged");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Start with Windows says which copy keeps the entry", () =>
            {
                var bad = new List<string>();
                if (FullView.StartOwnerText("") != "" || FullView.StartOwnerText(null) != "") bad.Add("nobody said something");
                if (FullView.StartOwnerText("a newer copy (1.1.9.0) starts with Windows").IndexOf("1.1.9.0", StringComparison.Ordinal) < 0) bad.Add("the newer copy's version lost");
                if (FullView.StartOwnerText("the installed copy (same version) starts with Windows") == "") bad.Add("installed copy");
                if (FullView.StartOwnerText("this copy's version is unknown") == "") bad.Add("unknown version");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Easy to read is drawn and measured without grid-fitting; Barlow and Segoe UI keep ClearType", () =>
            {
                var bad = new List<string>(); string f0 = Draw.UiFam, s0 = Draw.UiSemi;
                try
                {
                    Draw.UiFam = Draw.ReadingName; Draw.UiSemi = Draw.ReadingName;
                    if (Draw.WindowText != System.Drawing.Text.TextRenderingHint.AntiAlias) bad.Add("reading face grid-fitted");
                    Draw.UiFam = "Barlow SemiBold"; Draw.UiSemi = "Barlow SemiBold";
                    if (Draw.WindowText != System.Drawing.Text.TextRenderingHint.ClearTypeGridFit) bad.Add("Barlow changed");
                    Draw.UiFam = "Segoe UI"; Draw.UiSemi = "Segoe UI";
                    if (Draw.WindowText != System.Drawing.Text.TextRenderingHint.ClearTypeGridFit) bad.Add("Segoe UI changed");
                }
                finally { Draw.UiFam = f0; Draw.UiSemi = s0; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: Day's numbers off - no currency request, whoever asks", () =>
            {
                var bad = new List<string>(); bool was = Cfg.TradeFx;
                try
                {
                    Cfg.TradeFx = false; if (MarketData.FxOnline) bad.Add("off still fetches");
                    Cfg.TradeFx = true; if (MarketData.FxOnline == Policy.NoOnline) bad.Add("on doesn't follow the IT policy");
                }
                finally { Cfg.TradeFx = was; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
