// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;

#pragma warning disable 0420
namespace AdeeboMeter
{
    // ================================================================== the network watch: what the pings and lookups mean
    // The rings, the network's state and every rule over them, with nothing of Windows in it. The Windows app (Monitor) and the
    // Linux engine (linux/Engine.cs) both sit on this one class, so the two can never judge the same line differently.
    // tools/replay proves a change here changes no verdict. C# 5, like everything in src.
    abstract class NetWatch
    {
        // ---------- what each system answers in its own way
        protected abstract double AskPing(string host);          /* one ping: ms, or NaN */
        protected abstract double AskTcp(IPAddress ip);          /* a connection to port 443: ms, or NaN */
        protected abstract bool AskSignIn(bool everAnswered);    /* does a sign-in page answer instead of the test page? */
        protected virtual int AskInternet() { return -1; }       /* the system's own "internet?" answer: 1 yes, 0 only the local network, -1 not known */
        protected virtual void ForgetNet() { }                   /* a new network: that answer was about the last one */
        // 28 Dec, the Linux engine's independent testers: rules that were wrong in real networks. On for Linux; off here, so the Windows app says
        // exactly what 2.0.0 says until Adeeb wants them there too. Off or on, tools/replay shows what changes
        protected virtual bool Surer { get { return false; } }
        internal bool SurerNow { get { return Surer; } }
        protected virtual bool RouterSure() { return true; }     /* are three misses enough for this router? (one that ignores half its pings is not dead) */
        protected DateTime missAt = DateTime.MinValue;           /* the first miss of the present silence */
        protected virtual void RouterCame() { }                  /* the router just answered (called under L) */
        protected virtual void Woken() { }
        protected virtual void RedOver(TimeSpan red) { }
        internal virtual bool SnapOffline { get { return OfflineNow; } }
        protected virtual string NoNetworkText { get { return "No network on this PC (Wi-Fi off, cable out or airplane mode)"; } }
        public readonly object L = new object();
        public Ring Cpu = new Ring(120), Mem = new Ring(120), Commit = new Ring(120), Disk = new Ring(120);
        public Ring Down = new Ring(120), Up = new Ring(120);
        public Ring GwPing = new Ring(30), NetPing = new Ring(30), Loss = new Ring(20), Dns = new Ring(12); internal readonly Ring NetLate = new Ring(20), GwLong = new Ring(120), NetLong = new Ring(120), GwHist = new Ring(3200), NetMark = new Ring(120), NetWhen = new Ring(120), OtherUp = new Ring(30); internal double GwSeq; internal DateTime NetOkAt = DateTime.MinValue, NamesFailAt = DateTime.MinValue, NamesBadAt = DateTime.MinValue, PageAt = DateTime.MinValue; internal int PageState; protected int tcpRun; internal bool ViaTcpNow;   /* the last 120 answers of each hop, for loss too thin for a short count */
        public long NetTries, NetLostN; protected int icmpMiss;   /* internet probes and lost ones since the network last changed (the Loss lab needs more than 20) */
        public string Adapter = "", AdapterKind = "LAN" /* until LinkRead */, LinkSpeed = "", Gateway = "", DnsServer = "", IfaceId = "", Gateway6 = "";   /* Gateway6: an IPv6-only network's router (no IPv4 gateway at all) */
        public bool VpnUp; public string VpnName = "", VpnSet = ""; public int VpnMtu, PrimaryMtu; public bool PhysUp = true; internal bool OnLink;   /* OnLink (Windows only): a dial-up, PPPoE or mobile link that is the way out and has no router address */   /* VpnSet: every VPN adapter that's up (an always-on one like Tailscale hid a work VPN connecting); PhysUp: a real cable or Wi-Fi adapter is up */
        protected DateTime linkReadAt = DateTime.MinValue; public bool LinkRead; /* 21 Dec: the adapters were read once - before that the kind isn't known (a Wi-Fi PC said "LAN - fine") */ public bool HasWifi; public int WifiSignal = -1; public string Ssid = "", WifiChannel = "";
        public bool GwEverReplied, NetEverReplied, DnsFailedLast; public int NetNeverN; /* probes in a row with no answer, on a network that has never answered */ public string Apipa = "";   /* an adapter that is up with only a 169.254 address: no answer from DHCP */
        // networks that block ping (many company and hotel networks): the internet check falls back to timing a TCP connection
        // to port 443 of the same address - opened and closed at once, nothing is sent over it
        public bool NetIcmpEver, NetViaTcp;
        public string NetTarget = "1.1.1.1";
        public readonly Timeline Events = new Timeline();
        string pAdapter, pGw, pDns, pIp; bool pVpn;
        DateTime netDownSince, netDownMono;
        public bool NetQuiet { get { return netDown >= 3; } }
        // an engine that starts again: the outage it was in goes on (Linux; the Windows app never calls these two)
        internal DateTime DownSince { get { return netDown >= 3 ? netDownSince : DateTime.MinValue; } }
        protected void StillDown(DateTime since) { netDown = 3; netDownSince = since; netDownMono = Clock.Mono - (DateTime.Now - since); gwNoted = true; }
        protected void ClockMoved(TimeSpan by) { if (netDownSince != default(DateTime)) netDownSince += by; if (OutTo != default(DateTime)) { OutFrom += by; OutTo += by; } }   /* a device without a clock battery got its time */
        protected int netDown; int prevLevel = -1; DateTime redFrom = DateTime.MinValue; bool gwFlag; double gwBase = double.NaN; int gwBaseN; string gwBaseFor = "";
        protected volatile bool netChanged, netHard;   /* netHard: woke up or every connection dropped - start afresh even on the same network */
        protected int level; protected string headline;   /* null until the first verdict: BuildSnap says "Waking up..." in the language picked now (2 Dec: it stayed English in Bengali) */
        protected int[] path = { 3, 3, 3, 3, 3 };
        protected readonly AutoResetEvent wake = new AutoResetEvent(false);
        // the middle of the last lookups that answered (the lower one of two): one slow answer is never "DNS is slow"
        internal static double DnsMedian(double[] last)
        {
            var ok = (last ?? new double[0]).Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList();
            return ok.Count == 0 ? double.NaN : ok[(ok.Count - 1) / 2];
        }
        public const string V6Target = "2606:4700:4700::1111";   /* 1.1.1.1's IPv6 address: the internet check on an IPv6-only network */
        protected volatile int netGen; protected DateTime netJoinedAt = Clock.Mono; bool gwNoted; DateTime gwOkAt = DateTime.MinValue, namesOkAt = DateTime.MinValue; public volatile bool NetProxied;   /* netGen: goes up with each new network; netJoinedAt: when this one was joined */   /* web traffic from this PC goes through a proxy (asked only while the internet hasn't answered) */
        // ---------- 1.1.8 network rules, out of the probe loop so the self-test can drive them with made-up samples
        DateTime movedAt = DateTime.MinValue; protected bool woke;
        internal volatile int VpnWay = -1; protected volatile List<int> vpnIdx = new List<int>();   /* does the internet go through the VPN? 1 yes, 0 no (a split VPN: company traffic only), -1 not known */
        protected string joinedId; int okRoute;   /* joinedId: the network this PC last started fresh on; okRoute: the adapter the internet last answered through */
        // one router ping's answer (NaN = no answer)
        internal void GwSample(double g)
        {
            lock (L)
            {
                GwPing.Add(g); if (GwEverReplied || !double.IsNaN(g)) { GwLong.Add(g); GwHist.Add(g); GwSeq++; } GwAt = Clock.Mono; if (!double.IsNaN(g)) { GwEverReplied = true; gwOkAt = GwAt; } GwAnswering = !double.IsNaN(g);
                if (!double.IsNaN(g)) RouterCame();   /* Windows: how long a cable took to work */
            }
        }
        // what a check someone started saw when it tried a web page (nothing is sent for this). Not during an outage: that says enough by itself
        internal void PageSaw(bool ok, int epoch) { var s = Sit; if (epoch != Epoch || !ok && s != null && s.NoWayOut) return; lock (L) { PageState = ok ? 1 : -1; PageAt = Clock.Mono; } }
        protected void ClearNet() { NetLong.Clear(); NetMark.Clear(); NetWhen.Clear(); tcpRun = 0; }
        void KeepNet(double n) { NetLong.Add(n); NetMark.Add(GwSeq); NetWhen.Add((Clock.Mono - DateTime.MinValue).TotalSeconds); }
        // 22 Dec (truth test: 30% loss called "all quiet"): where ping isn't answered a connection is the measurement, and Windows sends a lost
        // first packet again after 1 s - so 1,008 ms where 6 is usual was most likely a second try. Most likely, not measured: it stays an
        // answer and never counts in the loss figure. It is kept beside it (NetLate), and the judge says "may be getting lost"
        internal static bool SecondTry(double ms, double[] before)
        {
            if (double.IsNaN(ms) || ms < 990) return false; var ok = before.Where(v => !double.IsNaN(v)).ToArray(); if (ok.Length < 3) return false;
            double usual = Ring.Middle(ok); return usual < 400 && ms >= 990 + usual * 0.5 && ms <= 1100 + usual * 2;
        }
        // one internet probe's answer (NaN = no answer), and the adapter Windows sent it out of (-1 = not known)
        internal void NetSample(double n, string tgt, int route)
        {
            bool chg = netChanged;   /* a network change seen while this probe was out: its miss belongs to the old network */
            bool moved = double.IsNaN(n) && okRoute > 0 && route > 0 && route != okRoute && (movedAt == DateTime.MinValue || (Clock.Mono - movedAt).TotalSeconds > 120);   /* 21 Dec (Tomas 9): moving back and forth isn't a new network each time - a half-working VPN; its misses count */   /* the way out moved (a full-tunnel VPN took the route after its address event) */
            if (moved) { movedAt = Clock.Mono; netHard = true; netChanged = true; wake.Set(); Program.Log("monitor: the route to " + tgt + " moved to another adapter - checking afresh"); }
            if ((chg || moved) && double.IsNaN(n) || chg && woke) return;   /* never a miss, never an outage: the next round starts this network afresh */
            if (!double.IsNaN(n) && route > 0) okRoute = route;
            if (route > 0) VpnWay = vpnIdx.Contains(route) ? 1 : 0;
            lock (L) { bool late = ViaTcpNow && !NetIcmpEver && SecondTry(n, NetPing.Values(30)); NetPing.Add(n); netAt = Clock.Mono; if (!double.IsNaN(n)) NetEverReplied = true; else if (!NetEverReplied) NetNeverN++; if (!double.IsNaN(n)) NetOkAt = Clock.Mono;
                /* a lost ping rescued by a connection: the address is there, but nothing is known about loss - neither an answer nor a miss. After ten
                   of them in a row ping itself is blocked here, and the connections are the measurement */
                bool rescued = ViaTcpNow && NetIcmpEver && !double.IsNaN(n); if (rescued) tcpRun++; else if (!double.IsNaN(n)) tcpRun = 0;
                if (NetEverReplied && (!rescued || tcpRun > 10)) { KeepNet(n); Loss.Add(double.IsNaN(n) ? 1 : 0); NetLate.Add(late ? 1 : 0); NetTries++; if (double.IsNaN(n)) NetLostN++; } }
            if (!NetEverReplied && !Surer) return;
            if (double.IsNaN(n) && netDown >= 1 && OtherAnswers()) { if (Surer) BackSaid(); netDown = 0; NamesOurs(); }   /* 22 Dec: only the measuring address is quiet - another one answers, so it's no outage */
            else if (double.IsNaN(n))
            {
                if (netDown == 0) missAt = Clock.Mono; NamesMiss(); if (++netDown > 3 && netDown <= 12 && !gwNoted && RouterFirst()) { gwNoted = true; Events.Add(2, "gw", AdeeboMeter.L.T("Your router isn't answering either.")); }   /* review r3: a slower router check catches up within the next misses */
                if (netDown == 3) { netDownMono = Surer ? missAt : Clock.Mono; netDownSince = Surer ? DateTime.Now - (Clock.Mono - missAt) : DateTime.Now; gwNoted = false; if (RouterFirst()) { gwNoted = true; Events.Add(2, "gw", AdeeboMeter.L.T("Your router isn't answering either.")); }   /* Outages.CauseOf: level 2 "gw" at the start = the router, not the provider */ Events.Add(2, "inet", Voice.P("The internet went quiet - no replies from " + tgt + ".", "Internet unreachable (no reply from " + tgt + ").")); }
            }
            else { BackSaid(); NamesBack(netDown >= 3); netDown = 0; }
        }
        void BackSaid() { if (netDown >= 3) Events.Add(0, "inet", "Internet back after " + Timeline.Ago(Clock.Mono - netDownMono) + " (down " + (DateTime.Now - (Clock.Mono - netDownMono)).ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + " - " + DateTime.Now.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + ")"); }   /* an outage that was said gets its end, whichever address answers first */
        // ---------- 22 Dec (the true cause): a second, independent address - and, on a network where nothing was confirmed yet, Windows'
        // sign-in test - asked only while the first address looks wrong. Nothing extra is sent on a healthy line.
        internal readonly Ring Other = new Ring(30); DateTime otherAt = DateTime.MinValue, signAt = DateTime.MinValue; int signBusy; internal volatile int SignInSeen;   /* 1 = a sign-in page answers instead of Windows' test page */
        internal DateTime OtherAt { get { return otherAt; } }
        internal static string OtherOf(string target) { return target == V6Target ? "2001:4860:4860::8888" : target == "8.8.8.8" ? "1.1.1.1" : "8.8.8.8"; }
        internal bool LooksWrong()
        {
            if (NetProxied) return false; double[] v; bool vpn; lock (L) { v = NetPing.Values(10); vpn = VpnUp; } if (v.Length < 2) return false;
            if (v.Count(double.IsNaN) >= 2 || double.IsNaN(v[v.Length - 1]) && double.IsNaN(v[v.Length - 2])) return true;
            double ug, un, ms = Ring.Middle(v.Skip(Math.Max(0, v.Length - 5)).ToArray()); Baseline.Usual(Brain.NetKey, out ug, out un);
            return Situation.SlowLv(ms, un, vpn ? Situation.NetAmberVpn : Situation.NetAmber, vpn ? Situation.NetRedVpn : Situation.NetRed, vpn ? Situation.NetAmberVpn : Situation.NetAmber) > 0;
        }
        internal void OtherForTest(double ms) { OtherSample(ms, ms); }
        // ping: its own answer or NaN; up: how long it took to reach it at all - by ping, or by a connection, which resends what gets lost and so says nothing about loss
        internal void OtherSample(double ping, double up) { lock (L) { Other.Add(ping); OtherUp.Add(up); otherAt = Clock.Mono; } }
        internal void LookTwice() { if (Surer && (netDown == 3 || tcpRun == 3)) SignAgain(); bool wrong = LooksWrong(); if (wrong) SecondLook(); if (SignInSeen == 1 || UnconfirmedNow || wrong && !NetIcmpEver || Surer && (netDown >= 3 || tcpRun >= 3)) SignLook();   /* a sign-in page can come back on a network that worked */ }
        internal bool OtherAnswers() { lock (L) return (!Surer || otherAt > missAt) && (Clock.Mono - otherAt).TotalSeconds <= 3 * Math.Max(NetSecNow, 5) + 10 && !double.IsNaN(OtherUp.Last); }
        internal void SecondLook(bool now = false)
        {
            string tgt; bool dead; double age = (Clock.Mono - otherAt).TotalSeconds;
            lock (L) { if (age > SituationNow.OtherKeepSec) { Other.Clear(); OtherUp.Clear(); } tgt = OtherOf(Gateway == "" && Gateway6 != "" ? V6Target : NetTarget); var o = OtherUp.Values(4); dead = o.Length == 4 && o.All(double.IsNaN); }
            if (dead && age < 60 && !now) return;   /* a dead line is asked once a minute, so the router's own pings aren't held up */
            double ping = AskPing(tgt), ms = ping; if (double.IsNaN(ms)) { IPAddress ip; if (IPAddress.TryParse(tgt, out ip)) ms = AskTcp(ip); }
            OtherSample(ping, ms); bool over = false;
            // three in a row: the measuring address is the dead thing, not the line - the other one takes over, with a fresh count
            lock (L) { var o = Other.Values(3); if (Other.Values(30).All(double.IsNaN)) o = OtherUp.Values(3);   /* it never answers ping: being reached has to do */ var v = NetPing.Values(3); if (Gateway != "" && o.Length == 3 && v.Length == 3 && v.All(double.IsNaN) && !o.Any(double.IsNaN)) { Program.Log("monitor: " + NetTarget + " went quiet while " + tgt + " answers - measuring with that one"); NetTarget = tgt; Loss.Clear(); ClearNet(); KeepNet(ms); NetPing.Add(ms); Loss.Add(0); NetEverReplied = true; Other.Clear(); OtherUp.Clear(); otherAt = DateTime.MinValue; over = Surer; if (!over) netDown = 0; NamesOurs(); } }
            if (over) { BackSaid(); netDown = 0; }
        }
        // Windows' own sign-in test, on a network where no ping was ever answered: at most every 5 minutes, every minute while a page is up
        protected void SignAgain() { if ((Clock.Mono - signAt).TotalSeconds >= 10) signAt = DateTime.MinValue; }   /* ping answers again: the page is looked at now, not in a minute */
        void SignLook()
        {
            if (!Cfg.Portal || Policy.NoOnline || (Clock.Mono - signAt).TotalSeconds < (SignInSeen == 1 ? 60 : 300) || System.Threading.Interlocked.CompareExchange(ref signBusy, 1, 0) != 0) return;
            int g0 = netGen; bool ever; lock (L) ever = NetEverReplied; signAt = Clock.Mono;
            new Thread(() => { try { bool page = AskSignIn(ever); if (g0 == netGen) SignInSeen = page ? 1 : 0; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("sign-in look: " + e.Message); } finally { System.Threading.Interlocked.Exchange(ref signBusy, 0); } }) { IsBackground = true, Name = "signin" }.StartLow(ThreadPriority.BelowNormal);
        }
        // 22 Dec (truth test): when two of the last ten went unanswered it asks up to 24 times (12 s at most) - a line that loses one in five needs that many to prove it
        // a check someone started: up to 9 questions at once, only when the address looks wrong and the background hasn't asked enough
        internal void LookAgain()
        {
            if (Cfg.NetSec == 0 || Policy.NoInternetCheck || !LooksWrong()) return;
            var t0 = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 24 && t0.Elapsed.TotalSeconds < 12; i++) { double[] o; double[] v; lock (L) { o = (Clock.Mono - otherAt).TotalSeconds <= 60 ? Other.Values(30) : new double[0]; v = NetPing.Values(30); } bool dead = v.Length > 1 && double.IsNaN(v[v.Length - 1]) && double.IsNaN(v[v.Length - 2]); if (o.Length >= (dead ? 2 : v.Skip(Math.Max(0, v.Length - 10)).Count(double.IsNaN) >= 2 ? 24 : v.Count(double.IsNaN) >= 3 ? 9 : 3)) return; SecondLook(true); }
        }
        // a new network (or a VPN on or off, or a wake-up): nothing measured on the last one is judged on this one
        internal void NewNetwork()
        {
            /* 21 Dec (Tomas 11): after a sleep it isn't known that anything changed - the outage before the lid closed is a real one */
            bool slept = woke; woke = false; bool goesOn = Surer && !slept && netDown >= 3;   /* the silence goes on over the change: one outage, over at the first answer */
            if (netDown >= 3 && !goesOn) Events.Add(1, "inet", (slept ? "PC slept" : "Network changed") + " while the internet was quiet (down since " + netDownSince.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + ") - checking afresh");
            netChanged = false; netHard = false; netGen++; netJoinedAt = Clock.Mono; gwNoted = false; icmpMiss = 0; okRoute = 0; VpnWay = -1;
            lock (L) { NetPing.Clear(); ClearNet(); Loss.Clear(); NetLate.Clear(); NetTries = 0; NetLostN = 0; NetEverReplied = false; NetNeverN = 0; NetIcmpEver = false; NetViaTcp = false; if (!goesOn) netDown = 0; GwPing.Clear(); GwLong.Clear(); GwHist.Clear(); GwSeq = 0; GwEverReplied = false; Dns.Clear(); DnsFailedLast = false; NamesFailAt = DateTime.MinValue; NamesBadAt = DateTime.MinValue; namesOut = 0; namesOpen = false; namesPrev = DateTime.MinValue; OutEnd = DateTime.MinValue; PageAt = DateTime.MinValue; PageState = 0; Other.Clear(); OtherUp.Clear(); otherAt = DateTime.MinValue; }
            SignInSeen = 0; signAt = DateTime.MinValue; NetProxied = false; gwMacKey = ""; gwMac = "";   /* a new network: its router is judged on its own, never on the last network's */
            ForgetNet();   /* Windows' "internet?" answer about the last network isn't this one's (a sign-in page must not look confirmed) */
        }
        // what makes a network this one: the adapter, its router, every VPN that's up, and the Wi-Fi name (Ssid last)
        internal string NetId() { lock (L) return IfaceId + "|" + Gateway + "|" + Gateway6 + "|" + Adapter + "|" + VpnUp + "|" + VpnSet + "|" + Ssid; }
        // the same network: every part alike, except a Wi-Fi name not known on one side (Windows hid it for a moment)
        internal static bool SameNet(string joined, string now)
        {
            if (joined == null || joined == now) return true;
            int a = joined.LastIndexOf('|'), b = (now ?? "").LastIndexOf('|'); if (a < 0 || b < 0) return false;
            if (joined.Substring(0, a) != now.Substring(0, b)) return false;
            string s1 = joined.Substring(a + 1), s2 = now.Substring(b + 1);
            return s1 == "" || s2 == "" || s1 == s2;
        }
        protected bool StillSameNet()
        {
            string now = NetId();
            if (!SameNet(joinedId, now)) return false;
            if (joinedId == null || joinedId.EndsWith("|", StringComparison.Ordinal)) joinedId = now;   /* first look, or the Wi-Fi name just became known */
            return true;
        }
        internal bool NetChangePending { get { return netChanged; } }
        internal void AddressEventForTest() { netChanged = true; }
        protected abstract void Judge();
        internal int JudgeForTest(out string head) { Judge(); head = headline; return level; }
        // was the router the start of this silence? One that still answered after the internet had stopped is healthy: restarted a minute later, it doesn't become the cause
        bool RouterFirst() { return gwOkAt <= missAt && RouterSilentNow(); }
        // the lookups kept are from before the internet stopped: they say nothing about now
        internal bool NamesOld { get { lock (L) return netDown >= Situation.DeadAfter && namesOkAt < missAt; } }
        // the router answered on this network before and its newest ping (a recent one) didn't
        // review r2: 3 misses in a row (one lost ping isn't a dead router), and only a home router - a private address. A first hop on
        // the provider's side (a bridge-mode modem or fibre box, Starlink bypass on 100.64.x, a public gateway) going quiet is the provider's outage
        internal bool RouterSilentNow()
        {
            lock (L)
            {
                if (!(GwEverReplied && !GwAnswering && GwAt != DateTime.MinValue && (Clock.Mono - GwAt).TotalSeconds <= Math.Max(30, 3 * GwSecNow) && GwSecNow > 0)) return false;
                var v = GwPing.Values(3); if (v.Length < 3 || !v.All(double.IsNaN)) return false;
                return HomeRouter(Gateway != "" ? Gateway : Gateway6) && RouterSure();
            }
        }
        // a router at home: 10/8, 172.16/12, 192.168/16, fc00::/7 or fe80::/10 - not the 100.64/10 shared range a provider hands out
        internal static bool HomeRouter(string ip)
        {
            System.Net.IPAddress a; if (!System.Net.IPAddress.TryParse((ip ?? "").Split('%')[0], out a)) return false;
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6) return a.IsIPv6LinkLocal || (a.GetAddressBytes()[0] & 0xFE) == 0xFC;
            var b = a.GetAddressBytes(); return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
        }
        // D1-A1: at logon Windows may still be joining the network when AdeeboMeter starts - no "offline" verdict and no
        // "No network connection" event in the first 45 s; if it's still offline after that, both come as before
        readonly DateTime bornMono = Clock.Mono; const int JoinGraceSec = 45;
        protected bool InJoinGrace { get { return (Clock.Mono - bornMono).TotalSeconds < JoinGraceSec; } }
        internal void IfEvents(string adapter, string kind, string gw, string dns, bool vpn, string vpnName, string ip)
        {
            if (pAdapter == null && adapter == "" && InJoinGrace) return;   /* not decided yet: the first event waits for the network or the grace's end */
            if (pAdapter == null)
            {
                Events.Add(adapter == "" ? 2 : 3, "net", adapter == "" ? "No network connection" : "On " + kind + (adapter != kind ? " (" + adapter + ")" : "") + (gw != "" ? ", gateway " + gw : "") + (vpn ? ", VPN up" : ""));
            }
            else
            {
                if (adapter != pAdapter) Events.Add(adapter == "" ? 2 : 1, "net", adapter == "" ? Voice.P("Lost the network - you're offline, boss.", "Network connection lost.") : "Switched to " + kind + " (" + adapter + ")");
                else
                {
                    if (ip != "" && ip != pIp) Events.Add(1, "net", "IP address changed" + (pIp != "" ? " " + pIp + " → " + ip : " to " + ip));
                    if (gw != "" && gw != pGw) Events.Add(1, "net", "Gateway changed to " + gw);
                }
                if (vpn != pVpn) Events.Add(vpn ? 0 : 1, "vpn", vpn ? "VPN connected (" + Draw.Trunc(vpnName, 30) + ")" : Voice.P("VPN dropped.", "VPN disconnected."));
                if (dns != "" && dns != pDns) Events.Add(1, "dns", "DNS server changed to " + dns + (vpn ? " (via VPN)" : ""));
            }
            pAdapter = adapter; pGw = gw; pDns = dns; pVpn = vpn; pIp = ip;
        }
        // one lookup's answer. A lookup that failed while the pings failed too is the line's, not the name server's: it isn't kept as a DNS failure once the
        // line is back. The ping before it and the one after it decide (no ping goes out while a lookup waits)
        int namesOut; bool namesOpen; DateTime namesPrev = DateTime.MinValue, namesLineAt = DateTime.MinValue;   /* the line's failures at the end of Dns; the last one is still waiting for the next ping; the name server's own failure before that one */
        internal DateTime OutFrom, OutTo, OutStart = DateTime.MinValue, OutEnd = DateTime.MinValue;   /* the last outage that took the lookups down too: by the clock, and by the steady one */
        internal void NamesSample(bool failed, double ms)
        {
            lock (L)
            {
                if (!failed) { namesOkAt = Clock.Mono; NamesFailAt = DateTime.MinValue; NamesStrip(); namesOpen = false; }
                else
                {
                    if (!DnsFailedLast) NamesFailAt = Clock.Mono;
                    if (netDown > 0 && !OtherAnswers()) { namesOut++; namesLineAt = Clock.Mono; } else { namesOut = 0; namesPrev = NamesBadAt; NamesBadAt = Clock.Mono; namesOpen = true; }
                }
                DnsFailedLast = failed; Dns.Add(failed ? double.NaN : ms);
            }
        }
        // the line's failures leave the kept lookups (call it under L)
        void NamesStrip()
        {
            if (namesOut == 0) return; var v = Dns.Values(12); int n = v.Length; while (n > 0 && namesOut > 0 && double.IsNaN(v[n - 1])) { n--; namesOut--; }
            namesOut = 0; Dns.Clear(); for (int i = 0; i < n; i++) Dns.Add(v[i]);
        }
        /* what a name lookup takes now. The last one failed: no number - never the last good one beside "DNS isn't answering" (22 Dec, outside test) */
        internal double NamesMs(int last) { lock (L) return DnsFailedLast ? double.NaN : Dns.Avg(last); }
        void NamesMiss() { lock (L) if (namesOpen) { namesOpen = false; NamesBadAt = namesPrev; namesOut++; namesLineAt = Clock.Mono; } }
        void NamesOurs() { lock (L) { if (namesOut > 0) NamesBadAt = namesLineAt; namesOut = 0; namesOpen = false; } }   /* only the measuring address was quiet: the lookups failed by themselves */
        void NamesBack(bool wasOut)
        {
            lock (L)
            {
                namesOpen = false; if (!wasOut && !(Surer && namesOut > 0)) return;   /* a short silence took a lookup down too: that was the line, never the name server */
                if (wasOut) if (namesOut > 0 || NamesBadAt != DateTime.MinValue && NamesBadAt >= netDownMono.AddSeconds(-60)) { OutStart = netDownMono; OutEnd = Clock.Mono; OutTo = DateTime.Now; OutFrom = OutTo - (Clock.Mono - netDownMono); }
                if (namesOut > 0) { NamesStrip(); if (!double.IsNaN(Dns.Last) || Dns.Values(1).Length == 0) { DnsFailedLast = false; NamesFailAt = DateTime.MinValue; } }   /* nothing is known about names until the next lookup, at most a minute away */
            }
        }
        protected string gwMacKey = "", gwMac = "";
        // after sleep the PC may wake on another network with the same router address: start fresh, as on a network change
        protected volatile int resumes;
        public int Epoch { get { return netGen + resumes; } }   /* 19 Dec (T5-8): changes with every new network and every wake - a run that sees it change measured two networks */
        public void Resumed() { woke = true; resumes++; Woken(); netHard = true; netChanged = true; wakeAt = Clock.Mono; wakeGw = double.NaN; wake.Set(); }
        // 22 Dec: modern standby (S0) often ends without a word from Windows, and 3 lost pings before it plus a good one 8 hours later
        // read as an 8 hour outage. These checks run every few seconds: when they stood still for minutes, the PC slept. Started afresh
        // like any wake, but without the wake-up report (standby can wake many times a night)
        DateTime aliveAt = DateTime.MinValue; int aliveWait;
        internal bool StoodStill(DateTime now, int waitSec)
        {
            DateTime was = aliveAt; int w = aliveWait; aliveAt = now; aliveWait = waitSec; if (was == DateTime.MinValue || (now - was).TotalSeconds < w + 150) return false;
            Program.Log("monitor: nothing ran for " + (now - was).TotalMinutes.ToString("0", CultureInfo.InvariantCulture) + " min - the PC slept, checking afresh");
            woke = true; resumes++; Woken(); netHard = true; netChanged = true; return true;
        }
        protected DateTime wakeAt = DateTime.MinValue; protected double wakeGw = double.NaN;
        protected volatile Situation.Result situation; internal Situation.Result Sit { get { return situation; } } internal bool OfflineNow { get { return offlineNow; } } protected volatile bool noWayNow; internal bool NoWayNow { get { return noWayNow; } } internal bool UnconfirmedNow { get { return tcpOnlyNow; } }
        // ---------- 1.1.8 verdict rules (pure: the self-test feeds them made-up numbers)
        // no way out at all. A VPN adapter that's always up (Tailscale, ZeroTier, WireGuard) is no way out once every real
        // adapter is down - Wi-Fi off behind one was "checking", never red
        internal static bool Offline(string gwAddr, bool vpn, bool physUp) { return gwAddr == "" && (!vpn || !physUp); }
        // the router is blamed only when it's a home router (a private address) that answered on this network and has missed
        // the last 5 pings (gw = the average of the last 5 that answered: NaN = none did), with nothing past it answering
        // either. A provider's first hop (a bridge-mode modem, 100.64.x, a public address) going quiet is the provider's outage.
        internal static bool RouterDown(bool gwEver, double gw, double net, string gwAddr) { return gwEver && double.IsNaN(gw) && double.IsNaN(net) && HomeRouter(gwAddr); }
        // the internet never answered on this network (ping or TCP 443): red only after 6 tries with the router answering - not
        // behind a proxy (the web goes through it), and not on a VPN whose DNS answers (the tunnel just blocks ping and 443)
        internal static int NeverLevel(bool gwEver, int never, bool proxied, bool vpnDnsOk) { return gwEver && never >= 6 && !proxied && !vpnDnsOk ? 2 : 3; }
        // DNS: failing = red, the middle of the last lookups slow = amber; behind a proxy the outside names are the proxy's to look
        // up (many work networks don't answer them inside), so a failure there is no verdict
        internal static int DnsLevel(bool dnsFail, double dnsMed, int dnsN, bool proxiedQuiet)
        {
            if (dnsFail) return proxiedQuiet ? 3 : 2;
            return double.IsNaN(dnsMed) ? 3 : dnsMed > 300 && dnsN >= 2 ? 2 : dnsMed > 100 ? 1 : 0;
        }
        // connected, but the internet isn't confirmed: only TCP answered (no ping) and no name was looked up yet, or - in the first
        // 10 minutes on a network, not behind a proxy - Windows' own "internet?" answer says "local network only", or hasn't come
        // in yet (first minute: the answer kept was about the last network, and a sign-in page must never flash green)
        internal static bool Unconfirmed(bool netEver, bool icmpEver, bool dnsFail, int dnsN, bool proxied, double secOnNet, Func<int> winNet)
        {
            if (!netEver || icmpEver || dnsFail) return false;
            if (dnsN == 0) return true;
            if (proxied || secOnNet >= 600) return false;
            int w = winNet(); return w == 0 || (w < 0 && secOnNet < 60);
        }
        protected void Set(int l, string h) { level = l; headline = h; }
        protected bool waiting = true, limited; /* limited: some of it can't be measured on this PC or is off - waiting won't change that */ protected volatile bool offlineNow, tcpOnlyNow, proxiedNow;
        DateTime netAt;
        public volatile int GwSecNow = 2, NetSecNow = 5;
        public DateTime GwAt; public DateTime NetAt { get { return netAt; } }   /* steady-clock time of the newest router / internet sample (old after sleep) */
        public static volatile bool GwAnswering;   /* did the router's last ping answer? (alerts word themselves from it) */
        // the headline for a network finding: what it is, how sure, and the first step that fits it ("" = not one of these)
        internal string NetHead(Situation.Finding f, Situation.Result sit, string apipaNow, string linkName, bool others)
        {
            Func<double, string> n = v => v.ToString("0", CultureInfo.CurrentCulture); string ms = Draw.Fmt(f.Ms, "0", " ms");
            string where = !sit.NoRouter && !sit.RouterQuiet && sit.LinkClean ? " " + AdeeboMeter.L.T(f.VpnToo ? "Your router answers normally, so it's past it: the VPN, the line or your provider." : "Your router answers normally, so it's past it: the line, your provider or beyond.") : "";
            switch (f.K)
            {
                case Situation.Kind.NoAddress: return Voice.Red(apipaNow + " is connected, but the router never gave it an address (it has a 169.254 one) - restart the router, or unplug and replug.", AdeeboMeter.L.F(others ? "{0} is connected, but the router gave it no address, so nothing will load. Reconnect; if that doesn't help, tell whoever runs this network." : "{0} is connected, but the router gave it no address, so nothing will load. Reconnect; if that doesn't help, restart the router.", apipaNow));
                case Situation.Kind.Offline: if (noWayNow) return AdeeboMeter.L.T("This PC is connected, but Windows has found no router to go out through, so nothing online loads. Disconnect and connect again."); return Voice.Red("You're not connected to any network, boss - Wi-Fi is off, the cable is out, or airplane mode is on.", "Not connected to any network (no Wi-Fi, no cable, or airplane mode).");
                case Situation.Kind.Near: return AdeeboMeter.L.F(others ? "Your router isn't answering, and neither is anything past it. Check the {0}, then tell whoever runs this network." : "Your router isn't answering, and neither is anything past it. Check the {0}, then restart the router.", linkName);
                case Situation.Kind.Cut: return AdeeboMeter.L.T("Nothing online answers. It could be your router, the modem or your provider - this PC can't tell which.");
                case Situation.Kind.Down: return Voice.Red("The internet isn't answering at all - your router is fine, so it's the line or your provider.", "The internet isn't answering, but your router is. It's likely the modem, the line or your provider.");
                case Situation.Kind.DownVpn: return AdeeboMeter.L.T("Nothing past your router answers while the VPN is on. Turn the VPN off for a moment: if the internet comes back, it was the VPN.");
                case Situation.Kind.Blocked: return AdeeboMeter.L.T("Your router answers, but nothing online connects. It could be a firewall or security program, the modem or your provider.");
                case Situation.Kind.Quiet: return AdeeboMeter.L.T(f.Or.Length > 0 ? "Website addresses just stopped being found. Checking whether the internet still answers." : "The internet isn't answering right now. Checking with a second address to be sure.");
                case Situation.Kind.SignIn: return AdeeboMeter.L.T("This network wants you to sign in first. Open your browser and its sign-in page should appear.");
                case Situation.Kind.WifiWeak: case Situation.Kind.WifiLow: return Voice.Red("Boss, your Wi-Fi is whispering (signal " + n(f.Pct) + "%). Move closer or plug in a cable.", string.Format(AdeeboMeter.L.T("Wi-Fi signal is weak ({0}%). Move closer to the router or use a cable."), n(f.Pct)));
                case Situation.Kind.LinkLoss: return SituationNow.LinkLost(f, sit.Wifi, linkName);
                case Situation.Kind.LinkSwing: return SituationNow.LinkJumps(sit.Wifi, linkName, ms);
                case Situation.Kind.LinkSlow: return Voice.Red("Found it: your " + linkName + " is dragging (gateway " + ms + ").", AdeeboMeter.L.F(others ? "Your router is slow to answer: {1} over the {0}. If it stays slow, tell whoever runs this network." : "Your router is slow to answer: {1} over the {0}. If it stays slow, restart the router.", linkName, ms));
                case Situation.Kind.Flaky: return AdeeboMeter.L.F("The internet comes and goes: {0} of the last {1} checks were slow or got no answer.", f.Lost, f.Sent) + where;
                case Situation.Kind.Loss: return (f.Late > 0 ? SituationNow.LateSay(f) : AdeeboMeter.L.F("The internet is losing replies: {0} of the last {1}.", f.Lost, f.Sent)) + where;
                case Situation.Kind.Slow: return AdeeboMeter.L.F("The internet is slow to answer ({0}).", ms) + where;
                case Situation.Kind.Upload: return AdeeboMeter.L.T("This PC's own upload is filling the line, so everything else waits. Pause it, or let it finish.");
                case Situation.Kind.Download: return SituationNow.Download(f);
                case Situation.Kind.NamesDown: return Voice.Red("The internet's there but DNS lost the phone book - sites won't open by name.", "Websites may not open: the service that finds their addresses (DNS) isn't answering.");
                case Situation.Kind.NamesSlow: if (f.Sent > 0) return SituationNow.Names(f); return Voice.Red("DNS is taking the scenic route (" + ms + ") - pages will be slow to start.", string.Format(AdeeboMeter.L.T("Websites are slow to start: finding their addresses (DNS) takes {0} ms."), n(f.Ms)));
                default: return "";
            }
        }
        // ---------- the verdict's shared steps: Windows (Monitor.Judge) and Linux (Engine.Judge) both go through them
        // before the judge: is there a way out at all, did it only just start, is the internet confirmed
        protected bool Before(string gwAddr, bool vpn, bool physUp, string apipaNow, bool netEver, bool dnsFail, out bool joining, out bool proxied, out bool tcpOnly)
        {
            bool offline = !OnLink && Offline(gwAddr, vpn, physUp);   /* no way out at all: Wi-Fi off, cable out, airplane mode */
            joining = offline && InJoinGrace && pAdapter == null;   /* D1-A1: just started, never been online yet - give Windows a moment */
            if (joining) offline = false;
            if (offline && !offlineNow) Events.Add(1, "net", NoNetworkText);   /* 1.1.8: Outages.CauseOf - a gap you made isn't an outage */
            offlineNow = offline; noWayNow = offline && physUp && apipaNow == "";   /* 22 Dec: a link, but no router to go out through - never called "no cable" */
            int dnsN = Dns.Values(3).Count(v => !double.IsNaN(v));
            bool icmpEver; proxied = NetProxied; lock (L) icmpEver = NetIcmpEver;
            // a new network where only TCP 443 has answered (no ping reply, no name lookup yet): a sign-in page can accept TCP
            // and still block everything - not confirmed, so not green
            // review r2: a sign-in page answers DNS too, so a name lookup alone doesn't confirm it - Windows' own verdict (the network
            // icon's, read without sending anything: WinNet) saying "local network only" keeps it unconfirmed. Not behind a proxy,
            // where Windows' own test can fail while the web works.
            tcpOnly = Unconfirmed(netEver, icmpEver, dnsFail, dnsN, proxied, (Clock.Mono - netJoinedAt).TotalSeconds, AskInternet);   /* review r3: Windows' "local only" is trusted for the first 10 minutes on a network - a network that blocks Windows' own test page must not stay "not confirmed" for good */
            tcpOnlyNow = tcpOnly;
            return offline;
        }
        // the judgement, and the five colours of the path
        protected Situation.Finding Decide(Situation.In x, bool joining, bool tcpOnly, bool proxied, bool netEver, bool hasWifi)
        {
            var sit = Situation.Judge(x); situation = sit; var f = sit.Top;
            int pc = sit.Of(Situation.Part.Pc), link = sit.Of(Situation.Part.Link), isp = sit.Of(Situation.Part.Line), dn = sit.Of(Situation.Part.Names), web = sit.Of(Situation.Part.Web);
            if (joining) link = 3; int inet = joining || isp == 3 || sit.NoNet ? 3 : Math.Max(isp, web == 3 ? 0 : web); if (inet < 2 && tcpOnly) inet = 3; if (sit.NoNet && isp == 0) isp = 3; if (joining) { isp = 3; dn = 3; }
            if (inet < 1 && (sit.Page < 0 || sit.Out)) inet = 3; if (dn == 0 && sit.NamesLately) dn = 3;   /* not plain green: see Doubt */
            if (sit.RouterQuiet && link == 0 && !hasWifi) link = 3;   /* a router that never answers ping: not a fault, not a measurement */
            path = new[] { pc, link, isp, dn, inet };
            proxiedNow = proxied && !netEver && inet == 3;
            return f;
        }
        // no fault, but no plain "all quiet" either: in this order. False: none of these
        protected bool SayEarly(Situation.Result sit)
        {
            if (sit.Has(Situation.Kind.Unconfirmed) && (Clock.Mono - netJoinedAt).TotalSeconds < 45) { Set(0, AdeeboMeter.L.T("Checking your connection...")); waiting = true; }   /* 22 Dec: the first checks aren't back yet - no sign-in page is meant */
            else if (sit.Has(Situation.Kind.Unconfirmed)) { Set(0, AdeeboMeter.L.T("Connected, but the internet isn't confirmed yet. Open your browser: a sign-in page may be waiting.")); waiting = true; }
            else if (sit.Has(Situation.Kind.Proxy)) { Set(0, AdeeboMeter.L.T("Web pages go through a proxy on this network, so the internet can't be checked directly. No fault seen.")); waiting = limited = true; }
            else return false;
            return true;
        }
        protected bool SayLater(Situation.Result sit, Situation.Finding f, bool noV4, string apipaNow)
        {
            if (noV4 && apipaNow != "") Set(1, AdeeboMeter.L.F("{0} is only half connected: the router gave it no IPv4 address, so some sites and apps may fail. Reconnect; if that doesn't help, restart the router.", apipaNow));
            // review 1.1.6 D1 #1: nothing past this PC measured yet (or every check is off) - say so, never a green "all quiet" from no data
            else if (sit.Few) { Set(0, AdeeboMeter.L.T("Checking your connection...")); waiting = true; }   /* the first seconds on a network: too early for "all quiet" */
            else if (sit.NoNet && (sit.NoRouter || sit.RouterQuiet) && sit.NoNames) { Set(0, Cfg.NetSec == 0 && Cfg.GwSec == 0 ? AdeeboMeter.L.T("Nothing measured - the router and internet checks are off in Settings.") : Cfg.NetSec == 0 && sit.RouterQuiet ? AdeeboMeter.L.T("Your router never answers checks and the internet check is off in Settings, so nothing is said about the connection.") : AdeeboMeter.L.T("Checking your connection...")); waiting = true; limited = Cfg.NetSec == 0; }
            // hunt 19 T15-1: the internet leg not measured (its check off or stale) - never "All quiet" over it
            else if (sit.NoNet) { Set(0, Cfg.NetSec == 0 ? AdeeboMeter.L.T("Your router answers - the internet check is off in Settings, so the internet isn't judged.") : AdeeboMeter.L.T("Your router answers - the internet hasn't been checked lately.")); waiting = true; limited = Cfg.NetSec == 0; }
            else if (sit.Doubt && f == null) { Set(0, SituationNow.DoubtText(sit)); waiting = true; }
            else if (sit.Has(Situation.Kind.Thin)) { Set(0, SituationNow.Thin(sit.Get(Situation.Kind.Thin))); waiting = true; }   /* never "All quiet" beside its own loss */
            else return false;
            return true;
        }
        // after it: the router's own jumps, and red coming and going
        protected void After(Situation.Finding f, double gw)
        {
            // gateway latency jumps (against its own calm baseline)
            if (!double.IsNaN(gw))
            {
                // bug-hunt ML-43: another network (another router, another Wi-Fi) starts its own baseline
                string gwNow; lock (L) gwNow = Gateway + "|" + Ssid;
                if (gwNow != gwBaseFor) { gwBaseFor = gwNow; gwBase = double.NaN; gwFlag = false; gwBaseN = 0; }
                // round 6 H6-L2: "normal" starts from the best of the first 10 answers (joining a busy network doesn't make busy
                // normal), then climbs slowly and falls quickly - a gateway that gets slower bit by bit still trips the 3x line
                if (double.IsNaN(gwBase)) gwBase = gw; else if (gwBaseN < 10) gwBase = Math.Min(gwBase, gw); gwBaseN++;
                if (!gwFlag && gw > Math.Max(30, gwBase * 3)) { gwFlag = true; Events.Add(1, "gw", "Your router got slow: " + gw.ToString("0", CultureInfo.CurrentCulture) + " ms (normally " + gwBase.ToString("0", CultureInfo.CurrentCulture) + " ms)"); }
                else if (gwFlag && gw < Math.Max(15, gwBase * 2)) { gwFlag = false; Events.Add(0, "gw", "Your router is quick again: " + gw.ToString("0", CultureInfo.CurrentCulture) + " ms"); }
                if (!gwFlag && gwBaseN >= 10) gwBase = gw > gwBase ? gwBase * 0.99 + gw * 0.01 : gwBase * 0.9 + gw * 0.1;
            }
            if (Surer && netDown >= 3 && level != 2) return;   /* in the middle of an outage nothing has "recovered": a network change only starts the checks afresh */
            // red in / out
            int part = f == null || f.Lv < 2 ? -1 : f.P == Situation.Part.Pc ? 0 : f.P == Situation.Part.Link ? 1 : f.P == Situation.Part.Names ? 3 : 2;   /* which part made it red */
            if (prevLevel >= 0 && level == 2 && prevLevel != 2) Events.Add(2, "verdict", headline, part);
            else if (prevLevel == 2 && level != 2) { Events.Add(0, "verdict", level == 1 ? AdeeboMeter.L.T("Better now.") : Voice.P("Back to normal.", "Recovered."));   /* 26 Dec: "Back to normal. The processor is held back to 75%" */ if (redFrom != DateTime.MinValue) RedOver(DateTime.Now - redFrom); }
            if (level == 2 && prevLevel != 2) redFrom = DateTime.Now; else if (level != 2) redFrom = DateTime.MinValue;
            prevLevel = level;
        }
    }
}
