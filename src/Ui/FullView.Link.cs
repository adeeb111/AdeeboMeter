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
        /* 19 Dec (T48-3): the width you were on that day - the ring is drawn against it, as the day's crowding was counted */
        static int MyWidthOn(AirLog.Wars wr, DateTime d) { var me = wr.Nets.FirstOrDefault(n => n.Mine); int x; return me != null && me.WidthByDay.TryGetValue(d, out x) ? x : wr.MyWidth; }
        // hunters11 core ML-4: a value is data - a network called "Home" stays "Home". Only a value that is a known UI word
        // (for example "no answer") is translated, and never under a label that names something.
        static string LinkVal(string label, string v)
        {
            if (string.IsNullOrEmpty(v) || System.Text.RegularExpressions.Regex.IsMatch(label ?? "", "SSID|[Nn]ame|Network|Profile|Adapter|Description|Vendor|Driver|Router|DNS|Gateway|Domain")) return v;
            return L.T(v);
        }
        // ---------- Your connection
        Rectangle switchBtnRect; int switchSecs = -1;   /* hunters17: while listening, only the button's seconds repaint - not the whole Wi-Fi page every tick */
        Rectangle linkAskRect;   /* test6 (his PC: 4 whole-page paints in 5 s while Windows kept not answering): the waiting line alone repaints */
        string linkErr;   /* why the last read failed - shown instead of a "still asking" that never ends */
        // 1.1.9 (21 Dec): the slow part - the networks around you, the driver, the day's drops and DHCP trouble (LinkInfo.Air) - is
        // the soft run's kept read (PageKeep, "page:wifi"), read again only on Check again or when nothing is kept (an old
        // one is shown with its age). The 10 s readings while the page is open are the live part: signal, rates, addresses, traffic, router.
        // The page's last whole reading is kept too ("page:wifisnap"), so it opens on it - with its time - before the first one
        LinkInfo.Air linkAir; volatile bool linkAirWant, linkAirReading; DateTime linkSnapKept = DateTime.MinValue;
        void RefreshLink(bool now)
        {
            if (linkBusy || (!now && (DateTime.UtcNow - lastLink).TotalSeconds < 10)) return;
            linkBusy = true; lastLink = DateTime.UtcNow;
            var air = linkAirWant ? null : linkAir; bool want = linkAirWant, first = linkSnap == null; linkAirWant = false;
            if (want) { linkAirReading = true; PageKeep.Asked("wifi"); }
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin("Reading your Wi-Fi from Windows"); try { 
                if (IsDisposed) { linkBusy = false; return; }
                if (air == null && !want)
                {
                    var r = PageKeep.Kept("wifi"); var k = PageKeep.Unrow<LinkInfo.Air>(r); if (k != null) { k.At = r.At; air = k; }
                    if (first) { var rs = PageKeep.Kept("wifisnap"); var ks = PageKeep.Unrow<LinkSnap>(rs); if (ks != null) { ks.At = rs.At; var ka = air; try { BeginInvoke((Action)delegate { if (IsDisposed || linkSnap != null) return; linkSnap = ks; if (ka != null) linkAir = ka; linkCanvas.Invalidate(); }); } catch (InvalidOperationException) { } } }
                    if (air == null) { linkAirReading = true; PageKeep.Asked("wifi"); }
                }
                LinkSnap ls = null; WifiAdvisor.Extra ex = null;
                string err = null; try { ls = PageKeep.Testing ? null : LinkInfo.Collect(M, air); } catch (Exception e) { err = e.Message; Program.Log("link: " + e.Message); } if (ls != null) try { ex = WifiAdvisor.Fill(ls, M); } catch (Exception e) { Program.Log("link advisor: " + e.Message); }
                linkAirReading = false;
                if (ls != null && ls.Air != null && ls.Air != air) PageKeep.Keep("wifi", ls.Air);
                if (ls != null && (ls.Air != air || Clock.Age(linkSnapKept).TotalMinutes >= 30)) { linkSnapKept = DateTime.Now; PageKeep.Keep("wifisnap", ls, "Air"); }   /* the page's last whole reading, now and then - never every 10 s */
                if (IsDisposed || !IsHandleCreated) { linkBusy = false; return; }
                try { BeginInvoke((Action)delegate { linkBusy = false; if (IsDisposed) return; string was = linkErr; linkErr = ls == null ? (err ?? "no answer") : null; if (ls != null) { linkSnap = ls; linkExtra = ex; if (ls.Air != null) linkAir = ls.Air; } else lastLink = DateTime.UtcNow.AddSeconds(-5); if (ls == null && linkSnap == null && was == linkErr && !linkAskRect.IsEmpty) linkCanvas.Invalidate(linkAskRect); else linkCanvas.Invalidate(); }); } catch { linkBusy = false; }   /* 1.1.6 walk: a failed read left "Asking Windows..." up for good */
            } finally { __bz.End(); } });
        }
        float RowsCard(Graphics g, string title, List<string[]> rows, RectangleF cr, string keyPrefix)
        {
            Kit.Box(g, cr);
            using (var mb = new SolidBrush(Theme.Ink)) g.DrawString(Kit.Sent(title), Draw.fBodyB, mb, cr.X + 14 * S, cr.Y + 12 * S);   /* 24 Nov: sentence case */
            Hint(linkCanvas, new RectangleF(cr.X, cr.Y, cr.Width, 26 * S), keyPrefix + title);
            float ry = cr.Y + 34 * S, lw = Math.Min(210 * S, cr.Width * 0.46f);
            using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                foreach (var row in rows)
                {
                    g.DrawString(L.T(row[0]), Draw.fBody, muted, new RectangleF(cr.X + 14 * S, ry, lw, 20 * S), nowrap);
                    using (var vb = new SolidBrush(row.Length > 2 && row[2] != "0" ? Theme.LvText(int.Parse(row[2], CultureInfo.InvariantCulture)) : Theme.Ink))
                        g.DrawString(LinkVal(row[0], row[1]), Draw.fBodyB, vb, new RectangleF(cr.X + 14 * S + lw, ry, cr.Width - lw - 28 * S, 20 * S), nowrap);
                    Hint(linkCanvas, new RectangleF(cr.X, ry - 2 * S, cr.Width, 22 * S), "link." + row[0]);
                    ry += 22 * S;
                }
            return ry;
        }
        void PaintLink(Graphics g)
        {
            g.TranslateTransform(linkCanvas.AutoScrollPosition.X, linkCanvas.AutoScrollPosition.Y);
            Begin(linkCanvas);
            float x = 24 * S, y = 6 * S, w = linkCanvas.ClientSize.Width - 48 * S;
            var ls = linkSnap;
            if (ls == null) { using (var mb = new SolidBrush(Theme.Muted)) { int secs = (int)(DateTime.UtcNow - lastLink).TotalSeconds; linkAskRect = Rectangle.Ceiling(new RectangleF(x + linkCanvas.AutoScrollPosition.X, y + 10 * S + linkCanvas.AutoScrollPosition.Y, w, 30 * S)); g.DrawString(linkErr != null ? L.T("Windows didn't answer about your connection - asking again in a few seconds.") + "  (" + linkErr + ")" : Voice.P("Asking Windows about your connection...", "Reading...") + (secs >= 2 ? "  " + secs + " s" : ""), Draw.fBody, mb, new RectangleF(x, y + 10 * S, w, 30 * S));
                  if (linkErr == null && secs >= 2) using (var db = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Windows' Wi-Fi report can take 10 to 15 seconds."), Draw.fSmall, db, new RectangleF(x, y + 40 * S, w, 40 * S)); } return; }   /* 1.1.6 test: a still line read as stuck */
            { var la = linkAir; y = KeptLine(g, linkCanvas, x, y + 4 * S, w, la == null ? DateTime.MinValue : la.At, linkAirReading, delegate { linkAirWant = true; RefreshLink(true); }); }   /* 1.1.9: the networks around you, the driver and the day's drops - when they were read, and Refresh */
            string title = L.T(ls.Wifi ? "Your Wi-Fi" : "Your cable") + "  ·  " + Draw.Trunc(ls.Adapter, 50) + "  ·  " + L.T("updated") + " " + ls.At.ToString(AdeeboMeter.Draw.Loc(ls.At.Date == DateTime.Today ? "HH:mm:ss" : "d MMM HH:mm"), CultureInfo.CurrentCulture);   /* v8: sentence case */
            float vh = Draw.Measure(ls.Verdict, Draw.fTitle, (int)(w - 32 * S)).Height;
            var vb = new RectangleF(x, y, w, vh + 44 * S);
            int blv = ls.Level == 0 && ls.Advice && ls.Verdict.StartsWith("Driver update", StringComparison.Ordinal) ? 1 : ls.Level;   /* advice leads: amber, never green */
            Theme.Fill(g, vb, 12 * S, Theme.LvSoft(blv));
            using (var b = new SolidBrush(Theme.LvText(blv))) { g.DrawString(title, Draw.fSmall, b, x + 16 * S, y + 10 * S); g.DrawString(ls.Verdict, Draw.fTitle, b, new RectangleF(x + 16 * S, y + 26 * S, w - 32 * S, vh + 4)); }
            y += vb.Height + 16 * S;
            if (ls.Radio.Count + ls.Address.Count + ls.Traffic.Count == 0) return;   /* nothing connected: the message says it all */
            float cw = (w - 14 * S) / 2;
            Func<List<string[]>, float> hOf = rows => 44 * S + rows.Count * 22 * S;
            float h1 = Math.Max(hOf(ls.Radio), hOf(ls.Quality)), h2 = Math.Max(hOf(ls.Address), hOf(ls.Traffic));
            RowsCard(g, ls.Wifi ? "RADIO" : "CABLE", ls.Radio, new RectangleF(x, y, cw, h1), "link.");
            RowsCard(g, "LINK TO YOUR ROUTER", ls.Quality, new RectangleF(x + cw + 14 * S, y, cw, h1), "link."); y += h1 + 14 * S;
            RowsCard(g, "ADDRESSES", ls.Address, new RectangleF(x, y, cw, h2), "link.");
            RowsCard(g, "TRAFFIC SINCE THE ADAPTER STARTED", ls.Traffic, new RectangleF(x + cw + 14 * S, y, cw, h2), "link."); y += h2 + 18 * S;

            if (ls.Wifi) y = PaintWifiExtras(g, ls, x, y, w);
            if (!ls.Wifi) y = PaintSwitch(g, x, y, w);
            if (ls.Wifi) y = ListCard(g, "WI-FI DROPS IN THE LAST 24 HOURS", ls.Drops, ls.DropsErr != "" ? ls.DropsErr : Voice.P("Not a single drop. Rock solid.", "No drops in 24 h."), "link.DROPS", x, y, w);
            y = ListCard(g, "ADDRESS (DHCP) TROUBLE IN THE LAST 24 HOURS", ls.Dhcp, ls.DhcpErr != "" ? ls.DhcpErr : L.T("None - your address renewed without a hitch."), "link.DHCP", x, y, w);
            y = ListCard(g, "DEVICES ON YOUR NETWORK", ls.Lan.Select(r => new[] { r[0], r[1] + (r[2] != "" ? "  ·  " + r[2] : ""), r[2] == "your router" ? "-1" : "0" }).ToList(), L.T("None in Windows' table yet."), "link.LAN", x, y, w);
            if (ls.Wifi && ls.MyChannel > 0 && ls.Aps.Count > 0) y = PaintChannelMap(g, ls, x, y, w);
            if (ls.Wifi && ls.Aps.Count == 0 && !ls.LocationBlocked)
                using (var mb = new SolidBrush(Theme.Muted)) { g.DrawString(L.T("Windows didn't list any neighbouring networks this time - it refreshes its scan every minute or so."), Draw.fBody, mb, x, y); y += 30 * S; }
            if (ls.Wifi) y = PaintWars(g, x, y, w);
            if (!ls.Wifi)
            {
                string tip = Voice.P("A cable is the steadiest link. If calls still stutter, the problem is further out.", "Wired links have no radio interference; look further along the path if problems persist.");
                var th = Draw.Measure(tip, Draw.fBody, (int)w).Height;
                using (var sb = new SolidBrush(Theme.Sub)) g.DrawString(tip, Draw.fBody, sb, new RectangleF(x, y, w, th + 4)); y += th + 20 * S;
            }
            var need = new Size(0, (int)(y + 20 * S)); SetNeed(linkCanvas, need);
        }
        float ListCard(Graphics g, string title, List<string[]> rows, string empty, string key, float x, float y, float w)
        {
            /* T99-7: at most 12 rows drawn, the rest counted - "or more" when the read itself hit its cap */
            int all = rows.Count; bool atCap = rows.Count >= EvLog.DropsCap && key == "link.DROPS" || rows.Count >= EvLog.DhcpCap && key == "link.DHCP"; if (rows.Count > 12) rows = rows.Take(12).ToList(); int more = all - rows.Count;
            // 24 Nov (v8 screenshots): heading-type, sentence-case title and roomier rows, like the other cards
            float rh = 28 * S; var card = new RectangleF(x, y, w, 16 * S + 34 * S + (Math.Max(1, rows.Count) + (more > 0 || atCap ? 1 : 0)) * rh + 10 * S);
            Kit.Box(g, card, 14 * S);
            using (var ib = new SolidBrush(Theme.Ink)) using (var nw0 = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(Kit.Sent(title), Draw.fHead, ib, new RectangleF(x + 18 * S, y + 16 * S, w - 36 * S, 24 * S), nw0);
            Hint(linkCanvas, new RectangleF(x, y, w, 40 * S), key);
            float ry = y + 16 * S + 34 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (rows.Count == 0) g.DrawString(L.T(empty), Draw.fBody, muted, new RectangleF(x + 18 * S, ry, w - 36 * S, 22 * S), nowrap);
                foreach (var r in rows)
                {
                    int lv = r.Length > 2 ? int.Parse(r[2], CultureInfo.InvariantCulture) : 0;
                    using (var d = new SolidBrush(lv < 0 ? Theme.Blue : Theme.Lv(lv))) g.FillEllipse(d, x + 18 * S, ry + 7 * S, 8 * S, 8 * S);
                    g.DrawString(L.T(r[0]), Draw.fBodyB, ink, new RectangleF(x + 34 * S, ry, w * 0.30f, 22 * S), nowrap);
                    g.DrawString(LinkVal(r[0], r[1]), Draw.fBody, muted, new RectangleF(x + 34 * S + w * 0.31f, ry, w * 0.69f - 52 * S, 22 * S), nowrap);
                    ry += rh;
                }
                if (more > 0 || atCap) g.DrawString("+" + more.ToString(CultureInfo.CurrentCulture) + " " + (atCap ? L.T("or more") : L.T("more")) + " · " + all.ToString(CultureInfo.CurrentCulture) + (atCap ? "+" : "") + " " + L.T("in all"), Draw.fBody, muted, new RectangleF(x + 34 * S, ry, w - 52 * S, 22 * S), nowrap);
            }
            return y + card.Height + 20 * S;
        }
        float PaintSwitch(Graphics g, float x, float y, float w)
        {
            var card = new RectangleF(x, y, w, switchInfo != null ? 150 * S : 86 * S);
            Kit.Box(g, card);
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("YOUR SWITCH PORT  ·  LLDP / CDP, LISTENED FOR PASSIVELY"), Draw.fTiny, mb, x + 14 * S, y + 12 * S);
            Hint(linkCanvas, new RectangleF(x, y, w, 26 * S), "link.SWITCH");
            var btn = new RectangleF(x + 14 * S, y + 36 * S, 210 * S, 32 * S);
            switchBtnRect = Rectangle.Inflate(Rectangle.Ceiling(new RectangleF(btn.X + linkCanvas.AutoScrollPosition.X, btn.Y + linkCanvas.AutoScrollPosition.Y, btn.Width, btn.Height)), 2, 2);
            bool can = LiveCapture.Available && !switchBusy && !Policy.NoCapture;
            Theme.Fill(g, btn, Kit.RBtn * S, can ? Theme.Blue : Theme.Track);
            string bt = switchBusy ? L.T("Listening...") + " " + (int)(DateTime.UtcNow - switchStart).TotalSeconds + " s" : Policy.NoCapture ? L.T("Turned off by your IT team") : L.T("Find my switch port");
            using (var bb = new SolidBrush(can ? Theme.OnBlue : Theme.Muted)) using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(bt, Draw.fBodyB, bb, btn, c);
            if (can) Act(linkCanvas, btn, StartSwitch);
            string note = !LiveCapture.Available ? L.T("Needs Wireshark and Npcap on this PC.") : switchErr != "" ? switchErr : "Switches announce themselves every 30-60 s. I listen for up to 65 s - nothing is sent.";
            using (var nb = new SolidBrush(switchErr != "" ? Theme.LvText(1) : Theme.Muted)) g.DrawString(note, Draw.fSmall, nb, new RectangleF(btn.Right + 14 * S, btn.Y, w - btn.Width - 56 * S, 34 * S));
            var si = switchInfo;
            if (si != null)
            {
                float ry = y + 82 * S;
                var rows = new[] { new[] { "Switch", si.Name + (si.Mgmt != "" ? "  (" + si.Mgmt + ")" : "") }, new[] { "Port", si.Port + (si.PortDesc != "" && si.PortDesc != si.Port ? "  ·  " + si.PortDesc : "") }, new[] { "VLAN", si.Vlan != "" ? si.Vlan : "not announced" }, new[] { "Model", (si.Model != "" ? si.Model : "-") + "  ·  via " + si.Proto } };
                using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    for (int i = 0; i < rows.Length; i++)
                    {
                        float cx = x + 14 * S + (i % 2) * (w / 2), cy = ry + (i / 2) * 26 * S;
                        g.DrawString(rows[i][0], Draw.fBody, muted, cx, cy);
                        g.DrawString(rows[i][1], Draw.fBodyB, ink, new RectangleF(cx + 70 * S, cy, w / 2 - 100 * S, 20 * S), nowrap);
                    }
            }
            return y + card.Height + 14 * S;
        }
        void StartSwitch()
        {
            if (switchBusy) return;
            string iface; lock (M.L) iface = M.IfaceId;
            switchBusy = true; switchErr = ""; switchInfo = null; switchStart = DateTime.UtcNow; linkCanvas.Invalidate();
            Task.Factory.StartNew(() =>
            {
                string err; var si = LiveCapture.FindSwitch(iface, 65, out err);
                try { BeginInvoke((Action)delegate { switchBusy = false; switchInfo = si; switchErr = err; linkCanvas.Invalidate(); }); } catch { switchBusy = false; }
            }, TaskCreationOptions.LongRunning);
        }
        LinkSnap nbFor; Font nbFont; float nbS, nbW, nbFact, nbName, nbBand; List<Ap> nbTop = new List<Ap>();   /* the strongest-neighbours card, worked out once per reading and width */
        static readonly string[] Legend ={ "your channel", "overlaps yours", "other channels (bar = strongest signal, number = access points)" };
        float PaintChannelMap(Graphics g, LinkSnap ls, float x, float y, float w)
        {
            string band = ls.MyBand;
            var inBand = ls.Aps.Where(a => a.Band == band && a.Channel > 0).ToList();
            var chans = inBand.Select(a => a.Channel).Concat(new[] { ls.MyChannel }).Distinct().OrderBy(c => c).ToList();
            float ch = 170 * S; var card = new RectangleF(x, y, w, ch + 70 * S);
            Kit.Box(g, card);
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(AdeeboMeter.Kit.Sent("WHO ELSE IS ON THE AIR  ·  ") + band + "  ·  " + inBand.Count + " " + L.T(inBand.Count == 1 ? "access point nearby" : "access points nearby"), Draw.fTiny, mb, x + 14 * S, y + 12 * S);
            Hint(linkCanvas, new RectangleF(x, y, w, 26 * S), "link.CHANNEL MAP");
            float plotX = x + 20 * S, plotW = w - 40 * S, base0 = y + 34 * S + ch - 30 * S, colW = Math.Min(64 * S, plotW / Math.Max(1, chans.Count));
            using (var axis = new Pen(Theme.Line)) g.DrawLine(axis, plotX, base0, plotX + plotW, base0);
            using (var muted = new SolidBrush(Theme.Muted)) using (var center = new StringFormat { Alignment = StringAlignment.Center })
                for (int i = 0; i < chans.Count; i++)
                {
                    int c = chans[i]; var here = inBand.Where(a => a.Channel == c).ToList();
                    bool mine = c == ls.MyChannel, overlap = !mine && LinkInfo.Overlaps(c, ls.MyChannel, band);
                    int best = here.Count > 0 ? here.Max(a => a.Signal) : 0;
                    float cx = plotX + i * colW + colW / 2, bh = Math.Max(4 * S, (ch - 50 * S) * best / 100f);
                    var bar = new RectangleF(cx - colW * 0.3f, base0 - bh, colW * 0.6f, bh);
                    Theme.Fill(g, bar, 5 * S, mine ? Theme.Blue : overlap ? Theme.Amber : Theme.Rail);
                    g.DrawString(here.Count.ToString(CultureInfo.CurrentCulture), Draw.fSmall, muted, new RectangleF(cx - colW / 2, bar.Y - 17 * S, colW, 16 * S), center);
                    using (var lb = new SolidBrush(mine ? Theme.Blue : Theme.Ink)) g.DrawString(c.ToString(CultureInfo.CurrentCulture), mine ? Draw.fBodyB : Draw.fSmall, lb, new RectangleF(cx - colW / 2, base0 + 4 * S, colW, 18 * S), center);
                    Hint(linkCanvas, new RectangleF(cx - colW / 2, y + 30 * S, colW, ch), "link.CHANNEL MAP");
                }
            float ly = y + ch + 36 * S, lx = x + 20 * S;
            var colors = new[] { Theme.Blue, Theme.Amber, Theme.Rail };
            using (var muted = new SolidBrush(Theme.Muted))
                for (int i = 0; i < 3; i++)
                { Theme.Fill(g, new RectangleF(lx, ly + 3 * S, 10 * S, 10 * S), 3 * S, colors[i]); g.DrawString(Legend[i], Draw.fSmall, muted, lx + 16 * S, ly); lx += g.MeasureString(Legend[i], Draw.fSmall).Width + 34 * S; }
            y += card.Height + 16 * S;
            // which channel is least crowded, and networks that share a name but not their security
            var tips = new List<string[]>();
            var lc = WlanApi.LeastCrowded(ls.Aps, band, ls.MyChannel, ls.MyBssid);
            if (lc != null && ls.Aps.Any(a => !string.Equals(a.Bssid, ls.MyBssid, StringComparison.OrdinalIgnoreCase)))   /* only your own network in the scan says nothing about the channels */
            {
                if (lc[0] == ls.MyChannel) tips.Add(new[] { "Least crowded", "You're already on the quietest channel there is (" + ls.MyChannel + ") - changing won't help.", "0" });
                else if (lc[2] - lc[1] < 15) tips.Add(new[] { "Least crowded", "Channel " + lc[0] + " is a little quieter (crowding " + lc[1] + " vs " + lc[2] + " on yours) - too small a gap to be worth changing.", "0" });   /* T93-5: never "the quietest" when another one is */
                else tips.Add(new[] { "Least crowded", "Channel " + lc[0] + " is the quietest in " + band + " (crowding " + lc[1] + " vs " + lc[2] + " on yours). If this is your own router, set it to " + lc[0] + " in its Wi-Fi settings - or leave it on Auto and restart it so it picks again.", "1" });
            }
            foreach (var grp in ls.Aps.Where(a => a.Sec != "" && a.Ssid != "" && a.Ssid != "(hidden network)").GroupBy(a => a.Ssid))
            {
                var secs = grp.Select(a => a.Sec).Distinct().ToList();
                if (secs.Count > 1 && secs.Any(WlanApi.Weak) && secs.Any(z => !WlanApi.Weak(z)))
                    tips.Add(new[] { L.T("Same name, different lock"), "\"" + grp.Key + "\" is on the air both as " + string.Join(" and as ", secs) + ". The " + secs.First(WlanApi.Weak) + " one could be a fake copy - join the protected one, and don't sign in on a page you didn't expect.", "2" });
            }
            if (tips.Count > 0) y = TextCard(g, "WHAT TO DO ABOUT IT", tips, "link.CHANNEL MAP", x, y, w);

            if (nbFor != ls || nbS != S || nbW != w || nbFont != Draw.fSmall) { nbFor = null; nbTop = ls.Aps.OrderByDescending(a => a.Signal).Take(12).ToList(); }   /* Hunt4: the neighbour list and its column widths once per reading, not ~40 text measures every paint */
            var top = nbTop;
            float rh = 24 * S; var card2 = new RectangleF(x, y, w, 40 * S + top.Count * rh);
            Kit.Box(g, card2);
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("STRONGEST NEIGHBOURS") + (ls.Aps.Count > top.Count ? "  ·  " + top.Count + " / " + ls.Aps.Count : ""), Draw.fTiny, mb, x + 14 * S, y + 12 * S);   /* T91-4: the cap is said */
            Hint(linkCanvas, new RectangleF(x, y, w, 26 * S), "link.NEIGHBOURS");
            float ry = y + 34 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    Func<Ap, string> facts = a => a.Signal + "%" + (a.Rssi < 0 ? " · " + a.Rssi + " dBm" : "") + (a.Width > 20 ? " · " + a.Width + " MHz" : "") + (a.Util >= 0 ? " · air " + a.Util + "%" : "") + (a.Sec != "" ? " · " + a.Sec : "");
                    if (nbFor == null)
                    {
                        nbFact = top.Count == 0 ? 0 : top.Max(a => g.MeasureString(facts(a), Draw.fSmall).Width) + 6 * S;
                        nbName = Math.Min(w * 0.30f, Math.Max(120 * S, top.Count == 0 ? 0 : top.Max(a => g.MeasureString(a.Ssid + "  (you)", Draw.fBodyB).Width) + 10 * S));
                        nbBand = Math.Min(w * 0.28f, top.Count == 0 ? 0 : top.Max(a => g.MeasureString(a.Band + " · ch " + a.Channel + (a.Radio != "" ? " · " + LinkInfo.Gen(a.Radio) : ""), Draw.fSmall).Width) + 16 * S);
                        nbFor = ls; nbS = S; nbW = w; nbFont = Draw.fSmall;
                    }
                    float factW = nbFact, nameW = nbName, bandW = nbBand;
                    float left = x + 30 * S, bandX = left + nameW, bx = bandX + bandW, bw = Math.Max(40 * S, Math.Min(w * 0.22f, x + w - 14 * S - factW - 10 * S - bx));
                    foreach (var a in top)
                    {
                        bool me = string.Equals(a.Bssid, ls.MyBssid, StringComparison.OrdinalIgnoreCase);
                        bool clash = !me && a.Band == band && LinkInfo.Overlaps(a.Channel, ls.MyChannel, band);
                        using (var d = new SolidBrush(me ? Theme.Blue : clash ? Theme.Amber : Theme.Grey)) g.FillEllipse(d, x + 14 * S, ry + 6 * S, 8 * S, 8 * S);
                        g.DrawString(a.Ssid + (me ? "  (you)" : ""), me ? Draw.fBodyB : Draw.fBody, ink, new RectangleF(left, ry, nameW - 6 * S, 20 * S), nowrap);
                        g.DrawString(a.Band + " · ch " + a.Channel + (a.Radio != "" ? " · " + LinkInfo.Gen(a.Radio) : ""), Draw.fSmall, muted, new RectangleF(bandX, ry + 2 * S, bandW - 6 * S, 18 * S), nowrap);
                        Theme.Fill(g, new RectangleF(bx, ry + 7 * S, bw, 6 * S), 3 * S, Theme.Track);
                        Theme.Fill(g, new RectangleF(bx, ry + 7 * S, bw * Math.Max(0, a.Signal) / 100f, 6 * S), 3 * S, me ? Theme.Blue : clash ? Theme.Amber : Theme.Rail);
                        g.DrawString(facts(a), Draw.fSmall, muted, new RectangleF(bx + bw + 10 * S, ry + 2 * S, x + w - 14 * S - (bx + bw + 10 * S), 18 * S), nowrap);
                        ry += rh;
                    }
                }
            return y + card2.Height + 16 * S;
        }
            // ---------- neighbour wars: 7 days of who is on your air (read in the background, at most every 10 minutes)
        AirLog.Wars wars; DateTime warsAt = DateTime.MinValue; volatile bool warsBusy;
        float warsTop = -1;   /* where the section starts on screen, from the last paint */
        float PaintWars(Graphics g, float x, float y, float w)
        {
            using (var t = g.Transform) warsTop = y + t.OffsetY;
            if (!warsBusy && (DateTime.UtcNow - warsAt).TotalMinutes > 10)
            {
                warsBusy = true; warsAt = DateTime.UtcNow;
                // 28 Nov (self-test: 3.1 whole pages in 5 s after opening): the answer repaints only from this section down, and only when it changed
                Task.Factory.StartNew(() => { AirLog.Wars r = null; try { r = AirLog.Analyse(AirLog.Load()); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("wars: " + e.Message); } try { BeginInvoke((Action)delegate { warsBusy = false; bool same = r == null && wars == null; wars = r; if (same) return; int top = (int)Math.Max(0, warsTop); if (warsTop < 0) linkCanvas.Invalidate(); else if (top >= linkCanvas.ClientSize.Height) linkCanvas.Invalidate(new Rectangle(0, linkCanvas.ClientSize.Height - 1, linkCanvas.ClientSize.Width, 1)); /* off screen: one line, so the paint still updates the scroll height */ else linkCanvas.Invalidate(new Rectangle(0, top, linkCanvas.ClientSize.Width, linkCanvas.ClientSize.Height - top)); }); } catch (InvalidOperationException) { warsBusy = false; } });
            }
            /* 26 Dec: on a card, like the parts above it */
            var wr = wars; string none = !Cfg.History ? AdeeboMeter.L.T("Turn on History in Settings to keep an hourly list of nearby networks for 7 days, on this PC.") : wr == null || wr.Nets.Count == 0 || wr.MyChannel <= 0 ? AdeeboMeter.L.T("Nothing yet. The first reading comes within the hour. Windows must let desktop apps use your location.") : null;
            var box = new RectangleF(x, y, w, 44 * S + (none != null ? 0 : (20 + Math.Min(10, wr.Nets.Count) * 24 + 34 + 18 + 4) * S) + Draw.Measure(L.T(none ?? wr.Verdict), Draw.fBody, (int)(w - 28 * S)).Height); Kit.Box(g, box); x += 14 * S; w -= 28 * S;
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("NEIGHBOUR WARS  ·  7 DAYS ON YOUR AIR") + (wars != null && Cfg.History && wars.Nets.Count > 10 ? "  ·  10 / " + wars.Nets.Count : ""), Draw.fTiny, mb, x, y + 12 * S);
            Hint(linkCanvas, new RectangleF(x, y, w, 26 * S), "link.WARS"); y += 34 * S;
            if (none != null) { Lead(g, none, x, y, w, true); return box.Bottom + 16 * S; }
            var days = wr.DaysSeen.Skip(Math.Max(0, wr.DaysSeen.Count - 7)).ToList();
            float nameW = Math.Min(240 * S, w * 0.3f), infoW = Math.Min(230 * S, w * 0.28f), dayW = Math.Max(30 * S, (w - nameW - infoW) / Math.Max(1, days.Count));
            using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var amb = new SolidBrush(Theme.LvText(1))) using (var c = new StringFormat { Alignment = StringAlignment.Center })
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                for (int i = 0; i < days.Count; i++) g.DrawString(days[i].ToString(AdeeboMeter.Draw.Loc("ddd"), CultureInfo.CurrentCulture), Draw.fTiny, muted, new RectangleF(x + nameW + infoW + i * dayW, y, dayW, 16 * S), c);
                y += 20 * S; int rank = 0;
                foreach (var n in wr.Nets.Take(10))
                {
                    rank++; bool share = !n.Mine && !n.Same && AirLog.Overlap(n.Channel, n.Width, wr.MyChannel, wr.MyWidth, wr.MyBand);
                    using (var nb = new SolidBrush(n.Mine ? Theme.Blue : share ? Theme.LvText(1) : Theme.Ink)) g.DrawString(rank + "  " + n.Name + (n.Mine ? "  (" + L.T("you") + ")" : ""), n.Mine ? Draw.fBodyB : Draw.fBody, nb, new RectangleF(x, y, nameW - 6 * S, 20 * S), nowrap);
                    g.DrawString(n.Rssi.ToString("0", CultureInfo.CurrentCulture) + " dBm · ch " + n.Channel + (n.Width > 20 ? " · " + n.Width + " MHz" : "") + (n.Moved != "" ? " · " + L.T("moved") + " " + n.Moved : ""), Draw.fSmall, share ? amb : sub, new RectangleF(x + nameW, y + 2 * S, infoW - 6 * S, 18 * S), nowrap);
                    for (int i = 0; i < days.Count; i++)
                    {
                        string win; bool won = wr.Winner.TryGetValue(days[i], out win) && (n.Mine ? win == "you" : win == n.Key);
                        int ch, myCh; bool here = n.ChByDay.TryGetValue(days[i], out ch); bool onMine = here && wr.MyChByDay.TryGetValue(days[i], out myCh) && (n.Mine || AirLog.Overlap(ch, n.WidthByDay[days[i]], myCh, MyWidthOn(wr, days[i]), wr.MyBand));   /* T48-3: your width on that day */
                        var cr = new RectangleF(x + nameW + infoW + i * dayW + dayW / 2 - 7 * S, y + 3 * S, 14 * S, 14 * S);
                        if (won) using (var wb = new SolidBrush(n.Mine ? Theme.Green : Theme.Amber)) g.FillEllipse(wb, cr);
                        else if (onMine) using (var p = new Pen(n.Mine ? Theme.Green : Theme.Amber, 1.5f * S)) g.DrawEllipse(p, cr);
                        else if (here) using (var db = new SolidBrush(Theme.Track)) g.FillEllipse(db, cr.X + 4 * S, cr.Y + 4 * S, 6 * S, 6 * S);
                    }
                    y += 24 * S;
                }
                // your channel's crowding, day by day
                g.DrawString(L.T("Crowding on your channel"), Draw.fSmall, muted, x, y + 4 * S);
                double cm = Math.Max(10, wr.Crowding.Count > 0 ? wr.Crowding.Values.Max() : 10);
                for (int i = 0; i < days.Count; i++)
                {
                    double v; bool had = wr.Crowding.TryGetValue(days[i], out v); float bh = (float)(v / cm) * 22 * S;
                    if (!had) { float dx = x + nameW + infoW + i * dayW + dayW / 2; using (var dp = new Pen(Theme.Track, 1.5f * S)) g.DrawLine(dp, dx - 4 * S, y + 25 * S, dx + 4 * S, y + 25 * S); continue; }   /* T93-6: a day you weren't recorded is a dash, not a calm bar */
                    Theme.Fill(g, new RectangleF(x + nameW + infoW + i * dayW + dayW / 2 - 8 * S, y + 26 * S - bh, 16 * S, Math.Max(2, bh)), 3 * S, v > cm * 0.6 ? Theme.Amber : Theme.Rail);
                }
                y += 34 * S;
                g.DrawString(L.T("filled = strongest on your channel that day · ring = on your channel · dot = heard here"), Draw.fTiny, muted, x, y); y += 18 * S;
            }
            Lead(g, wr.Verdict, x, y + 4 * S, w, false); return box.Bottom + 16 * S;
        }
    }
}
