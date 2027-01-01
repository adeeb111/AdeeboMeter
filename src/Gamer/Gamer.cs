// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== Gaming: games, their servers, and how we measure them
    // Rules: nothing is sent to a game company's servers until the user clicks that game (Cfg.GameIds = consent). Installed games
    // are found by READING the launchers' own install lists. Probes are ICMP echo or a TCP connect (timed, then closed) - never
    // game traffic, never listening. Caps: 8 servers at once (16 on the Gamer preset), 1 probe a second each, MaxServers + 2 probes a second in total.
    sealed class GameServer
    {
        public string Name, Where, Host, Kind = "estimate";   /* Kind: estimate (cloud region the game runs in) / exact (captured or typed) / valve (Valve's list) */
        public int Port;                                       /* 0 = Auto: ICMP, then TCP 443 if ICMP gets no answer; >0 = TCP to this port only; -1 = ICMP only */
        public string Method { get { return Port > 0 ? "TCP " + Port : Port < 0 ? "ICMP" : "Auto"; } }
        public string Key(string game) { return game + "|" + Name; }
    }
    sealed class Game
    {
        public string Id, Name, Color = "#4B5563", Note = "";
        public string[] Exes = Array.Empty<string>();
        public int[] SteamIds = Array.Empty<int>(); public string[] EpicNames = Array.Empty<string>(); public string RiotId;
        public bool Valve, Soon, Custom;
        public List<GameServer> Servers = new List<GameServer>();
    }

    static class Games
    {
        // ---------- built-in list. Regions marked "estimate" measure the public cloud region the game runs in (or the nearest one);
        // the game companies don't publish game-server addresses, and "Find my match server" replaces an estimate with the real one.
        static GameServer Aws(string name, string where, string region) { return new GameServer { Name = name, Where = where, Host = "dynamodb." + region + ".amazonaws.com", Port = 443, Kind = "estimate" }; }
        static List<GameServer> L(params GameServer[] s) { return s.ToList(); }
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1861", Justification = "built once per load; each game owns its arrays")]
        public static List<Game> BuiltIn()
        {
            var na = L(Aws("NA East", "Virginia", "us-east-1"), Aws("NA Central", "Ohio", "us-east-2"), Aws("NA West", "Oregon", "us-west-2"));
            Func<List<GameServer>> world = () => na.Concat(L(Aws("Europe", "Frankfurt", "eu-central-1"), Aws("Europe West", "London", "eu-west-2"), Aws("Brazil", "Sao Paulo", "sa-east-1"), Aws("Asia", "Tokyo", "ap-northeast-1"), Aws("Southeast Asia", "Singapore", "ap-southeast-1"), Aws("India", "Mumbai", "ap-south-1"), Aws("Oceania", "Sydney", "ap-southeast-2"), Aws("Middle East", "Bahrain", "me-south-1"))).ToList();
            return new List<Game> {
                new Game { Id = "valorant", Name = "Valorant", Color = "#E5484D", Exes = new[] { "VALORANT-Win64-Shipping" }, RiotId = "valorant", Servers = world(), Note = "Riot's own network - regions are estimates until Find my match server finds yours." },
                new Game { Id = "league", Name = "League of Legends", Color = "#1F6FEB", Exes = new[] { "League of Legends" }, RiotId = "league_of_legends", Servers = world(), Note = "Riot's own network - regions are estimates." },
                new Game { Id = "cs2", Name = "Counter-Strike 2", Color = "#D29922", Exes = new[] { "cs2" }, SteamIds = new[] { 730 }, Valve = true, Note = "Valve's own server list - real relays, refreshed when you ask." },
                new Game { Id = "dota2", Name = "Dota 2", Color = "#B42318", Exes = new[] { "dota2" }, SteamIds = new[] { 570 }, Valve = true, Note = "Valve's own server list - real relays, refreshed when you ask." },
                new Game { Id = "fortnite", Name = "Fortnite", Color = "#8250DF", Exes = new[] { "FortniteClient-Win64-Shipping" }, EpicNames = new[] { "Fortnite" }, Servers = world(), Note = "Runs in public cloud regions - these are the regions it uses." },
                new Game { Id = "rocketleague", Name = "Rocket League", Color = "#0EA5E9", Exes = new[] { "RocketLeague" }, EpicNames = new[] { "Sugar" }, SteamIds = new[] { 252950 }, Servers = world() },
                new Game { Id = "apex", Name = "Apex Legends", Color = "#C2410C", Exes = new[] { "r5apex", "r5apex_dx12" }, SteamIds = new[] { 1172470 }, Servers = world() },
                new Game { Id = "overwatch", Name = "Overwatch 2", Color = "#E3A008", Exes = new[] { "Overwatch" }, SteamIds = new[] { 2357570 }, Servers = world(), Note = "Blizzard's own data centres - regions are estimates." },
                new Game { Id = "cod", Name = "Call of Duty", Color = "#4B5563", Exes = new[] { "cod" }, SteamIds = new[] { 1938090 }, Servers = world() },
                new Game { Id = "gtaonline", Name = "GTA Online", Color = "#2DA44E", Exes = new[] { "GTA5", "GTA5_Enhanced" }, SteamIds = new[] { 271590, 3240220 }, Servers = world(), Note = "Mostly player-hosted sessions: this shows your path to the region, not to other players." },
                new Game { Id = "gta6", Name = "GTA VI", Color = "#DB2777", Soon = true, Note = "Out on PS5 and Xbox since 19 Nov 2026 - no PC version announced yet." },
                new Game { Id = "roblox", Name = "Roblox", Color = "#64748B", Exes = new[] { "RobloxPlayerBeta" }, Servers = world(), Note = "Roblox's own data centres - regions are estimates." },
                new Game { Id = "marvelrivals", Name = "Marvel Rivals", Color = "#9333EA", Exes = new[] { "Marvel-Win64-Shipping" }, SteamIds = new[] { 2767030 }, Servers = world() },
                new Game { Id = "minecraft", Name = "Minecraft server", Color = "#3FB950", Exes = new[] { "javaw", "Minecraft.Windows" }, Note = "Add your server's address in Edit." } };
        }

        // ---------- the user's own games / servers / edits: games.txt in the data folder (never next to the exe)
        // line format: game|id|name|exe1;exe2   or   server|gameid|name|where|host|port|kind   (fields validated on read)
        static readonly object k = new object();
        static List<Game> all;
        public static string FilePath { get { return Path.Combine(Program.DataDir, "games.txt"); } }
        static readonly Regex HostRx = new Regex(@"^(?=.{1,253}$)([A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)(\.[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$", RegexOptions.CultureInvariant);
        public static bool ValidHost(string h)
        {
            if (string.IsNullOrEmpty(h) || h.Length > 253 || Icmp.OddV4(h)) return false;
            IPAddress ip; if (IPAddress.TryParse(h, out ip)) return h.IndexOf('%') < 0;
            return HostRx.IsMatch(h);
        }
        static string Clean(string s, int max) { s = (s ?? "").Trim(); s = new string(s.Where(c => !char.IsControl(c) && c != '|').ToArray()); return s.Length > max ? s.Substring(0, max) : s; }
        public static List<Game> All
        {
            get
            {
                lock (k)
                {
                    if (all != null) return all;
                    all = BuiltIn();
                    try { if (File.Exists(FilePath)) ApplyFile(File.ReadLines(FilePath).Take(500)); } catch (Exception e) { Program.Log("games: " + e.Message); }
                    // Valve's relay list, plus the servers you added yourself (Edit servers, "My match") - never instead of them
                    foreach (var g in all.Where(x => x.Valve)) { var v = Valve.Cached(); if (v == null) continue; var mine = g.Servers.Where(s => s.Kind == "exact" && !v.Any(z => z.Name == s.Name)).ToList(); g.Servers = mine.Concat(v).ToList(); }
                    return all;
                }
            }
        }
        public static void Reload() { lock (k) all = null; }
        // the file holds whole replacement server lists per edited game, plus custom games
        static void ApplyFile(IEnumerable<string> lines)
        {
            var edited = new HashSet<string>();
            foreach (var raw in lines)
            {
                var f = raw.Split('|');
                if (f[0] == "game" && f.Length >= 4)
                {
                    string id = Clean(f[1], 40).ToLowerInvariant(); if (id.Length == 0 || !id.All(c => char.IsLetterOrDigit(c) || c == '-')) continue;
                    var g = all.FirstOrDefault(x => x.Id == id);
                    if (g == null) { g = new Game { Id = id, Custom = true }; all.Add(g); }
                    string nm = Clean(f[2], 40); if (nm.Length > 0) g.Name = nm; else if (string.IsNullOrEmpty(g.Name)) g.Name = id;   /* a nameless custom game is shown by its id, never null */
                    var ex = f[3].Split(';').Select(x => Clean(x, 60)).Where(x => x.Length > 0 && x.IndexOfAny(Path.GetInvalidFileNameChars()) < 0).Take(4).ToArray();
                    if (ex.Length > 0 || g.Custom) g.Exes = ex;
                }
                else if (f[0] == "server" && f.Length >= 7)
                {
                    string id = Clean(f[1], 40).ToLowerInvariant(); var g = all.FirstOrDefault(x => x.Id == id); if (g == null) continue;
                    string host = Clean(f[4], 253); int port; if (!ValidHost(host) || !int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port < -1 || port > 65535) continue;
                    if (edited.Add(id)) g.Servers = new List<GameServer>();   /* carry-over (100-bug #3): the built-in list is replaced only by a line that's valid - a bad one alone leaves it as it was */
                    if (g.Servers.Count < 12) g.Servers.Add(new GameServer { Name = Clean(f[2], 30), Where = Clean(f[3], 40), Host = host, Port = port, Kind = f[6] == "exact" ? "exact" : f[6] == "valve" ? "valve" : "estimate" });
                }
            }
        }
        // write one game's servers (and its name / programs) back; other games keep what they have
        public static void SaveGame(Game g)
        {
            lock (k)
            {
                try
                {
                    var keep = File.Exists(FilePath) ? File.ReadLines(FilePath).Take(500).Where(l => Keep(l, g.Id)).ToList() : new List<string>();
                    keep.Add("game|" + g.Id + "|" + Clean(g.Name, 40) + "|" + string.Join(";", g.Exes.Select(x => Clean(x, 60))));
                    foreach (var s in g.Servers.Take(12)) keep.Add("server|" + g.Id + "|" + Clean(s.Name, 30) + "|" + Clean(s.Where, 40) + "|" + Clean(s.Host, 253) + "|" + s.Port.ToString(CultureInfo.InvariantCulture) + "|" + s.Kind);
                    string tmp = Program.TmpFor(FilePath); File.WriteAllLines(tmp, keep);
                    Program.ReplaceFile(tmp, FilePath);
                }
                catch (Exception e) { Program.Log("games save: " + e.Message); }
                all = null;
            }
        }
        // bug-hunt L-84: only that game's lines go - a line this version can't read (a comment, a newer kind) is kept as it is
        static bool Keep(string l, string id) { var f = l.Split('|'); return f.Length > 1 ? !string.Equals(f[1], id, StringComparison.OrdinalIgnoreCase) : l.Trim() != ""; }
        public static void Reset(string id)
        {
            lock (k)
            {
                try { if (File.Exists(FilePath)) { var keep = File.ReadLines(FilePath).Take(500).Where(l => Keep(l, id)).ToList(); string tmp = Program.TmpFor(FilePath); File.WriteAllLines(tmp, keep); Program.ReplaceFile(tmp, FilePath); } }
                catch (Exception e) { Program.Log("games reset: " + e.Message); }
                all = null;
            }
        }

        // ---------- consent: the games the user clicked
        static readonly char[] CommaSep = { ',' };
        // hunters17 perf L2: built again only when the setting changed (the gamer tick asks every second); callers get their own copy
        static string monFor; static HashSet<string> monSet = new HashSet<string>();
        public static HashSet<string> Monitored()
        {
            string ids = Cfg.GameIds ?? "";
            lock (CommaSep) { if (!ReferenceEquals(ids, monFor) && ids != monFor) { monSet = new HashSet<string>(ids.Split(CommaSep, StringSplitOptions.RemoveEmptyEntries)); monFor = ids; } return new HashSet<string>(monSet); }
        }
        public static int MonitoredCount() { Monitored(); lock (CommaSep) return monSet.Count; }
        public static void SetMonitored(string id, bool on)
        {
            var m = Monitored(); if (on) m.Add(id); else m.Remove(id);
            Cfg.GameIds = string.Join(",", m.Take(20)); Cfg.Save();
        }
    }

    // ================================================================== which games are installed (read-only, nothing sent)
    static class GameFinder
    {
        static volatile HashSet<string> found; static DateTime at; static volatile bool scanning;
        /* review 1.1.6 U1 #12: the disk scan (an unplugged Steam library, an offline share) runs on a pool thread, never in paint -
           this returns what's known now and calls done when a fresh answer is in */
        public static HashSet<string> Installed(List<Game> games, Action done)
        {
            var f = found;
            if ((f == null || (DateTime.UtcNow - at).TotalMinutes >= 2) && !scanning)
            {
                scanning = true; at = DateTime.UtcNow; var gl = games.ToList();
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { found = Scan(gl); at = DateTime.UtcNow; if (done != null) done(); }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("games installed: " + e.Message); }
                    finally { scanning = false; }
                });
            }
            return f ?? new HashSet<string>();
        }
        static HashSet<string> Scan(List<Game> games)
        {
            var r = new HashSet<string>();
            var steam = SteamApps(); var epic = EpicApps(); var riot = RiotProducts();
            foreach (var g in games)
                if (g.SteamIds.Any(steam.Contains) || g.EpicNames.Any(n => epic.Contains(n)) || (g.RiotId != null && riot.Contains(g.RiotId))) r.Add(g.Id);
            return r;
        }
        static string ReadSmall(string f, int max) { var fi = new FileInfo(f); return fi.Exists && fi.Length <= max && !Storage.OnlineOnly(f) ? File.ReadAllText(f) : ""; }   /* a library in a cloud folder: never downloaded to read its list */
        // Steam: its folder from the user's registry, libraryfolders.vdf for the other libraries, appmanifest_<id>.acf per game
        public static HashSet<int> SteamApps()
        {
            var r = new HashSet<int>();
            try
            {
                string root = null;
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) if (key != null) root = key.GetValue("SteamPath") as string;
                if (string.IsNullOrEmpty(root) || root.Length > 240) return r;
                var libs = new List<string> { root.Replace('/', '\\') };
                string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                foreach (Match m in Regex.Matches(ReadSmall(vdf, 256 * 1024), "\"path\"\\s+\"([^\"]{3,240})\"")) libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase).Take(16))
                {
                    string apps = Path.Combine(lib, "steamapps"); if (!Directory.Exists(apps)) continue;
                    foreach (var f in Directory.EnumerateFiles(apps, "appmanifest_*.acf").Take(2000))
                    {
                        int id; var n = Path.GetFileNameWithoutExtension(f).Substring("appmanifest_".Length);
                        if (int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) r.Add(id);
                    }
                }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException || e is ArgumentException)) throw; }
            return r;
        }
        // Epic: one small JSON .item file per installed game in ProgramData (readable by every user)
        public static HashSet<string> EpicApps()
        {
            var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
                if (!Directory.Exists(d)) return r;
                foreach (var f in Directory.EnumerateFiles(d, "*.item").Take(3000))   /* bug-hunt L-86: room for a big library; still a cap on a folder anyone can fill */
                    foreach (Match m in Regex.Matches(ReadSmall(f, 512 * 1024), "\"AppName\"\\s*:\\s*\"([A-Za-z0-9_.-]{1,80})\"")) r.Add(m.Groups[1].Value);
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; }
            return r;
        }
        // Riot: the client keeps one folder per installed product under ProgramData\Riot Games\Metadata (<product>.live)
        public static HashSet<string> RiotProducts()
        {
            var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "Metadata");
                if (!Directory.Exists(d)) return r;
                foreach (var sub in Directory.EnumerateDirectories(d).Take(50)) { var n = Path.GetFileName(sub); int dot = n.IndexOf('.'); r.Add(dot > 0 ? n.Substring(0, dot) : n); }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; }
            return r;
        }
        // which monitored game is running right now (by its program name)
        public static Game Running(List<Game> games, HashSet<string> monitored)
        {
            try
            {
                // memory hunt 13 Dec: one ProcSnap list (names only, no program opened) every 5 s, not Process.GetProcesses();
                // Process is only the fallback (Mono, Wine), and every Process object is disposed
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var snap = ProcSnap.Recent(4);
                if (snap != null) foreach (var sp in snap) names.Add(sp.Name);
                else foreach (var p in Process.GetProcesses()) using (p) try { names.Add(p.ProcessName); } catch (InvalidOperationException) { }
                // javaw is any Java program (Eclipse, a server...): it counts as Minecraft only when it runs from Minecraft's own Java
                var on = games.Where(g => monitored.Contains(g.Id) && g.Exes.Any(x => names.Contains(x) && (!string.Equals(x, "javaw", StringComparison.OrdinalIgnoreCase) || JavaIsMinecraft()))).ToList();
                if (on.Count < 2) return on.FirstOrDefault();
                // bug-hunt L-85: two monitored games open - the one in front is the one being played
                string front = Front(); var inFront = front == "" ? null : on.FirstOrDefault(g => g.Exes.Any(x => string.Equals(x, front, StringComparison.OrdinalIgnoreCase)));
                return inFront ?? on[0];
            }
            catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; return null; }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        // 24 Nov: the game being played is the window in front - the widget may stay over it (borderless full screen)
        public static bool PlayingInFront()
        {
            var id = GamePing.Me.Playing; if (id == null) return false;
            var g = Games.All.FirstOrDefault(z => z.Id == id); if (g == null) return false;
            string f = Front(); return f != "" && g.Exes.Any(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase));
        }
        // review (perf): asked twice a second while a game runs - the name is kept for the same window and process, and a new
        // one is read from the exe's path (one small handle), not a snapshot of every process on the PC
        static readonly object frontLock = new object(); static IntPtr frontH; static uint frontPid; static string frontName = ""; static DateTime frontAt;
        internal static string Front()
        {
            try
            {
                uint pid; var h = GetForegroundWindow(); if (h == IntPtr.Zero || GetWindowThreadProcessId(h, out pid) == 0) return "";
                lock (frontLock) if (h == frontH && pid == frontPid && (Clock.Mono - frontAt).TotalSeconds < 15) return frontName;   /* 19 Dec (H5-20): read again now and then - Windows reuses window handles and pids */
                string path = Native.ExePath((int)pid), name;
                if (path != "") name = Path.GetFileNameWithoutExtension(path);
                else using (var p = Process.GetProcessById((int)pid)) name = p.ProcessName;   /* Windows wouldn't say (rare): once per window */
                lock (frontLock) { frontH = h; frontPid = pid; frontName = name ?? ""; frontAt = Clock.Mono; }
                return name ?? "";
            }
            catch (Exception e) { if (!(e is ArgumentException || e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; return ""; }
        }
        static bool JavaIsMinecraft()
        {
            foreach (var p in Process.GetProcessesByName("javaw"))
                using (p)
                    try { var f = p.MainModule.FileName ?? ""; if (f.IndexOf("minecraft", StringComparison.OrdinalIgnoreCase) >= 0) return true; }   /* the launcher's own runtime: ...\.minecraft\runtime\... or Minecraft Launcher\runtime */
                    catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is NotSupportedException)) throw; }
            return false;
        }
    }

    // ================================================================== Valve's public server list (CS2, Dota 2)
    // One HTTPS request to Valve's Steam Web API, only when the user clicks a Valve game or presses "Refresh list". Saved in the
    // data folder; read strictly (IPv4 relays and region names only).
    static class Valve
    {
        static string FilePath { get { return Path.Combine(Program.DataDir, "valve-servers.txt"); } }
        public static List<GameServer> Cached()
        {
            try { return File.Exists(FilePath) ? Parse(SafeFile.ReadText(FilePath, 16 << 20)) : null; } catch (IOException) { return null; }   /* hunters17: a 16 MB cap - a swollen cache file can't take the app's memory */
        }
        // GetSDRConfig: "pops": { "iad": { "desc": "Sterling (Washington DC)", "geo": [...], "relays": [ { "ipv4": "1.2.3.4", ... } ] } ... }
        public static List<GameServer> Parse(string json)
        {
            var r = new List<GameServer>();
            if (string.IsNullOrEmpty(json) || json.Length > 2 * 1024 * 1024) return r;
            // each region starts with "<code>": { ... "desc": "...", ... "relays": [ { "ipv4": "..." - fields in any order
            var starts = Regex.Matches(json, "\"([a-z0-9]{2,8})\"\\s*:\\s*\\{");
            for (int i = 0; i < starts.Count && r.Count < 60; i++)
            {
                int from = starts[i].Index, to = i + 1 < starts.Count ? starts[i + 1].Index : json.Length;
                string seg = json.Substring(from, Math.Min(to - from, 6000)), code = starts[i].Groups[1].Value.ToUpperInvariant();
                if (code == "POPS") continue;   /* bug-hunt ML-44: the container of the regions, not a region */
                var d = Regex.Match(seg, "\"desc\"\\s*:\\s*\"([^\"]{1,60})\""); var ip4 = Regex.Match(seg, "\"ipv4\"\\s*:\\s*\"([0-9.]{7,15})\"");
                IPAddress ip; if (!d.Success || !ip4.Success || !IPAddress.TryParse(ip4.Groups[1].Value, out ip) || ip.AddressFamily != AddressFamily.InterNetwork) continue;
                string desc = d.Groups[1].Value; int p = desc.IndexOf('('); string where = p > 0 ? desc.Substring(0, p).Trim() : desc;
                if (!r.Any(x => x.Name == code)) r.Add(new GameServer { Name = code, Where = where, Host = ip.ToString(), Port = -1, Kind = "valve" });
            }
            return r;
        }
        public static string Refresh(int appId)
        {
            if (Policy.NoOnline) return "Online lookups are off on this PC (your IT team's AdeeboMeter.policy) - the saved list is used.";   /* 19 Dec: Valve's list follows online_lookups too */
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://api.steampowered.com/ISteamApps/GetSDRConfig/v1/?appid=" + appId.ToString(CultureInfo.InvariantCulture));
                req.Timeout = 10000; req.ReadWriteTimeout = 10000; req.AllowAutoRedirect = false; req.UserAgent = "AdeeboMeter/" + Program.Version;
                string body;
                using (var resp = (HttpWebResponse)req.GetResponse()) using (var s = resp.GetResponseStream()) using (var rd = new StreamReader(s, Encoding.UTF8))
                {
                    var buf = new char[2 * 1024 * 1024]; int n = 0, got; var rw = System.Diagnostics.Stopwatch.StartNew(); while (n < buf.Length && (got = rd.Read(buf, n, buf.Length - n)) > 0) { n += got; if (rw.ElapsedMilliseconds > 60000) throw new IOException("the list took more than a minute"); }
                    if (n == buf.Length && rd.Read() >= 0) return "Valve's list was bigger than expected - kept the old one.";   /* bug-hunt L-87: never a cut-off copy */
                    body = new string(buf, 0, n);
                }
                var list = Parse(body);
                if (list.Count == 0) return "Valve's list came back without any servers - kept the old one.";
                /* 19 Dec (T179-3): a much shorter list than the one kept is a thin answer, not Valve closing regions - the kept list stays */
                int had = 0; try { if (File.Exists(FilePath)) had = Parse(File.ReadAllText(FilePath)).Count; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
                if (had >= 6 && list.Count < had / 2) return "Valve's list came back with only " + list.Count + " of " + had + " regions - kept the old one. Try again later.";
                SafeFile.WriteText(FilePath, body); Games.Reload();
                return "Got " + list.Count + " Valve regions.";
            }
            catch (Exception e) { if (!(e is WebException || e is IOException || e is UnauthorizedAccessException)) throw; return "Couldn't reach Valve: " + e.Message; }
        }
    }

    // ================================================================== measuring: one sample = one probe
    sealed class GameStat
    {
        // lost game replies: more than a good line loses by chance (Situation.Luck), or half of them
        internal static bool LossReal(int lost, int sent) { return lost >= 2 && lost * 2 >= sent || lost >= Situation.LossAfter && Situation.Luck(lost, sent) <= Situation.LuckNet; }
        internal static string GradeOf(double[] v)
        {
            if (v.Length == 0) return "Waiting"; int lost = v.Count(double.IsNaN); double loss = Loss(v); if (!LossReal(lost, v.Length)) loss = lost <= 1 ? 0 : Math.Min(loss, 1);
            return Grade(Avg(v), Jitter(v), loss);
        }
        public readonly string GameId; public readonly GameServer S;
        readonly List<double> ms = new List<double>(); readonly List<DateTime> at = new List<DateTime>();
        public string Used = "";   /* "ICMP" or "TCP 443" - how it actually answered */
        public volatile string Unreachable = "";   /* T167-3: why it can't be measured right now (no DNS, refused) - "" when it can */
        readonly object k = new object();
        public GameStat(string game, GameServer s) { GameId = game; S = s; }
        public void Add(double v) { lock (k) { ms.Add(v); at.Add(DateTime.Now); if (ms.Count > 900) { ms.RemoveAt(0); at.RemoveAt(0); } } }
        public double[] Recent(int n) { lock (k) return ms.Skip(Math.Max(0, ms.Count - n)).ToArray(); }
        // the newest n samples, but none older than secs: 60 samples are a minute while playing and hours for a slow survey -
        // the card, map, best region and spike rule judge "lately", not a mix of minutes and hours
        public double[] Window(int n, int secs) { lock (k) { var since = DateTime.Now.AddSeconds(-secs); var r = new List<double>(); for (int i = ms.Count - 1; i >= 0 && r.Count < n && at[i] >= since; i--) r.Add(ms[i]); r.Reverse(); return r.ToArray(); } }
        public DateTime LastAt { get { lock (k) return at.Count > 0 ? at[at.Count - 1] : DateTime.MinValue; } }
        public static double Avg(double[] v) { var ok = v.Where(x => !double.IsNaN(x)).ToArray(); return ok.Length == 0 ? double.NaN : ok.Average(); }
        public static double Pct(double[] v, double p) { var ok = v.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToArray(); return ok.Length == 0 ? double.NaN : ok[Math.Min(ok.Length - 1, (int)Math.Ceiling(p * ok.Length) - 1 < 0 ? 0 : (int)Math.Ceiling(p * ok.Length) - 1)]; }
        public static double Jitter(double[] v)
        {
            // 19 Dec (d08b2c36): only replies that really came one after the other are neighbours - a lost one in between breaks the pair
            double s = 0; int n = 0; for (int i = 1; i < v.Length; i++) if (!double.IsNaN(v[i]) && !double.IsNaN(v[i - 1])) { s += Math.Abs(v[i] - v[i - 1]); n++; }
            return n == 0 ? double.NaN : s / n;
        }
        public static double Loss(double[] v) { return v.Length == 0 ? double.NaN : 100.0 * v.Count(double.IsNaN) / v.Length; }
        // Competitive: steady and low; Casual: playable; Laggy: not
        public static string Grade(double avg, double jit, double loss)
        {
            if (double.IsNaN(avg)) return "No reply";
            if (avg <= 60 && (double.IsNaN(jit) || jit <= 5) && loss < 0.5) return "Competitive";
            if (avg <= 100 && (double.IsNaN(jit) || jit <= 15) && loss < 2) return "Casual";
            return "Laggy";
        }
    }
    sealed class Spike { public DateTime T; public string Game, Server, Blame, Busy = "", Hop = ""; public double Ms, Normal; }   /* Busy: what this PC was doing; Hop: where the path jumped (match path recording) */

    sealed class GamePing
    {
        public static readonly GamePing Me = new GamePing();
        readonly Dictionary<string, GameStat> stats = new Dictionary<string, GameStat>();
        public readonly List<Spike> Spikes = new List<Spike>();
        readonly object k = new object();
        string pendingGame; DateTime pendingSince = DateTime.MinValue;   /* round 6 H6-L10 */
        public volatile string Playing;            /* id of the monitored game running now (null = none) */
        public DateTime PlayingSince;
        public volatile GameSession Session, LastSession;   /* the open session (or null) and the one before */
        public void StartSession(Game g, bool manual)
        {
            var s = Session; if (s != null && s.Open) { s.End = DateTime.Now; LastSession = s; }
            var b = Best(g) ?? (g.Servers.Count > 0 ? g.Servers[0] : null);
            var ns = new GameSession { GameId = g.Id, GameName = g.Name, Server = b != null ? b.Name : "-", Start = DateTime.Now, Manual = manual };
            Session = ns;
            // match path recording: the routers on the way, found once (a short trace), then timed every 15 s while the session is open
            if (b != null && Cfg.GameFast) System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    IPAddress ip; if (!IPAddress.TryParse(b.Host, out ip)) ip = (global::AdeeboMeter.Resolve.Addresses(b.Host, 5000) ?? new IPAddress[0]).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);   /* memory hunt 13 Dec: a DNS wait capped at 5 s (Resolve: empty on failure) */
                    if (ip == null) return;
                    var hops = PathTools.Trace(ip, 16, () => !ns.Open || stop).Where(h => h.Ip != "").Take(12).Select(h => h.N + "|" + h.Ip).ToList();
                    ns.SetHops(hops);
                }
                catch (Exception e) { if (!(e is SocketException || e is ArgumentException || e is PingException || e is InvalidOperationException)) throw; }
            });
        }
        public void EndSession()
        {
            var s = Session; if (s != null && s.Open) { s.End = DateTime.Now; LastSession = s; var all = s.All(); if (GameSession.Measured(all)) Moments.GameEnded(s.GameName, s.Start, s.End, all.Count(r => !r.NoGame && (double.IsNaN(r.Game) || r.Game > 150))); }
            Session = null;
        }
        Thread th; volatile bool stop; Monitor mon;
        readonly ManualResetEvent wake = new ManualResetEvent(false);   /* carry-over: Stop wakes the loop out of its 5 s idle sleep, so Join(3000) never times out */
        public double RouterAvg() { var m = mon; return m == null || Cfg.GwSec == 0 ? double.NaN : m.GwPing.Avg(60 / Math.Max(1, Cfg.GwSec)); }
        public static long Ver;   /* goes up with every new sample: the Gamer page repaints only when something changed */
        public static int MaxPerSecond { get { return MaxServers + 2; } }   /* every playing server each second, plus room for the background ones */
        public static int MaxServers { get { return Cfg.GameBgServers >= 5 ? 16 : 8; } }   /* set by the Gamer preset (5 regions watched) - tweaking another row keeps it   // the Gamer preset watches twice as many */

        public void Start(Monitor m) { if (th != null || Policy.NoGamer) return; mon = m; stop = false; wake.Reset(); th = new Thread(Loop) { IsBackground = true, Name = "GamePing" }; th.StartLow(); }
        public void Stop() { stop = true; wake.Set(); var t = th; th = null; if (t != null) t.Join(3000); }
        public GameStat Stat(string game, GameServer s)
        {
            lock (k)
            {
                GameStat st; string key = s.Key(game) + "|" + s.Host + "|" + s.Port;
                if (!stats.TryGetValue(key, out st)) { st = new GameStat(game, s); stats[key] = st; }
                return st;
            }
        }

        // which servers to probe now, and how often (seconds): the game being played - all its servers (up to MaxServers: 8, or 16 on the Gamer preset), every second;
        // otherwise each monitored game's best region, up to Cfg.GameBgServers, every Cfg.GameBgSec
        public List<Tuple<string, GameServer, int>> Plan(List<Game> games, HashSet<string> monitored, string playing)
        {
            var r = new List<Tuple<string, GameServer, int>>();
            // an open match session counts as playing that game (Start session pressed, or the game's exe not spotted)
            var ss = Session; if (playing == null && ss != null && ss.Open) playing = ss.GameId;
            var p = playing == null ? null : games.FirstOrDefault(g => g.Id == playing);
            if (p != null && Cfg.GameFast && monitored.Contains(p.Id))
                foreach (var s in Ranked(p, ss != null && ss.Open && ss.GameId == p.Id ? ss.Server : null).Take(MaxServers)) r.Add(Tuple.Create(p.Id, s, 1));
            if (Cfg.GameBgSec > 0)
                foreach (var g in games.Where(g => monitored.Contains(g.Id) && !g.Soon && g.Servers.Count > 0 && (p == null || g.Id != p.Id || !Cfg.GameFast)))
                {
                    if (r.Count(x => x.Item3 > 1) >= Cfg.GameBgServers) break;   /* background: the best regions, at most GameBgServers - on top of the playing ones, so a match never starves the other games */
                    r.Add(Tuple.Create(g.Id, Best(g) ?? g.Servers[0], Cfg.GameBgSec));
                }
            // a slow survey of every other region (once every 5 minutes each, 30 on Penny) so "best region" compares like with like
            if (Cfg.GameBgSec > 0)
            {
                var have = new HashSet<string>(StringComparer.Ordinal);   /* memory hunt 13 Dec: game|server already planned - a set, not r.Any per server (O(n^2)) */
                foreach (var x in r) have.Add(x.Item1 + "|" + x.Item2.Name);
                foreach (var g in games.Where(g => monitored.Contains(g.Id) && !g.Soon))
                    foreach (var s in g.Servers) if (have.Add(g.Id + "|" + s.Name)) r.Add(Tuple.Create(g.Id, s, SurveySec));
            }
            lock (paceLock) { pace.Clear(); foreach (var t in r) { string key = t.Item1 + "|" + t.Item2.Name; int cur; if (!pace.TryGetValue(key, out cur) || t.Item3 < cur) pace[key] = t.Item3; } }
            return r;
        }
        // the servers in the order worth probing: the session's server, the best region, then the lowest recent average (never list order -
        // a Valve list of 30 relays, or a best region that's 9th in the list, would otherwise never be probed every second)
        // bug-hunt ML-141: worked out at most once every 2 seconds per game (the probe loop and every card's paint ask)
        readonly Dictionary<string, Tuple<DateTime, object>> rankMemo = new Dictionary<string, Tuple<DateTime, object>>();
        T Memo<T>(string key, Func<T> make) where T : class
        {
            lock (rankMemo) { Tuple<DateTime, object> c; if (rankMemo.TryGetValue(key, out c) && (Clock.Mono - c.Item1).TotalSeconds < 2) return (T)c.Item2; }
            var v = make(); lock (rankMemo) { if (rankMemo.Count > 200) rankMemo.Clear(); rankMemo[key] = Tuple.Create(Clock.Mono, (object)v); } return v;
        }
        public List<GameServer> Ranked(Game g, string first) { return new List<GameServer>(Memo("r|" + g.Id + "|" + g.Servers.Count + "|" + (first ?? ""), () => RankedNow(g, first))); }
        List<GameServer> RankedNow(Game g, string first)
        {
            var best = Best(g);
            return g.Servers.OrderBy(s => s.Name == first ? 0 : best != null && s.Name == best.Name ? 1 : 2)
                .ThenBy(s => { double a = GameStat.Avg(Stat(g.Id, s).Window(60, 3600)); return double.IsNaN(a) ? double.MaxValue : a; }).ToList();
        }
        // how often a server is probed right now (seconds): what the session's "fresh" means
        public int PaceOf(string game, string server) { lock (paceLock) { int v; return pace.TryGetValue(game + "|" + server, out v) ? v : 0; } }
        readonly Dictionary<string, int> pace = new Dictionary<string, int>(); readonly object paceLock = new object();
        public static int SurveySec { get { return Cfg.GameBgSec >= 60 ? 1800 : 300; } }   /* Penny (game ping every 60 s) surveys every 30 min   // Penny surveys each region every 30 min */
        // the best region: lowest 7-day average with little loss, from history; before there's history, the lowest recent average
        public GameServer Best(Game g) { var b = Memo("b|" + g.Id + "|" + g.Servers.Count, () => new[] { BestNow(g) }); return b[0]; }
        GameServer BestNow(Game g)
        {
            var week = GameHistory.Week(g.Id);
            GameServer best = null; double score = double.MaxValue;
            foreach (var s in g.Servers)
            {
                double[] w; double sc;
                if (week.TryGetValue(s.Name, out w) && !double.IsNaN(w[0])) sc = w[0] + 20 * w[1] + w[2];   /* avg + 20 x loss% + jitter */
                else { var st = Stat(g.Id, s); var v = st.Window(60, 3600); double a = GameStat.Avg(v); if (double.IsNaN(a)) continue; sc = a + 20 * GameStat.Loss(v) + 1000; }   /* recent-only ranks below a known week */
                if (sc < score) { score = sc; best = s; }
            }
            return best;
        }

        void Loop()
        {
            var due = new Dictionary<string, DateTime>(); bool idle = false; DateTime lastHops = DateTime.MinValue, lastRun = DateTime.MinValue, lastMinute = Clock.Mono;   /* intervals on the clock that never jumps */
            while (!stop)
            {
                try
                {
                    if (wake.WaitOne(idle ? 5000 : 1000)) break;
                    var mon2 = Cfg.Off("gamer") ? new HashSet<string>() : Games.Monitored();   /* Gamer switched off in Settings: no game pings at all */
                    idle = mon2.Count == 0;
                    if (idle) { Playing = null; var os = Session; if (os != null && os.Open) EndSession(); continue; }   /* carry-over: un-monitoring every game ends a session in progress */   /* nothing clicked yet: nothing is sent, and the loop wakes only every 5 s */
                    var games = Games.All;
                    if ((Clock.Mono - lastRun).TotalSeconds >= 5)
                    {
                        lastRun = Clock.Mono;
                        var g = GameFinder.Running(games, mon2); string id = g == null ? null : g.Id;
                        // round 6 H6-L10: from one game to another (two open, alt-tabbing) only after a minute in front - a quick look at
                        // the other one doesn't chop both sessions; a game that closed (or the first one) still counts at once
                        bool swap = id != Playing && id != null && Playing != null;
                        if (swap) { if (pendingGame != id) { pendingGame = id; pendingSince = Clock.Mono; } if ((Clock.Mono - pendingSince).TotalSeconds < 60) id = Playing; }
                        else pendingGame = null;
                        if (id != Playing)
                        {
                            pendingGame = null;
                            Playing = id; PlayingSince = DateTime.Now;
                            var cur = Session;
                            if (g != null && Cfg.GameAuto && (cur == null || !cur.Manual)) StartSession(g, false);
                            else if (g == null && cur != null && !cur.Manual) EndSession();
                        }
                    }
                    var plan = Plan(games, mon2, Cfg.GameAuto ? Playing : null);
                    var now = Clock.Mono; var go = new List<Tuple<string, GameServer, int>>();
                    foreach (var p in plan)
                    {
                        string key = p.Item1 + "|" + p.Item2.Host + "|" + p.Item2.Port; DateTime d;   /* by address, as the stats are: two servers with one name both get probed */
                        if (!due.TryGetValue(key, out d) || d <= now) { go.Add(p); due[key] = now.AddSeconds(p.Item3); }
                        if (go.Count >= MaxPerSecond) break;
                    }
                    // a server whose last probe is still out (a slow DNS answer, a 1.5 s TCP wait) is skipped this second - the pool never piles up
                    var started = new List<Task>();
                    foreach (var p in go)
                    {
                        string bk = p.Item1 + "|" + p.Item2.Host + "|" + p.Item2.Port; lock (inFlight) if (!inFlight.Add(bk)) continue;
                        var pp = p; started.Add(Task.Factory.StartNew(() => { try { ProbeOne(pp.Item1, pp.Item2); } finally { lock (inFlight) inFlight.Remove(bk); } }));
                    }
                    if (started.Count > 0) Task.WaitAll(started.ToArray(), 2500);
                    Evidence(games);
                    var ses = Session; if (ses != null && ses.Open && ses.HopCount > 0 && Cfg.GameBgSec < 60 && (Clock.Mono - lastHops).TotalSeconds >= 15)   /* the routers on the match path: every 15 s (not on Penny) */ { lastHops = Clock.Mono; System.Threading.Tasks.Task.Factory.StartNew(() => ses.TimeHops()); }
                    if ((Clock.Mono - lastMinute).TotalSeconds >= 60) { lastMinute = Clock.Mono; GameHistory.Minute(this, plan); GameHistory.Warm(mon2); }   /* the week verdicts are read here, off the screen's thread */
                }
                catch (Exception e) { Program.Log("gameping: " + e.Message); }
            }
        }
        // one evidence row a second for the open session
        void Evidence(List<Game> games)
        {
            var ss = Session; if (ss == null || !ss.Open || mon == null) return;
            var g = games.FirstOrDefault(z => z.Id == ss.GameId); var srv = g == null ? null : g.Servers.FirstOrDefault(z => z.Name == ss.Server);
            double gm = double.NaN; bool none = true;
            if (srv != null) { var st = Stat(g.Id, srv); int pc = PaceOf(g.Id, srv.Name); if (pc > 0 && (DateTime.Now - st.LastAt).TotalSeconds < pc + 3)   /* fresh for its pace: once a second with GameFast, else the background pace */ { var v = st.Recent(1); if (v.Length > 0) { gm = v[0]; none = false; } } }
            var snap = mon.Latest;
            ss.Add(new GameSession.Sec { T = DateTime.Now, Game = gm, NoGame = none, Router = mon.GwPing.Last, Net = mon.NetPing.Last, Signal = mon.WifiSignal, Down = snap.Down, Up = snap.Up, Cpu = snap.Cpu });
        }
        void ProbeOne(string game, GameServer s)
        {
            var st = Stat(game, s);
            var began = DateTime.Now; string used; double v = Probe(s, out used); if (used != null && !double.IsNaN(v)) st.Used = used;
            st.Unreachable = double.IsNaN(v) ? ProbeWhy : "";
            if (double.IsNaN(v) && ProbeWhy != "") { System.Threading.Interlocked.Increment(ref Ver); return; }   /* couldn't be measured isn't a lost packet - not filed as loss */   /* carry-over: the method that answered, not the one last tried */
            if ((DateTime.Now - began).TotalSeconds > 4) { st.Add(double.NaN); System.Threading.Interlocked.Increment(ref Ver); return; }   /* it outran the second it belonged to (a stuck lookup): filed as no answer, so the series keeps its place and the miss shows (bug-hunt ML-45) */
            var prev = st.Window(60, 900); double med = GameStat.Pct(prev, 0.5);
            st.Add(v); System.Threading.Interlocked.Increment(ref Ver);
            // a spike: double the usual and 30 ms more - who to blame is read from the home and internet checks at the same moment
            int need = Math.Min(20, Math.Max(8, (int)(900 * 0.8 / Math.Max(1, PaceOf(game, s.Name)))));   /* bug-hunt ML-48: a server checked once a minute has 15 samples in 15 minutes, not 20 */
            if (!double.IsNaN(v) && !double.IsNaN(med) && prev.Length >= need && v > med * 2 && v > med + 30)
            {
                // the home and internet samples count only if they're from around now (the view closed, they can be a minute old)
                var nowM = Clock.Mono; bool gwFresh = mon != null && (nowM - mon.GwAt).TotalSeconds <= 10, netFresh = mon != null && (nowM - mon.NetAt).TotalSeconds <= 10;
                double gw = gwFresh ? mon.GwPing.Last : double.NaN, net = netFresh ? mon.NetPing.Last : double.NaN;
                int sig = mon != null ? mon.WifiSignal : -1;
                string blame = mon == null || !gwFresh ? "not known (no home-network check at that moment)" : Blame(gw, net, sig, mon.GwPing.Avg(20), mon.GwEverReplied, mon.NetPing.Avg(20));
                string busy = "", hop = "";
                if (mon != null)
                {
                    var sn = mon.Latest; busy = "this PC: " + (double.IsNaN(sn.Down) ? "-" : sn.Down.ToString("0.#", CultureInfo.InvariantCulture)) + " Mbps down, " + (double.IsNaN(sn.Up) ? "-" : sn.Up.ToString("0.#", CultureInfo.InvariantCulture)) + " up";
                    try
                    {
                        var g0 = Games.All.FirstOrDefault(z => z.Id == game); var exes = g0 != null ? g0.Exes : Array.Empty<string>();
                        var top = mon.Connections(false).Where(c => !string.IsNullOrEmpty(c.Proc) && !exes.Any(x => c.Proc.StartsWith(x, StringComparison.OrdinalIgnoreCase))).GroupBy(c => c.Proc).OrderByDescending(gr => gr.Count()).Take(3).Select(gr => gr.Key + " (" + gr.Count() + ")").ToList();
                        if (top.Count > 0) busy += " · busiest apps by connections: " + string.Join(", ", top);
                    }
                    catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; }
                }
                var ses = Session; if (ses != null && ses.Open && ses.GameId == game) hop = ses.HopJump();
                lock (Spikes) { Spikes.Insert(0, new Spike { T = DateTime.Now, Game = game, Server = s.Name, Ms = v, Normal = med, Blame = blame, Busy = busy, Hop = hop }); if (Spikes.Count > 50) Spikes.RemoveAt(Spikes.Count - 1); }
            }
        }
        public static string Blame(double gwNow, double netNow, int sig, double gwUsual) { return Blame(gwNow, netNow, sig, gwUsual, true, double.NaN); }
        // gwEver: has the router ever answered a ping? (some ignore ping - silence then says nothing about the router)
        // netUsual: the internet check's own usual - a slow line that's always 90 ms isn't the provider's fault at the spike
        public static string Blame(double gwNow, double netNow, int sig, double gwUsual, bool gwEver, double netUsual)
        {
            if (!double.IsNaN(gwNow) && gwNow > Math.Max(20, (double.IsNaN(gwUsual) ? 5 : gwUsual) * 3)) return sig >= 0 && sig < 40 ? "your Wi-Fi (weak signal)" : sig >= 0 ? "your Wi-Fi" : "your home network";
            if (double.IsNaN(gwNow) && gwEver) return "your home network (the router didn't answer)";
            if (double.IsNaN(netNow)) return "not known (no internet check at that moment)";   /* 21 Dec: an unmeasured provider is not a cleared one */
            if (netNow > Math.Max(80, double.IsNaN(netUsual) ? 0 : netUsual * 2 + 20)) return "your provider";
            if (double.IsNaN(gwNow)) return "past your provider (game server side) - the router ignores ping, so home can't be judged";
            return "past your provider (game server side)";
        }
        // ICMP first (Auto / ICMP only), TCP connect timing when ping is ignored (Auto) or chosen
        // a server name is looked up once and kept 5 minutes (not 16 lookups a second while playing); one lookup, IPv4 first
        // when this PC has an IPv4 route, else IPv6. A failed lookup is retried at the next probe.
        readonly HashSet<string> inFlight = new HashSet<string>();
        static readonly Dictionary<string, Tuple<IPAddress, DateTime>> resolved = new Dictionary<string, Tuple<IPAddress, DateTime>>(StringComparer.OrdinalIgnoreCase);
        static IPAddress Resolve(string host)
        {
            IPAddress ip; if (IPAddress.TryParse(host, out ip)) return ip;
            Tuple<IPAddress, DateTime> c; lock (resolved) if (resolved.TryGetValue(host, out c) && Clock.Mono < c.Item2) return c.Item1;   /* a failure is remembered too (as null, for 30 s) */
            IPAddress[] all;
            Action failed = () => { lock (resolved) { if (resolved.Count > 200) resolved.Clear(); resolved[host] = Tuple.Create((IPAddress)null, Clock.Mono.AddSeconds(30)); } };
            all = global::AdeeboMeter.Resolve.Addresses(host, 5000);   /* memory hunt 13 Dec: capped at 5 s; Resolve never throws - empty or null is the failure */
            if (all == null || all.Length == 0) { failed(); return null; }
            bool v4 = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable() && HasV4();
            ip = (v4 ? all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) : null) ?? all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6) ?? all.FirstOrDefault();
            if (ip != null) lock (resolved) { if (resolved.Count > 200) resolved.Clear(); resolved[host] = Tuple.Create(ip, Clock.Mono.AddMinutes(5)); }
            return ip;
        }
        static DateTime v4At; static bool v4Has = true;
        static bool HasV4()   /* an IPv4 default route on any adapter that's up - checked once a minute */
        {
            if (Clock.Mono < v4At) return v4Has;
            try { v4Has = AdeeboMeter.Nics.All().Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up).Any(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))); }
            catch (System.Net.NetworkInformation.NetworkInformationException) { v4Has = true; }
            v4At = Clock.Mono.AddMinutes(1); return v4Has;
        }
        /* 19 Dec (T167-3): why the last Probe on this thread couldn't measure at all ("" = it tried and got no answer: a real loss) */
        [ThreadStatic] public static string ProbeWhy;
        public static double Probe(GameServer s, out string used)
        {
            used = null; ProbeWhy = "";
            IPAddress ip = Resolve(s.Host);
            if (ip == null) { ProbeWhy = "the name doesn't resolve"; return double.NaN; }
            if (s.Port <= 0)
            {
                try
                {
                    using (var p = new Ping())
                    {
                        var r = p.Send(ip, 1000, new byte[32]);
                        if (r.Status == IPStatus.Success) { used = "ICMP"; return r.RoundtripTime; }
                    }
                }
                catch (PingException) { } catch (InvalidOperationException) { }
                if (s.Port < 0) { used = "ICMP"; return double.NaN; }
            }
            int port = s.Port > 0 ? s.Port : 443;
            used = "TCP " + port;
            double ms = TcpMs(ip, port, 1500); if (double.IsNaN(ms) && LastRefused) ProbeWhy = "refused on TCP " + port + " - nothing listens there";
            return ms;
        }
        [ThreadStatic] public static bool LastRefused;   /* 19 Dec (T167-2): the last TcpMs was refused at once - not a lost knock */
        public static double TcpMs(IPAddress ip, int port, int timeoutMs)
        {
            LastRefused = false;
            using (var sock = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp))
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    var ar = sock.BeginConnect(ip, port, null, null);
                    var wh = ar.AsyncWaitHandle; bool done = false;   /* its handle closed every time - hours of TCP probes left one per probe to the finalizer */
                    try
                    {
                        if (!wh.WaitOne(timeoutMs)) { sock.Close(); try { sock.EndConnect(ar); } catch (SocketException) { } catch (ObjectDisposedException) { } return double.NaN; }   /* carry-over (8502674): the attempt is ended, not left pending */
                        done = true; sock.EndConnect(ar);
                        return sw.Elapsed.TotalMilliseconds;
                    }
                    finally { if (done || !Toolkit.OnMono) wh.Close(); }
                }
                catch (SocketException se) { LastRefused = se.SocketErrorCode == SocketError.ConnectionRefused; return double.NaN; }
                catch (ObjectDisposedException) { return double.NaN; }
            }
        }
    }

    // ================================================================== game history: one line a minute per measured server
    // history\games-yyyyMMdd.csv: time,game,server,avg,p95,loss%,jitter,samples,router ms. Kept Cfg.GameDays, only while history is on.
    static class GameHistory
    {
        static string File0(DateTime d) { return Path.Combine(History.Dir, "games-" + d.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".csv"); }
        static readonly object k = new object();
        static readonly Dictionary<string, Tuple<DateTime, Dictionary<string, double[]>>> weekCache = new Dictionary<string, Tuple<DateTime, Dictionary<string, double[]>>>();
        static string F(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        public static void Minute(GamePing gp, List<Tuple<string, GameServer, int>> plan)
        {
            if (!Cfg.History) return;
            var lines = new List<string>(); string t = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            double gw = gp.RouterAvg();   /* the router's own ping for that minute: tells a slow game from a slow home network */
            foreach (var p in plan)
            {
                var st = gp.Stat(p.Item1, p.Item2); if ((DateTime.Now - st.LastAt).TotalSeconds > 70) continue;
                int n = p.Item3 <= 1 ? 60 : Math.Max(1, 60 / p.Item3);
                var v = st.Window(n, 70); if (v.Length == 0) continue;   /* 21 Dec: this minute only - the first minute of a match took in hours-old survey pings */
                lines.Add(t + "," + p.Item1 + "," + p.Item2.Name.Replace(",", " ") + "," + F(GameStat.Avg(v)) + "," + F(GameStat.Pct(v, 0.95)) + "," + F(GameStat.Loss(v)) + "," + F(GameStat.Jitter(v)) + "," + v.Length + "," + F(gw));
            }
            if (lines.Count == 0) return;
            lock (k)
                try { Directory.CreateDirectory(History.Dir); File.AppendAllLines(File0(DateTime.Today), lines); Tidy(); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("game history: " + e.Message); }
        }
        static IEnumerable<string> GzLines(string gz)
        {
            using (var s = File.OpenRead(gz)) using (var z = new System.IO.Compression.GZipStream(s, System.IO.Compression.CompressionMode.Decompress)) using (var rd = new StreamReader(z))
            {
                // SEC-13 (security hunt): like History's reader - a line is at most 4 KB (the rest is skipped, never held), and the
                // whole day at most 64 MB unpacked, so one planted endless line can't run the PC out of memory
                var sb = new StringBuilder(); long total = 0; int n = 0, c; bool any = false;
                while (n < 60000 && (c = rd.Read()) >= 0)
                {
                    if (++total > 64L * 1024 * 1024) yield break;
                    any = true;
                    if (c == '\n') { yield return sb.ToString(); sb.Clear(); any = false; n++; continue; }
                    if (c != '\r' && sb.Length < 4096) sb.Append((char)c);
                }
                if (any && n < 60000) yield return sb.ToString();
            }
        }
        static DateTime tidied;
        // from History's own roll-off and once at start: game days past "Keep game history for" go even with History off or no game watched
        public static void TidyNow() { try { if (Directory.Exists(History.Dir)) Tidy(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("game history tidy: " + e.Message); } }
        // past days are packed (.csv.gz, about a tenth of the size - like History's own days); days past GameDays go
        static void Tidy()
        {
            if ((DateTime.Now - tidied).TotalHours < 6) return; tidied = DateTime.Now;
            foreach (var f in Directory.GetFiles(History.Dir, "games-*"))
            {
                string name = Path.GetFileName(f), stem = name.EndsWith(".csv.gz", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 7) : name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : null;
                DateTime d; if (stem == null || stem.Length < 14 || !DateTime.TryParseExact(stem.Substring(6), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                try
                {
                    if (d < ClockGuard.Cut(DateTime.Today.AddDays(-(Cfg.GameDays - 1)))) { File.Delete(f); continue; }
                    if (d < DateTime.Today && name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    {
                        string tmp = f + ".gz.part";
                        using (var src = File.OpenRead(f)) using (var dst = File.Create(tmp)) using (var z = new System.IO.Compression.GZipStream(dst, System.IO.Compression.CompressionLevel.Optimal)) src.CopyTo(z);
                        if (File.Exists(f + ".gz")) File.Delete(f + ".gz"); File.Move(tmp, f + ".gz"); File.Delete(f);
                    }
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            }
        }
        public sealed class Row { public DateTime T; public string Game, Server; public double Avg, P95, Loss, Jit, Gw = double.NaN, Samples = 1; }   /* round 6 H6-L7: Samples - how many probes the minute rests on */   /* Gw: the router's ping that minute (older files: none) */
        // one day's rows for one game, or for every game (game == null: one read of the file for all of them)
        public static List<Row> Read(DateTime day, string game)
        {
            var r = new List<Row>(); string f = File0(day), gz = f + ".gz";
            try
            {
                IEnumerable<string> lines;
                if (File.Exists(f)) { if (new FileInfo(f).Length > 8 * 1024 * 1024) return r; lines = File.ReadLines(f); }
                else if (File.Exists(gz)) { if (new FileInfo(gz).Length > 2 * 1024 * 1024) return r; lines = GzLines(gz); }
                else return r;
                Func<string, double> P = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
                foreach (var line in lines.Take(60000))
                {
                    var c = line.Split(','); TimeSpan t; if (c.Length < 8 || (game != null && c[1] != game) || !TimeSpan.TryParse(c[0], CultureInfo.InvariantCulture, out t)) continue;
                    r.Add(new Row { T = day.Date + t, Game = c[1], Server = c[2], Avg = P(c[3]), P95 = P(c[4]), Loss = P(c[5]), Jit = P(c[6]), Gw = c.Length > 8 ? P(c[8]) : double.NaN, Samples = Math.Max(1, double.IsNaN(P(c[7])) ? 1 : P(c[7])) });
                }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)) throw; }   /* a damaged day: skipped */
            return r;
        }
        // per server over the last 7 days: { avg ms, loss %, jitter, evenings with trouble (of days with data), days with data }
        // The screen gets the last result straight away (any age up to 30 min); the game-ping thread refreshes it every 10
        // minutes (Warm), so the 7 days of files are read there - never while Gaming or the overlay paints.
        static readonly HashSet<string> loading = new HashSet<string>();
        public static Dictionary<string, double[]> Week(string game)
        {
            // carry-over (round-2 L93): never file reads here - the Gamer card paints with this. A missing or old summary is
            // read on a pool thread (once at a time per game); until then the last one (or none) is shown
            Tuple<DateTime, Dictionary<string, double[]>> c; bool have, fresh, start;
            lock (k) { have = weekCache.TryGetValue(game, out c); fresh = have && (DateTime.UtcNow - c.Item1).TotalMinutes < 30; start = !fresh && loading.Add(game); }
            if (start) ThreadPool.QueueUserWorkItem(delegate { try { Load(game); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("game week: " + e.Message); } finally { lock (k) loading.Remove(game); } });
            return have ? c.Item2 : new Dictionary<string, double[]>();
        }
        public static void Warm(IEnumerable<string> games)
        {
            foreach (var g in games) { Tuple<DateTime, Dictionary<string, double[]>> c; bool fresh; lock (k) fresh = weekCache.TryGetValue(g, out c) && (DateTime.UtcNow - c.Item1).TotalMinutes < 10; if (!fresh) Load(g); }
        }
        static Dictionary<string, double[]> Load(string game)
        {
            // the files are read and summed outside the lock (a Gamer paint waiting on Week never waits for this); the average is
            // worked out once per server, not once per evening row
            var rows = new List<Row>(); for (int i = 0; i < 7; i++) rows.AddRange(Read(DateTime.Today.AddDays(-i), game));
            var w = new Dictionary<string, double[]>();
            {
                foreach (var grp in rows.GroupBy(x => x.Server))
                {
                    var days = grp.GroupBy(x => x.T.Date).ToList();
                    // round 6 H6-L7: each minute counts by the probes behind it - a played minute (60) outweighs a one-probe survey minute
                    Func<Func<Row, double>, double> wavg = sel => { double sw = 0, sv = 0; foreach (var x in grp) { double v = sel(x); if (double.IsNaN(v)) continue; sw += x.Samples; sv += v * x.Samples; } return sw > 0 ? sv / sw : double.NaN; };
                    double avg = wavg(x => x.Avg);   /* carry-over (100-bug #22): the same average the screen shows - no-reply minutes are left out, not counted as 0 ms */
                    double lim = 2 * Math.Max(1, double.IsNaN(avg) ? 0 : avg);
                    int bad = days.Count(d => d.Where(x => x.T.Hour >= 18 && x.T.Hour <= 23).Any(x => x.Loss >= 1 || x.P95 > lim));
                    w[grp.Key] = new[] { avg, wavg(x => x.Loss), wavg(x => x.Jit), bad, days.Count };
                }
                lock (k) { if (weekCache.Count > 50) weekCache.Clear(); weekCache[game] = Tuple.Create(DateTime.UtcNow, w); } return w;
            }
        }
    }
}

namespace AdeeboMeter
{
    // ================================================================== a gaming session: the evidence a player needs afterwards
    // Starts by itself when a game you added opens (or with Start session), ends when it closes. One row a second: the game's
    // ping, your router, the internet check, Wi-Fi signal, traffic and CPU - in memory only, kept until the next session starts.
    sealed class GameSession
    {
        public sealed class Sec { public DateTime T; public double Game, Router, Net, Down, Up, Cpu; public int Signal; public bool NoGame; }   /* 21 Dec: NoGame - no probe was made for this second (Game is NaN too): not measured, never a lost packet */
        // enough of the session was measured to say something about it (half its seconds)
        internal static bool Measured(List<Sec> rows) { return rows.Count > 0 && rows.Count(r => !r.NoGame) * 2 >= rows.Count; }
        public string GameId, GameName, Server; public DateTime Start, End = DateTime.MaxValue; public bool Manual;
        public readonly List<Sec> Rows = new List<Sec>(); public readonly List<DateTime> Marks = new List<DateTime>();
        public bool Open { get { return End == DateTime.MaxValue; } }
        readonly object k = new object();
        // bug-hunt ML-46: a session past 4 hours keeps its beginning - the older half is thinned to every other row instead
        public void Add(Sec s)
        {
            lock (k)
            {
                Rows.Add(s); ver++; if (Rows.Count <= 4 * 3600) return;
                int half = Rows.Count / 2; var older = new List<Sec>(half / 2 + 1); for (int i = 0; i < half; i += 2) older.Add(Rows[i]);
                Rows.RemoveRange(0, half); Rows.InsertRange(0, older);
            }
        }
        public List<Sec> Around(DateTime t, int secs) { lock (k) return Rows.Where(r => Math.Abs((r.T - t).TotalSeconds) <= secs).ToList(); }
        public List<Sec> All() { lock (k) return Rows.ToList(); }
        int ver; public int Ver { get { lock (k) return ver; } }   /* bug-hunt ML-136: a page copies the rows only when this moves */
        public void Mark() { lock (k) if (Marks.Count < 1000) Marks.Add(DateTime.Now); }   /* only times: a long session keeps them all */
        // match path recording: each router on the way, timed every 15 s (one ping each) while the match runs
        List<string> hops = new List<string>(); readonly List<double[]> hopMs = new List<double[]>();
        public int HopCount { get { lock (k) return hops.Count; } }
        public void SetHops(List<string> h) { lock (k) hops = h; }
        volatile bool timing;
        public void TimeHops()
        {
            if (timing) return; timing = true;
            try
            {
                List<string> h; lock (k) h = hops.ToList(); var v = new double[h.Count];
                using (var p = new System.Net.NetworkInformation.Ping())
                    for (int i = 0; i < h.Count; i++)
                    {
                        IPAddress ip; v[i] = double.NaN; if (!IPAddress.TryParse(h[i].Split('|')[1], out ip)) continue;
                        try { var r = p.Send(ip, 800); if (r.Status == System.Net.NetworkInformation.IPStatus.Success) v[i] = r.RoundtripTime; } catch (Exception e) { if (!(e is System.Net.NetworkInformation.PingException || e is InvalidOperationException || e is SocketException)) throw; }
                    }
                lock (k) { hopMs.Add(v); if (hopMs.Count > 4 * 720) hopMs.RemoveAt(0); }
            }
            finally { timing = false; }
        }
        // the first hop whose latest time is well above its own usual and stays up to the end: where the spike starts
        public string HopJump()
        {
            lock (k)
            {
                if (hopMs.Count < 6 || hops.Count == 0) return "";
                int n = Math.Min(hops.Count, hopMs[hopMs.Count - 1].Length), cnt = hopMs.Count;
                // each hop's own usual time (the median before the last two samples)
                var med = new double[n];
                for (int i = 0; i < n; i++) { int idx = i; var u = hopMs.Take(cnt - 2).Select(x => idx < x.Length ? x[idx] : double.NaN).Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); med[i] = u.Count >= 3 ? Ring.Middle(u.ToArray()) : double.NaN; }   /* QA 21 Dec (BUG-14): even count - mean of the two middles */
                Func<int, int, bool> up = (sample, i) => { var v = hopMs[sample]; return i < v.Length && !double.IsNaN(v[i]) && !double.IsNaN(med[i]) && v[i] > med[i] * 2 && v[i] > med[i] + 25; };
                Func<int, int, bool> stays = (sample, i) => { var v = hopMs[sample]; return i < v.Length && !double.IsNaN(v[i]) && !double.IsNaN(med[i]) && v[i] > med[i] + 15; };
                for (int i = 0; i < n; i++)
                {
                    // up in the last two samples, and every later hop that answered is up against its own usual too
                    if (!up(cnt - 1, i) || !up(cnt - 2, i)) continue;
                    bool later = true; int answered = 0;
                    for (int j = i + 1; j < n && later; j++) { var v = hopMs[cnt - 1]; if (j >= v.Length || double.IsNaN(v[j])) continue; answered++; later = stays(cnt - 1, j); }
                    if (!later || (answered == 0 && i < n - 1)) continue;
                    return "hop " + hops[i].Split('|')[0] + " (" + hops[i].Split('|')[1] + "): " + Math.Round(med[i]) + " -> " + Math.Round(hopMs[cnt - 1][i]) + " ms";
                }
                return "";
            }
        }

        // the short report a player pastes into a chat or a ticket; internal addresses, hardware addresses and the Wi-Fi name removed
        public string Report(List<Spike> spikes, string ssid)
        {
            var rows = All(); var c = CultureInfo.CurrentCulture; var sb = new StringBuilder();
            var gv = rows.Where(r => !r.NoGame).Select(r => r.Game).ToArray();
            DateTime end = Open ? DateTime.Now : End;
            sb.AppendLine("AdeeboMeter match report - " + GameName + " (" + Server + ")");
            sb.AppendLine(Start.ToString(AdeeboMeter.Draw.Loc("ddd d MMM yyyy HH:mm"), c) + " - " + end.ToString(AdeeboMeter.Draw.Loc("HH:mm"), c) + "  (" + Math.Round((end - Start).TotalMinutes) + " min, " + rows.Count + " samples" + (rows.Count > 1 && (end - Start).TotalSeconds > 0 ? ", one every " + Math.Max(1, (end - Start).TotalSeconds / rows.Count).ToString("0.#", c) + " s" : "") + ")");
            sb.AppendLine("Game ping: avg " + Fx(GameStat.Avg(gv)) + " ms, 95% " + Fx(GameStat.Pct(gv, 0.95)) + " ms, jitter " + Fx(GameStat.Jitter(gv)) + " ms, loss " + Fx(GameStat.Loss(gv)) + "%" + (gv.Length == 0 ? " (the game server was not measured)" : ""));
            sb.AppendLine("Router: avg " + Fx(GameStat.Avg(rows.Select(r => r.Router).ToArray())) + " ms · Internet check: avg " + Fx(GameStat.Avg(rows.Select(r => r.Net).ToArray())) + " ms");
            var mine = spikes.Where(z => z.Game == GameId && z.T >= Start && z.T <= end).ToList();
            sb.AppendLine("Spikes: " + mine.Count + (mine.Count > 0 ? " - " + string.Join(", ", mine.GroupBy(z => z.Blame).Select(gr => gr.Count() + " " + gr.Key)) : ""));
            foreach (var z in mine.OrderByDescending(z => z.Ms).Take(5))
            {
                var at = Around(z.T, 1).OrderBy(r => Math.Abs((r.T - z.T).TotalMilliseconds)).FirstOrDefault();   /* the nearest second: the spike and the row are timed on different threads */
                sb.AppendLine("  " + z.T.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), c) + "  " + Fx(z.Normal) + " -> " + Fx(z.Ms) + " ms  · " + z.Blame + (at != null ? "  (router " + Fx(at.Router) + " ms, Wi-Fi " + (at.Signal >= 0 ? at.Signal + "%" : "-") + ", traffic down " + Fx(at.Down) + " / up " + Fx(at.Up) + " Mb/s, CPU " + Fx(at.Cpu) + "%)" : ""));
                if (z.Hop != "") sb.AppendLine("      the path jumped at " + z.Hop);
                if (z.Busy != "") sb.AppendLine("      " + z.Busy + " (connections, not bytes per app)");
            }
            foreach (var m in Marks) sb.AppendLine("  Marked as laggy by the player at " + m.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), c));
            sb.AppendLine("Measured with AdeeboMeter (pings / TCP connects to the region - not the game's own in-game ping).");
            return Redact(sb.ToString(), ssid);
        }
        static string Fx(double v) { return double.IsNaN(v) ? "-" : v.ToString(Math.Round(v, 1, MidpointRounding.AwayFromZero) < 10 ? "0.0" : "0", CultureInfo.InvariantCulture); }
        // home and provider-inside addresses (CGNAT 100.64/10 too), link-local with its zone (fe80::1%12), and IPv6 addresses
        // built from the network card's MAC (EUI-64: ff:fe in the middle) - none of them belong in a report you send
        static readonly Regex PrivIp = new Regex(@"\b(10\.\d{1,3}\.\d{1,3}\.\d{1,3}|192\.168\.\d{1,3}\.\d{1,3}|172\.(1[6-9]|2\d|3[01])\.\d{1,3}\.\d{1,3}|169\.254\.\d{1,3}\.\d{1,3}|100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.\d{1,3}\.\d{1,3}|f[cd][0-9a-f]{2}:[0-9a-f:]+|fe80:[0-9a-f:]+(%\w+)?|[0-9a-f:]*:[0-9a-f]{1,2}ff:fe[0-9a-f]{2}:[0-9a-f]{1,4})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Mac = new Regex(@"\b([0-9a-f]{2}[:-]){5}[0-9a-f]{2}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static string Redact(string text, string ssid)
        {
            string t = text ?? "";   /* 19 Dec (T121-3): the Wi-Fi name first - an SSID that reads "internal address" can't then match the placeholders put in below */
            // the Wi-Fi name where the report shows it (quoted, after "Wi-Fi", "SSID", "network", or "On <name> (channel")
            // - any length, so "ATT" or "Bob" is hidden too. Everywhere else only when the name can't be an ordinary word:
            // a name like "Router", "Home" or "loss" must not erase those words all over the report (that would give it away).
            if (!string.IsNullOrEmpty(ssid) && ssid.Trim() != "")
            {
                string e = Regex.Escape(ssid);
                t = Regex.Replace(t, "\"" + e + "\"|(?<=\\b(?:Wi-Fi|WiFi|SSID|network|Network)[:]? )" + e + "(?![\\w-])|(?<=\\bOn )" + e + "(?= \\()", "[Wi-Fi name]");
                bool plainWord = Regex.IsMatch(ssid, "^[A-Za-z]+$");
                if (!plainWord && ssid.Length >= 3) t = Regex.Replace(t, @"(?<![\w-])" + e + @"(?![\w-])", "[Wi-Fi name]");
            }
            t = PrivIp.Replace(t, "[internal address]"); t = Mac.Replace(t, "[hardware address]");
            return t;
        }
    }
}

namespace AdeeboMeter
{
    // ================================================================== Find my match server
    // While the game is running: its UDP ports come from Windows' own table (no admin), then tshark listens for 8 seconds to just
    // those ports and counts packets per remote address. The busiest public address is the match server. Needs Wireshark + Npcap.
    static class MatchFinder
    {
        public static List<int> GamePorts(Game g)
        {
            var pids = new HashSet<int>();
            try
            {
                foreach (var exe in g.Exes)
                    foreach (var p in Process.GetProcessesByName(exe)) using (p) pids.Add(p.Id);
            }
            catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; }
            return Tables.Udp().Where(kv => pids.Contains(kv.Value) && kv.Key > 0).Select(kv => kv.Key).Distinct().Take(20).ToList();
        }
        public static string Find(Game g, string ifaceGuid, out string ip)
        {
            ip = null; Guid gid;
            if (Policy.NoCapture) return "Capturing packets is turned off by your IT team (AdeeboMeter.policy).";
            if (!LiveCapture.Available) return "Needs Wireshark (with Npcap) installed - it's what lets AdeeboMeter see the game's packets.";
            if (!Guid.TryParse((ifaceGuid ?? "").Trim('{', '}'), out gid)) return "No active network adapter.";
            var ports = GamePorts(g);
            if (ports.Count == 0) return g.Name + " isn't running, or hasn't opened its game connection yet - start a match first.";
            string ifc = "\\Device\\NPF_{" + gid.ToString().ToUpperInvariant() + "}";
            string filter = "udp and (" + string.Join(" or ", ports.Select(p => "port " + p.ToString(CultureInfo.InvariantCulture))) + ")";
            string args = "-i \"" + ifc + "\" -n -a duration:8 -c 4000 -f \"" + filter + "\" -T fields -e ip.src -e ip.dst -e ipv6.src -e ipv6.dst";   /* IPv6 matches too */
            string text; var took = Stopwatch.StartNew();
            try { text = Job.Run(LiveCapture.Tshark, args, 20000) ?? ""; }
            catch (Exception e) { return "Capture failed: " + Draw.Trunc(e.Message, 80); }
            ip = Busiest(text);
            if (ip == null && took.Elapsed.TotalSeconds < 4) return "The capture couldn't start - it ended after " + Math.Round(took.Elapsed.TotalSeconds) + " s instead of 8. Npcap may be stopped, or capturing is blocked on this PC.";   /* 19 Dec (T178-2) */
            return ip == null ? "No game packets in 8 seconds - are you in a match (not the menu)?" : null;
        }
        // the public address that appears most often (either direction); private, multicast and broadcast addresses don't count
        public static string Busiest(string tsharkFields) { return Busiest(tsharkFields, MyAddresses()); }
        // this PC's own addresses: with a public IPv4 on the PC (bridge-mode modem, a university network) it would be in
        // every packet and "win"
        static HashSet<string> MyAddresses()
        {
            var me = new HashSet<string>();
            try { foreach (var n in AdeeboMeter.Nics.All()) foreach (var u in n.GetIPProperties().UnicastAddresses) me.Add(u.Address.ToString()); }
            catch (System.Net.NetworkInformation.NetworkInformationException) { }
            return me;
        }
        public static string Busiest(string tsharkFields, HashSet<string> mine)
        {
            var count = new Dictionary<string, int>();
            foreach (var line in (tsharkFields ?? "").Split('\n'))
                foreach (var f in line.Trim().Split('\t'))
                {
                    IPAddress a; if (!IPAddress.TryParse(f.Trim(), out a)) continue;
                    if (a.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        var b6 = a.GetAddressBytes();   /* a global unicast address (2000::/3) - not link-local, unique-local, multicast or loopback */
                        if ((b6[0] & 0xE0) != 0x20 || (mine != null && mine.Contains(a.ToString()))) continue;
                        int c6; count.TryGetValue(a.ToString(), out c6); count[a.ToString()] = c6 + 1; continue;
                    }
                    if (a.AddressFamily != AddressFamily.InterNetwork) continue;
                    var b = a.GetAddressBytes();
                    bool priv = b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || b[0] >= 224 || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
                    if (priv || (mine != null && mine.Contains(a.ToString()))) continue;
                    int c; count.TryGetValue(a.ToString(), out c); count[a.ToString()] = c + 1;
                }
            return count.Count == 0 ? null : count.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).First().Key;   /* a tie: the same pick every run */
        }
    }
}
