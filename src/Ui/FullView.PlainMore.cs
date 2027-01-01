// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 25 Dec (Adeeb: "streaming and all other pages should get the same treatment"): the Summary of Streaming, Sports, Markets, Gamer and
    // AI & Agents - the same page and layout as My PC's (FullView.Plain.cs): one sentence, four cards, lines that open the tab behind them.
    // Only what is measured, kept or already fetched is said; a section that is off says so and carries its one "Turn it on".
    sealed partial class FullView
    {
        // a check that is about the next minutes ("Going live?"): its last answer while it still counts, and the button that runs it
        SayRow ReadyRow(string page)
        {
            var c = ReadyCards[page][0]; double hours; if (!double.TryParse(c[4], NumberStyles.Float, CultureInfo.InvariantCulture, out hours)) hours = 2;
            var t = SectionSay.Ready(c[0], c[1], c[2], c[3], c.Skip(5).ToArray(), id => ToolMemory.Latest(id, hours * 60), hours); string run = "run:" + c[3];
            return new SayRow { Icon = c[2], Lv = !t.Known || t.Info ? 3 : t.Lv, Head = L.T(c[1]), Line = !t.Known ? L.T("Run the check before you start - it takes a few seconds.") : (t.Lv == 0 && !t.Info ? L.T("Nothing to do") : SectionSay.Brief(t.Line)) + "  \u00b7  " + Checkups.Ago(t.At), Btn = L.T(t.Known ? "Check again" : "Check"), Go = delegate { FixGo(run); } };
        }
        static SayCard Card(string icon, string name, string word, string line, string num, int lv, Action go) { return new SayCard { Icon = icon, Name = L.T(name), Word = word, Line = line, Num = num, Lv = lv, Go = go }; }
        static string NotYet { get { return L.T("Not measured yet"); } }

        // ---------- is this PC up to it? (PcFit) - the numbers the app already has, and what the soft run kept
        DateTime restartAt = DateTime.MinValue; bool restartDue;
        List<PcFit.Find> PcFinds(string use)
        {
            var s = snap; var x = new PcFit.In { Playing = use == "game" && GamePing.Me.Playing != null, Mem = s.Mem }; lock (M.L) x.Cpu = M.Cpu.Avg(10);
            if (s.Busiest != null && s.Busiest.Named) x.CpuTop = L.T(s.Busiest.Name); if (s.TopMem.Count > 0) x.MemTop = s.TopMem[0].Name;
            var pf = s.Sit == null ? null : s.Sit.Worst(Situation.Part.Pc); x.DiskSlow = pf != null && pf.K == Situation.Kind.Disk && s.Path.Length > 0 && (s.Path[0] == 1 || s.Path[0] == 2);
            var gs = GpuNow.Last; if (gs != null && gs.Real && Clock.Age(gs.At).TotalSeconds < 30) { x.GpuBusy = gs.Busy; x.GpuMem = gs.Integrated ? double.NaN : gs.MemPct(); x.GpuHot = gs.Hot(); var top = gs.Apps.OrderByDescending(a => a.Busy).FirstOrDefault(); if (top != null) x.GpuTop = top.Name; }
            var ps = SystemInformation.PowerStatus; bool has = ps.BatteryLifePercent >= 0 && ps.BatteryLifePercent <= 1 && (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown;
            if (has) { x.Battery = ps.BatteryLifePercent * 100; x.Unplugged = ps.PowerLineStatus == PowerLineStatus.Offline; x.Saver = PcKnows.SaverOn(); }
            if (Clock.Mono >= restartAt) { restartAt = Clock.Mono.AddMinutes(2); restartDue = HwSpecs.RestartDue(); } x.Restart = restartDue;
            x.Parts = ToolMemory.Level(ToolMemory.Latest("fullspeed", ToolMemory.View)); x.Clock = ToolMemory.Level(ToolMemory.Latest("clock", 2 * 1440)); return CapMem(PcFit.Judge(use, x), pf != null && (pf.K == Situation.Kind.Memory) && s.Path.Length > 0 && s.Path[0] == 2);
        }
        // memory is red only when the judge says this PC struggles because of it: 91% that nobody feels is worth a look, as on Home
        internal static List<PcFit.Find> CapMem(List<PcFit.Find> l, bool judgedRed)
        {
            if (!judgedRed) foreach (var f in l) if (f.Id == "mem" && f.Lv == 2) f.Lv = 1;
            return l.OrderBy(f => f.Soft ? 1 : 0).ThenByDescending(f => f.Lv).ToList();
        }
        static string FindLine(PcFit.Find f) { return f.App == "" ? L.T(f.Line) : L.F(f.Line, f.App); }
        Action FindGo(PcFit.Find f) { string go = f.Go; return delegate { if (go.StartsWith("tool:", StringComparison.Ordinal)) FixGo(go); else GoTab(go); }; }
        // the plate says both: the weaker of the two leads, and the other is named in the line under it
        SayRow WithPc(SayRow net, string use)
        {
            var f = PcFinds(use).FirstOrDefault(z => !z.Soft); double cpu; lock (M.L) cpu = M.Cpu.Avg(10);
            if (PcFit.PcLeads(net.Lv, f)) return new SayRow { Lv = f.Lv, Head = L.T(f.Head), Line = FindLine(f) + (net.Lv == 0 ? "  \u00b7  " + L.T("Your internet is ready.") : ""), Btn = L.T("Show me"), Go = FindGo(f) };
            if (f == null && !double.IsNaN(cpu) && !(snap.Path.Length > 0 && snap.Path[0] > 0 && snap.Path[0] < 3)) net.Line = (net.Line == "" ? "" : net.Line + "  \u00b7  ") + L.T("Your PC is ready."); return net;
        }
        List<SayCard> BothCards(List<SayCard> net, string use)
        {
            foreach (var c in net) c.Group = "Your internet"; var f = PcFinds(use); Func<string[], int> lvOf = ids => f.Where(z => !z.Soft && Array.IndexOf(ids, z.Id) >= 0).Select(z => z.Lv).DefaultIfEmpty(0).Max();
            var pc = CardsPc(); double cpu; lock (M.L) cpu = M.Cpu.Avg(10); int cl = lvOf(new[] { "cpu" }), ml = lvOf(new[] { "mem" });
            var p = pc[0]; bool heldPc = p.Lv == 1 || p.Lv == 2; p.Lv = double.IsNaN(cpu) ? 3 : cl > 0 ? cl : heldPc ? 1 : 0; if (cl > 0) p.Word = L.T(cl == 2 ? "Very busy" : "Busy"); else if (!heldPc && !double.IsNaN(cpu)) { p.Word = L.T(cpu >= 40 ? "Fine for now" : "Plenty of room"); p.Num = Draw.Fmt(cpu, "0", "%"); p.Bar = cpu / 100; }   /* 26 Dec: the plate's own 10-second reading - "Your PC is ready" stood over "Busy" */ var m = pc[1]; m.Lv = double.IsNaN(snap.Mem) ? 3 : ml;
            SayCard third;
            if (use == "trade") third = new SayCard { Icon = "clock", Name = L.T("Restart"), Word = L.T(restartDue ? "Waiting" : "None waiting"), Line = L.T("Windows restarts to finish updates."), Lv = restartDue ? 1 : 0, Go = delegate { GoTab("care"); } };
            else
            {
                var gs = GpuNow.Last; bool real = gs != null && gs.Real, no = !real || double.IsNaN(gs.Busy); int gl = lvOf(new[] { "gpu", "vram", "heat" });
                third = new SayCard { Icon = "gpu", Name = L.T("Graphics card"), Word = gs != null && !gs.Real ? L.T("None found") : no ? NotYet : L.T(gs.Hot() ? "Too hot" : gs.Busy >= 90 ? "Very busy" : gs.Busy >= 50 ? "Busy" : "Plenty of room"), Line = real ? gs.Name : "", Num = no ? "" : Draw.Fmt(gs.Busy, "0", "%"), Bar = no ? double.NaN : gs.Busy / 100, Lv = no ? 3 : gl, Go = delegate { GoTab("gpu"); } };
            }
            foreach (var c in new[] { p, m, third }) { c.Group = "Your PC"; net.Add(c); } return net;
        }
        List<SayRow> PcRows(string use) { return PcFinds(use).Take(4).Select(f => new SayRow { Icon = f.Icon, Lv = f.Lv, Head = L.T(f.Head), Line = FindLine(f), Go = FindGo(f) }).ToList(); }
        SayRow FeltRow() { return new SayRow { Icon = "question", Head = L.T("Did it feel slow?"), Line = L.T("Find out if it was the PC, the internet or the app."), Go = delegate { FixGo("tool:feltslow"); } }; }

        // ---------- the soft run's kept answers for these two sections, unpacked once each
        ToolMemory.Res dayStreamR, dayLineR; PageKeep.StreamDay dayStream; PageKeep.LineDay dayLine;
        PageKeep.StreamDay StreamKept() { var r = ToolMemory.Latest(PageKeep.Prefix + "stream", ToolMemory.View); if (r != dayStreamR) { dayStreamR = r; dayStream = PageKeep.Unrow<PageKeep.StreamDay>(r); } return dayStream; }
        PageKeep.LineDay LineKept() { var r = ToolMemory.Latest(PageKeep.Prefix + "line", ToolMemory.View); if (r != dayLineR) { dayLineR = r; dayLine = PageKeep.Unrow<PageKeep.LineDay>(r); } return dayLine == null || dayLine.Host != Cfg.TradeHost ? null : dayLine; }   /* another broker picked since: its line isn't this one */
        static string LineSay(PageKeep.LineDay d) { int lv = PageKeep.LineLv(d); return L.T(lv == 3 ? (d.Refused > 0 ? "Your broker refused" : "Couldn't find your broker") : d.Ms < 0 ? "Your broker didn't answer." : lv == 0 ? "Your broker answers quickly." : lv == 1 ? "Your broker answers a bit slowly." : "The line to your broker is poor."); }
        string LineWhen(PageKeep.LineDay d) { return (d.Ms >= 0 ? d.Ms.ToString("0", CultureInfo.CurrentCulture) + " ms  \u00b7  " : "") + L.F("Checked {0}", Checkups.Ago(dayLineR.At)); }
        // the most your internet is known to carry: this window's speed test, or the busiest minute of the week (which can only be too low)
        double CanCarry(out bool tested) { var sp = SpeedTest.Last; tested = sp != null && sp.Down > 0; if (tested) return sp.Down; var d = StreamKept(); return d != null && d.Best >= 8 ? d.Best : double.NaN; }
        static bool EveningsKnown(PageKeep.StreamDay d) { return d != null && d.EvMin >= 60; }

        // ---------- Streaming
        static WatchKit.Session StreamNow() { lock (Streams.k) return Streams.Now == null || Streams.Now.S == null ? null : Streams.Now.S.Copy(); }
        SayRow HeadStream()
        {
            if (!Cfg.Streams) return new SayRow { Head = L.T("Watching your streams is off."), Line = L.T("Turn it on and it notices what plays, and who caused each dip."), Btn = L.T("Turn it on"), Go = delegate { Cfg.Streams = true; Cfg.Save(); sumCanvas.Invalidate(); } };
            var n = StreamNow(); string btn = L.T("Can I stream 4K?"); Action go = delegate { FixGo("run:speedtest"); };
            if (n != null)
            {
                var d = n.Dips.LastOrDefault(); if (d != null && (DateTime.Now - d.T).TotalMinutes < 3) return new SayRow { Lv = 1, Head = L.F("{0} just dipped.", n.What), Line = L.T(WatchKit.BlameName(d.Blame, Streams.FarName)), Btn = L.T("Show me"), Go = delegate { GoTab("stream"); } };
                return new SayRow { Lv = Heard(n) ? 0 : 3, Head = L.F(Heard(n) ? "{0} is playing smoothly." : "{0} is playing.", n.What), Line = n.Dips.Count > 0 ? Count1(n.Dips.Count, "It dipped once so far.", "It dipped {0} times so far.") : "", Btn = L.T("Show me"), Go = delegate { GoTab("stream"); } };
            }
            var last = WatchKit.Recent("stream").FirstOrDefault(); if (last == null) return new SayRow { Head = L.T("Nothing is playing."), Line = L.T("Play something and it is noticed by itself."), Btn = btn, Go = go };
            return new SayRow { Lv = last.Dips.Count > 0 ? 1 : Heard(last) ? 0 : 3, Head = last.Dips.Count > 0 ? Count1(last.Dips.Count, "Your last stream dipped once.", "Your last stream dipped {0} times.") : L.T(Heard(last) ? "Your last stream was smooth." : "Nothing is playing."), Line = last.What + ", " + MsWhen(last.Start), Btn = btn, Go = go };
        }
        SayCard FilmCard() { bool tested; double d = CanCarry(out tested); bool no = double.IsNaN(d); return Card("play", "Picture", no ? NotYet : d >= 25 ? "4K" : d >= 8 ? "HD" : L.T("Low"), no ? L.T("A speed test tells.") : L.T(tested ? "The best your internet can carry." : "What your internet carried this week."), no ? "" : Draw.Fmt(d, d < 10 ? "0.0" : "0", " Mb/s"), no || snap.Offline ? 3 : d >= 8 ? 0 : 1, delegate { FixGo("run:speedtest"); }); }
        List<SayCard> CardsStream()
        {
            var all = WatchKit.Recent("stream"); var week = all.Where(s => s.Start >= DateTime.Now.AddDays(-7)).ToList(); var last = all.FirstOrDefault(); Action go = delegate { GoTab("stream"); }; int dips = week.Sum(s => s.Dips.Count);
            var why = week.SelectMany(s => s.Dips).GroupBy(d => d.Blame).OrderByDescending(z => z.Count()).FirstOrDefault(); var sc = StreamCheck.Last;
            return new List<SayCard> { FilmCard(),
                Card("camera", "This week", week.Count == 0 ? L.T("Nothing yet") : Count1(week.Count, "One stream", "{0} streams"), week.Count == 0 ? "" : dips == 0 ? L.T(week.Any(Heard) ? "No dips." : "Not measured") : Count1(dips, "One dip", "{0} dips"), "", week.Count == 0 || dips == 0 && !week.Any(Heard) ? 3 : dips > 0 ? 1 : 0, go),
                Card("bulb", "Usual cause", why == null ? L.T(week.Count > 0 && !week.Any(Heard) ? "Not measured" : "None") : L.T(WatchKit.BlameName(why.Key, Streams.FarName)), why == null ? (week.Any(Heard) ? L.T("Nothing dipped this week.") : "") : L.T("Who caused most dips."), "", why == null ? 3 : 1, go),
                Card("internet", "Your stream link", sc == null ? L.T("Not tested") : L.T(sc.Verdict), sc == null ? L.T("Paste a link to test it.") : MsWhen(sc.When), "", sc == null || sc.Score < 0 ? 3 : sc.Score >= 80 ? 0 : sc.Score >= 55 ? 1 : 2, delegate { GoTab("strcheck"); }) };
        }
        List<SayRow> RowsStream()
        {
            var rows = new List<SayRow> { ReadyRow("stream") };
            foreach (var s in WatchKit.Recent("stream").Take(4)) { string key = s.Start.Ticks.ToString(CultureInfo.InvariantCulture); rows.Add(new SayRow { Icon = "play", Lv = s.Dips.Count > 0 ? 1 : Heard(s) ? 0 : 3, Head = s.What, Line = MsWhen(s.Start) + "  \u00b7  " + Dur(s.Length) + "  \u00b7  " + TallyText(s), Go = delegate { streamSel = key; GoTab("stream"); streamCanvas.Invalidate(); } }); }
            rows.Add(new SayRow { Icon = "internet", Head = L.T("Test a stream link"), Line = L.T("Which quality will play, and how to make it better."), Go = delegate { GoTab("strcheck"); } });
            return rows;
        }

        // ---------- Gamer
        string GameNow(Game gm, out int lv) { lv = 3; var b = GamePing.Me.Best(gm); double v = b == null ? double.NaN : GameStat.Avg(GamePing.Me.Stat(gm.Id, b).Recent(10)); if (double.IsNaN(v)) return ""; lv = v > 120 ? 2 : v > 70 ? 1 : 0; return Ms(v) + " ms"; }   /* the page's own colours */
        SayRow HeadGamer() { return WithPc(HeadGamerNet(), "game"); }
        SayRow HeadGamerNet()
        {
            if (snap.Offline) return HeadNet(); string id = GamePing.Me.Playing; var pg = id == null ? null : Games.All.FirstOrDefault(z => z.Id == id); Action page = delegate { GoTab("gamer"); };
            if (pg != null) { int lv; string ms = GameNow(pg, out lv); return new SayRow { Lv = lv, Head = L.F(lv == 0 ? "{0} is running well." : lv == 1 ? "{0} has a small delay." : lv == 2 ? "{0} is lagging." : "You're playing {0}.", pg.Name), Line = ms, Btn = L.T("Show me"), Go = page }; }
            var s = snap; int g = GameLv(SumPing(s), s.Jitter, SumLoss(s)); bool win = WinUpdating(HudBackground());
            if (g == 0 && (win || LineBusy(s))) return new SayRow { Lv = 1, Head = L.T("Wait a moment before you play."), Line = L.T(win ? "Windows is installing updates." : "Something is using your internet."), Btn = L.T("Get ready to play"), Go = delegate { FixGo("run:prematch"); } };   /* as Your games says */
            return new SayRow { Lv = g, Head = g == 3 ? NotKnownSay(s) : L.T(g == 0 ? "Ready to play." : g == 1 ? "Fine for most games." : "Games will lag right now."), Line = L.T(g == 0 ? "Your internet answers fast and steady." : g == 1 ? "Fast shooters may feel a little slow." : g == 2 ? "Your internet is too slow or loses too much." : ""), Btn = L.T("Get ready to play"), Go = delegate { FixGo("run:prematch"); } };
        }
        List<SayCard> CardsGamer() { return BothCards(CardsGamerNet(), "game"); }
        List<SayCard> CardsGamerNet()
        {
            var s = snap; double p = s.Offline ? double.NaN : SumPing(s), j = s.Offline ? double.NaN : s.Jitter; Action page = delegate { GoTab("gamer"); }; List<Spike> sp; lock (GamePing.Me.Spikes) sp = GamePing.Me.Spikes.Where(z => z.T >= DateTime.Today).ToList(); int mon = Games.MonitoredCount();
            double lost = s.Offline ? double.NaN : SumLoss(s); int ll = double.IsNaN(lost) || lost < 1 ? 0 : lost < 3 ? 1 : 2;   /* lost packets are lag too: "Steady" stood over 5% lost */
            return new List<SayCard> {
                Card("clock", "Delay", double.IsNaN(p) ? NotYet : L.T(p < 60 ? "Quick" : p < 150 ? "A bit slow" : "Slow"), L.T("How long a move takes to arrive."), double.IsNaN(p) ? "" : Draw.Fmt(Math.Round(p / 2) * 2, "0", " ms"), double.IsNaN(p) ? 3 : p < 60 ? 0 : p < 150 ? 1 : 2, page),
                Card("pulse", "Steady", ll > 0 ? L.T(ll == 2 ? "Too much lost" : "A little lost") : double.IsNaN(j) ? NotYet : L.T(j < 20 ? "Steady" : "It jumps around"), L.T("Jumps feel like lag."), double.IsNaN(j) ? "" : Draw.Fmt(Math.Round(j / 2) * 2, "0", " ms"), ll == 2 ? 2 : double.IsNaN(j) ? (ll == 1 ? 1 : 3) : j < 20 ? ll : 1, page),
                Card("bolt", "Lag spikes", sp.Count == 0 ? L.T("None today") : Count1(sp.Count, "One today", "{0} today"), sp.Count == 0 ? "" : sp[0].Blame, "", sp.Count > 0 ? 1 : mon > 0 ? 0 : 3, page) };
        }
        List<SayRow> RowsGamer()
        {
            var rows = PcRows("game"); var mon = Games.Monitored(); foreach (var gm in Games.All.Where(z => mon.Contains(z.Id)).Take(4)) { int lv; string ms = GameNow(gm, out lv); rows.Add(new SayRow { Icon = "game", Lv = lv, Head = gm.Name, Line = ms == "" ? NotYet : L.T(lv == 0 ? "Quick enough for fast games." : lv == 1 ? "A small delay." : "You will feel a delay."), Num = ms, Go = delegate { GoTab("gamer"); } }); }
            rows.Add(ReadyRow("gamer")); rows.Add(new SayRow { Icon = "traffic", Head = L.T("Does a download make you lag?"), Line = L.T("Tests your line while it is busy."), Go = delegate { FixGo("tool:bloat"); } }); rows.Add(new SayRow { Icon = "gpu", Head = L.T("Is it the graphics card?"), Line = L.T("Its heat, memory and how hard it works."), Go = delegate { GoTab("gpu"); } }); rows.Add(FeltRow());
            return rows;
        }

        // ---------- Sports
        static string SpSay(Sports.Game m) { return m.State == "live" || m.State == "done" ? m.Home + " " + m.HomeScore + " - " + m.AwayScore + " " + m.Away : m.Home + " " + L.T("vs") + " " + m.Away; }
        static string SpWhen(Sports.Game m) { return m.State == "live" ? L.T("Live") + (m.Detail != "" ? "  \u00b7  " + m.Detail : "") : m.State == "done" ? L.T("Finished") : m.State == "off" ? OffWord(m) : m.StartUtc == DateTime.MinValue ? "" : m.StartUtc.ToLocalTime().ToString(Draw.Loc(m.StartUtc.ToLocalTime().Date == DateTime.Today ? "HH:mm" : "ddd HH:mm"), CultureInfo.CurrentCulture); }
        SayRow HeadSports()
        {
            if (!Cfg.Sports || Policy.NoOnline) return new SayRow { Head = L.T(Policy.NoOnline ? "Scores are off on this PC." : "Scores are off."), Line = L.T(Policy.NoOnline ? "Your IT team turned online lookups off." : "Turn them on to see your teams here. Fetched only while Scores is open."), Btn = Policy.NoOnline ? "" : L.T("Turn it on"), Go = delegate { Cfg.Sports = true; Cfg.Save(); sumCanvas.Invalidate(); } };
            List<Sports.Game> games; lock (Sports.k) games = Sports.Games.ToList(); var teams = Sports.Teams(); Action scores = delegate { GoTab("sports"); };
            bool failed; lock (Sports.k) failed = Sports.Note.Count > 0 && Sports.FeedAt.Count == 0; if (failed) return new SayRow { Head = L.T("The scores couldn't be reached."), Line = L.T("It tries again in 5 minutes."), Btn = L.T("See the scores"), Go = scores };
            if (teams.Count == 0) return new SayRow { Head = L.T("Pick your teams."), Line = L.T("Their next game shows up here."), Btn = L.T("Follow a team..."), Go = AskTeams };
            var n = SpNext(games); if (n != null) return new SayRow { Lv = 0, Head = SpSay(n), Line = SpWhen(n), Btn = L.T("See the scores"), Go = scores };
            var done = games.Where(z => z.State == "done" && Sports.Mine(z)).OrderByDescending(z => z.StartUtc).FirstOrDefault(); if (done != null) return new SayRow { Lv = 0, Head = SpSay(done), Line = SpWhen(done), Btn = L.T("See the scores"), Go = scores };
            return new SayRow { Head = L.T(SpNotYet() ? "Looking for today's games..." : "Your teams don't play today."), Line = string.Join(", ", teams.Take(4)), Btn = L.T("See the scores"), Go = scores };
        }
        List<SayRow> RowsSports()
        {
            var rows = new List<SayRow>(); List<Sports.Game> g; List<Sports.Story> st; lock (Sports.k) { g = Sports.Games.ToList(); st = Sports.Stories.ToList(); }
            if (Cfg.Sports && !Policy.NoOnline)
            {
                foreach (var m in g.OrderBy(z => Sports.Mine(z) ? 0 : 1).ThenBy(z => z.State == "live" ? 0 : z.State == "soon" ? 1 : 2).ThenBy(z => z.StartUtc).Take(4)) rows.Add(new SayRow { Icon = Sports.Mine(m) ? "star" : "play", Lv = m.State == "live" ? 0 : 3, Head = SpSay(m), Line = SpWhen(m) + (m.League != "" ? "  \u00b7  " + m.League : ""), Go = delegate { GoTab("sports"); } });
            }
            rows.Add(new SayRow { Icon = "play", Head = L.T("Will the match play smoothly?"), Line = L.T("Test your stream link before it starts."), Go = delegate { GoTab("strcheck"); } });
            return rows;
        }

        // ---------- Streaming & sports, one section: what plays now first, then your team, then the last stream
        // 25 Dec (Adeeb: "shouldn't stream check be the priority"): whether a stream will play comes first, the scores after
        SayRow HeadWatch() { return WithPc(HeadWatchNet(), "video"); }
        SayRow HeadWatchNet()
        {
            var line = HeadNet(); if (snap.Offline) return line; if (Cfg.Streams && !Cfg.Off("stream") && StreamNow() != null) return HeadStream();
            if (line.Lv == 2) return line;   /* what a speed test found this morning says nothing while the internet has a problem */
            bool tested; double d = CanCarry(out tested); var k = StreamKept(); bool ev = EveningsKnown(k), slow = ev && k.EvBad * 100 >= k.EvMin * 5; Action chk = delegate { GoTab("strcheck"); }; string btn = L.T("Check a stream");
            string when = !ev ? "" : L.T(slow ? "Your evenings are often slow, so a film may stop." : "Your evenings run smoothly.");
            if (double.IsNaN(d)) return ev ? new SayRow { Lv = slow ? 1 : 0, Head = L.T(slow ? "Streams may stop in the evening." : "Your evenings are good for streaming."), Line = L.T("A speed test tells the best picture."), Btn = btn, Go = chk } : new SayRow { Head = L.T("Your streaming hasn't been checked yet."), Line = L.T("It is checked by itself once a day."), Btn = btn, Go = chk };
            return new SayRow { Lv = d < 8 || slow ? 1 : 0, Head = L.T(d >= 25 ? "Your internet is ready for 4K." : d >= 8 ? "Your internet is ready for HD." : "Your internet is slow for video."), Line = when, Btn = btn, Go = chk };
        }
        List<SayCard> CardsWatch() { return BothCards(CardsWatchNet(), "video"); }
        List<SayCard> CardsWatchNet()
        {
 var a = CardsStream(); return new List<SayCard> { a[0], EveningCard(), a[3] };   /* the picture, the evenings, your stream link, this week's dips */
        }
        SayCard EveningCard() { var k = StreamKept(); bool no = !EveningsKnown(k); int pct = no ? 0 : (int)Math.Round(100.0 * k.EvBad / k.EvMin); return Card("clock", "Evenings", no ? NotYet : L.T(pct < 2 ? "Smooth" : pct < 5 ? "Mostly smooth" : "Often slow"), no ? "" : L.T("6 to 11 pm, the last week."), no || pct < 1 ? "" : L.F("{0}% slow", pct), no ? 3 : pct < 5 ? 0 : 1, delegate { GoTab("replay"); }); }
        List<SayRow> RowsWatch()
        {
            var rows = PcRows("video"); var k = StreamKept();
            if (k != null && k.Tried > 0) rows.Add(new SayRow { Icon = "server", Lv = k.Ms < 0 ? 2 : k.Lost > 0 || k.Ms > 150 ? 1 : 0, Head = L.T(k.Ms < 0 ? "Your stream's server doesn't answer." : k.Ms > 150 ? "Your stream's server answers slowly." : k.Lost > 0 ? "Your stream's server didn't answer every time." : "Your stream's server answers quickly."), Line = k.Host + "  \u00b7  " + L.F("Checked {0}", Checkups.Ago(dayStreamR.At)), Num = k.Ms < 0 ? "" : k.Ms.ToString("0", CultureInfo.CurrentCulture) + " ms", Go = delegate { GoTab("strcheck"); } });
            rows.Add(new SayRow { Icon = "internet", Head = L.T("Test a stream link"), Line = L.T("Which quality will play, and how to make it better."), Btn = L.T("Test"), Go = delegate { GoTab("strcheck"); } });
            if (!Cfg.Off("stream"))
            {
                rows.Add(ReadyRow("stream")); var st = HeadStream(); if (!Cfg.Streams) rows.Add(new SayRow { Icon = "play", Head = st.Head, Line = st.Line, Btn = st.Btn, Go = st.Go }); rows.AddRange(RowsStream().Where(r => r.Icon == "play").Take(2));
            }
            if (!Cfg.Off("sports"))
            {
                var sp = HeadSports(); rows.Add(new SayRow { Icon = "star", Head = sp.Head, Line = sp.Line, Btn = Cfg.Sports && Sports.Teams().Count > 0 ? "" : sp.Btn, Go = sp.Go });
                rows.AddRange(RowsSports().Where(r => r.Btn == "" && r.Icon != "play" && r.Head != sp.Head || r.Line.StartsWith(L.T("Live"), StringComparison.Ordinal)).Take(2));
            }
            rows.Add(FeltRow()); return rows;
        }

        // ---------- Markets (numbers only, never advice: no level, no colour that says good or bad)
        SayRow HeadTrade() { return WithPc(HeadTradeNet(), "trade"); }
        SayRow HeadTradeNet()
        {
            // 25 Dec (Adeeb: "and for market the line check"): the line to your broker first, the market's hours and prices after
            Action page = delegate { GoTab("trline"); }, look = delegate { LineCheck.Check(null, M); GoTab("trline"); };
            if (snap.Offline) return HeadNet();   /* before the broker: with no connection there is nothing to pick for (26 Dec) */
            if (Cfg.TradeHost == "") return new SayRow { Head = L.T("Pick your broker."), Line = L.T("Its line is then checked by itself once a day."), Btn = L.T("Pick your broker"), Go = page };
            var r = LineNow(); string b = BrokerName(Cfg.TradeHost); if (LineCheck.Checking) return new SayRow { Head = L.T("Checking your line..."), Line = b };
            if (r.Score >= 0) return new SayRow { Lv = r.Score >= 80 ? 0 : r.Score >= 55 ? 1 : 2, Head = L.T(r.Verdict), Line = L.T(r.Line), Btn = L.T("Show me"), Go = page };
            var line = HeadNet(); if (line.Lv == 2) return line; var d = LineKept(); if (d == null) return new SayRow { Head = L.T("Your line hasn't been checked yet."), Line = b, Btn = L.T("Check my line"), Go = look };
            return new SayRow { Lv = PageKeep.LineLv(d), Head = LineSay(d), Line = b + "  \u00b7  " + LineWhen(d), Btn = L.T("Check again"), Go = look };
        }
        SayRow MarketSay()
        {
            var ex = MarketData.Exchanges.FirstOrDefault(e => e.Name == MyMarket.Current.Exchange); string st = ex == null ? "unknown" : MarketData.State(ex, DateTime.UtcNow); var ns = ex == null ? null : MarketData.NextSession(ex, DateTime.UtcNow); string name = ex == null ? "" : L.T(ex.Name);
            string head = st == "open" ? L.F("{0} is open.", name) : st == "lunch" ? L.F("{0} is on its lunch break.", name) : st == "closed" ? L.F("{0} is closed.", name) : L.T("Your markets."), line = ns == null ? "" : st == "open" ? L.F("Closes at {0}, your time.", MsWhen(ns.Item2)) : L.F("Opens {0}, your time.", ns.Item1.ToString(Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture));
            bool off = !Cfg.TradeFx && !Policy.NoOnline; return new SayRow { Lv = st == "open" ? 0 : 3, Head = head, Line = line, Btn = off ? L.T("Turn on prices") : L.T("See the prices"), Go = off ? (Action)delegate { Cfg.TradeFx = true; Cfg.Save(); MarketsFetch(""); sumCanvas.Invalidate(); } : delegate { GoTab("trade"); } };
        }
        List<SayCard> CardsTrade() { return BothCards(CardsTradeNet(), "trade"); }
        List<SayCard> CardsTradeNet()
        {
            var l = new List<SayCard>(); var r = LineNow(); var d = r.Score < 0 ? LineKept() : null; int dl = PageKeep.LineLv(d);
            l.Add(Card("pulse", "Your line", r.Score >= 0 ? L.T(r.Verdict) : d == null ? L.T("Not checked yet") : L.T(dl == 0 ? "Quick" : dl == 1 ? "A bit slow" : dl == 2 ? "Poor" : "No answer"), L.T("Between you and your broker."), d == null || d.Ms < 0 ? "" : d.Ms.ToString("0", CultureInfo.CurrentCulture) + " ms", r.Score < 0 ? dl : r.Score >= 80 ? 0 : r.Score >= 55 ? 1 : 2, delegate { GoTab("trline"); }));
            // 25 Dec (Adeeb: "they look unrelated to our app"): four things about the connection - prices are on their own tab
            var s = snap; double loss = s.Offline ? double.NaN : SumLoss(s); var wk = WatchKit.Recent("trade").Where(z => z.Start >= DateTime.Now.AddDays(-7)).ToList(); int dips = wk.Sum(z => z.Dips.Count); Action page = delegate { GoTab("trline"); };
            l.Add(Card("pulse", "Steady", double.IsNaN(loss) ? NotYet : L.T(loss < 1 ? "Nothing lost" : loss < 3 ? "A little lost" : "Too much lost"), L.T("A lost piece holds an order up."), "", double.IsNaN(loss) ? 3 : loss < 1 ? 0 : loss < 3 ? 1 : 2, delegate { GoTab("link"); }));
            l.Add(Card("time", "This week", wk.Count == 0 ? L.T("Nothing yet") : dips == 0 ? L.T(wk.Any(Heard) ? "No dips." : "Not measured") : Count1(dips, "One dip", "{0} dips"), wk.Count == 0 ? L.T("Not watched yet.") : "", "", wk.Count == 0 || dips == 0 && !wk.Any(Heard) ? 3 : dips > 0 ? 1 : 0, page));
            return l;
        }
        List<SayRow> RowsTrade()
        {
            var rows = PcRows("trade"); rows.Add(ReadyRow("trade")); var mk = MarketSay(); mk.Icon = "clock"; mk.Lv = 3; mk.Btn = ""; mk.Go = delegate { MkGo("world"); }; if (mk.Line != "") rows.Add(mk);   /* no exchange known for this market: nothing to say */
            rows.Add(new SayRow { Icon = "traffic", Head = L.T("Does a download slow your orders?"), Line = L.T("Tests your line while it is busy."), Go = delegate { FixGo("tool:bloat"); } });
            rows.Add(new SayRow { Icon = "chart", Head = L.T("Prices"), Line = L.T("Your companies, currencies and the world's markets."), Go = delegate { GoTab("trade"); } }); rows.Add(FeltRow());
            rows.Add(new SayRow { Icon = "calc", Head = L.T("Your money"), Line = L.T("How savings grow, rates and prices."), Go = delegate { GoTab("trsave"); } });
            return rows;
        }

        // ---------- AI & Agents
        void AiShow(string part) { aiTab = part; GoTab("ai"); aiCanvas.AutoScrollPosition = Point.Empty; aiCanvas.Invalidate(); }
        SayRow HeadAi()
        {
            if (!Cfg.AgentWatch) return new SayRow { Head = L.T("Watching AI agents is off."), Line = L.T("Turn it on to see which are running and what they use."), Btn = L.T("Turn it on"), Go = delegate { Cfg.AgentWatch = true; Cfg.Save(); sumCanvas.Invalidate(); } };
            var n = Agents.Current; if (n.At == DateTime.MinValue) return new SayRow { Head = L.T("Looking for AI agents...") }; int lv; string room = AiVerdict(n, out lv), bad = n.List.SelectMany(a => a.Problems).FirstOrDefault(); int c = n.List.Count;
            return new SayRow { Lv = bad != null ? 1 : lv, Head = c == 0 ? L.T("No AI agent is running.") : Count1(c, "One AI agent is running.", "{0} AI agents are running."), Line = bad ?? room, Btn = c == 0 ? "" : L.T("Show me"), Go = delegate { AiShow("agents"); } };
        }
        List<SayCard> CardsAi()
        {
            var n = Agents.Current; bool no = !Cfg.AgentWatch || n.At == DateTime.MinValue; int busy = n.List.Count(a => a.Status != "idle"), lv; AiVerdict(n, out lv); string wait = Cfg.AgentWatch ? NotYet : L.T("Off"); bool nc = no || double.IsNaN(n.AgentsCpu);
            return new List<SayCard> { Card("server", "Working now", no ? wait : busy == 0 ? L.T("None") : Count1(busy, "One agent", "{0} agents"), "", "", no || busy == 0 ? 3 : 0, delegate { AiShow("agents"); }),
                new SayCard { Icon = "cpu", Name = L.T("Processor"), Word = nc ? wait : L.T(n.AgentsCpu < 25 ? "Barely used" : n.AgentsCpu < 70 ? "Busy" : "Very busy"), Line = L.T("What agents use of it."), Num = nc ? "" : Draw.Fmt(n.AgentsCpu, "0", "%"), Bar = nc ? double.NaN : n.AgentsCpu / 100, Lv = nc ? 3 : 0, Go = delegate { AiShow("over"); } },
                Card("ram", "Memory", no ? wait : AiMem(n.AgentsMemMb), L.T("Held by agents."), "", no ? 3 : 0, delegate { AiShow("over"); }), Card("bolt", "Room for more", no ? wait : L.T(lv == 0 ? "Yes" : lv == 3 ? "Not measured yet" : "Not now"), "", "", no ? 3 : lv, delegate { AiShow("run"); }) };
        }
        List<SayRow> RowsAi()
        {
            var rows = new List<SayRow>(); foreach (var a in Agents.Current.List.OrderBy(z => z.Status == "idle" ? 1 : 0).Take(4)) rows.Add(new SayRow { Icon = "laptop", Lv = a.Problems.Count > 0 ? 1 : 3, Head = a.Name != "" ? a.Name : a.Agent, Line = a.Problems.Count > 0 ? a.Problems[0] : a.Status == "idle" ? L.T("Waiting") : L.T("Working"), Num = AiMem(a.MemMb), Go = delegate { AiShow("agents"); } });
            rows.Add(new SayRow { Icon = "clock", Head = L.T("What they did today"), Line = L.T("Each agent's hours and events."), Go = delegate { AiShow("act"); } }); rows.Add(new SayRow { Icon = "calc", Head = L.T("What they cost"), Line = L.T("Your plans and the power they use."), Go = delegate { AiShow("cost"); } }); rows.Add(new SayRow { Icon = "bolt", Head = L.T("Can this PC run more?"), Line = L.T("Which models fit, and how fast."), Go = delegate { AiShow("run"); } });
            return rows;
        }
    }
}
