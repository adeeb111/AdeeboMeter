// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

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
        SayCard FilmCard() { var sp = SpeedTest.Last; double d = sp == null || sp.Down <= 0 ? double.NaN : sp.Down; bool no = double.IsNaN(d); return Card("play", "Picture", no ? NotYet : d >= 25 ? "4K" : d >= 8 ? "HD" : L.T("Low"), no ? L.T("A speed test tells.") : L.T("The best your internet can carry."), no ? "" : Draw.Fmt(d, d < 10 ? "0.0" : "0", " Mb/s"), no ? 3 : d >= 8 ? 0 : 1, delegate { FixGo("run:speedtest"); }); }
        List<SayCard> CardsStream()
        {
            var all = WatchKit.Recent("stream"); var week = all.Where(s => s.Start >= DateTime.Now.AddDays(-7)).ToList(); var last = all.FirstOrDefault(); Action go = delegate { GoTab("stream"); }; int dips = week.Sum(s => s.Dips.Count);
            var why = week.SelectMany(s => s.Dips).GroupBy(d => d.Blame).OrderByDescending(z => z.Count()).FirstOrDefault(); var sc = StreamCheck.Last;
            return new List<SayCard> { FilmCard(),
                Card("camera", "This week", week.Count == 0 ? L.T("Nothing yet") : Count1(week.Count, "One stream", "{0} streams"), week.Count == 0 ? "" : dips == 0 ? L.T("No dips.") : Count1(dips, "One dip", "{0} dips"), "", week.Count == 0 ? 3 : dips > 0 ? 1 : 0, go),
                Card("bulb", "Usual cause", why == null ? L.T("None") : L.T(WatchKit.BlameName(why.Key, Streams.FarName)), why == null ? L.T("Nothing dipped this week.") : L.T("Who caused most dips."), "", why == null ? 3 : 1, go),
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
        SayRow HeadGamer()
        {
            string id = GamePing.Me.Playing; var pg = id == null ? null : Games.All.FirstOrDefault(z => z.Id == id); Action page = delegate { GoTab("gamer"); };
            if (pg != null) { int lv; string ms = GameNow(pg, out lv); return new SayRow { Lv = lv, Head = L.F(lv == 0 ? "{0} is running well." : lv == 1 ? "{0} has a small delay." : lv == 2 ? "{0} is lagging." : "You're playing {0}.", pg.Name), Line = ms, Btn = L.T("Show me"), Go = page }; }
            var s = snap; int g = s.Offline ? 2 : GameLv(SumPing(s), s.Jitter, SumLoss(s));
            return new SayRow { Lv = g, Head = L.T(s.Offline ? "You're offline." : g == 3 ? "Checking your internet..." : g == 0 ? "Ready to play." : g == 1 ? "Fine for most games." : "Games will lag right now."), Line = L.T(g == 0 ? "Your internet answers fast and steady." : g == 1 ? "Fast shooters may feel a little slow." : g == 2 ? "Your internet is too slow or loses too much." : ""), Btn = L.T("Get ready to play"), Go = delegate { FixGo("run:prematch"); } };
        }
        List<SayCard> CardsGamer()
        {
            var s = snap; double p = s.Offline ? double.NaN : SumPing(s), j = s.Offline ? double.NaN : s.Jitter; Action page = delegate { GoTab("gamer"); }; List<Spike> sp; lock (GamePing.Me.Spikes) sp = GamePing.Me.Spikes.Where(z => z.T >= DateTime.Today).ToList(); int mon = Games.MonitoredCount();
            return new List<SayCard> {
                Card("clock", "Delay", double.IsNaN(p) ? NotYet : L.T(p < 60 ? "Quick" : p < 150 ? "A bit slow" : "Slow"), L.T("How long a move takes to arrive."), double.IsNaN(p) ? "" : Draw.Fmt(Math.Round(p / 2) * 2, "0", " ms"), double.IsNaN(p) ? 3 : p < 60 ? 0 : p < 150 ? 1 : 2, page),
                Card("pulse", "Steady", double.IsNaN(j) ? NotYet : L.T(j < 20 ? "Steady" : "It jumps around"), L.T("Jumps feel like lag."), double.IsNaN(j) ? "" : Draw.Fmt(Math.Round(j / 2) * 2, "0", " ms"), double.IsNaN(j) ? 3 : j < 20 ? 0 : 1, page),
                Card("bolt", "Lag spikes", sp.Count == 0 ? L.T("None today") : Count1(sp.Count, "One today", "{0} today"), sp.Count == 0 ? "" : sp[0].Blame, "", sp.Count > 0 ? 1 : mon > 0 ? 0 : 3, page),
                Card("game", "Your games", mon == 0 ? L.T("None picked") : Count1(mon, "One game", "{0} games"), L.T(mon == 0 ? "Pick one to watch its delay." : "Watched while you play."), "", mon == 0 ? 3 : 0, page) };
        }
        List<SayRow> RowsGamer()
        {
            var rows = new List<SayRow>(); var mon = Games.Monitored(); foreach (var gm in Games.All.Where(z => mon.Contains(z.Id)).Take(4)) { int lv; string ms = GameNow(gm, out lv); rows.Add(new SayRow { Icon = "game", Lv = lv, Head = gm.Name, Line = ms == "" ? NotYet : L.T(lv == 0 ? "Quick enough for fast games." : lv == 1 ? "A small delay." : "You will feel a delay."), Num = ms, Go = delegate { GoTab("gamer"); } }); }
            rows.Add(ReadyRow("gamer")); rows.Add(new SayRow { Icon = "traffic", Head = L.T("Does a download make you lag?"), Line = L.T("Tests your line while it is busy."), Go = delegate { FixGo("tool:bloat"); } }); rows.Add(new SayRow { Icon = "gpu", Head = L.T("Is it the graphics card?"), Line = L.T("Its heat, memory and how hard it works."), Go = delegate { GoTab("gpu"); } });
            return rows;
        }

        // ---------- Sports
        static string SpSay(Sports.Game m) { return m.State == "live" || m.State == "done" ? m.Home + " " + m.HomeScore + " - " + m.AwayScore + " " + m.Away : m.Home + " " + L.T("vs") + " " + m.Away; }
        static string SpWhen(Sports.Game m) { return m.State == "live" ? L.T("Live") + (m.Detail != "" ? "  \u00b7  " + m.Detail : "") : m.State == "done" ? L.T("Finished") : m.State == "off" ? OffWord(m) : m.StartUtc == DateTime.MinValue ? "" : m.StartUtc.ToLocalTime().ToString(Draw.Loc(m.StartUtc.ToLocalTime().Date == DateTime.Today ? "HH:mm" : "ddd HH:mm"), CultureInfo.CurrentCulture); }
        SayRow HeadSports()
        {
            if (!Cfg.Sports || Policy.NoOnline) return new SayRow { Head = L.T(Policy.NoOnline ? "Scores are off on this PC." : "Scores are off."), Line = L.T(Policy.NoOnline ? "Your IT team turned online lookups off." : "Turn them on to see your teams here. Fetched only while Sports is open."), Btn = Policy.NoOnline ? "" : L.T("Turn it on"), Go = delegate { Cfg.Sports = true; Cfg.Save(); sumCanvas.Invalidate(); } };
            List<Sports.Game> games; lock (Sports.k) games = Sports.Games.ToList(); var teams = Sports.Teams(); Action scores = delegate { GoTab("sports"); };
            bool failed; lock (Sports.k) failed = Sports.Note.Count > 0 && Sports.FeedAt.Count == 0; if (failed) return new SayRow { Head = L.T("The scores couldn't be reached."), Line = L.T("It tries again in 5 minutes."), Btn = L.T("See the scores"), Go = scores };
            if (teams.Count == 0) return new SayRow { Head = L.T("Pick your teams."), Line = L.T("Their next game shows up here."), Btn = L.T("Follow a team..."), Go = AskTeams };
            var n = SpNext(games); if (n != null) return new SayRow { Lv = 0, Head = SpSay(n), Line = SpWhen(n), Btn = L.T("See the scores"), Go = scores };
            var done = games.Where(z => z.State == "done" && Sports.Mine(z)).OrderByDescending(z => z.StartUtc).FirstOrDefault(); if (done != null) return new SayRow { Lv = 0, Head = SpSay(done), Line = SpWhen(done), Btn = L.T("See the scores"), Go = scores };
            return new SayRow { Head = L.T(SpNotYet() ? "Looking for today's games..." : "Your teams don't play today."), Line = string.Join(", ", teams.Take(4)), Btn = L.T("See the scores"), Go = scores };
        }
        List<SayCard> CardsSports()
        {
            List<Sports.Game> g; lock (Sports.k) g = Sports.Games.ToList(); int live = g.Count(z => z.State == "live"), soon = g.Count(z => z.State == "soon"), mine = Sports.Teams().Count; bool off = !Cfg.Sports || Policy.NoOnline; Action go = delegate { GoTab("sports"); }; string o = L.T("Off");
            return new List<SayCard> { Card("pulse", "Live now", off ? o : live == 0 ? L.T("None") : Count1(live, "One game", "{0} games"), "", "", off || live == 0 ? 3 : 0, go), Card("clock", "Coming up", off ? o : soon == 0 ? L.T("None today") : Count1(soon, "One game", "{0} games"), "", "", off || soon == 0 ? 3 : 0, go),
                Card("star", "Your teams", mine == 0 ? L.T("None picked") : Count1(mine, "One team", "{0} teams"), string.Join(", ", Sports.Teams().Take(3)), "", mine == 0 ? 3 : 0, go), FilmCard() };
        }
        List<SayRow> RowsSports()
        {
            var rows = new List<SayRow>(); List<Sports.Game> g; List<Sports.Story> st; lock (Sports.k) { g = Sports.Games.ToList(); st = Sports.Stories.ToList(); }
            if (Cfg.Sports && !Policy.NoOnline)
            {
                foreach (var m in g.OrderBy(z => Sports.Mine(z) ? 0 : 1).ThenBy(z => z.State == "live" ? 0 : z.State == "soon" ? 1 : 2).ThenBy(z => z.StartUtc).Take(4)) rows.Add(new SayRow { Icon = Sports.Mine(m) ? "star" : "play", Lv = m.State == "live" ? 0 : 3, Head = SpSay(m), Line = SpWhen(m) + (m.League != "" ? "  \u00b7  " + m.League : ""), Go = delegate { GoTab("sports"); } });
                var top = st.OrderByDescending(z => z.When).FirstOrDefault(); if (top != null) rows.Add(new SayRow { Icon = "book", Head = top.Title, Line = L.T("Headlines"), Go = delegate { GoTab("spnews"); } });
            }
            rows.Add(new SayRow { Icon = "play", Head = L.T("Will the match play smoothly?"), Line = L.T("Test your stream link before it starts."), Go = delegate { GoTab("strcheck"); } });
            return rows;
        }

        // ---------- Streaming & sports, one section: what plays now first, then your team, then the last stream
        SayRow HeadWatch()
        {
            if (Cfg.Off("sports")) return HeadStream(); if (Cfg.Off("stream") || !Cfg.Streams && Cfg.Sports) return HeadSports(); if (StreamNow() != null || !Cfg.Sports) return HeadStream();
            List<Sports.Game> g; lock (Sports.k) g = Sports.Games.ToList(); return SpNext(g) != null ? HeadSports() : HeadStream();
        }
        List<SayCard> CardsWatch()
        {
            if (Cfg.Off("sports")) return CardsStream(); if (Cfg.Off("stream")) return CardsSports(); var a = CardsStream(); var b = CardsSports(); return new List<SayCard> { a[0], a[1], b[2], b[0] };   /* the picture, this week's streams, your teams, live now */
        }
        List<SayRow> RowsWatch()
        {
            if (Cfg.Off("sports")) return RowsStream(); if (Cfg.Off("stream")) return RowsSports(); var rows = new List<SayRow>(); var h = HeadWatch();
            var sp = HeadSports(); if (sp.Head != h.Head) rows.Add(new SayRow { Icon = "star", Head = sp.Head, Line = sp.Line, Btn = Cfg.Sports && Sports.Teams().Count > 0 ? "" : sp.Btn, Go = sp.Go });
            var st = HeadStream(); if (!Cfg.Streams && st.Head != h.Head) rows.Add(new SayRow { Icon = "play", Head = st.Head, Line = st.Line, Btn = st.Btn, Go = st.Go });
            rows.AddRange(RowsSports().Where(r => r.Btn == "" && r.Icon != "play" || r.Line.StartsWith(L.T("Live"), StringComparison.Ordinal)).Take(3)); rows.AddRange(RowsStream().Where(r => r.Icon == "play").Take(2)); rows.Add(ReadyRow("stream"));
            rows.Add(new SayRow { Icon = "internet", Head = L.T("Will the match play smoothly?"), Line = L.T("Test your stream link before it starts."), Go = delegate { GoTab("strcheck"); } }); return rows;
        }

        // ---------- Markets (numbers only, never advice: no level, no colour that says good or bad)
        SayRow HeadTrade()
        {
            var ex = MarketData.Exchanges.FirstOrDefault(e => e.Name == MyMarket.Current.Exchange); string st = ex == null ? "unknown" : MarketData.State(ex, DateTime.UtcNow); var ns = ex == null ? null : MarketData.NextSession(ex, DateTime.UtcNow); string name = ex == null ? "" : L.T(ex.Name);
            string head = st == "open" ? L.F("{0} is open.", name) : st == "lunch" ? L.F("{0} is on its lunch break.", name) : st == "closed" ? L.F("{0} is closed.", name) : L.T("Your markets."), line = ns == null ? "" : st == "open" ? L.F("Closes at {0}, your time.", MsWhen(ns.Item2)) : L.F("Opens {0}, your time.", ns.Item1.ToString(Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture));
            bool off = !Cfg.TradeFx && !Policy.NoOnline; return new SayRow { Lv = st == "open" ? 0 : 3, Head = head, Line = line, Btn = off ? L.T("Turn on prices") : L.T("See the prices"), Go = off ? (Action)delegate { Cfg.TradeFx = true; Cfg.Save(); MarketsFetch(""); sumCanvas.Invalidate(); } : delegate { GoTab("trade"); } };
        }
        static string PctWord(double p) { return double.IsNaN(p) ? "" : p > 0.005 ? L.F("Up {0} since the day before", Math.Abs(p).ToString("0.00", CultureInfo.CurrentCulture) + "%") : p < -0.005 ? L.F("Down {0} since the day before", Math.Abs(p).ToString("0.00", CultureInfo.CurrentCulture) + "%") : L.T("The same as the day before"); }
        List<SayCard> CardsTrade()
        {
            bool off = !Cfg.TradeFx || Policy.NoOnline; var l = new List<SayCard>(); foreach (var c in MarketData.MyFx().Take(2)) { var s = off ? null : MarketData.FxIn(c); l.Add(Card("traffic", c, s == null || s.Count == 0 ? (off ? L.T("Off") : L.T("On its way")) : F4(s.Last) + " " + Hm, s == null || s.Count == 0 ? "" : PctWord(FxDay(c)), "", s == null || s.Count == 0 ? 3 : 0, delegate { MkGo("fx"); })); }
            var fol = MarketData.Follow(); l.Add(Card("star", "Your companies", fol.Count == 0 ? L.T("None picked") : Count1(fol.Count, "One company", "{0} companies"), string.Join(", ", fol.Take(3)), "", fol.Count == 0 ? 3 : 0, delegate { MkGo("follow"); }));
            var r = LineNow(); l.Add(Card("pulse", "Your line", r.Score < 0 ? L.T("Not checked yet") : L.T(r.Verdict), L.T("Between you and your broker."), "", r.Score < 0 ? 3 : r.Score >= 80 ? 0 : r.Score >= 55 ? 1 : 2, delegate { GoTab("trline"); })); return l;
        }
        List<SayRow> RowsTrade()
        {
            var rows = new List<SayRow> { ReadyRow("trade") };
            foreach (var sym in MarketData.Follow().Take(3)) { MarketData.Quote q; lock (MarketData.k) if (!MarketData.Quotes.TryGetValue(sym, out q)) q = null; if (q == null || double.IsNaN(q.Price)) continue; rows.Add(new SayRow { Icon = "star", Head = string.IsNullOrEmpty(q.Name) ? sym : q.Name, Line = PctWord(q.Pct), Num = q.Price.ToString("N2", CultureInfo.CurrentCulture) + " " + q.Ccy, Go = delegate { MkGo("follow"); } }); }
            rows.Add(new SayRow { Icon = "traffic", Head = L.T("Currencies"), Line = L.T("Rates, history and a converter."), Go = delegate { MkGo("fx"); } }); rows.Add(new SayRow { Icon = "chart", Head = L.T("Oil, food and metals"), Line = L.T("How their prices moved."), Go = delegate { MkGo("commod"); } });
            rows.Add(new SayRow { Icon = "internet", Head = L.T("Markets around the world"), Line = L.T("Which are open now, in your time."), Go = delegate { MkGo("world"); } }); rows.Add(new SayRow { Icon = "calc", Head = L.T("Your money"), Line = L.T("How savings grow, rates and prices."), Go = delegate { GoTab("trsave"); } });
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
