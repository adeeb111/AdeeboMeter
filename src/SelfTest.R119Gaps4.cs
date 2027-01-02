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
    // 1.1.9 readiness pass, the files no other round had read: Relay, Remote, Capture, the agents' side of Brain, and the rest of Checks
    static partial class SelfTest
    {
        static void R119Gaps4(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            T("r119 gaps4: an event's meaning goes by the program that wrote it, not its number alone", () =>
            {
                var bad = new List<string>();
                if (!SysTools.Hint("storahci", "129").Contains("disk controller") || !SysTools.Hint("Microsoft-Windows-Kernel-Power", "41").Contains("power") || !SysTools.Hint("Service Control Manager", "7031").Contains("crashed") || !SysTools.Hint("e2fexpress", "27").Contains("link")) bad.Add("a known event lost its meaning");
                if (SysTools.Hint("Microsoft-Windows-Time-Service", "129") != "" || SysTools.Hint("Microsoft-Windows-Kernel-Boot", "27") != "" || SysTools.Hint("MsiInstaller", "1001") != "" || SysTools.Hint("SomeApp", "7") != "") bad.Add("another program's event with the same number");
                end(bad);
            });
            T("r119 gaps4: nothing read is unknown, never fine (apps list, packet capture, agent counts)", () =>
            {
                var bad = new List<string>();
                var r = PcSecure.AppRows(new List<PcSecure.App>(), new List<PcSecure.Kev>(), new DateTime(2026, 12, 21), true);
                if (r.Any(x => x[0] == "0") || !r.Any(x => x[0] == "3")) bad.Add("no apps read: " + string.Join(" | ", r.Select(x => x[0] + " " + x[2])));
                if (RoutingTools.CaptureMiss(15.2, 15, false) != "") bad.Add("a quiet network is not a failed capture");
                if (!RoutingTools.CaptureMiss(0.4, 15, false).StartsWith("ERR ", StringComparison.Ordinal) || !RoutingTools.CaptureMiss(30, 15, true).StartsWith("ERR ", StringComparison.Ordinal)) bad.Add("a capture that never started, or hung, is said");
                if (AgentDoor.Count("400+") != 400 || AgentDoor.Count("12.5") != 12.5 || AgentDoor.Count("") != 0) bad.Add("400+ processes");
                end(bad);
            });
            T("r119 gaps4: the default search engine is found where Chrome and Edge keep it (Secure Preferences)", () =>
            {
                Func<string, object> P = u => Json.Parse("{\"default_search_provider_data\":{\"template_url_data\":{\"url\":\"" + u + "\"}}}");
                var bad = new List<string>(); object none = Json.Parse("{\"profile\":{}}");
                if (Unwanted.SearchUrl(none, P("https://bad.example/?q=")) != "https://bad.example/?q=") bad.Add("Secure Preferences not read");
                if (Unwanted.SearchUrl(P("https://a.example/"), null) != "https://a.example/") bad.Add("Preferences alone");
                if (Unwanted.SearchUrl(none, null) != null) bad.Add("none set");
                end(bad);
            });
            T("r119 gaps4: a sign-in page or proxy between here and the relay is offline, a relay refusal is a refusal", () =>
            {
                var bad = new List<string>();
                foreach (var c in new[] { 0, 403, 407 }) if (Relay.Answer("<html>Sign in to the Wi-Fi</html>", c).Why != "offline") bad.Add("a web page with code " + c + " counted as the relay's answer");
                var no = Relay.Answer("{\"ok\":false,\"why\":\"too long\"}", 400); if (no.Ok || no.Why != "too long" || no.Code != 400) bad.Add("a real refusal: " + no.Why);
                if (Relay.Answer("{\"ok\":false}", 400).Why != "the relay said 400") bad.Add("a refusal with no reason"); if (!Relay.Answer("{\"ok\":true,\"number\":4}", 0).Ok) bad.Add("a yes");
                end(bad);
            });
            T("r119 gaps4: a web server that hangs up without a word is a failed request; a closed port on a two-address name says refused", () =>
            {
                var bad = new List<string>(); var ls = new TcpListener(IPAddress.Loopback, 0); ls.Start(); int port = ((IPEndPoint)ls.LocalEndpoint).Port;
                var th = new Thread(() => { try { using (var c = ls.AcceptTcpClient()) { var b = new byte[2048]; c.GetStream().Read(b, 0, b.Length); } } catch (SocketException) { } catch (IOException) { } catch (InvalidOperationException) { } }) { IsBackground = true }; th.Start();
                List<string[]> r; try { r = Protocols.HttpTiming("http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/", "1", new Toolkit.Run()); } finally { ls.Stop(); }
                if (r.Any(x => x[1] == "Total") || !r.Any(x => x[0] == "2")) bad.Add("an empty answer: " + string.Join(" | ", r.Select(x => x[0] + " " + x[1] + " " + x[2])));
                var w = WhyFails.Port("localhost:" + port.ToString(CultureInfo.InvariantCulture));
                if (!w.Any(x => x[2].StartsWith("refused", StringComparison.Ordinal)) || !w.Any(x => x[1] == "Address" && x[2] == "127.0.0.1")) bad.Add("a closed port: " + string.Join(" | ", w.Select(x => x[1] + " " + x[2])));
                end(bad);
            });
            T("r119 gaps4: the SFTP command puts an IPv6 address in brackets, as scp's does", () =>
            {
                if (!Reach.Remote("2001:db8::1", "admin", "").Any(x => x[2] == "sftp admin@[2001:db8::1]")) throw new InvalidOperationException("sftp with an IPv6 address");
            });
            T("r119 gaps4: agents - old crashes and a clock set back don't change today's numbers", () =>
            {
                var bad = new List<string>(); var t = new DateTime(2026, 12, 21, 12, 0, 0);
                if (Agents.LastHour(new List<DateTime> { t.AddHours(-9), t.AddMinutes(-20) }, t) != 1 || Agents.LastHour(new List<DateTime> { t.AddHours(-2) }, t) != 0) bad.Add("crashes in the last hour");
                Agents.Testing = true; Agents.ResetForTest(); Days.Testing = true; Days.ResetForTest();
                try
                {
                    var g = new Agents.Grp { Agent = "Claude Code", RootKey = "9:9", RootBorn = 9 }; g.Pids.Add(9); g.Keys.Add("9:9");
                    var a = new Agents.A { Agent = g.Agent, Name = g.Agent, Key = g.RootKey, Status = "idle", Procs = 1 }; var t0 = DateTime.Now;
                    Agents.TrackForTest(a, g, t0); Agents.TrackForTest(a, g, t0.AddHours(-1)); Agents.TrackForTest(a, g, t0.AddMinutes(-59));
                    double min = Days.Since(DateTime.Today).Where(x => x.Item2 == "Claude Code").Sum(x => x.Item3.Minutes); if (min < 0.9 || min > 1.1) bad.Add("minutes after the clock went back: " + min.ToString("0.0", CultureInfo.InvariantCulture));
                }
                finally { Agents.Testing = false; Agents.ResetForTest(); Days.Testing = false; Days.ResetForTest(); }
                end(bad);
            });
            T("r119 gaps4: the month's agent hours survive a save while their file is in use", () =>
            {
                var bad = new List<string>(); string keep = Ledger.DirOverride, dir = Path.Combine(Path.GetTempPath(), "am-gaps4-" + Guid.NewGuid().ToString("N").Substring(0, 8)); bool hist = Cfg.History; Directory.CreateDirectory(dir);
                try
                {
                    Ledger.DirOverride = dir; Cfg.History = true; string f = Path.Combine(dir, "aidays-" + DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv");
                    string day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), other = DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture) + (DateTime.Today.Day == 1 ? "-02" : "-01");
                    File.WriteAllLines(f, new[] { other + ",Codex,60,1,2,3,4", day + ",Codex,5,1,0,0,0" });
                    Days.ResetForTest(true);
                    using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { Days.Add("Codex", 5, 1); Days.Save(); }
                    Days.Save(); var l = File.ReadAllLines(f);
                    if (!l.Any(x => x.StartsWith(other + ",Codex,60,", StringComparison.Ordinal))) bad.Add("another day's line is gone");
                    if (!l.Any(x => x.StartsWith(day + ",Codex,10,", StringComparison.Ordinal))) bad.Add("today: " + string.Join(" | ", l));
                    using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Days.Save();
                    if (File.ReadAllLines(f).Length != 2) bad.Add("a second save while in use");
                }
                finally { Ledger.DirOverride = keep; Cfg.History = hist; Days.ResetForTest(); try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                end(bad);
            });
            T("r119 gaps4: I keep disconnecting - most drops decide, a hidden or weak signal is never \"good\", the router's silence counts", () =>
            {
                var bad = new List<string>(); bool keep = Cfg.History; var t0 = DateTime.Now.AddHours(-20);
                Func<int, bool, Monitor> mon = (sig, wifi) => { var x = new Monitor(); lock (x.L) { x.AdapterKind = wifi ? "Wi-Fi" : "LAN"; x.WifiSignal = sig; } return x; };
                Func<string, int, int, Timeline.Ev> E = (kind, lv, min) => new Timeline.Ev { T = t0.AddMinutes(min), Lv = lv, Kind = kind, Text = kind == "wifi" ? "Wi-Fi dropped" : kind == "gw" ? "Your router isn't answering either." : "Internet stopped" };
                Func<Monitor, IEnumerable<Timeline.Ev>, string> say = (m, ev) => { var r = new GuideRun(); Investigate.DropsVerdict(m, r, ev.ToList(), 24); return r.Lv + " " + r.Finding; };
                try
                {
                    Cfg.History = true;
                    var three = new[] { E("wifi", 2, 0), E("wifi", 2, 60), E("wifi", 2, 120) };
                    string g = say(mon(80, true), Enumerable.Range(0, 40).Select(i => E("inet", 2, i * 20)).Concat(new[] { E("wifi", 2, 810) })); if (!g.Contains("the internet that stopped answering") || !g.Contains("(40 times)") || !g.Contains("dropped 1 time.") || g.Contains("good signal")) bad.Add("40 internet, 1 Wi-Fi: " + g);
                    g = say(mon(-1, true), three); if (g.Contains("good signal") || !g.Contains("isn't known")) bad.Add("hidden signal: " + g);
                    g = say(mon(15, true), three); if (g.Contains("good signal") || !g.Contains("weak now (15%)")) bad.Add("weak now: " + g);
                    g = say(mon(50, true), three); if (g.Contains("good signal") || !g.Contains("so-so")) bad.Add("so-so: " + g);
                    g = say(mon(-1, false), three); if (g.Contains("good signal") || !g.Contains("isn't on Wi-Fi now")) bad.Add("on a cable now: " + g);
                    g = say(mon(60, true), three); if (!g.Contains("even with a good signal")) bad.Add("good signal: " + g);
                    g = say(mon(80, true), three.SelectMany(w => new[] { w, new Timeline.Ev { T = w.T.AddSeconds(30), Lv = 2, Kind = "inet", Text = "Internet stopped" } })); if (!g.Contains("even with a good signal")) bad.Add("a Wi-Fi drop's own internet stop counted twice: " + g);
                    var wired = new[] { E("inet", 2, 0), E("gw", 2, 0), E("inet", 2, 60), E("gw", 2, 61), E("inet", 2, 120) };
                    g = say(mon(-1, false), wired); if (!g.Contains("Your router stopped answering too, in 2 of the 3") || !g.Contains("the cable")) bad.Add("router silent, wired: " + g);
                    g = say(mon(-1, false), wired.Where(x => x.Kind == "inet")); if (!g.Contains("own link stayed up")) bad.Add("router answering: " + g);
                }
                finally { Cfg.History = keep; }
                end(bad);
            });
            T("r119 gaps4: a daily flow runs once a day through clock changes and around midnight", () =>
            {
                var bad = new List<string>(); string tmp = Path.Combine(Path.GetTempPath(), "am-flow4-" + Guid.NewGuid().ToString("N").Substring(0, 8)), d0 = Flows.DirOverride, o0 = Flows.OutOverride; bool t0 = Flows.Testing;
                Flows.Testing = true; Flows.DirOverride = Path.Combine(tmp, "flows"); Flows.OutOverride = Path.Combine(tmp, "out");
                try
                {
                    // runs a flow minute by minute; at `from` the clock jumps to `to`, once
                    Func<string, string, DateTime, DateTime, DateTime, DateTime, List<string>> sim = (when, missed, start, stop, from, to) =>
                    {
                        Flows.ResetForTest(); var f = new List<Flows.Info> { new Flows.Info { Name = "c", M = new Flows.Meta { When = when, Missed = missed }, T = Flows.Trig.Parse(when) } }; var ran = new List<string>(); bool jumped = false;
                        for (var t = start; t < stop || !jumped && from != DateTime.MaxValue; t = t.AddMinutes(1)) { if (!jumped && t == from) { t = to; jumped = true; } foreach (var x in Flows.Due(f, t, new Flows.Sig())) ran.Add(t.ToString("d HH:mm", CultureInfo.InvariantCulture) + (x[1].Contains("missed") ? " missed" : "")); }
                        return ran;
                    };
                    var D = new DateTime(2024, 11, 3);
                    Action<string, List<string>, string> want = (what, got, w) => { if (string.Join(", ", got) != w) bad.Add(what + ": " + string.Join(", ", got) + " (want " + w + ")"); };
                    want("autumn 01:30", sim("daily 01:30", "run", D.AddDays(-1), D.AddDays(2), D.AddHours(2), D.AddHours(1)), "2 01:30, 3 01:30, 4 01:30");
                    want("autumn, made the same day", sim("daily 01:30", "run", D.AddMinutes(80), D.AddDays(1), D.AddHours(2), D.AddHours(1)), "3 01:30");
                    want("23:55, back over midnight", sim("daily 23:55", "run", D.AddHours(12), D.AddDays(2), D.AddDays(1).AddMinutes(3), D.AddHours(23).AddMinutes(50)), "3 23:55, 4 23:55");
                    want("00:05, back over midnight", sim("daily 00:05", "run", D.AddHours(12), D.AddDays(3), D.AddDays(1).AddMinutes(10), D.AddHours(23).AddMinutes(40)), "4 00:05, 5 00:05");
                    want("weekly", sim("weekly sun 01:30", "run", D.AddDays(-7), D.AddDays(1), D.AddHours(2), D.AddHours(1)), "27 01:30, 3 01:30");
                    want("no change", sim("daily 23:59", "run", D, D.AddDays(3), DateTime.MaxValue, D), "3 23:59, 4 23:59, 5 23:59");
                    // spring: the hour that doesn't exist here, if this PC's time zone has one
                    var sp = Enumerable.Range(0, 365).Select(i => new DateTime(2026, 1, 1).AddDays(i).AddHours(2.5)).FirstOrDefault(x => TimeZoneInfo.Local.IsInvalidTime(x));
                    if (sp != default(DateTime)) want("spring 02:30", sim("daily 02:30", "skip", sp.Date, sp.Date.AddDays(1), sp.Date.AddHours(2), sp.Date.AddHours(3)), sp.Day.ToString(CultureInfo.InvariantCulture) + " 03:00");
                    // a clock that was a month ahead and was set right doesn't silence the flow for a month
                    want("a month ahead, set right", sim("daily 08:00", "run", D.AddDays(30), D.AddDays(2), D.AddDays(30).AddHours(9), D.AddHours(12)), "3 08:00, 4 08:00");
                }
                finally { Flows.Testing = t0; Flows.DirOverride = d0; Flows.OutOverride = o0; Flows.ResetForTest(); try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                end(bad);
            });
            // a server that answers `first` at once and then a byte every 60 ms for as long as anyone listens
            Func<byte[], byte, Func<int, List<string>>, List<string>> drip = (first, then, ask) =>
            {
                var ls = new TcpListener(IPAddress.Loopback, 0); ls.Start(); bool stop = false;
                var th = new Thread(() => { while (!stop) try { using (var c = ls.AcceptTcpClient()) { var s = c.GetStream(); if (first.Length > 0) s.Write(first, 0, first.Length); while (!stop) { s.WriteByte(then); Thread.Sleep(60); } } } catch (SocketException) { } catch (IOException) { } catch (InvalidOperationException) { } }) { IsBackground = true }; th.Start();
                try { return ask(((IPEndPoint)ls.LocalEndpoint).Port); } finally { stop = true; ls.Stop(); }
            };
            T("r119 gaps4: a server sending a byte now and then can't hold the HTTPS chain, HTTP timing or SSH check", () =>
            {
                var bad = new List<string>(); int hello = CertChain.HelloMs, req = Protocols.HttpReqMs, ban = Protocols.BannerMs; Func<int, string> S = p => "127.0.0.1:" + p.ToString(CultureInfo.InvariantCulture);
                bool filtered = false; Func<System.Diagnostics.Stopwatch, bool> slow = w => w.ElapsedMilliseconds > 6000;
                try
                {
                    CertChain.HelloMs = Protocols.HttpReqMs = Protocols.BannerMs = 700;
                    bad.AddRange(drip(new byte[] { 22, 3, 3, 0x40, 0 }, 1, p => { var w = System.Diagnostics.Stopwatch.StartNew(); var h = CertChain.ReadHello(IPAddress.Loopback, p, "localhost", 0x0303); return slow(w) || !h.Error.Contains("too long") ? new List<string> { "TLS record: " + w.ElapsedMilliseconds + " ms, " + h.Error } : new List<string>(); }));
                    bad.AddRange(drip(new byte[0], 22, p => { var w = System.Diagnostics.Stopwatch.StartNew(); var h = CertChain.ReadHello(IPAddress.Loopback, p, "localhost", 0x0303); return slow(w) || h.Error == "" ? new List<string> { "TLS header: " + w.ElapsedMilliseconds + " ms, " + h.Error } : new List<string>(); }));
                    bad.AddRange(drip(new byte[0], (byte)'H', p => { var w = System.Diagnostics.Stopwatch.StartNew(); var r = Protocols.HttpTiming("http://" + S(p) + "/", "1", new Toolkit.Run()); /* this server only ever says H: a whole 502 came from a filter on this PC */ if (!slow(w) && r.Any(x => x[1] == "Answer" && x[2].Contains(" 502 "))) { filtered = true; return new List<string>(); } return slow(w) || !r.Any(x => x[0] == "2" && x[2].Contains("didn't arrive")) || r.Any(x => x[1] == "Total") ? new List<string> { "HTTP header: " + w.ElapsedMilliseconds + " ms, " + string.Join(" | ", r.Select(x => x[1] + " " + x[2])) } : new List<string>(); }));
                    var ok = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n\r\n");
                    bad.AddRange(drip(ok, (byte)'x', p => { var w = System.Diagnostics.Stopwatch.StartNew(); var r = Protocols.HttpTiming("http://" + S(p) + "/", "1", new Toolkit.Run()); return slow(w) || !r.Any(x => x[1] == "Answer" && x[2].Contains("200")) || !r.Any(x => x[1] == "Total") ? new List<string> { "HTTP body: " + w.ElapsedMilliseconds + " ms, " + string.Join(" | ", r.Select(x => x[1] + " " + x[2])) } : new List<string>(); }));
                    Protocols.HttpReqMs = 20000;
                    foreach (var first in new[] { new byte[0], ok })
                        bad.AddRange(drip(first, (byte)'x', p => { var run = new Toolkit.Run(); var w = System.Diagnostics.Stopwatch.StartNew(); using (new Timer(_ => run.Stop = true, null, 400, Timeout.Infinite)) { var r = Protocols.HttpTiming("http://" + S(p) + "/", "5", run); if (!slow(w) && first.Length == 0 && r.Any(x => x[1] == "Answer" && x[2].Contains(" 502 "))) { filtered = true; return new List<string>(); } return slow(w) || !r.Any(x => x[1] == "Stopped") || r.Any(x => x[0] == "2") ? new List<string> { "Stop: " + w.ElapsedMilliseconds + " ms, " + string.Join(" | ", r.Select(x => x[1] + " " + x[2])) } : new List<string>(); } }));
                    bad.AddRange(drip(new byte[0], (byte)'S', p => { var w = System.Diagnostics.Stopwatch.StartNew(); var r = Protocols.Ssh(S(p)); return slow(w) || !r.Any(x => x[2].Contains("isn't SSH")) ? new List<string> { "SSH: " + w.ElapsedMilliseconds + " ms, " + string.Join(" | ", r.Select(x => x[1] + " " + x[2])) } : new List<string>(); }));
                }
                finally { CertChain.HelloMs = hello; Protocols.HttpReqMs = req; Protocols.BannerMs = ban; }
                end(bad); if (filtered) Filtered("the rest passed, but a local web request was answered by someone else (502)");
            });
            T("r119 gaps4: Terminal - ${ } nests as deep as bash, and too big a { } list stops with a message", () =>
            {
                var bad = new List<string>(); int ex;
                using (var fv = new FullView(null, M))
                {
                    fv.WindowState = System.Windows.Forms.FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); System.Windows.Forms.Application.DoEvents(); fv.TestShellReset();
                    foreach (var p in new[] { new[] { "echo ${x:-${y:-${z:-three}}}", "three" }, new[] { "echo ${x:-${y:-${z:-${w:-${v:-five}}}}}", "five" }, new[] { "y=b; echo a${x:-${y}}c ${y}{d}", "abc b{d}" }, new[] { "y=b; echo \"${x:-<${y:+${y}${y}}>}\"", "<bb>" },
                        new[] { "echo {1..3}{a,b} {c,{d,e}}", "1a 1b 2a 2b 3a 3b c d e" }, new[] { "echo {9223372036854775805..9223372036854775807} | wc -w", "3" }, new[] { "echo {3..1} {10..0..5} {08..10}", "3 2 1 10 5 0 08 09 10" }, new[] { "echo {1..100000} | wc -w", "100000" } })
                    { string o = fv.TestShell(p[0], out ex).Trim(); if (o != p[1]) bad.Add(p[0] + " -> " + Draw.Trunc(o, 120)); }
                    string deep = "end"; for (int i = 0; i < 60; i++) deep = "${q" + i + ":-" + deep + "}";
                    foreach (var p in new[] { new[] { "echo " + string.Concat(Enumerable.Repeat("{a,b}", 26)) + " | wc -w", "100,000" }, new[] { "echo {1..100000000}", "100,000" }, new[] { "echo {1..60000} {1..60000}", "100,000" }, new[] { "for i in {1..100000000}; do echo $i; done", "100,000" }, new[] { "echo " + deep, "40 deep" } })
                    { var w = System.Diagnostics.Stopwatch.StartNew(); string o = fv.TestShell(p[0], out ex); if (!o.Contains(p[1]) || w.ElapsedMilliseconds > 8000) bad.Add(Draw.Trunc(p[0], 40) + " -> " + w.ElapsedMilliseconds + " ms, " + Draw.Trunc(o, 120)); }
                    fv.TestShellReset(); fv.Hide();
                }
                end(bad);
            });
            T("r119 gaps4: a date out of range or an unreadable character is answered in plain words", () =>
            {
                var bad = new List<string>();
                foreach (var q in new[] { new[] { "what_happened", "when", "9999-12-31", "future" }, new[] { "what_happened", "when", "9999-12-31 23:59", "future" }, new[] { "what_happened", "when", "0001-01-01", "older" }, new[] { "what_happened", "when", "0001-01-01 00:00", "older" },
                    new[] { "differences", "before", "0001-01-01", "older" }, new[] { "differences", "before", "9999-12-31", "future" }, new[] { "differences", "before", "last tuesday", "yyyy-mm-dd" }, new[] { "app_passport", "app", "Te\0ams", "character" } })
                { var r = Memory.Answer(q[0], new Dictionary<string, object> { { q[1], q[2] } }); if (r.Item1 || !r.Item2.Contains(q[3])) bad.Add(q[0] + " " + q[2].Replace('\0', '?') + ": " + Draw.Trunc(r.Item2, 120)); }
                var fine = Memory.Answer("differences", new Dictionary<string, object> { { "before", DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } }); if (!fine.Item1) bad.Add("today refused: " + fine.Item2);
                end(bad);
            });
            T("r119 gaps4: token counting gets past one record bigger than its whole budget", () =>
            {
                var b = new byte[(1 << 20) * 3]; for (int i = 0; i < b.Length; i++) b[i] = (byte)'x'; b[b.Length - 9] = (byte)'\n'; Encoding.ASCII.GetBytes("{\"a\":1}\n").CopyTo(b, b.Length - 8);
                long at = 0; int runs = 0; var got = new List<string>(); using (var ms = new MemoryStream(b)) while (at < b.Length && runs++ < 6) at = AgentTokens.Lines(ms, at, 2 << 20, got.Add);
                if (at != b.Length || got.LastOrDefault() != "{\"a\":1}") throw new InvalidOperationException("stopped at " + at + " of " + b.Length + " after " + runs);
            });
        }
    }
}
