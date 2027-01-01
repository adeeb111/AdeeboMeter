// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Outages › Where's the break? › the full check (5 Dec 2026, Adeeb's go): after the quick ladder (BreakCheck), eight layers of the
// TCP/IP stack, each made of tools the app already has - nothing new is probed:
//   Link (L1)          Wi-Fi drops (the flow), the adapter and its speed
//   Local network (L2) your gateway, an address clash
//   Addressing (L3)    IPv6 readiness, IPv6 routers, IPv4 vs IPv6 to a well-known site
//   Path / MTU (L3), Transport (L4), Names + Web (L7)
//                      Check a destination's own run to the same well-known site (DNS, route, ping, TCP, TLS, HTTP, path MTU,
//                      path) - plus encrypted DNS, a second DNS opinion and the proxy for the site
// A layer that can't pass because the quick ladder already found no way out is skipped (not run into timeouts). Tool rows stay
// in English (as in the Toolbox); the layer names and lines around them are translated.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    sealed class LayerResult
    {
        public sealed class Layer
        {
            public string Id = "", Name = "", Tag = "", Glyph = "";
            public volatile int State;   /* 0 waiting, 1 running, 2 done, 3 skipped */
            public int Lv = -1; public string Line = "";
            public readonly List<string[]> Facts = new List<string[]>();   /* { level, what, value, from } */
            public List<string[]> FactsCopy() { lock (Facts) return Facts.ToList(); }
        }
        public static readonly string[][] Defs = {
            new[] { "link", "Link", "L1", "wifi" }, new[] { "local", "Local network", "L2", "cpe" }, new[] { "addr", "Addressing", "L3", "switch" },
            new[] { "path", "Path", "L3", "route" }, new[] { "mtu", "MTU", "L3", "pkt" }, new[] { "transport", "Transport", "L4", "port" },
            new[] { "names", "Names", "L7", "dns" }, new[] { "web", "Web", "L7", "internet" } };
        public readonly Layer[] Layers = Defs.Select(d => new Layer { Id = d[0], Name = d[1], Tag = d[2], Glyph = d[3] }).ToArray();
        public volatile bool Done; public volatile string Status = ""; public DateTime At = DateTime.Now;
        public Layer Get(string id) { return Layers.First(l => l.Id == id); }
    }

    static class LayerCheck
    {
        public const string Site = "www.microsoft.com";   /* a well-known site that answers HTTPS everywhere - the probe target, nothing is sent about this PC */

        public static void Run(Monitor m, BreakResult quick, LayerResult r, Func<string, string[], List<string[]>> tool, Func<string, string> titleOf, Action changed, Func<bool> stop)
        {
            bool pc = quick == null || quick.Lv[0] != 2, net = quick == null || ((quick.Lv[4] == 0 || quick.Lv[4] == 1 || quick.Lv[5] == 0 || quick.Lv[5] == 1) && !quick.Proxied && !quick.Captive);   /* hunt 19 H4-9: your apps getting out is a way out too - the layers past it are tried */
            bool proxied = quick != null && quick.Proxied;
            if (!pc) { foreach (var l in r.Layers) Skip(l, L.T("no network connection is up")); r.Done = true; changed(); return; }
            Func<bool> stopped = () => stop != null && stop();

            // L1: the link
            Layer(r, "link", changed, l =>
            {
                string kind, speed; lock (m.L) { kind = m.AdapterKind; speed = m.LinkSpeed; }
                Add(l, 3, "Adapter", kind + (speed != "" ? " · " + speed : ""), L.T("This PC"));
                var g = new GuideRun(); g.Title = "I keep disconnecting"; Investigate.Drops(m, g);   /* 26 Dec: the link's own rows - the whole investigation also judges this PC, and a slow processor stood here as "1 problem (Link)" */
                foreach (var o in g.ObservedCopy()) { int lv; if (o.Length > 3 && int.TryParse(o[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) Add(l, lv, o[2], o[3], g.Title); }
                if (g.Lv >= 0 && g.Finding != "") Add(l, g.Lv, "Verdict", g.Finding, g.Title);
            });
            if (stopped()) { Finish(r, changed); return; }
            // L2: the local network
            Layer(r, "local", changed, l => { Tool(l, tool, titleOf, "gateway"); Tool(l, tool, titleOf, "dupip"); });
            if (stopped()) { Finish(r, changed); return; }
            // L3: addressing
            Layer(r, "addr", changed, l => { Tool(l, tool, titleOf, "ipv6score"); Tool(l, tool, titleOf, "v6routers"); if (net) Tool(l, tool, titleOf, "ip46", Site); });
            if (stopped()) { Finish(r, changed); return; }

            if (!net)
            {
                string why = proxied ? L.T("skipped - direct connections are blocked here; the proxy carries the web") : quick != null && quick.Captive ? L.T("skipped - sign in first") : L.T("skipped - nothing past the break answers");
                foreach (var id in new[] { "path", "mtu", "transport" }) Skip(r.Get(id), why);
                if (proxied) Layer(r, "web", changed, l => { Add(l, 0, "Through the proxy", "the web answers", L.T("Where's the break?")); Tool(l, tool, titleOf, "proxy", "https://" + Site); });
                else Skip(r.Get("web"), why);
                Layer(r, "names", changed, l =>
                {
                    if (quick != null) Add(l, quick.Lv[3] == 2 ? 2 : quick.Lv[3] == 0 ? 0 : 3, "Name lookup", quick.Val[3], L.T("Where's the break?"));
                    Tool(l, tool, titleOf, "doh");
                });
                Finish(r, changed); return;
            }

            // L3-L7: Check a destination's own run to the well-known site, read into its layers
            foreach (var id in new[] { "path", "mtu", "transport", "names", "web" }) r.Get(id).State = 1;
            r.Status = L.T("Checking the way to a well-known site..."); changed();
            var d = new DestResult();
            try { DestCheck.Run(Site, d, delegate { }, m); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("layers: " + e.Message); }
            string src = L.T("Check a destination") + " · " + Site; var cards = d.CardsCopy();
            Action<LayerResult.Layer, int> step = (l, i) => { if (d.Lv[i] >= 0) Add(l, d.Lv[i], DestResult.Steps[i], d.Val[i] ?? "", src); };
            Action<LayerResult.Layer, string> card = (l, title) => { foreach (var c in cards.Where(c => c.Key == title)) foreach (var row in c.Value) if (row.Length > 1) { int lv; if (!(row.Length > 2 && int.TryParse(row[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv))) lv = 3; Add(l, Math.Min(3, Math.Max(0, lv)), row[0], row[1], src); } };
            var path = r.Get("path"); step(path, 7); step(path, 1); card(path, "PATH (3 ROUNDS PER HOP)"); card(path, "ROUTE"); Done(path); changed();
            var mtu = r.Get("mtu"); step(mtu, 6); card(mtu, "PATH MTU"); Done(mtu); changed();
            var tr = r.Get("transport"); step(tr, 3); step(tr, 2); card(tr, "TCP"); Done(tr); changed();
            var names = r.Get("names"); step(names, 0); card(names, "DNS"); changed();
            if (!stopped()) { Tool(names, (id, ins) => OtherQuiet(tool(id, ins), "1.1.1.1"), titleOf, "dnscmp", Site, "1.1.1.1"); Tool(names, tool, titleOf, "doh"); }
            Done(names); changed();
            var web = r.Get("web"); step(web, 5); step(web, 4); card(web, "TLS"); card(web, "TLS CERTIFICATE"); card(web, "HTTP");
            if (!stopped()) Tool(web, tool, titleOf, "proxy", "https://" + Site);
            Done(web);
            Finish(r, changed);
        }

        // a public DNS server that says nothing or fails here (company networks often allow only their own) is no fault of this network's names:
        // not measured, not red. Your own server's rows keep their level
        internal static List<string[]> OtherQuiet(List<string[]> rows, string other)
        {
            if (rows != null) foreach (var x in rows) if (x.Length > 2 && x[0] == "2" && (x[1] == other || x[2].StartsWith("couldn't compare - " + other, StringComparison.Ordinal))) x[0] = "3"; return rows;
        }

        static void Layer(LayerResult r, string id, Action changed, Action<LayerResult.Layer> body)
        {
            var l = r.Get(id); l.State = 1; r.Status = L.T(l.Name) + "..."; changed();
            try { body(l); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("layer " + id + ": " + e.Message); Add(l, 3, "Couldn't check", Draw.Trunc(e.Message, 90), ""); }
            Done(l); changed();
        }
        static void Tool(LayerResult.Layer l, Func<string, string[], List<string[]>> tool, Func<string, string> titleOf, string id, params string[] ins)
        {
            List<string[]> rows;
            try { rows = tool(id, ins.Concat(Enumerable.Repeat("", 4)).Take(Math.Max(4, ins.Length)).ToArray()) ?? new List<string[]>(); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; rows = new List<string[]> { new[] { "3", "Couldn't check", Draw.Trunc(e.Message, 90), "", "u" } }; }
            string src = titleOf != null ? L.T(titleOf(id)) : id;
            foreach (var row in rows)
            {
                int lv; if (row.Length < 3 || !int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv) || lv < 0) continue;   /* -1: a heading */
                if (row.Length > 4 && row[4] == "u") continue;   /* an input missing / a part unavailable isn't a finding */
                Add(l, Math.Min(3, lv), row[1], row[2], src);
            }
        }
        static void Add(LayerResult.Layer l, int lv, string what, string val, string from) { lock (l.Facts) l.Facts.Add(new[] { lv.ToString(CultureInfo.InvariantCulture), what ?? "", val ?? "", from ?? "" }); }
        static void Skip(LayerResult.Layer l, string why) { l.State = 3; l.Lv = -1; l.Line = why; }
        // a layer's level is its worst finding; its line is that finding, or the first one when all is fine
        public static void Done(LayerResult.Layer l)
        {
            var f = l.FactsCopy(); var judged = f.Where(x => x[0] != "3").ToList();
            l.Lv = judged.Count == 0 ? (f.Count == 0 ? -1 : 3) : judged.Max(x => int.Parse(x[0], CultureInfo.InvariantCulture));
            var lead = l.Lv == 1 || l.Lv == 2 ? judged.Where(x => x[0] == l.Lv.ToString(CultureInfo.InvariantCulture)).OrderBy(x => x[1] == "Verdict" ? 0 : 1).First() : f.FirstOrDefault();
            l.Line = lead == null ? L.T("nothing to report") : lead[1] == "Verdict" || lead[2] == "" ? (lead[2] != "" ? lead[2] : lead[1]) : lead[1] + " · " + lead[2];
            int unread = f.Count(x => x[0] == "3"); if (l.Lv == 0 && unread > 0) l.Line += " · " + string.Format(L.T("{0} not checked"), unread);   /* 19 Dec (H4-20): fine so far - never a plain all-clear over parts that weren't read */
            l.State = 2;
        }
        static void Finish(LayerResult r, Action changed) { r.Status = ""; r.Done = true; changed(); }
    }
}
