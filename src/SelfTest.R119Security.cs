// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Text;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // The 1.1.9 security review: what an assistant's check may reach, and what a flow that starts by itself may run.
    static partial class SelfTest
    {
        static partial void R119SecurityTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("security: an assistant's check can't reach the home network by another spelling", () =>
            {
                var bad = new List<string>(); bool homeWas = Cfg.McpHome; int lvWas = Cfg.McpLevel; string askWas = Cfg.McpAsk; var resWas = Mcp.Resolve; var runWas = Mcp.CheckRun; var okWas = Mcp.CheckAllowed;
                try
                {
                    Cfg.McpHome = false;
                    Mcp.Resolve = h => h == "nas" || h == "nas.example.com" ? new[] { IPAddress.Parse("192.168.1.20") } : h.EndsWith("example.com", StringComparison.Ordinal) ? new[] { IPAddress.Parse("93.184.216.34") } : new IPAddress[0];
                    /* a path, a port and a path, one slash, another scheme, an @ after the path */
                    foreach (var t in new[] { "nas.local/admin", "localhost/x", "127.0.0.1:8080/x", "nas.example.com:8080/x", "https:/192.168.1.1", "https:/nas.local/x", "ssh://nas.local", "nas/", "192.168.1.1/@8.8.8.8", "nas.local\\x" })
                        if (Mcp.HomeBlockedInput("http", t) == null) bad.Add("not blocked: " + t);
                    foreach (var n in new[] { 2130706433.0, 3232235777.0, 10.1 }) if (Mcp.HomeBlockedInput("http", n) == null) bad.Add("a number not blocked: " + n);
                    foreach (var t in new[] { "example.com, 192.168.1.1:80", "example.com nas.example.com", "example.com;[::1]:80", "example.com\n10.0.0.5" })
                        foreach (var id in new[] { "board", "certcal", "dnsrace" }) if (Mcp.HomeBlockedInput(id, t) == null) bad.Add(id + " list not blocked: " + t);
                    if (Mcp.HomeBlockedInput("http", "@gw") == null) bad.Add("@gw opened by http");
                    /* what must keep working */
                    if (Mcp.HomeBlockedInput("ping", "@gw") != null) bad.Add("ping's own default blocked");
                    foreach (var t in new[] { "www.example.com/a/b?x=1", "www.example.com:8443/x", "https:/www.example.com", "https://www.example.com/@me", "AS13335", "TCP/443", "30", "" })
                        if (Mcp.HomeBlockedInput("http", t) != null) bad.Add("blocked: " + t);
                    if (Mcp.HomeBlockedInput("board", "www.example.com:443, mail.example.com:587") != null) bad.Add("a public list blocked");
                    if (Mcp.HomeBlockedInput("vlsm", "10.0.0.0/22") != null || Mcp.HomeBlockedInput("bandwidth", 10.5) != null) bad.Add("a calculator's number was read as an address");
                    /* the same through the front door: the check never starts */
                    string ran = null; Cfg.McpLevel = 3; Cfg.McpAsk = "none"; lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); }
                    Mcp.CheckAllowed = id => true; Mcp.CheckRun = (id, ins, run, done) => { ran = string.Join("|", ins); done("t", new List<string[]> { new[] { "0", "a", "b", "", "m" } }); };
                    foreach (var x in new object[] { "nas.local/admin", 2130706433.0 })
                        if (Mcp.Run("run_check", new Dictionary<string, object> { { "id", "http" }, { "inputs", new List<object> { x } } }, M).Item1 || ran != null) bad.Add("run_check started with " + x);
                    if (!Mcp.Run("run_check", new Dictionary<string, object> { { "id", "http" }, { "inputs", new List<object> { "www.example.com/a" } } }, M).Item1 || ran != "www.example.com/a") bad.Add("a public address didn't run: " + ran);
                    Cfg.McpHome = true; if (Mcp.HomeBlockedInput("http", "nas.local/admin") != null) bad.Add("allowed, still blocked");
                }
                finally { Cfg.McpHome = homeWas; Cfg.McpLevel = lvWas; Cfg.McpAsk = askWas; Mcp.Resolve = resWas; Mcp.CheckRun = runWas; Mcp.CheckAllowed = okWas; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 security: a certificate's names with a broken length end the reading", () =>
            {
                var bad = new List<string>();
                foreach (var h in new[] { "3006 8684FFFFFFFA", "3006 8284FFFFFFFA", "3006 8280000000", "3084FFFFFFFF 8201", "3003 82857F", "30", "3009 82856162636465", "300A 82847FFFFFFF61626364" })
                {
                    string x = h.Replace(" ", ""); var d = Enumerable.Range(0, x.Length / 2).Select(i => Convert.ToByte(x.Substring(i * 2, 2), 16)).ToArray(); bool ended = false;
                    var t = new System.Threading.Thread(() => { try { TlsWhy.DnsNames(d); } catch (IndexOutOfRangeException) { } catch (ArgumentException) { } ended = true; }) { IsBackground = true }; t.Start(); if (!t.Join(5000) || !ended) bad.Add(h);
                }
                var ok = TlsWhy.DnsNames(new byte[] { 0x30, 9, 0x82, 1, 0x61, 0x87, 4, 10, 0, 0, 1 }); if (string.Join(",", ok) != "a,10.0.0.1") bad.Add("a good one read as " + string.Join(",", ok));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 security: a flow an assistant started stays out of the home network", () =>
            {
                var bad = new List<string>(); bool was = Cfg.McpHome; var res = Mcp.Resolve;
                try
                {
                    Cfg.McpHome = false; Mcp.Resolve = h => h == "nas" ? new[] { IPAddress.Parse("192.168.1.20") } : h.EndsWith("example.com", StringComparison.Ordinal) ? new[] { IPAddress.Parse("93.184.216.34") } : new IPAddress[0];
                    Func<string, string> F = s => FullView.FlowHome(s.Split(' ').ToList(), "192.168.1.1", id => id == "http");
                    foreach (var s in new[] { "ping 192.168.1.20", "tool http nas", "http https://192.168.1.1/admin", "nc -w 2 10.0.0.5 22", "dig example.com @192.168.1.1", "openssl s_client -connect nas:443", "am check_destination target=192.168.1.20", "http 192.168.1.1" }) if (F(s) == null) bad.Add("ran: " + s);
                    foreach (var s in new[] { "ping 192.168.1.1 10", "ping 1.1.1.1 20", "http www.example.com", "echo 192.168.1.20", "grep nas x.txt" }) if (F(s) != null) bad.Add("refused: " + s);
                    Cfg.McpHome = true; if (F("ping 192.168.1.20") != null) bad.Add("allowed, still refused");
                }
                finally { Cfg.McpHome = was; Mcp.Resolve = res; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("security: a flow that starts by itself changes nothing, however the line is wrapped", () =>
            {
                var bad = new List<string>(); string dir = Path.Combine(Program.DataDir, "selftest-unattended"), f = Path.Combine(dir, "keep.txt"); Directory.CreateDirectory(dir);
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                try
                {
                    const string p = "/data/selftest-unattended/"; int ex; string said, o;
                    foreach (var line in new[] { "RM K", "time rm K", "echo K | xargs rm", "X=rm; $X K", "echo $(rm K)", "parallel rm ::: K", "alias zz=rm; zz K", "f() { rm K; }; f", "echo new | tee K", "time echo new > K", "sed -i s/kept/gone/ K", "tool rm K", "rm K &" })
                    {
                        File.WriteAllText(f, "kept"); string cmd = line.Replace("K", p + "keep.txt");
                        o = fv.TestUnattended(cmd, out ex, out said); if (line.EndsWith("&", StringComparison.Ordinal)) System.Threading.Thread.Sleep(400);
                        if (!File.Exists(f) || File.ReadAllText(f) != "kept") bad.Add("changed the file: " + line);
                    }
                    fv.TestUnattended("RM " + p + "keep.txt", out ex, out said); if (said == null) bad.Add("RM passed the look before it starts");
                    o = fv.TestUnattended("time syslog 127.0.0.1 x", out ex, out said); if (o.IndexOf("only when you press Run", StringComparison.Ordinal) < 0) bad.Add("time syslog: " + o.Trim());
                    /* reading and working out still run, and the person's own line still may */
                    o = fv.TestUnattended("cat " + p + "keep.txt | tr a-z A-Z 2>/dev/null; seq 3 | xargs echo", out ex, out said); if (said != null || ex != 0 || !o.Contains("KEPT") || !o.Contains("1 2 3")) bad.Add("reading stopped: " + said + " / " + o.Trim());
                    foreach (var r in Flows.Ready) { o = fv.TestFlowBlocked(r[3]); if (o != null) bad.Add("ready-made " + r[0] + ": " + o); }
                    fv.TestShell("time echo mine > " + p + "keep.txt", out ex); if (File.ReadAllText(f).Trim() != "mine") bad.Add("a line the person runs was stopped");
                }
                finally { fv.TestShellReset(); fv.Close(); fv.Dispose(); try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 security: a name an assistant gave can't turn into a home address between the look and the check", () =>
            {
                var bad = new List<string>(); bool homeWas = Cfg.McpHome; int lvWas = Cfg.McpLevel; string askWas = Cfg.McpAsk; var resWas = Mcp.Resolve; var runWas = Mcp.CheckRun; var okWas = Mcp.CheckAllowed; var dnsWas = Resolve.Ask;
                var hits = new List<string>(); var ln = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); ln.Start(); int port = ((IPEndPoint)ln.LocalEndpoint).Port; bool over = false;
                var th = new System.Threading.Thread(() => { while (!over) try { using (var c = ln.AcceptTcpClient()) { lock (hits) hits.Add("hit"); var b = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); c.GetStream().Write(b, 0, b.Length); } } catch (System.Net.Sockets.SocketException) { } catch (IOException) { } }) { IsBackground = true }; th.Start();
                Func<int> took = () => { System.Threading.Thread.Sleep(60); lock (hits) { int n = hits.Count; hits.Clear(); return n; } };
                try
                {
                    const string name = "rebind.example.com"; string at = name + ":" + port;
                    Cfg.McpHome = false; Cfg.McpLevel = 3; Cfg.McpAsk = "none"; lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); }
                    Mcp.Resolve = h => new[] { IPAddress.Parse("93.184.216.34") };   /* the look: an address on the internet */
                    Resolve.Ask = h => System.Threading.Tasks.Task.FromResult(new[] { IPAddress.Loopback });   /* a moment later: this PC */
                    /* the same check, run by the person, does get there - so the test would notice */
                    WhyFails.Port(at); if (took() == 0) bad.Add("the person's own check didn't connect");
                    var tools = new Dictionary<string, Func<string, List<string[]>>> { { "port", x => WhyFails.Port(x) }, { "tcpping", x => Protocols.TcpPing(x, "1", new Toolkit.Run()) }, { "httptime", x => Protocols.HttpTiming("http://" + x, "1", new Toolkit.Run()) }, { "ssh", x => Protocols.Ssh(x) }, { "https", x => CertChain.Https(x, new Toolkit.Run()) } };
                    Mcp.CheckAllowed = id => true;
                    Mcp.CheckRun = (id, ins, run, done) => System.Threading.Tasks.Task.Factory.StartNew(() => { List<string[]> r = null; try { r = Toolkit.Guarded(r0 => tools[id](ins[0]), run, 30); } catch (InvalidOperationException) { } done(id, r ?? new List<string[]>()); }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
                    foreach (var id in tools.Keys)
                    {
                        var r = Mcp.Run("run_check", new Dictionary<string, object> { { "id", id }, { "inputs", new List<object> { at } } }, M);
                        if (!r.Item1) bad.Add(id + " wasn't run: " + r.Item2); if (took() > 0) bad.Add(id + " reached this PC");
                    }
                    if (Resolve.Guarded(name)) bad.Add("the guard outlived the request");
                    /* requests that look the name up themselves ("localhost" needs no DNS): the web and DNS-over-HTTPS checks */
                    string why; Toolkit.Http("http://localhost:" + port, ""); if (took() == 0) bad.Add("the person's own web check didn't connect");
                    Resolve.GuardStart();
                    try
                    {
                        Resolve.GuardAdd("LOCALHOST.");
                        Toolkit.Http("http://localhost:" + port, ""); if (took() > 0) bad.Add("http reached this PC");
                        Toolkit.QueryDoh(new Uri("http://localhost:" + port + "/dns-query"), "example.com", 1, out why); if (took() > 0) bad.Add("DNS over HTTPS reached this PC");
                        if (Toolkit.Open("localhost", port, 1500) != null || took() > 0) bad.Add("a plain connection reached this PC");
                        var dr = new DestResult(); DestCheck.Run("localhost:" + port, dr, delegate { }, M); if (took() > 0) bad.Add("Check a destination reached this PC");
                        /* names nobody typed keep working, and a mixed answer keeps its public part */
                        if (Resolve.Addresses("printer.example.com").Length != 1) bad.Add("another name was filtered");
                        Resolve.GuardAdd("mixed.example.com"); var mix = Resolve.Allowed("mixed.example.com", new[] { IPAddress.Parse("10.0.0.5"), IPAddress.Parse("93.184.216.34") }); if (mix.Length != 1 || mix[0].ToString() != "93.184.216.34") bad.Add("a mixed answer");
                    }
                    finally { Resolve.GuardEnd(); }
                    Toolkit.Http("http://localhost:" + port, ""); if (took() == 0) bad.Add("the person's web check stayed blocked afterwards");
                    foreach (var a in new[] { "64:ff9b::192.168.1.1", "64:ff9b::7f00:1", "64:ff9b:1::5db8:d822" }) if (!Mcp.Home(IPAddress.Parse(a))) bad.Add("not home: " + a);
                    if (Mcp.Home(IPAddress.Parse("64:ff9b::93.184.216.34"))) bad.Add("a public address through NAT64 was called home");
                }
                finally { over = true; ln.Stop(); Cfg.McpHome = homeWas; Cfg.McpLevel = lvWas; Cfg.McpAsk = askWas; Mcp.Resolve = resWas; Mcp.CheckRun = runWas; Mcp.CheckAllowed = okWas; Resolve.Ask = dnsWas; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 security: a MIB file made to be slow is given up on, and the next one is still read", () =>
            {
                const string good = "GOOD-MIB DEFINITIONS ::= BEGIN\nr119Thing OBJECT IDENTIFIER ::= { enterprises 99119 }\nEND\n";
                var sw = System.Diagnostics.Stopwatch.StartNew(); var got = MibIndex.BuildLines(new[] { new string('\n', 1000000), good });
                if (!got.Any(l => l.Contains("r119Thing"))) throw new InvalidOperationException("the good file wasn't read");
                if (sw.Elapsed.TotalSeconds > 25) throw new InvalidOperationException("took " + (int)sw.Elapsed.TotalSeconds + " s");
            });
        }
    }
}
