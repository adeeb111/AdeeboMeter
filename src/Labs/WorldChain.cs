// "My internet" - the chain (Adeeb, 1 Dec: "like bgp.he.net, with my phone/laptop, then the router, then the ISP router with
// its AS, then its upstreams, then the upstreams' upstreams"). Who carries your traffic, left to right:
//   your home (this PC, the devices seen on the network, the router) -> your provider (first public hop, its network)
//   -> its upstreams (RIPE's "left" neighbours, strongest 3) -> their upstreams (strongest 3 each)
// It stops at the top of the internet: a tier-1 network buys from nobody, and RIPE's "left" neighbours of a tier-1 are its
// peers, not upstreams - so its row says "top of the internet" instead of digging further. Two levels reach the tier-1s for
// nearly every provider (~8 lookups). Upstream links change rarely: the tree is kept on disk for a day per provider, so the
// view opens at once the second time. Only network numbers are sent (RIPEstat), the same opt-in as the other lookups.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    static class WorldChain
    {
        // the tier-1 networks (they reach the whole internet through settlement-free peering only): Cogent, Verizon,
        // Sprint (now Cogent), Arelion, NTT, GTT, Deutsche Telekom, Lumen, PCCW, Orange, Tata, Zayo, Sparkle, Liberty
        // Global, AT&T, Telxius. A short, slow-changing list - a network missing here just gets its own upstreams looked up.
        static readonly HashSet<string> Tier1 = new HashSet<string> { "174", "701", "1239", "1299", "2914", "3257", "3320", "3356", "3491", "5511", "6453", "6461", "6762", "6830", "7018", "12956" };
        public static bool IsTier1(string asn) { return Tier1.Contains((asn ?? "").Trim().TrimStart('A', 'S', 'a', 's')); }
        const int Top = 3;
        static string CacheFile(string asn) { return Path.Combine(Program.DataDir, "lab", "chain-" + new string((asn ?? "").Where(char.IsLetterOrDigit).Take(12).ToArray()) + ".json"); }   /* 19 Dec (H7-17): digits and letters only - a name from the internet never leaves the lab folder */

        static string Str(string v)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in v ?? "") { if (c == '"' || c == '\\') sb.Append('\\').Append(c); else if (c < ' ' || c == '<' || c == '>' || c == '&' || c == (char)0x2028 || c == (char)0x2029) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); else sb.Append(c); }
            return sb.Append('"').ToString();
        }
        static string I(long v) { return v.ToString(CultureInfo.InvariantCulture); }
        static string Ms(double v) { return double.IsNaN(v) || double.IsInfinity(v) || v < 0 ? "null" : Math.Round(v, 1).ToString(CultureInfo.InvariantCulture); }
        static string Net(Online.Nb n, string up) { return "{\"asn\":" + Str(n.Asn) + ",\"name\":" + Str(n.Name) + ",\"power\":" + I(n.Power) + ",\"top\":" + (IsTier1(n.Asn) ? "true" : "false") + (up == null ? "" : "," + up) + "}"; }

        // the upstream tree of one provider as JSON ("up":[...],"upAll":n) - from its file when under a week old (Adeeb, 1 Dec:
        // upstreams change rarely - look them up again only on Redraw, or for a provider not seen this week)
        public const int KeepDays = 7;
        public static string Upstreams(string asn, Func<bool> stop, bool fresh)
        {
            if (string.IsNullOrEmpty(asn)) return "\"up\":[],\"upAll\":0";
            string f = CacheFile(asn);
            try { if (File.Exists(f) && !fresh && Clock.AgeUtc(File.GetLastWriteTimeUtc(f)).TotalDays < KeepDays && new FileInfo(f).Length < 65536) { string kept = File.ReadAllText(f); if (kept.StartsWith("\"up\":", StringComparison.Ordinal)) return kept; } }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            int all = 0; var ups = IsTier1(asn) ? new List<Online.Nb>() : Online.Upstreams(asn, Top, out all);
            var rows = new List<string>(); bool complete = all >= 0;
            foreach (var u in ups)
            {
                if (stop()) { complete = false; break; }
                if (IsTier1(u.Asn)) { rows.Add(Net(u, null)); continue; }
                int all2; var ups2 = Online.Upstreams(u.Asn, Top + 1, out all2); if (all2 < 0) complete = false;
                var keep2 = ups2.Where(x => x.Asn != asn).Take(Top).ToList();   /* your own provider isn't its upstream's upstream */
                rows.Add(Net(u, "\"up\":[" + string.Join(",", keep2.Select(x => Net(x, null))) + "],\"upAll\":" + I(Math.Max(0, all2 - (ups2.Any(x => x.Asn == asn) ? 1 : 0)))));   /* 19 Dec (T83-4): the count leaves out your provider, like the list */
            }
            string json = "\"up\":[" + string.Join(",", rows) + "],\"upAll\":" + I(Math.Max(0, all));
            if (complete && ups.Count > 0)
                try { Directory.CreateDirectory(Path.GetDirectoryName(f)); SafeFile.WriteText(f, json); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            return json;
        }

        // from the running app: this PC, the devices the network has seen (no probing - what's already known), the router, the
        // trace's first public hop, your provider
        public static string FromApp(Monitor m, List<WorldPath.H> path, Online.Net isp, bool online, Func<bool> stop, bool fresh)
        {
            string ip, gw; lock (m.L) { ip = m.LocalIp ?? ""; gw = m.Gateway ?? ""; }
            var devs = new List<Dev>(); string routerName = ""; double routerMs = double.NaN;
            try
            {
                foreach (var d in Picks.LanDevices(m, false, stop))
                {
                    if (d.Router) { routerName = d.Label; routerMs = d.Ms; continue; }
                    if (d.Ip == ip) continue;   /* this PC has its own box */
                    string g; string kind = LabViews.KindOf(d, out g);
                    devs.Add(new Dev { Name = d.Label != "" ? d.Label : d.Name != "" ? d.Name : d.Maker != "" ? d.Maker : "Unknown device", Kind = kind, Here = d.Here });
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("chain devices: " + e.Message); }
            var hops = path ?? new List<WorldPath.H>();
            if (double.IsNaN(routerMs)) { var h1 = hops.FirstOrDefault(x => x.Ip == gw); if (h1 != null) routerMs = h1.Ms; }
            var fp = hops.FirstOrDefault(x => !x.Private && x.Ip != "");
            string rpki = online && isp != null && isp.Asn != "" && !stop() ? Online.Rpki(isp.Asn, isp.Prefix) : "";
            return Build(LabViews.Laptop() ? "laptop" : "pc", ip, LabLink.LinkKind(m), devs, gw, routerName, routerMs, fp, isp, rpki, online, stop, fresh);
        }

        // ---------- the whole drawing, saved per network (Adeeb, 1 Dec: "compute only when someone clicks Redraw, to save energy").
        // Opening My internet from the Lab page shows the drawing saved for the network you're on now (told apart by the app's
        // network key - the gateway and Wi-Fi name, hashed for the file name), if it's under a week old: no trace, no lookups.
        // A network not drawn this week (a new gateway: maybe a new provider) is drawn fresh by itself. Redraw always is.
        // Only the "where your PC is talking now" layer is read again on open - it's live, and local (no lookups).
        static string SavedFile(string netKey)
        {
            if (string.IsNullOrEmpty(netKey) || netKey == "offline") return null;
            var last = lastSaved; if (last != null && last[0] == netKey) return last[1];   /* the Lab page asks on every paint */
            using (var h = System.Security.Cryptography.SHA256.Create())
            {
                var b = h.ComputeHash(Encoding.UTF8.GetBytes(netKey)); var sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(b[i].ToString("x2", CultureInfo.InvariantCulture));
                string f = Path.Combine(Program.DataDir, "lab", "world-" + sb + ".json"); lastSaved = new[] { netKey, f }; return f;
            }
        }
        static volatile string[] lastSaved;
        static bool Stale(string f) { return Online.On && File.Exists(f + ".offline"); }   /* drawn with lookups off, and they're on now */
        const string ConnsKey = ",\"conns\":";
        public static bool HasSaved(string netKey)   /* cheap: a file's date, read when the Lab page paints */
        {
            string f = SavedFile(netKey);
            try { return f != null && File.Exists(f) && Clock.AgeUtc(File.GetLastWriteTimeUtc(f)).TotalDays < KeepDays && !Stale(f); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return false; }
        }
        // the saved drawing as written, without the live layer (no connection table, no country lists) - for a quick read of
        // who your provider is and where (WorldOutages); null = none under a week old
        public static string SavedRaw(string netKey)
        {
            string f = SavedFile(netKey); if (f == null) return null;
            try { return File.Exists(f) && Clock.AgeUtc(File.GetLastWriteTimeUtc(f)).TotalDays < KeepDays && !Stale(f) && new FileInfo(f).Length <= 2000000 ? File.ReadAllText(f) : null; }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return null; }
        }
        // the saved drawing for this network with the live layer read now; null = none under a week old
        public static string Saved(Monitor m, string netKey)
        {
            string f = SavedFile(netKey); if (f == null) return null;
            try
            {
                if (!File.Exists(f) || Clock.AgeUtc(File.GetLastWriteTimeUtc(f)).TotalDays >= KeepDays || Stale(f) || new FileInfo(f).Length > 2000000) return null;
                string j = File.ReadAllText(f); int c = j.LastIndexOf(ConnsKey, StringComparison.Ordinal);
                if (!j.StartsWith("{", StringComparison.Ordinal) || c < 0) return null;
                return "{\"cached\":true," + j.Substring(1, c - 1) + ConnsKey + WorldPath.Conns(m) + "}";
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return null; }
        }
        public static void Forget(string netKey)   /* the self-test's own drawing leaves nothing behind */
        {
            string f = SavedFile(netKey); if (f == null) return;
            try { File.Delete(f); File.Delete(f + ".offline"); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }
        public static void Save(string netKey, string world)
        {
            string f = SavedFile(netKey); if (f == null || string.IsNullOrEmpty(world) || world.LastIndexOf(ConnsKey, StringComparison.Ordinal) < 0) return;
            /* 19 Dec (T177-1): lookups that were on but failed (no provider, upstreams that didn't answer) never replace a drawing;
               one made with lookups off is kept with a mark, so switching lookups on draws it again instead of serving it for a week */
            bool off = world.IndexOf("\"state\":\"offline\"", StringComparison.Ordinal) >= 0;
            if (!off && (world.IndexOf("\"state\":\"noasn\"", StringComparison.Ordinal) >= 0 || world.IndexOf("\"up\":[],\"upAll\":0,\"state\"", StringComparison.Ordinal) >= 0)) return;
            try { Directory.CreateDirectory(Path.GetDirectoryName(f)); SafeFile.WriteText(f, world); if (off) SafeFile.WriteText(f + ".offline", "1"); else if (File.Exists(f + ".offline")) File.Delete(f + ".offline"); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }

        public sealed class Dev { public string Name = "", Kind = ""; public bool Here; }
        // the whole chain: home (no internet needed), provider, upstreams (online only)
        public static string Build(string pcKind, string pcIp, string link, List<Dev> devices, string gw, string routerName, double routerMs,
                                   WorldPath.H firstPublic, Online.Net isp, string rpki, bool online, Func<bool> stop, bool fresh)
        {
            var parts = new List<string>();
            var shown = devices.Where(d => d.Here).Take(6).ToList(); if (shown.Count < 6) shown.AddRange(devices.Where(d => !d.Here).Take(6 - shown.Count));
            parts.Add("\"home\":{\"pc\":{\"kind\":" + Str(pcKind) + ",\"ip\":" + Str(pcIp) + ",\"link\":" + Str(link) + "},\"router\":{\"ip\":" + Str(gw) + ",\"name\":" + Str(routerName) + ",\"ms\":" + Ms(routerMs) + "}," +
                      "\"devices\":[" + string.Join(",", shown.Select(d => "{\"name\":" + Str(d.Name) + ",\"kind\":" + Str(d.Kind) + ",\"here\":" + (d.Here ? "true" : "false") + "}")) + "],\"more\":" + I(devices.Count - shown.Count) + "}");
            parts.Add("\"isp\":{\"asn\":" + Str(isp == null ? "" : isp.Asn) + ",\"name\":" + Str(isp == null ? "" : isp.Name) + ",\"prefix\":" + Str(isp == null ? "" : isp.Prefix) + ",\"rpki\":" + Str(rpki ?? "") +
                      ",\"hop\":" + Str(firstPublic == null ? "" : firstPublic.Ip) + ",\"host\":" + Str(firstPublic == null ? "" : firstPublic.Host) + ",\"ms\":" + Ms(firstPublic == null ? double.NaN : firstPublic.Ms) + ",\"top\":" + (isp != null && IsTier1(isp.Asn) ? "true" : "false") + "}");
            parts.Add(online && isp != null && isp.Asn != "" && !stop() ? Upstreams(isp.Asn, stop, fresh) : "\"up\":[],\"upAll\":0");
            parts.Add("\"state\":" + Str(!online ? "offline" : isp == null || isp.Asn == "" ? "noasn" : "ok"));
            return "{" + string.Join(",", parts) + "}";
        }
    }
}
