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
            string lsp; lock (M.L) lsp = M.LinkSpeed; string fast = r(M.GwPing.Avg(6)) + "|" + r(M.NetPing.Avg(6)) + "|" + r(M.NamesMs(6)) + "|" + Draw.Pair(M.Down.Last, M.Up.Last) + "|" + sig + "|" + lsp + "|" + r(s.Cpu / 10) + "|" + (CpuWindow(s.Cpu, c10) == "" ? "" : "~" + r(c10 / 10));   /* QA-006: the 10 s average shows when the two disagree */
            string k = s.Headline + "|" + s.Level + "|" + weather + "|" + (DateTime.Now.Minute / 10) + "|" + M.Events.Recent(1).Select(e => e.T.Ticks).FirstOrDefault() + "|" + Cfg.Details + "|" + speedRun.Status + "|" + speedFinding + "|" + Cfg.SpeedServer + "|" + (SpeedTest.Last != null ? SpeedTest.Last.T.Ticks : 0);
            if (k != ovKey) { ovKey = k; ovFast = fast; overviewCanvas.Invalidate(); }
            else if (fast != ovFast) { ovFast = fast; if (!RedrawSpots(overviewCanvas, "ov.now")) overviewCanvas.Invalidate(); }
        }

        Panel BuildOverviewPage()
        {
            overviewPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            overviewCanvas = new DB { Name = "overviewCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            overviewCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintOverview(e.Graphics); }; Wire(overviewCanvas);
            overviewCanvas.MouseMove += delegate(object s, MouseEventArgs e) { SymMouse(e.Location); }; overviewCanvas.MouseLeave += delegate { SymMouse(new Point(-9999, -9999)); };
            overviewPage.Controls.Add(overviewCanvas);
            return overviewPage;
        }

        void GoGuide(string id) { tab = "guide"; ShowTab(); if (id != null) StartGuide(id, false); }
        // the symptoms people notice: { where it goes, what they see, a few words more }
        static readonly string[][] Symptoms = {
            new[] { "guide:whats", L.N("I have no internet"), "nothing opens - works even when you can't google it" },
            new[] { "case:slow", L.N("My internet is slow"), "pages take ages" },
            new[] { "case:drops", L.N("Internet stops and starts"), "works, then doesn't, then works" },
            new[] { "case:buffer", L.N("Videos keep buffering"), "YouTube, Netflix stop and spin" },
            new[] { "link", L.N("Can't find my Wi-Fi"), "the network isn't in the list" },
            new[] { "case:site", L.N("Only one website is broken"), "everything else works" },
            new[] { "case:calls", L.N("Calls are choppy"), L.N("Teams, Zoom, WhatsApp cut out") },
            new[] { "case:game", L.N("My game lags"), "ping spikes, rubber-banding" },
            new[] { "case:pc", L.N("My PC feels slow"), "everything takes a long time" },
            new[] { "tool:tidy", L.N("Running out of space"), "the drive is full or Windows warns about it" },
            new[] { "guide:pc", L.N("Fan is loud or it's hot"), "something is working hard" },
            new[] { "changes", L.N("It was fine yesterday"), "what changed since then?" } };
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
            new[] { "vpn|globalprotect|anyconnect|zscaler|netskope|forticlient", "guide:vpn", "it works at home but not on VPN or at work", "overlapping networks, proxy, the VPN and the port" },
            new[] { "lag|lagging|laggy|game|games|gaming|fortnite|valorant|steam|xbox|playstation", "gamer", "your game is lagging", "the game's servers, your Wi-Fi and your provider - in the Gamer Zone" },
            new[] { "buffer|buffering|youtube|netflix|stream|streaming|video|twitch|disney|prime", "guide:slow", "videos keep buffering", "your speed, your Wi-Fi and whether something else is using the internet" },
            new[] { "call|calls|zoom|teams|meet|whatsapp|skype|robot|robotic|choppy|voice|echo", "guide:calls", "calls are choppy", "jitter, loss, your upload and the VPN" },
            new[] { "disconnect|drop|drops|dropping|doing it again|comes and goes|goes out|going out|went out again|keeps going|cuts out|on and off|stops and starts|unstable", "guide:drops", "the connection keeps dropping", "today's drops, roams and what the signal was doing" },
            new[] { "slow pc|computer slow|laptop slow|pc is slow|computer is slow|laptop is slow|freeze|freezes|frozen|hang|hangs|hot|fan|noisy|crash|crashes|not responding|nothing happens", "guide:pc", "the PC itself is slow", "processor, memory, disk, heat and frozen apps" },
            new[] { "storage|disk full|space|full|gigabytes", "tool:tidy", "you're running out of storage", "temp files, the Recycle Bin and what takes the space" },
            new[] { "website|websites|site|sites|page|pages|link|url|won't open|wont open|can't open|cant open|can't get to|cant get to|email|outlook|mail|error", "guide:site", "a website or app won't open", "each step on the way to the site" },
            new[] { "slow|slowly|loading|takes ages|speed|high ping|ping is high|latency", "guide:slow", "the internet is slow", "where the delay starts: your PC, Wi-Fi, router, provider or DNS" },
            // bug-hunt ML-85: the words people type about the link itself
            new[] { "dns|nameserver|name server|resolve|resolving", "guide:site", "website addresses can't be found (DNS)", "the DNS servers, how fast they answer and whether a site's name resolves" },
            new[] { "work laptop|office network|company network|at work|at the office", "guide:vpn", "it works at home but not on VPN or at work", "overlapping networks, proxy, the VPN and the port" },
            new[] { "no internet|offline|nothing works|nothing opens|nothing loads|not connected|can't connect|cannot connect|won't connect|doesn't work|does not work|not working|isn't working|stopped working|hotspot|printer", "guide:whats", "there's no internet", "every layer, from this PC to the internet" },
            new[] { "yesterday|suddenly|since|changed|update", "changes", "something changed", "what changed on this PC and network since then" },
            // last: only when nothing more specific was said ("Wi-Fi works but nothing loads" is a no-internet problem, not the link)
            new[] { "wifi|wi fi|wireless|signal|router|modem|ethernet|cable|lan|network card|adapter", "link", "it's the link to your router", "your Wi-Fi or cable: signal, speed, channel and the neighbours" } };
        // the first rule whose word appears wins (most specific rules first); nothing found -> suggest checking everything
        internal static string[] FixMatch(string text)
        {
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
        // ---------- the four checks people ask for most, one tap each (28 Nov)
        static readonly string[][] Quick = {
            new[] { "run:mypc", "pc", "Check my PC", "Speed, disk, battery, stability - one report" },
            new[] { "checkup", "wifi", "Check my connection", "Wi-Fi, router, provider, names - where it breaks" },   /* 28 Nov: the full checkup - the card that did it is gone from Home */
            new[] { "dest", "internet", "Check a website", "One site or app, end to end" },
            new[] { "run:ispreport", "mail", "Report for my provider", "Measurements you can send to your provider" } };
        float PaintQuickChecks(Graphics g, float x, float y, float w)
        {
            int cols = w > 900 * S ? 4 : 2; float gap = 10 * S, cw = (w - (cols - 1) * gap) / cols, chh = 78 * S;   /* 28 Nov: room for a second line - "one re..." at 125 %, every card cut in French */
            for (int i = 0; i < Quick.Length; i++)
            {
                var q = Quick[i]; var r = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (chh + gap), cw, chh);
                Theme.Fill(g, r, 12 * S, i == 0 ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, r, 12 * S, i == 0 ? Theme.Blue : Theme.Line, i == 0 ? 1.5f : 1);
                Glyphs.Tile(g, q[1], new RectangleF(r.X + 12 * S, r.Y + (chh - 40 * S) / 2, 40 * S, 40 * S), Theme.Blue, 10 * S);
                bool rtl = L.IsRtl; float tx = r.X + 62 * S, tw = r.Width - 72 * S;
                using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0) })
                {
                    g.DrawString(L.T(q[2]), Draw.fBodyB, ink, new RectangleF(tx, r.Y + 12 * S, tw, 22 * S), nf);
                    using (var df = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit | (rtl ? StringFormatFlags.DirectionRightToLeft : 0) })
                        g.DrawString(L.T(q[3]), Draw.fSmall, mut, new RectangleF(tx, r.Y + 34 * S, tw, chh - 38 * S), df);   /* two lines at most */
                }
                string go = q[0]; if (go == "run:ispreport") ActNamed(overviewCanvas, r, delegate { FixGo(go); }, L.T(q[2])); else Act(overviewCanvas, r, delegate { FixGo(go); }, L.T(q[2]));   /* it measures at once */
            }
            return y + ((Quick.Length + cols - 1) / cols) * (chh + gap) + 8 * S;
        }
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
        float PaintHomePc(Graphics g, float x, float y, float w, SectionSay.Say s)
        {
            var r = new RectangleF(x, y - 8 * S, w, 34 * S);
            Theme.Fill(g, r, 10 * S, Theme.Soft);   /* polish: a quiet line - the dot carries the colour */
            Draw.LvDot(g, s.Lv, r.X + 14 * S, r.Y + 11 * S, 11 * S, 11 * S);
            using (var tb = new SolidBrush(Theme.Ink))
            using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0) })
                g.DrawString(s.Text + "  ›", Draw.fBody, tb, new RectangleF(r.X + 34 * S, r.Y + (r.Height - 20 * S) / 2, r.Width - 54 * S, 22 * S), nw);
            string go = s.Go; ActNamed(overviewCanvas, r, delegate { FixGo(go); }, s.Text);   /* screen readers hear it */
            return y + r.Height + 10 * S;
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
        float PaintHomeDisk(Graphics g, float x, float y, float w)
        {
            if (!homeDiskBusy && ((DateTime.UtcNow - homeDiskAt).TotalMinutes > 10 || homeDiskLang != L.Code))   /* Rosa 8: another language writes the line again */
            {
                homeDiskLang = L.Code; homeDiskBusy = true; homeDiskAt = DateTime.UtcNow;
                Task.Factory.StartNew(() =>
                {
                    string t = ""; float f = 0;
                    try
                    {
                        foreach (var d in Storage.Drives())
                        {
                            if (Storage.CloudDrive(d)) continue;
                            long tot = d.TotalSize, free = d.TotalFreeSpace; if (tot <= 0) continue;
                            double used = (tot - free) / (double)tot; var fill = DriveCheck.FillsUp(DriveCheck.HistoryOf(d.Name));
                            if (used <= 1 - Limits.DriveAmber && (fill == null || fill.Weeks > 13)) continue;
                            string fc = fill != null ? HomeDiskForecast(fill.Weeks) : "";
                            t = string.Format(L.T("{0} {1}% full"), d.Name.TrimEnd('\\'), ((int)Math.Round(used * 100)).ToString(CultureInfo.CurrentCulture)) + (fc != "" ? " · " + fc : "");
                            f = (float)used; break;
                        }
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("home disk: " + e.Message); }
                    try { BeginInvoke((Action)delegate { homeDiskBusy = false; bool changed = t != homeDisk; homeDisk = t; homeDiskFrac = f; if (changed && tab == "overview") overviewCanvas.Invalidate(); }); } catch (InvalidOperationException) { homeDiskBusy = false; }
                });
            }
            if (homeDisk == "") return y;
            var r = new RectangleF(x, y - 8 * S, w, 34 * S);
            Theme.Fill(g, r, 10 * S, Theme.Soft);
            Draw.LvDot(g, 1, r.X + 14 * S, r.Y + 11 * S, 11 * S, 11 * S);
            float bw = Math.Min(160 * S, w * 0.22f);
            using (var tb = new SolidBrush(Theme.Ink)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(homeDisk + "  ›", Draw.fBody, tb, new RectangleF(r.X + 34 * S, r.Y + (r.Height - 20 * S) / 2, r.Width - 54 * S - bw - 12 * S, 22 * S), nw);
            var bar = new RectangleF(r.Right - 20 * S - bw, r.Y + 15 * S, bw, 5 * S); Theme.Fill(g, bar, 2.5f * S, Theme.Track);
            Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * homeDiskFrac), bar.Height), 2.5f * S, Theme.Amber);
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
        void PaintOvNow(Graphics g, float ix, float ty, float iw, int cols, float tw, float th, float ny)
        {
            double gw = M.GwPing.Avg(6), net = M.NetPing.Avg(6), down = M.Down.Last, up = M.Up.Last, dns = M.NamesMs(6);
            string kind, ssid, speed, gate; bool vpn; int sig;
            lock (M.L) { kind = M.AdapterKind; ssid = M.Ssid; speed = M.LinkSpeed; vpn = M.VpnUp; sig = M.WifiSignal; gate = M.Gateway != "" ? M.Gateway : M.Gateway6; }
            Func<double, string> ms = v => double.IsNaN(v) ? L.T("no answer") : v.ToString("0", CultureInfo.CurrentCulture) + " ms";
            using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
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
                    new[] { "This PC", pcMain, pcSub, lvPc.ToString(CultureInfo.InvariantCulture), "path.PC" },
                    // hunters10 M-1 (R2-076): nothing measured yet (or the check is off) is grey "not yet" - red "no answer" only after pings came back empty
                    new[] { "Your router", gwOff || M.GwPing.Values(6).Length == 0 ? none(gwOff) : gwQuiet ? L.T("not measured") : ms(gw), gwQuiet ? L.T("doesn't answer ping") : plain(lvGw, "your router answers quickly", "your router is a little slow", "your router is slow or not answering"), lvGw.ToString(CultureInfo.InvariantCulture), "path.LAN" },
                    new[] { "The internet", netOff || M.NetPing.Values(6).Length == 0 ? none(netOff) : ms(net), plain(lvNet, "the internet answers quickly", "a little slow to answer", "very slow or not answering"), lvNet.ToString(CultureInfo.InvariantCulture), "path.Internet" },
                    new[] { "Name lookups", dnsBad ? L.T("no answer") : double.IsNaN(dns) ? none(netOff) : ms(dns), plain(lvDns, "website addresses are found quickly", "new sites are slow to start", "sites may not open"), lvDns.ToString(CultureInfo.InvariantCulture), "path.DNS" },
                    new[] { "Your traffic", Draw.Pair(down, up), L.T("what this PC uses right now"), "3", "ov.TRAFFIC" } };
                var rects = PaintReadings(g, overviewCanvas, tiles, ix, ty, iw, cols, th);
                if (rects.Length > 0) { var pr = rects[0]; ActNamed(overviewCanvas, pr, delegate { if (pcHidden) UnhideProblem(); else { tab = "procs"; ShowTab(); } }, L.T("This PC")); }
                string netLine = (kind == "Wi-Fi" ? L.T("On Wi-Fi") + (ssid != "" ? " \"" + ssid + "\"" : " " + L.T("(name hidden - location is off)")) + (sig >= 0 ? " · " + L.T("signal") + " " + sig + "%" : "") : L.T("On") + " " + kind) + (speed != "" ? " · " + L.T("link") + " " + speed : "") + (vpn ? " · " + L.T("VPN on") : "");
                if (gate == "" && !vpn) netLine = L.T("Not connected.").TrimEnd('.', '。');   /* 3 Dec (Wi-Fi off): it said "On Wi-Fi (name hidden...)" with no Wi-Fi at all */
                netLine += ". " + (gwOff || netOff ? L.T("A check that says off is off in Settings › Background checks.") : L.T("Router, internet and names measured by AdeeboMeter; traffic as Windows reports it."));
                bool nrtl = L.RunsRtl(netLine);   /* 28 Nov: Arabic read left to right had "1.2" and "Gb/s" split apart - right to left, still starting at the card's edge */
                using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (nrtl ? StringFormatFlags.DirectionRightToLeft : 0), Alignment = nrtl ? StringAlignment.Far : StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter }) g.DrawString(netLine, Draw.fSmall, muted, new RectangleF(ix, ny + 4 * S, iw, 22 * S), nf);
            }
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
                    g.DrawString(L.T(t[0]), Draw.fSmall, sub, new RectangleF(px + 14 * S, tr.Y + 5 * S, cw - 34 * S, 20 * S), nf);
                    // the number big, its unit small beside it (24 Nov mockup: "23 ms", "12 % CPU")
                    string num = t[1], unit = ""; int last = -1; for (int c = num.Length - 1; c >= 0; c--) if (char.IsDigit(num[c])) { last = c; break; }
                    if (last >= 0 && last < num.Length - 1) { unit = num.Substring(last + 1).Trim(); num = num.Substring(0, last + 1); }
                    using (var vb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink))
                    {
                        var nfont = last >= 0 ? Draw.fCardNum : Draw.fBig; float uw0 = unit == "" ? 0 : g.MeasureString(unit, Draw.fSmall).Width;
                        foreach (var nf0 in new[] { Draw.fBig, Draw.fTitle, Draw.fHead }) if (g.MeasureString(num, nfont).Width + uw0 > cw - 18 * S) nfont = nf0;   /* two speeds in one tile: a smaller size before anything is cut */
                        float nw = Math.Min(cw - 20 * S, g.MeasureString(num, nfont).Width);
                        g.DrawString(num, nfont, vb, new RectangleF(px, tr.Y + 22 * S + (nfont == Draw.fCardNum || last < 0 ? 0 : Kit.Drop(Draw.fCardNum, nfont)), cw - 16 * S, 36 * S), nf);
                        if (unit != "") g.DrawString(unit, Draw.fSmall, sub, new RectangleF(px + nw - 2 * S, tr.Y + 22 * S + Kit.Drop(Draw.fCardNum, Draw.fSmall), Math.Max(10, cw - 20 * S - nw), 20 * S), nf);
                    }
                    if (t[2] != "") { var sfnt = g.MeasureString(t[2], Draw.fSmall).Width > cw - 20 * S ? Draw.fTiny : Draw.fSmall; bool wide = g.MeasureString(t[2], sfnt).Width > cw - 20 * S; g.DrawString(t[2], sfnt, muted, new RectangleF(px, tr.Y + 58 * S, cw - 20 * S, wide ? 2 * Draw.fTiny.GetHeight(g) + 2 : 20 * S), wide ? two : nf); }   /* 28 Nov: French "votre réseau domestique va bi..." - a size smaller before it cuts */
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
            float x = 18 * S, y = 16 * S, w = overviewCanvas.ClientSize.Width - 36 * S;
            Begin(overviewCanvas);
            var s = snap;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            {
                // once, after updating to 1.1.5: the sidebar is the new default; "Prefer the Classic tabs?" - kept or switched,
                // never shown again (PLAN 11.7d)
                // first open: the setup card alone, nothing else competing with it (23 Nov)
                if (!Cfg.SetupDone) { y = PaintSetup(g, x, y, w); SetNeed(overviewCanvas, new Size(0, (int)(y + 20 * S))); return; }
                if (Cfg.WelcomeStep >= 0 && Cfg.WelcomeStep < 4) y = PaintWelcome(g, x, y, w);   /* 28 Nov: four short cards, once, after setup */
                if (!Cfg.SidebarTried && Cfg.Layout == "sidebar" && !(Cfg.WelcomeStep >= 0 && Cfg.WelcomeStep < 4) && tipBar == null && !TipDue(Cfg.SetupDone, Cfg.WelcomeStep, Cfg.SeenTip))   /* design 1: after the welcome, never beside it - and after the Esc tip, never before it (2 Dec) */
                {
                    // hunters10 (display ML-1): the buttons are measured first and the question wraps into the room left, the card growing to fit -
                    // at the smallest window the second half of the sentence was cut off
                    string tt = L.T("Keep this"), nt = L.T("Classic tabs"), q = L.T("New look: sections down the left, search on top, a live meter. Prefer the Classic tabs?");   /* 22 Dec: the Arabic line says "on the right", where they are */
                    var ts = g.MeasureString(tt, Draw.fBtn); var ns = g.MeasureString(nt, Draw.fBtn);
                    float bw = ns.Width + 16 * S + ts.Width + 20 * S + 14 * S + 30 * S, qw = Math.Max(120 * S, w - 48 * S - bw - 12 * S);
                    float qh = g.MeasureString(q, Draw.fBodyB, (int)qw).Height, chh = Math.Max(58 * S, qh + 26 * S);
                    var cr = new RectangleF(x, y, w, chh); Theme.Fill(g, cr, 12 * S, Kit.Soft("home"));
                    Kit.Icon(g, "layout", new RectangleF(cr.X + 16 * S, cr.Y + (chh - 20 * S) / 2, 20 * S, 20 * S), Kit.Accent("home"));
                    using (var hb = new SolidBrush(Kit.Ink("home"))) using (var qf = Reads(q)) g.DrawString(q, Draw.fBodyB, hb, new RectangleF(cr.X + 48 * S, cr.Y + (chh - qh) / 2, qw, qh + 2), qf);
                    var nr = new RectangleF(cr.Right - ns.Width - 30 * S, cr.Y + (chh - 32 * S) / 2, ns.Width + 16 * S, 32 * S); var tr = new RectangleF(nr.X - ts.Width - 30 * S, nr.Y, ts.Width + 20 * S, 32 * S);
                    Theme.Fill(g, tr, 10 * S, Kit.Accent("home")); using (var wb = new SolidBrush(Theme.OnBlue)) g.DrawString(tt, Draw.fBtn, wb, tr.X + 10 * S, tr.Y + (32 * S - ts.Height) / 2);
                    using (var mb = new SolidBrush(Theme.Sub)) g.DrawString(nt, Draw.fBtn, mb, nr.X + 8 * S, nr.Y + (32 * S - ns.Height) / 2);
                    ActNamed(overviewCanvas, tr, delegate { Cfg.SidebarTried = true; Cfg.Save(); overviewCanvas.Invalidate(); }, tt);
                    ActNamed(overviewCanvas, nr, delegate { SetLayout("classic"); }, nt);
                    y += cr.Height + 14 * S;
                }
                // 20 Dec: something major that hasn't been seen - one quiet line, a click opens History (nothing ever pops up)
                string major = Cfg.Alerts ? Ledger.Pending : "";
                if (major != "")
                {
                    string lead = L.T("Major"), when = Ledger.PendingAt.Date == DateTime.Today ? Ledger.PendingAt.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : Ledger.PendingAt.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture);
                    string go = L.T("Open History"); var gs = g.MeasureString(go, Draw.fBtn);
                    float lw = w - 48 * S - gs.Width - 30 * S; DateTime mend; int mst = MajorState(M.Events.Recent(300), Ledger.PendingAt, s.Level, out mend);
                    if (mst == 1 && !SameFinding(major, s.Headline)) mst = 0;   /* R119: the PC is still busy, but with something else now - the line keeps its time and what it was then, never "still going" beside another app in the headline */
                    if (majorAt != Ledger.PendingAt) { majorAt = Ledger.PendingAt; majorEnded = DateTime.MinValue; }
                    if (mst == 2) majorEnded = mend; else if (majorEnded != DateTime.MinValue) { mst = 2; mend = majorEnded; }
                    string state = mst == 2 ? " · " + string.Format(L.T("ended {0}"), mend.ToString(AdeeboMeter.Draw.Loc(mend.Date == Ledger.PendingAt.Date ? "HH:mm" : "ddd HH:mm"), CultureInfo.CurrentCulture)) : mst == 1 ? " · " + L.T("still going") : "";
                    string words = lead + " · " + when + state + ": " + major;   /* QA-005: when it happened and whether it's over, before what it said then */
                    float lh = Math.Min(g.MeasureString(words, Draw.fBody, (int)lw).Height, (float)Math.Ceiling(Draw.fBody.GetHeight(g) * 4) + 2), mh = Math.Max(44 * S, lh + 18 * S);   /* 22 Dec: four whole lines at most - 44 cut the third in half in a small window */
                    var mr = new RectangleF(x, y, w, mh); Theme.Fill(g, mr, 12 * S, Theme.Soft); Theme.Stroke(g, mr, 12 * S, mst == 2 ? Theme.Line : Theme.Lv(2), 1);
                    Draw.LvDot(g, mst == 2 ? 3 : 2, mr.X + 16 * S, mr.Y + (mh - 12 * S) / 2, 12 * S, 12 * S);
                    using (var mb = new SolidBrush(Theme.Ink)) using (var mf = Reads(words)) { mf.Trimming = StringTrimming.EllipsisWord; g.DrawString(words, Draw.fBody, mb, new RectangleF(mr.X + 38 * S, mr.Y + (mh - lh) / 2, lw, lh + 2), mf); }
                    var gr = new RectangleF(mr.Right - gs.Width - 30 * S, mr.Y + (mh - 30 * S) / 2, gs.Width + 18 * S, 30 * S);
                    Theme.Fill(g, gr, 10 * S, Theme.Soft); Theme.Stroke(g, gr, 10 * S, Theme.Line, 1); using (var gb = new SolidBrush(Theme.Sub)) g.DrawString(go, Draw.fBtn, gb, gr.X + 9 * S, gr.Y + (30 * S - gs.Height) / 2);
                    Act(overviewCanvas, gr, delegate { tab = "changes"; ShowTab(); SyncNav(); }, go);
                    y += mh + 12 * S;
                }
                // the verdict, and right under it the four numbers (Adeeb, 22 Nov: the path strip and a separate "Right now" row said the
                // same thing twice - one card now: the headline, the weather sentence, the four live tiles, the connection line)
                double gw = M.GwPing.Avg(6), net = M.NetPing.Avg(6), down = M.Down.Last, up = M.Up.Last, dns = M.NamesMs(6);
                string kind, ssid, adapter, ip, gate, dnsSrv, speed, vpnName; bool vpn; int sig, mtu;
                lock (M.L) { kind = M.AdapterKind; ssid = M.Ssid; adapter = M.Adapter; ip = M.LocalIp; gate = M.Gateway; dnsSrv = M.DnsServer; speed = M.LinkSpeed; vpn = M.VpnUp; vpnName = M.VpnName; sig = M.WifiSignal; mtu = M.PrimaryMtu; }
                Func<double, string> ms = v => double.IsNaN(v) ? L.T("no answer") : v.ToString("0", CultureInfo.CurrentCulture) + " ms";
                var pcSay = HomePcSay();   /* 19 Dec PC review: read once - the headline and the PC line under it agree */
                {
                    // 24 Nov (the approved mockup): the gauge on the left, the answer in big type beside it
                    float gaugeW = w > 760 * S ? 150 * S : 0, ix = x + 20 * S + gaugeW, iw = w - 40 * S - gaugeW;
                    // 23 Nov polish: the same card in every state - only the headline and the buttons change. A problem hidden
                    // with Hide says what it hid and carries a Show again button; the reading still shows it in colour.
                    bool hid = ProblemHidden(s); bool problem = (s.Level == 1 || s.Level == 2) && !hid;
                    double hv; string hk = hid ? ProblemKind(s, out hv) : null, kn = hid ? KindName(hk) : "";
                    string head = !hid ? HomeHead(s.Headline, s.Level, pcSay.Lv, homeDisk != "") : string.Format(L.T("{0} hidden. No other problem seen."), kn.Substring(0, 1).ToUpper(CultureInfo.CurrentCulture) + kn.Substring(1));
                    float aw = problem || hid ? PaintVerdictActs(g, x + w - 20 * S, y + 14 * S, true) : 0;
                    float hw0 = Math.Max(120 * S, iw - aw - (aw > 0 ? 16 * S : 0));
                    float hh = Draw.Measure(head, Draw.fBig, (int)hw0).Height;
                    string wx = WeatherLine();   /* the internet weather, one sentence - worked out off the paint, at most every 30 s */
                    { int ilv; string calm = L.T("Calm") + ": "; if (LiveIssue(out ilv) != "" && wx.StartsWith(calm, StringComparison.Ordinal) && wx.Length > calm.Length) wx = wx.Substring(calm.Length, 1).ToUpper(CultureInfo.CurrentCulture) + wx.Substring(calm.Length + 1); }   /* 2 Dec UX fix: the weather reads only ping and drops - under a named problem it keeps its numbers but never says "Calm" */
                    float wh = wx != "" ? Draw.Measure(wx, Draw.fBody, (int)hw0).Height + 4 * S : 0;
                    int cols = iw > 700 * S ? 5 : 3; float tw = iw / cols, th = 80 * S;
                    float tilesH = (cols >= 5 ? 1 : 2) * (th + 8 * S) - 8 * S;
                    var vr = new RectangleF(x, y, w, 15 * S + hh + 6 * S + wh + 10 * S + tilesH + 12 * S + 22 * S + 12 * S);
                    Kit.Box(g, vr, 14 * S);
                    if (gaugeW > 0) Theme.Gauge(g, new RectangleF(x + 28 * S, y + 22 * S, gaugeW - 40 * S, 64 * S), s.Shown);   /* 17 Dec: grey while checking; a hidden problem still points where it is */
                    if (problem || hid) PaintVerdictActs(g, x + w - 20 * S, y + 14 * S, false);
                    using (var hb = new SolidBrush(Theme.Ink)) using (var hf = Reads(head)) g.DrawString(head, Draw.fBig, hb, new RectangleF(ix, y + 15 * S, hw0, hh + 6), hf);   /* ink: the gauge and the reading carry the colour */
                    if (wx != "") { using (var wf = Reads(wx)) g.DrawString(wx, Draw.fBody, sub, new RectangleF(ix, y + 21 * S + hh, hw0, wh), wf); Hint(overviewCanvas, new RectangleF(ix, y + 21 * S + hh, hw0, wh), "ov.WEATHER"); }
                    using (var dl = new Pen(Theme.Line2)) g.DrawLine(dl, ix, y + 15 * S + hh + 6 * S + wh + 4 * S, ix + iw, y + 15 * S + hh + 6 * S + wh + 4 * S);
                    float ty = y + 15 * S + hh + 6 * S + wh + 10 * S;
                    float ny = ty + tilesH + 12 * S;
                    PaintOvNow(g, ix, ty, iw, cols, tw, th, ny);
                    // the four live numbers and the Wi-Fi line: redrawn alone (OverviewTick), straight from their own painter - the rest of
                    // Home is not walked again for them (motion review, 23 Nov: a narrow redraw still ran the whole page's drawing, ~100-300 ms on a slow PC)
                    Color nowBg = Theme.Card; float nX = ix, nY = ty, nW = iw, nTw = tw, nTh = th, nNy = ny; int nCols = cols;
                    LiveSpot(overviewCanvas, "ov.now", new RectangleF(ix, ty, iw, ny + 22 * S - ty), nowBg, gg => PaintOvNow(gg, nX, nY, nW, nCols, nTw, nTh, nNy));
                    y += vr.Height + 18 * S; OvLap("verdict");
                }
                // 2 Dec ("put the tools to work"): the PC's line under the network's verdict - from the PC tools' kept answers, never a
                // run of its own; a PC never checked says so (Unknown is not fine), and 14+ days without a restart is worth a look
                y = PaintHomePc(g, x, y, w, pcSay); y = PaintHomeDisk(g, x, y, w); y = PaintFinding(g, x, y, w); OvLap("pc");
                // then the do-everything button, then the front door (Adeeb, 22 Nov: verdict on top, Full checkup, then "What's going on?")
                y = PaintQuickChecks(g, x, y, w); OvLap("quick");   /* 28 Nov (Adeeb): ready-made buttons - check my PC, my connection, a website, proof for my ISP */
                // 28 Nov (Adeeb: fewer doors): the Full checkup card went - "Check my connection" above runs it
                y = PaintFrontDoor(g, x, y, w); OvLap("front");   /* the problem tiles (FullView.Case.cs) */

                // first open: Simple or Pro (asked once; Settings › General › Mode changes it)
                if (Cfg.Mode == "")
                {
                    g.DrawString(Kit.Sent("HOW WOULD YOU LIKE ADEEBOMETER?"), Draw.fTiny, muted, x, y); y += 22 * S;
                    var opts = new[] {
                        new[] { "simple", "Simple", L.T("The everyday pages: Home, My Internet, My PC, the Toolbox and Learn.") },
                        new[] { "pro", "Pro", L.T("Every page: also History, My Apps, My Security and AI & Agents.") } };
                    float ow = (w - 12 * S) / 2, oh = 84 * S;
                    for (int i = 0; i < 2; i++)
                    {
                        var orr = new RectangleF(x + i * (ow + 12 * S), y, ow, oh);
                        Theme.Fill(g, orr, 12 * S, i == 0 ? Theme.BlueSoft : Theme.Soft); Theme.Stroke(g, orr, 12 * S, i == 0 ? Theme.Blue : Theme.Line, i == 0 ? 2 : 1);
                        g.DrawString(L.T(opts[i][1]), Draw.fHead, ink, orr.X + 18 * S, orr.Y + 12 * S);
                        g.DrawString(L.T(opts[i][2]), Draw.fBody, muted, new RectangleF(orr.X + 18 * S, orr.Y + 40 * S, orr.Width - 36 * S, 40 * S));
                        string m = opts[i][0]; ActNamed(overviewCanvas, orr, delegate { SetModeTo(m); }, L.T(opts[i][1]));
                    }
                    y += oh + 8 * S;
                    g.DrawString(L.T("You can switch any time in Settings › General."), Draw.fSmall, muted, x, y); y += 30 * S;
                }

                y = PaintSpeedCard(g, x, y, w); OvLap("speed");   /* the speed test: a gauge, the last result and the server (FullView.Speed.cs) */
                string normal = Baseline.Normal(Brain.NetKey, true);
                if (normal != "") { g.DrawString(normal, Draw.fSmall, muted, new RectangleF(x, y, w, 36 * S)); y += Draw.Measure(normal, Draw.fSmall, (int)w).Height + 8 * S; }
                if (Cfg.Details)
                {
                    string raw = "Adapter " + adapter + "  ·  IP " + ip + "  ·  gateway " + gate + "  ·  DNS " + dnsSrv + (mtu > 0 ? "  ·  MTU " + mtu : "") + (vpn ? "  ·  VPN " + vpnName : "") + "  ·  jitter " + ms(M.NetPing.Jitter(10)) + "  ·  router worst " + ms(M.GwPing.Max(12));
                    float rh = Draw.Measure(raw, Draw.fMonoS, (int)w).Height;
                    g.DrawString(raw, Draw.fMonoS, muted, new RectangleF(x, y, w, rh + 4)); y += rh + 10 * S;
                }
                y += 10 * S;


                // a Windows update that lines up with a lasting slowdown (only when strong and still there)
                string ub = UpdateBreak.Strong; OvLap("fix");
                if (ub != "")
                {
                    var ur = new RectangleF(x, y, w, 34 * S); Theme.Fill(g, ur, 10 * S, Theme.LvSoft(1));
                    using (var tb = new SolidBrush(Theme.LvText(1))) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(ub + "  ›", Draw.fBodyB, tb, new RectangleF(x + 14 * S, y + 8 * S, w - 28 * S, 20 * S), nw);
                    ActNamed(overviewCanvas, ur, delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); OpenTool("winupdate"); }, ub); y += 44 * S;
                }
                // 28 Nov (Adeeb): "Needs attention" is gone from Home - the verdict on top already says what's wrong now, and every
                // event is in History › What changed. A watched host that's down still shows here (it's yours to act on).
                int watching; y = PaintWatch(g, x, y, w, out watching); OvLap("watch");
                if (watching > 0) y += 14 * S;

                // your week, everything together (only once there's a record)
                y = PaintWeek(g, x, y, w); OvLap("week");

                // today
                string today = L.T("Used today on this network: ") + Usage.Mb(Usage.Today(Brain.NetKey));   /* QA 29 Nov CORE-L1: both lines translated */
                string lastCall = ""; lock (Calls.Summaries) if (Calls.Summaries.Count > 0) lastCall = string.Format(L.T("Last call ({0}): {1}"), Calls.Summaries[0][0], Calls.Summaries[0][1]);
                g.DrawString(Kit.Sent("TODAY"), Draw.fTiny, muted, x, y); y += 22 * S;
                g.DrawString(today, Draw.fBody, sub, x, y); y += 24 * S;
                if (lastCall != "") { float lh = Draw.Measure(lastCall, Draw.fBody, (int)w).Height; g.DrawString(lastCall, Draw.fBody, sub, new RectangleF(x, y, w, lh + 4)); y += lh + 8 * S; }
                y += 14 * S;

                // where things live: big-icon tiles with a live line (FullView.Gateway.cs)
                y = PaintOutlookBody(g, overviewCanvas, x, y, w, false) + 10 * S; OvLap("outlook");   /* the Outlook lives on Home now (22 Nov) */
                y = PaintGateway(g, x, y, w); OvLap("gateway");
                g.DrawString(L.T("Ctrl+K jumps to anything.   Extra numbers for engineers: Settings > General."), Draw.fSmall, muted, x, y); y += 30 * S;
            }
            var need = new Size(0, (int)(y + 20 * S));
            SetNeed(overviewCanvas, need);
        }
    }
}
