// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace AdeeboMeter
{
    // Online lookups (BGP and who owns the network). OFF unless you switch it on, and it switches itself off again
    // (Settings: 5 min - 3 h, 30 min by default). Only public IP addresses and prefixes are sent - never private,
    // CGNAT or LAN addresses, never the names you type - and only to RIPEstat (stat.ripe.net) and PeeringDB, over HTTPS.
    static class Online
    {
        static string[] Row(params string[] a) { return a; }
        static DateTime until = DateTime.MinValue; static readonly object k = new object();
        static readonly Dictionary<string, object> cache = new Dictionary<string, object>(); static long cachedChars;
        public static bool On { get { return DateTime.UtcNow < until; } }
        internal static DateTime UntilForTest { get { return until; } set { until = value; } }   /* the self-test holds lookups off for a moment, then puts them back */
        public static TimeSpan Left { get { var l = until - DateTime.UtcNow; return l < TimeSpan.Zero ? TimeSpan.Zero : l; } }
        public static void Start() { if (Policy.NoOnline) { Program.Log("online lookups: off by policy"); return; } until = DateTime.UtcNow.AddMinutes(Math.Max(5, Math.Min(180, Cfg.OnlineMin))); Program.Log("online lookups on for " + Cfg.OnlineMin + " min"); }
        public static void Stop() { until = DateTime.MinValue; lock (k) { cache.Clear(); cachedChars = 0; } Program.Log("online lookups off"); }
        public static void Tick() { if (until != DateTime.MinValue && !On) Stop(); }

        public static bool Shareable(string ip)
        {
            IPAddress a; if (!IPAddress.TryParse(ip ?? "", out a)) return false;
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)   /* 1.1.8 IPv6 path: a router's global address (2000::/3), never documentation (2001:db8::/32) or a 6to4/Teredo wrapper of a private one */
            {
                var b = a.GetAddressBytes(); if ((b[0] & 0xE0) != 0x20) return false;
                if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8) return false;
                if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0 && b[3] == 0) return false;   /* Teredo */
                if (b[0] == 0x20 && b[1] == 0x02) return false;   /* 6to4 */
                return true;
            }
            if (a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            return Watch.IsPublic(ip);   /* excludes private, link-local, loopback and CGNAT (100.64/10) */
        }

        // ---------- HTTPS GET + a small JSON reader (no external library)
        static object Get(string url)
        {
            if (!On) return null;
            lock (k) { object c; if (cache.TryGetValue(url, out c)) return c; }
            try
            {
                using (var resp = HttpSmall.SameSite(new Uri(url), x => { var req = (HttpWebRequest)WebRequest.Create(x); req.Timeout = 8000; req.ReadWriteTimeout = 8000; req.UserAgent = "AdeeboMeter/" + Program.Version; req.Proxy = HttpSmall.Proxy(); return req; }))   /* SEC-06: other sites are never asked */
                using (var s = resp.GetResponseStream()) using (var r = new StreamReader(s, Encoding.UTF8))
                {
                    var sb = new StringBuilder(); var buf = new char[16384]; int n;   /* read at most 4 MB, in small pieces - never the whole thing first */
                    var end = DateTime.UtcNow.AddSeconds(30);   /* 19 Dec (T2-8): 30 s in all - a slow drip never holds the lookup for ever */
                    while ((n = r.Read(buf, 0, buf.Length)) > 0) { sb.Append(buf, 0, n); if (sb.Length > 1500000 || DateTime.UtcNow > end) return null; }   /* review 1.1.6 P2 #11: 1.5 M characters at most (an answer that big parses to ~10 MB) */
                    var text = sb.ToString();
                    var o = Json.Parse(text); if (o != null && text.Length <= 300000) lock (k)   /* hunters17 NET-L4: a failed parse is tried again next time, never remembered */ { if (cache.Count >= 150 || cachedChars + text.Length > 3000000) { cache.Clear(); cachedChars = 0; } cache[url] = o; cachedChars += text.Length; } return o;   /* big answers aren't kept; at most 150 small ones and 3 M characters (one My internet map is ~60 lookups - 40 emptied it halfway) */
                }
            }
            catch (Exception e) { Program.Log("online: " + Draw.Trunc(e.Message, 80)); return null; }
        }
        static object P(object o, string path) { foreach (var part in path.Split('.')) { var d = o as Dictionary<string, object>; if (d == null) { var l = o as List<object>; int i; if (l != null && int.TryParse(part, out i) && i < l.Count) { o = l[i]; continue; } return null; } object v; if (!d.TryGetValue(part, out v)) return null; o = v; } return o; }
        static string S(object o, string path) { var v = P(o, path); return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }

        // ---------- lookups
        public sealed class Net { public string Asn = "", Name = "", Prefix = "", Ix = ""; }
        public static Net Owner(string ip)
        {
            var n = new Net(); if (!Shareable(ip)) return n;
            var ni = Get("https://stat.ripe.net/data/network-info/data.json?resource=" + ip);
            n.Asn = S(ni, "data.asns.0"); n.Prefix = S(ni, "data.prefix");
            if (n.Asn != "") n.Name = AsName(n.Asn);
            var ix = Get("https://www.peeringdb.com/api/netixlan?" + (ip.IndexOf(':') >= 0 ? "ipaddr6=" : "ipaddr4=") + Uri.EscapeDataString(ip)) ;
            string ixName = S(ix, "data.0.name"); if (ixName != "") n.Ix = ixName; else if (S(ix, "data.0.ix_id") != "") n.Ix = "an internet exchange (#" + S(ix, "data.0.ix_id") + ")";
            return n;
        }
        public static string AsName(string asn)
        {
            var o = Get("https://stat.ripe.net/data/as-overview/data.json?resource=AS" + Uri.EscapeDataString(asn.TrimStart('A', 'S', 'a', 's')));
            string h = S(o, "data.holder"); int dash = h.IndexOf(" - ", StringComparison.Ordinal); return dash > 0 && dash < 30 ? h.Substring(0, dash) : Draw.Trunc(h, 40);
        }
        public static string Rpki(string asn, string prefix)
        {
            if (asn == "" || prefix == "") return "";
            return S(Get("https://stat.ripe.net/data/rpki-validation/data.json?resource=AS" + Uri.EscapeDataString(asn) + "&prefix=" + Uri.EscapeDataString(prefix)), "data.status");
        }
        public static int UpdatesLastHours(string prefix, int hours)
        {
            var o = Get("https://stat.ripe.net/data/bgp-updates/data.json?resource=" + Uri.EscapeDataString(prefix) + "&starttime=" + DateTime.UtcNow.AddHours(-hours).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));
            var l = P(o, "data.updates") as List<object>; return l == null ? -1 : l.Count;
        }
        // ---------- 1.1.8 "My internet" map: where an address is, a network's neighbours and exchanges (same opt-in, same two sites)
        public sealed class Place { public string City = "", Cc = ""; public double Lat = double.NaN, Lon = double.NaN; }
        public static Place Geo(string ip)
        {
            var p = new Place(); if (!Shareable(ip)) return p;
            var o = Get("https://stat.ripe.net/data/maxmind-geo-lite/data.json?resource=" + ip);
            p.City = S(o, "data.located_resources.0.locations.0.city"); p.Cc = S(o, "data.located_resources.0.locations.0.country");
            double v; if (double.TryParse(S(o, "data.located_resources.0.locations.0.latitude"), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) p.Lat = v;
            if (double.TryParse(S(o, "data.located_resources.0.locations.0.longitude"), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) p.Lon = v;
            return p;
        }
        public sealed class Nb { public string Asn = "", Name = "", Type = ""; public int Power; }
        public static List<Nb> Neighbours(string asn, int top)
        {
            var l = new List<Nb>(); if (asn == "") return l;
            var ns = P(Get("https://stat.ripe.net/data/asn-neighbours/data.json?resource=AS" + Uri.EscapeDataString(asn)), "data.neighbours") as List<object>;
            if (ns == null) return l;
            foreach (var o in ns) { int pw; int.TryParse(S(o, "power"), out pw); l.Add(new Nb { Asn = S(o, "asn"), Type = S(o, "type"), Power = pw }); }
            l = l.Where(n => n.Asn != "").GroupBy(n => n.Type + "|" + n.Asn).Select(g => g.OrderByDescending(n => n.Power).First())   /* 19 Dec (T131-3): one row per network */
                 .OrderBy(n => n.Type == "left" ? 0 : n.Type == "right" ? 2 : 1).ThenByDescending(n => n.Power).ToList();
            var keep = l.Where(n => n.Type == "left").Take(top).Concat(l.Where(n => n.Type == "uncertain").Take(top)).Concat(l.Where(n => n.Type == "right").Take(top)).ToList();
            foreach (var n in keep) n.Name = AsName(n.Asn);
            return keep;
        }
        // the chain view (Adeeb, 1 Dec): a network's upstreams only (RIPE's "left" neighbours), strongest first; all = how many there are
        public static List<Nb> Upstreams(string asn, int top, out int all)
        {
            all = 0; var l = new List<Nb>(); if (asn == "") return l;
            var ns = P(Get("https://stat.ripe.net/data/asn-neighbours/data.json?resource=AS" + Uri.EscapeDataString(asn)), "data.neighbours") as List<object>;
            if (ns == null) { all = -1; return l; }   /* -1: no answer (not "no upstreams") */
            foreach (var o in ns) { if (S(o, "type") != "left") continue; int pw; int.TryParse(S(o, "power"), out pw); string a = S(o, "asn"); if (a != "") l.Add(new Nb { Asn = a, Type = "left", Power = pw }); }
            l = l.GroupBy(n => n.Asn).Select(g => g.OrderByDescending(n => n.Power).First()).ToList();   /* T131-3 */
            all = l.Count; l = l.OrderByDescending(n => n.Power).Take(top).ToList();
            foreach (var n in l) n.Name = AsName(n.Asn);
            return l;
        }
        // the network explorer (1.1.8): how much of the internet a network announces, from RIPE's routing data
        public static void Announced(string asn, out int v4, out int v6)
        {
            v4 = v6 = -1; if (asn == "") return; var o = Get("https://stat.ripe.net/data/routing-status/data.json?resource=AS" + Uri.EscapeDataString(asn)); if (o == null) return;
            int.TryParse(S(o, "data.announced_space.v4.prefixes"), out v4); int.TryParse(S(o, "data.announced_space.v6.prefixes"), out v6);
        }
        // explore any network (1.1.8): what it is, how much it announces, its upstreams, peers and customers (each one opens the
        // same way - the chain becomes browsable), its exchanges, and for an address its route's RPKI and recent changes
        public static List<string[]> Explore(string input, Func<bool> stop)
        {
            var rows = new List<string[]>(); string s = (input ?? "").Trim(), asn = "", prefix = "", ip = "";
            var m = System.Text.RegularExpressions.Regex.Match(s, @"^(?:AS)?\s*(\d{1,10})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success) asn = m.Groups[1].Value;
            else
            {
                IPAddress a; if (!IPAddress.TryParse(s, out a)) { try { a = Resolve.Addresses(s).FirstOrDefault(x => x.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork); } catch (System.Net.Sockets.SocketException) { a = null; } catch (ArgumentException) { a = null; } }
                if (a == null) { rows.Add(new[] { "2", "Input", "type a network number (AS13335), an address or a website", "", "u" }); return rows; }
                ip = a.ToString(); if (!Shareable(ip)) { rows.Add(new[] { "3", ip, "a private address - it belongs to your own network, not one on the internet", "", "u" }); return rows; }
                var n = Owner(ip); asn = n.Asn; prefix = n.Prefix;
                if (asn == "") { rows.Add(new[] { "3", ip, "no network found for it in public routing data", "", "u" }); return rows; }
            }
            string name = AsName(asn); int v4, v6; Announced(asn, out v4, out v6);
            rows.Add(new[] { "-1", "THE NETWORK", "", "", "" });
            rows.Add(new[] { "3", "AS" + asn, name != "" ? name : "(no name in the registry)", "", "m" });
            if (v4 >= 0) rows.Add(new[] { "3", "Announces", v4 + " IPv4 and " + Math.Max(0, v6) + " IPv6 address blocks", "", "m" });
            if (ip != "")
            {
                rows.Add(new[] { "3", "Your address's block", ip + " is in " + (prefix != "" ? prefix : "?"), "", "m" });
                string rp = prefix != "" ? Rpki(asn, prefix) : ""; if (rp != "") rows.Add(new[] { rp == "valid" ? "0" : rp == "invalid" ? "2" : "3", "RPKI", rp + (rp == "valid" ? " - the route is signed by its owner" : rp == "invalid" ? " - the route doesn't match its owner's signature" : " - not signed"), "", "m" });
                int up = prefix != "" ? UpdatesLastHours(prefix, 1) : -1; if (up >= 0) rows.Add(new[] { up > 50 ? "1" : "3", "Route changes", up + " in the last hour" + (up > 50 ? " - something is moving right now" : " - quiet"), "", "m" });
            }
            if (stop != null && stop()) return rows;
            var nb = Neighbours(asn, 8);
            foreach (var grp in new[] { new[] { "left", "UPSTREAMS - who it buys its internet from" }, new[] { "uncertain", "PEERS - who it swaps traffic with" }, new[] { "right", "CUSTOMERS - who buys from it" } })
            {
                var l = nb.Where(x => x.Type == grp[0]).ToList(); if (l.Count == 0) continue;
                rows.Add(new[] { "-1", grp[1], "", "", "" }); int mx = Math.Max(1, l.Max(x => x.Power));
                foreach (var x in l) rows.Add(new[] { "3", "AS" + x.Asn, (x.Name != "" ? x.Name : "?") + " · seen on " + x.Power + (x.Power == 1 ? " route collector" : " route collectors"), "", "m", "tool:asexplore|AS" + x.Asn });
            }
            if (stop != null && stop()) return rows;
            var ixs = Exchanges(asn, 8);
            if (ixs.Count > 0) { rows.Add(new[] { "-1", "EXCHANGES - where it meets other networks", "", "", "" }); foreach (var x in ixs) rows.Add(new[] { "3", x.Name, (x.City != "" ? x.City + (x.Cc != "" ? ", " + x.Cc : "") + " · " : "") + (x.Mbps >= 1000 ? (x.Mbps / 1000) + " Gb/s" : x.Mbps + " Mb/s"), "", "m" }); }
            rows.Add(new[] { "3", "How it's seen", "public routing data (RIPE) and PeeringDB - private links between networks often don't show, so this is the least it has", "", "i" });
            return rows;
        }
        public sealed class Ix { public string Name = "", City = "", Cc = ""; public long Mbps; }
        public static List<Ix> Exchanges(string asn, int top)
        {
            var l = new List<Ix>(); if (asn == "") return l;
            var rows = P(Get("https://www.peeringdb.com/api/netixlan?asn=" + Uri.EscapeDataString(asn)), "data") as List<object>;
            if (rows == null) return l;
            var by = new Dictionary<string, Ix>();
            foreach (var o in rows) { string id = S(o, "ix_id"); long sp; long.TryParse(S(o, "speed"), out sp); Ix x; if (!by.TryGetValue(id, out x)) by[id] = x = new Ix { Name = S(o, "name") }; x.Mbps += sp; }
            var ids = by.OrderByDescending(kv => kv.Value.Mbps).Take(top).ToList();
            if (ids.Count > 0)
            {
                var ixs = P(Get("https://www.peeringdb.com/api/ix?id__in=" + string.Join(",", ids.Select(kv => kv.Key))), "data") as List<object>;
                if (ixs != null) foreach (var o in ixs) { Ix x; if (by.TryGetValue(S(o, "id"), out x)) { x.City = S(o, "city"); x.Cc = S(o, "country"); } }
            }
            return ids.Select(kv => kv.Value).ToList();
        }
        public static string IxCity(string ip, out string cc)
        {
            cc = ""; if (!Shareable(ip)) return "";
            string id = S(Get("https://www.peeringdb.com/api/netixlan?" + (ip.IndexOf(':') >= 0 ? "ipaddr6=" : "ipaddr4=") + Uri.EscapeDataString(ip)), "data.0.ix_id"); if (id == "") return "";
            var o = Get("https://www.peeringdb.com/api/ix/" + Uri.EscapeDataString(id)); cc = S(o, "data.0.country"); return S(o, "data.0.city");
        }
        public static string MyIp() { return S(Get("https://stat.ripe.net/data/whats-my-ip/data.json"), "data.ip"); }

        // ---------- the path, network by network (the trace's public hops)
        public static List<string[]> PathOwners(List<PathTools.Hop> hops, string target)
        {
            var rows = new List<string[]>(); string prevAs = "", prevName = "";
            foreach (var h in hops)
            {
                if (h.Ip == "") { rows.Add(new[] { "3", "hop " + h.N, "no answer", "", "u" }); continue; }
                if (!Shareable(h.Ip)) { rows.Add(new[] { "3", "hop " + h.N, h.Ip + " · private / your provider's inside (not looked up)", "", "w" }); continue; }
                var n = Owner(h.Ip); h.Owner = n.Asn != "" ? "AS" + n.Asn + " " + n.Name : "";
                string hand = n.Asn != "" && prevAs != "" && n.Asn != prevAs ? "  ← handover from " + prevName + (n.Ix != "" ? " at " + n.Ix + " (peering)" : "") : n.Ix != "" ? "  · at " + n.Ix : "";
                rows.Add(new[] { hand != "" && hand.StartsWith("  ←", StringComparison.Ordinal) ? "4" : "3", "hop " + h.N, h.Ip + " · " + (n.Asn != "" ? "AS" + n.Asn + " " + n.Name : "owner unknown") + (h.Rtt >= 0 ? " · " + h.Rtt + " ms" : "") + hand, "", "i" });
                if (n.Asn != "" && n.Asn != prevAs) { prevAs = n.Asn; prevName = n.Name; }
            }
            // per network: how much delay each one added
            /* 19 Dec (T58-4): consecutive runs of one network, in path order - a path that leaves a network and comes back is two stretches, not one */
            var per = new List<Tuple<string, long>>();
            foreach (var h in hops.Where(h => h.Owner != "" && h.Rtt >= 0)) { if (per.Count > 0 && per[per.Count - 1].Item1 == h.Owner) per[per.Count - 1] = Tuple.Create(h.Owner, Math.Max(per[per.Count - 1].Item2, (long)h.Rtt)); else per.Add(Tuple.Create(h.Owner, (long)h.Rtt)); }
            long before = 0; var parts = new List<string>();
            foreach (var p in per) { parts.Add(p.Item1.Split(' ').Skip(1).FirstOrDefault() + " +" + Math.Max(0, p.Item2 - before) + " ms"); before = Math.Max(before, p.Item2); }
            if (parts.Count > 0) rows.Insert(0, new[] { "3", "Delay by network", string.Join("  →  ", parts), "Where the milliseconds are added - call the network with the big number, not the others.", "i" });
            // the destination's route
            var last = hops.LastOrDefault(h => h.Reached && Shareable(h.Ip));
            if (last != null)
            {
                var n = Owner(last.Ip); string rp = Rpki(n.Asn, n.Prefix); int upd = n.Prefix != "" ? UpdatesLastHours(n.Prefix, 1) : -1;
                rows.Add(new[] { rp == "invalid" ? "2" : rp == "valid" ? "0" : "3", "Destination route",   /* 19 Dec (T132-2): only "valid" is green - unknown or unsigned is grey */ (n.Prefix != "" ? n.Prefix : last.Ip) + " announced by AS" + n.Asn + " " + n.Name + " · RPKI: " + (rp == "" ? "unknown" : rp), rp == "invalid" ? "The announcement doesn't match what the owner signed - a leak or hijack. If the site misbehaves, this is why." : "", "i" });
                if (upd >= 0) rows.Add(new[] { upd > 50 ? "1" : "0", "Route changes", upd + " BGP updates for this prefix in the last hour", upd > 50 ? "The route is moving a lot right now - an outage or maintenance somewhere; problems may come and go." : "Quiet - the route is stable.", "i" });
            }
            string me = MyIp();
            if (me != "") { var n = Owner(me); rows.Insert(0, new[] { "3", "You leave the internet via", me + " · AS" + n.Asn + " " + n.Name, "Your home provider, your company, or a cloud security service (Zscaler, Netskope...) - this tells you which.", "i" }); }
            return rows;
        }

        // ---------- how the internet reaches you (AS paths toward your prefix from RIPE's route collectors)
        public static List<string[]> ReachMe()
        {
            var rows = new List<string[]>(); string me = MyIp(); if (me == "") { rows.Add(Row("3", "Your public address", "couldn't find it", "", "u")); return rows; }
            var n = Owner(me); rows.Add(new[] { "3", "You", me + " in " + (n.Prefix != "" ? n.Prefix : "?") + " · AS" + n.Asn + " " + n.Name, "", "i" });
            var lg = Get("https://stat.ripe.net/data/looking-glass/data.json?resource=" + Uri.EscapeDataString(n.Prefix != "" ? n.Prefix : me));
            var rrcs = P(lg, "data.rrcs") as List<object>;
            if (rrcs == null) { rows.Add(Row("3", "Route collectors", "no answer", "", "u")); return rows; }
            var names = new Dictionary<string, string>();
            foreach (var rc in rrcs.Take(8))
            {
                string loc = S(rc, "location"); var peers = P(rc, "peers") as List<object>; if (peers == null || peers.Count == 0) continue;
                string path = S(peers[0], "as_path"); var asns = path.Split(' ').Where(x => x != "").Distinct().ToList();
                var named = asns.Select(a => { string nm; if (!names.TryGetValue(a, out nm)) { nm = names.Count < 15 ? AsName(a) : ""; names[a] = nm; } return nm != "" ? nm.Split(' ')[0] : "AS" + a; });
                rows.Add(new[] { "3", "From " + (loc != "" ? loc : S(rc, "rrc")), string.Join(" → ", named), "", "i" });
            }
            rows.Add(Row("3", "Reading it", "Each line is how a network near that city reaches you - the way back from servers there, network by network.", "", "i"));
            return rows;
        }
    }

    // A small, strict JSON reader: objects, arrays, strings, numbers, true / false / null. Nothing is executed or resolved.
    static class Json
    {
        // nesting deeper than 64 is refused: a hostile server can't run the stack out (that would end the whole app)
        [ThreadStatic] static int depth;
        public static object Parse(string s) { int i = 0; depth = 0; try { return Val(s, ref i); } catch (InvalidDataException) { return null; } }
        // the whole text must be one value - nothing after it (Network Lab finding 1: '{"nodes":[]}};evil()' parsed as a drawing)
        // 22 Dec: whole on the outside too - a text cut off halfway ({"name":"stat) still reads as a value above; a message from an
        // assistant must be closed: every bracket and quote
        public static bool Closed(string s)
        {
            if (s == null) return false; int open = 0; bool q = false;
            for (int i = 0; i < s.Length; i++) { char c = s[i]; if (q) { if (c == '\\') i++; else if (c == '"') q = false; } else if (c == '"') q = true; else if (c == '{' || c == '[') open++; else if ((c == '}' || c == ']') && --open < 0) return false; }
            return open == 0 && !q;
        }
        public static object ParseWhole(string s) { int i = 0; depth = 0; try { var v = Val(s, ref i); Ws(s, ref i); return i >= s.Length ? v : null; } catch (InvalidDataException) { return null; } }
        // a value written back as JSON that is also safe inside a <script>: < > & and the two line separators escaped
        public static string Write(object v) { var sb = new StringBuilder(); Write(sb, v, 0); return sb.ToString(); }
        // 21 Dec QA (BUG-40): a number written exactly as it came - a JSON-RPC id like 9007199254740993 doesn't survive a double
        public sealed class RawNum { public readonly string Text; public RawNum(string t) { Text = t; } }
        static readonly System.Text.RegularExpressions.Regex NumRx = new System.Text.RegularExpressions.Regex(@"^-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?$");
        // the text of a top-level member's number (depth 1 only - an "id" inside params is never taken), or null
        public static string TopLevelNumber(string s, string key)
        {
            if (s == null || s.Length > 2000000) return null; int depth = 0; bool inStr = false; int keyStart = -1; string lastKey = null; bool afterColon = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr) { if (c == '\\') { i++; continue; } if (c == '"') { inStr = false; if (depth == 1 && !afterColon && keyStart >= 0) lastKey = s.Substring(keyStart, i - keyStart); } continue; }
                if (c == '"') { inStr = true; keyStart = i + 1; continue; }
                if (c == '{' || c == '[') { depth++; afterColon = false; continue; }
                if (c == '}' || c == ']') { depth--; afterColon = false; continue; }
                if (depth == 1 && c == ':') { afterColon = true; if (lastKey == key) { int j = i + 1; while (j < s.Length && char.IsWhiteSpace(s[j])) j++; int st = j; while (j < s.Length && "+-0123456789.eE".IndexOf(s[j]) >= 0) j++; string t = s.Substring(st, j - st); return NumRx.IsMatch(t) ? t : null; } continue; }
                if (depth == 1 && c == ',') { afterColon = false; lastKey = null; }
            }
            return null;
        }
        static void Write(StringBuilder sb, object v, int d)
        {
            if (d > 64) throw new InvalidDataException("JSON nested too deep");
            if (v == null) { sb.Append("null"); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is RawNum) { sb.Append(((RawNum)v).Text); return; }
            if (v is double) { double x = (double)v; sb.Append(double.IsNaN(x) || double.IsInfinity(x) ? "null" : x.ToString("R", CultureInfo.InvariantCulture)); return; }
            var str = v as string;
            if (str != null)
            {
                sb.Append('"');
                foreach (char ch in str)
                {
                    if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                    else if (ch < 0x20 || ch == '<' || ch == '>' || ch == '&' || ch == '\u2028' || ch == '\u2029' || char.IsSurrogate(ch)) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(ch);
                }
                sb.Append('"'); return;
            }
            var dict = v as Dictionary<string, object>;
            if (dict != null) { sb.Append('{'); bool first = true; foreach (var kv in dict) { if (!first) sb.Append(','); first = false; Write(sb, kv.Key, d + 1); sb.Append(':'); Write(sb, kv.Value, d + 1); } sb.Append('}'); return; }
            var list = v as List<object>;
            if (list != null) { sb.Append('['); for (int k = 0; k < list.Count; k++) { if (k > 0) sb.Append(','); Write(sb, list[k], d + 1); } sb.Append(']'); return; }
            sb.Append("null");
        }
        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        static object Val(string s, ref int i)
        {
            Ws(s, ref i); if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{' || c == '[') { if (++depth > 64) throw new InvalidDataException("JSON nested too deep"); try { return Container(s, ref i, c); } finally { depth--; } }
            return Scalar(s, ref i, c);
        }
        static object Container(string s, ref int i, char c)
        {
            if (c == '{') { var d = new Dictionary<string, object>(); i++; Ws(s, ref i); if (i < s.Length && s[i] == '}') { i++; return d; } while (i < s.Length) { Ws(s, ref i); string key = Str(s, ref i); Ws(s, ref i); if (i < s.Length && s[i] == ':') i++; d[key] = Val(s, ref i); Ws(s, ref i); if (i < s.Length && s[i] == ',') { i++; continue; } if (i < s.Length && s[i] == '}') i++; break; } return d; }
            if (c == '[') { var l = new List<object>(); i++; Ws(s, ref i); if (i < s.Length && s[i] == ']') { i++; return l; } while (i < s.Length && l.Count < 100000) { l.Add(Val(s, ref i)); Ws(s, ref i); if (i < s.Length && s[i] == ',') { i++; continue; } if (i < s.Length && s[i] == ']') i++; break; } return l; }
            return null;
        }
        static object Scalar(string s, ref int i, char c)
        {
            if (c == '"') return Str(s, ref i);
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i; while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            double v; if (i > st && double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            i = Math.Max(i, st + 1); return null;
        }
        static string Str(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') return "";
            var sb = new StringBuilder(); i++;
            while (i < s.Length && s[i] != '"')
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char e = s[++i];
                    if (e == 'u' && i + 4 < s.Length) { int code; if (int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) sb.Append((char)code); i += 4; }
                    else sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
                }
                else sb.Append(s[i]);
                i++;
            }
            i++; return sb.ToString();
        }
    }
}
