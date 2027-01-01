// AdeeboMeter's tools on Linux - one packet to a site and back (the Terminal's "journey") and every check at once ("allchecks"): for a terminal (am), for the
// window and for an assistant (adeebometer mcp). The words and the answers are the Windows app's own (src/Checks/PacketTell.cs); what differs is who is asked.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // small files between two commands: yours alone, and where there is one in the memory that ends when you sign out
    static class Drawer
    {
        static string Dir(bool lasting) { string run = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"); return !lasting && !string.IsNullOrEmpty(run) && run[0] == '/' && Directory.Exists(run) ? run : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdeeboMeter"); }
        static string At(string name, bool lasting) { return Path.Combine(Dir(lasting), "adeebometer-" + name + ".json"); }
        public static Dictionary<string, object> Read(string name, bool lasting) { try { return Json.Parse(File.ReadAllText(At(name, lasting))) as Dictionary<string, object>; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }
        public static bool Write(string name, bool lasting, object what)
        {
            try
            {
                Directory.CreateDirectory(Dir(lasting)); string f = At(name, lasting), tmp = f + "." + Environment.ProcessId; var o = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write }; if (!OperatingSystem.IsWindows()) o.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var s = new FileStream(tmp, o)) { var b = new UTF8Encoding(false).GetBytes(Json.Write(what)); s.Write(b, 0, b.Length); } File.Move(tmp, f, true); return true;
            }
            catch (IOException e) { Program.Log(name + ": " + e.Message); return false; } catch (UnauthorizedAccessException e) { Program.Log(name + ": " + e.Message); return false; }
        }
        public static void Drop(string name, bool lasting) { try { File.Delete(At(name, lasting)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    static class Trek
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        internal static string Key(string target) { return (target ?? "").Trim().ToLowerInvariant(); }
        // each command is a program of its own here, so the check is kept in a small file: a second question about the same site within 5 minutes measures nothing
        public static void Save(string target, DestResult r) { if (r.Net != null) Drawer.Write("journey", false, new Dictionary<string, object> { { "for", Key(target) }, { "up", Up() }, { "check", Whole.Put(r) } }); }
        internal static DestResult Load(string target)
        {
            var d = Drawer.Read("journey", false); object o; if (d == null) return null; double at = d.TryGetValue("up", out o) && o is double ? (double)o : double.NaN, age = Up() - at; if (!(age >= 0 && age < 300)) { Drawer.Drop("journey", false); return null; }   /* nothing stays longer than it is used */
            return d.TryGetValue("for", out o) && o as string == Key(target) && d.TryGetValue("check", out o) ? Whole.Take(o as Dictionary<string, object>) : null;
        }
        static double Up() { double v; return double.TryParse(Nix.Read("/proc/uptime").Split(' ')[0], NumberStyles.Float, C, out v) ? v : Environment.TickCount64 / 1000.0; }   /* the clock may jump, this can't; after a restart it is smaller, and the file is old */
        static DestResult Get(string target, Action<string> say)
        {
            var r = Load(target); if (r != null) { PacketTell.Keep(target, r); return r; } FullView.M = new Monitor(); Nix.Fill(FullView.M); r = new DestResult { Input = target }; bool done = false;
            if (say != null) new Thread(() => { string was = ""; while (!Volatile.Read(ref done)) { int i = r.Running; string s = r.Note ?? (i >= 0 && i < 8 ? DestResult.Steps[i] + "..." : ""); if (s != was && s != "") say(s); was = s; Thread.Sleep(250); } }) { IsBackground = true }.Start();
            try { Within.Run(Within.Dest, "journey", (stop, step) => DestCheck.Run(target, r, step, FullView.M)); } finally { Volatile.Write(ref done, true); } if (!r.Done) return null; PacketTell.Keep(target, r); Save(target, r); return r;
        }
        // the answer as Windows gives it, with this system's name for what the system does. What the other side sent stays as it is
        internal static object Here1(object o)
        {
            var s = o as string; if (s != null) return Whole.Words(s); var d = o as Dictionary<string, object>; if (d != null) { foreach (var k in d.Keys.ToList()) if (k != "target") d[k] = Here1(d[k]); return d; }
            var l = o as List<object>; if (l == null) return o; if (l.Count > 0 && (l[0] as string == "Got" || l[0] as string == "Sent")) return l; for (int i = 0; i < l.Count; i++) l[i] = Here1(l[i]); return l;
        }
        internal static Dictionary<string, object> Tell(DestResult r, string which, out string err) { var d = PacketTell.Json(r, which, out err); err = Whole.Words(err); return d == null ? null : (Dictionary<string, object>)Here1(d); }
        static readonly Regex said = new Regex(@"^\s*>?\s*(Got|Sent)\s");
        internal static List<KeyValuePair<string, int>> Lines(DestResult r, string which, bool bits, out string err) { var l = PacketTell.Lines(r, which, bits, out err).Select(x => said.IsMatch(x.Key) ? x : new KeyValuePair<string, int>(Whole.Words(x.Key), x.Value)).ToList(); err = Whole.Words(err); return l; }

        public static int Cli(List<string> a)
        {
            bool json = a.Remove("--json"), bits = a.Remove("--bits"), tls; string h, err; int p; if (a.Count == 0 || a.Count > 2 || a[0].StartsWith("-", StringComparison.Ordinal)) { Console.Error.WriteLine("usage: am journey <site> [step or layer, e.g. 14 or L2] [--bits] [--json]"); return 2; }
            if (!DestCheck.Parse(a[0], out h, out p, out tls, out err)) { Console.Error.WriteLine("journey: " + err); return 2; } string which = a.Count > 1 ? a[1] : ""; var r = Load(a[0]);
            if (r == null) { if (!json) Console.WriteLine(Am.In("32", "journey: checking " + Am.Clean(a[0]) + " first, up to " + Within.Dest + " s")); r = Get(a[0], json ? null : (Action<string>)Am.Status); Am.Wipe(); if (r == null) { Console.Error.WriteLine("journey: the check didn't finish in time - try again in a minute"); return 3; } }
            if (json) { var d = Tell(r, which, out err); if (d == null) { Console.Error.WriteLine("journey: " + err); return 2; } Console.WriteLine(Json.Write(d)); return 0; }
            var l = Lines(r, which, bits, out err); if (err != "") { Console.Error.WriteLine("journey: " + Am.Clean(err)); return 2; } foreach (var x in l) { string t = Am.Clean(x.Key); Console.WriteLine(x.Value == -1 ? Am.In("34", t) : x.Value == 1 ? Am.In("2", t) : x.Value == 2 ? Am.In("31", t) : t); }
            if (!PacketTell.Full(which)) Console.WriteLine(Am.In("2", "one in full:  am journey " + Am.Clean(a[0]) + " 14   ·   a layer:  am journey " + Am.Clean(a[0]) + " L2 --bits")); return 0;
        }

        // ---------- an assistant's question, through "adeebometer mcp": its inputs on stdin, the answer on stdout. 0 = an answer, 1 = a no, in words
        public static int Ask(string tool)
        {
            string no; var d = Answer(tool, Json.Parse(Console.In.ReadToEnd()) as Dictionary<string, object> ?? new Dictionary<string, object>(), out no); Console.Out.WriteLine(d == null ? no : Json.Write(d)); Console.Out.Flush(); return d == null ? 1 : 0;
        }
        internal static Dictionary<string, object> Answer(string tool, Dictionary<string, object> q, out string no)
        {
            no = ""; object o; Func<string, string> arg = k => q.TryGetValue(k, out o) && o != null ? Convert.ToString(o, C).Trim() : "";
            if (tool == "all_checks") { string w = arg("action").ToLowerInvariant(); if (w == "") w = "read"; if (w != "read" && w != "start" && w != "stop") { no = "action is read, start or stop."; return null; } no = Checks.Do(w); return no != "" ? null : Checks.Read(); }
            if (tool != "packet_journey") { no = "There is no \"" + tool + "\" here."; return null; } string t = arg("target"), h, err = ""; int p; bool tls; if (t == "" || !DestCheck.Parse(t, out h, out p, out tls, out err)) { no = "Not a destination AdeeboMeter can check: " + (t == "" ? "give a host name or address" : err); return null; }
            var r = Get(t, null); if (r == null) { no = "Not finished in " + Within.Dest + " s: this PC is busy, or the site answers slowly. Try again in a minute."; return null; } return Tell(r, arg("step"), out no);
        }
    }

    // every check of this PC and its internet, one after the other, in a quiet program of its own. Each answer is written down as it comes, with its time
    static class Checks
    {
        internal sealed class Job { public string Id, Title; public Func<Dictionary<string, object>, Tuple<int, string>> Do; }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static Tuple<int, string> T(int lv, string s) { return Tuple.Create(lv, s); }
        static string Engine { get { string e = Environment.GetEnvironmentVariable("AB_ENGINE"); return string.IsNullOrEmpty(e) ? "/usr/local/bin/adeebometer" : e; } }
        static object At(Dictionary<string, object> d, string path) { object o = d; foreach (var k in path.Split('.')) { var m = o as Dictionary<string, object>; if (m == null || !m.TryGetValue(k, out o)) return null; } return o; }
        static double Num(Dictionary<string, object> d, string path) { object o = At(d, path); return o is double ? (double)o : double.NaN; }
        static bool Yes(Dictionary<string, object> d, string path) { object o = At(d, path); return o is bool && (bool)o; }
        // what the engine knows: asked once a run, nothing is measured for it
        static Dictionary<string, object> Engine1() { var all = new Dictionary<string, object>(); foreach (var k in new[] { "status", "health", "device" }) { int code; var d = Json.Parse(Nix.Say(out code, Engine, k, "--json")) as Dictionary<string, object>; if (d != null && d.ContainsKey("level")) all[k] = d; } return all; }
        static readonly Tuple<int, string> off = T(3, "the engine isn't running, so this isn't known");
        static Func<Dictionary<string, object>, Tuple<int, string>> Of(string part, Func<Dictionary<string, object>, Tuple<int, string>> f) { return e => e.ContainsKey(part) ? f((Dictionary<string, object>)e[part]) : off; }
        static string List(object o, string name) { var l = o as List<object>; return l == null ? "" : string.Join(", ", l.OfType<Dictionary<string, object>>().Take(4).Select(x => At(x, name) as string ?? "")) + (l.Count > 4 ? " and " + (l.Count - 4).ToString(C) + " more" : ""); }
        // rows of a tool in one line: the worst one, else the first that is fine
        internal static Tuple<int, string> Short(IEnumerable<Tuple<int, string, string, string>> rows) { var l = rows.Where(r => r.Item1 >= 0 && r.Item1 <= 3).ToList(); var w = l.FirstOrDefault(r => r.Item1 == 2) ?? l.FirstOrDefault(r => r.Item1 == 1) ?? l.FirstOrDefault(r => r.Item1 == 0) ?? l.FirstOrDefault(); return w == null ? T(3, "nothing to tell") : T(w.Item1, w.Item2 + (w.Item3 == "" ? "" : ": " + w.Item3)); }
        static Tuple<int, string> Tool(string id) { int n; var l = new List<Tuple<int, string, string, string>>(); foreach (var r in FullView.Go(id, new string[0], new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(40) })) { var x = ToolsProgram.Linux(r); if (x != null && int.TryParse(x[0], NumberStyles.AllowLeadingSign, C, out n)) l.Add(Tuple.Create(n, x[1], x[2], x[3])); } return Short(l); }

        internal static readonly Job[] All = {
            new Job { Id = "internet", Title = "The network and the internet", Do = Of("status", d => T((int)Num(d, "level"), At(d, "verdict") as string ?? "")) },
            new Job { Id = "disk", Title = "Disk: health, space", Do = Of("device", Disk) },
            new Job { Id = "pressure", Title = "Memory, disk, heat, power", Do = Of("health", d => T((int)Num(d, "level"), At(d, "feels") as string ?? "")) },
            new Job { Id = "battery", Title = "Battery health", Do = e => Battery(HerePc.Parts().Where(c => c.Key == "Battery").SelectMany(c => c.Value).ToList()) },
            new Job { Id = "updates", Title = "Updates that wait", Do = Of("device", Updates) },
            new Job { Id = "log", Title = "Crashes and drive errors", Do = e => Log() },
            new Job { Id = "pcsecure", Title = "Is this PC secure?", Do = e => { var d = e.ContainsKey("device") ? (Dictionary<string, object>)e["device"] : new Dictionary<string, object>(); return Short(HerePc.Safe(Num(d, "updates.security"), Num(d, "updates.waiting"), Num(d, "updates.list_age_days"), Yes(d, "updates.known"), Yes(d, "updates.restart_needed"))); } },
            new Job { Id = "svcfail", Title = "Services that failed to start", Do = Of("device", d => { if (!Yes(d, "services.known")) return T(3, "can't be read here"); var f = At(d, "services.failed") as List<object>; var r = At(d, "services.restarting") as List<object>; return f != null && f.Count > 0 ? T(2, "failed: " + List(f, "service")) : r != null && r.Count > 0 ? T(1, "keep starting again: " + List(r, "service")) : T(0, "none failed"); }) },
            new Job { Id = "gateway", Title = "Your gateway and failover", Do = e => Tool("gateway") },
            new Job { Id = "clock", Title = "The clock", Do = e => Tool("clock") } };
        static Tuple<int, string> Disk(Dictionary<string, object> d)
        {
            var l = (At(d, "storage") as List<object> ?? new List<object>()).OfType<Dictionary<string, object>>().ToList(); if (l.Count == 0) return T(3, "no drive can be read here"); Func<Dictionary<string, object>, int> lv = x => { double v = Num(x, "level"); return v == 1 || v == 2 ? (int)v : 0; }; var w = l.OrderByDescending(lv).ThenByDescending(x => Num(x, "used_pct")).First();
            double days = Num(w, "full_in_days"), bad = Num(w, "file_system_errors"); return T(lv(w), (At(w, "mount") as string ?? "") + ": " + Num(w, "free_gb").ToString("0.#", C) + " of " + Num(w, "size_gb").ToString("0.#", C) + " GB free" + (Yes(w, "read_only") && lv(w) > 0 ? ", read-only now" : "") + (bad > 0 ? ", " + bad.ToString("0", C) + " file system errors" : "") + (double.IsNaN(days) ? "" : ", full in about " + days.ToString("0", C) + " days"));
        }
        internal static Tuple<int, string> Battery(List<string[]> parts) { var h = parts.FirstOrDefault(p => p[0] == "Health"); double v; if (h == null) return T(3, parts.Count == 0 ? "no battery here" : "the battery doesn't say"); return T(double.TryParse(h[1].Split('%')[0], NumberStyles.Float, C, out v) && v < 60 ? 1 : 0, h[1]); }
        static Tuple<int, string> Updates(Dictionary<string, object> d)
        {
            bool restart = Yes(d, "updates.restart_needed"); if (!Yes(d, "updates.known")) return restart ? T(1, "an update waits for a restart") : T(3, "can't be read here"); double s = Num(d, "updates.security"), n = Num(d, "updates.waiting"), age = Num(d, "updates.list_age_days");
            return s > 0 ? T(1, s.ToString("0", C) + " security updates wait" + (restart ? ", and a restart" : "")) : restart ? T(1, "an update waits for a restart") : age > 14 ? T(3, "can't tell: the list is " + age.ToString("0", C) + " days old") : T(0, n > 0 ? "no security updates wait, " + n.ToString("0", C) + " others do" : "none wait");
        }
        static Tuple<int, string> Log()
        {
            string note; var l = HerePc.Log(out note); foreach (int k in new[] { 4, 5, 6 }) { var e = l.FirstOrDefault(x => x[k] != ""); if (e != null) return T(k == 4 ? 2 : 1, (k == 4 ? "a drive error" : k == 5 ? "memory ran out" : "a program crashed") + ", " + e[3] + ": " + e[0]); } bool blind = note.Contains("none") || note.Contains("slow") || note.Contains("part"); return T(blind ? 3 : 0, blind ? "the system's log can't be read by this account" : "none since the start");
        }

        // ---------- the file the answers stand in, and the one run that writes them
        static Dictionary<string, object> State() { return Drawer.Read("allchecks", true) ?? new Dictionary<string, object>(); }
        internal static bool Running(Dictionary<string, object> s) { double pid = Num(s, "pid"); if (!(pid > 1) || !(Num(s, "done") < Num(s, "of"))) return false; return Nix.Read("/proc/" + pid.ToString("0", C) + "/cmdline").Replace('\0', ' ').TrimEnd().EndsWith(" allchecks", StringComparison.Ordinal); }   /* a number can be another program's by now */
        internal static Dictionary<string, object> Read() { return Tell(State(), DateTime.Now); }
        internal static Dictionary<string, object> Tell(Dictionary<string, object> s, DateTime now, bool? on = null)
        {
            bool run = on ?? Running(s); var kept = At(s, "checks") as Dictionary<string, object> ?? new Dictionary<string, object>(); var l = All.Select(j => { var k = At(kept, j.Id) as Dictionary<string, object>; DateTime t; bool good = k != null && DateTime.TryParseExact(At(k, "at") as string, "yyyy-MM-dd HH:mm", C, DateTimeStyles.None, out t) && (now - t).TotalDays < 7; return new { j, Lv = good ? (int)Num(k, "level") : 3, Says = good ? At(k, "says") as string ?? "" : "not checked in the last 7 days", At = good ? At(k, "at") as string : "" }; }).ToList();
            return new Dictionary<string, object> { { "running", run }, { "done", run ? (object)Num(s, "done") : null }, { "of", run ? (object)Num(s, "of") : null }, { "checking_now", run ? At(s, "now") as string ?? "" : "" },
                { "checks", l.OrderBy(z => z.Lv == 2 ? 0 : z.Lv == 1 ? 1 : z.Lv == 0 ? 2 : 3).Select(z => (object)new Dictionary<string, object> { { "id", z.j.Id }, { "check", z.j.Title }, { "level", (double)z.Lv }, { "says", z.Says }, { "checked_at", z.At } }).ToList() },
                { "note", "Level: 0 fine, 1 worth a look, 2 problem, 3 not known. Each answer is that check's last one: see checked_at." } };
        }
        // "" when done; else why not
        internal static string Do(string w)
        {
            if (w == "read") return ""; bool on = Running(State()); if (w == "stop") { if (!on) return "Nothing is running."; return Drawer.Write("allchecks-stop", true, new Dictionary<string, object>()) ? "" : "It can't be told to stop: the folder can't be written."; } if (on) return "";
            string me = Environment.ProcessPath; var i = new ProcessStartInfo(File.Exists("/usr/bin/setsid") ? "/usr/bin/setsid" : me) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = "/" }; if (i.FileName != me) i.ArgumentList.Add(me); i.ArgumentList.Add("allchecks");   /* a session of its own: it goes on when this terminal is closed */
            try { using (var p = Process.Start(i)) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < 5000) { Thread.Sleep(100); if (Running(State())) return ""; if (p.HasExited && i.FileName == me) break; } } } catch (System.ComponentModel.Win32Exception e) { return "It couldn't be started: " + e.Message; } return "It didn't start. Try again in a minute.";
        }
        [System.Runtime.InteropServices.DllImport("libc")] static extern int nice(int by);
        static readonly object one = new object();
        internal static int Work()
        {
            if (Running(State())) return 0; nice(10); Drawer.Drop("allchecks-stop", true); var s = State(); var kept = At(s, "checks") as Dictionary<string, object> ?? new Dictionary<string, object>(); int n = 0; Action<string> put = now => { lock (one) Drawer.Write("allchecks", true, new Dictionary<string, object> { { "pid", (double)Environment.ProcessId }, { "done", (double)n }, { "of", (double)All.Length }, { "now", now }, { "checks", kept } }); };
            put(All[0].Id); FullView.M = new Monitor(); Nix.Fill(FullView.M); var e = Engine1();
            foreach (var j in All)
            {
                if (Drawer.Read("allchecks-stop", true) != null) break; put(j.Id); Tuple<int, string> r = null; var job = j; var t = new Thread(() => { try { r = job.Do(e); } catch (Exception x) { if (x is OutOfMemoryException) throw; Program.Log("allchecks " + job.Id + ": " + x); r = T(3, "couldn't be checked"); } }) { IsBackground = true }; t.Start(); if (!t.Join(45000)) r = T(3, "it took too long");   /* one that hangs never holds up the rest */
                lock (one) kept[j.Id] = new Dictionary<string, object> { { "level", (double)(r.Item1 < 0 || r.Item1 > 3 ? 3 : r.Item1) }, { "says", r.Item2 }, { "at", DateTime.Now.ToString("yyyy-MM-dd HH:mm", C) } }; n++;
            }
            n = All.Length; put(""); Drawer.Drop("allchecks-stop", true); return 0;
        }
        public static int Cli(List<string> a)
        {
            bool json = a.Remove("--json"); string w = a.Count > 0 ? a[0].ToLowerInvariant() : "read"; if (a.Count > 1 || w != "read" && w != "start" && w != "stop") { Console.Error.WriteLine("usage: am allchecks [start | stop] [--json]"); return 2; }
            string no = Do(w); if (no != "") { Console.Error.WriteLine("allchecks: " + no); return 3; } var d = Read(); if (json) { Console.WriteLine(Json.Write(d)); return 0; } if (w == "stop") { Console.WriteLine(Am.In("32", "stopping after the check it is on")); return 0; }
            if ((bool)d["running"]) Console.WriteLine(Am.In("32", "running: " + ((double)d["done"]).ToString(C) + " of " + ((double)d["of"]).ToString(C) + "   (am allchecks shows the answers as they come, am allchecks stop ends it)"));
            foreach (Dictionary<string, object> x in (List<object>)d["checks"]) { int lv = (int)(double)x["level"]; Console.WriteLine(Am.In(lv == 2 ? "31" : lv == 1 ? "33" : lv == 0 ? "32" : "2", "  " + (lv == 2 ? "x " : lv == 1 ? "! " : lv == 0 ? "ok" : "- ") + " " + ((string)x["check"]).PadRight(30) + "  " + Am.Clean((string)x["says"]))); } return 0;
        }
    }
}
