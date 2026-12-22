using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1.1.9: the wording pass (22 Dec) - advice that fits whose network it is, and no blame the numbers don't carry
    static partial class SelfTest
    {
        static partial void R119WordingTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            T("r119 wording: a company's network says tell whoever runs it, a home one says restart", () =>
            {
                var bad = new List<string>(); string was = L.Code;
                if (!Whose.Judge("Domain", "", "", true) || !Whose.Judge("", "corp.example.com", "corp.example.com", false) || !Whose.Judge("", "corp.example.com", "paris.corp.example.com", false)) bad.Add("a company network not seen");
                if (Whose.Judge("Public", "", "", false) || Whose.Judge("Private", "", "home", false) || Whose.Judge("", "corp.example.com", "home", false) || Whose.Judge("", "corp.example.com", "corp.example.com", true) || Whose.Judge("", "corp.example.com", "", false) || Whose.Judge("", "", "", false)) bad.Add("a home network taken for a company's");
                try
                {
                    L.Use("en");
                    foreach (var lv in new[] { new[] { 0, 0, 2, 2, 2, 3 }, new[] { 0, 1, 2, 2, 2, 3 }, new[] { 0, 0, 0, 2, 0, 0 } }) foreach (var others in new[] { false, true })
                    {
                        var b = new BreakResult { Others = others }; Array.Copy(lv, b.Lv, 6); BreakCheck.Verdict(b, false);
                        if (b.Why.Contains("whoever runs") != others || b.Why.IndexOf("estart the", StringComparison.Ordinal) >= 0 == others) bad.Add(string.Join("", lv) + " " + others + ": " + b.Why);
                    }
                    var r = new GuideRun(); r.Conclude(2, "Your router is slow to answer (90 ms), even over a cable. Restart the router, or check what else on the network is busy.");
                    r.Next.AddRange(new[] { "Move closer, or turn Wi-Fi off and on.", "Restart the router if nothing else on this network works either.", "If it lasts, restart the modem; then call your provider with the times shown here.", "Update the Wi-Fi driver, then restart the router." });
                    Whose.Advice(r); if (r.Finding.Contains("Restart") || !r.Finding.EndsWith(Whose.Tell, StringComparison.Ordinal) || r.Next.Count != 2 || r.Next.Any(n => n.Contains("restart"))) bad.Add("steps: " + r.Finding + " / " + string.Join(" | ", r.Next));
                    r = new GuideRun(); r.Conclude(2, "x"); r.Next.AddRange(new[] { "Restart the router.", "Restart the modem.", "Open Your Wi-Fi." }); Whose.Advice(r); if (r.Next.Count != 2 || r.Next[0] != Whose.Tell) bad.Add("said once: " + string.Join(" | ", r.Next));
                }
                finally { L.Use(was); }
                end(bad);
            });
            T("r119 wording: History shows the kept network line as router, old lines too", () =>
            {
                string was = L.Code; L.Use("en");
                try
                {
                    string a = FullView.EventShown("On Wi-Fi, gateway 10.0.0.1"), b = FullView.EventShown("On Ethernet (Dock), router 10.0.0.1, VPN up"), c = "Your router got slow: 90 ms", d = "On your PC: something else, gateway x";
                    if (a != "Connected by Wi-Fi, router 10.0.0.1" || b != "Connected by Ethernet (Dock), router 10.0.0.1 · VPN on") throw new InvalidOperationException(a + " | " + b);
                    if (FullView.EventShown(c) != c || FullView.EventShown(d) != d) throw new InvalidOperationException("another line was changed: " + FullView.EventShown(c) + " | " + FullView.EventShown(d));
                }
                finally { L.Use(was); }
            });
        }
    }
}
