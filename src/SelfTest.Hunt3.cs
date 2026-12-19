// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Hunt3 (Terminal): flags joined with a number or a letter (sort -nk2, grep -2, du -hd1, base64 -w0, seq -s, shuf -n,
    // mkdir -pv, tee -a), a pasted path with spaces in cd and ls, and the status line's repaint.
    static partial class SelfTest
    {
        static partial void Hunt3Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("shell: a pasted Windows path with spaces keeps every backslash (Hunt3)", () =>
            {
                var w = FullView.LexWords("cd C:\\Program Files\\Common Files"); if (string.Join("|", w) != "cd|C:/Program|Files/Common|Files") throw new InvalidOperationException(string.Join(" | ", w));
                w = FullView.LexWords("echo a\\b \\$x"); if (w.Count != 3 || w[1] != "ab") throw new InvalidOperationException("ordinary escapes changed: " + string.Join(" | ", w));
                w = FullView.LexWords("echo x; echo C:\\a b\\c"); if (w[w.Count - 1] != "b/c") throw new InvalidOperationException("path word after ; : " + string.Join(" | ", w));
            });
            T("shell: flags joined with numbers and letters read as GNU does (Hunt3)", () =>
            {
                var bad = new List<string>();
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                string h3n = "selftest-h3-" + Guid.NewGuid().ToString("N").Substring(0, 8), dir = Path.Combine(Program.DataDir, h3n);   /* 19 Dec (T21-1): a name nobody else uses - the finally deletes it */
                try
                {
                    fv.TestShellReset();
                    Action<string, string> chk = (cmd, want) => { int ex; string o = fv.TestShell(cmd, out ex).Trim(); if (o != want) bad.Add(cmd + " -> \"" + o.Replace("\n", "\\n") + "\" (exit " + ex + ")"); };
                    chk("printf 'x 3\\ny 1\\nz 2\\n' | sort -nk2 | head -1", "y 1");
                    chk("printf 'x 3\\ny 1\\nz 2\\n' | sort -rnk 2 | head -1", "x 3");
                    chk("printf 'a\\nb\\nX\\nc\\nd\\n' | grep -1 X", "b\nX\nc");
                    chk("printf 'a\\nb\\nX\\nc\\nd\\n' | grep -n1 X | head -1", "2-b");
                    chk("printf 'a\\nb\\nc\\n' | grep -e a -e c", "a\nc");
                    chk("echo abc | grep -o 'x*' | wc -l", "0");
                    chk("seq -s, 1 3", "1,2,3");
                    chk("seq -s ' ' 3", "1 2 3");
                    chk("echo hi | base64 -w0", "aGkK");
                    chk("printf 'a\\n' | shuf -n 1", "a");
                    chk("printf 'a\\nb\\nc\\n' | shuf -n 2 | wc -l", "2");
                    Directory.CreateDirectory(Path.Combine(dir, "My Folder")); File.WriteAllText(Path.Combine(dir, "My Folder", "x.txt"), "x");
                    chk("mkdir -pv /data/" + h3n + "/m; mkdir -pv /data/" + h3n + "/m; echo $?", "0");
                    chk("cd /data/" + h3n + "; echo a | tee -ai t.txt > /dev/null; echo b | tee -a t.txt > /dev/null; cat t.txt", "a\nb");
                    chk("ls -1 /data/" + h3n + "/My Folder", "x.txt");
                    chk("cd /data/" + h3n + "/My Folder && ls", "x.txt");
                    { int ex; string o = fv.TestShell("du -hd 1 /data/" + h3n + "", out ex); if (ex != 0 || o.IndexOf("no such", StringComparison.OrdinalIgnoreCase) >= 0) bad.Add("du -hd 1: exit " + ex + " " + o.Replace("\n", "\\n")); }
                    { int ex; fv.TestShell("du -d99999999999 /data/" + h3n + "", out ex); }   /* an overflow crashed it */
                }
                finally { fv.TestShellReset(); fv.Close(); fv.Dispose(); Application.DoEvents(); try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("terminal: the status line updates where it is, on a screen that isn't full (Hunt3)", () =>
            {
                using (var f = new System.Drawing.Font(System.Drawing.FontFamily.GenericMonospace, 10f))
                using (var tv = new TermView(f) { Width = 600, Height = 400 })
                {
                    tv.Write("one\ntwo\n", System.Drawing.Color.White);
                    tv.Status(new List<TermView.Seg> { new TermView.Seg("running 1 s", System.Drawing.Color.White) });
                    tv.Status(new List<TermView.Seg> { new TermView.Seg("running 2 s", System.Drawing.Color.White) });
                    using (var bmp = new System.Drawing.Bitmap(600, 400)) tv.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, 600, 400));
                    string all = tv.ShownText(); if (all.IndexOf("running 2 s", StringComparison.Ordinal) < 0 || all.IndexOf("running 1 s", StringComparison.Ordinal) >= 0 || tv.AllText().IndexOf("running", StringComparison.Ordinal) >= 0 /* T81-4: not in the copied log */) throw new InvalidOperationException("status line: " + all.Replace("\n", "\\n"));
                }
            });
        }
    }
}
