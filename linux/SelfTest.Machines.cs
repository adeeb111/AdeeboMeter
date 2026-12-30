// AdeeboMeter for Linux - the self-test of My Machines: the collector and a machine on one made-up home network (this machine's own loopback).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        // the same numbers stand in the Windows app's self-test: both sides must work the key out alike
        const string A32 = "00112233445566778899aabbccddeeff", B32 = "ffeeddccbbaa99887766554433221100";
        static void MachineTests()
        {
            T("my machines: a code as people type it, a proof only the key can make, a line nobody can read or change", () =>
            {
                string c = FarLine.NewCode(); Is(c.Length == 14 && FarLine.CleanCode(c.ToLowerInvariant().Replace('0', 'o').Replace('1', 'l').Replace("-", " ")) == FarLine.CleanCode(c), true, c); Is(FarLine.CleanCode("ABCD-EFGH-234"), "", "too short"); byte[] key = FarLine.CodeKey("K7QF-2M8P-9DXR"); Console.WriteLine("      code key " + FarLine.Hex(key).Substring(0, 16));
                Is(FarLine.Proof(key, "machine", A32, B32) == FarLine.Proof(key, "home", A32, B32), false, "the two sides' proofs differ"); string s = FarLine.Seal(key, "in", A32, B32, "héllo"); Is(FarLine.Open(key, "in", A32, B32, s), "héllo", "back"); Is(FarLine.Open(key, "out", A32, B32, s), null, "sent back to who said it"); Is(FarLine.Open(key, "in", B32, A32, s), null, "played again in another talk"); var b = Convert.FromBase64String(s); foreach (int i in new[] { 0, 17, b.Length - 1 }) { b[i] ^= 1; Is(FarLine.Open(key, "in", A32, B32, Convert.ToBase64String(b)), null, "changed at " + i); b[i] ^= 1; } Is(FarLine.Open(FarLine.CodeKey("K7QF-2M8P-9DXS"), "in", A32, B32, s), null, "another key"); Is(FarLine.Open(key, "in", A32, B32, "??"), null, "no such line");
            });
            T("my machines: only the home network is home, and once a day never slides", () =>
            {
                var own = HomeNet.Own; try { HomeNet.Own = () => new List<IPAddress[]> { new[] { IPAddress.Parse("192.168.1.40"), IPAddress.Parse("255.255.255.0") } }; Func<string, bool> here = a => HomeNet.Here(IPAddress.Parse(a)); Is(here("192.168.1.7") && here("::ffff:192.168.1.7"), true, "neighbour"); Is(here("192.168.2.7") || here("10.0.0.1") || here("8.8.8.8") || here("127.0.0.1") || here("::1"), false, "outside"); Is(HomeNet.Shouts()[0], "192.168.1.255", "all of them"); HomeNet.Own = () => new List<IPAddress[]> { new[] { IPAddress.Parse("8.8.8.1"), IPAddress.Parse("255.255.255.0") } }; Is(here("8.8.8.8"), false, "a public block is nobody's home"); } finally { HomeNet.Own = own; }
                var t = new DateTime(2026, 12, 30, 9, 0, 0, DateTimeKind.Utc); Is(Mate.Due(DateTime.MinValue, 24, t), true, "never sent"); Is(Mate.Due(t.AddHours(-23), 24, t), false, "23 h"); Is(Mate.Due(t.AddMinutes(-1431), 24, t), true, "a little early"); Is(Mate.Due(t.AddMinutes(-40), 1, t), false, "40 min"); Is(Mate.Due(t.AddDays(3), 24, t), true, "a clock that was wrong");
            });
            T("my machines: what another machine says is cut to size, and unknown things in it are dropped", () =>
            {
                var r = Report1.Clean(Json.Parse("{\"name\":\"a\\u001b[31mb\\u202ec\",\"lv\":7,\"head\":5,\"extra\":{\"x\":1},\"bars\":[{\"n\":\"Heat\",\"p\":900,\"s\":\"x\",\"l\":1},3],\"days\":[{\"d\":\"../../x\",\"l\":0},{\"d\":\"2026-12-30\",\"l\":2}],\"more\":[{\"n\":\"g\",\"r\":[[\"a\"],[\"a\",\"b\",9],5]}]}") as Dictionary<string, object>);
                Is(Report1.S(r, "name") + "|" + Report1.N(r, "lv") + "|" + Report1.S(r, "head") + "|" + r.ContainsKey("extra"), "a[31mbc|3||False", "words"); Is(Report1.L(r, "bars").Count + " " + Report1.N(Report1.L(r, "bars")[0], "p") + " " + Report1.N(Report1.L(r, "bars")[1], "p"), "2 100 NaN", "bars"); Is(string.Join(",", Report1.L(r, "days").Select(d => Report1.S(d, "d"))), "2026-12-30", "days"); Is(Json.Write(Report1.L(Report1.L(r, "more")[0], "r")), "[[\"a\",\"b\",3]]", "rows");
            });
            T("my machines, end to end: off is closed, a code works once, strangers get nothing, a report arrives and is kept, one that's let go is gone", () =>
            {
                Fresh(); Data("mates"); var own = HomeNet.Own; int port = Mate.PortNow; var mine = Hub.Mine; var up0 = Clocks.Up; try
                {
                    var l0 = new TcpListener(IPAddress.Loopback, 0); l0.Start(); Mate.PortNow = ((IPEndPoint)l0.LocalEndpoint).Port; l0.Stop(); HomeNet.Loop = true; HomeNet.Own = () => new List<IPAddress[]> { new[] { IPAddress.Loopback, IPAddress.Parse("255.0.0.0") } }; Hub.ResetForTest(); Mate.ResetForTest(); Hub.Mine = () => Report1.Map("name", "pi", "lv", 0.0, "head", "Everything is fine."); Action<int> wait = ms => Thread.Sleep(ms);
                    Func<bool> open = () => { try { using (var s = new TcpClient()) { s.Connect(IPAddress.Loopback, Mate.PortNow); return true; } } catch (SocketException) { return false; } }; Hub.Start(); wait(200); Is(open(), false, "off: nobody listens"); Is(Report1.S(Hub.Do(Report1.Map("do", "add")), "problem"), "Switch My Machines on first.", "add"); var d = Hub.Do(Report1.Map("do", "on")); Is(Report1.Get(d, "on"), true, "on"); for (int i = 0; i < 30 && !open(); i++) wait(100); Is(open(), true, "on: it waits");
                    Func<string, int, Dictionary<string, object>> rep = (n, lv) => Report1.Map("name", n, "system", "Test", "lv", (double)lv, "head", "Drive C: is getting full", "days", Report1.Week(DateTime.Today, x => x == DateTime.Today ? lv : 0), "more", new List<object> { Report1.Group("Heat, power and speed", new List<object> { Report1.Row("Heat", "52 °C") }) }); string code = Report1.S(Hub.Do(Report1.Map("do", "add")), "code");
                    Is(Mate.Join("AAAA-BBBB-CCCC", "127.0.0.1", rep("lap", 1)), "That code isn't right, or its five minutes are over. Make a new one.", "wrong code"); Is(Mate.Joined, false, "not in"); Is(Mate.Join(code, "", rep("lap", 1)), "", "found by itself, and paired"); Is(Mate.Joined, true, "in"); string had = File.ReadAllText(Path.Combine(Cfg.DataDir, "machine.txt")); byte[] key = FarLine.UnHex(Store.Read("machines.txt").First(r => r[0] == "machine")[5]);
                    string why; Is(Mate.Talk(IPAddress.Loopback, FarLine.CodeKey(code), Report1.Map("op", "view"), out why) == null && why == Mate.Gone, true, "the code is used up: " + why); Is(Mate.Send(() => rep("lap", 1)), true, "sent"); Is(Mate.Sent > DateTime.MinValue && !Mate.Due(Mate.Sent, 24, DateTime.UtcNow), true, "not again today"); var v = Hub.View(); var m = Report1.L(v, "machines"); Is(m.Count + " " + Report1.S(m[1], "name") + " " + Report1.N(m[1], "lv") + " " + Report1.Get(m[1], "late"), "2 lap 1 False", "the list"); Is(Report1.L(m[1], "days").Count, 7, "days");
                    Is(Mate.View(), true, "asked"); DateTime at; Is(Report1.L(Mate.Last(out at), "machines").Count, 2, "seen there"); // a stranger with a made-up key, one that says nothing, one that says nonsense
                    Is(Mate.Talk(IPAddress.Loopback, FarLine.Random(32), Report1.Map("op", "view"), out why), null, "a made-up key"); foreach (var say in new[] { "GET / HTTP/1.1\r\n\r\n", FarLine.Hello + "zz\n", new string('x', 5000), "\n" }) using (var s = new TcpClient()) { s.Connect(IPAddress.Loopback, Mate.PortNow); s.ReceiveTimeout = 3000; var o = s.GetStream(); o.Write(Encoding.ASCII.GetBytes(say)); int got; try { got = o.Read(new byte[100]); } catch (IOException) { got = 0; } Is(got, 0, "a word to a stranger who says " + say.Substring(0, Math.Min(5, say.Length))); }
                    Is(Mate.Talk(IPAddress.Loopback, key, Report1.Map("op", "restart"), out why) == null && why == "That can't be asked here.", true, "nothing can be done to a machine: " + why); Is(Mate.SetEvery(6), true, "every six hours"); Is(Report1.N(Hub.View(), "every") + " " + Mate.Every, "6 6", "both know"); Is(Mate.SetEvery(5), false, "no such choice");
                    // the engine starts again: the list, the report and the key are still there. A key somebody else holds isn't in the answer
                    Hub.ResetForTest(); Mate.ResetForTest(); Hub.Start(); for (int i = 0; i < 30 && !open(); i++) wait(100); Is(Mate.Joined && Report1.S(Report1.L(Hub.View(), "machines")[1], "head") == "Drive C: is getting full", true, "kept over a restart"); Is(Json.Write(Hub.View()).Contains(FarLine.Hex(key)), false, "no key in what the page gets"); Is(Mate.Send(() => rep("lap2", 0)), true, "sent again"); m = Report1.L(Hub.View(), "machines"); Is(Report1.S(m[1], "name") + " " + Report1.N(Report1.L(m[1], "days").Last(), "l"), "lap2 1", "another name; today stays as bad as it was");
                    // a code that's too old, and one more machine that goes
                    code = Report1.S(Hub.Do(Report1.Map("do", "add")), "code"); double t0 = Clocks.Up(); Clocks.Up = () => t0 + 301; Is(Mate.Talk(IPAddress.Loopback, FarLine.CodeKey(code), Report1.Map("op", "join", "name", "x"), out why) == null && why == Mate.Gone, true, "after five minutes"); Clocks.Up = up0; Is(Mate.Remove(Mate.Id), true, "let go"); Is(Mate.Joined || File.Exists(Path.Combine(Cfg.DataDir, "machine.txt")), false, "nothing of it here"); Is(Report1.L(Hub.View(), "machines").Count + " " + Directory.GetFiles(Cfg.DataDir, "machine-*.txt").Length, "1 0", "nothing of it there"); Is(had.Contains("\t"), true, "it was kept"); Hub.Do(Report1.Map("do", "off")); wait(300); Is(open(), false, "off again: closed");
                }
                finally { Hub.ResetForTest(); Mate.ResetForTest(); HomeNet.Own = own; HomeNet.Loop = false; Mate.PortNow = port; Hub.Mine = mine; Clocks.Up = up0; }
            });
            T("my machines: what this machine says of itself holds only what it measured", () =>
            {
                Fresh(); Data("matesay"); var r = Report1.Clean(Mcp.MyReport(new Engine())); Is(Report1.S(r, "name") != "" && Report1.L(r, "days").Count == 7, true, Json.Write(r)); Is(Report1.L(r, "more").Any(g => Report1.L(g, "r").Any(x => (string)((List<object>)x)[1] == "")), false, "an empty line"); Is(Report1.L(r, "bars").Any(b => Report1.S(b, "n") == "Heat"), false, "no heat where none is read");
            });
        }
    }
}
