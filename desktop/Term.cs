// AdeeboMeter's window on Linux - the Terminal: the user's own shell in the window. Windows needed a shell of the app's own; here a real one is
// there already, so this is only its screen (what a VT100 understands, 256 colours and more) and the way to it. Every tool of the app is a command: am.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace AdeeboMeter
{
    struct Cell { public int Ch, Fg, Bg; public byte At; }   /* Ch 0: nothing, or the second half of a wide letter; Fg, Bg: -1 the usual, else RGB; At: 1 bold, 2 faint, 4 italic, 8 underlined, 16 turned round, 32 hidden, 64 second half */

    // what a program writes, turned into a screen
    sealed class Vt
    {
        public const int Keep = 3000; public int Cols, Rows, X, Y; Cell[][] now, other; public readonly List<Cell[]> Past = new List<Cell[]>(); public bool Alt, Cursor = true, AppKeys, Bracket; public string Title = ""; public Action<string> Answer = delegate { };
        Cell pen = new Cell { Fg = -1, Bg = -1 }; int top, bottom, sx, sy, osx, osy; Cell spen; bool wrap, auto = true, origin, line0, insert; bool[] tabs; readonly Decoder utf = Encoding.UTF8.GetDecoder(); char high;
        int st; string args = ""; readonly StringBuilder osc = new StringBuilder(); int last;   /* st: 0 text, 1 after ESC, 2 CSI, 3 OSC and its kin, 4 ESC inside one, 5 the letter of a character set */
        public Vt(int c, int r) { Cols = c; Rows = r; now = Blank(r, c); other = Blank(r, c); bottom = r - 1; Tabs(); spen = pen; }
        static Cell[][] Blank(int r, int c) { return Enumerable.Range(0, r).Select(i => Row(c, -1)).ToArray(); }
        static Cell[] Row(int c, int bg) { var l = new Cell[c]; for (int i = 0; i < c; i++) l[i] = new Cell { Fg = -1, Bg = bg }; return l; }
        void Tabs() { tabs = new bool[Cols]; for (int i = 8; i < Cols; i += 8) tabs[i] = true; }
        public Cell[] At(int y) { return now[y]; }
        public void Size(int c, int r)
        {
            c = Math.Max(2, c); r = Math.Max(2, r); if (c == Cols && r == Rows) return; int cut = Math.Max(0, Y - r + 1);
            Func<Cell[][], int, Cell[][]> fit = (o, from) => { var n = Blank(r, c); for (int i = 0; i < r && i + from < o.Length; i++) Array.Copy(o[i + from], n[i], Math.Min(c, o[i + from].Length)); return n; };
            if (!Alt) for (int i = 0; i < cut; i++) Push(now[i]); now = fit(now, cut); int cut2 = Alt ? Math.Max(0, osy - r + 1) : 0; for (int i = 0; i < cut2; i++) Push(other[i]); osy -= cut2; other = fit(other, cut2); Cols = c; Rows = r; top = 0; bottom = r - 1; X = Math.Min(X, c - 1); Y = Math.Min(Y - cut, r - 1); sx = Math.Min(sx, c - 1); sy = Math.Min(sy, r - 1); wrap = false; Tabs();
        }
        void Push(Cell[] l) { Past.Add(l); if (Past.Count > Keep + 300) Past.RemoveRange(0, 300); }
        void Up(int n) { for (; n > 0; n--) { var l = now[top]; if (top == 0 && !Alt) { Push(l); l = Row(Cols, pen.Bg); } else for (int i = 0; i < Cols; i++) l[i] = new Cell { Fg = -1, Bg = pen.Bg }; Array.Copy(now, top + 1, now, top, bottom - top); now[bottom] = l; } }
        void Down(int n) { for (; n > 0; n--) { Array.Copy(now, top, now, top + 1, bottom - top); now[top] = Row(Cols, pen.Bg); } }
        void Feed() { if (Y == bottom) Up(1); else if (Y < Rows - 1) Y++; }
        void Clear(int y, int a, int b) { for (int i = Math.Max(0, a); i < Math.Min(Cols, b); i++) now[y][i] = new Cell { Fg = -1, Bg = pen.Bg }; }
        public void Write(byte[] b, int n) { var c = new char[n + 4]; int k = utf.GetChars(b, 0, n, c, 0); for (int i = 0; i < k; i++) Char(c[i]); }
        internal void Say(string s) { var b = Encoding.UTF8.GetBytes(s); Write(b, b.Length); }
        // two places wide: East Asian letters and pictures
        internal static int Wide(int c) { return c >= 0x1100 && (c <= 0x115F || c >= 0x2E80 && c <= 0x303E || c >= 0x3041 && c <= 0x33FF || c >= 0x3400 && c <= 0x4DBF || c >= 0x4E00 && c <= 0x9FFF || c >= 0xA000 && c <= 0xA4CF || c >= 0xAC00 && c <= 0xD7A3 || c >= 0xF900 && c <= 0xFAFF || c >= 0xFE30 && c <= 0xFE6F || c >= 0xFF00 && c <= 0xFF60 || c >= 0xFFE0 && c <= 0xFFE6 || c >= 0x1F300 && c <= 0x1F64F || c >= 0x1F680 && c <= 0x1F6FF || c >= 0x1F900 && c <= 0x1F9FF || c >= 0x20000 && c <= 0x3FFFD) ? 2 : c >= 0x300 && c <= 0x36F || c >= 0x200B && c <= 0x200F || c >= 0xFE00 && c <= 0xFE0F || c == 0xFEFF ? 0 : 1; }
        void Char(char c)
        {
            if (st == 3) { if (c == 7) { Osc(); st = 0; } else if (c == 27) st = 4; else if (c == 24 || c == 26) st = 0; else if (osc.Length < 4096) osc.Append(c); return; } if (st == 4) { Osc(); st = 0; if (c == '\\') return; st = 1; }
            if (c < 32 || c == 127) { if (c == 27) { st = 1; args = ""; } else if (c == 24 || c == 26) st = 0; else Control(c); return; }
            if (st == 0) { if (char.IsHighSurrogate(c)) { high = c; return; } int u = char.IsLowSurrogate(c) ? high == 0 ? 0xFFFD : char.ConvertToUtf32(high, c) : c; high = (char)0; Put(u); return; } if (st == 1) { Esc(c); return; } if (st == 5) { if (args == "(") line0 = c == '0'; st = 0; return; }
            if (c >= 0x40 && c <= 0x7E) { st = 0; Csi(c); } else if (args.Length < 200) args += c;
        }
        void Control(char c) { switch ((int)c) { case 8: if (X > 0) X--; wrap = false; break; case 9: do X++; while (X < Cols - 1 && !(X < Cols && tabs[X])); X = Math.Min(X, Cols - 1); break; case 10: case 11: case 12: Feed(); wrap = false; break; case 13: X = 0; wrap = false; break; } }
        const string lines = "◆▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·";
        void Put(int u)
        {
            if (line0 && u >= 0x60 && u <= 0x7E) u = lines[u - 0x60]; int w = Wide(u); if (w == 0) return; if (wrap && auto) { X = 0; Feed(); } wrap = false; if (w == 2 && X == Cols - 1) { if (!auto) return; X = 0; Feed(); }
            var l = now[Y]; if (insert) for (int i = Cols - 1; i >= X + w; i--) l[i] = l[i - w]; if ((l[X].At & 64) != 0 && X > 0) l[X - 1].Ch = 0; if (X + w < Cols && (l[X + w].At & 64) != 0) { l[X + w].Ch = 0; l[X + w].At = 0; } var p = pen; p.Ch = u; l[X] = p; if (w == 2) { p.Ch = 0; p.At |= 64; l[X + 1] = p; } last = u; if (X + w >= Cols) { X = Cols - 1; wrap = true; } else X += w;
        }
        void Osc() { string s = osc.ToString(); osc.Clear(); if (s.StartsWith("0;", StringComparison.Ordinal) || s.StartsWith("2;", StringComparison.Ordinal)) Title = new string(s.Substring(2).Where(z => !char.IsControl(z)).Take(120).ToArray()); }   /* everything else is left out: a program may not read or set the clipboard from here */
        void Esc(char c)
        {
            st = 0; switch (c)
            {
                case '[': st = 2; args = ""; break; case ']': case 'P': case '_': case '^': case 'X': st = 3; osc.Clear(); break; case '(': case ')': case '*': case '+': case '#': case '%': args = c.ToString(); st = 5; break;
                case '7': Save(); break; case '8': Back(); break; case 'D': Feed(); break; case 'E': X = 0; Feed(); break; case 'M': if (Y == top) Down(1); else if (Y > 0) Y--; break; case 'H': tabs[X] = true; break; case 'c': Reset(); break;
            }
        }
        void Reset() { pen = new Cell { Fg = -1, Bg = -1 }; now = Blank(Rows, Cols); X = Y = top = 0; bottom = Rows - 1; Alt = AppKeys = Bracket = origin = insert = line0 = wrap = false; Cursor = auto = true; Tabs(); }
        void Save() { sx = X; sy = Y; spen = pen; } void Back() { X = Math.Min(sx, Cols - 1); Y = Math.Min(sy, Rows - 1); pen = spen; wrap = false; }
        void Csi(char c)
        {
            string a = args; char q = a != "" && a[0] >= '<' && a[0] <= '?' ? a[0] : ' '; if (q != ' ') a = a.Substring(1); string mid = new string(a.Where(z => z >= ' ' && z <= '/').ToArray()); if (mid != "") { if (mid == "!" && c == 'p') Reset(); return; }
            var p = a.Split(';').Select(z => { int v; return int.TryParse(z.Split(':')[0], out v) ? Math.Min(v, 9999) : -1; }).ToArray(); Func<int, int, int> n = (i, d) => i < p.Length && p[i] > 0 ? p[i] : d; if (q == '?' && (c == 'h' || c == 'l')) { foreach (var m in p) Mode(m, c == 'h'); return; } if (q != ' ') return;
            switch (c)
            {
                case 'A': Y = Math.Max(Y >= top ? top : 0, Y - n(0, 1)); break; case 'B': case 'e': Y = Math.Min(Y <= bottom ? bottom : Rows - 1, Y + n(0, 1)); break; case 'C': case 'a': X = Math.Min(Cols - 1, X + n(0, 1)); break; case 'D': X = Math.Max(0, X - n(0, 1)); break;
                case 'E': X = 0; Y = Math.Min(Rows - 1, Y + n(0, 1)); break; case 'F': X = 0; Y = Math.Max(0, Y - n(0, 1)); break; case 'G': case '`': X = Math.Min(Cols, n(0, 1)) - 1; break; case 'd': Y = Math.Min(Rows - 1, (origin ? top : 0) + n(0, 1) - 1); break; case 'H': case 'f': Y = Math.Min(origin ? bottom : Rows - 1, (origin ? top : 0) + n(0, 1) - 1); X = Math.Min(Cols, n(1, 1)) - 1; break;
                case 'J': { int k = n(0, 0); if (k == 0) { Clear(Y, X, Cols); for (int i = Y + 1; i < Rows; i++) Clear(i, 0, Cols); } else if (k == 1) { for (int i = 0; i < Y; i++) Clear(i, 0, Cols); Clear(Y, 0, X + 1); } else if (k == 2) for (int i = 0; i < Rows; i++) Clear(i, 0, Cols); else if (k == 3) Past.Clear(); break; }
                case 'K': { int k = n(0, 0); Clear(Y, k == 0 ? X : 0, k == 1 ? X + 1 : Cols); break; } case 'X': Clear(Y, X, X + n(0, 1)); break;
                case 'P': { int k = Math.Min(n(0, 1), Cols - X); Array.Copy(now[Y], X + k, now[Y], X, Cols - X - k); Clear(Y, Cols - k, Cols); break; } case '@': { int k = Math.Min(n(0, 1), Cols - X); Array.Copy(now[Y], X, now[Y], X + k, Cols - X - k); Clear(Y, X, X + k); break; }
                case 'L': case 'M': if (Y >= top && Y <= bottom) { int t = top; top = Y; bool was = Alt; Alt = true; int k = Math.Min(n(0, 1), bottom - top + 1); if (c == 'L') Down(k); else Up(k); Alt = was; top = t; X = 0; } break; case 'S': Up(Math.Min(n(0, 1), Rows)); break; case 'T': Down(Math.Min(n(0, 1), Rows)); break;
                case 'r': top = Math.Min(Rows - 2, n(0, 1) - 1); bottom = Math.Min(Rows, n(1, Rows)) - 1; if (bottom <= top) { top = 0; bottom = Rows - 1; } X = 0; Y = origin ? top : 0; break; case 'm': Sgr(a); return; case 's': Save(); break; case 'u': Back(); break; case 'g': if (n(0, 0) == 3) Array.Clear(tabs, 0, tabs.Length); else tabs[X] = false; break; case 'h': case 'l': if (p[0] == 4) insert = c == 'h'; return;
                case 'b': if (last != 0) for (int i = Math.Min(n(0, 1), Cols * Rows); i > 0; i--) Put(last); return; case 'n': if (p[0] == 6) Answer("\x1b[" + (Y + 1 - (origin ? top : 0)) + ";" + (X + 1) + "R"); else if (p[0] == 5) Answer("\x1b[0n"); return; case 'c': Answer("\x1b[?6c"); return; default: return;
            }
            wrap = false;
        }
        void Mode(int m, bool on)
        {
            switch (m)
            {
                case 1: AppKeys = on; break; case 6: origin = on; X = 0; Y = on ? top : 0; break; case 7: auto = on; break; case 25: Cursor = on; break; case 2004: Bracket = on; break;
                case 47: case 1047: case 1049: if (on == Alt) break; if (on && m == 1049) { osx = X; osy = Y; spen = pen; } var t = now; now = other; other = t; Alt = on; if (on) { pen.Bg = -1; for (int i = 0; i < Rows; i++) Clear(i, 0, Cols); } else if (m == 1049) { X = Math.Min(osx, Cols - 1); Y = Math.Min(osy, Rows - 1); pen = spen; } top = 0; bottom = Rows - 1; wrap = false; break;
            }
        }
        static readonly int[] basic = { 0x2A2F37, 0xF85149, 0x3FDC6E, 0xE6AA32, 0x58A6FF, 0xBC8CFF, 0x39CFDC, 0xC9D1D9, 0x7D8590, 0xFF7B72, 0x7EE787, 0xF2CC60, 0x79C0FF, 0xD2A8FF, 0x76E3EA, 0xFFFFFF };
        internal static int Of(int i) { if (i < 0 || i > 255) return -1; if (i < 16) return basic[i]; if (i > 231) { int v = 8 + (i - 232) * 10; return v << 16 | v << 8 | v; } i -= 16; Func<int, int> k = z => z == 0 ? 0 : 55 + z * 40; return k(i / 36) << 16 | k(i / 6 % 6) << 8 | k(i % 6); }
        void Sgr(string a)
        {
            var p = a.Replace("::", ":").Split(';', ':').Select(z => { int v; return int.TryParse(z, out v) ? v : 0; }).ToArray(); for (int i = 0; i < p.Length; i++)
            {
                int v = p[i]; if (v == 0) pen = new Cell { Fg = -1, Bg = -1 }; else if (v == 1) pen.At |= 1; else if (v == 2) pen.At |= 2; else if (v == 3) pen.At |= 4; else if (v == 4) pen.At |= 8; else if (v == 7) pen.At |= 16; else if (v == 8) pen.At |= 32; else if (v == 22) pen.At &= 252; else if (v == 23) pen.At &= 251; else if (v == 24) pen.At &= 247; else if (v == 27) pen.At &= 239; else if (v == 28) pen.At &= 223;
                else if (v >= 30 && v < 38) pen.Fg = basic[v - 30]; else if (v == 39) pen.Fg = -1; else if (v >= 40 && v < 48) pen.Bg = basic[v - 40]; else if (v == 49) pen.Bg = -1; else if (v >= 90 && v < 98) pen.Fg = basic[v - 82]; else if (v >= 100 && v < 108) pen.Bg = basic[v - 92];
                else if (v == 38 || v == 48) { int col = -1; if (i + 2 < p.Length && p[i + 1] == 5) { col = Of(p[i + 2]); i += 2; } else if (i + 4 < p.Length && p[i + 1] == 2) { col = (p[i + 2] & 255) << 16 | (p[i + 3] & 255) << 8 | p[i + 4] & 255; i += 4; } else break; if (v == 38) pen.Fg = col; else pen.Bg = col; }
            }
        }
        public static string Text(Cell[] l, int a, int b) { var s = new StringBuilder(); for (int i = a; i < Math.Min(b, l.Length); i++) if ((l[i].At & 64) == 0) s.Append(l[i].Ch == 0 ? " " : char.ConvertFromUtf32(l[i].Ch)); return s.ToString().TrimEnd(); }
    }

    // the shell behind it, in a terminal of its own as any other terminal gives one
    sealed class Pty : IDisposable
    {
        [DllImport("libc", SetLastError = true)] static extern int posix_openpt(int flags); [DllImport("libc")] static extern int grantpt(int fd); [DllImport("libc")] static extern int unlockpt(int fd); [DllImport("libc")] static extern int kill(int pid, int signal); [DllImport("libc")] static extern int ptsname_r(int fd, byte[] b, nint n); [DllImport("libc")] static extern int ioctl(int fd, nuint what, ref Win size); [StructLayout(LayoutKind.Sequential)] struct Win { public ushort R, C, X, Y; }
        readonly SafeFileHandle fd; readonly FileStream io; Process p; readonly int leader; public volatile bool Ended;
        public Pty(string shell, int c, int r, Action<byte[], int> got, Action end)
        {
            int f = posix_openpt(2 | 0x100 | 0x80000); if (f < 0) throw new IOException("no terminal to be had"); fd = new SafeFileHandle((IntPtr)f, true); var n = new byte[128]; if (grantpt(f) != 0 || unlockpt(f) != 0 || ptsname_r(f, n, n.Length) != 0) { fd.Dispose(); throw new IOException("no terminal to be had"); } Size(c, r); string name = Encoding.ASCII.GetString(n, 0, Array.IndexOf(n, (byte)0));
            // setsid -c: a session of its own, with this terminal as its own - Ctrl+C and job control work, and closing the window ends it
            var i = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, WorkingDirectory = Directory.Exists(Here.Home) ? Here.Home : "/" }; foreach (var a in new[] { "-c", "exec setsid -c -w \"$1\" <\"$0\" >\"$0\" 2>&1", name, shell }) i.ArgumentList.Add(a); i.Environment["TERM"] = "xterm-256color"; i.Environment["COLORTERM"] = "truecolor"; i.Environment["TERM_PROGRAM"] = "AdeeboMeter"; i.Environment.Remove("AB_SG"); string bin = Path.GetDirectoryName(Tools.More), path = Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin"; if (!path.Split(':').Contains(bin)) i.Environment["PATH"] = path + ":" + bin;
            try { p = Process.Start(i); } catch (System.ComponentModel.Win32Exception e) { fd.Dispose(); throw new IOException(e.Message, e); } leader = p.Id; io = new FileStream(fd, FileAccess.ReadWrite, 0); new Thread(() => { var b = new byte[16384]; try { while (true) { int k = io.Read(b, 0, b.Length); if (k <= 0) break; got(b, k); } } catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is UnauthorizedAccessException) { } Ended = true; keys.CompleteAdding(); try { p.WaitForExit(1000); p.Dispose(); } catch (InvalidOperationException) { } end(); }) { IsBackground = true, Name = "terminal" }.Start(); new Thread(Write) { IsBackground = true, Name = "keys" }.Start();
        }
        // the keys go out in the order they came, by a thread of their own: a program that doesn't read would hold the window otherwise
        readonly System.Collections.Concurrent.BlockingCollection<byte[]> keys = new System.Collections.Concurrent.BlockingCollection<byte[]>(4096);
        void Write() { try { foreach (var b in keys.GetConsumingEnumerable()) io.Write(b, 0, b.Length); } catch (Exception e) when (e is IOException || e is ObjectDisposedException) { } }
        public void Send(string s) { if (Ended || s == "") return; try { keys.TryAdd(Encoding.UTF8.GetBytes(s)); } catch (InvalidOperationException) { } }
        public void Size(int c, int r) { var s = new Win { R = (ushort)r, C = (ushort)c }; if (!fd.IsClosed) ioctl((int)fd.DangerousGetHandle(), 0x5414, ref s); }
        // the reader still waits inside the terminal, so closing it alone says nothing to the shell: it is told as any terminal tells it, and ends what it started
        public void Dispose() { bool on = !Ended; Ended = true; keys.CompleteAdding(); if (on && leader > 1) { kill(-leader, 1); kill(leader, 1); kill(-leader, 18); } fd.Dispose(); }
    }

    static partial class Win
    {
        static Vt vt; static Pty pty; static readonly object vl = new object(); static int back, drawn; static RectangleF tr; static float cellW, cellH; static bool picking; static Point pa, pb; static bool marked; static string termBad = "";
        public static bool InTerm { get { return Tab == "shell" && !finding && focus == "terminal" && pty != null && !pty.Ended; } }   /* the keys are the shell's */
        static readonly Color shBg = Color.FromArgb(23, 26, 31), shFg = Color.FromArgb(201, 209, 217);
        static string Shell { get { string s = Environment.GetEnvironmentVariable("SHELL"); return !string.IsNullOrEmpty(s) && File.Exists(s) ? s : File.Exists("/bin/bash") ? "/bin/bash" : "/bin/sh"; } }
        static void Launch(int c, int r)
        {
            termBad = ""; var v = vt = new Vt(c, r); back = 0; marked = false; try { Pty mine = null; mine = pty = new Pty(Shell, c, r, (b, n) => { lock (vl) v.Write(b, n); Soon(); }, () => { Soon(); }); v.Answer = s => mine.Send(s); focus = "terminal"; } catch (IOException e) { termBad = e.Message; }
        }
        static void Soon() { if (Interlocked.Exchange(ref drawn, 1) == 0) new Timer(o => { ((Timer)o).Dispose(); Interlocked.Exchange(ref drawn, 0); if (Tab == "shell") Repaint(); }).Change(33, Timeout.Infinite); }   /* a flood of text is drawn 30 times a second, not once a line */
        public static void EndTerm() { var p = pty; pty = null; vt = null; if (p != null) p.Dispose(); }
        static void TermSend(string s) { back = 0; marked = false; pty.Send(s); }
        static float Terminal(Graphics g, float x, float y, float w)
        {
            float h = Math.Max(140 * S, view.Height - 72 * S); var tf = StringFormat.GenericTypographic; var f = Draw.fMono; cellW = g.MeasureString("MMMMMMMMMMMMMMMMMMMM", f, PointF.Empty, tf).Width / 20; cellH = (float)Math.Ceiling(f.GetHeight() * 1.08f); var box = new RectangleF(x, y + 40 * S, w, h); int cols = Math.Max(20, (int)((w - 24 * S) / cellW)), rows = Math.Max(4, (int)((h - 20 * S) / cellH));
            if (vt == null) Launch(cols, rows); else if (cols != vt.Cols || rows != vt.Rows) { lock (vl) vt.Size(cols, rows); if (pty != null) pty.Size(cols, rows); marked = false; } bool gone = pty == null || pty.Ended;
            float bx = x; if (gone) { var b = Btn(g, L.T("New shell"), L.IsRtl ? x + w - Mw(L.T("New shell"), Draw.fBtn) - 28 * S : x, y, true, () => { vt = null; focus = "terminal"; }); if (termBad != "") T(g, termBad, Draw.fSmall, Theme.LvText(2), x + b.Width + 12 * S, y + 9 * S, w - b.Width - 12 * S); }
            else foreach (var c in new[] { new[] { "Every tool", "am" }, new[] { "How is my network?", "adeebometer status" }, new[] { "Ping", "adeebometer ping 1.1.1.1" } }) { string t = L.T(c[0]); float pw = Mw(t, Draw.fBody) + 26 * S; if (bx + pw > x + w) break; var r = Mir(new RectangleF(bx, y, pw, 30 * S), x, w); var col = Kit.Pick(g, r, false); T(g, t, Draw.fBody, col, r.X, y + (30 * S - Draw.fBody.GetHeight()) / 2, pw, StringAlignment.Center); string run = c[1]; Act(r, t, () => { if (vt != null && !vt.Alt) TermSend("\x15" + run + "\r"); focus = "terminal"; }); Ring(g, r, t, 15 * S); bx += pw + 8 * S; }
            string tip = L.T("Ctrl+Shift+C copies · Ctrl+Shift+V pastes · Ctrl+Tab leaves"); float left = w - (bx - x) - 12 * S; if (!gone && left > Mw(tip, Draw.fSmall)) { var r = Mir(new RectangleF(bx + 4 * S, 0, left, 1), x, w); T(g, tip, Draw.fSmall, Theme.Muted, r.X, y + 8 * S, left, StringAlignment.Far); }
            Theme.Fill(g, box, 12 * S, shBg); if (InTerm) Theme.Stroke(g, box, 12 * S, Theme.BlueLine, 1.5f * S); tox = ox; toy = oy; tr = new RectangleF(box.X + 12 * S, box.Y + 10 * S, cols * cellW, rows * cellH); Act(box, "terminal", () => { focus = "terminal"; if (pty == null || pty.Ended) return; }); var clip = g.Save(); g.IntersectClip(box);
            lock (vl)
            {
                back = Math.Max(0, Math.Min(back, vt.Alt ? 0 : vt.Past.Count)); Point a, b; Ends(out a, out b); for (int r = 0; r < rows; r++)
                {
                    int k = vt.Past.Count - back + r; if (vt.Alt) k = vt.Past.Count + r; var l = k < vt.Past.Count ? vt.Past[k] : vt.At(k - vt.Past.Count); float ry = tr.Y + r * cellH; int i = 0; while (i < Math.Min(cols, l.Length))
                    {
                        int e = i + 1; bool plain = l[i].Ch < 128; if (plain) while (e < Math.Min(cols, l.Length) && l[e].Ch < 128 && l[e].Fg == l[i].Fg && l[e].Bg == l[i].Bg && l[e].At == l[i].At) e++; else while (e < l.Length && (l[e].At & 64) != 0) e++; int fg = l[i].Fg, bg = l[i].Bg; Color cf = fg < 0 ? shFg : Color.FromArgb(fg >> 16, fg >> 8 & 255, fg & 255), cb = bg < 0 ? shBg : Color.FromArgb(bg >> 16, bg >> 8 & 255, bg & 255); int at = l[i].At; if ((at & 16) != 0) { var z = cf; cf = cb; cb = z; } if ((at & 2) != 0) cf = Kit.Mix(cf, cb, 0.4f);
                        if (bg >= 0 || (at & 16) != 0) using (var bb = new SolidBrush(cb)) g.FillRectangle(bb, tr.X + i * cellW, ry, (e - i) * cellW + 0.5f, cellH); string s = plain ? new string(Enumerable.Range(i, e - i).Select(z => l[z].Ch == 0 ? ' ' : (char)l[z].Ch).ToArray()) : char.ConvertFromUtf32(l[i].Ch); if ((at & 32) == 0 && s.Trim() != "") using (var fb = new SolidBrush(cf)) { g.DrawString(s, f, fb, tr.X + i * cellW, ry, tf); if ((at & 1) != 0) g.DrawString(s, f, fb, tr.X + i * cellW + 0.5f * S, ry, tf); if ((at & 8) != 0) using (var pn = new Pen(cf, S)) g.DrawLine(pn, tr.X + i * cellW, ry + cellH - 2 * S, tr.X + e * cellW, ry + cellH - 2 * S); } i = e;
                    }
                    if (marked && k >= a.Y && k <= b.Y) { int from = k == a.Y ? a.X : 0, to = k == b.Y ? b.X : cols; if (to > from) using (var sb = new SolidBrush(Color.FromArgb(90, 88, 166, 255))) g.FillRectangle(sb, tr.X + from * cellW, ry, (to - from) * cellW, cellH); }
                }
                if (vt.Cursor && back == 0 && !gone) { var cr = new RectangleF(tr.X + vt.X * cellW, tr.Y + vt.Y * cellH, cellW, cellH); if (InTerm) using (var cb = new SolidBrush(Color.FromArgb(150, shFg))) g.FillRectangle(cb, cr); else using (var pn = new Pen(shFg, S)) g.DrawRectangle(pn, cr.X, cr.Y, cr.Width, cr.Height); }
            }
            g.Restore(clip); return y + 40 * S + h;
        }
        // ---------- marking with the mouse: line and place in all the text there is
        static Point Place(float x, float y) { int c = (int)Math.Round((x - ox - tr.X) / cellW), r = (int)Math.Floor((y - oy - tr.Y) / cellH); return new Point(Math.Max(0, Math.Min(vt.Cols, c)), Math.Max(0, Math.Min(vt.Rows - 1, r)) + vt.Past.Count - back); }
        static float tox, toy; static bool InBox(float x, float y) { return Tab == "shell" && vt != null && !finding && tr.Contains(x - tox, y - toy); }
        static void Ends(out Point a, out Point b) { a = pa; b = pb; if (b.Y < a.Y || b.Y == a.Y && b.X < a.X) { a = pb; b = pa; } }
        static string Marked() { if (!marked || vt == null) return ""; Point a, b; Ends(out a, out b); var s = new List<string>(); lock (vl) for (int k = a.Y; k <= b.Y && k < vt.Past.Count + vt.Rows; k++) { var l = k < vt.Past.Count ? vt.Past[k] : vt.At(k - vt.Past.Count); s.Add(Vt.Text(l, k == a.Y ? a.X : 0, k == b.Y ? b.X : l.Length)); } return string.Join("\n", s); }
        static bool TermDown(float x, float y) { if (!InBox(x, y)) return false; ox = tox; oy = toy; lock (vl) pa = pb = Place(x, y); ox = oy = 0; picking = true; marked = false; focus = "terminal"; field = null; Repaint(); return true; }
        static bool TermMove(float x, float y) { if (!picking) return false; ox = tox; oy = toy; lock (vl) pb = Place(x, y); ox = oy = 0; marked = pa != pb; return true; }
        static bool TermWheel(float d) { if (Tab != "shell" || vt == null || finding) return false; if (vt.Alt) { if (InTerm) pty.Send(string.Concat(Enumerable.Repeat(vt.AppKeys ? d > 0 ? "\x1bOA" : "\x1bOB" : d > 0 ? "\x1b[A" : "\x1b[B", 3))); } else back = Math.Max(0, back + (d > 0 ? 3 : -3)); Repaint(); return true; }
        // what a key says to a shell. name: Avalonia's name of the key; null: not a shell's key, the letters come by themselves
        internal static string KeyText(string name, bool ctrl, bool shift, bool alt, bool app)
        {
            int m = 1 + (shift ? 1 : 0) + (alt ? 2 : 0) + (ctrl ? 4 : 0); Func<char, string> arrow = c => m > 1 ? "\x1b[1;" + m + c : (app ? "\x1bO" : "\x1b[") + c; Func<int, string> tilde = n => "\x1b[" + n + (m > 1 ? ";" + m : "") + "~"; string a = alt ? "\x1b" : "";
            switch (name)
            {
                case "Up": return arrow('A'); case "Down": return arrow('B'); case "Right": return arrow('C'); case "Left": return arrow('D'); case "Home": return arrow('H'); case "End": return arrow('F'); case "Return": case "Enter": return a + "\r"; case "Back": return a + (ctrl ? "\x08" : "\x7f"); case "Tab": return shift ? "\x1b[Z" : "\t"; case "Escape": return a + "\x1b"; case "Insert": return tilde(2); case "Delete": return tilde(3); case "PageUp": case "Prior": return tilde(5); case "PageDown": case "Next": return tilde(6);
                case "F1": case "F2": case "F3": case "F4": return m > 1 ? "\x1b[1;" + m + "PQRS"[name[1] - '1'] : "\x1bO" + "PQRS"[name[1] - '1']; case "F5": return tilde(15); case "F6": return tilde(17); case "F7": return tilde(18); case "F8": return tilde(19); case "F9": return tilde(20); case "F10": return tilde(21); case "F11": return tilde(23); case "F12": return tilde(24); case "Space": return ctrl ? a + "\0" : null; case "OemOpenBrackets": return ctrl ? "\x1b" : null; case "Oem5": case "OemPipe": case "OemBackslash": return ctrl ? "\x1c" : null; case "Oem6": case "OemCloseBrackets": return ctrl ? "\x1d" : null; case "OemMinus": return ctrl && shift ? "\x1f" : null;
            }
            if (name.Length == 1 && name[0] >= 'A' && name[0] <= 'Z') { if (ctrl) return a + (char)(name[0] - 64); if (alt) return "\x1b" + (shift ? name[0] : char.ToLowerInvariant(name[0])); } return null;
        }
        // true: the shell has it, or the terminal did something with it
        public static bool TermKey(string name, bool ctrl, bool shift, bool alt)
        {
            if (!InTerm) return false; if (ctrl && name == "Tab") { focus = ""; Press(Key.Tab); return true; } if (ctrl && !shift && (name == "OemPlus" || name == "Add" || name == "OemMinus" || name == "Subtract" || name == "D0")) return false; if (ctrl && shift && name == "C") { string s = Marked(); if (s != "") Copy(s); return true; } if (ctrl && shift && name == "K") { Search(true); return true; }
            if (shift && !ctrl && (name == "PageUp" || name == "PageDown" || name == "Prior" || name == "Next") && !vt.Alt) { back = Math.Max(0, back + (name == "PageUp" || name == "Prior" ? vt.Rows - 2 : 2 - vt.Rows)); Repaint(); return true; } string t = KeyText(name, ctrl, shift, alt, vt.AppKeys); if (t == null) return false; TermSend(t); return true;
        }
        public static void TermType(string s, bool alt) { if (!string.IsNullOrEmpty(s)) TermSend((alt ? "\x1b" : "") + s); }
        // pasted text can't press Enter by itself where the shell knows the difference, and brings no hidden keys with it
        public static void TermPaste(string s) { if (string.IsNullOrEmpty(s) || !InTerm) return; s = new string(s.Replace("\r\n", "\n").Replace('\n', '\r').Where(c => c == '\r' || c == '\t' || !char.IsControl(c)).ToArray()); TermSend(vt.Bracket ? "\x1b[200~" + s + "\x1b[201~" : s); }
    }
}
