// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== the drawing kit (PLAN 11.2 / 11.3)
    // One place for the 1.1.5 look: a colour per section, cards with a soft shadow instead of a border, chips, tiles, the big
    // back button and a small set of icons drawn with a few lines (nothing loaded). Pages call these instead of drawing
    // their own boxes, so a change of look is made once. All of it is plain GDI+ - drawn only when a page repaints.
    static class Kit
    {
        // ---------- one look for every small window (24 Nov, Adeeb: "make the pop-ups go with our flow"): the card colour, a dark
        // title bar in the dark theme, calm text boxes, one blue button (the window's OK) and quiet outlined ones for the rest.
        // Called just before ShowDialog; the window's own layout is kept.
        public static void Polish(Form f)
        {
            if (f == null) return;
            f.BackColor = Theme.Card; f.ForeColor = Theme.Ink;
            f.HandleCreated += delegate { DarkTitle(f.Handle); };
            PolishAll(f, f);
        }
        internal static void PaintPill(Button b, Graphics g, bool main)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            float S = Draw.S; var r = new RectangleF(0.5f, 0.5f, b.Width - 2, b.Height - 2);
            bool hot = b.Enabled && b.ClientRectangle.Contains(b.PointToClient(Control.MousePosition)), down = hot && Control.MouseButtons == MouseButtons.Left;
            g.Clear(b.Parent != null ? b.Parent.BackColor : Theme.Card);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            Color fg;
            if (main) { Theme.Fill(g, r, RBtn * S, !b.Enabled ? Theme.Grey : down ? Mix(Theme.Blue, Color.Black, 0.25f) : hot ? Mix(Theme.Blue, Color.Black, 0.12f) : Theme.Blue); fg = Theme.OnBlue; }
            else { Theme.Fill(g, r, RBtn * S, down ? Theme.Line : hot ? Theme.Soft : Theme.Card); Theme.Stroke(g, r, RBtn * S, Theme.Line, 1); fg = b.Enabled ? Theme.Ink : Theme.Muted; }
            using (var tb = new SolidBrush(fg)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(b.Text, b.Font, tb, new RectangleF(4 * S, 0, b.Width - 8 * S, b.Height), sf);
            if (b.Focused) { if (main) Theme.Stroke(g, new RectangleF(3.5f, 3.5f, b.Width - 8, b.Height - 8), 7 * S, Theme.OnBlue, 1.5f); else Theme.Stroke(g, new RectangleF(1.5f, 1.5f, b.Width - 4, b.Height - 4), 9 * S, Theme.BlueDark, 2); }   /* blue on blue was invisible on the main one */
        }
        // B3 ML-6: the dark title bar - attribute 20 on Windows 10 2004 and later, 19 on 1809-1909
        public static void DarkTitle(IntPtr h)
        {
            try { int on = Theme.Dark ? 1 : 0; if (Native.DwmSetWindowAttribute(h, 20, ref on, 4) != 0) Native.DwmSetWindowAttribute(h, 19, ref on, 4); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
        static void PolishAll(Control parent, Form f)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is RoundBox) continue;   /* B3 ML-4: it draws its own rounded border - a square one inside it looked doubled */
                var mc = c as MonthCalendar;
                if (mc != null)
                {
                    // B3 ML-5: the calendar follows the theme too - Windows' visual style is taken off it so its colours apply
                    Action paint = () => { try { Native.SetWindowTheme(mc.Handle, "", ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; } mc.BackColor = Theme.Card; mc.ForeColor = Theme.Ink; mc.TitleBackColor = Theme.Blue; mc.TitleForeColor = Color.White; mc.TrailingForeColor = Theme.Muted; };
                    if (mc.IsHandleCreated) paint(); else mc.HandleCreated += delegate { paint(); };
                    continue;
                }
                var tb = c as TextBox; var lb = c as ListBox; var cb = c as ComboBox; var bt = c as Button; var la = c as Label; var ck = c as CheckBox; var rb = c as RadioButton;
                if (tb != null) { tb.BackColor = Theme.Dark ? Theme.Soft : Color.White; tb.ForeColor = Theme.Ink; tb.BorderStyle = BorderStyle.FixedSingle; }
                else if (lb != null) { lb.BackColor = Theme.Card; lb.ForeColor = Theme.Ink; lb.BorderStyle = BorderStyle.FixedSingle; }
                else if (cb != null) { cb.BackColor = Theme.Dark ? Theme.Soft : Color.White; cb.ForeColor = Theme.Ink; cb.FlatStyle = FlatStyle.Flat; }
                else if (bt != null)
                {
                    bool main = ReferenceEquals(f.AcceptButton, bt) || (f.AcceptButton == null && bt.DialogResult == DialogResult.OK);
                    // B3 ML-1: a button the dialog has already coloured (a selected state, the company picker's choices) keeps
                    // its colours - only its frame is made flat
                    bool own = !main && !bt.UseVisualStyleBackColor && bt.BackColor != SystemColors.Control && bt.BackColor != Color.Transparent;
                    bt.FlatStyle = FlatStyle.Flat; bt.Cursor = Cursors.Hand;
                    if (own) { bt.FlatAppearance.BorderColor = Theme.Line; continue; }
                    bt.UseVisualStyleBackColor = false;
                    bt.BackColor = main ? Theme.Blue : Theme.Card; bt.ForeColor = main ? Color.White : Theme.Ink;
                    bt.FlatAppearance.BorderSize = main ? 0 : 1; bt.FlatAppearance.BorderColor = Theme.Line;
                    bt.FlatAppearance.MouseOverBackColor = main ? Theme.BlueHot : Theme.Soft; bt.FlatAppearance.MouseDownBackColor = main ? Theme.BlueHot : Theme.Line;
                    // B3 L-3: no bold on the main button - it clipped longer translations; the blue says which one it is
                    // B3 L-6: one button style - a dialog's own buttons are drawn as the app's pills (main = the blue one)
                    if (!(bt.Tag is string && (string)bt.Tag == "pilled")) { bt.Tag = bt.Tag ?? "pilled"; bool mainB = main; bt.Paint += (s, e) => PaintPill((Button)s, e.Graphics, mainB); bt.MouseEnter += delegate { bt.Invalidate(); }; bt.MouseLeave += delegate { bt.Invalidate(); }; }
                }
                else if (la != null) { if (la.ForeColor == SystemColors.ControlText || la.ForeColor.ToArgb() == Color.Black.ToArgb()) la.ForeColor = Theme.Ink; }
                else if (ck != null || rb != null) { c.ForeColor = Theme.Ink; }
                if (c.HasChildren && !(c is PillButton)) PolishAll(c, f);
            }
        }
        // 23 Nov polish: labels in sentence case, never shouting capitals ("YOUR ROUTER" -> "Your router"). Only text that has
        // no lower-case letters at all is changed, so translations and names typed in mixed case pass through untouched;
        // acronyms and product names keep their own spelling.
        static readonly string[] Keep = { "PC", "PCs", "ISP", "DNS", "VPN", "TV", "NAT", "IP", "IPv4", "IPv6", "Wi-Fi", "LAN", "WAN", "QR", "US", "EU", "UK", "CPU", "RAM", "GPU",
            "MTU", "TCP", "UDP", "HTTP", "HTTPS", "TLS", "SSL", "SNMP", "DHCP", "ARP", "ICMP", "BGP", "OSPF", "MAC", "SSID", "CAD", "USD", "EUR", "FX", "AI", "OK", "ID", "URL",
            "SMB", "SMBv1", "RDP", "UPnP", "LLMNR", "mDNS", "WPAD", "MX", "SPF", "DMARC", "DKIM", "NTP", "SSH", "RADIUS", "TACACS", "LTE", "5G", "4G", "ms", "MB", "GB", "KB",
            "Mb/s", "kb/s", "Gb/s", "AdeeboMeter", "Adeebo", "Windows", "Microsoft", "Teams", "Zoom", "Meet", "Outlook", "Edge", "Chrome", "Firefox", "Steam", "Netflix",
            "YouTube", "Xbox", "PlayStation", "Discord", "Twitch", "OBS", "Cloudflare", "Google", "Starlink", "Rogers", "Bell", "NHL", "NBA", "NFL", "MLB", "TSX", "NYSE",
            "S&P", "ETF", "IPTV", "HDR", "4K", "USB", "BIOS", "SSD", "HDD", "OS", "API", "Gamer Zone", "Ctrl", "Alt", "Esc", "CTRL", "ALT", "I", "LLDP", "CDP", "Wireshark", "STUN", "JWT", "GG", "VLAN", "PoE", "UPS", "QoS",
            /* release check 24 Nov: "canada's rates" - places, languages, days and months keep their capital too */
            "Canada", "Canadian", "Ottawa", "Toronto", "Montreal", "Bangladesh", "English", "French", "Spanish", "Arabic", "Bengali", "Europe", "Asia", "America", "Ireland", "Virginia", "Oregon",
            "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday", "January", "February", "March", "April", "June", "July", "August", "September", "October", "November", "December",
            "AWS", "Azure", "Apple", "Android", "iPhone", "macOS", "Linux", "Valorant", "Fortnite", "Roblox", "Minecraft", "Ethernet", "Bluetooth" };
        // worked out once per text (paints call this every frame): the acronym pass is ~100 small regexes
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> sent = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        public static string Sent(string t)
        {
            if (string.IsNullOrEmpty(t)) return t;
            t = L.T(t);   /* 24 Nov: every title painted through here is in your language (a translated one comes back unchanged) */
            string done; if (sent.TryGetValue(t, out done)) return done;
            if (sent.Count > 4000) sent.Clear();
            return sent[t] = Sent1(t);
        }
        static string Sent1(string t)
        {
            bool lower = false, letters = false; foreach (char c in t) { if (char.IsLower(c)) { lower = true; break; } if (char.IsLetter(c)) letters = true; }
            if (lower || !letters) return t;
            var sb = new System.Text.StringBuilder(t.ToLower(System.Globalization.CultureInfo.InvariantCulture)); bool start = true;
            for (int i = 0; i < sb.Length; i++)
            {
                char c = sb[i];
                if (start && char.IsLetter(c)) { sb[i] = char.ToUpper(c, System.Globalization.CultureInfo.InvariantCulture); start = false; }
                else if (c == '?' || c == '!' || c == '.' && (i + 1 >= sb.Length || sb[i + 1] == ' ') && !(i >= 3 && sb[i - 2] == '.')) start = true;   /* a dot ends a sentence only before a space, and not in e.g. or i.e. */
            }
            string r = sb.ToString();
            foreach (var k in Keep)
                r = System.Text.RegularExpressions.Regex.Replace(r, @"(?<![\p{L}\d])" + System.Text.RegularExpressions.Regex.Escape(k) + @"(?![\p{L}\d])", k, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            // a sentence still starts with a capital after the acronyms are put back
            if (r.Length > 0 && char.IsLower(r[0]) && !(r.StartsWith("ms", StringComparison.Ordinal) || r.StartsWith("mDNS", StringComparison.Ordinal) || r.StartsWith("kb/s", StringComparison.Ordinal))) r = char.ToUpper(r[0], System.Globalization.CultureInfo.InvariantCulture) + r.Substring(1);
            return r;
        }

        // ---------- colours: one accent per section, the same everywhere it appears (tab, card stripe, tool header, back button)
        public static readonly Dictionary<string, Color> Accents = new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            { "home", Theme.C("#1155E0") }, { "toolbox", Theme.C("#B7791F") }, { "gamer", Theme.C("#E0484A") }, { "stream", Theme.C("#5B8C0A") }, { "sports", Theme.C("#C2410C") }, { "trade", Theme.C("#0F766E") }, { "ai", Theme.C("#5B6BD8") },
            { "time", Theme.C("#16967A") }, { "learn", Theme.C("#7A6FD8") }, { "story", Theme.C("#3A86D8") },
            { "security", Theme.C("#CF4F7C") }, { "sec", Theme.C("#CF4F7C") }, { "myapps", Theme.C("#5F6B7A") }, { "dest", Theme.C("#0E95A2") }, { "calc", Theme.C("#D0582E") },
            { "reports", Theme.C("#5F6B7A") }, { "mine", Theme.C("#8A5CD6") },
            // Toolbox questions (11.3): reach teal, slow amber, break red, network blue, join purple, keys pink, padlock green,
            // Windows grey, test traffic coral
            { "q.reach", Theme.C("#16967A") }, { "q.slow", Theme.C("#B7791F") }, { "q.break", Theme.C("#E0484A") },
            { "q.network", Theme.C("#3A86D8") }, { "q.join", Theme.C("#7A6FD8") }, { "q.keys", Theme.C("#CF4F7C") },
            { "q.padlock", Theme.C("#2E8B3E") }, { "q.windows", Theme.C("#6B7785") }, { "q.traffic", Theme.C("#D0582E") }, { "q.hw", Theme.C("#8250DF") }
        };
        public static Color Accent(string id)
        {
            Color c; if (id != null && Accents.TryGetValue(id, out c)) return Theme.HighContrast ? SystemColors.HotTrack : id == "home" || Theme.Palette == "standard" ? Theme.Blue : Theme.Palette == "neon" ? Mix(c, Color.White, 0.22f) : c;   /* 25 Dec (the new look): one blue for every icon and tile - twenty colours that meant nothing made a page look busy, and green, amber and red keep their meaning. home follows the theme's own accent; Neon lifts every accent */
            return Theme.HighContrast ? SystemColors.HotTrack : Theme.Blue;
        }
        // the soft wash of an accent behind a selected tab, a chip, a tile's icon: mixed into the card colour, so it works on
        // light and dark alike
        public static Color Soft(string id) { return Theme.HighContrast ? SystemColors.Window : Mix(Theme.Card, Accent(id), Theme.Dark ? 0.22f : 0.11f); }
        // text in an accent's colour that stays readable on the card (dark mode lifts it)
        public static Color Ink(string id) { var a = Accent(id); return Theme.HighContrast ? SystemColors.WindowText : Theme.Dark ? Mix(a, Color.White, 0.35f) : Mix(a, Color.Black, 0.18f); }
        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static float S { get { return Draw.S; } }

        // ---------- the card: 16 px corners and a soft shadow (four faint layers) instead of a hard frame; an optional stripe
        // in the section's colour along the top
        public static void Shadow(Graphics g, RectangleF r, float rad)
        {
            if (Theme.HighContrast || BadRect(r) || float.IsNaN(rad) || float.IsInfinity(rad)) return;   /* 2 Dec: never a NaN or empty path (OutOfMemoryException in History › Replay) */
            if (!g.IsVisible(RectangleF.Inflate(r, 8 * S, 8 * S))) return;   /* 28 Nov (perf): a card that isn't being painted needs no shadow */
            // two soft layers (four cost twice the time for a difference nobody sees - PLAN 11.8a, 30 ms a page)
            int[] a = Theme.Dark ? new[] { 46, 18 } : new[] { 18, 8 };
            for (int i = 0; i < 2; i++)
            {
                float k = (i * 2 + 1.5f) * S;
                using (var p = Theme.Round(new RectangleF(r.X - k * 0.5f, r.Y + k * 0.6f, r.Width + k, r.Height + k * 0.5f), rad + k))
                using (var b = new SolidBrush(Color.FromArgb(a[i], 15, 23, 42))) g.FillPath(b, p);
            }
        }
        // a raised frame for a panel whose inside is already drawn: the soft shadow only outside it, a light edge on it -
        // turns the older outlined boxes into 1.1.5 cards without repainting what's inside (works in any drawing order)
        // ---------- an empty-state card: big tinted icon, a title, one line, and up to three "what you'll get" points. Returns the y below it.
        public static float Empty(Graphics g, float x, float y, float w, string icon, string accent, string title, string body, string[] points)
        {
            title = L.T(title); body = L.T(body);
            // 24 Nov: no ghost sketch beside it any more - a placeholder picture read as content; the card says it in words
            float tw = w - 128 * S, bh = Draw.Measure(body, Draw.fBody, (int)tw).Height;
            float ph = 0; if (points != null) foreach (var p in points) ph += Draw.Measure(L.T(p), Draw.fBody, (int)(tw - 20 * S)).Height + 6 * S;
            var r = new RectangleF(x, y, w, Math.Max(108 * S, 58 * S + bh + (ph > 0 ? ph + 12 * S : 0) + 22 * S));
            Box(g, r);
            var ic = new RectangleF(r.X + 24 * S, r.Y + 24 * S, 56 * S, 56 * S); Theme.Fill(g, ic, 16 * S, Soft(accent));
            Icon(g, icon, new RectangleF(ic.X + 14 * S, ic.Y + 14 * S, 28 * S, 28 * S), Accent(accent));
            float tx = r.X + 104 * S, ty = r.Y + 24 * S;
            using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(title, Draw.fTitle, ib, tx, ty);
            ty += 32 * S;
            using (var sb = new SolidBrush(Theme.Sub)) g.DrawString(body, Draw.fBody, sb, new RectangleF(tx, ty, tw, bh + 4)); ty += bh + 12 * S;
            if (points != null)
                using (var sb = new SolidBrush(Theme.Sub))
                    foreach (var p in points)
                    {
                        string t = L.T(p); float h = Draw.Measure(t, Draw.fBody, (int)(tw - 20 * S)).Height;
                        Theme.Fill(g, new RectangleF(tx + 2 * S, ty + 6 * S, 7 * S, 7 * S), 3.5f * S, Accent(accent));
                        g.DrawString(t, Draw.fBody, sb, new RectangleF(tx + 20 * S, ty, tw - 20 * S, h + 4)); ty += h + 6 * S;
                    }
            return r.Bottom + 12 * S;
        }


        // a raised card: theme card colour, soft shadow, hairline edge, rounded
        // the shared corner scale (24 Nov, the same steps as the website and the phone): sm 8, md 12 (buttons, fields, tiles
        // inside a card), lg 16 (cards), xl 24 (sheets); pills stay pills. Every card is lg, whatever radius a caller passes.
        public const float RSm = 8, RMd = 12, RLg = 16, RXl = 24;
        // one corner for every button (21 Dec, Adeeb: "the ask button and the view button" didn't match): the top bar, the
        // pages' own buttons and the dialogs. Chips and filters stay pills, so a button and a filter look different.
        public const float RBtn = 10;
        // the frame every quiet control in the top bar shares (View, search, language, the menu, Back to corner): same height,
        // corner, edge, and the same hover, pressed, open and keyboard-focus look. rest: its colour (View pale blue, search grey, the others the card)
        public static void BarFrame(Graphics g, Control c, Color rest, bool hot, bool down, bool on, bool focus)
        {
            var r = new RectangleF(0.5f, 0.5f, c.Width - 2, c.Height - 2); float rad = RBtn * S;
            bool tint = rest == Theme.BlueSoft; Color step = tint ? Theme.Blue : Theme.Ink;
            Theme.Fill(g, r, rad, down ? Mix(rest, step, 0.14f) : hot || on ? Mix(rest, step, tint ? 0.08f : 0.05f) : rest);
            Theme.Stroke(g, r, rad, on || focus ? Theme.BlueLine : tint ? Mix(Theme.BlueSoft, Theme.Blue, 0.25f) : Theme.Line, on || focus ? 2 : 1);
        }
        // a page's own button: blue for the main action, outlined for the others; a small one (28 px or less) has the small corner.
        // Returns the colour its words are written in
        public static Color Btn(Graphics g, RectangleF r, bool main)
        {
            float rad = (r.Height <= 28.5f * S ? RSm : RBtn) * S;
            Theme.Fill(g, r, rad, main ? Theme.Blue : Theme.Card); if (!main) Theme.Stroke(g, r, rad, Theme.Line, 1);
            return main ? Theme.OnBlue : Theme.Ink;
        }
        // one of a set of choices (a filter, a day, a view): a pill, pale blue with a blue edge when it's the one shown
        public static Color Pick(Graphics g, RectangleF r, bool on)
        {
            Theme.Fill(g, r, r.Height / 2, on ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, r, r.Height / 2, on ? Theme.BlueLine : Theme.Line, on ? 1.5f * S : 1);
            return on ? Theme.BlueText : Theme.Ink;
        }
        // how far down a smaller text starts so it stands on the same line as the bigger one beside it
        public static float Drop(Font big, Font small) { return Asc(big) - Asc(small); }
        static float Asc(Font f) { var m = f.FontFamily; return f.Size * m.GetCellAscent(f.Style) / m.GetEmHeight(f.Style); }
        internal static float CardR(float rad) { return rad >= RMd * S ? RLg * S : rad; }
        public static void Box(Graphics g, RectangleF r) { Box(g, r, RLg * S); }
        /* 26 Dec: a card around a long list is drawn only as far as it can be seen - a 15,000 px shadow costs memory for nothing */
        static RectangleF Near(Graphics g, RectangleF r) { if (r.Height < 2000 * S) return r; var c = g.ClipBounds; float a = Math.Max(r.Y, c.Y - 60 * S), b = Math.Min(r.Bottom, c.Bottom + 60 * S); return b - a < 1 ? r : new RectangleF(r.X, a, r.Width, b - a); }
        public static void Box(Graphics g, RectangleF r, float rad) { rad = CardR(rad); if (Off(g, r)) return; r = Near(g, r); Theme.Fill(g, r, rad, Theme.Card); Frame(g, r, rad); }
        public static void Frame(Graphics g, RectangleF r) { Frame(g, r, RLg * S); }
        public static void Frame(Graphics g, RectangleF r, float rad)
        {
            rad = CardR(rad);
            if (Off(g, r)) return;
            var st = g.Save();
            using (var inside = Theme.Round(r, rad)) using (var rg = new Region(inside)) { g.ExcludeClip(rg); Shadow(g, r, rad); }
            g.Restore(st);
            if (Theme.HighContrast) Theme.Stroke(g, r, rad, Theme.Line, 1);   /* 25 Dec: the card is a step lighter than the page - no outline round every one */
        }
        // off screen (scrolled away): nothing to draw
        // 2 Dec (History › Replay red X): GDI+ answers a NaN, infinite or empty shape with OutOfMemoryException - such a card is
        // never drawn, so a paint can't throw over it
        static bool Bad(float f) { return float.IsNaN(f) || float.IsInfinity(f); }
        public static bool BadRect(RectangleF r)
        {
            if (Bad(r.X) || Bad(r.Y) || Bad(r.Width) || Bad(r.Height)) return true;   /* review r3: no array per call - this runs hundreds of times a paint */
            return r.Width <= 0 || r.Height <= 0;
        }
        public static bool Off(Graphics g, RectangleF r) { if (BadRect(r)) return true; var c = g.ClipBounds; return r.Bottom + 8 * S < c.Top || r.Top - 8 * S > c.Bottom || r.Right + 8 * S < c.Left || r.Left - 8 * S > c.Right; }
        // 22 Nov (Adeeb: "can it be more sharper"): cards sit on whole pixels, a tighter corner, a hairline edge on the half pixel and a
        // short crisp lift instead of the soft blurred shadow - the soft halo made every tile look out of focus
        public static float CardRad { get { return 12 * S; } }
        public static RectangleF Crisp(RectangleF r) { return new RectangleF((float)Math.Round(r.X), (float)Math.Round(r.Y), (float)Math.Round(r.Width), (float)Math.Round(r.Height)); }
        public static RectangleF Edge(RectangleF r) { r = Crisp(r); return new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1); }
        public static void Card(Graphics g, RectangleF r, string accent, bool hot)
        {
            if (Off(g, r)) return;
            float rad = CardRad; r = Crisp(r);
            if (!Theme.HighContrast)   /* the lift: a crisp step under the card */
            {
                // 28 Nov (perf, smooth on a low-end PC): the card covers all of the lift but its bottom edge - fill only that strip
                // (the same picture for half the cost of a card); a see-through card colour still gets the whole lift
                var lift = new RectangleF(r.X, r.Y + 2 * S, r.Width, r.Height); var st = Theme.Card.A == 255 ? g.Save() : null;
                if (st != null) g.IntersectClip(new RectangleF(r.X - 1, r.Bottom - rad - 1, r.Width + 2, rad + 2 * S + 2));
                Theme.Fill(g, lift, rad, Color.FromArgb(Theme.Dark ? 90 : 20, 0, 0, 0));
                if (st != null) g.Restore(st);
            }
            Theme.Fill(g, r, rad, Theme.Card);
            if (hot || Theme.HighContrast) Theme.Stroke(g, Edge(r), rad, hot && accent != null ? Accent(accent) : Theme.Line, hot ? 1.5f * S : 1);
            if (accent != null && Theme.Palette == "neon" && !Theme.HighContrast)   /* Neon: the accent edge glows a little - two faint strokes, drawn once */
            {
                using (var p = Theme.Round(new RectangleF(r.X - 1.5f * S, r.Y - 1.5f * S, r.Width + 3 * S, r.Height + 3 * S), rad + 1.5f * S)) using (var pen = new Pen(Color.FromArgb(40, Accent(accent)), 3 * S)) g.DrawPath(pen, p);
                Theme.Stroke(g, r, rad, Color.FromArgb(150, Accent(accent)), 1);
            }
            // 24 Nov: no coloured band along the top any more (Adeeb: "remove the blue") - the section colour stays for the hover edge
        }

        // ---------- chips: a rounded pill with optional icon. Returns the chip's rectangle so the page can make it clickable.
        // the width a chip will take, without drawing it (so a row can wrap before the chip is drawn)
        public static float ChipWidth(Graphics g, string text, string icon) { return g.MeasureString(text, Draw.fPill).Width + 22 * S + (icon != null ? 16 * S : 0); }
        public static RectangleF Chip(Graphics g, string text, float x, float y, string accent, bool on, string icon)
        {
            var f = Draw.fPill; var sz = g.MeasureString(text, f);
            float ih = icon != null ? 16 * S : 0, h = 28 * S, w = sz.Width + 22 * S + ih;
            var r = new RectangleF(x, y, w, h);
            Theme.Fill(g, r, h / 2, on ? Soft(accent) : Theme.Card);
            Theme.Stroke(g, r, h / 2, on ? Accent(accent) : Theme.Line, on ? 1.5f * S : 1);
            Color fg = on ? Ink(accent) : Theme.Sub;
            if (icon != null) Icon(g, icon, new RectangleF(x + 10 * S, y + (h - 14 * S) / 2, 14 * S, 14 * S), on ? Accent(accent) : Theme.Muted);
            using (var b = new SolidBrush(fg)) g.DrawString(text, f, b, x + 11 * S + ih, y + (h - sz.Height) / 2);
            return r;
        }

        // ---------- a tile: round icon, bold title, a 3-word hint. Used for the "What's wrong?" picks, the Security checkup,
        // the More menu and anywhere a choice was a paragraph.
        public static void Tile(Graphics g, RectangleF r, string icon, string title, string hint, string accent, bool hot, int level) { Tile(g, r, icon, title, hint, accent, hot, level, 0); }
        // reserve: room kept free at the title's end (a tag drawn there, e.g. "Fits now")
        public static void Tile(Graphics g, RectangleF r, string icon, string title, string hint, string accent, bool hot, int level, float reserve)
        {
            if (Off(g, r)) return;
            Card(g, r, null, hot);
            if (hot) Theme.Stroke(g, Edge(r), CardRad, Accent(accent), 1.5f * S);
            float d = Math.Min(38 * S, r.Height - 20 * S), cx = L.IsRtl ? r.Right - 14 * S - d : r.X + 14 * S, cy = r.Y + (r.Height - d) / 2;
            Color ring = level >= 0 && level <= 2 ? Theme.LvSoft(level) : Soft(accent), ic = level >= 0 && level <= 2 ? Theme.Lv(level) : Accent(accent);
            Theme.Fill(g, new RectangleF(cx, cy, d, d), RBtn * S, ring);   /* square with round corners, as every other icon tile */
            Icon(g, icon, new RectangleF(cx + d * 0.24f, cy + d * 0.24f, d * 0.52f, d * 0.52f), ic);
            float tx = L.IsRtl ? r.X + 10 * S : cx + d + 12 * S, tw = r.Width - d - 36 * S;
            using (var b = new SolidBrush(Theme.Ink)) using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var wrap = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
            {
                if (L.IsRtl) { sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft; wrap.FormatFlags |= StringFormatFlags.DirectionRightToLeft; }
                bool two = !string.IsNullOrEmpty(hint); string ht = two ? L.T(hint) : "";
                float th = Draw.fHead.GetHeight(g), hh = Draw.fSmall.GetHeight(g);
                // 2 Dec (Windows test at 1000 px: "memory, disk, startup, crashes, drivers, upd..."): the hint wraps onto the lines the
                // tile has room for (TileHeight makes the room) - "…" only when even that isn't enough
                float t1 = th; if (LinesOf(g, L.T(title), Draw.fHead, Math.Max(10 * S, tw - reserve), 2) > 1 && 2 * t1 + (two ? hh + 2 * S : 0) <= r.Height - 12 * S) th = 2 * t1;   /* a long title takes a second line where there is room */
                int n = two ? LinesOf(g, ht, Draw.fSmall, tw, 3) : 0; while (n > 1 && th + n * hh + 2 * S > r.Height - 12 * S) n--;
                float top = r.Y + (r.Height - (two ? th + n * hh + 2 * S : th)) / 2;
                g.DrawString(L.T(title), Draw.fHead, b, new RectangleF(L.IsRtl ? tx + reserve : tx, top, Math.Max(10 * S, tw - reserve), th + 2), th > t1 ? wrap : sf);
                if (two) using (var m = new SolidBrush(Theme.Muted)) g.DrawString(ht, Draw.fSmall, m, new RectangleF(tx, top + th + 2 * S, tw, n * hh + 2), n > 1 ? wrap : sf);
            }
        }
        // the height a tile needs so its hint is never cut (up to three lines), never below min
        public static float TileHeight(Graphics g, float w, string hint, float min) { return TileHeight(g, w, hint, min, "", 0); }
        public static float TileHeight(Graphics g, float w, string hint, float min, string title, float reserve)
        {
            if (string.IsNullOrEmpty(hint)) return min;
            float d = Math.Min(38 * S, min - 20 * S), tw = w - d - 36 * S, th = Draw.fHead.GetHeight(g) * LinesOf(g, L.T(title), Draw.fHead, Math.Max(10 * S, tw - reserve), 2), hh = Draw.fSmall.GetHeight(g);
            return Math.Max(min, th + LinesOf(g, L.T(hint), Draw.fSmall, tw, 3) * hh + 2 * S + 14 * S);
        }

        // ---------- the big back button (11.6): an arrow and where it goes, in that section's colour. Returns its rectangle.
        public static RectangleF Back(Graphics g, string text, float x, float y, string accent, bool hot)
        {
            text = L.T(text); var f = Draw.fHead; var sz = g.MeasureString(text, f);
            var r = new RectangleF(x, y, sz.Width + 46 * S, 36 * S);
            Theme.Fill(g, r, 10 * S, hot ? Soft(accent) : Theme.Card);
            Icon(g, L.IsRtl ? "go" : "back", new RectangleF(L.IsRtl ? r.Right - 28 * S : x + 12 * S, y + 10 * S, 16 * S, 16 * S), hot ? Accent(accent) : Theme.Sub);   /* design 4: in Arabic "back" points right, on the right */
            using (var b = new SolidBrush(hot ? Ink(accent) : Theme.Ink)) g.DrawString(text, f, b, L.IsRtl ? x + 12 * S : x + 34 * S, y + (r.Height - sz.Height) / 2);
            return r;
        }

        // ---------- a section header: coloured bar, icon, title, a short hint
        static void HeadIcon(Graphics g, string icon, RectangleF r, Color c) { if (icon.StartsWith("g:", StringComparison.Ordinal)) Glyphs.Draw(g, icon.Substring(2), r, c); else Icon(g, icon, r, c); }   /* Kit's "phone" is a handset (a call) */
        // 25 Dec: beside the side bar the page's name is in the top line and on its tab - a third one over the page is clutter. The
        // second line stays only where it says something that changes or matters (when the storage was read, what the phone link does)
        static readonly HashSet<string> Heads = new HashSet<string>(StringComparer.Ordinal) { "Health", "Streaming", "My apps", "Toolbox", "Network Lab", "Internet traffic", "World outages", "My storage", "Where's the break?", "What's wrong?", "Outlook", "Settings", "Gamer Zone", "Network Doctor", "Your phone", "Learn", "Connections", "Health", "Checkup", "Points" };
        static readonly HashSet<string> HeadLines = new HashSet<string>(StringComparer.Ordinal) { "Internet traffic" }   /* 26 Dec: only a line that says something new each time (the snapshot's time); the rest described their own page */;
        internal static bool Said(string title) { return Cfg.Layout == "sidebar" && Heads.Contains(title); }
        public static float Header(Graphics g, float x, float y, float w, string icon, string title, string hint, string accent)
        {
            if (Said(title))
            {
                if (string.IsNullOrEmpty(hint) || !HeadLines.Contains(title)) return y;
                string one = L.T(hint); int ol = LinesOf(g, one, Draw.fSmall, w, 2); float oh = ol * Draw.fSmall.GetHeight(g) + 2;
                using (var m = new SolidBrush(Theme.Muted)) using (var of = new StringFormat { FormatFlags = StringFormatFlags.LineLimit | (L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisWord }) g.DrawString(one, Draw.fSmall, m, new RectangleF(x, y, w, oh), of);
                return y + oh + 8 * S;
            }
            // 2 Dec (Windows test at 1000 x 760: "It names a suspect a..."): a status line that doesn't fit takes a second line
            // instead of losing its words; only past two lines does it end in "…". The header grows by that line.
            string h = string.IsNullOrEmpty(hint) ? "" : L.T(hint); float hw = Math.Max(10 * S, w - 45 * S), hh = Draw.fSmall.GetHeight(g);
            int n = h == "" ? 1 : LinesOf(g, h, Draw.fSmall, hw, 2), rtl = L.IsRtl ? 1 : 0;
            if (rtl == 1)
            {
                Theme.Fill(g, new RectangleF(x + w - 34 * S, y + 2 * S, 34 * S, 34 * S), 9 * S, Soft(accent));   /* the same tinted tile as My security, World and AI: one page head everywhere */
                HeadIcon(g, icon, new RectangleF(x + w - 27 * S, y + 9 * S, 20 * S, 20 * S), Ink(accent));
                using (var sf = new StringFormat { FormatFlags = StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })   /* review r3: one line, "…" at its end, as in LTR */
                using (var two = new StringFormat { FormatFlags = StringFormatFlags.DirectionRightToLeft | StringFormatFlags.LineLimit, Trimming = StringTrimming.EllipsisWord })
                {
                    using (var b = new SolidBrush(Theme.Ink)) g.DrawString(L.T(title), Draw.fTitle, b, new RectangleF(x, h == "" ? y + 2 * S + (34 * S - Draw.fTitle.GetHeight(g)) / 2 : y, w - 44 * S, 24 * S), sf);
                    if (h != "") using (var m = new SolidBrush(Theme.Muted)) g.DrawString(h, Draw.fSmall, m, new RectangleF(x, y + 24 * S, hw, Math.Max(22 * S, n * hh + 2)), n > 1 ? two : sf);
                }
                return y + 50 * S + (n - 1) * hh;
            }
            Theme.Fill(g, new RectangleF(x, y + 2 * S, 34 * S, 34 * S), 9 * S, Soft(accent));
            HeadIcon(g, icon, new RectangleF(x + 7 * S, y + 9 * S, 20 * S, 20 * S), Ink(accent));
            using (var ef = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })   /* design 3: the one page header */
            using (var two = new StringFormat { FormatFlags = StringFormatFlags.LineLimit, Trimming = StringTrimming.EllipsisWord })
            {
                using (var b = new SolidBrush(Theme.Ink)) g.DrawString(L.T(title), Draw.fTitle, b, new RectangleF(x + 44 * S, h == "" ? y + 2 * S + (34 * S - Draw.fTitle.GetHeight(g)) / 2 : y, Math.Max(10 * S, w - 44 * S), 24 * S), ef);
                if (h != "") using (var m = new SolidBrush(Theme.Muted)) g.DrawString(h, Draw.fSmall, m, new RectangleF(x + 45 * S, y + 23 * S, hw, Math.Max(22 * S, n * hh + 2)), n > 1 ? two : ef);
            }
            return y + 50 * S + (n - 1) * hh;
        }
        // how many lines a text takes when wrapped at this width (as GDI+ draws it), from 1 to max
        public static int LinesOf(Graphics g, string t, Font f, float w, int max)
        {
            if (string.IsNullOrEmpty(t) || w <= 1 || max <= 1) return 1;
            int chars, lines;
            using (var sf = new StringFormat { FormatFlags = L.RunsRtl(t) ? StringFormatFlags.DirectionRightToLeft : 0, Trimming = StringTrimming.Word })
                g.MeasureString(t, f, new SizeF(w, 100000), sf, out chars, out lines);
            return Math.Max(1, Math.Min(max, lines));
        }

        // ---------- icons: a small set drawn with lines, sized to any square. Unknown names draw a dot, never nothing.
        // the button blue drawn as a thin line on a dark tile was 2.6:1: an icon in it takes the lighter blue of lines (3:1 or more)
        internal static Color IconInk(Color c) { return Theme.Dark && c.ToArgb() == Theme.Blue.ToArgb() ? Theme.BlueLine : c; }
        public static void Icon(Graphics g, string name, RectangleF r, Color c)
        {
            if (name != null && name.StartsWith("g:", StringComparison.Ordinal)) { Glyphs.Draw(g, name.Substring(2), r, IconInk(c)); return; }
            c = IconInk(c);
            float u = r.Width / 24f; Func<float, float> X = v => r.X + v * u, Y = v => r.Y + v * u;
            var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(c, Math.Max(1.2f, 2f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(c))
            {
                switch (name)
                {
                    case "home": g.DrawLines(p, new[] { new PointF(X(4), Y(11)), new PointF(X(12), Y(4)), new PointF(X(20), Y(11)) }); g.DrawLines(p, new[] { new PointF(X(6), Y(9.5f)), new PointF(X(6), Y(20)), new PointF(X(18), Y(20)), new PointF(X(18), Y(9.5f)) }); g.DrawRectangle(p, X(10), Y(14), 4 * u, 6 * u); break;
                    case "tool": g.DrawLine(p, X(5), Y(19), X(14), Y(10)); g.DrawArc(p, X(12), Y(3), 9 * u, 9 * u, 100, 290); break;
                    case "lab": g.DrawRectangle(p, X(3), Y(3), 6 * u, 5 * u); g.DrawRectangle(p, X(15), Y(16), 6 * u, 5 * u); g.DrawLines(p, new[] { new PointF(X(6), Y(8)), new PointF(X(6), Y(18)), new PointF(X(15), Y(18)) }); g.DrawLines(p, new[] { new PointF(X(6), Y(12)), new PointF(X(18), Y(12)), new PointF(X(18), Y(16)) }); break;   /* 29 Nov: the Lab's own entry - two devices and their links (the website's Lab card) */
                    case "shell": g.DrawRectangle(p, X(3), Y(5), 18 * u, 14 * u); g.DrawLines(p, new[] { new PointF(X(7), Y(9.5f)), new PointF(X(10), Y(12)), new PointF(X(7), Y(14.5f)) }); g.DrawLine(p, X(12), Y(15), X(17), Y(15)); break;   /* 28 Nov: the Terminal's own entry - a window with a >_ prompt */
                    case "game": g.DrawArc(p, X(3), Y(7), 18 * u, 11 * u, 0, 360); g.DrawLine(p, X(8), Y(10.5f), X(8), Y(14.5f)); g.DrawLine(p, X(6), Y(12.5f), X(10), Y(12.5f)); g.FillEllipse(b, X(15), Y(10), 2 * u, 2 * u); g.FillEllipse(b, X(17), Y(13), 2 * u, 2 * u); break;
                    case "outlook": g.DrawEllipse(p, X(3), Y(3), 9 * u, 9 * u); g.DrawLines(p, new[] { new PointF(X(9), Y(20)), new PointF(X(19), Y(20)) }); g.DrawArc(p, X(13), Y(11), 8 * u, 9 * u, 180, 270); g.DrawArc(p, X(7), Y(13), 8 * u, 7 * u, 90, 180); break;   /* a sun behind a cloud (1.1.6 Outlook) */
                    case "world": g.DrawEllipse(p, X(3), Y(3), 18 * u, 18 * u); g.DrawEllipse(p, X(8), Y(3), 8 * u, 18 * u); g.DrawLine(p, X(3), Y(12), X(21), Y(12)); break;   /* My Internet (5 Dec): a globe - an outline, one meridian, the equator */
                    case "time": g.DrawEllipse(p, X(4), Y(4), 16 * u, 16 * u); g.DrawLines(p, new[] { new PointF(X(12), Y(8)), new PointF(X(12), Y(12)), new PointF(X(15), Y(14)) }); break;
                    case "learn": g.DrawLines(p, new[] { new PointF(X(2), Y(9)), new PointF(X(12), Y(5)), new PointF(X(22), Y(9)), new PointF(X(12), Y(13)), new PointF(X(2), Y(9)) }); g.DrawArc(p, X(6), Y(8), 12 * u, 10 * u, 0, 180); break;
                    case "more": for (int i = 0; i < 3; i++) g.FillEllipse(b, X(5 + i * 6), Y(10.5f), 3 * u, 3 * u); break;
                    case "search": g.DrawEllipse(p, X(4), Y(4), 12 * u, 12 * u); g.DrawLine(p, X(14.5f), Y(14.5f), X(20), Y(20)); break;
                    case "back": g.DrawLine(p, X(5), Y(12), X(19), Y(12)); g.DrawLines(p, new[] { new PointF(X(11), Y(6)), new PointF(X(5), Y(12)), new PointF(X(11), Y(18)) }); break;
                    case "go": g.DrawLine(p, X(5), Y(12), X(19), Y(12)); g.DrawLines(p, new[] { new PointF(X(13), Y(6)), new PointF(X(19), Y(12)), new PointF(X(13), Y(18)) }); break;
                    case "wifi": g.DrawArc(p, X(3), Y(6), 18 * u, 18 * u, 225, 90); g.DrawArc(p, X(6.5f), Y(9.5f), 11 * u, 11 * u, 225, 90); g.FillEllipse(b, X(10.5f), Y(16), 3 * u, 3 * u); break;
                    case "wifioff": g.DrawArc(p, X(3), Y(6), 18 * u, 18 * u, 225, 90); g.FillEllipse(b, X(10.5f), Y(16), 3 * u, 3 * u); g.DrawLine(p, X(4), Y(4), X(20), Y(20)); break;
                    case "shield": g.DrawLines(p, new[] { new PointF(X(12), Y(3)), new PointF(X(20), Y(6)), new PointF(X(19), Y(13)), new PointF(X(12), Y(21)), new PointF(X(5), Y(13)), new PointF(X(4), Y(6)), new PointF(X(12), Y(3)) }); g.DrawLines(p, new[] { new PointF(X(8.5f), Y(12)), new PointF(X(11), Y(14.5f)), new PointF(X(15.5f), Y(9.5f)) }); break;
                    case "story": g.DrawEllipse(p, X(3), Y(15), 5 * u, 5 * u); g.DrawEllipse(p, X(16), Y(4), 5 * u, 5 * u); g.DrawBezier(p, X(7), Y(16), X(12), Y(12), X(10), Y(9), X(16), Y(7.5f)); break;
                    case "dest": g.DrawEllipse(p, X(4), Y(4), 16 * u, 16 * u); g.DrawEllipse(p, X(9), Y(9), 6 * u, 6 * u); g.FillEllipse(b, X(11), Y(11), 2 * u, 2 * u); break;
                    case "calc": g.DrawRectangle(p, X(5), Y(3), 14 * u, 18 * u); g.DrawLine(p, X(8), Y(7), X(16), Y(7)); for (int i = 0; i < 3; i++) for (int j = 0; j < 2; j++) g.FillEllipse(b, X(8 + j * 6), Y(11 + i * 3.5f), 2 * u, 2 * u); break;
                    case "report": g.DrawLines(p, new[] { new PointF(X(14), Y(3)), new PointF(X(6), Y(3)), new PointF(X(6), Y(21)), new PointF(X(18), Y(21)), new PointF(X(18), Y(7)), new PointF(X(14), Y(3)) }); g.DrawLine(p, X(9), Y(12), X(15), Y(12)); g.DrawLine(p, X(9), Y(16), X(15), Y(16)); break;
                    case "speed": g.DrawArc(p, X(3), Y(5), 18 * u, 18 * u, 180, 180); g.DrawLine(p, X(12), Y(14), X(17), Y(9)); break;
                    case "route": g.FillEllipse(b, X(4), Y(16), 4 * u, 4 * u); g.FillEllipse(b, X(16), Y(4), 4 * u, 4 * u); g.DrawLines(p, new[] { new PointF(X(6), Y(16)), new PointF(X(6), Y(11)), new PointF(X(18), Y(11)), new PointF(X(18), Y(8)) }); break;
                    case "link":
                        {
                            // two chain links at 45 degrees - the phone link button (16 Nov)
                            var st = g.Save(); g.TranslateTransform(X(12), Y(12)); g.RotateTransform(-45);
                            foreach (float ox in new[] { -10.5f, -1.5f })
                                using (var cp = new System.Drawing.Drawing2D.GraphicsPath())
                                {
                                    float cx0 = ox * u, cy0 = -3.5f * u, cw = 12 * u, chh = 7 * u, d = 7 * u;
                                    cp.AddArc(cx0, cy0, d, d, 90, 180); cp.AddArc(cx0 + cw - d, cy0, d, d, 270, 180); cp.CloseFigure(); g.DrawPath(p, cp);
                                }
                            g.Restore(st); break;
                        }
                    case "lock": g.DrawRectangle(p, X(5), Y(11), 14 * u, 10 * u); g.DrawArc(p, X(8), Y(4), 8 * u, 10 * u, 180, 180); break;
                    case "key": g.DrawEllipse(p, X(3), Y(9), 7 * u, 7 * u); g.DrawLine(p, X(10), Y(12.5f), X(21), Y(12.5f)); g.DrawLine(p, X(18), Y(12.5f), X(18), Y(16)); break;
                    case "devices": g.DrawRectangle(p, X(3), Y(5), 13 * u, 9 * u); g.DrawLine(p, X(7), Y(18), X(12), Y(18)); g.DrawRectangle(p, X(17), Y(9), 4 * u, 10 * u); break;
                    case "join": g.DrawLines(p, new[] { new PointF(X(4), Y(12)), new PointF(X(9), Y(12)) }); g.DrawRectangle(p, X(9), Y(8), 6 * u, 8 * u); g.DrawLine(p, X(15), Y(12), X(20), Y(12)); break;
                    case "windows": g.DrawRectangle(p, X(4), Y(4), 7 * u, 7 * u); g.DrawRectangle(p, X(13), Y(4), 7 * u, 7 * u); g.DrawRectangle(p, X(4), Y(13), 7 * u, 7 * u); g.DrawRectangle(p, X(13), Y(13), 7 * u, 7 * u); break;
                    case "traffic": g.DrawLine(p, X(4), Y(8), X(18), Y(8)); g.DrawLines(p, new[] { new PointF(X(15), Y(5)), new PointF(X(18), Y(8)), new PointF(X(15), Y(11)) }); g.DrawLine(p, X(20), Y(16), X(6), Y(16)); g.DrawLines(p, new[] { new PointF(X(9), Y(13)), new PointF(X(6), Y(16)), new PointF(X(9), Y(19)) }); break;
                    case "cpu": g.DrawRectangle(p, X(6), Y(6), 12 * u, 12 * u); for (int i = 0; i < 3; i++) { float v = 9 + i * 3; g.DrawLine(p, X(v), Y(3), X(v), Y(6)); g.DrawLine(p, X(v), Y(18), X(v), Y(21)); } break;
                    case "ai": g.DrawRectangle(p, X(5), Y(5), 14 * u, 14 * u); for (int i = 0; i < 2; i++) { float v = 10 + i * 4; g.DrawLine(p, X(v), Y(2), X(v), Y(5)); g.DrawLine(p, X(v), Y(19), X(v), Y(22)); g.DrawLine(p, X(2), Y(v), X(5), Y(v)); g.DrawLine(p, X(19), Y(v), X(22), Y(v)); }
                        g.FillPolygon(b, new[] { new PointF(X(12), Y(8)), new PointF(X(13), Y(11)), new PointF(X(16), Y(12)), new PointF(X(13), Y(13)), new PointF(X(12), Y(16)), new PointF(X(11), Y(13)), new PointF(X(8), Y(12)), new PointF(X(11), Y(11)) }); break;   /* 21 Dec: a chip with a spark - AI & Agents */
                    case "question": g.DrawArc(p, X(8), Y(4), 8 * u, 8 * u, 180, 270); g.DrawLine(p, X(12), Y(12), X(12), Y(15)); g.FillEllipse(b, X(11), Y(18), 2 * u, 2 * u); break;
                    case "phone": g.DrawBezier(p, X(6), Y(4), X(3), Y(12), X(12), Y(21), X(20), Y(18)); g.DrawLine(p, X(6), Y(4), X(9), Y(8)); g.DrawLine(p, X(20), Y(18), X(16), Y(15)); break;
                    case "app": g.DrawRectangle(p, X(3), Y(5), 18 * u, 14 * u); g.DrawLine(p, X(3), Y(9), X(21), Y(9)); break;
                    case "disk": g.DrawRectangle(p, X(3), Y(7), 18 * u, 10 * u); g.DrawLine(p, X(3), Y(12.5f), X(21), Y(12.5f)); g.FillEllipse(b, X(16.2f), Y(13.8f), 2.2f * u, 2.2f * u); break;   /* a drive (My storage) */
                    case "pin": g.DrawEllipse(p, X(8), Y(3), 8 * u, 8 * u); g.DrawLine(p, X(12), Y(11), X(12), Y(21)); break;
                    case "plus": g.DrawLine(p, X(12), Y(5), X(12), Y(19)); g.DrawLine(p, X(5), Y(12), X(19), Y(12)); break;
                    case "check": g.DrawLines(p, new[] { new PointF(X(5), Y(12.5f)), new PointF(X(10), Y(17)), new PointF(X(19), Y(7)) }); break;
                    case "star": g.DrawPolygon(p, new[] { new PointF(X(12), Y(3)), new PointF(X(14.6f), Y(9)), new PointF(X(21), Y(9.5f)), new PointF(X(16), Y(13.7f)), new PointF(X(17.6f), Y(20)), new PointF(X(12), Y(16.6f)), new PointF(X(6.4f), Y(20)), new PointF(X(8), Y(13.7f)), new PointF(X(3), Y(9.5f)), new PointF(X(9.4f), Y(9)) }); break;
                    case "mood": g.DrawEllipse(p, X(3), Y(3), 18 * u, 18 * u); g.FillEllipse(b, X(8), Y(8.5f), 2.2f * u, 2.2f * u); g.FillEllipse(b, X(13.8f), Y(8.5f), 2.2f * u, 2.2f * u); g.DrawArc(p, X(7.5f), Y(9), 9 * u, 8 * u, 20, 140); break;
                    case "settings":
                        {
                            // a gear: a ring with eight square teeth and a hole - reads as a gear, not a star
                            using (var tp = new Pen(c, 2.6f * u) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
                                for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(tp, X(12 + (float)Math.Cos(a) * 7.4f), Y(12 + (float)Math.Sin(a) * 7.4f), X(12 + (float)Math.Cos(a) * 10f), Y(12 + (float)Math.Sin(a) * 10f)); }
                            g.DrawEllipse(p, X(5), Y(5), 14 * u, 14 * u); g.DrawEllipse(p, X(9.25f), Y(9.25f), 5.5f * u, 5.5f * u);
                        }
                        break;
                    case "layout": g.DrawRectangle(p, X(3), Y(4), 18 * u, 16 * u); g.DrawLine(p, X(9), Y(4), X(9), Y(20)); break;
                    default: g.FillEllipse(b, X(9), Y(9), 6 * u, 6 * u); break;
                }
            }
            g.SmoothingMode = sm;
        }
    }
}
