// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== what the drawing needs from Windows itself. The colours, shapes and type are in src/Look (28 Dec), shared with the Linux window
    static partial class Theme
    {
        public static bool SystemDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                { var v = k == null ? null : k.GetValue("AppsUseLightTheme"); return v is int && (int)v == 0; }
            }
            catch { return false; }
        }
        // one copy of the logo for every window that can show in the taskbar - a window without it showed Windows' plain default icon (1.1.6 test)
        static Icon appIcon; public static Icon AppIcon { get { if (appIcon == null) appIcon = MakeIcon(32); return appIcon; } }
        public static Icon MakeIcon(int size) { return MakeIcon(size, false); }
        // mark: a small red dot in the corner - something major happened and History hasn't been opened since (20 Dec)
        public static Icon MakeIcon(int size, bool mark)
        {
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent); Logo(g, new RectangleF(0, 0, size, size), false);
                    if (mark) { float d = Math.Max(6, size * 0.42f); var r = new RectangleF(size - d, size - d, d, d); using (var w = new SolidBrush(Color.White)) g.FillEllipse(w, r); r.Inflate(-Math.Max(1, size / 16f), -Math.Max(1, size / 16f)); using (var red = new SolidBrush(Color.FromArgb(214, 48, 49))) g.FillEllipse(red, r); }
                }
                IntPtr h = bmp.GetHicon();
                try { using (var tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone(); }
                finally { Native.DestroyIcon(h); }
            }
        }
        // A real Windows .ico of the logo (PNG images inside, 16 to 256 px) - for the exe, the Start menu and Settings > Apps.
        public static byte[] IcoBytes()
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            var pngs = new List<byte[]>();
            foreach (int sz in sizes)
                using (var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent); Logo(g, new RectangleF(0, 0, sz, sz), sz >= 48); }
                    using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
                }
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int off = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32); w.Write(pngs[i].Length); w.Write(off); off += pngs[i].Length;
                }
                foreach (var p in pngs) w.Write(p);
                w.Flush(); return ms.ToArray();
            }
        }
    }
    static partial class Draw
    {
        // a control and everything in it: a font from the old set becomes the one in the same role in the set in use now
        public static void SwapFonts(Control root, Font[] before)
        {
            var now = Grab(); var map = new Dictionary<Font, Font>(SameFont.One);   /* by object, not by value: in Bangla the heading and the body can be equal fonts in different roles */
            for (int i = 0; i < before.Length && i < now.Length; i++) if (before[i] != null && now[i] != null && !ReferenceEquals(before[i], now[i]) && !map.ContainsKey(before[i])) map[before[i]] = now[i];
            if (map.Count == 0 || root == null) return;
            Action<Control> walk = null; walk = c => { Font nf; if (map.TryGetValue(c.Font, out nf)) c.Font = nf; foreach (Control k in c.Controls) walk(k); };
            walk(root);
        }

        // ---------- the buddy: a little face for the five dots. All green: smug (a wink now and then). Your PC busy: sweating.
        // Your Wi-Fi or router: dizzy. Past the router (provider, DNS, internet) red: betrayed. Amber anywhere: worried. Asleep
        // on the folded chip while all is quiet. Drawn with a few lines - no pictures, nothing loaded.
        public static string BuddyMood(Snap s)
        {
            // a reaction first (a tool run, an outage starting or ending...) - never on a replayed minute
            string re = s != null && !(s.Chip ?? "").StartsWith("«", StringComparison.Ordinal) ? BuddyReact.Now(s.Level) : null;
            return re ?? BaseMood(s);
        }
        public static string BaseMood(Snap s)
        {
            int worst = -1, lv = 0; for (int i = 0; i < 5 && i < s.Path.Length; i++) if (s.Path[i] >= 1 && s.Path[i] <= 2 && s.Path[i] > lv) { lv = s.Path[i]; worst = i; }
            /* 19 Dec (T30-1): nothing known yet is no smug green face, and an amber headline with no amber leg (a call wobbling) worries it */
            if (lv == 0 && (s.Waiting || s.Level == 3 || s.Path.All(p => p < 0 || p > 2))) return "speechless";
            if (lv == 0 && (s.Level == 1 || s.Level == 2)) return s.Level == 2 ? "betrayed" : "worried";
            if (lv == 0) return "smug"; if (lv == 1) return worst == 0 ? "sweaty" : "worried";
            return worst == 0 ? "sweaty" : worst == 1 ? "dizzy" : "betrayed";
        }
        // hats, unlocked by points (Learn and the games earn them); at Halloween and in December the buddy dresses up on its own
        // unless you've picked one. Too small to see on the folded chip, so only drawn on the card and bigger.
        public static readonly string[] Hats = { "", "cap", "party", "crown" }; public static readonly int[] HatPts = { 0, 50, 150, 400 };
        public static string HatNow()
        {
            string h = Cfg.BuddyHat; int i = Array.IndexOf(Hats, h);
            if (i > 0 && Points.Me.Total >= HatPts[i]) return h;
            string se = Mood.Season(); return Voice.Serious ? "" : se == "halloween" ? "witch" : DateTime.Today.Month == 12 ? "santa" : "";
        }
        static void Hat(Graphics g, RectangleF r, string hat)
        {
            float u = r.Width / 20f, cx = r.X + r.Width / 2, top = r.Y + 1.5f * u;
            switch (hat)
            {
                case "cap":
                    using (var b = new SolidBrush(Color.FromArgb(31, 111, 235))) { g.FillPie(b, cx - 6 * u, top - 5 * u, 12 * u, 10 * u, 180, 180); g.FillRectangle(b, cx - 1 * u, top - 0.6f * u, 9 * u, 1.6f * u); }
                    break;
                case "party":
                    using (var b = new SolidBrush(Color.FromArgb(230, 90, 160))) g.FillPolygon(b, new[] { new PointF(cx - 4.5f * u, top + 0.5f * u), new PointF(cx + 4.5f * u, top + 0.5f * u), new PointF(cx + 1 * u, top - 9 * u) });
                    using (var p = new Pen(Color.FromArgb(255, 210, 70), 1.1f * u)) { g.DrawLine(p, cx - 3 * u, top - 1.5f * u, cx + 3.2f * u, top - 1.5f * u); g.DrawLine(p, cx - 1.4f * u, top - 4.5f * u, cx + 2.2f * u, top - 4.5f * u); }
                    using (var b = new SolidBrush(Color.FromArgb(255, 210, 70))) g.FillEllipse(b, cx - 0.4f * u, top - 10.5f * u, 2.8f * u, 2.8f * u);
                    break;
                case "crown":
                    using (var b = new SolidBrush(Color.FromArgb(240, 190, 40))) g.FillPolygon(b, new[] { new PointF(cx - 6 * u, top + 0.5f * u), new PointF(cx - 6 * u, top - 4.5f * u), new PointF(cx - 3 * u, top - 1.5f * u), new PointF(cx, top - 6 * u), new PointF(cx + 3 * u, top - 1.5f * u), new PointF(cx + 6 * u, top - 4.5f * u), new PointF(cx + 6 * u, top + 0.5f * u) });
                    using (var b = new SolidBrush(Color.FromArgb(207, 34, 46))) g.FillEllipse(b, cx - 1 * u, top - 2 * u, 2 * u, 2 * u);
                    break;
                case "santa":
                    using (var b = new SolidBrush(Color.FromArgb(207, 34, 46))) g.FillPolygon(b, new[] { new PointF(cx - 6 * u, top), new PointF(cx + 6 * u, top), new PointF(cx + 2.5f * u, top - 5 * u), new PointF(cx + 8 * u, top - 4 * u), new PointF(cx - 1 * u, top - 7.5f * u) });
                    using (var b = new SolidBrush(Color.FromArgb(245, 245, 245))) using (var p = new Pen(Color.FromArgb(200, 200, 200), Math.Max(1f, u / 3))) { g.FillRectangle(b, cx - 6.5f * u, top - 1 * u, 13 * u, 2.2f * u); g.DrawRectangle(p, cx - 6.5f * u, top - 1 * u, 13 * u, 2.2f * u); g.FillEllipse(b, cx + 7 * u, top - 5.3f * u, 2.6f * u, 2.6f * u); g.DrawEllipse(p, cx + 7 * u, top - 5.3f * u, 2.6f * u, 2.6f * u); }
                    break;
                case "witch":
                    using (var b = new SolidBrush(Color.FromArgb(40, 30, 60))) { g.FillPolygon(b, new[] { new PointF(cx - 4 * u, top), new PointF(cx + 4 * u, top), new PointF(cx + 2.5f * u, top - 9 * u) }); g.FillEllipse(b, cx - 8 * u, top - 1 * u, 16 * u, 2.4f * u); }
                    using (var b = new SolidBrush(Color.FromArgb(230, 120, 30))) g.FillRectangle(b, cx - 3.6f * u, top - 2 * u, 7.2f * u, 1.2f * u);
                    break;
            }
        }
        // ---------- emoji faces (PLAN 11.7c): Twemoji, CC-BY 4.0 (assets\emoji\CREDIT.txt), embedded PNGs loaded on first use
        static readonly Dictionary<string, Bitmap> emoji = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
        internal static Bitmap Emoji(string code)
        {
            lock (emoji)
            {
                Bitmap b; if (emoji.TryGetValue(code, out b)) return b;
                // memory hunt 13 Dec: GDI+ needs the stream for the bitmap's whole life - copied into a bitmap of its own before the stream closes
                try { using (var st = typeof(Draw).Assembly.GetManifestResourceStream("AdeeboMeter.emoji." + code + ".png")) { if (st == null) b = null; else using (var tmp = new Bitmap(st)) b = new Bitmap(tmp); } } catch (ArgumentException) { b = null; }
                emoji[code] = b; return b;
            }
        }
        // the window's text: ClearType when Windows uses it (sharp on an LCD, on the window's solid backgrounds), plain
        // smoothing otherwise; the corner widget keeps plain smoothing (it's drawn on see-through pixels)
        // 22 Nov (Adeeb): ClearType grid-fit looked jagged ("writing is not very smooth"); plain anti-aliasing then spaced letters
        // unevenly ("some words look broken"). Grey anti-aliasing with grid fitting: smooth edges, letters on whole pixels, even spacing
        // web-like text (Adeeb, 22 Nov: "doesn't look web standard yet"): browsers on Windows draw grey anti-aliased text with a
        // stronger gamma than GDI+'s default (4), so the strokes look fuller and evener. 1 is close to Chrome/Edge at 13-15 px.
        // 23 Nov (Adeeb, textlab on his PC): contrast 1 with grid-fitting is what made the letters jagged - every row drawn that
        // way looked broken, while contrast 4 looked right. Windows (opaque): ClearType + grid-fit at 4 (his pick D, closest to
        // Windows' own text). Anything drawn on see-through pixels or saved as a picture - the corner widget, cards, exports -
        // can't use ClearType: plain grey smoothing at 4 (his pick C) - see Draw.ImageText.
        public const int Contrast = 4;
        // 19 Dec PC review: Easy to read (Atkinson Hyperlegible) bold came out letter-spaced with narrow word gaps - grid-fitting
        // rounds each of its glyphs' advances to whole pixels. That face alone is drawn with plain grey smoothing (fractional
        // advances); Barlow and Segoe UI keep ClearType + grid-fit. Read on every paint, so a font change applies at once.
        public static TextRenderingHint WindowText { get { return UiFam == ReadingName || UiSemi == ReadingName ? TextRenderingHint.AntiAlias : TextRenderingHint.ClearTypeGridFit; } }
        public static TextRenderingHint ImageText { get { return TextRenderingHint.AntiAlias; } }
        // the calm face of a mood (the buddy sheet's chips)
        public static string MoodEmoji(string mood) { switch (mood) { case "roast": return "1f60f"; case "hype": return "1f929"; case "support": return "1f60a"; case "bossy": return "1f624"; case "emo": return "1f614"; case "plain": return "1f610"; default: return "1f60c"; } }
        // the face for a state; the calm face follows the mood
        public static string EmojiFor(string m)
        {
            switch (m)
            {
                case "asleep": return "1f634";
                case "sweaty": return "1f613";
                case "worried": return "1f61f";
                case "dizzy": return "1f635";
                case "betrayed": return "1f612";
                case "smile": return "1f60a";
                default:
                    if (Voice.Serious) return "1f610";
                    switch (Lines.Mood) { case "roast": return "1f60f"; case "hype": return "1f929"; case "support": return "1f60a"; case "bossy": return "1f624"; case "emo": return "1f614"; default: return "1f60c"; }
            }
        }
        // our trick: now and then (New Year, a rare day) the calm face wears a surprise for the day - every mode, Plain too.
        // Only the face, only while all is well, never in anything copied or saved, never permanent.
        static readonly string[] Surprises = { "1f920", "1f92f", "1f970", "1f607", "1f973", "1f929", "1f60e" };
        public static string SurpriseFace(DateTime d)
        {
            if (d.Month == 1 && d.Day == 1) return "1f973";
            uint h = (uint)(d.Year * 1000 + d.DayOfYear) * 2654435761u;
            return h % 23 == 0 ? Surprises[(int)(h / 23 % (uint)Surprises.Length)] : null;
        }
        // the hour mark (PLAN 11.7d): for a moment at the top of the hour the face smiles; at 22:00 and 23:00 it's sleepy.
        // Not during a call or when something's wrong; it only shows if the face is drawn anyway (no extra repaints).
        public static string HourMark(Snap s, DateTime now)
        {
            if (now.Minute != 0 || now.Second > 2 || s == null || s.Call || s.Level > 0 || UiActivity.ToolRunning) return null;
            return now.Hour == 22 || now.Hour == 23 ? "asleep" : "smile";
        }
        public static void Buddy(Graphics g, RectangleF r, Snap s, bool asleep) { Buddy(g, r, s, asleep, false); }
        // forFile: a picture that gets saved or shared - never the surprise face or the hour mark (they're on-screen moments)
        public static void Buddy(Graphics g, RectangleF r, Snap s, bool asleep, bool forFile)
        {
            string re = asleep || forFile || s == null || (s.Chip ?? "").StartsWith("«", StringComparison.Ordinal) ? null : BuddyReact.Now(s.Level);
            string m = asleep ? "asleep" : re ?? BaseMood(s);
            string hm = asleep || forFile || re != null ? null : HourMark(s, DateTime.Now); if (hm != null) m = hm;
            string face = !forFile && re == null && (m == "smug" || m == "smile") ? SurpriseFace(DateTime.Today) : null;
            if (!forFile && re == null) { string mf = Moments.FaceFor(s); if (mf != null) face = mf; }   /* a moment (12 s) or the weather (2.5 min) wakes the folded chip too */
            if (face == null && re == null && Cfg.BuddyFace == "emoji" && !forFile) face = EmojiFor(m);   /* a reaction is always the drawn round face   // a saved picture keeps the drawn face (no third-party artwork to credit inside a shared image) */
            var em = face != null ? Emoji(face) : null;
            if (em != null)
            {
                var q = g.InterpolationMode; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(em, r); g.InterpolationMode = q;
                if (!asleep && r.Width >= 22 * S) { string hat = HatNow(); if (hat != "") Hat(g, r, hat); }
                return;
            }
            if (m == "smile") m = "smug";
            // the colour says how things are: red family for trouble, amber for a worry, grey for no answer / asleep, green otherwise
            bool redF = m == "betrayed" || m == "dizzy" || m == "tears" || m == "shout" || m == "angry" || m == "frustrated" || m == "gloom" || m == "sad";
            bool ambF = m == "worried" || m == "sweaty"; bool greyF = m == "speechless";
            // 21 Nov (Adeeb: "3 colours, distracting - do vector 2D"): flat, one colour that says how things are
            Color body = redF ? Theme.Red : ambF ? Theme.Amber : greyF ? Theme.Muted : Theme.Green;
            // 22 Nov (Adeeb: "the inside was transparent before"): no filled disc - a round outline and the features, all in that one colour
            Color ink = body;
            using (var ring = new Pen(body, Math.Max(1.2f, r.Width / 14f))) { float iw = ring.Width / 2; g.DrawEllipse(ring, r.X + iw, r.Y + iw, r.Width - 2 * iw, r.Height - 2 * iw); }
            float u = r.Width / 20f, cx = r.X + r.Width / 2, ey = r.Y + 8 * u, ex = 4 * u;
            using (var p = new Pen(ink, Math.Max(1f, 1.4f * u)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
            using (var b = new SolidBrush(ink))
            {
                bool wink = m == "smug" && DateTime.Now.Second % 12 == 0;   /* now and then - only seen while the card is open */
                switch (m)
                {
                    case "asleep":
                        g.DrawArc(p, cx - ex - 2 * u, ey - u, 4 * u, 3 * u, 20, 140); g.DrawArc(p, cx + ex - 2 * u, ey - u, 4 * u, 3 * u, 20, 140);
                        g.DrawLine(p, cx - 1.5f * u, r.Y + 14 * u, cx + 1.5f * u, r.Y + 14 * u);
                        using (var zb = new SolidBrush(body)) g.DrawString("z", fZ ?? fTiny, zb, r.Right - 4 * u, r.Y - 2 * u);
                        break;
                    case "smug":
                        g.DrawLine(p, cx - ex - 1.5f * u, ey, cx - ex + 1.5f * u, ey);   /* half-closed, pleased */
                        if (wink) g.DrawLine(p, cx + ex - 1.5f * u, ey, cx + ex + 1.5f * u, ey); else g.FillEllipse(b, cx + ex - 1.2f * u, ey - 1.5f * u, 2.4f * u, 2.4f * u);
                        g.DrawArc(p, cx - 4 * u, r.Y + 10 * u, 8 * u, 5 * u, 10, 140);   /* a sideways smirk */
                        break;
                    case "worried":
                        g.FillEllipse(b, cx - ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u); g.FillEllipse(b, cx + ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u);
                        g.DrawLine(p, cx - ex - 2 * u, ey - 3 * u, cx - ex + 1.5f * u, ey - 4 * u); g.DrawLine(p, cx + ex + 2 * u, ey - 3 * u, cx + ex - 1.5f * u, ey - 4 * u);   /* brows up */
                        g.DrawLine(p, cx - 3 * u, r.Y + 14 * u, cx + 3 * u, r.Y + 14 * u);
                        break;
                    case "sweaty":
                        g.FillEllipse(b, cx - ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u); g.FillEllipse(b, cx + ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u);
                        g.DrawArc(p, cx - 3 * u, r.Y + 13 * u, 6 * u, 4 * u, 200, 140);
                        using (var db = new SolidBrush(Color.FromArgb(210, body))) g.FillEllipse(db, r.X + 16 * u, r.Y + 3.2f * u, 2.2f * u, 3.2f * u);   /* a drop of sweat */
                        break;
                    case "dizzy":
                        foreach (var dx in new[] { -ex, ex }) { g.DrawLine(p, cx + dx - 1.5f * u, ey - 1.5f * u, cx + dx + 1.5f * u, ey + 1.5f * u); g.DrawLine(p, cx + dx - 1.5f * u, ey + 1.5f * u, cx + dx + 1.5f * u, ey - 1.5f * u); }
                        g.DrawEllipse(p, cx - 1.5f * u, r.Y + 12.5f * u, 3 * u, 3 * u);
                        break;
                    // ---- 21 Nov: the reactions (BuddyReact) - still the round face, small marks around it
                    case "happy":
                    case "sparkle":
                    case "love":
                    case "blush":
                        g.DrawArc(p, cx - ex - 1.6f * u, ey - 0.6f * u, 3.2f * u, 2.6f * u, 200, 140); g.DrawArc(p, cx + ex - 1.6f * u, ey - 0.6f * u, 3.2f * u, 2.6f * u, 200, 140);   /* ^ ^ */
                        g.DrawArc(p, cx - 4 * u, r.Y + 9.5f * u, 8 * u, 5.5f * u, 20, 140);   /* a wide smile */
                        if (m == "blush") using (var cb = new SolidBrush(Color.FromArgb(110, body))) { g.FillEllipse(cb, cx - ex - 2.6f * u, ey + 2 * u, 3 * u, 1.8f * u); g.FillEllipse(cb, cx + ex - 0.4f * u, ey + 2 * u, 3 * u, 1.8f * u); }
                        if (m == "sparkle") Star(g, r.Right - 2.5f * u, r.Y + 2.5f * u, 2.6f * u, body);
                        if (m == "love") Heart(g, r.Right - 3 * u, r.Y + 1.5f * u, 3.2f * u, body);
                        break;
                    case "sad":
                    case "tears":
                        g.FillEllipse(b, cx - ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u); g.FillEllipse(b, cx + ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u);
                        g.DrawArc(p, cx - 3 * u, r.Y + 13.5f * u, 6 * u, 4 * u, 200, 140);   /* a frown */
                        if (m == "tears") using (var tp = new Pen(Color.FromArgb(210, body), Math.Max(1f, 1.2f * u)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                            { g.DrawLine(tp, cx - ex, ey + 2.2f * u, cx - ex, ey + 6.5f * u); g.DrawLine(tp, cx + ex, ey + 2.2f * u, cx + ex, ey + 6.5f * u); }
                        break;
                    case "gloom":
                        g.DrawLine(p, cx - ex - 1.6f * u, ey + 0.5f * u, cx - ex + 1.6f * u, ey + 0.5f * u); g.DrawLine(p, cx + ex - 1.6f * u, ey + 0.5f * u, cx + ex + 1.6f * u, ey + 0.5f * u);   /* heavy lids */
                        g.DrawLine(p, cx - 2.5f * u, r.Y + 14 * u, cx + 2.5f * u, r.Y + 14 * u);
                        using (var gp = new Pen(body, Math.Max(1f, 0.9f * u)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
                            for (int i = 0; i < 3; i++) g.DrawLine(gp, cx - 3 * u + i * 3 * u, r.Y - 3.5f * u, cx - 3 * u + i * 3 * u, r.Y + 0.5f * u);   /* the cloud of gloom */
                        break;
                    case "angry":
                    case "shout":
                        g.DrawLine(p, cx - ex - 2 * u, ey - 3.6f * u, cx - ex + 1.6f * u, ey - 2.4f * u); g.DrawLine(p, cx + ex + 2 * u, ey - 3.6f * u, cx + ex - 1.6f * u, ey - 2.4f * u);   /* brows down */
                        g.FillEllipse(b, cx - ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u); g.FillEllipse(b, cx + ex - 1.2f * u, ey - u, 2.4f * u, 2.4f * u);
                        if (m == "shout") g.FillEllipse(b, cx - 2.2f * u, r.Y + 12 * u, 4.4f * u, 4 * u); else g.DrawLine(p, cx - 3 * u, r.Y + 14 * u, cx + 3 * u, r.Y + 14 * u);
                        using (var ap = new Pen(body, Math.Max(1f, 1.1f * u)))   /* the anger mark */
                        { float ax = r.Right - 3 * u, ay = r.Y + 2 * u; g.DrawArc(ap, ax - 2 * u, ay - 2 * u, 2 * u, 2 * u, 0, 90); g.DrawArc(ap, ax, ay - 2 * u, 2 * u, 2 * u, 90, 90); g.DrawArc(ap, ax - 2 * u, ay, 2 * u, 2 * u, 270, 90); g.DrawArc(ap, ax, ay, 2 * u, 2 * u, 180, 90); }
                        break;
                    case "frustrated":
                        foreach (var dx in new[] { -ex, ex }) { float sx = dx < 0 ? 1 : -1; g.DrawLine(p, cx + dx - 1.4f * u * sx, ey - 1.4f * u, cx + dx + 1.4f * u * sx, ey); g.DrawLine(p, cx + dx + 1.4f * u * sx, ey, cx + dx - 1.4f * u * sx, ey + 1.4f * u); }   /* > < */
                        g.DrawLines(p, new[] { new PointF(cx - 3.5f * u, r.Y + 14 * u), new PointF(cx - 1.75f * u, r.Y + 13 * u), new PointF(cx, r.Y + 14 * u), new PointF(cx + 1.75f * u, r.Y + 13 * u), new PointF(cx + 3.5f * u, r.Y + 14 * u) });
                        break;
                    case "speechless":
                        g.FillEllipse(b, cx - ex - 0.9f * u, ey - 0.6f * u, 1.8f * u, 1.8f * u); g.FillEllipse(b, cx + ex - 0.9f * u, ey - 0.6f * u, 1.8f * u, 1.8f * u);
                        g.DrawLine(p, cx - 2 * u, r.Y + 14 * u, cx + 2 * u, r.Y + 14 * u);
                        using (var db = new SolidBrush(body)) for (int i = 0; i < 3; i++) g.FillEllipse(db, r.Right - 6 * u + i * 2.4f * u, r.Y - 0.5f * u, 1.6f * u, 1.6f * u);   /* ... */
                        break;
                    default:   /* betrayed: wide eyes, a wobbly frown, one tear (a hat, if any, is drawn after the switch) */
                        g.FillEllipse(b, cx - ex - 1.8f * u, ey - 1.8f * u, 3.6f * u, 3.6f * u); g.FillEllipse(b, cx + ex - 1.8f * u, ey - 1.8f * u, 3.6f * u, 3.6f * u);   /* big wet eyes: dark, with a shine */
                        using (var hb = new SolidBrush(Color.FromArgb(235, Theme.Card))) { g.FillEllipse(hb, cx - ex - 0.2f * u, ey - 1.2f * u, 1.2f * u, 1.2f * u); g.FillEllipse(hb, cx + ex - 0.2f * u, ey - 1.2f * u, 1.2f * u, 1.2f * u); }
                        g.DrawArc(p, cx - 3.5f * u, r.Y + 13.5f * u, 7 * u, 4 * u, 200, 140);
                        using (var tb = new SolidBrush(Color.FromArgb(210, body))) g.FillEllipse(tb, cx - ex - 0.8f * u, ey + 3.2f * u, 1.6f * u, 2.6f * u);
                        break;
                }
            }
            if (!asleep && r.Width >= 22 * S) { string h = HatNow(); if (h != "") Hat(g, r, h); }
        }
        static void Star(Graphics g, float x, float y, float rad, Color c)
        {
            var pts = new PointF[8]; for (int i = 0; i < 8; i++) { double a = Math.PI / 4 * i - Math.PI / 2; float rr = i % 2 == 0 ? rad : rad * 0.35f; pts[i] = new PointF(x + (float)Math.Cos(a) * rr, y + (float)Math.Sin(a) * rr); }
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
        }
        static void Heart(Graphics g, float x, float y, float w, Color c)
        {
            using (var gp = new System.Drawing.Drawing2D.GraphicsPath())
            {
                gp.AddBezier(x, y + w * 0.3f, x, y - w * 0.1f, x - w * 0.5f, y - w * 0.1f, x - w * 0.5f, y + w * 0.3f);
                gp.AddBezier(x - w * 0.5f, y + w * 0.3f, x - w * 0.5f, y + w * 0.6f, x, y + w * 0.8f, x, y + w);
                gp.AddBezier(x, y + w, x, y + w * 0.8f, x + w * 0.5f, y + w * 0.6f, x + w * 0.5f, y + w * 0.3f);
                gp.AddBezier(x + w * 0.5f, y + w * 0.3f, x + w * 0.5f, y - w * 0.1f, x, y - w * 0.1f, x, y + w * 0.3f);
                using (var b = new SolidBrush(c)) g.FillPath(b, gp);
            }
        }
        // the folded chip's words: a tile preset's own, the game's ping while the gamer card is up, else the verdict's
        public static string ChipWords(Snap s)
        {
            string st = Style;
            // hunters12 display M-1, hunters13 ML-1: a slow or broken network folds a tile preset to the verdict ("Busy", "Problem"),
            // not a price; the gamer card's ping gives way to it on a real problem (the game's own ping still shows when it's only slow)
            bool lv = (s.Level == 1 || s.Level == 2) && !s.Waiting;
            if (Corner.IsTile(st) && !lv) { var w = TileChip(st, s); if (!string.IsNullOrEmpty(w)) return Trunc(w, 48); }
            if (!SpeedStyle && Layout(s.Call) == "gamer" && !(s.Level == 2 && !s.Waiting)) { var w = GamerChip(); if (!string.IsNullOrEmpty(w)) return Trunc(w, 48); }
            return Trunc(s.Chip, 48);   /* display L-5: never wider than the strip was meant to be */
        }
        public static Bitmap Chip(Snap s, double dwell)
        {
            if (SpeedStyle) return SpeedChip(s, dwell);
            string words = ChipWords(s); var ts = Measure(words, fSmall, 0);
            float ww = Layout(s.Call) == "everyday" && !Corner.IsTile(Style) ? WeatherChipW() : 0; /* AM-CG-212: weather on the chip only where the open card shows it too */ int W = (int)(9 * S + 16 * S + 6 * S + 8 * S + 6 * S + ts.Width + 9 * S + (Cfg.Buddy ? 8 * S : 0) + ww), H = (int)(26 * S);
            var bmp = new Bitmap((int)Math.Ceiling(W * WidgetK), (int)Math.Ceiling(Math.Min(H, 900 * S) * WidgetK), PixelFormat.Format32bppArgb);   /* review 1.1.6 R5 N4: a card is never taller than 900 px, whatever the font metrics say */
            using (var g = PrepW(bmp))
            {
                var r = new RectangleF(0.5f, 0.5f, W - 1, H - 1);
                Theme.Fill(g, r, H / 2f, Color.FromArgb(246, Theme.Card)); bool bad = (s.Level == 1 || s.Level == 2) && !s.Waiting; Theme.Stroke(g, r, H / 2f, bad ? Theme.Lv(s.Level) : Theme.Line, bad ? 1.5f : 1);   /* hunters12 display M-1: a problem shows on the folded strip, not only in its 8 px dot */
                float x = 9 * S;
                if (Cfg.Buddy) { Buddy(g, new RectangleF(x - 2 * S, (H - 20 * S) / 2, 20 * S, 20 * S), s, s.Level == 0 && !s.Call); x += 36 * S; }   /* folded and all quiet: asleep */
                else
                {
                    Theme.Logo(g, new RectangleF(x, (H - 16 * S) / 2, 16 * S, 16 * S), false); x += 22 * S;
                    using (var b = new SolidBrush(Theme.Lv(s.Shown))) g.FillEllipse(b, x, (H - 8 * S) / 2, 8 * S, 8 * S); x += 14 * S;
                }
                using (var b = new SolidBrush(Theme.Ink)) g.DrawString(words, fSmall, b, x, (H - ts.Height) / 2);
                if (ww > 0) WeatherChipDraw(g, x + ts.Width + 6 * S, H);
                if (dwell > 0)
                {
                    var tr = new RectangleF(10 * S, H - 4 * S, W - 20 * S, 2 * S);
                    using (var b = new SolidBrush(Theme.Track)) g.FillRectangle(b, tr);
                    using (var b = new SolidBrush(Theme.BlueLine)) g.FillRectangle(b, tr.X, tr.Y, tr.Width * (float)Math.Min(1, dwell), tr.Height);
                }
            }
            return bmp;
        }

        // which layout the widget card uses: Auto follows what you're doing - Gamer while a game you added is open, Calls during
        // a call - and is Everyday the rest of the time. Engineer is chosen by hand (Pro mode).
        public static string Layout(bool call)
        {
            string st = Style; var gp = GamePing.Me.Playing;
            if (st == "gamer" || (st == "auto" && gp != null && Cfg.GameWidget)) { if (GamerTarget() != null) return "gamer"; if (st == "gamer") return "everyday"; }   /* AM-CG-213: auto goes on to the call check */
            if (st == "calls" || (st == "auto" && call)) return "calls";
            if (st == "engineer") return Cfg.Simple ? "everyday" : "engineer";
            return "everyday";
        }
        // the game and server the gamer layout shows: the one being played, else the first game you added; its best region
        static Tuple<Game, GameServer> GamerTarget()
        {
            var games = Games.All; var mon = Games.Monitored(); var id = GamePing.Me.Playing;
            var g = games.FirstOrDefault(z => z.Id == id) ?? games.FirstOrDefault(z => mon.Contains(z.Id) && z.Servers.Count > 0);
            if (g == null || g.Servers.Count == 0) return null;
            return Tuple.Create(g, GamePing.Me.Best(g) ?? g.Servers[0]);
        }
        public static Bitmap GamerCard(Snap s, Dictionary<string, RectangleF> hits)
        {
            hits.Clear();
            var t = GamerTarget(); if (t == null) return Draw.Card(s, hits);   /* the game ended between choosing this card and drawing it */
            var st = GamePing.Me.Stat(t.Item1.Id, t.Item2); var v = st.Window(60, 3600);
            double now = v.Length > 0 ? v[v.Length - 1] : double.NaN, avg = GameStat.Avg(v), jit = GameStat.Jitter(v), loss = GameStat.Loss(v);
            string grade = GameGrade(v);
            Color gc = grade == "Competitive" ? Theme.Green : grade == "Casual" ? Theme.Amber : grade == "Laggy" ? Theme.Red : Theme.Grey;
            Color gt = grade == "Competitive" ? Theme.LvText(0) : grade == "Casual" ? Theme.LvText(1) : grade == "Laggy" ? Theme.LvText(2) : Theme.Muted;   /* H6-ML3: text in the grade's readable shade (4.5:1), the raw colour only for the wash and the graph */
            Spike last = null; lock (GamePing.Me.Spikes) last = GamePing.Me.Spikes.LastOrDefault(z => z.Game == t.Item1.Id && (DateTime.Now - z.T).TotalSeconds < 20);   /* hunters12 data L4: the latest spike */
            string head = last != null ? L.T("Spike") + " " + Math.Round(last.Ms) + " ms: " + L.T(last.Blame) + "." : t.Item1.Name + " · " + t.Item2.Name + (grade == "Competitive" ? L.T(" is steady.") : grade == "Casual" ? L.T(" is playable.") : grade == "Laggy" ? L.T(" is laggy.") : "...");
            string gradeW = L.T(grade);   /* review 1.1.6 U4 #3 */
            int W = (int)(264 * S); float pad = 12 * S, inner = W - 2 * pad;
            float headH = Measure(head, fHead, (int)inner).Height, wh = HintLineH(inner);
            int H = (int)Math.Ceiling(pad + 24 * S + headH + wh + 8 * S + 46 * S + 30 * S + 20 * S + 14 * S + PathStripH + pad);   /* test4 pictures: the strip's names under the dots were cut off */
            var bmp = new Bitmap((int)Math.Ceiling(W * WidgetK), (int)Math.Ceiling(Math.Min(H, 900 * S) * WidgetK), PixelFormat.Format32bppArgb);   /* review 1.1.6 R5 N4: a card is never taller than 900 px, whatever the font metrics say */
            using (var g = PrepW(bmp)) using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            {
                var cr = new RectangleF(0.5f, 0.5f, W - 1, H - 1);
                Theme.Fill(g, cr, 16 * S, Color.FromArgb(250, Theme.Card)); Theme.Stroke(g, cr, 16 * S, last != null ? Theme.Amber : Theme.Line, last != null ? 1.5f : 1f);
                float y = pad;
                Theme.Logo(g, new RectangleF(pad, y, 18 * S, 18 * S), false);
                g.DrawString(L.T("AdeeboMeter"), fName, ink, pad + 24 * S, y + 1 * S);
                float nw = Measure(L.T("AdeeboMeter"), fName, 0).Width;
                var tag = new RectangleF(pad + 24 * S + nw + 4 * S, y + 2 * S, Measure(Kit.Sent("GAME"), fTiny, 0).Width + 10 * S, 15 * S);
                Theme.Fill(g, tag, tag.Height / 2, Theme.BlueSoft); using (var tb = new SolidBrush(Theme.Dark ? Theme.Ink : Theme.BlueDark)) g.DrawString(Kit.Sent("GAME"), fTiny, tb, tag.X + 5 * S, tag.Y + 1 * S);
                y += 24 * S;
                using (var hb = new SolidBrush(last != null ? Theme.LvText(1) : Theme.Ink)) g.DrawString(head, fHead, hb, new RectangleF(pad, y, inner, headH + 2)); y += headH; HintLine(g, pad, H, inner, wh); y += 8 * S;
                // (AM-CG-207: no hover area here - there's no detail card for it)
                string big = double.IsNaN(now) ? "-" : Math.Round(now).ToString(CultureInfo.InvariantCulture);
                var bf = fCardNum; using (var bb = new SolidBrush(gt))
                {
                    g.DrawString(big, bf, bb, pad - 2 * S, y); float bw = g.MeasureString(big, bf).Width;
                    g.DrawString(L.T("ms"), fBody, muted, pad + bw - 2 * S, y + 16 * S);
                }
                var gp = new RectangleF(W - pad - Measure(gradeW, fTiny, 0).Width - 12 * S, y + 12 * S, Measure(gradeW, fTiny, 0).Width + 12 * S, 17 * S);
                Theme.Fill(g, gp, gp.Height / 2, Color.FromArgb(Theme.Dark ? 60 : 40, gc)); using (var gb = new SolidBrush(Theme.Dark ? Theme.Ink : gt)) g.DrawString(gradeW, fTiny, gb, gp.X + 6 * S, gp.Y + 2 * S);
                y += 46 * S;
                var sr = new RectangleF(pad, y, inner, 26 * S); Theme.Fill(g, sr, 9 * S, Theme.Soft);
                double cap = 30; foreach (var x in v) if (!double.IsNaN(x) && x > cap) cap = x;
                Theme.Spark(g, v, sr, gc, cap * 1.15, false);
                y += 30 * S;
                string row = L.T("jitter") + " " + Fmt(jit, "0.0", " ms") + "   " + L.T("loss") + " " + Fmt(loss, "0.#", "%") + "   " + Pair(s.Down, s.Up);
                g.DrawString(row, fSmall, muted, pad, y); y += 20 * S;
                hits["path"] = new RectangleF(pad - 4 * S, y - 4 * S, inner + 8 * S, 14 * S + PathStripH + 8 * S);   /* Hunt4: the server line, the dots and the names under them (30 px stopped above the names) */
                g.DrawString(t.Item2.Where + " · " + L.T(t.Item2.Kind == "estimate" ? "region estimate" : t.Item2.Kind == "valve" ? "Valve server" : "exact"), fTiny, muted, pad, y); y += 14 * S;
                PathStrip(g, s, new RectangleF(pad, y, inner, 12 * S), false);
            }
            if (WidgetK != 1f) foreach (var k in hits.Keys.ToList()) { var r = hits[k]; hits[k] = new RectangleF(r.X * WidgetK, r.Y * WidgetK, r.Width * WidgetK, r.Height * WidgetK); }
            return bmp;
        }
        // The numbers a card may judge by, the same as Home: one lost reply of the last ten is 10%, and one slow answer is a 60 ms
        // "jitter" - a single stray one is luck, never "choppy". Two and more still count
        internal static double LossNow(Snap s) { return double.IsNaN(s.LossSteady) ? s.LossPct : s.LossSteady; }
        internal static double PingNow(Snap s) { return s.Offline || double.IsNaN(s.PingSteady) ? s.Ping : s.PingSteady; }
        internal static double JitterNow(Snap s)
        {
            var v = s.NetHist == null ? new double[0] : s.NetHist.Skip(Math.Max(0, s.NetHist.Length - 10)).ToArray(); if (double.IsNaN(s.Jitter) || v.Count(z => !double.IsNaN(z)) < 5) return s.Jitter;
            int hi = 0; for (int i = 1; i < v.Length; i++) if (double.IsNaN(v[hi]) || v[i] > v[hi]) hi = i;
            double j = GameStat.Jitter(v.Where((z, i) => i != hi).ToArray()); return double.IsNaN(j) ? s.Jitter : Math.Min(j, s.Jitter);
        }
        internal static int CallLv(Snap s)
        {
            double jit = JitterNow(s), loss = LossNow(s), ping = PingNow(s); if (s.Offline) return 2;
            return double.IsNaN(ping) ? 3 : (jit > 30 || loss > 3 || ping > 250) ? 2 : (jit > 15 || loss > 1 || ping > 150) ? 1 : double.IsNaN(jit) || double.IsNaN(loss) ? 3 : 0;   /* AM-CG-208: missing jitter or loss is never "clear" */
        }
        // lost game replies: more than a good line loses by chance (Situation.Luck), or half of them
        internal static bool LossReal(int lost, int sent) { return lost >= 2 && lost * 2 >= sent || lost >= Situation.LossAfter && Situation.Luck(lost, sent) <= Situation.LuckNet; }
        internal static string GameGrade(double[] v)
        {
            if (v.Length == 0) return "Waiting"; int lost = v.Count(double.IsNaN); double loss = GameStat.Loss(v); if (!LossReal(lost, v.Length)) loss = lost <= 1 ? 0 : Math.Min(loss, 1);
            return GameStat.Grade(GameStat.Avg(v), GameStat.Jitter(v), loss);
        }
        // Calls: what a call cares about - steadiness (jitter), loss and the delay; the VPN as its own line when one is up
        public static Bitmap CallsCard(Snap s, Dictionary<string, RectangleF> hits)
        {
            double jit = JitterNow(s), loss = LossNow(s), ping = PingNow(s);
            bool partial = double.IsNaN(jit) || double.IsNaN(loss);
            int lv = CallLv(s);
            string grade = s.Offline ? "PROBLEM" : lv == 0 ? "LINE OK" : lv == 1 ? "SOME BREAKUP" : lv == 2 ? "CHOPPY" : "WAITING";
            string head = s.Offline ? s.Headline : s.Call ? (lv == 0 ? "Your connection looks fine for calls (an estimate from the line - your call app's own numbers can differ)." : lv == 1 ? "Your connection may make calls break up now and then." : lv == 2 ? "Your connection will likely make calls choppy." : partial && !double.IsNaN(ping) ? "Not enough measured yet to judge calls (jitter or loss still missing)." : "Measuring your connection...") : "No call right now - this is how the line looks for one.";
            string vpnLine = s.PathLabel != null && s.PathLabel.Length > 2 && s.PathLabel[2] == "VPN" ? L.T("through the VPN") + " · " + (s.PathSub != null && s.PathSub.Length > 2 ? s.PathSub[2] : "") : "";
            return MetricCard(s, hits, "CALL", head, lv, double.IsNaN(jit) ? "-" : Math.Round(jit).ToString(CultureInfo.InvariantCulture), "ms jitter", grade,
                s.NetHist, new[] { L.T("delay") + " " + Fmt(ping, "0", " ms") + "   " + L.T("loss") + " " + Fmt(loss, "0.#", "%") + "   ↑ " + Rate(s.Up, true), vpnLine });
        }
        // Engineer: the raw numbers - router and internet delay, DNS, TCP retransmits / resets, throughput
        public static Bitmap EngineerCard(Snap s, Dictionary<string, RectangleF> hits)
        {
            string h1 = s.Health != null && s.Health.Count > 0 ? s.Health[0][0] + " " + s.Health[0][1] : "", h2 = s.Health != null && s.Health.Count > 1 ? s.Health[1][0] + " " + s.Health[1][1] : "";
            double gw = s.GwMs;
            return MetricCard(s, hits, "ENG", s.Headline, s.Shown, Fmt(s.Ping, "0", ""), "ms internet", s.Shown == 0 ? "OK" : s.Shown == 1 ? "SLOW" : s.Shown == 2 ? "PROBLEM" : "WAITING",
                s.NetHist, new[] { L.T("router") + " " + Fmt(gw, "0", " ms") + "   DNS " + Fmt(s.DnsMs, "0", " ms") + "   " + L.T("jitter") + " " + Fmt(s.Jitter, "0.0", " ms") + "   " + L.T("loss") + " " + Fmt(LossNow(s), "0.#", "%"), (h1 + (h2 != "" ? "   " + h2 : "")).Trim(), "↓" + Fmt(s.Down, "0.0", "") + " ↑" + Fmt(s.Up, "0.0", " Mb/s") + "   CPU " + Fmt(s.Cpu, "0", "%") + "   RAM " + Fmt(s.Mem, "0", "%") });
        }
        // the shared shape: tag, headline, one big number with its level colour and a grade pill, a 60-sample sparkline,
        // a few small rows, then the five-dot path strip
        static Bitmap MetricCard(Snap s, Dictionary<string, RectangleF> hits, string tagText, string head, int lv, string big, string unit, string grade, double[] series, string[] rows)
        {
            hits.Clear();
            head = L.T(head); unit = L.T(unit); grade = L.T(grade); tagText = L.T(tagText);   /* review 1.1.6 U4 #3: the widget card speaks the app's language */
            var lines = rows.Where(r => !string.IsNullOrEmpty(r)).ToArray();
            Color gc = lv == 0 ? Theme.Green : lv == 1 ? Theme.Amber : lv == 2 ? Theme.Red : Theme.Grey;
            int W = (int)(264 * S); float pad = 12 * S, inner = W - 2 * pad;
            float headH = Measure(head, fHead, (int)inner).Height, wh = HintLineH(inner);
            int H = (int)Math.Ceiling(pad + 24 * S + headH + wh + 8 * S + 46 * S + 30 * S + lines.Length * 18 * S + 4 * S + PathStripH + pad);   /* L-147; test4: room for the names under the dots */
            var bmp = new Bitmap((int)Math.Ceiling(W * WidgetK), (int)Math.Ceiling(Math.Min(H, 900 * S) * WidgetK), PixelFormat.Format32bppArgb);   /* review 1.1.6 R5 N4: a card is never taller than 900 px, whatever the font metrics say */
            using (var g = PrepW(bmp)) using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            {
                var cr = new RectangleF(0.5f, 0.5f, W - 1, H - 1);
                Theme.Fill(g, cr, 16 * S, Color.FromArgb(250, Theme.Card)); Theme.Stroke(g, cr, 16 * S, lv == 1 || lv == 2 ? gc : Theme.Line, lv == 1 || lv == 2 ? 1.5f : 1f);
                float y = pad;
                Theme.Logo(g, new RectangleF(pad, y, 18 * S, 18 * S), false);
                g.DrawString(L.T("AdeeboMeter"), fName, ink, pad + 24 * S, y + 1 * S);
                float nw = Measure(L.T("AdeeboMeter"), fName, 0).Width;
                var tag = new RectangleF(pad + 24 * S + nw + 4 * S, y + 2 * S, Measure(tagText, fTiny, 0).Width + 10 * S, 15 * S);
                Theme.Fill(g, tag, tag.Height / 2, Theme.BlueSoft); using (var tb = new SolidBrush(Theme.Dark ? Theme.Ink : Theme.BlueDark)) g.DrawString(tagText, fTiny, tb, tag.X + 5 * S, tag.Y + 1 * S);
                y += 24 * S;
                g.DrawString(head, fHead, ink, new RectangleF(pad, y, inner, headH + 2)); y += headH; HintLine(g, pad, H, inner, wh); y += 8 * S;
                // (AM-CG-207: no hover area here - there's no detail card for it)
                var bf = fCardNum; using (var bb = new SolidBrush(lv == 3 ? Theme.Ink : gc))
                {
                    g.DrawString(big, bf, bb, pad - 2 * S, y); float bw = g.MeasureString(big, bf).Width;
                    g.DrawString(unit, fBody, muted, pad + bw - 2 * S, y + 16 * S);
                }
                float pw = Measure(grade, fTiny, 0).Width + 12 * S; var gp = new RectangleF(W - pad - pw, y + 12 * S, pw, 17 * S);
                Theme.Fill(g, gp, gp.Height / 2, Color.FromArgb(Theme.Dark ? 60 : 40, gc)); using (var gb = new SolidBrush(Theme.Dark ? Theme.Ink : Theme.LvText(lv))) g.DrawString(grade, fTiny, gb, gp.X + 6 * S, gp.Y + 2 * S);
                y += 46 * S;
                var sr = new RectangleF(pad, y, inner, 26 * S); Theme.Fill(g, sr, 9 * S, Theme.Soft);
                var v = series ?? Array.Empty<double>(); double cap = 30; foreach (var x in v) if (!double.IsNaN(x) && x > cap) cap = x;
                Theme.Spark(g, v, sr, gc, cap * 1.15, false);
                y += 30 * S;
                foreach (var l in lines) { using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(l, fSmall, muted, new RectangleF(pad, y, inner, 18 * S), sf); y += 18 * S; }
                y += 4 * S;
                hits["path"] = new RectangleF(pad - 4 * S, y - 4 * S, inner + 8 * S, Draw.PathStripH + 8 * S);   /* hunters17 widget L-6: the names under the dots too */
                PathStrip(g, s, new RectangleF(pad, y, inner, 12 * S), false);
            }
            if (WidgetK != 1f) foreach (var k in hits.Keys.ToList()) { var r = hits[k]; hits[k] = new RectangleF(r.X * WidgetK, r.Y * WidgetK, r.Width * WidgetK, r.Height * WidgetK); }
            return bmp;
        }
        public static volatile bool CardHovered = true;   /* set by the widget before it draws the card */
        // the hint line (24 Nov): where the second, grey fun line used to be - how to move the widget, by its settings; "" = none
        public static volatile string WidgetHint = "";
        static float HintLineH(float inner) { return string.IsNullOrEmpty(WidgetHint) ? 0 : Measure(WidgetHint, fSmall, (int)inner).Height + 18 * S; }
        // 24 Nov (Adeeb: "writing on top of it doesn't feel natural"): the one hint line sits at the foot of the card, quiet grey under a
        // hairline - the card reads as itself, the hint is a footnote. H is the card's height; the room was counted into it
        static void HintLine(Graphics g, float pad, int H, float inner, float h)
        {
            if (h <= 0) return; float y = H - pad - h + 10 * S;
            // calm L-1/L-7: a hairline you can see (scaled, a little stronger than the card's lines) with room above it.
            // widget L-11: H counts h in, so the room above the line has to be inside h - 8 S above it (was 4), 6 S under the text
            using (var lp = new Pen(Color.FromArgb(110, Theme.Muted), Math.Max(1f, S))) g.DrawLine(lp, pad, y - 2 * S, pad + inner, y - 2 * S);
            using (var sf = new StringFormat(L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0)) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(WidgetHint, fSmall, b, new RectangleF(pad, y + 2 * S, inner, h), sf);
        }
        public static Bitmap Card(Snap s, Dictionary<string, RectangleF> hits)
        {
            if (SpeedStyle) return SpeedCard(s, hits);
            if (Corner.IsTile(Style)) return TileCard(s, hits, Style);
            string lay = Layout(s.Call);
            if (lay == "gamer") return GamerCard(s, hits);
            if (lay == "calls") return CallsCard(s, hits);
            if (lay == "engineer") return EngineerCard(s, hits);
            hits.Clear();
            int W = (int)(264 * S); float pad = 12 * S, inner = W - 2 * pad;
            // one line, not two (Adeeb, 24 Nov): with Fun lines on, the mood's line (or the season's) says the verdict in its own
            // words, in the verdict's place and colour; Fun lines off, or nothing to say, it's the plain verdict ("All quiet")
            bool replay = ReferenceEquals(s, AppCtx.Rewind);   /* a replayed minute gets no quip: it would reset the outage and koan clocks */
            string quip = replay ? "" : Mood.Quip(s), season = replay ? "" : Mood.SeasonLine(s);
            string head = s.Level == 2 && !s.Waiting ? s.Headline : quip != "" ? quip : season != "" ? season : s.Headline;   /* hunters12 display L-1: a problem keeps the plain verdict */
            float headH = Measure(head, fHead, (int)inner).Height, quipH = HintLineH(inner);
            float hintH = string.IsNullOrEmpty(s.Hint) ? 0 : Measure(L.T("Why: ") + s.Hint, fSmall, (int)inner).Height + 4 * S;
            string wtx = WeatherCardText();
            float h = pad + 24 * S + headH + quipH + hintH + 10 * S + 4 * 21 * S + (s.Call ? 44 * S : 0) + 10 * S + 34 * S + (wtx != null ? 24 * S : 0) + pad;
            int H = (int)Math.Ceiling(h);
            var bmp = new Bitmap((int)Math.Ceiling(W * WidgetK), (int)Math.Ceiling(Math.Min(H, 900 * S) * WidgetK), PixelFormat.Format32bppArgb);   /* review 1.1.6 R5 N4: a card is never taller than 900 px, whatever the font metrics say */
            using (var g = PrepW(bmp))
            using (var ink = new SolidBrush(Theme.Ink))
            using (var muted = new SolidBrush(Theme.Muted))
            {
                var cr = new RectangleF(0.5f, 0.5f, W - 1, H - 1);
                Theme.Fill(g, cr, 16 * S, Color.FromArgb(250, Theme.Card));
                Theme.Stroke(g, cr, 16 * S, s.Level == 2 ? Theme.Red : Theme.Line, s.Level == 2 ? 1.5f : 1f);
                float y = pad;
                Theme.Logo(g, new RectangleF(pad, y, 18 * S, 18 * S), false);
                g.DrawString(L.T("AdeeboMeter"), fName, ink, pad + 24 * S, y + 1 * S);
                float nw = Measure(L.T("AdeeboMeter"), fName, 0).Width;
                Theme.Pill(g, s.Waiting ? s.WaitWord : L.T(Word(s.Level)), fPill, pad + 24 * S + nw + 2 * S, y + 2 * S, s.Waiting ? 3 : s.Level, S);   /* review 1.1.6 U4 #3, D1 #10 */
                if (Cfg.Buddy) Buddy(g, new RectangleF(W - pad - 24 * S, y, 24 * S, 24 * S), s, false);   /* the buddy, awake, in the corner of the card */
                else if (CardHovered) { string cd = s.Countdown + "s"; var cs = Measure(cd, fSmall, 0); g.DrawString(cd, fSmall, muted, W - pad - cs.Width, y + 2 * S); }   /* the countdown only while you look: unhovered, the card isn't redrawn each second */
                y += 24 * S;
                using (var rsf = new StringFormat(L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0))   /* review 1.1.6 U4 #8: Arabic paragraphs read right to left */
                {
                    using (var hb = new SolidBrush(s.Level == 0 ? Theme.Ink : Theme.LvText(s.Level))) g.DrawString(head, fHead, hb, new RectangleF(pad, y, inner, headH + 2), rsf);
                    y += headH;
                    if (hintH > 0) { using (var wb = new SolidBrush(Theme.Sub)) g.DrawString(AdeeboMeter.L.T("Why: ") + s.Hint, fSmall, wb, new RectangleF(pad, y + 4 * S, inner, hintH), rsf); y += hintH; }
                    HintLine(g, pad, H, inner, quipH);   /* the move hint (at the foot of the card), by the settings - after the verdict and its Why */
                }
                y += 10 * S;
                // 24 Nov (widget mockup): the same four readings as Home, in the same order - this PC, the router, the internet,
                // your traffic - a dot in each one's level, the number on the right
                {
                    int pcLv = s.Path.Length > 0 ? s.Path[0] : 3, gwLv = s.Path.Length > 1 ? s.Path[1] : 3, netLv = s.Path.Length > 4 ? s.Path[4] : 3;
                    bool pcA, pcB, pcC; string pcNow = FullView.PcReading(pcLv, s.Sit == null ? null : s.Sit.Worst(Situation.Part.Pc), s, out pcA, out pcB, out pcC);   /* 22 Dec: the number Home shows, never a CPU figure beside a full drive's dot */
                    var rows = new[] {
                        Tuple.Create("cpu", L.T("This PC"), double.IsNaN(s.Cpu) && double.IsNaN(s.Mem) ? "-" : pcNow, pcLv),   /* test4 pictures: "-CPU" while checking */
                        Tuple.Create("path", L.T("Router"), Fmt(s.GwMs, "0", " ms"), gwLv),
                        Tuple.Create("inet", L.T("Internet"), Fmt(s.Ping, "0", " ms"), netLv),
                        Tuple.Create("net", L.T("Traffic"), "↓ " + Rate(s.Down, true) + "  ↑ " + Rate(s.Up, true), 3) };
                    foreach (var rw in rows)
                    {
                        hits[rw.Item1] = new RectangleF(pad - 4 * S, y - 2 * S, inner + 8 * S, 21 * S);
                        Draw.LvDot(g, rw.Item4, pad, y + 6 * S, 7 * S, 7 * S);
                        using (var lb = new SolidBrush(Theme.Sub)) g.DrawString(rw.Item2, fSmall, lb, pad + 14 * S, y + 1 * S);
                        var vs = Measure(rw.Item3, fSmall, 0);
                        using (var vb = new SolidBrush(rw.Item4 == 1 || rw.Item4 == 2 ? Theme.LvText(rw.Item4) : Theme.Ink)) g.DrawString(rw.Item3, fSmall, vb, W - pad - vs.Width, y + 1 * S);
                        y += 21 * S;
                    }
                    y += 6 * S;
                }
                if (s.Call)
                {
                    bool bad = JitterNow(s) > 30 || LossNow(s) > 2;
                    var r = new RectangleF(pad, y, inner, 38 * S); hits["call"] = r;
                    Theme.Fill(g, r, 7 * S, bad ? Theme.LvSoft(1) : Theme.BlueSoft);
                    using (var b = new SolidBrush(bad ? Theme.LvText(1) : Theme.BlueDark))
                    {
                        g.DrawString(Kit.Sent("MEETING MODE · TEAMS CALL"), fTiny, b, r.X + 8 * S, r.Y + 4 * S);
                        g.DrawString(AdeeboMeter.L.T("up ") + Rate(s.Up, true) + "   " + AdeeboMeter.L.T("jitter") + " " + Fmt(JitterNow(s), "0", " ms") + "   " + AdeeboMeter.L.T("loss") + " " + Fmt(LossNow(s), "0", "%"), fSmall, b, r.X + 8 * S, r.Y + 19 * S);
                    }
                    y += 44 * S;
                }
                y += 4 * S;
                var gr = new RectangleF(pad, y, inner, 34 * S);   /* the traffic graph under the readings (the speeds are in the Traffic row) */
                Theme.Fill(g, gr, 9 * S, Theme.Soft);
                double cap = 1; foreach (var v in s.DownHist) if (!double.IsNaN(v) && v > cap) cap = v; foreach (var v in s.UpHist) if (!double.IsNaN(v) && v > cap) cap = v;
                Theme.Spark(g, RightAlign(s.DownHist, 60), gr, Theme.BlueLine, cap * 1.15, true);   /* Hunt4: the first minute fills from the right, not stretched full width */
                Theme.Spark(g, RightAlign(s.UpHist, 60), gr, Theme.Orange, cap * 1.15, false);
                // data used today, in the graph's top corners (no extra height); this month against a cap at the bottom right
                var du = Usage.TodayDU();
                using (var tb = new SolidBrush(Theme.Sub))   /* hunters13 display L-4: on the graph's panel, muted grey was 4.3:1 in dark */
                {
                    // test4 pictures: the lines ran through these words - each sits on a patch of the graph's own colour
                    Action<string, float, float> lab = (txt, x, yy) => { var sz = Measure(txt, fTiny, 0); Theme.Fill(g, new RectangleF(x - 2 * S, yy, sz.Width + 4 * S, sz.Height), 4 * S, Color.FromArgb(235, Theme.Soft)); g.DrawString(txt, fTiny, tb, x, yy); };
                    lab(AdeeboMeter.L.T("today ↓ ") + Usage.Mb(du[0]), gr.X + 4 * S, gr.Y + 2 * S);
                    string ut = "↑ " + Usage.Mb(du[1]); lab(ut, gr.Right - 4 * S - Measure(ut, fTiny, 0).Width, gr.Y + 2 * S);
                    if (Cfg.CapGB > 0) { string ct = (Usage.Month(null) / 1000).ToString("0", CultureInfo.CurrentCulture) + " / " + Cfg.CapGB + " GB"; lab(ct, gr.Right - 4 * S - Measure(ct, fTiny, 0).Width, gr.Bottom - 2 * S - Measure(ct, fTiny, 0).Height); }
                }
                if (wtx != null) WeatherCardDraw(g, pad, gr.Bottom + 8 * S, inner, wtx);
            }
            if (WidgetK != 1f) foreach (var k in hits.Keys.ToList()) { var r = hits[k]; hits[k] = new RectangleF(r.X * WidgetK, r.Y * WidgetK, r.Width * WidgetK, r.Height * WidgetK); }
            return bmp;
        }

        public static void Bar(Graphics g, string key, string label, double v, string txt, double yl, double rl, float x, ref float y, float inner, Dictionary<string, RectangleF> hits)
        {
            if (hits != null) hits[key] = new RectangleF(x - 4 * S, y - 2 * S, inner + 8 * S, 19 * S);
            int lv = double.IsNaN(v) ? 3 : v >= rl ? 2 : v >= yl ? 1 : 0;
            using (var b = new SolidBrush(Theme.Muted)) g.DrawString(label, fBody, b, x, y);
            var ts = Measure(txt, fBodyB, 0);   /* 23 Nov: numbers in Barlow's fixed-width digits, not monospace */
            float tw = Math.Max(44 * S, ts.Width + 6 * S);
            var tr = new RectangleF(x + 66 * S, y + 6 * S, Math.Max(10, inner - 66 * S - tw), 7 * S);
            Theme.Fill(g, tr, 3.5f * S, Theme.Track);
            if (!double.IsNaN(v)) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(7 * S, tr.Width * (float)Math.Min(100, v) / 100f), tr.Height), 3.5f * S, Theme.Lv(lv));
            using (var b = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) g.DrawString(txt, fBodyB, b, x + inner - ts.Width, y);
            y += 20 * S;
        }

        // the small strip's height: the dots and the names under them (PC, LAN, ISP, DNS, Internet)
        internal static float PathStripH { get { return 12 * S + 3 * S + Measure("PC", fSmall, 0).Height; } }
        public static void PathStrip(Graphics g, Snap s, RectangleF r, bool big)
        {
            int n = 5; float slot = r.Width / n, dot = (big ? 18 : 12) * S; Font lf = big ? fName : fSmall;
            using (var line = new Pen(Theme.Rail, 2 * S))
                for (int i = 0; i < n - 1; i++) g.DrawLine(line, r.X + slot * i + slot / 2 + dot / 2 + 2 * S, r.Y + dot / 2, r.X + slot * (i + 1) + slot / 2 - dot / 2 - 2 * S, r.Y + dot / 2);
            for (int i = 0; i < n; i++)
            {
                float cx = r.X + slot * i + slot / 2; int lv = s.Path[i];
                Draw.LvDot(g, lv, cx - dot / 2, r.Y, dot, dot);
                string lab = L.T(s.PathLabel[i] ?? ""); var ls = Measure(lab, lf, 0);   /* 2 Dec: "PC" stayed English in Arabic, Chinese and Bengali */
                using (var b = new SolidBrush(lv == 2 ? Theme.LvText(2) : Theme.Ink)) g.DrawString(lab, lf, b, cx - ls.Width / 2, r.Y + dot + 3 * S);
                if (big)
                {
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        using (var b = new SolidBrush(Theme.Sub)) g.DrawString(s.PathMain[i] ?? "", fBody, b, new RectangleF(cx - slot / 2 + 4 * S, r.Y + dot + 22 * S, slot - 8 * S, 18 * S), sf);
                        using (var b = new SolidBrush(Theme.Muted)) g.DrawString(s.PathSub[i] ?? "", fSmall, b, new RectangleF(cx - slot / 2 + 4 * S, r.Y + dot + 41 * S, slot - 8 * S, 18 * S), sf);
                    }
                }
            }
        }

        // the panel beside the corner card: title, one big number with its word, a bar or the last minute, at most a few lines, and who is behind it
        public static Bitmap DetailCard(Detail d)
        {
            int W = (int)(264 * S); float pad = 14 * S, inner = W - 2 * pad, big = d.Big == "" ? 0 : 34 * S, bar = double.IsNaN(d.Pct) ? 0 : 14 * S, hist = d.Hist == null ? 0 : 44 * S, note = string.IsNullOrEmpty(d.Note) ? 0 : Measure(d.Note, fSmall, (int)inner).Height + 6 * S;
            int H = (int)Math.Ceiling(pad + 24 * S + big + bar + hist + d.Lines.Count * 21 * S + (d.Top.Count > 0 ? 24 * S + d.Top.Count * 21 * S : 0) + note + pad - 6 * S);
            var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            using (var g = Prep(bmp)) using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var cut = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var cr = new RectangleF(0.5f, 0.5f, W - 1, H - 1); Theme.Fill(g, cr, 16 * S, Theme.Card); Theme.Stroke(g, cr, 16 * S, Theme.Line, 1);
                float y = pad; float ww = d.Word == "" ? 0 : Measure(d.Word, fPill, 0).Width + 8 * S; g.DrawString(d.Title, fName, ink, new RectangleF(pad, y - 2 * S, inner - ww - 4 * S, 20 * S), cut);
                if (d.Word != "") Theme.Pill(g, d.Word, fPill, W - pad - ww, y - 1 * S, d.Lv, S); y += 24 * S;
                if (big > 0) { var bs = Measure(d.Big, fBig, 0); g.DrawString(d.Big, fBig, ink, pad - 2 * S, y - 2 * S); if (d.Sub != "") { var ss = Measure(d.Sub, fSmall, 0); g.DrawString(d.Sub, fSmall, sub, new RectangleF(pad + bs.Width + 4 * S, y - 2 * S + bs.Height - ss.Height - 4 * S, Math.Max(10, inner - bs.Width - 4 * S), ss.Height + 2), cut); } y += big; }
                if (bar > 0) { var r = new RectangleF(pad, y, inner, 6 * S); Theme.Fill(g, r, 3 * S, Theme.Track); Theme.Fill(g, new RectangleF(r.X, r.Y, Math.Max(6 * S, r.Width * (float)Math.Max(0, Math.Min(100, d.Pct)) / 100f), r.Height), 3 * S, d.Lv == 1 || d.Lv == 2 ? Theme.Lv(d.Lv) : Theme.BlueLine); y += bar; }
                if (hist > 0)
                {
                    var r = new RectangleF(pad, y, inner, 34 * S); Theme.Fill(g, r, 9 * S, Theme.Soft); double cap = 1; foreach (var h in new[] { d.Hist, d.Hist2 }) if (h != null) foreach (var v in h) if (!double.IsNaN(v) && v > cap) cap = v;
                    Theme.Spark(g, RightAlign(d.Hist, 60), r, Theme.BlueLine, cap * 1.15, true); if (d.Hist2 != null) Theme.Spark(g, RightAlign(d.Hist2, 60), r, Theme.Orange, cap * 1.15, false); y += hist;
                }
                foreach (var l in d.Lines)
                {
                    int lv = l.Length > 2 ? int.Parse(l[2], CultureInfo.InvariantCulture) : 3; float x = pad; if (d.Dots) { Draw.LvDot(g, lv, pad + 1 * S, y + 6 * S, 7 * S, 7 * S); x += 14 * S; }
                    var vs = Measure(l[1], fSmall, 0); g.DrawString(l[0], fSmall, sub, new RectangleF(x, y, Math.Max(10, W - pad - vs.Width - 6 * S - x), 19 * S), cut); using (var vb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) g.DrawString(l[1], fSmall, vb, W - pad - vs.Width, y); y += 21 * S;
                }
                if (d.Top.Count > 0)
                {
                    y += 4 * S; g.DrawString(d.TopTitle, fTiny, sub, pad, y); y += 20 * S; float vw = d.Top.Max(z => Measure(z[1], fSmall, 0).Width);
                    for (int i = 0; i < d.Top.Count; i++)
                    {
                        var z = d.Top[i]; float right = W - pad - vw - 8 * S; if (i < d.Share.Count) { var r = new RectangleF(right - 48 * S, y + 6 * S, 48 * S, 5 * S); Theme.Fill(g, r, 2.5f * S, Theme.Track); Theme.Fill(g, new RectangleF(r.X, r.Y, Math.Max(5 * S, r.Width * (float)Math.Max(0, Math.Min(1, d.Share[i]))), r.Height), 2.5f * S, Theme.BlueLine); right = r.X - 6 * S; }
                        g.DrawString(z[0], fSmall, ink, new RectangleF(pad, y, Math.Max(10, right - pad), 19 * S), cut); g.DrawString(z[1], fSmall, sub, W - pad - Measure(z[1], fSmall, 0).Width, y); y += 21 * S;
                    }
                }
                if (note > 0) g.DrawString(d.Note, fSmall, sub, new RectangleF(pad, y + 6 * S, inner, note + 2));
            }
            return bmp;
        }
    }
}
