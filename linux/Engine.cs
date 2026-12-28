// AdeeboMeter for Linux - the engine: it asks the router and the internet, hands every answer to the shared rules (src/Core/NetWatch.cs)
// and keeps what happened. Two loops: Probe asks (it may wait for answers), Second counts, judges and writes (it never waits).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace AdeeboMeter
{
    sealed class Engine : NetWatch
    {
        public Engine(object unused = null) { }
        protected override double AskPing(string host) { double v = Ping.Ms(host); return v < 0 ? double.NaN : v; }
        protected override double AskTcp(IPAddress ip) { return Tcp.Ms(ip, 443, 1500); }
        protected override bool AskSignIn(bool ever) { int k = SignIn.Look(); return ever ? k == 2 : k != 0; }
        protected override string NoNetworkText { get { return "No network on this device (no link to a router)"; } }

        // ---------- the verdict: the shared steps in the shared order; how the device itself is, is a question of its own (Body)
        public sealed class Now { public string State = "checking", Head = "Starting."; public int Lv; public int[] Path = { 0, 3, 3, 3, 3 }; public Situation.Kind Why; public DateTime Since = Clock.Mono, At = Clock.Mono; public bool Waiting = true; public Situation.Sure Sure; }
        public volatile Now Latest = new Now(); internal volatile string Gone = "";   /* the way out this device had is gone: link (router off or cable out), address (no address given), route */
        internal int[] PathForTest() { return path; }
        protected override void Judge()
        {
            double gw; bool hasWifi, vpn, netEver, dnsFail, noV4, physUp; string gwAddr, apipaNow;
            lock (L) { gwAddr = Gateway != "" ? Gateway : Gateway6; gw = GwPing.Avg(5); hasWifi = HasWifi; vpn = VpnUp; netEver = NetEverReplied; dnsFail = DnsFailedLast; apipaNow = Apipa; noV4 = Gateway == "" && Gateway6 != ""; physUp = PhysUp; }
            bool joining, proxied, tcpOnly, offline = Before(gwAddr, vpn, physUp, apipaNow, netEver, dnsFail, out joining, out proxied, out tcpOnly);
            var x = SituationNow.Net(this); x.Joining = joining; x.Offline = offline; x.NoAddress = apipaNow != "" && !noV4; if (Cfg.NetSec == 0) x.NetStale = true; x.Cpu = x.Mem = x.Disk = 0;
            var f = Decide(x, joining, tcpOnly, proxied, netEver, hasWifi); var sit = situation; string linkName = hasWifi ? "Wi-Fi" : "local network"; waiting = false;
            if (joining) { Set(0, "Starting - waiting to join the network."); waiting = true; }
            else if (f != null) Set(f.Lv, Head(f, sit, apipaNow, linkName) + SituationNow.Also(sit.Second));
            else if (SayEarly(sit)) { }
            else if (SayLater(sit, f, noV4, apipaNow)) { }
            else if (netEver && x.NetSent >= 5 && x.NetLost >= 2 && x.NetLostLately >= 2) { Set(0, SituationNow.Thin(new Situation.Finding { Lost = Math.Min(10, x.NetLostLately), Sent = Math.Min(10, x.NetSent) })); waiting = true; }
            else Set(0, "All quiet.");
            After(f, gw);
            var was = Latest; var n = new Now { State = StateOf(f, sit, joining), Head = headline, Lv = level, Path = path, Why = f == null ? Situation.Kind.None : f.K, Waiting = waiting, Sure = f == null ? Situation.Sure.Confirmed : f.S }; n.Since = n.State == was.State ? was.Since : Clock.Mono; Latest = n; SayCause(f, sit);
        }
        string Head(Situation.Finding f, Situation.Result sit, string apipaNow, string linkName)
        {
            string g = Gone; bool wifi = linkName == "Wi-Fi";
            if (f.K == Situation.Kind.Near && g == "link") return "This device lost its link to your router: the router is off, or " + (wifi ? "its Wi-Fi is gone or out of reach." : "the cable between them is out.");
            if (f.K == Situation.Kind.Near && g == "address") return "Your router gives this device no address, so nothing gets through. Restart the router.";
            if (f.K == Situation.Kind.Near && g != "") return "Your router isn't there as a way out any more. Restart the router.";
            if (f.K == Situation.Kind.Offline) return "This device isn't connected to any network: no cable and no Wi-Fi.";
            string h = NetHead(f, sit, apipaNow, linkName, false); return h != "" ? h : "The network is a little slow or losing replies.";
        }
        // while it's out: what it was, written as soon as it's known (and again only when that changes), so the answer the next morning
        // is the judgement of that moment, not a guess from what is left
        string said = ""; void SayCause(Situation.Finding f, Situation.Result sit)
        {
            if (!NetQuiet) { said = ""; return; } if (f == null) return; string c;
            switch (f.K)
            {
                case Situation.Kind.Near: case Situation.Kind.NoAddress: case Situation.Kind.Offline: c = "router"; break; case Situation.Kind.Down: c = "line"; break; case Situation.Kind.DownVpn: c = "vpn"; break; case Situation.Kind.Blocked: c = "blocked"; break;
                case Situation.Kind.Cut: c = "unknown"; break; default: return;
            }
            if (c == said || c == "unknown" && said != "") return; said = c; Notes.Log("cause", 3, c + ": " + headline, "", "");
        }
        // the one word MindBot goes by. "unsure": something is quiet, or not confirmed, and it can't be said yet what
        internal static string StateOf(Situation.Finding f, Situation.Result sit, bool joining)
        {
            if (joining) return "checking"; if (f != null)
                switch (f.K)
                {
                    case Situation.Kind.Offline: case Situation.Kind.NoAddress: case Situation.Kind.Near: return "no_router";
                    case Situation.Kind.Down: case Situation.Kind.DownVpn: case Situation.Kind.Blocked: case Situation.Kind.Cut: return "no_internet";
                    case Situation.Kind.SignIn: return "sign_in"; case Situation.Kind.NamesDown: return "no_names"; case Situation.Kind.Quiet: return "unsure"; default: return "slow";
                }
            if (sit.Few || sit.NoNet && sit.NoRouter) return "checking"; return sit.Has(Situation.Kind.Unconfirmed) || sit.NoNet || sit.Has(Situation.Kind.Proxy) ? "unsure" : "ok";
        }

        // ---------- the way out
        readonly Dictionary<string, string> macs = new Dictionary<string, string>(StringComparer.Ordinal); string mark = ""; internal Link Way = new Link(); string saved = "";
        internal void Refresh(Link l)
        {
            bool have = l.Gw != "" || l.Gw6 != ""; string kind = l.Wifi ? "Wi-Fi" : "LAN"; Way = l;
            lock (L)
            {
                if (!LinkRead) { LinkRead = true; linkReadAt = Clock.Mono; } PhysUp = l.Carrier; VpnUp = l.Vpn; VpnName = VpnSet = l.VpnNames; vpnIdx = l.VpnIdx;
                if (have) { Adapter = IfaceId = l.Iface; AdapterKind = kind; HasWifi = l.Wifi; Gateway = l.Gw; Gateway6 = l.Gw6; Apipa = ""; Gone = ""; DnsServer = l.Dns.Count > 0 ? l.Dns[0] : ""; if (!l.Wifi) { WifiSignal = -1; Ssid = ""; } }
                else if (Gateway == "" && Gateway6 == "" && !InJoinGrace) Remember(l);
                if (!have && (Gateway != "" || Gateway6 != "")) { Gone = !l.Carrier ? "link" : !l.HasIp ? "address" : "route"; Apipa = ""; }   /* the router it had stays the one that's asked for: a pulled plug takes the way out with it, and that is the router's doing */
                else if (!have) { Adapter = IfaceId = ""; HasWifi = l.Wifi; AdapterKind = kind; Apipa = l.Carrier && !l.HasIp ? l.Up : ""; }
            }
            if (!have) { if (Gateway == "" && Gateway6 == "") { Brain.NetKey = "offline"; IfEvents("", kind, "", "", l.Vpn, l.VpnNames, ""); } return; }
            if (l.Wifi) ReadWifi(); string gw = l.Gw != "" ? l.Gw : l.Gw6, mk = l.Iface + "|" + gw + "|" + Ssid, mac = l.Mac; if (mac != "") macs[mk] = mac; else if (!macs.TryGetValue(mk, out mac)) mac = "";
            string plain = (gw + (Ssid != "" ? "@" + Ssid : "")).Replace(':', '-'), key = mac != "" ? mac.Replace(':', '-') : plain; if (mac != "") Baseline.Rename(plain, key); Brain.NetKey = key; Brain.NetLabel = Ssid != "" ? Ssid : kind + " via " + gw;
            IfEvents(l.Iface, kind, gw, DnsServer, l.Vpn, l.VpnNames, l.Ip);
        }
        void ReadWifi() { if (Cfg.WifiSec == 0) return; string i; lock (L) { if (!HasWifi || Gone != "") return; i = Adapter; } var w = Wifi.Look(i); lock (L) { WifiSignal = w == null ? -1 : w.Pct; if (w != null && w.Ssid != "") Ssid = w.Ssid; if (w != null) WifiChannel = w.Mhz > 0 ? w.Mhz.ToString(CultureInfo.InvariantCulture) + " MHz" : ""; } }
        // the networks that answered here before (nets.txt): on one of them silence is an outage from the first minute, also right after a
        // power cut - never "this network never answered". adapter, router, IPv6 router, Wi-Fi name, router answered, internet answered, by ping
        const string NetsFile = "nets.txt"; List<string[]> nets;
        List<string[]> Nets { get { if (nets == null) nets = Store.Read(NetsFile).Where(r => r.Length >= 7).ToList(); return nets; } }
        void Remember(Link l) { var r = Nets.LastOrDefault(); if (r == null) return; IfaceId = Adapter = r[0]; Gateway = r[1]; Gateway6 = r[2]; HasWifi = Links.IsWifi(r[0]); AdapterKind = HasWifi ? "Wi-Fi" : "LAN"; Program.Log("network: no way out - waiting for the router this device had, " + (r[1] != "" ? r[1] : r[2])); }
        void Seed()
        {
            string[] r; lock (L) { r = Nets.LastOrDefault(z => z[0] == IfaceId && z[1] == Gateway && z[2] == Gateway6 && (z[3] == Ssid || z[3] == "" || Ssid == "")); if (r == null) return; if (r[4] == "1") GwEverReplied = true; if (r[5] == "1") NetEverReplied = true; if (r[6] == "1") NetIcmpEver = true; }
        }
        void SaveNet()
        {
            string[] r; lock (L) { if (Gone != "" || Gateway == "" && Gateway6 == "" || !GwEverReplied && !NetEverReplied) return; Func<bool, string> b = v => v ? "1" : "0"; r = new[] { IfaceId, Gateway, Gateway6, Ssid, b(GwEverReplied), b(NetEverReplied), b(NetIcmpEver) }; }
            string now = string.Join("\t", r); if (now == saved) return; saved = now; var old = Nets.LastOrDefault(z => z[0] == r[0] && z[1] == r[1] && z[2] == r[2] && z[3] == r[3]); if (old != null) { for (int i = 4; i < 7; i++) if (old[i] == "1") r[i] = "1"; Nets.Remove(old); }
            Nets.Add(r); while (Nets.Count > 20) Nets.RemoveAt(0); Store.Write(NetsFile, Nets);
        }

        // no way out since it started, on a network that is known: that is an outage from the start on, not from the moment it's sure
        bool started; void SinceStart()
        {
            if (started || InJoinGrace) return; started = true; if (Gone == "" || NetQuiet || !NetEverReplied && !GwEverReplied) return; var at = born; joinedId = NetId();
            Ledger.Record(at, "gw", 2, "Your router isn't answering either.", "", true); Ledger.Record(at, "inet", 2, "There was no way to the internet when this device started: its router wasn't there.", "", true); StillDown(at);
        }
        DateTime born = DateTime.Now;

        // ---------- asking
        DateTime lastNet = DateTime.MinValue, lastDns = DateTime.MinValue, lastIf = DateTime.MinValue, lastWifi = DateTime.MinValue, fastUntil = DateTime.MinValue; internal DateTime ProbeAt = Clock.Mono; volatile bool stop; Thread probe, router, second;
        static bool Due(DateTime now, DateTime last, double sec) { return last == DateTime.MinValue || (now - last).TotalSeconds >= sec - 0.2; }
        void Probe()
        {
            Ping.Test(); if (!Ping.Allowed) Program.Log("ping isn't allowed for this user: the router can't be asked, the internet is asked with a connection (see adeebometer.service: CAP_NET_RAW)");
            while (!stop)
            {
                try { Round(Clock.Mono); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("probe: " + e); }
                ProbeAt = Clock.Mono; wake.WaitOne(1000);
            }
        }
        void Round(DateTime t0)
        {
            StoodStill(t0, 0); string m = Links.Mark(); if (m != mark || Due(t0, lastIf, 30) || !started && !InJoinGrace) { mark = m; lastIf = t0; Refresh(Links.Look()); if (!StillSameNet()) netChanged = true; }
            if (netChanged) { NewNetwork(); lastNet = lastDns = DateTime.MinValue; Refresh(Links.Look()); joinedId = NetId(); }
            if (!NetEverReplied || !GwEverReplied) Seed(); SinceStart();
            string gw, gone = Gone; bool vpn, way; lock (L) { gw = Gateway != "" ? Gateway : Gateway6; vpn = VpnUp; way = gw != ""; } if (!way && InJoinGrace) return;   /* just started: give the network its moment before anything counts as silence */
            if (!way && !vpn) return;
            int netSec = Cfg.NetSec > 0 && t0 < fastUntil ? Math.Min(5, Cfg.NetSec) : Cfg.NetSec; NetSecNow = netSec; if (netSec == 0 || !Due(t0, lastNet, netSec)) { if (Due(t0, lastWifi, Math.Max(5, Cfg.WifiSec))) { lastWifi = t0; ReadWifi(); } return; }
            lastNet = t0; string tgt; lock (L) tgt = Gateway == "" && Gateway6 != "" ? V6Target : NetTarget; double n = AskPing(tgt); ViaTcpNow = false; IPAddress tip; IPAddress.TryParse(tgt, out tip);
            if (!double.IsNaN(n)) { icmpMiss = 0; lock (L) { NetIcmpEver = true; NetViaTcp = false; } }
            else if (gone == "" && (!NetIcmpEver || !Ping.Allowed || ++icmpMiss >= 3)) { n = AskTcp(tip); if (!double.IsNaN(n)) { ViaTcpNow = true; lock (L) NetViaTcp = true; } }
            if (StoodStill(Clock.Mono, 0)) n = double.NaN; if (double.IsNaN(n)) RouterFirst(t0); NetSample(n, tgt, gone == "" ? Links.OutOf(tip) : -1); ViaTcpNow = false; LookTwice(); bool miss = double.IsNaN(n); if (miss || LooksWrong()) fastUntil = Clock.Mono.AddSeconds(120);
            // names: once a minute, and at once when the internet stops answering - so the name servers' answer is never older than the silence
            if (gone == "" && (Due(t0, lastDns, 60) || miss && lastDns < NetOkAt && Due(t0, lastDns, 5))) { lastDns = Clock.Mono; Look(); }
        }
        // the router is asked on a thread of its own: a name lookup that waits 10 s must never hold its pings up - a router that was off
        // too was called "answering" for that long, and the provider got the blame
        void Router()
        {
            while (!stop)
            {
                var t0 = Clock.Mono; GwSecNow = Cfg.GwSec;
                try
                {
                    string gw, gone; int gen = netGen; bool way; lock (L) { gw = Gateway != "" ? Gateway : Gateway6; gone = Gone; way = gw != "" && !(InJoinGrace && gone != ""); }
                    if (Cfg.GwSec > 0 && way) { double g = gone != "" ? double.NaN : Ping.Ms(gw); string now; lock (L) now = Gateway != "" ? Gateway : Gateway6; if (gen == netGen && now == gw && !netChanged && (double.IsNaN(g) || g >= 0)) { GwSample(g); if (!double.IsNaN(g)) Bloat.Sample(g, Down.Last, Up.Last, Brain.NetKey); } }   /* asked on the network before this one: says nothing about this one */
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("router: " + e); }
                RouterAt = Clock.Mono; int wait = Math.Max(1, hurry ? 1 : Cfg.GwSec) * 1000 - (int)(Clock.Mono - t0).TotalMilliseconds; if (wait > 0) routerGo.WaitOne(wait);
            }
        }
        readonly AutoResetEvent routerGo = new AutoResetEvent(false); volatile bool hurry; internal DateTime RouterAt = Clock.Mono;
        // the internet gave no answer: before that counts, the router has answered since, or missed three in a row. Five seconds at most
        void RouterFirst(DateTime asked)
        {
            if (Cfg.GwSec == 0 || !GwEverReplied || !Ping.Allowed) return; hurry = true; routerGo.Set(); var t0 = Clock.Mono;
            while (!stop && (Clock.Mono - t0).TotalSeconds < 5) { double[] v; lock (L) { if (GwAnswering && GwAt > asked) break; v = GwPing.Values(3); } if (v.Length == 3 && v.All(double.IsNaN)) break; stopping.WaitOne(100); } hurry = false;
        }
        void Look()
        {
            int r0 = resumes; var sv = Links.Resolvers(); double ms = Names.Ms(sv, "microsoft.com"); if (resumes != r0) return;
            if (double.IsNaN(ms)) { stopping.WaitOne(2000); if (stop) return; ms = Names.Ms(sv, "cloudflare.com"); }   /* one lost packet isn't a dead name server */
            bool failed = !(ms >= 0); if (resumes == r0) NamesSample(failed, failed ? double.NaN : ms);
        }

        // ---------- every second
        readonly ManualResetEvent stopping = new ManualResetEvent(false); long pRx = -1, pTx = -1; string pIf = ""; DateTime pAt; bool wasQuiet; public volatile Body Body = new Body();
        int minute = -1, worst, known, gwN, netN, asked, lost, wifiN, cpuN; double gwSum, gwMax, netSum, netMax, wifiSum, downSum, upSum, cpuSum, mbDown, mbUp; int ticks; string why = "", minuteKey = "", minuteLabel = ""; bool mixed; DateTime minuteAt, gwSeen, netSeen, tidied = Clock.Mono.AddHours(-5.9);
        void Second()
        {
            int judge = 3;
            while (!stop)
            {
                var t0 = Clock.Mono;
                try
                {
                    var by = Clocks.Look(); if (by != TimeSpan.Zero) { ClockMoved(by); born += by; minute = -1; } Traffic(t0); if (--judge <= 0) { judge = 10; Judge(); Service.Beat((Clock.Mono - ProbeAt).TotalSeconds < 60 && (Clock.Mono - RouterAt).TotalSeconds < 60); }
                    Ledger.Tick(); bool q = NetQuiet; Alive.Tick(DownSince, q != wasQuiet); wasQuiet = q; if (ticks++ % 30 == 0) Health.Tick(Body = Body.Look()); Minute();
                    if ((t0 - tidied).TotalHours >= 6) { tidied = t0; ThreadPool.QueueUserWorkItem(delegate { TimeZoneInfo.ClearCachedData(); History.Tidy(); }); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("second: " + e); }
                int wait = 1000 - (int)(Clock.Mono - t0).TotalMilliseconds; if (wait > 0) stopping.WaitOne(wait);
            }
        }
        void Traffic(DateTime now)
        {
            string i; lock (L) i = Adapter; long rx, tx; if (i == "" || Gone != "" || !Links.Bytes(i, out rx, out tx)) { pRx = -1; return; } double s = (now - pAt).TotalSeconds;
            if (i == pIf && pRx >= 0 && rx >= pRx && tx >= pTx && s > 0.2) { if (s > 10) { Down.Clear(); Up.Clear(); } else { Down.Add((rx - pRx) * 8 / s / 1e6); Up.Add((tx - pTx) * 8 / s / 1e6); } mbDown += (rx - pRx) / 1e6; mbUp += (tx - pTx) / 1e6; } pIf = i; pRx = rx; pTx = tx; pAt = now;
        }
        void Minute()
        {
            var now = DateTime.Now; int m = now.Hour * 60 + now.Minute; if (m != minute || now.Date != minuteAt.Date)
            {
                if (minute >= 0 && known + gwN + netN + lost > 0) Flush(); minute = m; minuteAt = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0); worst = known = gwN = netN = asked = lost = wifiN = cpuN = 0; gwSum = gwMax = netSum = netMax = wifiSum = downSum = upSum = cpuSum = mbDown = mbUp = 0; why = ""; minuteKey = Brain.NetKey; minuteLabel = Brain.NetLabel; mixed = false; SaveNet();
            }
            if (Brain.NetKey != minuteKey) mixed = true; var s = Latest; if (!s.Waiting) { known++; if (s.Lv > worst) { worst = s.Lv; why = s.Why.ToString(); } } double g = GwPing.Last, t = NetPing.Last; int sig; lock (L) sig = WifiSignal;
            if (GwAt != gwSeen) { gwSeen = GwAt; if (!double.IsNaN(g)) { gwSum += g; gwN++; gwMax = Math.Max(gwMax, g); } } if (NetAt != netSeen) { netSeen = NetAt; asked++; if (double.IsNaN(t)) lost++; else { netSum += t; netN++; netMax = Math.Max(netMax, t); } } if (sig >= 0) { wifiSum += sig; wifiN++; } if (!double.IsNaN(Body.Cpu)) { cpuSum += Body.Cpu; cpuN++; }
        }
        void Flush()
        {
            double ga = gwN > 0 ? gwSum / gwN : double.NaN, na = netN > 0 ? netSum / netN : double.NaN, lo = asked > 0 ? 100.0 * lost / asked : double.NaN;
            History.Minute(minuteAt, new[] { known > 0 ? worst : 3, cpuN > 0 ? cpuSum / cpuN : double.NaN, Body.MemPct, Down.Avg(60), ga, na, wifiN > 0 ? wifiSum / wifiN : -1, Up.Avg(60), gwN > 0 ? gwMax : double.NaN, netN > 0 ? netMax : double.NaN, lo, double.NaN, mbDown, mbUp }, minuteKey, (HasWifi ? "w" : "e") + (VpnUp ? "v" : ""), why);
            if (!mixed) Baseline.Minute(this, minuteKey, minuteLabel, ga, na, lo);
        }

        // ---------- start and stop
        public void Start()
        {
            var last = Alive.Begin(); var e = Ledger.Unended(); bool goesOn = e != null && last != null && last.SameBoot && (DateTime.Now - last.End).TotalMinutes < 5 && DateTime.Now >= last.End;
            if (goesOn) { StillDown(e.T); wasQuiet = true; Ledger.StillDown(); }
            else if (e != null) { var at = last != null && last.End > e.T ? last.End : e.T; Ledger.Record(at, "inet", 1, "This device stopped while the internet was quiet (down since " + e.T.ToString("HH:mm", CultureInfo.InvariantCulture) + ", still down at " + at.ToString("HH:mm", CultureInfo.InvariantCulture) + ") - when it came back isn't known", "", true); }
            Clocks.Look();   /* from here on the lines are this run's, and move if the clock is put right: the one above has the last run's time, and stays */
            if (last != null && !last.Clean) Notes.Log("power", 1, last.SameBoot ? "AdeeboMeter stopped without a word and was started again (last seen " + last.End.ToString("HH:mm", CultureInfo.InvariantCulture) + ")" : "This device lost its power or was reset (last seen " + last.End.ToString("ddd HH:mm", CultureInfo.InvariantCulture) + ")", "", "");
            Alive.Tick(DownSince, true); probe = new Thread(Probe) { IsBackground = true, Name = "probe" }; second = new Thread(Second) { IsBackground = true, Name = "second" }; router = new Thread(Router) { IsBackground = true, Name = "router" }; probe.Start(); router.Start(); second.Start();
        }
        public void Stop() { stop = true; stopping.Set(); wake.Set(); routerGo.Set(); if (second != null) second.Join(3000); if (probe != null) probe.Join(1500); if (router != null) router.Join(1000); Ledger.Flush(); Alive.Tick(DownSince, true, true); }
    }

    // the device's own troubles, written once when they start and once when they've been over for five minutes
    static class Health
    {
        static readonly Dictionary<string, int> on = new Dictionary<string, int>(); static readonly Dictionary<string, DateTime> seen = new Dictionary<string, DateTime>();
        internal static void Tick(Body b)
        {
            var now = Clock.Mono; foreach (var w in b.Wrong()) { int had; seen[w.Item2] = now; if (on.TryGetValue(w.Item2, out had) && had >= w.Item1) continue; on[w.Item2] = w.Item1; Notes.Log("hardware", w.Item1, w.Item3, "", ""); }
            foreach (var k in on.Keys.ToList()) if ((now - seen[k]).TotalMinutes >= 5) { on.Remove(k); if (k != "power-was") Notes.Log("hardware", 0, k == "power" ? "The power supply is steady again." : k == "heat" ? "It has cooled down." : k == "disk" ? "The disk is fine again." : "There is enough memory again.", "", ""); }
        }
        internal static void ResetForTest() { on.Clear(); seen.Clear(); }
    }
}
