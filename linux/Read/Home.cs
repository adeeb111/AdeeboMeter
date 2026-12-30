// AdeeboMeter for Linux - what lives on and around this device, every five minutes: AI models and agents, the ad blocker, containers, backups, and the devices of the home.
// What isn't here is not spoken of. Nothing is changed; no question to a model, no command line and no name that was looked up is ever read or kept.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    sealed class Model { public string Name = "", With = ""; public double Mb; public bool Loaded; }
    sealed class Backup { public string Name = "", State = ""; public DateTime Last = DateTime.MinValue; public double Every = double.NaN; }   /* Every: days from one to the next */
    sealed class Device1 { public string Mac = "", Ip = "", Name = "", Kind = "", Net = "", Days = ""; public double First, Last; public int Missed; public bool Here; }   /* Days: the last 72 watched hours, 1 = it was there; First, Last: seconds since 2000 */
    static class Home
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly object k = new object(); static readonly Troubles troubles = new Troubles("home.txt"); static bool begun; static volatile List<Tuple<int, string>> wrong = new List<Tuple<int, string>>(); public static List<Tuple<int, string>> Wrong { get { return wrong; } }
        public static volatile List<Model> Models = new List<Model>(); public static volatile List<string> Agents = new List<string>(); public static volatile string Board = ""; public static volatile string Blocker = ""; public static double BlockerMs = double.NaN; public static bool? Blocks; static int dead; public static volatile List<Backup> Backups = new List<Backup>(); public static volatile bool Looked; static double lookedAt = double.NaN;
        static readonly List<Device1> devices = new List<Device1>(); public static List<Device1> Devices { get { lock (k) return devices.ToList(); } } static long hour = -1; static double asked = double.NaN; static string net = "";
        internal static void ResetForTest() { lock (k) { devices.Clear(); hour = -1; asked = double.NaN; net = ""; dead = 0; begun = false; answered = 0; hadUnit = blockerRead = false; empty = 0; folderAt = double.NaN; folderLast = double.NaN; folderState = "being looked at"; folderBusy = false; Blocks = null; BlockerMs = double.NaN; troubles.Forget(z => true); Blocker = Board = ""; Models = new List<Model>(); Agents = new List<string>(); Backups = new List<Backup>(); wrong = new List<Tuple<int, string>>(); } }
        public static void Look(Engine m)
        {
            if (!begun) { begun = true; troubles.Load(); Load(); } var h = new List<Tuple<int, string>>(); var ports = Ports(Sys.Read("/proc/net/tcp") + "\n" + Sys.Read("/proc/net/tcp6")); Part("ai", () => Ai(ports, h)); Part("names", () => Names1(ports, h)); Part("backups", () => Saved(h)); if (Cfg.Home) Part("devices", () => { string i, key, gw; bool ok; lock (m.L) { i = m.Gone == "" ? m.IfaceId ?? "" : ""; ok = !double.IsNaN(m.GwPing.Last); gw = m.Gateway ?? ""; } if (!ok && gw != "") ok = Table(Sys.Read("/proc/net/arp"), i).ContainsKey(gw);   /* a router that ignores a ping is there all the same */ key = Brain.NetKey ?? ""; if (i != "" && key != "" && key != "offline" && ok) Around(i, key, h); else h.AddRange(wrong.Where(w => w.Item2.Contains(" has been gone since "))); }); wrong = h; Looked = true; lookedAt = Clocks.Up();
        }
        static void Part(string name, Action go) { try { go(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log(name + ": " + e.Message); } }
        static void Say(List<Tuple<int, string>> h, string key, int lv, string text, string over) { h.Add(Tuple.Create(lv, text)); troubles.Is(key, "home", lv, text, over); }

        // ---------- who listens here
        internal static HashSet<int> Ports(string table) { var r = new HashSet<int>(); foreach (var l in table.Split('\n')) { var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int p, c; if (f.Length > 3 && f[3] == "0A" && (c = f[1].LastIndexOf(':')) > 0 && int.TryParse(f[1].Substring(c + 1), NumberStyles.HexNumber, C, out p)) r.Add(p); } return r; }
        // a small answer of a program on this device; null = none. At most 512 KB and 4 seconds, whoever stands behind the port
        internal static string Get(int port, string path)
        {
            try { using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveTimeout = 2000, SendTimeout = 2000 }) { if (!s.ConnectAsync(IPAddress.Loopback, port).Wait(800)) return null; s.Send(Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.0\r\nHost: localhost\r\n\r\n")); var m = new MemoryStream(); var b = new byte[16384]; int n; var t = Stopwatch.StartNew(); while ((n = s.Receive(b)) > 0) { m.Write(b, 0, n); if (m.Length > 512000 || t.ElapsedMilliseconds > 4000) return null; } string x = Encoding.UTF8.GetString(m.ToArray()); int i = x.IndexOf("\r\n\r\n", StringComparison.Ordinal); return i < 0 || x.IndexOf(" 200", StringComparison.Ordinal) != 8 ? null : x.Substring(i + 4); } } catch (AggregateException) { return null; } catch (SocketException) { return null; }
        }

        // ---------- AI: which model is loaded, whether it fits, the agents that run, and a board made for it
        static object Of(object o, string key) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(key, out v) ? v : null; }
        internal static List<Model> Ollama(string tags, string ps) { var on = new Dictionary<string, double>(StringComparer.Ordinal); foreach (var m in (Of(Json.Parse(ps ?? ""), "models") as List<object> ?? new List<object>()).Take(20)) on[Vitals.Clean(Of(m, "name") as string)] = (Of(m, "size") as double? ?? 0) / 1048576; var r = on.Select(z => new Model { Name = z.Key, With = "Ollama", Mb = z.Value, Loaded = true }).ToList(); foreach (var m in (Of(Json.Parse(tags ?? ""), "models") as List<object> ?? new List<object>()).Take(60)) { string n = Vitals.Clean(Of(m, "name") as string); if (n != "" && !on.ContainsKey(n)) r.Add(new Model { Name = n, With = "Ollama", Mb = (Of(m, "size") as double? ?? 0) / 1048576 }); } return r; }
        internal static readonly string[] Known = { "ollama", "llama-server", "llama-cli", "localai", "open-webui", "openclaw", "hermes-agent", "n8n", "langflow", "flowise", "autogpt", "aider", "goose", "claude", "codex", "whisper-server", "wyoming-whisper", "wyoming-piper", "piper", "mindbot" };
        internal static List<string> AgentsIn(List<Prog> l) { return l.Where(p => Known.Any(z => p.Name.Equals(z, StringComparison.OrdinalIgnoreCase) || p.Main.Equals(z, StringComparison.OrdinalIgnoreCase) || z.Length >= 5 && p.Name.StartsWith(z, StringComparison.OrdinalIgnoreCase))).Select(p => p.Name).Distinct().ToList(); }
        static void Ai(HashSet<int> ports, List<Tuple<int, string>> h)
        {
            var l = new List<Model>(); if (ports.Contains(11434)) { string tags = Get(11434, "/api/tags"); if (tags != null) l.AddRange(Ollama(tags, Get(11434, "/api/ps"))); } foreach (var s in new[] { Tuple.Create(8080, "llama.cpp"), Tuple.Create(1234, "LM Studio") }) if (ports.Contains(s.Item1)) foreach (var m in (Of(Json.Parse(Get(s.Item1, "/v1/models") ?? ""), "data") as List<object> ?? new List<object>()).Take(20)) { string n = Vitals.Clean(Of(m, "id") as string); if (n != "") l.Add(new Model { Name = n.Substring(n.LastIndexOf('/') + 1), With = s.Item2, Loaded = true }); } Models = l; Agents = AgentsIn(Programs.Now);
            Board = Sys.Dirs("/dev").Any(d => Path.GetFileName(d).StartsWith("hailo", StringComparison.Ordinal)) ? "Hailo, ready" : Sys.Dirs("/sys/bus/pci/devices").Any(d => Sys.Read(d.Substring(Cfg.Root.Length) + "/vendor").Trim() == "0x1e60") ? "Hailo, but its driver isn't loaded" : Sys.Dirs("/dev").Any(d => Path.GetFileName(d).StartsWith("apex_", StringComparison.Ordinal)) ? "Coral, ready" : "";
            var on = l.Where(m => m.Loaded && m.Mb > 0).OrderByDescending(m => m.Mb).FirstOrDefault(); var v = Habits.Last; double swapping = v == null ? double.NaN : v[Vital.At("swapping")], slowed = v == null ? double.NaN : v[Vital.At("slowed")]; var body = Engine.LastBody; double total = body == null ? double.NaN : body.MemMb; Why = on == null ? "" : on.Mb > total * 0.9 ? "It is bigger than this device's memory (" + Gb(on.Mb) + " of " + Gb(total) + "), so parts of it are read from the drive again and again: a smaller one is many times faster." : swapping > 20 ? "Memory is short, so Linux keeps moving it to the drive and back." : slowed > 0 ? "The device slows itself down: heat or its power supply." : "It fits, and runs on the processor. A small model is the only faster way here.";
            if (on != null && on.Mb > total * 0.9) Say(h, "ai:big", 1, "The AI model " + on.Name + " is too big for this device: it needs " + Gb(on.Mb) + " and there are " + Gb(total) + ".", "The AI model fits again."); else troubles.Done(z => z == "ai:big");
        }
        public static volatile string Why = ""; static string Gb(double mb) { return (mb / 1024).ToString("0.0", C) + " GB"; }

        // ---------- the ad blocker: when it dies, the whole home "has no internet"
        static readonly string[][] blockers = { new[] { "pihole-FTL", "Pi-hole", "pihole-FTL" }, new[] { "AdGuardHome", "AdGuard Home", "AdGuardHome" }, new[] { "blocky", "Blocky", "blocky" }, new[] { "technitium", "Technitium", "dns" } };
        internal static int TestPort = 53;
        // asks this device's own name server: how long, and whether it gave an address one can go to. NaN: no answer
        internal static double Ask(string name, out bool real)
        {
            real = false; var q = NamesQ(name); try { using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) { var t = Stopwatch.StartNew(); s.Connect(IPAddress.Loopback, TestPort); s.Send(q); var b = new byte[4096]; while (true) { int left = 2500 - (int)t.ElapsedMilliseconds; if (left <= 0 || !s.Poll(left * 1000, SelectMode.SelectRead)) return double.NaN; int n = s.Receive(b); if (n < 12 || b[0] != q[0] || b[1] != q[1]) continue; real = (b[3] & 15) == 0 && Address(b, n);   /* a refusal is an answer too: whoever refuses isn't dead */ return t.Elapsed.TotalMilliseconds; } } } catch (SocketException) { return double.NaN; }
        }
        internal static bool Private(IPAddress a) { var b = a.GetAddressBytes(); return b.Length == 4 && (b[0] == 10 || b[0] == 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 169 && b[1] == 254); }   /* a blocker may send ads to itself */
        static byte[] NamesQ(string name) { return Names.Question(name, (ushort)RandomNumberGenerator.GetInt32(65536)); }
        static bool Address(byte[] b, int n) { int left = b[6] << 8 | b[7], p = 12; string s; p = Dns1.Skip(b, n, p) + 4; for (; left > 0 && p < n; left--) { p = Dns1.Skip(b, n, p); if (p + 10 > n) return false; int type = b[p] << 8 | b[p + 1], len = b[p + 8] << 8 | b[p + 9]; p += 10; if (type == 1 && len == 4 && p + 4 <= n) { s = b[p] + "." + b[p + 1] + "." + b[p + 2] + "." + b[p + 3]; if (s != "0.0.0.0" && !Private(IPAddress.Parse(s))) return true; } p += len; } return false; }
        static void Names1(HashSet<int> ports, List<Tuple<int, string>> h)
        {
            var one = blockers.FirstOrDefault(b => Programs.Now.Any(p => p.Name.Equals(b[0], StringComparison.OrdinalIgnoreCase) || p.Main.StartsWith(b[0], StringComparison.OrdinalIgnoreCase))); if (!blockerRead) { blockerRead = true; var r = Store.Read("blocker.txt").FirstOrDefault(); if (r != null && r.Length == 3 && double.TryParse(r[1], NumberStyles.Float, C, out answered)) { Blocker = r[0]; hadUnit = r[2] == "unit"; } }
            if (one != null && Blocker != one[1]) { Blocker = one[1]; answered = 0; dead = 0; } if (Blocker == "") return; double now = Sec;   /* once it answered it stays known: a dead one isn't among the programs any more, not even after a restart */
            if (one == null && (hadUnit && !Unit(Blocker) || answered == 0 || now - answered > 3 * 86400)) { Blocker = ""; Blocks = null; BlockerMs = double.NaN; answered = 0; dead = 0; Store.Delete("blocker.txt"); troubles.Forget(z => z.StartsWith("names:", StringComparison.Ordinal)); return; }   /* taken away */
            bool real, bad; double ms = Ask("example.com", out real); if (double.IsNaN(ms)) ms = Ask("cloudflare.com", out real); BlockerMs = ms; bool line = Engine.LineFine; if (!double.IsNaN(ms)) { dead = 0; bool unit = Unit(Blocker); if (now - answered > 3600 || unit != hadUnit) { answered = now; hadUnit = unit; Store.Write("blocker.txt", new[] { new[] { Blocker, now.ToString("0", C), unit ? "unit" : "-" } }); } double ad = Ask("doubleclick.net", out bad); Blocks = real && !double.IsNaN(ad) ? !bad : (bool?)null; troubles.Done(z => z.StartsWith("names:", StringComparison.Ordinal)); return; } if (!line) { troubles.Stay("names:dead"); return; }
            if (answered > 0 && ++dead >= 2 || troubles.On("names:dead")) Say(h, "names:dead", 2, Blocker + " doesn't answer any more. Every device that uses it finds no website now.", Blocker + " answers again.");   /* one that never answered here has its own address or port: that says nothing */
        }
        static double answered; static bool hadUnit, blockerRead; static bool Unit(string name) { var b = blockers.First(z => z[1] == name); return new[] { "/etc/systemd/system", "/usr/lib/systemd/system", "/lib/systemd/system" }.Any(d => Sys.Dirs(d).Any(f => Path.GetFileName(f) == b[2] + ".service")); }

        // ---------- backups: the timers of the usual programs, and a folder named in the settings
        static readonly Regex tools = new Regex(@"backup|restic|borg|timeshift|rsnapshot|duplicat|duplicity|kopia|snapper|btrbk|rclone|sanoid", RegexOptions.IgnoreCase), others = new Regex(@"check|prune|clean|forget|scrub|verify|compact|boot", RegexOptions.IgnoreCase);   /* others: they look after backups, they make none */
        internal static List<Backup> Timers(string text)
        {
            var r = new List<Backup>(); string id = "", last = "", next = ""; Action end = () => { if (tools.IsMatch(id) && !others.IsMatch(id) && !id.StartsWith("dpkg-", StringComparison.Ordinal)) { var b = new Backup { Name = id.Replace(".timer", ""), State = "no run known since this device started" }; DateTime t; var m = Regex.Match(last, @"(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)"); if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", C, DateTimeStyles.None, out t)) { b.Last = t; b.State = "ran"; DateTime z; m = Regex.Match(next, @"(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)"); if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", C, DateTimeStyles.None, out z) && z > t) b.Every = (z - t).TotalDays; } r.Add(b); } id = last = next = ""; };
            foreach (var l in (text ?? "").Split('\n')) { if (l.Trim() == "") { end(); continue; } if (l.StartsWith("Id=", StringComparison.Ordinal)) id = l.Substring(3).Trim(); else if (l.StartsWith("LastTriggerUSec=", StringComparison.Ordinal)) last = l.Substring(16); else if (l.StartsWith("NextElapseUSecRealtime=", StringComparison.Ordinal)) next = l.Substring(23); } end(); return r;
        }
        internal static Func<string> AskTimers = () => Tool.Ask("systemctl", 10000, "show", "*.timer", "--no-pager", "--property=Id,LastTriggerUSec,NextElapseUSecRealtime");
        // the newest thing in a folder, by when it came onto this drive. all: every file was looked at
        internal static double Newest(string dir, out bool all) { double best = double.NaN; int n = 0; all = true; foreach (var f in Directory.EnumerateFileSystemEntries(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 7, IgnoreInaccessible = true, AttributesToSkip = 0 })) { if (Path.GetFileName(f) == "lost+found") continue; if (++n > 20000) { all = false; break; } double t = Sys.Changed(f); if (!(best > t)) best = t; } return best; }
        // a backup drive can sleep, hang or be away: it is looked at once an hour, by someone else than the one who watches the heat
        static double folderAt = double.NaN, folderLast = double.NaN; static volatile string folderState = "being looked at"; static volatile bool folderBusy; static int empty;
        static void Folder(string dir)
        {
            double up = Clocks.Up(); if (folderBusy) { if (up - folderAt > 900) folderState = "its drive doesn't answer"; return; } if (up - folderAt < 3600) return; folderAt = up; folderBusy = true; new Thread(() => { try { bool all; double t = Newest(dir, out all) - 946684800; bool old = !(Sec - t < 8 * 86400); lock (k) folderLast = !all && old ? double.NaN : t; folderState = double.IsNaN(t) ? "nothing in it" : !all && old ? "too many files to find the newest" : "newest file"; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { lock (k) folderLast = double.NaN; folderState = "it can't be read"; } finally { folderBusy = false; } }) { IsBackground = true, Name = "backups" }.Start();
        }
        internal static void Saved(List<Tuple<int, string>> h)
        {
            string text = AskTimers(); var l = Timers(text); var failed = Host.Now.Failed ?? new List<Unit>(); foreach (var b in l) if (failed.Any(u => u.Id == b.Name + ".service")) b.State = "failed"; string dir = Cfg.BackupFolder; if (dir != "") { Folder(Cfg.Root + dir); double t; lock (k) t = folderLast; l.Add(new Backup { Name = dir, State = folderState, Last = double.IsNaN(t) ? DateTime.MinValue : Clocks.At(0, t).ToLocalTime() }); }
            Backups = l; bool lost = dir != "" && (folderState == "nothing in it" || folderState == "it can't be read" || folderState == "its drive doesn't answer"); empty = lost ? empty + 1 : 0; if (lost && (empty >= 3 || troubles.On("backup-folder"))) Say(h, "backup-folder", 1, "The backup folder " + dir + ": " + folderState + (Regex.IsMatch(dir, "^/(home|root)(/|$)") ? ". A service can't look into home folders: name one outside /home." : ". Is its drive connected?"), "The backup folder " + dir + " can be read again."); else if (dir != "" && folderState != "being looked at" && !lost) troubles.Done(z => z == "backup-folder");
            if (!Clocks.Known) return; var fresh = new HashSet<string>(); foreach (var b in l) { double d = b.Last == DateTime.MinValue ? double.NaN : (DateTime.Now - b.Last).TotalDays; string key = "backup:" + b.Name; if (double.IsNaN(d)) { troubles.Stay(key); continue; } if (!(d > Math.Max(8, double.IsNaN(b.Every) ? 0 : b.Every * 1.3))) { fresh.Add(key); continue; } Say(h, key, 1, "The last backup (" + b.Name + ") is " + Math.Floor(d).ToString("0", C) + " days old.", "There is a new backup (" + b.Name + ")."); }
            troubles.Done(fresh.Contains); if (!string.IsNullOrWhiteSpace(text)) troubles.Forget(z => z.StartsWith("backup:", StringComparison.Ordinal) && !l.Any(b => "backup:" + b.Name == z));   /* a date nobody could read is no new backup */
        }

        // ---------- the devices of the home. Known are those this device talks to, and those that say what they are when everyone is asked once ("who prints, who plays?").
        // The network is never scanned. A known one gets one empty packet: Linux itself then finds out whether its address is still there
        internal static Dictionary<string, string> Table(string arp, string iface) { var r = new Dictionary<string, string>(StringComparer.Ordinal); foreach (var l in arp.Split('\n').Skip(1)) { var c = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (c.Length >= 6 && c[5] == iface && c[2] != "0x0" && c[3] != "00:00:00:00:00:00") r[c[0]] = c[3].ToLowerInvariant(); } return r; }
        internal static bool Random(string mac) { int b; return mac.Length > 2 && int.TryParse(mac.Substring(0, 2), NumberStyles.HexNumber, C, out b) && (b & 2) != 0; }   /* a phone that makes up its address: it comes and goes, and that is nobody's trouble */
        internal static bool Always(Device1 d, double now) { return !Random(d.Mac) && now - d.First > 3 * 86400 && d.Days.Length >= 72 && d.Days.Count(z => z == '1') >= 69; }
        internal static Func<string, Dictionary<string, string[]>> Hear = iface => Dns1.Around(iface, 2500); internal static Action<List<string>> Knock = l => { using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) foreach (var ip in l) { try { s.SendTo(new byte[1], new IPEndPoint(IPAddress.Parse(ip), 9)); } catch (SocketException) { } Thread.Sleep(20); } Thread.Sleep(9000); };
        // only what stands in one place is ever reported gone. A phone, a laptop or something that never said what it is may go where it likes
        static bool Stands(Device1 d, double now) { return d.Kind == "printer" || d.Kind == "camera" || d.Kind == "speaker" || d.Kind == "lamp bridge" || d.Kind == "smart device" || d.Kind == "file server" && now - d.First > 14 * 86400; }
        internal static string Called(Device1 d) { string kind = d.Kind == "" ? "device" : d.Kind; return "The " + kind + (d.Name != "" ? " \"" + d.Name + "\"" : "") + " (" + d.Ip + ")"; }
        static double Sec { get { return Clocks.Seconds(Clocks.Utc()); } }
        internal static void Around(string iface, string key, List<Tuple<int, string>> h)
        {
            if (!Clocks.Known) return; double now = Sec; lock (k) { if (key != net) { net = key; hour = -1; } } var heard = new Dictionary<string, string[]>(); if (double.IsNaN(asked) || Clocks.Up() - asked > 3600) { asked = Clocks.Up(); heard = Hear(iface); }
            List<Device1> mine; lock (k) mine = devices.Where(d => d.Net == key).ToList(); if (mine.Count > 0) Knock(mine.Select(d => d.Ip).Concat(heard.Keys).Distinct().Take(250).ToList()); var t = Table(Sys.Read("/proc/net/arp"), iface); bool turn; lock (k)
            {
                foreach (var a in t) { string mac = a.Value; var d = devices.FirstOrDefault(z => z.Mac == mac && z.Net == key); if (d == null) { if (devices.Count >= 200) { var old = devices.OrderBy(z => z.Last).First(); devices.Remove(old); } devices.Add(d = new Device1 { Mac = mac, Net = key, First = now, Ip = a.Key }); } d.Ip = a.Key; string[] w; if (heard.TryGetValue(a.Key, out w)) { if (w[0] != "") d.Name = w[0]; if (w[1] != "") d.Kind = w[1]; } }
                var there = new HashSet<string>(t.Values); long hr = (long)(now / 3600); turn = hr != hour; if (mine.Count > 0 && t.Count == 0) return;   /* nobody at all: that is this device's own trouble, not theirs */
                foreach (var d in devices.Where(z => z.Net == key)) { d.Here = there.Contains(d.Mac); if (d.Here) { d.Last = now; d.Missed = 0; } else d.Missed++; if (turn) { d.Days += d.Here ? "1" : "0"; if (d.Days.Length > 72) d.Days = d.Days.Substring(d.Days.Length - 72); } else if (d.Here && d.Days.EndsWith("0", StringComparison.Ordinal)) d.Days = d.Days.Substring(0, d.Days.Length - 1) + "1"; } hour = hr; devices.RemoveAll(z => now - z.Last > 30 * 86400);
            }
            var gone = new HashSet<string>(); foreach (var d in Devices.Where(z => z.Net == key && !z.Here)) { string id = "dev:" + d.Mac; if (now - d.Last > 14 * 86400) { troubles.Forget(z => z == id); continue; } if (d.Missed < 3 || !(Always(d, now) && Stands(d, now)) && !troubles.On(id)) continue; gone.Add(id); var since = Clocks.At(0, d.Last).ToLocalTime(); Say(h, id, 1, Called(d) + " has been gone since " + since.ToString(since.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", C) + ", or it has a new address.", Called(d) + " is back."); } troubles.Done(z => z.StartsWith("dev:", StringComparison.Ordinal) && !gone.Contains(z) && !Devices.Any(d => "dev:" + d.Mac == z && (d.Net != key || !d.Here && d.Missed < 3))); if (turn) Save();
        }
        static void Save() { Store.Write("devices.txt", Devices.Select(d => new[] { d.Mac, d.Ip, d.Net, d.Name, d.Kind, d.First.ToString("0", C), d.Last.ToString("0", C), d.Days }).ToList()); }
        static void Load() { lock (k) { foreach (var r in Store.Read("devices.txt")) { double a, b; if (r.Length == 8 && double.TryParse(r[5], NumberStyles.Float, C, out a) && double.TryParse(r[6], NumberStyles.Float, C, out b) && !devices.Any(d => d.Mac == r[0] && d.Net == r[2])) devices.Add(new Device1 { Mac = r[0], Ip = r[1], Net = r[2], Name = r[3], Kind = r[4], First = a, Last = b, Days = new string(r[7].Where(z => z == '0' || z == '1').ToArray()) }); } } }

        // ---------- the question
        static object When(double sec) { return Clocks.At(0, sec).ToLocalTime().ToString("yyyy-MM-dd HH:mm", C); }
        static Dictionary<string, object> Map(params object[] a) { var d = new Dictionary<string, object>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1]; return d; }
        internal static Dictionary<string, object> Tell()
        {
            if (!Looked) return Map("summary", Cfg.Deep ? "Not looked yet: that takes about five minutes after the start." : "Looking deeper into the device is off in the settings (deep_checks)."); var w = wrong; double now = Sec; var dev = Devices.Where(d => d.Net == net).OrderByDescending(d => d.Here).ThenBy(d => d.Name == "" ? 1 : 0).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList(); var boxes = Programs.Now.Where(p => p.Kind == "container").ToList(); var on = Models.Where(m => m.Loaded).ToList(); var s = new List<string>();
            s.AddRange(w.OrderByDescending(z => z.Item1).Select(z => z.Item2)); if (Cfg.Home && dev.Count > 0) s.Add(dev.Count(d => d.Here) + " of " + dev.Count + " known devices are here."); if (Blocker != "" && !double.IsNaN(BlockerMs)) s.Add(Blocker + " answers (" + BlockerMs.ToString("0", C) + " ms)" + (Blocks == true ? " and blocks." : Blocks == false ? ", but lets ads through." : ".")); if (on.Count > 0) s.Add("AI model loaded: " + string.Join(", ", on.Select(m => m.Name)) + "."); if (boxes.Count > 0) s.Add(boxes.Count == 1 ? "1 container runs." : boxes.Count + " containers run."); if (Backups.Count == 0) s.Add("No backup program that is known here: whether there is a backup isn't known.");
            var r = Map("summary", string.Join(" ", s), "measured_seconds_ago", double.IsNaN(lookedAt) ? null : (object)Math.Round(Clocks.Up() - lookedAt), "devices", dev.Select(d => (object)Map("name", d.Name == "" ? null : d.Name, "kind", d.Kind == "" ? null : d.Kind, "address", d.Ip, "here", d.Here, "last_seen", When(d.Last), "known_since", When(d.First), "always_on", Always(d, now), "here_pct_of_3_days", d.Days == "" ? null : (object)Math.Round(100.0 * d.Days.Count(z => z == '1') / d.Days.Length))).ToList(), "backups", Backups.Select(b => (object)Map("name", b.Name, "state", b.State, "last", b.Last == DateTime.MinValue ? null : b.Last.ToString("yyyy-MM-dd HH:mm", C))).ToList());
            if (Blocker != "") r["ad_blocker"] = Map("name", Blocker, "answers", !double.IsNaN(BlockerMs), "ms", double.IsNaN(BlockerMs) ? null : (object)Math.Round(BlockerMs), "blocks", Blocks == null ? null : (object)Blocks.Value); if (Models.Count > 0 || Agents.Count > 0 || Board != "") r["ai"] = Map("models", Models.Select(m => (object)Map("name", m.Name, "with", m.With, "loaded", m.Loaded, "size_mb", m.Mb > 0 ? (object)Math.Round(m.Mb) : null)).ToList(), "how_it_runs", Why, "programs", Agents.Select(a => (object)a).ToList(), "board", Board == "" ? null : Board); if (boxes.Count > 0) r["containers"] = boxes.Select(p => (object)Map("id", p.Name, "main_program", p.Main, "processor_pct", Math.Round(p.Cpu, 1), "memory_mb", Math.Round(p.Mb), "running_since", p.Since.ToString("yyyy-MM-dd HH:mm", C))).ToList(); return r;
        }
    }

    // who is around says what it is, when asked in the way every printer, TV and speaker knows (mDNS): one question to everyone, an hour apart
    static class Dns1
    {
        internal static int Skip(byte[] b, int n, int p) { while (p < n) { int l = b[p]; if (l == 0) return p + 1; if ((l & 0xC0) == 0xC0) return p + 2; p += l + 1; } return n; }
        internal static List<string> Labels(byte[] b, int n, int p) { var r = new List<string>(); int hops = 0; while (p < n && hops < 20 && r.Count < 20) { int l = b[p]; if (l == 0) break; if ((l & 0xC0) == 0xC0) { if (p + 1 >= n) break; p = (l & 0x3F) << 8 | b[p + 1]; hops++; continue; } if (p + 1 + l > n) break; r.Add(Vitals.Clean(Encoding.UTF8.GetString(b, p + 1, l))); p += l + 1; } return r; }
        static readonly string[][] kinds = { new[] { "_ipp", "printer" }, new[] { "_printer", "printer" }, new[] { "_pdl-datastream", "printer" }, new[] { "_googlecast", "TV or speaker" }, new[] { "_airplay", "TV or speaker" }, new[] { "_raop", "TV or speaker" }, new[] { "_sonos", "speaker" }, new[] { "_hap", "smart device" }, new[] { "_hue", "lamp bridge" }, new[] { "_smb", "file server" }, new[] { "_adisk", "file server" }, new[] { "_rtsp", "camera" }, new[] { "_workstation", "computer" }, new[] { "_ssh", "computer" } };
        // one answer: what it is called and what it is. The first kind in the list wins: a printer that also shares files is a printer
        internal static void Read(byte[] b, int n, ref string name, ref int kind)
        {
            if (n < 12 || (b[2] & 0x80) == 0) return; int p = 12, q = b[4] << 8 | b[5], a = (b[6] << 8 | b[7]) + (b[8] << 8 | b[9]) + (b[10] << 8 | b[11]); while (q-- > 0 && p < n) p = Skip(b, n, p) + 4; while (a-- > 0 && p < n)
            {
                var l = Labels(b, n, p); p = Skip(b, n, p); if (p + 10 > n) return; int type = b[p] << 8 | b[p + 1], len = b[p + 8] << 8 | b[p + 9]; p += 10; if (p + len > n) return; if (type == 12 && l.Count > 0) { int i = Array.FindIndex(kinds, z => z[0] == l[0]); if (i >= 0) { var who = Labels(b, n, p); if (who.Count > 1 && (kind < 0 || i < kind)) { kind = i; string s = who[0]; int at = s.IndexOf('@'); if (at > 0) s = s.Substring(at + 1); name = s; } } } p += len;
            }
        }
        internal static bool Same(IPAddress a, IPAddress b, IPAddress mask) { var x = a.GetAddressBytes(); var y = b.GetAddressBytes(); var m = mask.GetAddressBytes(); return x.Length == 4 && y.Length == 4 && Enumerable.Range(0, 4).All(i => (x[i] & m[i]) == (y[i] & m[i])); }   /* only who is in this network */
        internal static string Kind(int i) { return i < 0 ? "" : kinds[i][1]; }
        public static Dictionary<string, string[]> Around(string iface, int ms)
        {
            var r = new Dictionary<string, string[]>(StringComparer.Ordinal); try
            {
                var me = NetworkInterface.GetAllNetworkInterfaces().Where(z => z.Name == iface).SelectMany(z => z.GetIPProperties().UnicastAddresses).Where(z => z.Address.AddressFamily == AddressFamily.InterNetwork).Select(z => new { z.Address, z.IPv4Mask }).FirstOrDefault(); if (me == null) return r; using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Bind(new IPEndPoint(me.Address, 0)); s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1); var b = new List<byte> { 0, 0, 0, 0, 0, (byte)kinds.Length, 0, 0, 0, 0, 0, 0 }; foreach (var x in kinds) { foreach (var part in new[] { x[0], "_tcp", "local" }) { b.Add((byte)part.Length); b.AddRange(Encoding.ASCII.GetBytes(part)); } b.Add(0); b.AddRange(new byte[] { 0, 12, 0x80, 1 }); }
                    s.SendTo(b.ToArray(), new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353)); var t = Stopwatch.StartNew(); var got = new Dictionary<string, KeyValuePair<string, int>>(StringComparer.Ordinal); var buf = new byte[9000]; while (t.ElapsedMilliseconds < ms && got.Count < 200) { if (!s.Poll((int)Math.Max(0, ms - t.ElapsedMilliseconds) * 1000, SelectMode.SelectRead)) break; EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n = s.ReceiveFrom(buf, ref from); var its = ((IPEndPoint)from).Address; if (!Same(its, me.Address, me.IPv4Mask)) continue; string ip = its.ToString(); KeyValuePair<string, int> had; if (!got.TryGetValue(ip, out had)) had = new KeyValuePair<string, int>("", -1); string name = had.Key; int kind = had.Value; Read(buf, n, ref name, ref kind); got[ip] = new KeyValuePair<string, int>(name, kind); } foreach (var x in got) r[x.Key] = new[] { x.Value.Key, Kind(x.Value.Value) };
                }
            }
            catch (SocketException) { } catch (NetworkInformationException) { } return r;
        }
    }
}
