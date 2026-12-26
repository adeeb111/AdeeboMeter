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
    // Investigate > Investigate a problem: pick the problem, AdeeboMeter runs the checks and answers
    // Finding · What I observed (with where each fact came from) · Not established · Next test.
    sealed partial class FullView
    {
        Panel guidePage; DB guideCanvas; RoundBox guideBox; GuideRun guideRun; volatile bool guideBusy;

        Panel BuildGuidePage()
        {
            guidePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Sc(64), BackColor = Theme.Page, Padding = new Padding(Sc(21), Sc(14), 0, 0), WrapContents = false };
            guideBox = new RoundBox(Sc(320), Draw.fInput, L.T("Which site won't open?"));
            guideBox.Box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; StartGuide("site", false); } };
            bar.Controls.Add(guideBox); var gChk = new PillButton(L.T("Check"), PillButton.K.Primary); gChk.Click += delegate { StartGuide("site", false); }; bar.Controls.Add(gChk);
            /* 2 Dec (fix all): no second "pick what's wrong" line beside the box - the page header already says it */
            guideCanvas = new DB { Name = "guideCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            guideCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintGuide(e.Graphics); }; Wire(guideCanvas);
            guidePage.Controls.Add(guideCanvas); guidePage.Controls.Add(bar);
            return guidePage;
        }

        // test = run right here on this thread (self-test; only the flows that send nothing new)
        // Full checkup (1.1.5): from Home or the widget's menu; the report opens on What's wrong? like the other checks
        internal void StartCheckup()
        {
            if (guideBusy) { guideNote = L.T("A check is already running - its report opens here when it's done."); tab = "guide"; ShowTab(); SyncNav(); if (guideCanvas != null) guideCanvas.Invalidate(); return; }   /* bug-hunt L-327: said, not silent */
            Investigate.CheckupSpeed = checkupSpeed; Investigate.SpeedTicked = true; Investigate.Metered = CheckupMetered;
            tab = "guide"; ShowTab(); SyncNav(); StartGuide("full", false);
        }
        bool? checkupTick;
        // Review-2: the checkup's speed test is opt-in on a metered line and on Penny (low-data views)
        string checkupTickFor;
        // hunt-5 M-2: decided again whenever what it reads changes (a cap set, Penny picked, a phone hotspot) - your own tick lasts until then
        bool checkupSpeed { get { bool metered = CheckupMetered(); string k = metered + "|" + Cfg.Preset; if (checkupTick == null || checkupTickFor != k) { checkupTick = false;   /* T41-1: opt-in only - the button that runs it doesn't mention a speed test */ checkupTickFor = k; } return checkupTick.Value; } set { checkupTick = value; checkupTickFor = CheckupMetered() + "|" + Cfg.Preset; } }
        // a phone sharing its connection: iPhones always hand out 172.20.10.x (gateway .1), older Androids 192.168.43.1;
        // otherwise the name people leave on them ("Adeeb's iPhone", "Galaxy S24", "AndroidAP")
        internal static bool PhoneHotspot(string gw, string ssid)
        {
            if (gw == "172.20.10.1" || gw == "192.168.43.1") return true;
            // 19 Dec (T1-4): "iPhone15", "GalaxyS24", "Pixel8", "RedmiNote13" and "Adeeb's phone" too - a name may run on with digits or one letter
            return System.Text.RegularExpressions.Regex.IsMatch(ssid ?? "", @"\b(iphone|ipad|android|androidap|galaxy|pixel|oneplus|redmi|xiaomi|poco|moto|hotspot)(?=$|[^a-z]|[a-z]?\d|note|ultra|pro|plus|max|lite)|('s|s) phone\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
        // 19 Dec (T5-4): the user's own "Set as metered connection" in Windows. The data-usage service keeps it per adapter
        // (DusmSvc\Profiles\{adapter}\*\UserCost = 2); readable without admin. Not there (older Windows) = not known, so false.
        internal static bool WindowsMetered(string adapterId)
        {
            if (string.IsNullOrEmpty(adapterId) || adapterId.IndexOfAny(new[] { '\\', '/' }) >= 0) return false;
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DusmSvc\Profiles\" + adapterId))
                {
                    if (k == null) return false;
                    foreach (string sub in k.GetSubKeyNames())
                        using (var c = k.OpenSubKey(sub))
                        {
                            object v = c == null ? null : c.GetValue("UserCost");
                            if (v is int && (int)v == 2) return true;
                        }
                }
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.IO.IOException) { }
            return false;
        }
        bool CheckupMetered()
        {
            if (Cfg.CapGB > 0) return true;   /* a monthly cap set in Alerts: don't spend it without asking */
            string gw, ssid; lock (M.L) { gw = M.Gateway ?? ""; ssid = M.Ssid ?? ""; }
            if (PhoneHotspot(gw, ssid)) return true;   /* hunters17: a phone's hotspot - the checkup's speed test could spend up to 1 GB of its data */
            try { System.Net.NetworkInformation.NetworkInterface p; lock (M.L) p = M.Primary; if (p != null && WindowsMetered(p.Id)) return true; return p != null && (p.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wwanpp || p.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wwanpp2); }   /* bug-hunt ML-172: PPPoE (fibre, DSL) is a home line, not a metered one - only mobile broadband counts */
            catch (InvalidOperationException) { return false; }
        }
        void StartGuide(string id, bool test)
        {
            if (guideBusy) { guideNote = L.T("A check is already running - its report opens here when it's done."); guideCanvas.Invalidate(); return; }
            guideNote = "";
            if (!test && ckBusy) { guideNote = L.T("A check is already running - its report opens here when it's done."); guideCanvas.Invalidate(); return; }   /* review r3: never two runs sending traffic at once */
            if (!test) { ckShow = false; ckVerdict = null; }   /* review r3: a new run shows its own result, never an older checkup's */
            var r = new GuideRun { Input = guideBox.Box.Text };
            guideRun = r; guideCanvas.AutoScrollPosition = Point.Empty;
            if (test) { if (id == "slow" || id == "drops") Investigate.Run(id, M, r, delegate { }); else { r.Id = id; r.Title = id == "full" ? "Full checkup" : Investigate.All.First(f => f.Id == id).Title; r.Conclude(3, "(self-test: not run - it would send traffic)"); r.Done = true; } guideCanvas.Invalidate(); return; }
            guideBusy = true; guideCanvas.Invalidate();
            Task.Factory.StartNew(() =>
            {
                Investigate.Run(id, M, r, delegate { try { BeginInvoke((Action)guideCanvas.Invalidate); } catch { } });
                try { BeginInvoke((Action)delegate { guideBusy = false; guideNote = ""; guideCanvas.Invalidate(); }); } catch { guideBusy = false; }
            }, TaskCreationOptions.LongRunning);
        }

        DateTime guideCopied; string guideNote = ""; volatile bool reportBusy; int reportGen;   /* T73-1: which report run is current */
        // what someone helping you needs: the problem, what was found, what was seen, what to try - internal addresses removed on copy
        static string GuideText(GuideRun r)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("AdeeboMeter - " + r.Title + (r.Input != "" ? " (" + r.Input + ")" : "") + " - " + r.Started.ToString(AdeeboMeter.Draw.Loc("ddd d MMM HH:mm"), CultureInfo.CurrentCulture));
            sb.AppendLine("Finding: " + r.Finding);
            foreach (var o in r.ObservedCopy()) sb.AppendLine("  " + o[2] + ": " + o[3] + " [" + o[0] + "]");
            foreach (var n in r.Next) sb.AppendLine("Try: " + n);
            foreach (var n in r.NotEst) sb.AppendLine("Not established: " + n);
            return sb.ToString();
        }
        // icon, colour and one line per problem (the long description stays for hover and the result page)
        static readonly Dictionary<string, string[]> GuideLook = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "whats", new[] { "question", "home", L.N("Layer by layer, stops at the first broken one") } }, { "slow", new[] { "speed", "q.slow", L.N("Finds where the delay starts") } },
            { "site", new[] { "dest", "q.reach", L.N("Name, route, door, lock, answer") } }, { "calls", new[] { "phone", "q.join", L.N("Jitter, loss, upload, Wi-Fi, VPN") } },
            { "drops", new[] { "wifioff", "q.break", L.N("Today's drops and what came just before") } }, { "vpn", new[] { "lock", "q.padlock", L.N("Overlaps, proxy, VPN names, MTU") } },
            { "pc", new[] { "cpu", "q.windows", L.N("CPU, memory, disk, heat, drivers") } }
        };
        // { where it goes, title, icon, one line, accent }
        static readonly string[][] MoreProblems = {
            new[] { "guide:whats", L.N("No internet at all"), "wifioff", L.N("Nothing opens - checks every step"), "q.break" },
            new[] { "guide:whats", L.N("Wi-Fi says \"No internet\""), "wifi", L.N("Connected, but nothing works"), "q.break" },
            new[] { "link", L.N("Can't find my Wi-Fi"), "wifi", L.N("The network isn't in the list"), "q.join" },
            new[] { "tool:netcap", L.N("Downloads are slow"), "speed", L.N("Your plan vs this PC's link and disk"), "q.slow" },
            new[] { "tool:lag", L.N("My game lags"), "game", L.N("Your Wi-Fi, your line, or the game"), "q.traffic" },
            new[] { "case:buffer", L.N("Videos keep buffering"), "traffic", L.N("Speed now and what else is busy"), "q.slow" },
            new[] { "tool:wakeup", L.N("Slow after sleep or waking"), "time", L.N("How long it takes to get back online"), "q.hw" },
            new[] { "tool:mail", L.N("Email won't send"), "app", L.N("Can this PC reach your mail server?"), "q.reach" },
            new[] { "tool:inventory", L.N("A device on my network is missing"), "devices", L.N("Everything seen on this network"), "q.network" } };
        // design 2 (go all, 2 Dec): What's wrong? as one list. The checkups (several tools, one verdict) lead; the two step-by-step
        // checks no checkup covers (drops, VPN) join them; the one that fits the live problem comes first, ringed; the rarer
        // problems fold behind "+N more". Each item: { kind (ck / guide / go), id or target, Kit icon, title, line, accent }
        bool guideMore;
        static readonly Dictionary<string, string[]> CkLook = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "no-net", new[] { "wifioff", "q.break" } }, { "slow-net", new[] { "speed", "q.slow" } }, { "site", new[] { "dest", "q.reach" } }, { "calls", new[] { "phone", "q.join" } },
            { "game", new[] { "game", "q.traffic" } }, { "slow-pc", new[] { "cpu", "q.windows" } }, { "healthy", new[] { "shield", "q.windows" } }, { "after-update", new[] { "windows", "q.windows" } },
            { "before-call", new[] { "phone", "q.join" } }, { "all", new[] { "check", "home" } }
        };
        static string CapFirst(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s.Substring(1); }
        List<string[]> ProblemItems()
        {
            var l = new List<string[]>();
            foreach (var d in Checkups.All()) { string[] lk; if (!CkLook.TryGetValue(d.Id, out lk)) lk = new[] { "check", "home" }; l.Add(new[] { "ck", d.Id, lk[0], L.T(d.Title), CapFirst(L.T(d.Blurb)), lk[1] }); }
            int at = Math.Max(0, l.FindIndex(i => i[1] == "all"));
            foreach (var gid in new[] { "drops", "vpn" })
            {
                var f = Investigate.All.FirstOrDefault(z => z.Id == gid); string[] look; if (f == null || !GuideLook.TryGetValue(gid, out look)) continue;
                l.Insert(at++, new[] { "guide", gid, look[0], L.T(f.Title), L.T(look[2]), look[1] });
            }
            return l;
        }
        // the item that fits the live problem (the headline's flow; no network at all = No internet)
        string FitsNow()
        {
            var s = snap; if (s == null || s.Level < 1) return "";
            if (s.Offline) return "ck:no-net";
            switch (s.Flow) { case "pc": return "ck:slow-pc"; case "slow": return "ck:slow-net"; case "site": return guideBox != null && guideBox.Box.Text.Trim() != "" ? "ck:site" : "ck:no-net";   /* review r3: the site check needs a site typed - with an empty box the names check (No internet) fits */ case "calls": return "ck:calls"; case "drops": return "guide:drops"; default: return ""; }
        }
        float PaintProblemList(Graphics g, float x, float y, float w)
        {
            var items = ProblemItems(); string fit = FitsNow();
            int fi = items.FindIndex(i => i[0] + ":" + i[1] == fit); if (fi > 0) { var it = items[fi]; items.RemoveAt(fi); items.Insert(0, it); }
            if (guideMore) foreach (var p in MoreProblems) items.Add(new[] { "go", p[0], p[2], L.T(p[1]), L.T(p[3]), p[4] });   /* 2 Dec: translated here, so a language switch shows the new one */
            int cols = w > 760 * S ? 3 : 2; float cw = (w - 14 * S * (cols - 1)) / cols, chh = 76 * S;
            foreach (var it in items) chh = Math.Max(chh, Kit.TileHeight(g, cw, it[4], 76 * S, it[3], fit != "" && it[0] + ":" + it[1] == fit ? g.MeasureString(L.T("Fits now"), Draw.fTiny).Width + 26 * S : 0));   /* 2 Dec: one height for the grid - tall enough that no hint is cut */
            for (int i = 0; i < items.Count; i++)
            {
                int col = i % cols; if (L.IsRtl) col = cols - 1 - col;   /* review r3: Arabic reads the grid from the right - the first item is top right */
                var it = items[i]; var cr = new RectangleF(x + col * (cw + 14 * S), y + (i / cols) * (chh + 14 * S), cw, chh);
                bool hot = fit != "" && it[0] + ":" + it[1] == fit;
                string pl = L.T("Fits now"); var ps = g.MeasureString(pl, Draw.fTiny);
                Kit.Tile(g, cr, it[2], it[3], it[4], it[5], hot, -1, hot ? ps.Width + 26 * S : 0);   /* the title stops before the tag */
                if (hot)
                {
                    var pr = new RectangleF(cr.Right - ps.Width - 22 * S, cr.Y + 8 * S, ps.Width + 12 * S, 18 * S);
                    if (L.IsRtl) pr.X = cr.X + 10 * S;
                    Theme.Fill(g, pr, 9 * S, Kit.Soft(it[5])); using (var pb = new SolidBrush(Kit.Ink(it[5]))) g.DrawString(pl, Draw.fTiny, pb, pr.X + 6 * S, pr.Y + (pr.Height - ps.Height) / 2);
                }
                string kind = it[0], id = it[1];
                Action open = kind == "ck" ? (Action)delegate { StartCheckup(id); } : kind == "guide" ? (Action)delegate { StartGuide(id, false); } : delegate { FixGo(id); };
                Act(guideCanvas, cr, open, hot ? it[3] + ", " + pl : it[3]); if (kind == "guide") Hint(guideCanvas, cr, "guide." + id);
            }
            y += ((items.Count + cols - 1) / cols) * (chh + 14 * S);
            string ml = guideMore ? L.T("Fewer") : string.Format(L.T("+{0} more problems"), MoreProblems.Length); var ms = g.MeasureString(ml, Draw.fBodyB);
            var mr = new RectangleF(L.IsRtl ? x + w - ms.Width - 8 * S : x, y, ms.Width + 8 * S, 28 * S);
            using (var mb = new SolidBrush(Theme.BlueText)) using (var mf = new StringFormat { FormatFlags = L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0 }) g.DrawString(ml, Draw.fBodyB, mb, new RectangleF(mr.X, mr.Y + 4 * S, mr.Width + 4, 24 * S), mf);
            Act(guideCanvas, mr, delegate { guideMore = !guideMore; guideCanvas.Invalidate(); }, ml);
            return y + 40 * S;
        }
        void PaintGuide(Graphics g)
        {
            g.TranslateTransform(guideCanvas.AutoScrollPosition.X, guideCanvas.AutoScrollPosition.Y);
            float x = 24 * S, y = 8 * S, w = guideCanvas.ClientSize.Width - 48 * S;
            Begin(guideCanvas);
            if (ckShow) { PaintCheckupView(g, x, y, w); return; }   /* 1.1.8: a checkup's verdict (FullView.Checkups.cs) */
            var r = guideRun;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            {
                if (r == null)
                {
                    if (guideNote != "") { using (var gb = new SolidBrush(Theme.LvText(0))) g.DrawString(guideNote, Draw.fBodyB, gb, x, y); y += 30 * S; }
                    y = Kit.Header(g, x, y, w, "question", "What's wrong?", L.T("Pick what it feels like - I check it step by step."), "home");
                    y = PaintProblemList(g, x, y, w);   /* design 2 (go all, 2 Dec): one list - checkups and checks together, the one that fits the live problem first */
                }
                else
                {
                    var bk = Kit.Back(g, "All problems", x, y, "home", false);
                    Act(guideCanvas, bk, delegate { if (guideBusy) guideNote = L.T("A check is already running - its report opens here when it's done."); else { guideRun = null; guideCase = null; } guideCanvas.Invalidate(); });
                    y += bk.Height + 14 * S;
                    if ((guideBusy || reportBusy) && guideNote != "") { using (var gb = new SolidBrush(Theme.LvText(1))) g.DrawString(guideNote, Draw.fBodyB, gb, x, y); y += 30 * S; }   /* L-327: the "already running" note shows here too */
                    if (CaseShowing) y = PaintCaseHead(g, x, y, w);   /* a case: what, when, from where, how sure, the minutes around it (FullView.Case.cs) */
                    // 24 Nov (the approved result mockup): what was checked and when, in plain words - no capitals
                    g.DrawString(r.Title + (r.Input != "" && r.Id == "site" ? "  ·  " + r.Input : "") + "  ·  " + (r.Done ? L.T("checked at") + " " + r.Started.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : (r.Status != "" ? r.Status : L.T("checking..."))), Draw.fSmall, sub, x, y);
                    y += 26 * S;
                    // the finding
                    // 24 Nov (result mockup): on a wide window the answer and what was measured on the left, what to do in a column on the right
                    bool side = r.Done && w / S > 1150 && r.Next.Count > 0;   /* review L-8: the window's width, not scaled by zoom */ float sideW = side ? 360 * S : 0, top0 = y, fullW = w;
                    if (side) w -= sideW + 16 * S;
                    string fin = r.Done ? r.Finding : Voice.P("Looking...", "Running...");
                    // the answer on a white card in big ink type, a dot in its level beside it (no tinted wash, no label above it)
                    float fh = Draw.Measure(fin, Draw.fBig, (int)(w - 64 * S)).Height;
                    var frc = new RectangleF(x, y, w, fh + 40 * S); Kit.Box(g, frc, 14 * S);
                    Draw.LvDot(g, r.Done ? r.Lv : 3, x + 20 * S, y + 20 * S + Draw.fBig.GetHeight(g) / 2 - 5 * S, 10 * S, 10 * S);
                    using (var fb = new SolidBrush(r.Done ? Theme.Ink : Theme.Muted)) g.DrawString(fin, Draw.fBig, fb, new RectangleF(x + 40 * S, y + 20 * S, w - 64 * S, fh + 6));
                    y += frc.Height + 16 * S;
                    // observed
                    var obs = r.ObservedCopy();
                    if (obs.Count > 0)
                    {
                        g.DrawString(L.T("What I measured"), Draw.fHead, ink, x, y); y += 28 * S;
                        float nameW = Math.Min(280 * S, w * 0.34f), pillW = Cfg.Details ? 170 * S : 0;
                        float ox = x, ow = w; x += 16 * S; w -= 32 * S;   /* rows sit inside a raised card */
                        float oh = 12 * S;
                        foreach (var o in obs) oh += Math.Max(30 * S, Draw.Measure(o[3], Draw.fBody, (int)(w - nameW - pillW - 30 * S)).Height + 12 * S);
                        Kit.Box(g, new RectangleF(ox, y, ow, oh + 6 * S)); y += 9 * S;
                        int oi = 0;
                        foreach (var o in obs)
                        {
                            int lv; int.TryParse(o[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv);
                            float vh = Draw.Measure(o[3], Draw.fBody, (int)(w - nameW - pillW - 30 * S)).Height, rh = Math.Max(30 * S, vh + 12 * S);
                            Draw.LvDot(g, lv, x, y + 9 * S, 10 * S, 10 * S);
                            g.DrawString(o[2], Draw.fBodyB, ink, new RectangleF(x + 20 * S, y + 5 * S, nameW - 24 * S, rh));
                            using (var vb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Sub)) g.DrawString(o[3], Draw.fBody, vb, new RectangleF(x + nameW, y + 5 * S, w - nameW - pillW - 10 * S, vh + 4));
                            DateTime at; DateTime? atN = DateTime.TryParse(o[4], CultureInfo.CurrentCulture, DateTimeStyles.None, out at) ? at : (DateTime?)null;
                            float px = x + w - pillW + 4 * S; Evidence.Pill(g, o[0], px, y + 6 * S, atN);
                            if (pillW > 0) Hint(guideCanvas, new RectangleF(px, y, pillW, rh), Evidence.Key(o[0]));
                            y += rh; if (++oi < obs.Count) g.DrawLine(line, x, y, x + w, y);
                        }
                        x = ox; w = ow; y += 24 * S;
                    }
                    if (r.Done)
                    {
                        Func<string, System.Collections.Generic.List<string>, float> list = delegate(string head, System.Collections.Generic.List<string> items)
                        {
                            if (items.Count == 0) return y;
                            // a card per list (24 Nov mockup): numbered steps for what to do, plain dots for what couldn't be told
                            bool steps = head == "WHAT TO TRY NEXT"; float ch0 = 16 * S + 30 * S;
                            foreach (var it in items) ch0 += Math.Max(26 * S, Draw.Measure(it, Draw.fBody, (int)(w - 76 * S)).Height + 10 * S);
                            Kit.Box(g, new RectangleF(x, y, w, ch0), 14 * S); float lx0 = x + 20 * S; y += 16 * S;
                            g.DrawString(L.T(steps ? L.T("What to do") : "What I couldn't tell"), Draw.fHead, ink, lx0, y); y += 30 * S; int k = 0;
                            foreach (var it in items)
                            {
                                k++; float ih = Draw.Measure(it, Draw.fBody, (int)(w - 76 * S)).Height;
                                if (steps) { var nr = new RectangleF(lx0, y, 22 * S, 22 * S); Theme.Fill(g, nr, 11 * S, Theme.Soft); string ns = k.ToString(CultureInfo.CurrentCulture); var nsz = g.MeasureString(ns, Draw.fSmall); g.DrawString(ns, Draw.fSmall, sub, nr.X + (nr.Width - nsz.Width) / 2, nr.Y + (nr.Height - nsz.Height) / 2); }
                                else Draw.LvDot(g, 3, lx0 + 7 * S, y + 7 * S, 8 * S, 8 * S);
                                g.DrawString(it, Draw.fBody, ink, new RectangleF(lx0 + 34 * S, y + 1 * S, w - 76 * S, ih + 4)); y += Math.Max(26 * S, ih + 10 * S);
                            }
                            y += 14 * S;
                            return y + 10 * S;
                        };
                        float leftEnd = y, lx0s = x;
                        if (side) { leftEnd = y; x = x + w + 16 * S; w = sideW; y = top0; }
                        y = list("WHAT TO TRY NEXT", r.Next);
                        if (!side) y = list("NOT ESTABLISHED", r.NotEst);
                        if (r.GoTab != "")
                        {
                            var ls = g.MeasureString(r.GoLabel + "  ›", Draw.fBodyB); var br = new RectangleF(x, y, side ? w : ls.Width + 28 * S, 38 * S);
                            Theme.Fill(g, br, 10 * S, Theme.Blue);
                            using (var wb = new SolidBrush(Theme.OnBlue)) g.DrawString(r.GoLabel + "  ›", Draw.fBodyB, wb, x + 14 * S, y + (34 * S - ls.Height) / 2);
                            string go = r.GoTab; Act(guideCanvas, br, delegate { if (go.StartsWith("guide:", StringComparison.Ordinal)) StartGuide(go.Substring(6), false); else FixGo(go); });
                            y += 50 * S;
                        }
                        if (side) { float rightEnd = y; x = lx0s; w = fullW - sideW - 16 * S; y = leftEnd; y = list("NOT ESTABLISHED", r.NotEst); y = Math.Max(y, rightEnd); w = fullW; }
                        // for everyone: did it help, try again, or hand it to someone who can help
                        float lx = x; var r2 = r;
                        using (var lb = new SolidBrush(Theme.Dark ? Theme.Ink : Theme.BlueDark))
                            foreach (var a in (CaseShowing ? new[] { (DateTime.Now - reportAt).TotalSeconds < 6 ? "Report saved - show it" : "Make a report (PDF)", "Learn why" } : Array.Empty<string>()).Concat(new[] { "It's fixed", "Still broken - check again", "Open as script" })   /* review 1.1.6 U1 #1: English keys, translated when drawn */.Concat(r.Id == "pc" ? Array.Empty<string>() : new[] { "Open in Network Lab" }).Concat(new[] { (DateTime.Now - guideCopied).TotalSeconds < 3 ? "Copied" : L.T("Copy for someone who can help") }))
                            {
                                var asz = g.MeasureString(L.T(a), Draw.fBodyB); var ar = new RectangleF(lx, y, asz.Width + 28 * S, 34 * S);
                                if (ar.Right > x + w && lx > x) { lx = x; y += 44 * S; ar = new RectangleF(lx, y, ar.Width, ar.Height); }
                                Kit.Btn(g, ar, false); if (a == "It's fixed") Theme.Fill(g, ar, Kit.RBtn * S, Theme.BlueSoft);
                                g.DrawString(L.T(a), Draw.fBodyB, lb, lx + 14 * S, y + (34 * S - asz.Height) / 2);
                                if (a.StartsWith("Make a report", StringComparison.Ordinal) || a.StartsWith("Report saved", StringComparison.Ordinal)) { var cc = guideCase; Act(guideCanvas, ar, delegate
                                {
                                    if (a.StartsWith("Report saved", StringComparison.Ordinal) && reportFile != "") { RowAction("show:" + reportFile); return; }
                                    if (reportBusy) return;
                                    // bug-hunt L-328: printed to PDF on a thread of its own (printing wants STA) - the window never waits on it
                                    reportBusy = true; Cursor = Cursors.AppStarting; guideNote = L.T("Making the report..."); int gen = ++reportGen;
                                    var th = new System.Threading.Thread(() =>
                                    {
                                        string made = ""; try { made = MakeReport(cc); } catch (Exception re) { if (re is OutOfMemoryException) throw; Program.Log("report: " + re); }
                                        try { BeginInvoke((Action)delegate { if (gen != reportGen) { Program.Log("report: a late report arrived after a newer one started - left alone"); return; }   /* 19 Dec (T73-1) */ reportBusy = false; Cursor = Cursors.Default; reportFile = made; reportAt = DateTime.Now; guideNote = ""; if (reportFile != "") RowAction("show:" + reportFile); guideCanvas.Invalidate(); }); } catch (InvalidOperationException) { reportBusy = false; }
                                    }) { IsBackground = true, Name = "report" };
                                    th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); guideCanvas.Invalidate(); ReportWatch(th, gen);
                                }); }
                                else if (a == "Learn why") { string tp = guideCase.Topic; Act(guideCanvas, ar, delegate { GoTopic(tp); }); }
                                else if (a == "It's fixed") Act(guideCanvas, ar, delegate { guideNote = L.T("Good. AdeeboMeter keeps watching - if it comes back, it'll tell you."); guideRun = null; guideCanvas.Invalidate(); });
                                else if (a.StartsWith("Still", StringComparison.Ordinal)) Act(guideCanvas, ar, delegate { if (!guideBusy) StartGuide(r2.Id, false); });
                                else if (a == "Open as script") Act(guideCanvas, ar, delegate { ShellPrefill(GuideScript(r2)); });   /* Monitor -> Shell (FullView.Linked.cs) */
                                else if (a == "Open in Network Lab") Act(guideCanvas, ar, delegate { OpenLab(null, false, GuideLabView(r2.Id), false); });   /* Monitor -> Lab */
                                else Act(guideCanvas, ar, delegate { try { string ssid; lock (M.L) ssid = M.Ssid; Clipboard.SetText(GameSession.Redact(GuideText(r2), ssid)); guideCopied = DateTime.Now; } catch (Exception ce) { CopyFailed(ce); } guideCanvas.Invalidate(); });
                                lx += ar.Width + 10 * S;
                            }
                        y += 48 * S;
                    }
                }
            }
            var need = new Size(0, (int)(y + 20 * S));
            SetNeed(guideCanvas, need);
        }
        // hang hunt 13 Dec: a stuck print spooler kept "Making the report..." and a dead button for ever - after 90 s the button
        // works again (the late report still opens if it ever arrives)
        void ReportWatch(System.Threading.Thread th, int gen)
        {
            var wt = new Timer { Interval = 90000 };
            wt.Tick += delegate { wt.Stop(); wt.Dispose(); if (IsDisposed || !reportBusy || !th.IsAlive || gen != reportGen) return; Program.Log("report: still printing after 90 s - the button is free again"); reportBusy = false; Cursor = Cursors.Default; guideNote = ""; if (guideCanvas != null) guideCanvas.Invalidate(); };
            wt.Start();
        }
    }
}
