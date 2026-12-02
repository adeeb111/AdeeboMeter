// "My internet" (1.1.8, plan section L): paste an address and see how your traffic crosses the world - the trace's hops
// placed on a world map, the networks they belong to, your provider's neighbours and exchanges, a VPN's exit, a
// satellite link, and which countries your apps talk to. Built by the app (the lab page can't trace or look anything
// up: connect-src 'none'), handed to the lab page as the "world" view.
// Places are honest: a city comes from a code in the router's name (tor2, nycmny01, lhr), an exchange's city
// (PeeringDB) or the address's registered place, and every one is checked against the speed of light - a router
// 5 ms away can't be in London. A failed check drops the pin to the country, drawn as "estimated".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class WorldPath
    {
        public sealed class City { public string Name, Cc; public double Lat, Lon; }
        static Dictionary<string, City> codes, names; static readonly object k = new object();
        static void Cities()
        {
            lock (k)
            {
                if (codes != null) return;
                var c = new Dictionary<string, City>(StringComparer.OrdinalIgnoreCase); var n = new Dictionary<string, City>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in Knowledge.RawText("net-cities").Split('\n'))
                {
                    var f = line.TrimEnd('\r').Split('\t'); double la, lo;
                    if (f.Length < 5 || line.StartsWith("#", StringComparison.Ordinal) || !double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out la) || !double.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out lo)) continue;
                    var city = new City { Name = f[1], Cc = f[2], Lat = la, Lon = lo };
                    foreach (var code in f[0].Split(',')) if (code != "") c[code] = city;
                    foreach (var nm in f[1].Split('/')) n[nm.Trim()] = city;
                }
                codes = c; names = n;
            }
        }
        public static City ByName(string city) { Cities(); City v; return names.TryGetValue((city ?? "").Trim(), out v) ? v : null; }

        // a city code inside a router's name: whole words only (a word, or a word followed by digits: tor2, lhr01, nycmny01)
        static readonly HashSet<string> NotPlaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "core", "edge", "agg", "bb", "br", "cr", "er", "ar", "pe", "ce", "gw", "net", "com", "org", "static", "dynamic", "dsl", "cable", "ip", "rev", "host", "customer", "cust", "pop", "ae", "be", "xe", "et", "ge", "gi", "te", "hu", "lo", "po", "eth", "bundle", "vlan", "tengig", "hundredgig", "router", "rtr", "sw", "ix", "peer", "transit", "isp", "the", "www" };
        public static City FromHostName(string host)
        {
            if (string.IsNullOrEmpty(host)) return null; Cities();
            var labels = host.ToLowerInvariant().TrimEnd('.').Split('.'); int keep = labels.Length - 2;   /* the domain itself (example.net) never names the city */
            for (int i = 0; i < keep; i++)
                foreach (var w in Regex.Split(labels[i], "[^a-z0-9]+"))
                {
                    if (w.Length < 2) continue; var m = Regex.Match(w, "^([a-z]{2,6})([0-9]{0,3})([a-z]{0,2}[0-9]{0,3})$"); if (!m.Success) continue;
                    string word = m.Groups[1].Value; if (NotPlaces.Contains(word)) continue;
                    City c; if (codes.TryGetValue(word, out c)) return c;
                    if (word.Length == 6 && m.Groups[2].Value != "" && codes.TryGetValue(word.Substring(0, 4), out c)) return c;   /* CLLI with its number (mtrlqc02): the city's four letters (mtrl of mtrlqc, toro of torong) when the state part isn't listed */
                }
            return null;
        }

        // the speed of light in fibre: ~200 km per ms one way, so 1 ms of round trip is at most ~100 km away
        public static double Km(double la1, double lo1, double la2, double lo2)
        {
            double r = Math.PI / 180, dla = (la2 - la1) * r, dlo = (lo2 - lo1) * r;
            double a = Math.Sin(dla / 2) * Math.Sin(dla / 2) + Math.Cos(la1 * r) * Math.Cos(la2 * r) * Math.Sin(dlo / 2) * Math.Sin(dlo / 2);
            return 6371 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }
        public static bool Possible(double km, double rttMs) { return double.IsNaN(rttMs) || rttMs < 0 || km <= rttMs * 100 + 300; }   /* +300 km: where "you" are is itself a guess */

        // satellite internet: the network that owns your public address, or a geostationary round trip
        public static string SatOrbit(string asn, out string name)
        {
            name = "";
            foreach (var line in Knowledge.RawText("sat-nets").Split('\n'))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length >= 3 && !line.StartsWith("#", StringComparison.Ordinal) && f[0] == (asn ?? "").TrimStart('A', 'S', 'a', 's')) { name = f[1]; return f[2]; }
            }
            return "";
        }
        public static bool LooksGeo(double firstPublicMs) { return !double.IsNaN(firstPublicMs) && firstPublicMs >= 450; }

        // ---------- the hops, placed
        public sealed class H { public int N; public string Ip = "", Host = "", Asn = "", As = "", Ix = "", City = "", Cc = "", Conf = "", St = ""; public double Lat = double.NaN, Lon = double.NaN, Ms = double.NaN, Best = double.NaN, Add = double.NaN, Loss = double.NaN; public bool Private; }
        public static List<H> Place(List<PathTools.Hop> hops, Online.Place me, bool online, Func<string, string> rdns)
        {
            var o = new List<H>(); if (hops == null) return o; double prev = 0; var endHop = hops.LastOrDefault(h => h.Ip != ""); double endLoss = endHop != null && endHop.Sent > 0 ? 100.0 * endHop.Lost / endHop.Sent : double.NaN;
            foreach (var h in hops.Take(40))
            {
                var x = new H { N = h.N, Ip = h.Ip ?? "" };
                x.Ms = h.Sent - h.Lost > 0 && h.Sum > 0 ? h.Sum / (h.Sent - h.Lost) : h.Rtt >= 0 ? h.Rtt : double.NaN;
                x.Best = !double.IsNaN(h.Best) ? h.Best : x.Ms;
                if (h.Sent > 0) x.Loss = Math.Min(100.0 * h.Lost / h.Sent, double.IsNaN(endLoss) ? 100 : endLoss);   /* only loss that carries on to the end is real */
                o.Add(x); if (x.Ip == "") continue;
                x.Private = !Online.Shareable(x.Ip);
                if (!double.IsNaN(x.Ms)) { x.Add = Math.Max(0, x.Ms - prev); prev = Math.Max(prev, x.Ms); }
            }
            // the slow part - a name lookup and up to four online lookups per hop - runs for several hops at once (Adeeb, 1 Dec: the
            // map took far longer than the other views; one hop after the other it was the sum of every wait, now about the longest)
            System.Threading.Tasks.Parallel.ForEach(o.Where(x => x.Ip != "").ToList(), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, x => Locate(x, me, online, rdns));
            return Delays(o);
        }
        static void Locate(H x, Online.Place me, bool online, Func<string, string> rdns)
        {
            try { x.Host = rdns(x.Ip) ?? ""; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (x.Private) { x.Conf = "near"; return; }   /* your router, your provider's inside: drawn at you */
            if (online) { var n = Online.Owner(x.Ip); x.Asn = n.Asn; x.As = n.Name; x.Ix = n.Ix; }
            var c = FromHostName(x.Host);
            if (c != null) { x.City = c.Name; x.Cc = c.Cc; x.Lat = c.Lat; x.Lon = c.Lon; x.Conf = "city"; }
            else if (online && x.Ix != "") { string cc; var ic = Online.IxCity(x.Ip, out cc); var cy = ByName(ic); if (cy != null) { x.City = cy.Name; x.Cc = cy.Cc; x.Lat = cy.Lat; x.Lon = cy.Lon; x.Conf = "ix"; } else if (cc != "") { x.City = ic; x.Cc = cc; x.Conf = "country"; } }
            if (x.Conf == "" && online) { var g = Online.Geo(x.Ip); if (!double.IsNaN(g.Lat)) { x.City = g.City; x.Cc = g.Cc; x.Lat = g.Lat; x.Lon = g.Lon; x.Conf = "est"; } else if (g.Cc != "") { x.Cc = g.Cc; x.Conf = "country"; } }
            // the light-speed check against where you are
            if (!double.IsNaN(x.Lat) && me != null && !double.IsNaN(me.Lat) && !Possible(Km(me.Lat, me.Lon, x.Lat, x.Lon), x.Best))
            { x.Conf = x.Conf == "city" || x.Conf == "ix" ? "est" : "country"; if (x.Conf == "country") { x.Lat = double.NaN; x.Lon = double.NaN; x.City = ""; } }
        }
        static List<H> Delays(List<H> o)
        {
            // where the delay comes from (L2): the biggest real jump, not a router that's slow to answer pings
            for (int i = 0; i < o.Count; i++)
            {
                var x = o[i]; bool later = o.Skip(i + 1).Any(y => !double.IsNaN(y.Ms));
                bool carries = !later || o.Skip(i + 1).Where(y => !double.IsNaN(y.Ms)).All(y => y.Ms >= x.Ms - 5);
                x.St = !double.IsNaN(x.Loss) && x.Loss >= 10 ? "bad" : !double.IsNaN(x.Loss) && x.Loss >= 2 ? "warn" : !double.IsNaN(x.Add) && x.Add >= 50 && carries ? "warn" : "";
            }
            return o;
        }
        public static string WorstSegment(List<H> hs, string orbit)
        {
            H w = null; for (int i = 0; i < hs.Count; i++) { var x = hs[i]; if (double.IsNaN(x.Add) || x.Private && orbit != "") continue; if (w == null || x.Add > w.Add) w = x; }
            if (w == null || w.Add < 20) return "";
            int at = hs.IndexOf(w); var before = hs.Take(at).LastOrDefault(y => y.City != "" || y.As != "");
            string from = before != null ? (before.City != "" ? before.City : before.As) : "you", to = w.City != "" ? w.City : w.As != "" ? w.As : "hop " + w.N;
            return "Most delay is added between " + from + " and " + to + " (+" + Math.Round(w.Add) + " ms)";
        }

        // ---------- route history (L3): the last path to each place, in the data folder
        static string HistFile { get { return Path.Combine(Program.DataDir, "lab", "paths.txt"); } }
        public static string Sig(List<H> hs) { return string.Join(">", hs.Where(x => x.Asn != "" || x.City != "").Select(x => x.City != "" ? x.City : "AS" + x.Asn).Distinct()); }
        public static string Compare(string target, List<H> now, out List<double[]> oldPts, out string oldAt)
        {
            oldPts = new List<double[]>(); oldAt = ""; string sig = Sig(now); double ms = now.Where(x => !double.IsNaN(x.Ms)).Select(x => x.Ms).DefaultIfEmpty(double.NaN).Last();
            var lines = new List<string>(); try { if (File.Exists(HistFile)) lines = File.ReadAllLines(HistFile).ToList(); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            string change = "";
            var old = lines.Select(l => l.Split('\t')).FirstOrDefault(f => f.Length >= 5 && f[0] == target);
            if (old != null)
            {
                oldAt = old[1]; double oms; if (!double.TryParse(old[2], NumberStyles.Float, CultureInfo.InvariantCulture, out oms)) oms = double.NaN;   /* no time kept last time: no "+N ms", never the whole round trip as the change */
                foreach (var p in old[4].Split(' ')) { var ll = p.Split(','); double a, b; if (ll.Length == 2 && double.TryParse(ll[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) && double.TryParse(ll[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b)) oldPts.Add(new[] { a, b }); }
                if (old[3] != sig && sig != "" && old[3] != "")
                {
                    var was = new HashSet<string>(old[3].Split('>')); var via = sig.Split('>').FirstOrDefault(s => !was.Contains(s));
                    double d = ms - oms; change = "Path to " + target + " changed" + (via != null ? ", now via " + via : "") + (double.IsNaN(d) ? "" : ", " + (d >= 0 ? "+" : "") + Math.Round(d) + " ms") + " since " + old[1];
                }
                else oldPts.Clear();   /* same way: nothing to draw faint */
            }
            if (sig == "") return change;   /* nothing placed (offline, or every hop silent): keep the last real path to compare with next time */
            string pts = string.Join(" ", now.Where(x => !double.IsNaN(x.Lat)).Select(x => x.Lat.ToString("0.##", CultureInfo.InvariantCulture) + "," + x.Lon.ToString("0.##", CultureInfo.InvariantCulture)));
            lines.RemoveAll(l => l.StartsWith(target + "\t", StringComparison.Ordinal));
            lines.Insert(0, target + "\t" + DateTime.Now.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + "\t" + (double.IsNaN(ms) ? "" : ms.ToString("0", CultureInfo.InvariantCulture)) + "\t" + sig + "\t" + pts);
            try { Directory.CreateDirectory(Path.GetDirectoryName(HistFile)); File.WriteAllLines(HistFile, lines.Take(50)); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }   /* the last 50 places */
            return change;
        }

        public static void Forget(string target)   /* the self-test's own trace leaves no history behind */
        {
            try { if (File.Exists(HistFile)) File.WriteAllLines(HistFile, File.ReadAllLines(HistFile).Where(l => !l.StartsWith(target + "\t", StringComparison.Ordinal))); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }

        // ---------- JSON for the lab page
        static string Str(string v)
        {
            var sb = new StringBuilder("\""); foreach (char c in (v ?? "").Length > 300 ? v.Substring(0, 300) : (v ?? ""))
                if (c == '"' || c == '\\') sb.Append('\\').Append(c); else if (c == '<') sb.Append("\\u003c"); else if (c < ' ') sb.Append(' '); else sb.Append(c);
            return sb.Append('"').ToString();
        }
        static string Num(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "null" : Math.Round(v, 2).ToString(CultureInfo.InvariantCulture); }
        static string Obj(params string[] kv) { var sb = new StringBuilder("{"); for (int i = 0; i + 1 < kv.Length; i += 2) { if (kv[i + 1] == null) continue; if (sb.Length > 1) sb.Append(','); sb.Append('"').Append(kv[i]).Append("\":").Append(kv[i + 1]); } return sb.Append('}').ToString(); }
        static string Arr(IEnumerable<string> items) { return "[" + string.Join(",", items) + "]"; }
        public static string HopJson(H x) { return Obj("n", x.N.ToString(CultureInfo.InvariantCulture), "ip", Str(x.Ip), "host", Str(x.Host), "asn", Str(x.Asn), "as", Str(x.As), "ix", Str(x.Ix), "city", Str(x.City), "cc", Str(x.Cc), "conf", Str(x.Conf), "st", Str(x.St), "lat", Num(x.Lat), "lon", Num(x.Lon), "ms", Num(x.Ms), "add", Num(x.Add), "loss", Num(x.Loss)); }
        static string PlaceJson(Online.Place p, string label) { return p == null ? "null" : Obj("city", Str(p.City), "cc", Str(p.Cc), "lat", Num(p.Lat), "lon", Num(p.Lon), "label", Str(label)); }

        public sealed class Trace { public string Target; public List<PathTools.Hop> Hops; }
        // the map before the path (Adeeb, 1 Dec: it opened far slower than the other views): the lab opens on this at once and
        // reloads itself into the full view when the app has written it; note: why it stopped (then the page stops waiting)
        public static string Waiting(IEnumerable<string> targets, string note)
        {
            long t = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            return Obj("kind", Str("world"), "pending", note == null ? "true" : "false", "t", t.ToString(CultureInfo.InvariantCulture), "note", note == null ? null : Str(note),
                "at", Str(DateTime.Now.ToString("d MMM HH:mm", CultureInfo.CurrentCulture)), "online", "false", "targets", Arr((targets ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)).Select(Str)), "paths", "[]");
        }
        // everything for the view; slow (a few seconds of lookups) - call it on a worker thread
        public static string Build(Monitor m, List<Trace> traces, bool online, Func<bool> stop, bool fresh = false)
        {
            var dns = new Dictionary<string, string>();
            Func<string, string> rdns = ip => { string h; lock (dns) if (dns.TryGetValue(ip, out h)) return h; h = ""; try { if (!stop()) { var e = Dns.GetHostEntry(IPAddress.Parse(ip)); h = e.HostName == ip ? "" : e.HostName; } } catch (System.Net.Sockets.SocketException) { } catch (ArgumentException) { } catch (FormatException) { } lock (dns) dns[ip] = h; return h; };   /* Place asks from several threads */
            var parts = new List<string> { "\"kind\":\"world\"", "\"at\":" + Str(DateTime.Now.ToString("d MMM HH:mm", CultureInfo.CurrentCulture)), "\"online\":" + (online ? "true" : "false") };
            // you: your public address, its network, where it's registered
            string myIp = online ? Online.MyIp() : ""; Online.Net myNet = myIp != "" ? Online.Owner(myIp) : new Online.Net(); Online.Place me = myIp != "" ? Online.Geo(myIp) : new Online.Place();
            string satName; string orbit = SatOrbit(myNet.Asn, out satName);
            // a VPN (L6): your public address is then the VPN's exit, not your home
            var vpn = VpnAware.Detect(); bool vpnOn = vpn.AdapterUp || vpn.Zero;
            parts.Add("\"me\":" + PlaceJson(me, vpnOn ? "VPN exit" : orbit != "" ? satName + " ground station" : "You (where your address is registered)"));
            parts.Add("\"isp\":" + Obj("asn", Str(myNet.Asn), "name", Str(myNet.Name), "prefix", Str(myNet.Prefix), "ip", Str(myIp)));
            // the traces
            var paths = new List<string>(); double firstPublic = double.NaN; List<H> first = null;
            foreach (var t in traces.Take(2))
            {
                if (stop()) break;
                var hs = Place(t.Hops, vpnOn || orbit != "" ? null : me, online, rdns); if (first == null) first = hs;
                if (double.IsNaN(firstPublic)) { var fp = hs.FirstOrDefault(x => !x.Private && x.Ip != "" && !double.IsNaN(x.Ms)); if (fp != null) firstPublic = fp.Ms; }
                List<double[]> oldPts; string oldAt; string change = Compare(t.Target, hs, out oldPts, out oldAt);
                var nets = new List<string>(); string prevAs = null; int count = 0; H lastOf = null;
                foreach (var x in hs.Where(y => y.Asn != ""))
                {
                    if (x.Asn != prevAs) { if (prevAs != null) nets.Add(Obj("asn", Str(prevAs), "name", Str(lastOf.As), "hops", count.ToString(CultureInfo.InvariantCulture), "ix", Str(lastOf.Ix))); prevAs = x.Asn; count = 0; }
                    count++; lastOf = x;
                }
                if (prevAs != null) nets.Add(Obj("asn", Str(prevAs), "name", Str(lastOf.As), "hops", count.ToString(CultureInfo.InvariantCulture), "ix", Str(lastOf.Ix)));
                string rpki = "", dest = ""; var end = hs.LastOrDefault(y => !y.Private && y.Ip != "");
                if (online && end != null) { var n = Online.Owner(end.Ip); rpki = Online.Rpki(n.Asn, n.Prefix); dest = n.Prefix; }
                paths.Add(Obj("target", Str(t.Target), "hops", Arr(hs.Select(HopJson)), "nets", Arr(nets), "worst", Str(WorstSegment(hs, orbit)), "change", Str(change), "old", Arr(oldPts.Select(p => "[" + Num(p[0]) + "," + Num(p[1]) + "]")), "oldAt", Str(oldAt), "rpki", Str(rpki), "prefix", Str(dest)));
            }
            parts.Add("\"paths\":" + Arr(paths));
            // satellite (L9)
            if (orbit == "" && LooksGeo(firstPublic)) { orbit = "geo"; satName = "Satellite"; }
            if (orbit != "")
            {
                var pop = first != null ? first.FirstOrDefault(x => !x.Private && !double.IsNaN(x.Lat)) : null;
                parts.Add("\"sat\":" + Obj("name", Str(satName), "orbit", Str(orbit), "label", Str(orbit == "geo" ? "geostationary, 36,000 km up, ~600 ms" : "low orbit, ~550 km up, ~30 ms"), "pop", pop == null ? "null" : Obj("city", Str(pop.City), "lat", Num(pop.Lat), "lon", Num(pop.Lon))));
            }
            // VPN (L6)
            if (vpnOn) parts.Add("\"vpn\":" + Obj("name", Str(vpn.Products.Count > 0 ? vpn.Products[0] : vpn.Adapter), "full", vpn.FullTunnel ? "true" : "false", "zero", vpn.Zero ? "true" : "false", "exit", PlaceJson(me, "VPN exit")));
            // your provider (L7, L10): its route changes, upstreams and peers, exchanges
            if (online && myNet.Asn != "" && !stop())
            {
                int upd = myNet.Prefix != "" ? Online.UpdatesLastHours(myNet.Prefix, 1) : -1;
                var nbs = Online.Neighbours(myNet.Asn, 6); var ixs = Online.Exchanges(myNet.Asn, 8);
                parts.Add("\"provider\":" + Obj("asn", Str(myNet.Asn), "name", Str(myNet.Name), "updates", upd.ToString(CultureInfo.InvariantCulture),
                    "nb", Arr(nbs.Select(n => Obj("asn", Str(n.Asn), "name", Str(n.Name), "type", Str(n.Type), "power", n.Power.ToString(CultureInfo.InvariantCulture)))),
                    "ix", Arr(ixs.Select(x => { var c = ByName(x.City); return Obj("name", Str(x.Name), "city", Str(x.City), "cc", Str(x.Cc), "mbps", x.Mbps.ToString(CultureInfo.InvariantCulture), "lat", Num(c != null ? c.Lat : double.NaN), "lon", Num(c != null ? c.Lon : double.NaN)); }))));
            }
            // where your PC is talking now (L5): countries from the registries' lists, read here - nothing sent
            // the chain (who carries your traffic): home, provider, upstreams, their upstreams - WorldChain.cs
            if (!stop()) parts.Add("\"chain\":" + WorldChain.FromApp(m, first, myNet, online, stop, fresh));
            parts.Add("\"conns\":" + Conns(m));
            return "{" + string.Join(",", parts) + "}";
        }
        public static string Conns(Monitor m)
        {
            if (!Cfg.WorldCc) return Obj("state", Str("off"));
            if (!RirCountry.Fresh()) { RirCountry.Refresh(); if (!File.Exists(RirCountry.File)) return Obj("state", Str("downloading")); }
            try
            {
                Dictionary<int, string> names; lock (m.L) names = m.PidNames;
                var list = Tables.Tcp(false, names); var by = new Dictionary<string, Dictionary<string, int>>();
                foreach (var c in list)
                {
                    if (!Online.Shareable(c.RemoteIp)) continue; string cc = RirCountry.Country(c.RemoteIp); if (cc == "") continue;
                    Dictionary<string, int> apps; if (!by.TryGetValue(cc, out apps)) by[cc] = apps = new Dictionary<string, int>();
                    string app = string.IsNullOrEmpty(c.Proc) ? "?" : c.Proc; int n; apps.TryGetValue(app, out n); apps[app] = n + 1;
                }
                return Obj("state", Str("on"), "list", Arr(by.OrderByDescending(kv => kv.Value.Values.Sum()).Take(40).Select(kv => Obj("cc", Str(kv.Key), "n", kv.Value.Values.Sum().ToString(CultureInfo.InvariantCulture), "apps", Arr(kv.Value.OrderByDescending(a => a.Value).Take(5).Select(a => Str(a.Key)))))));
            }
            finally { RirCountry.Release(); }
        }
    }
}
