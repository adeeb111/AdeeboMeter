// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // The 1.1.9 review of the Terminal and Flow: what real bash and the GNU tools answer (checked against them), and a flow's clock.
    static partial class SelfTest
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr h, out long made, out long ended, out long kernel, out long user);
        static long R119Cpu() { long a, b, k, u; GetThreadTimes(GetCurrentThread(), out a, out b, out k, out u); return k + u; }
        static partial void R119ShellTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("shell r119: the commands answer what bash and the GNU tools do", () =>
            {
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                string dir = Path.Combine(Program.DataDir, "selftest-r119"); var bad = new List<string>(); int ex;
                try
                {
                    Directory.CreateDirectory(Path.Combine(dir, "sub")); File.WriteAllText(Path.Combine(dir, "a.log"), "one\n"); File.WriteAllText(Path.Combine(dir, "b.txt"), "two\n"); File.WriteAllText(Path.Combine(dir, "sub", "c.log"), "");
                    fv.TestShellReset();
                    foreach (var p in new[]
                    {
                        /* sort: every key, character offsets, -o */
                        new[] { @"printf 'b 2\na 10\na 9\n' | sort -k1,1 -k2,2n", "a 9\na 10\nb 2" }, new[] { @"printf 'x9a\nx1b\n' | sort -k1.3", "x9a\nx1b" }, new[] { @"printf 'a:1\nb:3\nc:2\n' | sort --field-separator=: --key=2nr", "b:3\nc:2\na:1" },
                        new[] { @"printf '1e3\n20\n' | sort -g", "20\n1e3" }, new[] { @"printf 'b\na\n' > s.txt; sort -o s.txt s.txt; cat s.txt", "a\nb" }, new[] { "echo x | sort --nope 2>/dev/null; echo $?", "2" }, new[] { @"printf 'a,2,z\nb,1,z\n' | sort -t, -k2,2", "b,1,z\na,2,z" },
                        /* find: ! -o ( ) -mindepth, several starts; never an option passed over */
                        new[] { "find . ! -name '*.log' -type f | sort", "./b.txt\n./s.txt" }, new[] { @"find . \( -name '*.txt' -o -name c.log \) -type f | sort", "./b.txt\n./s.txt\n./sub/c.log" }, new[] { "find . -mindepth 2", "./sub/c.log" }, new[] { "find sub b.txt -type f", "sub/c.log\nb.txt" },
                        new[] { "find . -path ./sub -prune -o -name '*.log' -print", "./a.log" }, new[] { "find . -name '*.log' -delete 2>/dev/null; echo $?; ls a.log", "1\na.log" }, new[] { @"find . -name a.log -exec echo got {} \;", "got ./a.log" },
                        /* patterns */
                        new[] { "echo 'US$5 a^b' | grep -o 'US$5'", "US$5" }, new[] { "echo 'cat concat' | grep -o '\\<cat'", "cat" }, new[] { "echo 'a b' | sed 's/[[:space:]]/_/g'", "a_b" }, new[] { @"printf 'a1\nb\n' | sed -n '/[[:digit:]]/p'", "a1" }, new[] { @"echo 'a\b' | grep -c '[\]'", "1" }, new[] { "echo '*x' | grep -c '*x'", "1" },
                        new[] { "seq 3 | sed '2!d'", "2" }, new[] { "echo ooo | sed 's/o/x/2g'", "oxx" }, new[] { "expr 42abc : '[[:digit:]]*'", "2" },
                        new[] { "echo a,b,c | cut -d, --complement -f2", "a,c" }, new[] { "echo a,b | cut -d, -f1,2 --output-delimiter=:", "a:b" }, new[] { "echo a | cut -f x 2>/dev/null; echo $?", "2" }, new[] { @"echo a:b | tr ':' '\012'", "a\nb" }, new[] { "seq 2 | xargs -P 4 -n 1 echo n", "n 1\nn 2" },
                        new[] { "seq 6 | paste - - -", "1\t2\t3\n4\t5\t6" }, new[] { "echo a-b | tr -- - _", "a_b" }, new[] { "IFS=,; for x in $(echo a,b); do echo $x; done", "a\nb" },
                        new[] { "ls sub/*.log a.log b.txt; ls a.log sub | head -2", "sub/c.log\na.log\nb.txt\na.log\n/data/selftest-r119/sub:" },
                        /* diff */
                        new[] { @"printf 'a\nb\n' > d1; printf 'a\nc\n' > d2; diff -u d1 d2 | tail -n +3", "@@ -1,2 +1,2 @@\n a\n-b\n+c" }, new[] { "seq 5000 > d1; seq 5000 | sed 's/^2500$/x/' > d2; diff d1 d2", "2500c2500\n< 2500\n---\n> x" },
                        /* sums and escapes */
                        new[] { "echo '1.50+1; .5+.25; 1.5*1.5; scale=2; 6/2; sqrt(4); 7%3' | bc", "2.50\n.75\n2.2\n3.00\n2.00\n.01" }, new[] { "echo 'obase=16; 255' | bc 2>/dev/null | head -1; echo $((  (-1)**65 )) $((3**5)) $(( (1<<63) / -1 ))", "255\n-1 243 -9223372036854775808" },
                        new[] { @"echo -e '\x41\0102\u0043'", "ABC" }, new[] { @"echo -e 'a\cb'; echo z", "az" }, new[] { @"echo $'a\tb' | tr '\t' _", "a_b" }, new[] { "printf '%d %d %d\\n' 0x1F 010 \"'a\"", "31 8 97" }, new[] { "printf -v v '%03d' 7; echo $v", "007" },
                        new[] { @"awk 'BEGIN { printf ""\x41\102"" }'", "AB" }, new[] { "echo a | awk -f p.awk 2>/dev/null; echo $?", "2" },
                        /* the language */
                        new[] { "if ! false; then echo y; else echo n; fi; ! true; echo $?", "y\n1" }, new[] { "IFS=, read a b <<< 'x,y,z'; echo \"$a|$b\"", "x|y,z" }, new[] { @"printf '  k: v\n' | while IFS= read -r l; do echo ""[$l]""; done", "[  k: v]" }, new[] { @"printf '1\n2\n3' | { read a; read b; cat; echo "" $a $b""; }", "3 1 2" },
                        new[] { "set -e 2>/dev/null; echo $?", "2" }, new[] { "(( x = 3 ))", null }, new[] { "cat /dev/null; echo $?; wc -l < /dev/null", "0\n0" }, new[] { @"printf 'a\tb\r\n' | cat -A", "a^Ib^M$" }, new[] { "echo q > -- 2>/dev/null; touch ./-x; rm -f -- -x; ls | grep -c '^-x'", "0" },
                        new[] { "cp a.log nowhere/ 2>/dev/null; echo $?; ls nowhere 2>/dev/null | wc -l", "1\n0" }, new[] { "touch r1 r2; rm -f r1 sub r2 2>/dev/null; echo $?; ls | grep -c '^r'", "1\n0" }, new[] { "date -d 2024-12-31 '+%G-%V'", "2025-01" }
                    })
                    {
                        string o = fv.TestShell("cd /data/selftest-r119; " + p[0], out ex).Trim('\n');
                        if (p[1] != null && o != p[1]) bad.Add(p[0] + " -> " + o.Replace("\n", "|"));
                        if (p[1] == null && ex != 2) bad.Add(p[0] + " -> " + o.Replace("\n", "|"));
                    }
                    /* am: --json anywhere, the two newest questions in am help, the catalogue and Tab's list - and no way round the flow check */
                    foreach (var q in new[] { "am capabilities --json", "am --json capabilities", "am what_happened --json" }) { string o = fv.TestShell(q, out ex).Trim(); if (ex != 0 || !(Json.Parse(o) is Dictionary<string, object>)) bad.Add(q + " -> " + ex + " " + o.Substring(0, Math.Min(80, o.Length))); }
                    string help = fv.TestShell("am help", out ex), cat = fv.TestShell("am help --json", out ex); if (Json.Parse(cat.Trim()) == null) bad.Add("am help --json isn't JSON");
                    foreach (var q in new[] { "capabilities", "what_happened" }) if (!help.Contains("  " + q) || !cat.Contains("\"am " + q + "\"") || !Memory.Tools.Contains(q)) bad.Add(q + " isn't listed");
                    if (fv.TestFlowBlocked("am --json flow_run name=x") == null) bad.Add("am --json flow_run passed the flow check");
                    /* one plain command in the background really runs (it ended at once and did nothing), and 64 at a time is the most */
                    { string o = fv.TestShell("cd /data/selftest-r119; echo hi > bg.txt & wait; cat bg.txt", out ex); if (!o.EndsWith("hi\n", StringComparison.Ordinal)) bad.Add("cmd &: " + o); }
                    { string o = fv.TestShell("i=0; while [ $i -lt 70 ]; do sleep 3 & i=$((i+1)); done; wait", out ex); if (o.Split('\n').Count(y => y.Contains("] started")) != 64) bad.Add("background jobs: " + o.Split('\n').Count(y => y.Contains("] started"))); }
                    /* read takes a line without copying all that follows: judged by this thread's own processor time and how it grows, never by the clock
                       (8 times the lines took 53 times as long while the rest was copied for each command; now about 8) */
                    if (fv.TestShell("seq 3000 | { while read x; do n=$x; done; echo $n; }", out ex).Trim() != "3000") bad.Add("read loop's last line");
                    Func<int, double> cost = n =>
                    {
                        double best = double.MaxValue;
                        for (int k = 0; k < 3; k++) { long c0 = R119Cpu(); fv.TestShell("seq " + n + " > rl; while read x; do n=$x; done < rl", out ex); best = Math.Min(best, (R119Cpu() - c0) / 10000.0); }
                        return best;
                    };
                    cost(500); double few = cost(4000), many = cost(32000); if (many > 16 * Math.Max(few, 50)) bad.Add("read loop: 4,000 lines " + few.ToString("0", CultureInfo.InvariantCulture) + " ms of processor time, 32,000 lines " + many.ToString("0", CultureInfo.InvariantCulture) + " ms");
                }
                finally { fv.TestShellReset(); fv.Close(); fv.Dispose(); Application.DoEvents(); try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("flow r119: the clock going back doesn't hold a flow, and a file with a space in its name opens", () =>
            {
                string dir = Path.Combine(Program.DataDir, "selftest-r119f"); string dw = Flows.DirOverride; bool tw = Flows.Testing; Directory.CreateDirectory(dir); var bad = new List<string>();
                try
                {
                    Flows.Testing = true; Flows.DirOverride = dir; Flows.ResetForTest();
                    File.WriteAllText(Path.Combine(dir, "my flow.sh"), "echo hi\n"); Flows.Meta m; string why; string body = Flows.Read("my flow", out m, out why); if (body == null || !body.Contains("echo hi")) bad.Add("my flow.sh: " + why);
                    if (Path.GetDirectoryName(Flows.FileOf("..\\x")) != dir) bad.Add("a name left the folder");
                    var f = new Flows.Info { Name = "every", T = Flows.Trig.Parse("every 10 min") }; f.M.When = "every 10 min"; var l = new List<Flows.Info> { f };
                    Flows.Ran("every", 0, "");   /* its last run is now, on the real clock - years or hours ahead of the pretended one */
                    var past = DateTime.Now.AddHours(-1); if (Flows.Due(l, past, new Flows.Sig()).Count != 0) bad.Add("ran at once");
                    if (Flows.Due(l, past.AddMinutes(11), new Flows.Sig()).Count != 1) bad.Add("still waiting for the old time");
                }
                finally { Flows.DirOverride = dw; Flows.ResetForTest(); Flows.Testing = tw; try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
