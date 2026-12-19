// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // My internet's chain (Adeeb, 1 Dec): who carries your traffic, the upstream tree kept a week, the drawing kept per network
    static partial class SelfTest
    {
        static partial void ChainTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("lab: My internet chain - tier 1s, offline JSON, the week's files, the page's Chain/Map switch", () =>
            {
                var bad = new List<string>();
                if (!WorldChain.IsTier1("AS3356") || !WorldChain.IsTier1("1299") || WorldChain.IsTier1("812") || WorldChain.IsTier1("")) bad.Add("tier 1 list");
                // offline: home and provider, no upstreams, and the JSON parses (names with quotes and < stay data)
                var devs = new List<WorldChain.Dev> { new WorldChain.Dev { Name = "Phone \"A\" <x>", Kind = "phone", Here = true }, new WorldChain.Dev { Name = "TV", Kind = "tv" } };
                string j = WorldChain.Build("laptop", "192.168.1.20", "wifi", devs, "192.168.1.1", "", 0.6, null, new Online.Net { Asn = "64500", Name = "Example" }, "", false, () => false, false);
                var o = Json.Parse(j) as Dictionary<string, object>;
                if (o == null) bad.Add("offline chain isn't JSON");
                else
                {
                    if (Convert.ToString(o["state"]) != "offline") bad.Add("state " + o["state"]);
                    var home = o["home"] as Dictionary<string, object>; var dl = home == null ? null : home["devices"] as List<object>;
                    if (dl == null || dl.Count != 2 || Convert.ToString(((Dictionary<string, object>)dl[0])["name"]) != "Phone \"A\" <x>") bad.Add("devices");
                    if (j.Contains("<")) bad.Add("a raw < in the page's data");
                    if (!(o["up"] is List<object>) || ((List<object>)o["up"]).Count != 0) bad.Add("upstreams offline");
                }
                // the upstream tree comes from its file (under a week) with no lookup; "fresh" (Redraw) skips the file
                string asn = "64999", cf = Path.Combine(Program.DataDir, "lab", "chain-" + asn + ".json");
                byte[] had = null; DateTime hadAt = DateTime.MinValue;   /* 19 Dec (T21-1): a file of this name the user kept comes back as it was */
                try { if (File.Exists(cf)) { had = File.ReadAllBytes(cf); hadAt = File.GetLastWriteTimeUtc(cf); } } catch (IOException) { }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cf));
                    File.WriteAllText(cf, "\"up\":[{\"asn\":\"64510\",\"name\":\"Kept\",\"power\":5,\"top\":true}],\"upAll\":1");
                    File.SetLastWriteTimeUtc(cf, DateTime.UtcNow.AddDays(-6));
                    if (!WorldChain.Upstreams(asn, () => false, false).Contains("\"Kept\"")) bad.Add("a 6-day-old upstream file wasn't used");
                    var onUntil = Online.UntilForTest; Online.UntilForTest = DateTime.MinValue;   /* 19 Dec: lookups held off so these two always run - nothing is fetched */
                    try
                    {
                        File.SetLastWriteTimeUtc(cf, DateTime.UtcNow.AddDays(-8));
                        if (WorldChain.Upstreams(asn, () => false, false).Contains("\"Kept\"")) bad.Add("an 8-day-old upstream file was still used");
                        File.SetLastWriteTimeUtc(cf, DateTime.UtcNow);
                        if (WorldChain.Upstreams(asn, () => false, true).Contains("\"Kept\"")) bad.Add("Redraw used the saved upstreams");
                    }
                    finally { Online.UntilForTest = onUntil; }
                }
                finally { try { if (had != null) { File.WriteAllBytes(cf, had); File.SetLastWriteTimeUtc(cf, hadAt); } else File.Delete(cf); } catch (IOException) { } }
                // the drawing per network: saved, found again with the live layer read anew, and another network has none
                string key = "selftest-net-" + Guid.NewGuid().ToString("N");
                string world = "{\"kind\":\"world\",\"at\":\"1 Dec 10:00\",\"chain\":" + j + ",\"conns\":{\"state\":\"OLD\"}}";
                WorldChain.Save(key, world);
                var onUntil2 = Online.UntilForTest; Online.UntilForTest = DateTime.MinValue;   /* this drawing was made offline: read it back with lookups off (with them on it's drawn again - T177-1) */
                try
                {
                    if (!WorldChain.HasSaved(key) || WorldChain.HasSaved(key + "x") || WorldChain.HasSaved("offline") || WorldChain.HasSaved("")) bad.Add("HasSaved");
                    string back = WorldChain.Saved(M, key);
                    var b = back == null ? null : Json.Parse(back) as Dictionary<string, object>;
                    if (b == null) bad.Add("the saved drawing didn't come back as JSON");
                    else
                    {
                        if (!(b["cached"] is bool) || !(bool)b["cached"]) bad.Add("not marked as saved");
                        if (back.Contains("OLD")) bad.Add("the live layer came from the file");
                        if (!(b["chain"] is Dictionary<string, object>)) bad.Add("the chain was lost");
                    }
                    if (WorldChain.Saved(M, key + "x") != null) bad.Add("another network got this one's drawing");
                }
                finally { WorldChain.Forget(key); Online.UntilForTest = onUntil2; }
                // the page: the switch, the chain drawing, the side panel out of the way in Chain
                var html = LabLink.PageText();
                foreach (var need in new[] { "id=\"wModeChain\"", "id=\"wModeMap\"", "function chain(", "top of the internet", "body.wchain #wLayers,body.wchain #wZoom,body.wchain #wSide{display:none}" })
                    if (html.IndexOf(need, StringComparison.Ordinal) < 0) bad.Add("page lacks " + need);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("perf: PC health's ten numbers in one PDH read - every key, sane values", () =>
            {
                PcHealth.Sample(); Thread.Sleep(600); var v = PcHealth.Sample();
                foreach (var key in new[] { "faults", "commit", "limit", "diskms", "queue", "perf", "intr", "dpc", "idle", "dbytes" }) if (!v.ContainsKey(key)) throw new InvalidOperationException("no " + key);
                double cm = v["commit"], lim = v["limit"], idle = v["idle"];
                if (double.IsNaN(cm) && double.IsNaN(lim)) { sb.AppendLine("      (this PC gave no memory counters - nothing to compare)"); return; }
                if (!(cm > 0 && lim >= cm)) throw new InvalidOperationException("commit " + cm + " of " + lim);
                if (!double.IsNaN(idle) && (idle < -1 || idle > 101)) throw new InvalidOperationException("disk idle " + idle + "%");
            });
        }
    }
}
