// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 1 Jan 2027: Check a destination, "The whole journey" - PacketWalk's steps, drawn: where the packet is (your network, or the world
    // map once it is out there), the table that is being read, and the frame as it looks right then. Stepping sends nothing.
    sealed partial class FullView
    {
        bool trekOn, trekBits; DestResult trekOf; List<WorldPath.H> trekPlaced; int trekAt; List<PacketWalk.Step> trek; Bitmap trekMap; string trekMapKey = "";
        List<PacketWalk.Step> WalkSteps(DestResult d) { if (trekOf != d) { trekOf = d; trekAt = 0; trek = null; } if (trek == null || trekPlaced != d.Placed) { trekPlaced = d.Placed; trek = PacketWalk.Of(d); trekAt = Math.Min(trekAt, Math.Max(0, trek.Count - 1)); } return trek; }
        void WalkGo(DestResult d, int i, bool byHand) { var s = WalkSteps(d); if (d != dest || i < 0 || i >= s.Count) return; if (byHand) StepStopPlay(); int was = trekAt; trekAt = i; TrekMove(s, was); StepDraw(); }
        void WalkPlay(DestResult d)
        {
            if (stepPlay != null) { StepStopPlay(); StepDraw(); return; }
            var s = WalkSteps(d); if (trekAt >= s.Count - 1) trekAt = 0; stepPlay = new Timer { Interval = WalkPause(s[trekAt]) };
            stepPlay.Tick += delegate { if (IsDisposed || dest != d || tab != "dest" || !trekOn || !Visible || trekAt >= trek.Count - 1) { StepStopPlay(); if (!IsDisposed) StepDraw(); return; } WalkGo(d, trekAt + 1, false); stepPlay.Interval = WalkPause(trek[trekAt]); };
            stepPlay.Start(); TrekMove(s, trekAt - 1); StepDraw();
        }

        // a made-up check that reached everything: for the self-test
        internal static DestResult WalkSample()
        {
            var d = new DestResult { Target = "example.com:443", Input = "example.com", Port = 443, Done = true, Level = 0, Verdict = "x", DnsMs = 20, TcpMs = 15, TlsMs = 40, Mss = 1460, Window = 65536, BackTtl = 52, TtfbMs = 30, TlsProto = "TLS 1.3", Sni = "example.com", Addr = "93.184.1.1", LocalPort = 50000, Asked = "HEAD / HTTP/1.1\r\nHost: example.com", Head = "HTTP/1.1 200 OK\r\nServer: x\r\nSet-Cookie: secret=1\r\n\r\n" };
            new[] { "20 ms", "Wi-Fi", "9 ms", "15 ms", "TLS 1.3", "200", "1500", "4 hops" }.CopyTo(d.Val, 0); new[] { 0, 0, 0, 0, 0, 0, 0, 0 }.CopyTo(d.Lv, 0); d.Suite = new[] { new[] { "Key agreement", "ECDHE" }, new[] { "Server's key", "ECDSA" }, new[] { "Encryption", "AES-256-GCM" }, new[] { "Hash", "SHA-384" } };
            d.Net = new PacketWalk.Facts { Adapter = "Wi-Fi", Wifi = true, Ip = "10.0.0.5", Prefix = 24, Mac = "02:00:00:00:00:01", Gw = "10.0.0.1", GwMac = "02:00:00:00:00:02", Dns = "10.0.0.1", Dhcp = "10.0.0.1", Lease = 86400, Screen = "1920 x 1080 at 60 Hz", Ssid = "Home", Bssid = "02:00:00:00:00:03", Channel = "44", Sec = "WPA3", Phy = 10, Mhz = 5220, Width = 80, Rssi = -50, TxKbps = 1201000, Rate = 1201 };
            d.Hops = new List<Tuple<string, double, int>> { Tuple.Create("10.0.0.1", 2.0, 0), Tuple.Create("203.0.113.1", 9.0, 0), Tuple.Create((string)null, 0.0, 0), Tuple.Create("93.184.1.1", 15.0, 0) }; d.Names = new Dictionary<string, string>();
            d.Certs = new List<CertView> { new CertView { Name = "example.com", By = "A CA", Key = "ECC 256 bits", Sig = "sha256ECDSA", Serial = "01:02", Print = string.Join(":", Enumerable.Repeat("ab", 32)), From = new DateTime(2026, 1, 1), To = new DateTime(2027, 1, 1), Names = { "example.com" } }, new CertView { Name = "A CA", By = "A CA", Key = "RSA 4096 bits", Sig = "sha256RSA", Print = "", From = new DateTime(2020, 1, 1), To = new DateTime(2040, 1, 1) } }; return d;
        }
        // the same with its routers on the map: two stretches, Toronto to New York to London
        internal static DestResult WalkSampleMap()
        {
            var d = WalkSample(); d.Hops = new List<Tuple<string, double, int>> { Tuple.Create("10.0.0.1", 2.0, 0), Tuple.Create("93.184.3.1", 9.0, 0), Tuple.Create("93.184.2.1", 20.0, 0), Tuple.Create("93.184.1.1", 90.0, 0) };
            Func<string, double, double, WorldPath.H> at = (c, la, lo) => new WorldPath.H { City = c, Lat = la, Lon = lo }; d.Placed = new List<WorldPath.H> { at("", double.NaN, double.NaN), at("Toronto", 43.7, -79.4), at("New York", 40.7, -74), at("London", 51.5, -0.1) }; return d;
        }
        // every step drawn and every button pressed, wide and narrow; "" when all is well (the self-test)
        internal string WalkCheck()
        {
            var bad = new List<string>(); string was = tab; var wasD = dest; var wasS = destCanvas.Size; var dock = destCanvas.Dock; bool wasT = trekOn; var d = WalkSample();
            try
            {
                tab = "dest"; dest = d; destCanvas.Dock = DockStyle.None; trekOn = false;
                foreach (int width in new[] { 1100, 560 })
                {
                    destCanvas.Size = new Size((int)(width * S), (int)(900 * S)); trekOf = null; trekBits = false; Action draw = delegate { using (var b = new Bitmap(destCanvas.Width, destCanvas.Height)) using (var g = Graphics.FromImage(b)) { Prep(g); PaintDest(g); if (SwitchHits(g).Count(z => (z.Item1 == L.T("The check") || z.Item1 == L.T("The whole journey")) && z.Item2.Height >= 40 * S && z.Item2.Right <= destCanvas.Width) != 2) bad.Add("the two big buttons"); } };
                    Func<string, bool> press = n => { draw(); var hit = ((DB)destCanvas).Acc.Concat(SwitchHits(null)).FirstOrDefault(z => z.Item1 == n); if (hit == null) return false; hit.Item3(); return true; };
                    if (!press(L.T("The whole journey")) || !trekOn) { bad.Add("the switch"); continue; } draw(); int n0 = trek.Count; if (trekAt != 0 || press(L.T("Back"))) bad.Add("doesn't open on the first step");
                    for (int i = 1; i < n0; i++) { if (!press(L.T("Next")) || trekAt != i) { bad.Add("Next stopped at " + trekAt); break; } draw(); foreach (var z in ((DB)destCanvas).Acc) if (z.Item2.Right > destCanvas.Width + 1) bad.Add("step " + i + ": " + z.Item1 + " runs out at the right"); }
                    if (press(L.T("Next"))) bad.Add("Next after the last step"); for (int i = 0; i < n0; i += 5) { TrekTo(new Point((int)(trekBar.X + trekBar.Width * i / (n0 - 1)), 0)); if (trekAt != i) bad.Add("the slider at " + i + " went to " + trekAt); } TrekTo(new Point(-500, 0)); if (trekAt != 0 || !TrekHit(Point.Round(new PointF(trekBar.X + 4, trekBar.Y + 2)))) bad.Add("the slider's left end"); TrekTo(new Point(9999, 0)); if (trekAt != n0 - 1) bad.Add("the slider's right end"); for (int i = 0; i < trekLayers.Length; i++) { trekAt = 12; var at = new Point((int)trekRail.X + 4, (int)(trekRail.Y + trekRail.Height * (i + 0.5f) / trekLayers.Length)); if (!TrekRailHit(at)) bad.Add("the layers can't be pressed"); TrekLayer(at, false); if (trek[trekAt].On != trekLayers[i]) bad.Add("L" + trekLayers[i] + " opened L" + trek[trekAt].On); int was1 = trekAt; TrekLayer(at, false); if (trekAt != was1) bad.Add("sliding inside a layer moves"); TrekLayer(at, true); if (trek[trekAt].On != trekLayers[i] || trekAt == was1 && trek.Count(z => z.On == trekLayers[i]) > 1) bad.Add("the next step on L" + trekLayers[i]); }
                    if (trekRail.Right > destCanvas.Width) bad.Add("the layers run out at the right"); trekAt = n0 - 1; if (!press(L.T("Back")) || trekAt != n0 - 2) bad.Add("Back went to " + trekAt); trekAt = 2; draw(); if (!press(trek[1].Title) || trekAt != 1) bad.Add("the list went to " + trekAt);
                    using (var b = new Bitmap(8, 8)) using (var g = Graphics.FromImage(b)) { Prep(g); float fits = trekList.Width - (trekMost > 0 ? 18 * S : 0) - 62 * S; foreach (var z in trek) if (g.MeasureString(z.Title, Draw.fSmall).Width > fits) bad.Add("cut: " + z.Title); }
                    if (trekMost == 0) bad.Add("the list has no slider"); else { var seen = new HashSet<string>(); trekDrag = 3; for (int i = 0; i <= 20; i++) { TrekSlide(new Point((int)trekListBar.X, (int)(trekListBar.Y + trekListBar.Height * i / 20f))); draw(); foreach (var z in ((DB)destCanvas).Acc) seen.Add(z.Item1); } trekDrag = 0; if (trekTop != trekMost || trekAt != 1) bad.Add("the list's slider ends at " + trekTop + " of " + trekMost); foreach (var z in trek) if (!seen.Contains(z.Title)) bad.Add("not reached in the list: " + z.Title); var mid = new Point((int)trekList.X + 20, (int)trekList.Y + 20); if (TrekWheel(mid, -120)) bad.Add("the wheel sticks at the end of the list"); if (!TrekWheel(mid, 120) || trekTop != trekMost - 3) bad.Add("the wheel over the list"); for (int i = 0; i < n0; i++) { trekAt = i; draw(); if (i < trekTop || i >= trekTop + trekFit) bad.Add("step " + i + " isn't in view in the list"); } }
                    trekAt = 2;
                    if (!press(L.T("Show every field, in bits")) || !trekBits) bad.Add("the bits"); for (int i = 0; i < n0; i++) { trekAt = i; draw(); } trekAt = 8; draw(); if (!press(trek[7].Title) || !press(L.T("Hide the bits")) || trekBits) bad.Add("hiding the bits");
                    if (!press(L.T("Play")) || stepPlay == null) bad.Add("Play didn't start"); if (!press(L.T("Pause")) || stepPlay != null) bad.Add("Pause didn't stop it"); press(L.T("Play")); press(trek[trekAt > 0 ? trekAt - 1 : 1].Title); if (stepPlay != null) bad.Add("a step by hand doesn't stop Play");
                    if (trek.Any(s => s.T != null && s.T.Rows.Any(r => r.Any(c => c.Contains("secret"))))) bad.Add("a cookie is shown"); if (!press(L.T("The check")) || trekOn || trekRuns) bad.Add("back to the check");
                }
            }
            finally { StepStopPlay(); TrekStop(); tab = was; dest = wasD; trekOn = wasT; trekBits = false; trekOf = null; trek = null; destCanvas.Dock = dock; destCanvas.Size = wasS; }
            return string.Join("; ", bad.Distinct());
        }

        // the self-test: what moves, when it may, and that the last picture is the one without motion
        internal string WalkMotionCheck()
        {
            var bad = new List<string>(); string was = tab; var wasD = dest; var wasS = destCanvas.Size; var dock = destCanvas.Dock; bool wasT = trekOn; int lv = Motion.TestLevel, n0 = Motion.Running; var d = WalkSample();
            try
            {
                tab = "dest"; dest = d; destCanvas.Dock = DockStyle.None; destCanvas.Size = new Size((int)(1100 * S), (int)(900 * S)); trekOn = true; trekOf = null; trekBits = false; WalkSteps(d);
                Func<Bitmap> draw = delegate { var b = new Bitmap(destCanvas.Width, destCanvas.Height); using (var g = Graphics.FromImage(b)) { Prep(g); g.Clear(Theme.Page); PaintDest(g); } return b; }; Func<Bitmap, Bitmap, bool> same = (a, b) => { for (int yy = 0; yy < a.Height; yy += 3) for (int xx = 0; xx < a.Width; xx += 3) if (a.GetPixel(xx, yy) != b.GetPixel(xx, yy)) return false; return true; };
                for (int i = 1; i < trek.Count; i++)
                {
                    Motion.TestLevel = 2; trekAt = i - 1; WalkGo(d, i, true); if (!trekRuns || Motion.Running != n0 + 1) bad.Add("step " + i + " doesn't move"); foreach (double p in new[] { 0.05, 0.3, 0.6, 0.95 }) { trekFrom = DateTime.UtcNow.AddMilliseconds(-p * trekMs); draw().Dispose(); }
                    trekFrom = DateTime.UtcNow.AddSeconds(-9); Motion.Tick(); if (trekRuns || Motion.Running != n0) bad.Add("step " + i + " never ends"); if (i % 6 != 1) continue; using (var a = draw()) { Motion.TestLevel = 0; TrekStop(); using (var b = draw()) if (!same(a, b)) bad.Add("step " + i + " ends on another picture"); }
                }
                var dm = WalkSampleMap(); dest = dm; trekOf = null; WalkSteps(dm); int m6 = trek.FindIndex(z => z.Ch == 6 && z.HopA >= 1); if (m6 < 0) bad.Add("no map step"); else foreach (int wide in new[] { 1100, 1700 })
                {
                    destCanvas.Size = new Size((int)(wide * S), (int)(900 * S)); Motion.TestLevel = 2; for (; m6 < trek.Count && trek[m6].Ch == 6; m6++) { trekAt = m6 - 1; WalkGo(dm, m6, true); trekFrom = DateTime.UtcNow.AddMilliseconds(-0.4 * trekMs); draw().Dispose(); if (trekFly != null) break; } if (trekFly == null || trekRests) bad.Add("nothing travels on the map");
                    else { for (int i = 0; i <= 20; i++) { var f = trekFly(i / 20f); if (f.Y < trekStage.Y + 5 * S || !trekStage.Contains(f)) bad.Add("the packet leaves the map, " + wide + " wide"); } trekFrom = DateTime.UtcNow.AddSeconds(-9); using (var a = draw()) { TrekStop(); using (var b = draw()) if (!same(a, b)) bad.Add("the map ends on another picture"); }
                        trekRuns = true; trekScrub = 0.2f; using (var a = draw()) { foreach (float p in new[] { 0.35f, 0.5f, 0.65f, 0.8f, 0.95f }) { var part = TrekArea(Motion.InOut(p)); trekScrub = p; using (var b = draw()) using (var g = Graphics.FromImage(a)) { var ir = Rectangle.Ceiling(part); g.DrawImage(b, ir, ir, GraphicsUnit.Pixel); for (int yy = (int)trekStage.Top; yy < trekStage.Bottom; yy++) for (int xx = (int)trekStage.Left; xx < trekStage.Right; xx++) if (a.GetPixel(xx, yy) != b.GetPixel(xx, yy)) { bad.Add("the map: something is left behind at " + p); yy = 99999; break; } } } } TrekStop();
                    }
                }
                destCanvas.Size = new Size((int)(1100 * S), (int)(900 * S)); dest = d; trekOf = null; WalkSteps(d); Motion.TestLevel = 2; WalkGo(d, 3, true); WalkGo(d, 4, true); if (trekAt != 4 || Motion.Running != n0 + 1) bad.Add("a click on the way"); Motion.Key(() => WalkGo(d, 5, true)); if (trekAt != 5 || trekRuns || TrekT != 1 || Motion.Running != n0) bad.Add("the keyboard waits"); if (Motion.ByKey) bad.Add("the key is stuck");
                Motion.TestLevel = 0; WalkGo(d, 6, true); if (trekRuns) bad.Add("Off moves"); Motion.TestLevel = 1; WalkGo(d, 7, true); if (!trekRuns || trekFade <= 0 || TrekT != 1) bad.Add("Reduced travels"); draw().Dispose(); TrekStop(); if (trekFade != 0) bad.Add("the veil stays");
                Motion.TestLevel = 2; int n = trek.Count - 1; trekDrag = 1; TrekTo(new Point((int)(trekBar.X + trekBar.Width * 7.5f / n), 0)); if (trekAt != 8 || trekScrub < 0.35f || trekScrub > 0.65f) bad.Add("half way on the slider: step " + trekAt + " at " + trekScrub); draw().Dispose(); TrekLetGo(); if (Motion.Running != n0 + 1 || trekDrag != 0) bad.Add("letting go"); Motion.Stop(destCanvas, "trek"); if (trekScrub != -1 || TrekT != 1 || Motion.Running != n0) bad.Add("it doesn't arrive");
                trekAt = trek.FindIndex(z => z.Frame.Count > 1); TrekBitsGo(); draw().Dispose(); if (!trekBits || Motion.Running != n0 + 1 || trekBitsAt.Height <= 0) bad.Add("the bits don't open"); using (var a = draw()) { Motion.Stop(destCanvas, "trekbits"); using (var b = draw()) { if (same(a, b)) bad.Add("the bits are there at once"); } } TrekBitsGo(); if (trekBits || Motion.Running != n0) bad.Add("the bits don't close");
                WalkGo(d, trekAt + 1, true); TrekLeave(); if (Motion.Running != n0 || trekRuns) bad.Add("leaving the page leaves it moving");
            }
            finally { Motion.TestLevel = lv; StepStopPlay(); TrekLeave(); tab = was; dest = wasD; trekOn = wasT; trekBits = false; trekOf = null; trek = null; destCanvas.Dock = dock; destCanvas.Size = wasS; }
            return string.Join("; ", bad.Distinct());
        }

        // as long as the step takes to read: about a third of a second a word
        internal static int WalkPause(PacketWalk.Step s) { int words = (s.Title + " " + s.Why + " " + string.Join(" ", s.Does) + " " + string.Join(" ", s.Seen)).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length; return Math.Max(4000, Math.Min(14000, words * 300)); }

        // the two ways to look at the same check: two big buttons, the one in use filled
        float PaintDestSwitch(Graphics g, DB at, float x, float y, float full)
        {
            string[] names = { L.T("The check"), L.T("The whole journey") }, icons = { "search", "route" }; float gap = 10 * S, h = 44 * S, bw = Math.Min(260 * S, (full - gap) / 2);
            for (int i = 0; i < 2; i++)
            {
                bool on = trekOn == (i == 1), to = i == 1; var r = new RectangleF(x + i * (bw + gap), y, bw, h); Color bg = on ? Theme.Blue : Theme.Card, ink = on ? Color.White : Theme.Ink; if (Theme.HighContrast) { bg = Theme.Card; ink = on ? Theme.Blue : Theme.Ink; }
                Theme.Fill(g, r, 12 * S, bg); Areas.Tint(g, r, 12 * S, on ? Color.Black : Theme.Ink); if (!on || Theme.HighContrast) Theme.Stroke(g, r, 12 * S, on ? Theme.Blue : Theme.Line, on ? 2 : 1);
                float tw = Math.Min(bw - 48 * S, g.MeasureString(names[i], Draw.fBtn).Width + 2 * S), ix = r.X + (bw - tw - 28 * S) / 2; Kit.Icon(g, icons[i], new RectangleF(ix, r.Y + 12 * S, 20 * S, 20 * S), ink);
                using (var b = new SolidBrush(ink)) using (var f = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) Draw.Str(g, names[i], Draw.fBtn, b, new RectangleF(ix + 28 * S, r.Y, tw + 4 * S, h), f);
                Act(at, r, delegate { if (trekOn == to) return; StepStopPlay(); TrekLeave(); trekOn = to; if (to && destMapBmp != null) { destMapBmp.Dispose(); destMapBmp = null; destMapKey = ""; } destCanvas.AutoScrollPosition = Point.Empty; destCanvas.Invalidate(); at.Invalidate(); }, names[i]);
            }
            return y + h + 14 * S;
        }

        float PaintWalk(Graphics g, DestResult d, float x, float y, float w)
        {
            if (d.Net == null || WalkSteps(d).Count == 0)   /* a kept result from before: the network may have changed since */
            {
                using (var b = new SolidBrush(Theme.Sub)) Draw.Str(g, L.T("Check again to see the whole journey."), Draw.fBody, b, x, y); return y + 36 * S;
            }
            var all = trek; int at = Math.Min(trekAt, all.Count - 1); var s = all[at]; y = PaintTrekBar(g, d, all, at, x, y, w); w -= 50 * S; float railLow = PaintTrekRail(g, all, at, x + w + 14 * S, y); bool side = w > 820 * S; float listW = side ? 276 * S : w, dx = side ? x + listW + 30 * S : x, dw = x + w - dx, top = y;
            float low = Math.Max(railLow, PaintWalkStep(g, d, all, at, dx, y, dw)); if (!side) return PaintWalkList(g, d, all, at, x, low + 10 * S, w) + 14 * S;
            low = Math.Max(low, PaintWalkList(g, d, all, at, x, y, listW)); using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + listW + 14 * S, top, x + listW + 14 * S, low); return low + 14 * S;
        }

        // every step, one line each, like lines of code: the one you are on is marked. The list is never taller than the window; its own slider
        // (or the wheel over it) runs down it, and it follows the step you are on
        RectangleF trekList, trekListBar; int trekTop, trekSeen = -1, trekFit, trekMost;
        float TrekRowsH(List<PacketWalk.Step> all, int from, int n) { float h = 0; for (int i = from; i < from + n && i < all.Count; i++) h += 25 * S + (i > from && all[i].Ch != all[i - 1].Ch ? 9 * S : 0); return h; }
        int TrekRows(List<PacketWalk.Step> all, int from, float room) { int n = 0; while (from + n < all.Count && TrekRowsH(all, from, n + 1) <= room) n++; return Math.Max(1, n); }
        float PaintWalkList(Graphics g, DestResult d, List<PacketWalk.Step> all, int at, float x, float y, float w)
        {
            float full = TrekRowsH(all, 0, all.Count), view = destCanvas.ClientSize.Height - 16 * S, room = Math.Min(full, Math.Max(200 * S, w > 300 * S ? view * 0.6f : view - y)); bool roll = full > room + 1;
            trekMost = all.Count - 1; while (trekMost > 0 && TrekRowsH(all, trekMost - 1, all.Count) <= room) trekMost--; if (!roll) trekMost = 0;
            if (trekSeen != at) { trekSeen = at; if (at <= trekTop) trekTop = at - 1; while (trekTop < trekMost && trekTop + TrekRows(all, Math.Max(0, trekTop), room) <= Math.Min(at + 1, all.Count - 1)) trekTop++; }
            trekTop = Math.Max(0, Math.Min(trekMost, trekTop)); trekFit = TrekRows(all, trekTop, room); float top = y; trekList = new RectangleF(x, y, w, room); if (roll) w -= 18 * S;
            using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center }) using (var num = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) using (var mut = new SolidBrush(Theme.Muted))
                for (int i = trekTop; i < trekTop + trekFit; i++)   /* the layer at work stands at the right; whole rows only */
                {
                    if (i > trekTop && all[i].Ch != all[i - 1].Ch) y += 9 * S; int to = i; var r = new RectangleF(x, y, w, 25 * S); bool cur = i == at, bad = all[i].Lv == 2; if (cur) Theme.Fill(g, r, 5 * S, Theme.BlueSoft);
                    Draw.Str(g, (i + 1).ToString(CultureInfo.InvariantCulture), Draw.fMonoS, mut, new RectangleF(x, y, 26 * S, r.Height), num);
                    using (var b = new SolidBrush(bad ? Theme.LvText(2) : cur ? Theme.BlueText : i < at ? Theme.Ink : Theme.Sub)) Draw.Str(g, all[i].Title, Draw.fSmall, b, new RectangleF(x + 32 * S, y, w - 60 * S, r.Height), nw); Draw.Str(g, "L" + all[i].On, Draw.fSmall, mut, new RectangleF(x + w - 30 * S, y, 28 * S, r.Height), num);
                    Act(destCanvas, r, delegate { WalkGo(d, to, true); }, all[i].Title); y += r.Height;
                }
            trekListBar = RectangleF.Empty; if (!roll) return y;
            trekListBar = new RectangleF(x + w + 9 * S, top, 6 * S, room); float kh = Math.Max(36 * S, room * trekFit / all.Count), ky = top + (room - kh) * trekTop / Math.Max(1, trekMost);
            Theme.Fill(g, trekListBar, 3 * S, Theme.Track); Theme.Fill(g, new RectangleF(trekListBar.X, ky, trekListBar.Width, kh), 3 * S, trekDrag == 3 ? Theme.Blue : Theme.Muted); return top + room;
        }
        bool TrekListHit(Point p) { var sp = destCanvas.AutoScrollPosition; var r = trekListBar; r.Inflate(7 * S, 0); return TrekLive && trekListBar.Height > 0 && r.Contains(p.X - sp.X, p.Y - sp.Y); }
        void TrekListTo(int top) { top = Math.Max(0, Math.Min(trekMost, top)); if (top == trekTop) return; trekTop = top; TrekListDraw(); }
        void TrekListDraw() { var r = trekList; r.Offset(destCanvas.AutoScrollPosition.X, destCanvas.AutoScrollPosition.Y); r.Inflate(4 * S, 4 * S); destCanvas.Invalidate(Rectangle.Ceiling(r)); }
        // the wheel over the list runs down the list, and then the page
        bool TrekWheel(Point p, int delta)
        {
            var sp = destCanvas.AutoScrollPosition; if (!TrekLive || trekMost == 0 || !trekList.Contains(p.X - sp.X, p.Y - sp.Y) || (delta > 0 ? trekTop == 0 : trekTop >= trekMost)) { trekWheel = 0; return false; }
            trekWheel += delta * 3; int rows = trekWheel / 120; trekWheel -= rows * 120; TrekListTo(trekTop - rows); return true;
        }
        int trekWheel;

        float PaintWalkStep(Graphics g, DestResult d, List<PacketWalk.Step> all, int at, float x, float y, float w)
        {
            var s = all[at]; float bx = x + w; bool on = stepPlay != null; Func<string, Font, float, float> tall = (t, f, ww) => Draw.Measure(t, f, (int)ww).Height;
            Action<string, bool, bool, Action> btn = (t, main, can, go) =>
            {
                var z = g.MeasureString(t, Draw.fSmall); float bw = z.Width + 24 * S; bx -= bw; var br = new RectangleF(bx, y, bw, 30 * S); bx -= 6 * S; Theme.Fill(g, br, 8 * S, main ? Theme.Blue : Theme.Track);
                using (var tb = new SolidBrush(main ? Color.White : can ? Theme.Ink : Theme.Muted)) Draw.Str(g, t, Draw.fSmall, tb, br.X + (bw - z.Width) / 2, br.Y + (br.Height - z.Height) / 2); if (can) Act(destCanvas, br, go, t);
            };
            btn(L.T("Next"), false, at < all.Count - 1, delegate { WalkGo(d, at + 1, true); }); btn(on ? L.T("Pause") : L.T("Play"), true, true, delegate { WalkPlay(d); }); btn(L.T("Back"), false, at > 0, delegate { WalkGo(d, at - 1, true); });
            float tw = bx - x - 8 * S, th = Math.Max(30 * S, tall(s.Title, Draw.fTitle, tw)); using (var tb = new SolidBrush(s.Lv == 1 || s.Lv == 2 ? Theme.LvText(s.Lv) : Theme.Ink)) Draw.Str(g, s.Title, Draw.fTitle, tb, new RectangleF(x, y + 2 * S, tw, th + 2)); y += th + 2 * S;
            using (var mu = new SolidBrush(Theme.Muted)) Draw.Str(g, PacketWalk.Osi[s.On] + "  ·  " + L.T("a drawing, slowed down"), Draw.fSmall, mu, x, y); y += 21 * S;
            float why = tall(s.Why, Draw.fBody, w); using (var sub = new SolidBrush(Theme.Sub)) Draw.Str(g, s.Why, Draw.fBody, sub, new RectangleF(x, y, w, why + 4)); y += why + 18 * S;

            bool near = !d.Net.Vpn && PacketWalk.Near(d.Net, d.Addr), world = s.Ch == 6 && Online.Shareable(d.Addr); float sy = y; trekDraw = gg => { if (world) PaintWalkMap(gg, d, s, x, sy, w, true); else PaintWalkNet(gg, d, s, near, x, sy, w); }; y = world ? PaintWalkMap(g, d, s, x, y, w) : PaintWalkNet(g, d, s, near, x, y, w);
            if (s.Frame.Count > 0) { Head(g, L.T("The frame now (blue = changed)"), x, ref y); y += WalkFrame(g, g, s.Frame, 0, x, y, Math.Min(w, 640 * S)) + 10 * S;
                string bt = trekBits ? L.T("Hide the bits") : L.T("Show every field, in bits"); var bz = g.MeasureString(bt, Draw.fSmall); using (var lb = new SolidBrush(Theme.BlueText)) Draw.Str(g, bt, Draw.fSmall, lb, x, y + 4 * S); Act(destCanvas, new RectangleF(x, y, bz.Width, 26 * S), delegate { TrekBitsGo(); }, bt); y += 36 * S; trekBitsAt = RectangleF.Empty;
                if (trekBits)
                {
                    float by = y; foreach (var l in s.Frame) { var bits = PacketBits.Of(l, d.Net, s.From == PacketWalk.PC || s.To == PacketWalk.PC); if (bits != null) y = WalkTableH(g, bits, y, w); }
                    trekBitsAt = new RectangleF(x, by, w, y - by); trekBitsDraw = gg => PaintTrekBits(gg, d, s, x, by, w); PaintTrekBits(g, d, s, x, by, w);
                } }

            bool two = w > 560 * S && s.Does.Count > 0 && (s.Seen.Count > 0 || s.T != null); float gap = 28 * S, lw = two ? (w - gap) / 2 : w, yL = y, rx = two ? x + lw + gap : x;
            if (s.Does.Count > 0)
            {
                Head(g, s.Mine || s.From == PacketWalk.PC ? L.T("What happens") : L.T("What happens (this PC can't see it)"), x, ref yL);
                using (var ink = new SolidBrush(Theme.Ink)) foreach (var t in s.Does) { float h = tall(t, Draw.fBody, lw); Draw.Str(g, t, Draw.fBody, ink, new RectangleF(x, yL, lw, h + 2)); yL += h + 7 * S; } yL += 10 * S;
            }
            if (s.Qam > 0) yL = PaintPoints(g, s.Qam, x, yL, lw);
            float yR = two ? y : yL; if (s.Seen.Count > 0) { Head(g, L.T("Read on this PC"), rx, ref yR); yR = WalkFacts(g, s.Seen, rx, yR, lw); } if (s.Calc.Count > 0) { Head(g, L.T("Worked out from that"), rx, ref yR); yR = WalkFacts(g, s.Calc, rx, yR, lw); }
            if (s.T == null) return Math.Max(yL, yR); if (two && WalkWide(g, s.T) > lw) return WalkTable(g, s.T, x, Math.Max(yL, yR), w); return Math.Max(yL, WalkTable(g, s.T, rx, yR, lw));   /* a wide table gets the whole width */
        }
        static void Head(Graphics g, string t, float x, ref float y) { using (var b = new SolidBrush(Theme.Muted)) Draw.Str(g, t, Draw.fSmall, b, x, y); y += 22 * S; }

        // "name: value" on one line, names in one column; a sentence keeps the whole width
        float WalkFacts(Graphics g, List<string> l, float x, float y, float w)
        {
            Func<string, int> cut = t => { int i = t.IndexOf(": ", StringComparison.Ordinal); return i > 0 && i < 34 ? i : -1; }; float key = l.Select(t => cut(t) < 0 ? 0 : g.MeasureString(t.Substring(0, cut(t)), Draw.fBody).Width).DefaultIfEmpty(0).Max() + 12 * S; key = Math.Min(key, w * 0.55f);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub))
                foreach (var t in l)
                {
                    int i = cut(t); string k = i < 0 ? "" : t.Substring(0, i), v = i < 0 ? t : t.Substring(i + 2); float vx = i < 0 ? 0 : key, h = Math.Max(k == "" ? 0 : Draw.Measure(k, Draw.fBody, (int)key).Height, Draw.Measure(v, Draw.fBody, (int)(w - vx)).Height);
                    if (k != "") Draw.Str(g, k, Draw.fBody, sub, new RectangleF(x, y, key, h + 2)); Draw.Str(g, v, Draw.fBody, ink, new RectangleF(x + vx, y, w - vx, h + 2)); y += h + 7 * S;
                }
            return y + 10 * S;
        }

        // your own network on one wire: PC, access point or switch, router, internet, server. The packet travels the stretch in use,
        // drawn as what it is then: its headers, one inside the other. Through the air it is a wave, never a line
        float PaintWalkNet(Graphics g, DestResult d, PacketWalk.Step s, bool near, float x, float y, float w)
        {
            var f = d.Net; int[] ids = near ? new[] { 0, 1, 4 } : new[] { 0, 1, 2, 3, 4 }; string[] icons = { "devices", f.Wifi || f.Mobile ? "wifi" : "link", "route", "world", "disk" }; float slot = w / ids.Length, dot = 30 * S, cy = y + 76 * S; trekStage = new RectangleF(x, y, w, 102 * S);
            string[] names = { L.T("Your PC"), f.Wifi ? L.T("Access point") : f.Mobile ? L.T("Cell tower") : L.T("Switch"), f.Mobile && !f.Wifi ? L.T("Mobile network") : L.T("Your router"), L.T("Internet"), L.T("Server") }, a = { f.Ip, f.Ssid, f.Gw, f.Isp, d.Addr }, b2 = { f.Mac, f.Bssid, f.GwMac, "", near ? f.DstMac : "" };
            Func<int, float> px = id => { int k = Array.IndexOf(ids, id); if (k < 0) k = id < 3 ? 1 : ids.Length - 1; return x + slot * k + slot / 2; }; int lo = Math.Min(s.From, s.To), hi = Math.Max(s.From, s.To); bool moves = s.From != s.To, right = s.From < s.To, tracks = moves && TrekT < 1; float t = TrekT, e = Motion.InOut(t), hx = px(s.From) + (px(s.To) - px(s.From)) * e; Color quiet = Theme.HighContrast ? Theme.Sub : Kit.Mix(Theme.Sub, Theme.Page, 0.4f);   /* only shapes step back, never words */
            Action<int, bool, bool, float, float> link = (k, used, air, x0, x1) =>
            {
                using (var p = new Pen(used ? Theme.Blue : Theme.Rail, (used ? 2.2f : 1.5f) * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    if (air) Wave(g, p, x0, x1, cy, 5 * S, 13 * S, used ? (right ? -t : t) * 5 : 0); else g.DrawLine(p, x0, cy, x1, cy);
                    bool ends = used && (right ? ids[k + 1] == hi || s.Everyone && ids[k] == 1 : ids[k] == lo); if (ends) { float tip = right ? x1 + 3 * S : x0 - 3 * S, back = right ? -6 * S : 6 * S; g.DrawLines(p, new[] { new PointF(tip + back, cy - 5 * S), new PointF(tip, cy), new PointF(tip + back, cy + 5 * S) }); }
                }
            };
            for (int k = 0; k + 1 < ids.Length; k++)
            {
                bool used = s.Everyone ? ids[k] < 2 : moves && ids[k] >= lo && ids[k + 1] <= hi, air = f.Wifi && ids[k] == 0; float x0 = px(ids[k]) + dot / 2 + 8 * S, x1 = px(ids[k + 1]) - dot / 2 - 8 * S;
                if (used && tracks) { float from = s.Everyone ? px(0) + (px(2) - px(0)) * e : hx; using (var rail = new Pen(Theme.Rail, 1.5f * S)) { if (air) Wave(g, rail, x0, x1, cy, 5 * S, 13 * S, 0); else g.DrawLine(rail, x0, cy, x1, cy); } if (right ? from <= x0 : from >= x1) continue; var keep = g.Save(); g.SetClip(right ? new RectangleF(x0 - 9 * S, y, from - x0 + 9 * S, 120 * S) : new RectangleF(from, y, x1 + 9 * S - from, 120 * S), CombineMode.Intersect); link(k, true, air, x0, x1); g.Restore(keep); } else link(k, used, air, x0, x1);
            }
            using (var c = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var blue = new SolidBrush(Theme.BlueText))
                foreach (int id in ids)
                {
                    bool use = id == s.From || id == s.To || s.Everyone && id <= 2; float mx = px(id), ty = cy + dot / 2 + 7 * S; Kit.Icon(g, icons[id], new RectangleF(mx - dot / 2, cy - dot / 2, dot, dot), use ? Theme.BlueText : quiet);
                    Draw.Str(g, names[id], Draw.fName, use ? blue : ink, new RectangleF(mx - slot / 2, ty, slot, 18 * S), c); Draw.Str(g, a[id], Draw.fSmall, mut, new RectangleF(mx - slot / 2 + 2 * S, ty + 19 * S, slot - 4 * S, 18 * S), c); if (g.MeasureString(b2[id], Draw.fMonoS).Width <= slot) /* whole or not at all: the frame below has it too */ Draw.Str(g, b2[id], Draw.fMonoS, mut, new RectangleF(mx - slot / 2 + 2 * S, ty + 37 * S, slot - 4 * S, 18 * S), c);
                }
            if (!moves && t < 1 && trekFade == 0) { float rr = dot / 2 + (2 + 7 * Motion.Out(t)) * S; using (var p = new Pen(Color.FromArgb((int)(200 * (1 - t)), Theme.Blue), 2 * S)) g.DrawEllipse(p, px(s.From) - rr, cy - rr, 2 * rr, 2 * rr); }   /* nothing travels in this step: where the work is done, once */
            PaintPacket(g, s, hx, y, cy - dot / 2 - 3 * S, x, x + w); TrekVeil(g); return y + 172 * S;
        }
        static void Wave(Graphics g, Pen p, float x0, float x1, float y, float amp, float len, float turn)
        {
            int n = Math.Max(8, (int)((x1 - x0) / (2 * S))); var pts = new PointF[n + 1]; for (int i = 0; i <= n; i++) { float u = (x1 - x0) * i / n, edge = Math.Min(1, Math.Min(u, x1 - x0 - u) / (8 * S)); pts[i] = new PointF(x0 + u, y + (float)Math.Sin((u / len + turn) * 2 * Math.PI) * amp * edge); } g.DrawLines(p, pts);
        }
        // the packet, as its headers: what it says on top, the layers under it in the order they are sent. Blue: written in this step
        void PaintPacket(Graphics g, PacketWalk.Step s, float at, float y, float foot, float left, float right)
        {
            string say = s.Label == "" ? "" : s.Label + (s.Everyone ? ", " + L.T("to everyone") : ""); if (say == "" && s.Frame.Count == 0 && TrekT >= 1) return; float pad = 8 * S, h = 21 * S, open = trekFade > 0 ? 1 : Motion.Out(TrekT / 0.35), t = TrekT; bool wire = s.On == 1 && s.From != s.To && s.Frame.Count == 0 && t < 1; var boxes = wire ? TrekLast().Select(z => Tuple.Create(z, 1f)).ToList() : TrekBoxes(s, open); float bw = boxes.Sum(z => (g.MeasureString(z.Item1.Name, Draw.fSmall).Width + pad) * z.Item2), tw = g.MeasureString(say, Draw.fName).Width, all = Math.Max(bw, tw), x = Math.Max(left, Math.Min(right - all, at - all / 2)), cx = x + (all - bw) / 2, top = y + 20 * S;
            using (var nw = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) using (var blue = new SolidBrush(Theme.BlueText)) using (var ink = new SolidBrush(Theme.Ink)) using (var gap = new Pen(Theme.Card, 1.5f * S)) using (var p = new Pen(Theme.Rail, S))
            {
                if (say != "") Draw.Str(g, say, Draw.fName, blue, new RectangleF(x + (all - tw) / 2 - 2, s.Frame.Count > 0 ? y : top, tw + 4, 19 * S), nw); g.DrawLine(p, at, top + h + 2 * S, at, foot);
                float bx0 = cx; foreach (var b in boxes)
                {
                    var l = b.Item1; bool fresh = l.Cells.Any(z => z.New); float whole = g.MeasureString(l.Name, Draw.fSmall).Width + pad, cw = whole * b.Item2; if (cw < 3 * S) { cx += cw; continue; } var r = new RectangleF(cx, top, cw - 2 * S, h); Theme.Fill(g, r, 4 * S, fresh ? Theme.BlueSoft : Theme.Track);
                    if (b.Item2 >= 1) Draw.Str(g, l.Name, Draw.fSmall, fresh ? blue : ink, r, nw); else { var keep = g.Save(); g.SetClip(r, CombineMode.Intersect); Draw.Str(g, l.Name, Draw.fSmall, fresh ? blue : ink, new RectangleF(cx - (whole - cw) / 2, top, whole - 2 * S, h), nw); g.Restore(keep); } cx += cw;
                }
                if (wire) Bits(g, new RectangleF(bx0, top, cx - bx0, h), Math.Min(1, t / 0.3f), Math.Max(0, (t - 0.75f) / 0.25f));
            }
        }

        // this step's headers, each with how far open it is (1 = whole): the ones put on in this step open, the ones taken off close
        List<Tuple<PacketWalk.Layer, float>> TrekBoxes(PacketWalk.Step s, float open)
        {
            var res = new List<Tuple<PacketWalk.Layer, float>>(); var old = trekOld; if (old == null || open >= 1) { foreach (var l in s.Frame) res.Add(Tuple.Create(l, 1f)); return res; }
            foreach (var l in old.Where(o => !s.Frame.Any(n => n.Name == o.Name))) res.Add(Tuple.Create(l, 1 - open)); foreach (var l in s.Frame) res.Add(Tuple.Create(l, old.Any(o => o.Name == l.Name) ? 1f : open)); return res;
        }
        // the packet as it was last seen before the step you are on
        List<PacketWalk.Layer> TrekLast() { for (int i = Math.Min(trekAt, trek.Count) - 1; i >= 0; i--) if (trek[i].Frame.Count > 0) return trek[i].Frame; return new List<PacketWalk.Layer>(); }
        // on a wire or in the air there are no boxes, only bits: the packet breaks up into ones and zeros (amount 0..1), and they run out into the
        // signal where it ends (gone 0..1). Always the same squares, so nothing flickers between two frames
        static void Bits(Graphics g, RectangleF r, float amount, float gone)
        {
            float c = 5 * S; int nx = (int)Math.Ceiling(r.Width / c), ny = (int)Math.Ceiling(r.Height / c); var was = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
            using (var back = new SolidBrush(Theme.Page)) using (var one = new SolidBrush(Theme.Blue)) using (var zero = new SolidBrush(Theme.Rail))
                for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) { uint n = unchecked((uint)(i * 73856093 ^ j * 19349663) * 2654435761u); if ((n >> 8 & 255) >= amount * 256) continue; float px = r.X + i * c, py = r.Y + j * c; g.FillRectangle(back, px, py, c, c); if ((n >> 12 & 255) < gone * 256) continue; g.FillRectangle((n >> 20 & 1) == 1 ? one : zero, px + S, py + S, c - 2 * S, c - 2 * S); }
            g.SmoothingMode = was;
        }

        // the slider over the steps: drag it, or press anywhere on it. One notch a step; redrawn only when the step changes
        RectangleF trekBar; int trekDrag; Action<Graphics> trekDraw;
        float PaintTrekBar(Graphics g, DestResult d, List<PacketWalk.Step> all, int at, float x, float y, float w)
        {
            string n = (at + 1).ToString(CultureInfo.InvariantCulture) + " / " + all.Count.ToString(CultureInfo.InvariantCulture); float nw = g.MeasureString("00 / 00", Draw.fSmall).Width + 14 * S, r = 8 * S, cy = y + 12 * S; trekBar = new RectangleF(x + r, cy - 3 * S, w - nw - 2 * r, 6 * S); Func<int, float> px = i => trekBar.X + trekBar.Width * i / Math.Max(1, all.Count - 1); float kx = trekScrub < 0 ? px(at) : trekBar.X + trekBar.Width * (at - 1 + trekScrub) / Math.Max(1, all.Count - 1); trekBarDraw = gg => PaintTrekBar(gg, d, all, at, x, y, w);
            Theme.Fill(g, trekBar, 3 * S, Theme.Track); if (kx > trekBar.X + 6 * S) Theme.Fill(g, new RectangleF(trekBar.X, trekBar.Y, kx - trekBar.X, trekBar.Height), 3 * S, Theme.Blue);
            using (var gap = new SolidBrush(Theme.Page)) for (int i = 1; i < all.Count; i++) if (all[i].Ch != all[i - 1].Ch) { float gx = (px(i) + px(i - 1)) / 2; g.FillRectangle(gap, gx - S, trekBar.Y, 2 * S, trekBar.Height); }   /* the same groups as in the list */
            using (var b = new SolidBrush(Theme.Card)) g.FillEllipse(b, kx - r, cy - r, 2 * r, 2 * r); using (var p = new Pen(Theme.Blue, 2.5f * S)) g.DrawEllipse(p, kx - r + S, cy - r + S, 2 * r - 2 * S, 2 * r - 2 * S);
            using (var mut = new SolidBrush(Theme.Sub)) using (var far = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) Draw.Str(g, n, Draw.fSmall, mut, new RectangleF(x + w - nw, y, nw, 24 * S), far); return y + 38 * S;
        }
        // the layers down the right side, L7 at the top: slide to a layer and the nearest step on it opens; press the layer you are on for its next step
        RectangleF trekRail; int[] trekLayers = new int[0];
        float PaintTrekRail(Graphics g, List<PacketWalk.Step> all, int at, float x, float y)
        {
            trekLayers = all.Select(z => z.On).Distinct().OrderByDescending(z => z).ToArray(); float gap = 34 * S, cx = x + 8 * S, r = 8 * S; trekRail = new RectangleF(x, y + 2 * S, 36 * S, gap * trekLayers.Length);
            Func<int, float> cy = i => trekRail.Y + gap * (i + 0.5f); Theme.Fill(g, new RectangleF(cx - 3 * S, cy(0), 6 * S, cy(trekLayers.Length - 1) - cy(0)), 3 * S, Theme.Track);
            using (var mid = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) using (var card = new SolidBrush(Theme.Card)) using (var tick = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var blue = new SolidBrush(Theme.BlueText)) using (var p = new Pen(Theme.Blue, 2.5f * S))
                for (int i = 0; i < trekLayers.Length; i++)
                {
                    bool cur = trekLayers[i] == all[at].On; if (cur) { g.FillEllipse(card, cx - r, cy(i) - r, 2 * r, 2 * r); g.DrawEllipse(p, cx - r + S, cy(i) - r + S, 2 * r - 2 * S, 2 * r - 2 * S); } else g.FillEllipse(tick, cx - 1.5f * S, cy(i) - 1.5f * S, 3 * S, 3 * S);
                    Draw.Str(g, "L" + trekLayers[i], Draw.fSmall, cur ? blue : sub, new RectangleF(cx + 11 * S, cy(i) - gap / 2, 24 * S, gap), mid);
                }
            return trekRail.Bottom;
        }
        bool TrekRailHit(Point p) { var sp = destCanvas.AutoScrollPosition; var r = trekRail; r.Inflate(6 * S, 0); return TrekLive && trekRail.Height > 0 && r.Contains(p.X - sp.X, p.Y - sp.Y); }
        void TrekLayer(Point p, bool pressed)
        {
            if (!TrekLive || trekLayers.Length == 0 || trekRail.Height <= 0) return; int i = (int)Math.Floor((p.Y - destCanvas.AutoScrollPosition.Y - trekRail.Y) / trekRail.Height * trekLayers.Length), on = trekLayers[Math.Max(0, Math.Min(trekLayers.Length - 1, i))], n = trek.Count, to = -1;
            if (on == trek[trekAt].On) { if (!pressed) return; for (int k = 1; k < n && to < 0; k++) if (trek[(trekAt + k) % n].On == on) to = (trekAt + k) % n; }
            else for (int k = 1; k < n && to < 0; k++) { if (trekAt + k < n && trek[trekAt + k].On == on) to = trekAt + k; else if (trekAt - k >= 0 && trek[trekAt - k].On == on) to = trekAt - k; }
            if (to >= 0) { StepStopPlay(); TrekStop(); trekAt = to; StepDraw(); }
        }
        bool TrekLive { get { return tab == "dest" && trekOn && dest != null && dest.Done && trek != null && trekOf == dest && trekAt < trek.Count; } }
        void TrekSlide(Point p) { if (trekDrag == 3) TrekListTo((int)Math.Round((p.Y - destCanvas.AutoScrollPosition.Y - trekListBar.Y - 18 * S) / Math.Max(1, trekListBar.Height - 36 * S) * trekMost)); else if (trekDrag == 2) TrekLayer(p, false); else TrekTo(p); }
        bool TrekHit(Point p) { var sp = destCanvas.AutoScrollPosition; var r = trekBar; r.Inflate(10 * S, 11 * S); return TrekLive && trekBar.Width > 0 && r.Contains(p.X - sp.X, p.Y - sp.Y); }
        void TrekTo(Point p)
        {
            if (trek == null || trekOf != dest || trekBar.Width <= 0) return; double f = Math.Max(0, Math.Min(trek.Count - 1, (p.X - destCanvas.AutoScrollPosition.X - trekBar.X) / (double)trekBar.Width * (trek.Count - 1))); int i = (int)Math.Round(f);
            if (Motion.On && trekDrag == 1)   /* the packet follows the hand: between two notches it is on its way to the next one */
            {
                i = (int)Math.Ceiling(f - 0.04); float part = i == 0 || i - f < 0.04 ? 1 : (float)Math.Max(0, 1 - (i - f)); bool same = i == trekAt; if (same && Math.Abs(part - (trekScrub < 0 ? 1 : trekScrub)) < 0.005f) return;
                StepStopPlay(); TrekStop(); if (!same) trekAt = i; trekOld = i > 0 ? trek[i - 1].Frame : null; trekScrub = part; if (same) { TrekPart(trekBar, 12 * S); TrekPart(trekStage, 3); } else StepDraw(); return;
            }
            if (i == trekAt) return; StepStopPlay(); TrekStop(); trekAt = i; StepDraw();
        }
        // let go between two notches: the packet goes on from there and arrives
        void TrekLetGo()
        {
            bool l = trekDrag == 3, part = trekDrag == 1 && trekScrub >= 0 && trekScrub < 1; trekDrag = 0; if (l) TrekListDraw(); if (!part) { trekScrub = -1; return; }
            float from = trekScrub; var old = trekOld; DateTime at = DateTime.UtcNow; Motion.Run(destCanvas, "trek", delegate { if (!TrekLive) return false; double p = (DateTime.UtcNow - at).TotalMilliseconds / Motion.Menu; trekScrub = (float)(from + (1 - from) * Math.Min(1, p)); TrekPart(trekBar, 12 * S); TrekPart(trekStage, 3); return p < 1; }, delegate { trekScrub = -1; trekOld = null; TrekPart(trekBar, 12 * S); TrekPart(trekStage, 3); });
        }
        // one part of the page painted now, by itself: two parts waiting together would be painted as one box around both
        void TrekPart(RectangleF r, float more) { if (destCanvas.IsDisposed || r.Width <= 0) return; r.Offset(destCanvas.AutoScrollPosition.X, destCanvas.AutoScrollPosition.Y); r.Inflate(more, more); if (r.Bottom <= 0 || r.Top >= destCanvas.Height) return; destCanvas.Invalidate(Rectangle.Ceiling(r)); if (destCanvas.IsHandleCreated) destCanvas.Update(); }
        void TrekWire()
        {
            destCanvas.MouseDown += (s, e) => { if (e.Button != MouseButtons.Left) return; if (TrekHit(e.Location)) { trekDrag = 1; TrekTo(e.Location); } else if (TrekRailHit(e.Location)) { trekDrag = 2; TrekLayer(e.Location, true); } else if (TrekListHit(e.Location)) { trekDrag = 3; TrekSlide(e.Location); TrekListDraw(); } }; destCanvas.MouseUp += delegate { TrekLetGo(); }; destCanvas.TouchUp = TrekLetGo;   /* 1: the steps, 2: the layers, 3: the list */
            destCanvas.MouseMove += (s, e) => { if (trekDrag > 0 && e.Button != MouseButtons.Left) TrekLetGo(); if (trekDrag > 0) TrekSlide(e.Location); }; destCanvas.TouchGrab = pt => { trekDrag = TrekHit(pt) ? 1 : TrekRailHit(pt) ? 2 : TrekListHit(pt) ? 3 : 0; return trekDrag > 0; }; destCanvas.TouchDrag = TrekSlide; destCanvas.WheelGrab = TrekWheel;
        }
        // while the packet moves, only its strip is painted: nothing else on the page is measured, drawn or listed again
        bool TrekOnlyStage(Graphics g, Rectangle clip)
        {
            if (tab != "dest" || !trekOn || trekOf != dest || clip.Width >= destCanvas.ClientSize.Width) return false; var sp = destCanvas.AutoScrollPosition; Func<RectangleF, float, bool> inside = (r, more) => { r.Offset(sp.X, sp.Y); r.Inflate(more, more); return r.Width > 0 && r.Contains(clip); };
            var draw = trekDraw != null && inside(trekStage, 5) ? trekDraw : trekBarDraw != null && inside(trekBar, 14 * S) ? trekBarDraw : trekBitsDraw != null && inside(trekBitsAt, 5) ? trekBitsDraw : null; if (draw == null) return false;
            bool spots = spotOnly; spotOnly = true; try { g.TranslateTransform(sp.X, sp.Y); draw(g); } finally { spotOnly = spots; } return true;
        }
        // the page or the view is left: no timer and no picture stays behind
        void TrekLeave() { StepStopPlay(); TrekStop(); Motion.Stop(destCanvas, "trekbits"); trekDraw = trekBarDraw = trekBitsDraw = null; trekDrag = 0; if (trekMap != null) { trekMap.Dispose(); trekMap = null; trekMapKey = ""; } }

        // the packet moves once when you step to it, under a second, and then rests where it arrived. From the keyboard it is there at once; a click
        // on the way goes straight on from the next step. Reduced: the strip fades in, nothing travels
        DateTime trekFrom; double trekMs; bool trekRuns; RectangleF trekStage; float trekScrub = -1, trekFade; List<PacketWalk.Layer> trekOld; Action<Graphics> trekBarDraw, trekBitsDraw; RectangleF trekBitsAt; DateTime trekBitsFrom; bool trekBitsOn;
        float TrekT { get { return trekScrub >= 0 ? trekScrub : !trekRuns || trekFade > 0 ? 1 : (float)Math.Max(0, Math.Min(1, (DateTime.UtcNow - trekFrom).TotalMilliseconds / trekMs)); } }
        void TrekStop() { Motion.Stop(destCanvas, "trek"); trekRuns = false; trekScrub = -1; trekFade = 0; trekOld = null; }
        void TrekMove(List<PacketWalk.Step> all, int was)
        {
            TrekStop(); trekFly = null; trekRests = false; int lv = Motion.Level; if (lv == 0 || Motion.ByKey) return; var s = all[trekAt]; trekFrom = DateTime.UtcNow; trekRuns = true;
            if (lv == 1) { trekFade = 1; Motion.Run(destCanvas, "trek", delegate { trekFade = 1 - (float)((DateTime.UtcNow - trekFrom).TotalMilliseconds / Motion.Fade); bool on = TrekLive && trekFade > 0; if (!on) trekFade = 0; TrekPart(trekStage, 3); return on; }, delegate { trekRuns = false; trekFade = 0; }); return; }
            trekOld = was == trekAt - 1 && was >= 0 ? all[was].Frame : null; trekMs = s.Ch == 6 ? Motion.Step : s.From == s.To ? 450 : Math.Min(Motion.Step, 450 + 150 * Math.Abs(s.To - s.From));
            Motion.Run(destCanvas, "trek", delegate { bool on = TrekLive && !trekRests && TrekT < 1; if (on) TrekFrame(); return on; }, delegate { trekRuns = false; trekOld = null; trekFly = null; TrekPart(trekStage, 3); });
        }
        // on the map only the stretch between the last picture's packet and this one's (a little ahead, for the time the painting takes) is drawn again
        Func<float, PointF> trekFly; float trekWent; bool trekRests;   /* trekRests: no stretch of this step is on the map, so there is nothing to move */
        void TrekFrame()
        {
            if (trekFly == null) TrekPart(trekStage, 3); else { var a = TrekArea(Motion.InOut(Math.Min(1, TrekT + 60 / trekMs))); if (a.Width > 0) TrekPart(a, 1); }
        }
        RectangleF TrekArea(float to)
        {
            float from = Math.Max(0, trekWent - 1 / 24f); var a = new RectangleF(trekFly(from), SizeF.Empty);
            for (int i = 1; i <= 8; i++) a = RectangleF.Union(a, new RectangleF(trekFly(from + (to - from) * i / 8f), SizeF.Empty)); a.Inflate(12 * S, 10 * S); a.Intersect(trekStage); return a;
        }
        // Reduced: the strip under a page-coloured veil that lifts
        void TrekVeil(Graphics g) { if (trekFade <= 0) return; using (var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Min(1, trekFade)), Theme.Page))) g.FillRectangle(b, trekStage.X, trekStage.Y, trekStage.Width, trekStage.Height - 6 * S); }
        // the bits open downwards under their button; closing is instant
        void TrekBitsGo() { trekBits = !trekBits; Motion.Stop(destCanvas, "trekbits"); if (trekBits && Motion.On && !Motion.ByKey) { trekBitsFrom = DateTime.UtcNow; trekBitsOn = true; Motion.Run(destCanvas, "trekbits", delegate { bool on = TrekLive && trekBits && (DateTime.UtcNow - trekBitsFrom).TotalMilliseconds < Motion.Menu; if (on) TrekPart(trekBitsAt, 3); return on; }, delegate { trekBitsOn = false; TrekPart(trekBitsAt, 3); }); } StepDraw(); }
        void PaintTrekBits(Graphics g, DestResult d, PacketWalk.Step s, float x, float y, float w)
        {
            var keep = g.Save(); if (trekBitsOn && trekBitsAt.Width > 0) g.SetClip(new RectangleF(x, y, w, trekBitsAt.Height * Motion.Out((DateTime.UtcNow - trekBitsFrom).TotalMilliseconds / Motion.Menu)), CombineMode.Intersect);
            foreach (var l in s.Frame) { var bits = PacketBits.Of(l, d.Net, s.From == PacketWalk.PC || s.To == PacketWalk.PC); if (bits != null) y = WalkTable(g, bits, x, y, w); } g.Restore(keep);
        }

        // the points the radio can choose from: each one is a strength (distance from the middle) and a phase (direction)
        float PaintPoints(Graphics g, int bits, float x, float y, float w)
        {
            float box = 132 * S; int nx = 1 << ((bits + 1) / 2), ny = 1 << (bits / 2); float step = (box - 14 * S) / Math.Max(nx, 2), r = Math.Max(0.6f * S, Math.Min(3.5f * S, step * 0.3f)), mx = x + box / 2, my = y + box / 2;
            using (var ax = new Pen(Theme.Rail, S)) using (var b = new SolidBrush(Theme.Blue)) using (var ink = new SolidBrush(Theme.Sub))
            {
                g.DrawLine(ax, x, my, x + box, my); g.DrawLine(ax, mx, y, mx, y + box); for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) { float px = mx + (i - (nx - 1) / 2f) * step, py = my + (j - (ny - 1) / 2f) * step; g.FillEllipse(b, px - r, py - r, 2 * r, 2 * r); }
                string t = string.Format(L.T("{0} points, so each one carries {1} bits. How far from the middle is the wave's strength, the direction is its phase."), (1 << bits).ToString("N0", CultureInfo.CurrentCulture), bits); Draw.Str(g, t, Draw.fBody, ink, new RectangleF(x + box + 16 * S, y + 4 * S, Math.Max(60 * S, w - box - 16 * S), box));
            }
            return y + box + 16 * S;
        }

        // out there: the world map, zoomed to this route - you, the cities the routers name, and the server when its place is known
        float PaintWalkMap(Graphics g, DestResult d, PacketWalk.Step s, float x, float y, float w, bool only = false)
        {
            double reach; var spots = PacketWalk.Spots(d, out reach); var me = spots.FirstOrDefault(z => z.Me); float mh = Math.Min(270 * S, w * 0.42f), t01 = TrekT, go = Motion.InOut(t01); trekStage = new RectangleF(x, y, w, mh); PointF fly = PointF.Empty; var now6 = new List<PointF[]>(); float strip = PaintHops(null, g, d, s, 0, 0, w); var mr = new RectangleF(x, y, w, mh);
            double lo0 = -125, lo1 = 25, la0 = 5, la1 = 65, span = 26;
            if (spots.Count > 0) { lo0 = spots.Min(z => z.Lon); lo1 = spots.Max(z => z.Lon); la0 = spots.Min(z => z.Lat); la1 = spots.Max(z => z.Lat); }
            if (!double.IsNaN(reach) && me != null) { double dy = Math.Min(20, reach / 111), dx = Math.Min(40, dy / Math.Max(0.2, Math.Cos(me.Lat * Math.PI / 180))); lo0 = Math.Min(lo0, me.Lon - dx); lo1 = Math.Max(lo1, me.Lon + dx); la0 = Math.Min(la0, me.Lat - dy); la1 = Math.Max(la1, me.Lat + dy); }
            double wide = Math.Max(span, (lo1 - lo0) * 1.25), high = Math.Max(span * 0.4, (la1 - la0) * 1.35), k = Math.Min(mr.Width / wide, mr.Height / high); k = Math.Max(k, mr.Width / 360.0); double mx = (lo0 + lo1) / 2, my = (la0 + la1) / 2;
            var world = new RectangleF((float)(mr.Width / 2 - (mx + 180) * k), (float)(mr.Height / 2 - (WorldMap.Top - my) * k), (float)(360 * k), (float)((WorldMap.Top - WorldMap.Bottom) * k)); string key = string.Format(CultureInfo.InvariantCulture, "{0}x{1} {2:0.00} {3:0.00} {4:0.00} {5}{6}", (int)mr.Width, (int)mr.Height, mx, my, k, Theme.Dark, Theme.Blue.ToArgb());
            if (trekMap == null || trekMapKey != key) { if (trekMap != null) trekMap.Dispose(); trekMap = new Bitmap(Math.Max(1, (int)mr.Width), Math.Max(1, (int)mr.Height)); trekMapKey = key; WorldMap.Paint(trekMap, c => Theme.Track, world); }
            var clip = g.Save(); g.SetClip(mr, CombineMode.Intersect); g.DrawImageUnscaled(trekMap, (int)mr.X, (int)mr.Y); var at = new RectangleF(mr.X + world.X, mr.Y + world.Y, world.Width, world.Height); Func<PacketWalk.Spot, PointF> pt = z => WorldMap.Proj((float)z.Lon, (float)z.Lat, at);
            if (!double.IsNaN(reach) && me != null) { var c = pt(me); float ry = (float)(reach / 111 * k), rx = (float)(ry / Math.Max(0.2, Math.Cos(me.Lat * Math.PI / 180))); using (var p = new Pen(Theme.Muted, 1.5f * S) { DashStyle = DashStyle.Dash }) g.DrawEllipse(p, c.X - rx, c.Y - ry, 2 * rx, 2 * ry); }
            bool last = s.HopA < 0; int upto = last ? int.MaxValue : s.HopB; var done = spots.Where(z => z.A <= upto).ToList();
            for (int i = 1; i < spots.Count; i++)
            {
                PointF a = pt(spots[i - 1]), b = pt(spots[i]); bool been = spots[i].A <= upto, now = been && (last ? i == spots.Count - 1 : spots[i].B >= s.HopA); var mid = new PointF((a.X + b.X) / 2, Math.Max(mr.Y + 8 * S, Math.Min(a.Y, b.Y) - Math.Abs(b.X - a.X) * 0.12f)); if (now) now6.Add(new[] { a, mid, b }); bool draws = now && t01 < 1;   /* the stretch in use is drawn as the packet goes along it */
                using (var p = new Pen(been && !draws ? Theme.Blue : Theme.Rail, (now ? 3 : 2) * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, DashStyle = been && !draws ? DashStyle.Solid : DashStyle.Dash }) g.DrawBezier(p, a, mid, mid, b);
            }
            if (t01 < 1 && now6.Count > 0)   /* the packet, on its way along this step's stretch: under the names, so they stay readable */
            {
                float e = go * now6.Count; int k6 = Math.Min(now6.Count - 1, (int)e); Func<PointF[], float, PointF> on = (q, u) => { float v = 1 - u; return new PointF(v * v * v * q[0].X + 3 * v * u * (v + u) * q[1].X + u * u * u * q[2].X, v * v * v * q[0].Y + 3 * v * u * (v + u) * q[1].Y + u * u * u * q[2].Y); }; fly = on(now6[k6], e - k6); if (trekRuns && trekFade == 0) { trekWent = go; trekFly = u => { float e1 = u * now6.Count; int k1 = Math.Min(now6.Count - 1, (int)e1); return on(now6[k1], e1 - k1); }; }
                using (var tp = new Pen(Theme.Blue, 3 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) for (int k0 = 0; k0 <= k6; k0++) { float far = k0 < k6 ? 1 : e - k6; if (far > 0.01f) g.DrawLines(tp, Enumerable.Range(0, (int)Math.Ceiling(far * 24)).Select(z => on(now6[k0], z / 24f)).Concat(new[] { on(now6[k0], far) }).ToArray()); }
                var fr = new RectangleF(fly.X - 8 * S, fly.Y - 5 * S, 16 * S, 10 * S); Theme.Fill(g, fr, 3 * S, Theme.Blue); using (var pp = new Pen(Theme.Card, 1.5f * S)) using (var path = Theme.Round(fr, 3 * S)) g.DrawPath(pp, path);
            }
            var taken = new List<RectangleF>();
            foreach (var z in spots)
            {
                var p = pt(z); bool been = z.Me || z.A <= upto, now = been && !z.Me && (last ? z.End : z.B >= s.HopA); float r = (now || z.Me || z.End ? 6 : 4.5f) * S; using (var b = new SolidBrush(z.Me ? Theme.Card : been ? Theme.Blue : Theme.Muted)) g.FillEllipse(b, p.X - r, p.Y - r, 2 * r, 2 * r); if (z.Me) using (var bp = new Pen(Theme.Blue, 2 * S)) g.DrawEllipse(bp, p.X - r, p.Y - r, 2 * r, 2 * r);
                string t = z.Me ? L.T("You and your router") : z.Name + "  ·  " + (z.A + 1) + (z.B > z.A ? "-" + (z.B + 1) : "") + (z.End ? "  ·  " + L.T("the server") : ""); var ts = g.MeasureString(t, Draw.fSmall);   /* the label goes where there's room: right, left, above, under */
                var tries = new[] { new PointF(p.X + 10 * S, p.Y - ts.Height / 2), new PointF(p.X - 10 * S - ts.Width, p.Y - ts.Height / 2), new PointF(p.X - ts.Width / 2, p.Y - 10 * S - ts.Height), new PointF(p.X - ts.Width / 2, p.Y + 10 * S), new PointF(p.X + 10 * S, p.Y + 12 * S), new PointF(p.X + 10 * S, p.Y - 12 * S - ts.Height) };
                foreach (var o in tries) { var lr = new RectangleF(o.X - 3 * S, o.Y - 1, ts.Width + 6 * S, ts.Height + 2); if (!mr.Contains(lr) || taken.Any(q => q.IntersectsWith(lr))) continue; taken.Add(lr); Theme.Fill(g, lr, 5 * S, Theme.Card); using (var b = new SolidBrush(now || z.Me ? Theme.Ink : Theme.Sub)) Draw.Str(g, t, Draw.fSmall, b, o.X, o.Y); break; }
            }
            if (now6.Count == 0) trekRests = true; TrekVeil(g); g.Restore(clip); if (only) return y;   /* the packet moved: the map alone, not the words and hops under it */
            string say = !double.IsNaN(reach) ? string.Format(L.T("The server's city isn't known. From its answer time, it is within {0} km (dashed line)."), (Math.Ceiling(reach / 50) * 50).ToString("N0", CultureInfo.CurrentCulture)) : me == null ? L.T("Pick your place in Weather to see yourself here.") : d.Placed != null ? L.T("Cities come from a public address lookup, so they can be wrong. The numbers are the hops.") : L.T("Cities come from the routers' own names. The numbers are the hops.");
            using (var mut = new SolidBrush(Theme.Muted)) Draw.Str(g, say, Draw.fSmall, mut, new RectangleF(x, y + mh + 6 * S, w, 20 * S)); PaintHops(g, g, d, s, x, y + mh + 36 * S, w); return y + mh + 36 * S + strip + 14 * S;
        }

        // every router the trace met, in order: its number, how long there and back, and whose it is. Hollow: it didn't answer
        float PaintHops(Graphics paint, Graphics g, DestResult d, PacketWalk.Step s, float x, float y, float w)
        {
            var hops = d.Hops; if (hops == null || hops.All(z => z.Item1 == null)) return 0; if (paint == null) return 78 * S;
            int end = hops.FindIndex(z => z.Item1 == d.Addr), n = end >= 0 ? end + 1 : hops.FindLastIndex(z => z.Item1 != null) + 1; float slot = Math.Min(84 * S, w / n), dot = Math.Min(24 * S, slot - 5 * S), cy = y + 36 * S; var nets = PacketWalk.Nets(d, end >= 0 ? end : n);
            Func<int, bool> cur = i => s.HopA >= 0 ? i >= s.HopA && i <= s.HopB : i == n - 1;
            using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) using (var mut = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink))
            {
                var said2 = new List<Tuple<string, int>>(); Action<string, int, int> owner = (t, a, b) => { if (t != "") said2.Add(Tuple.Create(t, a)); };
                if (nets.Count == 0 || nets[0].Item2 > 0) owner(L.T("Your router"), 0, 0); foreach (var z in nets) owner(z.Item1, z.Item2, z.Item3); if (end >= 0) owner(L.T("Server"), end, end);
                float stop = x + w; for (int k = said2.Count - 1; k >= 0; k--)   /* from the right: each name may run on until the next one starts; the last one ends at the edge */
                {
                    float lx = x + slot * said2[k].Item2 + (slot - dot) / 2, tw = g.MeasureString(said2[k].Item1, Draw.fSmall).Width + 2; if (lx + tw > stop && k == said2.Count - 1) lx = Math.Max(x, stop - tw);
                    Draw.Str(g, said2[k].Item1, Draw.fSmall, cur(said2[k].Item2) ? ink : mut, new RectangleF(lx, y, Math.Max(0, stop - lx), 18 * S), nw); stop = lx - 6 * S;
                }
                for (int i = 0; i < n; i++)
                {
                    float mx = x + slot * i + slot / 2; bool on = cur(i), said = hops[i].Item1 != null; if (i > 0) using (var p = new Pen(on ? Theme.Blue : Theme.Rail, 2 * S)) g.DrawLine(p, mx - slot + dot / 2 + 1, cy, mx - dot / 2 - 1, cy);
                    var r = new RectangleF(mx - dot / 2, cy - dot / 2, dot, dot); if (said) using (var b = new SolidBrush(on ? Theme.Blue : Theme.Track)) g.FillEllipse(b, r); else using (var p = new Pen(on ? Theme.Blue : Theme.Rail, 1.5f * S)) g.DrawEllipse(p, r);
                    using (var b = new SolidBrush(on && said ? Color.White : said ? Theme.Ink : Theme.Muted)) Draw.Str(g, (i + 1).ToString(CultureInfo.InvariantCulture), Draw.fSmall, b, new RectangleF(r.X - 4 * S, r.Y, r.Width + 8 * S, r.Height), c);
                    if (said && slot > 38 * S) Draw.Str(g, hops[i].Item2.ToString("0", CultureInfo.CurrentCulture) + " ms", Draw.fSmall, mut, new RectangleF(mx - slot / 2, cy + dot / 2 + 2 * S, slot, 18 * S), c);
                }
            }
            return 78 * S;
        }

        static float[] WalkNeed(Graphics g, PacketWalk.Table t) { var need = new float[t.Head.Length]; for (int c = 0; c < need.Length; c++) need[c] = Math.Max(g.MeasureString(t.Head[c], Draw.fSmall).Width, t.Rows.Max(r => c < r.Length ? g.MeasureString(r[c], Draw.fMonoS).Width : 0)) + 14 * S; return need; }
        static float WalkWide(Graphics g, PacketWalk.Table t) { return WalkNeed(g, t).Sum(); }
        float WalkTableH(Graphics g, PacketWalk.Table t, float y, float w) { var was = g.Save(); g.SetClip(RectangleF.Empty); try { return WalkTable(g, t, 0, y, w); } finally { g.Restore(was); } }   /* only how tall it is */
        float WalkTable(Graphics g, PacketWalk.Table t, float x, float y, float w)
        {
            var need = WalkNeed(g, t); int n = need.Length; float sum = need.Sum(), over = sum - w;   /* too wide: the widest column gives way and its text takes more lines, so no bit is cut off */
            while (over > 1) { int big = Array.IndexOf(need, need.Max()); float second = need.Where((z, i) => i != big).DefaultIfEmpty(0).Max(), cut = Math.Min(over, Math.Max(8 * S, need[big] - second)); if (need[big] - cut < 56 * S) break; need[big] -= cut; over -= cut; }
            using (var mut = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink)) using (var line = new Pen(Theme.Line2)) using (var wrap = new StringFormat())
            {
                Draw.Str(g, t.Name, Draw.fName, ink, x, y); y += 24 * S; float cx = x; for (int c = 0; c < n; c++) { Draw.Str(g, t.Head[c], Draw.fSmall, mut, new RectangleF(cx + 6 * S, y, need[c] - 4 * S, 20 * S)); cx += need[c]; } y += 22 * S; g.DrawLine(line, x, y, x + w, y); y += 2 * S;
                for (int i = 0; i < t.Rows.Count; i++)
                {
                    var r = t.Rows[i]; float h = 17 * S; for (int c = 0; c < n && c < r.Length; c++) if (r[c] != "") h = Math.Max(h, g.MeasureString(r[c], Draw.fMonoS, new SizeF(need[c] - 8 * S, 9999), wrap).Height); if (i == t.Hit) Theme.Fill(g, new RectangleF(x, y, w, h + 6 * S), 6 * S, Theme.BlueSoft);
                    cx = x; bool quiet = r.Contains(PacketBits.NotRead) || r.Contains(PacketBits.Hidden); for (int c = 0; c < n && c < r.Length; c++) { Draw.Str(g, r[c], Draw.fMonoS, quiet ? mut : ink, new RectangleF(cx + 6 * S, y + 3 * S, need[c] - 8 * S, h + 2), wrap); cx += need[c]; } y += h + 7 * S;
                }
            }
            return y + 16 * S;
        }

        // the frame as it is: Ethernet around IP around TCP, each box holding the next, the check (FCS) at the very end. paint null: only the height
        float WalkFrame(Graphics paint, Graphics g, List<PacketWalk.Layer> f, int i, float x, float y, float w)
        {
            var l = f[i]; float top = y, pad = 10 * S, name = 66 * S, cx = x + pad + name, right = x + w - pad; if (paint != null) { float all = WalkFrame(null, g, f, i, x, y, w); using (var p = new Pen(Theme.Rail)) using (var path = Theme.Round(new RectangleF(x, y, w, all), 6 * S)) g.DrawPath(p, path); } y += 7 * S;
            using (var mut = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink)) using (var blue = new SolidBrush(Theme.BlueText)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (paint != null) Draw.Str(g, l.Name, Draw.fName, ink, x + pad, y + 8 * S); PacketWalk.Cell end = null;
                foreach (var c in l.Cells)
                {
                    if (c.Name == "FCS") { end = c; continue; } float cw = Math.Min(right - x - pad - name, Math.Max(g.MeasureString(c.Name, Draw.fSmall).Width, g.MeasureString(c.Val, Draw.fMonoS).Width) + 4 * S); if (cx + cw > right && cx > x + pad + name) { cx = x + pad + name; y += 40 * S; }
                    if (paint != null) { Draw.Str(g, c.Name, Draw.fSmall, mut, new RectangleF(cx, y, cw, 18 * S), nw); Draw.Str(g, c.Val, Draw.fMonoS, c.New ? blue : ink, new RectangleF(cx, y + 18 * S, cw, 18 * S), nw); } cx += cw + 14 * S;
                }
                y += 42 * S; if (i + 1 < f.Count) y += WalkFrame(paint, g, f, i + 1, x + pad, y, w - 2 * pad) + 8 * S;
                if (end != null) { if (paint != null) { Draw.Str(g, "FCS", Draw.fSmall, mut, x + pad, y); Draw.Str(g, end.Val, Draw.fMonoS, end.New ? blue : ink, x + pad + name, y + 1 * S); } y += 23 * S; }
            }
            return y - top;
        }
    }
}
