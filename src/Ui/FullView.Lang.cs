using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== the language picker (Adeeb, 21 Nov): a button beside VIEW that
    // shows the language in its own name, and a card under it - one tile per language: "Welcome" in its own script, its own
    // colours and pattern, how much is translated, a preview of real app words while the mouse is on it. A pick switches at once;
    // what was built before the switch catches up at a restart, so a Restart button shows in the top bar until then.
    sealed partial class FullView
    {
        LangButton langBtn; PillButton restartBtn; bool restartShown; DB langSheet; LangFilter langFilter; string langHover, langDebug; int langKey = -1; bool langArrow;
        static string runLang;
        static readonly Dictionary<string, Bitmap> langArt = new Dictionary<string, Bitmap>();   /* the tile patterns, drawn once   // the language this run started in: a different one now = a restart finishes the switch */

        // per language: greeting, English name, two colours, the pattern on its tile
        static readonly Dictionary<string, string[]> LangLook = new Dictionary<string, string[]>
        {
            { "en", new[] { "Welcome", "The original", "#1F6FEB", "#16C2A3", "rings" } },
            { "fr", new[] { "Bienvenue", "French (Canada)", "#4F46E5", "#A855F7", "dots" } },
            { "es", new[] { "Bienvenido", "Spanish", "#F59E0B", "#EF4444", "waves" } },
            { "ar", new[] { "أهلاً وسهلاً", "Arabic", "#059669", "#14B8A6", "arches" } },
            { "bn", new[] { "স্বাগতম", "Bangla", "#E11D48", "#16A34A", "petals" } },
            { "zh", new[] { "欢迎", "Chinese (Simplified)", "#D97706", "#DC2626", "waves" } },
        };
        static readonly string[] PreviewWords = { "Settings", "Details", "Speed", "Back to corner" };
        static string[] LookOfLang(string code) { string[] l; return LangLook.TryGetValue(code, out l) ? l : new[] { code, code, "#1F6FEB", "#16C2A3", "rings" }; }
        static Color Hex(string h, int alpha) { var c = ColorTranslator.FromHtml(h); return Color.FromArgb(alpha, c); }

        // a font that has the script: Inter (the app's own) has no Bangla or Arabic letters, and a font from the exe gets no fallback
        static readonly Dictionary<string, Font> langFonts = new Dictionary<string, Font>();
        internal static Font LangFont(string code, float px, bool bold)
        {
            string key = code + "|" + px.ToString("0.#", CultureInfo.InvariantCulture) + "|" + bold;
            Font f; if (langFonts.TryGetValue(key, out f)) return f;
            string fam = code == "bn" ? Draw.Fam("Nirmala UI", "Vrinda", "Segoe UI") : code == "zh" ? Draw.ChineseFontFamily : code == "ar" ? Draw.Fam("Segoe UI", "Tahoma") : Draw.Fam("Segoe UI Variable Display", "Segoe UI");
            f = new Font(fam, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            if (langFonts.Count > 60) { foreach (var o in langFonts.Values) o.Dispose(); langFonts.Clear(); }
            langFonts[key] = f; return f;
        }
        static string NativeName(string code) { var l = L.Languages.FirstOrDefault(x => x[0] == code); return l != null ? l[1] : code; }

        void MakeLangButton()
        {
            if (runLang == null) runLang = L.Code;
            langBtn = new LangButton(); SyncLangBtn();
            langBtn.Click += delegate { LangMenu(); };
            restartBtn = new PillButton("Restart", PillButton.K.Quiet)   /* short: a long label pushed the search box out of the top bar (seen on Adeeb's PC) */ { Visible = false, Accent = "mine" };
            restartBtn.Click += delegate { RestartApp(); };
            header.Controls.Add(langBtn); header.Controls.Add(restartBtn);
            langBtn.Resize += delegate { PlaceTop(); }; restartBtn.Resize += delegate { PlaceTop(); };
            SyncRestart();
        }
        void SyncLangBtn() { if (langBtn != null) langBtn.Set(L.Code, NativeName(L.Code)); }
        void SyncRestart()
        {
            if (restartBtn == null) return;
            bool need = runLang != null && L.Code != runLang;
            restartBtn.Text = "Restart";
            bool was = restartShown; restartShown = need; restartBtn.Visible = need; if (was != need || need) PlaceTop();   /* PlaceTop may hide it again when the line is full */   /* set every time: Visible reads false while the window opens */
        }
        // called by both pickers (the top button and Settings)
        internal void PickLanguage(string code)
        {
            if (!L.Languages.Any(l => l[0] == code)) return;
            var back = L.Reverse();   /* the old language's words, before it goes */
            var fontsBefore = Draw.FontsNow();
            Cfg.Lang = code; Cfg.Save(); L.Use(Cfg.Lang);
            ApplyLanguage(back, fontsBefore);
        }
        // the open window takes up the language now in L: its type, captions, title and side (review 5 Dec: one way for the
        // picker and a settings import - the import left the sidebar on the wrong side and the captions unchanged)
        internal void ApplyLanguage(Dictionary<string, string> back, Font[] fontsBefore)
        {
            Draw.UseLanguageFonts();   /* the type for the new language at once, not at the next tick */
            SwapFonts(fontsBefore);
            Relabel(this, back); foreach (var l in subBtns.Values) foreach (var b in l) Relabel(b, back);   /* the section tabs kept off-screen too */
            Text = WindowTitle();
            if (sideNav != null) sideNav.Dock = L.IsRtl ? DockStyle.Right : DockStyle.Left;   /* design 4 */
            // review 5 Dec (tester): windows open beside this one (the traffic explorer, the stream overlay) take the type and side too
            foreach (Form f in Application.OpenForms.Cast<Form>().Where(f => f != this && !f.IsDisposed).ToList())
            {
                Draw.SwapFonts(f, fontsBefore);
                if (f is MyNetExplorer) { f.RightToLeft = L.IsRtl ? RightToLeft.Yes : RightToLeft.No; f.RightToLeftLayout = L.IsRtl; }
                f.Invalidate(true);
            }
            ApplyMode(); SyncPointsBtn(); SyncViewBtn(); SyncLangBtn(); SyncRestart(); PlaceTop(); Invalidate(true);
        }
        // review 5 Dec (tester): buttons keep the font they were made with - a chip made while Bangla was on stayed in Nirmala
        // back in English. Every control (and the section tabs kept off-screen) moves from the old set to the same role in the new
        internal void SwapFonts(Font[] before)
        {
            Draw.SwapFonts(this, before);
            foreach (var l in subBtns.Values) foreach (var b in l) Draw.SwapFonts(b, before);
        }
        // the title bar: the name stays, the tagline is in your language (2 Dec: it stayed English in every language)
        internal static string WindowTitle() { return "AdeeboMeter - " + L.T(Program.Tagline); }
        // every caption that was a translation goes to the new language now - buttons made while another language was on
        // (My PC's buttons, Back to corner) kept it until a restart, and going back to the language it started in offered none
        sealed class RelabelKey { public string En = "", Shown = ""; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, RelabelKey> relabelKeys = new System.Runtime.CompilerServices.ConditionalWeakTable<Control, RelabelKey>();
        internal static void Relabel(Control c, Dictionary<string, string> back)
        {
            // review 5 Dec (tester): from English there's no table to go back through (back is empty) - the caption itself is the
            // English key; before, English -> French left "Back to corner" and the tabs in English
            // 22 Dec (R119 Mika): two English texts can share one translation ("Ask", "ask") - the English a caption had is kept with it
            string en = c.Text, kept; RelabelKey rk; relabelKeys.TryGetValue(c, out rk); kept = rk != null && rk.Shown == c.Text ? rk.En : null;
            if (!string.IsNullOrEmpty(en) && !(c is TextBoxBase) && (kept != null ? (en = kept) != "" : back.Count == 0 || back.TryGetValue(c.Text, out en)))
            { c.Text = L.T(en); if (rk == null) { rk = new RelabelKey(); relabelKeys.Add(c, rk); } rk.En = en; rk.Shown = c.Text; }
            foreach (Control k in c.Controls) Relabel(k, back);
        }

        // ---------- start again: a new copy waits for this one to let go, then opens this window
        void RestartApp()
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--restart") { UseShellExecute = false })) { }
                using (var q = EventWaitHandle.OpenExisting(Single.QuitName)) q.Set();   /* the same polite "please leave" an update uses */
                Program.Log("restart asked (language " + L.Code + ")");
            }
            catch (Exception e)
            {
                if (!(e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is WaitHandleCannotBeOpenedException || e is UnauthorizedAccessException)) throw;
                Program.Log("restart: " + e.Message); Toast(L.T("Couldn't restart - close AdeeboMeter from the tray icon and open it again"));
            }
        }

        // ---------- the card under the button
        void LangMenu()
        {
            if (langSheet != null && langSheet.Visible) { HideLangSheet(); return; }
            HideTopMenu(); if (viewSheet != null && viewSheet.Visible && switchingTo == null) HideViewSheet();
            if (langSheet == null)
            {
                langSheet = new DB { Name = "langSheet", BackColor = Theme.Bg, Visible = false, TabStop = true };
                langSheet.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintLangSheet(e.Graphics); }; Wire(langSheet);
                /* hunters11 core R-2: one cursor on screen - after an arrow key the keyboard outline sits on the arrow's tile,
                   after Tab the highlight follows the outline */
                var tabMark = langSheet.Mark;
                if (tabMark != null) langSheet.Mark = delegate
                {
                    RectangleF tr;
                    if (langArrow && langHover != null && langTiles.TryGetValue(langHover, out tr)) return tr;
                    var m = tabMark();
                    if (!langArrow) foreach (var kv in langTiles) if (kv.Value.IntersectsWith(m)) { if (langHover != kv.Key) { langHover = kv.Key; langSheet.Invalidate(); } break; }
                    return m;
                };
                langSheet.MouseMove += delegate(object s, MouseEventArgs e) { string h = TileAt(e.Location); if (h != langHover) { langHover = h; langSheet.Invalidate(); } };
                langSheet.MouseLeave += delegate { if (langHover != null) { langHover = null; langSheet.Invalidate(); } };
                langSheet.PreviewKeyDown += delegate(object s, PreviewKeyDownEventArgs e) { if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) e.IsInputKey = true; if (e.KeyCode == Keys.Tab) langArrow = false; };
                langSheet.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    int n = L.Languages.Length; if (langKey < 0) langKey = Math.Max(0, Array.FindIndex(L.Languages, l => l[0] == L.Code));
                    bool rtl = L.IsRtl;
                    int cols = LangCols(langSheet.Width);   /* R2-213: Up / Down move a row, Left / Right a tile */
                    if (e.KeyCode == Keys.Down) { if (langKey + cols < n) langKey += cols; }
                    else if (e.KeyCode == Keys.Up) { if (langKey - cols >= 0) langKey -= cols; }
                    else if (e.KeyCode == Keys.Right) { langKey = (langKey + 1) % n;   /* review 1.1.6 U2 #7: the grid isn't mirrored, so neither are the arrows */ }
                    else if (e.KeyCode == Keys.Left) { langKey = (langKey + n - 1) % n; }
                    else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
                    {
                        // hunters10 M-2: one cursor - Enter and Space both pick whichever was moved last, the arrow tile or the Tab mark
                        string c = L.Languages[langKey][0];
                        if (!langArrow && langSheet.Mark != null) { var m = langSheet.Mark(); foreach (var kv in langTiles) if (kv.Value.IntersectsWith(m)) { c = kv.Key; break; } }
                        HideLangSheet(); PickLanguage(c); e.Handled = true; e.SuppressKeyPress = true; return;
                    }
                    else if (e.KeyCode == Keys.Escape) { HideLangSheet(); e.Handled = true; return; }
                    else return;
                    langArrow = true; langHover = L.Languages[langKey][0]; e.Handled = true; langSheet.Invalidate();
                };
                Controls.Add(langSheet);
                Deactivate += delegate { HideLangSheet(); };
                Resize += delegate { if (langSheet.Visible) PlaceLangSheet(); };
            }
            langHover = null; langKey = -1; langArrow = false; SetTipKey(null);
            langSheet.BackColor = Theme.Bg; PlaceLangSheet();
            langSheet.Visible = true; langSheet.BringToFront(); langSheet.Focus(); langSheet.Invalidate();
            langBtn.Selected = true;
            if (langFilter == null) langFilter = new LangFilter(this);
            Application.AddMessageFilter(langFilter);
        }
        void HideLangSheet()
        {
            if (langSheet == null || !langSheet.Visible) return;
            langSheet.Visible = false; langBtn.Selected = false; langHover = null;
            if (langFilter != null) Application.RemoveMessageFilter(langFilter);
        }
        int langColsMin;   /* R2-096: on a short window, more columns so every tile fits (no row is cut off) */
        int LangCols(float w) { int n = L.Languages.Length; int c = w >= 860 * S ? n : w >= 520 * S ? 3 : 2; return Math.Min(n, Math.Max(c, langColsMin)); }
        void PlaceLangSheet()
        {
            int n = L.Languages.Length; int w = Math.Min(Sc(1010), ClientSize.Width - Sc(24));
            var at0 = PointToClient(langBtn.Parent.PointToScreen(new Point(langBtn.Left + langBtn.Width / 2, langBtn.Bottom))); int room = ClientSize.Height - at0.Y - Sc(10);
            Func<int, int> hOf = rws => (int)((22 + 12 + 34 + 16) * S + rws * (236 * S) + (rws - 1) * 14 * S + (18 + 52 + 12 + 26 + 18) * S + (FontChoiceShown() ? 50 * S : 0));
            langColsMin = 0; int cols = LangCols(w), rows = (n + cols - 1) / cols;
            while (hOf(rows) > room && cols < n) { cols++; rows = (n + cols - 1) / cols; langColsMin = cols; }
            int h = hOf(rows);
            var at = PointToClient(langBtn.Parent.PointToScreen(new Point(langBtn.Left + langBtn.Width / 2, langBtn.Bottom)));
            int x = Math.Max(Sc(12), Math.Min(at.X - Sc(190), ClientSize.Width - w - Sc(12)));
            langSheet.Bounds = new Rectangle(x, at.Y + Sc(2), w, Math.Min(h, ClientSize.Height - at.Y - Sc(8)));
        }
        // the tile under a point (its id), from the same geometry the paint uses
        readonly Dictionary<string, RectangleF> langTiles = new Dictionary<string, RectangleF>();
        string TileAt(Point p) { foreach (var kv in langTiles) if (kv.Value.Contains(p)) return kv.Key; return null; }

        sealed class LangFilter : IMessageFilter
        {
            readonly FullView v; public LangFilter(FullView v) { this.v = v; }
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x201 && m.Msg != 0x204 && m.Msg != 0xA1) return false;
                try
                {
                    if (v.IsDisposed || v.langSheet == null || !v.langSheet.Visible) return false;
                    var p = Control.MousePosition;
                    if (v.langSheet.RectangleToScreen(v.langSheet.ClientRectangle).Contains(p) || v.langBtn.RectangleToScreen(v.langBtn.ClientRectangle).Contains(p)) return false;
                    v.BeginInvoke((Action)v.HideLangSheet);
                }
                catch (InvalidOperationException) { }
                return false;
            }
        }

        void PaintLangSheet(Graphics g)
        {
            Begin(langSheet); langTiles.Clear(); string hov = langHover ?? langDebug;
            float W = langSheet.ClientSize.Width, H = langSheet.ClientSize.Height;
            // the pointer up to the button, then the card
            var bc = langSheet.PointToClient(langBtn.Parent.PointToScreen(new Point(langBtn.Left + langBtn.Width / 2, 0)));
            var card = new RectangleF(1, 10 * S, W - 3, H - 10 * S - 2);
            Theme.Fill(g, card, 20 * S, Theme.Card); Theme.Stroke(g, card, 20 * S, Theme.Line, 1);
            float px = Math.Max(30 * S, Math.Min(W - 30 * S, bc.X));
            var tri = new[] { new PointF(px - 9 * S, card.Y + 1), new PointF(px, card.Y - 9 * S), new PointF(px + 9 * S, card.Y + 1) };
            using (var b = new SolidBrush(Theme.Card)) g.FillPolygon(b, tri);
            using (var p = new Pen(Theme.Line, 1)) { g.DrawLine(p, tri[0], tri[1]); g.DrawLine(p, tri[1], tri[2]); }
            float x = 24 * S, y = card.Y + 20 * S, w = W - 48 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            {
                string title = L.T("Pick your language"); g.DrawString(title, Draw.fTitle, ink, x, y);
                float tw = g.MeasureString(title, Draw.fTitle).Width;
                string note = L.T("AdeeboMeter switches right away. A restart finishes the last few screens.");
                if (tw + g.MeasureString(note, Draw.fBody).Width + 20 * S < w) g.DrawString(note, Draw.fBody, sub, x + tw + 12 * S, y + 8 * S);
                y += 34 * S + 16 * S;
                int n = L.Languages.Length, cols = LangCols(W); float gap = 14 * S, tw2 = (w - (cols - 1) * gap) / cols, th = 236 * S;
                for (int i = 0; i < n; i++)
                {
                    string code = L.Languages[i][0];
                    var r = new RectangleF(x + (i % cols) * (tw2 + gap), y + (i / cols) * (th + gap), tw2, th);
                    langTiles[code] = r;
                    PaintLangTile(g, code, r, code == L.Code, code == hov);
                    string c = code; Act(langSheet, r, delegate { HideLangSheet(); PickLanguage(c); });
                }
                y += ((n + cols - 1) / cols) * (th + gap) + 4 * S;
                // the preview strip: real words from the app in the language under the mouse
                var pr = new RectangleF(x, y, w, 52 * S);
                string pv = hov ?? L.Code; var look = LookOfLang(pv);
                using (var lg = new LinearGradientBrush(pr, Hex(look[2], Theme.Dark ? 40 : 22), Hex(look[3], Theme.Dark ? 40 : 22), 0f)) using (var path = Theme.Round(pr, 14 * S)) g.FillPath(lg, path);
                float cx = pr.X + 18 * S;
                string k = hov != null && hov != L.Code ? Kit.Sent("PREVIEW OF") + " " + NativeName(pv) : Kit.Sent("POINT AT A LANGUAGE TO PREVIEW IT");
                var kf = LangFont(L.Code == "bn" || pv == "bn" ? "bn" : L.Code == "zh" || pv == "zh" ? "zh" : L.Code == "ar" || pv == "ar" ? "ar" : "en", 10.5f * S, true);   /* 28 Nov: Chinese too - Segoe UI has no CJK, GDI+ would draw boxes */
                using (var kb = new SolidBrush(Kit.Mix(Hex(look[2], 255), Theme.Ink, Theme.Dark ? 0.35f : 0.1f))) { var ks = g.MeasureString(k, kf); g.DrawString(k, kf, kb, cx, pr.Y + (pr.Height - ks.Height) / 2); cx += ks.Width + 14 * S; }
                if (hov != null && hov != L.Code)
                {
                    var cf = LangFont(pv, 13 * S, false);
                    using (var rtl = new StringFormat(pv == "ar" ? StringFormatFlags.DirectionRightToLeft : 0))
                        foreach (var word in PreviewWords)
                        {
                            string t = L.In(pv, word); var ts = g.MeasureString(t, cf);
                            var chip = new RectangleF(cx, pr.Y + (pr.Height - 30 * S) / 2, ts.Width + 26 * S, 30 * S);
                            if (chip.Right > pr.Right - 12 * S) break;
                            Theme.Fill(g, chip, 15 * S, Theme.Card); Theme.Stroke(g, chip, 15 * S, Theme.Line, 1);
                            g.DrawString(t, cf, ink, new RectangleF(chip.X + 13 * S, chip.Y + (chip.Height - ts.Height) / 2, ts.Width + 2, ts.Height), rtl);
                            cx = chip.Right + 8 * S;
                        }
                }
                string right = L.T("Nothing changes until you click a card."); var rs = g.MeasureString(right, Draw.fSmall);
                if (cx + rs.Width + 24 * S < pr.Right) g.DrawString(right, Draw.fSmall, sub, pr.Right - rs.Width - 18 * S, pr.Y + (pr.Height - rs.Height) / 2);
                y = pr.Bottom + 12 * S;
                if (FontChoiceShown()) y = PaintFontChoice(langSheet, g, x, y, w, HideLangSheet) + 10 * S;   /* 19 Dec (Adeeb): the type is picked where the language is */
                g.DrawString(L.T("Arrow keys move, Enter picks, Esc closes") + "   ·   " + L.T("Arabic text reads right to left.")   /* release check 24 Nov: the window itself doesn't mirror, so it no longer says it does */, Draw.fSmall, muted, new RectangleF(x, y, w, 22 * S));
            }
        }

        // 19 Dec (Adeeb: "not everyone likes our font"): Settings > Text as three chips, each written in its own type - on the
        // language card and the welcome. Bangla, Arabic and Chinese always use Windows' fonts, so there the chips don't show.
        internal static readonly string[][] FontChoices = { new[] { "brand", "AdeeboMeter" }, new[] { "windows", "Windows" }, new[] { "reading", "Easy to read" } };
        static bool FontChoiceShown() { return !L.IsRtl && L.Code != "bn" && L.Code != "zh"; }
        float PaintFontChoice(Control on, Graphics g, float x, float y, float w, Action before)
        {
            using (var sub = new SolidBrush(Theme.Sub)) using (var ink = new SolidBrush(Theme.Ink))
            {
                string lab = L.T("Text"); var ls = g.MeasureString(lab, Draw.fBodyB); g.DrawString(lab, Draw.fBodyB, sub, x, y + (36 * S - ls.Height) / 2);
                float cx = x + ls.Width + 14 * S;
                foreach (var fc in FontChoices)
                {
                    bool cur = Cfg.TextFont == fc[0];
                    using (var f = Draw.FaceFont(fc[0], 15 * S))
                    {
                        string t = "Aa  " + L.T(fc[1]); var ts = g.MeasureString(t, f);
                        var r = new RectangleF(cx, y, ts.Width + 28 * S + (cur ? 20 * S : 0), 36 * S);
                        if (r.Right > x + w) break;
                        Theme.Fill(g, r, 18 * S, cur ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, r, 18 * S, cur ? Theme.Blue : Theme.Line, cur ? 1.5f * S : 1);
                        g.DrawString(t, f, ink, r.X + 14 * S, r.Y + (r.Height - ts.Height) / 2);
                        if (cur) Kit.Icon(g, "check", new RectangleF(r.Right - 28 * S, r.Y + 10 * S, 16 * S, 16 * S), Theme.Blue);
                        string id = fc[0]; if (!cur) Act(on, r, delegate { if (before != null) before(); SetTextFont(id); }, L.T(fc[1]));
                        cx = r.Right + 8 * S;
                    }
                }
            }
            return y + 36 * S;
        }
        void PaintLangTile(Graphics g, string code, RectangleF r, bool cur, bool hot)
        {
            var look = LookOfLang(code); Color a = Hex(look[2], 255), b = Hex(look[3], 255); bool rtl = code == "ar";
            if (hot && !cur) { r.Offset(0, -3 * S); for (int i = 1; i <= 4; i++) Theme.Fill(g, new RectangleF(r.X - i * S + 2 * S, r.Y + i * 2 * S, r.Width + 2 * i * S - 4 * S, r.Height), 16 * S + i * S, Color.FromArgb(Theme.Dark ? 22 : 10, 20, 30, 60)); }
            Theme.Fill(g, r, 16 * S, Theme.Card);
            // 24 Nov (Adeeb: "like the website's calm one"): plain tiles - no pattern, no gradient; the chosen one has the blue edge and tick
            if (cur) Theme.Stroke(g, r, 16 * S, Theme.Blue, 2 * S);
            else Theme.Stroke(g, r, 16 * S, hot ? Kit.Mix(Theme.Blue, Theme.Card, 0.4f) : Theme.Line, hot ? 1.5f * S : 1);
            if (cur)   /* the tick */
            {
                var tk = new RectangleF(r.X + 14 * S, r.Y + 14 * S, 26 * S, 26 * S);
                using (var tb = new SolidBrush(Theme.Blue)) g.FillEllipse(tb, tk);
                using (var p = new Pen(Color.White, 2.2f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(p, new[] { new PointF(tk.X + 7.5f * S, tk.Y + 13.5f * S), new PointF(tk.X + 11.5f * S, tk.Y + 17.5f * S), new PointF(tk.X + 18.5f * S, tk.Y + 9 * S) });
            }
            float px = r.X + 16 * S, pw = r.Width - 32 * S, y = r.Y + 98 * S;
            using (var sf = new StringFormat(rtl ? StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap : StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                // "Welcome" in its own script, in its own two colours
                float gpx = (code == "bn" ? 28 : 27) * S; var gf = LangFont(code, gpx, true);
                while (gpx > 15 * S && g.MeasureString(look[0], gf).Width > pw) { gpx -= 1.5f * S; gf = LangFont(code, gpx, true); }   /* a narrow tile: the greeting shrinks, never cut */
                var gr = new RectangleF(px, y, pw, gf.GetHeight(g) + 4 * S);
                using (var gb = new SolidBrush(Theme.Ink)) g.DrawString(look[0], gf, gb, gr, sf);
                y = gr.Bottom + 6 * S;
                var nf = LangFont(code, 15 * S, true); using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(NativeName(code), nf, ib, new RectangleF(px, y, pw, nf.GetHeight(g) + 2), sf);
                y += nf.GetHeight(g) + 2 * S;
                using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T(look[1]), Draw.fSmall, mb, new RectangleF(px, y, pw, 18 * S), sf);
            }
            // how much is done
            int pct = code == "en" ? 100 : L.Coverage(code);
            float by = r.Bottom - 22 * S;
            using (var sb = new SolidBrush(Theme.Sub)) g.DrawString(code == "en" ? L.T("Complete") : pct >= 0 ? pct + "% " + L.T("translated") : L.T("Partly translated"), Draw.fSmall, sb, px, by - 20 * S);
            var track = new RectangleF(px, by, pw, 6 * S); Theme.Fill(g, track, 3 * S, Theme.Line);
            if (pct > 0) { var fill = new RectangleF(px, by, Math.Max(6 * S, pw * Math.Min(100, pct) / 100f), 6 * S); using (var lg = new SolidBrush(Theme.Blue)) using (var path = Theme.Round(fill, 3 * S)) g.FillPath(lg, path); }
            if (hot && langKey >= 0) Theme.Stroke(g, new RectangleF(r.X - 3 * S, r.Y - 3 * S, r.Width + 6 * S, r.Height + 6 * S), 19 * S, Theme.BlueDark, 2);   /* keyboard focus */
        }

    }

    // the top-bar button: a globe in a rainbow circle and the language's own name
    sealed class LangButton : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new PressAccess(this, () => OnClick(EventArgs.Empty)); }
        string code = "en", name = "English"; bool hot, sel, down;
        public bool Selected { get { return sel; } set { if (sel != value) { sel = value; Invalidate(); } } }
        public LangButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.ButtonDropDown;
        }
        public void Set(string c, string n)
        {
            code = c; name = n ?? c; AccessibleName = L.T("Language: ") + name;
            FullWidth = WidthFor(code, name); ShortWidth = WidthFor(code, ShortName(code));
            Width = sh ? ShortWidth : FullWidth; Height = (int)(36 * Draw.S);
            Invalidate();
        }
        // 2 Dec: on a full top line the button shows the language's code ("FR") instead of its name - never cut, never under the View
        bool sh; public int FullWidth, ShortWidth;
        public bool Short { get { return sh; } set { if (sh == value) return; sh = value; Width = sh ? ShortWidth : FullWidth; Invalidate(); } }
        internal static string ShortName(string c) { return (c ?? "").ToUpperInvariant(); }
        internal static int WidthFor(string c, string n) { return (int)(Draw.Measure(n, FullView.LangFont(c, 13f * Draw.S, true), 0).Width + 64 * Draw.S); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down) { OnClick(EventArgs.Empty); e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            float S = Draw.S;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            // 24 Nov (Adeeb: "it should be treated like the website's calm one"): the site bar's language button - a quiet outlined
            // button, a line globe, the name and a chevron; no gradient, no rainbow
            Kit.BarFrame(g, this, Theme.Card, hot, down, sel, false);
            var gr = new RectangleF(12 * S, (Height - 16 * S) / 2, 16 * S, 16 * S);
            using (var pen = new Pen(Theme.Ink, 1.5f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawEllipse(pen, gr); g.DrawEllipse(pen, gr.X + 4.5f * S, gr.Y, 7 * S, 16 * S);
                g.DrawLine(pen, gr.X + 0.5f * S, gr.Y + 8 * S, gr.Right - 0.5f * S, gr.Y + 8 * S);
            }
            var f = FullView.LangFont(code, 13f * S, true); string shown = sh ? ShortName(code) : name;
            var ts = g.MeasureString(shown, f);
            using (var nb = new SolidBrush(Theme.Ink)) g.DrawString(shown, f, nb, gr.Right + 8 * S, (Height - ts.Height) / 2);
            float cx = Width - 18 * S, cy = Height / 2f + (sel ? -1 : 1) * 1.5f * S, d = 4 * S;
            using (var pen = new Pen(Theme.Sub, 1.6f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, sel ? new[] { new PointF(cx - d, cy + d / 2), new PointF(cx, cy - d / 2), new PointF(cx + d, cy + d / 2) } : new[] { new PointF(cx - d, cy - d / 2), new PointF(cx, cy + d / 2), new PointF(cx + d, cy - d / 2) });
            if (Focused && ShowFocusCues) Theme.Stroke(g, new RectangleF(1.5f, 1.5f, Width - 4, Height - 4), 9 * S, Theme.BlueDark, 2);
        }
    }
}
