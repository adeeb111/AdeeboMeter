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
    sealed partial class FullView
    {
        // ---------- painting
        // ---- the logo's needle (16 Nov, Motion board): it sweeps when the window opens and settles where the connection is
        // (23 Nov: the 5-minute breath is gone).
        // ~1 s at 60 frames, then nothing redraws (2 Dec: 1.2 s cut to 1 s - Adeeb, after the motion review). Off with Windows' "Show animations" off, and while a game is being played.
        DateTime logoAt = DateTime.MinValue; int logoKind; System.Windows.Forms.Timer logoTimer;
        const double LogoMs = 1000;
        float LogoRest() { int lv = snap != null ? snap.Level : 3; return lv == 0 ? -42f : lv == 1 ? 0f : lv == 2 ? 44f : 36f; }
        void LogoAnim(int kind)
        {
            if (!Typing.On || GamePing.Me.Playing != null || header == null) return;
            logoKind = kind; logoAt = DateTime.UtcNow;
            if (logoTimer == null) { logoTimer = new System.Windows.Forms.Timer { Interval = 16 }; logoTimer.Tick += delegate { if (header != null && !header.IsDisposed) LogoRedraw(); if ((DateTime.UtcNow - logoAt).TotalMilliseconds > LogoMs + 50) logoTimer.Stop(); }; Disposed += delegate { logoTimer.Dispose(); }; }
            logoTimer.Start();
        }
        float LogoNeedle(out float[] glow)
        {
            glow = null; float rest = LogoRest(); double t = (DateTime.UtcNow - logoAt).TotalMilliseconds / LogoMs;
            if (t < 0 || t >= 1) return rest;
            // keyframes (time, angle) with a smooth step between them
            float[][] k = logoKind == 0 ? new[] { new[] { 0f, -80f }, new[] { .35f, 78f }, new[] { .6f, rest - 10 }, new[] { .8f, rest + 4 }, new[] { 1f, rest } }
                                        : new[] { new[] { 0f, rest }, new[] { .25f, rest - 46 }, new[] { .55f, rest + 12 }, new[] { .8f, rest - 4 }, new[] { 1f, rest } };
            if (logoKind == 1) { glow = new float[3]; for (int i = 0; i < 3; i++) { double c = .25 + .15 * i, dd = Math.Abs(t - c); glow[i] = (float)Math.Max(0, 1 - dd / .12); } }
            for (int i = 1; i < k.Length; i++) if (t <= k[i][0]) { double u = (t - k[i - 1][0]) / (k[i][0] - k[i - 1][0]); u = u * u * (3 - 2 * u); return (float)(k[i - 1][1] + (k[i][1] - k[i - 1][1]) * u); }
            return rest;
        }
        // the top line: logo and name, then the controls (PlaceTop); the buddy's face is painted in its slot by the gear
        // 25 Dec (the new look): with the side bar, the logo sits at its top and the top line starts with the page's name and the
        // verdict - three lines (header, status strip, tabs) were a third of the window before anything useful
        Panel headLine, tabLine;
        static bool SideLook { get { return Cfg.Layout == "sidebar"; } }
        DB SayHost { get { return SideLook ? header : pathPanel; } }
        void LogoRedraw() { if (SideLook && sideNav != null) sideNav.Invalidate(new Rectangle(0, 0, Sc(60), Sc(58))); else header.Invalidate(new Rectangle(0, 0, Sc(60), header.Height)); }
        string HeadTitle()
        {
            string id = NavOf(tab);
            if (tab == "settings") return L.T("Settings"); if (tab == "about") return L.T("About"); if (tab == "points") return L.T("Points"); if (tab == "phone") return L.T("Your phone");
            return id == "" ? "AdeeboMeter" : L.T(NavName(id));
        }
        // where the top line's own words end and its buttons may start
        int HeadEnd() { return SideLook ? Sc(20) + (int)Math.Ceiling(Draw.Measure(HeadTitle(), Draw.fHero, 0).Width) + Sc(16) : LogoEnd(); }
        void PaintHeader(Graphics g, Rectangle r)
        {
            Begin(header);
            if (!SideLook) { PaintBrand(g, Sc(18), r.Height / 2f); return; }
            string t = HeadTitle(); float th = Draw.fHero.GetHeight(g);
            using (var b = new SolidBrush(Theme.Ink)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (L.RunsRtl(t) ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter, Alignment = L.RunsRtl(t) ? StringAlignment.Far : StringAlignment.Near })
                g.DrawString(t, Draw.fHero, b, new RectangleF(Sc(18), (r.Height - th) / 2, HeadEnd() - Sc(26), th + 2), nf);
            float x = viewBtn.Right + 14 * S, right = headSearch.Visible ? headSearch.Left - Sc(14) : askBtn != null && askBtn.Visible ? askBtn.Left - Sc(14) : dotsBtn.Left - Sc(14);
            if (Online.On || right - x < 120 * S || tab == "overview" || tab == "toolbox" || snap.Shown != 1 && snap.Shown != 2)   /* 25 Dec: only a problem is said here, and not where the page itself says it */ { verdictRect = RectangleF.Empty; return; }   /* the strip under it says it then */
            if (PaintVerdict(g, header, x + 18 * S, r.Height / 2f, right) > x + 19 * S) Draw.LvDot(g, snap.Shown, x, r.Height / 2f - 5 * S, 10 * S, 10 * S);   /* no words, no dot on its own */
        }
        // the logo and the name: the side bar's top, or the top line in the Classic layout
        void PaintBrand(Graphics g, float x, float cy)
        {
            float[] glow; float needle = LogoNeedle(out glow);
            Theme.Logo(g, new RectangleF(x, cy - 15 * S, 30 * S, 30 * S), true, needle, glow); x += 40 * S;
            // the name in two colours (16 Nov): Adeebo in ink, Meter in the logo's blue
            using (var b = new SolidBrush(SideLook && !Theme.HighContrast ? Color.White : Theme.Ink)) using (var mb = new SolidBrush(SideLook && !Theme.HighContrast ? Aqua : Theme.Dark ? Theme.BlueDark : Theme.Blue))
            {
                var ts = g.MeasureString("AdeeboMeter", Draw.fBig); var tf = StringFormat.GenericTypographic;
                float aw = g.MeasureString("Adeebo", Draw.fBig, PointF.Empty, tf).Width;
                float ty = cy - ts.Height / 2, tx = x + (ts.Width - g.MeasureString("AdeeboMeter", Draw.fBig, PointF.Empty, tf).Width) / 2;
                g.DrawString("Adeebo", Draw.fBig, b, tx, ty, tf); g.DrawString("Meter", Draw.fBig, mb, tx + aw, ty, tf);   /* review 1.1.6 D1 #12: the product name is never translated */
            }
            // 23 Nov: the companion's face moved into the ⋯ menu - the top line keeps the logo and the controls
        }
        // the verdict, beside the path it explains: "Not connected to any network · ...   Investigate ›" - returns where it ends
        float PaintVerdict(Graphics g, Control on, float x, float cy, float right)
        {
            var vr = new RectangleF(x, cy - 22 * S, Math.Max(0, right - x), 44 * S); if (on == SayHost) verdictRect = vr;   /* the verdict's own strip: a new number redraws only this */
            // 25 Nov (Adeeb): one line, not two - the buddy's line when the buddy speaks (it carries the same fact in its voice),
            // the plain verdict when it doesn't (Serious, face only, quiet with no problem)
            // a problem keeps the plain verdict (as the widget's hover card does), and so does a page showing its own line
            string scoped = HeaderScoped(snap.Headline, snap.Level, snap.Waiting, snap.Path.Length > 0 ? snap.Path[0] : 3, CareLvCached());   /* QA-004 */
            string quip = snap.Level == 2 && !snap.Waiting || scoped != null || PageSpeaks() ? "" : Mood.Quip(snap); string head = scoped != null ? scoped : quip != "" ? Typing.Show("verdict", quip, on, vr) : (snap.Level == 0 && !snap.Waiting && !Voice.Serious ? Voice.Greet() + " " : "") + snap.Headline;   /* T38-2: no cheery greeting before "Checking..." */ string fullHead = quip != "" ? quip : head; quip = "";
            string link = L.T("Investigate") + "  ›"; float lw = snap.Level > 0 && snap.Flow != "" ? g.MeasureString(link, Draw.fBodyB).Width + 16 * S : 0;
            float room = Math.Max(0, right - x - lw); if (room < 60 * S) return x;
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var hf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (L.RunsRtl(head) ? StringFormatFlags.DirectionRightToLeft : 0) })   /* 2 Dec (Arabic test): an Arabic verdict read left to right put "rustc" among the wrong words */
            {
                float full = g.MeasureString(fullHead, Draw.fBodyB).Width + 2, hw = Math.Min(full, room);
                /* QA-002: the room is the whole line's while it types itself out - Investigate keeps its place, never against half a word */
                // the buddy's line must not be cut off (Adeeb, 14 Nov): when both don't fit on one line, the line goes under the verdict
                float qneed = quip == "" ? 0 : g.MeasureString("  ·  " + quip, Draw.fBody).Width + 2; bool stack = quip != "" && full + qneed > room;
                float hy = stack ? cy - 19 * S : cy - 10 * S;
                using (var hb = new SolidBrush(snap.Level == 0 || snap.Level == 3 ? Theme.Ink : Theme.LvText(snap.Level))) g.DrawString(head, Draw.fBodyB, hb, new RectangleF(x, hy, hw, 22 * S), hf);
                // 2 Dec (Windows test at 1000 px): a line cut to "…" keeps its whole text one hover away - the ? at its end opens it
                if (fullHead.Length > 0 && full > room) Hint(on, new RectangleF(x, hy, hw, 22 * S), "say:" + fullHead);
                float qx = x + hw;
                if (stack)
                {
                    using (var qb = new SolidBrush(Theme.Sub)) g.DrawString(Typing.Show("verdict", quip, on, vr), Draw.fSmall, qb, new RectangleF(x, cy + 2 * S, room + lw, 20 * S), sf);
                }
                else if (quip != "")
                {
                    string q = "  ·  " + Typing.Show("verdict", quip, on, vr); float qw = Math.Min(qneed, room - hw);
                    using (var qb = new SolidBrush(Theme.Sub)) g.DrawString(q, Draw.fBody, qb, new RectangleF(qx, cy - 10 * S, qw, 22 * S), sf);
                    qx += qw;
                }
                if (lw > 0)
                {
                    // a problem leads straight to the check that investigates it
                    var lr = new RectangleF(qx + 14 * S, hy, lw - 14 * S, 22 * S); string fl = snap.Flow;
                    using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(link, Draw.fBodyB, lb, lr.X, lr.Y);
                    ActNamed(on, lr, delegate { tab = "guide"; ShowTab(); StartGuide(fl, false); }, link);
                    qx = lr.Right;
                }
                return qx;
            }
        }

        void PaintFooter(Graphics g, Rectangle r)
        {
            using (var line = new Pen(Theme.Line)) g.DrawLine(line, 0, 0, r.Width, 0);
            float x = Sc(20), y = 7 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            {
                g.DrawString(L.T("AdeeboMeter itself"), Draw.fBodyB, ink, x, y - 1 * S); x += g.MeasureString(L.T("AdeeboMeter itself"), Draw.fBodyB).Width + 14 * S;
                if (selfMem == 0) SelfStats();
                // 28 Nov (Arabic): each piece drawn on its own, a translated one right to left - one mixed string came out as "54 MB 99 ميزانية من MB"
                var parts = new List<string> { selfCpu.ToString("0.0", CultureInfo.CurrentCulture) + "% CPU", (selfMem / 1048576.0).ToString("0", CultureInfo.CurrentCulture) + " MB" };   /* 2 Dec UX fix: the 99 MB budget is for the corner alone (AppCtx MemoryTick) - with this window open it's just a reading */
                if (live.Running && liveView != null) parts.Add("+ tshark " + string.Format(L.T("{0} MB (live capture on)"), liveView.TsharkMB));
                float px = x;
                using (var b = new SolidBrush(Theme.Sub))
                    foreach (var part in parts) px = FooterText(g, part, b, px, y) + 16 * S;
                // the right-hand line gives way to the numbers (Adeeb, 21 Nov: "0 MB of 99 MB budget is overlapping"):
                // the longest version that fits after them, shorter ones on narrow windows, nothing when even the version won't fit
                float left = px + 8 * S;
                // anything AdeeboMeter has waited on for 5 s or more: named here with its seconds, gone when it ends (1.1.6 test day)
                int more; var bz = Busy.Oldest(out more);
                if (bz != null)
                {
                    int secs = (int)(DateTime.UtcNow - bz.At).TotalSeconds; string spin = "⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏".Substring((int)(DateTime.UtcNow.Ticks / 1000000 % 10), 1);
                    /* 19 Dec PC review (Arabic): an Arabic note reads right to left, its "10 s" and "+1 more" kept one piece each (L.Iso) - it came out "s 10" */
                    bool nrtl = L.RunsRtl(bz.What);
                    string note = spin + "  " + bz.What + "  ·  " + L.Iso(secs + " s") + (more > 0 ? "  ·  " + L.Iso("+" + more + " more") : "");
                    using (var ab = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue))
                    using (var sf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (nrtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter, Alignment = nrtl ? StringAlignment.Near : StringAlignment.Far })   /* right to left, Near is the right edge */
                        g.DrawString(note, Draw.fSmall, ab, new RectangleF(left, y, Math.Max(1, r.Width - 20 * S - left), 20 * S), sf);
                    return;
                }
                // review CD-L4: the shortcut said once, where there's room - the phrase and the version drawn apart (28 Nov, Arabic)
                string esc = L.T("Esc takes you back to the corner"), ver = Program.Version;
                float vw = g.MeasureString(ver, Draw.fSmall).Width, ew = g.MeasureString(esc, Draw.fSmall).Width, gap = 16 * S, vx = r.Width - vw - 20 * S;
                if (!SideLook && vx - gap - ew >= left) FooterText(g, esc, muted, vx - gap - ew, y);
                if (vx >= left) g.DrawString(ver, Draw.fSmall, muted, vx, y);
            }
        }
        // one footer piece at (x, y): right to left when its text is Arabic; returns where it ends
        static float FooterText(Graphics g, string t, Brush b, float x, float y)
        {
            var sz = g.MeasureString(t, Draw.fSmall);
            using (var sf = new StringFormat(StringFormatFlags.NoWrap | (L.RunsRtl(t) ? StringFormatFlags.DirectionRightToLeft : 0)))
                g.DrawString(t, Draw.fSmall, b, new RectangleF(x, y, sz.Width + 2, sz.Height), sf);
            return x + sz.Width;
        }

        void PaintSide(Graphics g, Rectangle r)
        {
            if (!Cfg.SideOpen) { PaintSlim(g, r); return; }
            float x = 0, y = 0, w = r.Width;
            Begin(side);
            // three cards, each its own live spot (motion review, 23 Nov): a new CPU % or a new top process redraws its card only,
            // not the whole panel once a second; OnTimer decides which, and a change of shape (rows added) redraws the panel
            float h1 = SideHealthH(); var c1 = new RectangleF(x, y, w - 1, h1);
            PaintSideHealth(g, c1); LiveSpot(side, "side.health", c1, Theme.Bg, gg => PaintSideHealth(gg, c1));
            y += h1 + 14 * S;
            var c2 = new RectangleF(x, y, w - 1, 16 * S + 20 * S + 4 * 20 * S + 8 * S);
            PaintSidePc(g, c2); LiveSpot(side, "side.pc", c2, Theme.Bg, gg => PaintSidePc(gg, c2));
            y += c2.Height + 14 * S;
            int n = SideTopRows(r.Height - y); if (n == 0) return;
            var c3 = new RectangleF(x, y, w - 1, 16 * S + 18 * S + n * 20 * S + 8 * S);
            PaintSideTop(g, c3, n); LiveSpot(side, "side.top", c3, Theme.Bg, gg => PaintSideTop(gg, c3, n));
        }
        float SideHealthH() { return 16 * S + 22 * S + snap.Health.Count * 24 * S + 8 * S; }
        int SideTopRows(float room)
        {
            int fit = (int)((room - 16 * S - 18 * S - 8 * S) / (20 * S));   /* fewer rows on short / high-DPI screens instead of clipping */
            return Math.Max(0, Math.Min(Math.Min(6, fit), Math.Max(snap.TopMem.Count, snap.TopCpu.Count)));
        }
        void PaintSideHealth(Graphics g, RectangleF c1)
        {
            Theme.Fill(g, c1, 16 * S, Theme.Card); Kit.Frame(g, c1);
            float yy = c1.Y + 14 * S, xx = c1.X + 14 * S, ww = c1.Width + 1 - 28 * S;
            using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            {
                g.DrawString(Kit.Sent("TCP / IP HEALTH"), Draw.fTiny, muted, xx, yy);
                var ns = g.MeasureString(L.T("Windows counters · no admin"), Draw.fSmall); g.DrawString(L.T("Windows counters · no admin"), Draw.fSmall, muted, xx + ww - ns.Width, yy - 2 * S);
                yy += 22 * S;
                for (int i = 0; i < snap.Health.Count && i < snap.HealthHist.Count; i++)
                {
                    var hrow = snap.Health[i]; int lv = int.Parse(hrow[2], CultureInfo.InvariantCulture);
                    Hint(side, new RectangleF(xx, yy - 2 * S, ww, 22 * S), hrow[0]);
                    using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                        g.DrawString(hrow[0], Draw.fBody, sub, new RectangleF(xx, yy, ww - 170 * S, 20 * S), sf);
                    Theme.Spark(g, snap.HealthHist[i], new RectangleF(xx + ww - 160 * S, yy + 2 * S, 84 * S, 16 * S), Theme.Lv(lv), 0, false);
                    var vs = g.MeasureString(hrow[1], Draw.fMono);
                    using (var b = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) g.DrawString(hrow[1], Draw.fMono, b, xx + ww - vs.Width, yy);
                    yy += 24 * S;
                }
            }
        }
        void PaintSidePc(Graphics g, RectangleF c2)
        {
            Theme.Fill(g, c2, 16 * S, Theme.Card); Kit.Frame(g, c2);
            float xx = c2.X + 14 * S, ww = c2.Width + 1 - 28 * S, yy = c2.Y + 14 * S;
            using (var muted = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("THIS PC"), Draw.fTiny, muted, xx, yy);
            yy += 20 * S;
            float yb = yy; Draw.Bar(g, "", "CPU", snap.Cpu, Draw.Fmt(snap.Cpu, "0", "%"), 60, 88, xx, ref yy, ww, null); Hint(side, new RectangleF(xx, yb, ww, yy - yb), "CPU");
            yb = yy; Draw.Bar(g, "", "Memory", snap.Mem, snap.MemText, 80, 90, xx, ref yy, ww, null); Hint(side, new RectangleF(xx, yb, ww, yy - yb), "Memory");
            yb = yy; Draw.Bar(g, "", "Disk", snap.Disk, snap.DiskText, 60, 90, xx, ref yy, ww, null); Hint(side, new RectangleF(xx, yb, ww, yy - yb), "Disk");
            yb = yy; double dn = snap.Down; Draw.Bar(g, "", "Download", double.IsNaN(dn) ? double.NaN : Math.Min(100, dn), Draw.Rate(dn, true), 200, 200, xx, ref yy, ww, null); Hint(side, new RectangleF(xx, yb, ww, yy - yb), "Download");
        }
        void PaintSideTop(Graphics g, RectangleF c3, int n)
        {
            Theme.Fill(g, c3, 16 * S, Theme.Card); Kit.Frame(g, c3);
            float xx = c3.X + 14 * S, ww = c3.Width + 1 - 28 * S, yy = c3.Y + 14 * S, colW = (ww - 16 * S) / 2;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Kit.Sent("TOP BY MEMORY"), Draw.fTiny, muted, xx, yy); g.DrawString(Kit.Sent("TOP BY CPU"), Draw.fTiny, muted, xx + colW + 16 * S, yy);
                Hint(side, new RectangleF(xx, yy, colW, 16 * S), L.T("Top by memory")); Hint(side, new RectangleF(xx + colW + 16 * S, yy, colW, 16 * S), "Top by CPU"); yy += 18 * S;
                for (int i = 0; i < n; i++)
                {
                    if (i < snap.TopMem.Count) Hint(side, new RectangleF(xx, yy, colW, 20 * S), "proc:" + snap.TopMem[i].Name);
                    if (i < snap.TopCpu.Count) Hint(side, new RectangleF(xx + colW + 16 * S, yy, colW, 20 * S), "proc:" + snap.TopCpu[i].Name);
                    if (i < snap.TopMem.Count) { var a = snap.TopMem[i]; g.DrawString(Draw.Trunc(a.Name, 15), Draw.fBody, ink, xx, yy); var v = Draw.MemStr(a.Mem); var vs = g.MeasureString(v, Draw.fMono); g.DrawString(v, Draw.fMono, ink, xx + colW - vs.Width, yy); }
                    if (i < snap.TopCpu.Count) { var a = snap.TopCpu[i]; g.DrawString(Draw.Trunc(a.Name, 15), Draw.fBody, ink, xx + colW + 16 * S, yy); var v = a.CpuText("0.0"); var vs = g.MeasureString(v, Draw.fMono); g.DrawString(v, Draw.fMono, ink, xx + ww - vs.Width, yy); }
                    yy += 20 * S;
                }
            }
        }

        static readonly string[] DestIcons = { "search", "route", "speed", "join", "lock", "dest", "traffic", "go" };   /* DNS, Route, Ping, TCP, TLS, HTTP, Path MTU, Path */
        static readonly string[] DestWhat = { "name to address", "which way out", "reach and delay", "port opens", "certificate", "site answers", "biggest packet", "the hops" };   /* the ready page: what each step looks at */
        readonly List<string> destRecent = new List<string>();
        void PaintDest(Graphics g)
        {
            g.TranslateTransform(destCanvas.AutoScrollPosition.X, destCanvas.AutoScrollPosition.Y);
            float x = 14 * S, y = 6 * S, w = destCanvas.ClientSize.Width - 28 * S;
            Begin(destCanvas);
            if (Cfg.PinWatch && Pinned.Host != "") y = PaintPinWatch(g, x, y, w);
            var pr = pinResults;
            if (pr != null) y = PaintPinTable(g, pr, x, y, w);
            var d = dest;
            if (d == null && pr != null)
            {
                using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Voice.P("Click a row for the full story.", "Click a row for details."), Draw.fBody, mb, x, y);
                var need0 = new Size(0, (int)(y + 40 * S)); SetNeed(destCanvas, need0);
                return;
            }
            bool done = d != null && d.Done;
            int lv = d == null ? 3 : done ? d.Level : -2;
            bool keptD = d != null && d == destKept; string title = d == null ? "READY" : done ? "RESULT · " + d.Target + (keptD ? " · " + KeptText(d.At, false, DateTime.Now) : "") : "CHECKING " + d.Target;
            string verdict = d == null ? Voice.P("Give me a host, an IP or a URL and press Check. Nothing runs until you do.", "Type a host, IP or URL and press Check.")
                                           + (Cfg.Pins.Count == 0 ? Voice.P("\nTip: press Pin to save places you check often - the VPN head-end, Jira, the lab jump host - then run them all at once.", "\nTip: Pin saves a destination; Run all checks every saved one.") : "")
                           : done ? d.Verdict : (d.Note ?? Voice.P("Working through DNS, route, ping, TCP, TLS, HTTP, MTU and path...", "Checking..."));
            var vf = d == null ? Draw.fBody : Draw.fTitle;   /* v8: the ready-state instructions in body type - a verdict earns the big type */
            float vh = Draw.Measure(verdict, vf, (int)(w - 32 * S)).Height;
            var vb = new RectangleF(x, y, w, vh + 48 * S);
            Color bg = lv == -2 ? Theme.BlueSoft : lv == 3 ? Theme.Card : Theme.LvSoft(lv), fg = lv == -2 ? Theme.BlueDark : lv == 3 ? Theme.Sub : Theme.LvText(lv);
            Theme.Fill(g, vb, 10 * S, bg);
            using (var b = new SolidBrush(fg)) { g.DrawString(Kit.Sent(title), Draw.fBodyB, b, x + 16 * S, y + 12 * S); g.DrawString(verdict, vf, b, new RectangleF(x + 16 * S, y + 34 * S, w - 32 * S, vh + 4)); }
            y += vb.Height + 20 * S;
            y = PaintDestBuddy(g, d, x, y - 8 * S, w);
            if (d == null || keptD)
            {
                // one tap to check again: this session's checks and your pinned places (PLAN 11.5)
                var chips = destRecent.Concat(Cfg.Pins).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
                if (chips.Count > 0)
                {
                    float cx0 = x;
                    using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("AGAIN"), Draw.fTiny, mb, cx0, y + 8 * S);
                    cx0 += g.MeasureString(Kit.Sent("AGAIN"), Draw.fTiny).Width + 12 * S; float cy0 = y;
                    foreach (var c0 in chips)
                    {
                        string c = c0; bool pin = Cfg.Pins.Contains(c); var cs = g.MeasureString(c, Draw.fSmall); float cw = cs.Width + (pin ? 38 : 24) * S;
                        if (cx0 + cw > x + w) { cx0 = x; cy0 += 36 * S; }
                        var cr = new RectangleF(cx0, cy0, cw, 28 * S); Theme.Fill(g, cr, 14 * S, Kit.Soft("dest"));
                        if (pin) Kit.Icon(g, "pin", new RectangleF(cr.X + 10 * S, cr.Y + 7 * S, 14 * S, 14 * S), Kit.Accent("dest"));
                        using (var cb = new SolidBrush(Kit.Ink("dest"))) g.DrawString(c, Draw.fSmall, cb, cr.X + (pin ? 26 : 12) * S, cr.Y + (cr.Height - cs.Height) / 2);
                        Act(destCanvas, cr, delegate { if (destRunning) return; destBox.Box.Text = c; StartDest(); }, L.T("Check") + " " + c);
                        cx0 += cw + 8 * S;
                    }
                    y = cy0 + 46 * S;
                }
                // the busiest addresses My Internet saw: one tap checks the way there (5 Dec - links the section's two halves)
                var seen = MyNet.Current.Top.Take(4).ToList();
                if (seen.Count > 0)
                {
                    string lab = Kit.Sent("FROM INTERNET TRAFFIC"); float cx0 = x, cy0 = y;
                    using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(lab, Draw.fTiny, mb, cx0, y + 8 * S);
                    cx0 += g.MeasureString(lab, Draw.fTiny).Width + 12 * S;
                    foreach (var a0 in seen)
                    {
                        string ip = a0.Ip, t = ip + (a0.App != "?" ? "  ·  " + a0.App : ""); var cs = g.MeasureString(t, Draw.fSmall); float cw = cs.Width + 24 * S;
                        if (cx0 + cw > x + w) { cx0 = x; cy0 += 36 * S; }
                        var cr = new RectangleF(cx0, cy0, cw, 28 * S); Theme.Fill(g, cr, 14 * S, Theme.Card); Theme.Stroke(g, cr, 14 * S, Theme.Line, 1);
                        using (var cb = new SolidBrush(Theme.Sub)) g.DrawString(t, Draw.fSmall, cb, cr.X + 12 * S, cr.Y + (cr.Height - cs.Height) / 2);
                        Act(destCanvas, cr, delegate { if (destRunning) return; destBox.Box.Text = ip; StartDest(); }, L.T("Check") + " " + ip);
                        cx0 += cw + 8 * S;
                    }
                    y = cy0 + 46 * S;
                }
            }
            if (done)
            {
                // Copy as text and Save: only when you press them, only where you choose
                string ct = destCopied > DateTime.Now.AddSeconds(-3) ? "Copied ✓" : L.T("Copy as text"), st = "Save...";
                var cs = g.MeasureString(ct, Draw.fSmall); var ss = g.MeasureString(st, Draw.fSmall); var cr = new RectangleF(x + w - 16 * S - cs.Width, vb.Y + 8 * S, cs.Width, cs.Height); var sr = new RectangleF(cr.X - 14 * S - ss.Width, cr.Y, ss.Width, ss.Height);
                using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) { g.DrawString(ct, Draw.fSmall, lb, cr.X, cr.Y); g.DrawString(st, Draw.fSmall, lb, sr.X, sr.Y); }
                var dd = d; ActNamed(destCanvas, cr, delegate { try { Clipboard.SetText(dd.Text()); destCopied = DateTime.Now; } catch (Exception ce) { CopyFailed(ce); } destCanvas.Invalidate(); }, ct);
                ActNamed(destCanvas, sr, delegate { SaveText("AdeeboMeter-check-" + Draw.Trunc(dd.Target, 40).Replace(':', '-'), dd.Text()); }, st);
            }
            int n = DestResult.Steps.Length; float slot = w / n, dot = 30 * S;
            using (var line = new Pen(Theme.Rail, 2 * S)) for (int i = 0; i < n - 1; i++) g.DrawLine(line, x + slot * i + slot / 2 + dot / 2 + 2 * S, y + dot / 2, x + slot * (i + 1) + slot / 2 - dot / 2 - 2 * S, y + dot / 2);
            using (var center = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                for (int i = 0; i < n; i++)
                {
                    float cx = x + slot * i + slot / 2;
                    int sl = d == null ? -1 : d.Lv[i]; bool cur = d != null && !done && d.Running == i;
                    // each step has its icon; it lights up in its result's colour as the check passes it
                    var dr = new RectangleF(cx - dot / 2, y, dot, dot);
                    if (cur) { using (var b = new SolidBrush(Theme.Card)) g.FillEllipse(b, dr); using (var p = new Pen(Theme.Blue, 3 * S)) g.DrawEllipse(p, dr); }
                    else using (var b = new SolidBrush(sl < 0 ? Theme.Track : Theme.LvSoft(sl))) g.FillEllipse(b, dr);
                    Kit.Icon(g, DestIcons[i], new RectangleF(dr.X + 8 * S, dr.Y + 8 * S, dot - 16 * S, dot - 16 * S), cur ? Theme.Blue : sl < 0 ? Theme.Muted : Theme.Lv(sl));
                    using (var b = new SolidBrush(Theme.Ink)) g.DrawString(DestResult.Steps[i], Draw.fName, b, new RectangleF(cx - slot / 2, y + dot + 3 * S, slot, 18 * S), center);
                    Hint(destCanvas, new RectangleF(cx - slot / 2, y - 4 * S, slot, dot + 44 * S), "step." + DestResult.Steps[i]);
                    string v = d == null ? L.T(DestWhat[i]) : cur ? "checking..." : d.Val[i] ?? "-";
                    using (var b = new SolidBrush(d == null ? Theme.Muted : Theme.Sub)) g.DrawString(v, d == null ? Draw.fSmall : Draw.fMonoS, b, new RectangleF(cx - slot / 2 + 2 * S, y + dot + 21 * S, slot - 4 * S, 18 * S), center);
                }
            y += dot + 48 * S;
            if (d != null && (d.Story != null || (d.Findings != null && d.Findings.Count > 0))) y = PaintStory(g, d, x, y, w);
            if (done) y = PaintDestMap(g, d, x, y, w);   /* 5 Dec: the way there on the map */
            var cards = d != null ? d.CardsCopy() : new List<KeyValuePair<string, List<string[]>>>();
            if (cards.Count > 0) y = PaintDestCards(g, d, cards, x, y, w);
            Need(destCanvas, y);
        }

        static readonly string[] HealthPoints = { L.N("How long since a restart, and whether Windows is waiting for one"), L.N("Memory and free disk space"), L.N("Your network adapter, Wi-Fi channel crowding, DNS, VPN and power settings") },
            LivePoints = { L.N("Which apps and conversations use the most traffic"), L.N("Call quality (loss, jitter, MOS) and Wireshark's own warnings"), L.N("Stays on this PC - nothing is uploaded") };
        void PaintHealth(Graphics g)
        {
            g.TranslateTransform(healthCanvas.AutoScrollPosition.X, healthCanvas.AutoScrollPosition.Y);
            float x = 14 * S, y = 4 * S, w = healthCanvas.ClientSize.Width - 28 * S;
            Begin(healthCanvas);
            y = PaintToolResult(g, x, y, w);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (health == null && (toolRows != null || toolBusy)) { var need0 = new Size(0, (int)(y + 20 * S)); SetNeed(healthCanvas, need0); return; }
                if (health == null)
                {
                    if (healthRunning) g.DrawString(Voice.P("Poking around...", "Running..."), Draw.fBody, muted, x, y + 6 * S);
                    else Kit.Empty(g, x, y + 6 * S, w, "cpu", "home", L.T("A quick once-over of this PC"), Voice.P("Press Run health check and I'll look at the things that make a PC feel slow or flaky. Takes a few seconds.", "Press Run health check. Takes a few seconds."),
                        HealthPoints);
                    return;
                }
                if (healthAt != DateTime.MinValue) { using (var kb = new SolidBrush(!healthRunning && Clock.Age(healthAt).TotalHours > PageKeep.ReadyHours ? Theme.LvText(1) : Theme.Muted)) g.DrawString(KeptText(healthAt, healthRunning, DateTime.Now), Draw.fSmall, kb, x, y + 4 * S); y += 28 * S; }
                float nameW = 250 * S;
                /* 26 Dec: the rows sit on a card, like every other list */
                Kit.Box(g, new RectangleF(x, y, w, 12 * S + health.Sum(z => Math.Max(52 * S, Draw.Measure(L.T(z[3]), Draw.fBody, (int)(w - 28 * S - nameW - 30 * S)).Height + 18 * S) + 4 * S)), 12 * S); x += 14 * S; w -= 28 * S; y += 6 * S;
                foreach (var row in health)
                {
                    int lv = int.Parse(row[0], CultureInfo.InvariantCulture);
                    string nmT = L.T(row[1]), advT = L.T(row[3]);   /* 19 Dec (T26-4): the check's name and advice in your language; the reading stays as measured */
                    float ah = Draw.Measure(advT, Draw.fBody, (int)(w - nameW - 30 * S)).Height;
                    float rh = Math.Max(52 * S, ah + 18 * S);
                    Draw.LvDot(g, lv, x, y + 12 * S, 13 * S, 13 * S);
                    g.DrawString(nmT, Draw.fBodyB, ink, x + 26 * S, y + 6 * S);
                    { string ev = Evidence.For("health", row); float ex = x + 26 * S + g.MeasureString(nmT, Draw.fBodyB).Width + 6 * S, ew = Evidence.Pill(g, ev, ex, y + 5 * S, healthAt); Hint(healthCanvas, new RectangleF(ex, y + 4 * S, ew, 20 * S), Evidence.Key(ev)); }
                    Hint(healthCanvas, new RectangleF(x, y, nameW, rh), "hc." + (row[1].StartsWith("Disk", StringComparison.Ordinal) ? "Disk" : row[1]));
                    g.DrawString(row[2], Draw.fMonoS, sub, new RectangleF(x + 26 * S, y + 30 * S, nameW - 30 * S, 16 * S), nowrap);   /* 26 Dec: under the pill, not behind it */
                    g.DrawString(advT, Draw.fBody, sub, new RectangleF(x + nameW + 10 * S, y + 8 * S, w - nameW - 20 * S, ah + 4));
                    y += rh; if (!ReferenceEquals(row, health[health.Count - 1])) g.DrawLine(line, x, y, x + w, y); y += 4 * S;
                }
                var need = new Size(0, (int)(y + 26 * S));
                SetNeed(healthCanvas, need);
            }
        }

        // the outage log: every time the internet went quiet in the last 7 days (from history + the last 2 hours)
        static int outagesReady;   /* 0 not read yet, 1 reading, 2 the shared 7-day list is in (later calls return it at once) */
        float PaintOutages(Graphics g, float x, float y, float w)
        {
            // review (perf): the first 7-day list reads a week of history and Windows' Wi-Fi log - done on a worker, never in paint
            if (outagesReady != 2)
            {
                if (System.Threading.Interlocked.CompareExchange(ref outagesReady, 1, 0) == 0)
                {
                    var mon = M;
                    new System.Threading.Thread(() =>
                    {
                        try { Outages.All(mon, 7); }
                        catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("outages: " + e.Message); }
                        finally { outagesReady = 2; }
                        try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)delegate { if (!changesCanvas.IsDisposed) changesCanvas.Invalidate(); }); }
                        catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; }
                    }) { IsBackground = true, Name = "outages first read", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
                }
                using (var muted = new SolidBrush(Theme.Muted))
                {
                    g.DrawString(AdeeboMeter.Kit.Sent("INTERNET OUTAGES · LAST 7 DAYS"), Draw.fTiny, muted, x, y); y += 20 * S;
                    g.DrawString(L.T("Reading the last 7 days..."), Draw.fBody, muted, x, y); y += 26 * S;
                }
                return y + 12 * S;
            }
            var list = Outages.All(M, 7);   /* 1.1.8: every gap - the ones you made (or the PC slept through) in grey, not counted */
            using (var muted = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink))
            {
                g.DrawString(AdeeboMeter.Kit.Sent("INTERNET OUTAGES · LAST 7 DAYS") + (Cfg.History ? "" : " · " + L.T("history is off, so only the last 2 hours")), Draw.fTiny, muted, x, y); y += 20 * S;
                if (list.Count == 0) { g.DrawString(Cfg.NetSec == 0 ? L.T("The internet check is off in Settings, so outages can't be noticed.") : L.T("None - the internet answered every time AdeeboMeter checked."), Draw.fBody, muted, x, y); y += 26 * S; }
                foreach (var o in list.Take(8))
                {
                    using (var b = new SolidBrush(!o.Counts ? Theme.Grey : o.Ongoing ? Theme.Red : Theme.Amber)) g.FillEllipse(b, x + 2 * S, y + 6 * S, 9 * S, 9 * S);
                    string tx = Outages.Text(o); g.DrawString(tx, Draw.fBody, o.Counts ? ink : muted, x + 20 * S, y);
                    // "That was me": an outage you caused (the router unplugged to move it...) - kept, but not counted; again to undo
                    if (o.Counts || o.Marked)
                    {
                        string lk = o.Counts ? L.T("That was me") : L.T("Undo"); float lx = x + 20 * S + g.MeasureString(tx, Draw.fBody).Width + 14 * S; var ls = g.MeasureString(lk, Draw.fSmall);
                        if (lx + ls.Width < x + w) { var lr = new RectangleF(lx, y + 2 * S, ls.Width, ls.Height); using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(lk, Draw.fSmall, lb, lr.X, lr.Y); var oo = o; bool mark = o.Counts; ActNamed(changesCanvas, lr, delegate { Outages.MarkMine(oo, mark); changesCanvas.Invalidate(); }, lk + ": " + tx); }
                    }
                    y += 24 * S;
                }
                if (list.Count > 8) { g.DrawString(AdeeboMeter.L.T("and ") + (list.Count - 8) + " more", Draw.fSmall, muted, x + 20 * S, y); y += 22 * S; }
            }
            return y + 12 * S;
        }
        // History > What's happened (13 Dec, Adeeb: "store everything there as the first page"): the 7-day list, then when the
        // network was bad, outages, usage, calls and new devices; one day's chart and saved events only when a day is picked
        void PaintChanges(Graphics g)
        {
            g.TranslateTransform(changesCanvas.AutoScrollPosition.X, changesCanvas.AutoScrollPosition.Y);
            float x = 14 * S, y = 12 * S, w = changesCanvas.ClientSize.Width - 28 * S;
            Begin(changesCanvas);
            y = PaintNotes(g, x, y, w);
            y = PaintInsights(g, x, y, w);
            y = PaintOutages(g, x, y, w);
            using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(L.T("One day at a glance"), Draw.fHead, ib, x, y);
            y += 34 * S;
            y = PaintDayPicker(g, x, y, w);
            if (histDay != null && histData != null)
            {
                float ch = 196 * S; string key = histDay.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "|" + (int)w + "|" + Theme.Dark + "|" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(histData) + "|" + histData.M.Count;   /* a reload of the same day (Today again) is new data */
                if (histBmp == null || histKey != key)
                {
                    if (histBmp != null) histBmp.Dispose();
                    histBmp = new Bitmap(Math.Max(1, (int)w), Math.Max(1, (int)ch)); histKey = key;
                    using (var bg = Graphics.FromImage(histBmp)) { Prep(bg); bg.Clear(Theme.Page); PaintDayChart(bg, histData, 0, 0, w); }
                }
                g.DrawImageUnscaled(histBmp, (int)x, (int)y);
                Hint(changesCanvas, new RectangleF(x, y, w, ch), "hist.CHART");
                y += ch + 14 * S;
                var evs = histData.E ?? new List<Timeline.Ev>();
                using (var muted = new SolidBrush(Theme.Muted)) using (var line = new Pen(Theme.Line2))
                using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    if (evs.Count == 0) g.DrawString(Voice.P("Nothing has changed yet. Boring is good.", "No changes recorded yet."), Draw.fBody, muted, x, y + 4 * S);
                    foreach (var e in evs)
                    {
                        g.DrawString(e.T.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), CultureInfo.CurrentCulture), Draw.fMonoS, muted, x, y + 4 * S);
                        Draw.LvDot(g, e.Lv, x + 76 * S, y + 7 * S, 10 * S, 10 * S);
                        using (var tb = new SolidBrush(e.Lv == 2 ? Theme.LvText(2) : Theme.Ink)) g.DrawString(EventShown(e.Text), e.Lv == 2 ? Draw.fBodyB : Draw.fBody, tb, new RectangleF(x + 96 * S, y + 2 * S, w - 200 * S, 20 * S), nowrap);
                        var ks = g.MeasureString(e.Kind, Draw.fSmall); g.DrawString(e.Kind, Draw.fSmall, muted, x + w - ks.Width, y + 4 * S);
                        Hint(changesCanvas, new RectangleF(x + 76 * S, y, w - 76 * S, 26 * S), "kind." + e.Kind);
                        y += 26 * S; g.DrawLine(line, x, y, x + w, y);
                    }
                }
            }
            SetNeed(changesCanvas, new Size(0, (int)(y + 20 * S)));
        }

        DateTime? histDay; History.Day histData; Bitmap histBmp; string histKey = ""; List<DateTime> histDays; DateTime histDaysAt = DateTime.MinValue; int histDaysBusy;
        // review (perf): the list of kept days is read on a worker at most once a minute, never inside paint; null until the
        // first read is in (the canvas that asked is redrawn then). Set on the UI thread only.
        List<DateTime> HistDays(Control c)
        {
            if ((histDays == null || (DateTime.UtcNow - histDaysAt).TotalSeconds > 60) && System.Threading.Interlocked.CompareExchange(ref histDaysBusy, 1, 0) == 0)
            {
                histDaysAt = DateTime.UtcNow; bool had = histDays != null;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    var r = History.Days();
                    try
                    {
                        if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)delegate
                        {
                            histDaysBusy = 0;
                            if (had && histDays == null) histDaysAt = DateTime.MinValue;   /* history was cleared meanwhile: this list is old, read again */
                            else { histDays = r; histDaysAt = DateTime.UtcNow; }
                            if (!c.IsDisposed) c.Invalidate();
                        });
                        else histDaysBusy = 0;
                    }
                    catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; histDaysBusy = 0; }
                });
            }
            return histDays;
        }
        float PaintDayPicker(Graphics g, float x, float y, float w)
        {
            var days = HistDays(changesCanvas);
            if (days == null) return y + 32 * S;   /* the first read is on its way */
            if (days.Count == 0)
            {
                string t = Cfg.History ? L.T("History is on - the first day appears here after a few minutes.") : L.T("Want to look back at yesterday? Turn on 7-day history in Settings  >");
                using (var b = new SolidBrush(Cfg.History ? Theme.Muted : (Theme.Dark ? Theme.BlueDark : Theme.Blue))) g.DrawString(t, Draw.fBody, b, x, y);
                if (!Cfg.History) ActNamed(changesCanvas, new RectangleF(x, y, g.MeasureString(t, Draw.fBody).Width, 20 * S), delegate { tab = "settings"; ShowTab(); }, t);
                return y + 32 * S;
            }
            float cx = x;
            var opts = new List<KeyValuePair<string, DateTime?>>();   /* 13 Dec: the 7-day list above has the last hours - here, the days History kept */
            foreach (var d in days.Take(7)) opts.Add(new KeyValuePair<string, DateTime?>(d.Date == DateTime.Today ? "Today" : d.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : d.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture), d));
            foreach (var o in opts)
            {
                float tw = g.MeasureString(o.Key, Draw.fBody).Width + 26 * S; var r = new RectangleF(cx, y, tw, 30 * S);
                bool on = histDay == o.Value;
                using (var b = new SolidBrush(Kit.Pick(g, r, on))) using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(o.Key, Draw.fBody, b, r, c);
                var pick = o.Value; ActNamed(changesCanvas, r, delegate { if (histDay == pick) pick = null; histDay = pick; histData = pick == null ? null : History.Load(pick.Value); changesCanvas.Invalidate(); }, o.Key);   /* the day picked again: closed */
                cx += tw + 8 * S; if (cx > x + w - 120 * S) break;
            }
            return y + 44 * S;
        }
        // One day at a glance: the verdict as a coloured band, router latency and Wi-Fi signal as lines, events as ticks.
        static float PaintDayChart(Graphics g, History.Day d, float x, float y, float w, bool onCard = false)
        {
            float h = 150 * S; var card = new RectangleF(x, y, w, h + 46 * S);
            if (d == null || d.M == null || Kit.BadRect(card) || w < 80 * S) return y + (Kit.BadRect(card) ? 0 : card.Height + 14 * S);   /* 2 Dec: no history or no room - nothing to draw, and never a NaN shape */
            if (!onCard) Kit.Box(g, card);
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("THE DAY AT A GLANCE  ·  BAND = VERDICT, BLUE = ROUTER DELAY (MS), GREEN = WI-FI SIGNAL (%)"), Draw.fTiny, mb, x + 14 * S, y + 12 * S);
            float px = x + 40 * S, pw = w - 60 * S, top = y + 34 * S, bandY = top + h - 18 * S, ph = h - 30 * S;
            Func<double, float> X = sec => px + (float)(sec / 86400.0) * pw;
            using (var axis = new Pen(Theme.Line)) using (var mb = new SolidBrush(Theme.Muted))
                for (int hr = 0; hr <= 24; hr += 3) { float xx = X(hr * 3600); g.DrawLine(axis, xx, top, xx, bandY); g.DrawString(hr.ToString("00", CultureInfo.InvariantCulture), Draw.fSmall, mb, xx - 7 * S, bandY + 10 * S); }
            double gmax = Math.Max(20, d.M.Where(m => m.Length > 5 && !double.IsNaN(m[5]) && !double.IsInfinity(m[5])).Select(m => m[5]).DefaultIfEmpty(20).Max());
            // the verdict band: one rectangle per run of minutes with the same level (not one per minute)
            var lvBrush = new[] { new SolidBrush(Theme.Lv(0)), new SolidBrush(Theme.Lv(1)), new SolidBrush(Theme.Lv(2)), new SolidBrush(Theme.Lv(3)) };
            try
            {
                int runLv = -1; double runFrom = 0, runTo = 0;
                Action flush = delegate { if (runLv >= 0 && !double.IsNaN(runFrom) && !double.IsNaN(runTo) && !double.IsInfinity(runFrom) && !double.IsInfinity(runTo)) g.FillRectangle(lvBrush[runLv], X(runFrom), bandY, Math.Max(1.5f, X(runTo) - X(runFrom) + pw / 1440f), 8 * S); };
                foreach (var m in d.M)
                {
                    if (m.Length < 2 || double.IsNaN(m[0]) || double.IsInfinity(m[0])) continue;
                    int l = double.IsNaN(m[1]) ? 0 : Math.Max(0, Math.Min(3, (int)m[1]));
                    if (l == runLv && m[0] - runTo < 120) { runTo = m[0]; continue; }
                    flush(); runLv = l; runFrom = runTo = m[0];
                }
                flush();
            }
            finally { foreach (var b in lvBrush) b.Dispose(); }
            Action<int, double, Color> lineOf = delegate(int col, double max, Color c)
            {
                using (var pen = new Pen(c, 1.5f * S))
                {
                    // one polyline per unbroken stretch (not one DrawLine per minute)
                    var run = new List<PointF>(); double prevT = -1;
                    Action draw = delegate { if (run.Count > 1) g.DrawLines(pen, run.ToArray()); run.Clear(); };
                    foreach (var m in d.M)
                    {
                        if (m.Length <= col || double.IsNaN(m[col]) || double.IsInfinity(m[col]) || m[col] < 0 || double.IsNaN(m[0]) || double.IsInfinity(m[0])) { draw(); continue; }
                        if (run.Count > 0 && m[0] - prevT >= 120) draw();
                        run.Add(new PointF(X(m[0]), top + ph - (float)(Math.Min(m[col], max) / max) * ph)); prevT = m[0];
                    }
                    draw();
                }
            };
            lineOf(7, 100, Theme.Green); lineOf(5, gmax, Theme.Blue);
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(gmax.ToString("0", CultureInfo.CurrentCulture) + " ms", Draw.fSmall, mb, x + 6 * S, top - 2 * S);
            foreach (var e in d.E.Where(e => e.Lv >= 1)) Draw.LvDot(g, e.Lv, X(e.T.TimeOfDay.TotalSeconds) - 3 * S, top - 4 * S, 6 * S, 6 * S);
            return y + card.Height + 14 * S;
        }

        void PaintLive(Graphics g)
        {
            g.TranslateTransform(liveCanvas.AutoScrollPosition.X, liveCanvas.AutoScrollPosition.Y);
            float x = 14 * S, y = 4 * S, w = liveCanvas.ClientSize.Width - 28 * S;
            Begin(liveCanvas);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (live.Error != "") { using (var eb = new SolidBrush(Theme.LvText(1))) g.DrawString(live.Error, Draw.fBody, eb, new RectangleF(x, y, w, 40 * S)); y += 30 * S; }
                if (LiveCapture.WiresharkOld) { using (var eb = new SolidBrush(Theme.LvText(1))) g.DrawString(string.Format(L.T("Your Wireshark ({0}) is out of date. Update it from wireshark.org: a bad packet can crash old versions."), LiveCapture.WiresharkVersion), Draw.fBody, eb, new RectangleF(x, y, w, 40 * S)); y += 30 * S; }
                var v = liveView;
                if (!live.Running || v == null)
                {
                    if (live.Running) g.DrawString(Voice.P("Warming up tshark...", "Starting..."), Draw.fBody, muted, x, y + 6 * S);
                    else Kit.Empty(g, x, y + 6 * S, w, "traffic", "home", L.T("See your traffic, live"), Voice.P("Press Start and I'll put Wireshark's brain on your traffic. Nothing runs until you do.", "Press Start live capture. Nothing runs until you do."),
                        LivePoints);
                    return;
                }
                g.DrawString(v.State + "   ·   " + v.Pkts.ToString("N0", CultureInfo.CurrentCulture) + " packets   ·   " + Draw.MemStr(v.Bytes) + "   ·   " + v.Pps.ToString("0", CultureInfo.CurrentCulture) + " pkt/s", Draw.fMonoS, sub, x, y); y += 24 * S;
                if (v.DhcpServers.Count > 1)
                {
                    string dl = string.Join(", ", v.DhcpServers) + (v.DhcpMore ? " and more" : ""), many = v.DhcpServers.Count == 2 && !v.DhcpMore ? "Two" : (v.DhcpMore ? "More than " + v.DhcpServers.Count : v.DhcpServers.Count.ToString(CultureInfo.InvariantCulture));   /* T96-2: the count as seen */
                    string warn = Voice.P(many + " DHCP servers are handing out addresses here (" + dl + "). Only one should - " + (many == "Two" ? "the other" : "the others") + " may be a rogue device or a misconfigured router.", "Multiple DHCP servers seen: " + dl + ".");
                    var wh = Draw.Measure(warn, Draw.fBodyB, (int)(w - 28 * S)).Height; var wr = new RectangleF(x, y, w, wh + 20 * S);
                    Theme.Fill(g, wr, 10 * S, Theme.LvSoft(2)); using (var wb = new SolidBrush(Theme.LvText(2))) g.DrawString(warn, Draw.fBodyB, wb, new RectangleF(x + 14 * S, y + 10 * S, w - 28 * S, wh + 4));
                    Hint(liveCanvas, wr, "live.DHCP"); y += wr.Height + 12 * S;
                }
                float colW = (w - 24 * S) / 2, cardH = 0;
                // protocol hierarchy
                var c1 = new RectangleF(x, y, colW, 34 * S + Math.Max(1, v.Phs.Count) * 20 * S);
                Kit.Box(g, c1);
                g.DrawString(Kit.Sent("PROTOCOL HIERARCHY (BY PACKETS)"), Draw.fTiny, muted, c1.X + 14 * S, c1.Y + 12 * S); Hint(liveCanvas, new RectangleF(c1.X, c1.Y, c1.Width, 26 * S), "live.PROTOCOL HIERARCHY");
                float yy = c1.Y + 30 * S;
                foreach (var r in v.Phs)
                {
                    int depth = int.Parse(r[0], CultureInfo.InvariantCulture); float pct = float.Parse(r[2].TrimEnd('%'), System.Globalization.CultureInfo.CurrentCulture);
                    g.DrawString(r[1], Draw.fMonoS, depth == 0 ? muted : ink, c1.X + 14 * S + depth * 12 * S, yy);
                    var tr = new RectangleF(c1.Right - 190 * S, yy + 5 * S, 110 * S, 7 * S); Theme.Fill(g, tr, 3.5f * S, Theme.Track);
                    Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(4 * S, tr.Width * pct / 100f), tr.Height), 3.5f * S, depth <= 1 ? Theme.Blue : depth == 2 ? Theme.C("#8250DF") : Theme.Orange);
                    var ps = g.MeasureString(r[2], Draw.fMonoS); g.DrawString(r[2], Draw.fMonoS, ink, c1.Right - 14 * S - ps.Width, yy);
                    yy += 20 * S;
                }
                cardH = c1.Height;
                // expert info
                var c3 = new RectangleF(x + colW + 24 * S, y, colW, 34 * S + v.Expert.Count * 20 * S);
                Kit.Box(g, c3);
                g.DrawString(Kit.Sent("EXPERT INFO (WIRESHARK)"), Draw.fTiny, muted, c3.X + 14 * S, c3.Y + 12 * S); Hint(liveCanvas, new RectangleF(c3.X, c3.Y, c3.Width, 26 * S), "live.EXPERT INFO");
                yy = c3.Y + 30 * S;
                foreach (var e in v.Expert)
                {
                    Draw.LvDot(g, int.Parse(e[0], CultureInfo.InvariantCulture), c3.X + 14 * S, yy + 4 * S, 9 * S, 9 * S);
                    g.DrawString(e[1], Draw.fBody, ink, c3.X + 30 * S, yy); Hint(liveCanvas, new RectangleF(c3.X, yy, c3.Width, 20 * S), e[1]);
                    var ns = g.MeasureString(e[2], Draw.fMono); g.DrawString(e[2], Draw.fMono, ink, c3.Right - 14 * S - ns.Width, yy);
                    yy += 20 * S;
                }
                cardH = Math.Max(cardH, c3.Height);
                y += cardH + 14 * S;
                // bytes per app + call quality
                var c4 = new RectangleF(x, y, colW, 34 * S + Math.Max(1, v.ByApp.Count) * 20 * S);
                Kit.Box(g, c4);
                g.DrawString(Kit.Sent("BYTES PER APP (SINCE START)"), Draw.fTiny, muted, c4.X + 14 * S, c4.Y + 12 * S); Hint(liveCanvas, new RectangleF(c4.X, c4.Y, c4.Width, 26 * S), "live.BY APP");
                yy = c4.Y + 30 * S;
                if (v.ByApp.Count == 0) g.DrawString(L.T("-"), Draw.fBody, muted, c4.X + 14 * S, yy);
                foreach (var a in v.ByApp)
                {
                    g.DrawString(a[0], Draw.fBody, ink, new RectangleF(c4.X + 14 * S, yy, colW * 0.4f, 18 * S), nowrap);
                    float pct = float.Parse(a[3], CultureInfo.CurrentCulture);
                    var tr = new RectangleF(c4.X + colW * 0.42f, yy + 6 * S, colW * 0.25f, 7 * S); Theme.Fill(g, tr, 3.5f * S, Theme.Track);
                    Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(4 * S, tr.Width * pct / 100f), tr.Height), 3.5f * S, Theme.Blue);
                    string t = a[1] + "  " + a[2] + " Mb/s"; var ts2 = g.MeasureString(t, Draw.fMonoS); g.DrawString(t, Draw.fMonoS, ink, c4.Right - 14 * S - ts2.Width, yy + 1 * S);
                    yy += 20 * S;
                }
                var c5 = new RectangleF(x + colW + 24 * S, y, colW, 34 * S + Math.Max(2, v.Calls.Count) * 20 * S);
                Kit.Box(g, c5);
                g.DrawString(Kit.Sent("CALL QUALITY (TEAMS AND OTHER CALLS)"), Draw.fTiny, muted, c5.X + 14 * S, c5.Y + 12 * S); Hint(liveCanvas, new RectangleF(c5.X, c5.Y, c5.Width, 26 * S), "live.CALL QUALITY");
                yy = c5.Y + 30 * S;
                if (!v.Extras) g.DrawString(L.T("Needs a newer Wireshark (3.0 or later)."), Draw.fBody, muted, new RectangleF(c5.X + 14 * S, yy, colW - 28 * S, 40 * S));
                else if (v.Calls.Count == 0) g.DrawString(Voice.P("No call running. Start a Teams call and I'll grade it live.", "No call media seen yet."), Draw.fBody, muted, new RectangleF(c5.X + 14 * S, yy, colW - 28 * S, 40 * S));
                foreach (var cl in v.Calls)
                {
                    int lv = int.Parse(cl[6], CultureInfo.InvariantCulture);
                    Draw.LvDot(g, lv, c5.X + 14 * S, yy + 4 * S, 9 * S, 9 * S);
                    g.DrawString(cl[1] + " " + cl[0], Draw.fBody, ink, new RectangleF(c5.X + 30 * S, yy, colW * 0.42f, 18 * S), nowrap);
                    string t = lv == 3 ? cl[2] + " packets - too short to judge" : "loss " + cl[3] + " · jitter " + cl[4] + " · MOS " + cl[5]; var ts3 = g.MeasureString(t, Draw.fMonoS);
                    using (var tb = new SolidBrush(Theme.LvText(lv))) g.DrawString(t, Draw.fMonoS, tb, c5.Right - 14 * S - ts3.Width, yy + 1 * S);
                    Hint(liveCanvas, new RectangleF(c5.X, yy, c5.Width, 20 * S), "live.MOS");
                    yy += 20 * S;
                }
                y += Math.Max(c4.Height, c5.Height) + 14 * S;
                // conversations
                var c2 = new RectangleF(x, y, w, 34 * S + Math.Max(1, v.Top.Count) * 36 * S);
                Kit.Box(g, c2);
                g.DrawString(Kit.Sent("TOP CONVERSATIONS · NAMED FROM TLS SERVER NAME / DNS IN THE TRAFFIC"), Draw.fTiny, muted, c2.X + 14 * S, c2.Y + 12 * S); Hint(liveCanvas, new RectangleF(c2.X, c2.Y, c2.Width, 26 * S), "live.TOP CONVERSATIONS");
                yy = c2.Y + 30 * S;
                if (v.Top.Count == 0) g.DrawString(Voice.P("Quiet out there.", "No traffic yet."), Draw.fBody, muted, c2.X + 14 * S, yy);
                foreach (var c in v.Top)
                {
                    g.DrawString(c.Host, Draw.fBodyB, ink, new RectangleF(c2.X + 14 * S, yy, w * 0.55f, 18 * S), nowrap);
                    g.DrawString(c.Proto + "   " + c.Remote + ":" + c.RemotePort, Draw.fMonoS, muted, new RectangleF(c2.X + 14 * S, yy + 17 * S, w * 0.6f, 16 * S), nowrap);
                    string rate = c.Rate >= 0.05 ? c.Rate.ToString("0.0", CultureInfo.CurrentCulture) + " Mb/s" : (c.Rate * 1000).ToString("0", CultureInfo.CurrentCulture) + " kb/s";
                    var rs = g.MeasureString(rate, Draw.fMono); g.DrawString(rate, Draw.fMono, ink, c2.Right - 130 * S - rs.Width, yy + 6 * S);
                    string flag = c.Retx > 0 ? c.Retx + " retrans" : "clean";
                    using (var fb = new SolidBrush(c.Retx > 0 ? Theme.LvText(1) : Theme.LvText(0))) { var fs = g.MeasureString(flag, Draw.fSmall); g.DrawString(flag, Draw.fSmall, fb, c2.Right - 14 * S - fs.Width, yy + 7 * S); }
                    yy += 36 * S;
                }
                y += c2.Height + 20 * S;
            }
            var need = new Size(0, (int)(y + 20 * S));
            SetNeed(liveCanvas, need);
        }
    }
}
