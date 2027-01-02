// AdeeboMeter for Linux - the self-test of the tools: what may be asked, what the Wi-Fi list says, the speed test against a server of its own
// on this device, and a real test in a program of its own. Nothing leaves the device.
using System;
using System.Collections.Generic;
using System.Globalization;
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
        static byte[] At(int type, byte[] v) { var r = new byte[(4 + v.Length + 3) & ~3]; BitConverter.GetBytes((ushort)(4 + v.Length)).CopyTo(r, 0); BitConverter.GetBytes((ushort)type).CopyTo(r, 2); v.CopyTo(r, 4); return r; }
        static Wifi.Seen Bss(string ssid, int mhz, int dbm, bool joined, bool key, byte[] more)
        {
            var name = Encoding.UTF8.GetBytes(ssid); var ie = new byte[] { 0, (byte)name.Length }.Concat(name).Concat(more).ToArray(); var b = At(1, new byte[] { 2, 0, 0, 0, 0, (byte)mhz }).Concat(At(2, BitConverter.GetBytes(mhz))).Concat(At(5, BitConverter.GetBytes((ushort)(key ? 0x11 : 1)))).Concat(At(6, ie)).Concat(At(7, BitConverter.GetBytes(dbm * 100))).Concat(At(10, BitConverter.GetBytes(300))); if (joined) b = b.Concat(At(9, BitConverter.GetBytes(1)));
            return Wifi.One(new Dictionary<int, byte[]> { { 47, b.ToArray() } });
        }
        static byte[] Rsn(params byte[] akm) { var e = new List<byte> { 1, 0, 0, 15, 0xAC, 4, 1, 0, 0, 15, 0xAC, 4, (byte)akm.Length, 0 }; foreach (var a in akm) e.AddRange(new byte[] { 0, 15, 0xAC, a }); return new byte[] { 48, (byte)e.Count }.Concat(e).ToArray(); }
        static Dictionary<string, object> Tool(string name, params object[] a) { var d = new Dictionary<string, object>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1]; var r = Mcp.Answer(null, name, d); return r.Item1 ? (Dictionary<string, object>)Json.Parse(r.Item2) : new Dictionary<string, object> { { "no", r.Item2 } }; }
        static void ToolTests()
        {
            T("tools: the ones an assistant sees are there, and a caller waits long enough for each", () => { Is(string.Join(",", Mcp.Measures.Where(m => NetTools.Find(m) == null || !Mcp.Tools.Any(t => t[0] == m))), "", "unknown"); Is(NetTools.All.Max(t => t.Limit) + 5 < 60, true, "limit"); Is(Mcp.Wait("{\"params\":{\"name\":\"trace\"}}", 5), 60000, "trace"); Is(Mcp.Wait("{\"params\":{\"name\":\"status\"}}", 5), 5, "status"); Is(Mcp.Wait("nonsense", 5), 5, "nonsense"); });
            T("tools: only a name or an address goes in - no option, path, password or second word", () =>
            {
                string bad; foreach (var s in new[] { "example.com", "192.168.1.1", "fe80::1%eth0", "m\u00FCnchen.de", " a.b " }) Is(Mcp.Target(s, out bad) + bad, s.Trim(), s); foreach (var s in new[] { "", "--conf", "-x", "a b", "a;b", "a/b", "$(x)", "a\nb", new string('a', 254) }) { Mcp.Target(s, out bad); Is(bad != "", true, "let in: " + s); }
                Is(Mcp.Site("example.com/reset?now=1#x", out bad), "https://example.com/", "path"); Is(Mcp.Site("http://a.b:8080/x", out bad), "http://a.b:8080/", "port"); foreach (var s in new[] { "", "file:///etc/passwd", "http://me:secret@a.b/", "ftp://a.b" }) { Mcp.Site(s, out bad); Is(bad != "", true, "let in: " + s); }
                Is(string.Join(",", NetTools.Ports("22, 80,443 80")), "22,80,443", "ports"); foreach (var s in new[] { "", "0", "65536", "a", "1,2,3,4,5,6,7,8,9,10,11" }) Is(NetTools.Ports(s) == null, true, "let in: " + s);
            });
            T("tools: wrong inputs are said, and tools=no turns them off", () => { Is(Tool("ping").ContainsKey("no"), true, "no host"); Is(Tool("port", "host", "a.b").ContainsKey("no"), true, "no port"); Is(Tool("ping", "host", 5.0).ContainsKey("no"), true, "a number"); Is(Tool("ping", "x", "y").ContainsKey("no"), true, "unknown input"); Cfg.Tools = false; try { Is(((string)Tool("ping", "host", "127.0.0.1")["no"]).Contains("off in the settings"), true, "off"); Is(Mcp.Answer(null, "__allowed", null).Item2, "status,outages,away_summary,events_since,health,device,vitals,trend,moment,programs,sensors,around", "listed"); } finally { Cfg.Tools = true; } });
            T("tools: a real ping in a program of its own, and only one at a time", () =>
            {
                Dictionary<string, object> first = null; var th = new Thread(() => first = Tool("ping", "host", "127.0.0.1")); th.Start(); Thread.Sleep(1500); var second = Tool("addresses"); Is(second.ContainsKey("no") && ((string)second["no"]).StartsWith("Another test is running (ping"), true, "second"); Is(th.Join(40000), true, "ended"); Is(first.ContainsKey("no") ? first["no"] : first["finished"], true, "finished"); Is(first["sent"], 10, "sent"); Is(first["tool"], "ping", "tool");
                var s = Tool("port", "host", "127.0.0.1", "ports", "1"); Is(((List<object>)s["open"]).Count, 0, "port 1"); Is(s["level"], 1, "closed");
            });
            T("Wi-Fi around: name, signal, channel and lock from the kernel's own message; damaged ones are left out", () =>
            {
                var l = new[] { Bss("Home", 5180, -55, true, true, Rsn(2, 8)), Bss("Home", 5200, -70, false, true, Rsn(2)), Bss("Caf\u00E9\n", 2437, -60, false, false, new byte[0]), Bss("", 6115, -80, false, true, Rsn(8)), Bss("Old", 2484, -90, false, true, new byte[] { 221, 4, 0, 0x50, 0xF2, 1 }), Bss("Work", 2412, -65, false, true, Rsn(1)), Bss("Older", 2472, -65, false, true, new byte[] { 48, 200, 1 }) }.ToList();
                Is(string.Join(";", l.Select(x => x.Ssid + "," + Wifi.Band(x.Mhz) + "," + Wifi.Channel(x.Mhz) + "," + x.Lock)), "Home,5,36,WPA2 and WPA3;Home,5,40,WPA2;Caf\u00E9,2.4,6,open;,6,33,WPA3;Old,2.4,14,WPA, old;Work,2.4,1,company sign-in;Older,2.4,13,WEP, unsafe", "list"); Is(Wifi.One(new Dictionary<int, byte[]> { { 47, new byte[] { 9, 0, 1 } } }) == null, true, "damaged");
                var s = new Sheet(); for (int i = 0; i < 4; i++) l.Add(Bss("N" + i, 5180, -60, false, true, Rsn(2))); NetTools.Show(l, true, s); Is(s.Short, "10 Wi-Fi networks around. Yours is at 90%, and its channel is crowded.", "short"); Is(s.Rows[0].Item2 + s.Rows[0].Item3, "Home90%   5 GHz, channel 36   WPA2 and WPA3   2 access points   yours", "mine"); Is(s.Rows.Any(r => r.Item2 == "(hidden)"), true, "hidden");
            });
            T("Wi-Fi of its own: how wide the channel is, what it sends at, and which Wi-Fi that is", () =>
            {
                var r = new Wifi.Now(); Wifi.About(new Dictionary<int, byte[]> { { 159, BitConverter.GetBytes(3) }, { 38, BitConverter.GetBytes(5220) } }, r); Wifi.Station(new Dictionary<int, byte[]> { { 21, At(13, new byte[] { 206 }).Concat(At(14, At(5, BitConverter.GetBytes(8600)))).Concat(At(8, At(5, BitConverter.GetBytes(12010)).Concat(At(13, new byte[] { 11 })).ToArray())).ToArray() } }, r);
                Is(r.Width + "|" + r.Mbps.ToString("0", CultureInfo.InvariantCulture) + "|" + r.TxMbps.ToString("0", CultureInfo.InvariantCulture) + "|" + r.Gen + "|" + r.Dbm, "80|860|1201|6|-50", "read");
            });
            T("journey: the way out of the table, the router's MAC, and a whole one to a small server; what isn't seen is named", () =>
            {
                string h = "Iface\tDestination\tGateway\tFlags\tRefCnt\tUse\tMetric\tMask\tMTU\tWindow\tIRTT\n", table = h + "eth0\t00000000\t0100000A\t0003\t0\t0\t100\t00000000\t0\t0\t0\nwlan0\t00000000\t0101A8C0\t0003\t0\t0\t600\t00000000\t0\t0\t0\neth0\t0000000A\t00000000\t0001\t0\t0\t100\t00FFFFFF\t0\t0\t0\neth0\t00000B0A\tFE00000A\t0003\t0\t0\t0\t0000FFFF\t0\t0\t0\nwlan0\t00000C0A\t00000000\t0200\t0\t0\t0\t0000FFFF\t0\t0\t0\nbroken";
                Func<uint, string> way = a => { var w = NetTools.Way(table, a); return w == null ? "none" : w.Item1 + "," + w.Item2 + "," + w.Item3; }; Is(way(0x01010101), "eth0,10.0.0.1,0", "far"); Is(way(0x0A000007), "eth0,,24", "near"); Is(way(0x0A0B0101), "eth0,10.0.0.254,16", "its own route"); Is(NetTools.Way(h, 1) == null, true, "no route");
                string arp = "IP address       HW type     Flags       HW address            Mask     Device\n10.0.0.1         0x1         0x2         02:00:00:00:00:02     *        eth0\n10.0.0.9         0x1         0x0         00:00:00:00:00:00     *        eth0\n"; Is(NetTools.MacOf(arp, "10.0.0.1") + "|" + NetTools.MacOf(arp, "10.0.0.9") + "|" + NetTools.MacOf(arp, "10.0.0.2"), "02:00:00:00:00:02||", "MAC");
                var l = new TcpListener(IPAddress.Parse("127.0.0.2"), 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; new Thread(() => { try { using (var c = l.AcceptTcpClient()) { var s = c.GetStream(); s.Read(new byte[1024], 0, 1024); var o = Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nSet-Cookie: secret=1\r\n\r\n"); s.Write(o, 0, o.Length); } } catch (SocketException) { } catch (IOException) { } }) { IsBackground = true }.Start();
                try
                {
                    Func<string, Sheet> go = q => { var s = new Sheet(); NetTools.Do(NetTools.Find("journey"), new[] { q }, s, CancellationToken.None); return s; }; var t = go("http://127.0.0.2:" + port + "/"); string all = string.Join("; ", t.Rows.Select(r => r.Item2 + " " + r.Item3)); Is(all.Contains("Connect from port") && all.Contains("First answer 204 No Content") && all.Contains("NAT") && !all.Contains("secret") && !all.Contains("Certificate"), true, all); Is(((List<object>)t.Numbers["not_seen"]).Count, 3, "not seen");
                    l.Stop(); Is(go("http://127.0.0.2:" + port + "/").Short.Contains("doesn't let it in"), true, "refused"); Is(go("http://127.0.0.1/").Short.Contains("never leaves it"), true, "itself"); Is(go("http://me:x@a.b/").Rows[0].Item1, 1, "a password in the address");
                }
                finally { l.Stop(); }
            });
            T("status says whether it starts with the system", () =>
            {
                string d = Path.Combine(Path.GetTempPath(), "ab-wants-" + Environment.ProcessId); try { Is(Place.StartsItself(d) == null, true, "no systemd"); Directory.CreateDirectory(d + "/etc/systemd/system/multi-user.target.wants"); Is(Place.StartsItself(d), false, "off"); File.CreateSymbolicLink(d + "/etc/systemd/system/multi-user.target.wants/adeebometer.service", "/etc/systemd/system/adeebometer.service"); Is(Place.StartsItself(d), true, "on, also when the link's end isn't there"); } finally { if (Directory.Exists(d)) Directory.Delete(d, true); }
            });
            T("the desktop's two questions: listed after the engine's, answered by its tools, off with tools=no", () =>
            {
                string asked = ""; Func<string, string, Tuple<bool, string>> run = (t, a) => { asked = t + a; return Tuple.Create(t != "all_checks", "{\"x\":1}"); }; Func<string, string> engine = q => Mcp.Handle(q, (t, a) => t == "__allowed" ? Mcp.Answer(null, t, a) : Tuple.Create(true, "{}")), ask = q => Mcp.AtDesk(q, null, engine, run);
                Func<string, string> names = q => string.Join(",", ((List<object>)((Dictionary<string, object>)((Dictionary<string, object>)Json.ParseWhole(q))["result"])["tools"]).Cast<Dictionary<string, object>>().Select(x => (string)x["name"])); string list = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}";
                Func<string, string, string> call = (n, a) => "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"tools/call\",\"params\":{\"name\":\"" + n + "\",\"arguments\":" + a + "}}"; string r = ask(call("packet_journey", "{\"target\":\"example.com\",\"step\":\"L2\"}"));
                Is(r.Contains("\"id\":7") && r.Contains("\"isError\":false") && asked.StartsWith("packet_journey{") && asked.Contains("\"step\":\"L2\""), true, r + asked); Is(ask(call("all_checks", "{}")).Contains("\"isError\":true"), true, "a refusal"); asked = ""; Is(ask(call("packet_journey", "{\"site\":\"a\"}")).Contains("isn't an input of packet_journey") && asked == "", true, "an unknown input"); Is(ask(call("status", "{}")) == null && ask("nonsense") == null, true, "the rest goes to the engine");
                string n = names(ask(list)); Is(n.StartsWith("status,") && n.EndsWith(",packet_journey,all_checks"), true, n); Cfg.Tools = false; try { n = names(ask(list)); Is(n.Contains("packet_journey"), false, n); Is(ask(call("packet_journey", "{\"target\":\"a.b\"}")).Contains("off in the settings") && asked == "", true, "off"); } finally { Cfg.Tools = true; }
            });
            T("subnets", () => { Func<string, string> net = q => { var s = new Sheet(); NetTools.Subnet(new[] { q }, s, CancellationToken.None); return string.Join(";", s.Rows.Select(r => r.Item2 + "=" + r.Item3)); }; Is(net("192.168.1.10/24").Contains("Network=192.168.1.0/24") && net("10.1.2.3/20").Contains("First to last=10.1.0.1 to 10.1.15.254") && net("10.1.2.3 255.255.240.0").Contains("Network=10.1.0.0/20") && net("1.2.3.4/31").Contains("Addresses to use=2") && net("0.0.0.0/0").Contains("4,294,967,294"), true, "good ones"); foreach (var q in new[] { "", "1.2.3", "1.2.3.4/33", "1.2.3.4/255.0.255.0", "abc/8", "1.2.3.4/8/9" }) Is(net(q).StartsWith("Address / mask="), true, q); });
            T("speed test: the first seconds are left out, and the delay gets Windows' grade", () => { var m = Enumerable.Range(0, 81).Select(i => Tuple.Create(i / 10.0, (long)(i < 20 ? i * 10000 : 200000 + (i - 20) * 1250000))).ToList(); Is(Math.Round(Speed.Rate(m, 2)), 100, "rate"); Is(double.IsNaN(Speed.Rate(new List<Tuple<double, long>> { Tuple.Create(0.0, 0L), Tuple.Create(8.0, 0L) }, 2)), true, "nothing"); Is(Speed.Grade(10, 14) + Speed.Grade(10, 39) + Speed.Grade(10, 69) + Speed.Grade(10, 200) + Speed.Grade(10, 409) + Speed.Grade(10, 900) + Speed.Grade(double.NaN, 5), "A+ABCDF", "grade"); });
            T("speed test: both ways against a server held to 40 Mbit/s", () =>
            {
                string site = Speed.Site; double sec = Speed.Seconds, warm = Speed.Warm; var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); bool stop = false; long tokens = 0; var pace = new Thread(() => { while (!stop) { Thread.Sleep(10); Interlocked.Exchange(ref tokens, Math.Min(200000, Interlocked.Read(ref tokens) + 50000)); } }) { IsBackground = true }; pace.Start(); Func<bool> take = () => { while (Interlocked.Read(ref tokens) < 16384) { if (stop) return false; Thread.Sleep(1); } Interlocked.Add(ref tokens, -16384); return true; };
                new Thread(() => { while (true) { TcpClient c; try { c = l.AcceptTcpClient(); } catch (SocketException) { return; } new Thread(() => { try { using (c) { c.ReceiveBufferSize = 65536; var s = c.GetStream(); while (true) { var h = new StringBuilder(); int b; while (!h.ToString().EndsWith("\r\n\r\n")) { if ((b = s.ReadByte()) < 0) return; h.Append((char)b); } string t = h.ToString(); var buf = new byte[16384]; if (t.StartsWith("GET")) { var o = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 25000000\r\n\r\n"); s.Write(o, 0, o.Length); for (int n = 0; n < 25000000; n += 16384) { if (!take()) return; s.Write(buf, 0, Math.Min(16384, 25000000 - n)); } } else { for (long n = 0; n < 10000000;) { if (!take()) return; int g = s.Read(buf, 0, buf.Length); if (g <= 0) return; n += g; } var o = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n"); s.Write(o, 0, o.Length); } } } } catch (IOException) { } catch (SocketException) { } }) { IsBackground = true }.Start(); } }) { IsBackground = true }.Start();
                try { Speed.Site = "http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port; Speed.Seconds = 4; Speed.Warm = 1.5; var s = new Sheet(); NetTools.Do(NetTools.Find("speed_test"), new string[0], s, CancellationToken.None); string all = string.Join("; ", s.Rows.Select(r => r.Item2 + " " + r.Item3)); Func<string, double> v = k => s.Numbers.ContainsKey(k) && s.Numbers[k] is double ? (double)s.Numbers[k] : -1; Is(v("download_mbps") > 15 && v("download_mbps") < 60, true, all); Is(v("upload_mbps") > 8 && v("upload_mbps") < 60, true, all); }
                finally { stop = true; l.Stop(); Speed.Site = site; Speed.Seconds = sec; Speed.Warm = warm; }
            });
        }
    }
}
