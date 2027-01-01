// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // My Security › Privacy (1 Jan 2027, Adeeb: the page grew from the camera and microphone to what each app does online).
    // Top to bottom: what looks unusual and what is new this week · the day's camera, microphone and location · the timeline and
    // the apps online · a site checker, what your DNS blocks, lists and exceptions. It reads what other parts already keep
    // (AppNet, SecWatch, AppTrack, History); only "Test my DNS" sends anything, to your own DNS server. Nothing is blocked.
    sealed partial class FullView
    {
        sealed class PvData
        {
            public List<AppNet.App> Apps = new List<AppNet.App>(); public List<AppNet.Ev> Evs = new List<AppNet.Ev>(); public DateTime CcSince, Began; public List<Ledger.E> Week = new List<Ledger.E>();
            public List<PvLine> Lines = new List<PvLine>(); public Dictionary<string, int> Now = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }
        internal sealed class PvLine { public DateTime T; public string Icon = "", Text = "", App = ""; public bool Strong; }
        PvData pv; volatile bool pvBusy; DateTime pvRead = DateTime.MinValue; bool pvAllLines;
        RoundBox pvBox; Trackers.Answer pvAns; volatile bool pvAsking, pvDnsBusy; int pvListN = -1, pvListVer = -1;
        Dictionary<string, Bitmap> pvIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        // ---------------------------------------------------------------- reading, off the window's thread
        void PvReadSoon(bool now)
        {
            if (pvBusy || PageKeep.Testing || !now && Clock.Since(pvRead).TotalSeconds < 30) return; pvBusy = true; pvRead = DateTime.UtcNow; bool icons = pvIcons.Count == 0;
            Task.Factory.StartNew(() =>
            {
                var got = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase); PvData d = null;
                try
                {
                    d = PvReadNow(M, DateTime.Now, icons ? got : null); int v = Trackers.Ver; if (pvListVer != v) { pvListN = Trackers.Count(); pvListVer = v; }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("privacy page: " + e.Message); }
                finally { pvBusy = false; }
                PvUi(() => { if (d != null) pv = d; foreach (var kv in got) { if (tab != "privacy" || pvIcons.ContainsKey(kv.Key)) kv.Value.Dispose(); else pvIcons[kv.Key] = kv.Value; } }, () => { foreach (var b in got.Values) b.Dispose(); });
            }, TaskCreationOptions.LongRunning);
        }
        void PvUi(Action a, Action gone) { try { BeginInvoke((Action)(() => { if (IsDisposed) { if (gone != null) gone(); return; } if (a != null) a(); if (tab == "privacy" && privacyCanvas != null) privacyCanvas.Invalidate(); })); } catch (InvalidOperationException) { if (gone != null) gone(); } }
        static PvData PvReadNow(Monitor m, DateTime now, Dictionary<string, Bitmap> icons)
        {
            var d = new PvData { Apps = AppNet.Apps(), Evs = AppNet.Events(now.AddDays(-7)), Began = AppNet.Began, CcSince = AppNet.CcSince, Week = SecWatch.Changes(now.AddDays(-7)) };
            var live = m.Connections(false).Where(c => c.State == "ESTABLISHED" && c.Pid != Program.MyPid && !SecWatch.Unnamed(c.Proc) && Watch.IsPublic(c.RemoteIp)).ToList();
            foreach (var g in live.GroupBy(c => c.Proc, StringComparer.OrdinalIgnoreCase))
            {
                d.Now[g.Key] = g.Count(); if (icons == null || icons.Count >= 24) continue;
                try { string f = Native.ExePath(g.First().Pid); if (f != "" && System.IO.File.Exists(f)) using (var ic = Icon.ExtractAssociatedIcon(f)) if (ic != null) icons[g.Key] = ic.ToBitmap(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* no icon: the row shows its first letter */
            }
            d.Lines = PvLines(SecWatch.Sessions(now.AddHours(-24)), d.Apps, d.Evs, AppTrack.Read(now.AddDays(-1), "", ""), now); return d;
        }
        // the last 24 hours in order, newest first: apps opened, camera and microphone, first connections of the day, trackers, the unusual
        internal static List<PvLine> PvLines(List<SecWatch.Sess> sess, List<AppNet.App> apps, List<AppNet.Ev> evs, List<string[]> track, DateTime now)
        {
            var l = new List<PvLine>(); var from = now.AddHours(-24); Action<DateTime, string, string, string, bool> add = (t, icon, text, app, strong) => { if (t >= from && t <= now) l.Add(new PvLine { T = t, Icon = icon, Text = text, App = app, Strong = strong }); };
            foreach (var s in sess)
            {
                /* one line a use, with how long it was; one already running when the day began stands at its edge */
                bool cam = s.Sense == "webcam"; string icon = cam ? "camera" : "mic"; if (s.Open) add(s.Start < from ? from : s.Start, icon, string.Format(L.T(cam ? "{0} is using the camera" : "{0} is using the microphone"), s.App), s.App, true);
                else add(s.Start < from ? s.Stop : s.Start, icon, string.Format(L.T(cam ? "{0} used the camera" : "{0} used the microphone"), s.App) + " · " + PvSpan(s.Stop - s.Start), s.App, true);
            }
            foreach (var r in track.Where(r => r.Length > 3 && r[3] != "call"))
            {
                DateTime t; if (!DateTime.TryParse(r[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                add(t, "laptop", string.Format(L.T("{0} was opened"), AppNet.Nice(r[2])), r[2], false);
            }
            foreach (var a in apps.Where(a => a.Front)) foreach (var d in a.Days.Where(z => z.D >= AppNet.DayOf(from))) add(AppNet.DateOf(d.D).AddMinutes(d.From), "internet", string.Format(L.T("{0} first connected that day"), AppNet.Nice(a.Name)), a.Name, false);
            var fresh = evs.Where(e => e.Kind == "new" && e.T >= from).ToList(); if (fresh.Count > 1) add(fresh.Max(e => e.T), "internet", string.Format(L.T("{0} apps went online for the first time"), fresh.Count), "", true);
            foreach (var e in evs) if (e.Kind != "new" || fresh.Count < 2) add(e.T, PvIcon(e.Kind), PvSay(e), e.App, true);
            return l.GroupBy(z => z.T.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) + z.Text).Select(z => z.First()).OrderByDescending(z => z.T).Take(60).ToList();
        }
        static string PvSay(AppNet.Ev e) { return string.Format(CultureInfo.CurrentCulture, L.T(AppNet.Word(e)), AppNet.Args(e)); }
        static string PvIcon(string kind) { return kind == "new" ? "internet" : kind == "quiet" ? "clock" : kind == "burst" ? "pulse" : kind == "back" ? "laptop" : kind == "country" ? "pin" : "route"; }

        void PvDrop() { var ic = pvIcons; pvIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase); foreach (var b in ic.Values) b.Dispose(); pv = null; pvAllLines = false; if (pvBox != null) pvBox.Visible = false; }
        void PvList(bool on)
        {
            Cfg.TrackList = on && !Policy.NoOnline; Cfg.Save(); if (Cfg.TrackList) Trackers.Refresh(() => { pvListVer = -1; PvUi(() => PvReadSoon(true), null); }); else { Trackers.Drop(); pvListN = 0; }
            pvAns = null; if (privacyCanvas != null) privacyCanvas.Invalidate();
        }
        void PvCheck()
        {
            string s = pvBox == null ? "" : pvBox.Box.Text.Trim(); if (s == "" || pvAsking) return; pvAsking = true; privacyCanvas.Invalidate();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { Trackers.Answer a = null; try { a = Trackers.Check(s); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("site check: " + e.Message); } finally { pvAsking = false; } PvUi(() => pvAns = a, null); });
        }
        void PvMark(string host, bool? tracker) { System.Threading.ThreadPool.QueueUserWorkItem(delegate { Trackers.Set(host, tracker); var a = pvAns == null ? null : Trackers.Check(pvAns.Host); PvUi(() => pvAns = a, null); }); }
        void PvDns()
        {
            if (pvDnsBusy) return; pvDnsBusy = true; privacyCanvas.Invalidate();
            Task.Factory.StartNew(() => { try { Trackers.Test(M); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("dns filter test: " + e.Message); } finally { pvDnsBusy = false; } PvUi(null, null); }, TaskCreationOptions.LongRunning);
        }

        // ---------------------------------------------------------------- small pieces
        void PvRight(Graphics g, string t, Font f, Brush b, float right, float y) { Txt(g, t, f, b, right - g.MeasureString(t, f).Width, y); }
        void PvTile(Graphics g, string icon, float x, float y, int lv) { var ic = new RectangleF(x, y, 28 * S, 28 * S); Theme.Fill(g, ic, 8 * S, lv == 3 ? Theme.Soft : Theme.LvSoft(lv)); Gly(g, icon, new RectangleF(x + 6 * S, y + 6 * S, 16 * S, 16 * S), lv == 3 ? Theme.Muted : Theme.LvText(lv)); }
        float PvPill(Graphics g, string t, int lv, float right, float y)
        {
            float w = g.MeasureString(t, Draw.fSmall).Width + 16 * S; var r = new RectangleF(right - w, y, w, 22 * S); Theme.Fill(g, r, 11 * S, Theme.LvSoft(lv)); using (var b = new SolidBrush(Theme.LvText(lv))) Txt(g, t, Draw.fSmall, b, r.X + 8 * S, r.Y + 3 * S); return r.X;
        }
        void PvIco(Graphics g, string app, float x, float y, Brush sub)
        {
            Bitmap b; var r = new RectangleF(x, y, 20 * S, 20 * S); if (pvIcons.TryGetValue(app, out b)) { if (g != mirG) { g.DrawImage(b, r); return; } var sr = MirScreen(g, r); Unflipped(g, () => g.DrawImage(b, sr)); return; }
            Theme.Fill(g, r, 5 * S, Theme.Soft); string c = AppNet.Nice(app); c = c.Length > 0 ? c.Substring(0, 1).ToUpper(CultureInfo.CurrentCulture) : "?"; var s = g.MeasureString(c, Draw.fSmall); Txt(g, c, Draw.fSmall, sub, r.X + (r.Width - s.Width) / 2, r.Y + (r.Height - s.Height) / 2);
        }

        // ================================================================== the page
        // 1 Jan 2027 (Adeeb: "UX looks bad, UI as well"): one answer on the blue plate, as Home has, then what was noticed, then the
        // day and the apps, then the two things to ask. What is nothing isn't drawn: no rows of zeros, no line five times
        void PaintPrivacy(Graphics g)
        {
            g.TranslateTransform(privacyCanvas.AutoScrollPosition.X, privacyCanvas.AutoScrollPosition.Y);
            float x = 24 * S, y = 16 * S, w = privacyCanvas.ClientSize.Width - 48 * S, gap = 14 * S; Begin(privacyCanvas); var now = DateTime.Now; bool wide = w >= 860 * S;
            Again(privacyCanvas, L.T(pvBusy ? "Reading..." : "Check again"), pvBusy ? (Action)null : delegate { PvReadSoon(true); MsReadSoon(true); });
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (!Cfg.History || !Cfg.SecWatch) { MsLink(g, privacyCanvas, L.T("Watch my security is off - turn it on") + " ›", x, y, delegate { OpenSettingsAt("History & data"); }); y += 30 * S; }
                y = PvPlate(g, x, y, w, now, nowrap) + gap;
                y = PvUnusual(g, new RectangleF(x, y, w, 0), now, ink, muted, nowrap) + gap;
                float lw = wide ? (w - gap) * 0.54f : w, rx = wide ? x + lw + gap : x, rw = wide ? w - lw - gap : w;
                float midH = wide ? Math.Max(PvLinesH(), PvAppsH(now)) : 0; float b1 = PvTimeline(g, new RectangleF(x, y, lw, midH), now, ink, muted, nowrap), b2 = PvApps(g, new RectangleF(rx, wide ? y : b1 + gap, rw, midH), now, ink, muted, sub, nowrap); y = Math.Max(b1, b2) + gap;
                float tw = wide ? (w - gap) / 2 : w; float c1 = PvSite(g, new RectangleF(x, y, tw, 0), ink, muted, nowrap), c2 = PvDnsCard(g, new RectangleF(wide ? x + tw + gap : x, wide ? y : c1 + gap, tw, 0), ink, muted, nowrap); y = Math.Max(c1, c2) + gap;
                y = PvLists(g, new RectangleF(x, y, w, 0), ink, muted, nowrap) + 12 * S;
            }
            Need(privacyCanvas, y);
        }

        static string PvSpan(TimeSpan t) { int m = (int)Math.Round(t.TotalMinutes); return m < 1 ? L.T("under a minute") : m < 60 ? string.Format(L.T("{0} min"), m) : string.Format(L.T("{0} h {1} min"), m / 60, m % 60); }
        // the answer, the day's three strips and who used them, on the logo's blue
        float PvPlate(Graphics g, float x, float y, float w, DateTime now, StringFormat nowrap)
        {
            var week = now.AddDays(-7); var live = msSess.Where(s => s.Open).ToList(); var loc = msLoc.Where(u => u.Now).ToList(); bool cam = live.Any(s => s.Sense == "webcam"), mic = live.Any(s => s.Sense != "webcam");
            var who = live.Select(s => s.App).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); string many = string.Format(L.T("{0} apps"), who.Count), one = who.Count == 0 ? "" : who.Count == 1 ? who[0] : many;
            bool seeing = SecWatch.Watching; string head = !seeing ? L.T("Camera and microphone aren't being watched") : msVer < 0 ? L.T("Reading...") : who.Count > 0 ? string.Format(L.T(cam && mic ? "{0}: using your camera and microphone" : cam ? "{0}: using your camera" : "{0}: using your microphone"), one) : L.T("Nothing is using your camera or microphone");
            var last = msSess.Where(s => !s.Open && s.Stop >= week).OrderByDescending(s => s.Stop).FirstOrDefault();
            string line = !seeing ? L.T(Cfg.Paused && Cfg.History && Cfg.SecWatch ? "Recording is paused" : "Watch my security or History is off") : msVer < 0 ? "" : loc.Count > 0 ? string.Format(L.T("{0} is using your location"), loc[0].App) : who.Count > 0 ? string.Join(", ", who.Take(4)) : last == null ? L.T("No app used them in the last 7 days") : string.Format(L.T(last.Sense == "webcam" ? "Last: {0}, camera, {1}" : "Last: {0}, microphone, {1}"), last.App, MsWhen(last.Stop));
            var use = msSess.Where(s => s.Open || s.Stop >= week).GroupBy(s => s.App, StringComparer.OrdinalIgnoreCase).Select(z => new { App = z.Key, Cam = z.Any(s => s.Sense == "webcam"), Last = z.Max(s => s.Open ? now : s.Stop), Min = z.GroupBy(s => s.Sense).Max(q => q.Sum(s => ((s.Open ? now : s.Stop) - s.Start).TotalMinutes)) }).OrderByDescending(z => z.Last).Take(6).ToList();
            float ix = x + 24 * S, iw = w - 48 * S; var fh = Draw.Measure(head, Draw.fHero, 0).Width <= iw ? Draw.fHero : Draw.fBig; float hh = Draw.Measure(head, fh, (int)iw).Height, top = 18 * S + hh + (line == "" ? 0 : 24 * S) + 14 * S, h = top + 92 * S + (use.Count > 0 ? 42 * S : 0) + 14 * S;
            Color plate = OvPlate, on = OvInk, soft = Kit.Mix(plate, on, 0.16f); var r = new RectangleF(x, y, w, h); Theme.Fill(g, r, 20 * S, plate); if (Theme.HighContrast) Theme.Stroke(g, r, 20 * S, Theme.Line, 1);
            using (var ob = new SolidBrush(on)) using (var sb = new SolidBrush(OvSoftInk))
            {
                Txt(g, head, fh, ob, new RectangleF(ix - 3 * S, y + 18 * S, iw + 6 * S, hh + 6)); AccAt(privacyCanvas, Tuple.Create(head + ". " + line, Rectangle.Round(new RectangleF(ix, y + 14 * S, iw, hh + 30 * S)), (Action)null));
                if (line != "") Txt(g, line, Draw.fBody, sb, new RectangleF(ix, y + 20 * S + hh, iw, 22 * S), nowrap);
                // the strips: each name opens Windows' own switch for it
                var rows = new[] { new[] { "webcam", "Camera", "ms-settings:privacy-webcam" }, new[] { "microphone", "Microphone", "ms-settings:privacy-microphone" }, new[] { "location", "Location", "ms-settings:privacy-location" } };
                float lab = rows.Max(t => g.MeasureString(L.T(t[1]) + " ›", Draw.fSmall).Width) + 14 * S, sx = ix + lab, sw = iw - lab, ry = y + top; var day = now.Date; Func<DateTime, float> at = t => sx + sw * (float)Math.Max(0, Math.Min(1, (t - day).TotalMinutes / 1440));
                foreach (var t in rows)
                {
                    Txt(g, L.T(t[1]) + " ›", Draw.fSmall, ob, ix, ry - 1 * S); string go = t[2], sense = t[0]; ActNamed(privacyCanvas, new RectangleF(ix - 6 * S, ry - 5 * S, lab, 24 * S), delegate { SecFix(go); }, L.T(t[1]) + ": " + L.T("Windows' settings")); Theme.Fill(g, new RectangleF(sx, ry, sw, 14 * S), 4 * S, soft);
                    var bars = sense == "location" ? msLoc.Where(u => u.Now || u.At >= day).Select(u => new { A = u.Start >= day && u.Start <= (u.Now ? now : u.At) ? u.Start : u.Now ? now : u.At, B = u.Now ? now : u.At }).ToList() : msSess.Where(s => (s.Sense == "webcam") == (sense == "webcam") && (s.Open ? now : s.Stop) >= day).Select(s => new { A = s.Start, B = s.Open ? now : s.Stop }).ToList();
                    foreach (var b in bars) { float a0 = at(b.A); Theme.Fill(g, new RectangleF(a0, ry, Math.Max(4 * S, at(b.B) - a0), 14 * S), 3 * S, on); } ry += 24 * S;
                }
                for (int i = 0; i <= 24; i += 6) { string t = day.AddHours(i).ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture); float cw = g.MeasureString(t, Draw.fSmall).Width; Txt(g, t, Draw.fSmall, sb, i == 0 ? sx : i == 24 ? sx + sw - cw : sx + sw * i / 24 - cw / 2, ry - 2 * S); }
                float cx = ix, cy = y + top + 92 * S + 8 * S;
                foreach (var u in use)
                {
                    string t = u.App + " · " + PvSpan(TimeSpan.FromMinutes(u.Min)); float cw = g.MeasureString(t, Draw.fSmall).Width + 36 * S; if (cx + cw > x + w - 20 * S) break; var c = new RectangleF(cx, cy, cw, 28 * S); Theme.Fill(g, c, 14 * S, soft); Gly(g, u.Cam ? "camera" : "mic", new RectangleF(cx + 10 * S, cy + 7 * S, 14 * S, 14 * S), on);
                    Txt(g, t, Draw.fSmall, ob, cx + 28 * S, cy + 6 * S); string app = u.App; Act(privacyCanvas, c, delegate { OpenPassportByName(app); }, t + ", " + L.T("Last 7 days")); cx += cw + 8 * S;
                }
            }
            return r.Bottom;
        }

        // what was noticed in 7 days; apps that went online for the first time are one row, however many
        sealed class PvSeen { public DateTime T; public string Icon = "", Text = "", Sub = "", App = ""; }
        static List<PvSeen> PvSeenOf(List<AppNet.Ev> evs)
        {
            var l = evs.Where(e => e.Kind != "new").Select(e => new PvSeen { T = e.T, Icon = PvIcon(e.Kind), Text = PvSay(e), App = e.App }).ToList(); var fresh = evs.Where(e => e.Kind == "new").ToList();
            if (fresh.Count == 1) l.Add(new PvSeen { T = fresh[0].T, Icon = "internet", Text = PvSay(fresh[0]), App = fresh[0].App });
            else if (fresh.Count > 1) l.Add(new PvSeen { T = fresh.Max(e => e.T), Icon = "internet", Text = string.Format(L.T("{0} apps went online for the first time"), fresh.Count), Sub = string.Join(", ", fresh.Select(e => AppNet.Nice(e.App)).Distinct().Take(6)) });
            return l.OrderByDescending(z => z.T).Take(5).ToList();
        }
        float PvUnusual(Graphics g, RectangleF r, DateTime now, Brush ink, Brush muted, StringFormat nowrap)
        {
            var l = pv == null ? new List<PvSeen>() : PvSeenOf(pv.Evs); var chips = PvChips(now); bool seeing = SecWatch.Watching; float left = (float)(pv == null || !seeing ? 0 : pv.Began == DateTime.MinValue ? AppNet.LearnDays : AppNet.LearnDays - (now - pv.Began).TotalDays); bool learn = left > 0;
            r.Height = 48 * S + Math.Max(1, l.Count) * 44 * S + (chips.Count > 0 ? 44 * S : 6 * S); Kit.Box(g, r, 14 * S); float px = r.X + 16 * S, pw = r.Width - 32 * S, ry = r.Y + 46 * S;
            MsLabel(g, "pulse", L.T("Unusual activity"), px, r.Y + 14 * S); string note = learn && l.Count > 0 ? string.Format(L.T("Still learning, ready in {0} h"), Math.Ceiling(left * 24).ToString(CultureInfo.CurrentCulture)) : L.T("Observations, not warnings"); PvRight(g, note + " · " + L.T("Last 7 days"), Draw.fSmall, muted, r.Right - 16 * S, r.Y + 15 * S);
            if (l.Count == 0)
            {
                PvTile(g, learn || pv == null || !seeing ? "clock" : "shield", px, ry + 3 * S, learn || pv == null || !seeing ? 3 : 0); string t1 = !seeing ? L.T("Not being watched") : pv == null ? L.T("Reading...") : learn ? L.T("Learning what is normal for your apps") : L.T("Nothing unusual"), t2 = pv == null || !seeing ? "" : learn ? string.Format(L.T("Ready in {0} h. Until then nothing is called unusual."), Math.Ceiling(left * 24).ToString(CultureInfo.CurrentCulture)) : L.T("New countries, sudden connections and apps waking up would show here.");
                Txt(g, t1, Draw.fBodyB, ink, new RectangleF(px + 40 * S, ry - 1 * S, pw - 40 * S, 20 * S), nowrap); Txt(g, t2, Draw.fSmall, muted, new RectangleF(px + 40 * S, ry + 19 * S, pw - 40 * S, 18 * S), nowrap); ry += 44 * S;
            }
            foreach (var e in l)
            {
                PvTile(g, e.Icon, px, ry + 3 * S, 3); string t = MsWhen(e.T); float tm = g.MeasureString(t, Draw.fSmall).Width, tw = pw - 52 * S - tm; bool two = e.Sub != "";
                Txt(g, e.Text, Draw.fBodyB, ink, new RectangleF(px + 40 * S, ry + (two ? -1 : 7) * S, tw, 20 * S), nowrap); if (two) Txt(g, e.Sub, Draw.fSmall, muted, new RectangleF(px + 40 * S, ry + 19 * S, tw, 18 * S), nowrap); PvRight(g, t, Draw.fSmall, muted, r.Right - 16 * S, ry + 8 * S);
                string app = e.App; Act(privacyCanvas, new RectangleF(r.X + 8 * S, ry - 3 * S, r.Width - 16 * S, 40 * S), delegate { if (app == "") MsGo("changes"); else OpenPassportByName(AppNet.Nice(app)); }, e.Text + (two ? ": " + e.Sub : "")); ry += 44 * S;
            }
            if (chips.Count == 0) return r.Bottom; using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, px, ry, r.Right - 16 * S, ry); string nw = L.T("New this week"); Txt(g, nw, Draw.fSmall, muted, px, ry + 14 * S); float cx = px + g.MeasureString(nw, Draw.fSmall).Width + 12 * S;
            foreach (var c in chips) { float cw = g.MeasureString(c.Item2, Draw.fSmall).Width + 34 * S; if (cx + cw > r.Right - 12 * S) break; var q = new RectangleF(cx, ry + 8 * S, cw, 28 * S); Theme.Fill(g, q, 14 * S, Theme.Soft); Gly(g, c.Item1, new RectangleF(cx + 10 * S, q.Y + 7 * S, 14 * S, 14 * S), Theme.Muted); Txt(g, c.Item2, Draw.fSmall, ink, cx + 27 * S, q.Y + 6 * S); ActNamed(privacyCanvas, q, delegate { MsGo("changes"); }, nw + ": " + c.Item2); cx += cw + 8 * S; }
            return r.Bottom;
        }
        // what else is new, only where there is something: countries, ports, start-up items, first camera or microphone use
        List<Tuple<string, string>> PvChips(DateTime now)
        {
            var o = new List<Tuple<string, string>>(); if (pv == null) return o; var from = now.AddDays(-7); Func<string, int> n = s => pv.Week.Count(e => e.Text.IndexOf(s, StringComparison.Ordinal) > 0); Action<string, int, string, string> add = (icon, k, one, more) => { if (k > 0) o.Add(Tuple.Create(icon, k == 1 ? L.T(one) : string.Format(L.T(more), k))); };
            add("pin", pv.CcSince == DateTime.MinValue || pv.CcSince >= from ? 0 : pv.Apps.SelectMany(a => a.Cc).GroupBy(z => z.Key).Count(z => z.Min(v => v.Value) >= from), "1 country", "{0} countries"); add("port", n("is waiting for connections on port"), "1 open port", "{0} open ports"); add("play", pv.Week.Count(e => e.Kind == "startup"), "1 start-up item", "{0} start-up items");
            add("camera", n(" used the camera for the first"), "1 app on the camera", "{0} apps on the camera"); add("mic", n(" used the microphone for the first"), "1 app on the microphone", "{0} apps on the microphone"); return o;
        }

        float PvLinesH() { int n = pv == null ? 0 : pv.Lines.Count; return 96 * S + Math.Max(1, Math.Min(n, pvAllLines ? 60 : 9)) * 28 * S + (n > 9 ? 24 * S : 0); }
        // the apps to show: what is connected now, then what was last
        List<AppNet.App> PvAppList(DateTime now)
        {
            var d = pv ?? new PvData(); Func<string, int> nowN = n => { int v; return d.Now.TryGetValue(n, out v) ? v : 0; };
            return d.Now.Keys.Where(n => d.Apps.All(a => !a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).Select(n => new AppNet.App { Name = n, First = now, Last = now }).Concat(d.Apps).OrderByDescending(a => nowN(a.Name)).ThenByDescending(a => a.Last).Take(8).ToList();
        }
        float PvAppsH(DateTime now) { return 102 * S + Math.Max(1, PvAppList(now).Count) * 32 * S; }
        float PvTimeline(Graphics g, RectangleF r, DateTime now, Brush ink, Brush muted, StringFormat nowrap)
        {
            var all = pv == null ? new List<PvLine>() : pv.Lines; var l = all.Take(pvAllLines ? 60 : 9).ToList(); bool more = all.Count > 9; r.Height = Math.Max(r.Height, PvLinesH()); Kit.Box(g, r, 14 * S); float px = r.X + 16 * S, ry = r.Y + 46 * S;
            MsLabel(g, "clock", L.T("Privacy timeline"), px, r.Y + 14 * S); PvRight(g, L.T("Last 24 hours"), Draw.fSmall, muted, r.Right - 16 * S, r.Y + 14 * S);
            if (l.Count == 0) Txt(g, pv == null ? L.T("Reading...") : L.T("Nothing recorded in the last 24 hours"), Draw.fSmall, muted, px, ry + 2 * S);
            float tw = g.MeasureString(new DateTime(2000, 1, 1, 22, 58, 0).ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), Draw.fSmall).Width + 8 * S, lx = px + tw + 8 * S;
            if (l.Count > 1) using (var ln = new Pen(Theme.Line, Math.Max(1, S))) g.DrawLine(ln, lx, ry + 9 * S, lx, ry + (l.Count - 1) * 28 * S + 9 * S);
            foreach (var e in l)
            {
                Txt(g, e.T.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), Draw.fSmall, muted, px, ry + 1 * S); using (var b = new SolidBrush(e.Strong ? Theme.Blue : Theme.Card)) g.FillEllipse(b, lx - 4 * S, ry + 5 * S, 8 * S, 8 * S); using (var p = new Pen(e.Strong ? Theme.Blue : Theme.Grey, 1.4f * S)) g.DrawEllipse(p, lx - 4 * S, ry + 5 * S, 8 * S, 8 * S);
                Gly(g, e.Icon, new RectangleF(lx + 16 * S, ry + 1 * S, 15 * S, 15 * S), Theme.Muted); Txt(g, e.Text, e.Strong ? Draw.fBodyB : Draw.fBody, ink, new RectangleF(lx + 40 * S, ry - 1 * S, r.Right - 16 * S - lx - 40 * S, 20 * S), nowrap);
                string app = e.App == "" ? "" : AppNet.Nice(e.App); Act(privacyCanvas, new RectangleF(lx + 10 * S, ry - 5 * S, r.Right - lx - 18 * S, 28 * S), delegate { if (app == "") MsGo("changes"); else OpenPassportByName(app); }, e.Text); ry += 28 * S;
            }
            if (more) { MsLink(g, privacyCanvas, pvAllLines ? L.T("Show less") : string.Format(L.T("{0} more"), all.Count - l.Count) + " ›", px, r.Bottom - 66 * S, delegate { pvAllLines = !pvAllLines; privacyCanvas.Invalidate(); }); }
            Txt(g, L.T("Two things at the same time don't prove a link. A microphone in use doesn't mean its sound was sent."), Draw.fSmall, muted, new RectangleF(px, r.Bottom - 42 * S, r.Width - 32 * S, 36 * S));
            return r.Bottom;
        }

        float PvApps(Graphics g, RectangleF r, DateTime now, Brush ink, Brush muted, Brush sub, StringFormat nowrap)
        {
            var d = pv ?? new PvData(); int today = AppNet.DayOf(now); Func<string, int> nowN = n => { int v; return d.Now.TryGetValue(n, out v) ? v : 0; };
            var list = PvAppList(now); r.Height = Math.Max(r.Height, PvAppsH(now)); Kit.Box(g, r, 14 * S); float px = r.X + 16 * S, ry = r.Y + 66 * S, cN = r.Right - 16 * S, cB = cN - 62 * S, cH = cB - 84 * S - 60 * S;
            MsLabel(g, "internet", L.T("Apps online"), px, r.Y + 14 * S); MsLink(g, privacyCanvas, L.T("Connections") + " ›", r.Right - 16 * S - g.MeasureString(L.T("Connections") + " ›", Draw.fSmall).Width, r.Y + 13 * S, delegate { MsGo("conn"); });
            Txt(g, L.T("14 days"), Draw.fSmall, muted, cH, r.Y + 42 * S); PvRight(g, L.T("Unseen"), Draw.fSmall, muted, cB, r.Y + 42 * S); PvRight(g, L.T("Now"), Draw.fSmall, muted, cN, r.Y + 42 * S);
            if (list.Count == 0) Txt(g, pv == null ? L.T("Reading...") : L.T("No app is online"), Draw.fSmall, muted, px, ry + 4 * S);
            foreach (var a in list)
            {
                string nice = AppNet.Nice(a.Name); PvIco(g, a.Name, px, ry + 3 * S, sub); Txt(g, nice, Draw.fBodyB, ink, new RectangleF(px + 28 * S, ry + 3 * S, cH - px - 34 * S, 20 * S), nowrap);
                for (int i = 0; i < 14; i++) { var t = a.On(today - 13 + i); float h = t == null ? 2 * S : Math.Max(3 * S, 18 * S * Math.Min(1, t.On / 120f)); Theme.Fill(g, new RectangleF(cH + i * 5 * S, ry + 22 * S - h, 3.5f * S, h), 1 * S, t == null ? Theme.Track : Theme.Blue); }
                int n = nowN(a.Name); double un = AppNet.Unseen(new[] { a }); string bs = double.IsNaN(un) ? "–" : Math.Round(un).ToString(CultureInfo.CurrentCulture) + "%"; PvRight(g, bs, Draw.fSmall, muted, cB, ry + 5 * S); PvRight(g, n.ToString(CultureInfo.CurrentCulture), Draw.fBodyB, n > 0 ? ink : muted, cN, ry + 3 * S);
                ActNamed(privacyCanvas, new RectangleF(r.X + 8 * S, ry - 1 * S, r.Width - 16 * S, 30 * S), delegate { OpenPassportByName(nice); }, nice + " " + n); ry += 32 * S;
            }
            Txt(g, L.T("Unseen: online while its window was closed or behind."), Draw.fSmall, muted, new RectangleF(px, r.Bottom - 28 * S, r.Width - 32 * S, 18 * S), nowrap); return r.Bottom;
        }

        const float PvTools = 206;   /* the two cards of the last row are as tall as each other */
        float PvSite(Graphics g, RectangleF r, Brush ink, Brush muted, StringFormat nowrap)
        {
            r.Height = PvTools * S; Kit.Box(g, r, 14 * S); float px = r.X + 16 * S, pw = r.Width - 32 * S; MsLabel(g, "route", L.T("Is this site a tracker?"), px, r.Y + 14 * S);
            if (pvBox == null)
            {
                pvBox = new RoundBox((int)(200 * S), Draw.fInput, "example.com"); pvBox.Ground = () => Theme.Card; pvBox.Box.MaxLength = 300; pvBox.Box.AccessibleName = L.T("Is this site a tracker?");
                pvBox.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; e.Handled = true; PvCheck(); } else if (e.KeyCode == Keys.Escape && pvBox.Box.Text != "") { e.SuppressKeyPress = true; e.Handled = true; pvBox.Box.Text = ""; pvAns = null; privacyCanvas.Invalidate(); } };
                privacyCanvas.Controls.Add(pvBox);
            }
            string ck = L.T("Check"); float bw = Math.Max(72 * S, g.MeasureString(ck, Draw.fBtn).Width + 28 * S); var field = MirRect(privacyCanvas, new RectangleF(px, r.Y + 46 * S, pw - bw - 8 * S, 36 * S));
            var fb = new Rectangle((int)field.X + privacyCanvas.AutoScrollPosition.X, (int)field.Y + privacyCanvas.AutoScrollPosition.Y, (int)field.Width, (int)field.Height); if (pvBox.Bounds != fb) pvBox.Bounds = fb; if (!pvBox.Visible) pvBox.Visible = true;
            var br = new RectangleF(r.Right - 16 * S - bw, r.Y + 46 * S, bw, 35 * S); PvBtn(g, br, pvAsking ? "..." : ck, true, PvCheck); float ry = r.Y + 98 * S; var a = pvAns;
            if (a == null) { Txt(g, L.T("Type a site. It is looked up on this PC and sent nowhere."), Draw.fSmall, muted, new RectangleF(px, ry, pw, 40 * S)); return r.Bottom; }
            if (a.Is < 0) { Txt(g, L.T("That isn't a site's name. Try example.com."), Draw.fSmall, muted, new RectangleF(px, ry, pw, 40 * S)); return r.Bottom; }
            int lv = a.Is == 1 ? 1 : a.Is == 2 ? 0 : 3; PvTile(g, a.Is == 1 ? "warn" : a.Is == 2 ? "shield" : "internet", px, ry, lv);
            Txt(g, a.Is == 1 ? a.From == "you" ? L.T("You marked it as a tracker") : L.T("Known tracker") : a.Is == 2 ? L.T("You said it isn't a tracker") : L.T("On no list here"), Draw.fBodyB, ink, new RectangleF(px + 38 * S, ry - 1 * S, pw - 38 * S, 20 * S), nowrap);
            string l2 = a.Rule == "" ? a.Host : a.Rule + (a.Owner == "" ? "" : " · " + a.Owner + " · " + L.T(a.Kind == "ads" ? "ads" : "visitor statistics")); Txt(g, l2, Draw.fSmall, muted, new RectangleF(px + 38 * S, ry + 19 * S, pw - 38 * S, 18 * S), nowrap);
            string listSay = L.T("HaGeZi Light list") + (a.At == DateTime.MinValue ? "" : " · " + string.Format(L.T("updated {0}"), a.At.ToString("d MMM yyyy", CultureInfo.CurrentCulture)));
            string src = a.From == "you" ? L.T("your own list") : a.From == "built" ? L.T("AdeeboMeter's built-in list") : a.From == "list" ? listSay : a.List ? L.T("built-in list") + ", " + listSay : L.T("only the built-in list was checked");
            Txt(g, L.T("Source") + ": " + src, Draw.fSmall, muted, new RectangleF(px, ry + 46 * S, pw, 18 * S), nowrap); if (a.Is == 0) Txt(g, L.T("Not being listed doesn't prove it is harmless."), Draw.fSmall, muted, new RectangleF(px, ry + 64 * S, pw, 18 * S), nowrap);
            float ly = r.Bottom - 30 * S; string h = a.Host, rule = a.Rule; if (a.From == "you") MsLink(g, privacyCanvas, L.T("Remove my mark"), px, ly, delegate { PvMark(rule, null); }); else if (a.Is == 1) MsLink(g, privacyCanvas, L.T("It isn't a tracker"), px, ly, delegate { PvMark(h, false); }); else MsLink(g, privacyCanvas, L.T("Mark as a tracker"), px, ly, delegate { PvMark(h, true); });
            return r.Bottom;
        }
        void PvBtn(Graphics g, RectangleF r, string t, bool main, Action go) { var c = Kit.Btn(g, r, main); using (var b = new SolidBrush(c)) { var s = g.MeasureString(t, Draw.fBtn); Txt(g, t, Draw.fBtn, b, r.X + (r.Width - s.Width) / 2, r.Y + (r.Height - s.Height) / 2); } Act(privacyCanvas, r, go, t); }

        float PvDnsCard(Graphics g, RectangleF r, Brush ink, Brush muted, StringFormat nowrap)
        {
            r.Height = PvTools * S; Kit.Box(g, r, 14 * S); float px = r.X + 16 * S, pw = r.Width - 32 * S, ry = r.Y + 72 * S; var d = Trackers.Last; MsLabel(g, "dns", L.T("What your DNS blocks"), px, r.Y + 14 * S); bool bad = d != null && d.Err != "";
            Txt(g, d == null ? L.T("Not tested yet") : string.Format(L.T("Tested {0}"), MsWhen(d.At)) + (d.Server == "" ? "" : " · " + d.Server), Draw.fSmall, muted, new RectangleF(px, r.Y + 42 * S, pw, 18 * S), nowrap);
            if (bad) Txt(g, L.T("Your DNS server didn't answer a plain question, so nothing can be said about what it blocks."), Draw.fSmall, muted, new RectangleF(px, ry, pw, 60 * S));
            else
            {
                var cats = d == null ? Trackers.Cats() : d.Cats; bool two = pw >= 420 * S; float cw = two ? (pw - 24 * S) / 2 : pw; int n = 0;
                foreach (var c in cats)
                {
                    float cx = px + (two && n % 2 == 1 ? cw + 24 * S : 0), cy = ry + (two ? n / 2 : n) * (two ? 38 : 26) * S; n++; Gly(g, c.Icon, new RectangleF(cx, cy + 4 * S, 16 * S, 16 * S), Theme.Muted); string s = d == null ? "" : c.Say; float pill = cx + cw;
                    if (s == "") PvRight(g, "–", Draw.fSmall, muted, pill, cy + 3 * S); else pill = PvPill(g, s == "blocks" ? L.T("Blocks") : s == "some" ? L.T("Blocks some") : s == "open" ? L.T("Doesn't block") : L.T("Couldn't tell"), s == "blocks" || s == "some" ? 0 : 3, cx + cw, cy);
                    Txt(g, L.T(c.Title) + (c.Sure && s != "" && s != "unknown" ? "  " + string.Format(L.T("{0} of {1}"), c.Blocked, c.Blocked + c.Open) : ""), Draw.fSmall, ink, new RectangleF(cx + 24 * S, cy + 3 * S, Math.Max(20 * S, pill - cx - 32 * S), 18 * S), nowrap);
                }
            }
            string bt = pvDnsBusy ? L.T("Testing...") : L.T("Test my DNS"); float bw = g.MeasureString(bt, Draw.fBtn).Width + 28 * S; PvBtn(g, new RectangleF(px, r.Bottom - 46 * S, bw, 32 * S), bt, d == null, PvDns);
            Txt(g, L.T("Asks only your own DNS server."), Draw.fSmall, muted, new RectangleF(px + bw + 10 * S, r.Bottom - 40 * S, pw - bw - 10 * S, 18 * S), nowrap); return r.Bottom;
        }

        // the lists behind the answers, and your own marks: one quiet line, not a card of settings
        float PvLists(Graphics g, RectangleF r, Brush ink, Brush muted, StringFormat nowrap)
        {
            var mine = Trackers.Mine(); r.Height = (mine.Count > 0 ? 118 : 78) * S; Kit.Box(g, r, 14 * S); float px = r.X + 16 * S, right = r.Right - 16 * S, ry = r.Y + 14 * S; MsLabel(g, "database", L.T("Lists & exceptions"), px, ry);
            DateTime at; bool have = Trackers.HaveList(out at), on = Cfg.TrackList; string t = Policy.NoOnline ? L.T("Turned off by your IT team") : !on ? L.T("Off. About 2 MB, once a week.") : Trackers.Busy ? L.T("Getting it...") : have ? (pvListN > 0 ? pvListN.ToString("N0", CultureInfo.CurrentCulture) + " · " : "") + string.Format(L.T("updated {0}"), at.ToString("d MMM yyyy", CultureInfo.CurrentCulture)) : Trackers.LastError != "" ? L.T("Couldn't get it. Tried again later.") : L.T("Waiting");
            if (!Policy.NoOnline) { string b = on ? L.T("Turn off") : L.T("Turn on"); float bw = g.MeasureString(b, Draw.fBtn).Width + 26 * S; PvBtn(g, new RectangleF(right - bw, r.Y + 22 * S, bw, 32 * S), b, false, delegate { PvList(!on); }); right -= bw + 16 * S; }
            string who = L.T("Who makes it, and its licence") + " ›"; float ww = g.MeasureString(who, Draw.fSmall).Width; if (right - ww > px + 300 * S) { MsLink(g, privacyCanvas, who, right - ww, r.Y + 30 * S, delegate { Crash.OpenUrl("https://github.com/hagezi/dns-blocklists"); }); right -= ww + 16 * S; }
            Txt(g, string.Format(L.T("{0} well-known names"), Trackers.Built.Length) + " + " + L.T("HaGeZi Light list") + ": " + t, Draw.fSmall, muted, new RectangleF(px, r.Y + 42 * S, right - px, 18 * S), nowrap);
            if (mine.Count == 0) return r.Bottom; float cx = px, cy = r.Y + 76 * S; string x1 = L.T("Remove");
            foreach (var m in mine.Take(8)) { string h = m.Key, s = h + " · " + (m.Value ? L.T("tracker") : L.T("not a tracker")); float a = g.MeasureString(s, Draw.fSmall).Width, b = g.MeasureString(x1, Draw.fSmall).Width, cw = a + b + 30 * S; if (cx + cw > r.Right - 12 * S) break; Theme.Fill(g, new RectangleF(cx, cy, cw, 28 * S), 14 * S, Theme.Soft); Txt(g, s, Draw.fSmall, ink, cx + 10 * S, cy + 6 * S); MsLink(g, privacyCanvas, x1, cx + a + 18 * S, cy + 6 * S, delegate { PvMark(h, null); }); cx += cw + 8 * S; }
            return r.Bottom;
        }

        // ================================================================== an app's own record, on its passport
        AppPassport.P passNetOf; int passNetVer = -1; List<Tuple<string, string, string>> passNet = new List<Tuple<string, string, string>>();
        // label, value, how sure: "seen" by this PC, "likely" (a registry's or a list's word), "unknown"
        internal static List<Tuple<string, string, string>> PvRecord(List<AppNet.App> mine, DateTime loc, bool cc, DateTime now)
        {
            var o = new List<Tuple<string, string, string>>(); Action<string, string, string> add = (a, b, c) => o.Add(Tuple.Create(L.T(a), b, c)); string none = L.T("not seen online yet"); bool any = mine.Count > 0;
            Func<DateTime, string> when = t => t.Date == now.Date ? t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : t.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
            add("First seen online", any ? when(mine.Min(a => a.First)) : none, any ? "seen" : "unknown"); add("Last connection", any ? when(mine.Max(a => a.Last)) : none, any ? "seen" : "unknown");
            int n = mine.SelectMany(a => a.Dest.Keys).Distinct().Count(); add("Different addresses in 30 days", any ? n.ToString(CultureInfo.CurrentCulture) + (mine.Any(a => a.Dest.Count >= AppNet.DestCap) ? "+" : "") : "–", any ? "seen" : "unknown");
            var lands = mine.SelectMany(a => a.Cc.Keys).Distinct().Select(AppNet.Land).OrderBy(z => z).ToList(); add("Countries", lands.Count > 0 ? string.Join(", ", lands.Take(4)) + (lands.Count > 4 ? " +" + (lands.Count - 4) : "") : cc ? "–" : L.T("country lists are off"), lands.Count > 0 ? "likely" : "unknown");
            var trk = mine.SelectMany(a => a.Trk.Keys).Distinct().ToList(); bool named = mine.Any(a => a.Named > 0); add("Known trackers", trk.Count > 0 ? string.Join(", ", trk.Take(2)) + (trk.Count > 2 ? " +" + (trk.Count - 2) : "") : named ? L.T("none among the names seen") : L.T("Windows hides the site names"), trk.Count > 0 || named ? "likely" : "unknown");
            double un = AppNet.Unseen(mine); add("Online while unseen", double.IsNaN(un) ? "–" : Math.Round(un).ToString(CultureInfo.CurrentCulture) + "%", double.IsNaN(un) ? "unknown" : "seen");
            add("Location last used", loc == DateTime.MinValue ? L.T("no use on record") : when(loc), "seen"); return o;
        }
        float PassOnline(Graphics g, RectangleF r, AppPassport.P p, Brush ink, Brush muted, StringFormat nowrap)
        {
            if (passNetOf != p || passNetVer != AppNet.Ver)
            {
                passNetOf = p; passNetVer = AppNet.Ver; var mine = AppNet.Apps().Where(a => AppPassport.Mine(p, a.Name)).ToList(); var loc = msLoc.Where(u => AppPassport.Mine(p, u.App)).Select(u => u.Now ? DateTime.Now : u.At).DefaultIfEmpty(DateTime.MinValue).Max();
                passNet = PvRecord(mine, loc, Cfg.WorldCc, DateTime.Now);
            }
            r.Height = 52 * S + passNet.Count * 30 * S; Kit.Box(g, r, 14 * S); MsLabel(g, "pulse", L.T("Online record"), r.X + 16 * S, r.Y + 14 * S); float ry = r.Y + 42 * S;
            foreach (var t in passNet)
            {
                using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, r.X + 16 * S, ry, r.Right - 16 * S, ry); Txt(g, t.Item1, Draw.fSmall, ink, new RectangleF(r.X + 16 * S, ry + 7 * S, r.Width * 0.38f, 18 * S), nowrap);
                string s = t.Item3 == "seen" ? L.T("seen") : t.Item3 == "likely" ? L.T("likely") : L.T("unknown"); float at = PvPill(g, s, t.Item3 == "seen" ? 0 : t.Item3 == "likely" ? 1 : 3, r.Right - 16 * S, ry + 4 * S);
                float vw = Math.Min(g.MeasureString(t.Item2, Draw.fBodyB).Width + 2, at - 10 * S - r.X - 16 * S - r.Width * 0.38f); Txt(g, t.Item2, Draw.fBodyB, t.Item3 == "unknown" ? muted : ink, new RectangleF(at - 10 * S - vw, ry + 6 * S, vw, 20 * S), nowrap); ry += 30 * S;
            }
            return r.Bottom;
        }
    }
}
