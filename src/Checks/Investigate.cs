// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // guided investigations. Start from the problem, not the protocol. Each one chains checks AdeeboMeter already has and
    // ends the same way: Finding · What I observed (each with where it came from) · Not established · Next test.
    // Nothing new is sent: they reuse the router / internet pings already running, plus the destination check or pre-call
    // check you could press yourself.
    sealed class GuideRun
    {
        public string Id = "", Title = "", Input = ""; public volatile string Status = ""; public volatile bool Done;
        public int Lv = -1; public string Finding = ""; public bool LinkDead;   /* the flow found this PC's link or router dead: a reported outage mustn't lead (Decide) */
        public readonly List<string[]> Observed = new List<string[]>();   /* { evidence, level, what, value, HH:mm:ss } */
        public readonly List<string> NotEst = new List<string>(), Next = new List<string>();
        public string GoTab = "", GoLabel = "";                          /* one button to the page that helps next */
        public DateTime Started = DateTime.Now;
        public Action Step;   /* 22 Dec: throws once the time allowed is over (Within), before the next line is written */
        public void Obs(string ev, int lv, string what, string val)
        {
            var st = Step; if (st != null) st();
            lock (Observed) Observed.Add(new[] { ev, lv.ToString(CultureInfo.InvariantCulture), what, val ?? "", DateTime.Now.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), CultureInfo.CurrentCulture) });
        }
        public List<string[]> ObservedCopy() { lock (Observed) return Observed.ToList(); }
        // a row judged again once more is known (bug-hunt ML-94: a quiet router turns out fine when the internet works through it)
        public void Relevel(string whatStarts, int lv) { lock (Observed) foreach (var o in Observed) if (o[2].StartsWith(whatStarts, StringComparison.Ordinal)) o[1] = lv.ToString(CultureInfo.InvariantCulture); }
        public bool InDoubt;   /* works now, but lookups or the whole line failed minutes ago */
        public bool WebHeld, Tip;   /* WebHeld: web pages opened while the direct tests didn't answer; Tip: its end is worth knowing, not a fault of this moment */
        public bool NetFault;   /* the flow found a fault on the network */
        public void Conclude(int lv, string finding) { Lv = lv; Finding = finding; }
    }

    static partial class Investigate
    {
        public sealed class Flow { public string Id, Title, Ask; }
        public static readonly Flow[] All = {
            new Flow { Id = "whats", Title = "What's wrong? (I can't name it)", Ask = "Goes layer by layer - this PC, the link, your router, the internet, names, the way in - and stops at the first one that's broken. Only what's stale is re-tested: a few pings (1.1.1.1 if needed), one DNS question and Windows' own connectivity test page - only when you press it." },
            new Flow { Id = "slow", Title = "The internet is slow", Ask = "Finds where the delay starts: your PC, your Wi-Fi, your router, your provider or DNS." },
            new Flow { Id = "site", Title = "A website or app won't open", Ask = "Checks each step on the way to the site - its address, the connection, the security and the answer - and finds the first one that fails." },
            new Flow { Id = "calls", Title = "Calls freeze or sound robotic", Ask = "Checks jitter, loss, your upload, your router under load, Wi-Fi and the VPN - what calls care about." },
            new Flow { Id = "drops", Title = "I keep disconnecting", Ask = "Reads today's drops, roams and changes and what the signal was doing just before." },
            new Flow { Id = "vpn", Title = "Works at home, not on VPN or at work", Ask = "Overlapping networks, proxy, the VPN's name rules, the MTU on the way, and the port itself." },
            new Flow { Id = "pc", Title = "My PC is slow", Ask = "Processor, memory pressure, disk, heat, drivers, frozen apps and background jobs - in that order." } };

        static string F(double v, string unit) { return double.IsNaN(v) ? "no answer" : v.ToString("0", CultureInfo.CurrentCulture) + unit; }

        // the same within a time limit: what was read by then, and what the last line was. true: it finished
        internal static bool Run(string id, Monitor m, GuideRun r, int seconds)
        {
            var g = new GuideRun { Input = r.Input }; bool whole = false; Exception err = null;
            try { whole = Within.Run(seconds, "investigate " + id, (stop, step) => { g.Step = step; Run(id, m, g, step); }); } catch (InvalidOperationException e) { err = e; }
            foreach (var o in g.ObservedCopy()) r.Obs(o[0], int.Parse(o[1], CultureInfo.InvariantCulture), o[2], o[3]);
            r.Id = id; r.Title = g.Title; r.Done = true;
            if (whole) { r.Tip = g.Tip;   /* 22 Dec: lost here - every diagnosis with a time limit led with a slow part above a full drive */ r.Conclude(g.Lv, g.Finding); r.LinkDead = g.LinkDead; r.NotEst.AddRange(g.NotEst); r.Next.AddRange(g.Next); r.GoTab = g.GoTab; r.GoLabel = g.GoLabel; return true; }
            var read = r.ObservedCopy(); var worst = read.Where(o => o[1] == "2" || o[1] == "1").OrderByDescending(o => o[1]).FirstOrDefault();
            r.Conclude(3, err != null ? err.Message : "Stopped after " + seconds + " s, before the end - this PC is busy. " + (read.Count == 0 ? "Nothing was read yet." : worst != null ? "What stands out so far: " + worst[2] + ": " + worst[3] + "." : "The " + read.Count + " lines read so far are fine."));
            r.NotEst.Add(read.Count == 0 ? "everything" : "everything after \"" + read[read.Count - 1][2] + "\""); return false;
        }
        public static void Run(string id, Monitor m, GuideRun r, Action changed)
        {
            r.Id = id; var flow = All.FirstOrDefault(f => f.Id == id); r.Title = flow != null ? flow.Title : id == "full" ? "Full checkup" : id;
            try
            {
                if (id == "whats") Whats(m, r, changed);
                else if (id == "slow") Slow(m, r);
                else if (id == "site") Site(m, r, changed);
                else if (id == "calls") Calls(m, r, changed);
                else if (id == "drops") Drops(m, r);
                else if (id == "vpn") Vpn(m, r, changed);
                else if (id == "pc") Pc(m, r, changed);
                else if (id == "full") Full(m, r, changed);
            }
            catch (Within.Up) { throw; }
            catch (Exception e) { Program.Log("investigate " + id + ": " + e); if (r.Finding == "") r.Conclude(3, "Couldn't finish this check - something on this PC didn't answer. Try again in a minute.");   /* review r2: never a raw error as the headline (it's in the log) */ }
            if (r.Step != null) r.Step();
            try { Connect(id, m, r); } catch (Exception e) { if (e is OutOfMemoryException || e is Within.Up) throw; Program.Log("connect " + id + ": " + e.Message); }   /* 28 Nov: this PC, what changed, the next tool */
            try { r.Status = L.T("Adding what AdeeboMeter already knows..."); Decide.Apply(id, m, r); } catch (Exception e) { if (e is OutOfMemoryException || e is Within.Up) throw; Program.Log("decide " + id + ": " + e.Message); }   /* 1.1.8: outages, routes, history, PC Care - knowledge/decide.txt */
            if (Whose.Others(m)) Whose.Advice(r);   /* a company's network: tell whoever runs it, instead of "restart the router" */
            if (!Dx.InCheckup) Dx.KeepFlow(id, r);   /* 21 Dec: kept in History, joins the open incident (a checkup keeps its own) */
            r.Status = ""; r.Done = true; changed();
        }

        // ---------- the internet is slow
        static void Slow(Monitor m, GuideRun r) { m.LookAgain(); int nb; double bloat = Bloat.Extra(out nb); Slow(m, r, bloat, PcRecord.Judge(PcRecord.Last(120), DateTime.Now)); if (r.Lv == 0 || r.InDoubt) { string page, err; int ep = m.Epoch; PortalTest(out page, out err); PageKept(m, page, err, ep); PageSaid(r, page, err); } }
        // quick replies say nothing about web pages: a firewall or a dead proxy lets pings through and stops the rest. A check someone started tries one page before it says all is well
        // kept for Home, Ask and It felt slow. The switch off, or a test server in trouble, says nothing either way
        internal static void PageKept(Monitor m, string page, string err, int epoch) { if (err == "off" || PageSilent(err)) return; m.PageSaw(page == "" && err == "", epoch); }
        internal static void PageSaid(GuideRun r, string page, string err)
        {
            if (err == "off") { r.NotEst.Add("Whether web pages open - the sign-in page check is off in Settings, so none was tried."); return; }
            if (PageSilent(err)) { r.Obs("u", 3, "A web page", "not known - " + err); r.NotEst.Add("Whether web pages open - " + err + ", so the web test says nothing either way."); return; }
            r.Obs(page == "" && err == "" ? "m" : "u", page != "" || err != "" ? 1 : 0, "A web page", page != "" ? "Windows' test page came back as " + page : err != "" ? "Windows' test page didn't open (" + err + ")" : "Windows' test page opens"); if (page == "" && err == "") return;
            r.Next.Clear(); r.Conclude(1, page != "" ? "The router and the internet answer quickly, but web pages are intercepted (" + page + ") - a sign-in page or a proxy." : "The router and the internet answer quickly, but a test web page didn't open (" + err + "). A firewall, a security program or a proxy can let replies through and still stop web pages.");
            r.Next.Add("Open http://example.com in your browser: if it opens, only the test page is blocked."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?";
        }
        // bloat: what the router adds under load; cap: this PC's last two minutes (both handed in, so the self-test can judge made-up numbers)
        internal static void Slow(Monitor m, GuideRun r, double bloat, PcRecord.Capture cap)
        {
            var s = m.Latest;
            double cpu = m.Cpu.Avg(10), mem = s.Mem, gw = m.GwPing.Avg(12), gwMax = m.GwPing.Max(12), net = m.NetPing.Avg(10), jit = m.NetPing.Jitter(10), dns = Monitor.DnsMedian(m.Dns.Values(3));
            double loss = s.LossPct, up = m.Up.Avg(10), down = m.Down.Avg(10);
            bool wifi; int sig, rate; string kind, vpnName; bool vpn;
            lock (m.L) { wifi = m.AdapterKind == "Wi-Fi"; sig = m.WifiSignal; rate = m.RxRate; kind = m.AdapterKind; vpn = m.VpnUp; vpnName = m.VpnName; }
            string normal = Baseline.Normal(Brain.NetKey);

            // 22 Dec (the true cause): the judgement Home makes, on these numbers - the rows and the finding only word it
            bool gwOff = m.GwPing.Values(60).Length == 0, netOff = m.NetPing.Values(60).Length == 0;   /* no samples at all = the check is off (or just started), not "no answer" */
            var x = SituationNow.Of(m); x.WinFreeGb = x.OtherFreeGb = double.NaN; x.RouterAdds = bloat; x.NetStale = netOff; if (double.IsNaN(x.Mem)) { x.Mem = mem; bool hiM = mem > 90; x.MemLv = double.IsNaN(mem) ? 0 : Math.Max(0, Monitor.MemLevel(mem, m.Commit.Avg(10), m.Disk.Avg(10), ref hiM) - (hiM ? 0 : 1)); }
            if (cap.Pts.Count >= 3) PcRecord.Into(x, cap.Pts);
            var sit = Situation.Judge(x); if ((cap.Who == "pc" || cap.Who == "both") && cap.Lv >= 1 && sit.Worst(Situation.Part.Pc) == null) { sit.Found.Add(new Situation.Finding { K = Situation.Kind.PcBusy, P = Situation.Part.Pc, Lv = cap.Lv, S = Situation.Sure.Confirmed }); Situation.Weigh(sit); }
            r.NetFault = sit.NetFault; var top = sit.Top; var lossF = sit.Get(Situation.Kind.Loss) ?? sit.Get(Situation.Kind.LinkLoss);
            r.Obs(double.IsNaN(cpu) ? "u" : "w", double.IsNaN(cpu) ? 3 : cpu > 90 ? 2 : cpu > 80 ? 1 : 0, "Your PC: processor", F(cpu, "% busy (10 s average)"));
            if (!double.IsNaN(mem)) { var mf = sit.Get(Situation.Kind.Memory); r.Obs("w", mf == null ? 0 : mf.Lv, "Your PC: memory", F(mem, "% in use")); }   /* the same rule as the headline: red only when it hurts */   /* full alone is worth a look - the paging line ("Memory read back") is the one that says it hurts */
            if (wifi) r.Obs(sig < 0 ? "u" : "w", sig < 0 ? 3 : sig < 40 && sit.NetFault ? 1 : 0, "Wi-Fi signal and link rate", sig < 0 ? "hidden by Windows (location is off)" + (rate > 0 ? " · link " + rate + " Mb/s" : "") : sig + "%" + (rate > 0 ? " · link " + rate + " Mb/s" : ""));
            else r.Obs("w", 0, "Connection", kind);
            bool gwEver; lock (m.L) gwEver = m.GwEverReplied; bool gwQuiet = double.IsNaN(gw) && !gwOff && (!gwEver && netOff || !double.IsNaN(net));   /* a router that has never answered ping, with nothing else saying it is down - or one that stopped answering it while the internet through it works */
            r.Obs(gwOff ? "u" : "m", gwOff || gwQuiet ? 3 : double.IsNaN(gw) ? 2 : sit.Hop, double.IsNaN(gw) ? "Your router" : "Your router answers in", gwOff ? "not measured - the router check is off (Settings)" : gwQuiet ? gwEver ? "doesn't answer ping now, but the internet through it works" : "doesn't answer ping (some routers never do)" : double.IsNaN(gw) ? "no answer" : F(gw, " ms") + " (worst " + F(gwMax, " ms") + ")" + (sit.Has(Situation.Kind.RouterPing) ? " - it answers its own pings late, but passes traffic faster than that, so it isn't slow" : ""));
            r.Obs(netOff ? "u" : "m", netOff || sit.Has(Situation.Kind.Proxy) ? 3 : sit.Has(Situation.Kind.OneAddress) ? 0 : sit.Of(Situation.Part.Line) == 3 ? 3 : sit.Of(Situation.Part.Line), double.IsNaN(net) ? "The internet" : "The internet answers in", netOff ? "not measured - the internet check is off (Settings)" : double.IsNaN(net) ? "no answer" : F(net, " ms") + (double.IsNaN(jit) ? "" : " · jitter " + F(jit, " ms")) + (sit.Has(Situation.Kind.OneAddress) ? " - only the address it measures; another one answers well" : ""));
            if (x.NetSent > 0 && !netOff) r.Obs("m", lossF != null ? lossF.Lv : 0, "Lost replies", x.NetLost + " of the last " + x.NetSent + (x.NetLost > 0 && lossF == null ? " - too few to call it loss" : ""));
            r.Obs(double.IsNaN(dns) && !x.NamesFailed ? "u" : "m", x.NamesFailed ? sit.NoWayOut || x.Proxied ? 3 : sit.Has(Situation.Kind.NamesDown) ? 2 : 1 : double.IsNaN(dns) ? 3 : sit.NamesLately && sit.Of(Situation.Part.Names) == 0 ? 3 : sit.Of(Situation.Part.Names) == 3 ? 0 : sit.Of(Situation.Part.Names), "Name lookups (DNS)", x.NamesFailed ? "no answer" : double.IsNaN(dns) ? "not measured yet" : F(dns, " ms") + (sit.Has(Situation.Kind.NamesSlow) && sit.Get(Situation.Kind.NamesSlow).Sent > 0 ? ", but " + SituationNow.Lost(sit.Get(Situation.Kind.NamesSlow)) + " failed or were slow" : sit.NamesLately ? " now, but failed a few minutes ago" : ""));
            r.Obs("w", sit.Has(Situation.Kind.Upload) || sit.Has(Situation.Kind.Download) ? 1 : 0, "Your PC is using", (double.IsNaN(down) ? "?" : down.ToString("0.0", CultureInfo.CurrentCulture)) + " Mb/s down · " + (double.IsNaN(up) ? "?" : up.ToString("0.0", CultureInfo.CurrentCulture)) + " Mb/s up");
            if (!double.IsNaN(bloat)) r.Obs("i", bloat > 20 ? 1 : 0, "Your router under load adds", F(bloat, " ms"));
            if (vpn) r.Obs("w", 0, "VPN", "connected (" + Draw.Trunc(vpnName, 30) + ")");
            if (normal != "") r.Obs("i", 3, "Normal for this network", normal);
            /* 19 Dec (T82-1): when the PC's counters weren't readable (or Judge couldn't tell) it isn't shown as quiet */
            bool pcHit = cap.Who == "pc" || cap.Who == "both", pcUnclear = !pcHit && (cap.PcBlind || cap.Who == "unknown");
            if (cap.Pts.Count >= 3) r.Obs("m", pcHit ? cap.Lv : pcUnclear ? 3 : 0, "Your PC, last 2 minutes", pcHit ? cap.Cause + (cap.Culprit != "" ? " (" + cap.Culprit + ")" : "") : pcUnclear ? "not cleared - its own counters weren't readable" : "fine - processor, disk, memory and drivers all quiet");

            // the first place it goes wrong, from your PC outwards
            // Rosa 1: a busy PC never hides a dead or losing line - nothing answering, or replies going missing, is judged first and the PC said after
            bool dead = sit.NoWayOut || lossF != null, pcLed = cap.Who == "pc" || cap.Who == "both"; string also = sit.Second == null ? "" : " " + SituationNow.AlsoEn(sit.Second);
            if (top != null) SlowSay(m, r, x, sit, cap, cpu, gw, net, bloat, wifi, gwOff, also);
            else if (sit.Has(Situation.Kind.Unconfirmed)) { r.Conclude(3, "Can't tell yet: this PC is connected, but nothing has confirmed that the internet works. A sign-in page may be waiting."); r.Next.Add("Open http://example.com in your browser: a sign-in page would show there."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; }
            else if (sit.Has(Situation.Kind.Proxy)) { r.Conclude(3, "Web pages go through a proxy on this network, so the internet can't be timed directly. No fault seen in what could be measured."); r.Next.Add("Run A website or app won't open with the slow site's name - it goes the way your browser does."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; }
            else if (gwOff && netOff && Cfg.NetSec == 0 && Cfg.GwSec == 0) { r.Conclude(3, "The router and internet checks are off, so there is nothing to look at. Turn them on in Settings › Background checks, wait a minute and run this again."); }
            else if (gwOff && netOff) { r.Conclude(3, "Nothing to judge yet: the router and the internet haven't been measured on this network. Wait a minute and run this again."); }
            else if (gwQuiet && netOff) { r.Conclude(3, Cfg.NetSec == 0 ? "Can't tell how the network is: your router doesn't answer checks here (some never do) and the internet check is off. Turn it on in Settings › Background checks, wait a minute and run this again." : "Can't tell how the network is: your router doesn't answer checks here (some never do) and the internet hasn't been measured yet. Wait a minute and run this again."); }
            else if (r.ObservedCopy().Any(o => o[1] == "1" || o[1] == "2"))   /* 19 Dec (T36-1): a red row (memory, the router under load) counts too, at its own level */
            {
                var amber = r.ObservedCopy().Where(o => o[1] == "1" || o[1] == "2").OrderByDescending(o => o[1]).Select(o => RowSaid(o[2], o[3])).Take(3).ToList();
                r.Conclude(r.ObservedCopy().Any(o => o[1] == "2") ? 2 : 1, "Nothing is badly slow, but not everything is clean: " + string.Join("; ", amber) + ". That's enough to notice on calls or games; on browsing it usually isn't.");
                r.Next.Add("Run it again when it feels slow. If the same thing is worse then, it's the likely cause.");
            }
            else if (!netOff && DoubtSaid(r, sit)) { }
            else if (gwOff || netOff || double.IsNaN(net) || double.IsNaN(cpu)) { r.Conclude(3, "Nothing slow in what was measured: router " + (double.IsNaN(gw) ? (gwOff ? "not measured" : "ignores ping") : F(gw, " ms")) + ", internet " + (double.IsNaN(net) ? "not measured" : F(net, " ms")) + (double.IsNaN(cpu) ? ", processor not measured" : "") + " - turn the checks that are off back on (Settings > Background checks) for a full answer."); }   /* 19 Dec (T28-4): a leg off or unmeasured is no all-clear */
            else { r.Conclude(0, "Nothing on the path is slow right now: router " + (double.IsNaN(gw) ? (gwOff ? "not measured" : "ignores ping") : F(gw, " ms")) + ", internet " + (double.IsNaN(net) ? "not measured" : F(net, " ms")) + ". If one site or app feels slow, it's most likely that service, not your network."); r.Next.Add("Run A website or app won't open with that site's name - it times each step."); r.GoTab = "dest"; r.GoLabel = "Check a destination"; }

            if (dead && top != null && top.P != Situation.Part.Pc && (cpu > 90 || pcLed)) r.Next.Add("This PC is also very busy" + (cpu > 90 ? " (processor " + F(cpu, "%") + ")" : "") + ", which slows everything down - run \"My PC is slow\" after this.");
            r.NotEst.Add("Your provider's speed plan - this check sends almost nothing; the Speed test in the Toolbox measures it when you ask.");
            r.NotEst.Add("What the slow site's own servers are doing.");
            if (wifi && sig < 0) r.NotEst.Add("Wi-Fi signal and channel crowding - Windows hides them without location permission.");
            if (double.IsNaN(bloat)) r.NotEst.Add("Latency under load - not enough busy and quiet minutes yet.");
        }

        // Home is grey because lookups, or the whole line, failed minutes ago: the same here, never green and never the site's fault
        internal static bool DoubtSaid(GuideRun r, Situation.Result sit)
        {
            string t = SituationNow.DoubtEn(sit); if (t == "") return false; r.InDoubt = true; r.Conclude(3, t); r.Next.Add("Run this again in a few minutes, or right away when it happens again.");
            r.GoTab = sit.NamesLately ? "health" : "guide:drops"; r.GoLabel = sit.NamesLately ? "Open Health" : "Run I keep disconnecting"; return true;
        }
        // a row inside a sentence: "Your router answers in 60 ms", but "Your router: no answer"
        internal static string RowSaid(string name, string val) { return name + (name.EndsWith(" in", StringComparison.Ordinal) || name.EndsWith(" adds", StringComparison.Ordinal) || name.EndsWith(" using", StringComparison.Ordinal) ? " " : ": ") + val; }
        // the first finding in this check's words, and the first step that fits it
        static void SlowSay(Monitor m, GuideRun r, Situation.In x, Situation.Result sit, PcRecord.Capture cap, double cpu, double gw, double net, double bloat, bool wifi, bool gwOff, string also)
        {
            var f = sit.Top; string gwSays = gwOff || double.IsNaN(gw) || !sit.LinkClean ? "" : " (it answered in " + F(gw, " ms") + ")"; Action modem = () => { r.Next.Add("Restart the modem; if it stays, call your provider with the times shown here."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; };
            switch (f.K)
            {
                case Situation.Kind.Offline: r.LinkDead = true; if (m != null && m.NoWayNow) { r.Conclude(2, "This PC is connected, but Windows has found no router to go out through (no default gateway), so nothing online works."); r.Next.Add("Disconnect and reconnect. If that doesn't help, restart the router."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break; }
                    r.Conclude(2, "This PC isn't connected to any network, so nothing online works - it isn't slow, it's not connected."); r.Next.Add("Join a Wi-Fi network, or check that the cable is firmly in at both ends."); r.GoTab = "link"; r.GoLabel = "Open Your Wi-Fi"; break;
                case Situation.Kind.NoAddress: r.LinkDead = true; r.Conclude(2, "This PC is connected, but the router gave it no address, so nothing online works."); r.Next.Add("Disconnect and reconnect. If that doesn't help, restart the router."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break;
                case Situation.Kind.Near: r.LinkDead = true; r.Conclude(2, "Your router isn't answering at all" + (wifi ? " over Wi-Fi" : "") + ", and nothing past it is either. The problem is most likely right next to you: the " + (wifi ? "Wi-Fi link or the router" : "cable or the router") + "." + also); r.Next.Add(wifi ? "Turn Wi-Fi off and on, then restart the router." : "Check the cable and the router's lights, then restart the router."); r.GoTab = "guide:drops"; r.GoLabel = "Run I keep disconnecting"; break;
                case Situation.Kind.Cut: r.Conclude(f.Lv, (x.GwEver && !sit.NoRouter && x.GwMiss >= Situation.DeadAfter ? "Your router isn't answering at all, and neither is anything past it. It" : "Nothing online answers right now. The first box past this PC " + (sit.NoRouter ? "wasn't checked" : x.GwEver ? "answers now, but it dropped out in this time or wasn't asked all through it" : "doesn't answer either") + ", so it")+ " could be the router, the modem or your provider - this PC can't tell which." + also); r.Next.Add("Look at the lights on the router and the modem, then restart both."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break;
                case Situation.Kind.Quiet: if (f.Or.Length == 0) goto case Situation.Kind.Down; r.Conclude(f.Lv, "Website addresses just stopped being found, and the internet hasn't answered since. It could be the line or DNS - the next minute tells which." + also); r.Next.Add("Run this again in a minute."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break;
                case Situation.Kind.Down: r.Conclude(f.Lv, "The internet past your router isn't answering at all" + (gwSays == "" ? "" : ", while your router is" + gwSays) + ". It's down, not slow: likely the modem, the line or your provider." + also); modem(); break;
                case Situation.Kind.DownVpn: r.Conclude(2, "Nothing past your router answers while the VPN is on, though your router does" + gwSays + ". It could be the VPN, the line or your provider." + also); r.Next.Add("Turn the VPN off for a moment: if the internet comes back, it was the VPN."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; break;
                case Situation.Kind.Blocked: r.Conclude(2, "Your router answers" + gwSays + " and website addresses are found, but nothing past it connects. A firewall or security program may be blocking it, or it's the modem or your provider." + also); r.Next.Add("See if another device on the same network works: if it does, look at this PC's firewall or security program."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break;
                case Situation.Kind.SignIn: r.Conclude(2, "This network wants you to sign in first: its sign-in page answers in place of the web." + also); r.Next.Add("Open http://example.com in your browser to bring up the sign-in page."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break;
                case Situation.Kind.WifiWeak: case Situation.Kind.WifiLow: case Situation.Kind.LinkSlow: case Situation.Kind.LinkLoss: case Situation.Kind.LinkSwing:
                    string how = f.Sent > 0 ? SituationNow.Lost(f) + " replies from your router went missing" : f.K == Situation.Kind.LinkSwing ? "your router's answers jump about, and some take " + F(f.Ms, " ms") : "your router answers in " + F(gw, " ms");
                    r.Conclude(f.Lv, (wifi ? "The slow part is right next to you, on the Wi-Fi between this PC and your router: " + how + (f.K == Situation.Kind.WifiWeak || f.K == Situation.Kind.WifiLow ? ", and the signal is weak (" + F(f.Pct, "%") + ")" : "") + ". Everything else has to wait for it." : f.K == Situation.Kind.LinkLoss || f.K == Situation.Kind.LinkSwing ? "The trouble is on the cable between this PC and your router, or in the router itself: " + how + ". Try another cable or another port on the router first." : "Your router is slow to answer over the cable: " + how + ". Restart the router, or check what else on the network is busy.") + also);
                    if (wifi) { r.Next.Add("Move closer to the router, or switch to 5 GHz if you're on 2.4 GHz."); r.Next.Add("Open Your Wi-Fi for the advisor (quieter channel, power saving) and the walk test."); r.GoTab = "link"; r.GoLabel = "Open Your Wi-Fi"; }
                    break;
                case Situation.Kind.Flaky:
                    r.Conclude(f.Lv, "The internet comes and goes: " + SituationNow.Lost(f) + " checks were slow or got no answer. " + (sit.LinkClean ? "Your router kept answering, so it's likely" : sit.NoRouter || sit.RouterQuiet ? "It could be" : "It could be your router,") + (f.VpnToo ? " the VPN, the line or your provider." : " the modem, the line or your provider.") + also);
                    if (f.VpnToo) r.Next.Add("Try once with the VPN off: if it stays steady then, it's the VPN."); r.Next.Add("Look at the modem's lights the next time it stops, and restart it once."); r.Next.Add("Toolbox \u203a Report for my provider puts the times in one page."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; break;
                case Situation.Kind.Loss: case Situation.Kind.Slow:
                    if (!sit.LinkClean)   /* the router isn't cleared: weak signal, its own misses, or no record of it for the whole time */
                    {
                        r.Conclude(f.Lv, (f.K == Situation.Kind.Loss ? (f.Late > 0 ? "Packets may be getting lost: " + SituationNow.Lost(f) + " internet checks failed or took a second longer than usual." : "The internet is losing replies: " + SituationNow.Lost(f) + " never came back.") : "The internet is slow to answer (" + F(net, " ms") + ").") + " It could be " + (sit.NoRouter || sit.RouterQuiet ? "" : "your router, ") + (f.VpnToo ? "the VPN, the line or your provider." : "the modem, the line, your provider or further out.") + also);
                        r.Next.Add("Restart the router and the modem once. If it stays, run this again in ten minutes: by then it knows which side it is."); if (f.VpnToo) r.Next.Add("Try once with the VPN off: if it's quick then, it's the VPN."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break;
                    }
                    r.Conclude(f.Lv, (f.K == Situation.Kind.Loss ? (f.Late > 0 ? "Packets may be getting lost: " + SituationNow.Lost(f) + " internet checks failed or took a second longer than usual" : "The internet is losing replies: " + SituationNow.Lost(f) + " never came back") + (sit.NoRouter || sit.RouterQuiet ? "." : ". The trouble starts past your router" + gwSays + ":") : (sit.NoRouter || sit.RouterQuiet ? "The internet is slow to answer (" + F(net, " ms") + ")." : "The trouble starts past your router" + gwSays + ": the internet takes " + F(net, " ms") + " -")) + (f.VpnToo ? " the VPN, the line or your provider." : " the modem, the line, your provider or further out.") + also);
                    if (f.VpnToo) r.Next.Add("Try once with the VPN off: if it's quick then, it's the VPN."); r.Next.Add("Run Check a destination on the slow site to see which step adds the time."); r.Next.Add("If it lasts, restart the modem; then call your provider with the times shown here."); r.GoTab = "dest"; r.GoLabel = "Check a destination"; break;
                case Situation.Kind.Download: r.Conclude(1, "A download on this PC is filling the line: the internet takes " + F(f.Ms, " ms") + " to answer, and " + F(f.Pct, " ms") + " when little is moving. Pages, calls and games wait behind it." + also); r.Next.Add("Pause the download or let it finish. Live capture shows the bytes per app, if you don't know which one it is."); r.Next.Add("If every big download does this, a router with SQM (Smart Queue) keeps the delay low."); r.GoTab = "live"; r.GoLabel = "Open Live capture"; break;
                case Situation.Kind.Upload: r.Conclude(1, "Your own uploads are filling the line - the router adds " + F(bloat, " ms") + " while your PC sends. " + Dx.PauseWords(m) + " and it clears." + also); r.Next.Add("Check what's uploading in What's running (bytes per app in Live capture)."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; break;
                case Situation.Kind.NamesDown: r.Conclude(2, "Website addresses can't be found: the DNS server isn't answering" + (sit.NoNet ? "." : ", though the internet itself is" + (double.IsNaN(net) ? "." : " (" + F(net, " ms") + ").")) + " Sites won't open until it does." + also); r.Next.Add("Disconnect and reconnect. If that doesn't help, set DNS to 1.1.1.1: Windows Settings › Network & internet › your connection › DNS server assignment."); r.GoTab = "guide:site"; r.GoLabel = "Run A website won't open"; break;
                case Situation.Kind.NamesSlow: r.Conclude(f.Lv, f.Sent > 0 ? "Finding website addresses (DNS) works on and off: " + SituationNow.Lost(f) + " lookups failed or were slow. Some sites won't open at the first try." + also : "Pages start slowly because name lookups take " + F(f.Ms, " ms") + "." + (sit.Second == null && !sit.NoNet && sit.LinkClean ? " Once a page starts, the network itself is fine." : "") + also); r.Next.Add("Run the DNS speed test (My PC › Health) to see if another DNS server answers faster."); r.GoTab = "health"; r.GoLabel = "Open Health"; break;
                default:
                    bool led = (cap.Who == "pc" || cap.Who == "both") && cap.Text != "" && !sit.NetFault;   /* its text says "not the internet" - never beside a network fault */
                    if (cpu > 90 && (f.K == Situation.Kind.Cpu || f.K == Situation.Kind.PcBusy)) { r.Conclude(led ? Math.Max(1, cap.Lv) : f.Lv, "Your PC itself is the bottleneck right now - the processor is " + F(cpu, "%") + " busy, so everything feels slow, including the network." + (sit.NoNet || double.IsNaN(net) || sit.Second != null ? "" : " The internet itself answers in " + F(net, " ms") + ".") + also); r.Next.Add("Open What's running and sort by CPU - see what's busy before you close anything."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; break; }
                    r.Conclude(f.Lv, led ? cap.Text + (cap.Who == "both" ? "" : also) : PcLine(f, sit) + also);
                    r.Next.Add(f.K == Situation.Kind.Driver ? "Update the Wi-Fi, sound and graphics drivers." : "Run \"My PC is slow\" for what's behind it."); r.Next.Add("When it feels slow again, press Ctrl+Alt+S. Toolbox › It felt slow keeps each moment and shows what was behind it most often."); r.GoTab = "guide:pc"; r.GoLabel = "Run My PC is slow"; break;
            }
        }
        // the PC's own fault in one line, for the guided checks (rows and findings stay English)
        internal static string PcLine(Situation.Finding f, Situation.Result sit)
        {
            switch (f.K)
            {
                case Situation.Kind.Memory: return "This PC is " + (f.Lv == 2 ? "short of memory (" : "nearly out of memory (") + F(f.Pct, "% used") + ")" + (f.Lv == 2 ? ", so Windows keeps swapping programs to the disk." : ", though Windows is still coping.");
                case Situation.Kind.Disk: return "This PC's disk can't keep up" + (double.IsNaN(f.Ms) || f.Ms <= Limits.DiskMsRed ? "" : " (up to " + F(f.Ms, " ms") + " per request)") + ", so programs wait for it.";
                case Situation.Kind.Driver: return "A driver keeps this PC's processor busy (" + F(f.Pct, "%") + " on interrupts), which can cause stutter and crackling sound.";
                case Situation.Kind.Held: return "This PC's processor is held back to " + F(f.Pct, "%") + " of its speed (" + HwLive.HeldWhyNow() + ").";
                case Situation.Kind.Graphics: return "The graphics card's memory is full (" + F(f.Pct, "%") + "), so games, video and windows may stutter.";
                default: return "This PC's processor is " + F(f.Pct, "% busy") + ", so everything feels slow.";
            }
        }
        // the steps that really ran and were fine: a mail or SSH port has no lock or web answer to vouch for
        internal static string SiteParts(int[] lv)
        {
            var l = new List<string> { "name", "route", "door" }; if (lv[4] == 0) l.Add("lock"); if (lv[5] == 0) l.Add("answer");
            return string.Join(", ", l.Take(l.Count - 1)) + " and " + l[l.Count - 1] + " all fine" + (lv[5] != 0 ? " - what the service behind that door says wasn't tested" : "");
        }

        // ---------- a website or app won't open
        static void Site(Monitor m, GuideRun r, Action changed)
        {
            string input = (r.Input ?? "").Trim(); if (input == "") input = "github.com";
            r.Input = input; r.Status = string.Format(L.T("Checking {0} step by step..."), input); changed();
            var d = new DestResult { Input = input };
            DestCheck.Run(input, d, delegate { changed(); }, m); SiteRead(r, d, input);
        }
        // what the check found, in one conclusion
        internal static void SiteRead(GuideRun r, DestResult d, string input)
        {
            string[] what = { "1. Name (DNS)", "2. Route", "3. Ping", "4. Door (TCP)", "5. Lock (TLS)", "6. Answer (HTTP)" };
            string[] ev = { "m", "w", "m", "m", "m", "m" };
            int first = -1;
            int amberAt = -1;
            for (int i = 0; i < 6; i++)
            {
                int lv = d.Lv[i]; string v = d.Val[i] ?? "";
                if (lv < 0) { r.Obs("u", 3, what[i], "not reached"); continue; }
                r.Obs(ev[i], lv, what[i], v == "" ? (lv == 0 ? "ok" : "-") : v);
                if (lv == 2 && first < 0 && i != 2) first = i;   /* ping is often blocked on purpose - not a failure by itself */
                if (lv == 1 && amberAt < 0 && i != 2) amberAt = i;   /* slow DNS, a slow door, a 404, a certificate about to expire */
            }
            if (d.Inspected != "") r.Obs("i", 1, "Certificate re-signed by", d.Inspected);
            string hostOnly = d.Target != "" ? d.Target : input;
            { string hh; int pp; if (Lab.Split(hostOnly, 443, out hh, out pp) && hh != "") hostOnly = hh; }   /* review 1.1.6 P2 #4: "example.com:443" -> the bare name the hosts file pins */
            var pin = WhyFails.Hosts(hostOnly).FirstOrDefault(x => x[1] == "Pins your site"); if (pin != null) r.Obs("w", first < 0 ? 1 : 2, "Hosts file", pin[2]);
            var px = WhyFails.Proxy(hostOnly).FirstOrDefault(); if (px != null) r.Obs("w", 3, "Proxy", px[2]);
            var clk = first == 4 ? WhyFails.Clock().FirstOrDefault() : null; /* only when the lock (TLS) failed - the one case it explains */ if (clk != null && clk[0] != "0") r.Obs(clk[4], int.Parse(clk[0], CultureInfo.InvariantCulture), "Your clock", clk[2]);
            string t = System.Text.RegularExpressions.Regex.Replace(d.Target != "" ? d.Target : input, @":(443|80)$", "");   /* review r2: the default port isn't part of the name */
            if (pin != null && !d.SignIn && (first < 0 || first >= 3)) { r.Conclude(first < 0 ? 1 : 2, (first < 0 ? t + " opens now. Worth knowing: your" : "Your") + " hosts file pins " + hostOnly + " to a fixed address (" + pin[2] + ") - this PC ignores DNS for it. If that address " + (first < 0 ? "changes one day, the site stops opening only here." : "is old, the site breaks only here.")); r.Next.Add("Remove the line from the hosts file (needs admin, or ask IT)."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; first = 99; }
            if (d.SignIn) { r.Conclude(2, "This network wants you to sign in first: a sign-in page answers instead of the internet. Until then " + t + " can't open."); r.Next.Add("Open http://example.com in your browser and sign in or accept the terms, then try again."); r.GoTab = "dest"; r.GoLabel = "See the full check"; first = 99; }
            if (d.ClockWrong && clk != null && first == 4) { r.Conclude(2, "The lock fails because your clock is wrong (" + clk[2] + ") - certificates look not-yet-valid or expired."); r.Next.Add("Windows Settings › Time & language › Date & time › Sync now."); first = 99; }
            switch (first)
            {
                case 99: break;
                case 0: if (d.DnsRc == 9501 || d.DnsRc == 0) { r.Conclude(2, "The name " + t + " exists, but it has no address, so there is nothing to open. Your DNS server answered. Check the spelling, or try it with www. in front."); r.GoTab = "dest"; r.GoLabel = "See the full check"; break; }
                    if (d.DnsRc == 9002 || d.DnsRc == 9005) { r.Conclude(2, "Your DNS server answered, but it couldn't look up " + t + " (" + (d.Val[0] ?? "") + "). If other names work, the name's own DNS is broken, or your server refuses it."); r.Next.Add("Run the DNS speed test to compare your DNS with public ones."); r.GoTab = "health"; r.GoLabel = "Open Health"; break; }
                    if ((d.Val[0] ?? "") != "no such name") { r.Conclude(2, "Your DNS server didn't answer, so this PC can't look up " + t + " (" + (d.Val[0] ?? "") + "). That says nothing about the site or the spelling."); r.Next.Add("Run What's wrong? - it shows whether the internet or only the names are down."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; break; }
                    r.Conclude(2, "The name " + t + " can't be found. Check the spelling. If it's right, your DNS server isn't finding it or a company filter may be blocking it."); r.Next.Add("Run the DNS speed test to compare your DNS with public ones."); r.GoTab = "health"; r.GoLabel = "Open Health"; break;
                case 1: r.Conclude(2, "Windows has no route to " + t + " - often a VPN that's half connected, or no internet at all."); r.Next.Add("Open the Toolbox and run Which route does this take?"); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; break;
                case 3: if (d.Val[3] == "AccessDenied") { r.Conclude(2, "This PC itself blocked the connection to " + t + " before it left: its firewall or a security program doesn't allow it. That says nothing about the site."); r.Next.Add("Try it in your browser: another program may be allowed. Or look at the firewall's or security program's own list."); r.GoTab = "dest"; r.GoLabel = "See the full check"; break; }
                    if (d.Val[3] == "NetworkUnreachable" || d.Val[3] == "HostUnreachable" || d.Val[3] == "NetworkDown") goto case 1;
                    r.Conclude(2, "The site was found, but it doesn't accept the connection: port " + (d.Port > 0 ? d.Port.ToString(CultureInfo.InvariantCulture) : "443") + ((d.Val[3] ?? "") == "refused" ? " was refused. The server is there, but nothing runs on that port, or a firewall turns it away. Check the port number first." : " doesn't answer. A firewall may be blocking it (your company's or the site's), or the service is down.")); r.Next.Add("Try it from your phone on mobile data: if it works there, it's this network's firewall."); r.GoTab = "dest"; r.GoLabel = "See the full check"; break;
                case 4: r.Conclude(2, "The connection opens but the secure lock fails (TLS)" + (d.Inspected != "" ? " - and the certificate was re-signed by " + d.Inspected + ", a company proxy or something in the middle." : d.CertWhy != "" ? " - " + d.CertWhy + "." : " - an expired or wrong certificate, or something in the middle.")); r.Next.Add("The full check shows the certificate this PC received."); r.GoTab = "dest"; r.GoLabel = "See the full check"; break;
                case 5: r.Conclude(1, "The network path works all the way; the server itself answered with an error (" + (d.Val[5] ?? "") + "). That points to the site or your account; your network reached it."); r.Next.Add("Try again later or check the service's status page."); r.GoTab = "dest"; r.GoLabel = "See the full check"; break;
                default:
                    if (d.Lv.Take(6).All(x => x < 0)) { r.Conclude(3, "Nothing was tested. " + (d.Verdict ?? "")); break; }   /* the box held no address */
                    if (amberAt < 0 && d.Inspected != "") { r.Conclude(1, "The network path to " + t + " works - but the secure connection is opened and re-signed on the way by " + d.Inspected + ". On a company PC that's its security proxy; anywhere else, find out what it is."); break; }   /* 19 Dec (T36-4): the amber re-signing reaches the verdict */
                    if (amberAt >= 0) { r.Conclude(1, "The network path to " + t + " works, but not cleanly: " + what[amberAt] + " - " + (d.Val[amberAt] ?? "") + ". " + (amberAt == 5 && d.NoReply ? "The server took the connection but never answered the request. That points to the site itself: it's overloaded, stuck or down." : amberAt == 5 ? d.TtfbMs > 2000 ? "The site itself is slow: the connection is quick, and then its server takes that long to start answering." : "The server answered with a warning or an error, which points to the site or your account." : amberAt == 4 ? "Look at the lock (certificate) row." : "Slow steps make the site feel sluggish even though it opens.")); break; }
                    r.Conclude(0, "The network path to " + t + " works: " + SiteParts((d.Val[4] ?? "").StartsWith("by address", StringComparison.Ordinal) ? d.Lv.Select((x, i) => i == 4 ? 3 : x).ToArray() : d.Lv) + (double.IsNaN(d.TtfbMs) ? "." : " (first byte in " + F(d.TtfbMs, " ms") + ").") + (d.Lv[5] == 0 && (d.Val[5] ?? "").StartsWith("4", StringComparison.Ordinal) ? " Its front page answers with an error (HTTP " + d.Val[5].Split(' ')[0] + "), and that comes from the site." : "") + " If the app still fails, it's the app, the sign-in or the account."); r.Next.Add("Sign out and in again, or clear the app's cache."); r.GoTab = "dest"; r.GoLabel = "See the full check"; break;
            }
            r.NotEst.Add("Whether the site works for other people right now.");
            r.NotEst.Add("Anything after the first page - sign-in, the app's own API calls.");
            if (d.Lv[2] == 3 && d.Lv[3] == 0 && first < 0) r.NotEst.Add("Ping got no reply, but many servers ignore ping on purpose - the steps after it worked.");
        }

        // ---------- calls freeze or sound robotic
        static void Calls(Monitor m, GuideRun r, Action changed)
        {
            r.Status = L.T("Running the pre-call check..."); changed();
            var pre = Tools.PreCall(m, delegate(string st) { r.Status = st; changed(); });
            var preV = pre.FirstOrDefault(x => x.Length > 2 && x[1] == "Verdict"); int preLv = 0; if (preV != null) int.TryParse(preV[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out preLv); if (preLv == 3) preLv = 0;
            double jit = m.NetPing.Jitter(20), loss = m.Latest.LossPct, up = m.Up.Avg(10);
            int nb; double bloat = Bloat.Extra(out nb);
            bool wifi, vpn; int sig; lock (m.L) { wifi = m.AdapterKind == "Wi-Fi"; vpn = m.VpnUp; sig = m.WifiSignal; }
            foreach (var row in pre) if (row[1] != "Verdict") { int lv; int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv); r.Obs(Evidence.For("precall", row), lv, row[1], row[2]); }
            r.Obs("m", double.IsNaN(jit) ? 3 : jit > 30 ? 2 : jit > 15 ? 1 : 0, "Jitter (how uneven the delay is)", F(jit, " ms"));
            if (wifi) r.Obs(sig < 0 ? "u" : "w", sig >= 0 && sig < 45 ? 1 : sig < 0 ? 3 : 0, "Wi-Fi signal", sig < 0 ? "hidden by Windows (location is off)" : sig + "%");
            if (vpn) r.Obs("w", 3, "VPN", "on - calls may take the longer way through it");   /* leaf net: being on is no fault; the delay and jitter rows say whether it hurts */
            string fb = ""; try { fb = M365.TcpFallback(m, M365.Connections(m)); } catch (Exception e) { Program.Log("fallback: " + e.Message); }
            if (fb != "") r.Obs("i", fb.Contains("over TCP 443") && !fb.Contains("no call") ? 2 : 0, "Teams media path", fb);
            // 1.1.9: a Bluetooth headset whose microphone is in use sounds like an old phone - nothing to do with the network
            bool phoneMic = PcKnows.PhoneQuality(PcKnows.CallMic()); if (phoneMic) r.Obs("w", 3, "Microphone for calls", "your Bluetooth headset - it drops to phone quality while its microphone is on");
            changed(); var stun = WhyFails.TeamsUdp(); bool udpOk = stun.Any(x => x[0] == "0" && x[1].StartsWith("UDP", StringComparison.Ordinal)), relayUnknown = !udpOk && stun.Count > 0 && stun.All(x => x[1].StartsWith("Teams relay", StringComparison.Ordinal));
            r.Obs(relayUnknown ? "u" : "m", udpOk ? 0 : relayUnknown ? 3 : 2, "UDP 3478 to Teams' relays", udpOk ? "works" : relayUnknown ? "couldn't test - " + stun[0][2] : "blocked - calls go over TCP 443");
            var nat = stun.FirstOrDefault(x => x[1] == "NAT type"); if (nat != null) r.Obs("i", nat[0] == "0" ? 0 : nat[0] == "3" ? 3 : 1, "NAT type", nat[2]);
            string last = ""; lock (global::AdeeboMeter.Calls.Summaries) if (global::AdeeboMeter.Calls.Summaries.Count > 0) last = global::AdeeboMeter.Calls.Summaries[0][1];
            if (last != "") r.Obs("i", 3, "Your last call", last);

            var cs = SituationNow.Fresh(m); var lf = cs.Get(Situation.Kind.LinkLoss) ?? cs.Get(Situation.Kind.Loss);   /* 22 Dec: one lost reply isn't packet loss - the count has to carry it */
            if (cs.NoWayOut) { string dw = cs.Has(Situation.Kind.SignIn) ? "This network wants you to sign in first" : "Nothing online answers right now"; r.Conclude(2, dw + ", so no call can connect."); r.Next.Add("Run What's wrong? - it finds the step that fails."); r.GoTab = "guide:whats"; r.GoLabel = "Run What's wrong?"; }
            else if (lf != null) { bool near = lf.K == Situation.Kind.LinkLoss, far = !near && cs.LinkClean; string where = near ? wifi ? "They get lost between this PC and your router: on Wi-Fi that is usually the signal or interference." : "They get lost between this PC and your router: check the cable, or try another port on the router." : far ? "Your router answers well, so it is past it: restart the modem; if it stays, it's your provider." : wifi ? "It can be the Wi-Fi or the line behind it: try it once with a cable." : "It can be the cable, the router or the line: restart the router and the modem; if it stays, ask your provider."; r.Conclude(lf.Late > 0 ? 1 : 2, lf.Late > 0 ? "Packets may be getting lost (" + SituationNow.Lost(lf) + " internet checks failed or took a second longer) - calls would fill the gaps with robot sounds. " + where : "Packets are getting lost (" + SituationNow.Lost(lf) + " replies) - calls fill the gaps with robot sounds. " + where); bool toWifi = wifi && !far; r.GoTab = toWifi ? "link" : "dest"; r.GoLabel = toWifi ? "Open Your Wi-Fi" : "Check a destination"; }
            else if (Situation.Queues(SituationNow.Of(m))) { r.Conclude(2, "Your own upload fills the line while you talk - the router adds " + F(bloat, " ms") + ". " + Dx.PauseWords(m) + " during calls."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; }
            else if (!double.IsNaN(jit) && jit > 30) { r.Conclude(1, "The delay jumps around (jitter " + F(jit, " ms") + ") - that's what makes voices freeze and catch up. " + (wifi ? "Wi-Fi is the usual cause. Try a cable: if it stops, it was the Wi-Fi." : "That's often a busy line at home or at your provider.")); r.GoTab = wifi ? "link" : "dest"; r.GoLabel = wifi ? "Open Your Wi-Fi" : "Check a destination"; }
            else if (relayUnknown) { r.Conclude(3, "Couldn't test UDP to Teams - the relay's name didn't resolve (" + stun[0][2] + "). Check DNS first (A website won't open, with teams.microsoft.com)."); }
            else if (!udpOk) { r.Conclude(2, "UDP to Teams is blocked on this network - every call is squeezed into TCP 443, which stutters as soon as anything is lost or busy. Ask IT to allow UDP 3478-3481."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (fb.Contains("over TCP 443") && !fb.Contains("no call")) { r.Conclude(1, "Teams is carrying the call over TCP 443 because UDP is blocked - fine on a quiet line, stuttery under load. Ask IT to allow UDP 3478-3481."); r.GoTab = "conn"; r.GoLabel = "Open Connections"; }
            // hunt 19 T14-1: the 20 s of pings it just ran count - background numbers alone (off, or not in yet) never say "no loss"
            else if (preLv >= 1 && preV != null) { r.Conclude(preLv, "The pre-call check found trouble: " + preV[2] + (preV.Length > 3 && preV[3] != "" ? " - " + preV[3] : "")); }
            else if (preV == null && double.IsNaN(jit) && double.IsNaN(loss)) { r.Conclude(3, "Couldn't measure the line for calls - the pre-call check gave no answer and the background checks have no numbers yet. Try again in a minute."); }
            else if (r.ObservedCopy().Any(o => o[1] == "1" || o[1] == "2"))   /* T32-1 */
            { var amber = r.ObservedCopy().Where(o => o[1] == "1" || o[1] == "2").OrderByDescending(o => o[1]).Select(o => o[2] + ": " + o[3]).Take(3).ToList(); r.Conclude(r.ObservedCopy().Any(o => o[1] == "2") ? 2 : 1, "Usable for calls, with risks: " + string.Join("; ", amber) + "."); }
            else if (phoneMic) { r.Conclude(1, "The network looks fine for calls. If the sound is thin or muffled, it's the headset: Bluetooth drops to phone quality while its microphone is on. " + PcKnows.HeadsetHelp); }
            else if (preV != null && preV[0] == "3") { r.Conclude(3, "Nothing found that would hurt a call, but lost packets couldn't be measured: this network answers no ping, though connections go through."); r.GoTab = "live"; r.GoLabel = "Open Live capture"; }
            else { r.Conclude(0, "Your end looks fine for calls right now: low jitter, no loss" + (double.IsNaN(bloat) ? "." : ", and your router keeps up under load.") + " If calls still break up, it may be the other person's connection or the call service."); r.GoTab = "live"; r.GoLabel = "Open Live capture"; }
            if (phoneMic) r.Next.Add("Try one call with the laptop's own microphone and the headset only for listening.");
            r.Next.Add("During the next call, start Live capture - it measures the real call stream (jitter, loss, MOS).");
            if (wifi) r.Next.Add("Try one call on a cable: if it's clean, it was the Wi-Fi.");
            r.NotEst.Add("The other person's network - AdeeboMeter only sees your end.");
            r.NotEst.Add("The call stream itself - that needs Live capture during a call.");
        }

        // ---------- Wi-Fi roams timeline (Toolbox): today's Wi-Fi events in order, with ping-pong between two access points called out
        static readonly System.Text.RegularExpressions.Regex RxRoam = new System.Text.RegularExpressions.Regex(@"from (\S+) to (\S+)\)");
        static readonly string[] RoamsHead = { "6", "", "time      event", "", "" };
        // no Wi-Fi event found: "none" only when the history was read, and said for the hours that were watched
        internal static string[] RoamsNone(bool readAll, int minutes, bool onWifi)
        {
            if (!readAll) return new[] { "3", "Wi-Fi events", "couldn't read the last 24 hours of history - moves and drops aren't known", "Run it again in a minute.", "u" };
            if (minutes < 60) return new[] { "3", "Wi-Fi events", "not known yet - AdeeboMeter has watched less than an hour of the last 24", "Roams, drops, channel changes and signal falls appear here as AdeeboMeter sees them.", "u" };
            return new[] { "0", "Wi-Fi events", "none in the last 24 hours" + (onWifi ? "" : " - this PC isn't on Wi-Fi now") + (minutes < 1380 ? " (AdeeboMeter was watching for " + (minutes / 60) + " of them)" : ""), "Roams, drops, channel changes and signal falls appear here as AdeeboMeter sees them.", "w" };
        }
        public static List<string[]> Roams(Monitor m)
        {
            var rows = new List<string[]>();
            var evs = new List<Timeline.Ev>(m.Events.Recent(300)); bool readAll = true; var mins = new HashSet<int>();   /* the minutes AdeeboMeter kept: "none" is only true of those */
            foreach (var day in new[] { DateTime.Today.AddDays(-1), DateTime.Today })   /* 24 hours reach into yesterday */
                try { var kept = History.Load(day); foreach (var row in kept.M) if (row.Length > 0 && day.AddSeconds(row[0]) >= DateTime.Now.AddHours(-24)) mins.Add((day == DateTime.Today ? 1440 : 0) + (int)(row[0] / 60)); foreach (var e in kept.E) if (!evs.Any(x => Math.Abs((x.T - e.T).TotalSeconds) < 2 && x.Text == e.Text)) evs.Add(e); } catch (Exception e) { readAll = false; Program.Log("roams history: " + e.Message); }
            var since = DateTime.Now.AddHours(-24); evs = evs.Where(e => e.Kind == "wifi" && e.T >= since).OrderBy(e => e.T).ToList();
            var roams = evs.Where(e => Monitor.IsRoamText(e.Text)).ToList();
            bool onWifi; lock (m.L) onWifi = m.AdapterKind == "Wi-Fi";
            if (evs.Count == 0) { rows.Add(RoamsNone(readAll, mins.Count, onWifi)); return rows; }
            if (!readAll) rows.Add(new[] { "3", "History", "part of the last 24 hours couldn't be read - there may be more moves than these", "", "u" });
            // back-and-forth: straight back to the access point it just left, within 2 minutes (needs the from / to recorded since 1.1.2)
            Func<Timeline.Ev, Timeline.Ev, bool> back = (a, b) => { var ma = RxRoam.Match(a.Text); var mb = RxRoam.Match(b.Text); return ma.Success && mb.Success && mb.Groups[1].Value == ma.Groups[2].Value && mb.Groups[2].Value == ma.Groups[1].Value && (b.T - a.T).TotalMinutes < 2; };
            int pingPong = 0; for (int i = 1; i < roams.Count; i++) if (back(roams[i - 1], roams[i])) pingPong++;
            int drops = evs.Count(e => e.Lv == 2);
            rows.Add(new[] { roams.Count > 10 || pingPong > 3 ? "1" : "0", "Last 24 hours", roams.Count + (roams.Count == 1 ? " roam" : " roams") + " · " + drops + (drops == 1 ? " drop" : " drops") + (pingPong > 0 ? " · " + pingPong + " back-and-forth within 2 min" : ""),
                pingPong > 3 ? "Back-and-forth roams mean two access points look equally strong here. Moving the laptop, or asking IT to lower one AP's power or raise the roaming threshold, usually fixes it." : roams.Count > 10 ? "Many roams - normal while walking around an office, not while sitting still." : "", "w" });
            rows.Add(RoamsHead.ToArray());
            // newest first (the tool run, 22 Nov: oldest-first buried the drop you came for), with the day when it wasn't today
            Timeline.Ev prev = null; var lines = new List<string[]>();
            foreach (var e in evs.Skip(Math.Max(0, evs.Count - 120)))
            {
                bool isRoam = Monitor.IsRoamText(e.Text), pp = isRoam && prev != null && back(prev, e);
                if (isRoam) prev = e;
                string when = (e.T.Date == DateTime.Today ? "" : e.T.Date == DateTime.Today.AddDays(-1) ? L.T("Yesterday") + " " : e.T.ToString(AdeeboMeter.Draw.Loc("d MMM"), CultureInfo.CurrentCulture) + " ") + e.T.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), CultureInfo.CurrentCulture);
                lines.Add(new[] { e.Lv == 2 || pp ? "7" : "6", "", when + "  " + e.Text + (pp ? "   <- back again within 2 min" : ""), "", "" });
            }
            lines.Reverse(); rows.AddRange(lines);
            return rows;
        }

        // ---------- I keep disconnecting
        internal static void Drops(Monitor m, GuideRun r)
        {
            var evs = new List<Timeline.Ev>(m.Events.Recent(300));
            double watchedH = double.NaN;   /* 17 Dec (T5-4): how much of the 24 h was recorded - "no drops" only means something then */
            try
            {
                var yd = History.Load(DateTime.Today.AddDays(-1)); var td = History.Load(DateTime.Today);
                var today = yd.E.Where(e => e.T >= DateTime.Now.AddDays(-1)).Concat(td.E); foreach (var e in today)   /* 24 hours reach into yesterday */ if (!evs.Any(x => Math.Abs((x.T - e.T).TotalSeconds) < 2 && x.Text == e.Text)) evs.Add(e);
                double cut = DateTime.Now.AddDays(-1).TimeOfDay.TotalSeconds; var mins = new HashSet<int>();
                foreach (var row in yd.M) if (row.Length > 0 && row[0] >= cut) mins.Add((int)(row[0] / 60));
                foreach (var row in td.M) if (row.Length > 0) mins.Add(1440 + (int)(row[0] / 60));
                watchedH = mins.Count / 60.0;
            }
            catch (Exception e) { Program.Log("drops history: " + e.Message); }
            List<Outages.O> mine = null; try { mine = Outages.All(m, 1).Where(o => o.Cause == "you" || o.Cause == "sleep" || o.Cause == "moved").ToList(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drops, your own: " + e.Message); }
            DropsVerdict(m, r, evs, watchedH, mine);
        }
        internal static void DropsVerdict(Monitor m, GuideRun r, List<Timeline.Ev> evs, double watchedH, List<Outages.O> mine = null)
        {
            var since = DateTime.Now.AddHours(-24); evs = evs.Where(e => e.T >= since).OrderBy(e => e.T).ToList();
            // 1 Jan 2027: Wi-Fi turned off by hand, sleep and a change of network aren't drops (the outage list knows them); a lost cable is one
            Func<Timeline.Ev, bool> yours = e => mine != null && mine.Any(o => e.T >= o.From.AddMinutes(-2) && e.T <= o.To.AddSeconds(30)), drop = e => (e.Kind == "wifi" || e.Kind == "inet" || e.Kind == "net") && e.Lv == 2 && !yours(e);
            var drops = evs.Where(drop).ToList();
            int roams = evs.Count(e => e.Kind == "wifi" && Monitor.IsRoamText(e.Text));
            int weak = evs.Count(e => e.Kind == "wifi" && e.Text.StartsWith("Wi-Fi signal fell", StringComparison.Ordinal));
            int vpnDrops = evs.Count(e => e.Kind == "vpn" && e.Lv >= 1);   /* 19 Dec (T168-1): by the event's level (a drop is 1, connected is 0) - never by its words, which change with the voice and the language */
            int vpnBack = evs.Count(e => e.Kind == "vpn" && e.Lv >= 1 && evs.Any(b => b.Kind == "vpn" && b.Lv == 0 && b.T >= e.T && (b.T - e.T).TotalMinutes <= 2));   /* back at once: it fell. Otherwise it may be you, done for the day */
            int netSwitch = evs.Count(e => e.Kind == "net");
            bool wifi; int sig, rate; lock (m.L) { wifi = m.AdapterKind == "Wi-Fi"; sig = m.WifiSignal; rate = m.RxRate; }
            // was the signal weak in the 2 minutes before each drop?
            int weakBefore = drops.Count(d => d.Kind == "wifi" && evs.Any(e => e.T <= d.T && (d.T - e.T).TotalMinutes <= 2 && e.Kind == "wifi" && (e.Text.StartsWith("Wi-Fi signal fell", StringComparison.Ordinal) || e.Text.Contains("link rate dropped"))));
            /* breakB 1/2: each drop is the Wi-Fi's or the internet's own (an internet drop within 2 minutes of a Wi-Fi one is the same drop), and the router's silence recorded beside one counts */
            var wd = drops.Where(d => d.Kind == "wifi").ToList(); var own = drops.Where(d => d.Kind == "inet" && !wd.Any(w => Math.Abs((w.T - d.T).TotalMinutes) <= 2)).ToList();
            var cut = drops.Where(d => d.Kind == "net" && !wd.Any(w => Math.Abs((w.T - d.T).TotalMinutes) <= 2)).ToList(); own = own.Where(d => !cut.Any(w => Math.Abs((w.T - d.T).TotalMinutes) <= 2)).ToList();
            int gwToo = own.Count(d => evs.Any(e => e.Kind == "gw" && e.Lv == 2 && (e.T - d.T).TotalSeconds >= -60 && (e.T - d.T).TotalSeconds <= 180));
            string why = evs.Where(e => e.Kind == "wifi" && e.Text.StartsWith("Why:", StringComparison.Ordinal)).Select(e => e.Text.Substring(4).Trim()).LastOrDefault() ?? "";

            bool weakNow = wifi && sig >= 0 && sig < 40 && (m.Sit == null || m.Sit.NetFault || m.Sit.NoRouter || m.Sit.RouterQuiet);   /* one rule for the row and the verdict: weak counts when something is wrong */
            // then and now are two things: one drop that ended is worth a look; red is a line that keeps dropping, or one that is down now
            var ns = m.Sit; bool downNow = ns != null && ns.NoWayOut; int each = wd.Count + own.Count + cut.Count, dl = each > 1 || downNow ? 2 : 1;   /* 22 Dec: the row counts what the conclusion counts */ string nowOk = ns != null && !downNow && !ns.NoNet && !ns.NetFault ? " It answers now." : "";
            r.Obs("w", drops.Count == 0 ? 0 : dl, "Drops in the last 24 h", drops.Count == 0 ? "none recorded" : each + " (last at " + drops[drops.Count - 1].T.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + ")");
            r.Obs("w", roams > 10 ? 1 : 0, "Hops between access points", roams.ToString(CultureInfo.CurrentCulture));
            r.Obs("w", weak > 3 ? 1 : 0, "Times the signal fell sharply", weak.ToString(CultureInfo.CurrentCulture));
            if (wd.Count > 0) r.Obs("i", weakBefore > wd.Count / 2 ? 1 : 0, "Wi-Fi drops right after the signal fell", weakBefore + " of " + wd.Count);
            if (cut.Count > 0) r.Obs("w", dl, "Times this PC lost its network connection", cut.Count.ToString(CultureInfo.CurrentCulture));
            if (gwToo > 0) r.Obs("w", dl, "Internet drops where the router was silent too", gwToo + " of " + own.Count);
            if (vpnDrops > 0) r.Obs("w", 1, "VPN drops", vpnDrops.ToString(CultureInfo.CurrentCulture));
            if (netSwitch > 0) r.Obs("w", 0, "Network / address changes", netSwitch.ToString(CultureInfo.CurrentCulture));
            if (why != "") r.Obs("w", 1, "Windows' own reason for the last drop", why);
            if (wifi) r.Obs(sig < 0 ? "u" : "w", weakNow ? 1 : sig < 0 ? 3 : 0, "Signal now", sig < 0 ? "hidden by Windows (location is off)" + (rate > 0 ? " · link " + rate + " Mb/s" : "") : sig + "%" + (rate > 0 ? " · link " + rate + " Mb/s" : ""));
            if (!Cfg.History) r.Obs("u", 3, "History", "off - only the last 2 hours are known");

            if (drops.Count == 0 && vpnDrops == 0 && Cfg.History && (double.IsNaN(watchedH) || watchedH < 20)) { r.Conclude(3, double.IsNaN(watchedH) ? "No drops recorded - but the last 24 hours of history couldn't be read, so this can't say there were none." : watchedH < 1 ? "No drops recorded - but AdeeboMeter has only just started watching this PC (less than an hour so far). Leave it running: the next drop is caught, with the time and the reason." : "No drops recorded - but AdeeboMeter only watched about " + Math.Max(0, Math.Round(watchedH)).ToString("0", CultureInfo.CurrentCulture) + " of the last 24 hours. If it happens again while it's running, it records the time and what it saw."); r.GoTab = "changes"; if (watchedH < 1) r.Next.Add("If it is out right now, run What's wrong? - it finds the step that fails."); }
            else if (drops.Count == 0 && vpnDrops == 0 && (roams > 10 || weak > 3 || weakNow)) { r.Conclude(1, "No drops in the last 24 hours - but the Wi-Fi is unsettled: " + string.Join(", ", new[] { roams > 10 ? roams + " hops between access points" : null, weak > 3 ? "the signal fell sharply " + weak + " times" : null, weakNow ? "a weak signal now (" + sig + "%)" : null }.Where(z => z != null).ToArray()) + ". Drops often follow that."); r.Next.Add("Walk my home (in the Lab) finds the rooms the signal doesn't reach."); r.GoTab = "changes"; r.GoLabel = "Open What's happened"; }   /* 19 Dec (T36-5): the amber rows reach the verdict */
            else if (drops.Count == 0 && vpnDrops == 0) { r.Conclude(0, "No drops in the last 24 hours" + (Cfg.History ? "" : " (history is off, so only the last 2 hours)") + ". If it happens again, AdeeboMeter records the time and what it saw."); r.GoTab = "changes"; r.GoLabel = "Open What's happened"; }
            else if (drops.Count == 0 && vpnBack == 0) { r.Conclude(3, "No network drops. The VPN disconnected " + (vpnDrops == 1 ? "once" : vpnDrops + " times") + ", and this can't tell whether you did that. If it wasn't you, look at the VPN app."); r.GoTab = "changes"; r.GoLabel = "Open What's happened"; }
            else if (drops.Count == 0) { r.Conclude(1, "The network stays up; the VPN is what drops: " + (vpnBack == 1 ? "once it" : vpnBack + " times it") + " fell and was back within two minutes. That points to the VPN app or its server; this PC's own link stayed up."); r.GoTab = "changes"; r.GoLabel = "Open What's happened"; }
            else if (cut.Count >= wd.Count && cut.Count >= own.Count) { r.Conclude(dl, "This PC lost its network connection " + (cut.Count == 1 ? "once" : cut.Count + " times") + ": the cable, the dock, the port or the adapter - not your provider. If you unplugged it yourself, all is well."); r.Next.Add("Push the cable in at both ends, or try another cable and another port on the router."); r.GoTab = "changes"; r.GoLabel = "Open What's happened"; }
            else if (own.Count > wd.Count && gwToo * 2 > own.Count) { r.Conclude(dl, "Your router stopped answering too, in " + gwToo + " of the " + own.Count + " times the internet went quiet. That points at the router itself, or " + (wifi ? "the Wi-Fi link" : "the cable") + " to it - before your provider." + (wd.Count > 0 ? " The Wi-Fi also dropped " + wd.Count + (wd.Count == 1 ? " time." : " times.") : "")); r.Next.Add("Restart the router, and look at its lights during the next one: if they go out or it restarts by itself, it's the router or its power."); r.GoTab = "changes"; r.GoLabel = "Open What's happened"; }
            else if (own.Count > wd.Count) { r.Conclude(dl, (wd.Count == 0 ? "This PC's own link stayed up - it was the internet that stopped answering (" : "Mostly it was the internet that stopped answering, with the Wi-Fi still connected (") + own.Count + (own.Count == 1 ? " time" : " times") + ")." + (wd.Count > 0 ? " The Wi-Fi itself dropped " + wd.Count + (wd.Count == 1 ? " time." : " times.") : "") + " That points past this PC: the router, its line, or your provider." + nowOk); r.Next.Add("Check the router's lights during the next one, and restart the modem once."); r.Next.Add("Toolbox › Report for my provider puts the times and the path in one page."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (weakBefore > wd.Count / 2) { r.Conclude(dl, "Most drops come right after the signal fell. Distance, walls or interference can do that."); r.Next.Add("Walk my home (in the Lab) finds the rooms the signal doesn't reach."); r.Next.Add("Moving closer or moving the router usually helps. If not, a mesh point can."); r.GoTab = "link"; r.GoLabel = "Open Your Wi-Fi"; }
            else if (!wifi || sig < 60)   /* "good signal" is said only when it was read and is good (60% and up, as Your Wi-Fi calls it) */
            {
                bool known = wifi && sig >= 0;
                r.Conclude(dl, "The Wi-Fi dropped " + wd.Count + (wd.Count == 1 ? " time" : " times") + (!wifi ? ". This PC isn't on Wi-Fi now, so its signal there isn't known" : !known ? ". Its signal isn't known (Windows hides it while location is off)" : sig < 40 ? ", and its signal is weak now (" + sig + "%) - distance or walls are the likely cause" : ", and its signal is only so-so now (" + sig + "%)")
                    + (known && sig < 40 ? "." : " - so this can't tell distance from a fault in the adapter or the router.") + (why != "" ? " Windows says: " + why : ""));
                r.Next.Add(known ? "Sit closer to the router for a while: if the drops stop, it was the distance." : wifi ? "Turn location on in Windows for a moment to see the signal, or sit next to the router for a while: if the drops stop, it was the distance." : "Go back to Wi-Fi next to the router for a while: if the drops stop, it was the distance."); r.Next.Add("Update the Wi-Fi driver, then restart the router."); r.GoTab = "link"; r.GoLabel = "Open Your Wi-Fi";
            }
            else { r.Conclude(dl, "Wi-Fi drops even with a good signal - that points at the adapter (driver or power saving) or the router, not distance." + (why != "" ? " Windows says: " + why : "")); r.Next.Add("Open Your Wi-Fi: the advisor shows whether Windows' Wi-Fi power saving is on."); r.Next.Add("Update the Wi-Fi driver, then restart the router."); r.GoTab = "link"; r.GoLabel = "Open Your Wi-Fi"; }
            if (roams > 10) r.Next.Add("Many access-point hops: your laptop keeps switching between two routers / mesh points of similar strength.");
            r.NotEst.Add("The router's side of the story - its own log lives on the router.");
            if (wifi && sig < 0) r.NotEst.Add("Signal strength history - Windows hides it without location permission; drops and link rate still count.");
        }

        // ---------- works at home, not on VPN / at work
        static void Vpn(Monitor m, GuideRun r, Action changed)
        {
            string target = (r.Input ?? "").Trim(); bool vpn; lock (m.L) vpn = m.VpnUp;
            r.Obs("w", 3, "VPN", vpn ? "connected" : "not connected right now");
            r.Status = L.T("Looking for overlapping networks..."); changed();
            var ov = PathTools.Overlap(); var bad = ov.FirstOrDefault(x => x[0] == "2") ?? ov.FirstOrDefault(x => x[0] == "1");   /* the worst overlap first */
            r.Obs("w", bad != null ? int.Parse(bad[0], CultureInfo.InvariantCulture) : 0, "Overlapping networks", bad != null ? bad[2] : "none");
            var rules = WhyFails.DnsRules(); var hij = rules.First(); r.Obs(hij[4], int.Parse(hij[0], CultureInfo.InvariantCulture), "DNS for made-up names", hij[2]);
            int nrpt = rules.Count(x => x[1] == "Name rule"); r.Obs("w", 3, "VPN name rules", nrpt > 0 ? nrpt + " rule(s) send company names to the VPN's DNS" : "none");
            string verdict = ""; int lv = 0; bool mtuHole = false, sizeSeen = false;
            if (target != "")
            {
                var px = WhyFails.Proxy(target).FirstOrDefault(); if (px != null) r.Obs("w", 3, "Proxy for " + target, px[2]);
                r.Status = string.Format(L.T("Testing {0}..."), target); changed();
                // "https://intranet.example.com/x", "host:8443" or a bare name: the port test gets host:port, the rest the host
                string tgt = Toolkit.UrlToTarget(target, true), host = Toolkit.HostOnly(target);
                string port = tgt.Contains(":") && !tgt.EndsWith("]", StringComparison.Ordinal) ? tgt : tgt + ":443"; var pt = WhyFails.Port(port).First();
                r.Obs("m", int.Parse(pt[0], CultureInfo.InvariantCulture), "Door (TCP) to " + port, pt[2]);
                // the door's verdict stands on its own - it must not depend on the packet-size step below finding the address
                if (pt[0] == "2") { verdict = pt[1] == "Name" || pt[1] == "Input" ? "Couldn't test " + target + ": " + pt[2] + "." : "The door to " + port + " doesn't open from this network (" + pt[2] + ") - a firewall on the way (yours, the VPN's or theirs) blocks it, or the server is down. At home the path is different, so it may work there."; lv = 2; }
                var dst = Icmp.Resolve4(host);
                if (dst != null)
                {
                    r.Status = L.T("Checking the packet size on the way..."); changed();
                    var hops = PathTools.Trace(dst, 20, () => false); var lastH = hops.LastOrDefault(h => h.Ip != "");
                    // bug-hunt ML-98: without the VPN up this is the direct path - a size problem there isn't the VPN's, so it's said so and never red here
                    if (lastH != null) { PathTools.MtuAt(dst, lastH, 1500); mtuHole = vpn && lastH.BlackHole; sizeSeen = lastH.Mtu > 0; PathSize(r, lastH, target, vpn, ref verdict, ref lv); }
                }
            }
            VpnVerdict(r, target, vpn, bad, hij, nrpt, verdict, lv, mtuHole, sizeSeen);
        }
        // the biggest packet the far end took: its row, and the verdict when big ones vanish - only the VPN's doing when the VPN is up
        internal static void PathSize(GuideRun r, PathTools.Hop lastH, string target, bool vpn, ref string verdict, ref int lv)
        {
            r.Obs("m", lastH.BlackHole ? (vpn ? 2 : 1) : lastH.Mtu <= 0 ? 3 : lastH.Mtu < 1280 ? 1 : 0   /* 1280 and up is a normal size for a VPN, as Check a destination says */, vpn ? "Biggest packet that gets there" : "Biggest packet that gets there (direct, not through the VPN)", lastH.Mtu > 0 ? lastH.Mtu + " bytes - " + lastH.MtuNote : lastH.MtuNote);
            if (lastH.BlackHole && verdict == "") { verdict = !vpn ? "Big packets vanish on the direct way to " + target + " (an MTU black hole at " + lastH.Mtu + " bytes): small requests work, anything bigger can hang. No VPN was up, so this isn't the VPN's doing - a link or firewall on the way. Connect the VPN and run this again to test its path." : "Big packets vanish on the way to " + target + " (an MTU black hole at " + lastH.Mtu + " bytes): small requests work, anything bigger hangs - pages half-load, file shares stall. The VPN or a firewall needs to lower the size (MSS clamping) - tell IT this number."; lv = vpn ? 2 : 1; }
        }
        // the answer from what was found: verdict and lv as the door and the packet size left them ("" = nothing yet)
        internal static void VpnVerdict(GuideRun r, string target, bool vpn, string[] bad, string[] hij, int nrpt, string verdict, int lv, bool mtuHole, bool sizeSeen)
        {
            if (verdict == "" && bad != null && bad[0] == "2") { verdict = bad[2] + " - addresses in that range can only be reached on one of them, so company servers there look 'down' from home. Change the home router's network (e.g. to 192.168.77.x)."; lv = 2; }
            // a level-1 overlap (the VPN's routes cover the home network) is on screen too - never "looks fine" next to it
            if (verdict == "" && bad != null && bad[0] == "1") { verdict = bad[2] + " - while the VPN is up, devices on your home network in that range (printers, a NAS) may not be reachable, and company servers there may not be either."; lv = 1; }
            if (verdict == "" && hij[0] == "2" && nrpt == 0 && vpn) { verdict = "Your DNS answers names that don't exist and the VPN sets no name rules, so company names may land on the provider's page instead of the company server."; lv = 1; }
            if (verdict == "" && mtuHole) { verdict = "Full-size packets to " + target + " vanish on the way through the VPN (an MTU black hole) - small requests work, big ones hang. IT can lower the VPN's MTU or clamp TCP MSS."; lv = 2; }
            /* 19 Dec (T36-3): a refused door, a small packet size and a DNS that answers made-up names are said - never "looks fine" over them */
            if (verdict == "" && hij[0] == "2") { lv = 1; verdict = "Your DNS answers names that don't exist - " + (nrpt > 0 ? "the VPN's name rules cover company names, but a name they miss may land on the provider's page instead." : "company names may land on the provider's page.") + " Ask IT whether the VPN should set its own DNS."; }
            if (verdict == "" && target != "") { var door = r.ObservedCopy().FirstOrDefault(o => o[2].StartsWith("Door (TCP) to ", StringComparison.Ordinal)); if (door != null && door[1] == "1") { lv = 1; verdict = "The server " + target + " answers, but nothing listens on that door (" + door[3] + ") - check the port, or whether the service is running."; } }
            if (verdict == "" && target != "") { var size = r.ObservedCopy().FirstOrDefault(o => o[1] == "1" && o[2].IndexOf("packet", StringComparison.OrdinalIgnoreCase) >= 0); if (size != null) { lv = 1; verdict = "Packets to " + target + " are limited on the way (" + size[3] + ") - big transfers can stall. IT can lower the VPN's MTU or clamp TCP MSS."; } }
            /* 19 Dec (T39-3): the DNS row's other levels reach the verdict too - amber is said, "couldn't tell" keeps it from "looks fine" */
            if (verdict == "" && hij[0] == "1") { lv = 1; verdict = "DNS: " + hij[2] + "."; }
            if (verdict == "" && !vpn && target != "") { verdict = "You're not on the VPN right now, so this tested the direct path to " + target + " - not the VPN path where the problem is. Connect the VPN and run this again."; lv = 3; }
            if (verdict == "") { verdict = target == "" ? "Nothing obvious on this PC. Type the server or site that fails in the box and run this again - it then tests the door, the proxy and the packet size to it." : "The path to " + target + " looks fine from here: the door opens" + (sizeSeen ? SizeWords(r) : " (the biggest packet that gets there couldn't be measured)") + ". The difference is likely in the server's own rules (who it accepts) or your account."; lv = 0; }
            if (lv == 0 && hij[0] == "3") { lv = 3; verdict += " (DNS for made-up names couldn't be tested: " + hij[2] + ".)"; }
            r.Conclude(lv, verdict);
            r.Next.Add("Toolbox > MTU per hop shows exactly where the size drops."); r.Next.Add("Toolbox > Which proxy does this URL use? for browser-only failures.");
            r.NotEst.Add("The company firewall's rules - only IT can see those.");
            r.NotEst.Add("What the VPN does inside its tunnel.");
            r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox";
        }

        // the size the row above measured: full, or a tunnel's normal smaller one
        static string SizeWords(GuideRun r)
        {
            var row = r.ObservedCopy().LastOrDefault(o => o[2].StartsWith("Biggest packet", StringComparison.Ordinal)); var n = row == null ? null : System.Text.RegularExpressions.Regex.Match(row[3], "^([0-9]+) bytes"); int b = n != null && n.Success ? int.Parse(n.Groups[1].Value, CultureInfo.InvariantCulture) : 1500;
            return b >= 1500 ? " and full packets get through" : " and packets of " + b + " bytes get through, a normal size for a tunnel";
        }

        // ---------- my PC is slow
        static void Pc(Monitor m, GuideRun r, Action changed)
        {
            r.Status = AdeeboMeter.L.T("Reading the PC's counters..."); changed();
            foreach (var row in PcHealth.Pressure(m)) r.Obs(row[4], int.Parse(row[0], CultureInfo.InvariantCulture), row[1], row[2]);
            double cpu = m.Cpu.Avg(10); var unread = new List<string>();   /* hunt 19 T3-1: what couldn't be checked - never "all fine" over it */
            if (double.IsNaN(cpu)) { r.Obs("u", 3, "Processor busy", "not measured yet"); unread.Add("the processor"); }
            else r.Obs("w", cpu > 90 ? 2 : cpu > 75 ? 1 : 0, "Processor busy", cpu.ToString("0", CultureInfo.CurrentCulture) + "%");
            r.Status = AdeeboMeter.L.T("Checking background jobs..."); changed();
            var bg = PcHealth.Background(); foreach (var row in bg.Where(x => x[0] != "0" || x[1] != "Background jobs").Take(4)) r.Obs(row[4], int.Parse(row[0], CultureInfo.InvariantCulture), row[1], row[2]);
            var hung = m.Events.Recent(300).Where(e => e.Kind == "pc" && e.T > DateTime.Now.AddHours(-2)).ToList();
            r.Obs("w", hung.Count > 0 ? 1 : 0, "Frozen windows (2 h)", hung.Count == 0 ? "none" : string.Join("; ", hung.Take(3).Select(e => e.Text)));
            /* 22 Dec (truth test): what is busy now is read before the quick disk test, so the test's own reading and writing isn't in it */
            List<string[]> why = new List<string[]>(); try { why = HwTools.WhySlow(m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("why slow: " + e.Message); unread.Add("memory, disk and drivers (Windows didn't answer)"); }
            r.Status = AdeeboMeter.L.T("Quick disk test and the hidden reasons (restarts, errors, memory lanes)..."); changed();
            var quick = new List<string[]>(); try { quick = Toolkit.Guarded(rr => HwTools.Quick(m, rr), new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(40) }, 70) ?? new List<string[]>(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("quick hw: " + e.Message); }
            foreach (var q in quick) r.Obs(q[4], int.Parse(q[0], CultureInfo.InvariantCulture), q[1], q[2] + (q[3] != "" ? " - " + q[3] : ""));
            var cap = PcRecord.Judge(PcRecord.Last(120), DateTime.Now); bool pcHit2 = cap.Who == "pc" || cap.Who == "both", pcUnclear2 = !pcHit2 && (cap.PcBlind || cap.Who == "unknown");   /* T82-1 */
            if (cap.Pts.Count >= 3) r.Obs("m", pcHit2 ? cap.Lv : pcUnclear2 ? 3 : 0, "The last 2 minutes", pcHit2 ? cap.Cause : pcUnclear2 ? "not cleared - the PC's own counters weren't readable" : "quiet");
            string pat = PcRecord.Pattern(); if (pat != "") r.Obs("m", 3, "When it felt slow before", pat);
            if (quick.Count == 0) unread.Add("the quick disk test");
            foreach (var w in why.Where(x => x[1] != "Verdict" && x[0] != "-1")) r.Obs(w[4] == "" ? "i" : w[4], int.Parse(w[0], CultureInfo.InvariantCulture), w[1], w[2]);
            var whyV = why.FirstOrDefault(x => x[1] == "Verdict");
            var obs = r.ObservedCopy(); Func<string, int> L = name => obs.Where(o => o[2].StartsWith(name, StringComparison.Ordinal)).Select(o => int.Parse(o[1], CultureInfo.InvariantCulture)).Where(lv => lv != 3).DefaultIfEmpty(0).Max();   /* 20 Dec: 3 is "couldn't read" - it read as worse than amber and blamed the processor */
            // the step-by-step answer (what's full, what that does, the maths, why, the fix) beats a one-liner
            if (whyV != null && whyV[0] == "2") { r.Conclude(2, whyV[2]); r.Next.Add("Toolbox > Hardware nerds > Why is this PC struggling? shows the same steps as a picture, with what each fix gives back."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (L("Memory read back") == 2) { r.Conclude(2, "Memory is full: Windows keeps reading programs back from the disk, which is what makes everything feel slow. Close the heaviest app (What's running, sorted by memory)."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; }
            // committed = memory programs have been promised (RAM + page file). Full is a crash risk, not slowness by itself
            else if (L("Committed memory") == 2) { r.Conclude(2, "Almost all memory is promised to programs (memory plus the page file)" + (L("Memory read back") >= 1 ? ", and Windows has started reading some back from the disk" : " - nothing is being swapped yet, so this isn't what slows it now") + ". The next big app may fail to open or crash. Close the heaviest app (What's running, sorted by memory), or let Windows grow the page file."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; }
            else if (L("Disk latency") == 2) { r.Conclude(2, "The disk is what's slow: each request takes far longer than normal. Toolbox › Disk shows what is using it and whether Windows sees it failing."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (cpu > 90) { r.Conclude(2, "The processor is maxed out (" + cpu.ToString("0", CultureInfo.CurrentCulture) + "%) - see which program in What's running."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; }
            else if (whyV != null && whyV[0] == "1" && why.Any(x => x[1] == "1. Symptom")) { r.Conclude(1, whyV[2]); r.Next.Add("Toolbox > Hardware nerds > Why is this PC struggling? shows the same steps as a picture, with what each fix gives back."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; }
            else if (L("Processor speed") >= 1) { r.Conclude(1, "The processor is being held back (" + HwLive.HeldWhyNow() + ") - it runs well below its speed."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (L("Driver interrupts") >= 1) { r.Conclude(1, "A driver keeps the processor busy with interrupts - the classic cause of stutter and crackling audio. Update Wi-Fi, audio and graphics drivers."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (bg.Any(x => x[0] == "1")) { r.Conclude(1, "A background job is busy right now (" + bg.First(x => x[0] == "1")[1] + ") - it finishes on its own."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (hung.Count > 0) { r.Conclude(1, "The PC itself is fine, but a program keeps freezing (" + hung[0].Text + ")."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (cpu > 75) { var hog = Culprit.Of(m); r.Conclude(1, "The processor is " + cpu.ToString("0", CultureInfo.CurrentCulture) + "% busy" + Culprit.Row(hog) + ". It keeps up for now, but other programs get less of it."); r.GoTab = "procs"; r.GoLabel = "Open What's running"; }
            else if (quick.Any(q => q[0] == "2")) { var q = quick.First(z => z[0] == "2"); r.Tip = Rank.Standing("", q[1], q[2]); r.Conclude(2, q[1] + ": " + q[2] + (q[3] != "" ? ". " + q[3] : "")); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (quick.Any(q => q[0] == "1")) { var q = quick.Where(z => z[0] == "1").OrderBy(z => Rank.Weak(z[1]) ? 1 : 0).First(); r.Tip = Rank.Standing("", q[1], q[2]); r.Conclude(1, "Nothing is slow right this second, but: " + q[1].ToLowerInvariant() + " - " + q[2] + (q[3] != "" ? ". " + q[3] : "")); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (unread.Count > 0) { r.Conclude(3, "Nothing looked slow in what could be checked - but " + string.Join(", ", unread) + " couldn't be. Run it again in a minute."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else if (r.ObservedCopy().Any(o => o[1] == "1" || o[1] == "2"))   /* 19 Dec (T32-1): an amber or red row above is never followed by "all fine" */
            { var amber = r.ObservedCopy().Where(o => o[1] == "1" || o[1] == "2").OrderByDescending(o => o[1]).Select(o => o[2] + ": " + o[3]).Take(3).ToList(); r.Conclude(r.ObservedCopy().Any(o => o[1] == "2") ? 2 : 1, "Nothing badly slow, but not everything is clean: " + string.Join("; ", amber) + "."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            else { r.Conclude(0, "Nothing on this PC looks slow right now: processor, memory, disk and drivers. If one app is slow, it may be that app or the network - try The internet is slow."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; }
            r.Next.Add("When it feels slow next time, press Ctrl+Alt+S (or the tray menu): the moment is frozen and judged - this PC, the internet, or the app.");
            r.Next.Add("Toolbox > Hardware nerds: each part against its own ceiling (disk, memory, graphics, processor) and the hidden reasons.");
            r.Next.Add("Toolbox > Crashes and hangs, Slow leaks and What changed in 7 days - if it got slow recently, start there.");
            r.Next.Add("History > Replay now shows disk and memory for every minute: find when it was slow.");
            r.NotEst.Add("Why Windows took long to start - that log is admin-only.");
            r.NotEst.Add("Which files a program is writing - that needs a system trace (admin).");
        }
    }
}
