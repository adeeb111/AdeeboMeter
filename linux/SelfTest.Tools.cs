// AdeeboMeter for Linux - the self-test of the tools: what may be asked, what the Wi-Fi list says, the speed test against a server of its own
// on this device, and a real test in a program of its own. Nothing leaves the device.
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
            T("tools: wrong inputs are said, and tools=no turns them off", () => { Is(Tool("ping").ContainsKey("no"), true, "no host"); Is(Tool("port", "host", "a.b").ContainsKey("no"), true, "no port"); Is(Tool("ping", "host", 5.0).ContainsKey("no"), true, "a number"); Is(Tool("ping", "x", "y").ContainsKey("no"), true, "unknown input"); Cfg.Tools = false; try { Is(((string)Tool("ping", "host", "127.0.0.1")["no"]).Contains("off in the settings"), true, "off"); Is(Mcp.Answer(null, "__allowed", null).Item2, "status,outages,events_since,health,device,vitals,trend,moment,programs,sensors,around", "listed"); } finally { Cfg.Tools = true; } });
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
