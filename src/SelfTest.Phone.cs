using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // The release-candidate check (29 Nov, RC-001..005): the phone app has no C# checks of its own, so this slot holds them.
    static partial class SelfTest
    {
        static partial void PhoneTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("release check: Flow keeps every script's meaning, a stopped ping measured nothing", () =>
            {
                var bad = new List<string>();
                // a script either comes back word for word, or isn't turned into blocks at all
                var same = new[] {
                    "for x in $(seq 1 2); do\n  echo \"$x\"\ndone\n",                                  /* RC-003: another loop variable */
                    "for i in $(seq 1 0); do\n  echo \"a\"\ndone\n",                                    /* RC-004: zero times */
                    "for i in $(seq 1 501); do\n  echo \"a\"\ndone\n",                                  /* RC-004: past the Repeat block's 500 */
                    "if true; then\n  while false; do\n    echo \"a\"\n  done\n  echo \"b\"\nfi\n",       /* RC-005: a while inside an If */
                    "until false; do\n  for s in a b; do\n    echo \"$s\"\n  done\ndone\necho \"end\"\n",  /* a For inside an until */
                    "case $x in\n  a) echo \"a\";;\nesac\nif true; then\n  echo \"c\"\nfi\n",
                    "for s in a b\ndo\n  echo \"$s\"\ndone\n",                                          /* do on its own line */
                    "if a; then\n  echo \"1\"\nelif b; then\n  echo \"2\"\nelse\n  echo \"3\"\nfi\n",
                    "for i in $(seq 1 3); do\n  sleep 1\ndone\n# done\nx=1\n" };
                foreach (var s in same)
                {
                    string back = FullView.FlowScript(FullView.FlowParse(s), 0);
                    // the "shown line by line" note is the only line a script may gain
                    string canon = FullView.FlowCanon(string.Join("\n", back.Split('\n').Where(z => !z.TrimStart().StartsWith("# (", StringComparison.Ordinal))));
                    if (canon != FullView.FlowCanon(s)) bad.Add("changed: " + s.Replace("\n", "\\n") + " -> " + back.Replace("\n", "\\n"));
                }
                // and the ordinary ones still become blocks
                var blocks = FullView.FlowParse("for i in $(seq 1 3); do\n  echo \"a\"\ndone\nif ping 1.1.1.1 3; then\n  echo \"up\"\nfi\n");
                if (blocks.Count != 2 || blocks[0].Kind != "repeat" || blocks[1].Kind != "if") bad.Add("a plain Repeat + If isn't blocks any more: " + string.Join(",", blocks.Select(b => b.Kind)));
                var wl = FullView.FlowParse("if true; then\n  while false; do\n    echo \"a\"\n  done\nfi\n");
                if (wl.Count != 1 || wl[0].Kind != "if" || wl[0].Kids.Count != 3 || wl[0].Kids.Any(k => k.Kind != "cmd")) bad.Add("a while inside an If isn't kept as its lines inside the If");
                // RC-001: stopped before the first ping - nothing measured, never "0 of 0 (0%)"
                var run = new Toolkit.Run(); run.Stop = true;
                var rows = Toolkit.Sustained("127.0.0.1", "50", "200", run);
                if (rows.Any(r => r[1] == "Lost") || !rows.Any(r => r[1] == "Stopped" && r[0] == "1")) bad.Add("stopped ping: " + string.Join(" | ", rows.Select(r => r[0] + " " + r[1] + " " + r[2])));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad.Take(6)));
            });
        }
    }
}
