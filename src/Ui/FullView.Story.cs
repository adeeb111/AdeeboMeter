// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;

namespace AdeeboMeter
{
    // The way of one connection: seven boxes from the app to the server, opened by Journey on a row in Connections (26 Dec: what was
    // Network story). Check a destination has the rest: your apps to press, and how long each step takes. Drawing it sends nothing.
    sealed partial class FullView
    {
        List<Conn> connSnap = new List<Conn>();
        bool storyAllApps;   /* the app chips: the busiest seven, or every app with an internet connection */
        string storyApp, storyTarget = "", storyIp = "", storyNote = ""; int storyPort, storyLocal, storyBox = -1; bool storyUdp;   /* storyUdp: kept from the connection, so a closed one still knows (bug-hunt ML-75) */

        // an IPv6 address keeps its two ends (2607:f8b0:…:200e) - the middle is what a box can lose; names are cut as before
        static string ShortIp(string s, int max)
        {
            if (s == null || s.Length <= max) return s ?? "";
            var p = s.Trim('[', ']').Split(':'); if (p.Length >= 4 && s.IndexOf('.') < 0) return p[0] + ":" + p[1] + ":…:" + p[p.Length - 1];
            return Draw.Trunc(s, max);
        }
        static readonly string[] BoxName = { "App", "Windows", "Wi-Fi", "Router", "Provider", "Internet", "Server" };

        // the app's busiest server, checked
        void DestApp(string app)
        {
            if (destRunning) return;
            var c = connSnap.Where(z => z.Proc == app && z.State == "ESTABLISHED" && Watch.IsPublic(z.RemoteIp))
                            .GroupBy(z => z.RemoteIp + ":" + z.RemotePort).OrderByDescending(gr => gr.Count() + (gr.First().RemotePort == 443 ? 100 : 0)).Select(gr => gr.First()).FirstOrDefault();
            if (c == null) { destCanvas.Invalidate(); return; }   /* closed since it was drawn: the chips are read again */
            string h = c.Host != "" ? c.Host : c.RemoteIp.Contains(":") ? "[" + c.RemoteIp + "]" : c.RemoteIp;   /* AM-CG-261: an IPv6 address with a port is written [addr]:port */
            destBox.Box.Text = h + (c.RemotePort != 443 ? ":" + c.RemotePort : ""); StartDest();
        }
        // 26 Dec (Adeeb: "Network story has too much clutter, I thought you merged it"): the ready page offers the apps that are online
        // now - one press checks the server that app uses most
        float PaintDestApps(Graphics g, float x, float y, float w)
        {
            var apps = connSnap.Where(c => c.State == "ESTABLISHED" && Watch.IsPublic(c.RemoteIp) && c.Proc != "" && c.Proc.IndexOf('(') < 0).GroupBy(c => c.Proc).OrderByDescending(gr => gr.Count()).Select(gr => gr.Key).ToList();
            if (apps.Count == 0) return y;
            int more = storyAllApps ? 0 : Math.Max(0, apps.Count - 7); if (!storyAllApps) apps = apps.Take(7).ToList();
            string lab = L.T("Your apps"); using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, lab, Draw.fTiny, mb, x, y + 8 * S);
            float cx = x + g.MeasureString(lab, Draw.fTiny).Width + 12 * S;
            Action<string, bool, Action> chip = (t, blue, go) =>
            {
                var ts = g.MeasureString(t, Draw.fSmall); if (cx > x && cx + ts.Width + 24 * S > x + w) { cx = x; y += 36 * S; }
                var cr = new RectangleF(cx, y, ts.Width + 24 * S, 28 * S); Theme.Fill(g, cr, 14 * S, Theme.Card); Theme.Stroke(g, cr, 14 * S, Theme.Line, 1);
                using (var tb = new SolidBrush(blue ? (Theme.Dark ? Theme.BlueDark : Theme.Blue) : Theme.Ink)) Draw.Str(g, t, Draw.fSmall, tb, cx + 12 * S, y + (28 * S - ts.Height) / 2);
                ActNamed(destCanvas, cr, go, blue ? t : L.T("Check") + " " + t); cx += cr.Width + 8 * S;
            };
            foreach (var a in apps) { string app = a; chip(a.Length > 28 ? a.Substring(0, 27) + "…" : a, false, delegate { DestApp(app); }); }
            if (more > 0 || storyAllApps) chip(storyAllApps ? L.T("Fewer") : "+" + more + " " + L.T("more"), true, delegate { storyAllApps = !storyAllApps; destCanvas.Invalidate(); });
            return y + 46 * S;
        }
        // how long each step took, as one bar - and the app's own packets, when an app here is talking to that server
        float PaintDestTime(Graphics g, DestResult r, float x, float y, float w)
        {
            Func<double, string> ms = v => double.IsNaN(v) ? "no answer" : v.ToString("0", CultureInfo.CurrentCulture) + " ms";
            var parts = new[] { Tuple.Create("Name (DNS)", r.DnsMs, Theme.C("#8250DF")), Tuple.Create("Connect (TCP)", r.TcpMs, Theme.C("#1F6FEB")), Tuple.Create("Lock (TLS)", r.TlsMs, Theme.C("#0E8A9E")), Tuple.Create("First byte", r.TtfbMs, Theme.C("#2DA44E")) }.Where(p => !double.IsNaN(p.Item2) && p.Item2 >= 0).ToList();
            var mine = r.Ip == null || r.Ip == "" ? null : connSnap.FirstOrDefault(c => c.RemoteIp == r.Ip && c.State == "ESTABLISHED" && c.Proc != "");
            double total = parts.Sum(p => p.Item2);
            if (parts.Count == 0 || total <= 0) return y;
            {
                using (var ib0 = new SolidBrush(Theme.Ink)) Draw.Str(g, L.T("How long each step takes"), Draw.fHead, ib0, x, y);
                if (mine != null)
                {
                    string jt = L.T("Packet journey") + " ›"; var jz = g.MeasureString(jt, Draw.fBody); var jr = new RectangleF(x + w - jz.Width, y + 2 * S, jz.Width, jz.Height);
                    using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, jt, Draw.fBody, lb, jr.X, jr.Y); ActNamed(destCanvas, jr, delegate { OpenJourney(mine); }, jt);
                }
                y += 32 * S;
                float bx = x, barH = 30 * S;
                foreach (var p in parts)
                {
                    float pw = (float)(p.Item2 / total) * w; var pr = new RectangleF(bx, y, Math.Max(2, pw - 2 * S), barH);
                    using (var b = new SolidBrush(p.Item3)) g.FillRectangle(b, pr);
                    bx += pw;
                }
                y += barH + 12 * S;
                float lx = x;   /* legend under the bar, so tiny steps stay readable */
                foreach (var p in parts)
                {
                    string t = p.Item1 + "  " + ms(p.Item2); var ts = g.MeasureString(t, Draw.fSmall);
                    using (var b = new SolidBrush(p.Item3)) g.FillRectangle(b, lx, y + 4 * S, 10 * S, 10 * S);
                    using (var mb = new SolidBrush(Theme.Sub)) Draw.Str(g, t, Draw.fSmall, mb, lx + 14 * S, y);
                    lx += ts.Width + 30 * S;
                }
                y += 30 * S;
                var slow = parts.OrderByDescending(p => p.Item2).First();
                using (var ib = new SolidBrush(Theme.Ink)) Draw.Str(g, ms(total) + " in all. Most of it: " + slow.Item1 + (slow.Item1.StartsWith("Connect", StringComparison.Ordinal) ? " - that's distance to the server." : slow.Item1.StartsWith("First", StringComparison.Ordinal) ? " - the server thinking." : "."), Draw.fBody, ib, new RectangleF(x, y, w, 40 * S));
                y += 30 * S;
            }
            return y + 14 * S;
        }
        // 26 Dec: these cards had an edge but no white inside, unlike every other page - a card is painted before its own height is
        // known. The last paint's height is used; a card that grew or shrank is painted once more
        readonly float[] storyH = new float[4];
        void StoryCard(Graphics g, int k, RectangleF r, bool end)
        {
            if (!end) { if (storyH[k] > 0) Kit.Box(g, new RectangleF(r.X, r.Y, r.Width, storyH[k]), 14 * S); return; }
            if (Math.Abs(storyH[k] - r.Height) < 1) return; bool first = storyH[k] == 0; storyH[k] = r.Height; if (first) Kit.Frame(g, r, 14 * S);
            if (travelCanvas.IsHandleCreated) travelCanvas.BeginInvoke((Action)travelCanvas.Invalidate);
        }
        // a leg with no number: a problem only when the judge says that leg is down - a router that never answers pings, or a check that is
        // off, has none either and was drawn red
        internal static int SilentLv(Snap s, int leg) { return s != null && (s.Offline || s.Path != null && s.Path.Length > leg && s.Path[leg] == 2) ? 2 : 3; }
        float PaintStory(Graphics g, float x, float y, float w)
        {
            if (storyTarget == "")
            {
                y = Kit.Empty(g, x, y, w, "story", "home", "Packet journey", "Press Journey on any row in Connections.", null) + 4 * S;
                MsLink(g, travelCanvas, L.T("Open Connections") + " ›", x, y, delegate { ShowPage("conn"); });
                return y + 30 * S;
            }
            float cardTop, ox = x, ow = w;

            // the seven boxes
            var r = dest != null && (dest.Input == storyTarget || dest.Done && storyIp != "" && dest.Ip == storyIp) ? dest : null;   /* the same server, checked */
            string gw, kind, ssid, ch, localIp; int rx, sig; bool vpn; NetworkInterface nic;
            lock (M.L) { gw = M.Gateway; kind = M.AdapterKind; ssid = M.Ssid; ch = M.WifiChannel; rx = M.RxRate; sig = M.WifiSignal; vpn = M.VpnUp; nic = M.Primary; localIp = M.LocalIp; }
            double gms = M.GwPing.Avg(6), nms = M.NetPing.Avg(6); int gmLv = SilentLv(snap, 1), nmLv = SilentLv(snap, 4);
            Func<double, int, string> ms = (v, lv) => double.IsNaN(v) ? (lv == 2 ? "no answer" : "not measured") : v.ToString("0", CultureInfo.CurrentCulture) + " ms";
            var mine = storyApp == null ? new List<Conn>() : connSnap.Where(c => c.Proc == storyApp).ToList();
            var conv = mine.FirstOrDefault(c => c.RemoteIp == storyIp && c.RemotePort == storyPort);
            int open = mine.Count(c => c.State != "LISTEN" && c.RemotePort > 0);   /* 19 Dec (T148-1): listening and unbound sockets aren't connections */
            string role = ""; try { if (storyIp != "") role = M365.Role(conv != null ? conv.Host : "", storyIp, storyPort); } catch (Exception e) { Program.Log("role: " + e.Message); }
            int hops = r != null && r.Story != null ? r.Story.Count : 0;
            string isp = M.Isp;
            var box = new[] {
                new[] { storyApp ?? "Your app", storyApp != null ? open + " connection" + (open == 1 ? "" : "s") : "you asked for it", "3" },
                new[] { conv != null ? conv.Proto.Split(' ')[0] : "a socket", conv != null ? "port " + conv.LocalPort + " → " + conv.RemotePort : "port " + (storyPort > 0 ? storyPort : 443), "3" },
                new[] { kind == "Wi-Fi" ? (ch != "" ? "channel " + ch : "radio") : (nic != null && nic.Speed > 0 ? (nic.Speed / 1e6).ToString("0", CultureInfo.CurrentCulture) + " Mb/s" : kind), kind == "Wi-Fi" ? (sig >= 0 ? sig + "% signal" : rx > 0 ? rx + " Mb/s link" : "signal hidden") : kind == "Mobile" ? "to the mobile network" : "to the switch", kind == "Wi-Fi" && sig >= 0 && sig < 40 ? "1" : "0" },
                new[] { ms(gms, gmLv), gw != "" ? gw : "router", double.IsNaN(gms) ? (gmLv == 2 ? "2" : "3") : gms > Situation.RouterRed ? "2" : gms > Situation.RouterAmber ? "1" : "0" },
                new[] { double.IsNaN(nms) || double.IsNaN(gms) ? "-" : "+" + Math.Max(0, nms - gms).ToString("0", CultureInfo.CurrentCulture) + " ms", vpn ? "VPN" : "router → internet gap", double.IsNaN(nms) ? (nmLv == 2 ? "2" : "3") : double.IsNaN(gms) ? "3" : nms - gms > 120 ? "1" : "0" },   /* 19 Dec (T59-3): no router time = the gap is unknown, not green */
                new[] { hops > 0 ? hops + " networks" : ms(nms, nmLv), hops > 0 ? "on the way" : "to the internet", "3" },
                new[] { ShortIp(conv != null && conv.Host != "" ? conv.Host : storyTarget, 22), role != "" ? Draw.Trunc(role, 24) : storyIp != "" ? ShortIp(storyIp, 24) : "", r != null && r.Level >= 0 ? r.Level.ToString(CultureInfo.InvariantCulture) : "3" } };
            cardTop = y; StoryCard(g, 1, new RectangleF(ox, cardTop, ow, 0), false); x += 18 * S; w -= 36 * S; y += 16 * S;
            using (var ib = new SolidBrush(Theme.Ink)) using (var nw0 = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) Draw.Str(g, L.T("The way to") + " " + (storyApp ?? Draw.Trunc(storyTarget, 40)), Draw.fHead, ib, new RectangleF(x, y, w, 24 * S), nw0);
            y += 34 * S;
            // narrow window or large text: two rows of boxes (4 + 3) instead of seven squeezed ones
            int per = (w - 6 * 14 * S) / 7 < 96 * S ? 4 : 7;
            float bw = (w - (per - 1) * 14 * S) / per, bh = 88 * S;
            for (int i = 0; i < 7; i++)
            {
                var br = new RectangleF(x + (i % per) * (bw + 14 * S), y + (i / per) * (bh + 14 * S), bw, bh); bool on = storyBox == i; int lv = int.Parse(box[i][2], CultureInfo.InvariantCulture);
                // tiles inside the card (a card in a card is one box too many): soft fill, the picked one blue
                Theme.Fill(g, br, 12 * S, on ? Theme.BlueSoft : Theme.Soft); if (on) Theme.Stroke(g, br, 12 * S, Theme.Blue, 2);
                Draw.LvDot(g, lv, br.X + 12 * S, br.Y + 15 * S, 9 * S, 9 * S);
                using (var mb = new SolidBrush(Theme.Sub)) using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) Draw.Str(g, L.T(i == 2 && kind != "Wi-Fi" ? "Cable" : BoxName[i]), Draw.fSmall, mb, new RectangleF(br.X + 27 * S, br.Y + 11 * S, Math.Max(10 * S, bw - 35 * S), 20 * S), one);   /* "…" in a narrow tile (review 24 Nov L-6) */
                using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    using (var ib = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) Draw.Str(g, box[i][0], Draw.fBodyB, ib, new RectangleF(br.X + 12 * S, br.Y + 36 * S, bw - 20 * S, 22 * S), nowrap);
                    using (var sb = new SolidBrush(Theme.Sub)) Draw.Str(g, box[i][1], Draw.fSmall, sb, new RectangleF(br.X + 12 * S, br.Y + 60 * S, bw - 20 * S, 20 * S), nowrap);
                }
                if (i < 6 && (i + 1) % per != 0) using (var ap = new Pen(Theme.Rail, 2 * S)) { ap.CustomEndCap = Cap34; g.DrawLine(ap, br.Right + 2 * S, br.Y + bh / 2, br.Right + 12 * S, br.Y + bh / 2); }
                int ii = i; ActNamed(travelCanvas, br, delegate { storyBox = storyBox == ii ? -1 : ii; if (ii == 3 && routeTable == null) LoadRoutes(); if (ii == 0 && m365Rows == null) LoadApps(); travelCanvas.Invalidate(); }, box[i][0] + "  " + box[i][1]);
                // Review-1: the server's full address (an IPv6 one never fits) - Copy on the box once it's picked
                string full = i == 6 ? (storyIp != "" ? storyIp : conv != null && conv.Host != "" ? conv.Host : storyTarget) : "";
                if (on && full != "")
                {
                    string cp = L.T("Copy"); var cz = g.MeasureString(cp, Draw.fTiny); var cr = new RectangleF(br.Right - cz.Width - 14 * S, br.Y + 6 * S, cz.Width + 8 * S, 18 * S);
                    using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, cp, Draw.fTiny, lb, cr.X + 4 * S, cr.Y + 2 * S);
                    ActNamed(travelCanvas, cr, delegate { try { System.Windows.Forms.Clipboard.SetText(full); storyNote = L.T("Copied") + " " + full; } catch (System.Runtime.InteropServices.ExternalException) { } travelCanvas.Invalidate(); }, cp + " " + full);
                }
            }
            y += bh + 12 * S + (per < 7 ? bh + 14 * S : 0);
            string say = storyNote != "" ? storyNote : storyBox < 0 ? L.T("Click a step for more.") : "";
            if (say != "") { using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, say, Draw.fSmall, mb, x, y); y += 22 * S; }
            if (r == null && storyIp != "" && !destRunning) { string cn = L.T("Check this server") + " ›", ct = storyTarget.StartsWith(storyIp, StringComparison.Ordinal) && storyIp.IndexOf(':') >= 0 ? "[" + storyIp + "]" + (storyPort != 443 ? ":" + storyPort : "") : storyTarget; MsLink(g, travelCanvas, cn, x, y, delegate { CheckSite(ct); }); y += 24 * S; }
            y += 8 * S; StoryCard(g, 1, new RectangleF(ox, cardTop, ow, y - cardTop), true);
            x = ox; w = ow; y += 20 * S;

            // what happens in the chosen box: two lines, then what's behind it
            if (storyBox >= 0)
            {
                string[] two = {
                    "The app asks Windows for a connection - it never touches the network itself." + (storyApp != null ? " " + storyApp + " has " + open + " open right now." : ""),
                    "Windows wraps the data: TCP or UDP with port numbers, then the IP addresses " + (localIp != "" ? localIp : "of your PC") + " → " + (storyIp != "" ? storyIp : storyTarget) + ".",
                    kind == "Wi-Fi" ? "The packet goes over the radio to your access point" + (ssid != "" ? " (" + ssid + ")" : "") + ". Signal and channel decide how fast and how reliably." : kind == "Mobile" ? "The packet goes over the radio to your mobile provider's tower." : "The packet goes over the cable to the switch and your router.",
                    "Your router picks the way out (the default route) and swaps your private address for its public one (NAT)." + (double.IsNaN(gms) ? "" : " It answers in " + ms(gms, gmLv) + "."),
                    vpn ? "The VPN wraps the packet again and sends it to the VPN's server first." : "Your provider carries it into the internet" + (isp != "" ? " (" + isp + ")" : "") + ". The internet test answers about " + (double.IsNaN(nms) || double.IsNaN(gms) ? "?" : Math.Max(0, nms - gms).ToString("0", CultureInfo.CurrentCulture)) + " ms later than the router - that gap covers your provider and everything past it, so it isn't the provider's share alone.",
                    "Each network hands it to the next; where two meet, BGP decides the route.",
                    "The server unwraps every layer and answers the same way back." + (role != "" ? " For " + (storyApp ?? "this app") + " this server is: " + role + "." : "") };
                float th = Draw.Measure(two[storyBox], Draw.fBody, (int)(w - 28 * S)).Height;
                var tr = new RectangleF(x, y, w, th + 22 * S); Theme.Fill(g, tr, 10 * S, Theme.Soft);
                using (var ib = new SolidBrush(Theme.Ink)) Draw.Str(g, two[storyBox], Draw.fBody, ib, new RectangleF(x + 14 * S, y + 11 * S, w - 28 * S, th + 4));
                y += tr.Height + 16 * S;
                switch (storyBox)
                {
                    case 0:
                        if (storyApp != null && (storyApp.StartsWith("Teams", StringComparison.OrdinalIgnoreCase) || storyApp.StartsWith("ms-teams", StringComparison.OrdinalIgnoreCase) || storyApp.StartsWith("Outlook", StringComparison.OrdinalIgnoreCase) || storyApp.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) || storyApp.StartsWith("olk", StringComparison.OrdinalIgnoreCase)))
                            y = PaintApps(g, x, y, w);
                        else if (mine.Count > 0)
                            y = InfoCardOn(travelCanvas, g, L.F("WHO {0} IS TALKING TO", storyApp.ToUpperInvariant()), mine.Where(c => c.RemoteIp != "").GroupBy(c => c.Host != "" ? c.Host : c.RemoteIp).OrderByDescending(gr => gr.Count()).Take(8).Select(gr => new[] { Draw.Trunc(gr.Key, 40), gr.Count() + " connection" + (gr.Count() == 1 ? "" : "s") + " · port" + (gr.Select(c => c.RemotePort).Distinct().Count() == 1 ? " " : "s ") + string.Join(", ", gr.Select(c => c.RemotePort).Distinct().OrderBy(z => z).Take(4).Select(z => z.ToString(CultureInfo.InvariantCulture))), "3" })   /* T61-3: every port, not the first */.ToList(), null, x, y, w);
                        break;
                    case 1:
                        { var t = Knowledge.Topic("apps-internet"); if (t != null && t["ladder"] != "") y = DrawKnowledgeLadder(g, travelCanvas, t["ladder"], x, y, w); }
                        if (Cfg.Details || chatPkts != null || LiveCapture.Available) { y += 10 * S; y = PaintChat(g, x, y, w); }
                        break;
                    case 2:
                        { int mtu, vmtu; lock (M.L) { mtu = M.PrimaryMtu; vmtu = M.VpnMtu; } y = PaintAnatomy(g, x, y, w, mtu > 0 ? mtu : 1500, vpn, vmtu); }
                        break;
                    case 3: y = PaintRoutes(g, x, y, w); break;
                    case 4: case 5:
                        if (r != null && r.Story != null) y = InfoCardOn(travelCanvas, g, L.F("THE WAY TO {0}", r.Target.ToUpperInvariant()), r.Story.Select(s => new[] { s[0], s.Length > 1 ? s[1] : "", "3" }).ToList(), "card.PATH STORY", x, y, w);
                        break;
                    case 6:
                        if (r != null && r.TlsProto != "") y = InfoCardOn(travelCanvas, g, "THE LOCK (TLS)", new List<string[]> { new[] { "Version", r.TlsProto, "3" }, new[] { "Certificate from", r.TlsIssuer, "3" }, new[] { "Inspected on the way?", r.Inspected != "" ? "yes - re-signed by " + r.Inspected : "no", r.Inspected != "" ? "1" : "0" } }, "travel.L6·5", x, y, w);
                        break;
                }
                y += 20 * S;
            }

            return y;
        }
    }
}
