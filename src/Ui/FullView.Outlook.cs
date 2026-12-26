// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== Outlook (1.1.6)
    // The weather, your network and this PC: how things are now, and what the last few days say about the next one. Every
    // line of "the next day, in short" names what it's based on; with too little history it says so instead of guessing.
    // Nothing new is measured: the weather is the forecast AdeeboMeter already fetches (when Weather is on), the rest is
    // History and the live monitor.
    sealed partial class FullView
    {
        Panel outlookPage; DB outlookCanvas; string outlookKey = "";
        Panel BuildOutlookPage()
        {
            outlookPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Visible = false };
            outlookCanvas = new DB { Name = "outlookCanvas", Dock = DockStyle.Fill, BackColor = Theme.Bg, AutoScroll = true };
            outlookCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintOutlook(e.Graphics); }; Wire(outlookCanvas);
            outlookPage.Controls.Add(outlookCanvas);
            return outlookPage;
        }
        void OutlookTick()
        {
            if (tab != "outlook" || outlookCanvas == null) return;
            // 28 Nov (perf): the old key used the sample's object hash - new every second - so the whole page redrew every second.
            // Now the whole page when the minute or the slow data changes; otherwise only the two live cards (network, this PC)
            string k = DateTime.Now.Minute + "|" + System.Threading.Interlocked.Read(ref LineHours.Ver) + "|" + System.Threading.Interlocked.Read(ref Sports.Ver);
            if (k != outlookKey) { outlookKey = k; olLiveKey = ""; outlookCanvas.Invalidate(); return; }
            // 29 Nov: the two live cards only when a number on them changed - drawn every tick, they read 2.5 pages in 5 s idle
            // (the self-test's limit) on a quiet PC
            string lk; lock (M.L) { var h = M.NetPing.Values(30); lk = R0(M.GwPing.Avg(10)) + "|" + R0(M.NetPing.Avg(10)) + "|" + R0(M.Loss.Avg(20) * 1000) + "|" + R0(M.Cpu.Avg(10)) + "|" + R0(M.Mem.Last) + "|" + h.Length + "|" + (h.Length > 0 ? R0(h[h.Length - 1]) : ""); }
            lk += "|" + OlFree(); try { lk += "|" + SystemInformation.PowerStatus.BatteryLifePercent.ToString(CultureInfo.InvariantCulture); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (lk == olLiveKey) return; olLiveKey = lk;
            if (!RedrawSpots(outlookCanvas, "ol.live")) outlookCanvas.Invalidate();   /* not painted yet: the page draws them */
        }
        static string R0(double v) { return double.IsNaN(v) ? "-" : Math.Round(v).ToString(CultureInfo.InvariantCulture); }
        string olLiveKey = "";   /* what the live cards showed */
        void OlText(Graphics g, string t, Font f, Color c, float x, float y) { using (var b = new SolidBrush(c)) g.DrawString(t, f, b, x, y); }
        // words kept inside a box: on one line that ends in "…", or on as many as they need
        void OlTextIn(Graphics g, string t, Font f, Color c, RectangleF r, bool one) { using (var b = new SolidBrush(c)) using (var sf = new StringFormat { FormatFlags = one ? StringFormatFlags.NoWrap : 0, Trimming = StringTrimming.EllipsisCharacter }) g.DrawString(t, f, b, r, sf); }
        void OlTextR(Graphics g, string t, Font f, Color c, float right, float y) { var s = g.MeasureString(t, f); using (var b = new SolidBrush(c)) g.DrawString(t, f, b, right - s.Width, y); }
        RectangleF OlChip(Graphics g, string t, float right, float y, int lv)
        {
            var s = g.MeasureString(t, Draw.fTiny); var r = new RectangleF(right - s.Width - 20 * S, y, s.Width + 20 * S, 24 * S);
            Theme.Fill(g, r, 12 * S, lv == 3 ? Theme.Soft : Theme.LvSoft(lv)); using (var b = new SolidBrush(lv == 3 ? Theme.Sub : Theme.LvText(lv))) g.DrawString(t, Draw.fTiny, b, r.X + 10 * S, r.Y + (r.Height - s.Height) / 2);
            return r;
        }

        void PaintOutlook(Graphics g)
        {
            g.TranslateTransform(outlookCanvas.AutoScrollPosition.X, outlookCanvas.AutoScrollPosition.Y);
            Begin(outlookCanvas);
            float x = 24 * S, y = 20 * S, w = outlookCanvas.ClientSize.Width - 48 * S;
            y = PaintOutlookBody(g, outlookCanvas, x, y, w, true);
            y = PaintWidgetSuggest(g, outlookCanvas, x, y, w, "weather", "Today's weather in the corner, next to your connection.");
            Need(outlookCanvas, y);
        }
        // the Outlook itself - on its own page and on Home (22 Nov: "everything should be in the page")
        float PaintOutlookBody(Graphics g, Control oc, float x, float y, float w, bool own)
        {
            int days = 0; double[] byHour = null; if (Cfg.History) byHour = LineHours.ByHour(out days);
            // the header: title, place, updated, refresh
            string place = Weather.Active ? Weather.PlaceName() : L.T("Choose a place for the weather");
            var ps = g.MeasureString(place, Draw.fBtn); bool lean = own && SideLook;   /* 25 Dec: the name is in the top line - the place starts the page */
            var pr = new RectangleF(lean ? x : x + w - ps.Width - 40 * S - 120 * S, lean ? y : y + 8 * S, ps.Width + 40 * S, 40 * S);
            if (own) Kit.Header(g, x, y, Math.Min(w * 0.62f, pr.X - x - 14 * S), NavIcon("outlook"), "Outlook", "The weather, your network and this PC: how things are now, and what the last few days say about the next one.", "home"); else using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("OUTLOOK  ·  NOW AND NEXT"), Draw.fTiny, mb, x, y + 18 * S);
            Kit.Box(g, pr, 10 * S);
            Kit.Icon(g, "dest", new RectangleF(pr.X + 10 * S, pr.Y + 11 * S, 18 * S, 18 * S), Theme.Blue); OlText(g, place, Draw.fBtn, Theme.Ink, pr.X + 32 * S, pr.Y + (pr.Height - ps.Height) / 2);
            ActNamed(oc, pr, delegate { var p = PickPlace(); if (p != null) { Cfg.WeatherPlace = Weather.Line(p); Cfg.WeatherOn = true; Weather.Forget(); Cfg.Save(); Weather.Fetch(); oc.Invalidate(); }   /* 19 Dec (T75-2): the same as the Weather page - the old place's forecast goes, the new one is asked for */ }, place);
            DateTime fw = Weather.Active ? Weather.Fetched : DateTime.MinValue;   /* hunt-5: when the forecast was fetched, not when this was painted */
            OlText(g, fw > DateTime.MinValue ? L.T("Updated") + " " + fw.ToLocalTime().ToString(fw.ToLocalTime().Date == DateTime.Today ? "t" : AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture) : "", Draw.fSmall, Theme.Muted, pr.Right + 12 * S, pr.Y + 12 * S);
            if (own && Weather.Active && oc is DB)   /* 21 Dec (Adeeb: "Check again ... needs to be visible"): the kept forecast fetched again, the same blue box as every page */
            { string ca = L.T("Check again"); float cbw = g.MeasureString(ca, Draw.fBody).Width + 28 * S; var cb = AgainBtn(g, ca, x + w - cbw, lean ? y + 4 * S : y + 52 * S); Act(oc, cb, delegate { Weather.Fetch(); oc.Invalidate(); }, ca); }
            y += (lean ? 54 : 86) * S;

            // row 1: weather now | your network | this PC
            float cw = (w - 32 * S) / 3, ch = 228 * S;
            var hours = Weather.Active ? Weather.Ahead(DateTime.UtcNow, 72) : new List<Weather.Hour>(); var now = hours.FirstOrDefault();
            var wr = new RectangleF(x, y, cw, ch); Kit.Box(g, wr);
            OlText(g, L.T("Weather"), Draw.fName, Theme.Ink, x + 20 * S, y + 16 * S); OlTextR(g, "Open-Meteo", Draw.fSmall, Theme.Muted, wr.Right - 20 * S, y + 20 * S);
            if (now == null) using (var sb = new SolidBrush(Theme.Sub)) g.DrawString(Weather.Active ? L.T("The forecast is on its way...") : Policy.NoOnline ? L.T("Weather is off: your IT team turned online lookups off.") : L.T("Choose a place to see its forecast."), Draw.fBody, sb, new RectangleF(x + 20 * S, y + 56 * S, cw - 40 * S, 120 * S));
            else
            {
                Paper.WeatherGlyph(g, now.Code, new RectangleF(x + 18 * S, y + 52 * S, 72 * S, 72 * S), Weather.DayAt(now.Utc));
                OlText(g, Weather.Temp(now.Temp), Draw.fHero, Theme.Ink, x + 100 * S, y + 54 * S);
                OlText(g, L.T(Weather.Words(now.Code)) + " · " + L.T("feels like") + " " + Weather.Temp(now.Feels), Draw.fSmall, Theme.Sub, x + 100 * S, y + 104 * S);
                var day = hours.Where(h => h.Utc < DateTime.UtcNow.AddHours(24)).ToList(); var wet = day.Where(h => h.Pop >= 0).OrderByDescending(h => h.Pop).FirstOrDefault();
                float dy = y + 142 * S;
                foreach (var kv in new[] { new[] { L.T("Rain chance, next 24 h"), wet == null ? "-" : wet.Pop + "% " + L.T("around") + " " + wet.Utc.ToLocalTime().ToString(AdeeboMeter.Draw.Loc("h tt"), CultureInfo.CurrentCulture) }, new[] { L.T("Humidity"), now.Hum < 0 ? "-" : now.Hum + "%" }, new[] { L.T("Wind"), double.IsNaN(now.Wind) ? "-" : now.Wind.ToString("0", CultureInfo.CurrentCulture) + " km/h" + (now.WindFrom >= 0 ? " " + L.T("from the") + " " + L.T(Compass(now.WindFrom)) : "") } })
                { OlText(g, kv[0], Draw.fSmall, Theme.Muted, x + 20 * S, dy); OlTextR(g, kv[1], Draw.fBodyB, Theme.Ink, wr.Right - 20 * S, dy - 1 * S); dy += 26 * S; }
            }
            // your network | this PC: kept live on their own by OutlookTick (perf hunt M3: a spot that paints itself, not the whole
            // Outlook for two cards) - only on the page itself; Home's copy is drawn with Home
            int clv = PaintOlLive(g, x + cw + 16 * S, y, cw, ch);
            if (oc == outlookCanvas) { float lx = x + cw + 16 * S, ly = y; LiveSpot(oc, "ol.live", new RectangleF(lx, ly, 2 * cw + 16 * S, ch), oc.BackColor, gg => PaintOlLive(gg, lx, ly, cw, ch)); }
            y += ch + 16 * S;

            // row 2: next 12 hours | three days
            if (hours.Count > 0)
            {
                float lw = (w - 16 * S) * 0.64f; var hr = new RectangleF(x, y, lw, 150 * S); Kit.Box(g, hr);
                OlText(g, L.T("Next 12 hours"), Draw.fName, Theme.Ink, x + 20 * S, y + 16 * S);
                var twelve = hours.Take(12).ToList(); float tw = (lw - 40 * S - 11 * 6 * S) / 12;
                for (int i = 0; i < twelve.Count; i++)
                {
                    var h = twelve[i]; var tr = new RectangleF(x + 20 * S + i * (tw + 6 * S), y + 50 * S, tw, 84 * S);
                    if (i == 0) { Theme.Fill(g, tr, 10 * S, Theme.BlueSoft); Theme.Stroke(g, tr, 10 * S, Theme.Blue, 1); } else Theme.Stroke(g, tr, 10 * S, Theme.Line2, 1);
                    string t = i == 0 ? L.T("Now") : h.Utc.ToLocalTime().ToString(AdeeboMeter.Draw.Loc("h tt"), CultureInfo.CurrentCulture); var ts = g.MeasureString(t, Draw.fTiny); OlText(g, t, Draw.fTiny, i == 0 ? Theme.BlueDark : Theme.Muted, tr.X + (tr.Width - ts.Width) / 2, tr.Y + 8 * S);
                    var tt = Weather.TempShort(h.Temp); var tz = g.MeasureString(tt, Draw.fBodyB); OlText(g, tt, Draw.fBodyB, Theme.Ink, tr.X + (tr.Width - tz.Width) / 2, tr.Y + 30 * S);
                    var pp = h.Pop < 0 ? "" : h.Pop + "%"; var pz = g.MeasureString(pp, Draw.fTiny); OlText(g, pp, Draw.fTiny, h.Pop >= 50 ? Theme.BlueDark : Theme.Muted, tr.X + (tr.Width - pz.Width) / 2, tr.Y + 58 * S);
                }
                var dr = new RectangleF(x + lw + 16 * S, y, w - lw - 16 * S, 150 * S); Kit.Box(g, dr);
                OlText(g, L.T("Three days"), Draw.fName, Theme.Ink, dr.X + 20 * S, y + 16 * S);
                float dy2 = y + 52 * S;
                foreach (var grp in hours.GroupBy(h => h.Utc.ToLocalTime().Date).Take(3))
                {
                    var l = grp.ToList(); double hi = l.Where(h => !double.IsNaN(h.Temp)).Select(h => h.Temp).DefaultIfEmpty(double.NaN).Max(), lo = l.Where(h => !double.IsNaN(h.Temp)).Select(h => h.Temp).DefaultIfEmpty(double.NaN).Min(); int pop = l.Max(h => h.Pop);
                    OlText(g, grp.Key == DateTime.Today ? L.T("Today") : grp.Key.ToString(AdeeboMeter.Draw.Loc("dddd"), CultureInfo.CurrentCulture), Draw.fBodyB, Theme.Ink, dr.X + 20 * S, dy2);
                    OlText(g, Weather.TempShort(hi) + " / " + Weather.TempShort(lo), Draw.fBody, Theme.Sub, dr.X + dr.Width * 0.45f, dy2); OlTextR(g, pop < 0 ? "-" : pop + "%", Draw.fBodyB, pop >= 50 ? Theme.BlueDark : Theme.Muted, dr.Right - 20 * S, dy2);
                    dy2 += 30 * S;
                }
                y += 166 * S;
            }

            // row 3: when your internet is slowest | coming up
            // 26 Dec: both cards are as tall as what they say - with a day of history they were two empty boxes
            bool chart = Cfg.History && byHour != null && days >= 5; float lw3 = (w - 16 * S) * 0.64f, rh3 = chart || !Cfg.History && lw3 < 560 * S ? 210 * S : 112 * S; int soonN = OlSoonCount(hours); rh3 = Math.Max(rh3, soonN == 0 ? 0 : (62 + 50 * soonN) * S);
            var sr = new RectangleF(x, y, lw3, rh3); Kit.Box(g, sr);
            OlText(g, L.T("When your internet is slowest"), Draw.fName, Theme.Ink, x + 20 * S, y + 16 * S);
            if (chart || !Cfg.History) OlTextR(g, Cfg.History ? days + " " + L.T("days of History on this PC") : L.T("History is off"), Draw.fSmall, Theme.Muted, sr.Right - 20 * S, y + 20 * S);
            if (!Cfg.History) using (var sb = new SolidBrush(Theme.Sub)) g.DrawString(L.T("Turn on History in Settings: AdeeboMeter writes one line a minute on this PC, and this chart is made from it."), Draw.fBody, sb, new RectangleF(x + 20 * S, y + 60 * S, lw3 - 40 * S, 60 * S));
            else if (byHour == null) OlText(g, L.T("Reading your history..."), Draw.fBody, Theme.Muted, x + 20 * S, y + 60 * S);
            else if (days < 5)   /* R2-075: the same 5 days the rest of the page waits for */
            {
                OlTextIn(g, L.F("Day {0} of 5. The chart needs 5 days.", days), Draw.fBody, Theme.Sub, new RectangleF(x + 20 * S, y + 46 * S, lw3 - 40 * S, 22 * S), true);
                var pt = new RectangleF(x + 22 * S, y + 80 * S, lw3 - 44 * S, 6 * S); Theme.Fill(g, pt, 3 * S, Theme.Track); if (days > 0) Theme.Fill(g, new RectangleF(pt.X, pt.Y, pt.Width * days / 5f, pt.Height), 3 * S, Theme.BlueLine);
            }
            else
            {
                string words = LineHours.SlowWords(byHour, days);
                using (var sb = new SolidBrush(Theme.Sub)) g.DrawString(words ?? L.T("No hour stands out: your line is about as quick all day."), Draw.fBody, sb, new RectangleF(x + 20 * S, y + 44 * S, lw3 - 40 * S, 24 * S));
                var bars = new RectangleF(x + 20 * S, y + 76 * S, lw3 - 40 * S, 100 * S); double mx = byHour.Where(v => !double.IsNaN(v)).DefaultIfEmpty(1).Max();   /* R2-176: the unused "worst hour" is gone */
                float bw = bars.Width / 24;
                for (int i = 0; i < 24; i++) { if (double.IsNaN(byHour[i])) continue; float bh = (float)(byHour[i] / mx) * bars.Height; Theme.Fill(g, new RectangleF(bars.X + i * bw + 1.5f * S, bars.Bottom - bh, bw - 3 * S, bh), 2 * S, byHour[i] >= mx * 0.8 ? Theme.Blue : Kit.Mix(Theme.Card, Theme.Blue, 0.4f)); }
                for (int i = 0; i <= 24; i += 6) OlText(g, LineHours.Clock(i % 24), Draw.fTiny, Theme.Muted, Math.Min(bars.X + i * bw, bars.Right - 40 * S), bars.Bottom + 6 * S);
            }
            var ur = new RectangleF(x + lw3 + 16 * S, y, w - lw3 - 16 * S, rh3); Kit.Box(g, ur); float ux = ur.X;
            /* review 1.1.6 U2 #5: Toronto only "keeps the same hours" when its next session is New York's - not on a US- or Canada-only holiday */
            Func<Tuple<DateTime, DateTime>, string> TsxLine = nys => { var tsx = MarketData.Exchanges.FirstOrDefault(e => e.Name == "Toronto"); var ts = tsx == null ? null : MarketData.NextSession(tsx, DateTime.UtcNow); if (ts == null) return L.T("Toronto keeps the same hours"); if (ts.Item1 == nys.Item1 && ts.Item2 == nys.Item2) return L.T("Toronto keeps the same hours"); if (ts.Item1 == nys.Item1) return L.T("Toronto closes") + " " + ts.Item2.ToLocalTime().ToString(AdeeboMeter.Draw.Loc("h:mm tt"), CultureInfo.CurrentCulture); return L.T("Toronto opens") + " " + ts.Item1.ToString(AdeeboMeter.Draw.Loc("dddd h:mm tt"), CultureInfo.CurrentCulture); };   /* 19 Dec (T76-2): the close is compared too (an early close isn't "the same hours") */
            OlText(g, L.T("Coming up"), Draw.fName, Theme.Ink, ux + 20 * S, y + 16 * S);
            float uy = y + 54 * S;
            Sports.Game next = null; if (Cfg.Sports && !Cfg.Off("sports")) lock (Sports.k) next = SpNext(Sports.Games.ToList());
            var nyx = MarketData.Exchanges.First(e => e.Name == "New York"); var ses = MarketData.NextSession(nyx, DateTime.UtcNow); string nst = MarketData.State(nyx, DateTime.UtcNow);
            var rainAt = hours.Take(24).FirstOrDefault(h => h.Pop >= 50);
            var items = new List<string[]>();
            if (next != null) items.Add(new[] { next.Home + " " + L.T("vs") + " " + next.Away, next.State == "live" ? L.T("playing now") : next.StartUtc.ToLocalTime().ToString(AdeeboMeter.Draw.Loc("dddd h:mm tt"), CultureInfo.CurrentCulture) + " · " + L.T("a team you follow"), "sports" });
            if (ses != null) items.Add(new[] { nst == "open" ? L.T("Markets are open") : L.T("Markets open") + " " + ses.Item1.ToString(AdeeboMeter.Draw.Loc("dddd h:mm tt"), CultureInfo.CurrentCulture), L.T("New York") + " · " + TsxLine(ses), "trade" });   /* round 6: the times are New York's */
            if (rainAt != null) items.Add(new[] { L.T("Rain from about") + " " + rainAt.Utc.ToLocalTime().ToString(AdeeboMeter.Draw.Loc("h tt"), CultureInfo.CurrentCulture), rainAt.Pop + "% " + L.T("chance"), "" });
            if (items.Count == 0) OlTextIn(g, L.T("Nothing planned."), Draw.fBody, Theme.Muted, new RectangleF(ux + 20 * S, y + 46 * S, ur.Width - 40 * S, 60 * S), false);
            foreach (var it in items.Take(3))
            {
                var ir = new RectangleF(ux + 16 * S, uy, ur.Width - 32 * S, 44 * S); Theme.Stroke(g, ir, 10 * S, Theme.Line2, 1);
                OlTextIn(g, it[0], Draw.fBodyB, Theme.Ink, new RectangleF(ir.X + 12 * S, ir.Y + 4 * S, ir.Width - 20 * S, 20 * S), true); OlTextIn(g, it[1], Draw.fTiny, Theme.Muted, new RectangleF(ir.X + 12 * S, ir.Y + 24 * S, ir.Width - 20 * S, 18 * S), true);
                if (it[2] != "") { string to = it[2]; ActNamed(oc, ir, delegate { tab = to; ShowTab(); SyncNav(); }, it[0]); }
                uy += 50 * S;
            }
            y += rh3 + 16 * S;

            // row 4: the next day, in short (each line says what it's based on)
            var rows = new List<string[]>();   /* label, chip level, chip, sentence, based on */
            if (hours.Count > 0)
            {
                var d24 = hours.Take(24).ToList(); var wetH = d24.Where(h => h.Pop >= 50).ToList();
                if (wetH.Count == 0 && d24.Count > 0 && d24.All(h => h.Pop < 0)) rows.Add(new[] { L.T("Weather"), "3", L.T("Rain unknown"), L.T("The forecast didn't say how likely rain is for any of the next 24 hours."), "-" });   /* 19 Dec (T4-6): no chance given for any hour - not "Dry" */
                else rows.Add(new[] { L.T("Weather"), wetH.Count > 0 ? "1" : "0", wetH.Count > 0 ? L.T("Rain later") : L.T("Dry"), wetH.Count > 0 ? L.T("Rain likely around") + " " + wetH[0].Utc.ToLocalTime().ToString(AdeeboMeter.Draw.Loc("h tt"), CultureInfo.CurrentCulture) + " (" + wetH[0].Pop + "%)."   /* hunters17 L-2: that hour's own chance, not the day's highest */ : L.T("No rain expected in the next 24 hours."), L.T("Open-Meteo forecast") });
            }
            if (!Cfg.History) rows.Add(new[] { L.T("Network"), "3", L.T("History off"), L.T("Turn on History to see how your line usually behaves."), "-" });
            else if (days < 5) rows.Add(new[] { L.T("Network"), "3", L.T("Learning"), "", "" });
            else
            {
                string sw = LineHours.SlowWords(byHour, days); int dr7 = LineHours.Drops7;
                rows.Add(new[] { L.T("Network"), dr7 > 2 ? "1" : "0", dr7 > 2 ? L.T("Some drops") : L.T("Steady"), (dr7 <= 0 ? L.T("No drops in the last 7 days.") : dr7 + " " + L.T("drops in the last 7 days.")) + (sw != null ? " " + L.T("Expect the usual slow stretch:") + " " + sw + "." : ""), days + " " + L.T("days of History") });
            }
            rows.Add(new[] { L.T("This PC"), clv.ToString(CultureInfo.InvariantCulture), clv == 0 ? L.T("Fine") : clv == 1 ? L.T("Busy") : clv == 2 ? L.T("Struggling") : L.T("Checking"), clv == 0 ? L.T("Nothing running hot right now.") : clv == 3 ? "" : L.T("Open My PC to see why."), "-" });
            var tr2 = new RectangleF(x, y, w, 52 * S + rows.Count * 44 * S); Kit.Box(g, tr2);
            OlText(g, L.T("The next day, in short"), Draw.fName, Theme.Ink, x + 20 * S, y + 16 * S);
            float ry = y + 50 * S;
            foreach (var rw in rows)
            {
                using (var lp = new Pen(Theme.Line2, 1)) g.DrawLine(lp, x + 16 * S, ry, x + w - 16 * S, ry);
                OlText(g, rw[0], Draw.fBodyB, Theme.Ink, x + 20 * S, ry + 12 * S);
                var chip = OlChip(g, rw[2], x + 140 * S + g.MeasureString(rw[2], Draw.fTiny).Width + 20 * S, ry + 10 * S, int.Parse(rw[1], CultureInfo.InvariantCulture));
                using (var sb = new SolidBrush(Theme.Sub)) using (var nf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(rw[3], Draw.fBody, sb, new RectangleF(x + 290 * S, ry + 12 * S, w - 290 * S - (rw[4] == "" ? 20 * S : g.MeasureString(rw[4], Draw.fSmall).Width + 34 * S), 22 * S), nf);
                OlTextR(g, rw[4], Draw.fSmall, Theme.Muted, x + w - 20 * S, ry + 14 * S);
                ry += 44 * S;
            }
            y = tr2.Bottom + 24 * S;
            return y;
        }
        // how many rows "Coming up" has, before it is drawn: the card's height
        int OlSoonCount(List<Weather.Hour> hours)
        {
            int n = 0; if (Cfg.Sports && !Cfg.Off("sports")) lock (Sports.k) if (SpNext(Sports.Games.ToList()) != null) n++;
            if (MarketData.NextSession(MarketData.Exchanges.First(e => e.Name == "New York"), DateTime.UtcNow) != null) n++;
            return Math.Min(3, n + (hours.Take(24).Any(h => h.Pop >= 50) ? 1 : 0));
        }
        // the Outlook's two live cards, your network then this PC, side by side from nx; returns this PC's level (the next-day rows use it)
        int PaintOlLive(Graphics g, float nx, float y, float cw, float ch)
        {
            // your network
            var nr = new RectangleF(nx, y, cw, ch); Kit.Box(g, nr);
            double gw, net, loss; double[] hist; lock (M.L) { gw = M.GwPing.Avg(10); net = M.NetPing.Avg(10); loss = M.Loss.Avg(20) * 100; hist = M.NetPing.Values(30); }
            int nlv = double.IsNaN(net) ? 3 : (!double.IsNaN(loss) && loss >= 2) || net > 100 ? 2 : net > 60 ? 1 : double.IsNaN(loss) ? 3 : 0;   /* 19 Dec (T4-6): Steady needs the loss read too */
            OlText(g, L.T("Your network"), Draw.fName, Theme.Ink, nx + 20 * S, y + 16 * S); OlChip(g, nlv == 0 ? L.T("Steady") : nlv == 1 ? L.T("Busy") : nlv == 2 ? L.T("Unsteady") : L.T("Checking"), nr.Right - 20 * S, y + 16 * S, nlv);
            float ny = y + 56 * S;
            foreach (var kv in new[] { new[] { L.T("Router"), double.IsNaN(gw) ? "-" : gw.ToString("0", CultureInfo.CurrentCulture) + " ms" }, new[] { L.T("Internet"), double.IsNaN(net) ? "-" : net.ToString("0", CultureInfo.CurrentCulture) + " ms" }, new[] { L.T("Loss, recent"), double.IsNaN(loss) ? "-" : loss.ToString("0.0", CultureInfo.CurrentCulture) + "%" }, new[] { L.T("Drops this week"), LineHours.Drops7 < 0 ? (Cfg.History ? "..." : "-") : LineHours.Drops7 == 0 ? L.T("none") : LineHours.Drops7.ToString(CultureInfo.CurrentCulture) } })
            { OlText(g, kv[0], Draw.fSmall, Theme.Muted, nx + 20 * S, ny); OlTextR(g, kv[1], Draw.fBodyB, Theme.Ink, nr.Right - 20 * S, ny - 1 * S); ny += 26 * S; }
            if (hist.Length >= 5) Paper.Spark(g, new RectangleF(nx + 20 * S, ny + 6 * S, cw - 40 * S, 36 * S), hist, Theme.Blue, true);
            // this PC
            var cr = new RectangleF(nx + cw + 16 * S, y, cw, ch); Kit.Box(g, cr); float cx = cr.X;
            double cpu, mem; lock (M.L) { cpu = M.Cpu.Avg(10); mem = M.Mem.Last; } var snap = M.Latest;
            int clv = double.IsNaN(cpu) ? 3 : cpu > 85 || mem > 92 ? 2 : cpu > 60 || mem > 85 || M.Latest.Path.Length > 0 && (M.Latest.Path[0] == 1 || M.Latest.Path[0] == 2) ? 1 : double.IsNaN(mem) ? 3 : 0;   /* Fine needs memory read too */
            OlText(g, L.T("This PC"), Draw.fName, Theme.Ink, cx + 20 * S, y + 16 * S); OlChip(g, clv == 0 ? L.T("Fine") : clv == 1 ? L.T("Busy") : clv == 2 ? L.T("Struggling") : L.T("Checking"), cr.Right - 20 * S, y + 16 * S, clv);
            float cy = y + 58 * S;
            foreach (var bar in new[] { new object[] { "CPU", cpu }, new object[] { L.T("Memory"), mem } })
            {
                double v = (double)bar[1]; OlText(g, (string)bar[0], Draw.fSmall, Theme.Muted, cx + 20 * S, cy); OlTextR(g, double.IsNaN(v) ? "-" : v.ToString("0", CultureInfo.CurrentCulture) + "%", Draw.fBodyB, Theme.Ink, cr.Right - 20 * S, cy - 1 * S);
                var tr = new RectangleF(cx + 20 * S, cy + 22 * S, cw - 40 * S, 6 * S); Theme.Fill(g, tr, 3 * S, Theme.Track); if (!double.IsNaN(v)) Theme.Fill(g, new RectangleF(tr.X, tr.Y, tr.Width * (float)Math.Min(1, v / 100), tr.Height), 3 * S, v > 85 ? Theme.Red : Theme.Blue); cy += 40 * S;
            }
            OlText(g, L.T("Disk"), Draw.fSmall, Theme.Muted, cx + 20 * S, cy); OlTextR(g, OlFree(), Draw.fBodyB, Theme.Ink, cr.Right - 20 * S, cy - 1 * S); cy += 28 * S;
            PowerStatus pw = null; try { pw = SystemInformation.PowerStatus; } catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* review: a call that throws mustn't take Home down */
            if (pw != null && pw.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery && pw.BatteryLifePercent <= 1) { OlText(g, L.T("Battery"), Draw.fSmall, Theme.Muted, cx + 20 * S, cy); OlTextR(g, (pw.BatteryLifePercent * 100).ToString("0", CultureInfo.CurrentCulture) + "%" + (pw.PowerLineStatus == PowerLineStatus.Online ? ", " + L.T("plugged in") : ""), Draw.fBodyB, Theme.Ink, cr.Right - 20 * S, cy - 1 * S); }
            return clv;
        }
        // free space on the Windows drive (read at most once a minute)
        static string olFree = "-"; static DateTime olFreeAt = DateTime.MinValue;
        static string OlFree()
        {
            if ((DateTime.UtcNow - olFreeAt).TotalSeconds < 60) return olFree; olFreeAt = DateTime.UtcNow;
            try { var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory)); olFree = string.Format(L.T("{0} free"), (d.AvailableFreeSpace / 1073741824.0).ToString("N0", CultureInfo.CurrentCulture) + " GB"); }
            catch (Exception e) { if (!(e is System.IO.IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; olFree = "-"; }
            return olFree;
        }
        static string Compass(int deg) { var n = new[] { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" }; return n[((deg + 22) % 360) / 45]; }
    }
}
