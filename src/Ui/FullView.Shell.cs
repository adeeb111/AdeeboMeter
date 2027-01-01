using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Terminal, take 2 (Adeeb, 22 Nov: "it should feel like Linux - cd into folders, ls, live output, scripts that run five at
    // once and merge, decrypt files - limitless, but only what AdeeboMeter itself can do, nothing external").
    //
    //   /            home -> your Windows profile folder, data -> AdeeboMeter's folder, mnt -> your drives,
    //                pages -> every page (cd pages/markets; open), tools -> every tool by group (cd tools/path; ls; mtr 1.1.1.1)
    //   files        ls cd pwd cat head tail grep sort uniq wc cp mv mkdir rm touch find tree, > >> < redirects, | pipes, * globs
    //   control      ; && || &, jobs wait kill, for/while/if in scripts, variables, $? $1, read, test, seq, sleep, time
    //   power        parallel -j 5 ping {} ::: 1.1.1.1 8.8.8.8 (runs together, merges as each finishes), source / ./script.sh
    //
    // It never starts another program - every command is AdeeboMeter's own code. Files are read and written where you point it.
    sealed partial class FullView
    {
        Panel shellPage; TermView term;
        static readonly Color ShBg = Color.FromArgb(23, 26, 31), ShFg = Color.FromArgb(201, 209, 217), ShDim = Color.FromArgb(125, 133, 144),
            ShGreen = Color.FromArgb(63, 220, 110), ShAmber = Color.FromArgb(230, 170, 50), ShRed = Color.FromArgb(248, 81, 73), ShCyan = Color.FromArgb(57, 207, 220), ShBlue = Color.FromArgb(88, 166, 255), ShPurple = Color.FromArgb(188, 140, 255);
        readonly List<string> shHist = new List<string>(); readonly Dictionary<string, string> shHistRaw = new Dictionary<string, string>(); int shHi = -1; string shDraft; string shLast = "";
        List<Tool> shTools;
        volatile ShJob shFg; readonly List<ShJob> shJobs = new List<ShJob>(); int shJobN; readonly Dictionary<int, int> shDone = new Dictionary<int, int>();
        volatile ManualResetEvent shAskWait; string shAskAnswer; bool shTabTwice; string shPasteBlock;
        bool ShBusy { get { if (shFg != null) return true; lock (shJobs) return shJobs.Any(j => !j.Done); } }   /* the window's Esc guard (FullView.cs) */

        // where the shell is: its folder, its variables, the last exit status. The interactive shell has one; $( ), a pipeline's
        // stages, background jobs and parallel's workers each work on a copy, so a cd or x=1 in there doesn't move yours
        // (shell scrutiny #8). A sourced script shares it, as in bash.
        sealed class ShEnv
        {
            public string Cwd = "/", Prev = "/"; public int LastExit, Depth;   /* 1.1.6 test day: start in AdeeboMeter's own folders (pages, tools, data), not the Windows home folder */
            public readonly Dictionary<string, string> Vars = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly Dictionary<string, List<string>> Arrs = new Dictionary<string, List<string>>(StringComparer.Ordinal);   /* a=(x y z) */
            public readonly Dictionary<string, Node> Funcs = new Dictionary<string, Node>(StringComparer.Ordinal);        /* name() { ...; } */
            public readonly HashSet<string> RO = new HashSet<string>(StringComparer.Ordinal);   /* review NH-7: readonly names can't be changed or unset */
            public ShEnv Clone()
            {
                var e = new ShEnv { Cwd = Cwd, Prev = Prev, LastExit = LastExit, Depth = Depth };
                lock (Vars) { foreach (var kv in Vars) e.Vars[kv.Key] = kv.Value; foreach (var kv in Arrs) e.Arrs[kv.Key] = kv.Value.ToList(); foreach (var kv in Funcs) e.Funcs[kv.Key] = kv.Value; e.RO.UnionWith(RO); }
                return e;
            }
        }
        readonly ShEnv shMain = new ShEnv();
        [ThreadStatic] static ShEnv tEnv;
        [ThreadStatic] static int loopDepth, substDepth, lastSubstExit, funcDepth;
        ShEnv Env { get { return tEnv ?? shMain; } }
        T InSub<T>(Func<T> f) { var saved = tEnv; tEnv = Env.Clone(); try { return f(); } finally { tEnv = saved; } }

        sealed class ShJob { public int Id; public string Cmd = ""; public DateTime Started = DateTime.UtcNow; public volatile bool Cancel, Done, Abandoned; public bool Bg, Agent /* an assistant started it */, Unattended /* a flow that started by itself: nothing it runs may change anything */; public int Exit; public readonly List<Toolkit.Run> Runs = new List<Toolkit.Run>(); public readonly StringBuilder Saved = new StringBuilder(); public DateTime CancelAt = DateTime.MinValue; }
        // where output goes: the screen (coloured), or text for the next command in a pipe / a file. Errors have their own way
        // (shell scrutiny #2): dropped (2>/dev/null), kept for a file (2> f), or passed on to where they went before (ErrTo) -
        // never into the data a pipe hands on.
        sealed class ShOut { public StringBuilder Cap, ErrCap; public bool ErrNull, Tee; public long LastTee;   /* Tee: captured AND shown as it comes (alltools) */
        public int MaxLines = -1, Lines, AskAt = 1; public Thread Owner; public Func<string, bool> Enough; public DateTime AskedAt;   /* a pipe: after head's N lines, or when Enough says the readers have all they need, the writing thread stops */
        public ShOut ErrTo; public ShJob Job; public bool Screen { get { return Cap == null; } } }
        sealed class ShIn
        {
            string t = "", rest; int at;   /* the text and how far read has got: a line taken from it copies that line, never all that follows */
            public string Rest { get { return rest ?? (rest = t.Substring(at)); } set { t = rest = value; at = 0; Early = false; } }
            public bool Early;   /* 22 Dec: the reader stopped before its input ended (grep -m, sed q, awk exit, head) - no more of it can change its answer */
            public bool AtEnd { get { return at >= t.Length; } }
            public int Left { get { return t.Length - at; } }
            public int Find(char c) { int k = t.IndexOf(c, at); return k < 0 ? -1 : k - at; }
            public string Take(int n, int skip) { string s = t.Substring(at, n); at += n + skip; rest = null; return s; }
        }   /* hunt-5: one input stream, shared by a function, its caller and $( ) - read takes a line from it for all of them */
        sealed class ShCtx { public ShJob Job; public ShOut Out; public ShIn In; public string Stdin { get { return In == null ? null : In.Rest; } set { In = value == null ? null : new ShIn { Rest = value }; } } public List<string> Args = new List<string>(); public bool Yes, Script, Sub; public int SkippedLinks; public Dictionary<string, string> Frame; public ShCtx With(ShOut o, string stdin) { return new ShCtx { Job = Job, Out = o, In = ReferenceEquals(stdin, Stdin) ? In : stdin == null ? null : new ShIn { Rest = stdin }, Args = Args, Yes = Yes, Script = Script, Sub = Sub, Frame = Frame }; } public ShCtx To(ShOut o) { var n = With(o, null); n.In = In; return n; }   /* the same input, somewhere else to write - With(o, Stdin) copied all that was left of it, for every command of a loop */ }   /* Frame: a function's local variables */
        // exit / return / break / continue: unwinds to the script, the function of the loop that owns it (#6, #23)
        sealed class ShFlow : Exception { public readonly string Kind; public readonly int Code; public int Level; public ShFlow(string kind, int code, int level) : base(kind) { Kind = kind; Code = code; Level = level; } }
        // hunters11 shell ML-6: Ctrl+C stops the text tools too - the next line they write ends them
        sealed class ShCancel : Exception { public ShCancel() : base("stopped") { } }
        sealed class ShPipeDone : Exception { public ShPipeDone() : base("the reader has all it needs") { } }   /* 22 Dec: head has its lines - what still writes into it stops, as SIGPIPE does */
        sealed class ShTooBig : Exception { public ShTooBig() : base("more than 16 MB of output in one go - stopped (write it to a file, or narrow it with grep / head)") { } public ShTooBig(string m) : base(m) { } }
        // review 29 Nov (F05): each command is held to 16 MB, but a pipeline holds one buffer per stage and parallel one per job -
        // every million characters captured, the whole app's managed memory is looked at too (a cheap counter, not a collection)
        const long ShAllCap = 200L * 1048576;
        const int ShMaxCap = 8 * 1024 * 1024;   /* characters (2 bytes each): 16 MB, inside the app's 99 MB budget (review 24 Nov - 64 M characters was 128 MB) */

        Panel BuildShellPage()
        {
            shellPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            if (shMono == null) shMono = new Font(IsFont("Cascadia Mono") ? "Cascadia Mono" : IsFont("Consolas") ? "Consolas" : FontFamily.GenericMonospace.Name, 10.5f);   /* 28 Nov (perf): one for the app's life, not one leaked per window */
            var mono = shMono;
            term = new TermView(mono) { Dock = DockStyle.Fill, Bg = ShBg, Fg = ShFg, Around = Theme.Page, AccessibleName = L.T("Terminal") };
            term.TermKey += ShKey; term.TermChar += ShChar; term.Paste = ShPaste;
            term.CopyScrub = ShScrub; term.Highlight = ShHighlight; term.Numbers = Cfg.ShNumbers;
            term.CopyAll = delegate { string t = term.SelectedText(); bool sel = t != ""; if (!sel) t = term.AllText(); if (t.Trim() == "") { term.Flash("nothing to copy yet"); return; } try { Clipboard.SetText(ShPlain(ShScrub(t)).Replace("\n", "\r\n"));   /* round 6: Copy hides secrets too, like history and Save-log */ term.Flash(sel ? "Copied the selection" : "Copied the whole session"); } catch (Exception e) { if (!(e is System.Runtime.InteropServices.ExternalException)) throw; term.Flash("the clipboard is busy - try again"); } };
            term.SaveLog = delegate { string t = term.AllText(); if (t.Trim() == "") { term.Flash("nothing to save yet"); return; } try { string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Terminal-session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt"); for (int k = 2; File.Exists(f) && k < 100; k++) f = Path.Combine(Path.GetDirectoryName(f), Path.GetFileNameWithoutExtension(f).Split(new[] { " (" }, StringSplitOptions.None)[0] + " (" + k + ").txt");   /* review UI-5: never over an earlier save */ File.WriteAllText(f, ShPlain(ShScrub(t)).Replace("\n", "\r\n"));   /* L-1: output lines too (env, echo $TOKEN) */ term.Flash("Saved: Documents\\" + Path.GetFileName(f)); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; term.Flash("couldn't save: " + e.Message); } };
            shellPage.Controls.Add(term);
            ShellTabs(shellPage, term);   /* 28 Nov: Terminal | Flow */
            shellPage.VisibleChanged += delegate { if (shellPage.Visible) { if (shTools == null) { shTools = Tools2(); ThreadPool.QueueUserWorkItem(delegate { ShStarterScripts(); }); } if (term.AllText().Trim() == "") ShWelcome(); ShPrompt(); BeginInvoke((Action)delegate { term.Focus(); }); } };
            return shellPage;
        }
        static bool IsFont(string n) { using (var f = new Font(n, 10f)) return f.Name == n; }
        static string ShUser { get { return Environment.UserName.ToLowerInvariant(); } }
        static string ShHost { get { return Environment.MachineName.ToLowerInvariant(); } }
        string ShShort(string v) { return v == "/home" ? "~" : v.StartsWith("/home/", StringComparison.Ordinal) ? "~" + v.Substring(5) : v; }
        List<TermView.Seg> ShPromptSegs() { return new List<TermView.Seg> { new TermView.Seg(ShUser + "@" + ShHost, ShGreen), new TermView.Seg(":", ShFg), new TermView.Seg(ShShort(shMain.Cwd), ShBlue), new TermView.Seg("$ ", ShFg) }; }
        void ShPrompt()
        {
            term.PromptSegs = ShPromptSegs();
            term.Title = ShUser + "@" + ShHost + ": " + ShShort(shMain.Cwd); term.Secret = false;
            term.ShowInput = (shFg == null || shAskWait != null) && shPasteBlock == null; term.Invalidate();
        }
        // the ready-made checks, one click each: the button types the command, so it is also how it's done by hand
        static readonly string[][] ShStart = { new[] { "Check my network", "network-check.sh" }, new[] { "Check this PC", "system-check.sh" }, new[] { "Check my Wi-Fi", "wifi-check.sh" }, new[] { "Before a call", "call-check.sh" }, new[] { "Check my security", "security-check.sh" } };
        Control ShStarters()
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = Theme.Page, Padding = new Padding(0, 0, 0, Sc(10)) };
            foreach (var s in ShStart) { string f = s[1]; var b = new PillButton(s[0], PillButton.K.Chip) { Action = true, Margin = new Padding(0, Sc(2), Sc(8), Sc(2)) }; b.Click += delegate { if (term.Editor == null) ShSubmit("sh /data/scripts/" + f); term.Focus(); }; bar.Controls.Add(b); }
            return bar;
        }
        void ShWelcome()
        {
            // 25 Dec (Adeeb: "the same consistency"): four lines. The folders are in "where", the scripts and everything else in "help"
            term.Write("\n  " + L.T("Every tool is a command. Every page is a folder.") + "\n", ShFg);
            try
            {
                var sn = snap; Func<double, string> ms = v => double.IsNaN(v) ? "-" : v.ToString("0", CultureInfo.InvariantCulture) + " ms";
                if (sn != null) { term.Write("  Right now  ", ShBlue); term.Write(sn.Headline, sn.Shown == 2 ? ShRed : sn.Shown == 1 ? ShAmber : sn.Shown == 0 ? ShGreen : ShDim); term.Write("\n             router " + ms(M.GwPing.Avg(6)) + " · internet " + ms(M.NetPing.Avg(6)) + " · names " + ms(M.NamesMs(6)) + "   (status for more)\n", ShDim); }
            }
            catch (Exception e) { if (!(e is InvalidOperationException || e is NullReferenceException)) throw; }   /* a reading not there yet - the welcome still shows */
            term.Write("\n  " + L.T("Try") + "        ", ShDim); term.Write("ping 1.1.1.1", ShBlue); term.Write("  ·  ", ShDim); term.Write("top", ShBlue); term.Write("  ·  ", ShDim); term.Write("ls tools", ShBlue); term.Write("  ·  ", ShDim); term.Write("help", ShBlue); term.Write("\n", ShDim);
            term.Write("  " + L.T("help for everything · Tab completes · Ctrl+C stops · nothing here starts another program") + "\n", ShDim);
            term.Write("  " + L.T("To leave: Esc on an empty line, Ctrl+Tab, or Ctrl+1-7 for a page") + "\n\n", ShDim);
        }

        // ---------- the screen, from any thread. Writes are batched (one UI call per burst, not per line - #3), and a batch is
        // closed whenever another screen action is queued, so the order on screen is the order things happened.
        readonly object swLock = new object(); List<KeyValuePair<string, Color>> swBatch;
        void SW(string s, Color col)
        {
            List<KeyValuePair<string, Color>> b = null;
            lock (swLock) { if (swBatch == null) { swBatch = new List<KeyValuePair<string, Color>>(); b = swBatch; } swBatch.Add(new KeyValuePair<string, Color>(s, col)); }
            if (b == null) return;
            Ui0(delegate
            {
                List<KeyValuePair<string, Color>> items; lock (swLock) { if (swBatch == b) swBatch = null; items = b.ToList(); }
                var run = new StringBuilder(); Color rc = ShFg; bool any = false;
                foreach (var kv in items) { if (any && kv.Value != rc) { term.Write(run.ToString(), rc); run.Clear(); } rc = kv.Value; any = true; run.Append(kv.Key); }
                if (run.Length > 0) term.Write(run.ToString(), rc);
            });
        }
        void Ui0(Action a) { try { if (IsDisposed) return; if (InvokeRequired) BeginInvoke(a); else a(); } catch (InvalidOperationException) { } }
        void Ui(Action a) { lock (swLock) swBatch = null; Ui0(a); }
        void O(ShCtx c, string s, Color col)
        {
            if (c.Job != null && c.Job.Abandoned) return;   /* let go of with ^C^C: nothing more from it (#34) */
            if (shTextCmd && c.Job != null && c.Job.Cancel) throw new ShCancel();   /* only inside a text tool - a network tool still prints its summary after ^C */
            if (c.Out.Screen) { if (c.Job != null && c.Job.Bg) { lock (c.Job.Saved) if (c.Job.Saved.Length < 4 * 1024 * 1024) c.Job.Saved.Append(s); } else SW(s, col); }
            else
            {
                lock (c.Out.Cap)
                {
                    if (c.Out.Cap.Length + s.Length > ShMaxCap) throw new ShTooBig();
                    if ((c.Out.Cap.Length + s.Length) >> 20 != c.Out.Cap.Length >> 20 && GC.GetTotalMemory(false) > ShAllCap) throw new ShTooBig("the commands running together hold over 200 MB - stopped to keep AdeeboMeter light (write to a file, or run fewer at once)");
                    c.Out.Cap.Append(s);
                    if (c.Out.MaxLines >= 0) { foreach (char ch in s) if (ch == '\n') c.Out.Lines++; if (c.Out.Lines >= c.Out.MaxLines && Thread.CurrentThread == c.Out.Owner) throw new ShPipeDone(); }
                    else if (c.Out.Enough != null && Thread.CurrentThread == c.Out.Owner) { foreach (char ch in s) if (ch == '\n') c.Out.Lines++; }
                }
                if (c.Out.Tee) { c.Out.LastTee = DateTime.UtcNow.Ticks; SW(s, col); }
                // asked after 1, 2, 4, 8... lines, and once a second while a slow command writes: cheap for a long output, soon for a short one
                var w = c.Out; if (w.Enough != null && Thread.CurrentThread == w.Owner && s.EndsWith("\n", StringComparison.Ordinal) && (w.Lines >= w.AskAt || (DateTime.UtcNow - w.AskedAt).TotalSeconds >= 1))
                {
                    var ask = w.Enough; w.Enough = null; bool yes = ask(w.Cap.ToString()); w.Enough = ask; w.AskAt = Math.Max(w.AskAt, w.Lines) * 2; w.AskedAt = DateTime.UtcNow; if (yes) throw new ShPipeDone();
                }
            }
        }
        void OL(ShCtx c, string s, Color col) { O(c, s + "\n", col); }
        void OL(ShCtx c, string s) { OL(c, s, ShFg); }
        void Err(ShCtx c, string s) { ErrRaw(c, s + "\n", ShRed); }
        void ErrRaw(ShCtx c, string s, Color col)
        {
            var o = c.Out;
            for (int guard = 0; guard < 64; guard++) { if (o.ErrNull) return; if (o.ErrCap != null) { lock (o.ErrCap) o.ErrCap.Append(s); if (o.Tee) { o.LastTee = DateTime.UtcNow.Ticks; SW(s, col); } return; } if (o.ErrTo == null) break; o = o.ErrTo; }
            O(c.To(o), s, col);
        }
        ShOut ShCapture(ShCtx c) { return new ShOut { Cap = new StringBuilder(), Job = c.Job, ErrTo = c.Out }; }

        // ---------- keys
        void ShChar(object s, KeyPressEventArgs e)
        {
            if (char.IsControl(e.KeyChar) || shPasteBlock != null) { e.Handled = shPasteBlock != null; return; }
            e.Handled = true; term.ClearSel(); term.Follow();
            term.Input = term.Input.Insert(term.Caret, e.KeyChar.ToString()); term.Caret++; shTabTwice = false; term.Invalidate();
        }
        // a pasted block of lines is shown first and runs only on Enter (#48: "copy this into Terminal" can't run on its own)
        void ShPaste()
        {
            string t; try { t = Clipboard.GetText(); } catch (Exception e) { if (!(e is System.Runtime.InteropServices.ExternalException || e is ThreadStateException)) throw; return; }
            if (string.IsNullOrEmpty(t) || shPasteBlock != null) return; t = t.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = t.Split('\n').Where(z => z.Trim() != "").ToList();
            int outDropped = 0, pastedN = lines.Count; { var cmds = TranscriptCommands(lines, out outDropped); if (cmds != null && cmds.Count > 0) lines = cmds; }   /* 17 Dec: a whole session pasted */
            if (lines.Count <= 1 && outDropped == 0 || shAskWait != null || shFg != null) { string one = string.Join(" ", lines).Replace("\t", " "); term.Input = term.Input.Insert(term.Caret, one); term.Caret += one.Length; term.Invalidate(); return; }
            shPasteBlock = (term.Input.Trim() != "" ? term.Input + "\n" : "") + string.Join("\n", lines); term.Input = ""; term.Caret = 0;
            term.Write("\n", ShFg);
            foreach (var l in lines.Take(14)) term.Write("  │ " + ShScrub(ShMasked(l)) + "\n", ShDim);   /* hunters11 shell ML-2 */
            if (lines.Count > 14) term.Write("  │ … " + (lines.Count - 14) + " more lines\n", ShDim);
            term.Write(outDropped > 0 ? "Pasted a copied session (" + pastedN + " lines): kept " + lines.Count + " command" + (lines.Count == 1 ? "" : "s") + ", left out " + outDropped + " line" + (outDropped == 1 ? "" : "s") + " of output. Enter runs · Esc cancels\n"
                : "Pasted " + lines.Count + " lines. Enter runs them · Esc cancels\n", ShAmber);
            ShPrompt();
        }
        void ShKey(object s, KeyEventArgs e)
        {
            var k = e.KeyCode; string inp = term.Input; int c = term.Caret; bool ctl = e.Control && !e.Alt;   /* AltGr is Ctrl+Alt: it types a character (AltGr+E is the euro sign) */
            if (shPasteBlock != null)
            {
                e.SuppressKeyPress = true;
                if (k == Keys.Enter) { string b = shPasteBlock; shPasteBlock = null; ShSubmit(b); }
                else if (k == Keys.Escape || (ctl && k == Keys.C)) { shPasteBlock = null; term.Write("not run\n", ShDim); ShPrompt(); }
                return;
            }
            if (k == Keys.Tab && e.Control && term.Editor == null) { e.SuppressKeyPress = true; SelectNextControl(term, !e.Shift, true, true, true); return; }   /* hunters10 H-1: Ctrl+Tab leaves the shell */
            if (k != Keys.Tab) shTabTwice = false;
            if (ctl && k == Keys.C) { e.SuppressKeyPress = true; if (term.Copy()) return; ShInterrupt(); return; }
            if (ctl && k == Keys.V) { e.SuppressKeyPress = true; ShPaste(); return; }
            if (ctl && k == Keys.L) { e.SuppressKeyPress = true; term.ClearScreen(); ShPrompt(); return; }
            if (ctl && k == Keys.U) { e.SuppressKeyPress = true; term.Input = inp.Substring(c); term.Caret = 0; term.Invalidate(); return; }
            if (ctl && k == Keys.K) { e.SuppressKeyPress = true; term.Input = inp.Substring(0, c); term.Invalidate(); return; }
            if (ctl && k == Keys.A) { e.SuppressKeyPress = true; term.Caret = 0; term.Invalidate(); return; }
            if (ctl && k == Keys.E) { e.SuppressKeyPress = true; term.Caret = inp.Length; term.Invalidate(); return; }
            if (ctl && (k == Keys.W || k == Keys.Back)) { e.SuppressKeyPress = true; int a = c; while (a > 0 && inp[a - 1] == ' ') a--; while (a > 0 && inp[a - 1] != ' ' && inp[a - 1] != '/') a--; term.Input = inp.Remove(a, c - a); term.Caret = a; term.Invalidate(); return; }
            if (k == Keys.PageUp || k == Keys.PageDown) { e.SuppressKeyPress = true; term.ScrollPage(k == Keys.PageUp ? 1 : -1); return; }
            switch (k)
            {
                case Keys.Enter: e.SuppressKeyPress = true; ShEnter(); return;
                case Keys.Back: e.SuppressKeyPress = true; if (c > 0) { term.Input = inp.Remove(c - 1, 1); term.Caret--; term.Invalidate(); } return;
                case Keys.Delete: e.SuppressKeyPress = true; if (c < inp.Length) { term.Input = inp.Remove(c, 1); term.Invalidate(); } return;
                case Keys.Left: e.SuppressKeyPress = true; if (c > 0) { term.Caret = e.Control ? Math.Max(0, inp.LastIndexOf(' ', Math.Max(0, c - 2)) + 1) : c - 1; term.Invalidate(); } return;
                case Keys.Right: e.SuppressKeyPress = true; if (c < inp.Length) { if (e.Control) { int n = inp.IndexOf(' ', c + 1); term.Caret = n < 0 ? inp.Length : n; } else term.Caret = c + 1; term.Invalidate(); } return;
                case Keys.Home: e.SuppressKeyPress = true; term.Caret = 0; term.Invalidate(); return;
                case Keys.End: e.SuppressKeyPress = true; term.Caret = inp.Length; term.Invalidate(); return;
                case Keys.Escape: e.SuppressKeyPress = true; if (inp == "" && shFg == null) { SelectNextControl(term, true, true, true, true); return; }   /* hunters11 ML-8: a background job no longer holds Esc */ term.Input = ""; term.Caret = 0; term.Invalidate(); return;   /* hunters10 H-1: Esc on an empty line leaves the shell (a second Esc then works as everywhere else) */
                case Keys.Tab: e.SuppressKeyPress = true; if (shAskWait == null) ShComplete(); return;
                case Keys.Up: case Keys.Down:
                    e.SuppressKeyPress = true; if (shAskWait != null || shHist.Count == 0) return;
                    if (shHi < 0 && k == Keys.Up) shDraft = inp;
                    shHi = k == Keys.Up ? (shHi < 0 ? shHist.Count - 1 : Math.Max(0, shHi - 1)) : (shHi < 0 ? -1 : shHi + 1);
                    if (shHi >= shHist.Count || shHi < 0) { shHi = -1; term.Input = shDraft ?? ""; shDraft = null; } else { string raw; term.Input = shHistRaw.TryGetValue(shHist[shHi], out raw) ? raw : shHist[shHi]; }   /* hunters11 shell ML-3: Up brings back what you typed, the screen and `history` keep the masked form */
                    term.Caret = term.Input.Length; term.Invalidate(); return;
            }
        }
        // the window closed: every command is told to stop, and a question or an editor waiting on the screen lets go (their threads
        // would wait for ever otherwise, holding the closed window)
        readonly ManualResetEvent shQuit = new ManualResetEvent(false);
        void ShQuit()
        {
            shQuit.Set();
            var all = new List<ShJob>(); if (shFg != null) all.Add(shFg); lock (shJobs) all.AddRange(shJobs);
            foreach (var j in all) { j.Cancel = true; j.CancelAt = DateTime.UtcNow; lock (j.Runs) foreach (var r in j.Runs) r.Stop = true; }
#pragma warning disable 420
            var w = Interlocked.Exchange(ref shAskWait, null);
#pragma warning restore 420
            if (w != null) { shAskAnswer = null; try { w.Set(); } catch (ObjectDisposedException) { } }
        }
        void ShInterrupt()
        {
            var fg = shFg;
            var aw = shAskWait != null ? TakeAsk() : null; if (aw != null) { shAskAnswer = null; var w = aw; term.Write((term.Secret ? new string('*', term.Input.Length) : ShMasked(term.Input)) + "^C\n", ShDim); term.Input = ""; term.Caret = 0; w.Set(); return; }
            if (fg != null)
            {
                // #34: let go means let go - nothing more from it reaches the screen or a file
                if (fg.Cancel && (DateTime.UtcNow - fg.CancelAt).TotalSeconds > 2) { fg.Abandoned = true; term.EndLive(); term.Write("^C again - let go of it: it may still finish out of sight, but nothing more from it is shown or written\n", ShAmber); ShFinishFg(fg, 130); return; }
                fg.Cancel = true; fg.CancelAt = DateTime.UtcNow; lock (fg.Runs) foreach (var r in fg.Runs) r.Stop = true; term.Write("^C\n", ShAmber); return;
            }
            term.Write(ShMasked(term.Input) + "^C\n", ShDim); term.Input = ""; term.Caret = 0; ShPrompt();   /* hunters11 shell ML-1 */
        }
        void ShEnter()
        {
            string line = term.Input; term.Input = ""; term.Caret = 0; term.Follow(); term.ClearSel();
            ShSubmit(line);
        }
        readonly Queue<string> shQueue = new Queue<string>();   /* lines entered while a command runs: each stays its own line */
        void ShDropQueue() { while (shQueue.Count > 0) term.Write("not run: " + ShMasked(shQueue.Dequeue()).Replace("\n", " ; ") + "\n", ShDim); }
        void ShSubmit(string line)
        {
            term.Follow(); term.ClearSel();
            var aw = shAskWait != null ? TakeAsk() : null; if (aw != null) { term.Write(term.Secret ? new string('*', line.Length) + "\n" : line + "\n", ShFg); shAskAnswer = line; var w = aw; term.Secret = false; term.ShowInput = false; term.Invalidate(); w.Set(); return; }
            // hunters11 shell ML-5: never lost. 22 Dec: it waited in the input line, where the next typing was added to it and one garbage command ran
            if (shFg != null) { if (line.Trim() != "") { if (shQueue.Count >= 50) { term.Input = line; term.Caret = line.Length; term.Flash("50 lines are waiting already - this one stays here"); } else { shQueue.Enqueue(line); term.Flash(shQueue.Count + (shQueue.Count == 1 ? " line runs" : " lines run, one by one,") + " after this command; Ctrl+C stops it and forgets them"); } } return; }
            // the line as typed goes on the screen right after the prompt (secrets as ****)
            term.NumberStop();   /* the typed line isn't numbered; what the command writes is, from 1 */
            var p = term.PromptSegs; foreach (var sg in p) term.Write(sg.T, sg.C);
            string shown = ShMasked(line); term.Write(shown.Replace("\n", "\n  │ ") + "\n", ShFg);   /* 17 Dec: "> " read as "still waiting for input" */
            line = line.Trim(); shHi = -1; shDraft = null;
            if (line == "") { ShPrompt(); return; }
            {   /* 14 Dec: a copied prompt (user@host:~$, PS C:\>, A:node#) or a placeholder (..., <file>) - explained, not run */
                var ls = line.Split('\n'); string why0 = null; var fixedL = new List<string>();
                foreach (var l0 in ls) { string w; string f0 = CopiedPrompt(l0, out w); if (f0 != null && why0 == null) why0 = w; fixedL.Add(f0 ?? l0); }
                if (why0 != null)
                {
                    ShDropQueue();
                    term.Write("Not run: " + why0 + ".\n", ShAmber);
                    string fx = string.Join("\n", fixedL);
                    if (fixedL.Count == 1) { term.Write("Check the line below and press Enter to run it.\n", ShDim); ShPrompt(); term.Input = fx; term.Caret = fx.Length; term.Invalidate(); }
                    else { shPasteBlock = fx; foreach (var l1 in fixedL.Take(14)) term.Write("  │ " + ShScrub(ShMasked(l1)) + "\n", ShDim); term.Write("Without the prompts: Enter runs them · Esc cancels\n", ShAmber); ShPrompt(); }
                    return;
                }
            }
            term.NumberStart();
            string hist = shown.Replace("\n", " ; ").Replace("do ;", "do").Replace("then ;", "then").Replace("else ;", "else");   /* history keeps it on one line */
            shHist.Remove(hist); shHist.Add(hist); if (shHist.Count > 500) { shHistRaw.Remove(shHist[0]); shHist.RemoveAt(0); }
            string rawOne = line.Replace("\n", " ; ").Replace("do ;", "do").Replace("then ;", "then").Replace("else ;", "else");   /* memory only, never saved */
            if (rawOne != hist) shHistRaw[hist] = rawOne; else shHistRaw.Remove(hist);
            var job = new ShJob { Id = 0, Cmd = hist, Started = DateTime.UtcNow }; shNow = null; shNowAt = DateTime.UtcNow; shFg = job; term.ShowInput = false; term.Invalidate();
            var t = new Thread(() =>
            {
                int ex = 0;
                try { ex = ShRunText(line, new ShCtx { Job = job, Out = new ShOut { Job = job } }); }
                catch (ShCancel) { ex = 130; }
                catch (OutOfMemoryException) { GC.Collect(); SW("shell: ran out of memory - that command was stopped (AdeeboMeter carries on)\n", ShRed); ex = 2; }   /* #10: never the whole app */
                catch (Exception e2) { Program.Log("shell: " + e2); SW("shell: " + e2.Message + "\n", ShRed); ex = 2; }
                Ui(delegate { if (shFg == job) ShFinishFg(job, ex); });
            }, 16 * 1024 * 1024) { IsBackground = true, Name = "adeeboshell" };   /* a deep script has room; nesting is still capped (#56) */
            t.Start();
        }
        // what the foreground line is doing right now - the status line under a quiet command reads these
        volatile string shNow; DateTime shNowAt; int shSpin;
        void ShStatusTick()
        {
            var fg = shFg; if (fg == null || fg.Abandoned || term == null) { if (term != null) term.ClearStatus(); return; }
            if (term.StatusOn == false && (DateTime.UtcNow - term.LastWrite).TotalSeconds < 1.5) return;   /* output is flowing: no need */
            if (!term.CanStatus) return;
            string now = shNow ?? fg.Cmd; int all = (int)(DateTime.UtcNow - fg.Started).TotalSeconds, step = (int)(DateTime.UtcNow - shNowAt).TotalSeconds;
            string spin = "⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏".Substring(shSpin++ % 10, 1);
            var row = new List<TermView.Seg> { new TermView.Seg(spin + " ", ShCyan), new TermView.Seg("running: ", ShDim), new TermView.Seg(now, ShFg),
                new TermView.Seg("  ·  " + step + " s" + (all - step > 1 ? "  ·  " + all + " s in all" : "") + "  ·  Ctrl+C stops", ShDim) };
            term.Status(row);
        }
        void ShFinishFg(ShJob job, int ex)
        {
            job.Done = true; job.Exit = ex; shMain.LastExit = ex; if (shFg == job) shFg = null;
            term.EndLive(); if (!term.AtLineStart) term.Write("\n", ShFg);
            if (job.Cancel) ShDropQueue();
            ShPrompt();
            if (shQueue.Count > 0 && !IsDisposed && !shQuit.WaitOne(0)) ShSubmit(shQueue.Dequeue());
        }
        // a question from a running command (y/N, read): the answer comes back on the next Enter
        static readonly HashSet<string> ShKeywords = new HashSet<string> { "if", "then", "else", "elif", "fi", "for", "while", "until", "do", "done", "case", "esac", "in", "function", "time", "!", "{", "}", "[[", "]]" };
        string ShAsk(string q, bool secret) { bool late; return ShAsk(q, secret, -1, out late); }
        // hunters11 L-10: read -t - the question goes away after the time, the answer is "nothing" and late is set
        string ShAsk(string q, bool secret, int ms, out bool late)
        {
            var w = new ManualResetEvent(false); shAskAnswer = null; late = false;
            // hunt 19 H3-1: the question is the waiting one from now, not from when the window gets round to showing it - so the time
            // running out (read -t 0, a busy window) takes it back for sure, and a question taken back is never shown
            shAskWait = w;
            Ui(delegate { if (shAskWait != w) return; term.EndLive(); term.Write(q, ShAmber); term.PromptSegs = new List<TermView.Seg>(); term.Secret = secret; term.ShowInput = true; term.Input = ""; term.Caret = 0; term.Invalidate(); });
            if (WaitHandle.WaitAny(new WaitHandle[] { w, shQuit }, ms < 0 ? Timeout.Infinite : ms) == WaitHandle.WaitTimeout)
            {
                // hang hunt 13 Dec: the question is taken back here, on this thread, in one step - Ui() only posts, so the old check ran
                // before the post and was always false, and the command then waited for ever on an answer nobody could give
#pragma warning disable 420
                bool gone = Interlocked.CompareExchange(ref shAskWait, null, w) == w;
#pragma warning restore 420
                if (gone) { late = true; Ui(delegate { if (!term.AtLineStart) term.Write("\n", ShFg); term.Input = ""; term.Caret = 0; term.Secret = false; ShPromptKeepHidden(); }); using (w) { } return null; }
                w.WaitOne(5000);   /* answered at the very moment it ran out: Enter or Ctrl+C took it and sets it at once */
                return shAskAnswer;   /* not disposed: whoever took it may still Set it - the collector closes it */
            }
            using (w) { }
            Ui(delegate { term.Secret = false; ShPromptKeepHidden(); });
            return shAskAnswer;
        }
        // the waiting question, taken by whoever answers it first (Enter, Ctrl+C, or the time running out)
#pragma warning disable 420
        ManualResetEvent TakeAsk() { return Interlocked.Exchange(ref shAskWait, null); }
#pragma warning restore 420
        void ShPromptKeepHidden() { term.PromptSegs = ShPromptSegs(); term.ShowInput = shFg == null; term.Invalidate(); }

        // ---------- secrets never shown (shared secret, community, password, code boxes). Carry-over C2: every place a command can
        // start - after ; | && || &, after time / then / do / else / !, after NAME=value, and inside $( ) - not only the first word.
        string ShMasked(string line)
        {
            if (shTools == null || string.IsNullOrEmpty(line)) return ShScrub(line);
            List<Tok> a; try { a = Lex(line); } catch (FormatException) { return ShScrub(line); }
            bool any = false, cmdPos = true;
            for (int i = 0; i < a.Count; i++)
            {
                var tk = a[i];
                if (tk.Op != null) { cmdPos = tk.Op == ";" || tk.Op == "|" || tk.Op == "&&" || tk.Op == "||" || tk.Op == "&"; continue; }
                if (tk.W.IndexOf('\u0005') >= 0) tk.W = Regex.Replace(tk.W, "\u0005([^\u0006]*)\u0006", m => { string inner = ShMasked(m.Groups[1].Value); if (inner != m.Groups[1].Value) any = true; return "\u0005" + inner + "\u0006"; });
                if (!cmdPos) continue;
                if (!tk.Q && (tk.W == "time" || tk.W == "then" || tk.W == "do" || tk.W == "else" || tk.W == "!" || tk.W == "if" || tk.W == "while" || tk.W == "nohup" || Regex.IsMatch(tk.W, @"^[A-Za-z_][A-Za-z0-9_]*(\[[^\]]*\])?\+?="))) continue;   /* hunters17 shell L2: X+=1 and a[0]=v are assignments too */
                cmdPos = false;
                var t = shTools.FirstOrDefault(x => string.Equals(x.Id, tk.W, StringComparison.OrdinalIgnoreCase)); if (t == null) continue;
                int box = 0;
                for (int j = i + 1; j < a.Count && a[j].Op == null; j++) { if (a[j].W == "--yes" || a[j].W == "-y") continue; if (box < t.Inputs.Length && SecretInput(t.Inputs[box]) && a[j].W != "" && a[j].W != "-") { a[j].W = "****"; a[j].Q = false; any = true; } box++; }
            }
            return ShScrub(any ? Unlex(a) : line);
        }
        // security recheck L-1: secrets typed for other programs never reach the screen, history, Copy or Save-log -
        // an Authorization / Bearer value, NAME=value for token-, key-, secret- and password-like names, --token value, and user:password@ in an address
        // hunt 19 T2-3: a network share is never looked at to decide what an input is (that sends your Windows sign-in to it)
        static bool LocalPathExists(string p) { if (string.IsNullOrEmpty(p) || NetPath.Is(p)) return false; try { return File.Exists(p) || Directory.Exists(p); } catch (Exception e) { if (e is OutOfMemoryException) throw; return false; } }
        static readonly Regex ScrubAuth = new Regex(@"(?i)\b(authorization\s*:\s*(?:bearer|basic|token|digest|negotiate)?\s*|bearer\s+|x-api-key\s*:\s*|api-key\s*:\s*)([^\s""'\\;|&]{4,})", RegexOptions.Compiled);
        static readonly Regex ScrubVar = new Regex(@"(?i)\b([A-Za-z0-9_]*(?:token|secret|passw(?:or)?d|pwd|api_?key|apikey|access_?key|private_?key|auth_?token|authorization|credentials?)[A-Za-z0-9_]*=)(""[^""]*""|'[^']*'|[^\s;|&]+)", RegexOptions.Compiled);
        static readonly Regex ScrubFlag = new Regex(@"(?i)((?:--?(?:token|password|passwd|pass|secret|api-?key|auth|access-key|client-secret|user|proxy-user)|-u|-U)(?:=|\s+))(""[^""]*""|'[^']*'|[^\s;|&-][^\s;|&]*)", RegexOptions.Compiled);
        // hunt 19 H7-4: the joined forms curl also takes - -uuser:pass, -bSESSION=abc, --cookie=..., -d{...}, -Hvalue
        static readonly Regex ScrubJoined = new Regex(@"(?<=^|\s)(-[uU]|--(?:user|proxy-user|cookie|header|data(?:-raw|-binary|-urlencode)?|form)=)(""[^""]*""|'[^']*'|\S+)", RegexOptions.Compiled);
        static readonly Regex ScrubCurlShort = new Regex(@"(?<=^|\s)(-[bdHF]\s*)(""[^""]*""|'[^']*'|\S+)", RegexOptions.Compiled);   /* only on a curl or wget line: cut -d, grep -F mean other things */
        static readonly Regex CurlLine = new Regex(@"(?i)\b(curl|wget)\b", RegexOptions.Compiled);
        static readonly Regex ScrubSpaced = new Regex(@"(?i)(?<=^|\s)((?:--(?:cookie|header|data(?:-raw|-binary|-urlencode)?|form))\s+)(""[^""]*""|'[^']*'|\S+)", RegexOptions.Compiled);
        static readonly Regex ScrubUrl = new Regex(@"(?i)(\b[a-z][a-z0-9+.-]*://[^\s/:@]+:)([^\s/@]+)(@)", RegexOptions.Compiled);
        // 19 Dec (T13-5): what leaves the terminal (copy, saved log) carries no escape sequences or control characters - pasted
        // into another terminal, an OSC or ANSI sequence would act there
        static readonly Regex ShEsc = new Regex(@"\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)|\x1B\[[0-?]*[ -/]*[@-~]|\x1B[@-_]|\x9B[0-?]*[ -/]*[@-~]", RegexOptions.Compiled);
        internal static string ShPlain(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            s = ShEsc.Replace(s, "");
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) if (c >= 0x20 && !(c >= 0x7F && c < 0xA0) || c == '\t' || c == '\n' || c == '\r') sb.Append(c);
            return sb.ToString();
        }
        static readonly Regex ScrubCred = new Regex(@"(?i)\b([A-Za-z0-9_]*(?:authorization|credentials?)=)(""[^""]*""|'[^']*'|[^\s;|&]+)", RegexOptions.Compiled);
        internal static string ShScrub(string s) { return ShScrub(s, true); }
        /* vars off: redact judges name=value itself (Masker) - max_tokens=4096 and PWD=/home/bob are no secrets */
        static string ShScrub(string s, bool vars)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            s = ScrubAuth.Replace(s, m => m.Groups[1].Value + "****");
            if (!vars) s = ScrubCred.Replace(s, m => m.Groups[1].Value + "****");
            else s = ScrubVar.Replace(s, m => m.Groups[2].Value == "****" ? m.Value : m.Groups[1].Value + "****");
            s = ScrubFlag.Replace(s, m => m.Groups[1].Value + "****");
            s = ScrubJoined.Replace(s, m => m.Groups[2].Value.Contains("****") ? m.Value : m.Groups[1].Value + "****");
            s = ScrubSpaced.Replace(s, m => m.Groups[2].Value.Contains("****") ? m.Value : m.Groups[1].Value + "****");
            if (CurlLine.IsMatch(s)) s = ScrubCurlShort.Replace(s, m => m.Groups[2].Value.Contains("****") ? m.Value : m.Groups[1].Value + "****");
            s = ScrubUrl.Replace(s, m => m.Groups[1].Value + "****" + m.Groups[3].Value);
            return s;
        }
        static string Unlex(IEnumerable<Tok> a)
        {
            return string.Join(" ", a.Select(z =>
            {
                if (z.Op != null) return z.Op == ";" ? ";" : z.Op;
                string w = Regex.Replace(z.W, "\u0005([^\u0006]*)\u0006", "$$($1)"); w = Regex.Replace(w, "\u0007([^\u0006]*)\u0006", "$$(($1))"); w = w.Replace('\u0001', '$').Replace("\u0010", "");
                return z.Q || w.Contains(" ") || w == "" ? "\"" + w.Replace("\"", "\\\"") + "\"" : w;
            }));
        }

        // =====================================================================================================================
        // the language: words, operators, and the structures scripts use (for / while / if)
        // In a word: \u0001 is a literal $ ('...' or \$), \u0005...\u0006 a $(command), \u0007...\u0006 a $((sum)).
        sealed class Tok { public string W, Op, M, Delim; public bool Q, Here, Raw, Strip, Tight /* a ( right after another */; public List<Tok> Arr; }   /* Here: a here-document's text (Raw: <<'EOF', nothing expanded; Strip: <<-EOF)   // M: per character of W, '1' where it was quoted (case patterns)   // Arr: the words of a=( ... ) */
        // Hunt3: an earlier word of this command is a pasted Windows path (C:/...) - so a \ inside a later word is that path's \, not an escape
        static bool WinPathBefore(List<Tok> l) { for (int k = l.Count - 1; k >= 0 && l[k].Op == null; k--) if (l[k].W != null && l[k].W.Length >= 3 && char.IsLetter(l[k].W[0]) && l[k].W[1] == ':' && l[k].W[2] == '/') return true; return false; }
        internal static List<string> LexWords(string s) { return Lex(s).Where(t => t.Op == null).Select(t => t.W).ToList(); }   /* for the self-test */
        static List<Tok> Lex(string s)
        {
            var l = new List<Tok>(); var sb = new StringBuilder(); var pm = new StringBuilder(); bool had = false, q = false, lit = false; char quote = '\0';
            // 29 Nov: inside [[ ]] && || < > ( ) are words of the test, not pipes or redirects; here-documents wait for their lines
            bool inDbl = false; var pendingHd = new List<Tok>();
            Action pad = () => { while (pm.Length < sb.Length) pm.Append(lit ? '1' : '0'); };
            Action flush = () => { pad(); if (sb.Length > 0 || had) { var tk = new Tok { W = sb.ToString(), Q = q, M = pm.ToString() }; l.Add(tk); if (!q && tk.W == "[[") inDbl = true; else if (!q && tk.W == "]]") inDbl = false; } sb.Clear(); pm.Clear(); had = false; q = false; };
            // round 6 M-3: where quoting starts or stops right after a $name, a mark ends the name there ("$f"bak is $f then bak,
            // not $fbak) - Subst takes the mark out again
            Action edge = () => { if (sb.Length > 1 && System.Text.RegularExpressions.Regex.IsMatch(sb.ToString(), @"\$[A-Za-z_][A-Za-z0-9_]*$")) sb.Append('\u0010'); };
            for (int i = 0; i < s.Length; i++)
            {
                pad(); lit = quote != '\0';   /* what this round appends is quoted if it's inside quotes */
                char ch = s[i];
                // $(command), `command`, $((math)): kept whole for Expand
                if (quote != '\'' && ((ch == '$' && i + 1 < s.Length && s[i + 1] == '(') || ch == '`'))
                {
                    int end;
                    if (ch == '`') { end = -1; for (int j = i + 1; j < s.Length; j++) { if (s[j] == '\\') { j++; continue; } if (s[j] == '`') { end = j; break; } } if (end < 0) throw new FormatException("a ` isn't closed"); sb.Append('\u0005').Append(s, i + 1, end - i - 1).Append('\u0006'); i = end; had = true; continue; }
                    if (i + 2 < s.Length && s[i + 2] == '(' && (end = MathEnd(s, i + 3)) > 0) { sb.Append('\u0007').Append(s, i + 3, end - i - 3).Append('\u0006'); i = end + 1; had = true; continue; }
                    if ((end = ParenEnd(s, i + 2)) < 0) throw new FormatException("a $( isn't closed");
                    sb.Append('\u0005').Append(s, i + 2, end - i - 2).Append('\u0006'); i = end; had = true; continue;
                }
                // $'a\tb': the escapes are read, nothing in it is expanded (it was taken for the variable $a)
                if (quote == '\0' && ch == '$' && i + 1 < s.Length && s[i + 1] == '\'')
                {
                    int e = i + 2; while (e < s.Length && s[e] != '\'') e += s[e] == '\\' ? 2 : 1;
                    if (e >= s.Length) throw new FormatException("a $' isn't closed");
                    bool cut; string v = Escapes(s.Substring(i + 2, e - i - 2), true, out cut); if (Regex.IsMatch(v, "[\u0000\u0001\u0005-\u0008\u000E-\u0010]")) throw new FormatException("$'...' with that control character isn't here - printf can write it"); /* the shell's own marks in a word */ v = v.Replace('$', '\u0001'); pad(); edge(); lit = true; sb.Append(v); pad(); lit = false; had = true; q = true; i = e; continue;
                }
                // round 6 D2-4: ${...} is one piece, spaces and nested ${} included (${x:-hello world}, ${x:-${y}})
                if (quote == '\0' && ch == '$' && i + 1 < s.Length && s[i + 1] == '{')
                {
                    int depth = 0, j = i + 1; for (; j < s.Length; j++) { if (s[j] == '{') depth++; else if (s[j] == '}' && --depth == 0) break; }
                    if (j < s.Length) { sb.Append(s, i, j - i + 1); i = j; had = true; continue; }
                }
                if (quote != '\0')
                {
                    if (ch == quote) { quote = '\0'; pad(); edge(); continue; }
                    if (quote == '"' && ch == '\\' && i + 1 < s.Length && "\"\\$`".IndexOf(s[i + 1]) >= 0) { char n2 = s[++i]; sb.Append(n2 == '$' ? '\u0001' : n2); continue; }
                    if (quote == '"' && ch == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { i++; continue; }
                    if (quote == '\'' && ch == '$') { sb.Append('\u0001'); continue; }
                    sb.Append(ch); continue;
                }
                if (inDbl && sb.Length == 0 && !had && l.Count > 0 && l[l.Count - 1].W == "=~" && ch != ' ' && ch != '\t' && ch != '\n')
                {
                    var rb = new StringBuilder(); char qc = '\0'; int j = i;
                    for (; j < s.Length; j++) { char cj = s[j]; if (qc != '\0') { if (cj == qc) qc = '\0'; else rb.Append(cj); continue; } if (cj == '\'' || cj == '"') { qc = cj; continue; } if (cj == ' ' || cj == '\t' || cj == '\n') break; if (cj == '\\' && j + 1 < s.Length) { rb.Append(cj).Append(s[++j]); continue; } rb.Append(cj); }
                    l.Add(new Tok { W = rb.ToString(), Q = true }); i = j - 1; continue;
                }
                if (ch == '"' || ch == '\'') { edge(); quote = ch; had = true; q = true; continue; }
                if (ch == '\\' && sb.Length >= 2 && char.IsLetter(sb[0]) && sb[1] == ':' && (sb.Length == 2 || sb[2] == '/')) { sb.Append('/'); had = true; continue; }   /* hunters17 / Adeeb 1 Dec: a pasted Windows path (C:\Users\me\Documents) keeps its backslashes, as / */
                if (ch == '\\' && sb.Length > 0 && i + 1 < s.Length && (char.IsLetterOrDigit(s[i + 1]) || "._-(".IndexOf(s[i + 1]) >= 0) && WinPathBefore(l)) { sb.Append('/'); had = true; continue; }   /* Hunt3: the words after a space in a pasted path (C:\Program Files\Common Files) keep theirs too - "Files\Common" became "FilesCommon" */
                if (ch == '\\' && i + 1 < s.Length) { char n2 = s[++i]; if (n2 == '\n') continue; edge(); pad(); lit = true; sb.Append(n2 == '$' ? '\u0001' : n2); had = true; q = true; continue; }
                if (ch == '#' && sb.Length == 0 && !had) { while (i + 1 < s.Length && s[i + 1] != '\n') i++; continue; }   /* a comment: to the end of its line only (#1) */
                if (ch == ' ' || ch == '\t') { flush(); continue; }
                if (ch == '\n')
                {
                    flush(); l.Add(new Tok { Op = ";" });
                    if (pendingHd.Count > 0)
                    {
                        int p = i + 1;
                        foreach (var hd in pendingHd)
                        {
                            var body = new StringBuilder(); bool closed = false;
                            while (p <= s.Length)
                            {
                                int e = s.IndexOf('\n', p); string line = e < 0 ? s.Substring(p) : s.Substring(p, e - p); p = e < 0 ? s.Length + 1 : e + 1;
                                string chk = line.TrimEnd('\r'); if (hd.Strip) chk = chk.TrimStart('\t');
                                if (chk == hd.Delim) { closed = true; break; }
                                body.Append(hd.Strip ? line.TrimEnd('\r').TrimStart('\t') : line.TrimEnd('\r')).Append('\n'); if (e < 0) break;
                            }
                            if (!closed) throw new FormatException("here-document: no line saying " + hd.Delim + " to end it");
                            hd.W = body.ToString();
                        }
                        pendingHd.Clear(); i = p - 1;
                    }
                    continue;
                }
                string two = i + 1 < s.Length ? s.Substring(i, 2) : "";
                if (inDbl && (two == "&&" || two == "||")) { flush(); l.Add(new Tok { W = two }); i++; continue; }
                if (inDbl && (ch == '<' || ch == '>' || ch == '(' || ch == ')')) { flush(); l.Add(new Tok { W = ch.ToString() }); continue; }
                // 29 Nov: <<< word (a here-string) and <<EOF ... EOF (a here-document; <<-EOF drops leading tabs, <<'EOF' expands nothing)
                if (ch == '<' && i + 2 < s.Length && s[i + 1] == '<' && s[i + 2] == '<') { flush(); l.Add(new Tok { Op = "<<<" }); i += 2; continue; }
                if (two == "<<")
                {
                    int j = i + 2; bool strip = false, raw = false; if (j < s.Length && s[j] == '-') { strip = true; j++; }
                    while (j < s.Length && (s[j] == ' ' || s[j] == '\t')) j++;
                    var dl = new StringBuilder();
                    while (j < s.Length && " \t\n;|&<>()".IndexOf(s[j]) < 0) { char cj = s[j]; if (cj == '\'' || cj == '"') { raw = true; int e = s.IndexOf(cj, j + 1); if (e < 0) throw new FormatException("a " + cj + " isn't closed"); dl.Append(s, j + 1, e - j - 1); j = e + 1; continue; } if (cj == '\\') { raw = true; j++; continue; } dl.Append(cj); j++; }
                    if (dl.Length == 0) throw new FormatException("<< needs a word that ends the here-document, e.g. <<EOF");
                    flush(); l.Add(new Tok { Op = "<<" }); var hdt = new Tok { W = "", Q = true, Here = true, Raw = raw, Strip = strip, Delim = dl.ToString() }; l.Add(hdt); pendingHd.Add(hdt); i = j - 1; continue;
                }
                if (ch == '2' && sb.Length == 0 && !had && two == "2>")   /* 2> 2>> 2>&1: where the errors go */
                {
                    flush(); string rest = s.Substring(i);
                    if (rest.StartsWith("2>&2", StringComparison.Ordinal)) { i += 3; }   /* round 6: errors to errors - nothing to do */
                    else if (rest.StartsWith("2>&1", StringComparison.Ordinal)) { l.Add(new Tok { Op = "2>&1" }); i += 3; }
                    else if (rest.StartsWith("2>>", StringComparison.Ordinal)) { l.Add(new Tok { Op = "2>>" }); i += 2; }
                    else { l.Add(new Tok { Op = "2>" }); i += 1; }
                    continue;
                }
                if (two == "&>") { flush(); l.Add(new Tok { Op = "&>" }); i++; continue; }
                // round 6 D2-7: 1>&2 and 1>&1 - the 1 is the stream's number, not an argument
                if (two == ">&" && sb.Length == 1 && sb[0] == '1' && !q && pm.ToString().IndexOf('1') < 0) { sb.Clear(); pm.Clear(); had = false; }
                if (two == ">&" && i + 2 < s.Length && s[i + 2] == '2') { flush(); l.Add(new Tok { Op = ">&2" }); i += 2; continue; }   /* #21: this output goes the errors' way */
                if (two == ">&" && i + 2 < s.Length && s[i + 2] == '1') { flush(); i += 2; continue; }
                if (two == "&&" || two == "||" || two == ">>") { flush(); l.Add(new Tok { Op = two }); i++; continue; }
                if (two == ";;") { flush(); l.Add(new Tok { Op = ";;" }); i++; continue; }   /* the end of a case arm */
                if (ch == '|' || ch == ';' || ch == '&' || ch == '>' || ch == '<' || ch == '(' || ch == ')') { flush(); l.Add(new Tok { Op = ch.ToString(), Tight = ch == '(' && i > 0 && s[i - 1] == '(' }); continue; }
                sb.Append(ch);
            }
            if (quote != '\0') throw new FormatException("a " + quote + " isn't closed");   /* #51: a syntax error, not plausible output */
            if (pendingHd.Count > 0) throw new FormatException("here-document: its text goes on the lines after, ending with a line saying " + pendingHd[0].Delim);
            flush(); return l;
        }
        // the ) that closes a $( - quotes and nested ( ) respected; -1 when it never closes
        static int ParenEnd(string s, int from)
        {
            int depth = 1; char q = '\0';
            for (int j = from; j < s.Length; j++)
            {
                char ch = s[j];
                if (q != '\0') { if (ch == q) q = '\0'; else if (ch == '\\' && q == '"') j++; continue; }
                if (ch == '\'' || ch == '"') { q = ch; continue; }
                if (ch == '\\') { j++; continue; }
                if (ch == '(') depth++; else if (ch == ')' && --depth == 0) return j;
            }
            return -1;
        }
        // the first ) of the )) that closes a $((
        static int MathEnd(string s, int from)
        {
            int depth = 0;
            for (int j = from; j < s.Length; j++) { if (s[j] == '(') depth++; else if (s[j] == ')') { if (depth == 0) return j + 1 < s.Length && s[j + 1] == ')' ? j : -1; depth--; } }
            return -1;
        }
        abstract class Node { }
        sealed class NCmd : Node { public List<Tok> Words = new List<Tok>(); }
        sealed class NPipe : Node { public List<Node> Cmds = new List<Node>(); public bool Bg, Not; public string Text; }   /* a stage: a command, or a whole for/while/if (for ... done | sort) */
        sealed class NAndOr : Node { public List<Node> Parts = new List<Node>(); public List<string> Ops = new List<string>(); }
        sealed class NSeq : Node { public List<Node> Items = new List<Node>(); }
        sealed class NFor : Node { public string Var; public List<Tok> In = new List<Tok>(); public NSeq Body; }
        sealed class NWhile : Node { public NSeq Cond, Body; public bool Until; }
        sealed class NIf : Node { public List<NSeq> Conds = new List<NSeq>(), Bodies = new List<NSeq>(); public NSeq Else; }
        sealed class NCase : Node { public Tok Word; public List<KeyValuePair<List<Tok>, NSeq>> Arms = new List<KeyValuePair<List<Tok>, NSeq>>(); }
        sealed class NFunc : Node { public string Name; public Node Body; }
        sealed class NGroup : Node { public NSeq Body; }       /* { ...; } - in this shell */
        sealed class NSubshell : Node { public NSeq Body; }    /* ( ... ) - in a copy of it */
        sealed class NRedir : Node { public Node Inner; public List<Tok> Redirs = new List<Tok>(); }   /* for ... done > file (#9) */
        static bool NeedsTarget(string op) { return op == ">" || op == ">>" || op == "<" || op == "2>" || op == "2>>" || op == "&>" || op == "<<" || op == "<<<"; }
        static bool IsRedir(string op) { return op != null && (NeedsTarget(op) || op == "2>&1" || op == ">&2"); }
        sealed class Parser
        {
            readonly List<Tok> t; int i, depth;
            public Parser(List<Tok> toks) { t = toks; }
            bool Sep() { return i < t.Count && t[i].Op == ";"; }
            bool Kw(params string[] k) { return i < t.Count && t[i].Op == null && !t[i].Q && k.Contains(t[i].W); }
            string Expect(params string[] k) { if (!Kw(k)) throw new FormatException("expected " + string.Join(" or ", k) + (i < t.Count ? " near '" + (t[i].Op ?? t[i].W) + "'" : " at the end")); return t[i++].W; }
            void Deeper() { if (++depth > 120) throw new FormatException("nested more than 120 deep"); }   /* #56 */
            public NSeq List(params string[] stop)
            {
                var s = new NSeq();
                while (true)
                {
                    while (Sep()) i++;
                    if (i >= t.Count || Kw(stop) || (t[i].Op != null && stop.Contains(t[i].Op))) return s;
                    int st = i; var stmt = Statement();
                    if (i < t.Count && t[i].Op == "&")   /* #32: anything can go to the background - a loop too */
                    {
                        var p = stmt as NPipe; if (p == null || p.Cmds.Count == 0) p = new NPipe { Cmds = { stmt } };
                        p.Bg = true; p.Text = Unlex(t.GetRange(st, i - st)); s.Items.Add(p); i++;
                    }
                    else
                    {
                        s.Items.Add(stmt);
                        if (i < t.Count && !Sep() && !Kw(stop) && !(t[i].Op != null && stop.Contains(t[i].Op))) throw new FormatException("unexpected '" + (t[i].Op ?? t[i].W) + "'");   /* echo (hi), done foo - but "cmd & next" is fine */
                    }
                }
            }
            Node Statement()
            {
                Deeper();
                var ao = new NAndOr(); ao.Parts.Add(Pipe());
                while (i < t.Count && (t[i].Op == "&&" || t[i].Op == "||")) { ao.Ops.Add(t[i++].Op); while (Sep()) i++; ao.Parts.Add(Pipe()); }
                depth--;
                return ao.Parts.Count == 1 ? ao.Parts[0] : ao;
            }
            NSeq Cond(string word, params string[] stop) { var c = List(stop); if (c.Items.Count == 0) throw new FormatException(word + " needs a condition"); return c; }   /* #54 */
            Node Compound()
            {
                Node n;
                if (Kw("for"))
                {
                    i++; var f = new NFor(); if (i + 1 < t.Count && t[i].Op == "(" && t[i + 1].Op == "(") throw new FormatException("for ((a; b; c)) isn't here - write  for i in $(seq 1 5); do"); if (i >= t.Count || t[i].Op != null) throw new FormatException("for needs a name"); f.Var = t[i++].W;
                    if (Kw("in")) { i++; while (i < t.Count && t[i].Op == null && !Kw("do")) f.In.Add(t[i++]); }
                    else f.In.Add(new Tok { W = "\u0009@" });   /* for x; do: the script's arguments */
                    while (Sep()) i++; Expect("do"); f.Body = List("done"); Expect("done"); n = f;
                }
                else if (Kw("while", "until")) { bool until = t[i].W == "until"; i++; var w = new NWhile { Cond = Cond(until ? "until" : "while", "do"), Until = until }; Expect("do"); w.Body = List("done"); Expect("done"); n = w; }
                else if (Kw("if"))
                {
                    i++; var f = new NIf(); f.Conds.Add(Cond("if", "then")); Expect("then"); f.Bodies.Add(List("elif", "else", "fi"));
                    while (Kw("elif")) { i++; f.Conds.Add(Cond("elif", "then")); Expect("then"); f.Bodies.Add(List("elif", "else", "fi")); }
                    if (Kw("else")) { i++; f.Else = List("fi"); }
                    Expect("fi"); n = f;
                }
                else if (Kw("case"))
                {
                    i++; if (i >= t.Count || t[i].Op != null) throw new FormatException("case needs a word"); var cs = new NCase { Word = t[i++] };
                    while (Sep()) i++; Expect("in");
                    while (true)
                    {
                        while (Sep()) i++;
                        if (Kw("esac")) { i++; break; }
                        if (i >= t.Count) throw new FormatException("case without esac");
                        if (t[i].Op == "(") i++;
                        var pats = new List<Tok>();
                        while (true) { if (i >= t.Count || t[i].Op != null) throw new FormatException("case: a pattern is missing"); pats.Add(t[i++]); if (i < t.Count && t[i].Op == "|") { i++; continue; } break; }
                        if (i >= t.Count || t[i].Op != ")") throw new FormatException("case: expected ) after the pattern");
                        i++; var body = List(";;", "esac"); cs.Arms.Add(new KeyValuePair<List<Tok>, NSeq>(pats, body));
                        if (i < t.Count && t[i].Op == ";;") i++;
                    }
                    n = cs;
                }
                else if (Kw("function") || (i + 2 < t.Count && t[i].Op == null && !t[i].Q && Regex.IsMatch(t[i].W, "^[A-Za-z_][A-Za-z0-9_.-]*$") && t[i + 1].Op == "(" && t[i + 2].Op == ")"))
                {
                    if (Kw("function")) i++;
                    if (i >= t.Count || t[i].Op != null) throw new FormatException("function needs a name");
                    string name = t[i++].W; if (i + 1 < t.Count && t[i].Op == "(" && t[i + 1].Op == ")") i += 2;
                    while (Sep()) i++;
                    if (!Kw("{") && !(i < t.Count && t[i].Op == "(")) throw new FormatException(name + "(): the body goes in { }");
                    return new NFunc { Name = name, Body = Compound() };
                }
                else if (Kw("{")) { i++; var g = List("}"); Expect("}"); n = new NGroup { Body = g }; }
                else if (i + 1 < t.Count && t[i].Op == "(" && t[i + 1].Op == "(" && t[i + 1].Tight) throw new FormatException("(( )) on its own isn't here - write  x=$((x + 1))  or  if [ $x -gt 3 ]");   /* it ran as a subshell inside a subshell: nothing happened, exit 0 */
                else if (i < t.Count && t[i].Op == "(") { i++; var g = List(")"); if (i >= t.Count || t[i].Op != ")") throw new FormatException("a ( isn't closed"); i++; n = new NSubshell { Body = g }; }
                else return Cmd();
                // redirects after done / fi belong to the whole loop or if (#9)
                if (i < t.Count && IsRedir(t[i].Op))
                {
                    var r = new NRedir { Inner = n };
                    while (i < t.Count && IsRedir(t[i].Op)) { var op = t[i++]; r.Redirs.Add(op); if (NeedsTarget(op.Op)) { if (i >= t.Count || t[i].Op != null) throw new FormatException(op.Op + " needs a file name"); r.Redirs.Add(t[i++]); } }
                    return r;
                }
                return n;
            }
            NPipe Pipe()
            {
                int st = i; var p = new NPipe(); while (Kw("!")) { p.Not = !p.Not; i++; }   /* ! cmd: Flow's "doesn't work" is written this way */ p.Cmds.Add(Compound());
                while (i < t.Count && t[i].Op == "|") { i++; while (Sep()) i++; p.Cmds.Add(Compound()); }
                p.Text = Unlex(t.GetRange(st, i - st));
                return p;
            }
            NCmd Cmd()
            {
                var c = new NCmd();
                while (i < t.Count && (t[i].Op == null || IsRedir(t[i].Op)))
                {
                    if (t[i].Op != null && !NeedsTarget(t[i].Op)) { c.Words.Add(t[i++]); continue; }   /* 2>&1, >&2 */
                    if (t[i].Op != null) { var op = t[i++]; if (i >= t.Count || t[i].Op != null) throw new FormatException(op.Op + " needs a file name"); c.Words.Add(op); c.Words.Add(t[i++]); continue; }
                    if (!t[i].Q && Regex.IsMatch(t[i].W, @"^[A-Za-z_][A-Za-z0-9_]*\+?=$") && i + 1 < t.Count && t[i + 1].Op == "(")   /* a=( x y z ) */
                    {
                        var arr = new Tok { W = t[i].W, Arr = new List<Tok>() }; i += 2;
                        while (i < t.Count && t[i].Op != ")") { if (t[i].Op == ";") { i++; continue; } if (t[i].Op != null) throw new FormatException("an array: unexpected '" + t[i].Op + "'"); arr.Arr.Add(t[i++]); }
                        if (i >= t.Count) throw new FormatException("an array's ( isn't closed"); i++; c.Words.Add(arr); continue;
                    }
                    c.Words.Add(t[i++]);
                }
                if (c.Words.Count == 0) throw new FormatException("a command is missing" + (i < t.Count ? " before '" + (t[i].Op ?? t[i].W) + "'" : ""));
                return c;
            }
        }
        int ShRunText(string text, ShCtx c) { return ShRunText(text, c, "terminal: "); }
        int ShRunText(string text, ShCtx c, string who) { return ShRunText(text, c, who, false); }
        // passExit: a sourced script's exit ends the script that sourced it too (RG-4) - return still ends only the file
        int ShRunText(string text, ShCtx c, string who, bool passExit)
        {
            NSeq prog;
            try { prog = new Parser(Lex(text.Replace("\r", ""))).List(); }
            catch (FormatException fe) { Err(c, who + fe.Message); return 2; }
            try { return Exec(prog, c); }
            catch (ShFlow fl) { if (passExit && fl.Kind == "exit") throw; return fl.Kind == "exit" || fl.Kind == "return" ? fl.Code : 0; }
        }
        int Exec(Node n, ShCtx c)
        {
            if (c.Job.Cancel) return 130;
            var seq = n as NSeq; if (seq != null) { int r = 0; foreach (var it in seq.Items) { if (c.Job.Cancel) return 130; r = Exec(it, c); Env.LastExit = r; } return r; }
            var ao = n as NAndOr;
            if (ao != null) { int r = Exec(ao.Parts[0], c); Env.LastExit = r; for (int k = 0; k < ao.Ops.Count; k++) { if ((ao.Ops[k] == "&&") == (r == 0)) { r = Exec(ao.Parts[k + 1], c); Env.LastExit = r; } } return r; }   /* #7: $? is right inside the chain */
            var f = n as NFor;
            if (f != null)
            {
                if (Env.RO.Contains(f.Var)) { Err(c, "terminal: " + f.Var + ": readonly variable"); return 1; }   /* round 6 D2-6 */
                List<string> items;
                if (f.In.Count == 1 && f.In[0].W == "\u0009@") items = c.Args.ToList();
                else { try { items = Expand(f.In, c).Select(z => z.StartsWith("\u0008", StringComparison.Ordinal) ? z.Substring(1) : z).ToList(); } catch (Exception e) { if (!(e is FormatException || e is DivideByZeroException)) throw; Err(c, "for: " + e.Message); return 1; } }
                int r = 0; loopDepth++;
                try
                {
                    foreach (var w in items)
                    {
                        if (c.Job.Cancel) return 130;
                        lock (Env.Vars) Env.Vars[f.Var] = w;
                        try { r = Exec(f.Body, c); }
                        catch (ShFlow fl) { if (fl.Kind != "break" && fl.Kind != "continue") throw; if (fl.Level > 1) { fl.Level--; throw; } if (fl.Kind == "break") break; }
                    }
                }
                finally { loopDepth--; }
                return r;
            }
            var wh = n as NWhile;
            if (wh != null)
            {
                int r = 0, guard = 0; loopDepth++;
                try
                {
                    while (!c.Job.Cancel && ((Exec(wh.Cond, c) == 0) != wh.Until))
                    {
                        try { r = Exec(wh.Body, c); }
                        catch (ShFlow fl) { if (fl.Kind != "break" && fl.Kind != "continue") throw; if (fl.Level > 1) { fl.Level--; throw; } if (fl.Kind == "break") break; }
                        if (++guard > 100000) { Err(c, (wh.Until ? "until" : "while") + ": stopped after 100,000 rounds"); return 1; }
                    }
                }
                finally { loopDepth--; }
                return c.Job.Cancel ? 130 : r;
            }
            var nf = n as NIf;
            if (nf != null) { for (int k = 0; k < nf.Conds.Count; k++) if (Exec(nf.Conds[k], c) == 0) return Exec(nf.Bodies[k], c); return nf.Else != null ? Exec(nf.Else, c) : 0; }
            var cs = n as NCase;
            if (cs != null)
            {
                string w; try { w = Tilde(Subst(cs.Word.W, c), cs.Word.Q).Replace('\u0001', '$'); } catch (FormatException e) { Err(c, "case: " + e.Message); return 1; }
                foreach (var arm in cs.Arms) foreach (var pat in arm.Key) { string cp; try { cp = CasePattern(pat, c); } catch (FormatException e) { Err(c, "case: " + e.Message); return 1; } catch (ShTooBig e) { Err(c, "case: " + e.Message); return 1; } if (PatternMatch(cp, w)) return Exec(arm.Value, c); }   /* hunters17 shell L3: a pattern's error is the case's, not the whole script's */
                return 0;
            }
            var fn = n as NFunc; if (fn != null) { lock (Env.Vars) Env.Funcs[fn.Name] = fn.Body; return 0; }
            var gr = n as NGroup; if (gr != null) return Exec(gr.Body, c);
            var sh = n as NSubshell; if (sh != null) return InSub(() => { try { return Exec(sh.Body, c); } catch (ShFlow fl) { if (fl.Kind == "exit") return fl.Code; throw; } });
            var rd = n as NRedir;
            if (rd != null) { List<string> w; try { w = Expand(rd.Redirs, c); } catch (FormatException e) { Err(c, "terminal: " + e.Message); return 1; } return ApplyRedirs(w, c, cc => Exec(rd.Inner, cc)); }
            var p = n as NPipe; if (p == null) return 0;
            if (p.Bg) return ShBackground(p, c);
            if (p.Not) { int nr = Exec(new NPipe { Cmds = p.Cmds, Text = p.Text }, c); return c.Job.Cancel ? 130 : nr == 0 ? 1 : 0; }
            if (p.Cmds.Count == 1) return Stage(p.Cmds[0], c);
            // a pipeline: every stage in its own copy of the folder and variables (#8); errors skip the data and go on (#2)
            var inp = c.In; int ex = 0;
            for (int k = 0; k < p.Cmds.Count; k++)
            {
                bool last = k == p.Cmds.Count - 1; var o = last ? c.Out : ShCapture(c); var node = p.Cmds[k]; var cc = c.To(o); cc.In = inp; cc.Sub = true;   /* hunt-5: an exit in a stage ends the stage, never switches the page */
                if (!last && !Starts(node, "tee")) { o.MaxLines = HeadLines(p.Cmds[k + 1]); o.Owner = Thread.CurrentThread; int nx = k + 1; if (o.MaxLines < 0 && Reader(p.Cmds[nx])) { o.AskedAt = DateTime.UtcNow; o.Enough = sofar => Enough(p.Cmds, nx, sofar, c); } }   /* tee's file gets every line */
                ex = InSub(() => { try { return Stage(node, cc); } catch (ShPipeDone) { return 0; } catch (ShFlow fl) { if (fl.Kind == "exit") return fl.Code; throw; } }); if (!last) inp = new ShIn { Rest = o.Cap.ToString() };   /* RG-4: exit in a stage ends that stage, like bash's subshell */
                if (c.Job.Cancel) return 130;
            }
            return ex;
        }
        // 22 Dec: when any reader of a pipe is done, its writer stops (it was head alone). The readers are run on what was written so
        // far: only text commands that change nothing. If one of them stopped before that text ended, more text can't change it.
        static readonly HashSet<string> ShReaders = new HashSet<string> { "head", "grep", "egrep", "fgrep", "sed", "awk", "gawk", "cat", "cut", "tr", "rev", "nl" };
        static bool Reader(Node n)
        {
            var cmd = n as NCmd; if (cmd == null || cmd.Words.Count == 0 || !ShReaders.Contains(cmd.Words[0].W ?? "")) return false;
            return cmd.Words.Where((w, i) => !(w.Op == "2>" && i + 1 < cmd.Words.Count && cmd.Words[i + 1].W == "/dev/null")).All(w => w.Op == null && w.Arr == null && !w.Here && w.W != null && w.W.IndexOfAny(new[] { '\u0005', '\u0007', '`' }) < 0) && !(cmd.Words[0].W == "sed" && cmd.Words.Any(w => w.W != null && w.W.StartsWith("-i", StringComparison.Ordinal) || w.W != null && w.W.StartsWith("--in-place", StringComparison.Ordinal)));
        }
        // the start of its answer is the answer to the start of its text: not a count, a list of files, awk's END or sed's last line ($)
        static bool Passes(Node n)
        {
            var ws = ((NCmd)n).Words.Where(w => w.W != null).ToList(); string w0 = ws[0].W; if (w0 == "awk" || w0 == "gawk") return !ws.Any(w => w.W.Contains("END")); if (w0 == "sed") return !ws.Any(w => w.W.Contains("$"));
            return !w0.EndsWith("grep", StringComparison.Ordinal) || !ws.Skip(1).Any(w => Regex.IsMatch(w.W, "^-[a-zA-Z]*[clLq]") || w.W.StartsWith("--count", StringComparison.Ordinal) || w.W.StartsWith("--files", StringComparison.Ordinal) || w.W.StartsWith("--q", StringComparison.Ordinal) || w.W.StartsWith("--s", StringComparison.Ordinal));
        }
        bool Enough(List<Node> cmds, int from, string sofar, ShCtx c)
        {
            var inp = new ShIn { Rest = sofar };
            for (int j = from; j < cmds.Count && Reader(cmds[j]); j++)
            {
                var o = new ShOut { Cap = new StringBuilder(), Job = c.Job, ErrNull = true }; var cc = c.To(o); cc.In = inp; cc.Sub = true; int ex; var node = cmds[j];
                bool txt = shTextCmd; try { ex = InSub(() => Stage(node, cc)); } catch (ShFlow) { return false; } catch (ShTooBig) { return false; } finally { shTextCmd = txt; }
                if (inp.Early || ex == 2) return true;   /* 2: a wrong option or pattern - no text will change that */
                if (!Passes(node)) return false; inp = new ShIn { Rest = o.Cap.ToString() };
            }
            return false;
        }
        // how many lines the next command of a pipe can use: head, head -5, head -n 5 without a file; -1: it may read them all
        static int HeadLines(Node n)
        {
            var cmd = n as NCmd; if (cmd == null || cmd.Words.Any(w => w.Op != null) || !Starts(n, "head")) return -1;
            var m = Regex.Match(string.Join(" ", cmd.Words.Skip(1).Select(w => w.W)), @"^(?:-n ?|-)?([0-9]{1,6})$"); return cmd.Words.Count == 1 ? 10 : m.Success && cmd.Words[1].W.StartsWith("-", StringComparison.Ordinal) ? Math.Max(1, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)) : -1;
        }
        static bool Starts(Node n, string word) { var cmd = n as NCmd; return cmd != null && cmd.Words.Count > 0 && cmd.Words[0].Op == null && cmd.Words[0].W == word; }
        int Stage(Node n, ShCtx c) { var cmd = n as NCmd; return cmd != null ? RunCmd(cmd, c) : Exec(n, c); }
        const int ShMaxJobs = 64;
        int ShBackground(NPipe p, ShCtx c)
        {
            /* each job is a thread: while true; do x & done made one per round */
            { int live; lock (shJobs) live = shJobs.Count(z => !z.Done); if (live >= ShMaxJobs) { Err(c, "terminal: " + ShMaxJobs + " jobs are running already - wait for some to finish (wait), or stop one (kill %n)"); return 1; } }
            var job = new ShJob { Id = Interlocked.Increment(ref shJobN), Bg = true, Unattended = c.Job != null && c.Job.Unattended, Agent = c.Job != null && c.Job.Agent, Cmd = ShMasked(p.Text ?? "(job)") };   /* hunters11 shell ML-1: started, done and jobs show it masked */ lock (shJobs) shJobs.Add(job);
            Node body = p.Cmds.Count == 1 && !p.Not ? p.Cmds[0] : new NPipe { Cmds = p.Cmds, Not = p.Not, Text = p.Text };
            var env = Env.Clone(); var args = c.Args; bool yes = c.Yes;
            OL(c, "[" + job.Id + "] started  " + job.Cmd, ShDim);
            new Thread(() =>
            {
                tEnv = env; int ex = 0;
                try { ex = Stage(body /* 21 Dec: Exec knows no plain command - "sleep 5 &", "ping x &" ended at once with exit 0 and never ran */, new ShCtx { Job = job, Out = new ShOut { Job = job }, Args = args, Yes = yes, Script = true }); }
                catch (ShFlow fl) { ex = fl.Code; }
                catch (OutOfMemoryException) { GC.Collect(); lock (job.Saved) job.Saved.Append("ran out of memory - stopped\n"); ex = 2; }
                catch (Exception e) { lock (job.Saved) job.Saved.Append("error: " + e.Message + "\n"); ex = 2; }
                job.Exit = ex; job.Done = true;
                lock (shJobs) { shJobs.Remove(job); shDone[job.Id] = ex; if (shDone.Count > 64) shDone.Remove(shDone.Keys.Min()); }   /* #55: finished jobs leave the list */
                string outp; lock (job.Saved) outp = job.Saved.ToString();
                Ui(delegate { bool hidden = shFg == null; term.EndLive(); if (!term.AtLineStart) term.Write("\n", ShFg); term.Write("[" + job.Id + "] done (exit " + ex + ")  " + job.Cmd + "\n", ex == 0 ? ShGreen : ShAmber); if (outp != "") term.Write(outp.EndsWith("\n", StringComparison.Ordinal) ? outp : outp + "\n", ShFg); if (hidden) ShPrompt(); });
            }) { IsBackground = true, Name = "adeeboshell job" }.Start();
            return 0;
        }

        // words -> the strings a command gets: $VARS, ${...}, $(cmd), $((sum)), ~, and * globs (not inside quotes).
        // An assignment word (NAME=value) comes back as \u0008NAME=value, unsplit and unglobbed (#25); a redirect's target must
        // expand to exactly one word, else it comes back as \u0004 "ambiguous" (#20).
        List<string> Expand(List<Tok> words, ShCtx c)
        {
            var r = new List<string>(); bool target = false, dbl = false; string tOp = null;
            foreach (var w in Braces(words))
            {
                if (w.Op != null) { r.Add("\u0003" + w.Op); target = NeedsTarget(w.Op); tOp = w.Op; continue; }
                // 29 Nov: a here-document's text, a here-string's word - handed to the command as its input (\u0002), never a file name
                if (target && w.Here) { target = false; r.Add("\u0002" + (w.Raw ? w.W : HereText(w.W, c))); continue; }
                if (target && tOp == "<<<") { target = false; r.Add("\u0002" + Unmark(Tilde(Subst(w.W, c), w.Q).Replace('\u0001', '$')) + "\n"); continue; }
                // [[ ... ]]: no globbing, no splitting; a quoted word is marked (\u0015) so == compares it as text, not as a pattern
                if (!w.Q && w.W == "[[" && !target) { dbl = true; r.Add("[["); continue; }
                if (dbl) { if (!w.Q && w.W == "]]") { dbl = false; r.Add("]]"); continue; } r.Add((w.Q ? "\u0015" : "") + Unmark(Tilde(Subst(w.W, c), w.Q).Replace('\u0001', '$'))); continue; }
                string raw = w.W; bool hadVar = raw.IndexOf('$') >= 0 || raw.IndexOf('\u0005') >= 0 || raw.IndexOf('\u0007') >= 0;
                if (target)
                {
                    target = false; string v = Tilde(Subst(raw, c), w.Q).Replace('\u0001', '$');
                    if (v == "" || (hadVar && !w.Q && Regex.IsMatch(v, @"\s"))) { r.Add("\u0004" + Unlex(new[] { w })); continue; }
                    if (!w.Q && (v.Contains("*") || v.Contains("?"))) { var g = Glob(v); if (g.Count > 1) { r.Add("\u0004" + v); continue; } if (g.Count == 1) v = g[0]; }
                    r.Add(v); continue;
                }
                if (w.Arr != null)   /* a=( ... ): \u000E name(+) \0 the words */
                {
                    var items = Expand(w.Arr, c).Select(z => z.StartsWith("\u0008", StringComparison.Ordinal) ? z.Substring(1) : z);
                    r.Add("\u000E" + raw.TrimEnd('=') + "\u0000" + string.Join("\u001F", items)); continue;
                }
                var em = Regex.Match(raw, @"^([A-Za-z_][A-Za-z0-9_]*)\[([^\]]*)\]=(.*)$", RegexOptions.Singleline);   /* a[i]=value */
                if (em.Success) { r.Add("\u000F" + em.Groups[1].Value + "\u0000" + MathOf(Subst(em.Groups[2].Value, c), c).ToString(CultureInfo.InvariantCulture) + "\u0000" + Tilde(Subst(em.Groups[3].Value, c), w.Q).Replace('\u0001', '$')); continue; }
                var all = Regex.Match(raw, @"^\$\{([A-Za-z_][A-Za-z0-9_]*)\[[@*]\]\}$");   /* "${a[@]}": one word per element */
                if (all.Success) { List<string> arr; lock (Env.Vars) Env.Arrs.TryGetValue(all.Groups[1].Value, out arr); if (arr != null) { foreach (var el in arr.Where(z => z != null).ToList()) if (w.Q) r.Add(el); else foreach (var pt in ShWords(el, "")) AddWord(r, pt, false); continue; } }
                var am = Regex.Match(raw, @"^([A-Za-z_][A-Za-z0-9_]*\+?)=");
                if (am.Success) { string val = Subst(raw.Substring(am.Length), c); val = AssignTilde(val, w.Q).Replace('\u0001', '$'); r.Add("\u0008" + am.Groups[1].Value + "=" + val); continue; }
                if (w.Q && (raw == "$@" || raw == "${@}")) { foreach (var arg in c.Args) r.Add(arg); continue; }   /* round 6 D2-3: "$@" is one word per argument */
                // round 6 D2-2: a word with quoted and plain parts ("$d"/*.txt) still globs its plain part; a quoted * stays a *
                bool part = w.Q && w.M != null && w.M.IndexOf('0') >= 0 && w.M.Length == raw.Length;
                if (part)
                {
                    var mk = new StringBuilder(raw.Length); bool anyGlob = false;
                    for (int k = 0; k < raw.Length; k++) { char ch = raw[k]; bool qd = w.M[k] == '1'; if (qd && ch == '*') ch = '\u0011'; else if (qd && ch == '?') ch = '\u0012'; else if (qd && ch == '[') ch = '\u0013'; else if (!qd && (ch == '*' || ch == '?' || ch == '[')) anyGlob = true; mk.Append(ch); }
                    if (anyGlob) { AddWord(r, Tilde(Subst(mk.ToString(), c), true).Replace('\u0001', '$'), false); continue; }
                }
                string s = Subst(raw, c);
                if (hadVar && !w.Q)
                {
                    var parts = ShWords(s, raw);   /* HOSTS="a b c"; for h in $HOSTS - split like bash */
                    if (parts.Length != 1) { foreach (var pt in parts) AddWord(r, pt.Replace('\u0001', '$'), false); continue; }
                }
                AddWord(r, Tilde(s, w.Q).Replace('\u0001', '$'), w.Q);
            }
            return r;
        }
        // a here-document's text, expanded like a double-quoted string ($x, $(cmd), $((math))) - its own quotes stay as typed
        string HereText(string body, ShCtx c)
        {
            var toks = Lex("\"" + body.Replace("\"", "\u0017") + "\"");
            return toks.Count == 0 ? "" : Unmark(Subst(toks[0].W, c)).Replace('\u0001', '$').Replace('\u0017', '"');
        }
        // 29 Nov: brace expansion, before anything else (as bash): a{b,c}d, {1..10}, {01..05}, {a..e}, {10..0..2}; {} and ${x} stay as typed
        static List<Tok> Braces(List<Tok> words)
        {
            var o = new List<Tok>(); bool target = false; int words0 = 0; long chars0 = 0;
            foreach (var w in words)
            {
                bool can = w.Op == null && !w.Q && !w.Here && w.Arr == null && !target && w.W != null && w.W.IndexOf('{') >= 0 && !Regex.IsMatch(w.W, @"^[A-Za-z_][A-Za-z0-9_]*\+?=");
                target = w.Op != null && NeedsTarget(w.Op);
                if (!can) { o.Add(w); continue; }
                var ex = Brace(w.W, 0, ref words0, ref chars0); if (ex.Count <= 1) { o.Add(w); continue; }
                foreach (var e in ex) o.Add(new Tok { W = e, Q = false });
            }
            return o;
        }
        // breakB 21: one count for the whole command, and it stops with a message - each level used to give up by itself and hand on a wrong list
        const int BraceMax = 100000;
        static FormatException BraceBig() { return new FormatException("a { } list makes more than " + BraceMax.ToString("#,0", CultureInfo.InvariantCulture) + " words - stopped"); }
        static List<string> BraceOne(List<string> one, ref int n, ref long chars) { if (++n > BraceMax) throw BraceBig(); if ((chars += one[0].Length) > ShMaxCap) throw new FormatException("a { } list makes too much text - stopped"); return one; }
        static List<string> Brace(string s, int depth, ref int n, ref long chars)
        {
            var one = new List<string> { s }; if (depth > 100) throw new FormatException("{ } nested more than 100 deep");
            for (int k = 0; k < s.Length; k++)
            {
                char ch = s[k];
                if (ch == '\u0005' || ch == '\u0007') { int e = s.IndexOf('\u0006', k); if (e < 0) return BraceOne(one, ref n, ref chars); k = e; continue; }   /* $( ) and $(( )) are left alone */
                if (ch == '$' && k + 1 < s.Length && s[k + 1] == '{') { int d0 = 0, j0 = k + 1; for (; j0 < s.Length; j0++) { if (s[j0] == '{') d0++; else if (s[j0] == '}' && --d0 == 0) break; } k = j0; continue; }
                if (ch != '{') continue;
                int depthB = 0, end = -1; var cuts = new List<int>();
                for (int j = k; j < s.Length; j++) { if (s[j] == '{') depthB++; else if (s[j] == '}') { if (--depthB == 0) { end = j; break; } } else if (s[j] == ',' && depthB == 1) cuts.Add(j); }
                if (end < 0) return BraceOne(one, ref n, ref chars);
                string pre = s.Substring(0, k), inner = s.Substring(k + 1, end - k - 1), post = s.Substring(end + 1); var alts = new List<string>();
                if (cuts.Count > 0) { int from = k + 1; foreach (var cpos in cuts) { alts.Add(s.Substring(from, cpos - from)); from = cpos + 1; } alts.Add(s.Substring(from, end - from)); }
                else
                {
                    var rn = Regex.Match(inner, @"^(-?\d+)\.\.(-?\d+)(?:\.\.(-?\d+))?$"); var rl = Regex.Match(inner, @"^([A-Za-z])\.\.([A-Za-z])(?:\.\.(-?\d+))?$");
                    if (rn.Success)
                    {
                        long a0, b0, st = 1; if (!long.TryParse(rn.Groups[1].Value, out a0) || !long.TryParse(rn.Groups[2].Value, out b0)) return BraceOne(one, ref n, ref chars); if (rn.Groups[3].Success) { long.TryParse(rn.Groups[3].Value, out st); st = st == long.MinValue ? long.MaxValue : Math.Abs(st); if (st == 0) st = 1; }
                        int width = (rn.Groups[1].Value.TrimStart('-').StartsWith("0", StringComparison.Ordinal) && rn.Groups[1].Value.TrimStart('-').Length > 1) || (rn.Groups[2].Value.TrimStart('-').StartsWith("0", StringComparison.Ordinal) && rn.Groups[2].Value.TrimStart('-').Length > 1) ? Math.Max(rn.Groups[1].Value.Length, rn.Groups[2].Value.Length) : 0;
                        decimal many = Math.Floor(Math.Abs((decimal)b0 - a0) / st) + 1; if (many > BraceMax) throw BraceBig();
                        long v = a0; for (int q = 0; q < (int)many; q++, v = unchecked(v + (a0 <= b0 ? st : -st))) alts.Add(width > 0 ? (v < 0 ? "-" + (-v).ToString(CultureInfo.InvariantCulture).PadLeft(width - 1, '0') : v.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0')) : v.ToString(CultureInfo.InvariantCulture));
                    }
                    else if (rl.Success) { char a1 = rl.Groups[1].Value[0], b1 = rl.Groups[2].Value[0]; int st1 = 1; if (rl.Groups[3].Success) { int.TryParse(rl.Groups[3].Value, out st1); st1 = Math.Max(1, Math.Abs(st1)); } for (int v = a1; a1 <= b1 ? v <= b1 : v >= b1; v += a1 <= b1 ? st1 : -st1) alts.Add(((char)v).ToString()); }
                    else continue;   /* {} or {word}: not a brace expansion - look further on */
                }
                var res = new List<string>(); foreach (var a in alts) { res.AddRange(Brace(pre + a + post, depth + 1, ref n, ref chars)); }
                return res;
            }
            return BraceOne(one, ref n, ref chars);
        }
        void AddWord(List<string> r, string s, bool quoted)
        {
            if (!quoted && HasGlob(s) && !s.Contains("://")) { var g = Glob(s); if (g.Count > 0) { r.AddRange(g); return; } }
            r.Add(Unmark(s));
        }
        static string Tilde(string s, bool quoted)
        {
            if (quoted) return s;
            if (s == "~" || s.StartsWith("~/", StringComparison.Ordinal)) return "/home" + s.Substring(1);
            // round 6 D2-8: ~user is that user's home (here every user's home is /home - one PC, one person); a:~ mid-word stays
            // as typed, as bash does outside an assignment (assignments go through AssignTilde)
            var um = Regex.Match(s, "^~([A-Za-z_][A-Za-z0-9_.-]*)(/.*)?$"); if (um.Success) return string.Equals(um.Groups[1].Value, Environment.UserName, StringComparison.OrdinalIgnoreCase) ? "/home" + um.Groups[2].Value : s;
            return s;
        }
        static string AssignTilde(string s, bool quoted)
        {
            if (quoted) return s;
            if (s == "~" || s.StartsWith("~/", StringComparison.Ordinal)) return "/home" + s.Substring(1);
            return Regex.Replace(s, "(^|:)~(?=/|:|$)", "$1/home");   /* PATH-style a:~/b - in an assignment's value only */
        }
        static readonly Regex VarRx = new Regex(@"\$(\{|\?|#|@|\*|\$|\d|[A-Za-z_][A-Za-z0-9_]*)");   /* a { is matched to its own } by BraceEnds, nested as deep as it goes */
        // breakB 20: where each ${ ends, by counting braces (one pass); a ${ that never closes isn't in it
        static Dictionary<int, int> BraceEnds(string s)
        {
            var r = new Dictionary<int, int>(); if (s.IndexOf("${", StringComparison.Ordinal) < 0) return r; var open = new Stack<int>();
            for (int k = 0; k < s.Length; k++) { if (s[k] == '{') open.Push(k); else if (s[k] == '}' && open.Count > 0) { int o = open.Pop(); if (o > 0 && s[o - 1] == '$') r[o] = k; } }
            return r;
        }
        [ThreadStatic] static int paramDepth;
        // $VARS in the plain parts, $(command) run and its output put in (trailing newlines off), $((math)) worked out
        // review 1.1.6 (security #9): one expanded word is never bigger than what one command may print (8 M characters) -
        // a=$a$a doubling, or a huge ${x} - so no variable can grow past the app's memory budget
        // (QA 29 Nov: checked as it grows - many $v of a big v never build the whole thing first)
        string Subst(string s, ShCtx c) { string r = Subst0(s, c); if (r.Length > ShMaxCap) throw new ShTooBig(); return r; }
        string Subst0(string s, ShCtx c)
        {
            var sb = new StringBuilder(); int i = 0;
            while (i < s.Length)
            {
                int a = s.IndexOfAny(new[] { '\u0005', '\u0007' }, i); string plain = a < 0 ? s.Substring(i) : s.Substring(i, a - i);
                int at = 0; var ends = BraceEnds(plain);
                for (var m = VarRx.Match(plain); m.Success; m = VarRx.Match(plain, at))
                {
                    string g = m.Groups[1].Value, val; int next = m.Index + m.Length;
                    if (g != "{") val = Var(g, c);
                    else
                    {
                        int close; if (!ends.TryGetValue(m.Index + 1, out close)) val = "${";   /* never closed: as typed */
                        else
                        {
                            if (paramDepth >= 40) throw new FormatException("${ } nested more than 40 deep");
                            paramDepth++; try { val = Param(plain.Substring(m.Index + 2, close - m.Index - 2), c); } finally { paramDepth--; }
                            next = close + 1;
                        }
                    }
                    sb.Append(plain, at, m.Index - at).Append(val); at = next;
                    if (sb.Length > ShMaxCap) throw new ShTooBig();
                }
                sb.Append(plain, at, plain.Length - at);
                if (a < 0) break;
                int e = s.IndexOf('\u0006', a); if (e < 0) e = s.Length;
                string inner = s.Substring(a + 1, e - a - 1);
                if (s[a] == '\u0005')
                {
                    if (substDepth >= 40) throw new FormatException("$( ) nested more than 40 deep");   /* #56 */
                    substDepth++; int saveLoop = loopDepth; loopDepth = 0;
                    try
                    {
                        var cap = ShCapture(c); var cc = new ShCtx { Job = c.Job, Out = cap, In = c.In, Sub = true, Args = c.Args, Yes = c.Yes, Script = true, Frame = c.Frame != null ? new Dictionary<string, string>(c.Frame, StringComparer.Ordinal) : null };   /* review NH-4: local works inside $( ) in a function */
                        int ex = InSub(() => ShRunText(inner, cc)); Env.LastExit = ex; lastSubstExit = ex;
                        sb.Append(cap.Cap.ToString().Replace("\r", "").TrimEnd('\n'));
                    }
                    finally { substDepth--; loopDepth = saveLoop; }
                }
                else sb.Append(MathOf(MathPrep(inner, c), c).ToString(CultureInfo.InvariantCulture));
                if (sb.Length > ShMaxCap) throw new ShTooBig();
                i = e + 1;
            }
            return sb.ToString().Replace("\u0010", "");
        }
        // ${NAME} ${#NAME} ${NAME:-w} ${NAME:=w} ${NAME:+w} ${NAME:?w} ${NAME#p} ${NAME##p} ${NAME%p} ${NAME%%p} ${NAME/p/r}
        // ${NAME//p/r} ${NAME:off:len} (#57) - a form it doesn't know is an error, not literal text
        string Param(string e, ShCtx c)
        {
            var ar = Regex.Match(e, @"^([#!])?([A-Za-z_][A-Za-z0-9_]*)\[([^\]]+)\]$");   /* ${a[1]} ${a[@]} ${#a[@]} ${!a[@]} ${#a[2]} */
            if (ar.Success)
            {
                List<string> arr; string nm = ar.Groups[2].Value, idx = ar.Groups[3].Value, pre = ar.Groups[1].Value;
                lock (Env.Vars) { Env.Arrs.TryGetValue(nm, out arr); arr = arr != null ? arr.ToList() : null; }
                if (arr == null) { string v0 = Var(nm, c); arr = v0 == "" ? new List<string>() : new List<string> { v0 }; }
                if (idx == "@" || idx == "*") return pre == "#" ? arr.Count(z => z != null).ToString(CultureInfo.InvariantCulture) : pre == "!" ? string.Join(" ", Enumerable.Range(0, arr.Count).Where(z => arr[z] != null)) : string.Join(" ", arr.Where(z => z != null));
                long k = MathOf(MathPrep(idx, c), c); if (k < 0) k += arr.Count;
                string el = (k >= 0 && k < arr.Count ? arr[(int)k] : null) ?? "";
                return pre == "#" ? el.Length.ToString(CultureInfo.InvariantCulture) : el;
            }
            if (e.Length > 1 && e[0] == '#' && Regex.IsMatch(e.Substring(1), @"^([A-Za-z_][A-Za-z0-9_]*|\d+)$")) return Var(e.Substring(1), c).Length.ToString(CultureInfo.InvariantCulture);
            var m = Regex.Match(e, @"^([A-Za-z_][A-Za-z0-9_]*|\d+|[?#@$])(.*)$", RegexOptions.Singleline);
            if (!m.Success) throw new FormatException("${" + e + "}: bad substitution");
            string name = m.Groups[1].Value, rest = m.Groups[2].Value, val = Var(name, c); bool set; lock (Env.Vars) set = Env.Vars.ContainsKey(name) || val != "";
            if (rest == "") return val;
            Func<string, string> word = w => Subst(w, c).Replace('\u0001', '$');
            var op = Regex.Match(rest, @"^(:?[-=+?])(.*)$", RegexOptions.Singleline);
            if (op.Success)
            {
                bool colon = op.Groups[1].Value.StartsWith(":", StringComparison.Ordinal), empty = colon ? val == "" : !set; string w = op.Groups[2].Value;
                switch (op.Groups[1].Value.TrimStart(':'))
                {
                    case "-": return empty ? word(w) : val;
                    case "=": if (empty) { if (Env.RO.Contains(name)) throw new FormatException(name + ": readonly variable"); string nv = word(w); lock (Env.Vars) Env.Vars[name] = nv; return nv; } return val;
                    case "+": return empty ? "" : word(w);
                    case "?": if (empty) throw new FormatException(name + ": " + (w == "" ? "not set" : word(w))); return val;
                }
            }
            var cut = Regex.Match(rest, @"^(##|#|%%|%)(.*)$", RegexOptions.Singleline);
            if (cut.Success)
            {
                var rx = new Regex("^" + GlobRx(word(cut.Groups[2].Value)) + "$", RegexOptions.Singleline, TimeSpan.FromSeconds(2)); string how = cut.Groups[1].Value;
                if (how == "#") { for (int k = 0; k <= val.Length; k++) if (rx.IsMatch(val.Substring(0, k))) return val.Substring(k); }
                else if (how == "##") { for (int k = val.Length; k >= 0; k--) if (rx.IsMatch(val.Substring(0, k))) return val.Substring(k); }
                else if (how == "%") { for (int k = val.Length; k >= 0; k--) if (rx.IsMatch(val.Substring(k))) return val.Substring(0, k); }
                else { for (int k = 0; k <= val.Length; k++) if (rx.IsMatch(val.Substring(k))) return val.Substring(0, k); }
                return val;
            }
            // round 6 D2-18: \/ in the pattern is a slash; & in the replacement is what matched (\& a plain &), as bash 5.2
            var rep = Regex.Match(rest, @"^(//?)((?:\\.|[^/\\])*)(?:/(.*))?$", RegexOptions.Singleline);
            if (rep.Success)
            {
                var rx = new Regex(GlobRx(word(rep.Groups[2].Value.Replace("\\/", "/"))), RegexOptions.Singleline, TimeSpan.FromSeconds(2)); string to = word(rep.Groups[3].Value);
                string rto = to.Replace("$", "$$").Replace("\\&", "\u0002").Replace("&", "$0").Replace("\u0002", "&");
                return rep.Groups[1].Value == "//" ? rx.Replace(val, rto) : rx.Replace(val, rto, 1);
            }
            var sub = Regex.Match(rest, @"^:\s*(-?\d+)(?::(\d+))?$");
            if (sub.Success)
            {
                int off = ClampInt(sub.Groups[1].Value); if (off < 0) off = Math.Max(0, val.Length + off); off = Math.Min(off, val.Length);
                int len = sub.Groups[2].Success ? ClampInt(sub.Groups[2].Value) : val.Length - off;
                return val.Substring(off, Math.Max(0, Math.Min(len, val.Length - off)));
            }
            // 29 Nov: case - ${x^^} all upper, ${x,,} all lower, ${x^} / ${x,} just the first letter (bash 4)
            if (rest == "^^") return val.ToUpperInvariant(); if (rest == ",,") return val.ToLowerInvariant();
            if (rest == "^") return val == "" ? val : char.ToUpperInvariant(val[0]) + val.Substring(1); if (rest == ",") return val == "" ? val : char.ToLowerInvariant(val[0]) + val.Substring(1);
            throw new FormatException("${" + e + "}: bad substitution");
        }
        // round 6 D2-5: * ? and [abc] [a-z] [!x] classes, the same in file names, find -name, case and ${v#pat}; \u0011 \u0012 \u0013
        // are a * ? [ that was quoted - a plain character, never a wildcard (D2-2)
        static string GlobRx(string p)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < p.Length; i++)
            {
                char ch = p[i];
                if (ch == '*') sb.Append(".*"); else if (ch == '?') sb.Append('.');
                else if (ch == '\u0011') sb.Append("\\*"); else if (ch == '\u0012') sb.Append("\\?"); else if (ch == '\u0013') sb.Append("\\[");
                else if (ch == '[')
                {
                    int j = i + 1; if (j < p.Length && (p[j] == '!' || p[j] == '^')) j++; if (j < p.Length && p[j] == ']') j++;
                    while (j < p.Length && p[j] != ']') j++;
                    if (j >= p.Length) { sb.Append("\\["); continue; }
                    string body = p.Substring(i + 1, j - i - 1); bool neg = body.StartsWith("!", StringComparison.Ordinal) || body.StartsWith("^", StringComparison.Ordinal); if (neg) body = body.Substring(1);
                    sb.Append('[').Append(neg ? "^" : "").Append(body.Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]")).Append(']'); i = j;
                }
                else sb.Append(Regex.Escape(ch.ToString()));
            }
            return sb.ToString();
        }
        static bool HasGlob(string s) { return s.IndexOf('*') >= 0 || s.IndexOf('?') >= 0 || (s.IndexOf('[') >= 0 && s.IndexOf(']', s.IndexOf('[') + 1) > 0); }
        static string Unmark(string s) { return s.Replace('\u0011', '*').Replace('\u0012', '?').Replace('\u0013', '['); }
        // a case pattern as written: the quoted parts (and what their $vars hold) match literally, the rest is a glob - so
        // *"$x"* means "contains x", like bash
        string CasePattern(Tok pat, ShCtx c)
        {
            string w = pat.W, m = pat.M ?? new string(pat.Q ? '1' : '0', w.Length); var sb = new StringBuilder(); int i = 0;
            while (i < w.Length)
            {
                char kind = i < m.Length ? m[i] : '0'; int j = i; while (j < w.Length && (j < m.Length ? m[j] : '0') == kind) j++;
                string part = Subst(w.Substring(i, j - i), c).Replace('\u0001', '$');
                if (kind == '1') foreach (char ch in part) { if ("*?[]\\".IndexOf(ch) >= 0) sb.Append('\\'); sb.Append(ch); } else sb.Append(part);
                i = j;
            }
            return sb.ToString();
        }
        // a case pattern: * ? and [abc] / [!a-z] (^ is an ordinary member, as in bash)
        static bool PatternMatch(string pat, string text)
        {
            var sb = new StringBuilder("^");
            for (int i = 0; i < pat.Length; i++)
            {
                char ch = pat[i];
                if (ch == '*') sb.Append(".*"); else if (ch == '?') sb.Append('.');
                else if (ch == '[' && pat.IndexOf(']', i + 2) > 0) { int e = pat.IndexOf(']', i + 2); string set = pat.Substring(i + 1, e - i - 1); bool neg = set.StartsWith("!", StringComparison.Ordinal); if (neg) set = set.Substring(1); set = set.Replace("\\", "\\\\").Replace("^", "\\^"); sb.Append('[').Append(neg ? "^" : "").Append(set).Append(']'); i = e; }
                else if (ch == '\\' && i + 1 < pat.Length) sb.Append(Regex.Escape(pat[++i].ToString()));
                else sb.Append(Regex.Escape(ch.ToString()));
            }
            try { return Regex.IsMatch(text, sb.Append('$').ToString(), RegexOptions.Singleline, TimeSpan.FromSeconds(1)); } catch (ArgumentException) { return pat == text; }
        }
        // inside $(( )): $(command), `command` and ${...} worked out first - $(( n * $(fact $((n-1))) ))
        [ThreadStatic] static int mathPrepDepth;
        string MathPrep(string e, ShCtx c)
        {
            if (mathPrepDepth >= 40) throw new FormatException("$(( )) nested more than 40 deep");
            mathPrepDepth++; try { return MathPrep1(e, c); } finally { mathPrepDepth--; }
        }
        string MathPrep1(string e, ShCtx c)
        {
            if (e.IndexOf("$(", StringComparison.Ordinal) < 0 && e.IndexOf("${", StringComparison.Ordinal) < 0 && e.IndexOf('`') < 0) return e;
            var sb = new StringBuilder();
            for (int i = 0; i < e.Length; i++)
            {
                bool dollar = e[i] == '$' && i + 1 < e.Length && (e[i + 1] == '(' || e[i + 1] == '{');
                if (!dollar && e[i] != '`') { sb.Append(e[i]); continue; }
                if (e[i] == '`') { int q = e.IndexOf('`', i + 1); if (q < 0) throw new FormatException("a ` isn't closed"); sb.Append(Subst("\u0005" + e.Substring(i + 1, q - i - 1) + "\u0006", c)); i = q; continue; }
                char open = e[i + 1], close = open == '(' ? ')' : '}'; int d = 0, j = i + 1;
                for (; j < e.Length; j++) { if (e[j] == open) d++; else if (e[j] == close && --d == 0) break; }
                if (j >= e.Length) throw new FormatException("a $" + open + " isn't closed");
                string body = e.Substring(i + 2, j - i - 2);
                if (open == '{') sb.Append(Param(body, c));
                else if (body.StartsWith("(", StringComparison.Ordinal) && body.EndsWith(")", StringComparison.Ordinal)) sb.Append(MathOf(MathPrep(body.Substring(1, body.Length - 2), c), c).ToString(CultureInfo.InvariantCulture));
                else sb.Append(Subst("\u0005" + body + "\u0006", c).Trim());
                i = j;
            }
            return sb.ToString();
        }
        // $(( )): whole numbers; + - * / % ** ( ) == != < <= > >= && || ! and names or $names (empty = 0). && and || don't work out
        // the side they don't need (#24): $((x && 10/x)) is safe.
        long MathOf(string e, ShCtx c)
        {
            // round 6 D2-9/D2-10: 0x1F, 2#101, 010 (octal, as bash), bitwise & | ^ ~ << >>, a ? b : c, ++ --, = += -= *= /= %= <<= >>= &= |= ^=
            var toks = Regex.Matches(e, @"\s*(0[xX][0-9a-fA-F]+|\d+#[0-9a-zA-Z@_]+|\d+|\$?[A-Za-z_][A-Za-z0-9_]*|\$\d|<<=|>>=|\*\*|\+\+|--|\+=|-=|\*=|/=|%=|&=|\|=|\^=|<<|>>|==|!=|<=|>=|&&|\|\||[-+*/%()<>!~&|^?:=])").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (string.Join("", toks) != Regex.Replace(e, @"\s+", "")) throw new FormatException("$((" + e + ")): not a sum this shell can do");
            { int dp = 0, run = 0; foreach (var t0 in toks) { if (t0 == "(") dp++; else if (t0 == ")") dp--; run = t0 == "-" || t0 == "+" || t0 == "!" || t0 == "(" ? run + 1 : 0; if (dp > 200 || run > 400) throw new FormatException("$(( )): nested more than 200 deep"); } }   /* #56: a bounded depth, never a stack overflow */
            int k = 0, skip = 0; Func<int, long> bin = null; Func<long> unary = null; Func<long> expr = null;
            Func<string, long> lit = t =>
            {
                long n;
                if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { if (long.TryParse(t.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) return n; throw new FormatException("$((" + e + ")): " + t + " is too big"); }
                int hash = t.IndexOf('#');
                if (hash > 0) { int b = ClampInt(t.Substring(0, hash)); if (b < 2 || b > 64) throw new FormatException("$((" + e + ")): base " + b + " (2 to 64)"); long v2 = 0; foreach (char ch in t.Substring(hash + 1)) { int d = ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'a' && ch <= 'z' ? ch - 'a' + 10 : ch >= 'A' && ch <= 'Z' ? (b <= 36 ? ch - 'A' + 10 : ch - 'A' + 36) : ch == '@' ? 62 : 63; if (d >= b) throw new FormatException("$((" + e + ")): " + t + " - " + ch + " isn't a base-" + b + " digit"); if (v2 > (long.MaxValue - d) / b) throw new FormatException("$((" + e + ")): " + t + " is too big"); v2 = v2 * b + d; }   /* QA 29 Nov: never wraps round */ return v2; }
                if (t.Length > 1 && t[0] == '0') { long v8 = 0; foreach (char ch in t) { if (ch > '7') throw new FormatException("$((" + e + ")): " + t + " - a number starting with 0 is octal (digits 0-7)"); if (v8 > (long.MaxValue - (ch - '0')) / 8) throw new FormatException("$((" + e + ")): " + t + " is too big"); v8 = v8 * 8 + (ch - '0'); } return v8; }
                if (long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
                throw new FormatException("$((" + e + ")): " + t + " is too big");
            };
            Func<string, bool> isName = t => Regex.IsMatch(t, "^[A-Za-z_][A-Za-z0-9_]*$");
            Action<string, long> setv = (nm, v) => { if (skip > 0) return; if (Env.RO.Contains(nm)) throw new FormatException(nm + ": readonly variable"); lock (Env.Vars) Env.Vars[nm] = v.ToString(CultureInfo.InvariantCulture); };
            Func<string, long> val = w => { long v; return long.TryParse(Var(w.TrimStart('$'), c).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; };
            unary = () =>
            {
                if (k >= toks.Count) throw new FormatException("$((" + e + ")): ends too soon");
                string t = toks[k++];
                if (t == "-") return -unary(); if (t == "+") return unary(); if (t == "!") return unary() == 0 ? 1 : 0; if (t == "~") return ~unary();
                if ((t == "++" || t == "--") && k < toks.Count && isName(toks[k])) { string nm = toks[k++]; long v0 = val(nm) + (t == "++" ? 1 : -1); setv(nm, v0); return v0; }
                if (isName(t) && k < toks.Count && (toks[k] == "++" || toks[k] == "--")) { string op2 = toks[k++]; long v0 = val(t); setv(t, v0 + (op2 == "++" ? 1 : -1)); return v0; }
                if (t == "(") { long v = expr(); if (k >= toks.Count || toks[k] != ")") throw new FormatException("$((" + e + ")): a ( isn't closed"); k++; return v; }
                if (char.IsDigit(t[0])) return lit(t);
                if (Regex.IsMatch(t, @"^\$?[A-Za-z_0-9]")) return val(t);
                throw new FormatException("$((" + e + ")): unexpected " + t);
            };
            var prec = new Dictionary<string, int> { { "||", 1 }, { "&&", 2 }, { "|", 3 }, { "^", 4 }, { "&", 5 }, { "==", 6 }, { "!=", 6 }, { "<", 7 }, { "<=", 7 }, { ">", 7 }, { ">=", 7 }, { "<<", 8 }, { ">>", 8 }, { "+", 9 }, { "-", 9 }, { "*", 10 }, { "/", 10 }, { "%", 10 }, { "**", 11 } };
            int depthA = 0;
            bin = min =>
            {
                if (++depthA > 400) throw new FormatException("$((" + (e.Length > 40 ? e.Substring(0, 40) + "…" : e) + ")): nested too deep (400 levels)");   /* review #56: ** chains and ((((...)))) can't overflow the stack */
                try {
                long l = unary();
                while (k < toks.Count && prec.ContainsKey(toks[k]) && prec[toks[k]] >= min)
                {
                    string op = toks[k++];
                    if ((op == "&&" && l == 0) || (op == "||" && l != 0)) { skip++; bin(prec[op] + 1); skip--; l = op == "||" ? 1 : 0; continue; }
                    long r = bin(op == "**" ? prec[op] : prec[op] + 1);
                    switch (op)
                    {
                        case "+": l += r; break; case "-": l -= r; break; case "*": l *= r; break;
                        case "/": if (r == 0) { if (skip > 0) { l = 0; break; } throw new DivideByZeroException("$((" + e + ")): division by 0"); } l = r == -1 ? unchecked(-l) : l / r; break;   /* the smallest number / -1 threw, and ended the whole line */
                        case "%": if (r == 0) { if (skip > 0) { l = 0; break; } throw new DivideByZeroException("$((" + e + ")): division by 0"); } l = r == -1 ? 0 : l % r; break;
                        case "**": { if (r < 0) { if (skip > 0) { l = 0; break; } throw new FormatException("$((" + e + ")): a power below 0"); } long p0 = 1, b0 = l; for (long q = r; q > 0; q >>= 1) { if ((q & 1) != 0) p0 *= b0; b0 *= b0; } l = p0; break; }   /* it stopped at 64 multiplications: (-1)**65 was 1 */
                        case "==": l = l == r ? 1 : 0; break; case "!=": l = l != r ? 1 : 0; break;
                        case "<": l = l < r ? 1 : 0; break; case "<=": l = l <= r ? 1 : 0; break; case ">": l = l > r ? 1 : 0; break; case ">=": l = l >= r ? 1 : 0; break;
                        case "&&": l = l != 0 && r != 0 ? 1 : 0; break; case "||": l = l != 0 || r != 0 ? 1 : 0; break;
                        case "|": l |= r; break; case "^": l ^= r; break; case "&": l &= r; break; case "<<": l = l << (int)(r & 63); break; case ">>": l = l >> (int)(r & 63); break;
                    }
                }
                return l;
                } finally { depthA--; }
            };
            var assignOps = new HashSet<string> { "=", "+=", "-=", "*=", "/=", "%=", "<<=", ">>=", "&=", "|=", "^=" };
            expr = () =>
            {
                if (k + 1 < toks.Count && isName(toks[k]) && assignOps.Contains(toks[k + 1]))
                {
                    string nm = toks[k], op = toks[k + 1]; k += 2; long r = expr(), l = op == "=" ? 0 : val(nm), v;
                    switch (op)
                    {
                        case "=": v = r; break; case "+=": v = l + r; break; case "-=": v = l - r; break; case "*=": v = l * r; break;
                        case "/=": case "%=": if (r == 0) { if (skip > 0) { v = 0; break; } throw new DivideByZeroException("$((" + e + ")): division by 0"); } v = op == "/=" ? (r == -1 ? unchecked(-l) : l / r) : r == -1 ? 0 : l % r; break;
                        case "<<=": v = l << (int)(r & 63); break; case ">>=": v = l >> (int)(r & 63); break; case "&=": v = l & r; break; case "|=": v = l | r; break; default: v = l ^ r; break;
                    }
                    setv(nm, v); return v;
                }
                long cnd = bin(0);
                if (k < toks.Count && toks[k] == "?")
                {
                    k++; long a1, b1;
                    if (cnd != 0) { a1 = expr(); if (k >= toks.Count || toks[k] != ":") throw new FormatException("$((" + e + ")): ? needs its :"); k++; skip++; try { b1 = expr(); } finally { skip--; } return a1; }
                    skip++; try { a1 = expr(); } finally { skip--; } if (k >= toks.Count || toks[k] != ":") throw new FormatException("$((" + e + ")): ? needs its :"); k++; b1 = expr(); return b1;
                }
                return cnd;
            };
            if (toks.Count == 0) return 0;
            long res = expr(); if (k != toks.Count) throw new FormatException("$((" + e + ")): unexpected " + toks[k]);
            return res;
        }
        static readonly Random shRnd = new Random();
        string Var(string n, ShCtx c)
        {
            if (n == "?") return Env.LastExit.ToString(CultureInfo.InvariantCulture);
            if (n == "#") return c.Args.Count.ToString(CultureInfo.InvariantCulture);
            if (n == "@" || n == "*") return string.Join(" ", c.Args);   /* round 6 D2-3: $* too */
            if (n == "$") { using (var me = System.Diagnostics.Process.GetCurrentProcess()) return me.Id.ToString(CultureInfo.InvariantCulture); }
            if (n == "0") return "adeeboshell";
            int k; if (int.TryParse(n, out k)) return k >= 1 && k <= c.Args.Count ? c.Args[k - 1] : "";
            string v; List<string> av; lock (Env.Vars) { if (Env.Vars.TryGetValue(n, out v)) return v; if (Env.Arrs.TryGetValue(n, out av)) return av.Count > 0 ? av[0] ?? "" : ""; }   /* $a: the first element */
            switch (n) { case "HOME": return "/home"; case "PWD": return Env.Cwd; case "OLDPWD": return Env.Prev; case "USER": return ShUser; case "HOSTNAME": return ShHost; case "SHELL": return "/bin/adeeboshell"; case "GATEWAY": lock (M.L) return M.Gateway ?? ""; case "RANDOM": lock (shRnd) return shRnd.Next(32768).ToString(CultureInfo.InvariantCulture); }
            return "";
        }
        [ThreadStatic] static int globDepth;
        List<string> Glob(string pat)
        {
            var r = new List<string>(); string dirV = pat.Contains("/") ? pat.Substring(0, pat.LastIndexOf('/')) : "", name = pat.Substring(pat.LastIndexOf('/') + 1);
            // round 6 D2-19: */x.txt and d*/f - the folder part is expanded first (folders only), one level at a time
            if (HasGlob(dirV))
            {
                if (++globDepth > 8) { globDepth--; return r; }
                try { foreach (var d in Glob(dirV)) { string rd = Real(Abs(d)); bool isDir = rd != null ? Directory.Exists(rd) : true; if (isDir && r.Count < 5000) r.AddRange(Glob(d + "/" + name)); } }
                finally { globDepth--; }
                return r;
            }
            string av = Abs(dirV == "" ? (pat.StartsWith("/", StringComparison.Ordinal) ? "/" : ".") : dirV);
            var rx = new Regex("^" + GlobRx(name) + "$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));   /* QA 29 Nov: a timeout - *a*a*a*b on a long name never hangs */
            Func<string, bool> ok = z => { try { return rx.IsMatch(z) && (name.StartsWith(".", StringComparison.Ordinal) || !z.StartsWith(".", StringComparison.Ordinal)); } catch (RegexMatchTimeoutException) { throw new FormatException(pat + ": the pattern took too long - stopped"); } };
            string pre = dirV == "" ? (pat.StartsWith("/", StringComparison.Ordinal) ? "/" : "") : dirV + "/";
            string real = Real(av);
            if (real == null) { bool known; foreach (var e in VirtualList(av, out known).Select(z => z[0]).Where(ok).OrderBy(z => z, StringComparer.OrdinalIgnoreCase)) r.Add(pre + e); return r; }   /* #58: /pages/*, /proc/* */
            if (!Directory.Exists(real)) return r;
            // QA 29 Nov: at most 100,000 names - a folder of millions can't build a word list without end
            try { var names = Directory.EnumerateFileSystemEntries(real).Select(Path.GetFileName).Where(ok).Take(100001).ToList(); if (names.Count > 100000) throw new FormatException(pat + ": matches more than 100,000 names - narrow the pattern"); foreach (var e in names.OrderBy(z => z, StringComparer.OrdinalIgnoreCase)) r.Add(pre + e); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; }
            return r;
        }

        // =====================================================================================================================
        // the folders: virtual paths -> real ones
        string Abs(string p)
        {
            p = (p ?? "").Replace('\\', '/');
            if (p == "" || p == ".") return Env.Cwd;
            if (p == "~" || p.StartsWith("~/", StringComparison.Ordinal)) p = "/home" + p.Substring(1);
            { string me = "/home/" + Environment.UserName; if (p.Equals(me, StringComparison.OrdinalIgnoreCase) || p.StartsWith(me + "/", StringComparison.OrdinalIgnoreCase)) p = "/home" + p.Substring(me.Length); }   /* Adeeb 1 Dec: /home/<you> is /home, as people from Linux type it */
            if (Regex.IsMatch(p, "^[A-Za-z]:(/|$)")) p = "/mnt/" + char.ToLowerInvariant(p[0]) + p.Substring(2);   /* C:\Users -> /mnt/c/Users */
            var parts = new List<string>(p.StartsWith("/", StringComparison.Ordinal) ? new string[0] : Env.Cwd.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries));
            foreach (var seg in p.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) { if (seg == ".") continue; if (seg == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; } parts.Add(seg); }
            if (parts.Count > 0) { var root = ShRoots.FirstOrDefault(z => string.Equals(z[0], parts[0], StringComparison.OrdinalIgnoreCase)); if (root != null) parts[0] = root[0]; }   /* review F3/F4: /DATA, /Home, /MNT are the same folders */
            return "/" + string.Join("/", parts);
        }
        static string Home { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }
        // 1.1.6: Terminal changes files only inside /data (AdeeboMeter's own folder). Your Windows folder and drives are read-only here,
        // so a shell that looks like a toy can never delete or overwrite a real document.
        internal static bool InData(string real)
        {
            if (string.IsNullOrEmpty(real)) return false;
            try
            {
                string d = Path.GetFullPath(Program.DataDir).TrimEnd('\\') + "\\", f = Path.GetFullPath(real).TrimEnd('\\') + "\\";
                if (!f.StartsWith(d, StringComparison.OrdinalIgnoreCase)) return false;
                // review round 3, A1: Windows drops a name's trailing dots and spaces when it opens it, so ".. " would walk out of /data
                // A2: a junction or symlink inside /data would carry the write anywhere - every part of the way is checked, not just the spelling
                string walk = d.TrimEnd('\\');
                foreach (var part in f.Substring(d.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal)) return false;
                    if (DeviceName(part)) return false;   /* hunters11 shell L-20: a device name, not a file */
                    walk = Path.Combine(walk, part);
                    if (LinkAt(walk)) return false;   /* hunters11 shell M-1: a link whose target is missing is still a link - it is checked too */
                }
                string ff = f.TrimEnd('\\'); if (File.Exists(ff) && LinkId(ff) != null) return false;   /* a hard link: writing it changes the same file under its other name, maybe outside /data */
                return true;
            }
            catch (ArgumentException) { return false; } catch (NotSupportedException) { return false; } catch (PathTooLongException) { return false; }
        }
        static bool DeviceName(string part) { return Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\..*)?$", RegexOptions.IgnoreCase); }
        // the part of a path that is a device's name, "" when none is (22 Dec: mkdir /data/con was told it isn't in /data)
        static string Reserved(string real) { return (real ?? "").Replace(@"\\.\", "").Split('\\', '/').FirstOrDefault(DeviceName) ?? ""; }
        const string ReadOnlyNote = ": read-only - Terminal changes files only inside /data and folders you allowed (allow <folder>, say your ticket folder), never through a link out of them and never names ending in a dot or space. where shows what you can write";
        // rm -r and mv of a folder: never into a link inside it (it would empty the folder the link points to)
        static bool HasLinkInside(string dir)
        {
            try { var st = new Stack<string>(); st.Push(dir); int n = 0; while (st.Count > 0) { if (n++ >= 200000) return true; var d0 = st.Pop(); foreach (var e in Directory.EnumerateFileSystemEntries(d0)) { if (IsLink(e)) return true; if (Directory.Exists(e)) st.Push(e); } } return false; }   /* hunt 19 H7-2: too big to look through all of it counts as "may hold a link" - refused, never deleted through */
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return true; }
        }
        bool Writable(string real, string shown, string cmd, ShCtx c) { if (c.Job != null && c.Job.Unattended) { Err(c, cmd + ": " + string.Format(L.T("\"{0}\" changes files - it runs only when you press Run"), shown)); return false; } if (InWritable(real)) return true; Err(c, cmd + ": " + shown + (Reserved(real) != "" ? ": Windows keeps the name " + Reserved(real) + " for a device - choose another name" : ReadOnlyNote)); return false; }
        // the real folder behind a path, or null for the virtual ones (/, /pages, /tools, /mnt, /proc)
        string Real(string v)
        {
            var seg = v.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (seg.Length == 0) return null;
            string root;
            switch (seg[0].ToLowerInvariant())
            {
                case "home": root = Home; break;
                case "data": root = Program.DataDir; break;
                case "mnt": if (seg.Length < 2 || seg[1].Length != 1) return null; root = char.ToUpperInvariant(seg[1][0]) + ":\\"; seg = seg.Skip(1).ToArray(); break;
                default: return null;
            }
            string r = root; for (int k = 1; k < seg.Length; k++) r = Path.Combine(r, seg[k]);
            return Fix(r);
        }
        // case as it is on disk (cd documents -> Documents), so the prompt shows the real name
        static string Fix(string real)
        {
            try
            {
                if (File.Exists(real) || Directory.Exists(real)) { var parent = Path.GetDirectoryName(real); if (parent == null) return real; var hit = Directory.EnumerateFileSystemEntries(parent).FirstOrDefault(z => string.Equals(Path.GetFileName(z), Path.GetFileName(real), StringComparison.OrdinalIgnoreCase)); return hit ?? real; }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; }
            return real;
        }
        static readonly string[][] ShRoots = { new[] { "pages", "AdeeboMeter - every page: cd into one, then  open" }, new[] { "tools", "AdeeboMeter - every tool by group: each one is a command" }, new[] { "data", "AdeeboMeter's own files - history, reports, recordings" }, new[] { "home", "your Windows folder (" + Environment.UserName + ") - read-only: look, and copy into /data" }, new[] { "mnt", "your drives (C: is /mnt/c) - read-only" }, new[] { "proc", "this PC as files - cpuinfo, meminfo, uptime, mounts" } };
        string ToolDir(string g) { return Regex.Replace(GroupName(g).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'); }
        /* 28 Nov: Secs became groups ({ group, its name, its pages... }) - list the groups and every page in them, so pages/shell is still there */
        List<string> ShPageIds() { return Secs.Select(z => z[0]).Concat(Secs.SelectMany(z => z.Skip(2))).Concat(Under.Keys).Concat(new[] { "flows", "calc", "reports", "lab", "settings", "about" }).Distinct().ToList(); }
        // what's in a virtual folder: (name, is a folder, a word about it)
        List<string[]> VirtualList(string v, out bool known)
        {
            known = true; var seg = v.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); var r = new List<string[]>();
            if (seg.Length == 0) { foreach (var x in ShRoots) r.Add(new[] { x[0], "d", x[1] }); return r; }
            switch (seg[0].ToLowerInvariant())
            {
                case "proc": if (seg.Length == 1) { foreach (var f in ProcFiles) r.Add(new[] { f, "f", "" }); return r; } break;
                case "mnt": if (seg.Length == 1) { foreach (var d in DriveInfo.GetDrives()) { string lab = ""; try { if (d.DriveType != DriveType.Network && d.DriveType != DriveType.CDRom && d.IsReady) lab = d.VolumeLabel + " · " + (d.AvailableFreeSpace / 1073741824) + " GB free"; } catch (IOException) { } r.Add(new[] { d.Name.Substring(0, 1).ToLowerInvariant(), "d", d.DriveType + (lab != "" ? " · " + lab : "") }); } return r; } break;
                case "pages": if (seg.Length == 1) { foreach (var id in ShPageIds()) r.Add(new[] { id, "d", NavInfo.ContainsKey(id) ? NavName(id) : id }); return r; } if (seg.Length == 2 && ShPageIds().Contains(seg[1].ToLowerInvariant())) return r; break;
                case "tools":
                    if (shTools == null) break;
                    if (seg.Length == 1) { foreach (var g in shTools.GroupBy(t => ToolDir(t.Group))) r.Add(new[] { g.Key, "d", g.Count() + " tools · " + GroupName(g.First().Group) }); return r; }
                    if (seg.Length == 2) { var l = shTools.Where(t => ToolDir(t.Group) == seg[1].ToLowerInvariant()).ToList(); if (l.Count > 0) { foreach (var t in l) r.Add(new[] { t.Id, "x", L.T(t.Title) }); return r; } }
                    break;
            }
            known = false; return r;
        }
        bool IsDir(string v) { string real = Real(v); if (real != null) return Directory.Exists(real); bool k; VirtualList(v, out k); return k; }
        bool ProcExists(string v) { return v.StartsWith("/proc/", StringComparison.Ordinal) && ProcFiles.Contains(v.Substring(6)); }

        // =====================================================================================================================
        // one command: assignments (alone, or FOO=bar for this command only - #25), redirects, then a built-in or a tool
        int RunCmd(NCmd cmd, ShCtx c)
        {
            lastSubstExit = -1;
            List<string> words;
            try { words = Expand(cmd.Words, c); }
            catch (Exception e) { if (!(e is FormatException || e is DivideByZeroException || e is RegexMatchTimeoutException)) throw; Err(c, "terminal: " + e.Message); return 1; }   /* #24: an error ends this command, not the script */
            var redirs = new List<string>(); var args = new List<string>(); var assigns = new List<KeyValuePair<string, string>>();
            for (int k = 0; k < words.Count; k++)
            {
                string w = words[k];
                if (w.StartsWith("\u0003", StringComparison.Ordinal)) { redirs.Add(w); if (NeedsTarget(w.Substring(1))) redirs.Add(k + 1 < words.Count ? words[++k] : "\u0004?"); continue; }
                if (w.StartsWith("\u000E", StringComparison.Ordinal) || w.StartsWith("\u000F", StringComparison.Ordinal))
                {
                    if (args.Count > 0 && !new[] { "local", "declare", "typeset", "export", "readonly" }.Contains(args[0])) { Err(c, "terminal: an array assignment (a=(...)) only works at the start of a line or after local / declare - not as an argument of " + args[0]); return 2; }   /* review NH-1 */
                    { string an = w.Substring(1).Split('\u0000')[0].TrimEnd('+'); if (Env.RO.Contains(an)) { Err(c, "terminal: " + an + ": readonly variable"); return 1; } }   /* round 6 D2-6 */
                    ArrayAssign(w, c, args.Count > 0 && args[0] == "local"); continue;
                }
                if (w.StartsWith("\u0008", StringComparison.Ordinal)) { string kv = w.Substring(1); if (args.Count == 0) { int eq = kv.IndexOf('='); assigns.Add(new KeyValuePair<string, string>(kv.Substring(0, eq), kv.Substring(eq + 1))); } else args.Add(kv); continue; }
                args.Add(w);
            }
            { var ro = assigns.Select(z => z.Key.TrimEnd('+')).FirstOrDefault(z => Env.RO.Contains(z)); if (ro != null) { Err(c, "terminal: " + ro + ": readonly variable"); return 1; } }
            if (args.Count == 0)   /* only assignments and/or redirects: > file still makes the file, < file still has to exist (#35) */
            {
                lock (Env.Vars) foreach (var a in assigns) { if (a.Key.EndsWith("+", StringComparison.Ordinal)) { string k = a.Key.TrimEnd('+'), ov; Env.Vars.TryGetValue(k, out ov); if (ov == null) { List<string> av; if (Env.Arrs.TryGetValue(k, out av) && av.Count > 0) ov = av[0]; } if ((ov ?? "").Length + a.Value.Length > ShMaxCap) throw new ShTooBig(); Env.Vars[k] = (ov ?? "") + a.Value; } else Env.Vars[a.Key] = a.Value; }   /* x+=more */
                int st = lastSubstExit >= 0 ? lastSubstExit : 0;
                return redirs.Count == 0 ? st : ApplyRedirs(redirs, c, cc => st);
            }
            Dictionary<string, string> old = null;
            if (assigns.Count > 0) { old = new Dictionary<string, string>(); lock (Env.Vars) foreach (var a in assigns) { string ov; old[a.Key] = Env.Vars.TryGetValue(a.Key, out ov) ? ov : null; Env.Vars[a.Key] = a.Value; } }
            try { return redirs.Count == 0 ? Dispatch(args, c) : ApplyRedirs(redirs, c, cc => Dispatch(args, cc)); }
            finally { if (old != null) lock (Env.Vars) foreach (var kv in old) { if (kv.Value == null) Env.Vars.Remove(kv.Key); else Env.Vars[kv.Key] = kv.Value; } }
        }
        // a=( ... ) / a+=( ... ) / a[i]=value
        void ArrayAssign(string w, ShCtx c, bool local)
        {
            var parts = w.Substring(1).Split('\u0000'); string name = parts[0].TrimEnd('+'); bool append = parts[0].EndsWith("+", StringComparison.Ordinal);
            lock (Env.Vars)
            {
                if (local && c.Frame != null && !c.Frame.ContainsKey("\u000E" + name)) { List<string> o0; c.Frame["\u000E" + name] = Env.Arrs.TryGetValue(name, out o0) ? ArrPack(o0) : null; }
                List<string> arr; if (!Env.Arrs.TryGetValue(name, out arr)) { arr = new List<string>(); string sv; if (Env.Vars.TryGetValue(name, out sv)) { arr.Add(sv); Env.Vars.Remove(name); } Env.Arrs[name] = arr; }
                if (w[0] == '\u000E') { var items = parts[1] == "" ? new string[0] : parts[1].Split('\u001F'); if (!append) arr.Clear(); arr.AddRange(items); }
                else { long k; long.TryParse(parts[1], out k); if (k < 0) k += arr.Count; if (k < 0 || k > 100000) return; while (arr.Count <= k) arr.Add(null); arr[(int)k] = parts[2]; }   /* null: a gap - a[5]=x after 3 items (bash's arrays are sparse) */
                Env.Vars.Remove(name);
            }
        }
        // review NH-2: a saved array keeps its gaps and an empty one stays empty
        static string ArrPack(List<string> a) { return a.Count == 0 ? "\u0003" : string.Join("\u001F", a.Select(z => z ?? "\u0002")); }
        static List<string> ArrUnpack(string v) { return v == "\u0003" ? new List<string>() : v.Split('\u001F').Select(z => z == "\u0002" ? null : z).ToList(); }
        // a function: its own $1 $2 $#, local variables put back after, return N
        int CallFunc(string name, Node body, List<string> args, ShCtx c)
        {
            if (funcDepth >= 100) { Err(c, name + ": functions called 100 deep - stopped (does it call itself forever?)"); return 1; }
            var frame = new Dictionary<string, string>(StringComparer.Ordinal); funcDepth++;
            try { return Exec(body, new ShCtx { Job = c.Job, Out = c.Out, In = c.In, Args = args, Yes = c.Yes, Script = c.Script, Frame = frame }); }
            catch (ShFlow fl) { if (fl.Kind == "return") return fl.Code; throw; }
            finally
            {
                funcDepth--;
                lock (Env.Vars) foreach (var kv in frame)
                    {
                        if (kv.Key.StartsWith("\u000E", StringComparison.Ordinal)) { string an = kv.Key.Substring(1); if (kv.Value == null) Env.Arrs.Remove(an); else Env.Arrs[an] = ArrUnpack(kv.Value); }
                        else if (kv.Value == null) Env.Vars.Remove(kv.Key); else Env.Vars[kv.Key] = kv.Value;
                    }
            }
        }
        // > >> < 2> 2>> &> 2>&1 >&2, for a command or a whole loop. Errors keep going where they went unless redirected; 2>&1 sends
        // them along with the output (into a file or a pipe - #21); > f 2> f is one file, not one overwriting the other (#63).
        // RG-3: redirects in the order they're written, like bash - "2>&1 > f" sends errors where the output went BEFORE the
        // file (the screen), "> f 2>&1" sends both to f, and "> a > b" still creates (empties) a. A destination is the screen's
        // output, the screen's errors, /dev/null or a file; every file is emptied (>) or created (>>) as its redirect is met.
        sealed class RTarget { public string Kind, Path, Shown; }   /* Kind: out, err, null, file */
        int ApplyRedirs(List<string> r, ShCtx c, Func<ShCtx, int> body)
        {
            string inFile = null, inText = null; var outT = new RTarget { Kind = "out" }; var errT = new RTarget { Kind = "err" };
            var files = new Dictionary<string, StringBuilder>(StringComparer.OrdinalIgnoreCase); var trunc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var existed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); bool wasThere = false;
            Func<string, bool, RTarget> open = (tg, app) =>
            {
                if (tg == "/dev/null") return new RTarget { Kind = "null" };
                string real = Real(Abs(tg)); if (real == null) { Err(c, "terminal: " + tg + ": can't write there - only into /data or a folder you allowed (where shows them)"); return null; }
                if (Directory.Exists(real)) { Err(c, "terminal: " + tg + ": is a folder"); return null; }
                if (!Writable(real, tg, "adeeboshell", c)) return null;
                string full; try { full = Path.GetFullPath(real); } catch (ArgumentException) { Err(c, "terminal: " + tg + ": not a file name"); return null; } catch (NotSupportedException) { Err(c, "terminal: " + tg + ": not a file name"); return null; }
                wasThere = File.Exists(full);
                // 14 Dec: checked now, written when the command ends - a command that fails with nothing to say leaves no empty file behind
                // (and sort f > f reads f before it's replaced); can it be written at all is asked now, so a wrong place fails before running
                try { using (new FileStream(full, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } if (!File.Exists(full)) throw new IOException("can't create it"); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "terminal: " + tg + ": " + e.Message); return null; }
                if (!files.ContainsKey(full)) { files[full] = new StringBuilder(); if (!existed.ContainsKey(full)) existed[full] = wasThere; }
                if (!app) trunc.Add(full);
                return new RTarget { Kind = "file", Path = full, Shown = tg };
            };
            for (int k = 0; k < r.Count; k++)
            {
                string op = r[k].Substring(1), tg = NeedsTarget(op) && k + 1 < r.Count ? r[++k] : null;
                if (tg != null && tg.StartsWith("\u0004", StringComparison.Ordinal)) { Err(c, "terminal: " + (tg.Length > 1 ? tg.Substring(1) : "") + ": ambiguous redirect - the name must be one word (quote it)"); return 1; }
                RTarget t;
                switch (op)
                {
                    case ">": case ">>": t = open(tg, op == ">>"); if (t == null) return 1; outT = t; break;
                    case "&>": t = open(tg, false); if (t == null) return 1; outT = t; errT = t; break;
                    case "2>": case "2>>": t = open(tg, op == "2>>"); if (t == null) return 1; errT = t; break;
                    case "2>&1": errT = outT.Kind == "out" ? new RTarget { Kind = "out" } : outT; break;
                    case ">&2": outT = errT.Kind == "err" ? new RTarget { Kind = "err" } : errT; break;
                    case "<": inFile = tg; inText = null; break;
                    case "<<": case "<<<": inText = tg != null && tg.StartsWith("", StringComparison.Ordinal) ? tg.Substring(1) : tg ?? ""; inFile = null; break;   /* 29 Nov: here-document / here-string */
                }
            }
            if (inText != null) c = c.With(c.Out, inText);
            if (inFile != null)
            {
                if (inFile == "/dev/null") c = c.With(c.Out, "");
                else { string t = ReadAll(inFile, c); if (t == null) return 1; c = c.With(c.Out, t); }   /* #10, #73: capped like every read, and /proc too */
            }
            var screenOut = new ShOut { Cap = c.Out.Cap, Job = c.Job };   /* the output as it was, with nothing about errors */
            StringBuilder toErr = null;
            var o = new ShOut { Job = c.Job };
            switch (outT.Kind)
            {
                case "out": o.Cap = c.Out.Cap; break;
                case "file": o.Cap = files[outT.Path]; break;
                case "err": o.Cap = toErr = new StringBuilder(); break;
                default: o.Cap = new StringBuilder(); break;   /* /dev/null: kept, then thrown away */
            }
            switch (errT.Kind)
            {
                case "null": o.ErrNull = true; break;
                case "file": o.ErrCap = files[errT.Path]; break;
                case "out": o.ErrTo = screenOut; break;
                default: o.ErrTo = c.Out; break;
            }
            int ex = body(c.To(o));
            if (c.Job.Abandoned) return ex;
            if (toErr != null && toErr.Length > 0) ErrRaw(c, toErr.ToString(), ShRed);
            try
            {
                foreach (var f in files)
                {
                    bool was; existed.TryGetValue(f.Key, out was);
                    if (f.Value.Length == 0 && ex != 0)
                    {   /* failed and said nothing into it: the file stays as it was - an empty one we made is taken away again */
                        if (!was) try { if (File.Exists(f.Key) && new FileInfo(f.Key).Length == 0) File.Delete(f.Key); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
                        Err(c, "terminal: nothing written to " + ShName(f.Key) + " - the command failed (exit " + ex + ")" + (was ? "; the file is as it was" : ""));
                        continue;
                    }
                    if (trunc.Contains(f.Key)) File.WriteAllText(f.Key, f.Value.ToString()); else if (f.Value.Length > 0) File.AppendAllText(f.Key, f.Value.ToString());
                }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "terminal: " + e.Message); return 1; }
            return ex;
        }
        int Dispatch(List<string> a, ShCtx c)
        {
            string cmd = a[0], low = cmd.ToLowerInvariant(); var args = a.Skip(1).ToList();
            if (c.Job != null && c.Job == shFg) { string w = ShMasked(string.Join(" ", a)); shNow = w.Length > 90 ? w.Substring(0, 89) + "…" : w; shNowAt = DateTime.UtcNow; }
            try
            {
                Node fb; lock (Env.Vars) Env.Funcs.TryGetValue(cmd, out fb);
                if (fb != null) return CallFunc(cmd, fb, args, c);
                { bool ranA; int ra = RunAlias(cmd, args, c, out ranA); if (ranA) return ra; }   /* 29 Nov: alias ll='ls -l' */
                if (c.Job != null && c.Job.Unattended) { string no = FlowCmdBlocked(a, ShMasked(string.Join(" ", a))); if (no != null) { Err(c, "flow: " + no); return 126; } }
                if (c.Job != null && c.Job.Agent) { string hm = FlowHome(a, M.Gateway, id => shTools != null && shTools.Any(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))); if (hm != null) { Err(c, "flow: " + hm); return 126; } }
                if (cmd.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) || cmd.StartsWith("./", StringComparison.Ordinal)) return Source(cmd, args, c);
                if (args.Contains("--json")) { int rj = ShJson(low, args, c); if (rj != int.MinValue) return rj; }   /* 22 Dec: --json was taken for a target, or passed over */
                int r = Builtin(low, args, c); if (r != int.MinValue) return r;
                if (low == "iperf3" || (low == "iperf" && args.Any(z => z.StartsWith("-", StringComparison.Ordinal) && z != "--yes" && z != "-y"))) return Iperf3(args, c);
                var t = shTools != null ? shTools.FirstOrDefault(x => string.Equals(x.Id, low, StringComparison.OrdinalIgnoreCase)) : null;
                if (t != null) return RunTool(t, args, c);
                var near = (shTools ?? new List<Tool>()).Select(x => x.Id).Concat(ShCmds).Where(w => w.StartsWith(low.Substring(0, Math.Min(2, low.Length)), StringComparison.OrdinalIgnoreCase)).Distinct().Take(6).ToList();
                string asQ = low.Replace('-', '_'); var qs = Mcp.Tools.Select(z => z[0]).Where(z => Memory.Tools.Contains(z) || Mcp.Look.Contains(z)).Where(z => z == asQ || asQ.Length > 3 && (z.StartsWith(asQ, StringComparison.Ordinal) || z.EndsWith("_" + asQ, StringComparison.Ordinal))).Take(4).Select(z => "am " + z).ToList();   /* 22 Dec: snapshot, flow: a question asked as a command */
                if (qs.Count > 0) near = qs;
                Err(c, "terminal: " + cmd + ": command not found - Terminal runs AdeeboMeter's tools and its own commands, never other programs (no cmd, PowerShell or .exe)" + (near.Count > 0 ? " - did you mean: " + string.Join(", ", near) + "?" : "  (help lists them)"));
                return 127;
            }
            catch (ShPipeDone) { throw; }
            catch (ShCancel) { return 130; }
            catch (Exception e) { if (e is OutOfMemoryException || e is ThreadAbortException || e is ShFlow) throw; Err(c, cmd + ": " + e.Message); if (!(e is ShTooBig)) Program.Log("shell " + cmd + ": " + e); return 2; }
        }
        static readonly string[] ShCmds = { "help", "man", "tools", "am", "capture", "replay", "worldoutages", "whatswrong", "diagnose", "evidence", "checkup", "verdict", "privacy", "journey", "allchecks", "ls", "ll", "cd", "home", "pwd", "cat", "head", "tail", "grep", "sort", "uniq", "wc", "cp", "mv", "mkdir", "rm", "touch", "find", "tree", "echo", "printf", "open", "pages", "status", "debug", "log", "history", "clear", "copy", "save", "exit", "lab", "source", "alltools", "parallel", "jobs", "wait", "kill", "sleep", "seq", "date", "whoami", "hostname", "uname", "env", "export", "unset", "set", "read", "test", "[", "true", "false", "time", "basename", "dirname", "which", "type", "tee", "du", "stat", "hash", "nano", "vim", "vi", "iperf3", "df", "du", "free", "uptime", "ps", "top", "htop", "ip", "ifconfig", "route", "ss", "netstat", "lsblk", "lscpu", "gpustat", "hwinfo", "nproc", "id", "who", "w", "watch", "cut", "tr", "sed", "awk", "xargs", "less", "more", "rev", "nl", "shuf", "base64", "md5sum", "sha1sum", "sha256sum", "traceroute", "tracert", "nslookup", "host", "curl", "wget", "rmdir", "realpath", "egrep", "fgrep", "printenv", "declare", "sha512sum", "gawk", "return", "break", "continue", "until", "most", "local", "typeset", "readonly",
            /* 29 Nov (FullView.ShellMore.cs) */ "tac", "paste", "column", "fold", "comm", "diff", "split", "strings", "expr", "bc", "numfmt", "xxd", "hexdump", "od", "jq", "[[", "alias", "unalias", "tool", "cal", "file",
            "ping", "mtr", "dig", "whois", "nc", "netcat", "telnet", "openssl", "iwconfig", "iw", "nmcli", "ethtool", "resolvectl", "lsof", "pgrep", "lsusb", "lspci", "dmesg", "journalctl", "systemctl", "service",
            "sensors", "vmstat", "iostat", "last", "hostnamectl", "timedatectl", "crontab", "tcpdump", "nmap", "pkill", "killall",
            /* 14 Dec */ "allow", "where", "peek", "redact", "numbers" };

        [ThreadStatic] static bool shTextCmd;
        static readonly HashSet<string> ShTextCmds = new HashSet<string> { "seq", "sort", "grep", "egrep", "fgrep", "sed", "cut", "rev", "nl", "shuf", "uniq", "tr", "awk", "head", "tail", "cat", "tac", "wc", "paste", "column", "fold", "expand", "base64", "xxd", "od", "find", "ls", "tree", "du" };
        // a whole number however long it is written: past int's range it is int.MaxValue / int.MinValue (hunters17 shell L1)
        internal static int ClampInt(string s) { long v; s = (s ?? "").Trim(); if (long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v)) return v > int.MaxValue ? int.MaxValue : v < int.MinValue ? int.MinValue : (int)v; return s.StartsWith("-", StringComparison.Ordinal) ? int.MinValue : int.MaxValue; }
        int Builtin(string cmd, List<string> args, ShCtx c)
        {
            bool was = shTextCmd; shTextCmd = ShTextCmds.Contains(cmd);
            if (shTools == null) shTools = Tools2();   /* 2 Dec: Home's first paint no longer builds the list, so a command run before the Terminal was shown builds it here */
            try { return Builtin0(cmd, args, c); }
            // hunters17 shell L1: a number too big for a command (${x:99999999999}, sort -k 99999999999, nc -w 1e12, date -d @9e18,
            // bc scale=..., jq has(...) and the rest) is that command's error with a plain word - never "shell: Value was either too
            // large..." and never the whole jq run lost
            catch (OverflowException) { Err(c, cmd + ": a number is too big"); return 2; }
            catch (ArgumentOutOfRangeException) { Err(c, cmd + ": a number is out of range"); return 2; }
            finally { shTextCmd = was; }
        }
        int Builtin0(string cmd, List<string> args, ShCtx c)
        {
            switch (cmd)
            {
                case "help": if (args.Count > 0) { int hx = 0; foreach (var ha in args) hx = Math.Max(hx, Man(ha, c)); return hx; } Help(c); return 0;   /* 19 Dec (T74-4): every page asked for */
                case "man": if (args.Count == 0) { Err(c, "usage: man <tool or command>"); return 1; } { int mx = 0; foreach (var ma in args.Where(z => !z.StartsWith("-", StringComparison.Ordinal))) mx = Math.Max(mx, Man(ma, c)); return mx; }
                case "tools": ShToolList(args.Count > 0 ? string.Join(" ", args) : "", c); return 0;
                case "pwd": OL(c, Env.Cwd + (Real(Env.Cwd) != null && !args.Contains("-L") ? "   (" + Real(Env.Cwd) + ")" : "")); return 0;
                case "cd":
                    if (args.Count > 1)   /* Adeeb 1 Dec: cd C:\My Documents without quotes - fine when the words together name a real folder */
                    { string joined = string.Join(" ", args); if (IsDir(Abs(joined))) return Cd(joined, c); Err(c, "cd: too many words - put a path with spaces in quotes: cd \"" + joined + "\""); return 1; }
                    return Cd(args.Count == 0 ? "~" : args[0], c);
                case "home": return Cd("/", c);   /* back to AdeeboMeter's own folders from anywhere (cd ~ is still your Windows folder) */
                case "ls": case "ll": case "dir": return Ls(args, cmd == "ll", c);
                case "tree": { var td = args.Where(z => !z.StartsWith("-", StringComparison.Ordinal)).ToList(); if (td.Count == 0) td.Add("."); int tx = 0; foreach (var d0 in td) tx = Math.Max(tx, Tree(d0, c)); return tx; }   /* T74-4: every folder named */
                case "cat": return Cat(args, c);
                case "head": case "tail": return HeadTail(cmd == "head", args, c);
                case "grep": case "egrep": case "fgrep": return Grep(cmd == "egrep" ? new[] { "-E" }.Concat(args).ToList() : cmd == "fgrep" ? new[] { "-F" }.Concat(args).ToList() : args, c);
                case "sort": return Sort(args, c);
                case "uniq":   /* #72: -c -d -u -i; round 6 D2-15: -f N (skip fields), -s N (skip characters), uniq in out */
                    {
                        int skipF = 0, skipC = 0; var ua = new List<string>(); var fl = "";
                        for (int k = 0; k < args.Count; k++)
                        {
                            string a = args[k]; Match um;
                            if ((um = Regex.Match(a, @"^-([fs])(\d*)$")).Success) { string v = um.Groups[2].Value; if (v == "") { if (k + 1 >= args.Count) { Err(c, "uniq: " + a + " needs a number"); return 1; } v = args[++k]; } int nv; if (!int.TryParse(v, out nv) || nv < 0) { Err(c, "uniq: " + v + ": not a number"); return 1; } if (um.Groups[1].Value == "f") skipF = nv; else skipC = nv; continue; }
                            if (a.Length > 1 && a.StartsWith("-", StringComparison.Ordinal)) { if (Regex.IsMatch(a, "^-[cdui]+$")) { fl += a.Substring(1); continue; } Err(c, "uniq: " + a + ": not an option this uniq knows (-c -d -u -i -f N -s N)"); return 1; }
                            ua.Add(a);
                        }
                        if (ua.Count > 2) { Err(c, "uniq: one input and one output file at most"); return 1; }
                        var l = InStream(ua.Count > 0 ? new List<string> { ua[0] } : new List<string>(), c); if (l == null) return 1;
                        bool cnt = fl.Contains('c'), dup = fl.Contains('d'), uniqOnly = fl.Contains('u'); var cmp = fl.Contains('i') ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
                        Func<string, string> key = x => { string y = x; for (int q = 0; q < skipF; q++) { var fm = Regex.Match(y, @"^\s*\S+"); y = fm.Success ? y.Substring(fm.Length) : ""; } return skipC >= y.Length ? "" : y.Substring(skipC); };
                        var outL = new List<string>(); string prev = null, prevK = null; int n = 0;
                        Action fl0 = () => { if (prev == null) return; if (dup && n < 2) return; if (uniqOnly && n > 1) return; outL.Add(cnt ? n.ToString(CultureInfo.InvariantCulture).PadLeft(7) + " " + prev : prev); };
                        foreach (var x in l) { string kx = key(x); if (prev != null && cmp.Equals(kx, prevK)) { n++; continue; } fl0(); prev = x; prevK = kx; n = 1; }
                        fl0();
                        if (ua.Count == 2) { string r = Real(Abs(ua[1])); if (r == null) { Err(c, "uniq: " + ua[1] + ": can't write there"); return 1; } if (!Writable(r, ua[1], "uniq", c)) return 1; File.WriteAllText(r, outL.Count == 0 ? "" : string.Join("\n", outL) + "\n"); return 0; }
                        foreach (var x in outL) OL(c, x); return 0;
                    }
                case "wc": return Wc(args, c);
                case "tee": { string txt = c.Stdin ?? ""; foreach (var f in Files(args)) { string r = Real(Abs(f)); if (r == null) { Err(c, "tee: " + f + ": can't write there"); return 1; } if (!Writable(r, f, "tee", c)) return 1; if (Flags(args).Contains('a')) File.AppendAllText(r, txt); else File.WriteAllText(r, txt); } O(c, txt, ShFg); return 0; }
                case "flowstep": return FlowStepCmd(args, c);   /* 21 Dec: Flow's own marker between steps (only in a run Flow started) - $? passes through */
                case "echo":   /* #31: -n leaves the newline off; -e reads \n \t \\ escapes */
                    {
                        bool nl = true, esc = false; int k = 0;
                        while (k < args.Count && Regex.IsMatch(args[k], "^-[neE]+$")) { if (args[k].Contains("n")) nl = false; if (args[k].Contains("e")) esc = true; if (args[k].Contains("E")) esc = false; k++; }
                        string t = string.Join(" ", args.Skip(k)); if (esc) { bool cut; t = Escapes(t, false, out cut); if (cut) nl = false; }
                        O(c, nl ? t + "\n" : t, ShFg); return 0;
                    }
                case "printf": return Printf(args, c);
                case "cp": case "mv": return CpMv(cmd == "mv", args, c);
                case "mkdir": { if (Files(args).Count == 0) { Err(c, "mkdir: missing operand"); return 1; } int mbad = 0; foreach (var d in Files(args)) { string r = Real(Abs(d)); if (r == null) { Err(c, "mkdir: " + d + ": not on a disk"); mbad = 1; continue; } if (!Writable(r, d, "mkdir", c)) { mbad = 1; continue; } if (Directory.Exists(r) && !Flags(args).Contains('p')) { Err(c, "mkdir: " + d + ": already exists"); mbad = 1; continue; } Directory.CreateDirectory(r); } return mbad; }   /* L4: each one tried */
                case "touch":   /* #91: flags are flags; -c never creates */
                    {
                        bool noCreate = Flags(args).Contains('c');
                        if (Files(args).Count == 0) { Err(c, "touch: missing file operand"); return 1; }   /* round 6 D2-11 */
                        int tbad = 0; foreach (var f in Files(args)) { string r = Real(Abs(f)); if (r == null) { Err(c, "touch: " + f + ": not on a disk"); tbad = 1; continue; } if (!Writable(r, f, "touch", c)) { tbad = 1; continue; } if (File.Exists(r)) File.SetLastWriteTime(r, DateTime.Now); else if (!noCreate) File.WriteAllText(r, ""); }
                        return tbad;
                    }
                case "rm": return Rm(args, c);
                case "allow": return AllowCmd(args, c);   /* 14 Dec: FullView.ShellWork.cs */
                case "where": return WhereCmd(c);
                case "peek": return PeekCmd(args, c);
                case "redact": return RedactCmd(args, c);
                case "numbers": return NumbersCmd(args, c);
                case "rmdir": { foreach (var d in Files(args)) { string v = Abs(d), r = Real(v); if (r == null || !Directory.Exists(r)) { Err(c, "rmdir: " + d + ": not a folder"); return 1; } if (!Writable(r, d, "rmdir", c)) return 1; if (v.Count(ch => ch == '/') <= 1 || r.TrimEnd('\\').Length <= 3) { Err(c, "rmdir: won't remove " + d); return 1; } if (Directory.EnumerateFileSystemEntries(r).Any()) { Err(c, "rmdir: " + d + ": not empty"); return 1; } Directory.Delete(r); } return 0; }
                case "find": return Find(args, c);
                case "stat": return Stat(args, c);
                case "basename": { if (args.Count == 0) { Err(c, "basename: missing operand"); return 1; } string b = args[0].TrimEnd('/'); b = b.Substring(b.LastIndexOf('/') + 1); if (args.Count > 1 && b.EndsWith(args[1], StringComparison.Ordinal) && b != args[1]) b = b.Substring(0, b.Length - args[1].Length); OL(c, b); return 0; }
                case "dirname": if (args.Count == 0) { Err(c, "dirname: missing operand"); return 1; } foreach (var dn0 in args) OL(c, DirName(dn0)); return 0;   /* 19 Dec: "/" is "/", and every name given gets its line */
                case "realpath": case "readlink": foreach (var f in Files(args)) { string v = Abs(f), r = Real(v); OL(c, r != null ? v + "   (" + r + ")" : v); } return 0;
                case "which": case "type": { int miss = 0; foreach (var w in args) { bool fn; lock (Env.Vars) fn = Env.Funcs.ContainsKey(w); bool kw = ShKeywords.Contains(w); /* hunters11 L-12: functions and keywords too */ bool known = fn || kw || ShCmds.Contains(w) || shTools.Any(t => t.Id == w); if (!known) miss++; OL(c, fn ? w + " is a function (defined in this session)" : kw ? w + " is a shell keyword" : ShCmds.Contains(w) ? w + " is a shell command" : shTools.Any(t => t.Id == w) ? w + " is a tool: /tools/" + ToolDir(shTools.First(t => t.Id == w).Group) + "/" + w : w + ": not found"); } return miss > 0 || args.Count == 0 ? 1 : 0; }   /* round 6 D2-11: not found is exit 1 */
                case "open": case "go": return Open(args, c);
                case "pages": foreach (var id in ShPageIds()) { O(c, "  " + id.PadRight(12), ShCyan); OL(c, NavInfo.ContainsKey(id) ? NavName(id) : id, ShDim); } return 0;
                case "status": Status(c); return 0;
                case "debug": Debug(c); return 0;
                case "log": Log(args.Count > 0 ? args[0] : "20", c); return 0;
                case "history": for (int k = 0; k < shHist.Count; k++) OL(c, (k + 1).ToString(CultureInfo.InvariantCulture).PadLeft(5) + "  " + shHist[k], ShDim); return 0;
                case "clear": case "cls": Ui(delegate { if (args.Contains("-x")) term.Clear(); else term.ClearScreen(); }); return 0;   /* hunters11 shell ML-7: clear -x wipes the scrollback too */
                case "copy": if (shLast == "") { Err(c, "nothing to copy yet - run a tool first (or select text and press Ctrl+C)"); return 1; } { bool put = false; using (var did = new ManualResetEvent(false)) { Ui(delegate { try { Clipboard.SetText(shLast); put = true; } catch (Exception e) { if (!(e is System.Runtime.InteropServices.ExternalException || e is ThreadStateException)) throw; } try { did.Set(); } catch (ObjectDisposedException) { } }); did.WaitOne(5000); }
                    if (!put) { Err(c, "copy: the clipboard is busy - try again"); return 1; } OL(c, "copied the last result", ShGreen); return 0; }
                case "save": { if (shLast == "") { Err(c, "nothing to save yet - or run it with  > file.txt"); return 1; } string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Terminal-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt"); for (int k = 2; File.Exists(f) && k < 100; k++) f = Regex.Replace(f, @"(-\d+)?\.txt$", "-" + k + ".txt");   /* hunters11 shell L-18 */ File.WriteAllText(f, shLast); OL(c, "saved: " + f, ShGreen); return 0; }
                // #6: exit / return stop the script (with their code); typed at the prompt, exit also leaves the shell page
                case "exit": case "quit": case "logout": case "return":
                    {
                        int code = Env.LastExit; if (args.Count > 0 && !int.TryParse(args[0], out code)) { Err(c, cmd + ": " + args[0] + ": a number is needed"); code = 2; }
                        if (cmd != "return" && !c.Script && !c.Job.Bg && !c.Sub) Ui(delegate { tab = "overview"; ShowTab(); SyncNav(); });
                        throw new ShFlow(cmd == "return" ? "return" : "exit", code & 255, 1);
                    }
                case "break": case "continue":   /* #23 */
                    {
                        int lv = 1; if (args.Count > 0 && (!int.TryParse(args[0], out lv) || lv < 1)) { Err(c, cmd + ": " + args[0] + ": a loop count is needed"); return 1; }
                        if (loopDepth == 0) { Err(c, cmd + ": only meaningful in a for, while or until loop"); return 1; }   /* hunters11 shell L-11: an error, so a script sees it */
                        throw new ShFlow(cmd, 0, Math.Min(lv, loopDepth));
                    }
                case "lab": return ShLab(args, c);
                case "whatswrong": return ShDiagnose(args, c);
                case "diagnose": return ShDx(args, c);
                case "evidence": return ShEvidence(c);
                case "checkup": return ShCheckup(args, c);
                case "verdict": return ShVerdict(Checkups.LastVerdict, c);
                case "privacy": return ShPrivacy(args, c);
                case "journey": return ShJourney(args, c);
                case "allchecks": return ShAllChecks(args, c);
                case "source": case ".": case "sh": case "bash": if (args.Count == 0) { Err(c, "usage: source <file.sh> [args] [--yes]"); return 1; } return Source(args[0], args.Skip(1).ToList(), c, cmd == "source" || cmd == ".");
                case "alltools": return AllTools(args.Contains("--yes"), c);
                case "parallel": return Parallel(args, c);
                case "less": case "more": case "most": return Less(args, c);
                case "jobs": lock (shJobs) foreach (var j in shJobs.Where(z => !z.Done)) OL(c, "[" + j.Id + "]  Running   " + j.Cmd, ShCyan); return 0;
                case "wait":   /* #55: wait %n waits for that job */
                    {
                        var ids = args.Select(w => { int id; return int.TryParse(w.TrimStart('%'), out id) ? id : -1; }).Where(z => z > 0).ToList(); int last = 0;
                        if (args.Count > 0 && ids.Count == 0) { Err(c, "wait: " + args[0] + ": not a job (%1 or 1)"); return 127; }
                        var until = DateTime.UtcNow.AddMinutes(60);
                        while (!c.Job.Cancel && DateTime.UtcNow < until)
                        {
                            bool any; lock (shJobs) any = shJobs.Any(z => !z.Done && z != c.Job && (ids.Count == 0 || ids.Contains(z.Id)));
                            if (!any) break; Thread.Sleep(100);
                        }
                        lock (shJobs) foreach (var id in ids) { int ex; if (shDone.TryGetValue(id, out ex)) last = ex; else if (!shJobs.Any(z => z.Id == id)) { Err(c, "wait: %" + id + ": no such job"); last = 127; } }
                        return c.Job.Cancel ? 130 : last;
                    }
                case "kill":
                    {
                        int ex0 = 0;
                        foreach (var w in args.Where(z => !Regex.IsMatch(z, "^-[0-9A-Z]+$")))
                        {
                            int id; if (!w.StartsWith("%", StringComparison.Ordinal) || !int.TryParse(w.Substring(1), out id)) { Err(c, "kill: " + w + ": only this shell's jobs (%1) - Terminal never stops Windows programs"); ex0 = 1; continue; }
                            ShJob j; lock (shJobs) j = shJobs.FirstOrDefault(z => z.Id == id);
                            if (j == null) { bool fin; lock (shJobs) fin = shDone.ContainsKey(id); Err(c, "kill: %" + id + (fin ? ": already finished" : ": no such job")); ex0 = 1; continue; }
                            j.Cancel = true; j.CancelAt = DateTime.UtcNow; lock (j.Runs) foreach (var r in j.Runs) r.Stop = true; OL(c, "[" + id + "] stopping  " + j.Cmd, ShAmber);
                        }
                        return ex0;
                    }
                case "sleep": { double s = 0; if (args.Count == 0) { Err(c, "sleep: missing operand"); return 1; } foreach (var sa in args) { var sm = Regex.Match(sa, @"^([0-9.]+)([smhd]?)$"); double one; if (!sm.Success || !double.TryParse(sm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out one)) { Err(c, "sleep: " + sa + ": a number of seconds (or 2m, 1h)"); return 1; } s += one * (sm.Groups[2].Value == "m" ? 60 : sm.Groups[2].Value == "h" ? 3600 : sm.Groups[2].Value == "d" ? 86400 : 1); }   /* round 6 D2-22: every argument counts, as GNU */ if (s > 3600) Err(c, "sleep: at most 1 hour here - sleeping 1h");   /* hunters11 shell L-15 */ var until = DateTime.UtcNow.AddSeconds(Math.Min(3600, s)); while (!c.Job.Cancel && DateTime.UtcNow < until) Thread.Sleep(50); return c.Job.Cancel ? 130 : 0; }
                case "seq":   /* round 6 D2-22: fractions (0 0.5 2) with as many decimals as the inputs have; -w pads with zeros */
                    {
                        bool pad = args.Contains("-w"); string ssep = null; var sargs = new List<string>(args);
                        for (int k = 0; k < sargs.Count; k++) { string w = sargs[k]; if (w == "-s" && k + 1 < sargs.Count) { ssep = Escapes(sargs[k + 1]); sargs.RemoveRange(k--, 2); } else if (w.StartsWith("-s", StringComparison.Ordinal) && w.Length > 2) { ssep = Escapes(w.Substring(2)); sargs.RemoveAt(k--); } }   /* Hunt3: seq -s, 1 5 (and -s ' ') - the separator was taken for a number or dropped */
                        var raw = sargs.Where(z => z != "-w" && (!z.StartsWith("-", StringComparison.Ordinal) || Regex.IsMatch(z, @"^-[\d.]"))).ToList();
                        var nums = raw.Select(z => { decimal v; return decimal.TryParse(z, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? (decimal?)v : null; }).ToList();
                        if (nums.Count == 0 || nums.Count > 3 || nums.Any(z => z == null)) { Err(c, "usage: seq [-w] [-s sep] [first [step]] last"); return 1; }
                        decimal a0 = nums.Count > 1 ? nums[0].Value : 1, st = nums.Count > 2 ? nums[1].Value : 1, b0 = nums[nums.Count - 1].Value; if (st == 0) { Err(c, "seq: the step can't be 0"); return 1; }
                        int dec = raw.Select(z => z.Contains(".") ? z.Length - z.IndexOf('.') - 1 : 0).DefaultIfEmpty(0).Max(); string fmt = dec > 0 ? "0." + new string('0', dec) : "0";
                        int width = pad ? new[] { a0, b0 }.Select(z => z.ToString(fmt, CultureInfo.InvariantCulture).Length).Max() : 0; int n = 0; var joined = ssep != null ? new StringBuilder() : null;
                        for (decimal v = a0; st > 0 ? v <= b0 : v >= b0; v += st)
                        {
                            string t = v.ToString(fmt, CultureInfo.InvariantCulture); if (pad) t = v < 0 ? "-" + t.Substring(1).PadLeft(width - 1, '0') : t.PadLeft(width, '0');
                            if (joined != null) { if (n > 0) joined.Append(ssep); joined.Append(t); if (joined.Length > ShMaxCap) throw new ShTooBig(); } else OL(c, t);   /* T112-2: seq -s is capped as it grows */
                            if (++n >= 1000000) { Err(c, "seq: stopped at 1,000,000 numbers"); break; }
                            if ((n & 4095) == 0 && c.Job.Cancel) break;   /* Hunt3: Ctrl+C stops it */
                            if ((st > 0 && v > decimal.MaxValue - st) || (st < 0 && v < decimal.MinValue - st)) break;   /* Hunt3: no overflow at decimal's end */
                        }
                        if (joined != null && n > 0) OL(c, joined.ToString());
                        return 0;
                    }
                case "date": return ShDate(args, c);   /* 29 Nov: -u, -d, +%a %b %s %Z ... (FullView.ShellMore.cs) */
                case "whoami": OL(c, ShUser); return 0;
                case "hostname": if (args.Contains("-I") || args.Contains("-i")) { OL(c, string.Join(" ", HostIps())); return 0; } OL(c, ShHost); return 0;
                case "uname": OL(c, args.Contains("-a") ? "Terminal " + ShHost + " " + Environment.OSVersion.Version + " " + Program.Version + " " + (Environment.Is64BitOperatingSystem ? "x86_64" : "i686") + " Windows" : "Terminal"); return 0;
                case "env": case "set": case "printenv": if (cmd == "set" && args.Count > 0) { Err(c, "set " + string.Join(" ", args) + ": this set only lists the variables - it has no options (a script goes on after a command that fails: use  cmd || exit 1)"); return 2; }   /* set -e listed every variable and changed nothing */ if (cmd == "printenv" && args.Count > 0) { int miss = 0; foreach (var nm in args) { string pv = Var(nm, c); lock (Env.Vars) { if (!Env.Vars.ContainsKey(nm) && !Env.Arrs.ContainsKey(nm) && pv == "") { miss = 1; continue; } } OL(c, pv); } return miss; }   /* printenv NAME: just its value */
                    lock (Env.Vars) { foreach (var kv in Env.Vars.OrderBy(z => z.Key)) OL(c, kv.Key + "=" + kv.Value); foreach (var kv in Env.Arrs.OrderBy(z => z.Key)) OL(c, kv.Key + "=(" + string.Join(" ", kv.Value.Where(z => z != null).Select(ShQuote)) + ")"); if (cmd == "set") foreach (var kv in Env.Funcs.OrderBy(z => z.Key)) OL(c, kv.Key + " () { ... }"); } OL(c, "HOME=/home  PWD=" + Env.Cwd + "  USER=" + ShUser, ShDim); return 0;
                case "local":
                    {
                        if (c.Frame == null) { Err(c, "local: only inside a function"); return 1; }
                        bool localBad = false;
                        foreach (var w in args.Where(z => !z.StartsWith("-", StringComparison.Ordinal)))
                        {
                            var m = Regex.Match(w, "^([A-Za-z_][A-Za-z0-9_]*)(?:=(.*))?$", RegexOptions.Singleline); if (!m.Success) { Err(c, "local: " + w + ": not a name"); localBad = true; continue; }
                            string nm = m.Groups[1].Value, ov;
                            lock (Env.Vars) { if (!c.Frame.ContainsKey(nm)) c.Frame[nm] = Env.Vars.TryGetValue(nm, out ov) ? ov : null; List<string> la; if (Env.Arrs.TryGetValue(nm, out la)) { if (!c.Frame.ContainsKey("\u000E" + nm)) c.Frame["\u000E" + nm] = ArrPack(la); Env.Arrs.Remove(nm); } Env.Vars[nm] = m.Groups[2].Success ? m.Groups[2].Value : ""; }   /* review NH-3: local a hides the array a too */
                        }
                        return localBad ? 1 : 0;
                    }
                case "export": case "declare": case "typeset": case "readonly":
                    {
                        if (cmd != "export" && args.Any(z => Regex.IsMatch(z, "^-[a-zA-Z]*A"))) { Err(c, cmd + " -A: arrays here are numbered (a[0], a[1]) - names as keys aren't"); return 2; }   /* every key was read as 0: the last value came back for all */
                        bool ro = cmd == "readonly" || (args.Contains("-r") && (cmd == "declare" || cmd == "typeset"));
                        foreach (var w in args.Where(z => !z.StartsWith("-", StringComparison.Ordinal)))
                        {
                            var m = Regex.Match(w, "^([A-Za-z_][A-Za-z0-9_]*)(?:=(.*))?$", RegexOptions.Singleline); if (!m.Success) continue; string nm = m.Groups[1].Value;
                            if (m.Groups[2].Success) { if (Env.RO.Contains(nm)) { Err(c, cmd + ": " + nm + ": readonly variable"); return 1; } lock (Env.Vars) Env.Vars[nm] = m.Groups[2].Value; }
                            if (ro) lock (Env.Vars) Env.RO.Add(nm);
                        }
                        return 0;
                    }
                case "unset":
                    { bool unsetBad = false;
                    lock (Env.Vars)
                        foreach (var w in args)
                        {
                            if (w == "-f" || w == "-v") continue;
                            var em = Regex.Match(w, @"^([A-Za-z_][A-Za-z0-9_]*)\[(-?\d+)\]$"); List<string> arr;
                            if (Env.RO.Contains(em.Success ? em.Groups[1].Value : w)) { Err(c, "unset: " + w + ": readonly variable"); unsetBad = true; continue; }
                            if (em.Success) { if (Env.Arrs.TryGetValue(em.Groups[1].Value, out arr)) { int k = int.Parse(em.Groups[2].Value, CultureInfo.InvariantCulture); if (k < 0) k += arr.Count; if (k >= 0 && k < arr.Count) arr[k] = null; } continue; }   /* review NH-8: a[-1] is the last one */
                            if (args.Contains("-f")) Env.Funcs.Remove(w); else { bool hadVar = Env.Vars.Remove(w) | Env.Arrs.Remove(w); if (!args.Contains("-v") && !hadVar) Env.Funcs.Remove(w); }   /* hunters11 shell L-13: as bash - a variable goes first, the function only when there is none */
                        }
                    return unsetBad ? 1 : 0; }   /* round 6 D2-11 */
                case "read": return Read(args, c);
                case "test": case "[":   /* #52: [ needs its ] */
                    {
                        if (cmd == "[") { if (args.Count == 0 || args[args.Count - 1] != "]") { Err(c, "[: missing ]"); return 2; } args = args.Take(args.Count - 1).ToList(); }
                        try { return Test(args) ? 0 : 1; } catch (FormatException fe) { Err(c, cmd + ": " + fe.Message); return 2; }
                    }
                case "true": case ":": return 0;
                case "false": return 1;
                case "time":   /* #67: the timing goes the errors' way, not into a pipe */
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew(); int r = args.Count == 0 ? 0 : Dispatch(args, c);
                        ErrRaw(c, "real " + sw.Elapsed.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture) + " s\n", ShDim); return r;
                    }
                case "nano": case "vim": case "vi": case "edit": return Edit(cmd == "vim" || cmd == "vi", args, c);
                case "hash": { if (args.Count == 0) { Err(c, "usage: hash <file> - SHA-256 (sha256sum and the hashf tool do more)"); return 1; } return HashSum("sha256sum", args, c); }
            }
            return SysCmd(cmd, args, c);   /* df free ps top ip ss ... (FullView.ShellSys.cs) */
        }
        // -- ends the options, as everywhere: rm -- -x removes the file called -x
        static string Flags(List<string> args) { int dd = args.IndexOf("--"); return string.Concat((dd < 0 ? args : args.Take(dd)).Where(z => z.Length > 1 && z.StartsWith("-", StringComparison.Ordinal) && !z.StartsWith("--", StringComparison.Ordinal) && !Regex.IsMatch(z, @"^-\d")).Select(z => z.Substring(1))); }
        static List<string> Files(List<string> args) { int dd = args.IndexOf("--"); return (dd < 0 ? args : args.Take(dd)).Where(z => z == "-" || !z.StartsWith("-", StringComparison.Ordinal)).Concat(dd < 0 ? new string[0] : args.Skip(dd + 1)).ToList(); }
        static string Escapes(string t) { bool cut; return Escapes(t, true, out cut); }
        // the escapes of echo -e and printf's %b (inC false: an octal number starts with \0, and \c ends the output) and of a printf format and $'...' (inC)
        static string Escapes(string t, bool inC, out bool cut)
        {
            cut = false; if (t.IndexOf('\\') < 0) return t;
            var sb = new StringBuilder(); var by = new List<byte>();   /* \303\251 is two bytes of one UTF-8 letter */
            Action flush = () => { if (by.Count > 0) { sb.Append(Encoding.UTF8.GetString(by.ToArray())); by.Clear(); } };
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] != '\\' || i + 1 >= t.Length) { flush(); sb.Append(t[i]); continue; }
                char n = t[++i]; int val = 0, d = 0;
                if ((n >= '0' && n <= '7' && (inC || n == '0')) || n == 'x')
                {
                    int bas = n == 'x' ? 16 : 8, max = n == 'x' ? 2 : 3, k = inC && n != 'x' ? i : i + 1;
                    while (d < max && k < t.Length && ShDigit(t[k]) < bas) { val = val * bas + ShDigit(t[k]); k++; d++; }
                    if (d == 0 && n == 'x') { flush(); sb.Append("\\x"); continue; }
                    i = k - 1; val &= 255; if (val >= 128) by.Add((byte)val); else { flush(); sb.Append((char)val); }
                    continue;
                }
                flush();
                switch (n)
                {
                    case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case '\\': sb.Append('\\'); break; case 'r': sb.Append('\r'); break; case 'a': sb.Append('\a'); break; case 'e': case 'E': sb.Append('\u001b'); break;
                    case 'f': sb.Append('\f'); break; case 'v': sb.Append('\v'); break; case 'b': sb.Append('\b'); break;
                    case 'c': if (inC) { sb.Append("\\c"); break; } cut = true; return sb.ToString();
                    case '"': case '\'': case '?': if (!inC) sb.Append('\\'); sb.Append(n); break;
                    case 'u': case 'U':
                        {
                            int k = i + 1; while (d < (n == 'u' ? 4 : 8) && k < t.Length && ShDigit(t[k]) < 16) { val = val * 16 + ShDigit(t[k]); k++; d++; }
                            if (d == 0 || val < 0 || val > 0x10FFFF || (val >= 0xD800 && val < 0xE000)) { sb.Append('\\').Append(n); break; }
                            sb.Append(char.ConvertFromUtf32(val)); i = k - 1; break;
                        }
                    default: sb.Append('\\').Append(n); break;
                }
            }
            flush(); return sb.ToString();
        }
        static int ShDigit(char ch) { return ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'a' && ch <= 'f' ? ch - 'a' + 10 : ch >= 'A' && ch <= 'F' ? ch - 'A' + 10 : 99; }
        // #22: the format is used again until the arguments run out; %s %d %i %f %x %o %c %b %% with flags, width and precision
        int Printf(List<string> args, ShCtx c)
        {
            if (args.Count == 0) { Err(c, "usage: printf FORMAT [arguments...]"); return 2; }
            if (args[0] == "-v")   /* printf -v name: into the variable */
            {
                if (args.Count < 3 || !Regex.IsMatch(args[1], "^[A-Za-z_][A-Za-z0-9_]*$")) { Err(c, "printf: -v needs a variable's name, then the format"); return 2; }
                if (Env.RO.Contains(args[1])) { Err(c, "printf: " + args[1] + ": readonly variable"); return 1; }
                var vo = ShCapture(c); int vr = Printf(args.Skip(2).ToList(), c.To(vo)); lock (Env.Vars) Env.Vars[args[1]] = vo.Cap.ToString(); return vr;
            }
            string fmt = args[0]; var rest = args.Skip(1).ToList(); int ai = 0, ex = 0; bool stop = false; var sb = new StringBuilder();
            var spec = new Regex(@"%([-+ 0#]*)(\d+|\*)?(?:\.(\d+|\*)?)?([sdifxXocbeEgGuq%])");   /* round 6 D2-24: %e %g %u and .* too */
            do
            {
                int start = ai;
                bool cutB = false; long built = 0;   /* 19 Dec (T112-3): counted while one format is filled - 100 wide specs never build 100 M characters first */
                string outp = spec.Replace(Escapes(fmt.Replace("\\%", "%%"), true, out stop), m =>
                {
                    if (cutB) return "";
                    char k = m.Groups[4].Value[0]; if (k == '%') return "%";
                    string flags = m.Groups[1].Value; int width = 0; if (m.Groups[2].Value == "*") { int.TryParse(ai < rest.Count ? rest[ai++] : "0", out width); } else if (m.Groups[2].Success) int.TryParse(m.Groups[2].Value, out width);
                    int prec = -1; if (m.Groups[3].Value == "*") { int.TryParse(ai < rest.Count ? rest[ai++] : "0", out prec); } else if (m.Groups[3].Success && m.Groups[3].Value != "") { if (!int.TryParse(m.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out prec)) prec = int.MaxValue; } else if (m.Value.Contains(".")) prec = 0;
                    if (width > 1000000 || width < -1000000 || prec > 1000000) throw new ShTooBig();   /* review 1.1.6 (security #9): checked before any padding */
                    string a = ai < rest.Count ? rest[ai++] : ""; string v;
                    switch (k)
                    {
                        case 's': v = prec >= 0 && a.Length > prec ? a.Substring(0, prec) : a; break;
                        case 'b': { bool cb; v = Escapes(a, false, out cb); cutB |= cb; break; }
                        case 'q': v = ShQuote(a); break;
                        case 'e': case 'E': case 'g': case 'G':
                            {
                                double d; if (!double.TryParse(a == "" ? "0" : a, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) { Err(c, "printf: " + a + ": not a number"); ex = 1; d = 0; }
                                int p6 = prec >= 0 ? prec : 6;
                                if (double.IsNaN(d) || double.IsInfinity(d)) { v = double.IsNaN(d) ? "nan" : d > 0 ? "inf" : "-inf"; if (k == 'E' || k == 'G') v = v.ToUpperInvariant(); }   /* 20 Dec: C prints nan / inf - reading NaN's exponent threw */
                                else if (k == 'e' || k == 'E') { v = d.ToString((k == 'e' ? "e" : "E") + p6, CultureInfo.InvariantCulture); v = Regex.Replace(v, @"([eE][+-])0*(\d\d)", "$1$2"); }   /* C's two-digit exponent: 1.500000e+00 */
                                else { int pg = Math.Max(1, p6); double ad = Math.Abs(d); int ex10 = ad == 0 ? 0 : int.Parse(ad.ToString("e" + (pg - 1), CultureInfo.InvariantCulture).Split('e')[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);   /* 19 Dec: the exponent after rounding to the precision, as C does (999999.5 is 1e+06) */ if (ex10 < -4 || ex10 >= pg) { v = d.ToString((k == 'g' ? "e" : "E") + (pg - 1), CultureInfo.InvariantCulture); v = Regex.Replace(v, @"\.?0+([eE])", "$1"); v = Regex.Replace(v, @"([eE][+-])0*(\d\d)", "$1$2"); } else { v = d.ToString("F" + Math.Max(0, pg - 1 - ex10), CultureInfo.InvariantCulture); if (v.Contains(".")) v = v.TrimEnd('0').TrimEnd('.'); } }
                                if (flags.Contains("+") && d >= 0) v = "+" + v; break;
                            }
                        case 'c': v = a.Length > 0 ? a.Substring(0, 1) : ""; break;
                        case 'f': { double d; if (!double.TryParse(a == "" ? "0" : a, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) { Err(c, "printf: " + a + ": not a number"); ex = 1; d = 0; } v = d.ToString("F" + (prec >= 0 ? prec : 6), CultureInfo.InvariantCulture); if (flags.Contains("+") && d >= 0) v = "+" + v; break; }
                        default:
                            {
                                long n; if (!PrintfInt(a, out n)) { Err(c, "printf: " + a + ": not a whole number"); ex = 1; n = 0; }
                                v = k == 'u' ? ((ulong)n).ToString(CultureInfo.InvariantCulture) : k == 'x' ? n.ToString("x", CultureInfo.InvariantCulture) : k == 'X' ? n.ToString("X", CultureInfo.InvariantCulture) : k == 'o' ? Convert.ToString(n, 8) : n.ToString(CultureInfo.InvariantCulture);
                                if (flags.Contains("+") && n >= 0 && (k == 'd' || k == 'i')) v = "+" + v; break;
                            }
                    }
                    if (built + Math.Max(v.Length, width) > ShMaxCap) throw new ShTooBig(); built += Math.Max(v.Length, width);
                    if (v.Length < width) v = flags.Contains("-") ? v.PadRight(width) : flags.Contains("0") && k != 's' ? (v.StartsWith("-", StringComparison.Ordinal) ? "-" + v.Substring(1).PadLeft(width - 1, '0') : v.PadLeft(width, '0')) : v.PadLeft(width);
                    return v;
                });
                sb.Append(outp); if (sb.Length > 65536) { O(c, sb.ToString(), ShFg); sb.Clear(); }   /* QA 29 Nov: out as it goes, so O()'s caps see it - never 100 MB held here first */
                if (stop || cutB) break;   /* \c: nothing after it */
                if (ai == start) break;   /* the format takes no arguments: once */
            } while (ai < rest.Count);
            O(c, sb.ToString(), ShFg); return ex;
        }
        // what C's %d takes: 42, 0x1F, 010 (octal), and 'a - the character's own number
        static bool PrintfInt(string a, out long n)
        {
            n = 0; if (a == "") return true;
            if (a.Length > 1 && (a[0] == '\'' || a[0] == '"')) { n = char.IsHighSurrogate(a[1]) && a.Length > 2 ? char.ConvertToUtf32(a, 1) : a[1]; return true; }
            string s = a.Trim(); bool neg = s.StartsWith("-", StringComparison.Ordinal); string u = neg || s.StartsWith("+", StringComparison.Ordinal) ? s.Substring(1) : s;
            if (u.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { if (!long.TryParse(u.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n)) return false; }
            else if (u.Length > 1 && u.Length < 22 && Regex.IsMatch(u, "^0[0-7]+$")) { foreach (char ch in u) n = n * 8 + (ch - '0'); }
            else return long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n);
            if (neg) n = -n; return true;
        }
        // #61: every file, and a total; -c bytes, -m characters
        int Wc(List<string> args, ShCtx c)
        {
            string fl = Flags(args); var files = Files(args);
            if (fl.Contains('L'))   /* round 6 D2-13: the longest line's length (as GNU, in characters) */
            {
                int exL = 0; long all = 0; var srcs = files.Count == 0 ? new List<string> { "-" } : files;
                foreach (var f in srcs) { var ls = StreamLines(f, c); if (ls == null) { exL = 1; continue; } long mx = 0; foreach (var x in ls) mx = Math.Max(mx, x.Length); all = Math.Max(all, mx); OL(c, mx.ToString(CultureInfo.InvariantCulture).PadLeft(7) + (files.Count > 0 ? " " + f : "")); }
                if (files.Count > 1) OL(c, all.ToString(CultureInfo.InvariantCulture).PadLeft(7) + " total");
                return exL;
            }
            bool l = fl.Contains('l'), w = fl.Contains('w'), b = fl.Contains('c'), m = fl.Contains('m'); if (!l && !w && !b && !m) { l = w = b = true; }
            long tl = 0, tw = 0, tb = 0, tm = 0; int ex = 0;
            Action<long, long, long, long, string> line = (a1, a2, a3, a4, name) => { var p = new List<string>(); if (l) p.Add(a1.ToString(CultureInfo.InvariantCulture).PadLeft(7)); if (w) p.Add(a2.ToString(CultureInfo.InvariantCulture).PadLeft(7)); if (m) p.Add(a4.ToString(CultureInfo.InvariantCulture).PadLeft(7)); if (b) p.Add(a3.ToString(CultureInfo.InvariantCulture).PadLeft(8)); string s0 = string.Join(" ", p).TrimStart(); OL(c, name == null ? s0 : s0 + " " + name); };
            Action<IEnumerable<string>, string> count = (ls, name) => { long a1 = 0, a2 = 0, a3 = 0, a4 = 0; foreach (var x in ls) { a1++; a2 += Regex.Matches(x, @"\S+").Count; a4 += x.Length + 1; a3 += Encoding.UTF8.GetByteCount(x) + 1; } tl += a1; tw += a2; tb += a3; tm += a4; line(a1, a2, a3, a4, name); };
            if (files.Count == 0) { if (NoInput(c)) return 1; string t = c.Stdin; long a1 = t.Count(ch => ch == '\n'), a2 = Regex.Matches(t, @"\S+").Count; line(a1, a2, Encoding.UTF8.GetByteCount(t), t.Length, null); return 0; }
            // #61: what GNU wc counts - newline characters, the file's real bytes, characters and words - not rebuilt lines
            foreach (var f in files)
            {
                string av = f == "-" ? null : Abs(f), rp = av == null || av.StartsWith("/proc/", StringComparison.Ordinal) ? null : Real(av);
                if (rp == null) { var ls = StreamLines(f, c); if (ls == null) { ex = 1; continue; } string t = string.Join("\n", ls) + (ls.Any() ? "\n" : ""); long w0 = Regex.Matches(t, @"\S+").Count; tl += t.Count(ch => ch == '\n'); tw += w0; tb += Encoding.UTF8.GetByteCount(t); tm += t.Length; line(t.Count(ch => ch == '\n'), w0, Encoding.UTF8.GetByteCount(t), t.Length, f); continue; }
                if (!File.Exists(rp)) { Err(c, "wc: " + f + ": " + (Directory.Exists(rp) ? "is a folder" : "no such file")); ex = 1; continue; }
                long a1 = 0, a2 = 0, a3, a4 = 0; bool inW = false;
                try
                {
                    using (var fs = new FileStream(rp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        a3 = fs.Length;
                        using (var rd = new StreamReader(fs, Encoding.UTF8, true))
                        {
                            var buf = new char[65536]; int got;
                            while ((got = rd.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (c.Job.Cancel) return 130;
                                for (int i = 0; i < got; i++) { char ch = buf[i]; if (ch == '\n') a1++; bool sp = char.IsWhiteSpace(ch); if (!sp && !inW) a2++; inW = !sp; }
                                a4 += got;
                            }
                        }
                    }
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "wc: " + f + ": " + e.Message); ex = 1; continue; }
                tl += a1; tw += a2; tb += a3; tm += a4; line(a1, a2, a3, a4, f);
            }
            if (files.Count > 1) line(tl, tw, tb, tm, "total");
            return ex;
        }
        // #53: read a b c - one field each, the last takes the rest; from a pipe, or asked at the prompt
        int Read(List<string> args, ShCtx c)
        {
            bool sec = false, raw = false, partial = false; string ask = ""; var names = new List<string>();
            string arrName = null; double tmo = -1; int nchars = -1; char delim = '\n';
            for (int i = 0; i < args.Count; i++)   /* RG-8: the flags bash's read has take their value; an unknown one is an error, never a variable name */
            {
                string x = args[i];
                if (Regex.IsMatch(x, "^-[rs]+[aptnNd]?$") && x.Length > 2) { raw |= x.Contains("r"); sec |= x.Contains("s"); char tail = x[x.Length - 1]; if (tail == 'r' || tail == 's') continue; x = "-" + tail; }   /* read -ra a, read -rsp ask x */
                if (x == "-s") sec = true; else if (x == "-r") raw = true;
                else if (x == "-p" || x == "-t" || x == "-n" || x == "-N" || x == "-d" || x == "-a" || x == "-u")
                {
                    if (i + 1 >= args.Count) { Err(c, "read: " + x + " needs a value"); return 2; }
                    string v = args[++i]; if (x == "-p") ask = v; else if (x == "-a") arrName = v;
                    // hunters11 L-10: -t seconds, -n / -N characters, -d a stop character; -u only 0 (there's one input here)
                    else if (x == "-t") { if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out tmo) || tmo < 0) { Err(c, "read: " + v + ": not a number of seconds"); return 2; } }
                    else if (x == "-n" || x == "-N") { if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out nchars)) { Err(c, "read: " + v + ": not a number of characters"); return 2; } raw |= x == "-N"; }
                    else if (x == "-d") delim = v.Length == 0 ? '\0' : v[0];
                    else if (x == "-u" && v != "0") { Err(c, "read: -u " + v + ": this shell has one input (0)"); return 1; }
                }
                else if (x.StartsWith("-", StringComparison.Ordinal) && x.Length > 1) { Err(c, "read: " + x + ": not a flag read knows (-r -s -p -a -t -n -d)"); return 2; }
                else names.Add(x);
            }
            if (arrName != null && !Regex.IsMatch(arrName, "^[A-Za-z_][A-Za-z0-9_]*$")) { Err(c, "read: " + arrName + ": not a name"); return 2; }
            if (names.Count == 0) names.Add("REPLY");
            { var ro = names.Concat(arrName != null ? new[] { arrName } : new string[0]).FirstOrDefault(z => Env.RO.Contains(z)); if (ro != null) { Err(c, "read: " + ro + ": readonly variable"); return 1; } }   /* round 6 D2-6 */
            string ans;
            if (c.In != null)
            {
                if (c.In.AtEnd) return 1;
                // round 6 D2-16: without -r a backslash keeps the next character and a backslash at the end joins the next line (bash)
                var line = new StringBuilder();
                while (true)
                {
                    int nl = c.In.Find(delim);
                    if (nchars >= 0 && (nl < 0 || nl > nchars) && c.In.Left >= nchars) { line.Append(c.In.Take(nchars, 0)); break; }   /* -n N: N characters (or the line, if shorter) */
                    string part = (nl < 0 ? c.In.Take(c.In.Left, 0) : c.In.Take(nl, 1)).TrimEnd('\r'); if (nl < 0) partial = true;
                    if (raw) { line.Append(part); break; }
                    bool join = false;
                    for (int q = 0; q < part.Length; q++) { if (part[q] == '\\') { if (q + 1 < part.Length) line.Append(part[++q]); else join = true; } else line.Append(part[q]); }
                    if (!join || nl < 0) break;
                }
                ans = line.ToString();
            }
            else
            {
                if (c.Job.Bg) { Err(c, "read: nothing to read here - pipe lines into it (cat list.txt | while read h; do ...; done)"); return 1; }
                bool late; ans = ShAsk(ask, sec, tmo < 0 ? -1 : (int)Math.Min(int.MaxValue, tmo * 1000), out late);
                if (late) return 142;   /* timed out (bash: more than 128) */
                if (ans == null) return 130;
                if (delim != '\n' && delim != '\0') { int di = ans.IndexOf(delim); if (di >= 0) ans = ans.Substring(0, di); }
                if (nchars >= 0 && ans.Length > nchars) ans = ans.Substring(0, nchars);   /* typed a whole line: the first N characters */
            }
            // IFS=, read a b / while IFS= read -r line: split at those characters - or, empty, the line exactly as it is
            string ifs; lock (Env.Vars) if (!Env.Vars.TryGetValue("IFS", out ifs)) ifs = null;
            if (ifs != null && ifs.Replace("\r", "") != " \t\n")
            {
                var fl = IfsSplit(ans, ifs, arrName != null ? int.MaxValue : names.Count);
                lock (Env.Vars)
                    if (arrName != null) { Env.Vars.Remove(arrName); Env.Arrs[arrName] = fl; }
                    else for (int i = 0; i < names.Count; i++) Env.Vars[names[i]] = names[i] == "REPLY" && names.Count == 1 ? ans : i < fl.Count ? fl[i] : "";
                return partial ? 1 : 0;
            }
            if (arrName != null) { lock (Env.Vars) { Env.Vars.Remove(arrName); Env.Arrs[arrName] = ans.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).ToList(); } return partial ? 1 : 0; }   /* read -a a: one element per word */
            if (names.Count == 1) { lock (Env.Vars) Env.Vars[names[0]] = names[0] == "REPLY" ? ans : ans.Trim(); return partial ? 1 : 0; }
            var rest = ans.Trim();
            lock (Env.Vars)
                for (int i = 0; i < names.Count; i++)
                {
                    if (i == names.Count - 1) { Env.Vars[names[i]] = rest; break; }
                    var m = Regex.Match(rest, @"^(\S*)\s*(.*)$", RegexOptions.Singleline); Env.Vars[names[i]] = m.Groups[1].Value; rest = m.Groups[2].Value;
                }
            return partial ? 1 : 0;   /* round 6 D2-16: a last line with no newline is read, and says end-of-input (bash) */
        }

        // an unquoted $x or $(cmd) in pieces: at blanks, or at what IFS says (IFS=, was kept and never used). Not when the word has such
        // a character typed in it: bash splits only what came out of the variable
        string[] ShWords(string s, string raw)
        {
            string ifs; lock (Env.Vars) if (!Env.Vars.TryGetValue("IFS", out ifs)) ifs = null;
            if (ifs == null || s == "" || ifs.Replace("\r", "") == " \t\n" || (ifs != "" && Regex.Replace(raw, "\u0005[^\u0006]*\u0006|\u0007[^\u0006]*\u0006|\\$\\{[^}]*\\}", "").IndexOfAny(ifs.ToCharArray()) >= 0)) return s.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return IfsSplit(s, ifs, int.MaxValue).ToArray();
        }
        // bash's rule: blanks in IFS run together and are dropped at both ends, any other character ends one field; the last takes the rest
        static List<string> IfsSplit(string s, string ifs, int max)
        {
            var r = new List<string>(); if (ifs == "") { r.Add(s); return r; }
            Func<char, bool> ws = ch => (ch == ' ' || ch == '\t' || ch == '\n') && ifs.IndexOf(ch) >= 0; int at = 0, end = s.Length;
            while (at < end && ws(s[at])) at++; while (end > at && ws(s[end - 1])) end--;
            while (at < end)
            {
                int e = at; while (e < end && ifs.IndexOf(s[e]) < 0) e++;
                int nx = e; while (nx < end && ws(s[nx])) nx++; if (nx < end && ifs.IndexOf(s[nx]) >= 0) { nx++; while (nx < end && ws(s[nx])) nx++; }
                if (r.Count == max - 1 && nx < end) { r.Add(s.Substring(at, end - at)); return r; }
                r.Add(s.Substring(at, e - at)); at = nx;
            }
            return r;
        }

        // ---------- folders and files
        // where you are and what to type next - one dim line after a cd typed at the prompt (Adeeb, 1.1.6 test day: people wander
        // into their own files and don't know how to get back or what this folder is for). English on purpose: it's commands.
        void ShHint(string v, ShCtx c)
        {
            var seg = v.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); string top = seg.Length > 0 ? seg[0] : "", here, next;
            switch (top)
            {
                case "": here = "AdeeboMeter's own folders"; next = "cd pages · cd tools · cd data · help"; break;
                case "pages": here = seg.Length == 1 ? "every page of AdeeboMeter" : "the " + seg[1] + " page"; next = seg.Length == 1 ? "ls · cd <page> · open <page>" : "open  (go to this page) · cd .. · home"; break;
                case "tools": here = seg.Length == 1 ? "every tool, by group" : "the " + seg[1] + " tools"; next = seg.Length == 1 ? "ls · cd <group> · tools <word>" : "ls · man <tool> · <tool> <args> · home"; break;
                case "data": here = "AdeeboMeter's own folder - you can make, change and delete files here"; next = seg.Length > 1 && seg[1] == "scripts" ? "ls · ./health-check.sh · nano my-script.sh · open /data  (File Explorer)" : "ls · cd scripts · cp ~/Downloads/<file> . · open /data  (File Explorer)"; break;
                case "proc": here = "this PC as files"; next = "cat cpuinfo · cat meminfo · cat uptime · home"; break;
                default: here = "your PC's files - read-only here"; next = "ls · cat <file> · cp <file> /data/ · home  (back to AdeeboMeter)"; break;
            }
            O(c, "  " + here + "  →  ", ShDim); OL(c, next, Color.FromArgb(110, 150, 190));
        }
        int Cd(string p, ShCtx c)
        {
            bool dash = p == "-"; if (dash) p = Env.Prev;
            string v = Abs(p);
            if (!IsDir(v))
            {
                // "cd home" / "cd pages" from anywhere: the top folder of that name (Adeeb, 22 Nov) - else a page or a group of that name
                string bare = p.Trim('/').ToLowerInvariant();
                if (!p.Contains("/") && ShRoots.Any(z => z[0] == bare)) v = "/" + bare;
                else if (!p.Contains("/") && ShPageIds().Contains(bare)) v = "/pages/" + bare;
                else if (!p.Contains("/") && shTools != null && shTools.Any(t => ToolDir(t.Group) == bare)) v = "/tools/" + bare;
                else { Err(c, "cd: " + p + ": no such folder" + Near(p) + (Env.Cwd == "/home" || Env.Cwd.StartsWith("/home/", StringComparison.Ordinal) ? "  (AdeeboMeter's own folders are at /  -  cd /  then  ls)" : "")); return 1; }
            }
            string real = Real(v); if (real != null) { var seg = v.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); v = "/" + string.Join("/", seg.Take(seg[0] == "mnt" ? 2 : 1)) + VirtualTail(real, seg[0] == "mnt" ? char.ToUpperInvariant(seg[1][0]) + ":\\" : seg[0] == "home" ? Home : Program.DataDir); }
            Env.Prev = Env.Cwd; Env.Cwd = v;
            if (tEnv == null) Ui(ShPromptKeepHidden);   /* only the interactive shell's own cd moves the prompt (#8) */
            if (tEnv == null && !c.Script && c.Out.Screen && c.Job == shFg) ShHint(v, c);
            if (dash) OL(c, Env.Cwd);   /* round 6 D2-22: cd - says where it went, as bash */
            return 0;
        }
        // the part of a real path under its root, with the disk's own capitals
        static string VirtualTail(string real, string root)
        {
            string full = Path.GetFullPath(real), r = Path.GetFullPath(root).TrimEnd('\\');
            if (!full.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return "";
            var parts = full.Substring(r.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries); string acc = r + "\\", outp = "";
            foreach (var pt in parts) { string fixd = Fix(Path.Combine(acc, pt)); string name = Path.GetFileName(fixd); outp += "/" + name; acc = Path.Combine(acc, name); }
            return outp;
        }
        [ThreadStatic] static int lsMore;
        int Ls(List<string> args, bool longForm, ShCtx c)
        {
            // Flags() skips "-<digit>..." (head -5); ls takes no numbers, so -1 and -1r are its flags here
            string fl = string.Concat(args.Where(z => z.Length > 1 && z.StartsWith("-", StringComparison.Ordinal) && !z.StartsWith("--", StringComparison.Ordinal)).Select(z => z.Substring(1))); bool all = fl.Contains('a'); longForm |= fl.Contains('l');
            bool byTime = fl.Contains('t'), bySize = fl.Contains('S'), rev = fl.Contains('r'), selfOnly = fl.Contains('d'), onePer = fl.Contains('1'), human = fl.Contains('h');   /* hunters11 shell L-1 */
            { var odd = fl.Where(ch => "alhtrS1d".IndexOf(ch) < 0).ToList(); if (odd.Count > 0) { Err(c, "ls: -" + odd[0] + ": not an option this ls knows (-a -l -h -t -S -r)"); return 2; } }
            var targets = Files(args); if (targets.Count == 0) targets.Add(".");
            if (targets.Count > 1)   /* Hunt3: ls C:\Users\me\My Documents without quotes, as cd - the words together name one real folder */
            {
                Func<string, bool> there = t => { string v0 = Abs(t); if (IsDir(v0) || ProcExists(v0)) return true; string r0 = Real(v0); return r0 != null && File.Exists(r0); };
                string joined = string.Join(" ", targets); if (!targets.All(there) && there(joined)) targets = new List<string> { joined };
            }
            /* 21 Dec: ls *.log is one name a line, files before folders, in the order asked; only a folder's list gets a heading (each file had one: ls *.log | wc -l counted double) */
            Func<string, bool> plain = t => { string v0 = Abs(t), r0 = Real(v0); return selfOnly || ProcExists(v0) || (r0 != null && File.Exists(r0)); };
            if (targets.Count > 1)
            {
                var ones = targets.Where(plain).ToList(); var dirs = targets.Where(t => !plain(t)).ToList();
                if (byTime || bySize) { Func<string, long> by = t => { string r0 = Real(Abs(t)); return r0 == null ? 0 : byTime ? File.GetLastWriteTimeUtc(r0).Ticks : File.Exists(r0) ? new FileInfo(r0).Length : 0; }; ones = ones.OrderByDescending(by).ToList(); }
                if (rev) ones.Reverse(); targets = ones.Concat(dirs).ToList();
            }
            int ex = 0;
            foreach (var tg in targets)
            {
                string v = Abs(tg); if (targets.Count > 1 && !plain(tg) && (IsDir(v) || Directory.Exists(Real(v) ?? ""))) OL(c, v + ":", ShBlue);
                if (ProcExists(v)) { OL(c, tg); continue; }
                string real = Real(v);
                if (real == null)
                {
                    bool known; var l = VirtualList(v, out known); if (!known) { Err(c, "ls: " + tg + ": no such folder"); ex = 1; continue; }
                    if (l.Count == 0 && v.StartsWith("/pages/", StringComparison.Ordinal)) { OL(c, "a page - type  open  to go there", ShDim); continue; }
                    int w = l.Count == 0 ? 0 : l.Max(z => z[0].Length) + 2;
                    foreach (var e in l) { O(c, (e[0] + (e[1] == "d" ? "/" : "")).PadRight(w + 1), e[1] == "d" ? ShBlue : e[1] == "x" ? ShGreen : ShFg); OL(c, e[2], ShDim); }
                    continue;
                }
                if (File.Exists(real)) { var fi = new FileInfo(real); OL(c, longForm ? FmtLs(fi, human) : tg); continue; }
                if (selfOnly && Directory.Exists(real)) { var dd = new DirectoryInfo(real); OL(c, longForm ? FmtLs(dd, human) : tg, ShBlue); continue; }
                if (!Directory.Exists(real)) { Err(c, "ls: " + tg + ": no such file or folder"); ex = 1; continue; }
                try
                {
                    var di = new DirectoryInfo(real);
                    // round 6 D2-13: -t newest first, -S biggest first, -r reverses (any of them); plain ls keeps folders first, by name.
                    // hunters17 low: only the 5,000 shown are kept while the folder is read (a sorted set) - a folder of a million
                    // files was held whole in memory first, then sorted
                    var oic = StringComparer.OrdinalIgnoreCase;
                    Comparison<FileSystemInfo> cmp = byTime ? (Comparison<FileSystemInfo>)((x, y) => { int r = y.LastWriteTimeUtc.CompareTo(x.LastWriteTimeUtc); return r != 0 ? r : oic.Compare(x.Name, y.Name) != 0 ? oic.Compare(x.Name, y.Name) : string.CompareOrdinal(x.Name, y.Name); })
                        : bySize ? (x, y) => { int r = (y is FileInfo ? ((FileInfo)y).Length : 0).CompareTo(x is FileInfo ? ((FileInfo)x).Length : 0); return r != 0 ? r : oic.Compare(x.Name, y.Name) != 0 ? oic.Compare(x.Name, y.Name) : string.CompareOrdinal(x.Name, y.Name); }
                        : (Comparison<FileSystemInfo>)((x, y) => { int r = (x is DirectoryInfo ? 0 : 1).CompareTo(y is DirectoryInfo ? 0 : 1); return r != 0 ? r : oic.Compare(x.Name, y.Name) != 0 ? oic.Compare(x.Name, y.Name) : string.CompareOrdinal(x.Name, y.Name); });
                    if (rev) { var c0 = cmp; cmp = (x, y) => c0(y, x); }
                    var keep = new SortedSet<FileSystemInfo>(Comparer<FileSystemInfo>.Create(cmp)); int allN = 0;
                    foreach (var z in di.EnumerateFileSystemInfos())
                    {
                        if (!all && ((z.Attributes & FileAttributes.Hidden) != 0 || z.Name.StartsWith(".", StringComparison.Ordinal))) continue;
                        allN++; if ((allN & 4095) == 0 && c.Job.Cancel) break;
                        if (keep.Count < 5000) keep.Add(z); else if (cmp(z, keep.Max) < 0) { keep.Remove(keep.Max); keep.Add(z); }
                    }
                    var ents = keep.ToList(); if (allN > 5000) lsMore += allN - 5000;
                    if (longForm || onePer) { if (longForm) OL(c, "total " + ents.Sum(e => e is FileInfo ? (((FileInfo)e).Length + 1023) / 1024 : 4).ToString(CultureInfo.InvariantCulture)); foreach (var e in ents) OL(c, longForm ? FmtLs(e, human) : e.Name + (e is DirectoryInfo && c.Out.Screen ? "/" : ""), e is DirectoryInfo ? ShBlue : IsScript(e.Name) ? ShGreen : ShFg); if (c.Out.Screen && longForm) OL(c, ents.Count + " entries", ShDim); }
                    else
                    {
                        // columns, like ls on a terminal (one name per line into a pipe or a file)
                        var names = ents.Select(e => e.Name + (e is DirectoryInfo && c.Out.Screen ? "/" : "")).ToList(); int colw = names.Count == 0 ? 0 : Math.Min(40, names.Max(z => z.Length) + 2), per = Math.Max(1, 100 / Math.Max(1, colw));
                        for (int i = 0; i < names.Count; i++) { var e = ents[i]; string n = c.Out.Screen && names[i].Length > colw - 1 ? names[i].Substring(0, colw - 2) + "…" : names[i]; O(c, c.Out.Screen ? n.PadRight(colw) : n, e is DirectoryInfo ? ShBlue : IsScript(e.Name) ? ShGreen : ShFg); if (!c.Out.Screen || (i + 1) % per == 0 || i == names.Count - 1) O(c, "\n", ShFg); }
                    }
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "ls: " + tg + ": " + e.Message); ex = 1; }
            }
            if (lsMore > 0) { Err(c, "ls: showed the first 5,000 - " + lsMore.ToString("N0", CultureInfo.InvariantCulture) + " more (narrow it with a name, or use find)"); lsMore = 0; }   /* hunters11 shell L-2 */
            return ex;
        }
        static bool IsScript(string n) { return n.EndsWith(".sh", StringComparison.OrdinalIgnoreCase); }
        // 17 Dec: ls -l in Linux's own columns (mode, links, owner, group, size, date, name), so people and scripts can read it;
        // -h gives 4.0K / 41M. What can't be written here shows no w; folders and .sh files show x.
        internal static string FmtLs(FileSystemInfo e, bool human)
        {
            var fi = e as FileInfo; bool dir = e is DirectoryInfo, ro = (e.Attributes & FileAttributes.ReadOnly) != 0 || !InWritable(e.FullName), x = dir || IsScript(e.Name);
            string w = ro ? "-" : "w", xs = x ? "x" : "-";
            string mode = (dir ? "d" : "-") + "r" + w + xs + "r-" + xs + "r-" + xs;
            long len = fi == null ? 4096 : fi.Length;
            return mode + " 1 " + ShUser + " " + ShUser + " " + (human ? LsHuman(len).PadLeft(5) : len.ToString(CultureInfo.InvariantCulture).PadLeft(10)) + " " + LsWhen(e.LastWriteTime, DateTime.Now) + " " + e.Name;
        }
        // GNU's -h: under 1024 as is; then K, M, G, T with one decimal below 10 (4.0K), whole above (41M), always rounded up
        internal static string LsHuman(long n)
        {
            if (n < 1024) return n.ToString(CultureInfo.InvariantCulture);
            double v = n; string u = "KMGTPE"; int i = -1;
            do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
            if (v < 10) { double r = Math.Ceiling(v * 10) / 10; if (r >= 10) return "10" + u[i]; return r.ToString("0.0", CultureInfo.InvariantCulture) + u[i]; }
            double rw = Math.Ceiling(v); if (rw >= 1024 && i < u.Length - 1) return "1.0" + u[i + 1];
            return rw.ToString("0", CultureInfo.InvariantCulture) + u[i];
        }
        // GNU's date column: "Dec 17 12:30" within six months, "Dec 17  2025" further back or in the future
        internal static string LsWhen(DateTime t, DateTime now)
        {
            string md = t.ToString("MMM", CultureInfo.InvariantCulture) + " " + t.Day.ToString(CultureInfo.InvariantCulture).PadLeft(2);
            double days = (now - t).TotalDays;
            return md + " " + (days >= 0 && days < 182 ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : " " + t.Year.ToString(CultureInfo.InvariantCulture));
        }
        // hunters11 shell M-1: the link itself, whether its target exists or not (GetAttributes reads the link, not its target);
        // a name that isn't there yet is no link
        static bool LinkAt(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (FileNotFoundException) { return false; } catch (DirectoryNotFoundException) { return false; }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return true; }
        }
        static bool IsLink(string path) { try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return true; } }
        int Tree(string p, ShCtx c)
        {
            string real = Real(Abs(p)); if (real == null || !Directory.Exists(real)) { Err(c, "tree: " + p + ": not a folder on a disk"); return 1; }
            int n = 0; Action<string, string, int> walk = null;
            walk = (dir, pre, depth) =>
            {
                if (depth > 3) { treeDeep = true; return; } if (n > 400 || c.Job.Cancel) return; string[] ents; try { ents = Directory.GetFileSystemEntries(dir).Where(z => !Path.GetFileName(z).StartsWith(".", StringComparison.Ordinal)).OrderBy(z => !Directory.Exists(z)).ThenBy(z => z, StringComparer.OrdinalIgnoreCase).ToArray(); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return; }
                for (int i = 0; i < ents.Length && n <= 400; i++) { bool last = i == ents.Length - 1, d = Directory.Exists(ents[i]); n++; O(c, pre + (last ? "└── " : "├── "), ShDim); OL(c, Path.GetFileName(ents[i]) + (d ? "/" : ""), d ? ShBlue : ShFg); if (d && !IsLink(ents[i])) walk(ents[i], pre + (last ? "    " : "│   "), depth + 1); }
            };
            OL(c, ShShort(Abs(p)), ShBlue); treeDeep = false; walk(real, "", 1); if (n > 400) OL(c, "... (stopped at 400)", ShDim); if (treeDeep) OL(c, "... (3 levels shown - deeper folders aren't listed; use find for all of it)", ShDim); return 0;   /* hunters11 shell L-3 */
        }
        [ThreadStatic] static bool treeDeep;
        internal static long ShReadCap = 20L * 1048576;   /* commands that need a file whole (sort, tac, cat of a small file...); the self-test lowers it */
        // review F6: what ls lists under /pages and /tools reads as a short note, not "no such file"
        string VirtualNote(string av)
        {
            var seg = av.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (seg.Length == 2 && seg[0] == "pages" && ShPageIds().Contains(seg[1])) return "a page of AdeeboMeter - type  open " + seg[1] + "  to go there\n";
            if (seg.Length == 2 && seg[0] == "etc") { var et = EtcFile(seg[1]); if (et != null) return et; }   /* 29 Nov: /etc/hosts, resolv.conf, hostname, os-release (FullView.ShellMore.cs) */
            if (seg.Length == 3 && seg[0] == "tools" && shTools != null) { var t = shTools.FirstOrDefault(x => x.Id == seg[2]); if (t != null) return t.Id + " - " + L.T(t.Title) + "\nrun it:  " + t.Id + " <inputs>   ·   what it needs and does:  man " + t.Id + "\n"; }
            return null;
        }
        string ReadAll(string f, ShCtx c)
        {
            if (f == "-") return NoInput(c) ? null : c.Stdin;
            string av = Abs(f); if (av == "/dev/null") return ""; if (av.StartsWith("/proc/", StringComparison.Ordinal)) { var pf = ProcFile(av.Substring(6)); if (pf == null) Err(c, f + ": no such file"); return pf; }
            { var vn = VirtualNote(av); if (vn != null) return vn; }
            string r = Real(av); if (r == null || !File.Exists(r)) { Err(c, f + ": " + (r != null && Directory.Exists(r) ? "is a folder" : "no such file" + Near(f))); return null; }
            var fi = new FileInfo(r); if (fi.Length > ShReadCap) { Err(c, f + ": over " + (ShReadCap >> 20) + " MB (" + (fi.Length / 1048576) + " MB) - this command needs the file whole. cat, grep, head, tail, wc, sed, awk, cut, uniq, nl and rev read files of any size; for the rest, narrow it first (grep x " + f + " | sort)"); return null; }
            try { return File.ReadAllText(r); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, f + ": " + e.Message); return null; }
        }
        // a file's lines one at a time, any size (#26) - head, tail, grep and wc use it; - is the pipe, /proc works too
        IEnumerable<string> StreamLines(string f, ShCtx c)
        {
            if (f == "-") return NoInput(c) ? null : InputLines(c.In);
            string av = Abs(f); if (av == "/dev/null") return new string[0]; if (av.StartsWith("/proc/", StringComparison.Ordinal)) { var pf = ProcFile(av.Substring(6)); if (pf == null) { Err(c, f + ": no such file"); return null; } return SplitLines(pf); }
            { var vn = VirtualNote(av); if (vn != null) return SplitLines(vn); }
            string r = Real(av); if (r == null || !File.Exists(r)) { Err(c, f + ": " + (r != null && Directory.Exists(r) ? "is a folder" : "no such file" + Near(f))); return null; }
            return FileLines(r, c);
        }
        static IEnumerable<string> InputLines(ShIn i) { var l = SplitLines(i.Rest); i.Early = true; foreach (var x in l) yield return x; i.Early = false; }
        // RG-6: a line longer than 16 MB is cut - and said so once, never silently
        IEnumerable<string> FileLines(string path, ShCtx c)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var rd = new StreamReader(fs, Encoding.UTF8, true))
            {
                var sb = new StringBuilder(); int ch, n = 0; bool cut = false;
                while ((ch = rd.Read()) >= 0)
                {
                    if (sb.Length >= 16 << 20 && ch != '\r' && ch != '\n') { if (!cut) { cut = true; Err(c, Path.GetFileName(path) + ": a line over 16 MB - the rest of that line is left out"); } continue; }
                    if (ch == '\r') { if (rd.Peek() == '\n') rd.Read(); yield return sb.ToString(); sb.Clear(); if ((++n & 4095) == 0 && c.Job.Cancel) yield break; continue; }
                    if (ch == '\n') { yield return sb.ToString(); sb.Clear(); if ((++n & 4095) == 0 && c.Job.Cancel) yield break; continue; }
                    sb.Append((char)ch);
                }
                if (sb.Length > 0) yield return sb.ToString();
            }
        }
        // \r\n, \n and a lone \r all end a line (#69)
        static List<string> SplitLines(string t)
        {
            if (string.IsNullOrEmpty(t)) return new List<string>();
            var l = t.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
            if (l.Count > 0 && l[l.Count - 1] == "") l.RemoveAt(l.Count - 1);
            return l;
        }
        // hunters11 L-14: a text tool typed bare (no file, nothing piped in) says so - this shell has no way to type input to it,
        // and an empty answer or "0 0 0" would look like a real result
        bool NoInput(ShCtx c)
        {
            if (c.In != null) return false;
            Err(c, "nothing to read - give a file name, or pipe text in (echo hello | sort, cat notes.txt | wc -l)");
            return true;
        }
        // 17 Dec (a 41 MB modem log): the files' lines one at a time, any size - for commands that work line by line (cat, sed,
        // cut, uniq, nl, rev). Every file is checked before the first line, so a missing one stops it with nothing written.
        IEnumerable<string> InStream(List<string> files, ShCtx c)
        {
            if (files.Count == 0) return NoInput(c) ? null : InputLines(c.In);
            var parts = new List<IEnumerable<string>>();
            foreach (var f in files) { var s = StreamLines(f, c); if (s == null) return null; parts.Add(s); }
            return parts.SelectMany(z => z);
        }
        List<string> InLines(List<string> files, ShCtx c)
        {
            if (files.Count == 0) return NoInput(c) ? null : SplitLines(c.Stdin);
            var l = new List<string>(); foreach (var f in files) { var t = ReadAll(f, c); if (t == null) return null; l.AddRange(SplitLines(t)); } return l;
        }
        // cat -A -b -s -E -T -v: the marks for ends of lines, tabs and other control characters (a CRLF file shows ^M$)
        void CatMarks(string t, string fl, ShCtx c, ref int n, ref bool blank)
        {
            bool ends = fl.IndexOfAny("AEe".ToCharArray()) >= 0, tabs = fl.IndexOfAny("ATt".ToCharArray()) >= 0, ctl = fl.IndexOfAny("Avet".ToCharArray()) >= 0, nb = fl.Contains('b'), num = nb || fl.Contains('n');
            int at = 0; var sb = new StringBuilder();
            while (at < t.Length)
            {
                if (c.Job.Cancel) throw new ShCancel();
                int e = t.IndexOf('\n', at); bool end = e >= 0; if (!end) e = t.Length;
                bool none = e == at || (!ctl && e == at + 1 && t[at] == '\r'), skip = none && blank && fl.Contains('s'); blank = none;
                if (!skip)
                {
                    if (num && !(nb && none)) sb.Append((++n).ToString(CultureInfo.InvariantCulture).PadLeft(6)).Append("  ");
                    for (int i = at; i < e; i++) { char ch = t[i]; if (ch == '\t') sb.Append(tabs ? "^I" : "\t"); else if (ctl && ch < 32) sb.Append('^').Append((char)(ch + 64)); else if (ctl && ch == 127) sb.Append("^?"); else sb.Append(ch); }
                    if (ends && end) sb.Append('$'); if (end || c.Out.Screen) sb.Append('\n');
                    if (sb.Length > 65536) { O(c, sb.ToString(), ShFg); sb.Clear(); }
                }
                at = e + 1;
            }
            O(c, sb.ToString(), ShFg);
        }
        int Cat(List<string> args, ShCtx c)
        {
            var files = Files(args); string marks = Flags(args); bool num = marks.Contains('n'), blank = false;
            { var odd = args.TakeWhile(z => z != "--").FirstOrDefault(z => z.Length > 1 && z[0] == '-' && !Regex.IsMatch(z, "^-[AbeEnstTuv]+$")); if (odd != null) { Err(c, "cat: " + odd + ": not an option cat here knows (-n -b -s -A -E -T -v)"); return 1; } }
            if (marks.Trim('n', 'u') == "") marks = "";
            if (files.Count == 0) files.Add("-");   /* #33: no file, or -, is the pipe */
            int ex = 0, n = 0;
            foreach (var f in files)
            {
                string big = BigFile(f);
                if (big != null)   /* 17 Dec: over the whole-file cap, cat reads it line by line */
                {
                    if (Binary(big)) { Err(c, "cat: " + f + ": a binary file - sha256sum, base64 or the hashf tool can read it"); ex = 1; continue; }
                    if (marks != "") { foreach (var ln in FileLines(big, c)) CatMarks(ln + "\n", marks, c, ref n, ref blank); continue; }
                    foreach (var ln in FileLines(big, c)) OL(c, num ? (++n).ToString(CultureInfo.InvariantCulture).PadLeft(6) + "  " + ln : ln);
                    continue;
                }
                var t = ReadAll(f, c); if (t == null) { ex = 1; continue; }
                if (f != "-" && t.Take(8000).Count(ch => ch == '\0') > 2) { Err(c, "cat: " + f + ": a binary file - sha256sum, base64 or the hashf tool can read it"); ex = 1; continue; }
                if (marks != "") CatMarks(t, marks, c, ref n, ref blank);
                else if (num) { foreach (var ln in SplitLines(t)) OL(c, (++n).ToString(CultureInfo.InvariantCulture).PadLeft(6) + "  " + ln); }
                else { O(c, t, ShFg); if (t.Length > 0 && !t.EndsWith("\n", StringComparison.Ordinal) && c.Out.Screen) O(c, "\n", ShFg); }
            }
            return ex;
        }
        // a real file over the whole-file cap (its path on the disk), or null
        string BigFile(string f)
        {
            if (f == "-") return null; string av = Abs(f); if (av.StartsWith("/proc/", StringComparison.Ordinal)) return null;
            string r = Real(av); return r != null && File.Exists(r) && new FileInfo(r).Length > ShReadCap ? r : null;
        }
        static bool Binary(string path)
        {
            try { using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var b = new byte[8000]; int n = fs.Read(b, 0, b.Length), z = 0; for (int i = 0; i < n; i++) if (b[i] == 0) z++; return z > 2; } }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return false; }
        }
        int HeadTail(bool head, List<string> args, ShCtx c)
        {
            int n = 10; bool fromStart = false; var files = new List<string>(); long bytesN = long.MinValue; bool bytesFromStart = false;
            for (int k = 0; k < args.Count; k++)
            {
                string a = args[k]; string v = null;
                if (a == "-n" && k + 1 < args.Count) v = args[++k]; else if (a.StartsWith("-n", StringComparison.Ordinal) && a.Length > 2) v = a.Substring(2); else if (Regex.IsMatch(a, @"^-\d+$")) v = a.Substring(1);
                if (v != null) { if (v.StartsWith("+", StringComparison.Ordinal)) { fromStart = true; v = v.Substring(1); } if (!int.TryParse(v, out n)) { Err(c, (head ? "head" : "tail") + ": " + v + ": not a number"); return 1; } if (n == int.MinValue) n++; continue; }   /* QA 29 Nov: -2147483648 can't be negated */
                if ((a == "-c" && k + 1 < args.Count) || (a.StartsWith("-c", StringComparison.Ordinal) && a.Length > 2))   /* round 6 D2-14: bytes */
                {
                    string cv = a == "-c" ? args[++k] : a.Substring(2); bool fromS = cv.StartsWith("+", StringComparison.Ordinal); long nb;
                    if (!long.TryParse(cv.TrimStart('+'), NumberStyles.Integer, CultureInfo.InvariantCulture, out nb)) { Err(c, (head ? "head" : "tail") + ": " + cv + ": not a number of bytes"); return 1; }
                    if (nb == long.MinValue) nb++; bytesN = nb; bytesFromStart = fromS; continue;
                }
                if (a == "-f") { Err(c, "tail -f: use  watch -n 2 tail " + string.Join(" ", args.Where(z => z != "-f")) + "  here"); return 1; }
                files.Add(a);
            }
            if (files.Count == 0) files.Add("-");
            int ex = 0;
            if (bytesN != long.MinValue)
            {
                foreach (var f in files)
                {
                    if (files.Count > 1) { if (f != files[0]) OL(c, ""); OL(c, "==> " + f + " <==", ShBlue); }
                    string t = ReadAll(f, c); if (t == null) { ex = 1; continue; }
                    var by = Encoding.UTF8.GetBytes(t); long n2 = bytesN;
                    byte[] part = head && n2 >= 0 && f == "-" && by.Length >= n2 && (c.In.Early = true) || head ? (n2 >= 0 ? by.Take((int)Math.Min(by.Length, n2)).ToArray() : by.Take((int)Math.Max(0, by.Length + n2)).ToArray())
                                      : bytesFromStart ? by.Skip((int)Math.Min(by.Length, Math.Max(0, n2 - 1))).ToArray() : by.Skip((int)Math.Max(0, by.Length - Math.Abs(n2))).ToArray();
                    O(c, Encoding.UTF8.GetString(part).Replace("\r", ""), ShFg);
                }
                return ex;
            }
            foreach (var f in files)
            {
                if (files.Count > 1) { if (f != files[0]) OL(c, ""); OL(c, "==> " + f + " <==", ShBlue); }   /* 19 Dec: a blank line between files, as GNU head/tail */
                var ls = StreamLines(f, c); if (ls == null) { ex = 1; continue; }
                // hunt-5: head -n -5 = all but the last 5 (GNU); tail -n -5 = the last 5
                if (head && n < 0) { var q0 = new Queue<string>(); foreach (var x in ls) { q0.Enqueue(x); if (q0.Count > -n) OL(c, q0.Dequeue()); } }
                else if (head) foreach (var x in ls.Take(n)) OL(c, x);
                else if (fromStart) foreach (var x in ls.Skip(Math.Max(0, n - 1))) OL(c, x);
                else { int keep = Math.Abs(n); var q = new Queue<string>(); foreach (var x in ls) { q.Enqueue(x); if (q.Count > keep) q.Dequeue(); } foreach (var x in q) OL(c, x); }
            }
            return ex;
        }
        // GNU's basic regular expressions (grep and sed by default): \| \+ \? \( \) \{ \} are the operators, | + ? ( ) { } plain
        // characters - so 'loss\|average' and '[0-9]\+' do what they do on Linux (#27). -E switches to extended.
        static string BreToNet(string p) { return ReToNet(p, false, false); }
        // 21 Dec: a grep / sed / expr pattern (basic, or extended with -E) as a .NET one. ^ and $ are anchors only at the ends of a basic
        // pattern (US$5), a * with nothing before it is a star, \< \> are a word's start and end, and in [ ] a backslash is a plain
        // character and [:digit:] a class. inSed: \n and \t mean what they say inside [ ] too
        internal static string ReToNet(string p, bool ere, bool inSed)
        {
            var sb = new StringBuilder(); bool start = true;   /* start: nothing yet that a * could repeat */
            for (int i = 0; i < p.Length; i++)
            {
                char ch = p[i]; bool was = start; start = false;
                if (ch == '[')
                {
                    int k = i + 1; sb.Append('['); if (k < p.Length && p[k] == '^') { sb.Append('^'); k++; }
                    bool first = true, closed = false;
                    for (; k < p.Length; k++)
                    {
                        char b = p[k]; if (b == ']' && !first) { closed = true; break; }
                        first = false;
                        if (b == '[' && k + 1 < p.Length && p[k + 1] == ':') { int e = p.IndexOf(":]", k + 2, StringComparison.Ordinal); if (e > 0) { string cl = p.Substring(k, e + 2 - k), net = Posix(cl); if (net == cl) throw new ArgumentException("pattern - " + cl + " isn't a class"); sb.Append(net); k = e + 1; continue; } }
                        if (b == '\\' && inSed && k + 1 < p.Length && (p[k + 1] == 'n' || p[k + 1] == 't')) { sb.Append('\\').Append(p[++k]); continue; }
                        if (b == '\\' || b == '[' || b == ']') sb.Append('\\');
                        sb.Append(b);
                    }
                    if (!closed) throw new ArgumentException("pattern - a [ isn't closed");
                    sb.Append(']'); i = k; continue;
                }
                if (ch == '\\' && i + 1 < p.Length)
                {
                    char n = p[++i];
                    if (n == '<') { sb.Append(@"\b(?=\w)"); start = was; } else if (n == '>') { sb.Append(@"\b(?<=\w)"); start = was; }
                    else if (!ere && "|+?(){}".IndexOf(n) >= 0) { if (n == '{' && i + 1 < p.Length && p[i + 1] == ',') sb.Append("{0"); else sb.Append(n); if (n == '(' || n == '|') start = true; }
                    else sb.Append('\\').Append(n);
                    continue;
                }
                if (ere) { sb.Append(ch); if (ch == '{' && i + 1 < p.Length && p[i + 1] == ',') sb.Append('0'); continue; }
                if ("|+?(){}".IndexOf(ch) >= 0) { sb.Append('\\').Append(ch); continue; }
                if (ch == '^') { if (was) { sb.Append('^'); start = true; } else sb.Append("\\^"); continue; }
                if (ch == '$') { bool last = i + 1 == p.Length || (i + 2 < p.Length && p[i + 1] == '\\' && (p[i + 2] == ')' || p[i + 2] == '|')); sb.Append(last ? "$" : "\\$"); continue; }
                if (ch == '*' && was) { sb.Append("\\*"); continue; }
                sb.Append(ch);
            }
            return sb.ToString();
        }
        // 19 Dec: POSIX classes inside brackets ([[:digit:]], [[:space:]]...) - .NET doesn't know them and read them as letters
        internal static string Posix(string p)
        {
            if (p.IndexOf("[:", StringComparison.Ordinal) < 0) return p;
            return p.Replace("[:digit:]", "0-9").Replace("[:alpha:]", "A-Za-z").Replace("[:alnum:]", "A-Za-z0-9").Replace("[:upper:]", "A-Z").Replace("[:lower:]", "a-z")
                    .Replace("[:space:]", @"\s").Replace("[:blank:]", @" \t").Replace("[:punct:]", @"!-/:-@\[-`{-~").Replace("[:xdigit:]", "0-9A-Fa-f").Replace("[:word:]", @"\w");
        }
        internal static string DirName(string a)
        {
            string t = a.TrimEnd('/'); if (t == "") return a.StartsWith("/", StringComparison.Ordinal) ? "/" : ".";
            int i = t.LastIndexOf('/'); if (i < 0) return "."; t = t.Substring(0, i).TrimEnd('/'); return t == "" ? "/" : t;
        }
        static Regex ShRegex(string pat, bool ere, bool fixedStr, bool ic, bool word)
        {
            string p = fixedStr ? Regex.Escape(pat) : ReToNet(pat, ere, false);
            if (word) p = @"(?<![\w])(?:" + p + @")(?![\w])";
            return new Regex(p, (ic ? RegexOptions.IgnoreCase : RegexOptions.None) | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        }
        int Grep(List<string> args, ShCtx c)
        {
            bool ic = false, inv = false, num = false, count = false, ere = false, fx = false, word = false, only = false, quiet = false, list = false, names = false, noNames = false, recurse = false, noMiss = false;
            // 29 Nov (Adeeb: "lacking searching"): -A -B -C lines around a match, -m a match limit, -x the whole line, -P Perl patterns, -L files without one
            bool whole = false, perl = false, listNot = false; int before = 0, after = 0, maxCount = -1;
            string pat = null; var files = new List<string>(); bool opts = true; var incl = new List<string>(); var excl = new List<string>(); var epats = new List<string>();
            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (opts && a == "--") { opts = false; continue; }
                if (opts && a == "-e" && i + 1 < args.Count) { pat = args[++i]; epats.Add(pat); continue; }   /* Hunt3: every -e counts (grep -e a -e b), not only the last */
                // hunt-5: long options read, and an option grep here doesn't know is an error - never quietly turned into other flags
                if (opts && a.StartsWith("--", StringComparison.Ordinal) && a.Length > 2)
                {
                    string ln = a.Substring(2), lv = null; int eq = ln.IndexOf('='); if (eq >= 0) { lv = ln.Substring(eq + 1); ln = ln.Substring(0, eq); }
                    switch (ln)
                    {
                        case "ignore-case": ic = true; continue; case "invert-match": inv = true; continue; case "line-number": num = true; continue; case "count": count = true; continue;
                        case "extended-regexp": ere = true; continue; case "fixed-strings": fx = true; continue; case "word-regexp": word = true; continue; case "only-matching": only = true; continue;
                        case "quiet": case "silent": quiet = true; continue; case "files-with-matches": list = true; continue; case "recursive": recurse = true; continue;
                        case "with-filename": names = true; continue; case "no-filename": noNames = true; continue; case "color": case "colour": continue;
                        case "no-messages": noMiss = true; continue; case "line-regexp": whole = true; continue; case "perl-regexp": perl = true; continue; case "files-without-match": listNot = true; continue;
                        case "after-context": case "before-context": case "context": case "max-count":
                            {
                                if (lv == null) { if (i + 1 >= args.Count) { Err(c, "grep: --" + ln + " needs a number"); return 2; } lv = args[++i]; }
                                int nv0; if (!int.TryParse(lv, NumberStyles.None, CultureInfo.InvariantCulture, out nv0)) { Err(c, "grep: --" + ln + "=" + lv + ": a number"); return 2; }
                                if (ln == "after-context") after = nv0; else if (ln == "before-context") before = nv0; else if (ln == "context") after = before = nv0; else maxCount = nv0; continue;
                            }
                        case "regexp": if (lv == null) { if (i + 1 >= args.Count) { Err(c, "grep: --regexp needs a pattern"); return 2; } lv = args[++i]; } pat = lv; epats.Add(lv); continue;
                        case "include": case "exclude": if (lv == null) { if (i + 1 >= args.Count) { Err(c, "grep: --" + ln + " needs a pattern like *.txt"); return 2; } lv = args[++i]; } (ln == "include" ? incl : excl).Add(lv); continue;
                    }
                    Err(c, "grep: " + a + ": not an option grep here knows (-i -v -n -c -E -F -P -w -x -o -l -L -q -r -H -h -A -B -C -m, --include=, --exclude=)"); return 2;
                }
                var cm = opts ? Regex.Match(a, @"^-([ABCm])(\d*)$") : Match.Empty;
                if (cm.Success)
                {
                    string v = cm.Groups[2].Value; if (v == "") { if (i + 1 >= args.Count) { Err(c, "grep: -" + cm.Groups[1].Value + " needs a number"); return 2; } v = args[++i]; }
                    int nv; if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out nv)) { Err(c, "grep: -" + cm.Groups[1].Value + " " + v + ": a number"); return 2; }
                    switch (cm.Groups[1].Value) { case "A": after = nv; break; case "B": before = nv; break; case "C": after = before = nv; break; default: maxCount = nv; break; }
                    continue;
                }
                { var dm = opts ? Regex.Match(a, @"^-([a-zA-Z]*)(\d+)$") : Match.Empty; int dn; if (dm.Success && int.TryParse(dm.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out dn)) { after = before = dn; if (dm.Groups[1].Value == "") continue; a = "-" + dm.Groups[1].Value; } }   /* Hunt3: -NUM is -C NUM (GNU): grep -2 err log searched for "-2" in files "err" and "log" */
                if (opts && a.StartsWith("-", StringComparison.Ordinal) && a.Length > 1) { foreach (char f in a.Substring(1)) switch (f) { case 'i': ic = true; break; case 'v': inv = true; break; case 'n': num = true; break; case 'c': count = true; break; case 'E': ere = true; break; case 'F': fx = true; break; case 'w': word = true; break; case 'o': only = true; break; case 'q': quiet = true; break; case 'l': list = true; break; case 'H': names = true; break; case 'h': noNames = true; break; case 'r': case 'R': recurse = true; break; case 's': noMiss = true; break; case 'x': whole = true; break; case 'P': perl = true; break; case 'L': listNot = true; break; default: Err(c, "grep: -" + f + ": not an option grep here knows (-i -v -n -c -E -F -P -w -x -o -l -L -q -r -H -h -A -B -C -m)"); return 2; } continue; }
                if (pat == null) pat = a; else files.Add(a);
            }
            if (pat == null) { Err(c, "usage: grep [-i -v -n -c -E -F -w -o -l -q -r] pattern [file...]"); return 2; }
            Regex rx;
            try
            {
                Func<string, Regex> mk = p0 => perl ? new Regex(word ? @"(?<![\w])(?:" + p0 + @")(?![\w])" : p0, (ic ? RegexOptions.IgnoreCase : RegexOptions.None) | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)) : ShRegex(p0, ere, fx, ic, word);   /* -P: .NET's own patterns are Perl's (\d \w \s, lookarounds, lazy) */
                rx = mk(pat);
                if (epats.Count > 1) rx = new Regex(string.Join("|", epats.Select(z => "(?:" + mk(z) + ")")), rx.Options, TimeSpan.FromSeconds(2));   /* Hunt3: grep -e a -e b matches either */
                if (whole) rx = new Regex("^(?:" + rx + ")$", rx.Options, TimeSpan.FromSeconds(2));
            } catch (ArgumentException e) { Err(c, "grep: " + pat + ": not a pattern (" + e.Message.Split('-').Last().Trim() + ")"); return 2; }
            // #47 (28 Nov): -r walks folder by folder - a folder it can't read is named and skipped (its siblings are still
            // searched), and reaching the file limit says so, so a "no match" is never shown as a complete search when it wasn't
            var skipped = new List<string>(); bool capped = false; int inCloud = 0; const int Cap = 20000;
            // 19 Dec (612c8f4b): --include/--exclude are applied while walking, so the 20,000 limit counts only files grep will read
            Func<string, bool> wanted = nm => (incl.Count == 0 || incl.Any(gp => Regex.IsMatch(nm, "^" + GlobRx(gp) + "$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))) && !excl.Any(gp => Regex.IsMatch(nm, "^" + GlobRx(gp) + "$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)));
            if (recurse)
            {
                var more = new List<string>();
                foreach (var f in files.DefaultIfEmpty("."))
                {
                    string r = Real(Abs(f)); if (r == null || !Directory.Exists(r)) { more.Add(f); continue; }
                    string root = r.TrimEnd('\\'), shown = f.TrimEnd('/');
                    var todo = new Stack<string>(); todo.Push(root);
                    while (todo.Count > 0 && !capped)
                    {
                        if (c.Job != null && c.Job.Cancel) throw new ShCancel();
                        string d = todo.Pop(); string rel = d.Length > root.Length ? d.Substring(root.Length + 1).Replace('\\', '/') + "/" : "";
                        string[] fs, ds;
                        try { fs = Directory.GetFiles(d); ds = Directory.GetDirectories(d); }
                        catch (UnauthorizedAccessException) { skipped.Add(shown + "/" + rel.TrimEnd('/')); continue; }
                        catch (IOException) { skipped.Add(shown + "/" + rel.TrimEnd('/')); continue; }
                        catch (System.Security.SecurityException) { skipped.Add(shown + "/" + rel.TrimEnd('/')); continue; }
                        Array.Sort(fs, StringComparer.OrdinalIgnoreCase); Array.Sort(ds, StringComparer.OrdinalIgnoreCase);
                        foreach (var x in fs) { string nm = Path.GetFileName(x); if (!wanted(nm)) continue; if (Storage.OnlineOnly(x)) { inCloud++; continue; } if (more.Count >= Cap) { capped = true; break; } more.Add(shown + "/" + rel + nm); }   /* 22 Dec: opening an online-only file would download it - a search never fetches someone's whole cloud folder */
                        for (int k = ds.Length - 1; k >= 0; k--)
                        {
                            FileAttributes at; try { at = File.GetAttributes(ds[k]); } catch { skipped.Add(shown + "/" + rel + Path.GetFileName(ds[k])); continue; }
                            if (((int)at & 0x40000) != 0) { inCloud++; continue; }   /* a folder whose list is only in the cloud */ if ((at & FileAttributes.ReparsePoint) == 0) todo.Push(ds[k]);   /* links and junctions aren't followed (no loops) */
                        }
                    }
                }
                files = more;
            }
            Action tell = () =>
            {
                foreach (var s in skipped.Take(5)) Err(c, "grep: " + s + ": can't read this folder - skipped");
                if (skipped.Count > 5) Err(c, "grep: " + (skipped.Count - 5) + " more folders couldn't be read - skipped");
                if (inCloud > 0) Err(c, "grep: " + inCloud.ToString("N0", CultureInfo.InvariantCulture) + (inCloud == 1 ? " file or folder is" : " files or folders are") + " online only - not searched, reading them would download them (name one to search it)");
                if (capped) Err(c, "grep: stopped after " + Cap.ToString("N0") + " files - the search isn't complete (narrow it: a smaller folder, or --include=*.txt)");
            };
            if ((incl.Count > 0 || excl.Count > 0) && files.Count > 0) { Func<string, List<string>, bool> any = (f, gl) => { string nm = f.Substring(f.LastIndexOf('/') + 1); return gl.Any(g => Regex.IsMatch(nm, "^" + GlobRx(g) + "$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))); };   /* QA 29 Nov: a timeout, as every glob */ files = files.Where(f => (incl.Count == 0 || any(f, incl)) && !any(f, excl)).ToList(); if (files.Count == 0) { tell(); return skipped.Count > 0 || capped ? 2 : 1; } }   /* --include / --exclude: by file name */
            if (files.Count == 0) { if (recurse) { tell(); return skipped.Count > 0 || capped || inCloud > 0 ? 2 : 1; } files.Add("-"); }
            bool prefix = !noNames && (names || recurse || files.Count > 1);   /* #62: which file matched (always with -r, as GNU grep) */
            int hits = 0, ex = 1;
            foreach (var f in files)
            {
                if (noMiss && f != "-") { string av = Abs(f), rm = Real(av); if (rm != null && !File.Exists(rm) && !ProcExists(av) && av != "/dev/null") { ex = 2; continue; } }   /* -s: a missing file isn't mentioned */
                var ls = StreamLines(f, c); if (ls == null) { ex = 2; continue; }
                int i = 0, here = 0, afterLeft = 0, lastOut = 0; var back = new Queue<KeyValuePair<int, string>>(); bool ctx = before > 0 || after > 0, shows = !count && !list && !listNot;
                Func<int, string, string> side = (n, t) => (prefix ? f + "-" : "") + (num ? n + "-" : "") + t;   /* a context line: '-' where a match has ':' (GNU) */
                try
                {
                    foreach (var x in ls)
                    {
                        i++;
                        bool m = rx.IsMatch(x) != inv;
                        if (!m)
                        {
                            if (afterLeft > 0 && shows) { OL(c, side(i, x)); lastOut = i; afterLeft--; }
                            else if (before > 0) { back.Enqueue(new KeyValuePair<int, string>(i, x)); if (back.Count > before) back.Dequeue(); }
                            if (maxCount >= 0 && here >= maxCount && afterLeft == 0) break;
                            continue;
                        }
                        if (maxCount >= 0 && here >= maxCount) break;
                        here++; hits++; if (quiet) return 0; if (list || listNot) break; if (count) continue;
                        if (ctx) { int first = back.Count > 0 ? back.Peek().Key : i; if (lastOut > 0 && first > lastOut + 1) OL(c, "--"); foreach (var b in back) OL(c, side(b.Key, b.Value)); back.Clear(); }
                        string pre = (prefix ? f + ":" : "") + (num ? i + ":" : "");
                        if (only && inv) { lastOut = i; continue; }   /* -o prints what matched; with -v nothing did */
                        if (only) { foreach (Match mm in rx.Matches(x)) if (mm.Length > 0) OL(c, pre + mm.Value); } else if (!inv) GrepOut(c, pre, x, rx); else OL(c, pre + x);   /* Hunt3: -o never prints an empty match (grep -o 'x*') */
                        lastOut = i; afterLeft = after; if (maxCount >= 0 && here >= maxCount && after == 0) break;
                    }
                }
                catch (RegexMatchTimeoutException) { Err(c, "grep: the pattern took too long on " + f + " - stopped"); return 2; }
                if (list && here > 0) OL(c, f);
                if (listNot && here == 0) OL(c, f);
                if (count) OL(c, (prefix ? f + ":" : "") + here);
            }
            tell(); if (skipped.Count > 0 || capped) ex = 2;   /* #47: an incomplete search is never a clean "no match" */
            return ex == 2 ? 2 : hits > 0 ? 0 : ex;   /* round 6 D2-12: an error is exit 2 even when something matched (GNU) */
        }
        int CpMv(bool move, List<string> args, ShCtx c)
        {
            bool rec = Flags(args).IndexOfAny(new[] { 'r', 'R', 'a' }) >= 0, noClobber = Flags(args).Contains('n'); var p = Files(args);
            if (p.Count < 2) { Err(c, "usage: " + (move ? "mv" : "cp [-r]") + " source... target"); return 1; }
            string dst = Real(Abs(p[p.Count - 1])); if (dst == null) { Err(c, "can't write to " + p[p.Count - 1] + " - only folders on a disk"); return 1; } if (!Writable(dst, p[p.Count - 1], move ? "mv" : "cp", c)) return 1;
            if (p.Count > 2 && !Directory.Exists(dst)) { Err(c, (move ? "mv" : "cp") + ": " + p[p.Count - 1] + " isn't a folder (several sources need one)"); return 1; }
            if (p[p.Count - 1].EndsWith("/", StringComparison.Ordinal) && !Directory.Exists(dst) && !(Directory.Exists(Real(Abs(p[0])) ?? "") && (move || rec))) { Err(c, (move ? "mv" : "cp") + ": " + p[p.Count - 1] + ": no such folder (mkdir it first)"); return 1; }   /* cp a new/ made a file called new */
            int ex = 0;
            foreach (var s in p.Take(p.Count - 1))
            {
                string src = Real(Abs(s)); if (src == null || (!File.Exists(src) && !Directory.Exists(src))) { Err(c, s + ": no such file"); ex = 1; continue; } if (move && !Writable(src, s, "mv", c)) { ex = 1; continue; }   /* mv takes the file away from where it was */
                string to = Directory.Exists(dst) ? Path.Combine(dst, Path.GetFileName(src.TrimEnd('\\'))) : dst;
                if (!InWritable(to)) { Err(c, (move ? "mv: " : "cp: ") + p[p.Count - 1] + "/" + Path.GetFileName(src.TrimEnd('\\')) + ReadOnlyNote); ex = 1; continue; }   /* hunters11 shell M-2: the real target, not only the folder */
                if (string.Equals(Path.GetFullPath(src).TrimEnd('\\'), Path.GetFullPath(to).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { Err(c, s + " and " + p[p.Count - 1] + " are the same file"); ex = 1; continue; }
                if (noClobber && (File.Exists(to) || Directory.Exists(to))) continue;
                bool sameVol = string.Equals(Path.GetPathRoot(Path.GetFullPath(src)), Path.GetPathRoot(Path.GetFullPath(to)), StringComparison.OrdinalIgnoreCase);
                if (File.Exists(src))
                {
                    if (!move) { File.Copy(src, to, true); continue; }
                    // #19: the existing file is replaced only once the new one is in place - never deleted first
                    // QA 29 Nov: the part file is a name of its own - checked like any other, so a link planted under it can't carry the copy out of /data
                    if (!sameVol) { string tmp = to + ".adeeboshell-part"; if (!InWritable(tmp)) { Err(c, "mv: " + p[p.Count - 1] + "/" + Path.GetFileName(tmp) + ReadOnlyNote); ex = 1; continue; } File.Copy(src, tmp, true); if (File.Exists(to)) File.Replace(tmp, to, null); else File.Move(tmp, to); File.Delete(src); }
                    else if (File.Exists(to)) File.Replace(src, to, null); else File.Move(src, to);
                    continue;
                }
                // a folder: never into itself (#88)
                string full = Path.GetFullPath(src).TrimEnd('\\') + "\\";
                if (Path.GetFullPath(to).TrimEnd('\\').StartsWith(full, StringComparison.OrdinalIgnoreCase) || (Path.GetFullPath(to).TrimEnd('\\') + "\\").StartsWith(full, StringComparison.OrdinalIgnoreCase)) { Err(c, (move ? "mv" : "cp") + ": " + s + " can't go inside itself"); ex = 1; continue; }
                if (!move && !rec) { Err(c, "cp: " + s + " is a folder - use cp -r"); ex = 1; continue; }
                if (move && sameVol && !Directory.Exists(to)) { Directory.Move(src, to); continue; }
                if (move && Directory.Exists(to)) { Err(c, "mv: " + p[p.Count - 1] + "/" + Path.GetFileName(src) + " already exists"); ex = 1; continue; }
                c.SkippedLinks = 0; try { CopyDir(src, to, c); } catch (UnauthorizedAccessException ue) { Err(c, (move ? "mv: " : "cp: ") + ue.Message); ex = 1; continue; }
                if (c.SkippedLinks > 0) Err(c, (move ? "mv: " : "cp: ") + s + ": skipped " + c.SkippedLinks + " linked folder" + (c.SkippedLinks == 1 ? "" : "s") + " - links are not followed");
                if (c.Job.Cancel) return 130;
                if (move && HasLinkInside(src)) { Err(c, "mv: " + s + " has a link (junction or symlink) inside - copied, but the original is kept"); ex = 1; continue; }
                if (move) Directory.Delete(src, true);
            }
            return ex;
        }
        static void CopyDir(string a, string b, ShCtx c)
        {
            if (!InWritable(b)) throw new UnauthorizedAccessException(b.Replace(Program.DataDir, "/data").Replace('\\', '/') + ReadOnlyNote);   /* hunters11 shell M-2 */
            Directory.CreateDirectory(b);
            foreach (var f in Directory.GetFiles(a)) { if (c.Job.Cancel) return; string t = Path.Combine(b, Path.GetFileName(f)); if (!InWritable(t)) throw new UnauthorizedAccessException(t.Replace(Program.DataDir, "/data").Replace('\\', '/') + ReadOnlyNote); File.Copy(f, t, true); }
            foreach (var d in Directory.GetDirectories(a)) { if (IsLink(d)) { c.SkippedLinks++; continue; } CopyDir(d, Path.Combine(b, Path.GetFileName(d)), c); }   /* hunters14 SHELL-L1: counted, and said at the end */
        }
        int Rm(List<string> args, ShCtx c)
        {
            string fl = Flags(args); bool rec = fl.IndexOfAny(new[] { 'r', 'R' }) >= 0, force = fl.Contains('f');
            var p = Files(args); if (p.Count == 0) { Err(c, "usage: rm [-r] [-f] file..."); return 1; }
            bool bad = false;
            foreach (var s in p)
            {
                string v = Abs(s), r = Real(v); if (r == null) { Err(c, "rm: " + s + ": not on a disk"); bad = true; continue; }
                /* hunters11 shell L-19: removing a link inside /data removes only the link - what it points to is never touched */
                string rp = Path.GetDirectoryName(r.TrimEnd('\\'));
                if (LinkAt(r) && rp != null && InWritable(rp))
                {
                    if (!force && (c.Job.Bg || c.Script)) { Err(c, "rm: " + s + " - add -f in a script (it can't ask you)"); bad = true; continue; }
                    if (!force && !(ShAsk("remove the link " + s + " (only the link)? [y/N] ", false) ?? "").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((File.GetAttributes(r) & FileAttributes.Directory) != 0) Directory.Delete(r, false); else File.Delete(r);
                    continue;
                }
                if (!Writable(r, s, "rm", c)) { bad = true; continue; }   /* hunters17 shell L4: the other files still go, as GNU rm */
                if (v.Count(ch => ch == '/') <= 1 || string.Equals(r.TrimEnd('\\'), Home.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || r.TrimEnd('\\').Length <= 3) { Err(c, "rm: won't remove " + s + " - a top folder or a whole drive"); return 1; }
                bool dir = Directory.Exists(r); if (!dir && !File.Exists(r)) { if (!force) { Err(c, "rm: " + s + ": no such file"); bad = true; } continue; }   /* hunt-5: a missing file is exit 1 (rm -f stays quiet and 0) */
                if (dir && !rec) { Err(c, "rm: " + s + " is a folder - rm -r"); bad = true; continue; }
                if (!force) { if (c.Job.Bg || c.Script) { Err(c, "rm: " + s + " - add -f in a script (it can't ask you)"); bad = true; continue; } string ans = ShAsk("remove " + (dir ? "the folder " : "") + s + (dir ? " and everything in it" : "") + "? [y/N] ", false); if (ans == null || !ans.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { OL(c, "kept", ShDim); continue; } }
                if (dir && HasLinkInside(r)) { Err(c, "rm: " + s + " has a link (junction or symlink) inside - remove that link in File Explorer first, so nothing it points to is touched"); bad = true; continue; }
                try { if (dir) Directory.Delete(r, true); else File.Delete(r); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "rm: " + s + ": " + e.Message); bad = true; }   /* one in use: the others still go */
            }
            return bad ? 1 : 0;
        }
        // sort: -k N[.C][flags][,M[.C][flags]] as often as needed, -t sep, -n -g -h -V -M -r -u -f -b -s -R, -c / -C, -o file. 21 Dec: every key
        // counts in turn (only the last did), a key's fields start and end where GNU's do, and an option it doesn't know is said
        sealed class SortKey { public int F = 1, FC, L, LC; public string Fl = ""; public bool B0, B1; }
        sealed class SortRow { public string L; public int I; public object[] K; }
        static int SortField(string s, int field, char sep, bool hasSep) { int p = 0; for (int k = 0; k < field && p < s.Length; k++) { if (hasSep) { int e = s.IndexOf(sep, p); p = e < 0 ? s.Length : e + 1; } else { while (p < s.Length && (s[p] == ' ' || s[p] == '\t')) p++; while (p < s.Length && s[p] != ' ' && s[p] != '\t') p++; } } return p; }
        static int SortBlank(string s, int p) { while (p < s.Length && (s[p] == ' ' || s[p] == '\t')) p++; return p; }
        static string SortPart(string s, SortKey k, char sep, bool hasSep)
        {
            int a = SortField(s, k.F - 1, sep, hasSep); if (k.B0) a = SortBlank(s, a); a = Math.Min(s.Length, a + Math.Max(0, k.FC - 1));
            if (k.L == 0) return s.Substring(a);
            int b; if (k.LC == 0) { b = SortField(s, hasSep ? k.L - 1 : k.L, sep, hasSep); if (hasSep) { b = s.IndexOf(sep, b); if (b < 0) b = s.Length; } }
            else { b = SortField(s, k.L - 1, sep, hasSep); if (k.B1) b = SortBlank(s, b); b = Math.Min(s.Length, b + k.LC); }
            return b > a ? s.Substring(a, b - a) : "";
        }
        int Sort(List<string> args, ShCtx c)
        {
            string sep = null, outF = null; var gl = new StringBuilder(); var keys = new List<SortKey>(); var files = new List<string>(); bool opts = true; int cap; const string Known = "ngrhVMfbdisuRcCmz";
            var lng = new Dictionary<string, char> { { "numeric-sort", 'n' }, { "general-numeric-sort", 'g' }, { "reverse", 'r' }, { "human-numeric-sort", 'h' }, { "version-sort", 'V' }, { "month-sort", 'M' }, { "ignore-case", 'f' }, { "ignore-leading-blanks", 'b' }, { "dictionary-order", 'd' }, { "stable", 's' }, { "unique", 'u' }, { "random-sort", 'R' }, { "check", 'c' }, { "merge", 'm' } };
            for (int k = 0; k < args.Count; k++)
            {
                string w = args[k]; if (!opts || w.Length < 2 || w[0] != '-') { files.Add(w); continue; }
                if (w == "--") { opts = false; continue; }
                var todo = new List<KeyValuePair<char, string>>();
                if (w.StartsWith("--", StringComparison.Ordinal))
                {
                    string nm = w.Substring(2), v = null; int eq = nm.IndexOf('='); if (eq > 0) { v = nm.Substring(eq + 1); nm = nm.Substring(0, eq); }
                    char f; if (v == null && lng.TryGetValue(nm, out f)) { gl.Append(f); continue; }
                    char o = nm == "key" ? 'k' : nm == "field-separator" ? 't' : nm == "output" ? 'o' : ' ';
                    if (o == ' ' || (v == null && k + 1 >= args.Count)) { Err(c, "sort: " + w + (o == ' ' ? ": not an option sort here knows (-n -g -h -V -M -r -u -f -b -s -R -c -k -t -o)" : " needs a value")); return 2; }
                    todo.Add(new KeyValuePair<char, string>(o, v ?? args[++k]));
                }
                else for (int q = 1; q < w.Length; q++)
                {
                    char f = w[q];
                    if (f == 'k' || f == 't' || f == 'o') { string v = q + 1 < w.Length ? w.Substring(q + 1) : k + 1 < args.Count ? args[++k] : null; if (v == null) { Err(c, "sort: -" + f + " needs a value"); return 2; } todo.Add(new KeyValuePair<char, string>(f, v)); break; }
                    if (f == 'z' || Known.IndexOf(f) < 0) { Err(c, "sort: -" + f + ": not an option sort here knows (-n -g -h -V -M -r -u -f -b -s -R -c -k -t -o)"); return 2; }
                    gl.Append(f);
                }
                foreach (var t in todo)
                {
                    if (t.Key == 'o') { outF = t.Value; continue; }
                    if (t.Key == 't') { sep = t.Value == "\\t" ? "\t" : t.Value; if (sep.Length != 1) { Err(c, "sort: -t takes one character, not '" + t.Value + "'"); return 2; } continue; }
                    var m = Regex.Match(t.Value, @"^(\d{1,6})(?:\.(\d{1,6}))?([bdfghiMnRrV]*)(?:,(\d{1,6})(?:\.(\d{1,6}))?([bdfghiMnRrV]*))?$"); if (!m.Success || m.Groups[1].Value.Trim('0') == "" || (m.Groups[2].Success && m.Groups[2].Value.Trim('0') == "")) { Err(c, "sort: -k " + t.Value + ": a field number, e.g. -k2 or -k2,2n"); return 2; }
                    Func<int, int> num = g => m.Groups[g].Success && m.Groups[g].Value != "" ? int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
                    keys.Add(new SortKey { F = num(1), FC = num(2), L = num(4), LC = num(5), Fl = m.Groups[3].Value + m.Groups[6].Value, B0 = m.Groups[3].Value.Contains("b"), B1 = m.Groups[6].Value.Contains("b") });
                }
            }
            string fl = gl.ToString(); bool rev = fl.Contains('r'), uq = fl.Contains('u'), stable = fl.Contains('s') || uq;
            foreach (var k in keys) if (k.Fl == "") { k.Fl = fl; k.B0 = k.B1 = fl.Contains('b'); }   /* a key with letters of its own doesn't take the general ones */
            if (keys.Count == 0) keys.Add(new SortKey { Fl = fl, B0 = fl.Contains('b') });
            var l = InLines(files, c); if (l == null) return 2; string outR = null;
            if (outF != null) { outR = Real(Abs(outF)); if (outR == null) { Err(c, "sort: " + outF + ": can't write there"); return 2; } if (!Writable(outR, outF, "sort", c)) return 2; }
            if (keys.Any(k => k.Fl.Contains('R'))) { var rnd = new Random(); l = l.OrderBy(z => rnd.Next()).ToList(); }
            else
            {
                /* each line's keys are worked out once, never on every comparison */
                char sp = sep == null ? ' ' : sep[0]; bool hs = sep != null; var rows = new List<SortRow>(l.Count); var ks = keys.ToArray();
                for (int i = 0; i < l.Count; i++)
                {
                    if ((i & 4095) == 0 && c.Job.Cancel) return 130;
                    var r = new SortRow { L = l[i], I = i, K = new object[ks.Length] };
                    for (int q = 0; q < ks.Length; q++) { var k = ks[q]; string part = k.F == 1 && k.FC == 0 && k.L == 0 && !k.B0 ? l[i] : SortPart(l[i], k, sp, hs); r.K[q] = SortVal(part, k.Fl); }
                    rows.Add(r);
                }
                Func<SortRow, SortRow, int> byKeys = (a, b) =>
                {
                    for (int q = 0; q < ks.Length; q++)
                    {
                        object x = a.K[q], y = b.K[q]; int r = x is double ? ((double)x).CompareTo((double)y) : x is string ? string.CompareOrdinal((string)x, (string)y) : VersionCmp((List<string>)x, (List<string>)y);
                        if (r != 0) return ks[q].Fl.Contains('r') ? (r < 0 ? 1 : -1) : r;
                    }
                    return 0;
                };
                Comparison<SortRow> full = (a, b) => { int r = byKeys(a, b); if (r == 0 && !stable) { r = string.CompareOrdinal(a.L, b.L); if (rev) r = r < 0 ? 1 : r > 0 ? -1 : 0; } return r; };
                if (fl.Contains('c') || fl.Contains('C'))
                {
                    for (int i = 1; i < rows.Count; i++) { int r = full(rows[i - 1], rows[i]); if (r > 0 || (uq && r == 0)) { if (!fl.Contains('C')) Err(c, "sort: " + (files.Count > 0 ? files[0] : "-") + ":" + (i + 1) + ": disorder: " + rows[i].L); return 1; } }
                    return 0;
                }
                cap = 0; rows.Sort((a, b) => { if ((++cap & 65535) == 0 && c.Job.Cancel) throw new ShCancel(); int r = full(a, b); return r != 0 ? r : a.I.CompareTo(b.I); });
                l = new List<string>(rows.Count); SortRow pv = null; foreach (var r in rows) { if (uq && pv != null && byKeys(pv, r) == 0) continue; pv = r; l.Add(r.L); }
            }
            if (outR != null) { File.WriteAllText(outR, l.Count == 0 ? "" : string.Join("\n", l) + "\n"); return 0; }
            foreach (var x in l) OL(c, x); return 0;
        }
        static object SortVal(string s, string fl)
        {
            if (fl.Contains('n') || fl.Contains('g')) { double d; return double.TryParse(Regex.Match(s, fl.Contains('g') ? @"^\s*[-+]?(\d+(\.\d*)?|\.\d+)([eE][-+]?\d+)?" : @"^\s*-?(\d+(\.\d*)?|\.\d+)").Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : fl.Contains('n') ? 0.0 : double.NegativeInfinity; }
            if (fl.Contains('h')) return HumanNum(s);
            if (fl.Contains('M')) { string t = s.TrimStart(); return t.Length < 3 ? 0.0 : SortMonth(t); }
            if (fl.Contains('V')) return VersionParts(s);
            if (fl.Contains('d')) s = new string(s.Where(ch => char.IsLetterOrDigit(ch) || ch == ' ' || ch == '\t').ToArray());
            return fl.Contains('f') ? s.ToUpperInvariant() : s;
        }
        static double SortMonth(string t) { return Array.IndexOf(new[] { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" }, t.Substring(0, 3).ToUpperInvariant()) + 1; }
        int Find(List<string> args, ShCtx c)
        {
            // 29 Nov (Adeeb: "deeper Linux features"): the start is what comes before the first option (find -name x looked in a folder
            // called x); -exec cmd {} \; (once per match) and -exec cmd {} + (once for all) run through this shell, each in its own copy;
            // -size [+-]N[ckMG], -mtime / -mmin [+-]N, -empty and -path. No -delete: find never removes things here.
            // 21 Dec: ! -o ( ) -newer -prune -mindepth, several start folders or a file - and an option it doesn't know is said (! was ignored: find ! -name '*.log' listed the logs)
            args = new List<string>(args);
            List<string> exec = null; bool execAll = false;
            int ei = args.IndexOf("-exec");
            if (ei >= 0)
            {
                int end = ei + 1; while (end < args.Count && args[end] != ";" && args[end] != "\\;" && args[end] != "+") end++;
                if (end >= args.Count || end == ei + 1) { Err(c, "find: -exec needs a command ending in \\; or +  (e.g. find . -name '*.log' -exec wc -l {} \\;)"); return 1; }
                exec = args.GetRange(ei + 1, end - ei - 1); execAll = args[end] == "+"; args.RemoveRange(ei, end - ei + 1);
                // QA 29 Nov: with + the names go in as words of their own, so {} inside a word (backup-{}) can't take them - GNU says so too
                if (execAll && exec.Any(w => w != "{}" && w.Contains("{}"))) { Err(c, "find: with -exec ... +, {} must be a word of its own - use \\; to run once per file (find . -name '*.log' -exec cp {} backup-{} \\;)"); return 1; }
            }
            var starts = new List<string>(); { int k = 0; while (k < args.Count && !args[k].StartsWith("-", StringComparison.Ordinal) && args[k] != "(" && args[k] != "!") starts.Add(args[k++]); args.RemoveRange(0, k); if (ei >= 0) ei -= k; if (starts.Count == 0) starts.Add("."); }
            int maxDepth = int.MaxValue, minDepth = 0;
            foreach (var o in new[] { "-maxdepth", "-mindepth" })
                for (int k; (k = args.IndexOf(o)) >= 0; ) { string v = k + 1 < args.Count ? args[k + 1] : ""; int dv; if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out dv)) { Err(c, "find: " + o + " needs a whole number 0 or more, not '" + v + "'"); return 1; } if (o == "-maxdepth") maxDepth = dv; else minDepth = dv; args.RemoveRange(k, 2); if (ei > k) ei -= 2; }   /* hunters17 shell L5: was silently 0 */
            int n = 0, denied = 0, seen = 0, bad = 0; bool walkCapped = false, acts = exec != null || args.Contains("-print"), pruned = false; var hits = new List<string>();
            Action<FindItem> show = x => { n++; OL(c, x.Shown, x.Dir ? ShBlue : ShFg); };
            Func<FindItem, bool> doExec = x => { n++; hits.Add(x.Shown); return true; };
            // [+-]N: more than, less than, exactly - GNU's rule for -size, -mtime and -mmin
            Func<string, double, bool> cmp = (spec, v) => { double want; string s = spec.TrimStart('+', '-'); if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out want)) return false; return spec.StartsWith("+", StringComparison.Ordinal) ? v > want : spec.StartsWith("-", StringComparison.Ordinal) ? v < want : Math.Abs(v - want) < 0.5; };
            Func<string, bool, Regex> glob = (p, anyCase) => new Regex("^" + GlobRx(p) + "$", (anyCase ? RegexOptions.IgnoreCase : RegexOptions.None) | RegexOptions.Singleline, TimeSpan.FromSeconds(1));   /* hunt-5: -name is exact case, -iname isn't; QA 29 Nov: with a timeout */
            int at = 0, depth = 0; Func<Func<FindItem, bool>> orE = null, andE = null, notE = null;
            Func<Func<FindItem, bool>> here = () => at == ei && exec != null ? doExec : null;   /* where -exec stood */
            bool execSeen = false;
            Func<string> need = () => { if (at + 1 >= args.Count) throw new FormatException(args[at] + " needs a value"); return args[++at]; };
            orE = () => { var l = andE(); while (at < args.Count && (args[at] == "-o" || args[at] == "-or")) { at++; var a = l; var b = andE(); l = x => a(x) || b(x); } return l; };
            andE = () =>
            {
                var l = notE();
                while ((at < args.Count && args[at] != "-o" && args[at] != "-or" && args[at] != ")") || (at == ei && !execSeen && exec != null)) { if (at < args.Count && (args[at] == "-a" || args[at] == "-and")) at++; var a = l; var b = notE(); l = x => a(x) && b(x); }
                return l;
            };
            notE = () =>
            {
                if (!execSeen && here() != null) { execSeen = true; return doExec; }
                if (at >= args.Count) throw new FormatException("a test is missing at the end");
                string o = args[at];
                if (o == "!" || o == "-not" || o == "(")
                {
                    at++; if (++depth > 200) throw new FormatException("( or ! nested more than 200 deep");
                    var i = o == "(" ? orE() : notE(); depth--; if (o != "(") return x => !i(x);
                    if (at >= args.Count || args[at] != ")") throw new FormatException("a ( isn't closed"); at++; return i;
                }
                Func<FindItem, bool> t;
                switch (o)
                {
                    case "-print": t = x => { show(x); return true; }; break;
                    case "-prune": t = x => { pruned = true; return true; }; break;
                    case "-true": t = x => true; break;
                    case "-name": case "-iname": { var rx = glob(need(), o == "-iname"); t = x => rx.IsMatch(x.Name); break; }
                    case "-path": case "-wholename": case "-ipath": { var rx = glob(need(), o == "-ipath"); t = x => rx.IsMatch(x.Shown); break; }
                    /* hunters11 shell L-4: -type takes f, d or l */
                    case "-type": { string ty = need(); if (!Regex.IsMatch(ty, "^[fdl](,[fdl])*$")) throw new FormatException("-type " + ty + ": this find knows f (file), d (folder) and l (link)"); t = x => (ty.Contains("f") && !x.Dir) || (ty.Contains("d") && x.Dir) || (ty.Contains("l") && LinkAt(x.Path)); break; }
                    case "-size":
                        {
                            string size = need(); if (!Regex.IsMatch(size, @"^[+-]?\d+[ckMGb]?$")) throw new FormatException("-size " + size + ": e.g. +1M, -100k, 512c");
                            char u = size[size.Length - 1]; double unit = u == 'c' ? 1 : u == 'k' ? 1024 : u == 'M' ? 1 << 20 : u == 'G' ? 1 << 30 : 512; string sp = char.IsDigit(u) ? size : size.Substring(0, size.Length - 1);
                            t = x => !x.Dir && cmp(sp, Math.Ceiling(new FileInfo(x.Path).Length / unit)); break;
                        }
                    case "-mtime": case "-mmin":
                        {
                            string v = need(); if (!Regex.IsMatch(v, @"^[+-]?\d+(\.\d+)?$")) throw new FormatException(o + " " + v + ": e.g. -1 (less than), +7 (more than)"); bool days = o == "-mtime";
                            t = x => { var age = DateTime.Now - (x.Dir ? Directory.GetLastWriteTime(x.Path) : File.GetLastWriteTime(x.Path)); return cmp(v, days ? Math.Floor(age.TotalDays) : Math.Ceiling(age.TotalMinutes)); }; break;
                        }
                    case "-newer": { string f = need(), r = Real(Abs(f)); if (r == null || !(File.Exists(r) || Directory.Exists(r))) throw new FormatException("-newer " + f + ": no such file"); var than = File.GetLastWriteTimeUtc(r); t = x => File.GetLastWriteTimeUtc(x.Path) > than; break; }
                    case "-empty": t = x => x.Dir ? !Directory.EnumerateFileSystemEntries(x.Path).Any() : new FileInfo(x.Path).Length == 0; break;
                    case "-delete": throw new FormatException("-delete isn't here - look at the list first, then remove what you mean with rm");
                    case "-exec": throw new FormatException("one -exec at a time");
                    default: throw new FormatException(o + ": not a test this find knows (-name -iname -path -type -size -mtime -mmin -newer -empty -prune -maxdepth -mindepth -print -exec, ! -o and ( ))");
                }
                at++; return t;
            };
            try
            {
                Func<FindItem, bool> test; if (args.Count == 0 && exec == null) test = x => true; else { test = orE(); if (at < args.Count) throw new FormatException("a ) without its ("); }
                Action<FindItem> look = x => { bool ok; try { ok = test(x); } catch (IOException) { ok = false; } catch (UnauthorizedAccessException) { ok = false; } if (ok && !acts) show(x); };
                foreach (var start in starts)
                {
                    string real = Real(Abs(start)), baseV = start.TrimEnd('/'); bool one = real != null && File.Exists(real);
                    if (real == null || !(one || Directory.Exists(real))) { Err(c, "find: " + start + ": not a folder on a disk"); bad = 1; continue; }
                    int cut = real.TrimEnd('\\').Length; pruned = false;
                    /* the start point itself is printed first, and -maxdepth 0 is just it */
                    if (minDepth == 0) look(new FindItem { Path = real, Shown = baseV == "" ? "/" : baseV, Name = baseV == "" ? "/" : baseV.Substring(baseV.LastIndexOf('/') + 1), Dir = !one });
                    if (one || pruned || maxDepth == 0) continue;
                    var stack = new Stack<KeyValuePair<string, int>>(); stack.Push(new KeyValuePair<string, int>(real, 0));
                    while (stack.Count > 0 && n < 5000 && seen < 500000 && !c.Job.Cancel)   /* QA 29 Nov: and at most 500,000 names looked at - a search that finds nothing ends too */
                    {
                        var d = stack.Pop(); string[] fs, ds; var into = new List<string>();
                        try { fs = Directory.GetFiles(d.Key); ds = Directory.GetDirectories(d.Key); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; denied++; continue; }
                        seen += fs.Length + ds.Length;
                        for (int k = 0; k < ds.Length + fs.Length; k++)
                        {
                            bool isD = k < ds.Length; string x = isD ? ds[k] : fs[k - ds.Length]; pruned = false;
                            if (d.Value + 1 >= minDepth) look(new FindItem { Path = x, Shown = baseV + x.Substring(cut).Replace('\\', '/'), Name = Path.GetFileName(x), Dir = isD });
                            if (isD && !pruned) into.Add(x);
                        }
                        if (d.Value + 1 < maxDepth) for (int k = into.Count - 1; k >= 0; k--) if (!IsLink(into[k])) stack.Push(new KeyValuePair<string, int>(into[k], d.Value + 1));   /* #88: never round a junction */
                    }
                    if (seen >= 500000 && stack.Count > 0) walkCapped = true;
                }
            }
            catch (FormatException e) { Err(c, "find: " + e.Message); return 1; }
            catch (RegexMatchTimeoutException) { Err(c, "find: the pattern took too long - stopped"); return 2; }
            if (n >= 5000) Err(c, "find: stopped at 5,000 results");
            else if (walkCapped && !c.Job.Cancel) Err(c, "find: stopped after looking at 500,000 names - start lower down (find /mnt/c/Users/you ...) or add -maxdepth");
            if (denied > 0) Err(c, "find: " + denied + " folder" + (denied == 1 ? "" : "s") + " couldn't be read (no permission)");
            int worst = bad;
            if (exec != null && hits.Count > 0)
                foreach (var group in execAll ? new[] { hits } : hits.Select(h => new List<string> { h }))
                {
                    if (c.Job.Cancel) return 130;
                    var words = new List<string>(); foreach (var w in exec) { if (w == "{}") words.AddRange(group.Select(ShQuote)); else words.Add(ShQuote(group.Count == 1 ? w.Replace("{}", group[0]) : w)); }
                    string line = string.Join(" ", words);
                    int rc = InSub(() => { try { return ShRunText(line, new ShCtx { Job = c.Job, Out = c.Out, Args = c.Args, Yes = c.Yes, Script = c.Script, Sub = true }); } catch (ShFlow fl) { if (fl.Kind == "exit") return fl.Code; throw; } });
                    if (rc != 0) worst = 1;
                }
            return denied > 0 || walkCapped ? 1 : worst;
        }
        sealed class FindItem { public string Path, Shown, Name; public bool Dir; }
        int Stat(List<string> args, ShCtx c)
        {
            int ex = 0;
            if (Files(args).Count == 0) { Err(c, "stat: missing operand"); return 1; }   /* round 6 D2-11 */
            foreach (var f in Files(args))
            {
                string r = Real(Abs(f)); if (r == null) { Err(c, "stat: " + f + ": not on a disk"); ex = 1; continue; }
                if (File.Exists(r)) { var fi = new FileInfo(r); O(c, "  File: ", ShBlue); OL(c, f); O(c, "  Size: ", ShBlue); OL(c, fi.Length.ToString("N0", CultureInfo.CurrentCulture) + " bytes" + ((fi.Attributes & FileAttributes.ReadOnly) != 0 ? " · read-only" : "")); O(c, "Modify: ", ShBlue); OL(c, fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)); O(c, "Create: ", ShBlue); OL(c, fi.CreationTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)); O(c, "  Path: ", ShBlue); OL(c, r); }
                else if (Directory.Exists(r)) { var di = new DirectoryInfo(r); O(c, "  Folder: ", ShBlue); OL(c, f + (IsLink(r) ? "  (a link/junction)" : "")); O(c, "  Modify: ", ShBlue); OL(c, di.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)); O(c, "  Path: ", ShBlue); OL(c, r); OL(c, "  (du -sh " + f + " adds up its size)", ShDim); }
                else { Err(c, "stat: " + f + ": no such file"); ex = 1; }
            }
            return ex;
        }
        // test / [ : ! ( ) -a -o, -z -n -f -d -e -s -r -w, = != < > (strings), -eq -ne -lt -le -gt -ge (numbers) - #52
        bool Test(List<string> a)
        {
            int i = 0, depth = 0;   /* QA 29 Nov: ( and ! nest at most 200 deep - a StackOverflowException can't be caught, it ends the app */
            Func<bool> orE = null, andE = null, notE = null, prim = null;
            Action deeper = () => { if (++depth > 200) throw new FormatException("( or ! nested more than 200 deep"); };
            orE = () => { bool v = andE(); while (i < a.Count && a[i] == "-o") { i++; bool r = andE(); v = v || r; } return v; };
            andE = () => { bool v = notE(); while (i < a.Count && a[i] == "-a") { i++; bool r = notE(); v = v && r; } return v; };
            notE = () => { if (i < a.Count && a[i] == "!" && i + 1 < a.Count) { i++; deeper(); bool nv = !notE(); depth--; return nv; } return prim(); };
            prim = () =>
            {
                if (i >= a.Count) throw new FormatException("an argument is missing");
                if (a[i] == "(") { i++; deeper(); bool v = orE(); depth--; if (i >= a.Count || a[i] != ")") throw new FormatException("a ( isn't closed"); i++; return v; }
                if (i + 2 < a.Count + 0 && i + 1 < a.Count && Regex.IsMatch(a[i + 1], "^(=|==|!=|<|>|-eq|-ne|-lt|-le|-gt|-ge|-nt|-ot)$") && i + 2 < a.Count)
                {
                    string l = a[i], op = a[i + 1], r = a[i + 2]; i += 3;
                    switch (op)
                    {
                        case "=": case "==": return l == r; case "!=": return l != r;
                        case "<": return string.CompareOrdinal(l, r) < 0; case ">": return string.CompareOrdinal(l, r) > 0;
                        case "-nt": case "-ot": { string x = Real(Abs(l)), y = Real(Abs(r)); if (x == null || y == null || !File.Exists(x) || !File.Exists(y)) return false; int cmp = File.GetLastWriteTimeUtc(x).CompareTo(File.GetLastWriteTimeUtc(y)); return op == "-nt" ? cmp > 0 : cmp < 0; }
                    }
                    long x0, y0; if (!long.TryParse(l.Trim(), out x0) || !long.TryParse(r.Trim(), out y0)) throw new FormatException((long.TryParse(l.Trim(), out x0) ? r : l) + ": a whole number is needed");
                    switch (op) { case "-eq": return x0 == y0; case "-ne": return x0 != y0; case "-lt": return x0 < y0; case "-le": return x0 <= y0; case "-gt": return x0 > y0; default: return x0 >= y0; }
                }
                if (Regex.IsMatch(a[i], "^-[zndefsrwxL]$") && i + 1 < a.Count)
                {
                    string op = a[i], v = a[i + 1]; i += 2; string av = Abs(v), r = Real(av);
                    switch (op)
                    {
                        case "-z": return v == ""; case "-n": return v != "";
                        case "-f": return (r != null && File.Exists(r)) || ProcExists(av);
                        case "-d": return IsDir(av);
                        case "-e": case "-r": return (r != null && (File.Exists(r) || Directory.Exists(r))) || ProcExists(av) || IsDir(av);
                        case "-s": return (r != null && File.Exists(r) && new FileInfo(r).Length > 0) || ProcExists(av);
                        case "-w": return r != null && InWritable(r) && (!File.Exists(r) || (File.GetAttributes(r) & FileAttributes.ReadOnly) == 0);   /* the shell's own rule: only inside /data */
                        case "-x": return r != null && File.Exists(r) && IsScript(r);
                        case "-L": return r != null && (File.Exists(r) || Directory.Exists(r)) && IsLink(r);
                    }
                }
                return a[i++] != "";
            };
            if (a.Count == 0) return false;
            bool res = orE(); if (i < a.Count) throw new FormatException("too many arguments near '" + a[i] + "'");
            return res;
        }

        // ---------- pages, the lab, the help
        int Open(List<string> args, ShCtx c)
        {
            if (args.Count > 1) { Err(c, "open: one page at a time - open " + args[0]); return 2; }   /* hunters11 L-17: nothing dropped silently */
            string p = args.Count == 0 ? "" : args[0].ToLowerInvariant().Trim('/');
            if (p == "pages" || (p == "" && Env.Cwd.Trim('/') == "pages")) { OL(c, "the pages: " + string.Join("  ", ShPageIds().OrderBy(z => z)) + "  - open one by name (open markets)", ShFg); return 0; }   /* hunters11 L-17: the folder lists them */
            if ((p == "" || p == ".") && Env.Cwd.StartsWith("/data", StringComparison.OrdinalIgnoreCase)) { args = new List<string> { "." }; p = "\u0001"; }   /* open . inside /data: File Explorer (below) */
            if (p == "" || p == ".") { var seg = Env.Cwd.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); if (seg.Length == 2 && seg[0] == "pages") p = seg[1]; else if (seg.Length == 3 && seg[0] == "tools") p = "tool:" + seg[2]; else { Err(c, "open: which page? (cd pages/<name> then open, or open <name>)"); return 1; } }
            if (p.StartsWith("pages/", StringComparison.Ordinal)) p = p.Substring(6);
            if (p.StartsWith("tool:", StringComparison.Ordinal) || (shTools.Any(t => t.Id == p) && !ShPageIds().Contains(p))) { string id = p.StartsWith("tool:", StringComparison.Ordinal) ? p.Substring(5) : p; OL(c, "opening " + id + " in the Toolbox", ShGreen); Ui(delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); OpenTool(id); SyncNav(); }); return 0; }
            foreach (var al in new[] { "today=home", "markets=trade", "market=trade", "trading=trade", "streaming=stream", "machine=time", "wifi=link", "running=procs", "connections=conn", "problem=guide", "games=gamer", "game=gamer" }) { var kv = al.Split('='); if (p == kv[0]) p = kv[1]; }
            var r = Real(Abs(args.Count > 0 ? args[0] : "."));
            // the one exception: AdeeboMeter's own folder opens in File Explorer, so scripts and files can be pasted in (1.1.6)
            if (r != null && Directory.Exists(r) && InData(r)) { OL(c, "opening " + Abs(args.Count > 0 ? args[0] : ".") + " in File Explorer - paste scripts and files here", ShGreen); try { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + StoreCopy.RealFolder(r).Replace("\"", "").TrimEnd('\\') + "\"") { UseShellExecute = false })) { } }   /* hunters17 shell L11: no quote and no trailing backslash can break out of the quoted path */ catch (Exception e) { if (!(e is System.ComponentModel.Win32Exception || e is IOException)) throw; Err(c, "open: " + e.Message); return 1; } return 0; }
            if (r != null && (File.Exists(r) || Directory.Exists(r))) { Err(c, "open: Terminal doesn't start other programs - cat shows a file here, cd goes into a folder (open /data shows AdeeboMeter's own folder in File Explorer)"); return 1; }
            if (NavInfo.ContainsKey(p) || Secs.Any(z => z[0] == p)) { OL(c, "opening " + NavName(p), ShGreen); Ui(delegate { OpenNav(p); }); return 0; }
            if (tabNames.ContainsKey(p) || p == "about" || p == "settings") { OL(c, "opening " + p, ShGreen); Ui(delegate { tab = p; ShowTab(); SyncNav(); }); return 0; }
            Err(c, "open: no page called " + p + " (ls /pages lists them)"); return 1;
        }
        // 1.1.8: the investigations from the Terminal - the same flows as What's wrong?, with the decisions (Decide.cs) at the end
        static readonly string[] DiagFlows = { "whats", "slow", "site", "calls", "drops", "vpn", "pc", "full" };
        int ShDiagnose(List<string> args, ShCtx c)
        {
            bool json = args.Remove("--json"); string id = args.Count > 0 ? args[0].ToLowerInvariant() : "whats"; if (id == "-h" || id == "--help") { OL(c, "usage: whatswrong [" + string.Join("|", DiagFlows) + "] [site] - the same as What's wrong? on the Problem page, with what AdeeboMeter already knows (evidence)", ShDim); return 0; }
            if (!DiagFlows.Contains(id)) { Err(c, "whatswrong: no check \"" + id + "\" - try " + string.Join(", ", DiagFlows)); return 2; }
            var r = new GuideRun { Input = args.Count > 1 ? args[1] : "" };
            if (id == "site" && r.Input == "") { Err(c, "whatswrong site: which site? (whatswrong site example.com)"); return 2; }
            if (json) { OL(c, Mcp.Guided(id, M, r, id == "full" ? AdeeboMeter.Within.Diagnose : AdeeboMeter.Within.Whats)); return ShLevel(r.Lv, "What's wrong?", r.Finding); }
            OL(c, "running: " + id + (r.Input != "" ? " " + r.Input : "") + " (a few seconds; nothing is changed)", ShGreen);
            Investigate.Run(id, M, r, delegate { });
            int lv = r.Lv; Color col = lv == 2 ? ShRed : lv == 1 ? ShAmber : lv == 0 ? ShGreen : ShDim;
            OL(c, ""); OL(c, Kit.Sent("FINDING"), ShBlue); OL(c, "  " + (r.Finding == "" ? "(none)" : r.Finding), col);
            OL(c, Kit.Sent("WHAT WAS OBSERVED"), ShBlue);
            foreach (var o in r.ObservedCopy()) { int l; int.TryParse(o[1], out l); OL(c, "  " + (l == 2 ? "x " : l == 1 ? "! " : l == 0 ? "ok " : "- ") + o[2] + ": " + o[3] + (o[0] == "i" ? "  [inferred]" : ""), l == 2 ? ShRed : l == 1 ? ShAmber : l == 0 ? ShFg : ShDim); }
            if (r.NotEst.Count > 0) { OL(c, Kit.Sent("NOT ESTABLISHED"), ShBlue); foreach (var n in r.NotEst) OL(c, "  " + n, ShDim); }
            if (r.Next.Count > 0) { OL(c, Kit.Sent("NEXT"), ShBlue); foreach (var n in r.Next) OL(c, "  > " + n, ShCyan); }
            return ShLevel(lv, "What's wrong?", r.Finding);
        }
        // 22 Dec: how a diagnosis ends, the same as every tool: 0 fine, 1 it found something ($LEVEL says 1 worth a look or 2 problem),
        // 3 nothing could be measured; 2 stays for a wrong question. It never set $LEVEL, so a flow called a problem it had found "didn't work"
        // nothing measured: $LEVEL -1, so neither "is it fine" (-eq 0) nor "is it a problem" (-ge 1) is true, and the last command's level never
        // answers for this one; the flow's step takes its state from the exit code (1 Jan 2027)
        void NoLevel() { lock (Env.Vars) Env.Vars["LEVEL"] = "-1"; }
        internal int ShLevel(int lv, string name, string said)
        {
            if (lv < 0 || lv > 2) { NoLevel(); return 3; } ToolLevel(null, new List<string[]> { new[] { lv.ToString(CultureInfo.InvariantCulture), name, said ?? "", "" } }, -1); return lv > 0 ? 1 : 0;
        }
        // --json where it wasn't known: any Toolbox check, status, tools, evidence and verdict. int.MinValue: the command reads it itself
        int ShJson(string low, List<string> args, ShCtx c)
        {
            var a = args.Where(z => z != "--json").ToList();
            if (low == "status") { var r = Mcp.AskLook("status", new Dictionary<string, object>(), M); OL(c, r.Item2); return r.Item1 ? 0 : 3; }
            if (low == "evidence")
            {
                var f = Decide.Facts(M); var hit = Decide.Rules().Where(z => DiagFlows.Any(fl => Decide.Matches(z, fl, f))).Select(z => (object)new Dictionary<string, object> { { "rule", z.Id }, { "level", (double)z.Lv }, { "finding", Decide.Fill(z.Finding, f) } }).ToList();
                OL(c, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "facts", f.OrderBy(z => z.Key).ToDictionary(z => z.Key, z => (object)(z.Value == "1" ? "yes" : z.Value)) }, { "rules_that_fire", hit }, { "note", "What AdeeboMeter already knew (outages, routes, History, PC health); nothing was measured now." } })); return 0;
            }
            if (low == "verdict") { var v = Checkups.LastVerdict; if (v == null) { NoLevel(); Err(c, "verdict: no checkup has run yet - checkup list"); return 3; } OL(c, AdeeboMeter.Json.Write(Dx.ToDict(v))); return ShLevel(v.Lv, v.Title, v.Sentence); }
            if (low == "tools")
            {
                string w = string.Join(" ", a); OL(c, AdeeboMeter.Json.Write(shTools.Where(t0 => w == "" || (t0.Id + " " + t0.Title + " " + GroupName(t0.Group)).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0).Select(t0 => (object)new Dictionary<string, object> { { "id", t0.Id }, { "title", t0.Title }, { "group", GroupName(t0.Group) }, { "inputs", t0.Inputs.Where(z => z != "").Cast<object>().ToList() } }).ToList())); return 0;
            }
            if (low == "tool" && a.Count > 0) { low = a[0].ToLowerInvariant(); a.RemoveAt(0); }
            var t = shTools != null ? shTools.FirstOrDefault(x => string.Equals(x.Id, low, StringComparison.OrdinalIgnoreCase)) : null; if (t == null || t.Do == null) return int.MinValue;
            string flag = a.FirstOrDefault(z => z.Length > 1 && z[0] == '-' && !char.IsDigit(z[1]) && z != "--yes"); if (flag != null) { Err(c, t.Id + ": --json goes with the Toolbox form, without " + flag + " - man " + t.Id + " shows it"); return 2; }
            a.Add("--json"); return RunTool(t, a, c);
        }
        // what AdeeboMeter already knows, as facts, and which rules they set off - nothing measured
        // 1.1.8 checkups from the Terminal: checkup [id] [input] - the same tools together, one verdict (Checkups.cs)
        int ShCheckup(List<string> args, ShCtx c)
        {
            bool json = args.Remove("--json");
            if (args.Count == 0 || args[0] == "-h" || args[0] == "--help" || args[0] == "list")
            {
                if (json) { OL(c, AdeeboMeter.Json.Write(Checkups.All().Select(z => (object)new Dictionary<string, object> { { "id", z.Id }, { "title", z.Title }, { "checks", (double)z.Steps.Count }, { "seconds", (double)z.Seconds }, { "input", z.Ask } }).ToList())); return 0; }
                OL(c, "usage: checkup <id> [input] - then verdict shows the last answer again", ShDim);
                foreach (var d0 in Checkups.All()) OL(c, "  " + d0.Id.PadRight(10) + L.T(d0.Title) + "  (" + d0.Steps.Count + " checks, ~" + d0.Seconds + " s" + (d0.Ask != "" ? ", " + d0.Ask : "") + ")", ShFg);
                return 0;
            }
            var d = Checkups.Find(args[0]); if (d == null) { Err(c, "checkup: no checkup \"" + args[0] + "\" - checkup list"); return 2; }
            string input = args.Count > 1 ? args[1] : ""; if (d.Id == "site" && input == "") { Err(c, "checkup site: which site? (checkup site example.com)"); return 2; }
            if (shTools == null) shTools = Tools2(); var tools = shTools;
            if (!json) OL(c, "checkup: " + L.T(d.Title) + " - " + d.Steps.Count + " checks, about " + d.Seconds + " s (fresh answers are reused; nothing is changed)", ShGreen);
            var v = Checkups.Run(d, M, input, (tid, ins, run) => { var t = tools.FirstOrDefault(z => z.Id == tid); return t == null ? new List<string[]> { new[] { "3", "Not in this build", tid, "", "u" } } : t.Do(ins, run); },
                tid => { var t = tools.FirstOrDefault(z => z.Id == tid); return t != null ? t.Title : tid; }, json ? (Action<string>)null : s => OL(c, "  " + s, ShDim), () => c.Job != null && c.Job.Cancel, json ? AdeeboMeter.Within.Diagnose : 0);
            if (json) { OL(c, AdeeboMeter.Json.Write(Dx.ToDict(v, AdeeboMeter.Within.Diagnose))); return ShLevel(v.Lv, v.Title, v.Sentence); }
            return ShVerdict(v, c);
        }
        // 21 Dec (diagnosis): diagnose <family> runs that family's checkup and says it in the one shape; --last 30m reads what was
        // already diagnosed (nothing measured); --json gives the same answer as the assistants get. "diagnose" alone = whatswrong.
        int ShDx(List<string> args, ShCtx c)
        {
            bool json = args.Remove("--json"); int li = args.IndexOf("--last");
            if (li >= 0)
            {
                string w = li + 1 < args.Count ? args[li + 1] : "60m"; double mins; var mm = Regex.Match(w, @"^(\d+)([mhd]?)$");
                if (!mm.Success) { Err(c, "diagnose: --last takes 30m, 2h or 1d"); return 2; }
                mins = double.Parse(mm.Groups[1].Value, CultureInfo.InvariantCulture) * (mm.Groups[2].Value == "h" ? 60 : mm.Groups[2].Value == "d" ? 1440 : 1);
                var kept = Dx.Kept(new Dictionary<string, object> { { "window_minutes", mins } });
                if (json) { OL(c, kept.Item2, ShFg); return 0; }
                var j = AdeeboMeter.Json.Parse(kept.Item2) as Dictionary<string, object>; var l = j != null ? j["diagnoses"] as List<object> : null;
                OL(c, Kit.Sent("DIAGNOSED") + " · " + L.T("the last") + " " + w, ShBlue);
                if (l == null || l.Count == 0) OL(c, "  " + L.T("nothing in this window - diagnose <family> runs one"), ShDim);
                else foreach (Dictionary<string, object> d in l) { double lv = (double)d["level"]; OL(c, "  " + d["time"] + "  " + d["headline"] + "  [" + d["confidence"] + "]", lv >= 2 ? ShRed : lv >= 1 ? ShAmber : ShFg); }
                return 0;
            }
            if (json && args.Count > 0 && args[0] == "list") { OL(c, AdeeboMeter.Json.Write(Dx.Families.Select(f => (object)new Dictionary<string, object> { { "family", f[0] }, { "checkup", f[1] } }).ToList())); return 0; }
            if (args.Count == 0) return ShDiagnose(json ? new List<string> { "whats", "--json" } : args, c);
            if (args[0] == "-h" || args[0] == "--help" || args[0] == "list")
            {
                OL(c, "usage: diagnose <family> [--json] · diagnose --last 30m [--json] · diagnose alone = whatswrong", ShDim);
                foreach (var f in Dx.Families) { var d0 = Checkups.Find(f[1]); if (d0 != null) OL(c, "  " + f[0].PadRight(9) + L.T(d0.Title), ShFg); }
                return 0;
            }
            if (Dx.CheckupOf(args[0]) == "") { if (new[] { "slow", "site", "calls", "drops", "vpn", "pc", "full" }.Contains(args[0])) return ShDiagnose(json ? args.Concat(new[] { "--json" }).ToList() : args, c); Err(c, "diagnose: no family \"" + args[0] + "\" - one of: " + string.Join(", ", Dx.Families.Select(f => f[0]))); return 2; }
            var dd = Checkups.Find(Dx.CheckupOf(args[0])); if (dd == null) { Err(c, "diagnose: no checkup for " + args[0]); return 1; }
            if (dd.Id == "site") return ShCheckup(new List<string> { "site" }.Concat(args.Skip(1)).Concat(json ? new[] { "--json" } : new string[0]).ToList(), c);
            if (shTools == null) shTools = Tools2(); var tools = shTools;
            if (!json) OL(c, "diagnose: " + L.T(dd.Title) + " - " + dd.Steps.Count + " checks, about " + dd.Seconds + " s", ShGreen);
            var v = Checkups.Run(dd, M, "", (tid, ins, run) => { var t = tools.FirstOrDefault(z => z.Id == tid); return t == null ? new List<string[]> { new[] { "3", "Not in this build", tid, "", "u" } } : t.Do(ins, run); },
                tid => { var t = tools.FirstOrDefault(z => z.Id == tid); return t != null ? t.Title : tid; }, json ? (Action<string>)null : st => OL(c, "  " + st, ShDim), () => c.Job != null && c.Job.Cancel, json ? AdeeboMeter.Within.Diagnose : 0);
            if (json) { OL(c, AdeeboMeter.Json.Write(Dx.ToDict(v, AdeeboMeter.Within.Diagnose)), ShFg); return ShLevel(v.Lv, v.Title, v.Sentence); }
            int rc = ShVerdict(v, c);
            if (v.Confidence != "")
            {
                OL(c, Kit.Sent("HOW SURE") + "  " + L.T(v.Confidence) + " - " + v.Basis, ShBlue);
                if (v.Started != DateTime.MinValue) OL(c, "  " + L.T("started") + " " + v.Started.ToString("HH:mm", CultureInfo.CurrentCulture), ShDim);
                if (v.Affected.Count > 0) OL(c, "  " + L.T("affected") + ": " + string.Join(", ", v.Affected), ShDim);
                if (v.Missing.Count > 0) OL(c, "  " + L.T("not measured") + ": " + string.Join(" · ", v.Missing), ShDim);
                if (v.Verify != "none" && v.Verify != "") OL(c, "  " + L.T("the last fix") + ": " + L.T(v.Verify), ShDim);
            }
            return rc;
        }
        // journey: Check a destination's whole journey in words - the same steps, tables and bits as the page
        int ShJourney(List<string> a, ShCtx c)
        {
            bool json = a.Remove("--json"), bits = a.Remove("--bits"); string h, err = "check the name"; int p; bool tls;
            if (a.Count == 0 || a.Count > 2 || a[0].StartsWith("-", StringComparison.Ordinal)) { Err(c, "usage: journey <site> [step or layer, e.g. 14 or L2] [--bits] [--json]"); return 2; }
            if (!DestCheck.Parse(a[0], out h, out p, out tls, out err)) { Err(c, "journey: " + err); return 2; }
            string which = a.Count > 1 ? a[1] : ""; var r = PacketTell.Kept(a[0]);
            if (r == null)
            {
                if (!json) OL(c, "journey: checking " + a[0] + " first, up to " + AdeeboMeter.Within.Dest + " s", ShGreen);
                var t = new DestResult { Input = a[0] }; bool stopped = false; var job = c.Job;
                AdeeboMeter.Within.Off = () => stopped = job != null && job.Cancel; try { AdeeboMeter.Within.Run(AdeeboMeter.Within.Dest, "journey", (stop, step) => DestCheck.Run(a[0], t, step, M)); } finally { AdeeboMeter.Within.Off = null; }
                if (stopped) return 130; if (!t.Done) { Err(c, "journey: the check didn't finish in time - try again in a minute"); return 3; } PacketTell.Keep(a[0], t); r = t;
            }
            if (json) { var d = PacketTell.Json(r, which, out err); if (d == null) { Err(c, "journey: " + err); return 2; } OL(c, AdeeboMeter.Json.Write(d)); return 0; }
            var l = PacketTell.Lines(r, which, bits, out err); if (err != "") { Err(c, "journey: " + err); return 2; }
            foreach (var x in l) OL(c, x.Key, x.Value == -1 ? ShBlue : x.Value == 1 ? ShDim : x.Value == 2 ? ShRed : ShFg);
            if (!PacketTell.Full(which)) OL(c, "one in full:  journey " + a[0] + " 14   ·   a layer:  journey " + a[0] + " L2 --bits", ShDim); return 0;
        }
        // allchecks: Home's Run all checks - what each one last said; start and stop
        int ShAllChecks(List<string> a, ShCtx c)
        {
            bool json = a.Remove("--json"); string w = a.Count > 0 ? a[0].ToLowerInvariant() : "read"; if (a.Count > 1 || w != "read" && w != "start" && w != "stop") { Err(c, "usage: allchecks [start | stop] [--json]"); return 2; }
            string no = AllChecks.Do(w); if (no != "") { Err(c, "allchecks: " + no); return 3; } var d = AllChecks.Read();
            if (json) { OL(c, AdeeboMeter.Json.Write(d)); return 0; } if (w == "stop") { OL(c, "stopping after the check it is on", ShGreen); return 0; }
            if (SoftRun.Hand) OL(c, "running: " + SoftRun.HandAt + " of " + SoftRun.HandOf + "   (allchecks shows the answers as they come, allchecks stop ends it)", ShGreen);
            foreach (Dictionary<string, object> x in (List<object>)d["checks"]) { int lv = (int)(double)x["level"]; OL(c, "  " + (lv == 2 ? "x " : lv == 1 ? "! " : lv == 0 ? "ok" : "- ") + " " + ((string)x["check"]).PadRight(30) + "  " + x["says"], lv == 2 ? ShRed : lv == 1 ? ShAmber : lv == 0 ? ShGreen : ShDim); }
            return 0;
        }
        // privacy: the Privacy page in words; privacy site x, privacy dns (asks your own DNS server), --json for a script
        int ShPrivacy(List<string> a, ShCtx c)
        {
            bool json = a.Remove("--json"); string w = a.Count > 0 ? a[0].ToLowerInvariant() : "";
            if (w == "site" && a.Count > 1)
            {
                var t = Trackers.Check(a[1]); if (t.Is < 0) { Err(c, "privacy site: that isn't a site's name"); return 2; }
                if (json) { OL(c, AdeeboMeter.Json.Write(PrivacyNow.Read(DateTime.Now, a[1])["site"])); return 0; }
                OL(c, t.Is == 1 ? t.Host + ": known tracker (" + t.Rule + (t.Owner == "" ? "" : ", " + t.Owner) + ")" : t.Is == 2 ? t.Host + ": not a tracker, by your own mark" : t.Host + ": on no list here - that doesn't prove it is harmless", t.Is == 1 ? ShAmber : ShFg); return 0;
            }
            if (w != "" && w != "dns") { Err(c, "usage: privacy [site <name> | dns] [--json]"); return 2; }
            if (w == "dns") { if (!json) OL(c, "testing (asks only your own DNS server)", ShGreen); var d = Trackers.Test(M); if (d == null || d.Err != "") { Err(c, "privacy dns: your DNS server didn't answer a plain question"); return 3; } if (!json) { foreach (var z in d.Cats) OL(c, "  " + z.Title.PadRight(22) + (z.Say == "blocks" ? "blocks" : z.Say == "some" ? "blocks some" : z.Say == "open" ? "doesn't block" : "couldn't tell"), z.Say == "blocks" || z.Say == "some" ? ShGreen : ShFg); return 0; } }
            if (json) { OL(c, AdeeboMeter.Json.Write(PrivacyNow.Read(DateTime.Now, ""))); return 0; }
            foreach (var l in PrivacyNow.Lines(DateTime.Now)) OL(c, l.Value == -1 ? Kit.Sent(l.Key) : "  " + l.Key, l.Value == -1 ? ShBlue : l.Value == 0 ? ShGreen : l.Value == 1 ? ShAmber : ShFg);
            return 0;
        }
        int ShVerdict(Checkups.Verdict v, ShCtx c)
        {
            if (v == null) { NoLevel(); Err(c, "verdict: no checkup has run yet - checkup list"); return 3; }
            Func<int, Color> col = l => l == 2 ? ShRed : l == 1 ? ShAmber : l == 0 ? ShGreen : ShDim;
            OL(c, ""); OL(c, Kit.Sent("VERDICT") + " · " + L.T(v.Title) + " · " + v.At.ToString("HH:mm", CultureInfo.CurrentCulture) + (v.Stopped ? " (stopped early)" : ""), ShBlue);
            OL(c, "  " + v.Sentence, col(v.Lv)); if (v.Also != "") OL(c, "  " + v.Also, ShDim);
            OL(c, "  " + string.Join("  ", v.Areas.Select(a => (a.Lv == 2 ? "x " : a.Lv == 1 ? "! " : a.Lv == 0 ? "ok " : "- ") + a.Name)), ShFg);
            if (v.Why.Count > 0) { OL(c, Kit.Sent("WHY"), ShBlue); foreach (var f in v.Why) OL(c, "  " + f.Name + (f.Val != "" ? ": " + f.Val : "") + "  [" + f.Src + ", " + (f.Kept ? Checkups.Ago(f.At) : "now") + "]", col(f.Lv)); }
            if (v.Do.Count > 0) { OL(c, Kit.Sent("DO THIS"), ShBlue); int n = 1; foreach (var dd in v.Do) OL(c, "  " + n++ + ". " + dd.Key, ShCyan); }
            if (v.RuledOut.Count > 0) { OL(c, Kit.Sent("RULED OUT"), ShBlue); foreach (var r in v.RuledOut) OL(c, "  ok " + r, ShDim); }
            return ShLevel(v.Lv, v.Title, v.Sentence);
        }
        int ShEvidence(ShCtx c)
        {
            var f = Decide.Facts(M);
            OL(c, Kit.Sent("WHAT IS KNOWN") + " (from outages, routes, History, PC health - nothing measured now)", ShBlue);
            if (f.Count == 0) OL(c, "  nothing notable", ShDim);
            foreach (var kv in f.OrderBy(z => z.Key)) OL(c, "  " + kv.Key.PadRight(18) + (kv.Value == "1" ? "yes" : kv.Value), ShFg);
            OL(c, Kit.Sent("RULES THAT FIRE") + " (knowledge/decide.txt)", ShBlue); int n = 0;
            foreach (var rule in Decide.Rules()) foreach (var fl in DiagFlows) if (Decide.Matches(rule, fl, f)) { OL(c, "  " + rule.Id.PadRight(18) + Decide.Fill(rule.Finding, f), rule.Lv == 2 ? ShRed : rule.Lv == 1 ? ShAmber : ShDim); n++; break; }
            if (n == 0) OL(c, "  none - nothing known that changes a verdict", ShDim);
            return 0;
        }
        int ShLab(List<string> args, ShCtx c)
        {
            bool ask = args.Remove("--ask"); string v = args.Count > 0 ? args[0].ToLowerInvariant() : "";
            var views = new[] { "lan", "path", "wifi", "phone", "vpn", "new" };
            if (v == "") { OL(c, "opening Network Lab", ShGreen); Ui(delegate { OpenNav("lab"); }); return 0; }
            if (v == "world" || v == "internet")   /* 1.1.8: My internet - lab world [address] [second address] [--online] */
            {
                bool on = args.Remove("--online"); string a1 = WorldTarget(args.Count > 1 ? args[1] : ""), a2 = args.Count > 2 ? WorldTarget(args[2]) : null;
                if (a1 == null || (args.Count > 2 && a2 == null)) { Err(c, "lab world: give an IPv4 address or a name (lab world 8.8.8.8 [example.com] [--online])"); return 1; }
                if (!Online.On && !on) OL(c, "online lookups are off: hops are placed from router names only - add --online for networks, exchanges and peers", ShAmber);
                OL(c, "drawing My internet: " + a1 + (a2 != null ? " and " + a2 : "") + " (the lab opens now; the path fills in when the trace is done, 10-30 s)", ShGreen);
                Ui(delegate { OpenWorld(a1, a2, on, null); }); return 0;
            }
            if (!views.Contains(v)) { Err(c, "lab: no view \"" + v + "\" - try " + string.Join(", ", views)); return 1; }
            if (v == "path" && LabViews.Path(M) == null) { Err(c, "lab path: run a trace or MTR first (mtr 1.1.1.1 1), then lab path"); return 1; }
            if (ask && v != "lan") OL(c, "(--ask is for lab lan; ignored)", ShAmber);
            OL(c, "opening Network Lab: " + v + (ask ? " (asking the devices, about 8 s)" : ""), ShGreen); Ui(delegate { OpenLab(null, false, v, ask); }); return 0;
        }
        void Help(ShCtx c)
        {
            Action<string, string> h = (a, b) => { O(c, "  " + (a.Length < 33 ? a.PadRight(34) : a + "  "), ShCyan); OL(c, b, ShDim); };   /* 22 Dec: a long command ran into its explanation */
            OL(c, Kit.Sent("FOLDERS"), ShBlue);
            h("ls [-l -a] [folder]", L.T("what's here (ll = ls -l) · cd /data/scripts for ready-made scripts")); h("cd <folder> · cd ~ · cd - · cd ..", L.T("home = your folder, data, mnt/c, pages, tools")); h("pwd · tree · find . -name '*.csv'", L.T("where you are, what's below, find by name"));
            h("cat · head -n 20 · tail · grep -i x", L.T("read files or what a pipe sends")); h("cp [-r] · mv · mkdir · touch · rm [-r -f]", L.T("files - rm asks first") + " · only inside /data"); h("home · open /data", "back to AdeeboMeter's folders · AdeeboMeter's folder in File Explorer"); h("du · stat · hash <file>", L.T("sizes, details, SHA-256"));
            h("where · allow <folder>", L.T("what you can read and write · make a folder writable (asked once)")); h("peek <pattern> <file> · redact <file>", L.T("matches with line numbers · passwords and keys masked (the file isn't changed)"));
            h("numbers on|off", L.T("line numbers on the right"));
            OL(c, L.T("Ready-made scripts"), ShBlue);
            foreach (var r in ShReadyScripts) h("sh /data/scripts/" + r[0], r[1]); h("sh /data/scripts/health-check.sh", "the 10-second look: router, internet, names - stops when nothing at all answers"); h("sh /data/scripts/five-at-a-time.sh", "five pings at once, merged into one file");
            h("open /data", L.T("your own: paste a .sh there, or nano my-check.sh; keep any output with > file.txt"));
            OL(c, L.T("THIS PC (read only)"), ShBlue);
            h("df -h · du -sh * · lsblk · free -h", L.T("disks, folder sizes, drives, memory")); h("ps --sort=cpu · top · uptime · lscpu", L.T("what's running and what it costs (nothing is stopped from here)")); h("gpustat · gpustat who · hwinfo · hwinfo mem", L.T("the graphics card and what's inside the PC (reads only)"));
            h("ip a · ip route · ss -tlp · ifconfig", L.T("addresses, routes, connections and listeners")); h("cat /proc/meminfo · watch -n 2 df -h", L.T("/proc as files; re-run anything every few seconds"));
            OL(c, Kit.Sent("TOOLS AND PAGES"), ShBlue);
            h("<tool> [args] · tool <id> [args]", L.T("every Toolbox tool is a command: ping 1.1.1.1 20 · dig example.com MX"));
            h("whatswrong [slow|site x|calls|drops|vpn|pc|full]", L.T("What's wrong? here - the finding, what was seen, what's already known, the next step"));
            h("diagnose <family> [--json] · --last 30m", L.T("one diagnosis in one shape: how sure, since when, what's affected, what wasn't measured - game, pc, net, calls, ai, all"));
            h("am help · am <question> [name=value]", L.T("what AdeeboMeter knows and remembers, as JSON for a script or an assistant - am what_happened, am status; --json after a tool, diagnose or checkup gives JSON too"));
            h("evidence", L.T("what AdeeboMeter already knows (outages, routes, History, PC health) and which rules it sets off"));
            h("checkup <id> [x] · checkup list · verdict", L.T("the tools together, one verdict - slow-pc, healthy, slow-net, no-net, calls, game, site, all"));
            h("journey <site> [step or layer] [--bits]", L.T("one packet to a site and back, step by step; 14 or L2 shows those in full, --bits the frame bit by bit"));
            h("allchecks [start|stop]", L.T("what every check last said, worst first; start runs them all once"));
            h("privacy · privacy site x · privacy dns", L.T("camera and microphone, unusual app activity, is this site a tracker, what your DNS blocks; --json for a script"));
            h("ping -c 4 host · dig +short x · nc -zv host 443", L.T("Linux's own ping, dig, port check, whois, openssl s_client, telnet"));
            h("iwconfig · nmcli dev wifi · ethtool · resolvectl", L.T("Wi-Fi, adapters and DNS as Linux shows them; cat /etc/hosts, /etc/resolv.conf"));
            h("systemctl status x · journalctl -p err · dmesg", L.T("services and the event log; lsusb lspci sensors vmstat iostat last hostnamectl"));
            h("iperf3 -c 10.0.0.5 -R -t 10 -P 4", L.T("iperf3 with its real flags (-p -u -b --bidir too); AdeeboMeter is the client")); h("tools [word] · man <tool>", L.T("list them, or what one does")); h("open <page> · cd pages/markets; open", L.T("go to a page")); h("lab [lan|path|wifi|phone|vpn|new]", L.T("Network Lab")); h("lab world 8.8.8.8 [b.com] [--online]", L.T("My internet: the path on a world map")); h("status · debug · log [n]", L.T("the NOW line · raw values · the app's log"));
            OL(c, Kit.Sent("POWER"), ShBlue);
            h("cmd | grep x | sort | head", L.T("pipes; > file, >> file, < file, 2>/dev/null, &> file"));
            h("x=$(cmd) · $((n * 2)) · cut sed awk tr xargs", L.T("command output and sums in a line; the text tools"));
            h("sort -h -V -k2,2nr · grep -A2 -C1 -P -x -m", L.T("sizes and versions in order; lines around a match"));
            h("diff -u a b · comm · paste · column -t · jq .x", L.T("compare files, join columns, tables, JSON; tac fold split bc expr numfmt xxd od file"));
            h("{1..10} · [[ $x == a* ]] · <<EOF · <<< text · alias", L.T("braces, [[ ]] with patterns and =~, here-documents, aliases")); h("cmd1 && cmd2 · cmd1 || cmd2 · cmd &", L.T("and / or / in the background (jobs, wait, kill %1)"));
            h("parallel -j 5 ping {} 4 ::: a b c", L.T("run together, merge as each finishes; cat hosts.txt | parallel ping {} 4")); h("case $x in a|b) ... ;; *) ... ;; esac", L.T("choose by pattern (* ? [abc])"));
            h("f() { local n=$1; echo $n; } · a=(x y z)", L.T("functions with local and return; arrays: ${a[1]} \"${a[@]}\" ${#a[@]}"));
            h("for h in a b c; do ping $h 4; done", L.T("loops, while, if/then/else/fi, NAME=value, $1 $? read test seq sleep"));
            h("nano file · vim file · less file", L.T("write a script or any text file, right here (^S save ^X exit · :wq); read a long one a page at a time"));
            h("source run.sh [args] [--yes] · ./run.sh", L.T("a script; --yes confirms its test-traffic tools for the whole run")); h("alltools [--yes]", L.T("every tool with its example"));
            OL(c, L.T("Keys: Tab completes (twice lists) · Up/Down history · Ctrl+C stops (or copies a selection) · Ctrl+L clears · Ctrl+U/K/W edit · right-click pastes"), ShDim);
            OL(c, L.T("Nothing here starts another program: every command is AdeeboMeter's own."), ShDim);
        }
        void ShToolList(string word, ShCtx c)
        {
            var list = shTools.Where(t => word == "" || t.Id.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 || L.T(t.Title).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 || GroupName(t.Group).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            foreach (var g in list.GroupBy(t => GroupName(t.Group))) { OL(c, g.Key.ToUpperInvariant() + "  (" + g.Count() + ")", ShBlue); foreach (var t in g) { O(c, "  " + t.Id.PadRight(14), ShCyan); OL(c, L.T(t.Title), ShFg); } }
            OL(c, list.Count + " tools" + (word != "" ? " match \"" + word + "\"" : "") + " - man <tool> for details", ShDim);
        }
        int Man(string id, ShCtx c)
        {
            var t = shTools.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (t == null) { string qn = id.Replace('-', '_').ToLowerInvariant(); var q = Mcp.Tools.FirstOrDefault(z => z[0] == qn && (Memory.Tools.Contains(qn) || Mcp.Look.Contains(qn)));
                if (id == "am") return AmCmd(new List<string> { "help" }, c);
                if (ShCmds.Contains(id))
                {
                    // 22 Dec: its lines from help, not "help lists them"
                    var hc = new ShOut { Cap = new StringBuilder(), Job = c.Job }; Help(c.To(hc)); var ls = hc.Cap.ToString().Replace("\r", "").Split('\n').Where(z => Regex.IsMatch(z, @"(^\s*|[·\s|;])" + Regex.Escape(id) + @"([\s<\[|;]|$)")).ToList();
                    OL(c, id + " is one of the Terminal's own commands" + (ls.Count > 0 ? ":" : " - it works as on Linux; an option it doesn't have is said"), ShFg); foreach (var z in ls) OL(c, z, ShDim); return 0;
                }
                if (q != null) { OL(c, "am " + qn + " - " + q[1], ShFg); OL(c, "example:  am " + AgentInput.Example(qn), ShCyan); return 0; }
                Err(c, "man: no tool or command called " + id + " (tools lists them" + (Mcp.NearTool(qn) != "" ? "; or a question:" + Mcp.NearTool(qn) : "") + ")"); return 1; }
            var te = Explain.Term("tb." + t.Id); var e = te != null ? ToolTip(t.Id, te) : null;
            OL(c, t.Id + " - " + L.T(t.Title), ShCyan); if (e != null && !string.IsNullOrEmpty(e.Tag)) OL(c, e.Tag, ShFg);
            O(c, "USAGE  ", ShBlue); O(c, t.Id, ShCyan); OL(c, t.Inputs.Length == 0 ? "" : " " + string.Join(" ", t.Inputs.Where(z => z != "").Select(z => "<" + BoxLabel(z).ToLowerInvariant().Replace(' ', '-') + ">")), ShFg);
            for (int i = 0; i < t.Inputs.Length; i++) if (t.Inputs[i] != "") OL(c, "  " + (i + 1) + ". " + t.Inputs[i], ShDim);
            var ex = Examples.Get(t.Id); if (ex != null && ex.In.Any(x => x != "")) { O(c, "EXAMPLE  ", ShBlue); OL(c, t.Id + " " + string.Join(" ", ex.In.Select(x => x == "" ? "-" : x.Contains(" ") ? "\"" + x + "\"" : x)), ShFg); }
            if (e != null && e.Facts != null) foreach (var f in e.Facts) { O(c, f[0].PadRight(9), ShBlue); OL(c, f[1], ShFg); }
            if (e != null && !string.IsNullOrEmpty(e.What)) { OL(c, "WHAT IT DOES", ShBlue); OL(c, "  " + e.What, ShFg); }
            if (LabGate.Contains(t.Id) || SenderGate.Contains(t.Id) || t.Id == "sweep") OL(c, "NOTE     sends test traffic - it asks you first (in a script: source x.sh --yes)", ShAmber);
            return 0;
        }
        void Status(ShCtx c)
        {
            var s = snap; Func<double, bool, string> ms = (v, asked) => double.IsNaN(v) ? (asked ? "no answer" : "not measured yet") : v.ToString("0", CultureInfo.InvariantCulture) + " ms"; bool dnsNo; lock (M.L) dnsNo = M.DnsFailedLast;
            OL(c, s.Headline, s.Shown == 2 ? ShRed : s.Shown == 1 ? ShAmber : s.Shown == 0 ? ShGreen : ShDim);   /* 17 Dec: grey while checking */
            O(c, "router   ", ShBlue); OL(c, ms(M.GwPing.Avg(6), M.GwPing.Values(1).Length > 0)); O(c, "internet ", ShBlue); OL(c, ms(M.NetPing.Avg(6), M.NetPing.Values(1).Length > 0)); O(c, "names    ", ShBlue); OL(c, ms(M.NamesMs(6), dnsNo || M.Dns.Values(1).Length > 0));
            O(c, "this PC  ", ShBlue); OL(c, "CPU " + (double.IsNaN(s.Cpu) ? "?" : s.Cpu.ToString("0", CultureInfo.InvariantCulture) + "%") + " · memory " + (double.IsNaN(s.Mem) ? "?" : s.Mem.ToString("0", CultureInfo.InvariantCulture) + "%"));
            O(c, "traffic  ", ShBlue); OL(c, Draw.Pair(M.Down.Last, M.Up.Last));
            if (Cfg.GetAutoStart != null) { bool on = Cfg.GetAutoStart(); O(c, "restart  ", ShBlue); OL(c, on ? "starts with Windows" : "doesn't start with Windows" + (AppCtx.AutoStartOwner != "" ? " - " + AppCtx.AutoStartOwner : ""), on ? ShFg : ShAmber); }
        }
        void Debug(ShCtx c)
        {
            string ad, kind, ip, gw, gw6, dns, ssid, bssid, chan, link, vpn, ifid; int sig; bool vpnUp;
            lock (M.L) { ad = M.Adapter; kind = M.AdapterKind; ip = M.LocalIp; gw = M.Gateway; gw6 = M.Gateway6; dns = M.DnsServer; ssid = M.Ssid; bssid = M.Bssid; chan = M.WifiChannel; link = M.LinkSpeed; vpnUp = M.VpnUp; vpn = M.VpnName; ifid = M.IfaceId; sig = M.WifiSignal; }
            OL(c, "RAW VALUES - on this PC only", ShBlue);
            Action<string, string> kv = (k, v) => { O(c, "  " + k.PadRight(14), ShCyan); OL(c, string.IsNullOrEmpty(v) ? "-" : v, ShFg); };
            kv("adapter", ad + " (" + kind + ")"); kv("interface id", ifid); kv("IPv4", ip); kv("gateway", gw); kv("gateway (v6)", gw6); kv("DNS", dns); kv("Wi-Fi", ssid == "" ? "(name hidden or not Wi-Fi)" : ssid); kv("BSSID", bssid); kv("signal", sig >= 0 ? sig + "%" : ""); kv("channel", chan); kv("link", link); kv("VPN", vpnUp ? "up · " + vpn : "off");
            kv("version", Program.Version); kv("data folder", Program.DataDir);
            using (var me = System.Diagnostics.Process.GetCurrentProcess()) { kv("memory", (me.PrivateMemorySize64 / 1048576) + " MB private · " + me.Threads.Count + " threads · " + me.HandleCount + " handles"); kv("running for", (DateTime.Now - me.StartTime).ToString(@"d\.hh\:mm\:ss", CultureInfo.InvariantCulture)); }
        }
        void Log(string nIn, ShCtx c)
        {
            int n; if (!int.TryParse(nIn, out n)) n = 20; n = Math.Max(1, Math.Min(2000, n));
            string p = Path.Combine(Program.WriteDir, "AdeeboMeter.log"); if (!File.Exists(p)) { OL(c, "no log yet", ShDim); return; }
            string[] lines; using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var sr = new StreamReader(fs)) lines = sr.ReadToEnd().Split('\n');
            foreach (var l in lines.Select(x => x.TrimEnd('\r')).Where(x => x != "").Skip(Math.Max(0, lines.Length - n - 1))) OL(c, l, l.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0 ? ShRed : ShDim);
        }

        // =====================================================================================================================
        // a tool: the Toolbox's own code, on this command's thread, its progress drawn live
        static readonly HashSet<string> ShExclusive = new HashSet<string> { "mtr", "speedtest", "diskspeed", "ramcheck", "gpucheck", "laptop", "board", "discover", "rlisten", "iperf" };
        static readonly object shExLock = new object();
        int RunTool(Tool t, List<string> args, ShCtx c)
        {
            NoLevel(); bool yesArg = args.Remove("--yes") | args.Remove("-y"), json = args.Remove("--json");
            if (t.Do == null)
            {
                if (c.Script || c.Job.Bg || !c.Out.Screen) { Err(c, t.Id + (t.Id == "mtu" ? " runs in the Toolbox" : " draws a picture") + " - not run inside a script or a pipe"); return 1; }
                if (t.Id == "mtu") { string target = args.FirstOrDefault() ?? ""; if (target == "") { Err(c, "usage: mtu <address>"); return 1; } OL(c, "mtu runs in the Toolbox (it draws the path as it goes) - started there for " + target, ShGreen); Ui(delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); OpenTool("mtu"); SyncNav(); if (!tbBusy) { if (tbBoxes.Count > 0 && tbBoxes[0] != null) tbBoxes[0].Box.Text = target; StartMtu(target); } }); return 0; }
                OL(c, t.Id + " draws its result as a picture - opening it in the Toolbox", ShAmber); string id0 = t.Id; Ui(delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); OpenTool(id0); SyncNav(); }); return 0;
            }
            bool needs = t.Inputs.Length > 0 && t.Inputs[0] != "" && t.Inputs[0].IndexOf("optional", StringComparison.OrdinalIgnoreCase) < 0 && t.Inputs[0].IndexOf("empty", StringComparison.OrdinalIgnoreCase) < 0;
            if (needs && args.Count == 0) { Err(c, "usage: " + t.Id + " " + string.Join(" ", t.Inputs.Where(h => h != "").Select(h => "<" + BoxLabel(h).ToLowerInvariant().Replace(' ', '-') + ">"))); var ex0 = Examples.Get(t.Id); if (ex0 != null && ex0.In.Any(z => z != "")) OL(json ? c.To(new ShOut { Cap = new StringBuilder(), Job = c.Job }) : c, "e.g.   " + t.Id + " " + string.Join(" ", ex0.In.Select(z => z == "" ? "-" : z.Contains(" ") ? "\"" + z + "\"" : z)), ShDim); return 2; }
            if (args.Count > 0 && t.Inputs.All(h => h == "")) OL(c, t.Id + " takes no input - this is about this PC", ShAmber);   /* 26 Dec: "overlap 10.0.0.0/8 11.0.0.0/8" answered about something else */
            // test traffic: you say it's your network - asked here, or once for a whole script (source x.sh --yes)
            bool gate = LabGate.Contains(t.Id) || SenderGate.Contains(t.Id) || t.Id == "sweep", yes = !gate || c.Yes || (yesArg && !c.Script);
            if (gate && !yes)
            {
                if (c.Script || c.Job.Bg) { Err(c, t.Id + ": sends test traffic - skipped (run the script with --yes to confirm it's your network)"); return 1; }
                string ans = ShAsk(t.Id + " sends test traffic to " + (args.FirstOrDefault() ?? "the target") + ". Is this your own network, or one you may test? [y/N] ", false);
                if (ans == null || !ans.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { OL(c, "not sent", ShDim); return 1; }
                yes = true;
            }
            var a = new string[Math.Max(4, t.Inputs.Length)];
            for (int i = 0; i < a.Length; i++) a[i] = i < args.Count && args[i] != "-" ? args[i] : "";
            if (t.Inputs.Length > 0 && args.Count > t.Inputs.Length) a[t.Inputs.Length - 1] = string.Join(" ", args.Skip(t.Inputs.Length - 1));
            for (int i = 0; i < a.Length; i++)   /* a file you name from here: found from the folder you're in */
            {
                if (string.IsNullOrEmpty(a[i]) || a[i].Contains("://") || (i < t.Inputs.Length && SecretInput(t.Inputs[i]))) continue;
                if (a[i].Contains("/") || a[i].StartsWith("~", StringComparison.Ordinal) || Regex.IsMatch(a[i], @"\.[A-Za-z0-9]{1,6}$")) { string r = Real(Abs(a[i])); if (r != null && LocalPathExists(r)) a[i] = r; }
            }
            if (!UrlTools.Contains(t.Id)) for (int i = 0; i < t.Inputs.Length; i++) if (!SecretInput(t.Inputs[i]) && !PayloadBox(t.Id, i) && t.Inputs[i].IndexOf("DoH", StringComparison.Ordinal) < 0 && t.Inputs[i].IndexOf("https://", StringComparison.Ordinal) < 0 && !LocalPathExists(a[i])) a[i] = Toolkit.UrlToTarget(a[i] ?? "", t.Inputs[i].IndexOf(":port", StringComparison.OrdinalIgnoreCase) >= 0);
            if (t.Id == "sweep" || LabGate.Contains(t.Id)) a[3] = yes ? "yes" : "";
            string sender = SenderGate.Contains(t.Id) ? (yes ? "yes" : "") : null;
            bool exclusive = ShExclusive.Contains(t.Id); if (exclusive) System.Threading.Monitor.Enter(shExLock);
            try
            {
                var run = new Toolkit.Run(); lock (c.Job.Runs) c.Job.Runs.Add(run);
                List<string[]> res = null; Exception err = null; bool done = false; var sw = System.Diagnostics.Stopwatch.StartNew();
                var th = new Thread(() =>
                {
                    try { if (sender != null) { var g0 = new List<string[]>(); res = Lab.Allowed(M, sender, g0) ? g0.Concat(t.Do(a, run) ?? new List<string[]>()).ToList() : g0; } else res = t.Do(a, run) ?? new List<string[]>(); if (!run.Stop) RememberTool(t, a.ToArray(), res); }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; err = e; }
                    done = true;
                }) { IsBackground = true, Name = "shell tool " + t.Id };
                th.Start();
                bool live = c.Out.Screen && !c.Job.Bg; int shown = 0; string[] spin = { "⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏" }; int sp = 0;
                while (!done)
                {
                    Thread.Sleep(120);
                    if (c.Job.Cancel && !run.Stop) run.Stop = true;
                    if (c.Job.Cancel && (DateTime.UtcNow - c.Job.CancelAt).TotalSeconds > 15) { Err(c, t.Id + ": didn't stop in 15 s - let go of it"); return 130; }
                    if (!live) continue;
                    // the samples so far, as lines (ping and friends), and the live table (mtr), then a status line
                    var ser = run.Copy(); var rows = new List<List<TermView.Seg>>();
                    if (t.Id != "mtr" && ser.Count > shown) { var add = ser.Skip(shown).ToList(); int k0 = shown; shown = ser.Count; Ui(delegate { term.EndLive(); foreach (var v in add) term.Write("  #" + (++k0).ToString(CultureInfo.InvariantCulture).PadRight(5) + (double.IsNaN(v) ? "no answer" : v.ToString("0.#", CultureInfo.InvariantCulture) + " " + (run.SeriesUnit == "" ? "" : run.SeriesUnit)) + "\n", double.IsNaN(v) ? ShRed : ShDim); }); }
                    if (t.Id == "mtr" && mtrHops != null) rows.AddRange(MtrRows(mtrHops));
                    rows.Add(new List<TermView.Seg> { new TermView.Seg(spin[sp++ % spin.Length] + " ", ShCyan), new TermView.Seg(t.Id + "  ", ShFg), new TermView.Seg((string.IsNullOrEmpty(run.Status) ? "working" : run.Status) + "  " + sw.Elapsed.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s · Ctrl+C stops", ShDim) });
                    Ui(delegate { term.Live(rows); });
                }
                if (live) Ui(delegate { term.EndLive(); });
                if (err != null) { Err(c, t.Id + ": couldn't finish - " + Draw.Trunc(err.Message, 140)); Program.Log("shell tool " + t.Id + ": " + err); return 3; }
                if (AgentInput.Measured(res)) ToolLevel(t, res, -1);   /* 21 Dec: $LEVEL (0 fine, 1 worth a look, 2 problem) for the next line - a flow's If reads it */
                if (t.Id == "mtr" && mtrHops != null && c.Out.Screen) foreach (var r in MtrRows(mtrHops)) { foreach (var sg in r) O(c, sg.T, sg.C); O(c, "\n", ShFg); }
                if (json)
                {
                    var known = res.Where(o => o != null && o.Length > 2 && (o[0] == "0" || o[0] == "1" || o[0] == "2") && !IsSecretRow(o)).Select(o => (double)(o[0][0] - '0')).ToList(); Func<string[], int, string> cell = (o, i) => o.Length > i ? ShareCell(o[i] ?? "") : "";
                    OL(c, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "check", t.Id }, { "title", t.Title }, { "measured_at", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) }, { "level", known.Count > 0 && AgentInput.Measured(res) ? (object)known.Max() : null }, { "measured", AgentInput.Measured(res) }, { "stopped", run.Stop },
                        { "rows", res.Where(o => o != null && o.Length > 0 && !IsSecretRow(o)).Select(o => (object)new Dictionary<string, object> { { "level", o[0] }, { "name", cell(o, 1) }, { "value", cell(o, 2) }, { "advice", cell(o, 3) }, { "evidence", o.Length > 4 ? o[4] : "" } }).ToList() } }));
                }
                else PrintRows(res, c);
                var sb = new StringBuilder(); foreach (var o in res.Where(x => x != null && x.Length > 2 && !IsSecretRow(x))) sb.AppendLine((o[0] == "2" ? "[!!] " : o[0] == "1" ? "[!]  " : o[0] == "0" ? "[ok] " : "     ") + (o[1] == "" ? "" : ShareCell(o[1]) + ": ") + ShareCell(o[2]));
                if (!run.Stop) shLast = sb.ToString();   /* 19 Dec (T173-2): a stopped run's part isn't kept as "the last answer" */
                if (c.Out.Screen && !c.Job.Bg) OL(c, (run.Stop ? "stopped" : "done") + " in " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s", ShDim);
                return run.Stop && c.Job.Cancel ? 130 : !AgentInput.Measured(res) ? 3 : res.Any(o => o != null && o.Length > 0 && o[0] == "2") ? 1 : 0;
            }
            finally { if (exclusive) System.Threading.Monitor.Exit(shExLock); }
        }
        // a hop's loss counts only when it carries on to the end (PathTools.LossStart); the last one counts by itself. A router in the middle that answers few pings is normal
        internal static bool HopLoses(List<PathTools.Hop> hops, int i)
        {
            var h = hops[i]; double loss = h.Sent > 0 ? 100.0 * h.Lost / h.Sent : 0; int from = PathTools.LossStart(hops);
            return from >= 0 ? i >= from && loss >= 3 : i == hops.Count - 1 && h.Lost > 1 && loss >= 5;
        }
        List<List<TermView.Seg>> MtrRows(List<PathTools.Hop> hops)
        {
            var r = new List<List<TermView.Seg>> { new List<TermView.Seg> { new TermView.Seg("hop  router                                  loss  sent   avg  best worst jitter", ShBlue) } };
            hops = hops.ToList(); int hi = 0;
            foreach (var hp in hops)
            {
                double loss = hp.Sent > 0 ? 100.0 * hp.Lost / hp.Sent : 0, avg = hp.Sent - hp.Lost > 0 ? hp.Sum / (hp.Sent - hp.Lost) : double.NaN;
                r.Add(new List<TermView.Seg> { new TermView.Seg(hp.N.ToString(CultureInfo.InvariantCulture).PadRight(5) + (hp.Ip == "" ? "*" : hp.Ip).PadRight(40) + (loss.ToString("0", CultureInfo.InvariantCulture) + "%").PadLeft(5) + hp.Sent.ToString(CultureInfo.InvariantCulture).PadLeft(6) + PathTools.F(avg).PadLeft(6) + PathTools.F(hp.Best).PadLeft(6) + PathTools.F(hp.Worst).PadLeft(6) + PathTools.F(hp.Jit).PadLeft(7), HopLoses(hops, hi++) ? ShAmber : ShFg) });
            }
            return r;
        }
        void PrintRows(List<string[]> rows, ShCtx c)
        {
            foreach (var o0 in rows.Where(x => x != null && x.Length > 0 && !IsSecretRow(x)))
            {
                var o = o0.Length >= 3 ? o0 : new[] { o0[0], o0.Length > 1 ? o0[1] : "", "" };
                if (!c.Out.Screen) { OL(c, (o[0] == "2" ? "[!!] " : o[0] == "1" ? "[!]  " : o[0] == "0" ? "[ok] " : o[0] == "-1" ? "" : "     ") + (o[1] == "" ? "" : ShareCell(o[1]) + (o[0] == "-1" ? (o[2] != "" ? "  ·  " : "") : ": ")) + ShareCell(o[2])); continue; }   /* a heading and its note: "HOP BY HOP  ·  loss at one hop..." (they ran together in a pipe or a file) */
                if (o[0] == "6" || o[0] == "7" || o[0] == "8") { OL(c, (o[0] == "7" ? "! " : "  ") + ShareCell(o[2]), o[0] == "7" ? ShAmber : ShFg); continue; }
                if (o[0] == "-1") { OL(c, ""); OL(c, ShareCell(o[1]).ToUpperInvariant() + (o[2] != "" ? "  " + ShareCell(o[2]) : ""), ShBlue); continue; }
                Color col = o[0] == "2" ? ShRed : o[0] == "1" ? ShAmber : o[0] == "0" ? ShGreen : ShDim;
                O(c, o[0] == "2" ? "[!!] " : o[0] == "1" ? "[!]  " : o[0] == "0" ? "[ok] " : "     ", col);
                O(c, ShareCell(o[1]), ShFg); O(c, ": ", ShDim); OL(c, ShareCell(o[2]), o[0] == "2" ? ShRed : o[0] == "1" ? ShAmber : ShFg);
                if (o.Length > 3 && o[3] != "") OL(c, "      " + ShareCell(o[3]), ShDim);
            }
        }

        // ---------- scripts, parallel, every tool
        // Carry-over C1: --yes counts only when you type it yourself - a script can't give itself (or another script, alltools or
        // parallel) consent to send test traffic. Typed:  ./x.sh --yes · alltools --yes · parallel --yes ...
        bool YesTyped(List<string> args, ShCtx c, string what)
        {
            bool asked = args.Remove("--yes");
            if (asked && c.Script) { Err(c, what + ": --yes only counts when you type it at the prompt - inside a script the test-traffic tools are skipped"); return false; }
            return asked;
        }
        int Source(string file, List<string> args, ShCtx c) { return Source(file, args, c, false); }
        // sourced: "source x.sh" / ". x.sh" (its exit ends the caller too); "./x.sh", "sh x.sh": a script of its own
        int Source(string file, List<string> args, ShCtx c, bool sourced)
        {
            bool yes = YesTyped(args, c, "source " + file);
            string r = Real(Abs(file)); if (r == null || !File.Exists(r)) { Err(c, "source: " + file + ": no such file"); return 1; }
            if (new FileInfo(r).Length > 512 * 1024) { Err(c, "source: " + file + " is over 512 KB - that's not a script"); return 1; }
            string text; try { text = File.ReadAllText(r); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, file + ": " + e.Message); return 1; }
            if (Env.Depth >= 8) { Err(c, "source: scripts nested 8 deep - stopped (does a script run itself?)"); return 1; }
            Env.Depth++;
            try { return ShRunText(text, new ShCtx { Job = c.Job, Out = c.Out, In = c.In, Args = args, Yes = c.Yes || yes, Script = true }, file + ": ", sourced); }
            finally { Env.Depth--; }
        }
        // a word as the shell reads it back: 'it''s' quoting, so an item with a quote or a $ stays one plain word (#59)
        static string ShQuote(string s) { return "'" + (s ?? "").Replace("'", "'\\''") + "'"; }
        int Parallel(List<string> args, ShCtx c)
        {
            bool yes = YesTyped(args, c, "parallel"); int jobs = 4;
            for (int k = 0; k < args.Count; k++)
            {
                if (args[k] == ":::") break;
                if (args[k] == "-j") { int v; if (k + 1 >= args.Count || !int.TryParse(args[k + 1], out v)) { Err(c, "parallel: -j needs a number (-j 5)"); return 2; } jobs = v; args.RemoveRange(k, 2); k--; continue; }
                if (Regex.IsMatch(args[k], @"^-j\d+$")) { jobs = int.Parse(args[k].Substring(2), CultureInfo.InvariantCulture); args.RemoveAt(k); k--; continue; }
                if (args[k].StartsWith("-", StringComparison.Ordinal) && k == 0) { Err(c, "parallel: " + args[k] + ": not an option this parallel knows (-j N, --yes)"); return 2; }
                break;
            }
            jobs = Math.Max(1, Math.Min(16, jobs));
            int sep = args.IndexOf(":::"); var cmd = sep >= 0 ? args.Take(sep).ToList() : args; var items = sep >= 0 ? args.Skip(sep + 1).ToList() : SplitLines(c.Stdin ?? "").Where(z => z.Trim() != "").Select(z => z.Trim()).ToList();
            if (cmd.Count == 0 || items.Count == 0) { Err(c, "usage: parallel [-j N] [--yes] command {} ::: item item ...   (or: cat list.txt | parallel ping {} 4)"); return 2; }
            if (items.Count > 500) { Err(c, "parallel: " + items.Count + " items - 500 at most"); return 2; }
            if (!cmd.Any(z => z.Contains("{}"))) cmd.Add("{}");
            var sem = new SemaphoreSlim(jobs); int doneN = 0, worst = 0, running = 0; var threads = new List<Thread>(); var outLock = new object(); bool letGo = false;
            var sw = System.Diagnostics.Stopwatch.StartNew(); var env = Env.Clone(); bool ok = c.Yes || yes; var cargs = c.Args;
            foreach (var it in items)
            {
                if (c.Job.Cancel) break;
                bool got = false; while (!(got = sem.Wait(200)) && !c.Job.Cancel) { }   /* hunters17 low: Ctrl+C is heard while every slot is busy - a plain Wait() sat there until a job ended */
                if (c.Job.Cancel) { if (got) sem.Release(); break; }
                var words = cmd.Select(w => w.Replace("{}", it)).ToList();
                string line = string.Join(" ", words.Select(ShQuote)), shown = string.Join(" ", words.Select(w => w.Contains(" ") ? "\"" + w + "\"" : w));
                Interlocked.Increment(ref running);
                var th = new Thread(() =>
                {
                    tEnv = env.Clone(); var cap = new ShOut { Cap = new StringBuilder(), Job = c.Job }; cap.ErrCap = cap.Cap; int ex = 0;   /* each item's errors stay with its own output */
                    try { ex = ShRunText(line, new ShCtx { Job = c.Job, Out = cap, Args = cargs, Yes = ok, Script = true }); }
                    catch (OutOfMemoryException) { GC.Collect(); lock (cap.Cap) cap.Cap.Append("ran out of memory - stopped\n"); ex = 2; }
                    catch (Exception e) { lock (cap.Cap) cap.Cap.Append("error: " + e.Message + "\n"); ex = 2; }
                    finally { Interlocked.Decrement(ref running); sem.Release(); }
                    lock (outLock) { if (letGo) return; doneN++; worst = Math.Max(worst, ex);   /* QA 29 Nov: a job still going after the 15 s give-up writes nothing into the next command */ try { if (c.Out.Screen) OL(c, "── " + ShMasked(shown) + (ex == 0 ? "" : "   (exit " + ex + ")"), ex == 0 ? ShCyan : ShAmber); else if (ex != 0) ErrRaw(c, "parallel: " + shown + " (exit " + ex + ")\n", ShAmber); O(c, cap.Cap.ToString(), ShFg); } catch (ShTooBig) { } }   /* 1.1.6 PC test: into a pipe or a file, only the jobs' own output - like GNU parallel */
                }) { IsBackground = true, Name = "parallel" };
                threads.Add(th); th.Start();
                if (c.Out.Screen && !c.Job.Bg) Ui(delegate { term.Live(new List<List<TermView.Seg>> { new List<TermView.Seg> { new TermView.Seg("parallel  ", ShCyan), new TermView.Seg(doneN + " / " + items.Count + " done · " + running + " running · " + sw.Elapsed.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s", ShDim) } }); });
            }
            while (threads.Any(z => z.IsAlive))
            {
                Thread.Sleep(200);
                if (c.Out.Screen && !c.Job.Bg) Ui(delegate { term.Live(new List<List<TermView.Seg>> { new List<TermView.Seg> { new TermView.Seg("parallel  ", ShCyan), new TermView.Seg(doneN + " / " + items.Count + " done · " + running + " running · " + sw.Elapsed.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s · Ctrl+C stops", ShDim) } }); });
                if (c.Job.Cancel && (DateTime.UtcNow - c.Job.CancelAt).TotalSeconds > 15) { lock (outLock) letGo = true; break; }
            }
            if (c.Out.Screen && !c.Job.Bg) Ui(delegate { term.EndLive(); });
            ErrRaw(c, "parallel: " + doneN + " of " + items.Count + " done in " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" + (worst > 0 ? " · some failed" : "") + "\n", worst > 0 ? ShAmber : ShGreen);
            return c.Job.Cancel ? 130 : worst;
        }
        // left out of alltools: they need you there (keys, files, screens), act on your phone, write something you keep, or cost a lot
        static readonly HashSet<string> ShSkip = new HashSet<string> { "newkey", "csrmake", "selfsigned", "encrypt", "decrypt", "recipients", "friend", "screentest", "keytest", "soundtest", "remote", "radiuslab", "wol", "keys", "mtu", "speedtest", "beforeafter" };
        int AllTools(bool asked, ShCtx c)
        {
            bool yes = asked && !c.Script; if (asked && c.Script) Err(c, "alltools: --yes only counts when you type it at the prompt - the test-traffic tools are left out");   /* C1 */
            string gw; lock (M.L) gw = M.Gateway ?? "";
            int ran = 0, failed = 0, skipped = 0, pictures = 0; var log = new StringBuilder(); var cap = new ShOut { Cap = log, Job = c.Job, Tee = c.Out.Screen && !c.Job.Bg }; cap.ErrCap = log;
            // 1.1.6 test day: it showed only "── mtr ..." and then nothing for minutes - now every tool's output streams as it comes,
            // with [n/N] and the time it took; while a tool is quiet the passing status line says which one and for how long
            Func<Tool, bool> runs = t => !(ShSkip.Contains(t.Id) || t.Group == "REMOTE") && (yes || !(LabGate.Contains(t.Id) || SenderGate.Contains(t.Id) || t.Id == "sweep")) && t.Do != null;
            int total = shTools.Count(runs), n = 0; var all0 = DateTime.UtcNow;
            OL(c, "alltools: " + total + " tools to run, one after another - each one's output shows below as it comes. Ctrl+C stops.", ShGreen);
            foreach (var t in shTools)
            {
                if (c.Job.Cancel) break;
                if (ShSkip.Contains(t.Id) || t.Group == "REMOTE") { skipped++; continue; }
                bool gate = LabGate.Contains(t.Id) || SenderGate.Contains(t.Id) || t.Id == "sweep"; if (gate && !yes) { skipped++; continue; }
                if (t.Do == null) { pictures++; continue; }
                n++;
                var ex = Examples.Get(t.Id); var inp = ex != null ? ex.In : new string[0];
                if (t.Id == "diskspeed") inp = inp.Select(v => string.Equals(v, "yes", StringComparison.OrdinalIgnoreCase) ? "" : v).ToArray();
                var words = inp.Select(v => Regex.Replace(v ?? "", @"\b(192\.0\.2|198\.51\.100|203\.0\.113)\.\d{1,3}\b", gw == "" ? "$0" : gw)).Select(v => v == "" ? "-" : v).ToList();
                string head = "── [" + n + "/" + total + "] " + t.Id + " " + string.Join(" ", words) + "  ·  " + L.T(t.Title);
                OL(c, head, ShCyan); log.AppendLine(head);
                var t0 = DateTime.UtcNow; cap.LastTee = t0.Ticks; string tid = t.Id;
                if (c.Job == shFg) { shNow = "alltools [" + n + "/" + total + "] " + tid + " " + string.Join(" ", words); shNowAt = t0; }   /* the passing status line names the tool while it is quiet */
                // QA 29 Nov: each tool writes into its own buffer, held to the usual 16 MB, and is added to the transcript while it fits - a
                // full transcript never stops the run or loses the file
                { var tcap = new ShOut { Cap = new StringBuilder(), Job = c.Job, Tee = cap.Tee }; tcap.ErrCap = tcap.Cap; int r;
                  try { r = RunTool(t, words, new ShCtx { Job = c.Job, Out = tcap, Yes = yes, Script = true }); } catch (ShTooBig e) { r = 2; Err(c, tid + ": " + e.Message); tcap.Cap.AppendLine(tid + ": " + e.Message); }
                  if (log.Length + tcap.Cap.Length < ShMaxCap) log.Append(tcap.Cap); else log.AppendLine("   (its output is left out of this transcript - the transcript is full)");
                  ran++; bool broke = r == 2 || tcap.Cap.ToString().StartsWith(tid + ": couldn't finish - ", StringComparison.Ordinal); if (broke) failed++;
                  string done = (r == 0 ? "   ok" : r == 1 ? "   ok (found problems)" : broke ? "   FAILED" : r == 3 ? "   nothing measured" : "   stopped") + "  ·  " + (DateTime.UtcNow - t0).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s  ·  " + n + " of " + total + " done, " + (int)(DateTime.UtcNow - all0).TotalMinutes + " min so far";
                  OL(c, done, broke ? ShRed : ShDim); log.AppendLine(done); }
            }
            string tail = (c.Job.Cancel ? "== STOPPED " : "== DONE ") + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " · " + ran + " run · " + failed + " failed · " + skipped + " left out" + (yes ? "" : " (test-traffic tools need --yes, typed at the prompt)") + " · " + pictures + " pictures (Toolbox only)";
            log.AppendLine(tail); OL(c, tail, failed > 0 || c.Job.Cancel ? ShAmber : ShGreen);
            string f = Path.Combine(Program.DataDir, "alltools.out.txt"), fp = Path.Combine(Program.DataDir, "alltools.out.previous.txt"); try { if (!InData(f) || !InData(fp)) throw new IOException("the transcript would be written outside AdeeboMeter's folder - not written");   /* hunters17: like every Terminal write, only inside /data (a link planted there can't carry it out) */ if (File.Exists(f)) File.Copy(f, fp, true);   /* hunters11 shell L-18: the run before is kept */ File.WriteAllText(f, log.ToString()); OL(c, "transcript: " + f, ShDim); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, "alltools: " + e.Message); }
            return failed > 0 ? 1 : 0;
        }

        // the self-test's way in: a line run to the end, its text back (no screen, no questions). interactive: as if typed at the
        // prompt (Script = false) - for the --yes checks
        // lines entered while a command runs (22 Dec): what the screen shows once all of them ran
        internal string TestTypeAhead(string[] lines, bool ctrlC)
        {
            if (shTools == null) shTools = Tools2(); if (term == null) BuildShellPage();
            var first = new ShJob { Cmd = "first" }; shFg = first; foreach (var l in lines) { term.Input = l; ShEnter(); if (term.Input != "") return "left in the input: " + term.Input; }
            first.Cancel = ctrlC; ShFinishFg(first, 0); var until = DateTime.UtcNow.AddSeconds(20); while ((shFg != null || shQueue.Count > 0) && DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(5); }
            Application.DoEvents(); return term.AllText();
        }
        internal string TestShell(string text, out int exit) { return TestShell(text, out exit, false); }
        internal string TestShell(string text, out int exit, bool interactive)
        {
            if (shTools == null) shTools = Tools2();
            var job = new ShJob(); var o = new ShOut { Cap = new StringBuilder(), Job = job };
            exit = ShRunText(text, new ShCtx { Job = job, Out = o, Script = !interactive, Stdin = interactive ? "" : null }); return o.Cap.ToString().Replace("\r", "");
        }
        // the same line, run as a flow that started by itself (nothing may change); blocked: what the look before it starts says
        internal string TestFlowBlocked(string text) { if (shTools == null) shTools = Tools2(); return FlowBlocked(FlowFlat(FlowParse(text))); }
        internal string TestUnattended(string text, out int exit, out string blocked)
        {
            if (shTools == null) shTools = Tools2(); blocked = FlowBlocked(FlowFlat(FlowParse(text)));
            var job = new ShJob { Unattended = true, Bg = true }; var o = new ShOut { Cap = new StringBuilder(), Job = job }; o.ErrCap = o.Cap;
            exit = ShRunText(text, new ShCtx { Job = job, Out = o, Script = true }); return o.Cap.ToString().Replace("\r", "");
        }
        // masking: a line that hides a tool with a secret box behind ; and NAME=value and time - the secret mustn't show (C2)
        internal bool TestMaskHides()
        {
            if (shTools == null) shTools = Tools2();
            foreach (var t in shTools)
            {
                int box = Array.FindIndex(t.Inputs, SecretInput); if (box < 0) continue;
                var w = new List<string>(); for (int i = 0; i <= box; i++) w.Add(i == box ? "S3CRETzz" : "v" + i);
                string line = "echo hi; X=1 time " + t.Id + " " + string.Join(" ", w) + " && echo \"$(" + t.Id + " " + string.Join(" ", w) + ")\"";
                return !ShMasked(line).Contains("S3CRETzz");
            }
            return true;
        }
        // an editor save puts the file back exactly: BOM, CRLF, tabs, no final newline (#18)
        internal bool TestShapeRoundTrip(string path)
        {
            var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("a\tb\r\nc é\r\nlast")).ToArray(); File.WriteAllBytes(path, bytes);
            var sh = new TextShape(); string t = ReadShaped(path, sh); var ed = new TermEditor(false, path, "x", t);
            WriteShaped(path, ed.Body, sh); return File.ReadAllBytes(path).SequenceEqual(bytes);
        }
        internal void TestShellReset() { shMain.Cwd = shMain.Prev = "/home"; shMain.LastExit = 0; shMain.Depth = 0; lock (shMain.Vars) { shMain.Vars.Clear(); shMain.Arrs.Clear(); shMain.Funcs.Clear(); shMain.RO.Clear(); } }

        // iperf3 the way you'd type it on Linux (Adeeb, 22 Nov: "why can't I do iperf3 from the cli"): -c host, -p port, -R, --bidir,
        // -t, -P, -u, -b, -l, -w, -S, -O, -M, -4, -6 - turned into the iperf tool's boxes. AdeeboMeter's own iperf3 client runs it;
        // it is only ever the client, so -s says where the server goes instead.
        int Iperf3(List<string> a, ShCtx c)
        {
            if (a.Count == 0 || a.Contains("-h") || a.Contains("--help")) { OL(c, "usage: iperf3 -c <server> [-p port] [-R | --bidir] [-t secs] [-P streams] [-u -b 50M] [-l len] [-w win] [-S tos] [-O secs] [-M mss] [-4|-6]", ShFg); OL(c, "AdeeboMeter is the client only - on the other machine run:  iperf3 -s", ShDim); return a.Count == 0 ? 2 : 0; }
            if (a.Contains("-s") || a.Contains("--server")) { Err(c, "iperf3: AdeeboMeter is only the client - it never listens. Run  iperf3 -s  on the other machine, then  iperf3 -c <its address>  here."); return 2; }
            string host = null, port = null, dir = "upload", secs = ""; var adv = new List<string>(); var keep = new List<string>();
            for (int i = 0; i < a.Count; i++)
            {
                string w = a[i]; Func<string> val = () => i + 1 < a.Count ? a[++i] : "";
                switch (w)
                {
                    case "-c": case "--client": host = val(); break;
                    case "-p": case "--port": port = val(); break;
                    case "-R": case "--reverse": dir = "download"; break;
                    case "--bidir": case "--both": dir = "both"; break;
                    case "-t": case "--time": secs = val(); break;
                    case "--yes": case "-y": keep.Add(w); break;
                    case "-P": case "-b": case "-l": case "-w": case "-S": case "-O": case "-M": case "--parallel": case "--bitrate": case "--length": case "--window": case "--tos": case "--omit": case "--set-mss": adv.Add(w); adv.Add(val()); break;
                    default:
                        if (w.StartsWith("-t", StringComparison.Ordinal) && w.Length > 2 && char.IsDigit(w[2])) { secs = w.Substring(2); break; }
                        if (!w.StartsWith("-", StringComparison.Ordinal) && host == null) { host = w; break; }   /* iperf3 10.0.0.5 works too */
                        adv.Add(w); break;   /* -u -4 -6 and anything else: the tool says what it didn't understand */
                }
            }
            if (string.IsNullOrEmpty(host)) { Err(c, "iperf3: which server? -c <address>   (on that machine: iperf3 -s)"); return 2; }
            if (!string.IsNullOrEmpty(port)) { if (Regex.IsMatch(host, @"^[^:]+:[0-9]+$")) host = host.Substring(0, host.LastIndexOf(':'));   /* hunters11 shell L-16: -p wins over a host:port */ host = host.Contains(":") && !host.StartsWith("[", StringComparison.Ordinal) ? "[" + host + "]:" + port : host + ":" + port; }
            var t = shTools.FirstOrDefault(x => x.Id == "iperf"); if (t == null) { Err(c, "iperf3: the iperf tool isn't in this build"); return 2; }
            var args = new List<string> { host, dir, secs == "" ? "-" : secs, adv.Count == 0 ? "-" : string.Join(" ", adv) }; args.AddRange(keep);
            O(c, "iperf3 → " + host + " · " + dir + (secs != "" ? " · " + secs + " s" : "") + (adv.Count > 0 ? " · " + string.Join(" ", adv) : "") + "\n", ShDim);
            return RunTool(t, args, c);
        }

        // ---------- nano / vim: our own editor on the shell's screen (TermEditor); the command waits until you leave it.
        // Shell scrutiny #18/#47: a file comes back the way it was - its encoding (UTF-8 with or without BOM, UTF-16, or the
        // Windows code page), its line endings and its last newline - and is written to a side file first, then swapped in, so a
        // failed save never leaves half a file. #93: a file with a line too long to edit here is refused, not frozen on.
        sealed class TextShape { public Encoding Enc = new UTF8Encoding(false); public bool Bom, Crlf, FinalNewline = true; }
        const long ShMaxFile = 32L << 20;   /* hunters17: nano, sed -i and friends work on files up to 32 MB - bigger ones are refused, not read whole */
        static string ReadShaped(string path, TextShape sh)
        {
            var fi = new FileInfo(path); if (fi.Exists && fi.Length > ShMaxFile) throw new IOException(fi.Name + " is over 32 MB - too big to edit here");
            var b = File.ReadAllBytes(path);
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { sh.Enc = new UTF8Encoding(true); sh.Bom = true; return Shape(sh, new UTF8Encoding(false).GetString(b, 3, b.Length - 3)); }
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { sh.Enc = new UnicodeEncoding(false, true); sh.Bom = true; return Shape(sh, Encoding.Unicode.GetString(b, 2, b.Length - 2)); }
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) { sh.Enc = new UnicodeEncoding(true, true); sh.Bom = true; return Shape(sh, Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2)); }
            try { return Shape(sh, new UTF8Encoding(false, true).GetString(b)); }
            catch (DecoderFallbackException) { sh.Enc = Encoding.Default; return Shape(sh, Encoding.Default.GetString(b)); }   /* ANSI / Windows-1252: its high letters kept */
        }
        static string Shape(TextShape sh, string t)
        {
            int crlf = 0, lf = 0; for (int i = 0; i < t.Length; i++) if (t[i] == '\n') { if (i > 0 && t[i - 1] == '\r') crlf++; else lf++; }
            sh.Crlf = crlf > 0 && crlf >= lf; sh.FinalNewline = t.Length == 0 || t.EndsWith("\n", StringComparison.Ordinal);
            return t;
        }
        static void WriteShaped(string path, string body, TextShape sh)
        {
            if (!sh.FinalNewline && body.EndsWith("\n", StringComparison.Ordinal)) body = body.Substring(0, body.Length - 1);
            if (sh.Crlf) body = body.Replace("\n", "\r\n");
            var pre = sh.Bom ? sh.Enc.GetPreamble() : new byte[0]; var data = sh.Enc.GetBytes(body);
            string tmp = path + ".adeeboshell-save";
            if (!InWritable(tmp)) throw new UnauthorizedAccessException(Path.GetFileName(tmp) + " (the save's own temporary file) is a link or a name that isn't allowed - nothing was written");   /* QA 29 Nov: a link planted under the temp name can't carry the save out of /data */
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { fs.Write(pre, 0, pre.Length); fs.Write(data, 0, data.Length); fs.Flush(true); }
            try { if (File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path); }
            catch (IOException) { File.Copy(tmp, path, true); File.Delete(tmp); }   /* a drive that can't swap files (FAT, some shares): copied over, the original was only touched once the copy was whole */
        }
        int Edit(bool vim, List<string> args, ShCtx c)
        {
            if (c.Script || c.Job.Bg || !c.Out.Screen) { Err(c, (vim ? "vim" : "nano") + ": needs you at the keyboard - not inside a script or a pipe"); return 1; }
            string arg = args.FirstOrDefault(z => !z.StartsWith("-", StringComparison.Ordinal) && !z.StartsWith("+", StringComparison.Ordinal)), real = null, text = null; var shape = new TextShape();
            if (arg != null)
            {
                real = Real(Abs(arg)); if (real == null) { Err(c, (vim ? "vim" : "nano") + ": " + arg + ": pages and tools aren't files - use a path under ~, /data or /mnt"); return 1; }
                if (Directory.Exists(real)) { Err(c, (vim ? "vim" : "nano") + ": " + arg + " is a folder"); return 1; }
                if (File.Exists(real))
                {
                    if (new FileInfo(real).Length > 5 * 1048576) { Err(c, arg + ": over 5 MB - too big to edit here"); return 1; }
                    try { text = ReadShaped(real, shape); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, arg + ": " + e.Message); return 1; }
                    if (!(shape.Enc is UnicodeEncoding) && text.Take(8000).Count(ch => ch == '\0') > 2) { Err(c, arg + ": a binary file - not editable as text"); return 1; }
                    int longest = 0, run = 0; foreach (char ch in text) { if (ch == '\n') { run = 0; continue; } if (++run > longest) longest = run; }
                    if (longest > 100000) { Err(c, arg + ": has a line of " + longest.ToString("N0", CultureInfo.CurrentCulture) + " characters (minified?) - too long to edit here; less can show it"); return 1; }
                }
            }
            var done = new ManualResetEvent(false); string title0 = null;
            var ed = new TermEditor(vim, real, arg, text);
            ed.Words = new HashSet<string>(ShCmds.Concat(shTools.Select(t => t.Id)), StringComparer.OrdinalIgnoreCase);
            ed.Save = (to, body) =>
            {
                string r = to == real ? real : Real(Abs(to)); if (r == null) return "not a folder on a disk"; if (!InWritable(r)) return "read-only - save it inside /data (AdeeboMeter's own folder); your PC's files are never changed here";
                try { string dir = Path.GetDirectoryName(r); if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) return "no folder " + dir; WriteShaped(r, body, shape); real = r; return null; }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw; return e.Message; }
            };
            ed.Closed = () => { term.Editor = null; if (title0 != null) term.Title = title0; term.Invalidate(); done.Set(); };
            Ui(delegate { term.EndLive(); title0 = term.Title; term.Title = (vim ? "vim" : "nano") + " — " + (arg ?? "new file") + "  ·  Terminal"; term.Editor = ed; term.Invalidate(); term.Focus(); });
            WaitHandle.WaitAny(new WaitHandle[] { done, shQuit }); using (done) { }
            return 0;
        }
        // less / more: a page at a time (#65); into a pipe or a script it's cat
        int Less(List<string> args, ShCtx c)
        {
            if (c.Script || c.Job.Bg || !c.Out.Screen) return Cat(args, c);
            var files = Files(args); string name = files.Count == 0 ? "(pipe)" : files[0], text;
            if (files.Count == 0 || files[0] == "-") text = c.Stdin ?? "";
            else if (files.Count == 1) { text = ReadAll(files[0], c); if (text == null) return 1; }
            else
            {
                /* hunters11 shell L-5: several files page one after the other, each under its name */
                var sb = new StringBuilder(); foreach (var f in files) { string t1 = ReadAll(f, c); if (t1 == null) continue; if (sb.Length + t1.Length > ShMaxCap) { sb.Append("==> " + f + " and the files after it are left out - over 16 MB together (less them one at a time)\n"); break; }   /* QA 29 Nov */ sb.Append("==> " + f + " <==\n").Append(t1); if (!t1.EndsWith("\n", StringComparison.Ordinal)) sb.Append('\n'); sb.Append('\n'); }
                text = sb.ToString(); name = files.Count + " files"; if (text == "") return 1;
            }
            var done = new ManualResetEvent(false); string title0 = null;
            var ed = new TermEditor(true, null, name, text) { ReadOnly = true };
            ed.Closed = () => { term.Editor = null; if (title0 != null) term.Title = title0; term.Invalidate(); done.Set(); };
            Ui(delegate { term.EndLive(); title0 = term.Title; term.Title = "less — " + name + "  ·  Terminal"; term.Editor = ed; term.Invalidate(); term.Focus(); });
            WaitHandle.WaitAny(new WaitHandle[] { done, shQuit }); using (done) { }
            return 0;
        }
        // ready-made scripts in /data/scripts, written once (yours to change - deleted ones come back on the next start)
        // name, what it does (the welcome screen lists these), the script
        internal static readonly string[][] ShReadyScripts =
        {
            new[] { "network-check.sh", "your connection, step by step: join, router, internet, names, IPv6, Wi-Fi, the path (about 2 min)",
                "# network-check.sh - your connection, step by step (about 2 minutes)\n# run it:  ./network-check.sh        keep it:  ./network-check.sh > network.txt\n\n" +
                "echo \"== how this PC joined the network\"\njoin\ndhcp\n" +
                "echo \"== the router ($GATEWAY)\"\nping $GATEWAY 20\n" +
                "echo \"== the internet\"\nping 1.1.1.1 20\nip46 example.com\n" +
                "echo \"== names (DNS)\"\ndig example.com A\ndig example.com AAAA\n" +
                "echo \"== Wi-Fi drops and roams\"\nroams\n" +
                "echo \"== the path, hop by hop (1 minute)\"\nmtr 1.1.1.1 1\n" +
                "echo \"== done\"\nstatus\n" },
            new[] { "system-check.sh", "this PC: what's struggling, hidden reasons, disk, space, crashes, services, battery (about 1 min)",
                "# system-check.sh - this PC, from the quick look to the hidden reasons (about 1 minute)\n# run it:  ./system-check.sh        keep it:  ./system-check.sh > system.txt\n\n" +
                "echo \"== right now\"\nuptime\nfree -h\ndf -h\nps --sort=cpu | head -n 8\n" +
                "echo \"== is it struggling?\"\npcwhy\npressure\nhidden\n" +
                "echo \"== disk and space\"\ndisk\nspace\n" +
                "echo \"== what went wrong this week\"\ncrash\nsvcfail\nchanged | head -n 15\n" +
                "echo \"== power\"\nbattery\n" },
            new[] { "destinations-check.sh", "the sites you rely on: every address, connect time, HTTPS and certificate - edit the list at the top",
                "# destinations-check.sh - the places you rely on: is each one reachable, how fast, is its padlock good\n# run it:  ./destinations-check.sh        keep it:  ./destinations-check.sh > destinations.txt\n# put your own sites in the line below (space between them)\n\n" +
                "SITES=\"example.com github.com outlook.office.com\"\n\n" +
                "for s in $SITES; do\n  echo \"== $s\"\n  allips $s:443\n  tcpping $s:443 5\n  httptime $s 3\n  https $s\ndone\n" },
            new[] { "wifi-check.sh", "your Wi-Fi: is it safe, drops and roams, address conflicts, who else is on it (about 30 s)",
                "# wifi-check.sh - your Wi-Fi: safe to use, drops and roams, address clashes, who else is on it (about 30 seconds)\n# run it:  ./wifi-check.sh        keep it:  ./wifi-check.sh > wifi.txt\n\n" +
                "echo \"== is this Wi-Fi OK to use?\"\nhotel\n" +
                "echo \"== drops and roams (24 h)\"\nroams\n" +
                "echo \"== your address and lease\"\ndhcp\ndupip\n" +
                "echo \"== the router, steady?\"\nping $GATEWAY 30\n" +
                "echo \"== who else is here\"\ninventory\narp\n" },
            new[] { "call-check.sh", "before a Teams or Zoom call: UDP, nearest cloud, VPN and proxy, steady ping (about 1 min)",
                "# call-check.sh - before an important call: will Teams / Zoom / Meet be smooth? (about 1 minute)\n# run it:  ./call-check.sh\n\n" +
                "echo \"== calls need UDP\"\nteams\n" +
                "echo \"== how far the call servers are\"\ncloud\n" +
                "echo \"== VPN or company proxy in the way?\"\nvpn\nproxy https://teams.microsoft.com\n" +
                "echo \"== steady? (jitter matters more than speed)\"\nping $GATEWAY 30\nping 1.1.1.1 30\n" },
            new[] { "isp-evidence.sh", "numbers for your provider: a 1-minute path report saved as HTML, the rush hour, the line right now",
                "# isp-evidence.sh - what to send your provider: a report they can't argue with (about 1.5 minutes)\n# run it:  ./isp-evidence.sh        the report is saved as an HTML file you can attach\n\n" +
                "echo \"== the line right now\"\nstatus\njoin\n" +
                "echo \"== when it's worst\"\nrushhour\n" +
                "echo \"== the report (1 minute of probes, saved as HTML and CSV)\"\nispreport 1.1.1.1 1\n" },
            new[] { "security-check.sh", "this PC's doors and locks: what listens, certificates, DNS rules, hosts file, failed services",
                "# security-check.sh - this PC's doors and locks (about 10 seconds; it only looks, it changes nothing)\n# run it:  ./security-check.sh        the full checkup is on the Security page:  open security\n\n" +
                "echo \"== what listens for connections\"\nlisten\n" +
                "echo \"== certificates that expire soon\"\ncerts\n" +
                "echo \"== DNS: hijacked? VPN name rules?\"\ndnsrules\n" +
                "echo \"== the hosts file\"\nhosts example.com | head -n 6\n" +
                "echo \"== services that failed (7 days)\"\nsvcfail\n" },
            new[] { "all-tools.sh", "every tool with its example, one after another, with a transcript (about 12 min)",
                "# all-tools.sh - every tool with its example, one after another (about 12 minutes); the transcript is saved as alltools.out.txt\n# run it:  ./all-tools.sh\n# the test-traffic tools only run when you type  alltools --yes  yourself at the prompt (your own network only)\n# every-tool.sh is the same list one line per tool - copy it and keep only what you need\n\nalltools\n" },
        };
        // 1 Jan 2027: ping -c ends well when any reply came (the ping tool ends 1 on one lost reply, so a good router was "NOT answering"), and a router that
        // doesn't answer ping isn't called broken while something behind it answers
        internal const string ShHealth = "# health-check.sh - the quick look, in order; stops when nothing at all answers\n# run it:  ./health-check.sh\n\nstatus\nR=no; I=no; N=no\nping -q -c 4 $GATEWAY > /dev/null && R=yes\nping -q -c 4 1.1.1.1 > /dev/null && I=yes\ndig example.com > /dev/null && N=yes\n" +
            "if [ $R = yes ]; then echo \"router: ok\"\nelif [ $I = yes ] || [ $N = yes ]; then echo \"router: ok - it doesn't answer ping, but what's behind it does\"\nelse echo \"router: NOT answering - start there\"; exit 1; fi\n" +
            "if [ $I = yes ]; then echo \"internet: ok\"\nelif [ $N = yes ]; then echo \"internet: 1.1.1.1 doesn't answer ping, but names work\"\nelse echo \"internet: NOT answering\"; fi\n" +
            "if [ $N = yes ]; then echo \"names: ok\"; else echo \"names: NOT working\"; fi\n";
        const string ShHealthOld = "# health-check.sh - the quick look, in order; stops at the first thing that's broken\n# run it:  ./health-check.sh\n\nstatus\nif ping $GATEWAY 4 > /dev/null; then echo \"router: ok\"; else echo \"router: NOT answering - start there\"; exit 1; fi\nping 1.1.1.1 4 > /dev/null && echo \"internet: ok\" || echo \"internet: NOT answering\"\ndig example.com > /dev/null && echo \"names: ok\" || echo \"names: NOT working\"\n";
        void ShStarterScripts()
        {
            try
            {
                string d = Path.Combine(Program.DataDir, "scripts"); Directory.CreateDirectory(d);
                string f1 = Path.Combine(d, "five-at-a-time.sh"), f2 = Path.Combine(d, "every-tool.sh"), f3 = Path.Combine(d, "health-check.sh");
                // review D1-B4: a script you deleted stays deleted - each one is written once, and .written remembers it
                string mark = Path.Combine(d, ".written");
                if (!new[] { f1, f2, f3, mark }.Concat(ShReadyScripts.Select(r => Path.Combine(d, r[0]))).All(InData)) return;   /* QA 29 Nov: never through a link planted in /data/scripts */
                var done = new HashSet<string>(File.Exists(mark) ? File.ReadAllLines(mark) : new string[0], StringComparer.OrdinalIgnoreCase);
                string five = "# five-at-a-time.sh - ping five places together and merge the answers into one file\n# run it:  ./five-at-a-time.sh      edit it:  nano five-at-a-time.sh\n\nHOSTS=\"1.1.1.1 8.8.8.8 9.9.9.9 208.67.222.222 $GATEWAY\"\necho \"pinging: $HOSTS\"\nparallel -j 5 ping {} 10 ::: $HOSTS > merged.txt\necho \"merged into $PWD/merged.txt\"\ngrep -iE \"loss|average\" merged.txt\n";
                // #92: an earlier version is replaced only when it's exactly as we wrote it - never one you changed
                try { if (File.Exists(f1)) { string have = File.ReadAllText(f1), v2 = five.Replace("grep -iE \"loss|average\"", "grep -i \"loss|average\""), v1 = five.Replace("grep -iE \"loss|average\"", "grep -i \"loss\\|average\""); if (have == v1 || have == v2) File.WriteAllText(f1, five); } } catch (IOException) { }
                if (!File.Exists(f1) && !done.Contains("five-at-a-time.sh")) File.WriteAllText(f1, five);
                try { if (File.Exists(f3) && File.ReadAllText(f3) == ShHealthOld) File.WriteAllText(f3, ShHealth); } catch (IOException) { }   /* the first one, never edited: the new one takes its place */
                if (!File.Exists(f3) && !done.Contains("health-check.sh")) File.WriteAllText(f3, ShHealth);
                // 1.1.6: ready-made checks for power users - each one is plain Terminal, so they can be read, copied and changed
                foreach (var kv in ShReadyScripts) { string f = Path.Combine(d, kv[0]); if (!File.Exists(f) && !done.Contains(kv[0])) File.WriteAllText(f, kv[2]); done.Add(kv[0]); }
                foreach (var nm in new[] { "five-at-a-time.sh", "health-check.sh", "every-tool.sh" }) if (File.Exists(Path.Combine(d, nm))) done.Add(nm);
                File.WriteAllLines(mark, done.OrderBy(z => z, StringComparer.OrdinalIgnoreCase));
                if (!File.Exists(f2) && !done.Contains("every-tool.sh") && shTools != null)
                {
                    var sb = new StringBuilder("# every-tool.sh - every AdeeboMeter tool with its example, one after another\n# run it:      ./every-tool.sh > all.txt          (test-traffic tools are skipped)\n#             ./every-tool.sh --yes > all.txt    (your own network, typed at the prompt: runs those too)\n# change any line, delete what you don't need, add your own addresses.\n\n");
                    foreach (var g in shTools.GroupBy(t => GroupName(t.Group)))
                    {
                        sb.Append("\n# ---- " + g.Key + "\n");
                        foreach (var t in g)
                        {
                            if (ShSkip.Contains(t.Id) || t.Group == "REMOTE" || t.Do == null) continue;
                            var ex = Examples.Get(t.Id); var inp = ex != null ? ex.In : new string[0];
                            if (t.Id == "diskspeed") inp = inp.Select(v => string.Equals(v, "yes", StringComparison.OrdinalIgnoreCase) ? "" : v).ToArray();
                            var w = inp.Select(v => Regex.Replace(v ?? "", @"\b(192\.0\.2|198\.51\.100|203\.0\.113)\.\d{1,3}\b", "$$GATEWAY")).Select(v => v == "" ? "-" : Regex.IsMatch(v, "[\\s|;&<>\"'`#*?]") ? "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`") + "\"" : v).ToList();
                            while (w.Count > 0 && w[w.Count - 1] == "-") w.RemoveAt(w.Count - 1);
                            sb.Append("echo \"== " + t.Id + "\"\n" + t.Id + (w.Count > 0 ? " " + string.Join(" ", w) : "") + "\n");
                        }
                    }
                    File.WriteAllText(f2, sb.ToString());
                }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }

        // =====================================================================================================================
        // Tab: commands, then files and folders (with / for a folder), pages after open, tools after man, questions after am
        void ShComplete()
        {
            string inp = term.Input; int caret = term.Caret; string before = inp.Substring(0, caret);
            // hunters11 L-23: a word also starts after ( and $( and `, and a command is completed after time, !, ( and $( too
            // QA 29 Nov: inside a quote that isn't closed yet the word starts after the quote (spaces and all), and a single hit closes it
            char qc = '\0'; int qAt = 0;
            for (int k = 0; k < before.Length; k++) { char ch = before[k]; if (ch == '\\' && qc != '\'') { k++; continue; } if (qc == '\0') { if (ch == '"' || ch == '\'') { qc = ch; qAt = k + 1; } } else if (ch == qc) qc = '\0'; }
            int ws = qc != '\0' ? qAt : before.LastIndexOfAny(new[] { ' ', '|', ';', '(', '`', '&' }) + 1; string word = before.Substring(ws);
            string head = before.Substring(0, ws).TrimEnd(); string prevCmd = Regex.Match(head, @"(?:^|[|;&(`]\s*)(\S+)[^|;&(`]*$").Groups[1].Value.ToLowerInvariant();
            bool firstWord = head == "" || Regex.IsMatch(head, @"([|;&(`]|(^|[|;&(`\s])(time|!|then|do|else))$");
            var pool = new List<string>(); bool pathMode = false;
            if (firstWord && !word.Contains("/") && !word.StartsWith(".", StringComparison.Ordinal) && !word.StartsWith("~", StringComparison.Ordinal)) pool.AddRange(ShCmds.Concat(shTools.Select(t => t.Id)));
            else if ((prevCmd == "open" || prevCmd == "go") && !word.Contains("/")) pool.AddRange(ShPageIds());
            else if ((prevCmd == "man" || prevCmd == "help" || prevCmd == "which") && !word.Contains("/")) pool.AddRange(shTools.Select(t => t.Id).Concat(ShCmds));
            else if (prevCmd == "lab") pool.AddRange(new[] { "lan", "path", "wifi", "phone", "vpn", "world", "new", "--ask", "--online" });
            else if (prevCmd == "am" && Regex.IsMatch(head, @"(^|[|;&(`\s])am$", RegexOptions.IgnoreCase) && !word.Contains("/")) pool.AddRange(Memory.Tools.Concat(new[] { "help", "catalog" }));   /* 21 Dec: am's questions (security_events, app_passport...) by Tab */
            if (pool.Count == 0 || word.Contains("/") || (!firstWord && prevCmd != "open" && prevCmd != "man" && prevCmd != "lab" && prevCmd != "am")) { pathMode = true; pool.AddRange(PathCandidates(word)); }
            var hits = pool.Where(z => z.StartsWith(word, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(z => z, StringComparer.OrdinalIgnoreCase).ToList();
            if (hits.Count == 0) return;
            string common = hits[0]; foreach (var h in hits) { int k = 0; while (k < common.Length && k < h.Length && char.ToLowerInvariant(common[k]) == char.ToLowerInvariant(h[k])) k++; common = common.Substring(0, k); }
            if (hits.Count == 1 && qc == '\0' && pathMode && hits[0].IndexOfAny(new[] { ' ', '(', ')', '&', ';', '\'' }) >= 0)
            {   /* 14 Dec: a name with a space (or ( ) & ;) goes in quotes - a folder stays open to go on into it */
                bool dir = hits[0].EndsWith("/", StringComparison.Ordinal); string q = "\"" + hits[0] + (dir ? "" : "\" ");
                term.Input = inp.Substring(0, ws) + q + inp.Substring(caret); term.Caret = ws + q.Length; term.Invalidate(); return;
            }
            if (hits.Count == 1) { string add = hits[0] + (pathMode && hits[0].EndsWith("/", StringComparison.Ordinal) ? "" : (qc != '\0' ? qc.ToString() : "") + " "); term.Input = inp.Substring(0, ws) + add + inp.Substring(caret); term.Caret = ws + add.Length; shTabTwice = false; term.Invalidate(); return; }
            if (common.Length > word.Length) { term.Input = inp.Substring(0, ws) + common + inp.Substring(caret); term.Caret = ws + common.Length; term.Invalidate(); return; }
            if (!shTabTwice) { shTabTwice = true; return; }
            // twice: show them, like bash
            var pr = term.PromptSegs; term.Write("\n", ShFg);
            var shownList = hits.Take(120).Select(h => pathMode ? h.Substring(h.TrimEnd('/').LastIndexOf('/') + 1) : h).ToList(); int colw = Math.Min(30, shownList.Max(z => z.Length) + 2), per = Math.Max(1, 100 / colw);
            for (int i = 0; i < shownList.Count; i++) { term.Write(shownList[i].PadRight(colw), shownList[i].EndsWith("/", StringComparison.Ordinal) ? ShBlue : ShFg); if ((i + 1) % per == 0 || i == shownList.Count - 1) term.Write("\n", ShFg); }
            if (hits.Count > 120) term.Write("... " + (hits.Count - 120) + " more\n", ShDim);
            foreach (var sg in pr) { } shTabTwice = false; term.Invalidate();
        }
        // hang hunt 13 Dec: the folder is read on a worker and given 1.5 s - Tab on a mapped drive whose VPN is gone waited 20-60 s with
        // the window and the corner frozen; too slow: no suggestions this time
        // 19 Dec (H3-13): a folder that was too slow once isn't asked again for a minute - Tab answers at once, no new stuck thread
        string tabSlowDir; DateTime tabSlowAt = DateTime.MinValue;
        List<string> PathCandidates(string word)
        {
            string dir = word.Contains("/") ? word.Substring(0, word.LastIndexOf('/') + 1) : "";
            if (dir == tabSlowDir && Clock.Age(tabSlowAt).TotalSeconds < 60) return new List<string>();
            var t = System.Threading.Tasks.Task.Factory.StartNew(() => PathCandidates0(word));
            try { if (t.Wait(1500)) return t.Result; Stuck.LetGo(t, false, "Tab on a slow folder"); tabSlowDir = dir; tabSlowAt = DateTime.Now; }
            catch (AggregateException e) { Program.Log("tab: " + e.InnerException.Message); }
            return new List<string>();
        }
        List<string> PathCandidates0(string word)
        {
            var r = new List<string>(); string dirPart = word.Contains("/") ? word.Substring(0, word.LastIndexOf('/') + 1) : "";
            string v = Abs(dirPart == "" ? "." : dirPart);
            string real = Real(v);
            if (real == null) { bool k; foreach (var e in VirtualList(v, out k)) r.Add(dirPart + e[0] + (e[1] == "d" ? "/" : "")); return r; }
            try
            {
                if (!Directory.Exists(real)) return r;
                // hunters11 L-23: only names starting with what's typed - a big folder no longer loses the ones past the first thousand
                string pre = word.Substring(dirPart.Length);
                foreach (var d in Directory.EnumerateDirectories(real).Where(z => Path.GetFileName(z).StartsWith(pre, StringComparison.OrdinalIgnoreCase)).Take(500)) r.Add(dirPart + Path.GetFileName(d) + "/");
                foreach (var f in Directory.EnumerateFiles(real).Where(z => Path.GetFileName(z).StartsWith(pre, StringComparison.OrdinalIgnoreCase)).Take(1000)) r.Add(dirPart + Path.GetFileName(f));
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            return r;
        }
    }
}
