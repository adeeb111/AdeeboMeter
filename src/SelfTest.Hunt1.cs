// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // Hunt1 (Network Lab and the My internet map): regression checks for the fixes of 1 Dec
    static partial class SelfTest
    {
        static partial void Hunt1Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("lab: CLLI router names with an unlisted state part", () =>
            {
                Func<string, string> c = h => { var x = WorldPath.FromHostName(h); return x == null ? "" : x.Name; };
                if (c("ae2.mtrlqc02.example.net") != "Montreal") throw new InvalidOperationException("mtrlqc02 -> \"" + c("ae2.mtrlqc02.example.net") + "\"");
                if (c("fortinet.gw.example.net") != "" || c("customer.example.net") != "") throw new InvalidOperationException("a plain word read as a CLLI city");
            });
            T("lab: route history survives an offline trace, and a missing time isn't a change in ms", () =>
            {
                const string target = "hunt1-selftest.invalid";
                Func<string, double, WorldPath.H> hop = (city, ms) => { var cy = WorldPath.ByName(city); return new WorldPath.H { City = city, Ms = ms, Lat = cy != null ? cy.Lat : double.NaN, Lon = cy != null ? cy.Lon : double.NaN }; };
                try
                {
                    List<double[]> pts; string at;
                    WorldPath.Compare(target, new List<WorldPath.H> { hop("Toronto", double.NaN), hop("New York", double.NaN) }, out pts, out at);
                    string off = WorldPath.Compare(target, new List<WorldPath.H> { new WorldPath.H { Ms = 30 } }, out pts, out at);
                    if (off != "") throw new InvalidOperationException("an offline trace said: " + off);
                    string ch = WorldPath.Compare(target, new List<WorldPath.H> { hop("Toronto", 10), hop("Chicago", 25) }, out pts, out at);
                    if (ch.IndexOf("now via Chicago", StringComparison.Ordinal) < 0) throw new InvalidOperationException("the offline trace wiped the last path: \"" + ch + "\"");
                    if (ch.IndexOf(" ms", StringComparison.Ordinal) >= 0) throw new InvalidOperationException("no time kept last time, yet: " + ch);
                    if (pts.Count != 2) throw new InvalidOperationException("old path points: " + pts.Count);
                }
                finally { WorldPath.Forget(target); }
            });
            T("lab: the map's waiting view is valid JSON and says when it stopped", () =>
            {
                var o = Json.Parse(WorldPath.Waiting(new[] { "1.1.1.1", null, "" }, null)) as Dictionary<string, object>;
                if (o == null || (string)o["kind"] != "world" || !Convert.ToString(o["pending"]).Equals("true", StringComparison.OrdinalIgnoreCase) || o.ContainsKey("note")) throw new InvalidOperationException("pending view");
                var ts = o["targets"] as List<object>; if (ts == null || ts.Count != 1 || (o["paths"] as List<object>) == null) throw new InvalidOperationException("targets / paths");
                var f = Json.Parse(WorldPath.Waiting(new[] { "a\"b<c" }, "Couldn't draw the map: x")) as Dictionary<string, object>;
                if (f == null || !Convert.ToString(f["pending"]).Equals("false", StringComparison.OrdinalIgnoreCase) || (string)f["note"] != "Couldn't draw the map: x") throw new InvalidOperationException("failed view");
                if (WorldPath.Waiting(new[] { "<script>" }, null).Contains("<")) throw new InvalidOperationException("a raw < in the page's data");
            });
            T("lab: hops are placed in order when looked up side by side", () =>
            {
                var hops = new List<PathTools.Hop>();
                for (int i = 1; i <= 16; i++) hops.Add(new PathTools.Hop { N = i, Ip = i == 5 ? "" : i <= 2 ? "192.168.1." + i : "203.0.113." + i, Rtt = i == 5 ? -1 : i * 3 });
                Func<string, string> rdns = ip => { System.Threading.Thread.Sleep(20); return ip == "203.0.113.9" ? "be1.lhr01.example.net" : "h-" + ip + ".example.net"; };
                var t0 = DateTime.UtcNow; var hs = WorldPath.Place(hops, null, false, rdns); double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
                if (hs.Count != 16) throw new InvalidOperationException("hops: " + hs.Count);
                for (int i = 0; i < 16; i++) if (hs[i].N != i + 1) throw new InvalidOperationException("out of order at " + i);
                if (hs[4].Ip != "" || hs[4].Host != "" || hs[0].Conf != "near" || hs[8].City != "London" || hs[3].Host != "h-203.0.113.4.example.net") throw new InvalidOperationException("placed wrong: " + hs[4].Host + "/" + hs[0].Conf + "/" + hs[8].City + "/" + hs[3].Host);
                if (Math.Abs(hs[5].Add - 6) > 0.01) throw new InvalidOperationException("the jump over the silent hop: " + hs[5].Add);
                if (ms > 260) TooSlow("15 lookups of 20 ms took " + Math.Round(ms) + " ms - one after the other again?", CpuCap() < 100 ? "Windows lets this program use only " + Math.Round(CpuCap()) + "% of the processor" : null);   /* 2 Dec: a SKIP on a PC busy with other work; 9 Dec: and in a build sandbox with a hard processor cap, where the cap stalls every thread now and then (310-440 ms there, 125 ms without it) */
                if (WorldPath.Place(null, null, false, rdns).Count != 0 || WorldPath.Place(new List<PathTools.Hop>(), null, false, rdns).Count != 0) throw new InvalidOperationException("no hops");
            });
            // Ask pilot: the page rides in the exe (an installed copy has no ask folder) and unpacks whole, once per build
            T("ask: the page is packed in the exe and unpacks whole", () =>
            {
                string dir = AskWindow.Unpack();
                if (dir == null) throw new InvalidOperationException("no AdeeboMeter.ask.zip in the exe, or it didn't unpack");
                foreach (var f in new[] { "index.html", "app.js", "adeeboask.js", "adeeboask.css", "mindbot.css", "questions.txt", "mindbot/index.js", "mindbot/package.json", ".unpacked" })
                    if (!System.IO.File.Exists(System.IO.Path.Combine(dir, f.Replace('/', System.IO.Path.DirectorySeparatorChar)))) throw new InvalidOperationException("unpacked page lacks " + f);
                if (System.IO.Directory.GetFiles(dir, "*.d.ts", System.IO.SearchOption.AllDirectories).Length > 0) throw new InvalidOperationException("type files were packed");
                var sw = System.Diagnostics.Stopwatch.StartNew(); string again = AskWindow.Unpack();
                if (again != dir || sw.ElapsedMilliseconds > 500) throw new InvalidOperationException("a second open unpacked again (" + sw.ElapsedMilliseconds + " ms)");
            });
            // Ask: "what is my ip" and the like, read from the live sampler; the public address is never looked up from the chat
            T("ask: my ip, router, dns, link and Wi-Fi read from the live numbers", () =>
            {
                Func<string, string> ask = q => string.Join(" | ", AskWindow.NetFacts(q, "192.168.1.23", "192.168.1.1", "1.1.1.1", "Wi-Fi", "Intel Wi-Fi", "Home", 72, 866, "866 Mb/s").ToArray());
                string a;
                if (!(a = ask("what is my ip")).Contains("192.168.1.23") || a.Contains("192.168.1.1.")) throw new InvalidOperationException("my ip: " + a);
                if (!(a = ask("what's my router's ip")).Contains("192.168.1.1") || a.Contains("192.168.1.23")) throw new InvalidOperationException("router ip: " + a);
                if (!(a = ask("which dns server am i using")).Contains("1.1.1.1")) throw new InvalidOperationException("dns: " + a);
                if (!(a = ask("whats my wifi link speed")).Contains("866 Mb/s")) throw new InvalidOperationException("link: " + a);
                if (!(a = ask("how strong is my wifi signal")).Contains("72%")) throw new InvalidOperationException("signal: " + a);
                if (!(a = ask("what is my public ip")).Contains("isn't looked up") || a.Contains("192.168.1.23")) throw new InvalidOperationException("public ip: " + a);
                if (ask("my internet is slow") != "" || ask("what is latency") != "") throw new InvalidOperationException("answered a question that isn't about its numbers");
                a = string.Join(" | ", AskWindow.NetFacts("how strong is my wifi signal", "10.0.0.5", "10.0.0.1", "", "LAN", "Realtek", "", -1, -1, "1 Gb/s").ToArray());
                if (!a.Contains("not Wi-Fi")) throw new InvalidOperationException("signal on a cable: " + a);
            });
            // Ask's Connect mode (20 Dec 2026): what passes from the page to another app (AppGate, AskWindow.Connect.cs)
            T("ask: another app runs a read at once, a change only after one yes on the strip", () =>
            {
                var clock = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
                Func<string, string, AppGate> gate = (acc, list) => { var g = new AppGate(acc, () => clock); g.ToApp("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}"); g.FromApp(list); return g; };
                string tools = "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"tools\":[{\"name\":\"status\",\"annotations\":{\"readOnlyHint\":true}},{\"name\":\"clean\"}]}}";
                Func<string, int, string> callOf = (t, id) => "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"method\":\"tools/call\",\"params\":{\"name\":\"" + t + "\",\"arguments\":{}}}";
                var look = gate("look", tools);
                if (look.ToApp(callOf("status", 2)) != null) throw new InvalidOperationException("a read-only tool was refused");
                string r = look.ToApp(callOf("clean", 3)); if (r == null || !r.Contains("\"id\":3") || !r.Contains("only look")) throw new InvalidOperationException("look let a change through: " + r);
                look.Yes(); if (look.ToApp(callOf("clean", 4)) == null) throw new InvalidOperationException("look let a change through after a yes");
                var act = gate("act", tools);
                if (act.ToApp(callOf("clean", 5)) == null) throw new InvalidOperationException("act let a change through with no yes");
                if (act.ToApp(callOf("other", 6)) == null) throw new InvalidOperationException("a tool the app didn't list passed with no yes");
                act.Yes(); if (act.ToApp(callOf("clean", 7)) != null) throw new InvalidOperationException("act refused a change after a yes");
                if (act.ToApp(callOf("clean", 8)) == null) throw new InvalidOperationException("one yes let two changes through");
                act.Yes(); clock = clock.AddSeconds(61); if (act.ToApp(callOf("clean", 9)) == null) throw new InvalidOperationException("a yes older than a minute still counted");
                if ((r = act.ToApp("{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"resources/read\",\"params\":{}}")) == null || !r.Contains("-32001")) throw new InvalidOperationException("a method past the gate's list passed: " + r);
                if (act.ToApp("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}") != null) throw new InvalidOperationException("the initialized note was refused");
                if (act.ToApp("{\"jsonrpc\":\"2.0\",\"id\":11,\"result\":{}}") != "" || act.ToApp("not json") != "") throw new InvalidOperationException("a reply or a broken line was passed or answered");
                var late = new AppGate("look", () => clock); late.FromApp(tools);
                if (late.ToApp(callOf("status", 12)) == null) throw new InvalidOperationException("a tool list nobody asked for was believed");
                if (!AskApp.FullExe(@"C:\Program Files\App\app.exe") || AskApp.FullExe("app.exe") || AskApp.FullExe(@"C:\x\app.cmd")) throw new InvalidOperationException("program paths");
            });
            T("lab: page - loop needs two routers, My internet waits for its path", () =>
            {
                var html = LabLink.PageText();
                var m = System.Text.RegularExpressions.Regex.Match(html, @"const isRouter = n => ([^;]*);");
                if (!m.Success || m.Groups[1].Value.Contains("\"switch\"") || m.Groups[1].Value.Contains("\"olt\"")) throw new InvalidOperationException("isRouter: " + (m.Success ? m.Groups[1].Value : "not found"));
                if (!html.Contains("d.pending") || !html.Contains("location.reload()") || !html.Contains("hideIps = $(\"#wHide\").checked")) throw new InvalidOperationException("the world view doesn't wait for its path, or shows addresses with the box ticked");
            });
        }
    }
}
