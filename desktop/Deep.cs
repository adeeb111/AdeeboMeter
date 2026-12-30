// AdeeboMeter's window on Linux - what takes a longer look at this PC, as the signed-in user and only when its page is open or its button pressed:
// what fills a folder, one app and one program, updates on Fedora and Arch, camera and microphone, AI models that run here. Nothing is ever deleted.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    static partial class Here
    {
        // one of the system's own programs, read only: its answer, or null when it isn't there or takes too long. Its words stay English, so they can be read
        internal static string Ask(int ms, CancellationToken stop, out int code, string exe, params string[] a)
        {
            code = -1; var i = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = "/" }; i.Environment["LC_ALL"] = "C.UTF-8"; foreach (var x in a) i.ArgumentList.Add(x);
            try
            {
                using (var p = Process.Start(i)) using (stop.Register(() => End(p)))
                {
                    p.StandardInput.Close(); p.ErrorDataReceived += delegate { }; p.BeginErrorReadLine(); var o = p.StandardOutput.ReadToEndAsync(); if (!p.WaitForExit(ms)) { End(p); return null; } if (!o.Wait(3000)) return null; code = p.ExitCode; return stop.IsCancellationRequested ? null : o.Result;
                }
            }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }
        static void End(Process p) { try { p.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

        // ---------- what fills a folder: "du" knows links and holes in files, and stays on this drive
        public sealed class Full { public string Path = "", Bad = ""; public double All; public bool Closed; public List<KeyValuePair<string, double>> In = new List<KeyValuePair<string, double>>(); }
        internal static Full Sizes(string path, string du)
        {
            var f = new Full { Path = path }; foreach (var l in du.Split('\0')) { int t = l.IndexOf('\t'); double kb; if (t < 1 || !double.TryParse(l.Substring(0, t), NumberStyles.Float, C, out kb)) continue; string p = l.Substring(t + 1); if (p == path) f.All = kb * 1024; else f.In.Add(new KeyValuePair<string, double>(p, kb * 1024)); }
            f.In = f.In.OrderByDescending(x => x.Value).ToList(); return f;
        }
        public static Full Fills(string path, CancellationToken stop)
        {
            int code; string t = Ask(300000, stop, out code, "du", "-x", "-k", "-a", "-0", "--max-depth=1", "--", path); if (t == null) return new Full { Path = path, Bad = stop.IsCancellationRequested ? "Stopped" : "This folder takes too long to read." }; var f = Sizes(path, t); f.Closed = code != 0; return f;   /* 1: some folders in it are closed to this user */
        }
        public static List<KeyValuePair<string, double>> Biggest(string path, CancellationToken stop)
        {
            int code; string t = Ask(180000, stop, out code, "find", path, "-xdev", "-type", "f", "-size", "+100M", "-printf", "%b\t%p\\0"); var l = new List<KeyValuePair<string, double>>(); if (t == null) return l; foreach (var x in t.Split('\0')) { int i = x.IndexOf('\t'); double b; if (i > 0 && double.TryParse(x.Substring(0, i), NumberStyles.Float, C, out b)) l.Add(new KeyValuePair<string, double>(x.Substring(i + 1), b * 512)); } return l.OrderByDescending(x => x.Value).Take(25).ToList();
        }
        // what usually can go, and what to do about it: name, folder, advice
        static readonly string[][] spots = {
            new[] { "Trash", "~/.local/share/Trash", "Empty it in the file manager." }, new[] { "Kept by apps", "~/.cache", "Apps make it again when they need it. Close them first." }, new[] { "Downloads", "~/Downloads", "Look through it: only you know what can go." }, new[] { "Downloaded packages", "/var/cache/apt/archives", "sudo apt clean" }, new[] { "Downloaded packages", "/var/cache/pacman/pkg", "sudo pacman -Sc" }, new[] { "Downloaded packages", "/var/cache/libdnf5", "sudo dnf clean packages" }, new[] { "Downloaded packages", "/var/cache/dnf", "sudo dnf clean packages" },
            new[] { "The system's log", "/var/log/journal", "sudo journalctl --vacuum-size=500M" }, new[] { "Flatpak apps", "/var/lib/flatpak", "flatpak uninstall --unused" }, new[] { "Snap apps", "/var/lib/snapd/snaps", "Older versions are kept beside the new ones." }, new[] { "AI models", "~/.ollama/models", "ollama rm NAME" } };
        public static List<string[]> Spots(CancellationToken stop)
        {
            var r = new List<Tuple<double, string[]>>(); foreach (var s in spots) { string p = s[1].Replace("~", Home); if (!Directory.Exists(p) || stop.IsCancellationRequested) continue; int code; string t = Ask(60000, stop, out code, "du", "-x", "-k", "-s", "-0", "--", p); if (t == null) continue; double b = Sizes(p, t).All; if (b >= 50e6) r.Add(Tuple.Create(b, new[] { s[0], Size(b) + "   " + s[1], s[2] })); } return r.OrderByDescending(x => x.Item1).Select(x => x.Item2).ToList();
        }

        // ---------- one app: the package it came in. Debian and Ubuntu, Fedora, Arch; Flatpak and Snap say it by the name of the file
        internal static string Pkg(string kind, string file, out string bad)
        {
            int code; bad = ""; string t; var no = CancellationToken.None; if (kind == "Flatpak" || kind == "Snap") return kind == "Snap" && file.IndexOf('_') > 0 ? file.Substring(0, file.IndexOf('_')) : file.Substring(0, file.Length - 8); if (kind == "yours" || kind == "by hand") { bad = "It was put in by hand, not from a package."; return ""; }
            string f = "/usr/share/applications/" + file; if (There("/var/lib/dpkg/status")) { t = Ask(20000, no, out code, "dpkg-query", "-S", f); if (t != null && code == 0 && t.IndexOf(": ", StringComparison.Ordinal) > 0) return t.Substring(0, t.IndexOf(": ", StringComparison.Ordinal)).Split(',')[0].Trim(); } else if (There("/var/lib/pacman/local")) { t = Ask(20000, no, out code, "pacman", "-Qoq", f); if (t != null && code == 0) return t.Trim(); } else { t = Ask(20000, no, out code, "rpm", "-qf", "--qf", "%{NAME}\n", f); if (t != null && code == 0) return t.Split('\n')[0].Trim(); } bad = "No package says this app is its own."; return "";
        }
        public static List<string[]> About(string[] app)
        {
            string bad, p = Pkg(app[2], app[3], out bad); int code; string t; var r = new List<string[]>(); var no = CancellationToken.None; Action<string, string> put = (k, v) => { if (!string.IsNullOrWhiteSpace(v)) r.Add(new[] { k, v.Trim() }); }; put("What it does", app[1]); put("From", app[2] == "system" ? "the system's packages" : app[2]); if (bad != "") { put("Package", bad); return r; } put("Package", p);
            if (app[2] == "Flatpak") { t = Ask(20000, no, out code, "flatpak", "info", p); if (t != null) foreach (var k in new[] { "Version", "Installed", "Date", "License" }) put(k == "Installed" ? "Size" : k == "Date" ? "Put in or renewed" : k, Key(t, k)); t = Ask(20000, no, out code, "flatpak", "info", "--show-permissions", p); if (t != null) { put("May use the network", t.Contains("network") ? "yes" : "no"); put("May open your files", Regex.IsMatch(t, @"filesystems=.*\b(home|host)\b") ? "yes" : "only what you pick, or its own folders"); } return r; }
            if (app[2] == "Snap") { string file = In("/var/lib/snapd/snaps").Where(x => x.StartsWith(p + "_", StringComparison.Ordinal)).OrderByDescending(x => x.Length).ThenByDescending(x => x, StringComparer.Ordinal).FirstOrDefault(); if (file != null) try { put("Size", Size(new FileInfo("/var/lib/snapd/snaps/" + file).Length)); } catch (IOException) { } return r; }
            if (There("/var/lib/dpkg/status")) { t = Ask(20000, no, out code, "dpkg-query", "-W", "-f=${Version}\\t${Installed-Size}\\t${Section}\\t${Homepage}", p); var f = (t ?? "").Split('\t'); double kb; if (f.Length == 4) { put("Version", f[0]); if (double.TryParse(f[1], NumberStyles.Float, C, out kb)) put("Size", Size(kb * 1024)); put("Website", f[3]); } try { string l = "/var/lib/dpkg/info/" + p + ".list"; if (!File.Exists(l)) l = Directory.GetFiles("/var/lib/dpkg/info", p.Split(':')[0] + ":*.list").FirstOrDefault(); if (l != null) put("Put in or renewed", File.GetLastWriteTime(l).ToString("yyyy-MM-dd", C)); } catch (IOException) { } }
            else if (There("/var/lib/pacman/local")) { t = Ask(20000, no, out code, "pacman", "-Qi", p); if (t != null) { put("Version", Key(t, "Version")); put("Size", Key(t, "Installed Size")); put("Put in or renewed", Key(t, "Install Date")); put("Website", Key(t, "URL")); } }
            else { t = Ask(20000, no, out code, "rpm", "-q", "--qf", "%{VERSION}-%{RELEASE}\t%{SIZE}\t%{INSTALLTIME}\t%{URL}", p); var f = (t ?? "").Split('\t'); double b; long s; if (f.Length == 4) { put("Version", f[0]); if (double.TryParse(f[1], NumberStyles.Float, C, out b)) put("Size", Size(b)); if (long.TryParse(f[2], NumberStyles.None, C, out s)) put("Put in or renewed", DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime.ToString("yyyy-MM-dd", C)); put("Website", f[3]); } } return r;
        }

        // ---------- one program that runs: each of its processes
        public static List<string[]> Inside(string name)
        {
            var r = new List<Tuple<double, string[]>>(); double hz = 100, up; if (!double.TryParse(Line("/proc/uptime").Split(' ')[0], NumberStyles.Float, C, out up)) up = double.NaN; var users = Read("/etc/passwd").Split('\n').Select(l => l.Split(':')).Where(f => f.Length > 3).GroupBy(f => f[2]).ToDictionary(q => q.Key, q => q.First()[0]);
            foreach (var p in Pids())
            {
                string s = Read("/proc/" + p + "/stat"), c; int parent; double t; if (!Stat(s, out c, out parent, out t) || parent == 2 || p == "2" || NameOf(p, c) != name) continue; var f = s.Substring(s.LastIndexOf(')') + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); double began; string age = f.Length > 19 && double.TryParse(f[19], NumberStyles.Float, C, out began) && !double.IsNaN(up) ? DateTime.Now.AddSeconds(began / hz - up).ToString("yyyy-MM-dd HH:mm", C) : "-";
                string st = Read("/proc/" + p + "/status"), uid = Key(st, "Uid").Split('\t', ' ')[0], u; double kb; double.TryParse(Key(st, "VmRSS").Split(' ')[0], NumberStyles.Float, C, out kb); string cmd = Read("/proc/" + p + "/cmdline").Replace('\0', ' ').Trim(); cmd = Hide(cmd); r.Add(Tuple.Create(kb, new[] { p, (users.TryGetValue(uid, out u) ? u : uid) + "  ·  " + Size(kb * 1024) + "  ·  " + "since " + age, cmd.Length > 220 ? cmd.Substring(0, 220) + "..." : cmd }));
            }
            return r.OrderByDescending(x => x.Item1).Take(30).Select(x => x.Item2).ToList();
        }
        // a command line can hold a password or a key: never shown
        internal static string Hide(string cmd) { cmd = Regex.Replace(cmd, @"(?i)((?:pass(?:word|wd|phrase)?|token|secret|api[-_]?key|auth|credential)[\w-]*(?:=|\s+))\S+", "$1•••"); return Regex.Replace(cmd, @"(://[^/\s:@]+:)[^@\s/]+@", "$1•••@"); }

        // ---------- updates where apt isn't: Fedora and its kin, Arch and its kin. The lists that are here are read; none is fetched
        public sealed class New { public string With = "", Bad = ""; public int All, Security = -1; public double Days = double.NaN; public List<string> Names = new List<string>(); }
        internal static List<string> Dnf(string t) { var r = new List<string>(); foreach (var l in t.Split('\n')) { if (l.StartsWith("Obsoleting", StringComparison.OrdinalIgnoreCase)) break; var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (f.Length == 3 && l[0] != ' ' && f[0].LastIndexOf('.') > 0 && char.IsDigit(f[1].Substring(f[1].IndexOf(':') + 1)[0])) r.Add(f[0].Substring(0, f[0].LastIndexOf('.'))); } return r.Distinct().ToList(); }
        internal static List<string> Pac(string t) { return t.Split('\n').Select(l => l.Split(' ')).Where(f => f.Length >= 4 && f[2] == "->" && !(f.Length > 4 && f[4] == "[ignored]")).Select(f => f[0]).ToList(); }
        internal static int DnfSec(string t) { return t.Split('\n').Where(l => Regex.IsMatch(l, @"(?i)\b(security|sec\.|/sec)")).Select(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length >= 3).Select(f => f.FirstOrDefault(z => Regex.IsMatch(z, @"-\d.*\.(x86_64|noarch|aarch64|i686)$")) ?? "").Where(z => z != "").Select(z => Regex.Replace(z, @"-[^-]+-[^-]+$", "")).Distinct().Count(); }
        static double Age(string dir) { try { var d = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max(); return d == DateTime.MinValue ? double.NaN : (DateTime.UtcNow - d).TotalDays; } catch (Exception e) when (Told(e)) { return double.NaN; } }
        public static New Updates()
        {
            int code; var no = CancellationToken.None; var n = new New(); if (There("/var/lib/pacman/local"))
            {
                n.With = "pacman"; string t = Ask(60000, no, out code, "pacman", "-Qu"); if (t == null || code != 0 && t.Trim() != "") n.Bad = "pacman didn't answer"; else { n.Names = Pac(t); n.All = n.Names.Count; } n.Days = Age("/var/lib/pacman/sync"); if (double.IsNaN(n.Days)) n.Bad = "its lists were never fetched"; return n;
            }
            string dnf = new[] { "/usr/bin/dnf5", "/usr/bin/dnf" }.FirstOrDefault(File.Exists); if (dnf == null) return n; n.With = "dnf"; string u = Ask(120000, no, out code, dnf, "-q", "-C", "check-update"); if (u == null || code != 0 && code != 100) { n.Bad = "its lists aren't here yet"; return n; } n.Names = code == 100 ? Dnf(u) : new List<string>(); n.All = n.Names.Count; string s = Ask(120000, no, out code, dnf, "-q", "-C", "updateinfo", "list", "--security"); if (s == null || code != 0) s = Ask(120000, no, out code, dnf, "-q", "-C", "advisory", "list", "--security"); if (s != null && code == 0) n.Security = Math.Min(n.All, DnfSec(s));
            n.Days = new[] { "/var/cache/libdnf5", "/var/cache/dnf", Home + "/.cache/libdnf5" }.Select(Age).Where(d => !double.IsNaN(d)).DefaultIfEmpty(double.NaN).Min(); return n;
        }

        // ---------- camera, microphone, place: who uses them now. Linux keeps no list of who did before
        public sealed class Eyes { public bool Camera, Mic, MicKnown, Place, PlaceOn; public List<string> CameraBy = new List<string>(), MicBy = new List<string>(); }
        static readonly HashSet<string> plumbing = new HashSet<string> { "pipewire", "wireplumber", "pulseaudio", "pipewire-pulse", "pipewire-media-session" };
        internal static List<string> Mics(string json) { var r = new List<string>(); var l = Json.Parse(json) as List<object>; if (l != null) foreach (var o in l) { var d = o as Dictionary<string, object>; object p, m, v; if (d == null || !d.TryGetValue("properties", out p)) continue; var q = p as Dictionary<string, object>; if (q == null || q.TryGetValue("stream.monitor", out m) && (m as string) == "true" || q.TryGetValue("media.name", out m) && (m as string ?? "").IndexOf("peak detect", StringComparison.OrdinalIgnoreCase) >= 0) continue; if (d.TryGetValue("corked", out m) && m is bool && (bool)m) continue; string n = q.TryGetValue("application.name", out v) ? v as string : null; if (string.IsNullOrEmpty(n)) n = q.TryGetValue("application.process.binary", out v) ? v as string : null; r.Add(string.IsNullOrEmpty(n) ? "?" : n); } return r.Distinct().ToList(); }
        public static Eyes Senses()
        {
            var e = new Eyes { Camera = In("/dev").Any(x => Regex.IsMatch(x, @"^video\d+$")), Mic = In("/dev/snd").Any(x => Regex.IsMatch(x, @"^pcmC\d+D\d+c$")) }; foreach (var p in Pids())
            {
                string c; int parent; double t; if (!Stat(Read("/proc/" + p + "/stat"), out c, out parent, out t) || parent == 2) continue; if (c.StartsWith("geoclue", StringComparison.Ordinal)) e.PlaceOn = true; foreach (var f in In("/proc/" + p + "/fd")) { string to = LinkOf("/proc/" + p + "/fd/" + f); if (to.StartsWith("/dev/video", StringComparison.Ordinal)) e.CameraBy.Add(plumbing.Contains(c) ? "?" : NameOf(p, c)); else if (Regex.IsMatch(to, @"^/dev/snd/pcmC\d+D\d+c$") && !plumbing.Contains(c)) e.MicBy.Add(NameOf(p, c)); }
            }
            int code; string j = Ask(5000, CancellationToken.None, out code, "pactl", "-f", "json", "list", "source-outputs"); if (j != null && code == 0) { e.MicKnown = true; e.MicBy.AddRange(Mics(j)); } e.CameraBy = e.CameraBy.Distinct().ToList(); if (e.CameraBy.Count > 1) e.CameraBy.Remove("?"); e.MicBy = e.MicBy.Distinct().ToList(); e.Place = There("/usr/libexec/geoclue") || There("/usr/lib/geoclue") || There("/usr/lib/geoclue-2.0") || e.PlaceOn; return e;
        }

        // ---------- AI models on this PC: Ollama and the servers that speak as OpenAI's does, asked on this PC only
        internal static string Local(int port, string path)
        {
            try { using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveTimeout = 3000, SendTimeout = 2000 }) { if (!s.ConnectAsync(IPAddress.Loopback, port).Wait(800)) return null; s.Send(Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.0\r\nHost: localhost\r\n\r\n")); var m = new MemoryStream(); var b = new byte[16384]; int n; while (m.Length < 4000000 && (n = s.Receive(b)) > 0) m.Write(b, 0, n); string t = Encoding.UTF8.GetString(m.ToArray()); int i = t.IndexOf("\r\n\r\n", StringComparison.Ordinal); return i < 0 || t.IndexOf(" 200", StringComparison.Ordinal) != 8 ? null : t.Substring(i + 4); } } catch (AggregateException) { return null; } catch (SocketException) { return null; }
        }
        static List<object> Many(string json, string k) { var d = json == null ? null : Json.Parse(json) as Dictionary<string, object>; object o; return d != null && d.TryGetValue(k, out o) ? o as List<object> : null; }
        static object Of(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        internal static List<Tuple<int, string, string, string>> Ollama(string tags, string ps)
        {
            var r = new List<Tuple<int, string, string, string>>(); var on = Many(ps, "models") ?? new List<object>(); foreach (var m in on) { double all = Of(m, "size") as double? ?? 0, gpu = Of(m, "size_vram") as double? ?? 0; int pct = all <= 0 ? 0 : (int)Math.Round(100 * gpu / all); r.Add(Tuple.Create(pct >= 99 ? 0 : 1, Of(m, "name") as string ?? "?", pct >= 99 ? "loaded, all of it on the graphics card" : pct <= 0 ? "loaded, runs on the processor" : pct + "% on the graphics card, the rest on the processor", pct >= 99 ? "" : "A smaller model, or a smaller form of this one, that fits the card's memory answers much faster.")); }
            foreach (var m in Many(tags, "models") ?? new List<object>()) { string n = Of(m, "name") as string ?? "?"; var d = Of(m, "details"); r.Add(Tuple.Create(3, n, Size(Of(m, "size") as double? ?? 0) + "  " + (Of(d, "parameter_size") as string ?? "") + "  " + (Of(d, "quantization_level") as string ?? ""), "")); } return r;
        }
        public static List<Tuple<int, string, string, string>> Models()
        {
            var r = new List<Tuple<int, string, string, string>>(); string tags = Local(11434, "/api/tags"); if (Many(tags, "models") != null) { r.Add(Tuple.Create(-1, "Ollama", "localhost:11434", "")); var l = Ollama(tags, Local(11434, "/api/ps")); if (l.Count == 0) r.Add(Tuple.Create(3, "No model yet", "ollama pull NAME", "")); r.AddRange(l); }
            foreach (var s in new[] { Tuple.Create("LM Studio", 1234), Tuple.Create("llama.cpp", 8080), Tuple.Create("vLLM", 8000), Tuple.Create("Jan", 1337) }) { var l = Many(Local(s.Item2, "/v1/models"), "data"); if (l == null) continue; r.Add(Tuple.Create(-1, s.Item1, "localhost:" + s.Item2.ToString(C), "")); foreach (var m in l.Take(20)) r.Add(Tuple.Create(3, Of(m, "id") as string ?? "?", "", "")); } return r;
        }
        // how busy memory, disk and processor really are: the share of the last minute in which work had to wait
        public static double Waits(string what) { var m = Regex.Match(Read("/proc/pressure/" + what), @"some avg10=\S+ avg60=([0-9.]+)"); double v; return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, C, out v) ? v : double.NaN; }
    }
}
