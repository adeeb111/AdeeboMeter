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
    // Overview: the start page. The verdict, the four numbers that matter, what needs attention, today in one line,
    // a way into Investigate, and a map of where everything else lives. Painted from what's already measured.
    sealed partial class FullView
    {
        Panel overviewPage; DB overviewCanvas; string ovKey = "";
        Toolkit.Run speedRun = new Toolkit.Run(); string speedErr = "", speedNote = "";
        // the speed test runs only when this button is pressed - one at a time, on its own thread
        void StartSpeed()
        {
            if (SpeedTest.Busy) return;
            speedRun = new Toolkit.Run { Status = "Starting..." }; speedErr = ""; speedNote = ""; var run = speedRun;
            var srv = SpeedTest.Pick(Cfg.SpeedServer) ?? SpeedTest.Pick("auto");
            new System.Threading.Thread(() => { var res = SpeedTest.Measure(run, srv); speedErr = res.Error; run.Status = ""; }) { IsBackground = true, Name = "speed test" }.Start();
            overviewCanvas.Invalidate();
        }
        void FindClosestSpeed()
        {
            if (SpeedTest.Busy || speedFinding) return;
            if (Policy.NoSpeed) { speedErr = L.T("Speed tests are turned off by your IT team."); overviewCanvas.Invalidate(); return; }   /* the policy covers this too: it pings every server */
            speedFinding = true; speedErr = ""; speedNote = ""; overviewCanvas.Invalidate();
            new System.Threading.Thread(() =>
            {
                string best = null; double bestMs = double.MaxValue;
                var svs = SpeedTest.All();   /* 19 Dec (H3-17): every server's name at once, 4 s for all */
                var look = svs.Select(sv0 => System.Threading.Tasks.Task.Factory.StartNew(() => { try { return Resolve.Addresses(sv0.Host, 3000).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork); } catch (Exception e) { if (e is OutOfMemoryException) throw; return null; } })).ToArray();
                try { System.Threading.Tasks.Task.WaitAll(look, 4000); } catch (AggregateException) { }
                int si = 0;
                foreach (var sv in svs)
                {
                    var lk = look[si++];
                    try
                    {
                        var ip = lk.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? lk.Result : null; if (ip == null || !SpeedTest.Reachable(ip)) continue;   /* never into this PC or the LAN */
                        var r = Icmp.Echo(ip, 32, 64, false, 800, false); double ms = r.Status == Icmp.Ok && r.Rtt >= 0 ? r.Rtt : GamePing.TcpMs(ip, 443, 800);
                        if (!double.IsNaN(ms) && ms < bestMs) { bestMs = ms; best = sv.Id; }
                    }
                    catch (System.Net.Sockets.SocketException) { } catch (ArgumentException) { }
                }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        speedFinding = false;
                        if (best != null) { Cfg.SpeedServer = best == "cloudflare" ? "auto" : best; Cfg.Save(); var bs = SpeedTest.Pick(best); speedNote = L.T("Closest:") + " " + (best == "cloudflare" ? "Cloudflare" : bs != null ? bs.Label : best) + " (" + Math.Round(bestMs).ToString(CultureInfo.CurrentCulture) + " ms) - " + L.T("picked. Press Test my speed."); } else speedErr = L.T("no server answered - is the internet down?");
                        overviewCanvas.Invalidate();
                    });
                }
                catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "closest speed server" }.Start();
        }
        volatile bool speedFinding;
        // repaint only when something on the page would look different (not every second)
        string ovFast = "";
        void OverviewTick()
        {
            var s = snap; Func<double, string> r = v => double.IsNaN(v) ? "-" : Math.Round(v).ToString(CultureInfo.InvariantCulture); double c10 = M.Cpu.Avg(10);
            int sig; lock (M.L) sig = M.WifiSignal;
            // what moves every second (the four numbers, the path) redraws only its own spots; anything else redraws the page
            string lsp; lock (M.L) lsp = M.LinkSpeed; string fast = r(M.GwPing.Avg(6)) + "|" + r(M.NetPing.Avg(6)) + "|" + r(M.NamesMs(6)) + "|" + sig + "|" + lsp + "|" + r(s.Cpu / 10) + "|" + (CpuWindow(s.Cpu, c10) == "" ? "" : "~" + r(c10 / 10));   /* QA-006: the 10 s average shows when the two disagree */
            string k = NightNow.Ver + "|" + Away.Ver + "|" + s.Headline + "|" + s.Level + "|" + weather + "|" + (DateTime.Now.Minute / 10) + "|" + M.Events.Recent(1).Select(e => e.T.Ticks).FirstOrDefault() + "|" + Cfg.Details + "|" + OvTrouble() + "|" + OvNote() + "|" + speedRun.Status + "|" + speedFinding + "|" + Cfg.SpeedServer + "|" + (SpeedTest.Last != null ? SpeedTest.Last.T.Ticks : 0);
            if (k != ovKey) { ovKey = k; ovFast = fast; overviewCanvas.Invalidate(); }
            else if (fast != ovFast) { ovFast = fast; if (!RedrawSpots(overviewCanvas, "ov.now")) overviewCanvas.Invalidate(); }
            HomeTilesTick(); HomeRun();
        }

        Panel BuildOverviewPage()
        {
            overviewPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            overviewCanvas = new DB { Name = "overviewCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            overviewCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintOverview(e.Graphics); }; Wire(overviewCanvas);
            overviewCanvas.MouseMove += delegate(object s, MouseEventArgs e) { SymMouse(e.Location); }; overviewCanvas.MouseLeave += delegate { SymMouse(new Point(-9999, -9999)); };
            overviewPage.Controls.Add(overviewCanvas);
            return overviewPage;
        }

        void GoGuide(string id) { tab = "guide"; ShowTab(); if (id != null) StartGuide(id, false); }
        // the symptoms people notice: { where it goes, what they see, a few words more }
        static readonly string[][] Symptoms = {
            new[] { "guide:whats", L.N("No internet"), L.N("Nothing opens") },
            new[] { "case:slow", L.N("Internet is slow"), L.N("Pages take ages") },
            new[] { "case:drops", L.N("Stops and starts"), L.N("Works, then doesn't") },
            new[] { "case:buffer", L.N("Videos buffer"), L.N("They stop and spin") },
            new[] { "link", L.N("Can't find my Wi-Fi"), L.N("Not in the list") },
            new[] { "case:site", L.N("One website is broken"), L.N("Everything else works") },
            new[] { "case:calls", L.N("Calls are choppy"), L.N("Teams, Zoom, WhatsApp") },
            new[] { "case:game", L.N("My game lags"), L.N("Ping jumps") },
            new[] { "case:pc", L.N("My PC is slow"), L.N("Everything takes long") },
            new[] { "tool:tidy", L.N("Out of space"), L.N("The drive is full") },
            new[] { "guide:pc", L.N("Loud or hot"), L.N("Something works hard") },
            new[] { "changes", L.N("Fine yesterday"), L.N("What changed?") } };
        // words people type -> { where to go, "sounds like ...", what I'll check }. Offline: common words, not sentences.
        // Whole words only ("work" never matches "working"); a word of 6+ letters also matches what starts with it
        // ("disconnect" -> "disconnecting"). What's wrong (a symptom) beats where it happens ("at work", "work laptop"): the
        // symptom rules come first, the place rule (VPN / work) and the catch-all "nothing works" after them.
        static readonly string[][] FixWords = {
            // Rosa 4: the plain questions - what to tell the provider, who to call, whose fault it is
            new[] { "tell the phone company|tell my provider|tell my isp|proof for|complain|complaint|prove it", "tool:ispreport", "you want numbers to show your provider", "the path to the internet for 2 minutes, then a report you can send" },
            new[] { "who do i call|who should i call|who to call|who do i phone|who do i ring|should i call|call someone|call somebody|do i need a technician|phone company|cable company|telephone company|my provider|the provider|my isp|is it me |is it us |my fault |whose fault|who is to blame|who's to blame|did i break|my box |the box |little box |blinking|red light|lights on|internet is broken|internet broken|internet is gone|no signal at all", "guide:whats", "you want to know if it's this PC, the router or your provider", "every layer, from this PC to the internet" },
            new[] { "spying|spies on me|spied|spy on me|spyware|stalkerware|keylogger|watching me|watch me|tracking me|being tracked|being watched|hacked|hacker|read my messages|reading my messages", "secview", "someone may be watching this PC", "the camera, the microphone, remote access and what changed on this PC - on this PC only, and it can't prove that nobody is" },
            new[] { "vpn slow|slow vpn|vpn is slow|vpn lag|vpn lags|tunnel", "tool:vpn", "the VPN may be the slow part", "how much of the delay is the VPN tunnel, and whether everything goes through it" },
            new[] { "vpn disconnect|vpn drops|vpn dropping|vpn keeps d|vpn keeps cutting|vpn cuts|vpn goes off", "guide:vpn", "your VPN keeps disconnecting", "overlapping networks, proxy, the VPN and the port" },
            new[] { "vpn|globalprotect|anyconnect|zscaler|netskope|forticlient", "guide:vpn", "it works at home but not on VPN or at work", "overlapping networks, proxy, the VPN and the port" },
            new[] { "game|games|gaming|fortnite|valorant|steam|xbox|playstation", "gamer", "your game is lagging", "the game's servers, your Wi-Fi and your provider - in Gaming" },
            /* 26 Dec: a call is a call before it is a video or a lag ("my video call freezes", "my Teams call is lagging") */
            new[] { "call|calls|zoom|teams|meet|meeting|meetings|whatsapp|skype", "guide:calls", "calls are choppy", "jitter, loss, your upload and the VPN" },
            new[] { "buffer|buffering|youtube|netflix|stream|streaming|video|twitch|disney|prime", "guide:slow", "videos keep buffering", "your speed, your Wi-Fi and whether something else is using the internet" },
            new[] { "robot|robotic|choppy|voice|echo", "guide:calls", "calls are choppy", "jitter, loss, your upload and the VPN" },
            new[] { "disconnect|drop|drops|dropping|doing it again|comes and goes|goes out|going out|went out again|keeps going|cuts out|on and off|stops and starts|unstable", "guide:drops", "the connection keeps dropping", "today's drops, roams and what the signal was doing" },
            new[] { "pc lag|pc is lag|computer lag|computer is lag|laptop lag|laptop is lag|slow pc|computer slow|laptop slow|pc is slow|computer is slow|laptop is slow|freeze|freezes|frozen|hang|hangs|hot|fan|noisy|crash|crashes|not responding|nothing happens", "guide:pc", "the PC itself is slow", "processor, memory, disk, heat and frozen apps" },
            new[] { "storage|disk full|space|full|gigabytes", "tool:tidy", "you're running out of storage", "temp files, the Recycle Bin and what takes the space" },
            new[] { "website|websites|site|sites|page|pages|link|url|won't open|wont open|can't open|cant open|can't get to|cant get to|email|outlook|mail|error", "guide:site", "a website or app won't open", "each step on the way to the site" },
            new[] { "lag|lags|lagging|laggy|slow|slowly|loading|takes ages|speed|high ping|ping is high|latency", "guide:slow", "the internet is slow", "where the delay starts: your PC, Wi-Fi, router, provider or DNS" },
            // bug-hunt ML-85: the words people type about the link itself
            new[] { "dns|nameserver|name server|resolve|resolving", "guide:site", "website addresses can't be found (DNS)", "the DNS servers, how fast they answer and whether a site's name resolves" },
            new[] { "work laptop|office network|company network|at work|at the office", "guide:vpn", "it works at home but not on VPN or at work", "overlapping networks, proxy, the VPN and the port" },
            new[] { "no internet|offline|nothing works|nothing opens|nothing loads|not connected|can't connect|cannot connect|won't connect|doesn't work|does not work|not working|isn't working|stopped working|hotspot|printer", "guide:whats", "there's no internet", "every layer, from this PC to the internet" },
            new[] { "yesterday|suddenly|since|changed|update", "changes", "something changed", "what changed on this PC and network since then" },
            // last: only when nothing more specific was said ("Wi-Fi works but nothing loads" is a no-internet problem, not the link)
            new[] { "wifi|wi fi|wireless|signal|router|modem|ethernet|cable|lan|network card|adapter", "link", "it's the link to your router", "your Wi-Fi or cable: signal, speed, channel and the neighbours" } };
        // 26 Dec: "my game won't open" went to the game servers' delay. An app or a game that won't start: what crashed on this PC
        static readonly string[] AppRule = { "", "tool:crash", L.N("an app or game won't open"), L.N("which apps crashed or froze in the last 7 days") };
        internal static bool AppWont(string q)
        {
            string t = " " + (q ?? "").ToLowerInvariant().Replace("\u2019", "'") + " "; const System.Text.RegularExpressions.RegexOptions o = System.Text.RegularExpressions.RegexOptions.CultureInvariant;
            return System.Text.RegularExpressions.Regex.IsMatch(t, @"\b(won't|wont|doesn't|doesnt|does not|can't|cant|cannot|will not|not) (even )?(open|opening|start|starting|launch|launching)\b", o)
                && System.Text.RegularExpressions.Regex.IsMatch(t, @"\b(game|games|steam|fortnite|valorant|minecraft|roblox|xbox|launcher|app|apps|program|programs|software)\b", o);
        }
        // the first rule whose word appears wins (most specific rules first); nothing found -> suggest checking everything
        internal static string[] FixMatch(string text)
        {
            if (AppWont(text)) return AppRule;
            // words separated by single spaces, punctuation gone (the apostrophe stays: "won't")
            var sb = new System.Text.StringBuilder(" ");
            foreach (char c in (text ?? "").ToLowerInvariant().Replace("\u2019", "'")) sb.Append(char.IsLetterOrDigit(c) || c == '\'' ? c : ' ');
            string t = System.Text.RegularExpressions.Regex.Replace(sb.Append(' ').ToString(), " {2,}", " ");
            /* 22 Dec (R119 Mika): "DROP TABLE users; never gonna give you up" isn't a connection that drops - in a longer line the bare word needs a line, a Wi-Fi or a call beside it */
            bool drops = !System.Text.RegularExpressions.Regex.IsMatch(t, " drop (table|database|schema|index|column|shipping|down) ") && (t.Trim().Split(' ').Length <= 3 || System.Text.RegularExpressions.Regex.IsMatch(t, " (internet|net|network|wifi|wi|wireless|connection|connected|signal|line|it|keeps|keep|always|call|calls|game|games|online|vpn|router|modem|pc|laptop|phone|stream|tv) "));
            foreach (var r in FixWords)
                foreach (var wd in r[0].Split('|'))
                    if (!drops && r[1] == "guide:drops" && wd.IndexOf(' ') < 0) continue; else
                    if (t.Contains(" " + wd + " ") || (wd.Length >= 6 && t.Contains(" " + wd))) return r;
            return null;
        }
        // ---------- 2.0: the two buttons under the plate, and what is folded away
        internal bool TestHomeReopens() { tab = "overview"; homeWrong = true; ShowPage("care"); ShowPage("overview"); return !homeWrong; }   /* self-test (26 Dec) */
        bool homeWrong;   /* the problem tiles are open (this window only: Home always starts with its answer) */
        void HomeButton(Graphics g, RectangleF r, string text, string icon, bool dark, int arrow, Action go)
        {
            bool hc = Theme.HighContrast, rtl = L.IsRtl; Color bg = dark ? (Theme.Dark ? Theme.BlueSoft : Theme.Ink) : Theme.Card, ink = dark ? (Theme.Dark ? Theme.Ink : Theme.Card) : Theme.BlueText; if (hc) { bg = Theme.Card; ink = Theme.Ink; }
            Theme.Fill(g, r, Kit.CardRad, bg); Areas.Tint(g, r, Kit.CardRad, dark ? Color.White : Theme.Ink); if (hc) Theme.Stroke(g, r, Kit.CardRad, Theme.Line, 1);
            var f = dark ? Draw.fHead : Draw.fBtn; float ic = icon == "" ? 0 : 30 * S, ar = arrow == 0 ? 0 : 26 * S, tw = Math.Min(g.MeasureString(text, f).Width + 2, r.Width - ic - ar - 20 * S), x0 = r.X + (r.Width - ic - tw - ar) / 2; Func<float, float, float> at = (off, wd) => rtl ? 2 * r.X + r.Width - (x0 + off) - wd : x0 + off;
            if (icon != "") Glyphs.Draw(g, icon, new RectangleF(at(0, 22 * S), r.Y + (r.Height - 22 * S) / 2, 22 * S, 22 * S), ink);
            using (var b = new SolidBrush(ink)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter }) Draw.Str(g, text, f, b, new RectangleF(at(ic, tw), r.Y + (r.Height - f.GetHeight(g)) / 2, tw, f.GetHeight(g) + 2), nf);
            if (arrow != 0) Chevron(g, new PointF(at(ic + tw + 8 * S, 12 * S) + 6 * S, r.Y + r.Height / 2), arrow > 0, ink);
            ActNamed(overviewCanvas, r, go, text);
        }
        // what needs you is never folded away: a slowdown that began with a Windows update, a watched host that is down, a certificate
        // about to end. Nothing to say: nothing drawn
        float PaintHomeAlerts(Graphics g, float x, float y, float w)
        {
            string ub = UpdateBreak.Strong;
            if (ub != "")
            {
                var ur = new RectangleF(x, y, w, 34 * S); Theme.Fill(g, ur, 10 * S, Theme.LvSoft(1));
                using (var tb = new SolidBrush(Theme.LvText(1))) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) Draw.Str(g, ub + "  ›", Draw.fBodyB, tb, new RectangleF(x + 14 * S, y + 8 * S, w - 28 * S, 20 * S), nw);
                ActNamed(overviewCanvas, ur, delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); OpenTool("winupdate"); }, ub); y += 44 * S;
            }
            int watching; return PaintWatch(g, x, y, w, out watching);
        }
        float PaintHomeAsk(Graphics g, float x, float y, float w)
        {
            string a = L.T(homeWrong ? "What do you see?" : "Something feels wrong?"), b = L.T("Full checkup"); float h = 52 * S, gap = 12 * S, bw = Math.Max(170 * S, g.MeasureString(b, Draw.fBtn).Width + 48 * S);
            var ra = new RectangleF(x, y, w - bw - gap, h); var rb = new RectangleF(ra.Right + gap, y, bw, h); if (L.IsRtl) { ra.X = x + bw + gap; rb.X = x; }
            HomeButton(g, ra, a, "warn", true, homeWrong ? 1 : -1, delegate { homeWrong = !homeWrong; symHover = -1; Array.Clear(symHot, 0, symHot.Length); overviewCanvas.Invalidate(); });
            HomeButton(g, rb, b, "", false, 0, delegate { StartCheckup(); });
            return y + h + 14 * S;
        }
        // live numbers, the speed test, the week, today, the outlook and the other doors: closed until asked for, and then as it was left
        float PaintMoreToggle(Graphics g, float x, float y, float w)
        {
            string t = L.T(Cfg.HomeMore ? "Fewer details" : "More details"); float tw = g.MeasureString(t, Draw.fBtn).Width, bw = tw + 38 * S, h = 34 * S; bool rtl = L.IsRtl; var r = new RectangleF(rtl ? x + w - bw : x, y, bw, h); Areas.Tint(g, r, Kit.RBtn * S, Theme.Blue);
            using (var b = new SolidBrush(Theme.BlueText)) Draw.Str(g, t, Draw.fBtn, b, rtl ? r.Right - 6 * S - tw : r.X + 6 * S, y + (h - Draw.fBtn.GetHeight(g)) / 2);
            Chevron(g, new PointF(rtl ? r.X + 16 * S : r.Right - 16 * S, y + h / 2), Cfg.HomeMore, Theme.BlueText);
            ActNamed(overviewCanvas, r, delegate { Cfg.HomeMore = !Cfg.HomeMore; Cfg.Save(); overviewCanvas.Invalidate(); }, t);
            return y + h + 10 * S;
        }
        // does a stop need its second line (what the trouble means), and does the plate need its note (a check that is off, a VPN, no link)?
        bool OvTrouble() { var p = snap.Path; if (M.DnsFailedLast) return true; for (int i = 0; i < p.Length; i++) if (p[i] == 1 || p[i] == 2) return true; double d = M.NamesMs(6); return d > 300; }
        bool OvNote() { lock (M.L) return Cfg.GwSec == 0 || Cfg.NetSec == 0 || M.VpnUp; }
        void FixGo(string go)
        {
            if (go.StartsWith("case:", StringComparison.Ordinal)) { OpenCase(go.Substring(5), "home", "", null, null); return; }
            if (go == "checkup") { StartCheckup(); return; }
            if (go.StartsWith("ck:", StringComparison.Ordinal)) { tab = "guide"; ShowTab(); SyncNav(); StartCheckup(go.Substring(3)); return; }   /* 2 Dec: one checkup (Home's PC line, the section cards) */
            if (go.StartsWith("guide:", StringComparison.Ordinal)) GoGuide(go.Substring(6));
            else if (go == "gamer" || go == "link" || go == "changes") { tab = go; ShowTab(); }
            else if (go.StartsWith("tool:", StringComparison.Ordinal) || go.StartsWith("run:", StringComparison.Ordinal))
            {
                // 28 Nov: "tool:mtr|1.1.1.1" opens it with the boxes filled; "run:" also starts it (a button that says Check runs the check)
                if (tbBusy) { tab = "toolbox"; ShowTab(); SyncNav(); return; }   /* 20 Dec: a tool is running - it stays, its boxes aren't written over */
                var p = go.Substring(go.IndexOf(':') + 1).Split('|'); tab = "toolbox"; ShowTab(); EnsureToolbox(); OpenTool(p[0]);
                for (int i = 1; i < p.Length && i - 1 < tbBoxes.Count; i++) if (tbBoxes[i - 1] != null) tbBoxes[i - 1].Box.Text = p[i];
                if (go.StartsWith("run:", StringComparison.Ordinal) && !tbBusy) StartTool();
            }
            else if (go != "") { tab = go; ShowTab(); SyncNav(); }   /* any page by its id (doctor, health, dest...) */
        }

        SectionSay.Say HomePcSay()
        {
            double up = 0; try { up = Native.GetTickCount64() / 86400000.0; } catch (EntryPointNotFoundException) { }
            return SectionSay.HomePc(id => ToolMemory.Latest(id, 7 * 1440), up);
        }
        // 14 Dec: a drive nearly full, or filling within 3 months by the weekly checks - one quiet line, only then. Worked out
        // off the window's thread every 10 minutes (the drives and the history files are read there)
        string homeDisk = "", homeDiskLang = ""; float homeDiskFrac; DateTime homeDiskAt = DateTime.MinValue; volatile bool homeDiskBusy;
        // 19 Dec PC review: a slowly growing drive said "full in about 230 months" - beyond five years (My storage's own 260
        // weeks) it's no forecast, just the fill
        internal static string HomeDiskForecast(double weeks)
        {
            if (double.IsNaN(weeks) || weeks < 0 || weeks > 260) return "";
            return weeks < 8 ? string.Format(L.T("full in about {0} weeks"), Math.Max(1, (int)Math.Round(weeks)).ToString(CultureInfo.CurrentCulture)) : string.Format(L.T("full in about {0} months"), ((int)Math.Round(weeks / 4.35)).ToString(CultureInfo.CurrentCulture));
        }
        // 19 Dec PC review: "All quiet. Nothing to fix - go get coffee." sat right above a red "This PC · Storage · needs attention"
        // line and a 93% full drive - the verdict is the connection's, so with the PC's line amber or red it doesn't say "nothing to fix"
        internal static string HomeHead(string head, int level, int pcLv, bool diskLine)
        {
            if (level != 0 || !(pcLv == 1 || pcLv == 2 || diskLine)) return head;
            if (head != Voice.P("All quiet. Nothing to fix - go get coffee.", "All quiet.")) return head;
            return Voice.P("The connection's quiet - but your PC has something for you below.", "The connection is fine. Your PC has something worth a look below.");
        }
        // the header's line when PC Care's chip beside it says "worth a look" (QA-004): about the connection only, and no "everything's
        // solid" from the buddy. null = nothing to put right
        internal static string HeaderScoped(string headline, int level, bool waiting, int pcLive, int care)
        {
            if (level != 0 || waiting || pcLive != 0 || (care != 1 && care != 2)) return null;
            return headline == Voice.P("All quiet. Nothing to fix - go get coffee.", "All quiet.") ? L.T("The connection is fine. Your PC is worth a look.") : headline;
        }
        int homeDiskLv = 1;   /* a full drive is red here as on My storage */
        float PaintHomeDisk(Graphics g, float x, float y, float w)
        {
            if (!homeDiskBusy && ((DateTime.UtcNow - homeDiskAt).TotalMinutes > 10 || homeDiskLang != L.Code))   /* Rosa 8: another language writes the line again */
            {
                homeDiskLang = L.Code; homeDiskBusy = true; homeDiskAt = DateTime.UtcNow;
                Task.Factory.StartNew(() =>
                {
                    string t = ""; float f = 0; int hl = 1;
                    try
                    {
                        int top = -1; foreach (var d in Storage.Drives())   /* the one in most need, then the fullest - not the first letter */
                        {
                            if (Storage.CloudDrive(d)) continue;
                            long tot = d.TotalSize, free = d.TotalFreeSpace; if (tot <= 0) continue;
                            double used = (tot - free) / (double)tot; var fill = DriveCheck.FillsUp(DriveCheck.HistoryOf(d.Name));
                            if (used <= 1 - Limits.DriveAmber && (fill == null || fill.Weeks > 13)) continue;
                            int need = Limits.Drive(free, tot); if (need < top || need == top && used <= f) continue; top = need;
                            string fc = fill != null ? HomeDiskForecast(fill.Weeks) : "";
                            t = string.Format(L.T("{0} {1}% full"), d.Name.TrimEnd('\\'), ((int)Math.Round(used * 100)).ToString(CultureInfo.CurrentCulture)) + (fc != "" ? " · " + fc : "");
                            f = (float)used; hl = Math.Max(1, need);
                        }
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("home disk: " + e.Message); }
                    try { BeginInvoke((Action)delegate { homeDiskBusy = false; bool changed = t != homeDisk; homeDisk = t; homeDiskFrac = f; if (homeDiskLv != hl) { homeDiskLv = hl; changed = true; } if (changed && tab == "overview") overviewCanvas.Invalidate(); }); } catch (InvalidOperationException) { homeDiskBusy = false; }
                });
            }
            if (homeDisk == "" || !Cfg.Off("pc") && HeadPc(true).Line.StartsWith(L.T("Storage") + ":", StringComparison.Ordinal)) return y;   /* 26 Dec: My PC's row above already says it */
            var r = new RectangleF(x, y - 8 * S, w, 34 * S);
            Theme.Fill(g, r, 10 * S, Theme.Card);
            Draw.LvDot(g, homeDiskLv, r.X + 14 * S, r.Y + 11 * S, 11 * S, 11 * S);
            float bw = Math.Min(160 * S, w * 0.22f);
            using (var tb = new SolidBrush(Theme.Ink)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                Draw.Str(g, homeDisk + "  ›", Draw.fBody, tb, new RectangleF(r.X + 34 * S, r.Y + (r.Height - 20 * S) / 2, r.Width - 54 * S - bw - 12 * S, 22 * S), nw);
            var bar = new RectangleF(r.Right - 20 * S - bw, r.Y + 15 * S, bw, 5 * S); Theme.Fill(g, bar, 2.5f * S, Theme.Track);
            Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * homeDiskFrac), bar.Height), 2.5f * S, Theme.Lv(homeDiskLv));
            ActNamed(overviewCanvas, r, delegate { tab = "storage"; ShowTab(); SyncNav(); }, homeDisk);
            return y + r.Height + 10 * S;
        }
        // the weather sentence reads the outage log (files, when History is on): never on the paint, never more than twice a minute
        string weather = ""; DateTime weatherAt = DateTime.MinValue; volatile bool weatherBusy;
        // 22 Dec (Arabic Home): a sentence that mixes Arabic with "Windows (Defender)" or "19 ms" reads from the right as a whole; drawn
        // left to right its pieces and the full stop changed places. It still starts at the card's edge, like the line under the numbers
        internal static StringFormat Reads(string t) { bool r = L.RunsRtl(t) || L.IsRtl && (t ?? "").Any(c => c >= '\u0600' && c <= '\u08ff'); return new StringFormat { FormatFlags = r ? StringFormatFlags.DirectionRightToLeft : 0, Alignment = r ? StringAlignment.Far : StringAlignment.Near }; }
        string WeatherLine()
        {
            if (NothingAnswers(M.Sit)) return "";   /* 22 Dec: the sentence is kept 30 s - "7 ms to the internet" stood under "nothing online answers" */
            if (!weatherBusy && (DateTime.UtcNow - weatherAt).TotalSeconds > 30)
            {
                weatherBusy = true; weatherAt = DateTime.UtcNow;
                Task.Factory.StartNew(() => { string w = ""; try { w = Picks.Weather(M); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("weather: " + e.Message); } try { BeginInvoke((Action)delegate { weatherBusy = false; if (w != weather) { weather = w; overviewCanvas.Invalidate(); } }); } catch (InvalidOperationException) { weatherBusy = false; } });
            }
            return weather;
        }
        // the first Home paint after a start, timed part by part and written to the log once (a real PC: 250-690 ms cold, 20-40 warm)
        System.Diagnostics.Stopwatch ovLap; System.Text.StringBuilder ovLaps; bool ovTimed;
        void OvLap(string part) { if (ovLaps == null) return; ovLaps.Append(part).Append(' ').Append(ovLap.ElapsedMilliseconds).Append(" · "); ovLap.Restart(); }
        // This PC's level is judged on the last 10 seconds, its big number is the last one: when the two disagree ("46 %" beside
        // "busy", "78 %" beside "plenty of room" - QA-006) the average is named beside it. "" = they agree, or there's no reading
        internal static int CpuLv(double v) { return double.IsNaN(v) ? -1 : v > 88 ? 2 : v >= 70 ? 1 : 0; }   /* what Home's own words go by: "busy" from 70, the judge's red from 88 */
        internal static string CpuWindow(double now, double avg10)
        {
            if (CpuLv(now) < 0 || CpuLv(avg10) < 0 || CpuLv(now) == CpuLv(avg10)) return "";
            return string.Format(L.T("10 s average {0}%"), avg10.ToString("0", CultureInfo.CurrentCulture));
        }
        // the unseen major line is about something that happened (QA-005): 2 = it ended (when), 1 = still going, 0 = can't tell.
        // evs: newest first; a recovery is the same kind of event at level 0 after it
        static readonly string[] MajorEnds = { "verdict", "inet", "gw", "wifi", "net", "vpn" };
        internal static int MajorState(List<Timeline.Ev> evs, DateTime at, int level, out DateTime ended)
        {
            ended = DateTime.MinValue;
            var e = evs.FirstOrDefault(z => (z.Lv == 1 || z.Lv == 2) && Math.Abs((z.T - at).TotalSeconds) <= 2); if (e == null || !MajorEnds.Contains(e.Kind)) return 0;
            var up = evs.LastOrDefault(z => z.Kind == e.Kind && z.Lv == 0 && z.T >= e.T); if (up != null) { ended = up.T; return 2; }
            return e.Kind == "verdict" && e.Lv == 2 && level == 2 ? 1 : 0;
        }
        // the same finding, whatever its numbers are now ("claude is using 92%" / "... 95%"); another app's name is another finding
        internal static bool SameFinding(string then, string now)
        {
            Func<string, string> plain = z => new string((z ?? "").Where(ch => !char.IsDigit(ch) && ch != '.' && ch != ',').ToArray());
            return plain(then) == plain(now);
        }
        DateTime majorAt, majorEnded = DateTime.MinValue;   /* the end once seen: the event list keeps two hours */
        // does Home's "This PC" show memory? A colour is the judge's (its memory rule is Limits.Short's); with nothing wrong, a high memory is the number worth showing
        internal static bool PcTileMemory(int lv, Situation.Finding f, double mem, double cpu)
        {
            if (double.IsNaN(mem)) return false; if (lv == 1 || lv == 2) return f != null && f.K == Situation.Kind.Memory;
            return mem >= 85 && (double.IsNaN(cpu) || mem >= cpu);
        }
        // the PC's one number, for Home's tile and the corner widget alike: the reading the judge named, else the busier of memory and processor
        internal static string PcReading(int lvPc, Situation.Finding pf, Snap s0, out bool memHot, out bool held, out bool diskHot)
        {
            bool bad = (lvPc == 1 || lvPc == 2) && pf != null; memHot = PcTileMemory(lvPc, pf, s0.Mem, s0.Cpu);
            held = bad && pf.K == Situation.Kind.Held && !double.IsNaN(pf.Pct); diskHot = bad && pf.K == Situation.Kind.Disk && !double.IsNaN(s0.Disk);
            double dWin = double.IsNaN(s0.DiskWin) ? s0.Disk : s0.DiskWin; bool roomLow = bad && pf.K == Situation.Kind.Space;
            return roomLow ? L.F("{0} free", pf.Ms.ToString("0.0", CultureInfo.CurrentCulture) + " GB") : held ? Draw.Fmt(pf.Pct, "0", "% ") + L.T("speed") : diskHot ? (dWin < 50 && pf.Ms >= Limits.DiskMsRed ? Draw.Fmt(pf.Ms, "0", " ms ") + L.T("disk wait") : Draw.Fmt(dWin < 50 && pf.Pct > dWin ? pf.Pct : dWin, "0", "% ") + L.T("disk"))   /* 22 Dec: a red "6 % disk" - it was the wait that was long, not the share */ : memHot ? Draw.Fmt(s0.Mem, "0", "% ") + L.T("memory") : Draw.Fmt(s0.Cpu, "0", "% ") + Kit.Sent("CPU");
        }
        internal static bool NothingAnswers(Situation.Result sit) { return sit != null && sit.Top != null && Situation.IsDead(sit.Top.K); }
        // Home's live part: the four tiles and the connection line (drawn by the page, and alone by its live spot)
        void PaintOvNow(Graphics g, float ix, float ty, float iw, float th, float ny)
        {
            double gw = M.GwPing.Avg(6), net = M.NetPing.Avg(6), dns = M.NamesMs(6);
            string kind, ssid, speed, gate; bool vpn; int sig;
            lock (M.L) { kind = M.AdapterKind; ssid = M.Ssid; speed = M.LinkSpeed; vpn = M.VpnUp; sig = M.WifiSignal; gate = M.Gateway != "" ? M.Gateway : M.Gateway6; }
            Func<double, string> ms = v => double.IsNaN(v) ? L.T("no answer") : v.ToString("0", CultureInfo.CurrentCulture) + " ms";
            using (var muted = new SolidBrush(OvSoftInk))
            {
                // 23 Nov polish: one row of readings, This PC first - the same order as the chain (PC, router, internet, names) -
                // no boxes inside the card, no badges; where each number comes from is in the line under them
                var s0 = snap; int lvPc = s0.Path.Length > 0 && s0.Path[0] >= 0 && s0.Path[0] <= 2 ? s0.Path[0] : 3;
                // 22 Dec: the number under the dot is the one the judge named (What's wrong? names the same) - 77% memory was red while the processor was held back
                var st = M.Sit; var pf = st == null ? null : st.Worst(Situation.Part.Pc); double c10 = M.Cpu.Avg(10);
                bool memHot, held, diskHot; string pcMain = PcReading(lvPc, pf, s0, out memHot, out held, out diskHot);
                string pcSub = memHot ? Kit.Sent("CPU") + " " + Draw.Fmt(s0.Cpu, "0", "%") + " · " + L.T("disk") + " " + Draw.Fmt(s0.Disk, "0", "%")
                                      : L.T("memory") + " " + Draw.Fmt(s0.Mem, "0", "%") + " · " + L.T("disk") + " " + Draw.Fmt(s0.Disk, "0", "%");
                if (lvPc >= 1 && lvPc <= 2 && pcHidden) pcSub = L.T("hidden while it stays like this");
                // 28 Nov (a user review: "hard to understand for non-networking audiences"): each reading says what it means for you,
                // in plain words, under the number; the engineer's numbers stay with Settings › Extra numbers for engineers
                Func<int, string, string, string, string> plain = (lv, ok, warn, bad) => lv == 0 ? L.T(ok) : lv == 1 ? L.T(warn) : lv == 2 ? L.T(bad) : "";
                bool gwOff = Cfg.GwSec == 0, netOff = Cfg.NetSec == 0; Func<bool, string> none = off => off ? L.T("off") : L.T("not yet");   /* 22 Dec (R119 Mika): a check that is off says so, and shows no older number */
                if (gwOff) gw = double.NaN; if (netOff) { net = double.NaN; dns = double.NaN; } if (M.OfflineNow || M.NoWayNow) { gw = net = dns = double.NaN; } if (NothingAnswers(M.Sit)) net = double.NaN;   /* 22 Dec (outside test): "nothing online answers" above a green 16 ms - the last good answers' middle */
                bool dnsBad; lock (M.L) dnsBad = !netOff && M.DnsFailedLast;
                bool gwQuiet = !gwOff && double.IsNaN(gw) && M.Sit != null && M.Sit.RouterQuiet;   /* 22 Dec (outside test): a router that never answers ping is not measured, not red */
                int lvGw = gwOff || gwQuiet || M.GwPing.Values(6).Length == 0 ? 3 : LvGw(gw), lvNet = netOff || M.NetPing.Values(6).Length == 0 ? 3 : LvNet(net), lvDns = dnsBad ? 2 : double.IsNaN(dns) ? 3 : dns > 300 ? 1 : 0;
                if (!Cfg.Details && !(lvPc >= 1 && lvPc <= 2 && pcHidden)) pcSub = plain(lvPc, s0.Cpu >= 70 ? "busy, but keeping up" : "plenty of room to spare", "busy - things may feel slow", !memHot && (s0.Busiest == null || !s0.Busiest.CanClose) ? "very busy right now" : "very busy - close something heavy");   /* 21 Dec (Ines): never "close something" when it is Windows' own work, or nobody stands out */
                if (held && !(lvPc >= 1 && lvPc <= 2 && pcHidden)) pcSub = L.T(HwLive.HeldWhyNow()) + (Cfg.Details ? " · " + pcSub : "");
                string cw10 = memHot || held || diskHot ? "" : CpuWindow(s0.Cpu, c10); if (cw10 != "" && !(lvPc >= 1 && lvPc <= 2 && pcHidden)) pcSub = Cfg.Details ? cw10 + " · " + pcSub : cw10;
                var tiles = new[] {
                    new[] { "This PC", pcMain, pcSub, lvPc.ToString(CultureInfo.InvariantCulture), "path.PC", "laptop" },
                    // hunters10 M-1 (R2-076): nothing measured yet (or the check is off) is grey "not yet" - red "no answer" only after pings came back empty
                    new[] { "Your router", gwOff || M.GwPing.Values(6).Length == 0 ? none(gwOff) : gwQuiet ? L.T("not measured") : ms(gw), gwQuiet ? L.T("doesn't answer ping") : plain(lvGw, "your router answers quickly", "your router is a little slow", "your router is slow or not answering"), lvGw.ToString(CultureInfo.InvariantCulture), "path.LAN", "wifi" },
                    new[] { "Name lookups", dnsBad ? L.T("no answer") : double.IsNaN(dns) ? none(netOff) : ms(dns), plain(lvDns, "website addresses are found quickly", "new sites are slow to start", "sites may not open"), lvDns.ToString(CultureInfo.InvariantCulture), "path.DNS", "dns" },
                    new[] { "The internet", netOff || M.NetPing.Values(6).Length == 0 ? none(netOff) : ms(net), plain(lvNet, "the internet answers quickly", "a little slow to answer", "very slow or not answering"), lvNet.ToString(CultureInfo.InvariantCulture), "path.Internet", "internet" } };
                // 25 Dec: the judge's verdict on each leg counts too (loss, the provider, names) - the pings alone said "Fine" under a headline that named a problem
                string way = M.Adapter == "" ? "" : kind; JudgeStops(tiles, s0.Path, SumLoss(s0));
                if (!Cfg.Details) tiles = PlainStops(tiles, way, sig, NoLink(gate, vpn, s0.Path), held || diskHot || memHot ? pcMain : "");
                var rects = PaintStops(g, tiles, ix, ty, iw, th);
                if (rects.Length > 0) { var pr = rects[0]; ActNamed(overviewCanvas, pr, delegate { if (pcHidden) UnhideProblem(); else { tab = "procs"; ShowTab(); } }, L.T("This PC")); }
                string netLine = (kind == "Wi-Fi" ? L.T("On Wi-Fi") + (ssid != "" ? " \"" + ssid + "\"" : " " + L.T("(name hidden - location is off)")) + (sig >= 0 ? " · " + L.T("signal") + " " + sig + "%" : "") : L.T("On") + " " + (kind == "Mobile" ? LinkWord(kind) : kind)) + (speed != "" ? " · " + L.T("link") + " " + speed : "") + (vpn ? " · " + L.T("VPN on") : "");
                if (NoLink(gate, vpn, s0.Path)) netLine = L.T("Not connected.").TrimEnd('.', '。');   /* 3 Dec (Wi-Fi off): it said "On Wi-Fi (name hidden...)" with no Wi-Fi at all */
                netLine += ". " + (gwOff || netOff ? L.T("A check that says off is off in Settings › Background checks.") : ""); netLine = netLine.TrimEnd().TrimEnd('.');
                if (!Cfg.Details && !gwOff && !netOff && !vpn) return;   /* 25 Dec (2.0): the Wi-Fi's name and link speed are on My Internet; here only what explains a grey stop, or a VPN */
                bool nrtl = L.RunsRtl(netLine);   /* 28 Nov: Arabic read left to right had "1.2" and "Gb/s" split apart - right to left, still starting at the card's edge */
                using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (nrtl ? StringFormatFlags.DirectionRightToLeft : 0), Alignment = nrtl ? StringAlignment.Far : StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter }) Draw.Str(g, netLine, Draw.fSmall, muted, new RectangleF(ix, ny + 4 * S, iw, 22 * S), nf);
            }
        }
        // the level of each reading is the worse of its own number and what the shared judgement says of that leg (path: PC, router, provider, names, internet)
        internal static bool NoLink(string gate, bool vpn, int[] path) { return gate == "" && !vpn && !(path != null && path.Length > 4 && path[4] == 0); }   /* a dial-up or mobile line has no router address: while the internet answers, it is connected */
        internal static void JudgeStops(string[][] rd, int[] path, double loss)
        {
            if (path == null || path.Length < 5) return; Func<int, bool> bad = v => v == 1 || v == 2;
            Action<int, int, string> up = (i, lv, why) => { int now = int.Parse(rd[i][3], CultureInfo.InvariantCulture); if (!bad(lv) || bad(now) && now >= lv) return; rd[i][3] = lv.ToString(CultureInfo.InvariantCulture); rd[i][2] = L.T(why); };
            up(1, path[1], "The trouble is between this PC and your router."); up(2, path[3], "The trouble is with finding websites by name.");
            int o = bad(path[4]) && (!bad(path[2]) || path[4] > path[2]) ? 4 : 2; up(3, path[o], o == 2 ? "The trouble is at your provider." : loss >= 1 ? "Some of what you send never arrives." : "The trouble is out on the internet, past your router.");
        }
        // 25 Dec (2.0): the way out in words - this PC, the Wi-Fi or cable, the router, the internet. A number shows only where it is the
        // trouble; with Extra numbers for engineers on, the readings stay. rd: the readings (PC, router, names, internet)
        internal static string[][] PlainStops(string[][] rd, string kind, int sig, bool noLink, string pcWhy)
        {
            Func<string[], int> lvl = t => int.Parse(t[3], CultureInfo.InvariantCulture); Func<int, string> num = v => v.ToString(CultureInfo.InvariantCulture);
            Func<string[], string, string, string[]> say = (t, name, icon) => { int lv = lvl(t); return new[] { name, lv == 0 ? L.T("Fine") : lv == 1 ? L.T("Slow") : lv == 2 ? L.T("Problem") : t[1], lv == 1 || lv == 2 ? t[2] : "", t[3], t[4], icon }; };
            var pc = say(rd[0], "This PC", "laptop"); int pl = lvl(rd[0]); if (pl == 1 || pl == 2) pc[1] = pcWhy != "" ? pcWhy : L.T(pl == 2 ? "Very busy" : "Busy"); else if (pl == 3) pc[1] = L.T("not yet");   /* the first seconds: never "-CPU" */
            bool wifi = kind == "Wi-Fi", cell = kind == "Cellular" || kind == "Mobile", known = kind != ""; string lw = noLink ? L.T("Not connected") : !known ? L.T("not yet") : !wifi || sig < 0 ? L.T("Connected") : L.T(sig >= 60 ? "Strong" : sig >= 40 ? "Fair" : "Weak");
            var link = new[] { wifi ? "Wi-Fi" : cell ? "4G/5G" : "Connection", lw, "", num(noLink ? 2 : !known ? 3 : wifi && sig >= 0 && sig < 40 ? 1 : 0), "path.LAN", wifi ? "wifi" : cell ? "tower" : "switch" };
            var net = say(rd[3], "Internet", "internet"); int nl = lvl(rd[3]), dl = lvl(rd[2]); if ((dl == 1 || dl == 2) && !(nl >= dl && nl <= 2)) { net[1] = L.T(dl == 2 ? "Problem" : "Slow"); net[2] = rd[2][2]; net[3] = rd[2][3]; }   /* names that fail are the internet's trouble to anyone reading this */
            return new[] { pc, link, say(rd[1], "Router", "cpe"), net };
        }
        // a row of readings (Home's card, History's minute): a dot and a label, the number big with its unit small beside
        // it, an optional line under it; thin dividers between. tiles: { label, value, sub, level, hint key }. Returns each reading's box.
        RectangleF[] PaintReadings(Graphics g, Control on, string[][] tiles, float ix, float ty, float iw, int cols, float th)
        {
            int n = tiles.Length, per = cols >= 4 ? n : 3; float cw = iw / per; var rects = new RectangleF[n];
            using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var div = new Pen(Theme.Line))
            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) using (var two = new StringFormat { FormatFlags = StringFormatFlags.LineLimit, Trimming = StringTrimming.EllipsisWord })
                for (int i = 0; i < n; i++)
                {
                    var t = tiles[i]; int rI = i / per, cI = i % per;
                    var tr = new RectangleF(ix + cI * cw, ty + rI * (th + 8 * S), cw, th); rects[i] = tr;
                    if (cI > 0) g.DrawLine(div, tr.X, tr.Y + 6 * S, tr.X, tr.Bottom - 6 * S);
                    float px = tr.X + (cI > 0 ? 16 * S : 0);
                    int lv = int.Parse(t[3], CultureInfo.InvariantCulture);
                    Draw.LvDot(g, lv, px, tr.Y + 10 * S, 8 * S, 8 * S);
                    Draw.Str(g, L.T(t[0]), Draw.fSmall, sub, new RectangleF(px + 14 * S, tr.Y + 5 * S, cw - 34 * S, 20 * S), nf);
                    // the number big, its unit small beside it (24 Nov mockup: "23 ms", "12 % CPU")
                    string num = t[1], unit = ""; int last = -1; for (int c = num.Length - 1; c >= 0; c--) if (char.IsDigit(num[c])) { last = c; break; }
                    if (last >= 0 && last < num.Length - 1) { unit = num.Substring(last + 1).Trim(); num = num.Substring(0, last + 1); }
                    using (var vb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink))
                    {
                        var nfont = last >= 0 ? Draw.fCardNum : Draw.fBig; float uw0 = unit == "" ? 0 : g.MeasureString(unit, Draw.fSmall).Width;
                        foreach (var nf0 in new[] { Draw.fBig, Draw.fTitle, Draw.fHead }) if (g.MeasureString(num, nfont).Width + uw0 > cw - 18 * S) nfont = nf0;   /* two speeds in one tile: a smaller size before anything is cut */
                        float nw = Math.Min(cw - 20 * S, g.MeasureString(num, nfont).Width);
                        Draw.Str(g, num, nfont, vb, new RectangleF(px, tr.Y + 22 * S + (nfont == Draw.fCardNum || last < 0 ? 0 : Kit.Drop(Draw.fCardNum, nfont)), cw - 16 * S, 36 * S), nf);
                        if (unit != "") Draw.Str(g, unit, Draw.fSmall, sub, new RectangleF(px + nw - 2 * S, tr.Y + 22 * S + Kit.Drop(Draw.fCardNum, Draw.fSmall), Math.Max(10, cw - 20 * S - nw), 20 * S), nf);
                    }
                    if (t[2] != "") { var sfnt = g.MeasureString(t[2], Draw.fSmall).Width > cw - 20 * S ? Draw.fTiny : Draw.fSmall; bool wide = g.MeasureString(t[2], sfnt).Width > cw - 20 * S; Draw.Str(g, t[2], sfnt, muted, new RectangleF(px, tr.Y + 58 * S, cw - 20 * S, wide ? 2 * Draw.fTiny.GetHeight(g) + 2 : 20 * S), wide ? two : nf); }   /* 28 Nov: French "votre réseau domestique va bi..." - a size smaller before it cuts */
                    if (t.Length > 4 && t[4] != "") Hint(on, tr, t[4]);
                }
            return rects;
        }
        void PaintOverview(Graphics g)

        {
            if (!ovTimed && overviewCanvas.Width > 300) { ovTimed = true; ovLap = System.Diagnostics.Stopwatch.StartNew(); ovLaps = new System.Text.StringBuilder(); try { PaintOverview1(g); } finally { OvLap("rest"); double up = -1; try { using (var me = System.Diagnostics.Process.GetCurrentProcess()) up = (DateTime.Now - me.StartTime).TotalMilliseconds; } catch (Exception) { } Program.Log("first Home paint (ms): " + ovLaps.ToString().TrimEnd(' ', '·') + "  ·  " + (up / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " s after start"); ovLaps = null; } return; }
            PaintOverview1(g);
        }
        void PaintOverview1(Graphics g)
        {
            symRect = null;   /* set again where the tiles are drawn; a page without them gets no hover */
            g.TranslateTransform(overviewCanvas.AutoScrollPosition.X, overviewCanvas.AutoScrollPosition.Y);
            float x = 24 * S, y = 16 * S, w = overviewCanvas.ClientSize.Width - 48 * S;
            Begin(overviewCanvas);
            var s = snap;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            {
                // first open: the setup card alone, nothing else competing with it (23 Nov)
                if (!Cfg.SetupDone) { y = PaintSetup(g, x, y, w); SetNeed(overviewCanvas, new Size(0, (int)(y + 20 * S))); return; }
                if (Cfg.WelcomeStep >= 0 && Cfg.WelcomeStep < 4) y = PaintWelcome(g, x, y, w);   /* 28 Nov: four short cards, once, after setup */
                // the verdict, and right under it the four numbers (Adeeb, 22 Nov: the path strip and a separate "Right now" row said the
                // same thing twice - one card now: the headline, the weather sentence, the four live tiles, the connection line)
                double gw = M.GwPing.Avg(6), net = M.NetPing.Avg(6), down = M.Down.Last, up = M.Up.Last, dns = M.NamesMs(6);
                string kind, ssid, adapter, ip, gate, dnsSrv, speed, vpnName; bool vpn; int sig, mtu;
                lock (M.L) { kind = M.AdapterKind; ssid = M.Ssid; adapter = M.Adapter; ip = M.LocalIp; gate = M.Gateway; dnsSrv = M.DnsServer; speed = M.LinkSpeed; vpn = M.VpnUp; vpnName = M.VpnName; sig = M.WifiSignal; mtu = M.PrimaryMtu; }
                Func<double, string> ms = v => double.IsNaN(v) ? L.T("no answer") : v.ToString("0", CultureInfo.CurrentCulture) + " ms";
                var pcSay = HomePcSay();   /* 19 Dec PC review: read once - the headline and the PC line under it agree */
                {
                    // 25 Dec (the new look, the approved mockup): the logo's blue plate - the gauge, the answer in big type, and the way out
                    // of this PC under it, each stop with what it answered. The same tile in every state; the words and buttons change
                    float gaugeW = w > 860 * S ? 214 * S : w > 720 * S ? 170 * S : 0, ix = x + 24 * S + gaugeW, iw = w - 48 * S - gaugeW;
                    bool hid = ProblemHidden(s); bool problem = (s.Level == 1 || s.Level == 2) && !hid;
                    double hv; string hk = hid ? ProblemKind(s, out hv) : null, kn = hid ? KindName(hk) : "";
                    string head = !hid ? HomeHead(s.Headline, s.Level, pcSay.Lv, homeDisk != "" || MajorSay() != null) : string.Format(L.T("{0} hidden. No other problem seen."), kn.Substring(0, 1).ToUpper(CultureInfo.CurrentCulture) + kn.Substring(1));
                    float aw = PaintVerdictActs(g, x + w - 22 * S, y + 20 * S, true);
                    float hw0 = Math.Max(120 * S, iw - aw - 16 * S);
                    var hfn = Draw.Measure(head, Draw.fHero, 0).Width <= hw0 ? Draw.fHero : Draw.fBig; float hh = Draw.Measure(head, hfn, (int)hw0).Height;
                    string wx = WeatherLine();   /* the internet weather, one sentence - worked out off the paint, at most every 30 s */
                    { int ilv; string calm = L.T("Calm") + ": "; if (LiveIssue(out ilv) != "" && wx.StartsWith(calm, StringComparison.Ordinal) && wx.Length > calm.Length) wx = wx.Substring(calm.Length, 1).ToUpper(CultureInfo.CurrentCulture) + wx.Substring(calm.Length + 1); }   /* 2 Dec UX fix: the weather reads only ping and drops - under a named problem it keeps its numbers but never says "Calm" */
                    float wh = wx != "" ? Draw.Measure(wx, Draw.fBody, (int)hw0).Height + 4 * S : 0, th = (Cfg.Details || OvTrouble() ? 134 : 104) * S, nl = (Cfg.Details || OvNote() ? 28 : 0) * S;
                    var vr = new RectangleF(x, y, w, 18 * S + hh + 4 * S + wh + 18 * S + th + nl + 14 * S);
                    Color plate = OvPlate, on = OvInk; Theme.Fill(g, vr, 20 * S, plate); if (Theme.HighContrast) Theme.Stroke(g, vr, 20 * S, Theme.Line, 1);
                    if (gaugeW > 0) Theme.Gauge(g, new RectangleF(x + 26 * S, y + (vr.Height - gaugeW * 0.55f) / 2, gaugeW - 32 * S, gaugeW * 0.55f), s.Shown, on);   /* 17 Dec: grey while checking; a hidden problem still points where it is */
                    PaintVerdictActs(g, x + w - 22 * S, y + 20 * S, false);
                    using (var hb = new SolidBrush(on)) using (var hf = Reads(head)) Draw.Str(g, head, hfn, hb, new RectangleF(ix - (hfn == Draw.fHero ? 4 : 2) * S, y + 18 * S, hw0 + 4 * S, hh + 6), hf);
                    if (wx != "") { using (var wb = new SolidBrush(OvSoftInk)) using (var wf = Reads(wx)) Draw.Str(g, wx, Draw.fBody, wb, new RectangleF(ix, y + 22 * S + hh, hw0, wh), wf); Hint(overviewCanvas, new RectangleF(ix, y + 22 * S + hh, hw0, wh), "ov.WEATHER"); }
                    float ty = y + 18 * S + hh + 4 * S + wh + 18 * S, ny = ty + th + 6 * S;
                    PaintOvNow(g, ix, ty, iw, th, ny);
                    // the stops and the Wi-Fi line: redrawn alone (OverviewTick), straight from their own painter
                    float nX = ix, nY = ty, nW = iw, nTh = th, nNy = ny;
                    LiveSpot(overviewCanvas, "ov.now", new RectangleF(ix, ty, iw, th + nl), plate, gg => PaintOvNow(gg, nX, nY, nW, nTh, nNy));
                    y += vr.Height + 14 * S; OvLap("verdict");
                }
                // 25 Dec (2.0, the approved mockup): one button for "something's wrong" and one for the checkup; under them the sections'
                // own sentences ("main home page is summary of summary"), or the twelve problems while that button is open
                y = PaintHomeAsk(g, x, y, w); y = PaintHomeAway(g, x, y, w);   /* once after an absence, so it stands before what is always there */
                if (homeWrong) { y = PaintFrontDoor(g, x, y, w); OvLap("front"); }   /* the problem tiles (FullView.Case.cs) */
                else { y = PaintHomeSums(g, x, y, w); OvLap("sums"); }
                y = PaintHomeDisk(g, x, y + 8 * S, w) - 8 * S; y = PaintFinding(g, x, y, w); OvLap("pc");   /* only when there is one: a drive filling up, a finding */
                y = PaintHomeAlerts(g, x, y, w); OvLap("alerts");
                y = PaintMoreToggle(g, x, y, w);
                if (!Cfg.HomeMore) { SetNeed(overviewCanvas, new Size(0, (int)(y + 12 * S))); return; }
                y = PaintHomeTiles(g, x, y, w); OvLap("tiles");

                y = PaintSpeedCard(g, x, y, w); OvLap("speed");   /* the speed test: a gauge, the last result and the server (FullView.Speed.cs) */
                string normal = Baseline.Normal(Brain.NetKey, true);
                if (normal != "") { Draw.Str(g, normal, Draw.fSmall, muted, new RectangleF(x, y, w, 36 * S)); y += Draw.Measure(normal, Draw.fSmall, (int)w).Height + 8 * S; }
                if (Cfg.Details)
                {
                    string raw = "Adapter " + adapter + "  ·  IP " + ip + "  ·  gateway " + gate + "  ·  DNS " + dnsSrv + (mtu > 0 ? "  ·  MTU " + mtu : "") + (vpn ? "  ·  VPN " + vpnName : "") + "  ·  jitter " + ms(M.NetPing.Jitter(10)) + "  ·  router worst " + ms(M.GwPing.Max(12));
                    float rh = Draw.Measure(raw, Draw.fMonoS, (int)w).Height;
                    Draw.Str(g, raw, Draw.fMonoS, muted, new RectangleF(x, y, w, rh + 4)); y += rh + 10 * S;
                }
                y += 10 * S;


                // your week, everything together (only once there's a record)
                y = PaintWeek(g, x, y, w); OvLap("week");

                // today
                string today = L.T("Used today on this network: ") + Usage.Mb(Usage.Today(Brain.NetKey));   /* QA 29 Nov CORE-L1: both lines translated */
                string lastCall = ""; lock (Calls.Summaries) if (Calls.Summaries.Count > 0) lastCall = string.Format(L.T("Last call ({0}): {1}"), Calls.Summaries[0][0], Calls.Summaries[0][1]);
                Draw.Str(g, Kit.Sent("TODAY"), Draw.fTiny, muted, x, y); y += 22 * S;
                Draw.Str(g, today, Draw.fBody, sub, x, y); y += 24 * S;
                if (lastCall != "") { float lh = Draw.Measure(lastCall, Draw.fBody, (int)w).Height; Draw.Str(g, lastCall, Draw.fBody, sub, new RectangleF(x, y, w, lh + 4)); y += lh + 8 * S; }
                y += 14 * S;

                // where things live: big-icon tiles with a live line (FullView.Gateway.cs)
                y = PaintOutlookBody(g, overviewCanvas, x, y, w, false) + 10 * S; OvLap("outlook");   /* the Outlook lives on Home now (22 Nov) */
                y = PaintGateway(g, x, y, w); OvLap("gateway");
                Draw.Str(g, L.T("Ctrl+K jumps to anything.   Extra numbers for engineers: Settings > General."), Draw.fSmall, muted, x, y); y += 30 * S;
            }
            var need = new Size(0, (int)(y + 20 * S));
            SetNeed(overviewCanvas, need);
        }
    }
}
