// AdeeboMeter's engine - the engine: it asks the router and the internet, hands every answer to the shared rules (src/Core/NetWatch.cs)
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
        public Engine(bool asWindows = false) { surer = !asWindows; }   /* asWindows: the verdict replay - the shared rules exactly as the Windows app has them */
        readonly bool surer; protected override bool Surer { get { return surer; } }
        protected override double AskPing(string host) { double[] w; lock (L) w = NetLong.Values(30); double v = Ping.Ms(host, surer && (Ring.Middle(w) > 500 || Clock.Mono < farUntil) ? 3000 : 1000);   /* a far line: 1 s would call a slow answer a lost one */ return v < 0 ? double.NaN : v; }
        protected override double AskTcp(IPAddress ip) { return Tcp.Ms(ip, 443, 1500); }
        protected override bool AskSignIn(bool ever) { int k = SignIn.Look(); return ever && NetIcmpEver && tcpRun == 0 ? k == 2 : k == 1 || k == 2 || k == 4 && !NetIcmpEver; }   /* a connection alone proves nothing: a sign-in page accepts those too */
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
            var x = SituationNow.Net(this); x.Joining = joining; x.Offline = offline; x.NoAddress = apipaNow != "" && !noV4; if (Cfg.NetSec == 0) x.NetStale = true; x.Cpu = x.Mem = x.Disk = 0; if (surer) RouterDoubt(x);
            var f = Decide(x, joining, tcpOnly, proxied, netEver, hasWifi); var sit = situation; string linkName = hasWifi ? "Wi-Fi" : "local network"; waiting = false;
            if (joining) { Set(0, "Starting - waiting to join the network."); waiting = true; }
            else if (f != null) Set(f.Lv, Head(f, sit, apipaNow, linkName) + SituationNow.Also(sit.Second));
            else if (SayEarly(sit)) { }
            else if (SayLater(sit, f, noV4, apipaNow)) { }
            else if (netEver && x.NetSent >= 5 && x.NetLost >= 2 && x.NetLostLately >= 2) { Set(0, SituationNow.Thin(new Situation.Finding { Lost = Math.Min(10, x.NetLostLately), Sent = Math.Min(10, x.NetSent) })); waiting = true; }
            else Set(0, "All quiet.");
            After(f, gw);
            var was = Latest; string st = StateOf(f, sit, joining); if ((st == "no_internet" || st == "no_router") && Cfg.NetSec > 0 && !Written && (Gateway != "" || Gateway6 != "")) st = "unsure";   /* seconds early: it's said when the outage is written, so the two answers never disagree */
            var n = new Now { State = st, Head = headline, Lv = level, Path = path, Why = f == null ? Situation.Kind.None : f.K, Waiting = waiting, Sure = f == null ? Situation.Sure.Confirmed : f.S }; n.Since = n.State == was.State ? was.Since : Clock.Mono; Latest = n; SayCause(f, sit); SaySignIn(st);
        }
        // a router that ignores many of its pings anyway: how many in a row prove that it's gone (a chance of one in a thousand)
        int RouterNeeds(out int miss)
        {
            double[] v; lock (L) v = GwLong.Values(120); miss = 0; int n = v.Length; while (n > 0 && double.IsNaN(v[n - 1])) { n--; miss++; } int lost = 0, sent = 0, run = 0; for (int i = 0; i <= n; i++) { if (i < n && double.IsNaN(v[i])) { run++; continue; } if (run < 10) { lost += run; sent += run; } run = 0; if (i < n) sent++; } if (sent < 10) return 3; double p = (double)lost / sent;   /* ten and more in a row was an outage of its own, no habit */ return p <= 0.1 ? 3 : (int)Math.Ceiling(Math.Log(0.001) / Math.Log(Math.Min(p, 0.95)));
        }
        volatile int lazy = -1;
        volatile int mute = -1, tight = -1, through; int clean;   /* tight: loss was shown to be real here, so lazy is over. through: internet answers in one silence of the router. mute: the internet came through this router again and again while it left its own pings unanswered, so until it answers again its silence proves nothing. clean: internet answers in a row that nothing was lost on */
        int GwMisses { get { double[] v; lock (L) v = GwLong.Values(120); int n = 0; for (int i = v.Length - 1; i >= 0 && double.IsNaN(v[i]); i--) n++; return n; } }
        protected override bool RouterSure() { if (!surer) return true; if (mute == Epoch) return false; int miss; return RouterNeeds(out miss) <= miss; }
        void RouterDoubt(Situation.In x)
        {
            // names: one failed lookup, or one from before the internet was asked, isn't a dead name server yet - the next one comes in seconds
            if (x.NamesFailed && (x.NetMiss == 0 && (x.NamesFailRun < 2 || x.NetSent < 3) || x.NetMiss > 0 && x.Few)) { x.NamesFailed = false; x.NamesMs = double.NaN; x.NamesFails = 0; x.NamesBad = 0; }
            if (Gone != "") { x.HomeRouter = true; return; }   /* its own link is gone: that's this end, whatever the router's address looks like */
            if (mute == Epoch) { x.GwEver = false; x.GwLost = x.GwSent; x.GwLongLost = x.GwBad = x.GwSpells = x.GwTogether = 0; return; }
            Over(x);
            // what this router doesn't answer itself, the internet through it does: it only ignores pings. Shown once beyond luck, it's this router's habit
            double p = x.GwSent >= 8 ? (double)x.GwLost / x.GwSent : 0, q = x.GwLongSent >= 20 ? (double)x.GwLongLost / x.GwLongSent : 0; p = Math.Max(p, q); bool both = x.NetLongSent >= 20 && x.NetLongLost >= 2 && (double)x.NetLongLost / x.NetLongSent >= p * 0.6; if (lazy == Epoch && x.NetLongSent < 100) both = false; if (both && p >= 0.1) { lazy = -1; tight = Epoch; }   /* the internet loses a good part of it too: that's real loss, on this hop. A known habit needs a long proof: a line that starts losing doesn't end it */
            if (p >= 0.1 && !both && x.GwMiss < Situation.DeadAfter + 7)
            {
                int c = clean; double luck = c < 8 ? 1 : Math.Pow(1 - p, c); if (luck < 0.001) { lazy = Epoch; tight = -1; }
                if (luck < 0.05 || lazy == Epoch && c >= 2) { x.SameSpan = true; x.GwCover = false;   /* excused, not cleared: "your router answers normally" isn't said of it */ x.GwLost = x.GwLongLost = x.GwBad = x.GwSpells = x.GwTogether = 0; if (x.GwMiss > 0) x.GwMiss = Math.Min(x.GwMiss, 2); }
                else if (lazy == Epoch) { x.SameSpan = true; x.GwCover = false; x.GwLost = x.GwLongLost = x.GwBad = x.GwSpells = 0; }   /* the internet is what's missing now: that is said, not the router's habit */
            }
            int miss, need = RouterNeeds(out miss); if (miss >= Situation.DeadAfter && miss < need) { x.GwMiss = Situation.DeadAfter - 1; x.SameSpan = true; x.GwDropNow = true; }   /* neither dead nor there: it can't be told */
        }
        // a router that was off and is back: that outage is over and written down with its cause. Its silence, and the internet's behind it, is
        // no "replies go missing" and no "the internet comes and goes" now - counted on one side only, the other would get the blame
        void Over(Situation.In x)
        {
            double[] g, n, at; double seq; lock (L) { g = GwHist.Values(3200); n = NetLong.Values(1000); at = NetMark.Values(1000); seq = GwSeq; } var off = new List<double[]>(); var rest = Without(g, x.GwSpan, (a, b) => { if (b - a < 10) return false; double first = seq - g.Length + 1; off.Add(new[] { first + a - 5, first + b + 5 }); return true; }); if (off.Count == 0) return;
            Situation.Spells(rest, double.IsNaN, out x.GwBad, out x.GwSpells, out x.GwCalm); if (x.GwBad == 0) x.GwTogether = 0; if (n.Length != at.Length || x.NetSpan < 1) return;
            Func<int, int, bool> its = (a, b) => off.Any(o => at[a] <= o[1] && at[Math.Min(b, at.Length - 1)] >= o[0]); Func<int, double[]> last = k => Without(n, k, its); if (x.NetEver) Situation.Count(last(1000), out x.NetLongLost, out x.NetLongSent);
            var few = last(x.NetSent); int lost = few.Count(double.IsNaN); if (lost < x.NetLost) { x.NetLost = lost; x.NetSent = Math.Max(1, few.Length); } x.NetLostLately = Math.Min(x.NetLostLately, last(10).Count(double.IsNaN)); x.NetLostKeep = Math.Min(x.NetLostKeep, last(20).Count(double.IsNaN));   /* every count of what's missing leaves the same checks out */
            var net = last(x.NetSpan); Situation.Spells(net, v => double.IsNaN(v) || Situation.NetSlow(x, v) == 2, out x.NetBad, out x.NetSpells, out x.NetCalm); x.GwTogether = Math.Min(x.GwTogether, x.NetBad);
        }
        // the last values without the silences that are over and that "drop" (from, to) picks
        internal static double[] Without(double[] v, int span, Func<int, int, bool> drop)
        {
            int from = Math.Max(0, v.Length - span), start = -1; var r = new List<double>(); for (int i = 0; i <= v.Length; i++)
            {
                if (i < v.Length && double.IsNaN(v[i])) { if (start < 0) start = i; continue; } if (start >= 0) { if (i == v.Length || !drop(start, i)) for (int k = Math.Max(start, from); k < i; k++) r.Add(v[k]); start = -1; } if (i < v.Length && i >= from) r.Add(v[i]);
            }
            return r.ToArray();
        }
        string Head(Situation.Finding f, Situation.Result sit, string apipaNow, string linkName)
        {
            string g = Gone; bool wifi = linkName == "Wi-Fi";
            if (f.K == Situation.Kind.Near && g == "link") return "This device lost its link to your router: the router is off, or " + (wifi ? "its Wi-Fi is gone or out of reach." : "the cable between them is out.");
            if (f.K == Situation.Kind.Near && g == "address") return "Your router gives this device no address, so nothing gets through. Restart the router.";
            if (f.K == Situation.Kind.Near && g != "") return "Your router isn't there as a way out any more. Restart the router.";
            if (f.K == Situation.Kind.Offline) return PhysUp ? "This device has a link, but there is no way out over it: no router was found." : "This device isn't connected to any network: no cable and no Wi-Fi.";
            string h = NetHead(f, sit, apipaNow, linkName, false); return h != "" ? h : "The network is a little slow or losing replies.";
        }
        // while it's out: what it was, written as soon as it's known (and again only when that changes), so the answer the next morning
        // is the judgement of that moment, not a guess from what is left
        bool Written { get { return NetQuiet && EventHook.Open; } }
        string said = ""; void SayCause(Situation.Finding f, Situation.Result sit)
        {
            if (!Written) { said = ""; return; } if (f == null) return; string c;
            switch (f.K)
            {
                case Situation.Kind.Near: case Situation.Kind.NoAddress: case Situation.Kind.Offline: c = "router"; break; case Situation.Kind.Down: c = "line"; break; case Situation.Kind.DownVpn: c = "vpn"; break; case Situation.Kind.Blocked: c = "blocked"; break; case Situation.Kind.SignIn: c = "sign_in"; break;
                case Situation.Kind.Cut: c = "unknown"; break; default: return;
            }
            if (c == said || c == "unknown" && said != "") return; said = c; Notes.Log("cause", 3, c + ": " + headline, "", "");
        }
        // a sign-in page that lets the checks through is no outage in the history, and still nobody had the web: said when it is there and when it's gone
        bool signSaid; void SaySignIn(string state)
        {
            if (state == "sign_in" && !signSaid && !NetQuiet) { signSaid = true; Notes.Log("sign_in", 1, headline, "", ""); }
            else if (signSaid && state == "ok") { signSaid = false; Notes.Log("sign_in", 0, "No sign-in page is in the way any more.", "", ""); }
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
            if (sit.Few || sit.NoNet && sit.NoRouter) return "checking"; return sit.Has(Situation.Kind.Unconfirmed) || sit.NoNet || sit.Page < 0 || sit.Has(Situation.Kind.Proxy) ? "unsure" : "ok";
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
        public string Ap = "";   /* the access point this device is on */
        void ReadWifi() { if (Cfg.WifiSec == 0) return; string i; lock (L) { if (!HasWifi || Gone != "") return; i = Adapter; } var w = Wifi.Look(i); lock (L) { WifiSignal = w == null ? -1 : w.Pct; if (w != null && w.Ssid != "") Ssid = w.Ssid; Ap = w == null ? "" : w.Bssid; if (w != null) WifiChannel = w.Mhz > 0 ? w.Mhz.ToString(CultureInfo.InvariantCulture) + " MHz" : ""; } }
        // the networks that answered here before (nets.txt): on one of them silence is an outage from the first minute, also right after a
        // power cut - never "this network never answered". adapter, router, IPv6 router, Wi-Fi name, router answered, internet answered, by ping, the router ignores some pings, only the web works
        const string NetsFile = "nets.txt"; List<string[]> nets;
        List<string[]> Nets { get { if (nets == null) nets = Store.Read(NetsFile).Where(r => r.Length >= 7).ToList(); return nets; } }
        void Remember(Link l) { var r = Nets.LastOrDefault(); if (r == null) return; IfaceId = Adapter = r[0]; Gateway = r[1]; Gateway6 = r[2]; HasWifi = Links.IsWifi(r[0]); AdapterKind = HasWifi ? "Wi-Fi" : "LAN"; Program.Log("network: no way out - waiting for the router this device had, " + (r[1] != "" ? r[1] : r[2])); }
        void Seed()
        {
            string[] r; lock (L) { r = Nets.LastOrDefault(z => z[0] == IfaceId && z[1] == Gateway && z[2] == Gateway6 && (z[3] == Ssid || z[3] == "" || Ssid == "")); if (r == null) return; if (r[4] == "1") GwEverReplied = true; if (r[5] == "1") NetEverReplied = true; if (r[6] == "1") NetIcmpEver = true; if (r.Length > 7 && r[7] == "1" && tight != Epoch) lazy = Epoch; if (r.Length > 8 && r[8] == "1") webOnly = Clock.Mono.AddMinutes(10); }
        }
        void SaveNet()
        {
            string[] r; lock (L) { if (Gone != "" || Gateway == "" && Gateway6 == "" || !GwEverReplied && !NetEverReplied) return; Func<bool, string> b = v => v ? "1" : "0"; r = new[] { IfaceId, Gateway, Gateway6, Ssid, b(GwEverReplied && !(mute == Epoch && GwMisses >= 10)), b(NetEverReplied), b(NetIcmpEver), lazy == Epoch ? "1" : tight == Epoch ? "0" : "", Clock.Mono < webOnly ? "1" : NetIcmpEver ? "0" : "" }; }
            string now = string.Join("\t", r); if (now == saved) return; saved = now; var old = Nets.LastOrDefault(z => z[0] == r[0] && z[1] == r[1] && z[2] == r[2] && z[3] == r[3]); if (old != null) { for (int i = GwEverReplied ? 5 : 4; i < 7; i++) if (old[i] == "1") r[i] = "1"; for (int i = 7; i < 9; i++) if (r[i] == "" && old.Length > i) r[i] = old[i]; Nets.Remove(old); }
            Nets.Add(r); while (Nets.Count > 20) Nets.RemoveAt(0); Store.Write(NetsFile, Nets);
        }

        // no way out since it started, on a network that is known: that is an outage from the start on, not from the moment it's sure
        bool started; void SinceStart()
        {
            if (!started && Gone == "" && (Gateway != "" || Gateway6 != "")) started = true; if (started || InJoinGrace) return; started = true; if (Cfg.NetSec == 0) return;   /* nobody would ever see it end */   /* it had a way out: what is lost later is lost later */ bool none = Gateway == "" && Gateway6 == ""; if (Gone == "" && !none || none && VpnUp || NetQuiet || !none && !NetEverReplied && !GwEverReplied) return; double up = Runs.Me.From; joinedId = NetId();
            if (none) { Ledger.Record("inet", 2, "There was no way to the internet when this device started: it wasn't on any network.", up, null); EventHook.Open = true; StillDown(DateTime.Now.AddSeconds(up - Clocks.Up())); return; }
            Ledger.Record("gw", 2, "Your router isn't answering either.", up, null); Ledger.Record("inet", 2, "There was no way to the internet when this device started: its router wasn't there.", up, null); EventHook.Open = true; StillDown(DateTime.Now.AddSeconds(up - Clocks.Up()));
        }

        // ---------- asking
        DateTime missSince = DateTime.MinValue, lastNet = DateTime.MinValue, lastDns = DateTime.MinValue, lastIf = DateTime.MinValue, lastWifi = DateTime.MinValue, fastUntil = DateTime.MinValue; internal DateTime ProbeAt = Clock.Mono; volatile bool stop; Thread probe, router, second;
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
            int netSec = Cfg.NetSec > 0 && t0 < webOnly && netDown == 0 ? Math.Max(30, Cfg.NetSec) : Cfg.NetSec > 0 && t0 < fastUntil ? Math.Min(5, Cfg.NetSec) : Cfg.NetSec; NetSecNow = netSec; if (netSec == 0 || !Due(t0, lastNet, netSec)) { if (Due(t0, lastWifi, Math.Max(5, Cfg.WifiSec))) { lastWifi = t0; ReadWifi(); } return; }
            lastNet = t0; string tgt; lock (L) tgt = Gateway == "" && Gateway6 != "" ? V6Target : NetTarget; int silent = GwMisses; double n = AskPing(tgt); bool pinged = !double.IsNaN(n); ViaTcpNow = false; IPAddress tip; IPAddress.TryParse(tgt, out tip);
            if (!double.IsNaN(n)) { icmpMiss = 0; lock (L) { NetIcmpEver = true; NetViaTcp = false; } }
            else if (gone == "" && (!NetIcmpEver || !Ping.Allowed || ++icmpMiss >= 3)) { n = AskTcp(tip); if (!double.IsNaN(n)) { ViaTcpNow = true; lock (L) NetViaTcp = true; } }
            if (double.IsNaN(n) && gone == "" && (netDown >= 2 || NetNeverN >= 2 || t0 < webOnly || t0 < farUntil)) n = LastTry(tip);
            if (StoodStill(Clock.Mono, 0)) n = double.NaN; if (double.IsNaN(n)) RouterFirst(t0); if (double.IsNaN(n) && netDown == 2 && gone == "" && !DnsFailedLast && (Clock.Mono - lastDns).TotalSeconds > 5) { lastDns = Clock.Mono; Look(); }   /* before it is an outage: do names still work now? A lookup from when the line was only half dead would say "blocked" */ NetSample(n, tgt, gone == "" ? Links.OutOf(tip) : -1); ViaTcpNow = false;
            if (!double.IsNaN(n) && silent >= 3 && gone == "") { if (++through >= 3 && silent >= 10) mute = Epoch; }   /* once isn't enough: a router that hangs passes traffic for some seconds before it dies */ clean = !double.IsNaN(n) && (pinged || n < 900 && (!NetIcmpEver || tcpRun > 10)) ? clean + 1 : 0;   /* a connection hides what it had to send twice: only a quick one, where ping is blocked anyway, shows a clean way */
            if (pinged && SignInSeen == 1) SignAgain(); LookTwice(); bool miss = double.IsNaN(n); if (miss) EventHook.Unseen = double.NaN; if (!miss) missSince = DateTime.MinValue; else if (missSince == DateTime.MinValue) missSince = t0; if (miss || LooksWrong()) fastUntil = Clock.Mono.AddSeconds(120);
            // names: once a minute, and at once when the internet stops answering - so the name servers' answer is never older than the silence
            if (gone == "" && V4Way) WebLook(t0);
            if (gone == "" && (Due(t0, lastDns, 60) || !miss && DnsFailedLast && Dns.Values(2).Count(double.IsNaN) < 2 && Due(t0, lastDns, 4) || miss && lastDns < missSince)) { lastDns = Clock.Mono; Look(); }
        }
        // before silence is called an outage: a connection that may take 4 s (a satellite, a full line), and where names are found, the web's own
        // test page (a network that only blocks the two addresses that are asked)
        // Linux sends a lost first packet again after 1 s and 3 s: such a time is a loss, not a far line
        bool Resent(double ms) { double[] v; lock (L) v = NetLong.Values(120); double usual = Ring.Middle(v); return usual < 400 && (ms >= 1000 && ms <= 1100 + usual * 2 || ms >= 3000 && ms <= 3150 + usual * 2); }
        double LastTry(IPAddress tip)
        {
            double n = Tcp.Ms(tip, 443, 4000); if (n > 1000 && !Resent(n)) farUntil = Clock.Mono.AddMinutes(10);   /* answers this late are how this line is just now: from here on each silence gets the longer try, so none counts as a loss */
            if (double.IsNaN(n) && !DnsFailedLast && (Clock.Mono < webOnly || lastDns >= missSince && missSince != DateTime.MinValue)) { var t = Clock.Mono; if (SignIn.Look() == 3) { n = (Clock.Mono - t).TotalMilliseconds / 3; webOnly = Clock.Mono.AddMinutes(10); webFine = Epoch; } }   /* a lookup, a connection, an answer: three trips */
            if (!double.IsNaN(n)) { ViaTcpNow = true; lock (L) NetViaTcp = true; } return n;
        }
        volatile int webFine = -1; protected override int AskInternet() { return webFine == Epoch ? 1 : -1; }   /* the real test page came through on this network: no sign-in page is in the way */
        DateTime farUntil = DateTime.MinValue, webOnly = DateTime.MinValue, webAt = DateTime.MinValue; int webBad; volatile int webBusy;
        // ping can work where the web doesn't: every five minutes one connection, and only when that fails the test page. Twice in a row before a word is said
        void WebLook(DateTime t0)
        {
            if (!Due(t0, webAt, webBad > 0 ? 45 : 300) || NetQuiet || LooksWrong() || !NetIcmpEver || webBusy != 0) return; webAt = t0; webBusy = 1; int ep = Epoch;
            new Thread(() =>
            {
                try { int page = 0; bool ok = !double.IsNaN(Tcp.Ms(IPAddress.Parse("1.1.1.1"), 443, 4000)) || !double.IsNaN(Tcp.Ms(IPAddress.Parse("8.8.8.8"), 443, 4000)) || (page = SignIn.Look()) == 3; if (ep != Epoch) return; if (page == 1 || page == 2) SignInSeen = 1; if (page == 3) webFine = ep; if (!ok && !Cfg.Portal) return;   /* the test page may not be asked, so two closed addresses prove nothing */ if (ok) { if (webBad > 1) PageSaw(true, ep); webBad = 0; } else if (++webBad >= 2) PageSaw(false, ep); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("web look: " + e.Message); } finally { webBusy = 0; }
            }) { IsBackground = true, Name = "web" }.Start();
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
                    string gw, gone, via; int gen = netGen; bool way; lock (L) { via = Adapter; gw = Gateway != "" ? Gateway : Gateway6; gone = Gone; way = gw != "" && !(InJoinGrace && gone != ""); }
                    if (Cfg.GwSec > 0 && way) { double g = gone != "" ? double.NaN : Ping.Ms(gw, 1000, via); string now; lock (L) now = Gateway != "" ? Gateway : Gateway6; if (gen == netGen && now == gw && !netChanged && (double.IsNaN(g) || g >= 0)) { if (!double.IsNaN(g)) { mute = -1; through = 0; } GwSample(g); if (!double.IsNaN(g)) Bloat.Sample(g, Down.Last, Up.Last, Brain.NetKey); } }   /* asked on the network before this one: says nothing about this one */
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
        bool V4Way { get { lock (L) return Gateway != ""; } }
        void Look()
        {
            int r0 = resumes; var sv = Links.Resolvers(); double ms = Names.Ms(sv, "microsoft.com"); if (resumes != r0) return;
            if (double.IsNaN(ms)) { stopping.WaitOne(2000); if (stop) return; ms = Names.Ms(sv, "cloudflare.com"); }   /* one lost packet isn't a dead name server */
            bool failed = !(ms >= 0) || Names.Liar && netDown > 0; if (resumes == r0) NamesSample(failed, failed ? double.NaN : ms);
        }

        // ---------- every second
        readonly ManualResetEvent stopping = new ManualResetEvent(false); long pRx = -1, pTx = -1; string pIf = ""; DateTime pAt; bool wasQuiet, wasWritten; public volatile Body Body = new Body(); internal static volatile Body LastBody; internal static volatile bool LineFine;
        long minute = -1; int worst, known, gwN, netN, asked, lost, wifiN, cpuN; double gwSum, gwMax, netSum, netMax, wifiSum, downSum, upSum, cpuSum, mbDown, mbUp; int ticks; string why = "", minuteKey = "", minuteLabel = ""; bool mixed; DateTime gwSeen, netSeen, tidied = Clock.Mono.AddHours(-5.9);
        void Second()
        {
            int judge = 3;
            while (!stop)
            {
                var t0 = Clock.Mono;
                try
                {
                    var by = Clocks.Look(); if (by != TimeSpan.Zero) ClockMoved(by); Traffic(t0); if (Written != wasWritten) { wasWritten = Written; judge = 0; }   /* an outage starts or ends: its cause is written beside it, not seconds later */
                    if (--judge <= 0) { judge = 10; Judge(); Service.Beat((Clock.Mono - ProbeAt).TotalSeconds < 60 && (Clock.Mono - RouterAt).TotalSeconds < 60); }
                    bool q = NetQuiet; if (double.IsNaN(EventHook.Unseen)) Ledger.Tick(q);   /* only taken over from the last run: not asked yet */ Runs.Save(q != wasQuiet); wasQuiet = q; if (ticks++ % 30 == 0) { Health.Tick(Body = Body.Look()); LastBody = Body; } LineFine = !q && NetEverReplied; Minute();
                    if ((t0 - tidied).TotalHours >= 6) { tidied = t0; ThreadPool.QueueUserWorkItem(delegate { History.Tidy(); }); }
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
            long m = (long)(Clocks.Up() / 60); if (m != minute)
            {
                if (minute >= 0 && known + gwN + netN + lost > 0) Flush(); minute = m; TimeZoneInfo.ClearCachedData(); worst = known = gwN = netN = asked = lost = wifiN = cpuN = 0; gwSum = gwMax = netSum = netMax = wifiSum = downSum = upSum = cpuSum = mbDown = mbUp = 0; why = ""; minuteKey = Brain.NetKey; minuteLabel = Brain.NetLabel; mixed = false; SaveNet();
            }
            if (Brain.NetKey != minuteKey) mixed = true; var s = Latest; if (!s.Waiting) { known++; if (s.Lv > worst) { worst = s.Lv; why = s.Why.ToString(); } } double g = GwPing.Last, t = NetPing.Last; int sig; lock (L) sig = WifiSignal;
            if (GwAt != gwSeen) { gwSeen = GwAt; if (!double.IsNaN(g)) { gwSum += g; gwN++; gwMax = Math.Max(gwMax, g); } } if (NetAt != netSeen) { netSeen = NetAt; asked++; if (double.IsNaN(t)) lost++; else { netSum += t; netN++; netMax = Math.Max(netMax, t); } } if (sig >= 0) { wifiSum += sig; wifiN++; } if (!double.IsNaN(Body.Cpu)) { cpuSum += Body.Cpu; cpuN++; }
        }
        void Flush()
        {
            double ga = gwN > 0 ? gwSum / gwN : double.NaN, na = netN > 0 ? netSum / netN : double.NaN, lo = asked > 0 ? 100.0 * lost / asked : double.NaN;
            History.Minute(minute * 60.0, new[] { known > 0 ? worst : 3, cpuN > 0 ? cpuSum / cpuN : double.NaN, Body.MemPct, Down.Avg(60), ga, na, wifiN > 0 ? wifiSum / wifiN : -1, Up.Avg(60), gwN > 0 ? gwMax : double.NaN, netN > 0 ? netMax : double.NaN, lo, mbDown, mbUp }, minuteKey, (HasWifi ? "w" : "e") + (VpnUp && VpnWay != 0 ? "v" : ""), why);
            if (!mixed) Baseline.Minute(this, minuteKey, minuteLabel, ga, na, lo);
        }

        // ---------- start and stop
        public void Start()
        {
            EventHook.Silent = () => missAt == DateTime.MinValue ? 0 : Math.Max(0, (Clock.Mono - missAt).TotalSeconds); var last = Runs.Begin(); Ledger.Open(last == null ? 0 : last.LastId); Clocks.Look(); var e = Ledger.Unended(); bool sameBoot = last != null && last.Boot == Runs.Me.Boot; string was = "";
            if (last != null) { bool sure; var t = Runs.TimeOf(last.N, last.To, last.End, out sure); was = sure ? " (last seen " + t.ToLocalTime().ToString("ddd HH:mm", CultureInfo.InvariantCulture) + ")" : ""; }
            if (e != null && sameBoot && Clocks.Up() - last.To < 300 && Cfg.NetSec > 0) { EventHook.Unseen = last.To; EventHook.Open = true; StillDown(DateTime.Now.AddSeconds(e.Up - Clocks.Up())); wasQuiet = true; Ledger.StillDown(e); }
            else if (e != null) Ledger.Record("inet", 1, "This device stopped while the internet was quiet - when it came back isn't known", last == null ? e.Up : Math.Max(last.N == e.Run ? e.Up : 0, last.To), last ?? new Run { N = e.Run, Off = Clocks.Seconds(e.Utc) - e.Up });
            if (last != null && !last.Clean) Notes.Log("power", 1, (sameBoot ? "AdeeboMeter stopped without a word and was started again" : "This device lost its power or was reset") + was, "", "");
            Health.Remember(sameBoot); if (Cfg.Device) Host.Begin(last, sameBoot); Runs.Save(true); Host.Start(); Inside.Start(this); probe = new Thread(Probe) { IsBackground = true, Name = "probe" }; second = new Thread(Second) { IsBackground = true, Name = "second" }; router = new Thread(Router) { IsBackground = true, Name = "router" }; probe.Start(); router.Start(); second.Start();
        }
        public void Stop() { Host.Stop(); Inside.Stop(); stop = true; stopping.Set(); wake.Set(); routerGo.Set(); if (second != null) second.Join(3000); if (probe != null) probe.Join(1500); if (router != null) router.Join(1000); Runs.Save(true, true); }
    }

    // the device's own troubles, written when they start and when they are over: only when the reading says so (one that's gone says nothing),
    // and after a quiet time that grows with every repeat of the last day, so heat that swings around a limit doesn't fill the history
    static class Health
    {
        static readonly Dictionary<string, int> on = new Dictionary<string, int>(); static readonly Dictionary<string, DateTime> seen = new Dictionary<string, DateTime>(); static readonly Dictionary<string, List<DateTime>> times = new Dictionary<string, List<DateTime>>();
        internal static void Tick(Body b)
        {
            var now = Clock.Mono; foreach (var w in b.Wrong()) { int had; seen[w.Item2] = now; if (on.TryGetValue(w.Item2, out had) && had >= w.Item1) continue; on[w.Item2] = w.Item1; List<DateTime> l; if (!times.TryGetValue(w.Item2, out l)) times[w.Item2] = l = new List<DateTime>(); l.RemoveAll(t => (now - t).TotalHours > 24); if (had == 0) l.Add(now); Notes.Log("hardware", w.Item1, w.Item3, "", ""); Keep(); }
            foreach (var k in on.Keys.ToList())
            {
                if (k == "power-was" ? b.LowVoltageSince == null : k == "power" ? b.LowVoltage == null : k == "heat" ? double.IsNaN(b.Heat) : k == "disk" ? double.IsNaN(b.DiskFreeGb) : double.IsNaN(b.MemPct)) { seen[k] = now; continue; }   /* not known now: not over */
                if ((now - seen[k]).TotalMinutes < Math.Min(360, 5 * Math.Pow(2, times[k].Count - 1))) continue; on.Remove(k); Keep(); if (k != "power-was") Notes.Log("hardware", 0, k == "power" ? "The power supply is steady again." : k == "heat" ? "It has cooled down." : k == "disk" ? "The disk is fine again." : "There is enough memory again.", "", "");
            }
        }
        // what was wrong when the last run ended is the same trouble, not a new one
        static readonly string[] Known = { "power", "power-was", "heat", "disk", "memory" };
        internal static void Remember(bool sameBoot) { foreach (var r in Store.Read("health.txt")) { int lv; if (r.Length < 2 || Array.IndexOf(Known, r[0]) < 0 || !int.TryParse(r[1], NumberStyles.None, CultureInfo.InvariantCulture, out lv) || lv < 1 || lv > 2 || r[0] == "power-was" && !sameBoot) continue; on[r[0]] = lv; seen[r[0]] = Clock.Mono; times[r[0]] = new List<DateTime> { Clock.Mono }; } }
        static void Keep() { Store.Write("health.txt", on.Select(k => new[] { k.Key, k.Value.ToString(CultureInfo.InvariantCulture) })); }
        internal static void ResetForTest() { on.Clear(); seen.Clear(); times.Clear(); }
    }
}
