// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // QA round (29 Nov), i18n: the checks for the translation fixes
    static partial class SelfTest
    {
        static partial void I18nTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("i18n QA: every table formats its {0} lines, names every view, and the verdicts speak the language", () =>
            {
                var bad = new List<string>();
                foreach (var lc in new[] { "fr", "es", "ar", "bn", "zh" })
                {
                    var tb = L.Parse(Knowledge.RawText("lang-" + lc));
                    foreach (var kv in tb)
                    {
                        // a line used with string.Format: a stray brace or a lost {1} in a translation would throw (or drop a number) on screen
                        var ph = System.Text.RegularExpressions.Regex.Matches(kv.Key, @"\{(\d)(?:[,:][^}]*)?\}").Cast<System.Text.RegularExpressions.Match>().Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
                        if (ph.Count == 0) continue;
                        var args = Enumerable.Range(0, ph.Max() + 1).Select(i => (object)("#" + i + "#")).ToArray();
                        try { string s = string.Format(CultureInfo.InvariantCulture, kv.Value, args); foreach (int i in ph.Distinct()) if (s.IndexOf("#" + i + "#", StringComparison.Ordinal) < 0) bad.Add(lc + ": {" + i + "} lost in " + kv.Value); }
                        catch (FormatException) { bad.Add(lc + ": doesn't format: " + kv.Value); }
                    }
                    // ML-1: the view picker's names and lines are table lines (reached through Views.BuiltIn, so langcheck can't see them)
                    foreach (var v in Views.BuiltIn) for (int i = 1; i <= 2; i++) { string t; if (!tb.TryGetValue(v[i], out t) || t.Trim() == "") bad.Add(lc + ": view text not translated: " + v[i]); }
                    if (lc == "ar") { string sn; if (tb.TryGetValue("Sniff", out sn) && sn == "نتنة") bad.Add("ar: Sniff is 'stinking' again"); }   /* ML-8 */
                }
                // ML-4 / ML-5 / ML-6: the verdicts and a progress line come out in the app's language
                string was = L.Code;
                try
                {
                    L.Use("fr");
                    var c = new UpdateBreak.Change { T = DateTime.Today.AddDays(-6).AddHours(3), What = "KB5046617", Kind = "update" };
                    var f = UpdateBreak.Compare(c, d => new UpdateBreak.DayStat { D = d, Ping = 21, Drops = 0, Minutes = 1440 });
                    if (f.Text.StartsWith("no change after it", StringComparison.Ordinal) || f.Text.IndexOf("21", StringComparison.Ordinal) < 0) bad.Add("update verdict not in French: " + f.Text);
                    var j = PcRecord.Judge(new List<PcRecord.Pt>(), DateTime.Now);
                    if (j.Text.StartsWith("Not enough of a record", StringComparison.Ordinal)) bad.Add("felt-slow verdict not in French");
                    if (string.Format(L.T("Downloading from {0} for {1} s..."), "X", 10).StartsWith("Downloading", StringComparison.Ordinal)) bad.Add("speed test progress line not in French");
                }
                finally { L.Use(was); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad.Take(8)) + (bad.Count > 8 ? " (+" + (bad.Count - 8) + " more)" : ""));
            });
        }
    }
}
