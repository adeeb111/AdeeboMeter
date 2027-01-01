// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 1 Jan 2027: Check a destination, one step at a time - what was known, what this PC sent, what came back, how it was judged and
    // what we know now. Everything is read from the finished check: going back and forth sends nothing.
    sealed partial class FullView
    {
        internal sealed class DestStep
        {
            public int I, Lv = 3; public bool Reached = true, Sent = true; public string SentText = "", Judged = "", Now = "", Note = "";
            public List<string> Known = new List<string>(); public List<int> KnownLv = new List<int>(); public List<KeyValuePair<string, List<string[]>>> Back = new List<KeyValuePair<string, List<string[]>>>();
        }
        // which step each card belongs to; a card of no step (who talks to it, a sign-in page) stays under the panel
        static readonly string[][] StepCards = { new[] { "DNS", "DNS SECOND OPINION" }, new[] { "ROUTE" }, new string[0], new[] { "TCP", "IPV6" }, new[] { "TLS CERTIFICATE", "TLS" }, new[] { "HTTP" }, new[] { "PATH MTU" }, new[] { "PATH (3 ROUNDS PER HOP)" } };
        static bool IsStepCard(string key) { return StepCards.Any(z => Array.IndexOf(z, key) >= 0); }
        // where the check ended for the steps after it: no address (0), no connection (3), no lock (4, the web question only); -1: it was reached
        internal static int StepStop(DestResult d, int i)
        {
            if (i > 0 && d.Lv[0] == 2) return 0; if (i > 3 && d.Lv[3] == 2) return 3; return i == 5 && d.Lv[4] == 2 ? 4 : -1;
        }
        // the step a finished check opens on: the first that failed, then the first that is slow or odd, then the first
        internal static int StepFirst(DestResult d)
        {
            if (!d.Done) return Array.FindLastIndex(d.Lv, z => z >= 0);
            int i = Array.IndexOf(d.Lv, 2); if (i < 0) i = Array.IndexOf(d.Lv, 1); return Math.Max(0, i);
        }
        static string StepNow(DestResult d, int i, List<KeyValuePair<string, List<string[]>>> cards)
        {
            string v = d.Val[i] ?? ""; int lv;
            if (i == 2) return d.Lv[2] == 3 ? L.T("It doesn't answer pings. Many servers don't.") : string.Format(L.T("It answers pings: {0}"), v);
            if (i == 0 && v == "IP given") return L.T("You gave an address, so no name was looked up");
            if (i == 3 && d.Lv[3] == 2) return string.Format(L.T("Port {0} didn't open: {1}"), d.Port, v);
            if (i == 4 && d.Lv[4] == 2 && d.CertWhy != "") return d.CertWhy.Substring(0, 1).ToUpperInvariant() + d.CertWhy.Substring(1);
            var c = cards.FirstOrDefault(z => z.Key == StepCards[i][0]); if (c.Key == null && i == 4) c = cards.FirstOrDefault(z => z.Key == "TLS");
            return c.Key != null && c.Value.Count > 0 ? CardVerdict(d, c.Key, c.Value, out lv) : v;
        }
        internal static DestStep StepOf(DestResult d, int i)
        {
            var s = new DestStep { I = i, Lv = d.Lv[i] < 0 ? 3 : d.Lv[i] }; var cards = d.CardsCopy(); string v = d.Val[i] ?? "";
            int c = d.Target.LastIndexOf(':'); string host = c > 0 ? d.Target.Substring(0, c) : d.Target, port = c > 0 ? d.Target.Substring(c + 1) : "", ip = d.Ip;
            var dns = cards.FirstOrDefault(z => z.Key == "DNS").Value ?? new List<string[]>(); Func<string, string> row = n => { var r = dns.FirstOrDefault(z => z.Length > 1 && z[0] == n); return r == null ? "" : r[1]; };
            if (ip == "") ip = row("IPv4"); if (ip == "") ip = row("IPv6"); if (ip == "") ip = host;
            s.Known.Add(string.Format(L.T("You typed {0}"), d.Input != "" ? d.Input.Trim() : d.Target)); s.KnownLv.Add(3);
            for (int k = 0; k < i; k++) if (d.Lv[k] >= 0 && StepStop(d, k) < 0) { s.Known.Add(StepNow(d, k, cards)); s.KnownLv.Add(d.Lv[k]); }
            int stop = StepStop(d, i);
            if (stop >= 0)
            {
                s.Reached = s.Sent = false; s.Lv = 3; s.Note = string.Format(L.T("Not reached: the check stopped at {0}."), DestResult.Steps[stop]);
                if (i == 7 && stop == 3 && d.Story != null) s.Note += " " + L.T("The way there was still traced, see below."); return s;
            }
            foreach (var key in StepCards[i]) s.Back.AddRange(cards.Where(z => z.Key == key && z.Value.Count > 0));
            s.Now = StepNow(d, i, cards);
            bool none = d.Lv[i] == 3 && (i == 4 && v == "not TLS" || i == 5 && (v == "skipped" || v.StartsWith("not a web port", StringComparison.Ordinal)) || i == 6 && !v.StartsWith("unknown", StringComparison.Ordinal) || i == 7 && v == "skipped");
            if (none) { s.Sent = false; s.SentText = L.T("Nothing. This step doesn't apply here, or there was no time left."); return s; }
            switch (i)
            {
                case 0:
                    if (v == "IP given") { s.Sent = false; s.SentText = L.T("Nothing"); return s; }
                    s.SentText = string.Format(L.T("A question to {0}: which addresses does {1} have?"), row("Server") != "" ? row("Server") : "DNS", host); s.Judged = L.T("Fine up to 300 ms. No address is a failure."); break;
                case 1: s.Sent = false; s.SentText = L.T("Nothing. Windows was asked which way it would go."); s.Judged = L.T("Fine when there is a way out."); break;
                case 2: s.SentText = string.Format(L.T("4 pings to {0}"), ip); s.Judged = L.T("Some lost is odd. None answered isn't a fault."); break;
                case 3: s.SentText = string.Format(L.T("A request to connect to {0}, port {1}"), ip, port); s.Judged = L.T("Fine up to 300 ms. Refused, or no answer in 4 seconds, is a failure."); break;
                case 4: s.SentText = string.Format(L.T("A hello for {0}, offering TLS 1.2 or newer"), host); s.Judged = L.T("Windows must trust the certificate. Under 14 days left is odd."); break;
                case 5: s.SentText = L.T("HEAD / - asks for the page's header only"); s.Judged = L.T("400 to 499, or over 2 seconds, is odd. 500 and up is a failure."); break;
                case 6: s.SentText = L.T("Pings that may not be split, 1500 bytes first"); s.Judged = L.T("1492 and up is normal. Less is odd."); break;
                default: s.SentText = L.T("3 rounds of pings, each going one router further"); s.Judged = L.T("Only loss at the last stop counts. Routers on the way may skip pings."); break;
            }
            return s;
        }

        DestResult stepOf; int stepAt = -1; Timer stepPlay; float stepTop;   /* stepAt -1: nobody has stepped yet, the check's own pick shows */
        int StepShown(DestResult d) { if (stepOf != d) { stepOf = d; stepAt = -1; StepStopPlay(); } return stepAt >= 0 ? stepAt : StepFirst(d); }
        void StepStopPlay() { if (stepPlay != null) { stepPlay.Stop(); stepPlay.Dispose(); stepPlay = null; } }
        void StepDraw() { int t = Math.Max(0, (int)(stepTop + destCanvas.AutoScrollPosition.Y - 8 * S)); destCanvas.Invalidate(new Rectangle(0, t, destCanvas.Width, Math.Max(0, destCanvas.Height - t))); }   /* from the circles down: the box and the verdict stay as they are */
        void StepGo(DestResult d, int i, bool byHand) { if (d != dest || i < 0 || i > 7) return; if (byHand) StepStopPlay(); stepOf = d; stepAt = i; StepDraw(); }
        void StepPlay(DestResult d)
        {
            if (stepPlay != null) { StepStopPlay(); StepDraw(); return; }
            int from = stepAt >= 0 && stepAt < 7 ? stepAt : 0; stepPlay = new Timer { Interval = 2200 };
            stepPlay.Tick += delegate { if (IsDisposed || dest != d || tab != "dest" || !Visible || stepAt >= 7) { StepStopPlay(); if (!IsDisposed) StepDraw(); return; } StepGo(d, stepAt + 1, false); if (stepAt >= 7) { StepStopPlay(); StepDraw(); } };
            StepGo(d, from, false); stepPlay.Start();
        }

        // self-test: the page's own buttons walk a finished check - each press moves one step, the circles jump, Play walks on and stops at the end
        internal string StepCheck()
        {
            var bad = new List<string>(); string was = tab; var wasD = dest; var wasS = destCanvas.Size; var dock = destCanvas.Dock;
            var d = new DestResult { Target = "example.com:443", Input = "example.com", Port = 443, Done = true, Level = 2, Verdict = "No answer", DnsMs = 20 }; new[] { 0, 0, 3, 2, 3, 3, 3, 3 }.CopyTo(d.Lv, 0); new[] { "20 ms", "Wi-Fi", "no reply", "timeout", "skipped", "skipped", "skipped", "skipped" }.CopyTo(d.Val, 0);
            d.AddCard("DNS", new List<string[]> { new[] { "Server", "1.1.1.1" }, new[] { "IPv4", "93.184.1.1" } }); d.AddCard("WHO'S TALKING TO IT", new List<string[]> { new[] { "Nobody", "" } });
            try
            {
                tab = "dest"; dest = d; destCanvas.Dock = DockStyle.None;
                foreach (int width in new[] { 1100, 560 })
                {
                    destCanvas.Size = new Size((int)(width * S), (int)(900 * S)); stepOf = null;
                    Action draw = delegate { using (var b = new Bitmap(destCanvas.Width, destCanvas.Height)) using (var g = Graphics.FromImage(b)) { Prep(g); PaintDest(g); } };
                    Func<string, bool> press = n => { draw(); var hit = ((DB)destCanvas).Acc.FirstOrDefault(z => z.Item1 == n); if (hit == null) return false; hit.Item3(); return true; };
                    draw(); if (StepShown(d) != 3) bad.Add("opens on " + StepShown(d)); if (!press(L.T("Next")) || StepShown(d) != 4) bad.Add("Next went to " + StepShown(d)); if (!press(L.T("Back")) || !press(L.T("Back")) || StepShown(d) != 2) bad.Add("Back went to " + StepShown(d));
                    if (!press("Path") || StepShown(d) != 7) bad.Add("the last circle went to " + StepShown(d)); if (press(L.T("Next"))) bad.Add("Next after the last step"); if (!press("DNS") || press(L.T("Back"))) bad.Add("Back before the first step");
                    if (!press(L.T("Play")) || stepPlay == null) bad.Add("Play didn't start"); if (!press(L.T("Pause")) || stepPlay != null) bad.Add("Pause didn't stop it"); press(L.T("Play")); press("TCP"); if (stepPlay != null) bad.Add("a step by hand doesn't stop Play");
                    press(L.T("Play")); dest = new DestResult { Target = "b.example:443", Done = true, Level = 0, Verdict = "x" }; draw(); if (stepPlay != null || stepAt != -1) bad.Add("a new check keeps the old step"); dest = d;
                }
            }
            finally { StepStopPlay(); tab = was; dest = wasD; destCanvas.Dock = dock; destCanvas.Size = wasS; stepOf = null; stepAt = -1; }
            return string.Join("; ", bad);
        }
        float PaintDestStep(Graphics g, DestResult d, float x, float y, float w)
        {
            int at = StepShown(d); if (at < 0) return y; var s = StepOf(d, at); float pad = 16 * S, top = y; bool two = w > 620 * S;
            float kw = two ? (w - 3 * pad) * 0.34f : w - 2 * pad, mw = two ? w - 3 * pad - kw : w - 2 * pad, ix = 20 * S;
            // what came back: each card's rows; a step with no card has its one reading
            var back = new List<Tuple<string, int, Font>>();
            foreach (var c in s.Back)
            {
                if (back.Count > 0) back.Add(Tuple.Create(Kit.Sent(c.Key), 3, Draw.fSmall));
                foreach (var r in c.Value) { int rl; if (!(r.Length > 2 && int.TryParse(r[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out rl))) rl = 3; back.Add(Tuple.Create(PointText(r), rl, Draw.fBody)); }
            }
            if (back.Count == 0) back.Add(Tuple.Create(d.Val[at] ?? "-", 3, Draw.fBody));
            var parts = new List<Tuple<string, string, List<Tuple<string, int, Font>>>>(); Func<string, int, Font, List<Tuple<string, int, Font>>> one = (t, lv, f) => new List<Tuple<string, int, Font>> { Tuple.Create(t, lv, f) };
            if (!s.Reached) parts.Add(Tuple.Create("info", "", one(s.Note, 3, Draw.fBody)));
            else
            {
                parts.Add(Tuple.Create("go", L.T("This PC sent"), one(s.SentText, 3, Draw.fBody)));
                parts.Add(Tuple.Create("pkt", L.T("Came back"), back));
                if (s.Judged != "") parts.Add(Tuple.Create("check", L.T("How it's judged"), one(s.Judged, 3, Draw.fBody)));
            }
            Func<string, Font, float, float> tall = (t, f, ww) => Draw.Measure(t, f, (int)ww).Height;
            bool now = s.Reached && s.Now != ""; float knownH = 24 * S + s.Known.Sum(t => tall(t, Draw.fBody, kw - ix) + 6 * S) + (now ? 34 * S + tall(s.Now, Draw.fBodyB, kw - ix) + 6 * S : 0), mainH = parts.Sum(p => (p.Item2 == "" ? 0 : 22 * S) + p.Item3.Sum(z => tall(z.Item1, z.Item3, mw) + 4 * S) + 12 * S);
            float head = 54 * S, h = head + (two ? Math.Max(knownH, mainH) : knownH + 12 * S + mainH) + 8 * S;
            Kit.Box(g, new RectangleF(x, y, w, h), 12 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var line = new Pen(Theme.Line2))
            {
                var tile = new RectangleF(x + pad, y + 12 * S, 30 * S, 30 * S); Theme.Fill(g, tile, 8 * S, s.Lv <= 2 ? Theme.LvSoft(s.Lv) : Theme.Track); Kit.Icon(g, DestIcons[at], RectangleF.Inflate(tile, -7 * S, -7 * S), s.Lv <= 2 ? Theme.Lv(s.Lv) : Theme.Muted);
                Draw.Str(g, DestResult.Steps[at], Draw.fBodyB, ink, x + pad + 40 * S, y + 10 * S); Draw.Str(g, string.Format(L.T("Step {0} of {1}"), at + 1, 8), Draw.fSmall, mut, x + pad + 40 * S, y + 28 * S);
                if (d.Done)
                {
                    float bx = x + w - pad; bool on = stepPlay != null;
                    Action<string, bool, bool, Action> btn = (t, main, can, go) =>
                    {
                        float bw = g.MeasureString(t, Draw.fSmall).Width + 26 * S; bx -= bw; var br = new RectangleF(bx, y + 12 * S, bw, 30 * S); bx -= 8 * S;
                        Theme.Fill(g, br, 15 * S, main ? Theme.Blue : Theme.Track); var ts = g.MeasureString(t, Draw.fSmall);
                        using (var tb = new SolidBrush(main ? Color.White : can ? Theme.Ink : Theme.Muted)) Draw.Str(g, t, Draw.fSmall, tb, br.X + (bw - ts.Width) / 2, br.Y + (br.Height - ts.Height) / 2);
                        if (can) Act(destCanvas, br, go, t);
                    };
                    btn(L.T("Next"), false, at < 7, delegate { StepGo(d, at + 1, true); }); btn(on ? L.T("Pause") : L.T("Play"), true, true, delegate { StepPlay(d); }); btn(L.T("Back"), false, at > 0, delegate { StepGo(d, at - 1, true); });
                }
                g.DrawLine(line, x + pad, y + head - 2 * S, x + w - pad, y + head - 2 * S);
                float ky = y + head + 8 * S; Draw.Str(g, L.T("Known so far"), Draw.fSmall, mut, x + pad, ky); ky += 22 * S;
                for (int i = 0; i < s.Known.Count; i++)
                {
                    float th = tall(s.Known[i], Draw.fBody, kw - ix); if (s.KnownLv[i] <= 2) Draw.LvDot(g, s.KnownLv[i], x + pad, ky + 4 * S, 10 * S, 10 * S); else using (var db = new SolidBrush(Theme.Track)) g.FillEllipse(db, x + pad + 1 * S, ky + 5 * S, 8 * S, 8 * S);
                    Draw.Str(g, s.Known[i], Draw.fBody, sub, new RectangleF(x + pad + ix, ky, kw - ix, th + 2)); ky += th + 6 * S;
                }
                if (now)   /* the new fact joins the list right under what was known: seen without scrolling */
                {
                    ky += 8 * S; Draw.Str(g, L.T("Now we know"), Draw.fSmall, mut, x + pad, ky); ky += 22 * S; float th = tall(s.Now, Draw.fBodyB, kw - ix);
                    if (s.Lv <= 2) Draw.LvDot(g, s.Lv, x + pad, ky + 4 * S, 10 * S, 10 * S); else using (var db = new SolidBrush(Theme.Track)) g.FillEllipse(db, x + pad + 1 * S, ky + 5 * S, 8 * S, 8 * S);
                    using (var b = new SolidBrush(s.Lv == 1 || s.Lv == 2 ? Theme.LvText(s.Lv) : Theme.Ink)) Draw.Str(g, s.Now, Draw.fBodyB, b, new RectangleF(x + pad + ix, ky, kw - ix, th + 2)); ky += th + 6 * S;
                }
                float mx = two ? x + 2 * pad + kw : x + pad, my = two ? y + head + 8 * S : ky + 12 * S; if (two) g.DrawLine(line, mx - pad / 2, y + head + 8 * S, mx - pad / 2, y + h - 12 * S);
                foreach (var p in parts)
                {
                    if (p.Item2 != "") { Draw.Str(g, p.Item2, Draw.fSmall, mut, mx, my); my += 22 * S; }
                    foreach (var z in p.Item3) { float th = tall(z.Item1, z.Item3, mw); using (var b = new SolidBrush(z.Item2 == 1 || z.Item2 == 2 ? Theme.LvText(z.Item2) : z.Item3 == Draw.fBodyB ? Theme.Ink : z.Item3 == Draw.fSmall ? Theme.Muted : Theme.Sub)) Draw.Str(g, z.Item1, z.Item3, b, new RectangleF(mx, my, mw, th + 2)); my += th + 4 * S; }
                    my += 12 * S;
                }
            }
            return top + h + 14 * S;
        }
    }
}
