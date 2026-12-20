// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet › Check a destination, under the result (5 Dec 2026, Adeeb's go):
//   On the map - where you, the hops and the destination are registered, on the shared world map (WorldMap). The countries come
//                from the registries' lists read on this PC (asked for right here, like My Internet); nothing is looked up online.
//   The detail cards (5 Dec, Adeeb: "present it better - a 2D icon, a clear verdict on the first line in bold, then step by step"):
//                each card's icon in its result's colour, its name, one bold verdict, then its facts as numbered points.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        Bitmap destMapBmp; string destMapKey = "";

        // ---------- On the map
        float PaintDestMap(Graphics g, DestResult d, float x, float y, float w)
        {
            IPAddress ip; if (d.Ip == "" || !IPAddress.TryParse(d.Ip, out ip) || !Online.Shareable(d.Ip)) return y;   /* a private destination has no country */
            if (!Cfg.WorldCc)
            {
                var card0 = new RectangleF(x, y, w, 64 * S); Kit.Box(g, card0, 12 * S);
                Kit.Icon(g, "world", new RectangleF(x + 14 * S, y + 14 * S, 18 * S, 18 * S), Theme.BlueText);
                using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(L.T("See the way there on the map"), Draw.fBodyB, ib, x + 40 * S, y + 12 * S);
                using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Uses the registries' country lists, read on this PC"), Draw.fSmall, mb, x + 40 * S, y + 34 * S);
                var yes = MkPill(g, L.T("Yes, show countries"), x + w - 14 * S - g.MeasureString(L.T("Yes, show countries"), Draw.fBody).Width - 28 * S, y + 16 * S, true);
                Act(destCanvas, yes, delegate { Cfg.WorldCc = true; Cfg.Save(); RirCountry.Refresh(true); destCanvas.Invalidate(); }, L.T("Yes, show countries"));
                return card0.Bottom + 14 * S;
            }
            // you, then each country the answering hops are registered in (in order, repeats folded), then the destination
            var seq = new List<string>(); string me = WorldOutages.MyCountry(M) ?? "";
            if (me != "") seq.Add(me.ToUpperInvariant());
            foreach (var c in (d.HopCcs ?? new List<string>()).Concat(new[] { d.Cc ?? "" })) { if (c == "") continue; var u = c.ToUpperInvariant(); if (seq.Count == 0 || seq[seq.Count - 1] != u) seq.Add(u); }
            float mapW = Math.Min(w - 28 * S, 560 * S), mapH = WorldMap.HeightFor(mapW);
            /* 19 Dec (T83-2): the box is sized for the country list before it's drawn (it was drawn first and grown after) */
            float mrB = y + 38 * S + mapH; bool beside = mapW + 30 * S < w - 160 * S; float listTop = beside ? y + 38 * S : mrB + 8 * S;
            float listBottom = listTop + Math.Max(1, seq.Count) * 20 * S + 4 * S + ((d.HopCcs == null || d.HopCcs.Count == 0) ? 78 * S : 40 * S);
            var card = new RectangleF(x, y, w, Math.Max(mapH + 52 * S, listBottom - y + 12 * S)); Kit.Box(g, card, 12 * S);
            using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(L.T("On the map"), Draw.fBodyB, ib, x + 14 * S, y + 12 * S);
            var mr = new RectangleF(x + 14 * S, y + 38 * S, mapW, mapH);
            string key = (int)mr.Width + "x" + (int)mr.Height + (Theme.Dark ? "d" : "l") + Theme.Blue.ToArgb() + string.Join(",", seq);
            if (destMapBmp == null || destMapKey != key)
            {
                if (destMapBmp != null) destMapBmp.Dispose();
                destMapBmp = new Bitmap(Math.Max(1, (int)mr.Width), Math.Max(1, (int)mr.Height)); destMapKey = key;
                var on = new HashSet<string>(seq, StringComparer.OrdinalIgnoreCase);
                WorldMap.Paint(destMapBmp, c => on.Contains(c.Cc) ? Kit.Mix(Theme.Track, Theme.Blue, 0.35f) : Theme.Track);
            }
            g.DrawImageUnscaled(destMapBmp, (int)mr.X, (int)mr.Y);
            var pts = seq.Select(c => WorldMap.Find(c)).Where(c => c != null).Select(c => WorldMap.Proj(c.Lon, c.Lat, mr)).ToList();
            using (var pen = new Pen(Theme.Blue, 2 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                for (int i = 1; i < pts.Count; i++)
                {
                    PointF a = pts[i - 1], b = pts[i]; var mid = new PointF((a.X + b.X) / 2, Math.Min(a.Y, b.Y) - Math.Abs(b.X - a.X) * 0.18f - 4 * S);
                    g.DrawBezier(pen, a, mid, mid, b);
                }
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i]; bool ends = i == 0 || i == pts.Count - 1;
                if (i == 0 && me != "") { using (var wb = new SolidBrush(Theme.Card)) g.FillEllipse(wb, p.X - 5 * S, p.Y - 5 * S, 10 * S, 10 * S); using (var bp = new Pen(Theme.Blue, 2 * S)) g.DrawEllipse(bp, p.X - 5 * S, p.Y - 5 * S, 10 * S, 10 * S); }
                else using (var db = new SolidBrush(Theme.Blue)) g.FillEllipse(db, p.X - (ends ? 4.5f : 3) * S, p.Y - (ends ? 4.5f : 3) * S, (ends ? 9 : 6) * S, (ends ? 9 : 6) * S);
            }
            // beside the map (or under it): the countries in order, then what "country" means
            float tx = mapW + 30 * S < w - 160 * S ? mr.Right + 16 * S : x + 14 * S, ty = tx > mr.Right ? mr.Y : mr.Bottom + 8 * S, tw = x + w - 14 * S - tx;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
            {
                if (seq.Count == 0 || (d.Cc ?? "") == "")
                {
                    bool failed = !RirCountry.Busy && !RirCountry.Fresh() && RirCountry.LastError != "";
                    g.DrawString(failed ? L.T("Couldn't get the country lists") : RirCountry.Busy || !RirCountry.Fresh() ? L.T("Getting the country lists (once a month)...") + " " + L.T("Check again when they're here.") : L.T("No country in the registry lists for this address"), Draw.fSmall, mut, new RectangleF(tx, ty, tw, 40 * S));
                    if (failed) { var tr = new RectangleF(tx, ty + 22 * S, g.MeasureString(L.T("Try again"), Draw.fSmall).Width, 20 * S); using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(L.T("Try again"), Draw.fSmall, lb, tr.X, tr.Y); Act(destCanvas, tr, delegate { RirCountry.Refresh(true); destCanvas.Invalidate(); }, L.T("Try again")); }
                }
                else
                {
                    for (int i = 0; i < seq.Count; i++)
                    {
                        string role = seq.Count == 1 && me != "" ? L.T("you and the destination") : i == 0 && me != "" ? L.T("you") : i == seq.Count - 1 ? L.T("destination") : L.T("on the way");   /* T83-3: a site in your own country is both ends */
                        g.DrawString(CountryName(seq[i]), Draw.fSmall, ink, tx, ty); var cs = g.MeasureString(CountryName(seq[i]), Draw.fSmall);
                        g.DrawString(role, Draw.fSmall, mut, tx + cs.Width + 6 * S, ty); ty += 20 * S;
                    }
                    ty += 4 * S;
                    g.DrawString(L.T("Country = where the address is registered, not where the server stands."), Draw.fSmall, mut, new RectangleF(tx, ty, tw, 40 * S));
                    if (d.HopCcs == null || d.HopCcs.Count == 0) g.DrawString(L.T("The hops weren't traced, so only the two ends are shown."), Draw.fSmall, mut, new RectangleF(tx, ty + 38 * S, tw, 40 * S));
                }
            }
            card.Height = Math.Max(card.Height, ty - y + 50 * S);
            return y + card.Height + 14 * S;
        }

        // ---------- the detail cards: icon, name, one bold verdict, then the facts as numbered points - two to a row
        float PaintDestCards(Graphics g, DestResult d, List<KeyValuePair<string, List<string[]>>> cards, float x, float y, float w)
        {
            string[] order = { "DNS", "DNS SECOND OPINION", "ROUTE", "TCP", "TLS", "TLS CERTIFICATE", "HTTP", "PATH MTU", "PATH (3 ROUNDS PER HOP)", "IPV6" };   /* up the stack, then the path */
            cards = cards.Select((c, k) => new { c, k }).OrderBy(z => { int o = Array.IndexOf(order, z.c.Key); return o < 0 ? 100 + z.k : o; }).Select(z => z.c).ToList();
            int per = w > 620 * S ? 2 : 1; float gap = 12 * S, cw = (w - (per - 1) * gap) / per, inner = cw - 28 * S, numW = 20 * S;
            var heights = new float[cards.Count]; var verdicts = new string[cards.Count]; var levels = new int[cards.Count];
            for (int i = 0; i < cards.Count; i++)
            {
                int lv; verdicts[i] = CardVerdict(d, cards[i].Key, cards[i].Value, out lv); levels[i] = lv;
                float h = 14 * S + 30 * S + 8 * S + Draw.Measure(verdicts[i], Draw.fBodyB, (int)inner).Height + 8 * S;
                foreach (var row in cards[i].Value) h += Draw.Measure(PointText(row), Draw.fSmall, (int)(inner - numW)).Height + 5 * S;
                heights[i] = h + 10 * S;
            }
            using (var mut = new SolidBrush(Theme.Muted))
                for (int i = 0; i < cards.Count; i += per)
                {
                    float rowH = 0; for (int j = i; j < Math.Min(cards.Count, i + per); j++) rowH = Math.Max(rowH, heights[j]);
                    for (int j = i; j < Math.Min(cards.Count, i + per); j++)
                    {
                        var cr = new RectangleF(x + (j - i) * (cw + gap), y, cw, rowH); Kit.Box(g, cr, 12 * S);
                        int lv = levels[j]; Color ic = lv >= 0 && lv <= 2 ? Theme.Lv(lv) : Theme.Muted;
                        var ir = new RectangleF(cr.X + 14 * S, cr.Y + 14 * S, 30 * S, 30 * S); Glyphs.Tile(g, CardGlyph(cards[j].Key), ir, ic, 8 * S);
                        g.DrawString(Kit.Sent(cards[j].Key), Draw.fSmall, mut, ir.Right + 10 * S, ir.Y + 7 * S);
                        Hint(destCanvas, new RectangleF(cr.X, cr.Y, cr.Width, 50 * S), CardKey(cards[j].Key));
                        float ty = ir.Bottom + 8 * S, vh = Draw.Measure(verdicts[j], Draw.fBodyB, (int)inner).Height;
                        using (var vb = new SolidBrush(lv >= 0 && lv <= 2 ? Theme.LvText(lv) : Theme.Ink)) g.DrawString(verdicts[j], Draw.fBodyB, vb, new RectangleF(cr.X + 14 * S, ty, inner, vh + 2));
                        ty += vh + 8 * S; int n = 1; bool hops = cards[j].Key.StartsWith("PATH (", StringComparison.Ordinal);
                        foreach (var row in cards[j].Value)
                        {
                            string t = PointText(row); float th = Draw.Measure(t, Draw.fSmall, (int)(inner - numW)).Height;
                            int rl; if (!(row.Length > 2 && int.TryParse(row[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out rl))) rl = 3;
                            if (!hops) g.DrawString(n.ToString(CultureInfo.CurrentCulture) + ".", Draw.fSmall, mut, cr.X + 14 * S, ty);   /* the path's rows carry their own hop numbers */
                            using (var pb = new SolidBrush(rl == 1 || rl == 2 ? Theme.LvText(rl) : Theme.Sub)) g.DrawString(t, Draw.fSmall, pb, new RectangleF(cr.X + 14 * S + numW, ty, inner - numW, th + 2));
                            ty += th + 5 * S; n++;
                        }
                    }
                    y += rowH + gap;
                }
            return y;
        }
        static string PointText(string[] row) { string n = row.Length > 0 ? row[0] : "", v = row.Length > 1 ? row[1] : ""; return v == "" ? n : n == "" || n == "..." ? v : n + ": " + v; }
        static string CardGlyph(string key)
        {
            switch (key)
            {
                case "DNS": case "DNS SECOND OPINION": return "dns";
                case "HTTP": return "internet";
                case "IPV6": return "switch";
                case "PATH MTU": return "pkt";
                case "TCP": return "port";
                case "ROUTE": case "PATH (3 ROUNDS PER HOP)": return "route";
                case "TLS": return "lock";
                case "TLS CERTIFICATE": return "cert";
                case "SIGN-IN PAGE (CAPTIVE PORTAL)": return "key";
                case "WHO'S TALKING TO IT": return "users";
                default: return "pkt";
            }
        }
        // one bold line per card: a problem names itself; a fine card says what it found, in words
        static string CardVerdict(DestResult d, string key, List<string[]> rows, out int lv)
        {
            lv = -1; string[] worst = null;
            foreach (var r in rows) { int l; if (r.Length > 2 && int.TryParse(r[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out l) && l >= 0 && l <= 2 && l > lv) { lv = l; worst = r; } }
            if ((lv == 1 || lv == 2) && key.StartsWith("PATH (", StringComparison.Ordinal))   /* the path names where it hurts, in words */
                return rows.IndexOf(worst) == rows.Count - 1 ? string.Format(L.T("{0} · loss at the last one"), d.Val[7] ?? "") : L.T("Loss on the way - see the hop below");
            if (lv == 1 || lv == 2) return PointText(worst);
            /* 19 Dec (T18-8): cards whose rows carry no level (DNS, ROUTE, the certificate) take the step's own level */
            int si = key == "DNS" ? 0 : key == "ROUTE" ? 1 : key == "TLS CERTIFICATE" ? 4 : -1;
            if (si >= 0 && d.Lv[si] >= 1 && d.Lv[si] <= 2)
            {
                lv = d.Lv[si];
                if (si == 0 && !double.IsNaN(d.DnsMs)) return string.Format(L.T("Answered in {0} ms"), d.DnsMs.ToString("0", CultureInfo.CurrentCulture)) + " - " + L.T("slow");
                if (si == 1) return L.T("No way out from this PC was found");
                return d.Val[si] ?? "";
            }
            // 17 Dec (T26-2): a card whose only judged row is "couldn't tell" says that - not the success line below
            if (lv == -1) { var unk = rows.FirstOrDefault(r => r.Length > 2 && r[2] == "3"); if (unk != null) { lv = Levels.Unknown; return PointText(unk); } }
            Func<int, string> val = i => d.Val[i] ?? "";
            switch (key)
            {
                case "DNS": return double.IsNaN(d.DnsMs) ? L.T("The name was found") : string.Format(L.T("Answered in {0} ms"), d.DnsMs.ToString("0", CultureInfo.CurrentCulture));
                case "DNS SECOND OPINION":   /* the card's own verdict row - "agrees" only when it says so (review 5 Dec) */
                    {
                        var vr = rows.FirstOrDefault(r => r[0] == "Verdict"); if (vr == null) return rows.Count > 0 ? PointText(rows[0]) : Kit.Sent(key);
                        return vr[1].StartsWith("same", StringComparison.Ordinal) ? L.T("A second DNS server agrees") : vr[1].Length > 0 ? char.ToUpperInvariant(vr[1][0]) + vr[1].Substring(1) : vr[1];
                    }
                case "ROUTE": return val(1) != "" ? string.Format(L.T("Leaves through {0}"), val(1)) : L.T("The way out from this PC");
                case "PATH (3 ROUNDS PER HOP)": return val(7) != "" && val(7) != "not traced" ? string.Format(L.T("{0} · no loss on the way"), val(7)) : L.T("The hops on the way");
                case "PATH MTU": return val(6) == "1500" ? L.T("Full-size packets pass") : val(6) != "" ? string.Format(L.T("Largest packet that passes: {0}"), val(6)) : L.T("Packet size on the way");
                case "TCP":
                    {
                        var w = rows.FirstOrDefault(r => r[0] == "Their receive window"); var m = rows.FirstOrDefault(r => r[0].StartsWith("MSS", StringComparison.Ordinal));
                        return string.Format(L.T("Connected in {0}"), rows[0][1]) + (w != null ? " · " + string.Format(L.T("window {0}"), w[1].Split(' ')[0] + " " + w[1].Split(' ')[1]) : "") + (m != null ? " · MSS " + m[1].Split(' ')[0] : "");
                    }
                case "TLS": return d.TlsProto != "" ? string.Format(L.T("Secure connection set up · {0}"), d.TlsProto) : L.T("Secure connection set up");
                case "TLS CERTIFICATE": return L.T("The certificate checks out");
                case "HTTP":
                    {
                        var by = rows.FirstOrDefault(r => r[0] == "Served by"); var h3 = rows.FirstOrDefault(r => r[0] == "HTTP/3 (QUIC)");
                        string extra = (by != null ? " · " + by[1] : "") + (h3 != null && h3[1].StartsWith("offered", StringComparison.Ordinal) ? " · HTTP/3" : "");
                        return (val(5) != "" ? string.Format(L.T("The site answers · {0}"), val(5)) : L.T("The site answers")) + extra;
                    }
                case "IPV6": return L.T("IPv6 to it, compared with IPv4");
                case "WHO'S TALKING TO IT": return L.T("The apps on this PC connected to it");
                default: return rows.Count > 0 ? PointText(rows[0]) : Kit.Sent(key);
            }
        }
    }
}
