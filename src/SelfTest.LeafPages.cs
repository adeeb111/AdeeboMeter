// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027, every verdict read: the pages of the full window. Each test holds the wrong answer's input and the real fault beside it
    static partial class SelfTest
    {
        static partial void LeafPagesTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<string, List<string>> done = (ok, bad) => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(8))); sb.AppendLine("      " + ok); };
            Func<int[], double, double, Snap> snap = (path, ping, loss) => new Snap { Waiting = false, Level = path.Max() == 3 ? 0 : path.Max(), Path = path, Ping = ping, PingSteady = ping, Jitter = 2, LossPct = loss, LossRaw = loss, LossSteady = loss, Cpu = 5, Mem = 40 };
            Func<string, int, bool, Func<FullView, List<string>>, List<string>> on = (kind, sig, used, f) => { var m = new Monitor(); lock (m.L) { m.AdapterKind = kind; m.Adapter = kind; m.WifiSignal = sig; } var fv = new FullView(null, m); try { return f(fv); } finally { fv.Dispose(); } };
            T("leaf pages: a page's word for the connection is the judge's", () =>
            {
                var bad = new List<string>(); Action<string, int, int> eq = (w, got, want) => { if (got != want) bad.Add(w + ": " + got + ", not " + want); };
                eq("one lost probe of 30", FullView.NetLv(snap(new[] { 0, 0, 0, 0, 0 }, 20, 0)), 0); var raw = snap(new[] { 0, 0, 0, 0, 0 }, 20, 0); raw.LossPct = 10; eq("raw loss only", FullView.NetLv(raw), 0);
                int part; eq("a lossy line", FullView.NetLv(snap(new[] { 0, 0, 2, 0, 2 }, 20, 8), out part), 2); eq("its part", part, 2); eq("slow names", FullView.NetLv(snap(new[] { 0, 0, 0, 1, 0 }, 20, 0)), 1);
                var off = snap(new[] { 0, 3, 3, 3, 3 }, double.NaN, double.NaN); eq("nothing known", FullView.NetLv(off), 3); off.Offline = true; eq("offline", FullView.NetLv(off), 2);
                var w1 = snap(new[] { 0, 0, 3, 3, 3 }, double.NaN, double.NaN); w1.Waiting = true; eq("still checking", FullView.NetLv(w1), 3); if (FullView.NotKnownSay(w1) != L.T("Checking your internet...")) bad.Add("words while checking");
                w1.Limited = true; w1.Headline = "The check is off."; eq("the check is off", FullView.NetLv(w1), 3); if (FullView.NotKnownSay(w1) != "The check is off.") bad.Add("words with the check off: " + FullView.NotKnownSay(w1));
                var w2 = snap(new[] { 3, 0, 0, 0, 0 }, 20, 0); w2.Waiting = w2.Limited = true; eq("only the PC isn't read", FullView.NetLv(w2), 0); w2.Path[4] = 2; eq("... and the internet is down", FullView.NetLv(w2), 2);
                eq("a silent router", FullView.SilentLv(snap(new[] { 0, 3, 0, 0, 0 }, 20, 0), 1), 3); eq("a dead router", FullView.SilentLv(snap(new[] { 0, 2, 2, 2, 2 }, 20, 0), 1), 2); eq("offline, no number", FullView.SilentLv(off, 4), 2);
                done("the judge's level on each page; off, waiting and unread said apart", bad);
            });
            T("leaf pages: My Internet and Gamer - mobile data, Wi-Fi signal, loss", () =>
            {
                var bad = new List<string>(); var fine = snap(new[] { 0, 0, 0, 0, 0 }, 20, 0);
                var mob = on("Mobile", -1, false, fv => fv.TestSummary("sumnet", fine)); if (mob.Any(l => l.Contains(L.T("By cable"))) || !mob.Any(l => l.StartsWith("0|" + L.T("Connection") + "|" + L.T("Mobile data"), StringComparison.Ordinal))) bad.Add("mobile: " + string.Join(" / ", mob.Take(5)));
                if (!on("LAN", -1, false, fv => fv.TestSummary("sumnet", fine)).Any(l => l.Contains(L.T("By cable")))) bad.Add("a cable isn't a cable"); if (FullView.LinkWord("LAN") != L.T("Cable") || FullView.LinkWord("") != "" || FullView.LinkWord("Mobile") != L.T("Mobile data")) bad.Add("link words");
                Func<int, string> sig = v => on("Wi-Fi", v, false, fv => fv.TestSummary("sumnet", fine)).First(l => l.Contains("|" + L.T("Your Wi-Fi") + "|")).Substring(0, 1);
                if (sig(50) != "0" || sig(35) != "1" || sig(-1) != "3") bad.Add("Wi-Fi 50, 35, hidden: " + sig(50) + sig(35) + sig(-1));
                Func<double, string> steady = v => on("LAN", -1, false, fv => fv.TestSummary("sumgamer", snap(new[] { 0, 0, v >= 3 ? 2 : 0, 0, 0 }, 20, v))).First(l => l.Contains("|" + L.T("Steady") + "|")).Substring(0, 1);
                if (steady(0) != "0" || steady(1.5) != "1" || steady(6) != "2") bad.Add("steady at 0, 1.5 and 6% lost: " + steady(0) + steady(1.5) + steady(6));
                if (FullView.NoLink("", false, new[] { 0, 0, 0, 0, 0 }) || !FullView.NoLink("", false, new[] { 0, 2, 2, 2, 2 }) || FullView.NoLink("192.0.2.1", false, null)) bad.Add("no router address while the internet answers");
                if (FullView.FilmsKnown(9, false) || !FullView.FilmsKnown(30, false) || !FullView.FilmsKnown(3, true)) bad.Add("what the week's busiest minute proves");
                if (FullView.LineFull(25, 900, 20) || !FullView.LineFull(12, 15, 20) || !FullView.LineFull(25, double.NaN, 20) || FullView.LineFull(double.NaN, 10, 20)) bad.Add("a busy line");
                done("mobile data isn't a cable, 50% Wi-Fi is fair, lost packets aren't steady", bad);
            });
            T("leaf pages: My Security - red only for a red one, a lock not read isn't fine", () =>
            {
                var bad = new List<string>(); Func<int[], string[], string> say = (l, f) => on("LAN", -1, false, fv => new List<string> { fv.TestSecLocks(l, f) })[0]; string fix1 = string.Format(L.T("{0} to fix"), 1), one = L.T("One thing to fix on this PC.");
                Action<string, string, string> eq = (w, got, want) => { if (got != want) bad.Add(w + ": " + got); };
                eq("all fine", say(new int[0], new string[0]), "0" + L.T("Nothing to look at") + "|0" + L.T("Nothing to fix.")); eq("one worth a look", say(new int[0], new[] { "1" }), "1" + fix1 + "|1" + one); eq("one danger", say(new int[0], new[] { "2" }), "2" + fix1 + "|2" + one);
                eq("a lock not read", say(new[] { 3 }, new string[0]), "3" + L.T("Fine so far") + "|3" + L.T("Nothing to fix in the checks that ran."));
                Func<string, Tuple<string, string[]>> it = id => Tuple.Create(id, new[] { "1", "x", "y" }); string net = Security.All.First(c => c.Group != "pc").Id, pc = Security.All.First(c => c.Group == "pc").Id;
                eq("on this PC", FullView.FixHead(2, new List<Tuple<string, string[]>> { it(pc), it("") }), string.Format(CultureInfo.CurrentCulture, L.T("{0} things to fix on this PC."), 2)); eq("one elsewhere", FullView.FixHead(2, new List<Tuple<string, string[]>> { it(pc), it(net) }), string.Format(CultureInfo.CurrentCulture, L.T("{0} things to fix."), 2));
                bool was = Cfg.SecWatch, hist = Cfg.History;
                try
                {
                    Cfg.History = true; Func<List<string>> cards = () => on("LAN", -1, false, fv => { fv.TestSecSeen(); return fv.TestSummary("sumsec", snap(new[] { 0, 0, 0, 0, 0 }, 20, 0)).Where(l => l.Contains("|" + L.T("Camera") + "|") || l.Contains("|" + L.T("Last 24 hours") + "|")).ToList(); });
                    Cfg.SecWatch = false; var a = cards(); if (a.Count != 2 || a.Any(l => !l.StartsWith("3|", StringComparison.Ordinal) || !l.Contains(L.T("Not being watched")))) bad.Add("watching off: " + string.Join(" / ", a));
                    Cfg.SecWatch = true; a = cards(); if (!a.Any(l => l.StartsWith("0|" + L.T("Camera") + "|" + L.T("Not in use"), StringComparison.Ordinal))) bad.Add("watching on: " + string.Join(" / ", a));
                }
                finally { Cfg.SecWatch = was; Cfg.History = hist; }
                done("amber and red apart, the lock nobody could read said, a camera nobody watches isn't \"not in use\"", bad);
            });
            T("leaf pages: who caused the dips - most of them, or nobody", () =>
            {
                var bad = new List<string>(); Func<string, string> line = b => { var s = new WatchKit.Session { Start = DateTime.Now.AddHours(-2), End = DateTime.Now.AddHours(-1) }; foreach (var z in b.Split(',')) s.Dips.Add(new WatchKit.Dip { T = s.Start, Secs = 5, Blame = z }); return FullView.PatternLine(new List<WatchKit.Session> { s }); };
                string home = L.T(" were in your home or PC - Wi-Fi first."), past = L.T(" were past your router - your provider's or the service's busy hours, not your home."), none = L.T("No single cause stands out.");
                foreach (var t in new[] { new[] { "unsure,unsure,unsure", none }, new[] { "wifi,provider", none }, new[] { "wifi,wifi,provider", home }, new[] { "pc,pc,home", L.T(" were in your home or PC.") }, new[] { "provider,far,unsure", past } }) if (!line(t[0]).EndsWith(t[1], StringComparison.Ordinal)) bad.Add(t[0] + " -> " + line(t[0]));
                done("a side is named only when most dips were on it", bad);
            });
            T("leaf pages: pictures follow their rows - path loss, packet size, a pasted hash, the disk", () =>
            {
                var bad = new List<string>(); Func<int, int, bool, PathTools.Hop> hop = (n, lost, end) => new PathTools.Hop { N = n, Ip = lost < 0 ? "" : "192.0.2." + n, Sent = lost < 0 ? 0 : 50, Lost = Math.Max(0, lost), Reached = end };
                Func<int[], string> lvs = l => string.Join(",", FullView.HopLvs(l.Select((v, i) => hop(i + 1, v, i == l.Length - 1)).ToList()));
                foreach (var t in new[] { Tuple.Create(new[] { 0, 20, 0, 0 }, "0,0,0,0"), Tuple.Create(new[] { 0, 50, 0, 0 }, "0,0,0,0"), Tuple.Create(new[] { 0, 10, 10, 11 }, "0,2,2,2"), Tuple.Create(new[] { 0, -1, 0, 3 }, "0,-1,0,1"), Tuple.Create(new[] { 0, 0, 50 }, "0,0,2") }) if (lvs(t.Item1) != t.Item2) bad.Add(string.Join("-", t.Item1) + " -> " + lvs(t.Item1));
                if (FullView.MtuLv(1492, false) != 0 || FullView.MtuLv(1420, false) != 0 || FullView.MtuLv(1300, false) != 0 || FullView.MtuLv(1200, false) != 1 || FullView.MtuLv(1500, true) != 2 || FullView.MtuLv(-1, false) != 3) bad.Add("packet sizes");
                Func<string, int> hash = n => FullView.HashLv(new List<string[]> { new[] { "3", "SHA-256", "AB" }, new[] { "0", n, "" } }); if (hash("Matches") != 0 || hash("DOESN'T MATCH") != 2 || hash("Can't compare") != 1 || hash("SHA-1") != -1) bad.Add("the pasted hash");
                if (FullView.DiskCol(new[] { "0", "Read", "" }) != Theme.Green || FullView.DiskCol(new[] { "2", "Read", "" }) != Theme.Red || FullView.DiskCol(new[] { "3", "Read", "" }) != Theme.Blue || FullView.DiskCol(null) != Theme.Blue) bad.Add("the disk's colours");
                done("a router that ignores pings isn't red, 1492 is an ordinary line, SHA-1 can match", bad);
            });
            T("leaf pages: the line under a result names what failed", () =>
            {
                var bad = new List<string>(); string v; Func<string, string[][], string> key = (t, r) => FullView.VerdictKey(t, r.ToList(), new[] { "x" }, out v) ?? "-";
                Func<int, string, string, string[]> r0 = (lv, n, val) => new[] { lv.ToString(CultureInfo.InvariantCulture), n, val, "" }; var down = r0(0, "Download", "300 Mbps");
                Action<string, string, string> eq = (w, got, want) => { if (got != want) bad.Add(w + ": " + got); };
                eq("upload not measured", key("speedtest", new[] { down, r0(1, "Upload", "-"), r0(0, "Stays quick when full", "A") }), "-"); eq("fine", key("speedtest", new[] { down, r0(0, "Stays quick when full", "A") }), "speed.great");
                var full = new List<string[]> { down, r0(3, "Ping when idle", "10 ms"), r0(3, "Ping while downloading", "210 ms"), r0(2, "Stays quick when full", "D") }; string k = FullView.VerdictKey("speedtest", full, new string[0], out v); if (k != "speed.bloat" || v != "200 ms") bad.Add("bloat: " + k + " " + v);
                eq("no server", key("bloat", new[] { r0(2, "Server", "couldn't find it") }), "-"); eq("no grade", key("bloat", new[] { r0(2, "Bufferbloat grade", "inconclusive - most pings were lost") }), "-"); eq("a grade", key("bloat", new[] { r0(2, "Bufferbloat grade", "F \u00b7 latency rises up to 300 ms when the line is full") }), "speed.bloat");
                eq("no such name", key("dig", new[] { r0(2, "A", "no such name") }), "-"); eq("a slow resolver", key("dnsrace", new[] { r0(1, "Winner", "Other - 5 ms") }), "dns.slow"); eq("one racer silent", key("dnsrace", new[] { r0(0, "Winner", "Yours"), r0(1, "Other", "no answer") }), "-");
                eq("no VPN", key("vpn", new[] { r0(0, "VPN or company proxy", "none") }), "-"); eq("a slow router", key("vpn", new[] { r0(1, "Your router", "30 ms"), r0(0, "What it means", "The tunnel itself is quick (5 ms)") }), "-"); eq("a slow VPN", key("vpn", new[] { r0(1, "What it means", "The tunnel adds about 25 ms - noticeable") }), "vpn.slow");
                eq("lag from the provider", key("lag", new[] { r0(1, "Verdict", "Your provider") }), "-"); eq("lag from the Wi-Fi", key("lag", new[] { r0(1, "Verdict", "Your Wi-Fi - the lag starts before the router") }), "game.lag"); eq("a busy background", key("prematch", new[] { r0(1, "Ready to play?", "1 thing") }), "-");
                done("slow, blamed or great only when the row that says so did", bad);
            });
            T("leaf pages: memory is red only by the judge; where a packet's time goes", () =>
            {
                var bad = new List<string>(); Func<bool, string> mem = red => { var l = FullView.CapMem(new List<PcFit.Find> { new PcFit.Find { Id = "mem", Lv = 2 }, new PcFit.Find { Id = "battery", Lv = 2 } }, red); return string.Join(",", l.Select(f => f.Id + f.Lv)); };
                if (mem(false) != "battery2,mem1" || mem(true) != "mem2,battery2") bad.Add("memory: " + mem(false) + " / " + mem(true));
                Action<string, string, string> has = (w, got, want) => { if (!got.Contains(want)) bad.Add(w + ": " + got); };
                has("far", FullView.JSay(false, 2, 2, 8, 90, 3, false), "distance - that's physics"); has("the provider", FullView.JSay(false, 2, 2, 40, 5, 3, false), "your provider's"); has("the router", FullView.JSay(false, 2, 60, 5, 5, 3, false), "between this PC and your router");
                has("at home", FullView.JSay(true, 2, 0, 0, 3, 1, true), "your own network"); has("not measured", FullView.JSay(false, 2, 0, 0, 90, 3, true), "isn't known"); has("queues", FullView.JSay(false, 2, 1, 1, 1, 40, false), "waiting"); has("jitter", FullView.JSay(false, 30, 1, 1, 90, 3, false), "jitter");
                done("91% that nobody feels is worth a look; the biggest part is named", bad);
            });
        }
    }
}
