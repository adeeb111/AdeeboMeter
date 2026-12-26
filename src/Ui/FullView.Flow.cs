// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Flow (PLAN-1.1.7 D2, 28 Nov; rebuilt 21 Dec - Adeeb: "it doesn't go with the design or app philosophy ... make custom flows
    // and also provide some ready made flows which human and agent can use"). The Terminal's second tab, and Toolbox › My checks.
    //   My flows - the person's flows (when each runs, its last result, on/off) and the ready-made ones
    //   Build    - When, the steps top to bottom (+ between them, If with its two ways side by side), Then; the picked step's
    //              settings on the right as plain fields; Steps or Script (the same flow as Terminal lines)
    //   Outputs  - every run, kept in /data/flow-output (Flows.cs)
    // A flow IS a Terminal script: it runs inside the shell's own fence (FullView.FlowRun.cs), on the page, step by step.
    // The app's greys and blue; colour only says state (blue picked or running, green fine, amber worth a look, red problem).
    sealed partial class FullView
    {
        internal sealed class FBlock
        {
            public string Kind = "cmd", Text = "";   /* cmd say wait repeat each if set note */
            public List<FBlock> Kids = new List<FBlock>(), Else;
            public bool Elif;   /* QA 29 Nov: an If that came from elif - written back as elif while it is the only block of its If's else part */
            public bool Off;    /* 21 Dec: skipped for now - kept in the script as "#off <line>" */
            public bool Box { get { return Kind == "repeat" || Kind == "each" || Kind == "if"; } }
        }
        Panel flowPanel, termPanel, flowsPage, flowBuild, flowScriptArea, flowOutStrip; DB flowBar, flowCanvas, flowSide, flowList, flowRuns, flowOutline, flowOutHead;
        TextBox flowText, flowEdit, flowOutText; List<FBlock> flow = new List<FBlock>(); FBlock flowSel; string flowCard = ""; bool flowSync;
        PillButton shTabTerm, shTabFlow; bool flowInShell;
        string flowView = "list", flowName = "my-flow", flowFrom = "";   /* flowFrom: the file the open flow was read from ("" new) */ Flows.Meta flowMeta = new Flows.Meta(); bool flowScript, flowDirty, flowOutOpen;
        readonly List<string> flowUndo = new List<string>(), flowRedo = new List<string>(); string flowSnap = "";
        List<Flows.Info> flowInfos = new List<Flows.Info>(); int flowInfosVer = -1; DateTime flowInfosAt = DateTime.MinValue;
        List<Flows.Kept> flowKept; string flowKeptSel = "", flowKeptFilter = ""; bool flowKeptFound; DateTime flowKeptAt = DateTime.MinValue;
        static Font shMono, flowMono;
        static Font FlowMono { get { if (flowMono == null) flowMono = new Font(IsFont("Cascadia Mono") ? "Cascadia Mono" : "Consolas", 10f); return flowMono; } }

        // ---------------------------------------------------------------- where it sits: the Terminal's tab, or Toolbox › My checks
        void ShellTabs(Panel page, Control term)
        {
            var top = new Panel { Dock = DockStyle.Top, Height = Sc(48), BackColor = Theme.Page, Padding = new Padding(Sc(14), Sc(5), Sc(12), 0) };   /* the tab row of every other section */
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Page, WrapContents = false };
            shTabTerm = new PillButton(L.T("Terminal"), PillButton.K.Tab) { Selected = true, Margin = new Padding(0, 0, Sc(4), 0) }; shTabFlow = new PillButton(L.T("Flow"), PillButton.K.Tab);
            bar.Controls.Add(shTabTerm); bar.Controls.Add(shTabFlow); top.Controls.Add(bar);
            termPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(Sc(24), Sc(8), Sc(24), Sc(18)) }; page.Controls.Remove(term); termPanel.Controls.Add(term); termPanel.Controls.Add(ShStarters());
            page.Controls.Add(termPanel); page.Controls.Add(top);
            shTabTerm.Click += delegate { ShowFlow(false); };
            shTabFlow.Click += delegate { ShowFlow(true); };
        }
        Panel BuildFlowsPage() { flowsPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Visible = false }; return flowsPage; }
        void FlowHost(Control parent)
        {
            FlowEnsure();
            if (flowPanel.Parent != parent) { if (flowPanel.Parent != null) flowPanel.Parent.Controls.Remove(flowPanel); parent.Controls.Add(flowPanel); }
            flowPanel.Visible = true; flowPanel.BringToFront();
        }
        void ShowFlow(bool on)
        {
            flowInShell = on;
            if (on) FlowHost(termPanel.Parent); else if (flowPanel != null && flowPanel.Parent == termPanel.Parent) flowPanel.Visible = false;
            termPanel.Visible = !on; shTabTerm.Selected = !on; shTabFlow.Selected = on;
            if (on) FlowOpened(); else term.Focus();
        }
        // from ShowTab: Toolbox › My checks shows the same panel
        void FlowsShow()
        {
            if (flowsPage == null) return; flowsPage.Visible = tab == "flows";
            if (tab == "flows") { FlowHost(flowsPage); FlowOpened(); }
            else if (tab == "shell" && flowInShell && flowPanel != null) FlowHost(termPanel.Parent);
        }
        void FlowOpened() { flowInfosAt = DateTime.MinValue; flowKeptAt = DateTime.MinValue; FlowViewSet(flowView); }

        void FlowEnsure()
        {
            if (flowPanel != null) return;
            flowPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            flowBar = new DB { Name = "flowBar", Dock = DockStyle.Top, Height = Sc(56), BackColor = Theme.Page };
            flowBar.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFlowBar(e.Graphics); }; Wire(flowBar);
            // My flows and Outputs: painted pages
            flowList = new DB { Name = "flowList", Dock = DockStyle.Fill, BackColor = Theme.Bg, AutoScroll = true, Visible = false };
            flowList.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFlowList(e.Graphics); }; Wire(flowList);
            flowRuns = new DB { Name = "flowRuns", Dock = DockStyle.Fill, BackColor = Theme.Bg, AutoScroll = true, Visible = false };
            flowRuns.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFlowRuns(e.Graphics); }; Wire(flowRuns);
            // Build: the steps, the picked step's panel, the output strip
            flowBuild = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Visible = false };
            flowCanvas = new DB { Name = "flowCanvas", Dock = DockStyle.Fill, BackColor = Theme.Bg, AutoScroll = true, TabStop = true };
            flowCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFlowSteps(e.Graphics); }; Wire(flowCanvas);
            flowCanvas.KeyDown += FlowKey; flowCanvas.MouseDown += FlowMouseDown; flowCanvas.MouseMove += FlowMouseMove; flowCanvas.MouseUp += FlowMouseUp;
            flowSide = new DB { Name = "flowSide", Dock = DockStyle.Right, Width = Sc(330), BackColor = Theme.Page, AutoScroll = true };
            flowSide.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFlowSide(e.Graphics); }; Wire(flowSide);
            flowOutStrip = new Panel { Dock = DockStyle.Bottom, Height = Sc(34), BackColor = ShBg, Visible = false };
            flowOutHead = new DB { Dock = DockStyle.Top, Height = Sc(34), BackColor = ShBg }; flowOutHead.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFlowOutHead(e.Graphics); }; Wire(flowOutHead);
            flowOutText = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = FlowMono, BackColor = ShBg, ForeColor = ShFg, BorderStyle = BorderStyle.None };
            flowOutStrip.Controls.Add(flowOutText); flowOutStrip.Controls.Add(flowOutHead);
            var stepsHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg }; stepsHost.Controls.Add(flowCanvas); stepsHost.Controls.Add(flowOutStrip);
            flowBuild.Controls.Add(stepsHost); flowBuild.Controls.Add(flowSide);
            // Script: the Terminal lines, with the steps beside them
            flowScriptArea = new Panel { Dock = DockStyle.Fill, BackColor = ShBg, Visible = false };
            flowText = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, AcceptsTab = true, Font = FlowMono, BackColor = ShBg, ForeColor = ShFg, BorderStyle = BorderStyle.None };
            flowOutline = new DB { Name = "flowOutline", Dock = DockStyle.Left, Width = Sc(250), BackColor = Theme.Page, AutoScroll = true };
            flowOutline.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFlowOutline(e.Graphics); }; Wire(flowOutline);
            var textPad = new Panel { Dock = DockStyle.Fill, BackColor = ShBg, Padding = new Padding(Sc(12)) }; textPad.Controls.Add(flowText);
            flowScriptArea.Controls.Add(textPad); flowScriptArea.Controls.Add(flowOutline);
            flowTextTimer = new Timer { Interval = 500 }; var ttimer = flowTextTimer;
            ttimer.Tick += delegate { ttimer.Stop(); FlowApplyTextNow(); };
            flowCanvas.Disposed += delegate { ttimer.Stop(); ttimer.Dispose(); };   /* perf hunt L1: goes with the page, not to the finalizer */
            flowText.TextChanged += delegate { if (flowSync) return; ttimer.Stop(); ttimer.Start(); };   /* typing in the script: the steps follow half a second later */
            flowPanel.Controls.Add(flowBuild); flowPanel.Controls.Add(flowScriptArea); flowPanel.Controls.Add(flowList); flowPanel.Controls.Add(flowRuns); flowPanel.Controls.Add(flowBar);
            FlowNew();
        }
        Timer flowTextTimer; string flowParsed;
        // 21 Dec QA (BUG-03/05): the script typed in the last half second - applied now, before anything reads the flow
        // (Save, Run, switching to Steps), instead of after; the timer only saves work while typing
        void FlowApplyText() { if (flowTextTimer != null && flowTextTimer.Enabled) FlowApplyTextNow(); }   /* only an edit still waiting */
        void FlowApplyTextNow()
        {
            if (flowTextTimer != null) flowTextTimer.Stop();
            if (flowText == null || flowCanvas == null || flowCanvas.IsDisposed || flowText.IsDisposed || flowSync || flowText.Text == flowParsed) return;
            flowParsed = flowText.Text; FlowSnapshot(); Flows.Meta m; flow = FlowParse(Flows.Split(flowText.Text, out m)); flowMeta = m; flowSel = null; flowDirty = true; FlowAfterEdit(false);
        }
        void FlowViewSet(string v)
        {
            FlowEnsure(); FlowApplyText(); FlowEndEdit(true); flowView = v;
            flowList.Visible = v == "list"; flowRuns.Visible = v == "out"; flowBuild.Visible = v == "build" && !flowScript; flowScriptArea.Visible = v == "build" && flowScript;
            if (v == "list") FlowInfosRead(true); if (v == "out") FlowKeptRead(true);
            if (v == "build") { FlowSyncText(); FlowOutStripShow(); if (flowScript) flowText.Focus(); else flowCanvas.Focus(); }
            flowBar.Invalidate(); flowList.Invalidate(); flowRuns.Invalidate(); flowCanvas.Invalidate(); flowSide.Invalidate(); flowOutline.Invalidate();
        }

        // ---------------------------------------------------------------- blocks <-> script (unchanged rules; Off added 21 Dec)
        static string FlowLine(FBlock b)
        {
            string t = b.Text ?? "";
            switch (b.Kind)
            {
                case "say": return "echo \"" + t.Replace("\"", "\\\"") + "\"";
                case "wait": return "sleep " + (Regex.IsMatch(t.Trim(), @"^\d+(\.\d+)?[smh]?$") ? t.Trim() : "5");   /* QA 29 Nov: a number, as Repeat - never "5; more commands" */
                case "set": return t.Trim();
                default: return t;
            }
        }
        internal static string FlowScript(List<FBlock> l, int ind = 0)
        {
            var sb = new StringBuilder(); string pad = new string(' ', ind * 2);
            foreach (var b in l)
            {
                string t = b.Text ?? "";
                if (b.Off && !b.Box && b.Kind != "note") { sb.Append(pad).Append("#off ").Append(FlowLine(b)).Append('\n'); continue; }
                switch (b.Kind)
                {
                    case "note": foreach (var ln in t.Split('\n')) sb.Append(pad).Append("# ").Append(ln.TrimEnd()).Append('\n'); break;
                    case "say": case "wait": case "set": sb.Append(pad).Append(FlowLine(b)).Append('\n'); break;
                    case "repeat":
                        { int n; if (!int.TryParse(t.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) n = 3; n = Math.Max(1, Math.Min(500, n));
                          sb.Append(pad).Append("for i in $(seq 1 ").Append(n).Append("); do\n").Append(FlowScript(b.Kids, ind + 1)).Append(pad).Append("done\n"); } break;
                    case "each": sb.Append(pad).Append("for ").Append(t.Trim() == "" ? "s in example.com" : t.Trim()).Append("; do\n").Append(FlowScript(b.Kids, ind + 1)).Append(pad).Append("done\n"); break;
                    case "if":
                        {
                            sb.Append(pad).Append("if ").Append(t.Trim() == "" ? "ping 1.1.1.1 3" : t.Trim()).Append("; then\n").Append(FlowScript(b.Kids, ind + 1));
                            var e = b;   /* QA 29 Nov (M-3): if ... elif ... else ... fi, as it was written (an empty else part is left out - else fi is a syntax error) */
                            while (e.Else != null && e.Else.Count == 1 && e.Else[0].Kind == "if" && e.Else[0].Elif)
                            {
                                e = e.Else[0]; string et = (e.Text ?? "").Trim();
                                sb.Append(pad).Append("elif ").Append(et == "" ? "ping 1.1.1.1 3" : et).Append("; then\n").Append(FlowScript(e.Kids, ind + 1));
                            }
                            if (e.Else != null && e.Else.Count > 0) sb.Append(pad).Append("else\n").Append(FlowScript(e.Else, ind + 1));
                            sb.Append(pad).Append("fi\n"); break;
                        }
                    default: sb.Append(pad).Append(t).Append('\n'); break;
                }
            }
            return sb.ToString();
        }
        // QA 29 Nov: boxes nest at most this deep (elif counts as one more) - the painter, the script writer and the block walks recurse once
        // per level, and a StackOverflowException can't be caught. A deeper script is shown line by line, every line kept as written.
        internal const int FlowMaxDepth = 24;
        // release check RC-003/004/005: a script is shown as blocks only when the blocks write it back as it was. Anything the blocks
        // can't hold (another loop variable, a count outside 1-500, while/until/case, a do on its own line...) would otherwise change
        // the script's meaning on the next save or run - then it is shown line by line instead, every line unchanged.
        internal static List<FBlock> FlowParse(string text)
        {
            var l = FlowParseBlocks(text);
            if (FlowCanon(FlowScript(l)) == FlowCanon(text)) return l;
            return FlowFlatLines((text ?? "").Replace("\r", "").Split('\n'), "(this script uses shell the blocks can't hold - shown line by line, unchanged)");
        }
        // the same script, compared by its words: indentation, blank lines and spacing around ; don't count; a comment is its text
        internal static string FlowCanon(string s)
        {
            var o = new List<string>();
            foreach (var raw in (s ?? "").Replace("\r", "").Split('\n'))
            {
                string ln = raw.Trim(); if (ln == "") continue;
                if (ln.StartsWith("#off ", StringComparison.Ordinal)) ln = "#off " + ln.Substring(5).Trim();
                else if (ln.StartsWith("#", StringComparison.Ordinal)) ln = "# " + ln.TrimStart('#').Trim();
                o.Add(Regex.Replace(Regex.Replace(ln, @"\s+", " "), @" ;", ";"));
            }
            return string.Join("\n", o);
        }
        static FBlock FlowOneLine(string ln)
        {
            if (ln.StartsWith("echo ", StringComparison.Ordinal) && Regex.IsMatch(ln, "^echo \"[^\"]*\"$")) return new FBlock { Kind = "say", Text = ln.Substring(6, ln.Length - 7) };
            if (Regex.IsMatch(ln, @"^sleep\s+[\d.]+$")) return new FBlock { Kind = "wait", Text = ln.Substring(6).Trim() };
            if (Regex.IsMatch(ln, "^[A-Za-z_][A-Za-z0-9_]*=")) return new FBlock { Kind = "set", Text = ln };
            return new FBlock { Kind = "cmd", Text = ln };
        }
        static List<FBlock> FlowParseBlocks(string text)
        {
            var root = new List<FBlock>(); var stack = new Stack<Tuple<FBlock, bool, int>>();   /* the open box, whether we're in its else part, and how deep it is */
            Func<List<FBlock>> cur = () => stack.Count == 0 ? root : stack.Peek().Item2 ? stack.Peek().Item1.Else : stack.Peek().Item1.Kids;
            Func<int> level = () => stack.Count == 0 ? 1 : stack.Peek().Item3 + 1;
            int opaque = 0; FBlock lastNote = null; var lines = (text ?? "").Replace("\r", "").Split('\n');
            foreach (var raw in lines)
            {
                string ln = raw.Trim(); if (ln == "") { lastNote = null; continue; }
                var mFor = Regex.Match(ln, @"^for\s+(.+?)\s*;\s*do$");
                // RC-003/004: Repeat counts with i, 1 to 500 - any other variable or count stays the For as written
                var mSeq = Regex.Match(ln, @"^for\s+i\s+in\s+\$\(seq\s+1\s+([1-9]\d{0,2})\)\s*;\s*do$");
                if (mSeq.Success && int.Parse(mSeq.Groups[1].Value, CultureInfo.InvariantCulture) > 500) mSeq = Match.Empty;
                var mIf = Regex.Match(ln, @"^if\s+(.+?)\s*;\s*then$");
                var mElif = Regex.Match(ln, @"^elif\s+(.+?)\s*;\s*then$");
                // RC-005: while / until / case / select have no block - kept as command lines, their own inner lines and closing done/esac
                // included, so a done of theirs never closes the If or For around them
                bool opens = Regex.IsMatch(ln, @"^(while|until|case|select|for|if)\b"), closes = Regex.IsMatch(ln, @"(^|;\s*)(done|fi|esac)\s*;?$");
                if (opaque > 0 || Regex.IsMatch(ln, @"^(while|until|case|select)\b"))
                {
                    opaque += (opens ? 1 : 0) - (closes ? 1 : 0); if (opaque < 0) opaque = 0;
                    lastNote = null; cur().Add(new FBlock { Kind = "cmd", Text = ln }); continue;
                }
                if ((mSeq.Success || mFor.Success || mIf.Success) && level() > FlowMaxDepth || mElif.Success && stack.Count > 0 && stack.Peek().Item3 + 1 > FlowMaxDepth) return FlowFlatLines(lines);
                if (ln.StartsWith("#off ", StringComparison.Ordinal) && ln.Length > 5) { lastNote = null; var ob = FlowOneLine(ln.Substring(5).Trim()); ob.Off = true; cur().Add(ob); continue; }   /* 21 Dec: a skipped step */
                if (ln.StartsWith("#", StringComparison.Ordinal))
                {
                    string t = ln.TrimStart('#').Trim();
                    if (lastNote != null) lastNote.Text += "\n" + t; else { lastNote = new FBlock { Kind = "note", Text = t }; cur().Add(lastNote); }
                    continue;
                }
                lastNote = null;
                if (mSeq.Success) { var b = new FBlock { Kind = "repeat", Text = mSeq.Groups[1].Value }; int lv = level(); cur().Add(b); stack.Push(Tuple.Create(b, false, lv)); }
                else if (mFor.Success) { var b = new FBlock { Kind = "each", Text = mFor.Groups[1].Value }; int lv = level(); cur().Add(b); stack.Push(Tuple.Create(b, false, lv)); }
                else if (mIf.Success) { var b = new FBlock { Kind = "if", Text = mIf.Groups[1].Value }; int lv = level(); cur().Add(b); stack.Push(Tuple.Create(b, false, lv)); }
                // elif: the If's else part holds one If (marked Elif), and that one is the open box now - the fi closes them all
                else if (mElif.Success && stack.Count > 0 && stack.Peek().Item1.Kind == "if" && !stack.Peek().Item2) { var top = stack.Pop(); var b = new FBlock { Kind = "if", Text = mElif.Groups[1].Value, Elif = true }; top.Item1.Else = new List<FBlock> { b }; stack.Push(Tuple.Create(top.Item1, true, top.Item3)); stack.Push(Tuple.Create(b, false, top.Item3 + 1)); }
                else if (ln == "else" && stack.Count > 0 && stack.Peek().Item1.Kind == "if") { var top = stack.Pop(); var b = top.Item1; b.Else = b.Else ?? new List<FBlock>(); stack.Push(Tuple.Create(b, true, top.Item3)); }
                else if ((ln == "done" || ln == "fi") && stack.Count > 0) { var top = stack.Pop(); if (ln == "fi") while (stack.Count > 0 && top.Item1.Elif && stack.Peek().Item2 && stack.Peek().Item1.Kind == "if") top = stack.Pop(); }
                else cur().Add(FlowOneLine(ln));
            }
            return root;
        }
        // too deep for blocks: every line a command block of its own, as written - the script round-trips unchanged
        static List<FBlock> FlowFlatLines(string[] lines, string say = null)
        {
            say = say ?? "(nested more than " + FlowMaxDepth + " deep - shown line by line)"; var l = new List<FBlock> { new FBlock { Kind = "note", Text = say } };
            foreach (var raw in lines) { string ln = raw.Trim(); if (ln != "" && !(ln.StartsWith("# (", StringComparison.Ordinal) && ln.EndsWith("line by line)", StringComparison.Ordinal) || ln.EndsWith("line by line, unchanged)", StringComparison.Ordinal))) l.Add(new FBlock { Kind = "cmd", Text = ln }); }
            return l;
        }
        // (QA 29 Nov: at most 512 KB, as source - null when it's bigger)
        /* 19 Dec (T70-1): a file that couldn't be read is null with a reason - never an empty flow under its name that Save would write over it */
        static string SafeRead(string f, out string why)
        {
            why = null;
            try { if (new FileInfo(f).Length > 512 * 1024) { why = "over 512 KB - too big for Flow"; return null; } return File.ReadAllText(f); }
            catch (IOException e) { why = "couldn't read it (" + e.Message + ") - try again in a moment"; return null; }
            catch (UnauthorizedAccessException) { why = "couldn't read it - Windows says no access"; return null; }
        }
        List<FBlock> FlowFlat(List<FBlock> l = null) { var o = new List<FBlock>(); foreach (var b in l ?? flow) { o.Add(b); o.AddRange(FlowFlat(b.Kids)); if (b.Else != null) o.AddRange(FlowFlat(b.Else)); } return o; }
        List<FBlock> FlowParent(FBlock b, List<FBlock> l = null)
        {
            l = l ?? flow; if (l.Contains(b)) return l;
            foreach (var x in l) { var r = FlowParent(b, x.Kids); if (r != null) return r; if (x.Else != null) { r = FlowParent(b, x.Else); if (r != null) return r; } }
            return null;
        }
        int FlowLevel(FBlock b)
        {
            var st = new Stack<KeyValuePair<List<FBlock>, int>>(); st.Push(new KeyValuePair<List<FBlock>, int>(flow, 1));
            while (st.Count > 0) { var top = st.Pop(); foreach (var x in top.Key) { if (x == b) return top.Value; st.Push(new KeyValuePair<List<FBlock>, int>(x.Kids, top.Value + 1)); if (x.Else != null) st.Push(new KeyValuePair<List<FBlock>, int>(x.Else, top.Value + 1)); } }
            return 0;
        }
        static bool FlowInside(FBlock outer, List<FBlock> list) { if (outer.Kids == list || outer.Else == list) return true; foreach (var k in outer.Kids.Concat(outer.Else ?? new List<FBlock>())) if (FlowInside(k, list)) return true; return false; }

        // ---------------------------------------------------------------- what a step is called, and its condition in words
        static readonly Regex FlowLv = new Regex(@"^\[\s*""?\$LEVEL""?\s+-(ge|eq)\s+([012])\s*\]$");
        // the condition of an If: "step" (the step before) or "own" (a check of its own), and what it looks for
        static void FlowCond(FBlock b, out string src, out string what, out string own)
        {
            string t = (b.Text ?? "").Trim(); var m = FlowLv.Match(t); own = "";
            if (m.Success) { src = "step"; what = m.Groups[1].Value == "eq" ? "fine" : m.Groups[2].Value == "2" ? "problem" : "look"; return; }
            src = "own"; if (t.StartsWith("! ", StringComparison.Ordinal)) { what = "fails"; own = t.Substring(2).Trim(); } else { what = "works"; own = t; }
        }
        static string FlowCondText(string src, string what, string own)
        {
            if (src == "step") return what == "fine" ? "[ $LEVEL -eq 0 ]" : what == "look" ? "[ $LEVEL -ge 1 ]" : "[ $LEVEL -ge 2 ]";
            own = own.Trim() == "" ? "ping 1.1.1.1 3" : own.Trim(); return what == "fails" ? "! " + own : own;
        }
        static string FlowWhatWords(string what) { return what == "fine" ? L.T("is fine") : what == "look" ? L.T("finds anything worth a look") : what == "problem" ? L.T("finds a problem") : what == "fails" ? L.T("doesn't work") : L.T("works"); }
        static string[] FlowWays(string what)
        {
            switch (what)
            {
                case "problem": return new[] { L.T("Yes, a problem"), L.T("No, it's fine") };
                case "look": return new[] { L.T("Yes, something to look at"), L.T("No, all fine") };
                case "fine": return new[] { L.T("Yes, it's fine"), L.T("No, something's wrong") };
                case "fails": return new[] { L.T("It doesn't work"), L.T("It works") };
                default: return new[] { L.T("It works"), L.T("It doesn't work") };
            }
        }
        static List<string> FlowArgs(string line)
        {
            var l = new List<string>(); var sb = new StringBuilder(); char q = '\0'; bool any = false;
            foreach (char ch in line ?? "")
            {
                if (q != '\0') { if (ch == q) q = '\0'; else sb.Append(ch); continue; }
                if (ch == '"' || ch == '\'') { q = ch; any = true; continue; }
                if (char.IsWhiteSpace(ch)) { if (sb.Length > 0 || any) { l.Add(sb.ToString()); sb.Clear(); any = false; } continue; }
                sb.Append(ch);
            }
            if (sb.Length > 0 || any) l.Add(sb.ToString());
            return l;
        }
        static string FlowQuote(string a) { return a == "" ? "-" : Regex.IsMatch(a, @"[\s""';|&<>()$`\\]") && !Regex.IsMatch(a, @"^\$[A-Za-z_]\w*$") ? "\"" + a.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"" : a; }
        Tool FlowTool(FBlock b) { if (b.Kind != "cmd") return null; if (shTools == null) shTools = Tools2(); var w = FlowArgs(b.Text); return w.Count == 0 ? null : shTools.FirstOrDefault(t => t.Id.Equals(w[0], StringComparison.OrdinalIgnoreCase)); }
        string FlowTitle(FBlock b, List<FBlock> root = null)
        {
            string t = (b.Text ?? "").Trim();
            switch (b.Kind)
            {
                case "note": return t.Split('\n')[0];
                case "say": return L.T("Show a message");
                case "wait": return string.Format(L.T("Wait {0} s"), t);
                case "set": { int eq = t.IndexOf('='); return string.Format(L.T("Set {0}"), eq > 0 ? t.Substring(0, eq) : t); }
                case "repeat": return string.Format(L.T("Repeat {0} times"), t);
                case "each": { var m = Regex.Match(t, @"^(\w+)\s+in\s+(.*)$"); return m.Success ? string.Format(L.T("Each of: {0}"), m.Groups[2].Value) : L.T("Each of these"); }
                case "if":
                    {
                        string src, what, own; FlowCond(b, out src, out what, out own);
                        if (src == "step") { var prev = FlowPrev(b, root); return string.Format(L.T("If {0} {1}"), prev != null ? FlowTitle(prev, root) : L.T("the step before"), FlowWhatWords(what)); }
                        var tmp = new FBlock { Kind = "cmd", Text = own }; return string.Format(L.T("If {0} {1}"), FlowTitle(tmp), FlowWhatWords(what));
                    }
            }
            var tl = FlowTool(b); if (tl != null) return L.T(tl.Title);
            var w = FlowArgs(t); if (w.Count == 0) return t;
            if (w[0] == "exit") return L.T("Stop here");
            if (w[0] == "am" && w.Count > 1) return string.Format(L.T("Ask: {0}"), w[1].Replace('_', ' '));
            if (Regex.IsMatch(w[0], @"^(\./)?[\w.-]+\.sh$")) return string.Format(L.T("Run the flow {0}"), Path.GetFileNameWithoutExtension(w[0]));
            if (w[0] == "whatswrong" || w[0] == "diagnose") return L.T("What's wrong?"); if (w[0] == "checkup") return L.T("Checkup"); if (w[0] == "status") return L.T("Status now");
            return t;
        }
        FBlock FlowPrev(FBlock b, List<FBlock> root = null) { var par = FlowParent(b, root); if (par == null) return null; int i = par.IndexOf(b); for (int j = i - 1; j >= 0; j--) if (par[j].Kind != "note" && !par[j].Off) return par[j]; return null; }
        static string FlowIcon(FBlock b, Tool t)
        {
            switch (b.Kind) { case "say": return "send"; case "wait": return "clock"; case "set": return "key"; case "note": return "book"; case "repeat": return "play"; case "each": return "users"; case "if": return "switch"; }
            if (t == null) { var w = FlowArgs(b.Text); string c0 = w.Count > 0 ? w[0] : ""; return c0 == "am" ? "database" : c0 == "exit" ? "lock" : c0.EndsWith(".sh", StringComparison.Ordinal) ? "play" : "tool"; }
            switch (t.Kind ?? t.Group)   /* Kind: the tool's own group (Group became the question it sits under) */
            {
                case "SPEED": return "pulse"; case "PATH": return "route"; case "YOUR NETWORK": case "ON YOUR NETWORK": return "house"; case "WEB": return "internet"; case "DNS AND WEB": case "NAMES": return "dns";
                case "THE PC": case "WINDOWS": case "INSIDE WINDOWS": case "HARDWARE NERDS": case "PARTS & LINKS": return "pc"; case "GAMING": return "game"; case "CERTS": return "cert"; case "KEYS": return "key";
                case "OVER TIME": return "chart"; case "WHY DOES IT FAIL?": return "firewall"; case "CALC": return "calc";
            }
            return "tool";
        }
        static string FlowWhenIcon(Flows.Trig t) { switch (t.Kind) { case "daily": case "every": return "clock"; case "network": case "vpn": return "wifi"; case "game": return "game"; case "call": return "phone"; case "app": return "laptop"; case "history": return "pulse"; case "idle": return "clock"; case "disk": return "database"; case "start": return "play"; } return "play"; }

        // ---------------------------------------------------------------- the open flow: new, open, save, undo
        void FlowNew() { flowName = "my-flow"; flowFrom = ""; flowMeta = new Flows.Meta(); flow = new List<FBlock>(); flowSel = null; flowCard = "when"; flowUndo.Clear(); flowRedo.Clear(); flowDirty = false; flowSnap = FlowDoc(); FlowSyncText(); }
        string FlowDoc() { return Flows.Join(flowMeta, FlowScript(flow)); }
        void FlowOpen(string name)
        {
            Flows.Meta m; string why; string body = Flows.Read(name, out m, out why); if (body == null) { FlowFlash(why); return; }
            FlowEndEdit(false); flowName = name; flowFrom = name; flowMeta = m; flow = FlowParse(body); flowSel = null; flowCard = ""; flowUndo.Clear(); flowRedo.Clear(); flowDirty = false; flowSnap = FlowDoc();
            flowLive = flowLives.ContainsKey(name) ? flowLives[name] : null; FlowViewSet("build"); flowCanvas.AutoScrollPosition = Point.Empty;
        }
        string FlowSaveNow()
        {
            /* 21 Dec review: a new or renamed flow never replaces another one's file (two new flows were both "my-flow"), and a rename
               takes the old file away, or both ran on their schedule */
            FlowApplyText();
            if ((flowFrom == "" || !string.Equals(Flows.SafeName(flowName), Flows.SafeName(flowFrom), StringComparison.OrdinalIgnoreCase)) && File.Exists(Flows.FileOf(flowName)))
                flowName = Flows.FreeName(flowName);   /* BUG-01: flowFrom "" (never saved) is a new flow - SafeName("") is "my-flow" too, which hid the clash */
            try { string f = Flows.Save(flowName, flowMeta, FlowScript(flow)); flowName = Path.GetFileNameWithoutExtension(f);
                  if (flowFrom != "" && !string.Equals(Flows.SafeName(flowFrom), flowName, StringComparison.OrdinalIgnoreCase)) try { File.Delete(Flows.FileOf(flowFrom)); Flows.ForgetState(Flows.SafeName(flowFrom)); } catch (IOException e) { Program.Log("flow rename: " + e.Message); }
                  flowFrom = flowName; flowDirty = false; flowInfosAt = DateTime.MinValue; flowBar.Invalidate(); return f; }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; FlowFlash(L.T("Couldn't save:") + " " + e.Message); return null; }
        }
        void FlowSnapshot() { string now = FlowDoc(); if (now == flowSnap) return; flowUndo.Add(flowSnap); if (flowUndo.Count > 100) flowUndo.RemoveAt(0); flowRedo.Clear(); flowSnap = now; }
        // every change: the undo step before, then the script side and the pages
        void FlowChanged() { FlowSnapshotBefore(); flowDirty = true; FlowAfterEdit(true); }
        string flowPending;
        void FlowSnapshotBefore() { if (flowPending != null) { if (flowPending != FlowDoc()) { flowUndo.Add(flowPending); if (flowUndo.Count > 100) flowUndo.RemoveAt(0); flowRedo.Clear(); } flowPending = null; } flowSnap = FlowDoc(); }
        void FlowWillChange() { if (flowPending == null) flowPending = FlowDoc(); }
        void FlowAfterEdit(bool text) { if (text) FlowSyncText(); flowCanvas.Invalidate(); flowSide.Invalidate(); flowBar.Invalidate(); flowOutline.Invalidate(); }
        void FlowSyncText() { if (flowText == null) return; flowSync = true; try { flowText.Text = FlowDoc().Replace("\n", "\r\n"); } finally { flowSync = false; } }
        void FlowUndoRedo(bool undo)
        {
            var from = undo ? flowUndo : flowRedo; if (from.Count == 0) return; var to = undo ? flowRedo : flowUndo;
            to.Add(FlowDoc()); string doc = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            Flows.Meta m; flow = FlowParse(Flows.Split(doc, out m)); flowMeta = m; flowSel = null; flowSnap = doc; flowDirty = true; FlowAfterEdit(true);
        }
        string flowFlash = ""; DateTime flowFlashAt;
        void FlowFlash(string s) { flowFlash = s ?? ""; flowFlashAt = DateTime.UtcNow; if (flowBar != null) flowBar.Invalidate(); }

        // ---------------------------------------------------------------- the bar: My flows · Build · Outputs, and the view's own buttons
        float FlowBtn(Graphics g, Control c, string text, float x, float y, bool primary, Action a, bool right = false, string icon = null)
        {
            var ts = g.MeasureString(text, Draw.fSmall); float w = ts.Width + 26 * S + (icon != null ? 20 * S : 0); if (right) x -= w;
            var r = new RectangleF(x, y, w, 32 * S);
            Kit.Btn(g, r, primary);
            float tx = r.X + 13 * S; if (icon != null) { Kit.Icon(g, icon, new RectangleF(tx, r.Y + 8 * S, 16 * S, 16 * S), primary ? Theme.OnBlue : Theme.Ink); tx += 20 * S; }
            using (var b = new SolidBrush(primary ? Theme.OnBlue : Theme.Ink)) g.DrawString(text, Draw.fSmall, b, tx, r.Y + (r.Height - ts.Height) / 2);
            Act(c, r, a, text); return right ? r.X - 8 * S : r.Right + 8 * S;
        }
        float FlowSeg(Graphics g, Control c, string[][] items, string on, float x, float y, Action<string> pick)
        {
            float w = 6 * S; foreach (var it in items) w += g.MeasureString(L.T(it[1]), Draw.fSmall).Width + 28 * S;
            var r = new RectangleF(x, y, w, 34 * S); Theme.Fill(g, r, 10 * S, Theme.Track); float ix = x + 3 * S;
            foreach (var it in items)
            {
                string t = L.T(it[1]); var ts = g.MeasureString(t, Draw.fSmall); var ir = new RectangleF(ix, y + 3 * S, ts.Width + 28 * S, 28 * S);
                if (it[0] == on) { Theme.Fill(g, ir, 8 * S, Theme.Card); Theme.Stroke(g, ir, 8 * S, Theme.Line, 1); }
                using (var b = new SolidBrush(it[0] == on ? Theme.Ink : Theme.Sub)) g.DrawString(t, it[0] == on ? Draw.fBodyB : Draw.fSmall, b, ir.X + 14 * S, ir.Y + (ir.Height - ts.Height) / 2);
                string id = it[0]; Act(c, ir, delegate { pick(id); }, t); ix = ir.Right;
            }
            return r.Right + 10 * S;
        }
        void PaintFlowBar(Graphics g)
        {
            Begin(flowBar); float y = 11 * S, x = 16 * S, rx = flowBar.ClientSize.Width - 16 * S;
            using (var ln = new Pen(Theme.Line)) g.DrawLine(ln, 0, flowBar.Height - 1, flowBar.Width, flowBar.Height - 1);
            x = FlowSeg(g, flowBar, new[] { new[] { "list", "My flows" }, new[] { "build", "Build" }, new[] { "out", "Outputs" } }, flowView, x, y, v => FlowViewSet(v));
            using (var mut = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink))
            {
                if (flowView == "list")
                {
                    rx = FlowBtn(g, flowBar, "+ " + L.T("New flow"), rx, y, true, delegate { FlowNew(); FlowViewSet("build"); }, true);
                    rx = FlowBtn(g, flowBar, L.T("Open a script…"), rx, y, false, FlowImportMenu, true);
                    int on = flowInfos.Count(f => f.M.On); var nx = flowInfos.Where(f => f.M.On && f.Next != DateTime.MinValue).OrderBy(f => f.Next).FirstOrDefault();
                    string s = string.Format(L.T("{0} on"), on) + (nx != null ? " · " + string.Format(L.T("next: {0} at {1}"), nx.Name, MsWhen(nx.Next)) : "");
                    var ss = g.MeasureString(s, Draw.fSmall); g.DrawString(s, Draw.fSmall, mut, rx - ss.Width - 4 * S, y + 8 * S);
                }
                else if (flowView == "out")
                {
                    rx = FlowBtn(g, flowBar, L.T("Open the folder"), rx, y, false, delegate { try { Directory.CreateDirectory(Flows.OutDir); Program.Explorer("\"" + Flows.OutDir + "\""); } catch (IOException) { } }, true);
                    long by = Math.Max(0, flowKeptBytes); /* 21 Dec review: read with the runs, off the window's thread - not a walk of the folder each paint */ string s = string.Format(L.T("Kept {0} days · {1} of {2} MB"), Cfg.FlowKeepDays, Storage.Size(by), Cfg.FlowCapMb);
                    var ss = g.MeasureString(s, Draw.fSmall); g.DrawString(s, Draw.fSmall, mut, rx - ss.Width - 4 * S, y + 8 * S);
                    x = FlowBtn(g, flowBar, flowKeptFilter == "" ? L.T("All flows") + " ▾" : flowKeptFilter + " ▾", x, y, false, FlowKeptFilterMenu);
                    x = FlowBtn(g, flowBar, flowKeptFound ? "✓ " + L.T("Anything found") : L.T("Anything found"), x, y, false, delegate { flowKeptFound = !flowKeptFound; flowRuns.Invalidate(); flowBar.Invalidate(); });
                }
                else
                {
                    var live = flowLive; bool running = live != null && !live.Done;
                    rx = running ? FlowBtn(g, flowBar, L.T("Stop"), rx, y, false, delegate { FlowStop(); }, true) : FlowBtn(g, flowBar, L.T("Run") + " ▶", rx, y, true, delegate { FlowRunHere(); }, true);
                    rx = FlowBtn(g, flowBar, flowDirty ? L.T("Save") + " •" : L.T("Save"), rx, y, false, delegate { if (FlowSaveNow() != null) FlowFlash(L.T("Saved")); }, true);
                    rx = FlowSeg(g, flowBar, new[] { new[] { "steps", "Steps" }, new[] { "script", "Script" } }, flowScript ? "script" : "steps", rx - FlowSegW(g, new[] { "Steps", "Script" }) - 4 * S, y, v => { flowScript = v == "script"; FlowViewSet("build"); }) - FlowSegW(g, new[] { "Steps", "Script" }) - 24 * S;
                    // the name: click to rename
                    var nr = new RectangleF(x, y, Math.Max(120 * S, Math.Min(220 * S, rx - x - 90 * S)), 32 * S); Theme.Fill(g, nr, 8 * S, Theme.Card); Theme.Stroke(g, nr, 8 * S, Theme.Line, 1);
                    using (var nf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(flowName, Draw.fBodyB, ink, new RectangleF(nr.X + 10 * S, nr.Y + 7 * S, nr.Width - 20 * S, 20 * S), nf);
                    Act(flowBar, nr, delegate { FlowFieldEdit(flowBar, nr, flowName, false, v => { string n = Flows.SafeName(v); if (n == flowName) return; flowName = n; flowDirty = true; flowBar.Invalidate(); }); }, L.T("Name"));
                    x = nr.Right + 8 * S;
                    x = FlowBtn(g, flowBar, "", x, y, false, delegate { FlowUndoRedo(true); }, false, "back"); x = FlowBtn(g, flowBar, "", x, y, false, delegate { FlowUndoRedo(false); }, false, "go");
                    if (flowFlash != "" && (DateTime.UtcNow - flowFlashAt).TotalSeconds < 6) { var fs = g.MeasureString(flowFlash, Draw.fSmall); if (x + fs.Width < rx) g.DrawString(flowFlash, Draw.fSmall, mut, x, y + 8 * S); }
                }
            }
        }
        float FlowSegW(Graphics g, string[] items) { float w = 6 * S; foreach (var t in items) w += g.MeasureString(L.T(t), Draw.fSmall).Width + 28 * S; return w; }
        void FlowImportMenu()
        {
            var m = Menus.Make();
            foreach (var dir in new[] { "scripts", "flows" })
            {
                string d = Path.Combine(Program.DataDir, dir); if (!Directory.Exists(d)) continue;
                foreach (var f in Directory.GetFiles(d, "*.sh").OrderBy(z => z, StringComparer.OrdinalIgnoreCase).Take(60)) { string ff = f; m.Items.Add("/data/" + dir + "/" + Path.GetFileName(f), null, delegate { FlowImport(ff); }); }
            }
            foreach (var r in ShReadyScripts) { string nm = r[0], body = r[2]; m.Items.Add(L.T("Ready-made script:") + " " + nm, null, delegate { FlowNew(); flowName = Flows.SafeName(Path.GetFileNameWithoutExtension(nm)); Flows.Meta mm; flow = FlowParse(Flows.Split(body, out mm)); flowDirty = true; FlowViewSet("build"); }); }
            Menus.LetGo(m);   /* 20 Dec: each menu let go */
            m.Show(flowBar, flowBar.PointToClient(Cursor.Position));
        }
        void FlowImport(string f)
        {
            string why; string text = SafeRead(f, out why); if (text == null) { FlowFlash(why); return; }
            FlowNew(); Flows.Meta m; flow = FlowParse(Flows.Split(text, out m)); flowMeta = m; flowName = Flows.SafeName(Path.GetFileNameWithoutExtension(f)); flowDirty = true; flowSnap = FlowDoc(); FlowViewSet("build");
        }

        // ---------------------------------------------------------------- My flows: the person's flows and the ready-made ones
        void FlowInfosRead(bool now)
        {
            if (!now && Flows.Ver == flowInfosVer && Clock.Age(flowInfosAt).TotalSeconds < 20) return;
            flowInfosVer = Flows.Ver; flowInfosAt = DateTime.Now; flowInfos = Flows.List();
        }
        string flowReadyOpen = "";   /* the ready-made flow that is open */
        void PaintFlowList(Graphics g)
        {
            g.TranslateTransform(flowList.AutoScrollPosition.X, flowList.AutoScrollPosition.Y); Begin(flowList);
            float x = 24 * S, y = 18 * S, w = flowList.ClientSize.Width - 48 * S; var infos = flowInfos;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted))
            using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                float rowH = 50 * S; var card = new RectangleF(x, y, w, 40 * S + Math.Max(1, infos.Count) * rowH + 6 * S); Kit.Box(g, card, 14 * S);
                float c1 = card.X + 16 * S, c2 = card.X + w * 0.30f, c3 = card.X + w * 0.55f, c4 = card.Right - 230 * S, c5 = card.Right - 84 * S;
                g.DrawString(L.T("Flow"), Draw.fSmall, mut, c1, card.Y + 12 * S); g.DrawString(L.T("When it runs"), Draw.fSmall, mut, c2, card.Y + 12 * S); g.DrawString(L.T("Last run"), Draw.fSmall, mut, c3, card.Y + 12 * S); g.DrawString(L.T("Next"), Draw.fSmall, mut, c4, card.Y + 12 * S); g.DrawString(L.T("On"), Draw.fSmall, mut, c5, card.Y + 12 * S);
                float ry = card.Y + 38 * S;
                if (infos.Count == 0) g.DrawString(L.T("No flows yet. Pick a ready-made one below."), Draw.fSmall, mut, c1, ry + 16 * S);
                foreach (var f in infos)
                {
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, card.X + 12 * S, ry, card.Right - 12 * S, ry);
                    var tile = new RectangleF(c1, ry + 10 * S, 30 * S, 30 * S); Theme.Fill(g, tile, 8 * S, Theme.Soft); Glyphs.Draw(g, FlowWhenIcon(f.T), new RectangleF(tile.X + 7 * S, tile.Y + 7 * S, 16 * S, 16 * S), f.M.On ? Theme.Sub : Theme.Muted);
                    using (var nb = new SolidBrush(f.M.On ? Theme.Ink : Theme.Muted)) g.DrawString(f.Name, Draw.fBodyB, nb, new RectangleF(tile.Right + 10 * S, ry + 15 * S, c2 - tile.Right - 20 * S, 20 * S), nw);
                    g.DrawString(f.T.Say() + (f.M.By != "" ? " · " + string.Format(L.T("made by {0}"), f.M.By) : ""), Draw.fSmall, f.M.On ? sub : mut, new RectangleF(c2, ry + 16 * S, c3 - c2 - 12 * S, 18 * S), nw);
                    bool run = Flows.IsRunning(f.Name); int lv = f.S == null ? -1 : f.S.Lv;
                    string last = run ? L.T("running now…") : f.S == null || f.S.Last == DateTime.MinValue ? L.T("not run yet") : MsWhen(f.S.Last) + " · " + L.T(f.S.Said);
                    Draw.LvDot(g, run ? 3 : lv < 0 ? 3 : Math.Min(2, lv), c3, ry + 20 * S, 8 * S, 8 * S);
                    using (var lb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) g.DrawString(last, Draw.fSmall, run ? sub : lb, new RectangleF(c3 + 14 * S, ry + 16 * S, c4 - c3 - 26 * S, 18 * S), nw);
                    string nx = f.Next != DateTime.MinValue ? MsWhen(f.Next) : f.T.Kind == "manual" || !f.M.On ? "—" : string.Format(L.T("{0} of {1} runs today"), f.S == null || f.S.Day != DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ? 0 : f.S.Runs, f.M.Cap);
                    g.DrawString(nx, Draw.fSmall, mut, new RectangleF(c4, ry + 16 * S, c5 - c4 - 10 * S, 18 * S), nw);
                    var sw = new RectangleF(c5, ry + 15 * S, 34 * S, 20 * S); Theme.Fill(g, sw, 10 * S, f.M.On ? Theme.Blue : Theme.Line);
                    using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, f.M.On ? sw.Right - 18 * S : sw.X + 2 * S, sw.Y + 2 * S, 16 * S, 16 * S);
                    var f0 = f; Act(flowList, sw, delegate { FlowToggle(f0); }, f.M.On ? L.T("Turn off") : L.T("Turn on"));
                    var mr = new RectangleF(card.Right - 38 * S, ry + 12 * S, 26 * S, 26 * S); using (var mb = new SolidBrush(Theme.Sub)) g.DrawString("⋯", Draw.fBodyB, mb, mr.X + 4 * S, mr.Y + 2 * S);
                    Act(flowList, mr, delegate { FlowRowMenu(f0); }, L.T("More"));
                    Act(flowList, new RectangleF(card.X + 8 * S, ry + 4 * S, c5 - card.X - 16 * S, rowH - 8 * S), delegate { FlowOpen(f0.Name); }, f.Name);
                    ry += rowH;
                }
                y = card.Bottom + 22 * S;
                g.DrawString(L.T("Ready-made"), Draw.fBodyB, sub, x, y); y += 28 * S;
                // 26 Dec (Adeeb: "looks cluttered"): a ready-made one is its icon, its name and when it runs. A click opens it: what it does, and Use it
                int cols = w >= 900 * S ? 4 : w >= 640 * S ? 3 : 2; float gap = 12 * S, cw = (w - (cols - 1) * gap) / cols, ch = 64 * S;
                for (int i = 0; i < Flows.Ready.Length; i += cols)
                {
                    int open = -1;
                    for (int k = i; k < Math.Min(i + cols, Flows.Ready.Length); k++)
                    {
                        var r = Flows.Ready[k]; var t = Flows.Trig.Parse(r[1]) ?? new Flows.Trig(); string id = r[0], title = L.T(Flows.ReadyTitle(id)); bool on = flowReadyOpen == id; if (on) open = k;
                        var cr = new RectangleF(x + (k - i) * (cw + gap), y, cw, ch); Kit.Box(g, cr); if (on) Theme.Stroke(g, cr, Kit.RLg * S, Theme.BlueLine, 1.5f * S);
                        var tile = new RectangleF(cr.X + 14 * S, cr.Y + 15 * S, 34 * S, 34 * S); Theme.Fill(g, tile, 10 * S, Theme.Soft); Glyphs.Draw(g, FlowWhenIcon(t), new RectangleF(tile.X + 8 * S, tile.Y + 8 * S, 18 * S, 18 * S), Theme.BlueText);
                        float tx = tile.Right + 12 * S, tw = cr.Right - 12 * S - tx;
                        g.DrawString(title, Draw.fBodyB, ink, new RectangleF(tx, cr.Y + 13 * S, tw, 20 * S), nw); g.DrawString(t.Say(), Draw.fSmall, mut, new RectangleF(tx, cr.Y + 34 * S, tw, 18 * S), nw);
                        Act(flowList, cr, delegate { flowReadyOpen = flowReadyOpen == id ? "" : id; flowList.Invalidate(); }, title + ". " + t.Say());
                    }
                    y += ch + gap;
                    if (open < 0) continue;
                    var o = Flows.Ready[open]; string what = L.T(o[2]), uw = L.T("Use it"), oid = o[0]; float ub = g.MeasureString(uw, Draw.fBody).Width + 28 * S, ow = w - ub - 52 * S, oh = Draw.Measure(what, Draw.fBody, (int)ow).Height;
                    var or = new RectangleF(x, y, w, Math.Max(56 * S, oh + 28 * S)); Theme.Fill(g, or, Kit.RLg * S, Theme.BlueSoft); g.DrawString(what, Draw.fBody, sub, new RectangleF(x + 18 * S, y + (or.Height - oh) / 2, ow, oh + 4));
                    var ur = MkBtn(g, uw, or.Right - 18 * S - ub, y + (or.Height - 32 * S) / 2, true); Act(flowList, ur, delegate { flowReadyOpen = ""; FlowUseReady(oid); }, uw + ": " + L.T(Flows.ReadyTitle(oid)));
                    y = or.Bottom + gap;
                }
                y += 10 * S;
            }
            Need(flowList, y);
        }
        void FlowUseReady(string id)
        {
            try { string n = Flows.UseReady(id); if (n != null) { FlowInfosRead(true); FlowOpen(n); FlowFlash(L.T("Added to your flows - it's on. Change anything, then Save.")); } }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; FlowFlash(e.Message); }
        }
        void FlowToggle(Flows.Info f)
        {
            Flows.Meta m; string why; string body = Flows.Read(f.Name, out m, out why); if (body == null) { FlowFlash(why); return; }
            m.On = !m.On; if (m.On) m.By = "";   /* 21 Dec review: turned on by the person - it's theirs now, as in the side panel (an assistant's proposal can't overwrite it) */
            try { Flows.Save(f.Name, m, body); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; FlowFlash(e.Message); }
            if (f.Name == flowName) { flowMeta.On = m.On; if (m.On) flowMeta.By = ""; } FlowInfosRead(true); flowList.Invalidate(); flowBar.Invalidate();
        }
        void FlowRowMenu(Flows.Info f)
        {
            var m = Menus.Make();
            m.Items.Add(L.T("Run now"), null, delegate { string why = FlowStart(f.Name, L.T("pressed Run"), "", false, null); if (why != null) FlowFlash(why); flowList.Invalidate(); });
            m.Items.Add(L.T("Open"), null, delegate { FlowOpen(f.Name); });
            m.Items.Add(L.T("Its results"), null, delegate { flowKeptFilter = f.Name; FlowViewSet("out"); });
            m.Items.Add(L.T("Duplicate"), null, delegate { Flows.Meta mm; string why; string body = Flows.Read(f.Name, out mm, out why); if (body == null) return; string n = Flows.FreeName(f.Name + "-copy", "");   /* BUG-02: the old loop could test the same cut-off name forever */ mm.On = false; try { Flows.Save(n, mm, body); } catch (IOException e) { FlowFlash(e.Message); } FlowInfosRead(true); flowList.Invalidate(); });
            var del = new ToolStripMenuItem(L.T("Delete…")); del.DropDownItems.Add(L.T("Yes, delete this flow (its results stay)"), null, delegate { try { File.Delete(f.File); Flows.ForgetState(f.Name); } catch (IOException e) { FlowFlash(e.Message); } catch (UnauthorizedAccessException) { } FlowInfosRead(true); flowList.Invalidate(); }); m.Items.Add(del);
            Menus.LetGo(m);
            m.Show(flowList, flowList.PointToClient(Cursor.Position));
        }

        // ---------------------------------------------------------------- Build: When, the steps, Then
        sealed class FGap { public List<FBlock> L; public int I; public RectangleF R; }
        readonly Dictionary<FBlock, RectangleF> flowRows = new Dictionary<FBlock, RectangleF>(); readonly List<FGap> flowGaps = new List<FGap>();
        DateTime flowDragEnd = DateTime.MinValue;
        void FA(Control c, RectangleF r, Action a, string label = null) { Act(c, r, delegate { if ((DateTime.UtcNow - flowDragEnd).TotalMilliseconds > 350) a(); }, label); }
        void PaintFlowSteps(Graphics g)
        {
            g.TranslateTransform(flowCanvas.AutoScrollPosition.X, flowCanvas.AutoScrollPosition.Y); Begin(flowCanvas); flowRows.Clear(); flowGaps.Clear();
            float x = 24 * S, y = 16 * S, w = Math.Max(300 * S, flowCanvas.ClientSize.Width - 48 * S); var trig = Flows.Trig.Parse(flowMeta.When) ?? new Flows.Trig();
            // When
            var wr = new RectangleF(x, y, w, 56 * S); bool ws = flowCard == "when";
            Theme.Fill(g, wr, 12 * S, ws ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, wr, 12 * S, ws ? Theme.Blue : Theme.Line, ws ? 1.5f * S : 1);
            FlowTile(g, new RectangleF(wr.X + 12 * S, wr.Y + 11 * S, 34 * S, 34 * S), FlowWhenIcon(trig), ws);
            using (var mut = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink))
            {
                g.DrawString(L.T("When"), Draw.fSmall, mut, wr.X + 56 * S, wr.Y + 9 * S); g.DrawString(trig.Say(), Draw.fBodyB, ink, wr.X + 56 * S, wr.Y + 27 * S);
                string rt = !flowMeta.On ? (flowMeta.By != "" ? string.Format(L.T("Off - proposed by {0}, waits for you"), flowMeta.By) : L.T("Off")) : trig.Timed ? (flowMeta.Missed == "run" ? L.T("Missed (PC off)? Runs when it's next on") : L.T("Missed (PC off)? Skipped")) + " · " + L.T("not while gaming or in a call") : trig.Event ? FlowLimitWords(flowMeta, trig) : "";
                float tl = wr.X + 56 * S + Math.Max(g.MeasureString(trig.Say(), Draw.fBodyB).Width, g.MeasureString(L.T("When"), Draw.fSmall).Width) + 24 * S;
                using (var rb = new SolidBrush(!flowMeta.On ? Theme.LvText(1) : Theme.Muted)) using (var rf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                    if (wr.Right - 14 * S - tl > 80 * S) g.DrawString(rt, Draw.fSmall, rb, new RectangleF(tl, wr.Y + 6 * S, wr.Right - 14 * S - tl, wr.Height - 12 * S), rf);
            }
            FA(flowCanvas, wr, delegate { flowSel = null; flowCard = "when"; flowCanvas.Focus(); FlowAfterEdit(false); }, L.T("When"));
            y = wr.Bottom; y = FlowGapPaint(g, flow, 0, x + w / 2, y);
            y = PaintFlowBlocks(g, flow, x, y, w, 0);
            if (flow.Count == 0) using (var mut = new SolidBrush(Theme.Muted)) { g.DrawString(L.T("No steps yet - press + to add the first one."), Draw.fSmall, mut, x + w / 2 + 20 * S, y - 26 * S); }
            // Then
            float thenH = 66 * S; { float cx0 = x + 56 * S; foreach (var o in FlowOuts) { float cw0 = g.MeasureString((flowMeta.Out.Contains(o[0]) ? "✓ " : "") + L.T(o[1]), Draw.fSmall).Width + 18 * S; if (cx0 + cw0 > x + w - 10 * S && cx0 > x + 56 * S) { cx0 = x + 56 * S; thenH += 32 * S; } cx0 += cw0 + 6 * S; } thenH += 36 * S; }
            var tr = new RectangleF(x, y, w, thenH); bool ts = flowCard == "then";
            Theme.Fill(g, tr, 12 * S, ts ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, tr, 12 * S, ts ? Theme.Blue : Theme.Line, ts ? 1.5f * S : 1);
            FlowTile(g, new RectangleF(tr.X + 12 * S, tr.Y + 11 * S, 34 * S, 34 * S), "star", ts);
            using (var mut = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink))
            {
                g.DrawString(L.T("Then"), Draw.fSmall, mut, tr.X + 56 * S, tr.Y + 9 * S); g.DrawString(L.T("Keep the results"), Draw.fBodyB, ink, tr.X + 56 * S, tr.Y + 27 * S);
                string rt = string.Format(L.T("/data/flow-output · kept {0} days"), Cfg.FlowKeepDays); var rs = g.MeasureString(rt, Draw.fSmall); g.DrawString(rt, Draw.fSmall, mut, tr.Right - 14 * S - rs.Width, tr.Y + 20 * S);
                float cx = tr.X + 56 * S, cy = tr.Y + 56 * S;
                foreach (var o in FlowOuts)
                {
                    bool on = flowMeta.Out.Contains(o[0]); string t = (on ? "✓ " : "") + L.T(o[1]); var cs = g.MeasureString(t, Draw.fSmall);
                    if (cx + cs.Width + 18 * S > tr.Right - 10 * S && cx > tr.X + 56 * S) { cx = tr.X + 56 * S; cy += 32 * S; }
                    var cr = new RectangleF(cx, cy, cs.Width + 18 * S, 26 * S);
                    Theme.Fill(g, cr, 8 * S, on ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, cr, 8 * S, on ? Theme.Blue : Theme.Line, 1);
                    using (var cb = new SolidBrush(on ? Theme.BlueText : Theme.Sub)) g.DrawString(t, Draw.fSmall, cb, cr.X + 9 * S, cr.Y + (cr.Height - cs.Height) / 2);
                    string k = o[0]; FA(flowCanvas, cr, delegate { FlowWillChange(); if (flowMeta.Out.Contains(k)) flowMeta.Out.Remove(k); else flowMeta.Out.Add(k); FlowChanged(); }, L.T(o[1])); cx = cr.Right + 6 * S;
                }
            }
            FA(flowCanvas, new RectangleF(tr.X, tr.Y, tr.Width, 52 * S), delegate { flowSel = null; flowCard = "then"; flowCanvas.Focus(); FlowAfterEdit(false); }, L.T("Then"));
            y = tr.Bottom + 30 * S;
            // dragging: where it would land
            if (flowDragging && flowDragTo != null) using (var dp = new Pen(Theme.Blue, 3 * S)) { var gr = flowDragTo.R; g.DrawLine(dp, gr.X - 60 * S, gr.Y + gr.Height / 2, gr.Right + 60 * S, gr.Y + gr.Height / 2); }
            SetNeed(flowCanvas, new Size(0, (int)y));
        }
        static readonly string[][] FlowOuts = { new[] { "html", "Report (HTML)" }, new[] { "json", "Results for agents (JSON)" }, new[] { "pdf", "PDF" }, new[] { "csv", "CSV" }, new[] { "history", "A line in History if something's found" } };
        void FlowTile(Graphics g, RectangleF r, string icon, bool sel) { Theme.Fill(g, r, 9 * S, sel ? Theme.Card : Theme.Soft); Glyphs.Draw(g, icon, new RectangleF(r.X + r.Width * 0.24f, r.Y + r.Height * 0.24f, r.Width * 0.52f, r.Height * 0.52f), sel ? Theme.BlueText : Theme.Sub); }
        // the joint between two steps: a line and a + that adds a step there
        float FlowGapPaint(Graphics g, List<FBlock> list, int at, float cx, float y)
        {
            float h = 30 * S; using (var lp = new Pen(Theme.Line, 2 * S)) g.DrawLine(lp, cx, y, cx, y + h);
            var pr = new RectangleF(cx - 11 * S, y + h / 2 - 11 * S, 22 * S, 22 * S); bool here = flowPickAt != null && flowPickAt.L == list && flowPickAt.I == at;
            Theme.Fill(g, pr, 11 * S, here ? Theme.Blue : Theme.Card); Theme.Stroke(g, pr, 11 * S, here ? Theme.Blue : Theme.Line, 1);
            Kit.Icon(g, "plus", new RectangleF(pr.X + 4 * S, pr.Y + 4 * S, 14 * S, 14 * S), here ? Theme.OnBlue : Theme.Sub);
            var gap = new FGap { L = list, I = at, R = new RectangleF(cx - 40 * S, y, 80 * S, h) }; flowGaps.Add(gap);
            FA(flowCanvas, pr, delegate { FlowPicker(gap); }, L.T("Add a step here"));
            return y + h;
        }
        float PaintFlowBlocks(Graphics g, List<FBlock> l, float x, float y, float w, int depth)
        {
            for (int i = 0; i < l.Count; i++)
            {
                var b = l[i]; y = PaintFlowBlock(g, b, x, y, w, depth);
                y = FlowGapPaint(g, l, i + 1, x + w / 2, y);
            }
            return y;
        }
        float PaintFlowBlock(Graphics g, FBlock b, float x, float y, float w, int depth)
        {
            var tool = FlowTool(b); bool sel = b == flowSel; Flows.Step st = FlowStepOf(b);
            bool dragged = flowDragging && flowDragFrom == b;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (b.Kind == "note")
                {
                    int lines = Math.Min(4, (b.Text ?? "").Split('\n').Length); var r = new RectangleF(x, y, w, (14 + 18 * lines) * S);
                    if (sel) { Theme.Fill(g, r, 10 * S, Theme.BlueSoft); Theme.Stroke(g, r, 10 * S, Theme.Blue, 1); }
                    g.DrawString(b.Text, Draw.fSmall, mut, new RectangleF(r.X + 12 * S, r.Y + 7 * S, r.Width - 24 * S, r.Height - 8 * S));
                    flowRows[b] = r; FlowBlockAct(b, r); return r.Bottom;
                }
                if (!b.Box)
                {
                    var r = new RectangleF(x, y, w, 52 * S); bool run = st != null && flowLive != null && !flowLive.Done && flowLive.Cur == st.N;
                    Color bg = sel || run ? Theme.BlueSoft : Theme.Card, bd = sel || run ? Theme.Blue : st != null && st.State == 1 ? Theme.LvSoft(1) : Theme.Line;
                    if (dragged || b.Off) bg = Theme.Soft;
                    Theme.Fill(g, r, 12 * S, bg); Theme.Stroke(g, r, 12 * S, bd, sel || run ? 1.5f * S : 1);
                    FlowTile(g, new RectangleF(r.X + 12 * S, r.Y + 10 * S, 32 * S, 32 * S), FlowIcon(b, tool), sel);
                    bool hasStatus = b.Off || st != null && flowLive != null || r.Width >= 420 * S;
                    float tx = r.X + 56 * S, tw = r.Width - 56 * S - (hasStatus ? Math.Min(170 * S, r.Width * 0.34f) : 0) - 12 * S;
                    using (var tb = new SolidBrush(b.Off ? Theme.Muted : Theme.Ink)) g.DrawString(FlowTitle(b), Draw.fBodyB, tb, new RectangleF(tx, r.Y + 8 * S, tw, 20 * S), nw);
                    string line = b.Kind == "say" ? "\"" + b.Text + "\"" : FlowLine(b); g.DrawString(line, b.Kind == "say" ? Draw.fSmall : Draw.fMonoS, mut, new RectangleF(tx, r.Y + 28 * S, tw, 18 * S), nw);
                    FlowStatus(g, b, st, r, tool);
                    flowRows[b] = r; FlowBlockAct(b, r); return r.Bottom;
                }
                // a box: its header, then what's inside (If: its two ways side by side when there's room)
                var hr = new RectangleF(x, y, w, 46 * S); string kind = b.Kind;
                using (var bgp = Theme.Round(new RectangleF(x, y, w, 46 * S), 12 * S)) { }
                bool selB = sel; Theme.Fill(g, hr, 12 * S, selB ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, hr, 12 * S, selB ? Theme.Blue : Theme.Line, selB ? 1.5f * S : 1);
                FlowTile(g, new RectangleF(hr.X + 10 * S, hr.Y + 8 * S, 30 * S, 30 * S), FlowIcon(b, null), selB);
                g.DrawString(FlowTitle(b), Draw.fBodyB, ink, new RectangleF(hr.X + 50 * S, hr.Y + 13 * S, w - 230 * S, 20 * S), nw);
                FlowStatus(g, b, st, hr, null);
                flowRows[b] = hr; FlowBlockAct(b, hr);
                float yy = hr.Bottom + 8 * S;
                if (kind == "if" && depth < FlowMaxDepth)
                {
                    string src, what, own; FlowCond(b, out src, out what, out own); var ways = FlowWays(what);
                    if (b.Else == null) b.Else = new List<FBlock>();
                    bool side = w >= 560 * S; float lw = side ? (w - 12 * S) / 2 : w;
                    float ya = FlowLane(g, b, b.Kids, ways[0], 1, x, yy, lw, depth), yb;
                    if (side) yb = FlowLane(g, b, b.Else, ways[1], 0, x + lw + 12 * S, yy, lw, depth);
                    else yb = FlowLane(g, b, b.Else, ways[1], 0, x, ya + 8 * S, lw, depth);
                    return Math.Max(ya, yb);
                }
                // Repeat / Each: the steps inside, a little in
                float ind = w > 360 * S ? 26 * S : 0;
                using (var lp = new Pen(Theme.Line, 2 * S)) { }
                float y0 = yy - 8 * S; yy = FlowGapPaint(g, b.Kids, 0, x + ind + (w - ind) / 2, yy - 8 * S);
                yy = PaintFlowBlocks(g, b.Kids, x + ind, yy, w - ind, depth + 1);
                using (var rp = new Pen(Theme.Line2, 2 * S)) g.DrawLine(rp, x + 12 * S, y0, x + 12 * S, yy - 6 * S);
                return yy - 4 * S;
            }
        }
        float FlowLane(Graphics g, FBlock owner, List<FBlock> list, string label, int which, float x, float y, float w, int depth)
        {
            var st = FlowStepOf(owner); bool taken = st != null && st.Branch != "" && (st.Branch == "yes") == (which == 1), skipped = st != null && st.Branch != "" && !taken;
            float y0 = y; float inner = 10 * S;
            // measure by painting into the lane, then draw the lane's ground under it (painted after - a light frame only)
            using (var lb = new SolidBrush(taken ? Theme.LvText(0) : skipped ? Theme.Muted : which == 1 ? Theme.LvText(1) : Theme.LvText(0))) g.DrawString(label + (skipped ? " · " + L.T("skipped") : ""), Draw.fSmall, lb, x + inner, y + 8 * S);
            float yy = y + 26 * S;
            yy = FlowGapPaint(g, list, 0, x + w / 2, yy - 6 * S);
            yy = PaintFlowBlocks(g, list, x + inner, yy, w - 2 * inner, depth + 1);
            var lane = new RectangleF(x, y0, w, yy - y0 + 4 * S);
            using (var pen = new Pen(taken ? Theme.Blue : Theme.Line2, 1)) using (var path = Theme.Round(lane, 10 * S)) g.DrawPath(pen, path);
            return lane.Bottom + 6 * S;
        }
        void FlowStatus(Graphics g, FBlock b, Flows.Step st, RectangleF r, Tool tool)
        {
            string top = "", bot = ""; int lv = 3; Color tc = Theme.Muted;
            if (b.Off) top = L.T("skipped for now");
            else if (st != null && flowLive != null)
            {
                bool running = !flowLive.Done && flowLive.Cur == st.N;
                if (running) { top = L.T("Running"); lv = -2; bot = st.Summary; }
                else if (st.State >= 0) { top = L.T(Flows.StateWord(st.State)); lv = st.State == 4 ? 3 : Math.Min(2, st.State == 3 ? 2 : st.State); bot = (st.Secs > 0 ? st.Secs.ToString("0.0", CultureInfo.CurrentCulture) + " s" : "") + (st.Summary != "" ? " · " + st.Summary : ""); tc = lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink; }
                else if (!flowLive.Done) top = L.T("Waiting");
            }
            else top = r.Width < 420 * S ? "" : tool != null ? L.T("Check") : b.Kind == "if" ? L.T("Decide") : b.Box ? "" : b.Kind == "cmd" ? L.T("Terminal line") : "";
            if (top == "") return;
            using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, Alignment = StringAlignment.Far })
            {
                float rw = Math.Min(160 * S, r.Width * 0.34f), rx = r.Right - 14 * S - rw;
                if (lv != 3) { var dc = lv == -2 ? Theme.Blue : Theme.Lv(lv); using (var db = new SolidBrush(dc)) g.FillEllipse(db, r.Right - 14 * S - g.MeasureString(top, Draw.fBodyB).Width - 14 * S, r.Y + (bot != "" ? 12 : r.Height / S / 2 - 4) * S, 8 * S, 8 * S); }
                using (var tb = new SolidBrush(lv == -2 ? Theme.BlueText : st != null && st.State >= 0 ? tc : Theme.Muted)) g.DrawString(top, st != null ? Draw.fBodyB : Draw.fSmall, tb, new RectangleF(rx, r.Y + (bot != "" ? 7 : r.Height / S / 2 - 9) * S, rw, 20 * S), nw);
                if (bot != "") using (var bb = new SolidBrush(Theme.Muted)) g.DrawString(bot, Draw.fSmall, bb, new RectangleF(rx - 20 * S, r.Y + 27 * S, rw + 20 * S, 18 * S), nw);
            }
        }
        void FlowBlockAct(FBlock b, RectangleF r) { var b2 = b; FA(flowCanvas, r, delegate { flowSel = b2; flowCard = ""; flowCanvas.Focus(); FlowAfterEdit(false); }, FlowTitle(b)); }

        // ---------------------------------------------------------------- keys, drag, insert, move
        void FlowKey(object s, KeyEventArgs e)
        {
            var all = FlowFlat(); int i = flowSel == null ? -1 : all.IndexOf(flowSel);
            if (e.Control && e.KeyCode == Keys.Z) { FlowUndoRedo(true); e.Handled = true; }
            else if (e.Control && (e.KeyCode == Keys.Y || e.Shift && e.KeyCode == Keys.Z)) { FlowUndoRedo(false); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.S) { if (FlowSaveNow() != null) FlowFlash(L.T("Saved")); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.D && flowSel != null) { FlowDuplicate(flowSel); e.Handled = true; }
            else if (e.KeyCode == Keys.Down && !e.Control) { if (all.Count > 0) { flowSel = all[Math.Min(all.Count - 1, i + 1)]; flowCard = ""; } FlowAfterEdit(false); e.Handled = true; }
            else if (e.KeyCode == Keys.Up && !e.Control) { if (all.Count > 0) { flowSel = all[Math.Max(0, i - 1)]; flowCard = ""; } FlowAfterEdit(false); e.Handled = true; }
            else if (e.Control && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) && flowSel != null) { FlowMove(flowSel, e.KeyCode == Keys.Up ? -1 : 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete && flowSel != null) { FlowDelete(flowSel); e.Handled = true; }
            else if (e.KeyCode == Keys.Insert || e.KeyCode == Keys.Enter && flowSel == null) { var par = flowSel != null ? FlowParent(flowSel) : flow; FlowPicker(new FGap { L = par ?? flow, I = flowSel != null && par != null ? par.IndexOf(flowSel) + 1 : flow.Count }); e.Handled = true; }
        }
        void FlowMove(FBlock b, int d)
        {
            var par = FlowParent(b); if (par == null) return; int i = par.IndexOf(b), j = i + d; if (j < 0 || j >= par.Count) return;
            FlowWillChange(); par.RemoveAt(i); par.Insert(j, b); FlowChanged();
        }
        void FlowDelete(FBlock b) { var par = FlowParent(b); if (par == null) return; FlowWillChange(); int i = par.IndexOf(b); par.Remove(b); flowSel = par.Count == 0 ? null : par[Math.Min(i, par.Count - 1)]; FlowChanged(); }
        void FlowDuplicate(FBlock b)
        {
            var par = FlowParent(b); if (par == null) return; var copy = FlowParse(FlowScript(new List<FBlock> { b }));
            if (copy.Count == 0 || FlowLevel(b) + FlowDepthOf(b) > FlowMaxDepth) return;
            FlowWillChange(); par.InsertRange(par.IndexOf(b) + 1, copy); flowSel = copy[0]; FlowChanged();
        }
        static int FlowDepthOf(FBlock b) { int d = 0; foreach (var k in b.Kids.Concat(b.Else ?? new List<FBlock>())) d = Math.Max(d, FlowDepthOf(k)); return b.Box ? d + 1 : 0; }
        void FlowInsertAt(FGap gap, FBlock b)
        {
            if (gap == null || gap.L == null) gap = new FGap { L = flow, I = flow.Count };
            var owner = FlowFlat().FirstOrDefault(z => z.Kids == gap.L || z.Else == gap.L); int lvl = owner == null ? 1 : FlowLevel(owner) + 1;
            if (b.Box && lvl + FlowDepthOf(b) - 1 > FlowMaxDepth) { FlowFlash(L.T("That would nest too deep.")); return; }
            FlowWillChange(); gap.L.Insert(Math.Max(0, Math.Min(gap.L.Count, gap.I)), b); flowSel = b; flowCard = ""; FlowChanged(); flowCanvas.Focus();
        }
        // drag a step to another joint (its own inside excluded)
        FBlock flowDragFrom; bool flowDragging; FGap flowDragTo; Point flowDragDown;
        void FlowMouseDown(object s, MouseEventArgs e)
        {
            flowCanvas.Focus(); FlowEndEdit(true); if (e.Button != MouseButtons.Left) return;
            var p = new PointF(e.X - flowCanvas.AutoScrollPosition.X, e.Y - flowCanvas.AutoScrollPosition.Y);
            flowDragFrom = flowRows.Where(kv => kv.Value.Contains(p)).Select(kv => kv.Key).LastOrDefault(); flowDragDown = e.Location; flowDragging = false;
        }
        void FlowMouseMove(object s, MouseEventArgs e)
        {
            if (flowDragFrom == null || e.Button != MouseButtons.Left) return;
            if (!flowDragging && Math.Abs(e.X - flowDragDown.X) + Math.Abs(e.Y - flowDragDown.Y) < 8) return;
            flowDragging = true; flowCanvas.Cursor = Cursors.SizeAll;
            float py = e.Y - flowCanvas.AutoScrollPosition.Y, px = e.X - flowCanvas.AutoScrollPosition.X;
            var from = flowDragFrom; var parent = FlowParent(from);
            flowDragTo = flowGaps.Where(gp => !(from.Box && FlowInside(from, gp.L)) && !(gp.L == parent && (gp.I == parent.IndexOf(from) || gp.I == parent.IndexOf(from) + 1)))
                .OrderBy(gp => Math.Abs(gp.R.Y + gp.R.Height / 2 - py) + Math.Abs(gp.R.X + gp.R.Width / 2 - px) * 0.25f).FirstOrDefault();
            flowCanvas.Invalidate();
        }
        void FlowMouseUp(object s, MouseEventArgs e)
        {
            if (flowDragging)
            {
                flowDragEnd = DateTime.UtcNow; flowCanvas.Cursor = Cursors.Default; var to = flowDragTo; var b = flowDragFrom; flowDragging = false; flowDragFrom = null; flowDragTo = null;
                if (to != null && b != null)
                {
                    var par = FlowParent(b); var owner = FlowFlat().FirstOrDefault(z => z.Kids == to.L || z.Else == to.L); int lvl = owner == null ? 1 : FlowLevel(owner) + 1;
                    if (par != null && !(b.Box && lvl + FlowDepthOf(b) - 1 > FlowMaxDepth))
                    {
                        FlowWillChange(); int at = to.I; if (par == to.L && par.IndexOf(b) < at) at--; par.Remove(b); to.L.Insert(Math.Max(0, Math.Min(to.L.Count, at)), b); flowSel = b; FlowChanged();
                    }
                }
                flowCanvas.Invalidate(); return;
            }
            flowDragFrom = null;
        }

        // ---------------------------------------------------------------- the + : add a step (search the tools, or a step that steers)
        FGap flowPickAt;
        static readonly string[][] FlowPickGroups = {
            new[] { "net", "Network", "SPEED,PATH,YOUR NETWORK,ON YOUR NETWORK,DNS AND WEB,NAMES,WEB,WHY DOES IT FAIL?,OVER TIME" },
            new[] { "pc", "My PC", "THE PC,WINDOWS,INSIDE WINDOWS,HARDWARE NERDS,PARTS & LINKS" },
            new[] { "sec", "Security", "CERTS,KEYS" }, new[] { "game", "Gaming", "GAMING" }, new[] { "eng", "Engineers", "ENG,LAB,SNMP,REMOTE,PROTOCOLS,CALC" }, new[] { "all", "All tools", "" } };
        void FlowPicker(FGap gap)
        {
            if (shTools == null) shTools = Tools2(); FlowEndEdit(true); flowPickAt = gap; flowCanvas.Invalidate();
            var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, BackColor = Theme.Line, Size = new Size(Sc(620), Sc(470)), KeyPreview = true, Padding = new Padding(1) };
            var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page };
            var box = new RoundBox(Sc(586), Draw.fInput, L.T("Search: ping, names, speed, ports, an app… or type any Terminal line")) { Location = new Point(Sc(16), Sc(14)) };
            var list = new DB { Location = new Point(Sc(1), Sc(62)), Size = new Size(Sc(616), Sc(404)), BackColor = Theme.Card, AutoScroll = true };
            host.Controls.Add(list); host.Controls.Add(box); f.Controls.Add(host);
            string grp = "net"; int hi = 0; var shown = new List<Tool>(); bool done = false;
            Action<FBlock> add = nb => { if (done) return; done = true; f.Close(); FlowInsertAt(gap, nb); };
            Action<Tool> addTool = t => { var ex = Examples.Get(t.Id); add(new FBlock { Kind = "cmd", Text = t.Id + (ex != null && ex.In.Length > 0 ? " " + string.Join(" ", ex.In.Where(z => !string.IsNullOrEmpty(z)).Select(FlowQuote)) : "") }); };
            list.Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics; Prep(g); g.TranslateTransform(list.AutoScrollPosition.X, list.AutoScrollPosition.Y); Begin(list);
                float x = 15 * S, y = 4 * S, w = list.ClientSize.Width - 30 * S; string q = box.Box.Text.Trim();
                // the groups
                float cx = x;
                foreach (var gr in FlowPickGroups)
                {
                    string t = L.T(gr[1]); var ts = g.MeasureString(t, Draw.fSmall); var cr = new RectangleF(cx, y, ts.Width + 22 * S, 28 * S); bool on = q == "" && gr[0] == grp;
                    Theme.Fill(g, cr, 14 * S, on ? Theme.Ink : Theme.Soft); using (var tb = new SolidBrush(on ? Theme.Card : Theme.Ink)) g.DrawString(t, Draw.fSmall, tb, cr.X + 11 * S, cr.Y + (cr.Height - ts.Height) / 2);
                    string id = gr[0]; Act(list, cr, delegate { grp = id; box.Box.Text = ""; hi = 0; list.AutoScrollPosition = Point.Empty; list.Invalidate(); }, t); cx = cr.Right + 6 * S;
                }
                y += 38 * S;
                var gset = FlowPickGroups.First(z => z[0] == grp)[2].Split(',');
                shown = shTools.Where(t => q != "" ? (t.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || L.T(t.Title).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || t.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) : grp == "all" || gset.Contains(t.Kind ?? t.Group)).Take(q != "" ? 40 : 120).ToList();
                if (hi >= shown.Count) hi = Math.Max(0, shown.Count - 1);
                float cw = (w - 8 * S) / 2, rh = 46 * S;
                using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    if (q != "") { var lr = new RectangleF(x, y, w, 40 * S); Theme.Fill(g, lr, 9 * S, shown.Count == 0 ? Theme.BlueSoft : Theme.Soft); g.DrawString(string.Format(L.T("Add as a Terminal line: {0}"), q), Draw.fSmall, ink, new RectangleF(lr.X + 12 * S, lr.Y + 11 * S, lr.Width - 24 * S, 18 * S), nw); string line = q; Act(list, lr, delegate { add(FlowOneLine(line)); }); y += 46 * S; }
                    for (int i = 0; i < shown.Count; i++)
                    {
                        var t = shown[i]; var r = new RectangleF(x + (i % 2) * (cw + 8 * S), y + (i / 2) * rh, cw, rh - 4 * S);
                        if (i == hi) Theme.Fill(g, r, 9 * S, Theme.BlueSoft);
                        var tile = new RectangleF(r.X + 8 * S, r.Y + 7 * S, 28 * S, 28 * S); Theme.Fill(g, tile, 7 * S, Theme.Soft); Glyphs.Draw(g, FlowIcon(new FBlock(), t), new RectangleF(tile.X + 6 * S, tile.Y + 6 * S, 16 * S, 16 * S), Theme.Sub);
                        g.DrawString(L.T(t.Title), Draw.fBodyB, ink, new RectangleF(tile.Right + 8 * S, r.Y + 5 * S, r.Width - 50 * S, 19 * S), nw);
                        g.DrawString(t.Id + (t.Inputs.Length > 0 && t.Inputs[0] != "" ? " · " + BoxLabel(t.Inputs[0]) : ""), Draw.fSmall, mut, new RectangleF(tile.Right + 8 * S, r.Y + 23 * S, r.Width - 50 * S, 17 * S), nw);
                        var t0 = t; Act(list, r, delegate { addTool(t0); }, L.T(t.Title));
                    }
                    y += ((shown.Count + 1) / 2) * rh + 8 * S;
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, x, y, x + w, y); y += 10 * S;
                    g.DrawString(L.T("Steer the flow"), Draw.fSmall, mut, x, y); y += 22 * S;
                    float sx = x;
                    foreach (var k in new[] { new[] { "ifp", "If a step finds a problem" }, new[] { "ifl", "If it finds anything worth a look" }, new[] { "repeat", "Repeat" }, new[] { "each", "Each of these targets" }, new[] { "wait", "Wait" }, new[] { "say", "Show a message" }, new[] { "note", "Note" }, new[] { "exit", "Stop here" }, new[] { "flow", "Run another flow" } })
                    {
                        string t = L.T(k[1]); var ts = g.MeasureString(t, Draw.fSmall); if (sx + ts.Width + 20 * S > x + w) { sx = x; y += 34 * S; }
                        var cr = new RectangleF(sx, y, ts.Width + 20 * S, 28 * S); Theme.Fill(g, cr, 8 * S, Theme.Card); Theme.Stroke(g, cr, 8 * S, Theme.Line, 1);
                        g.DrawString(t, Draw.fSmall, ink, cr.X + 10 * S, cr.Y + (cr.Height - ts.Height) / 2);
                        string id = k[0];
                        Act(list, cr, delegate
                        {
                            switch (id)
                            {
                                case "ifp": add(new FBlock { Kind = "if", Text = "[ $LEVEL -ge 2 ]", Kids = new List<FBlock> { new FBlock { Kind = "say", Text = "something needs a look" } }, Else = new List<FBlock>() }); break;
                                case "ifl": add(new FBlock { Kind = "if", Text = "[ $LEVEL -ge 1 ]", Kids = new List<FBlock> { new FBlock { Kind = "say", Text = "worth a look" } }, Else = new List<FBlock>() }); break;
                                case "repeat": add(new FBlock { Kind = "repeat", Text = "3" }); break;
                                case "each": add(new FBlock { Kind = "each", Text = "s in example.com github.com" }); break;
                                case "wait": add(new FBlock { Kind = "wait", Text = "10" }); break;
                                case "say": add(new FBlock { Kind = "say", Text = "== the next part" }); break;
                                case "note": add(new FBlock { Kind = "note", Text = "what this part is for" }); break;
                                case "exit": add(new FBlock { Kind = "cmd", Text = "exit 0" }); break;
                                case "flow":
                                    {
                                        var others = Flows.List().Where(z => z.Name != flowName).ToList(); if (others.Count == 0) { FlowFlash(L.T("No other flow yet.")); break; }
                                        var mm = Menus.Make(); foreach (var o in others.Take(40)) { string n = o.Name; mm.Items.Add(n, null, delegate { add(new FBlock { Kind = "cmd", Text = "./" + n + ".sh" }); }); }
                                        Menus.LetGo(mm); mm.Show(list, list.PointToClient(Cursor.Position)); break;
                                    }
                            }
                        }, t);
                        sx = cr.Right + 6 * S;
                    }
                    y += 40 * S;
                    g.DrawString(L.T("↑ ↓ to move, Enter adds it here, Esc closes."), Draw.fSmall, mut, x, y); y += 26 * S;
                }
                SetNeed(list, new Size(0, (int)y));
            };
            Wire(list);
            box.Box.TextChanged += delegate { hi = 0; list.AutoScrollPosition = Point.Empty; list.Invalidate(); };
            f.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { f.Close(); e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { hi = Math.Min(Math.Max(0, shown.Count - 1), hi + 2); list.Invalidate(); e.Handled = true; }
                else if (e.KeyCode == Keys.Up) { hi = Math.Max(0, hi - 2); list.Invalidate(); e.Handled = true; }
                else if (e.KeyCode == Keys.Right) { hi = Math.Min(Math.Max(0, shown.Count - 1), hi + 1); list.Invalidate(); e.Handled = true; }
                else if (e.KeyCode == Keys.Left && box.Box.Text == "") { hi = Math.Max(0, hi - 1); list.Invalidate(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (shown.Count > 0 && hi < shown.Count) addTool(shown[hi]); else if (box.Box.Text.Trim() != "") add(FlowOneLine(box.Box.Text.Trim())); }
            };
            f.Deactivate += delegate { if (!done) { done = true; try { BeginInvoke((Action)f.Close); } catch (InvalidOperationException) { } } };
            f.FormClosed += delegate { flowPickAt = null; if (!flowCanvas.IsDisposed) flowCanvas.Invalidate(); try { BeginInvoke((Action)f.Dispose); } catch (InvalidOperationException) { f.Dispose(); } };
            var at = flowCanvas.PointToScreen(new Point((int)(gap.R.X + gap.R.Width / 2 + flowCanvas.AutoScrollPosition.X) - Sc(310), (int)(gap.R.Bottom + flowCanvas.AutoScrollPosition.Y) + Sc(4)));
            var wa = Screen.FromControl(this).WorkingArea; at.X = Math.Max(wa.X + 8, Math.Min(wa.Right - f.Width - 8, at.X)); if (at.Y + f.Height > wa.Bottom - 8) at.Y = Math.Max(wa.Y + 8, at.Y - f.Height - Sc(40));
            f.Location = at; Kit.Polish(f); f.Show(this); box.Box.Focus();
        }

        // ---------------------------------------------------------------- the right panel: the picked step (or When, Then, or this run)
        void PaintFlowSide(Graphics g)
        {
            g.TranslateTransform(flowSide.AutoScrollPosition.X, flowSide.AutoScrollPosition.Y); Begin(flowSide);
            float x = 18 * S, y = 18 * S, w = flowSide.ClientSize.Width - 36 * S;
            using (var ln = new Pen(Theme.Line)) g.DrawLine(ln, 0, 0, 0, Math.Max(flowSide.Height, 2000));
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            {
                var live = flowLive;
                if (live != null && (!live.Done || flowSel == null && flowCard == "")) { y = PaintFlowRunSide(g, live, x, y, w); Need(flowSide, y); return; }
                if (flowCard == "when") { y = PaintFlowWhenSide(g, x, y, w); Need(flowSide, y); return; }
                if (flowCard == "then") { y = PaintFlowThenSide(g, x, y, w); Need(flowSide, y); return; }
                var b = flowSel;
                if (b == null || FlowParent(b) == null)
                {
                    g.DrawString(L.T("Pick a step to change it, or press + to add one."), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S)); y += 50 * S;
                    g.DrawString(L.T("Drag a step to move it. Ctrl+Z undoes, Ctrl+D duplicates, Delete removes."), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S)); y += 50 * S;
                    Need(flowSide, y); return;
                }
                var all = FlowFlat().Where(z => z.Kind != "note").ToList(); int n = all.IndexOf(b) + 1; var tool = FlowTool(b);
                if (n > 0) { g.DrawString(string.Format(L.T("Step {0} of {1}"), n, all.Count), Draw.fSmall, mut, x, y); y += 18 * S; }
                g.DrawString(FlowTitle(b), Draw.fHead, ink, new RectangleF(x, y, w, 52 * S)); y += Math.Min(52 * S, g.MeasureString(FlowTitle(b), Draw.fHead, (int)w).Height) + 6 * S;
                if (tool != null) { string what = ToolWhat(tool.Id, L.T(tool.Title), tool.Group); int cut = what.IndexOf(" Use it for", StringComparison.Ordinal); if (cut < 0) cut = what.IndexOf(" Returns rows", StringComparison.Ordinal); if (cut > 0) what = what.Substring(0, cut); var ws = g.MeasureString(what, Draw.fSmall, (int)w); g.DrawString(what, Draw.fSmall, sub, new RectangleF(x, y, w, Math.Min(ws.Height, 90 * S) + 2)); y += Math.Min(ws.Height, 90 * S) + 10 * S; }
                switch (b.Kind)
                {
                    case "cmd":
                        if (tool != null)
                        {
                            var args = FlowArgs(b.Text).Skip(1).ToList();
                            for (int i = 0; i < tool.Inputs.Length && i < 6; i++)
                            {
                                if (tool.Inputs[i] == "") continue; int ii = i;
                                string v = i < args.Count ? (args[i] == "-" ? "" : args[i]) : "";
                                if (i == tool.Inputs.Length - 1 && args.Count > tool.Inputs.Length) v = string.Join(" ", args.Skip(i));
                                y = FlowSideField(g, x, y, w, L.T(BoxLabel(tool.Inputs[i])), v, false, nv => { var a2 = FlowArgs(b.Text).Skip(1).ToList(); while (a2.Count <= ii) a2.Add(""); a2[ii] = nv.Trim(); while (a2.Count > 0 && a2[a2.Count - 1] == "") a2.RemoveAt(a2.Count - 1); b.Text = tool.Id + (a2.Count > 0 ? " " + string.Join(" ", a2.Select(FlowQuote)) : ""); });
                            }
                        }
                        y = FlowSideField(g, x, y, w, L.T("As a Terminal line"), b.Text, false, nv => { b.Text = nv.Trim(); }, true);
                        break;
                    case "say": y = FlowSideField(g, x, y, w, L.T("Message"), b.Text, false, nv => { b.Text = nv; }); break;
                    case "note": y = FlowSideField(g, x, y, w, L.T("Note"), b.Text, true, nv => { b.Text = nv.Replace("\r", ""); }); break;
                    case "wait":
                        y = FlowSideField(g, x, y, w, L.T("Seconds"), b.Text, false, nv => { b.Text = Regex.IsMatch(nv.Trim(), @"^\d+(\.\d+)?$") ? nv.Trim() : "5"; });
                        y = FlowChips(g, x, y, w, new[] { "5", "10", "30", "60" }, b.Text, v => { FlowWillChange(); b.Text = v; FlowChanged(); }); break;
                    case "set":
                        {
                            int eq = (b.Text ?? "").IndexOf('='); string nm = eq > 0 ? b.Text.Substring(0, eq) : "NAME", vl = eq > 0 ? b.Text.Substring(eq + 1).Trim('"') : "";
                            y = FlowSideField(g, x, y, w, L.T("Name"), nm, false, nv => { string n2 = Regex.Replace(nv.Trim(), @"[^A-Za-z0-9_]", ""); if (n2 == "" || char.IsDigit(n2[0])) n2 = "NAME"; int e2 = b.Text.IndexOf('='); b.Text = n2 + "=" + (e2 > 0 ? b.Text.Substring(e2 + 1) : "\"\""); });
                            y = FlowSideField(g, x, y, w, L.T("Value"), vl, false, nv => { int e2 = b.Text.IndexOf('='); b.Text = (e2 > 0 ? b.Text.Substring(0, e2) : "NAME") + "=\"" + nv.Replace("\"", "") + "\""; }); break;
                        }
                    case "repeat": y = FlowSideField(g, x, y, w, L.T("How many times (1-500)"), b.Text, false, nv => { int k; b.Text = int.TryParse(nv.Trim(), out k) ? Math.Max(1, Math.Min(500, k)).ToString(CultureInfo.InvariantCulture) : "3"; }); break;
                    case "each":
                        {
                            var m = Regex.Match(b.Text ?? "", @"^(\w+)\s+in\s+(.*)$"); string vn = m.Success ? m.Groups[1].Value : "s", list = m.Success ? m.Groups[2].Value : "";
                            y = FlowSideField(g, x, y, w, L.T("Targets (spaces between them)"), list, false, nv => { b.Text = vn + " in " + Regex.Replace(nv.Trim(), @"[;&|`]", " "); });
                            y = FlowSideField(g, x, y, w, L.T("Each one is called"), "$" + vn, false, nv => { string v2 = Regex.Replace(nv.Trim().TrimStart('$'), @"[^A-Za-z0-9_]", ""); if (v2 == "" || char.IsDigit(v2[0])) v2 = "s"; var mm = Regex.Match(b.Text ?? "", @"^\w+\s+in\s+(.*)$"); b.Text = v2 + " in " + (mm.Success ? mm.Groups[1].Value : "example.com"); });
                            break;
                        }
                    case "if":
                        {
                            string src, what, own; FlowCond(b, out src, out what, out own);
                            g.DrawString(L.T("Look at"), Draw.fSmall, mut, x, y); y += 20 * S;
                            y = FlowChips(g, x, y, w, new[] { "step|" + L.T("the step before"), "own|" + L.T("a check of its own") }, src, v => { FlowWillChange(); b.Text = FlowCondText(v, v == "step" ? "problem" : "works", own == "" ? "ping 1.1.1.1 3" : own); FlowChanged(); });
                            g.DrawString(L.T("Go the Yes way when it"), Draw.fSmall, mut, x, y); y += 20 * S;
                            var opts = src == "step" ? new[] { "problem|" + L.T("finds a problem"), "look|" + L.T("finds anything worth a look"), "fine|" + L.T("is fine") } : new[] { "works|" + L.T("works"), "fails|" + L.T("doesn't work") };
                            y = FlowChips(g, x, y, w, opts, what, v => { FlowWillChange(); b.Text = FlowCondText(src, v, own); FlowChanged(); });
                            if (src == "own") y = FlowSideField(g, x, y, w, L.T("The check (a Terminal line)"), own, false, nv => { b.Text = FlowCondText("own", what, nv); });
                            else { var pv = FlowPrev(b); g.DrawString(pv != null ? string.Format(L.T("Reads what {0} found."), FlowTitle(pv)) : L.T("Put a check before it - it reads what that found."), Draw.fSmall, pv != null ? sub : mut, new RectangleF(x, y, w, 36 * S)); y += 40 * S; }
                            break;
                        }
                }
                y += 8 * S;
                // skip, duplicate, remove
                if (!b.Box)
                {
                    var cb = new RectangleF(x, y, 18 * S, 18 * S); Theme.Fill(g, cb, 4 * S, b.Off ? Theme.Blue : Theme.Card); Theme.Stroke(g, cb, 4 * S, b.Off ? Theme.Blue : Theme.Line, 1);
                    if (b.Off) Kit.Icon(g, "check", new RectangleF(cb.X + 2 * S, cb.Y + 2 * S, 14 * S, 14 * S), Theme.OnBlue);
                    g.DrawString(L.T("Skip this step for now"), Draw.fSmall, ink, cb.Right + 8 * S, y + 1 * S);
                    FA(flowSide, new RectangleF(x, y - 3 * S, w, 24 * S), delegate { FlowWillChange(); b.Off = !b.Off; FlowChanged(); }, L.T("Skip this step for now")); y += 32 * S;
                }
                float bx = x; bx = FlowBtn(g, flowSide, L.T("Duplicate"), bx, y, false, delegate { FlowDuplicate(b); }); FlowBtn(g, flowSide, L.T("Remove"), bx, y, false, delegate { FlowDelete(b); }); y += 46 * S;
                if (b.Kind != "cmd")
                {
                    g.DrawString(L.T("As a Terminal line"), Draw.fSmall, mut, x, y); y += 20 * S;
                    string line = b.Box ? FlowScript(new List<FBlock> { b }).Split('\n')[0] : FlowLine(b); var lr = new RectangleF(x, y, w, 30 * S); Theme.Fill(g, lr, 8 * S, ShBg);
                    using (var tb = new SolidBrush(ShFg)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(line, Draw.fMonoS, tb, new RectangleF(lr.X + 10 * S, lr.Y + 7 * S, lr.Width - 20 * S, 18 * S), nw);
                    y += 40 * S;
                }
                // its result in the last run
                var st = FlowStepOf(b);
                if (st != null && st.State >= 0 && flowLive != null)
                {
                    g.DrawString(L.T("Last run"), Draw.fSmall, mut, x, y); y += 20 * S; Draw.LvDot(g, Math.Min(2, st.State == 3 ? 2 : st.State == 4 ? 3 : st.State), x, y + 5 * S, 8 * S, 8 * S);
                    string res = L.T(Flows.StateWord(st.State)) + (st.Summary != "" ? " - " + st.Summary : ""); var rs = g.MeasureString(res, Draw.fSmall, (int)(w - 16 * S));
                    g.DrawString(res, Draw.fSmall, ink, new RectangleF(x + 16 * S, y, w - 16 * S, Math.Min(rs.Height, 120 * S) + 2)); y += Math.Min(rs.Height, 120 * S) + 12 * S;
                }
            }
            Need(flowSide, y);
        }
        float FlowSideField(Graphics g, float x, float y, float w, string label, string value, bool multi, Action<string> commit, bool mono = false)
        {
            using (var mut = new SolidBrush(Theme.Muted)) g.DrawString(label, Draw.fSmall, mut, x, y); y += 20 * S;
            float h = multi ? 78 * S : 34 * S; var r = new RectangleF(x, y, w, h);
            Theme.Fill(g, r, 8 * S, Theme.Card); Theme.Stroke(g, r, 8 * S, Theme.Line, 1);
            using (var tb = new SolidBrush(value == "" ? Theme.Muted : Theme.Ink)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = multi ? 0 : StringFormatFlags.NoWrap })
                g.DrawString(value == "" ? L.T("(empty)") : value, mono ? Draw.fMonoS : Draw.fSmall, tb, new RectangleF(r.X + 10 * S, r.Y + (multi ? 7 : 9) * S, r.Width - 20 * S, r.Height - 12 * S), nw);
            var rr = r; FA(flowSide, r, delegate { FlowFieldEdit(flowSide, rr, value, multi, nv => { if (nv == value) return; FlowWillChange(); commit(nv); FlowChanged(); }); }, label);
            return r.Bottom + 10 * S;
        }
        float FlowChips(Graphics g, float x, float y, float w, string[] items, string on, Action<string> pick)
        {
            float cx = x;
            foreach (var it in items)
            {
                int bar = it.IndexOf('|'); string id = bar > 0 ? it.Substring(0, bar) : it, t = bar > 0 ? it.Substring(bar + 1) : it;
                var ts = g.MeasureString(t, Draw.fSmall); if (cx + ts.Width + 20 * S > x + w && cx > x) { cx = x; y += 34 * S; }
                var r = new RectangleF(cx, y, ts.Width + 20 * S, 28 * S); bool sel = id == on;
                Theme.Fill(g, r, 8 * S, sel ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, r, 8 * S, sel ? Theme.Blue : Theme.Line, 1);
                using (var tb = new SolidBrush(sel ? Theme.BlueText : Theme.Ink)) g.DrawString(t, sel ? Draw.fBodyB : Draw.fSmall, tb, r.X + 10 * S, r.Y + (r.Height - ts.Height) / 2);
                string id0 = id; FA(flowSide, r, delegate { pick(id0); }, t); cx = r.Right + 6 * S;
            }
            return y + 38 * S;
        }
        // an inline text box over a painted field (Enter keeps, Esc leaves it)
        Control flowEditHost; Action<string> flowEditCommit;
        void FlowFieldEdit(Control host, RectangleF r, string value, bool multi, Action<string> commit)
        {
            FlowEndEdit(true); var sc = host is ScrollableControl ? ((ScrollableControl)host).AutoScrollPosition : Point.Empty;
            flowEdit = new TextBox { Font = Draw.fBody, Text = (value ?? "").Replace("\n", "\r\n"), BorderStyle = BorderStyle.FixedSingle, Multiline = multi, Bounds = new Rectangle((int)r.X + sc.X, (int)r.Y + sc.Y, (int)r.Width, (int)r.Height) };
            flowEditHost = host; flowEditCommit = commit;
            flowEdit.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && !(flowEdit.Multiline && e.Shift)) { e.SuppressKeyPress = true; FlowEndEdit(true); } else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; FlowEndEdit(false); } };
            flowEdit.LostFocus += delegate { FlowEndEdit(true); };
            host.Controls.Add(flowEdit); flowEdit.Focus(); flowEdit.SelectAll();
        }
        void FlowEndEdit(bool keep)
        {
            if (flowEdit == null) return; var e = flowEdit; var c = flowEditCommit; var h = flowEditHost; flowEdit = null; flowEditCommit = null; flowEditHost = null;
            string v = e.Text.Replace("\r\n", "\n"); if (keep && c != null) c(v);
            if (h != null) h.Controls.Remove(e); e.Dispose(); if (h != null) h.Invalidate();
        }
        static readonly string[][] FlowSchedKinds = { new[] { "daily", "Every day" }, new[] { "weekly", "Some days" }, new[] { "every", "Every few minutes" } };
        static readonly string[][] FlowEventKinds = { new[] { "drop", "Internet drops" }, new[] { "wifidrop", "Wi-Fi drops" }, new[] { "router", "Router stops answering" }, new[] { "bounce", "Connection keeps bouncing" }, new[] { "lag", "Game lag spike" }, new[] { "calltrouble", "Call trouble" }, new[] { "gpumem", "Graphics memory nearly full" }, new[] { "gpuhot", "Graphics card runs hot" },
            new[] { "vpn", "A VPN connects" }, new[] { "network", "Network changes" }, new[] { "game", "A game starts" }, new[] { "call", "A call starts" }, new[] { "app", "An app starts" }, new[] { "start", "AdeeboMeter starts" }, new[] { "history", "History records…" }, new[] { "idle", "The PC is idle" }, new[] { "disk", "Space runs low" } };
        static string FlowLimitWords(Flows.Meta m, Flows.Trig t) { return string.Format(L.T("At most every {0} min · {1} a day"), m.Gap, m.Cap) + (m.Run == "back" || m.Run == "" && t.Settles ? " · " + L.T("once it's back") : ""); }
        float PaintFlowWhenSide(Graphics g, float x, float y, float w)
        {
            var t = Flows.Trig.Parse(flowMeta.When) ?? new Flows.Trig();
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            {
                g.DrawString(L.T("When it runs"), Draw.fHead, ink, x, y); y += 34 * S;
                Action<string> setW = s => { var nt = Flows.Trig.Parse(s); if (nt == null) { FlowFlash(L.T("That time isn't one AdeeboMeter knows.")); return; } FlowWillChange(); flowMeta.When = nt.Text(); FlowChanged(); };
                string type = t.Timed ? "time" : t.Event ? "event" : "hand";
                y = FlowChips(g, x, y, w, new[] { "hand|" + L.T("When I press Run"), "time|" + L.T("On a schedule"), "event|" + L.T("On an event") }, type, v => { if (v == type) return; setW(v == "time" ? "daily 08:00" : v == "event" ? "drop" : "manual"); });
                using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, x, y, x + w, y); y += 12 * S;
                string hm = t.Min >= 0 ? (t.Min / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (t.Min % 60).ToString("00", CultureInfo.InvariantCulture) : "08:00";
                Func<int, string> dayStr = days => string.Join(",", Enumerable.Range(0, 7).Where(i => (days & (1 << i)) != 0).Select(i => new[] { "sun", "mon", "tue", "wed", "thu", "fri", "sat" }[i]));
                if (type == "time")
                {
                    string sk = t.Kind == "daily" && t.Days != 127 ? "weekly" : t.Kind;
                    y = FlowChips(g, x, y, w, FlowSchedKinds.Select(z => z[0] + "|" + L.T(z[1])).ToArray(), sk, v => { if (v == sk) return; setW(v == "daily" ? "daily " + hm : v == "weekly" ? "weekly mon,fri " + hm : "every 60"); });
                    if (t.Kind == "daily")
                    {
                        y = FlowSideField(g, x, y, w, L.T("Time (24 h, e.g. 08:00)"), hm, false, nv => { var nt = Flows.Trig.Parse("daily " + nv.Trim()); if (nt == null) return; flowMeta.When = t.Days == 127 ? "daily " + nv.Trim() : "weekly " + dayStr(t.Days) + " " + nv.Trim(); });
                        if (t.Days != 127)
                        {
                            g.DrawString(L.T("On"), Draw.fSmall, mut, x, y); y += 20 * S; float cx = x; var dn = CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames;
                            foreach (int i in new[] { 1, 2, 3, 4, 5, 6, 0 })
                            {
                                bool on = (t.Days & (1 << i)) != 0; var r = new RectangleF(cx, y, 38 * S, 30 * S); Theme.Fill(g, r, 8 * S, on ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, r, 8 * S, on ? Theme.Blue : Theme.Line, 1);
                                var ds = g.MeasureString(dn[i], Draw.fSmall); using (var db = new SolidBrush(on ? Theme.BlueText : Theme.Ink)) g.DrawString(dn[i], Draw.fSmall, db, r.X + (r.Width - ds.Width) / 2, r.Y + (r.Height - ds.Height) / 2);
                                int ii = i; FA(flowSide, r, delegate { int nd = t.Days ^ (1 << ii); if (nd == 0) return; setW(nd == 127 ? "daily " + hm : "weekly " + dayStr(nd) + " " + hm); }, dn[i]); cx = r.Right + 4 * S;
                            }
                            y += 40 * S;
                        }
                        g.DrawString(L.T("If the PC was off at that time"), Draw.fSmall, mut, x, y); y += 20 * S;
                        y = FlowChips(g, x, y, w, new[] { "run|" + L.T("run when it's next on"), "skip|" + L.T("skip it") }, flowMeta.Missed, v => { FlowWillChange(); flowMeta.Missed = v; FlowChanged(); });
                    }
                    else y = FlowSideField(g, x, y, w, L.T("Every how many minutes (5 or more)"), t.Every.ToString(CultureInfo.InvariantCulture), false, nv => { var nt = Flows.Trig.Parse("every " + nv.Trim()); if (nt != null) flowMeta.When = nt.Text(); });
                    g.DrawString(L.T("Not while gaming or in a call - it runs right after."), Draw.fSmall, mut, new RectangleF(x, y, w, 36 * S)); y += 38 * S;
                }
                else if (type == "event")
                {
                    g.DrawString(L.T("What happened"), Draw.fSmall, mut, x, y); y += 20 * S;
                    y = FlowChips(g, x, y, w, FlowEventKinds.Select(z => z[0] + "|" + L.T(z[1])).ToArray(), t.Kind, v => { if (v == t.Kind) return; setW(v == "app" ? "app teams" : v == "history" ? "history security" : v == "idle" ? "idle 20" : v == "disk" ? "disk 10" : v); });
                    switch (t.Kind)
                    {
                        case "app": y = FlowSideField(g, x, y, w, L.T("The app's program (part of its name; commas between several)"), t.Arg, false, nv => { var nt = Flows.Trig.Parse("app " + nv.Trim()); if (nt != null) flowMeta.When = nt.Text(); }); break;
                        case "idle": y = FlowSideField(g, x, y, w, L.T("Idle for how many minutes"), t.N.ToString(CultureInfo.InvariantCulture), false, nv => { var nt = Flows.Trig.Parse("idle " + nv.Trim()); if (nt != null) flowMeta.When = nt.Text(); }); break;
                        case "disk": y = FlowSideField(g, x, y, w, L.T("When free space on Windows' drive is under (%)"), t.N.ToString(CultureInfo.InvariantCulture), false, nv => { var nt = Flows.Trig.Parse("disk " + nv.Trim()); if (nt != null) flowMeta.When = nt.Text(); }); break;
                        case "history": g.DrawString(L.T("When History records"), Draw.fSmall, mut, x, y); y += 20 * S; y = FlowChips(g, x, y, w, Flows.HistoryKinds.Select(h => h[0] + "|" + L.T(h[1])).ToArray(), t.Arg, v => setW("history " + v)); break;
                    }
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, x, y, x + w, y); y += 12 * S;
                    g.DrawString(L.T("How often, at most"), Draw.fBodyB, ink, x, y); y += 24 * S;
                    g.DrawString(L.T("Minutes between runs"), Draw.fSmall, mut, x, y); y += 20 * S;
                    y = FlowChips(g, x, y, w, new[] { "5", "10", "30", "60" }, flowMeta.Gap.ToString(CultureInfo.InvariantCulture), v => { FlowWillChange(); flowMeta.Gap = int.Parse(v, CultureInfo.InvariantCulture); FlowChanged(); });
                    g.DrawString(L.T("Runs a day"), Draw.fSmall, mut, x, y); y += 20 * S;
                    y = FlowChips(g, x, y, w, new[] { "3", "6", "12", "24" }, flowMeta.Cap.ToString(CultureInfo.InvariantCulture), v => { FlowWillChange(); flowMeta.Cap = int.Parse(v, CultureInfo.InvariantCulture); FlowChanged(); });
                    g.DrawString(L.T("Run it"), Draw.fSmall, mut, x, y); y += 20 * S;
                    string run = flowMeta.Run != "" ? flowMeta.Run : t.Settles ? "back" : "now";
                    y = FlowChips(g, x, y, w, new[] { "now|" + L.T("right away"), "back|" + L.T("once it's back") }, run, v => { FlowWillChange(); flowMeta.Run = v == (t.Settles ? "back" : "now") ? "" : v; FlowChanged(); });
                    g.DrawString(run == "back" ? L.T("Waits until the line has been steady a minute, then runs once for all of it - it can test the router and the internet then.") : L.T("Runs while it's happening."), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S)); y += 44 * S;
                    int today = Flows.RunsToday(flowName); g.DrawString(string.Format(L.T("{0} of {1} runs today. Events while it runs are counted in its result, not queued."), today, flowMeta.Cap), Draw.fSmall, sub, new RectangleF(x, y, w, 40 * S)); y += 44 * S;
                }
                else { g.DrawString(L.T("It runs only when you press Run, or an assistant asks."), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S)); y += 44 * S; }
                // on / off
                var sw = new RectangleF(x, y, 38 * S, 22 * S); Theme.Fill(g, sw, 11 * S, flowMeta.On ? Theme.Blue : Theme.Line);
                using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, flowMeta.On ? sw.Right - 20 * S : sw.X + 2 * S, sw.Y + 2 * S, 18 * S, 18 * S);
                g.DrawString(t.Kind == "manual" ? L.T("Nothing starts it by itself") : flowMeta.On ? L.T("On - runs by itself") : L.T("Off - runs only when you press Run"), Draw.fSmall, ink, sw.Right + 10 * S, y + 3 * S);
                FA(flowSide, new RectangleF(x, y - 3 * S, w, 28 * S), delegate { FlowWillChange(); flowMeta.On = !flowMeta.On; if (flowMeta.On) flowMeta.By = ""; FlowChanged(); }, L.T("On"));
                y += 38 * S;
                if (flowMeta.By != "") { g.DrawString(string.Format(L.T("Proposed by {0}. Read the steps; turning it on makes it yours."), flowMeta.By), Draw.fSmall, sub, new RectangleF(x, y, w, 40 * S)); y += 44 * S; }
                var nx = Flows.NextAt(t, Flows.StateOf(flowName), DateTime.Now);
                if (nx != DateTime.MinValue && flowMeta.On) { g.DrawString(string.Format(L.T("Next run: {0}"), MsWhen(nx) + (nx.Date != DateTime.Today ? " " + nx.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : "")), Draw.fSmall, sub, x, y); y += 24 * S; }
                g.DrawString(L.T("On its own it uses only checks that change nothing; a step that changes something waits for you to press Run."), Draw.fSmall, mut, new RectangleF(x, y, w, 60 * S)); y += 64 * S;
                if (flowDirty) { g.DrawString(L.T("Save to make the change count."), Draw.fSmall, sub, x, y); y += 24 * S; }
            }
            return y;
        }
        float PaintFlowThenSide(Graphics g, float x, float y, float w)
        {
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
            {
                g.DrawString(L.T("What each run keeps"), Draw.fHead, ink, x, y); y += 34 * S;
                foreach (var o in FlowOuts)
                {
                    bool on = flowMeta.Out.Contains(o[0]); var cb = new RectangleF(x, y, 18 * S, 18 * S); Theme.Fill(g, cb, 4 * S, on ? Theme.Blue : Theme.Card); Theme.Stroke(g, cb, 4 * S, on ? Theme.Blue : Theme.Line, 1);
                    if (on) Kit.Icon(g, "check", new RectangleF(cb.X + 2 * S, cb.Y + 2 * S, 14 * S, 14 * S), Theme.OnBlue);
                    g.DrawString(L.T(o[1]), Draw.fSmall, ink, cb.Right + 8 * S, y + 1 * S);
                    string k = o[0]; FA(flowSide, new RectangleF(x, y - 3 * S, w, 24 * S), delegate { FlowWillChange(); if (flowMeta.Out.Contains(k)) flowMeta.Out.Remove(k); else flowMeta.Out.Add(k); FlowChanged(); }, L.T(o[1])); y += 30 * S;
                }
                y += 6 * S;
                g.DrawString(string.Format(L.T("The Terminal's text (output.txt) is always kept. Runs go after {0} days, the oldest first when they pass {1} MB - Settings › History & data."), Cfg.FlowKeepDays, Cfg.FlowCapMb), Draw.fSmall, mut, new RectangleF(x, y, w, 70 * S)); y += 76 * S;
                g.DrawString(L.T("Nothing pops up: a finding is a line in History."), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S)); y += 44 * S;
            }
            return y;
        }

        // ---------------------------------------------------------------- Script view's outline, and the output strip
        void PaintFlowOutline(Graphics g)
        {
            g.TranslateTransform(flowOutline.AutoScrollPosition.X, flowOutline.AutoScrollPosition.Y); Begin(flowOutline);
            float x = 12 * S, y = 14 * S, w = flowOutline.ClientSize.Width - 24 * S;
            using (var mut = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(L.T("Steps, following the script"), Draw.fSmall, mut, x, y); y += 24 * S;
                Action<List<FBlock>, int> walk = null;
                walk = (l, d) =>
                {
                    foreach (var b in l)
                    {
                        if (b.Kind == "note") continue; var r = new RectangleF(x + Math.Min(6, d) * 14 * S, y, w - Math.Min(6, d) * 14 * S, 24 * S);
                        g.DrawString(FlowTitle(b), Draw.fSmall, b.Off ? mut : ink, new RectangleF(r.X + 6 * S, r.Y + 4 * S, r.Width - 8 * S, 18 * S), nw);
                        var b2 = b; Act(flowOutline, r, delegate { FlowJumpTo(b2); }, FlowTitle(b)); y += 26 * S;
                        if (d < 12) { walk(b.Kids, d + 1); if (b.Else != null) walk(b.Else, d + 1); }
                    }
                };
                walk(flow, 0);
                y += 10 * S; g.DrawString(L.T("A line the steps can't hold (while, case…) stays a Terminal line step, kept exactly."), Draw.fSmall, mut, new RectangleF(x, y, w, 50 * S)); y += 56 * S;
            }
            Need(flowOutline, y);
        }
        void FlowJumpTo(FBlock b)
        {
            string first = (b.Box ? FlowScript(new List<FBlock> { b }).Split('\n')[0] : b.Off ? "#off " + FlowLine(b) : FlowLine(b)).Trim(); if (first == "") return;
            var lines = flowText.Lines; for (int i = 0; i < lines.Length; i++) if (lines[i].Trim() == first) { int at = flowText.GetFirstCharIndexFromLine(i); flowText.Focus(); flowText.Select(at, lines[i].Length); flowText.ScrollToCaret(); return; }
        }
        void FlowOutStripShow()
        {
            if (flowOutStrip == null) return; var live = flowLive; bool any = live != null && live.Job != null;
            flowOutStrip.Visible = any; flowOutStrip.Height = flowOutOpen ? Sc(240) : Sc(34); flowOutText.Visible = flowOutOpen;
            if (any && flowOutOpen) { string t; lock (live.Job.Saved) t = live.Job.Saved.ToString(); if (t.Length > 200000) t = t.Substring(t.Length - 200000); t = t.Replace("\r\n", "\n").Replace("\n", "\r\n"); if (flowOutText.Text != t) { flowOutText.Text = t; flowOutText.SelectionStart = t.Length; flowOutText.ScrollToCaret(); } }
            flowOutHead.Invalidate();
        }
        void PaintFlowOutHead(Graphics g)
        {
            Begin(flowOutHead); var live = flowLive; if (live == null || live.Job == null) return; int n; lock (live.Job.Saved) n = live.Job.Saved.ToString().Count(ch => ch == '\n');
            using (var fb = new SolidBrush(ShFg)) using (var db = new SolidBrush(ShDim))
            {
                g.DrawString(string.Format(L.T("Output · {0} lines"), n), Draw.fMonoS, fb, 16 * S, 9 * S);
                g.DrawString(L.T("the Terminal's own text, kept with the run"), Draw.fSmall, db, 150 * S, 9 * S);
                string t = flowOutOpen ? L.T("Hide") + " ▾" : L.T("Show") + " ▴"; var ts = g.MeasureString(t, Draw.fSmall); var r = new RectangleF(flowOutHead.Width - 20 * S - ts.Width, 7 * S, ts.Width + 8, 20 * S);
                g.DrawString(t, Draw.fSmall, fb, r.X, r.Y + 2 * S); Act(flowOutHead, new RectangleF(0, 0, flowOutHead.Width, flowOutHead.Height), delegate { flowOutOpen = !flowOutOpen; FlowOutStripShow(); }, t);
            }
        }

        // ---------------------------------------------------------------- Outputs: every kept run
        // 21 Dec review: the kept runs (up to 900 results.json) and their size are read on a worker, never on the window's thread;
        // the page's look re-reads only when a run was kept (Flows.Ver) or 5 minutes passed
        int flowKeptVer = -1; bool flowKeptBusy, flowKeptAgain; long flowKeptBytes = -1;
        void FlowKeptRead(bool now)
        {
            if (!now && (Clock.Age(flowKeptAt).TotalSeconds < 15 || Flows.Ver == flowKeptVer && Clock.Age(flowKeptAt).TotalMinutes < 5)) return;
            if (flowKeptBusy) { flowKeptAgain = true; return; }
            flowKeptAt = DateTime.Now; flowKeptVer = Flows.Ver; flowKeptBusy = true;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                List<Flows.Kept> l = null; long by = -1;
                try { l = Flows.Runs(null, 300); by = Flows.OutBytes(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("flow runs: " + e.Message); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        flowKeptBusy = false; if (l != null) flowKept = l; if (by >= 0) flowKeptBytes = by;
                        if (flowRuns != null) flowRuns.Invalidate(); if (flowBar != null) flowBar.Invalidate();
                        if (flowKeptAgain) { flowKeptAgain = false; FlowKeptRead(true); }
                    });
                }
                catch (InvalidOperationException) { flowKeptBusy = false; }
            });
        }
        void FlowKeptFilterMenu()
        {
            var m = Menus.Make(); m.Items.Add(L.T("All flows"), null, delegate { flowKeptFilter = ""; flowRuns.Invalidate(); flowBar.Invalidate(); });
            foreach (var n in (flowKept ?? new List<Flows.Kept>()).Select(z => z.Flow).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(z => z).Take(40)) { string nn = n; m.Items.Add(nn, null, delegate { flowKeptFilter = nn; flowRuns.Invalidate(); flowBar.Invalidate(); }); }
            Menus.LetGo(m);
            m.Show(flowBar, flowBar.PointToClient(Cursor.Position));
        }
        void PaintFlowRuns(Graphics g)
        {
            g.TranslateTransform(flowRuns.AutoScrollPosition.X, flowRuns.AutoScrollPosition.Y); Begin(flowRuns);
            float y = 0, W = flowRuns.ClientSize.Width, ox = 16 * S, oy = 16 * S, lw = Math.Min(440 * S, W * 0.42f);
            var all = (flowKept ?? new List<Flows.Kept>()).Where(z => (flowKeptFilter == "" || z.Flow.Equals(flowKeptFilter, StringComparison.OrdinalIgnoreCase)) && (!flowKeptFound || z.Worst >= 1)).ToList();
            var sel = all.FirstOrDefault(z => z.Folder == flowKeptSel) ?? all.FirstOrDefault();
            // 26 Dec (Adeeb): an empty list was a white half-page with one line in it - now one card that says what comes here, and the way to it
            if (all.Count == 0)
            {
                bool picky = flowKeptFilter != "" || flowKeptFound; float ew = W - 2 * ox;
                y = Kit.Empty(g, ox, oy, ew, picky ? "search" : "time", "mine", picky ? "Nothing matches" : "No runs kept yet", picky ? "No kept run fits what you picked above." : "Run a flow, or turn one on. What each run found is kept here.", null);
                if (picky) FlowBtn(g, flowRuns, L.T("Show every run"), ox, y, false, delegate { flowKeptFilter = ""; flowKeptFound = false; flowRuns.Invalidate(); flowBar.Invalidate(); });
                else FlowBtn(g, flowRuns, L.T("My flows"), ox, y, true, delegate { FlowViewSet("list"); });
                Need(flowRuns, y + 40 * S); return;
            }
            int shownRuns = Math.Min(200, all.Count); Kit.Box(g, new RectangleF(ox, oy, lw, 46 * S + shownRuns * 58 * S));
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(L.T("Every run, newest first"), Draw.fSmall, mut, ox + 14 * S, oy + 12 * S); y = oy + 38 * S;
                foreach (var k in all.Take(200))
                {
                    var r = new RectangleF(ox + 6 * S, y, lw - 12 * S, 58 * S); if (k == sel) Theme.Fill(g, r, 10 * S, Theme.BlueSoft);
                    using (var lnp = new Pen(Theme.Line2)) g.DrawLine(lnp, ox + 14 * S, y, ox + lw - 14 * S, y);
                    g.DrawString(MsWhen(k.Start) + (k.Start.Date == DateTime.Today ? "" : " " + k.Start.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)), Draw.fSmall, mut, new RectangleF(ox + 14 * S, y + 10 * S, 104 * S, 36 * S));
                    Draw.LvDot(g, k.Worst < 0 ? 3 : k.Worst, ox + 122 * S, y + 15 * S, 8 * S, 8 * S);
                    g.DrawString(k.Flow, Draw.fBodyB, ink, new RectangleF(ox + 136 * S, y + 9 * S, lw - 200 * S, 20 * S), nw);
                    g.DrawString(k.Why + " · " + k.Found, Draw.fSmall, mut, new RectangleF(ox + 136 * S, y + 30 * S, lw - 200 * S, 18 * S), nw);
                    string d = k.Secs >= 60 ? ((int)k.Secs / 60).ToString(CultureInfo.CurrentCulture) + ":" + ((int)k.Secs % 60).ToString("00", CultureInfo.InvariantCulture) : k.Secs.ToString("0", CultureInfo.CurrentCulture) + " s";
                    var ds = g.MeasureString(d, Draw.fSmall); g.DrawString(d, Draw.fSmall, mut, ox + lw - 14 * S - ds.Width, y + 10 * S);
                    string f0 = k.Folder; Act(flowRuns, r, delegate { flowKeptSel = f0; flowRuns.Invalidate(); }, k.Flow + " " + MsWhen(k.Start));
                    y += 58 * S;
                }
                float ly = y;
                // the picked run
                float rx = ox + lw + 20 * S, rw = W - rx - ox, ry = 18 * S;
                if (sel != null && rw > 200 * S)
                {
                    g.DrawString(MsWhen(sel.Start) + (sel.Start.Date == DateTime.Today ? "" : " " + sel.Start.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)) + " · " + sel.Why + (sel.By != "" ? " · " + sel.By : "") + " · " + sel.Secs.ToString("0", CultureInfo.CurrentCulture) + " s", Draw.fSmall, mut, new RectangleF(rx, ry, rw, 18 * S), nw); ry += 20 * S;
                    g.DrawString(sel.Flow, Draw.fHead, ink, rx, ry);
                    int lv = sel.Worst < 0 ? 3 : sel.Worst; var ps = g.MeasureString(sel.Found, Draw.fSmall); var pr = new RectangleF(rx + rw - ps.Width - 18 * S, ry + 2 * S, ps.Width + 18 * S, 24 * S);
                    Theme.Fill(g, pr, 12 * S, Theme.LvSoft(lv)); using (var pb = new SolidBrush(Theme.LvText(lv))) g.DrawString(sel.Found, Draw.fSmall, pb, pr.X + 9 * S, pr.Y + 4 * S); ry += 40 * S;
                    object so; var steps = sel.J.TryGetValue("steps", out so) ? so as List<object> : null; steps = steps ?? new List<object>();
                    var card = new RectangleF(rx, ry, rw, 12 * S + Math.Max(1, steps.Count) * 34 * S); Kit.Box(g, card, 12 * S); float sy = card.Y + 6 * S;
                    foreach (Dictionary<string, object> s in steps.OfType<Dictionary<string, object>>())
                    {
                        Func<string, string> V = key => { object v; return s.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; };
                        string res = V("result"); int sl = res == "fine" ? 0 : res == "worth a look" ? 1 : res == "problem" || res == "didn't work" ? 2 : 3;
                        Draw.LvDot(g, sl, card.X + 14 * S, sy + 12 * S, 8 * S, 8 * S);
                        g.DrawString(V("title"), Draw.fSmall, sl == 3 ? mut : ink, new RectangleF(card.X + 30 * S, sy + 7 * S, card.Width * 0.45f, 18 * S), nw);
                        string right = V("summary") != "" ? V("summary") : L.T(res);
                        using (var rb = new SolidBrush(sl == 1 || sl == 2 ? Theme.LvText(sl) : Theme.Muted)) using (var rf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, Alignment = StringAlignment.Far }) g.DrawString(right, Draw.fSmall, rb, new RectangleF(card.X + card.Width * 0.45f + 30 * S, sy + 7 * S, card.Width * 0.55f - 46 * S, 18 * S), rf);
                        sy += 34 * S;
                    }
                    ry = card.Bottom + 12 * S;
                    // against the flow's earlier runs
                    var same = all.Where(z => z.Flow == sel.Flow && z.Start < sel.Start).Take(10).ToList();
                    if (same.Count > 0) { int worse = same.Count(z => z.Worst < sel.Worst), better = same.Count(z => z.Worst > sel.Worst); string cmp = string.Format(L.T("Against its last {0} runs: {1}"), same.Count, worse > same.Count / 2 ? L.T("worse than usual") : better > same.Count / 2 ? L.T("better than usual") : L.T("about as usual")); g.DrawString(cmp, Draw.fSmall, sub, rx, ry); ry += 26 * S; }
                    var fc = new RectangleF(rx, ry, rw, 108 * S); Kit.Box(g, fc, 12 * S);
                    g.DrawString(L.T("Files of this run"), Draw.fSmall, mut, fc.X + 14 * S, fc.Y + 10 * S);
                    string rel = "/data/flow-output/" + Path.GetFileName(Path.GetDirectoryName(sel.Folder)) + "/" + Path.GetFileName(sel.Folder) + "/";
                    string files = ""; try { files = string.Join(" · ", Directory.GetFiles(sel.Folder).Select(Path.GetFileName)); } catch (IOException) { }
                    g.DrawString(rel, Draw.fMonoS, ink, new RectangleF(fc.X + 14 * S, fc.Y + 30 * S, fc.Width - 28 * S, 18 * S), nw);
                    g.DrawString(files, Draw.fMonoS, mut, new RectangleF(fc.X + 14 * S, fc.Y + 48 * S, fc.Width - 28 * S, 18 * S), nw);
                    float bx = fc.X + 14 * S, by = fc.Y + 68 * S; string folder = sel.Folder, flowN = sel.Flow;
                    if (File.Exists(Path.Combine(folder, "report.html"))) bx = FlowBtn(g, flowRuns, L.T("Open the report"), bx, by, false, delegate { Program.Explorer("\"" + Path.Combine(folder, "report.html") + "\""); });
                    if (File.Exists(Path.Combine(folder, "report.pdf"))) bx = FlowBtn(g, flowRuns, L.T("Open the PDF"), bx, by, false, delegate { Program.Explorer("\"" + Path.Combine(folder, "report.pdf") + "\""); });
                    else bx = FlowBtn(g, flowRuns, L.T("Save as PDF"), bx, by, false, delegate { FlowFlash(L.T("Making the PDF...")); System.Threading.Tasks.Task.Factory.StartNew(() => { bool okp = FlowPdfFromFolder(folder); try { BeginInvoke((Action)delegate { FlowFlash(okp ? L.T("Saved report.pdf") : L.T("Windows' PDF printer isn't there - open the report and print it to PDF")); flowRuns.Invalidate(); }); } catch (InvalidOperationException) { } }, System.Threading.Tasks.TaskCreationOptions.LongRunning); flowRuns.Invalidate(); });
                    bx = FlowBtn(g, flowRuns, L.T("Open the folder"), bx, by, false, delegate { Program.Explorer("\"" + folder + "\""); });
                    if (File.Exists(Flows.FileOf(flowN))) FlowBtn(g, flowRuns, L.T("Run again"), bx, by, false, delegate { string why = FlowStart(flowN, L.T("pressed Run"), "", false, null); if (why != null) FlowFlash(why); else { FlowOpen(flowN); } });
                    ry = fc.Bottom + 16 * S;
                    g.DrawString(string.Format(L.T("Runs older than {0} days go by themselves, oldest first if {1} MB fills up. An assistant reads the same results (flow_results)."), Cfg.FlowKeepDays, Cfg.FlowCapMb), Draw.fSmall, mut, new RectangleF(rx, ry, rw, 40 * S)); ry += 44 * S;
                }
                Need(flowRuns, Math.Max(ly, ry));
            }
        }
    }
}
