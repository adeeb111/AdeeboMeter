// AdeeboMeter's tools on Linux - the program: "adeebometer-tools list", "adeebometer-tools run <tool>" with the boxes as a JSON list on stdin (a password
// never stands on a command line, where every user of this machine could read it). Rows come as the engine's do, one JSON object a line, with the advice.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        internal static readonly FullView One = new FullView(); static readonly HashSet<string> Asks = new HashSet<string> { "owners", "asexplore" };   /* they ask public registers: pressing Run is the yes */
        internal static string ListText() { using (var r = new StreamReader(typeof(FullView).Assembly.GetManifestResourceStream("list.txt"))) return r.ReadToEnd(); }
        static HashSet<string> Good() { using (var r = new StreamReader(typeof(FullView).Assembly.GetManifestResourceStream("list.txt"))) return new HashSet<string>(r.ReadToEnd().Split('\n').Where(l => l != "" && l[0] != '#' && l[0] != '=' && l[0] != '+').SelectMany(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))); }
        // id, title, boxes ("Name - e.g. ...|..."), which of them are secret
        internal static List<string[]> Listed(out string missing) { var g = Good(); var l = One.Tools2().Where(t => g.Contains(t.Id) && t.Do != null).ToList(); missing = string.Join(" ", g.Except(l.Select(t => t.Id))); return l.Select(t => new[] { t.Id, t.Title, string.Join("|", t.Id == "board" ? t.Inputs.Take(1) : t.Inputs).Replace("empty uses Windows' own stores", "empty uses this system's own list").Replace(@"C:\...", "/home/...").Replace(@"\\server\share\...", "/mnt/..."), string.Concat(t.Inputs.Select(i => SecretInput(i) ? '1' : '0')) }).ToList(); }
        // the page Check a destination: what it says, each step, then the details
        static List<string[]> Dest(string to, bool whole, Toolkit.Run run)
        {
            var d = new DestResult(); var t = new Thread(() => DestCheck.Run(to, d, () => { int i = d.Running; run.Status = d.Note ?? (i >= 0 && i < 8 ? DestResult.Steps[i] + "..." : ""); }, M)) { IsBackground = true }; t.Start(); while (!t.Join(200)) if (run.Stop) return new List<string[]>(); var l = new List<string[]>(); if (d.Verdict != "") l.Add(new[] { Math.Max(0, d.Level).ToString(CultureInfo.InvariantCulture), "In plain words", d.Verdict, "" });
            var f = d.Findings; if (f != null) foreach (var x in f) if (x.Length > 1 && x[0] != "") l.Add(new[] { x[1], "Found", x[0], "" }); l.Add(new[] { "-1", "Step by step", "", "" }); for (int i = 0; i < 8; i++) if (d.Lv[i] >= 0) l.Add(new[] { d.Lv[i].ToString(CultureInfo.InvariantCulture), DestResult.Steps[i], d.Val[i] ?? "", "" });
            foreach (var c in d.CardsCopy()) { l.Add(new[] { "-1", c.Key, "", "" }); foreach (var x in c.Value) if (x.Length > 1 && x[1] != "?") l.Add(new[] { x.Length > 2 && x[2] != "" ? x[2] : "3", x[0], x[1], "" }); }
            if (d.Done) { Trek.Save(to, d); if (whole && d.Net != null) l.Add(new[] { "3", "!journey", Json.Write(Whole.Put(d)), "" }); } return l;   /* for the window: the same check, to follow the packet through */
        }
        // an IPv6 address, or an IPv6 tool, on a PC without IPv6: that is the answer - not a firewall, not a dead server
        static readonly HashSet<string> talks = new HashSet<string> { "dest", "ping", "ping6", "mtr", "port", "manyports", "tcpping", "http", "https", "httptime", "httpreq", "ssh", "udpmtu", "icmpb" };
        static bool No6(string id, string[] a)
        {
            if (!talks.Contains(id)) return false; string h = a.Length > 0 ? a[0].Trim() : ""; if (h.StartsWith("[", StringComparison.Ordinal) && h.IndexOf(']') > 0) h = h.Substring(1, h.IndexOf(']') - 1); System.Net.IPAddress ip; bool six = System.Net.IPAddress.TryParse(h, out ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6; if (!six && id != "ping6") return false;
            var own = Nix.Read("/proc/net/if_inet6").Split('\n').Select(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length > 3).Select(f => f[3]).ToList(); if (six && System.Net.IPAddress.IsLoopback(ip)) return own.Count == 0; if (six && ip.IsIPv6LinkLocal) return !own.Contains("20"); return !own.Contains("00");
        }
        // Gaming: every region of one game, asked six times each - the same servers the Windows app asks
        static List<string[]> Play(string id, Toolkit.Run r)
        {
            var g = Games.BuiltIn().FirstOrDefault(z => z.Id == id); if (g == null) return Bad("there is no game \"" + id + "\" here"); var l = new List<string[]>(); var sv = g.Servers; if (g.Valve) { r.Status = "Getting Valve's server list..."; string said = Valve.Refresh(g.SteamIds[0]); sv = Valve.Cached() ?? sv; if (sv.Count == 0) return Bad(said); }
            var got = new List<KeyValuePair<double, string[]>>(); int n = 0; foreach (var s in sv.Take(24))
            {
                if (r.Stop) break; r.Status = s.Name + " (" + (++n).ToString(CultureInfo.InvariantCulture) + " of " + Math.Min(24, sv.Count).ToString(CultureInfo.InvariantCulture) + ")..."; var ms = new List<double>(); System.Net.IPAddress ip = null; if (!System.Net.IPAddress.TryParse(s.Host, out ip)) try { ip = System.Net.Dns.GetHostAddresses(s.Host).OrderBy(z => z.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(); } catch (System.Net.Sockets.SocketException) { } if (ip == null) { got.Add(new KeyValuePair<double, string[]>(1e9, new[] { "3", s.Name, "its address isn't found", "" })); continue; }
                int asked = 0; for (; asked < 6 && !r.Stop; asked++) { if (s.Port > 0) using (var q = new System.Net.Sockets.Socket(ip.AddressFamily, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp)) { var t = System.Diagnostics.Stopwatch.StartNew(); try { if (q.ConnectAsync(ip, s.Port).Wait(1500)) ms.Add(t.Elapsed.TotalMilliseconds); } catch (AggregateException) { } } else using (var p = new Ping()) { try { var a = p.Send(ip, 1500); if (a.Status == System.Net.NetworkInformation.IPStatus.Success) ms.Add(a.RoundtripTime); } catch (System.Net.NetworkInformation.PingException) { } } if (asked == 1 && ms.Count == 0) { asked++; break; } }
                if (ms.Count == 0) { got.Add(new KeyValuePair<double, string[]>(1e9, new[] { "3", s.Name, "doesn't answer", "" })); continue; } double mid = ms.OrderBy(z => z).ElementAt(ms.Count / 2), jit = ms.Skip(1).Select((z, i) => Math.Abs(z - ms[i])).DefaultIfEmpty(0).Average(); int lost = asked - ms.Count;
                got.Add(new KeyValuePair<double, string[]>(mid + lost * 200, new[] { mid > 150 || lost > 2 ? "2" : mid > 80 || lost > 0 || jit > 25 ? "1" : "0", s.Name, mid.ToString("0", CultureInfo.InvariantCulture) + " ms,  jitter " + jit.ToString("0", CultureInfo.InvariantCulture) + " ms" + (lost > 0 ? ",  " + lost + " of " + asked + " lost" : ""), s.Where ?? "" }));
            }
            var o = got.OrderBy(z => z.Key).ToList(); if (o.Count > 0 && o[0].Key < 1e9) l.Add(new[] { o[0].Value[0], "Best region for you", o[0].Value[1] + ":  " + o[0].Value[2], "" }); l.Add(new[] { "-1", "Every region", "", "" }); l.AddRange(o.Select((z, i) => i > 0 && z.Value[0] != "3" ? new[] { "3", z.Value[1], z.Value[2], z.Value[3] } : z.Value)); if (g.Note != "") l.Add(new[] { "3", "About these servers", sv.Any(z => z.Kind == "estimate") ? "The nearest public data centre stands in for the game's own server: a good guess, not the exact one." : "The game's own servers.", "" }); return l;
        }
        // World: the two public answers the Windows app shows. Nothing about this PC is sent; pressing the button is the yes
        static List<string[]> World(Toolkit.Run r)
        {
            var c = CultureInfo.InvariantCulture; var l = new List<string[]>(); r.Status = "Asking adeebometer.com..."; string t = null; try { t = HttpSmall.Get(WorldOutages.Url, 3000); } catch (Exception e) { if (e is OutOfMemoryException) throw; l.Add(new[] { "2", "!outages", e.Message, "" }); } var o = t == null ? null : WorldOutages.Parse(t);
            if (o != null) { if (o.Odd.Count > 0) l.Add(new[] { "3", "!odd", o.Odd.Count.ToString(c), "" }); l.Add(new[] { "3", "!at", o.At.ToString("yyyy-MM-dd HH:mm", c), "" }); foreach (var e in o.Countries) l.Add(new[] { "3", "country", e.Name, e.Code + "|" + e.Start.ToString("yyyy-MM-dd HH:mm", c) + "|" + e.Min.ToString(c) }); foreach (var e in o.Nets.Take(40)) l.Add(new[] { "3", "network", e.Name, e.Code + "|" + e.Start.ToString("yyyy-MM-dd HH:mm", c) + "|" + e.Min.ToString(c) }); foreach (var s in o.Services) l.Add(new[] { "3", "service", s.Name, s.Ind + "|" + s.Desc }); } else if (t != null) l.Add(new[] { "2", "!outages", "the answer can't be read", "" }); if (r.Stop) return l;
            t = null; try { t = HttpSmall.Get(WorldThreats.Url, 600); } catch (Exception e) { if (e is OutOfMemoryException) throw; l.Add(new[] { "2", "!threats", e.Message, "" }); } var h = t == null ? null : WorldThreats.Parse(t); if (h != null) { foreach (var s in h.Target) l.Add(new[] { "3", "target", s.Name, s.Cc + "|" + s.Pct.ToString("0.0", c) }); foreach (var s in h.Origin) l.Add(new[] { "3", "origin", s.Name, s.Cc + "|" + s.Pct.ToString("0.0", c) }); } if (h == null || h.Target.Count == 0) l.Add(new[] { "3", "!threats", "no attack figures right now", "" }); return l;
        }
        internal static List<string[]> Go(string id, string[] a, Toolkit.Run r)
        {
            if (No6(id, a)) return new List<string[]> { new[] { "1", "This PC has no IPv6", "it has no IPv6 address of its own, so nothing was asked", "Most of the internet still answers over IPv4: try the name or the IPv4 address." } };
            if (id == "games") return Games.BuiltIn().Where(z => !z.Soon).Select(z => new[] { "3", z.Name, z.Id, z.Note.Replace(" until Find my match server finds yours", "") }).ToList();
            if (id == "game") return Play(a.Length > 0 ? a[0] : "", r); if (id == "world") return World(r);
            if (id == "dest") return Dest(a.Length > 0 ? a[0] : "", a.Length > 1 && a[1] == "journey", r);
            var t = One.Tools2().FirstOrDefault(x => x.Id == id && x.Do != null && Good().Contains(id)); if (t == null) return Bad("there is no tool \"" + id + "\" here"); if (Asks.Contains(id)) Online.Start();
            var b = new string[Math.Max(5, t.Inputs.Length)]; for (int i = 0; i < b.Length; i++) b[i] = i < a.Length ? a[i] ?? "" : ""; return t.Do(b, r);
        }
    }
    static class ToolsProgram
    {
        // the texts were written for Windows. What they say about the thing measured holds here too; where to click in Windows doesn't, so that advice is left out
        static readonly string[][] Say = { new[] { "C:\\certs\\server.cer", "/home/you/server.pem" }, new[] { "C:\\Downloads\\setup.exe", "~/Downloads/file.iso" }, new[] { "Tip: Shift + right-click the file in Explorer › Copy as path.", "In a terminal: am, the tool, then the file's name." }, new[] { "Shift + right-click the file in Explorer › Copy as path.", "In a terminal: am, the tool, then the file's name." }, new[] { "Windows' trusted roots", "this system's trusted roots" }, new[] { "Windows' own stores", "this system's own store" }, new[] { "a root Windows trusts", "a root this system trusts" }, new[] { "a chain Windows trusts", "a chain this system trusts" }, new[] { "trusted by Windows", "trusted by this system" }, new[] { "Trusted by Windows", "Trusted by this system" }, new[] { "(as Windows built the chain)", "(as this system built the chain)" }, new[] { "msftconnecttest.com (as Windows does)", "msftconnecttest.com" }, new[] { "Windows error", "error" }, new[] { "Windows trusts it", "This system trusts it" }, new[] { " (Settings › Privacy & online lookups)", "" }, new[] { " as Windows shows it", "" }, new[] { "Windows itself", "the system itself" } };
        internal static string[] Linux(string[] r)
        {
            var x = r.Concat(new[] { "", "", "", "" }).Take(4).ToArray(); for (int i = 1; i < 4; i++) { x[i] = x[i] ?? ""; foreach (var s in Say) x[i] = x[i].Replace(s[0], s[1]); }
            if (x[2].Contains("Windows 10 has no TLS 1.3") || x[1].Contains("(NRPT)") || x[2].StartsWith("Windows didn't share them", StringComparison.Ordinal) || x[2].Contains("Trading page") || x[1] == "Watching") return null; if (x[3].Contains("Windows") && !x[3].Contains("Linux")) x[3] = string.Join(" ", Regex.Split(x[3], @"(?<=[.!?])\s+").Where(s => !s.Contains("Windows"))); return x;
        }
        static string Where() { return string.Join(" < ", new System.Diagnostics.StackTrace().GetFrames().Select(f => f.GetMethod()).Where(m => m != null && m.DeclaringType != null && m.DeclaringType.Namespace == "AdeeboMeter" && m.DeclaringType != typeof(ToolsProgram)).Select(m => m.DeclaringType.Name + "." + m.Name).Take(4)); }
        static readonly object k = new object(); static bool done;
        static void Out(int lv, string n, string v, string adv) { lock (k) { if (done) return; Console.Out.WriteLine(Json.Write(new Dictionary<string, object> { { "level", (double)lv }, { "name", n }, { "value", v }, { "advice", adv } })); Console.Out.Flush(); } }
        static void End(int code) { lock (k) done = true; Environment.Exit(code); }
        // Network Lab's page with this network drawn into it, for the browser. what: "-" as it was left, lan, path, wifi, break
        static int LabPage(string what, string file)
        {
            try
            {
                var m = FullView.M = new Monitor(); Nix.Fill(m); Nix.WifiAnswer = Console.In.ReadToEnd(); lock (m.L) if (Nix.WifiAnswer.Contains("\"yours\":true")) m.Bssid = Nix.MyAp; Func<bool> stop = () => false; var v = new List<string>(); Action<string, string> add = (k, j) => { if (j != null) v.Add("\"" + k + "\":" + j); };
                if (what == "path") { var to = System.Net.IPAddress.Parse("1.1.1.1"); var hops = PathTools.Trace(to, 30, stop); if (hops == null || hops.Count == 0) { Console.WriteLine("no router on the way answered"); return 1; } LabViews.Remember("1.1.1.1", hops, false); } add("lan", LabViews.Lan(m, what == "lan")); add("path", LabViews.Path(m)); if (Nix.WifiAnswer != "") add("wifi", LabViews.Wifi(m).Replace(" \u00b7 20 MHz", "").Replace("\\n \\nchannel", "\\nchannel").Replace("\\n \\nchannel", "\\nchannel"));
                string page = LabLink.PageText(), mark = "/*AM_VIEWS*/null", all = "{\"at\":\"" + DateTime.Now.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + "\"" + string.Concat(v.Select(x => "," + x)) + "}"; if (!page.Contains(mark)) { Console.WriteLine("the page isn't in this program"); return 1; } string q = what == "-" ? "" : what == "break" ? "?mode=break" : "?view=" + what;
                page = page.Replace(mark, all.Replace("<", "\\u003c").Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029")).Replace("location.search.match(", "(location.search||\"" + q + "\").match(").Replace("test(location.search)", "test(location.search||\"" + q + "\")");   /* a file's address loses what follows a "?" on the way to a browser: the page carries it itself */
                Directory.CreateDirectory(Path.GetDirectoryName(file)); string tmp = file + ".new"; File.Delete(tmp); using (var o = new FileStream(tmp, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite })) { var b = new System.Text.UTF8Encoding(false).GetBytes(page); o.Write(b, 0, b.Length); } File.Move(tmp, file, true); return 0;   /* yours alone: it names the devices in your home */
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Net.NetworkInformation.NetworkInformationException) { Console.WriteLine(e.Message); return 1; }
        }
        static int Main(string[] a)
        {
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);   /* a new account has no ~/.local/share yet: without it the app's files would land in whatever folder this was started from */
            Sweep.Old(); if (a.Length == 1 && a[0] == "list") { string none; var l = FullView.Listed(out none); foreach (var t in l) Console.WriteLine(string.Join("\t", t)); if (none != "") { Console.Error.WriteLine("not in the app any more: " + none); return 1; } return 0; }
            if (a.Length > 0 && a[0] == "am") return Am.Go(a.Skip(1).ToArray()); if (a.Length == 3 && a[0] == "lab") return LabPage(a[1], a[2]); if (a.Length == 2 && a[0] == "ask") return Trek.Ask(a[1]); if (a.Length == 1 && a[0] == "allchecks") return Checks.Work(); if (a.Length == 1 && a[0] == "selftest") return Check.Run();
            if (a.Length != 2 || a[0] != "run") { Console.Error.WriteLine("adeebometer-tools list | run <tool> | ask packet_journey | ask all_checks   (the boxes on stdin: [\"example.com\",\"443\"])"); return 2; }
            // AB_TRACE=1: every try to call Windows is said, also one the tool swallows - a "no" that was really a call that isn't there is a wrong answer
            if (Environment.GetEnvironmentVariable("AB_TRACE") == "1") { NativeLibrary.SetDllImportResolver(typeof(ToolsProgram).Assembly, (n, a1, p) => { if (n != "libc") Console.Error.WriteLine("WINDOWS " + n + " " + Where()); return IntPtr.Zero; }); AppDomain.CurrentDomain.FirstChanceException += (o, e) => { if (e.Exception is PlatformNotSupportedException || e.Exception is NullReferenceException) Console.Error.WriteLine("WINDOWS " + e.Exception.GetType().Name + " " + Where()); }; }
            var given = Json.Parse(Console.In.ReadToEnd()) as List<object>; var q = given == null ? new string[0] : given.Select(o => Convert.ToString(o, CultureInfo.InvariantCulture)).ToArray();
            return Do(a[1], q, Out, s => { lock (k) if (!done) { Console.Out.WriteLine(Json.Write(new Dictionary<string, object> { { "status", s } })); Console.Out.Flush(); } });
        }
        // how long a tool may take, in seconds: as long as was asked for, and 4 minutes for the rest
        static double Bytes(string[] q) { try { return q.Length > 0 && File.Exists(q[0]) ? new FileInfo(q[0]).Length : 0; } catch (IOException) { return 0; } catch (UnauthorizedAccessException) { return 0; } }
        static double Room(string id, string[] q) { Func<int, double> n = i => { double v; return i < q.Length && double.TryParse(q[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 ? v : 0; }; return 240 + (id == "mtr" ? Math.Min(60, n(1)) * 60 : id == "ping" ? Math.Min(2000, n(1)) * Math.Min(5000, Math.Max(200, n(2))) / 1000 : id == "icmpb" ? Math.Min(1000, n(1)) * 2 : id == "hashf" ? Math.Min(4 * 3600, Bytes(q) / 20e6) : 0); }
        // one tool: each row to put, what it is doing to say
        internal static int Do(string id, string[] q, Action<int, string, string, string> put, Action<string> say)
        {
            var run = new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(Room(id, q)) }; Action<PosixSignalContext> on = c => { c.Cancel = true; run.Stop = true; new Thread(() => { Thread.Sleep(3000); End(0); }) { IsBackground = true }.Start(); };
            using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, on)) using (PosixSignalRegistration.Create(PosixSignal.SIGINT, on))
            {
                new Thread(() => { string was = ""; while (true) { Thread.Sleep(300); string s = run.Status ?? ""; if (s != was) { was = s; say(s); } if (DateTime.UtcNow > run.Deadline) run.Stop = true; if (DateTime.UtcNow > run.Deadline.AddSeconds(10)) { put(2, "Stopped", "it took too long", ""); End(1); } } }) { IsBackground = true }.Start();
                try
                {
                    FullView.M = new Monitor(); Nix.Fill(FullView.M); var rows = FullView.Go(id, q, run) ?? new List<string[]>(); if (rows.Count == 0) put(3, run.Stop ? "Stopped" : "Nothing to show", "", "");
                    foreach (var r in rows) { var x = Linux(r); int lv; if (x != null && DateTime.UtcNow > run.Deadline) x[2] = x[2].Replace("stopped by you", "it took too long"); if (x == null || !int.TryParse(x[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out lv)) continue; if ((lv == 6 || lv == 7) && x[1] == "") put(5, x[2], "", x[3]); else if (lv == 8) put(8, x[1], x[2], x[3]); else put(lv > 3 ? -1 : lv, x[1], x[2], x[3]); }   /* 6, 7: a line in letters of one width; 8: only for Copy */
                }
                catch (Exception e) { while (e.InnerException != null && (e is AggregateException || e is TypeInitializationException)) e = e.InnerException; put(2, "It didn't work", e is DllNotFoundException || e is PlatformNotSupportedException ? "this isn't possible on Linux yet" : e.Message, ""); if (Environment.GetEnvironmentVariable("AB_TRACE") == "1") Console.Error.WriteLine(e); }
                End(Am.Bad ? 1 : 0); return 0;
            }
        }
    }
}
