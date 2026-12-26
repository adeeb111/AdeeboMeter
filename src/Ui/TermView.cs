// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Terminal's screen (Adeeb, 22 Nov: "top to bottom writing, it should look cool, maybe a blinking cursor"): a real
    // terminal surface - the text flows down from the top, the prompt and what you type sit right after the last line, a blinking
    // block cursor, a live region a running tool redraws in place, scroll back with the wheel, drag to select, right-click pastes.
    //
    // Shell scrutiny #3: wrapping is cached - only new lines and the live region are wrapped again, so a repaint (the caret blinks
    // twice a second) costs the visible rows, not the whole scrollback. One line is kept to MaxLine characters on screen (a 20 MB
    // base64 line can't freeze the window; > file still gets all of it). #64: tabs go to the next 8-column stop. #65: trimming the
    // oldest lines leaves a marker saying so.
    sealed class TermView : Control, ITouchPan
    {
        public struct Seg { public string T; public Color C; public Seg(string t, Color c) { T = t; C = c; } }
        sealed class Line { public int No;   /* its number in the last command's output, shown on the right (0: none) */ public readonly List<Seg> S = new List<Seg>(); public int Len; public string Text { get { var sb = new StringBuilder(); foreach (var s in S) sb.Append(s.T); return sb.ToString(); } } public void Add(Seg s) { S.Add(s); Len += s.T.Length; } }
        readonly List<Line> lines = new List<Line> { new Line() };
        const int MaxLines = 8000, MaxLine = 20000;
        const long MaxChars = 4000000;   /* perf hunt ML3 (29 Nov): and 4 million characters (8 MB) at most - 8,000 long lines were 320 MB */
        long held;                       /* hunters17: every character on the lines, kept exact as lines come and go - Trim never counts them all again */
        int liveAt = -1;                 /* first line of the live region (a running tool's table or status), or -1 */
        public List<Seg> PromptSegs = new List<Seg>();
        public string Input = ""; public int Caret; public bool ShowInput = true; public bool Secret;
        public Color Bg = Color.FromArgb(12, 16, 22), Fg = Color.FromArgb(201, 209, 217), CaretColor = Color.FromArgb(110, 160, 255), SelColor = Color.FromArgb(70, 88, 166, 255);
        public string Title = "";
        public TermEditor Editor;   /* nano / vim / less: while set, it owns the screen and the keys */
        // 14 Dec (Adeeb): each line of a command's output numbered on the right, for the eyes to keep their place; and plain
        // output coloured by what it is (errors, addresses, times...) - Highlight gives the pieces, Numbers turns the numbers on
        public bool Numbers = true; public Func<string, List<Seg>> Highlight; int numNext; bool numOn;
        public Color NumColor = Color.FromArgb(78, 88, 100);
        // the shell: the next lines are a command's output (numbered from 1), or not (the typed line, the welcome)
        public void NumberStart() { numOn = true; numNext = 0; var l = lines[lines.Count - 1]; if (l.Len == 0) l.No = ++numNext; }
        public void NumberStop() { numOn = false; var l = lines[lines.Count - 1]; if (l.Len == 0) l.No = 0; }
        int GutterCols { get { return Numbers ? 6 : 0; } }
        Font mono; float cw, chh; int scroll;   /* scroll: visual rows up from the bottom (0 = following the output) */
        readonly Timer blink; bool caretOn = true; DateTime typedAt;
        Point selA = new Point(-1, -1), selB = new Point(-1, -1); bool selecting;
        public event KeyEventHandler TermKey; public event KeyPressEventHandler TermChar;

        public TermView(Font f)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            mono = f; TabStop = true; Cursor = Cursors.IBeam;
            using (var g = CreateGraphics()) { var a = TextRenderer.MeasureText(g, new string('M', 40), mono, Size.Empty, TextFormatFlags.NoPadding); cw = a.Width / 40f; chh = (float)Math.Ceiling(mono.GetHeight(g) * 1.18f); }
            blink = new Timer { Interval = 530 }; blink.Tick += delegate { if (!Visible || !Focused) return;   /* review 1.1.6 U4 #6: unfocused, the caret is a still outline - nothing to repaint */ caretOn = !caretOn || (DateTime.UtcNow - typedAt).TotalMilliseconds < 500; InvalidateCaret(); }; blink.Start();
        }
        SolidBrush bgBrush; Size bgFor; int bgCol;
        protected override void Dispose(bool disposing) { if (disposing) { blink.Dispose(); if (bgBrush != null) bgBrush.Dispose(); } base.Dispose(disposing); }
        protected override bool IsInputKey(Keys k) { var b = k & Keys.KeyCode; return (b == Keys.Tab && (k & Keys.Control) == 0 && ((k & Keys.Shift) == 0 || Editor != null)) ||   /* hunters11 shell ML-8: Shift+Tab steps back out of the shell, as everywhere else */ b == Keys.Escape || b == Keys.Enter || b == Keys.Up || b == Keys.Down || b == Keys.Left || b == Keys.Right || b == Keys.Home || b == Keys.End || b == Keys.PageUp || b == Keys.PageDown || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { typedAt = DateTime.UtcNow; caretOn = true; if (Editor != null) { Editor.Key(e); Invalidate(); base.OnKeyDown(e); return; } if (TermKey != null) TermKey(this, e); base.OnKeyDown(e); }
        protected override void OnKeyPress(KeyPressEventArgs e) { if (Editor != null) { Editor.Char(e.KeyChar); e.Handled = true; Invalidate(); return; } if (TermChar != null) TermChar(this, e); base.OnKeyPress(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------- writing
        public void Write(string s, Color c)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (statusOn) EndLive();   /* the passing "what I'm doing" line steps aside for real output */
            LastWrite = DateTime.UtcNow;
            var parts = s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) lines.Add(new Line { No = numOn && liveAt < 0 ? ++numNext : 0 });
                var ln = lines[lines.Count - 1]; string t = parts[i];
                if (t.Length == 0 || ln.Len > MaxLine) continue;
                int before = ln.Len;
                if (t.IndexOf('\t') >= 0) { var sb = new StringBuilder(); int col = ln.Len; foreach (char ch in t) { if (ch == '\t') { int n = 8 - (col % 8); sb.Append(' ', n); col += n; } else { sb.Append(ch); col++; } } t = sb.ToString(); }
                if (ln.Len + t.Length > MaxLine) { int keep = Math.Max(0, MaxLine - ln.Len); ln.Add(new Seg(t.Substring(0, keep), c)); ln.Add(new Seg("  … (" + (t.Length - keep).ToString("N0") + " more characters on this line - not shown; > file keeps them all)", Color.FromArgb(125, 133, 144))); ln.Len = MaxLine + 1; held += ln.Len - before; continue; }
                if (Highlight != null && c == Fg && t.Length <= 4000) { var hs = Highlight(t); if (hs != null) { foreach (var h in hs) ln.Add(h); held += t.Length; continue; } }   /* plain output: coloured by what it is */
                ln.Add(new Seg(t, c)); held += t.Length;
            }
            Trim(); Changed();
        }
        // hunters11 shell ML-7: Ctrl+L as in bash - the screen is cleared by scrolling, the scrollback stays (scroll up, Copy All, Save log)
        public void ClearScreen() { int n = VisibleRows - 1; if (!AtLineStart) n++; bool on = numOn; numOn = false; Write(new string('\n', Math.Max(1, n)), Color.Empty); numOn = on; scroll = 0; Invalidate(); }   /* the blank screen isn't numbered */
        public void Clear() { lines.Clear(); lines.Add(new Line()); liveAt = -1; held = 0; scroll = 0; ClearSel(); ResetCache(); Changed(); }
        // a live region: these lines replace the last live ones (a status line, a hop table) until EndLive
        // a passing status line ("running: ping 1.1.1.1 · 12 s"): shown only while nothing else is live and the line is empty,
        // gone the moment real output or a tool's own live table comes (1.1.6 test: a script into a file looked stuck)
        public DateTime LastWrite = DateTime.UtcNow;
        bool statusOn; public bool StatusOn { get { return statusOn; } }
        public bool CanStatus { get { return statusOn || (liveAt < 0 && AtLineStart && Editor == null); } }
        public void Status(List<Seg> row)
        {
            if (!CanStatus) return; bool again = statusOn && scroll == 0 && liveAt == lines.Count - 1 && Editor == null;
            if (again)
            {   /* hunters17: the ticking status line repaints only its own rows, not the whole terminal */
                int was = Relayout();
                held -= lines[liveAt].Len; lines[liveAt] = new Line(); foreach (var sg in row) lines[liveAt].Add(sg); held += lines[liveAt].Len; DirtyFrom(liveAt);
                // Hunt3: from the status row down - on a screen that isn't full yet (after clear) that row is near the top, and the old
                // fixed bottom band missed it, so the status froze; a row count that changes on a full screen moves every row
                int now = Relayout(), vis = VisibleRows; if (now != was && Math.Max(now, was) > vis) { Invalidate(); return; }
                int y0 = Math.Max(0, (int)(TopY + (cache.Count - Math.Max(0, now - vis)) * chh) - 2); Invalidate(new Rectangle(0, y0, ClientSize.Width, Math.Max(1, ClientSize.Height - y0))); return;
            }
            Live(new List<List<Seg>> { row }); statusOn = true;
        }
        public void ClearStatus() { if (statusOn) EndLive(); }
        public void Live(List<List<Seg>> rows)
        {
            statusOn = false;
            if (liveAt < 0) { if (lines[lines.Count - 1].Len > 0) lines.Add(new Line()); liveAt = lines.Count - 1; }
            DirtyFrom(liveAt); held -= CharsFrom(liveAt); lines.RemoveRange(liveAt, lines.Count - liveAt);
            if (rows.Count == 0) lines.Add(new Line());
            foreach (var r in rows) { var l = new Line(); foreach (var sg in r) l.Add(sg); lines.Add(l); held += l.Len; }
            Changed();
        }
        public void EndLive() { statusOn = false; if (liveAt < 0) return; DirtyFrom(liveAt); held -= CharsFrom(liveAt); lines.RemoveRange(liveAt, lines.Count - liveAt); lines.Add(new Line()); liveAt = -1; Changed(); }
        public bool AtLineStart { get { return lines[lines.Count - 1].Len == 0; } }
        long CharsFrom(int from) { long t = 0; for (int i = Math.Max(0, from); i < lines.Count; i++) t += lines[i].Len; return t; }
        void Trim()
        {
            bool many = lines.Count > MaxLines + 500, big = held > MaxChars;
            if (!many && !big) return;   /* in batches, so the cache isn't thrown away on every line */
            int n = many ? lines.Count - MaxLines : 0;
            long total = held; for (int i = 0; i < n; i++) total -= lines[i].Len;
            if (big)
            {   /* long lines: drop from the top until three quarters of the character cap are left (never into a live table) */
                int stop = (liveAt >= 0 ? liveAt : lines.Count) - 1;
                while (total > MaxChars * 3 / 4 && n < stop) total -= lines[n++].Len;
            }
            if (n == 0) return;
            lines.RemoveRange(0, n);
            var note = new Line(); note.Add(new Seg("… older lines dropped - the last " + lines.Count.ToString("N0") + " are kept here (> file keeps everything)", Color.FromArgb(125, 133, 144))); lines.Insert(0, note);
            held = total + note.Len;
            if (liveAt >= 0) liveAt = Math.Max(1, liveAt - n + 1); ClearSel(); lastCount = -1; anchorLine = -1;   /* rows dropped at the top: the bottom-anchored scroll is already right */
            // hunters17: keep the wrapped rows of the lines that stay (renumbered) and wrap only the new note - before, every trim
            // threw the cache away and the next paint wrapped all 8,000 lines again
            int k = cachedLines > n ? cache.FindIndex(r => r.Line >= n) : -1;
            if (k < 0 || cacheCols <= 0) { ResetCache(); return; }
            cache.RemoveRange(0, k); foreach (var r in cache) r.Line = r.Line - n + 1;
            cachedLines = cachedLines - n + 1; cache.InsertRange(0, Wrap(0, note.S, false, cacheCols));
        }
        void Changed() { Invalidate(); }
        internal string ShownText() { return string.Join("\n", lines.Select(l => l.Text)); }   /* the self-test: what is on screen, the status row too */
        public string AllText() { return string.Join("\n", (statusOn && liveAt >= 0 ? lines.Take(liveAt) : lines).Select(l => l.Text)); }   /* 19 Dec (T81-4): the ticking "running..." row is not part of the log */

        // ---------- layout: every logical line wrapped into rows of Cols characters; all but the last line cached
        int Cols { get { return Math.Max(10, (int)((ClientSize.Width - 2 * Pad - 10 * Draw.S) / cw) - GutterCols); } }   /* the scroll bar and the numbers keep their own room */
        float Pad { get { return 14 * Draw.S; } }
        internal const float BarH = 48;   /* the head: where you are, and its two buttons - the app's card, not a window inside a window (25 Dec) */
        public Color Around;   /* the page behind the card's round corners */
        float TopY { get { return (BarH + 12) * Draw.S; } }   /* the window bar */
        sealed class Row { public List<Seg> S = new List<Seg>(); public int Line, From; public bool IsInput; }
        int NoOf(Row r) { return r.From == 0 && r.Line >= 0 && r.Line < lines.Count ? lines[r.Line].No : 0; }
        readonly List<Row> cache = new List<Row>(); int cachedLines, cacheCols = -1;
        List<Row> tail = new List<Row>(); string tailKey = ""; object tailFor;
        string PromptKey() { var sb = new StringBuilder(); foreach (var p in PromptSegs) sb.Append(p.T).Append('\u0001').Append(p.C.ToArgb()).Append('\u0002'); return sb.ToString(); }
        void ResetCache() { cache.Clear(); cachedLines = 0; }
        void DirtyFrom(int line)
        {
            if (line >= cachedLines) return;
            cachedLines = line; int k = cache.FindIndex(r => r.Line >= line); if (k >= 0) cache.RemoveRange(k, cache.Count - k);
        }
        List<Row> Wrap(int li, List<Seg> segs, bool input, int cols)
        {
            var rows = new List<Row>(); var row = new Row { Line = li, From = 0, IsInput = input }; int used = 0, pos = 0;
            foreach (var sg in segs)
            {
                string t = sg.T; int i = 0;
                while (i < t.Length)
                {
                    int take = Math.Min(cols - used, t.Length - i);
                    if (take <= 0) { rows.Add(row); row = new Row { Line = li, From = pos, IsInput = input }; used = 0; continue; }
                    row.S.Add(new Seg(t.Substring(i, take), sg.C)); used += take; i += take; pos += take;
                }
            }
            rows.Add(row); return rows;
        }
        int caretLine, caretCol;
        // brings the cache up to date and wraps the last line (with the prompt and what you're typing); returns the row count
        int Relayout()
        {
            int cols = Cols; if (cols != cacheCols) { ResetCache(); cacheCols = cols; }
            while (cachedLines < lines.Count - 1) { cache.AddRange(Wrap(cachedLines, lines[cachedLines].S, false, cols)); cachedLines++; }
            int li = lines.Count - 1;
            // hunters17 perf L6: the last line (prompt + what you type) is wrapped again only when something in it changed - not on
            // every paint and caret blink
            string tk = li + "|" + lines[li].Len + "|" + lines[li].S.Count + "|" + cols + "|" + ShowInput + "|" + Secret + "|" + Caret + "|" + PromptKey() + "|" + Input;
            if (tk == tailKey && ReferenceEquals(tailFor, lines[li])) return cache.Count + tail.Count;
            var segs = new List<Seg>(lines[li].S);
            if (ShowInput) { int inputFrom = lines[li].Len + PromptSegs.Sum(z => z.T.Length); segs.AddRange(PromptSegs); segs.Add(new Seg(Secret ? new string('*', Input.Length) : Input, Fg)); caretLine = li; caretCol = inputFrom + Caret; }
            tail = Wrap(li, segs, ShowInput, cols); tailKey = tk; tailFor = lines[li];
            return cache.Count + tail.Count;
        }
        Row RowAt(int i) { return i < cache.Count ? cache[i] : tail[i - cache.Count]; }
        int VisibleRows { get { return Math.Max(1, (int)((ClientSize.Height - TopY - 8 * Draw.S) / chh)); } }

        // the card's four round corners, in the page's colour, over whatever was painted there
        void Corners(Graphics g, Rectangle clip)
        {
            float r = 18 * Draw.S; if (Around.A == 0 || Theme.HighContrast || clip.Top > r && clip.Bottom < Height - r || clip.Left > r && clip.Right < Width - r) return;
            g.ResetClip(); g.SetClip(clip); g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Theme.Round(new RectangleF(-0.5f, -0.5f, Width, Height), r)) using (var b = new SolidBrush(Around)) { p.FillMode = FillMode.Alternate; p.AddRectangle(new RectangleF(-4, -4, Width + 8, Height + 8)); g.FillPath(b, p); }
        }
        protected override void OnPaint(PaintEventArgs e) { PaintTerm(e); Corners(e.Graphics, e.ClipRectangle); }
        void PaintTerm(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.None; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;   /* 21 Dec (Adeeb: "in terminal there is a straight line"): the background is filled without anti-aliasing - with it, the caret blink's repaint (the input row only) left its top edge half-filled, a grey line across the whole terminal */
            if (bgBrush == null || bgFor != ClientSize || bgCol != Bg.ToArgb())   /* hunters17 perf L5: made once per size or colour, not on every paint */
            {
                if (bgBrush != null) bgBrush.Dispose();
                bgBrush = new SolidBrush(Bg); bgFor = ClientSize; bgCol = Bg.ToArgb();
            }
            g.FillRectangle(bgBrush, e.ClipRectangle); g.SmoothingMode = SmoothingMode.AntiAlias;
            float S = Draw.S;
            // the head: the folder you are in
            if (e.ClipRectangle.Top <= (BarH + 1) * S)   /* Hunt3: the window bar only when the repaint reaches it */
            {
            using (var line = new Pen(Color.FromArgb(44, 50, 59))) g.DrawLine(line, 0, BarH * S, Width, BarH * S);
            Kit.Icon(g, "shell", new RectangleF(16 * S, 14 * S, 20 * S, 20 * S), Color.FromArgb(142, 180, 255));
            using (var tb = new SolidBrush(Color.FromArgb(201, 209, 217))) using (var cf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisPath }) if (TitleShown) /* a notice takes the title's place, never on top of it */ g.DrawString(Title, Draw.fBodyB, tb, new RectangleF(44 * S, 0, Math.Max(1, Width - 280 * S), BarH * S), cf);
            PaintBarButtons(g);
            }
            if (Editor != null) { Editor.Bg = Bg; Editor.Fg = Fg; Editor.Paint(g, mono, cw, chh, Pad, TopY, ClientSize, caretOn, Focused); return; }

            bool rewrap = scroll > 0 && anchorLine >= 0 && Cols != cacheCols && cacheCols > 0;
            int count = Relayout(), vis = VisibleRows;
            if (rewrap)
            {   /* review UI-2: a narrower or wider window rewraps every line - keep the same line at the top instead of a row count */
                int idx = -1; for (int r = 0; r < count; r++) { var rw = RowAt(r); if (rw.Line > anchorLine || (rw.Line == anchorLine && rw.From > anchorFrom)) break; if (rw.Line == anchorLine) idx = r; }
                if (idx >= 0) scroll = Math.Max(0, count - vis - idx); lastCount = count;
            }
            if (dragging) lastCount = count;   /* review UI-7: while the thumb is held, the mouse decides where you are */
            // scrolled up: new output must not drag what you're reading away (1.1.6 test - alltools' stream made scrolling back impossible)
            if (scroll > 0 && lastCount >= 0 && count != lastCount) scroll = Math.Max(0, scroll + count - lastCount); lastCount = count;   /* grows or shrinks (a status line or live table going away): the same rows stay on screen */
            int maxScroll = Math.Max(0, count - vis); if (scroll > maxScroll) scroll = maxScroll;
            int first = Math.Max(0, count - vis - scroll), cols = Cols;
            if (scroll > 0 && first < count) { var ar = RowAt(first); anchorLine = ar.Line; anchorFrom = ar.From; } else anchorLine = -1;
            float y = TopY; var sel = SelRange();
            var clip = e.ClipRectangle;
            // 14 Dec (Adeeb's screenshot: a line with output above it): the rows never reach into the window bar, whatever is repainted
            var keep = g.Clip; g.SetClip(new RectangleF(0, (BarH + 1) * S, ClientSize.Width, Math.Max(1, ClientSize.Height - (BarH + 1) * S)), CombineMode.Intersect);
            float numRight = ClientSize.Width - 12 * S;
            for (int r = first; r < count && r < first + vis; r++, y += chh)
            {
                if (y + chh + 4 < clip.Top || y - 4 > clip.Bottom) continue;   /* Hunt3: a caret blink or a status tick repaints a row or two - the other rows aren't drawn again */
                float x = Pad; var row = RowAt(r); int col = 0;
                if (sel != null)
                {
                    int a = Math.Max(row.From, RowSelFrom(sel, row)), b = RowSelTo(sel, row);
                    if (b > a) using (var sb = new SolidBrush(SelColor)) g.FillRectangle(sb, Pad + (a - row.From) * cw, y, (b - a) * cw, chh);
                }
                foreach (var sg in row.S)
                {
                    TextRenderer.DrawText(g, sg.T, mono, new Point((int)(x + col * cw), (int)y), sg.C, TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
                    col += sg.T.Length;
                }
                if (Numbers && !row.IsInput) { int no = NoOf(row); if (no > 0) { string ns = no.ToString(System.Globalization.CultureInfo.InvariantCulture); TextRenderer.DrawText(g, ns, mono, new Point((int)(numRight - ns.Length * cw), (int)y), NumColor, TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping); } }
                // the cursor: a glowing block
                if (row.IsInput && row.Line == caretLine && caretCol >= row.From && (caretCol < row.From + cols || r == count - 1) && caretCol - row.From <= cols)
                {
                    float cx = Pad + (caretCol - row.From) * cw;
                    if (caretOn || !Focused)
                    {
                        if (Focused) using (var glow = new SolidBrush(Color.FromArgb(50, CaretColor))) g.FillRectangle(glow, cx - 2 * S, y - 1 * S, cw + 4 * S, chh + 2 * S);
                        if (Focused) using (var cb = new SolidBrush(CaretColor)) g.FillRectangle(cb, cx, y + 1 * S, cw, chh - 2 * S);
                        else using (var cp = new Pen(CaretColor, 1)) g.DrawRectangle(cp, cx, y + 1 * S, cw, chh - 3 * S);
                        int ic = caretCol - InputStartCol();
                        string under = ic >= 0 && ic < Input.Length ? Input.Substring(ic, 1) : "";
                        if (under != "" && Focused) TextRenderer.DrawText(g, Secret ? "*" : under, mono, new Point((int)cx, (int)y), Bg, TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
                    }
                }
            }
            g.Clip = keep; keep.Dispose();
            var th = Thumb(count, vis);
            if (th.Height > 0) { using (var tb = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillRectangle(tb, Track()); using (var tb = new SolidBrush(Color.FromArgb(dragging || scroll > 0 ? 150 : 90, 139, 148, 158))) g.FillRectangle(tb, th); }
            if (scroll > 0)
            {
                string s = "↓ " + scroll + " more - scroll down or type";
                using (var b = new SolidBrush(Color.FromArgb(200, 31, 111, 235))) { var sz = g.MeasureString(s, Draw.fSmall); var rr = new RectangleF(Width - sz.Width - 30 * S, Height - sz.Height - 14 * S, sz.Width + 16 * S, sz.Height + 6 * S); g.FillRectangle(b, rr); g.DrawString(s, Draw.fSmall, Brushes.White, rr.X + 8 * S, rr.Y + 3 * S); }
            }
        }
        int InputStartCol() { return lines[lines.Count - 1].Len + PromptSegs.Sum(z => z.T.Length); }
        // the blink only repaints the caret's own rows
        void InvalidateCaret()
        {
            if (Editor != null) { var cr = Editor.CaretRect; if (cr.Width > 0) Invalidate(Rectangle.Inflate(Rectangle.Round(cr), 2, 2)); else Invalidate(); return; }   /* the caret's cell, not the whole editor, each blink */
            if (!ShowInput || scroll > 0) return;
            int count = Relayout(), vis = VisibleRows, first = Math.Max(0, count - vis);
            // RG-9: every row of the input, however many it wraps to (walked back from the end while they're input rows)
            for (int r = count - 1; r >= first; r--) { if (!RowAt(r).IsInput) { if (r < count - 1) break; continue; } Invalidate(new Rectangle(0, (int)(TopY + (r - first) * chh - 2 * Draw.S), Width, (int)(chh + 4 * Draw.S) + 2)); }   /* 20 Dec: the focused caret's glow reaches 1 px above and below its row - repainting only the row left that strip behind, the "--------" marks while typing (PLAN-1.1.9) */
        }

        // ---------- scrolling and selection
        int panRest;
        public bool PanBy(int dx, int dy)   /* a finger drag scrolls the output, a row at a time (Touch.cs) */
        {
            if (dy == 0 || chh <= 0) return false; panRest += dy; int r = (int)(panRest / chh); if (r == 0) return true; panRest -= (int)(r * chh);
            if (Editor != null) { Editor.Wheel(r); Invalidate(); return true; }
            int rows = Relayout(); scroll = Math.Max(0, Math.Min(Math.Max(0, rows - VisibleRows), scroll - r)); Invalidate(); return true;
        }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Editor != null) { Editor.Wheel(e.Delta > 0 ? -3 : 3); Invalidate(); return; } int rows = Relayout(); scroll = Math.Max(0, Math.Min(Math.Max(0, rows - VisibleRows), scroll + (e.Delta > 0 ? 3 : -3))); Invalidate(); }
        public void ScrollPage(int dir) { int rows = Relayout(); scroll = Math.Max(0, Math.Min(Math.Max(0, rows - VisibleRows), scroll + dir * (VisibleRows - 2))); Invalidate(); }
        public void Follow() { scroll = 0; }
        // ---------- two buttons in the window bar: Copy (the whole session, or the selection) and Save log (Adeeb, 1.1.6 test day)
        public Action CopyAll, SaveLog; string barFlash = ""; DateTime barFlashAt;
        readonly RectangleF[] barBtns = new RectangleF[2];
        internal bool TitleShown { get { return barFlash == "" || (DateTime.UtcNow - barFlashAt).TotalSeconds >= 2.5; } }   /* the one rule for both: the title or the notice */
        public void Flash(string s) { barFlash = s ?? ""; barFlashAt = DateTime.UtcNow; Invalidate(new Rectangle(0, 0, Width, (int)((BarH + 1) * Draw.S))); var t = new Timer { Interval = 2600 }; t.Tick += delegate { t.Stop(); t.Dispose(); if (!IsDisposed) Invalidate(new Rectangle(0, 0, Width, (int)((BarH + 1) * Draw.S))); }; t.Start(); }
        void PaintBarButtons(Graphics g)
        {
            float S = Draw.S, x = ClientSize.Width - 14 * S; var labels = new[] { SelRange() != null ? L.T("Copy selection") : L.T("Copy all"), L.T("Save log") };   /* review UI-3: no selection-sized string on every blink */
            for (int i = labels.Length - 1; i >= 0; i--)
            {
                var sz = g.MeasureString(labels[i], Draw.fBtn); var r = new RectangleF(x - sz.Width - 26 * S, 8 * S, sz.Width + 26 * S, 32 * S); x = r.X - 8 * S; barBtns[i] = r;
                using (var path = Theme.Round(r, 16 * S)) using (var b = new SolidBrush(Color.FromArgb(40, 46, 55))) g.FillPath(b, path);
                using (var tb = new SolidBrush(Color.FromArgb(226, 231, 237))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(labels[i], Draw.fBtn, tb, r, cf);
            }
            if (!TitleShown)
                using (var fb = new SolidBrush(Color.FromArgb(63, 185, 80))) using (var cf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(barFlash, Draw.fBodyB, fb, new RectangleF(44 * S, 0, Math.Max(1, x - 44 * S), BarH * S), cf);
        }
        // ---------- a scroll bar on the right: drag it, or click above/below the thumb to page
        int lastCount = -1, anchorLine = -1, anchorFrom; bool dragging; float dragOff;
        RectangleF Track() { float S = Draw.S; return new RectangleF(ClientSize.Width - 9 * S, TopY, 6 * S, Math.Max(1, ClientSize.Height - TopY - 8 * Draw.S)); }
        RectangleF Thumb(int count, int vis)
        {
            if (count <= vis) return RectangleF.Empty;
            var t = Track(); float h = Math.Min(t.Height, Math.Max(28 * Draw.S, t.Height * vis / count)), top = count - vis - scroll;   /* review UI-11: never taller than its track */
            return new RectangleF(t.X, t.Y + (t.Height - h) * top / (count - vis), t.Width, h);
        }
        void DragTo(float y)
        {
            int count = Relayout(), vis = VisibleRows; if (count <= vis) return; var t = Track(); var th = Thumb(count, vis);
            float span = Math.Max(1, t.Height - th.Height), top = Math.Max(0, Math.Min(span, y - dragOff - t.Y)) / span * (count - vis);
            scroll = Math.Max(0, Math.Min(count - vis, count - vis - (int)Math.Round(top))); Invalidate();
        }
        bool OnBar(Point p) { return Editor == null && p.X >= ClientSize.Width - 16 * Draw.S && p.Y >= TopY; }
        Point CellAt(Point p)
        {
            int count = Relayout(), vis = VisibleRows; int first = Math.Max(0, count - vis - scroll);
            int r = first + (int)Math.Floor((p.Y - TopY) / chh); r = Math.Max(0, Math.Min(count - 1, r));
            var row = RowAt(r); int c = (int)Math.Round((p.X - Pad) / cw); c = Math.Max(0, Math.Min(row.S.Sum(z => z.T.Length), c));
            return new Point(row.From + c, row.Line);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left && e.Y < BarH * Draw.S) { if (barBtns[0].Contains(e.Location) && CopyAll != null) CopyAll(); else if (barBtns[1].Contains(e.Location) && SaveLog != null) SaveLog(); return; }   /* review UI-4: the buttons work while nano / vim / less own the screen too */
            if (Editor != null) return;
            if (e.Button == MouseButtons.Right) { if (SelectedText() != "") { Copy(); } else if (Paste != null && !TouchPan.Finger()) Paste(); return; }   /* hunters10 touch ML-7: a finger's press-and-hold (often an accident while reading) never pastes */
            if (e.Button == MouseButtons.Left && OnBar(e.Location))
            {
                int count = Relayout(), vis = VisibleRows; var th = Thumb(count, vis); if (th.Height <= 0) return;
                if (e.Y >= th.Top && e.Y <= th.Bottom) { dragging = true; dragOff = e.Y - th.Top; Capture = true; Invalidate(); }
                else ScrollPage(e.Y < th.Top ? 1 : -1);
                return;
            }
            if (e.Button == MouseButtons.Left) { selA = selB = CellAt(e.Location); selecting = true; Capture = true; Invalidate(); }
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) { DragTo(e.Y); return; } Cursor = OnBar(e.Location) ? Cursors.Default : Cursors.IBeam; if (selecting) { int rows0 = Relayout(), vis0 = VisibleRows; if (e.Y < TopY && scroll < rows0 - vis0) scroll++; else if (e.Y > ClientSize.Height - 4 && scroll > 0) scroll--; selB = CellAt(e.Location); Invalidate(); } }   /* review UI-9: dragging past the edge scrolls, so more than a screenful can be selected */
        protected override void OnMouseUp(MouseEventArgs e) { if (dragging) { dragging = false; Capture = false; Invalidate(); return; } if (selecting) { selecting = false; Capture = false; if (selA == selB) ClearSel(); Invalidate(); } }
        public Action Paste;
        public void ClearSel() { selA = selB = new Point(-1, -1); }
        Point[] SelRange()
        {
            if (selA.X < 0 || selA == selB) return null;
            bool aFirst = selA.Y < selB.Y || (selA.Y == selB.Y && selA.X <= selB.X);
            return aFirst ? new[] { selA, selB } : new[] { selB, selA };
        }
        int RowSelFrom(Point[] s, Row r) { if (r.Line < s[0].Y || r.Line > s[1].Y) return int.MaxValue; return r.Line == s[0].Y ? s[0].X : 0; }
        int RowSelTo(Point[] s, Row r) { if (r.Line < s[0].Y || r.Line > s[1].Y) return int.MinValue; int end = r.From + r.S.Sum(z => z.T.Length); return Math.Min(end, r.Line == s[1].Y ? s[1].X : int.MaxValue); }
        public string SelectedText()
        {
            var s = SelRange(); if (s == null) return "";
            var sb = new StringBuilder();
            for (int li = s[0].Y; li <= s[1].Y && li < lines.Count; li++)
            {
                string t = lines[li].Text; int a = li == s[0].Y ? Math.Min(t.Length, s[0].X) : 0, b = li == s[1].Y ? Math.Min(t.Length, s[1].X) : t.Length;
                if (b > a) sb.Append(t, a, b - a); if (li < s[1].Y) sb.Append('\n');
            }
            return sb.ToString();
        }
        public Func<string, string> CopyScrub;   /* hunters11 shell ML-4: the selection is scrubbed like Copy All */
        public bool Copy() { string t = SelectedText(); if (t == "") return false; if (CopyScrub != null) t = CopyScrub(t); try { Clipboard.SetText(t); } catch (Exception e) { if (!(e is System.Runtime.InteropServices.ExternalException || e is System.Threading.ThreadStateException)) throw; } ClearSel(); Invalidate(); return true; }
    }
}
