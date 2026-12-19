// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // QA round (29 Nov), the shell and Flow: the depth caps (a StackOverflowException can't be caught - it ends the app), Flow's
    // elif and its depth cap, the editor's temp name inside the fence, and the small edge fixes. The deep inputs run on a thread with
    // a 1 MB stack - what a background job (&) and parallel get - so a cap that is too high, or missing, shows here.
    static partial class SelfTest
    {
        static partial void ShellTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("shell: a pasted Windows path keeps its backslashes (Adeeb 1 Dec)", () =>
            {
                var w = FullView.LexWords("cd C:\\Users\\me\\Documents\\x.txt"); if (w.Count != 2 || w[1] != "C:/Users/me/Documents/x.txt") throw new InvalidOperationException(string.Join(" | ", w));
                w = FullView.LexWords("ls d:\\"); if (w.Count != 2 || w[1] != "d:/") throw new InvalidOperationException(string.Join(" | ", w));
                w = FullView.LexWords("echo a\\ b \\$x"); if (w.Count != 3 || w[1] != "a b") throw new InvalidOperationException("ordinary escapes changed: " + string.Join(" | ", w));
            });
            T("shell: sort -V / -h order and the scrollback trim keeps its rows (hunters17 speed)", () =>
            {
                if (FullView.VersionCmp("v1.2", "v1.10") >= 0 || FullView.VersionCmp("1.10.0", "1.9.9") <= 0 || FullView.VersionCmp("a2", "a2") != 0) throw new InvalidOperationException("sort -V order");
                if (!(FullView.HumanNum("10K") < FullView.HumanNum("2M") && FullView.HumanNum("2M") < FullView.HumanNum("1G"))) throw new InvalidOperationException("sort -h order");
                using (var f = new System.Drawing.Font(System.Drawing.FontFamily.GenericMonospace, 10f))
                using (var tv = new TermView(f) { Width = 600, Height = 300 })
                {
                    Action paint = () => { using (var bmp = new System.Drawing.Bitmap(600, 300)) tv.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, 600, 300)); };   /* the wrapped-row cache is built on paint: paint before and after the trim */
                    for (int i = 0; i < 9000; i++) { tv.Write("line " + i + "\n", System.Drawing.Color.White); if (i == 8400) paint(); }
                    paint();
                    string all = tv.AllText();
                    if (all.IndexOf("older lines dropped", StringComparison.Ordinal) < 0) throw new InvalidOperationException("no trim note after 9,000 lines");
                    if (all.IndexOf("line 8999", StringComparison.Ordinal) < 0 || all.IndexOf("line 0\n", StringComparison.Ordinal) >= 0) throw new InvalidOperationException("trim kept the wrong lines");
                    for (int i = 0; i < 600; i++) tv.Write("again " + i + "\n", System.Drawing.Color.White);
                    paint(); if (tv.AllText().IndexOf("again 599", StringComparison.Ordinal) < 0) throw new InvalidOperationException("writing after a trim lost lines");
                }
            });
            T("awk: NF and field numbers are capped, %d prints big numbers in full (hunters17 lows)", () =>
            {
                var bad = new List<string>();
                Func<string, string, string> run = (prog, input) => { var a = new ShellAwk(prog, " ", new List<KeyValuePair<string, string>>()); var o = new StringBuilder(); a.Out = x => o.Append(x); a.Cancelled = () => false; try { a.Run(new List<string> { input }); } catch (FormatException e) { return "ERR " + e.Message; } return o.ToString().Trim(); };
                string r = run("{NF=2000000000; print}", "a b"); if (!r.StartsWith("ERR", StringComparison.Ordinal) || r.IndexOf("100,000", StringComparison.Ordinal) < 0) bad.Add("NF=2e9: " + Draw.Trunc(r, 60));
                r = run("{NF=2; print}", "a b c"); if (r != "a b") bad.Add("NF=2: " + r);
                r = run("{x=1e20; print $x}", "a"); if (!r.StartsWith("ERR", StringComparison.Ordinal)) bad.Add("$1e20 wasn't refused: " + r);
                r = run("{printf \"%d\", 1e20}", "a"); if (r != "100000000000000000000") bad.Add("%d 1e20: " + r);
                r = run("{printf \"%d\", -42.7}", "a"); if (r != "-42") bad.Add("%d -42.7: " + r);
                r = run("{print 10000000000000000}", "a"); if (r != "10000000000000000") bad.Add("print 1e16: " + r);
                r = run("{x = \"10\"; y = \"9\"; print (x < y)}", "a"); if (r != "1") bad.Add("string constants via variables compare as strings: " + r);
                r = run("{x = $1; y = $2; print (x < y)}", "10 9"); if (r != "0") bad.Add("fields still compare as numbers: " + r);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // 17 Dec (a 41 MB modem log in Terminal): line-by-line commands read any size, a pasted session keeps its commands,
            // ls -l is Linux's own columns
            T("Terminal: big files stream through cat/sed/cut/uniq/nl, a pasted session keeps only its commands, ls -l is Linux's", () =>
            {
                var bad = new List<string>(); int dr;
                var sess = new List<string> { "user@box:~$ ls -l", "total 8", "-rw-r--r-- 1 me me 120 Dec 17 12:30 a (copy).txt", "user@box:~$ for x in 1 2; do", "> echo $x", "> done", "1", "2", "PS C:\\Users\\me> dir" };
                var k = FullView.TranscriptCommands(sess, out dr);
                if (k == null || k.Count != 3 || k[0] != "ls -l" || k[1] != "for x in 1 2; do\necho $x\ndone" || k[2] != "dir" || dr != 4) bad.Add("session: " + (k == null ? "null" : string.Join(" | ", k)) + " dropped " + dr);
                if (FullView.TranscriptCommands(new List<string> { "cd /data", "grep x f" }, out dr) != null) bad.Add("a plain script was taken for a session");
                if (FullView.TranscriptCommands(new List<string> { "user@box:~$ cd /data", "user@box:/data$ ls" }, out dr) != null) bad.Add("prompts only should stay with CopiedPrompt");
                var hs = new[] { new object[] { 0L, "0" }, new object[] { 1023L, "1023" }, new object[] { 1024L, "1.0K" }, new object[] { 4097L, "4.1K" }, new object[] { 43000000L, "42M" }, new object[] { 10L * 1048576 - 1, "10M" } };
                foreach (var h in hs) { string got = FullView.LsHuman((long)h[0]); if (got != (string)h[1]) bad.Add("ls -h " + h[0] + ": " + got + " not " + h[1]); }
                var now = new DateTime(2026, 12, 17, 12, 0, 0);
                if (FullView.LsWhen(new DateTime(2026, 12, 3, 9, 5, 0), now) != "Dec  3 09:05") bad.Add("ls date recent: " + FullView.LsWhen(new DateTime(2026, 12, 3, 9, 5, 0), now));
                if (FullView.LsWhen(new DateTime(2025, 1, 30, 9, 5, 0), now) != "Jan 30  2025") bad.Add("ls date old: " + FullView.LsWhen(new DateTime(2025, 1, 30, 9, 5, 0), now));
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                long cap0 = FullView.ShReadCap; string bd = Path.Combine(Program.DataDir, "selftest-big"); Directory.CreateDirectory(bd);
                try
                {
                    fv.TestShellReset();
                    var big = new StringBuilder(); for (int i = 1; i <= 400; i++) big.Append("t" + i + " a,b,c\r\n"); big.Append("t400 a,b,c\r\n");
                    File.WriteAllText(Path.Combine(bd, "log.txt"), big.ToString());
                    FullView.ShReadCap = 1000;   /* the file is "big" now: about 4 KB */
                    int ex; string o;
                    o = fv.TestShell("cd /data/selftest-big; sed -n '/^t399 /,$p' log.txt", out ex);
                    if (ex != 0 || o.Trim() != "t399 a,b,c\nt400 a,b,c\nt400 a,b,c") bad.Add("sed on a big file: exit " + ex + " [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; sed -n '$p' log.txt", out ex); if (o.Trim() != "t400 a,b,c") bad.Add("sed $ streamed: [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; cut -d, -f2 log.txt | wc -l", out ex); if (o.Trim() != "401") bad.Add("cut on a big file: [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; uniq -d log.txt", out ex); if (o.Trim() != "t400 a,b,c") bad.Add("uniq on a big file: [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; nl log.txt | tail -1", out ex); if (!o.Contains("401") || !o.Contains("t400")) bad.Add("nl on a big file: [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; cat log.txt | tail -1", out ex); if (ex != 0 || o.Trim() != "t400 a,b,c") bad.Add("cat on a big file: exit " + ex + " [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; sort log.txt", out ex); if (ex == 0 || !o.Contains("needs the file whole")) bad.Add("sort on a big file should still say it's too big: [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; sed -n 1p nothere.txt log.txt", out ex); if (ex == 0 || o.Contains("t1 ")) bad.Add("sed with a missing file wrote lines first");
                    FullView.ShReadCap = cap0;
                    o = fv.TestShell("cd /data/selftest-big; ls -l", out ex);
                    var row = o.Split('\n').FirstOrDefault(z => z.EndsWith("log.txt", StringComparison.Ordinal));
                    if (!o.StartsWith("total ", StringComparison.Ordinal) || row == null || !System.Text.RegularExpressions.Regex.IsMatch(row, @"^-rw-r--r-- 1 \S+ \S+ +\d+ [A-Z][a-z]{2} [ \d]\d (\d\d:\d\d| \d{4}) log\.txt$")) bad.Add("ls -l isn't Linux's: [" + o.Trim() + "]");
                    o = fv.TestShell("cd /data/selftest-big; ls -lh", out ex); row = o.Split('\n').FirstOrDefault(z => z.EndsWith("log.txt", StringComparison.Ordinal));
                    if (row == null || !System.Text.RegularExpressions.Regex.IsMatch(row, @" 4\.6K ")) bad.Add("ls -lh size: [" + row + "]");
                }
                finally { FullView.ShReadCap = cap0; try { Directory.Delete(bd, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } fv.TestShellReset(); fv.Close(); fv.Dispose(); Application.DoEvents(); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("shell: xxd -c and ls keep to what they show (hunters17 lows)", () =>
            {
                var bad = new List<string>();
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                try
                {
                    fv.TestShellReset();
                    // hunters17 lows: xxd -c clamped, awk's NF and big numbers, ls keeps only what it shows
                    int ex2; string o2;
                    o2 = fv.TestShell("echo hi | xxd -c 2000000000", out ex2); if (ex2 != 0 || o2.Length > 2000 || o2.IndexOf("6869", StringComparison.Ordinal) < 0) bad.Add("xxd -c 2000000000: exit " + ex2 + ", " + o2.Length + " chars");
                    string lsn = "selftest-ls-" + Guid.NewGuid().ToString("N").Substring(0, 8), lsd = Path.Combine(Program.DataDir, lsn);   /* T21-1 */ Directory.CreateDirectory(lsd);
                    try
                    {
                        foreach (var n in new[] { "b.txt", "A.txt", "c.txt" }) File.WriteAllText(Path.Combine(lsd, n), n); Directory.CreateDirectory(Path.Combine(lsd, "zdir"));
                        o2 = fv.TestShell("cd /data/" + lsn + "; ls -1", out ex2); if (string.Join(",", o2.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)) != "zdir,A.txt,b.txt,c.txt") bad.Add("ls order: " + o2.Replace("\n", ","));
                        o2 = fv.TestShell("cd /data/" + lsn + "; ls -1r", out ex2); if (string.Join(",", o2.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)) != "c.txt,b.txt,A.txt,zdir") bad.Add("ls -r order: " + o2.Replace("\n", ","));
                    }
                    finally { try { Directory.Delete(lsd, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                }
                finally { fv.TestShellReset(); fv.Close(); fv.Dispose(); Application.DoEvents(); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("shell QA: deep nesting stops with a message (test [[ expr bc jq alias awk Flow)", () =>
            {
                var bad = new List<string>();
                Func<string, int, string> rep = (s, n) => string.Join(" ", Enumerable.Repeat(s, n));
                // Flow, no window needed: elif round-trips; a script nested 5000 deep is shown line by line and round-trips too
                string el = "if ping a 3; then\n  echo \"one\"\nelif ping b 3; then\n  echo \"two\"\nelse\n  sleep 2\nfi\n";
                var fe = FullView.FlowParse(el);
                if (fe.Count != 1 || fe[0].Kind != "if" || fe[0].Else == null || fe[0].Else.Count != 1 || !fe[0].Else[0].Elif || fe[0].Else[0].Else == null || fe[0].Else[0].Else[0].Kind != "wait") bad.Add("flow: elif didn't become an If inside the If's else part");
                if (FullView.FlowScript(fe) != el) bad.Add("flow: elif came back as \"" + FullView.FlowScript(fe).Replace("\n", "\\n") + "\"");
                var deep = new StringBuilder(); for (int i = 0; i < 5000; i++) deep.Append("for x in a; do\n"); deep.Append("echo \"hi\"\n"); for (int i = 0; i < 5000; i++) deep.Append("done\n");
                var fd = FullView.FlowParse(deep.ToString());
                if (fd.Count == 0 || fd[0].Kind != "note" || fd.Skip(1).Any(b => b.Kind != "cmd")) bad.Add("flow: 5000 nested loops weren't shown line by line");
                else { string s1 = FullView.FlowScript(fd), s2 = FullView.FlowScript(FullView.FlowParse(s1)); if (s1 != s2) bad.Add("flow: a too-deep script changes each time it is read back"); }
                if (FullView.Cv(" =2+2")[0] != '\'' || FullView.Cv("\n@x").IndexOf('\'') < 0 || FullView.Cv("plain") != "plain") bad.Add("csv: a formula after a leading space isn't neutralised");
                var rp = Relay.Parse("{\"ok\":true,\"x\":{\"number\":99,\"why\":\"fake\"},\"number\":7}");
                if (!rp.Ok || rp.Number != 7 || rp.Why != "") bad.Add("relay: number/why read from inside another field (" + rp.Number + ", " + rp.Why + ")");

                using (var icon = Theme.MakeIcon(16))
                {
                    var fv = new FullView(icon, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                    string outside = Path.Combine(Path.GetTempPath(), "am-qa-shell-" + Guid.NewGuid().ToString("N").Substring(0, 8)), victim = Path.Combine(outside, "victim.txt");
                    string dn = "selftest-qa-sed-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt", dfile = Path.Combine(Program.DataDir, dn), side = dfile + ".adeeboshell-save";   /* T21-1 */
                    try
                    {
                        // the cases run on a 1 MB stack; each one must answer with its cap's message, never overflow
                        Exception died = null;
                        var capsBad = new List<string>(); var capsGiveUp = new[] { 0 };
                        var th = new Thread(() =>
                        {
                            try
                            {
                                var cases = new List<string[]> {
                                    new[] { "[ " + rep("!", 50000) + " -n x ]", "nested more than 200 deep" },
                                    new[] { "[[ " + rep("(", 50000) + " x == x " + rep(")", 50000) + " ]]", "nested more than 200 deep" },
                                    new[] { "[[ " + rep("!", 50000) + " -n x ]]", "nested more than 200 deep" },
                                    new[] { "expr " + rep("\\(", 30000) + " 1 " + rep("\\)", 30000), "nested more than 200 deep" },
                                    new[] { "echo '" + new string('(', 50000) + "1" + new string(')', 50000) + "' | bc", "nested more than 200 deep" },
                                    new[] { "bc <<< '" + new string('-', 50000) + "1'", "nested more than 200 deep" },
                                    new[] { "echo 1 | jq '" + string.Concat(Enumerable.Repeat("select(", 3000)) + "." + new string(')', 3000) + "'", "nested more than 64 deep" },
                                    new[] { "awk 'BEGIN { print " + new string('(', 20000) + "1" + new string(')', 20000) + " }'", "nested more than 100 deep" },
                                    new[] { "awk 'BEGIN { print " + new string('!', 20000) + "1 }'", "nested more than 100 deep" },
                                    new[] { "awk 'BEGIN { print 1" + string.Concat(Enumerable.Repeat("+1", 30000)) + " }'", "30001" },   /* a long chain is a loop now, not 30000 closures deep */
                                    new[] { "alias " + string.Join(" ", Enumerable.Range(1, 300).Select(i => "qa" + i + "=qa" + (i + 1))) + " qa301='echo end'; qa1; echo $?", "aliases nested 40 deep" },
                                    // the edge fixes (Low): a clear answer, never a wrapped number or a silent skip
                                    new[] { "echo $((64#zzzzzzzzzzzzzzzzzzzzzzzz))", "too big" },
                                    new[] { "echo $((07777777777777777777777777))", "too big" },
                                    new[] { "x=$(seq 1 3 | head -n -2147483648); echo \"[$x]\"; seq 1 3 | tail -n -2147483648 | tr '\\n' ' '", "[]\n1 2 3" },
                                    new[] { "echo a | cut -f 99999999999999999999; echo $?", "2" },
                                    new[] { "cal foo; echo $?", "1" },
                                    new[] { "nc -z localhost 90-80; echo $?", "2" },
                                    new[] { "printf '' | xargs echo hi; x=$(printf '' | xargs -r echo no); echo \"[$x]\"", "hi\n[]" },
                                    new[] { "cd /data; find . -maxdepth 1 -name nothing-here -exec echo pre-{} +; echo $?", "1" },
                                    new[] { "x=$(printf '%1000000s' a); y=$x$x$x$x$x$x$x$x$x$x; echo ${#y}", "more than 16 MB" },
                                };
                                foreach (var cs in cases)
                                {
                                    if (System.Threading.Volatile.Read(ref capsGiveUp[0]) == 1) break;   /* 19 Dec (T65-2): the test gave up waiting - stop before the window goes */
                                    fv.TestShellReset(); int ex; string got;
                                    try { got = fv.TestShell(cs[0], out ex).Trim(); } catch (Exception e) { if (e is OutOfMemoryException) throw; got = "threw " + e.GetType().Name + ": " + e.Message; }
                                    if (!(cs[1].Contains("\n") || char.IsDigit(cs[1][0]) ? got.EndsWith(cs[1], StringComparison.Ordinal) : got.Contains(cs[1])))
                                        lock (capsBad) capsBad.Add("\"" + (cs[0].Length > 60 ? cs[0].Substring(0, 60) + "..." : cs[0]) + "\" gave \"" + (got.Length > 160 ? got.Substring(0, 160) + "..." : got).Replace("\n", "\\n") + "\"");
                                }
                                int ex0; fv.TestShell("unalias " + string.Join(" ", Enumerable.Range(1, 301).Select(i => "qa" + i)) + " 2>/dev/null", out ex0);
                            }
                            catch (Exception e) { died = e; }
                        }, 1024 * 1024) { IsBackground = true, Name = "selftest shell caps" };
                        th.Start();
                        var sw = System.Diagnostics.Stopwatch.StartNew(); while (th.IsAlive && sw.ElapsedMilliseconds < 60000) { Application.DoEvents(); Thread.Sleep(20); }
                        if (th.IsAlive) { System.Threading.Volatile.Write(ref capsGiveUp[0], 1); bad.Add("the cases didn't finish in 60 s"); th.Join(15000); }
                        lock (capsBad) bad.AddRange(capsBad);   /* the worker kept its own list - never two threads on one */
                        if (died != null) bad.Add("a case threw " + died.GetType().Name + ": " + died.Message);
                        sb.AppendLine("      caps checked in " + sw.ElapsedMilliseconds + " ms on a 1 MB stack");

                        // sed -i (and the editor's save) write a temp name first - a hard link planted under it must not carry the write out of /data
                        Directory.CreateDirectory(outside); File.WriteAllText(victim, "outside\n"); File.WriteAllText(dfile, "hi\n");
                        bool linked = false;
                        try { using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c mklink /H \"" + side + "\" \"" + victim + "\"") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(5000); linked = File.Exists(side); }
                        catch (System.ComponentModel.Win32Exception) { }
                        if (linked)
                        {
                            fv.TestShellReset(); int ex1; fv.TestShell("cd /data; sed -i s/hi/yo/ " + dn + "", out ex1);
                            if (File.ReadAllText(victim) != "outside\n") bad.Add("sed -i wrote through a hard link planted at its temp name (outside /data)");
                        }
                        else sb.AppendLine("      (no hard link could be made here - the temp-name part wasn't tested)");
                    }
                    finally
                    {
                        fv.TestShellReset();
                        try { if (File.Exists(side)) File.Delete(side); if (File.Exists(dfile)) File.Delete(dfile); if (Directory.Exists(outside)) Directory.Delete(outside, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        fv.Close(); fv.Dispose(); Application.DoEvents();
                    }
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // 14 Dec (Adeeb's day with tech-support files): a copied prompt or a placeholder isn't run; secrets masked; a folder he
            // allows is writable; a command that fails writes no empty file; plain output coloured; Tab quotes a name with a space
            T("shell at work: copied prompts and placeholders aren't run, secrets are masked", () =>
            {
                var bad = new List<string>(); string why;
                foreach (var kv in new[] { new[] { "user@host:~$ ls -l", "ls -l" }, new[] { "[me@box tmp]$ cat f", "cat f" }, new[] { "PS C:\\Users\\me> dir", "dir" }, new[] { "C:\\x>ping 1.1.1.1", "ping 1.1.1.1" }, new[] { "A:node1# show router interface", "show router interface" }, new[] { "$ grep x f", "grep x f" } })
                { string f = FullView.CopiedPrompt(kv[0], out why); if (f != kv[1]) bad.Add("copied prompt \"" + kv[0] + "\" -> \"" + (f ?? "(run)") + "\""); }
                foreach (var ok in new[] { "ls -l", "echo $HOME", "grep -E 'a|b' f > out.txt", "cd ..", "x=1; echo $x" }) if (FullView.CopiedPrompt(ok, out why) != null) bad.Add("\"" + ok + "\" taken for a copied prompt or placeholder");
                if (FullView.CopiedPrompt("grep error ...", out why) == null || why == null || FullView.CopiedPrompt("cat <file>", out why) == null) bad.Add("a placeholder (... or <file>) runs");
                int hits; string red = FullView.Redact("password \"Secr3t!\"\nsnmp community public\nconfigure system security user admin password \"$2y$10$abcdefghijkl\" hash2\nauthentication-key \"xyz\"\nhostname r1", out hits);
                if (red.Contains("Secr3t") || red.Contains("public") || red.Contains("abcdefghijkl") || red.Contains("xyz") || !red.Contains("hostname r1") || hits < 4) bad.Add("redact: " + hits + " - " + red.Replace("\n", " | "));
                /* 19 Dec PC review: Cisco's type digit before the secret, and server keys */
                red = FullView.Redact("enable secret 5 $1$mERr$hx5rVt7rPNoS4wqbXKX7m0\nusername bob privilege 15 password 7 0822455D0A16\ntacacs-server key 7 060506324F41\nradius-server host 10.0.0.5 key cisco123\n ip ospf message-digest-key 1 md5 7 13061E010803\nhostname r2", out hits);
                foreach (var leak in new[] { "hx5rVt7rPNoS4wqbXKX7m0", "0822455D0A16", "060506324F41", "cisco123", "13061E010803" }) if (red.Contains(leak)) bad.Add("redact left " + leak + ": " + red.Replace("\n", " | "));
                if (!red.Contains("hostname r2") || !red.Contains("username bob")) bad.Add("redact ate ordinary text: " + red.Replace("\n", " | "));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("shell at work: allowed folders, no empty file on failure, colours, numbers", () =>
            {
                var bad = new List<string>();
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                string box = Path.Combine(Path.GetTempPath(), "am-allow-" + Guid.NewGuid().ToString("N")), was = Cfg.ShWrite;
                try
                {
                    fv.TestShellReset(); int ex; string o;
                    Directory.CreateDirectory(box);
                    if (FullView.InWritable(Path.Combine(box, "out.txt"))) bad.Add("a folder nobody allowed is writable");
                    Cfg.ShWrite = box;
                    if (!FullView.InWritable(Path.Combine(box, "out.txt")) || !FullView.InWritable(Path.Combine(box, "sub", "x.txt"))) bad.Add("an allowed folder isn't writable");
                    if (FullView.InWritable(Path.Combine(Path.GetDirectoryName(box), "elsewhere.txt"))) bad.Add("beside the allowed folder is writable too");
                    if (FullView.NotAllowable(Path.GetPathRoot(box)) == null) bad.Add("a whole drive can be allowed");
                    // a failing command leaves no empty file; a working one writes; > on a file a command reads keeps what it read
                    string f1 = Path.Combine(Program.DataDir, "selftest-fail.txt"), f2 = Path.Combine(Program.DataDir, "selftest-ok.txt");
                    try
                    {
                        File.Delete(f1); File.Delete(f2);
                        o = fv.TestShell("cat /data/no-such-file-here > /data/selftest-fail.txt", out ex);
                        if (ex == 0 || File.Exists(f1)) bad.Add("a failed command left " + (File.Exists(f1) ? "an empty file" : "exit 0"));
                        if (o.IndexOf("nothing written", StringComparison.Ordinal) < 0) bad.Add("a failed redirect didn't say nothing was written: " + o.Trim());
                        o = fv.TestShell("echo b > /data/selftest-ok.txt; echo a >> /data/selftest-ok.txt; sort /data/selftest-ok.txt > /data/selftest-ok.txt", out ex);
                        string got = File.Exists(f2) ? File.ReadAllText(f2).Replace("\r", "") : "(none)";
                        if (got != "a\nb\n") bad.Add("sort f > f gave \"" + got.Replace("\n", "|") + "\"");
                    }
                    finally { try { File.Delete(f1); File.Delete(f2); } catch (IOException) { } }
                    // colours: an address, a failure and a time each their own piece
                    var hl = fv.ShHighlight("12:01:02 ping 10.0.0.1 failed after 12 ms");
                    if (hl == null || hl.Count < 6 || hl.Select(z => z.C).Distinct().Count() < 4) bad.Add("colours: " + (hl == null ? "none" : string.Join(" | ", hl.Select(z => z.T))));
                    if (fv.ShHighlight("nothing to colour here") != null) bad.Add("plain words were coloured");
                }
                finally
                {
                    Cfg.ShWrite = was; fv.TestShellReset(); fv.Close(); fv.Dispose(); Application.DoEvents();
                    try { Directory.Delete(box, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                // the numbers are painted, never part of the text that Copy takes
                using (var font = new System.Drawing.Font(System.Drawing.FontFamily.GenericMonospace, 10f))
                using (var tv = new TermView(font) { Width = 600, Height = 300 })
                {
                    tv.NumberStart(); tv.Write("one\ntwo\n", System.Drawing.Color.White); tv.NumberStop();
                    if (tv.AllText() != "one\ntwo\n") bad.Add("the text changed with numbers on: " + tv.AllText().Replace("\n", "|"));
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
