// AdeeboMeter's engine - the program itself: "run" is the engine (the service starts it), everything else asks the running engine.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        static partial void All(ref int failed, ref bool ran);
        internal static int Run() { int failed = 0; bool ran = false; All(ref failed, ref ran); if (!ran) { Console.Error.WriteLine("This build has no self-test in it."); return 1; } return failed == 0 ? 0 : 1; }
    }

    static class App
    {
        static readonly string Help =
"AdeeboMeter for " + Place.Name + @" - watches this device and its network, and answers when asked.

  adeebometer status              how the network is now
  adeebometer outages [when]      when the internet was out: last_night, today, yesterday, week, yyyy-mm-dd
  adeebometer away [when]         what happened while you were away: last_night, today, yesterday, or hours like 12
  adeebometer events [after]      what happened after that number
  adeebometer health              how this device feels: heat, power, memory, disk
  adeebometer device              what it needs: failed services, drives, updates, why it last started
  adeebometer vitals              the device in depth, and what is usual at this hour
  adeebometer trend heat [week]   how one reading or sensor was: heat, memory, watts, temperature ... (week, month, year)
  adeebometer moment 14:10        what was going on in it at that time
  adeebometer programs            who uses it: each service by its name
  adeebometer sensors             warmth, humidity, air pressure, CO2 ...: whatever sensors are there
  adeebometer around              the home's devices, ad blocker, AI, containers, backups
      --json                      the same, as the raw answer

  adeebometer machines            My Machines: your own computers in one place. Read only, home network only, off until you switch it on
      machines on | off           this one collects for the others
      machines add                a code to type on another machine
      machines join CODE [ADDR]   this one sends to the machine that made the code
      machines every 24|12|6|1    how often each one sends, in hours
      machines remove NAME        let one go | machines leave: this one leaves
      machines always NAME        it should never be off: silent is a trouble then (again: back to normal)

" + NetTools.Help() + @"
      --json                      the whole answer, with the numbers

  adeebometer ask <tool> [json]   one question the way an assistant asks it
  adeebometer mcp                 for an assistant (MindBot): questions on stdin, answers on stdout
  adeebometer run                 the engine itself (the service does this)
      --data DIR --run DIR --conf FILE
  adeebometer selftest | version | help

To let another user ask: " + Place.LetIn;

        static int Main(string[] argv)
        {
            string conf = Place.Conf; bool json = false, live = false; var a = new List<string>();
            for (int i = 0; i < argv.Length; i++)
            {
                string x = argv[i]; if (x == "--json") json = true; else if (x == "--live") live = true; else if (x == "--help" || x == "-h") a.Insert(0, "help"); else if (x == "--version") a.Insert(0, "version");
                else if (x == "--data" || x == "--run" || x == "--conf") { if (++i >= argv.Length || argv[i] == "") return Wrong(x + " needs a " + (x == "--conf" ? "file" : "folder") + "."); string v; try { v = Path.GetFullPath(argv[i]); } catch (ArgumentException) { return Wrong(x + ": that is no path."); } if (x == "--data") Cfg.DataDir = v; else if (x == "--run") Cfg.RunDir = v; else conf = v; }
                else if (x.StartsWith("--", StringComparison.Ordinal)) return Wrong("There is no option " + x + "."); else a.Add(x);
            }
            string cmd = a.Count > 0 ? a[0] : "help"; var tool = NetTools.Find(cmd); if (tool != null) return NetTools.Cli(tool, a.Skip(1).ToArray(), json, live); int max = cmd == "ask" ? 3 : cmd == "outages" || cmd == "events" || cmd == "away" ? 2 : cmd == "trend" || cmd == "moment" ? 3 : cmd == "machines" ? 4 : 1; if (a.Count > max && cmd != "help" && cmd != "version") return Wrong("Too much after \"" + cmd + "\": " + a[max]); string arg = a.Count > 1 ? a[1] : "";
            switch (cmd)
            {
                case "run": return Engine(conf);
                case "status": return Show(cmd, null, json, Status);
                case "health": return Show(cmd, null, json, Health);
                case "device": return Show(cmd, null, json, Device);
                case "vitals": return Show(cmd, null, json, Vitals1);
                case "programs": return Show(cmd, null, json, Programs1);
                case "sensors": return Show(cmd, null, json, Sensors1);
                case "around": return Show(cmd, null, json, Around);
                case "trend": { var q = new Dictionary<string, object> { { "what", arg == "" ? "heat" : arg } }; if (a.Count > 2) q["when"] = a[2]; return Show(cmd, q, json, Trend); }
                case "moment": return arg == "" ? Wrong("moment takes a time: 14:10, or 2026-12-30 14:10.") : Show(cmd, new Dictionary<string, object> { { "time", a.Count > 2 ? arg + " " + a[2] : arg } }, json, Moment);
                case "outages": { DateTime f, t; string w, bad = Mcp.Window(arg.ToLowerInvariant(), 0, DateTime.Now, out f, out t, out w); return bad != "" ? Wrong(bad) : Show(cmd, arg == "" ? null : new Dictionary<string, object> { { "when", arg } }, json, Outages); }
                case "away": { double h; return Show("away_summary", arg == "" ? null : double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out h) ? new Dictionary<string, object> { { "hours", h } } : new Dictionary<string, object> { { "when", arg } }, json, Away1); }
                case "events": { long n = 0; if (arg != "" && (!long.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out n))) return Wrong("events takes an event number, 0 or more."); return Show("events_since", new Dictionary<string, object> { { "after", (double)n } }, json, Events); }
                case "ask":
                    {
                        bool desk = Mcp.HasDesk && Mcp.Desk.Any(t => t[0] == arg); if (!desk && !Mcp.Tools.Any(t => t[0] == arg)) return Wrong((arg == "" ? "ask needs a tool" : "There is no tool \"" + arg + "\"") + ": " + string.Join(", ", Mcp.Tools.Select(t => t[0])) + "."); Dictionary<string, object> args = null;
                        if (a.Count > 2) { args = Json.Closed(a[2]) ? Json.ParseWhole(a[2]) as Dictionary<string, object> : null; if (args == null) return Wrong("The inputs have to be a JSON object, like {\"when\":\"today\"}."); } if (desk) { var r = Mcp.DeskRun(arg, Json.Write(args ?? new Dictionary<string, object>())); (r.Item1 ? Console.Out : Console.Error).WriteLine(r.Item2); return r.Item1 ? 0 : 1; } return Show(arg, args, true, null);
                    }
                case "machines": return Machines(a.Skip(1).ToArray(), json);
                case "mcp": return Door.Bridge();
                case "selftest": return SelfTest.Run();
                case "version": Console.WriteLine("AdeeboMeter " + Program.Version); return 0;
                case "help": Console.WriteLine(Help); return 0;
                default: return Wrong("There is no command \"" + cmd + "\".");
            }
        }
        static int Wrong(string s) { Console.Error.WriteLine(Plain(s)); Console.Error.WriteLine("adeebometer help shows what there is."); return 2; }

        // ---------- the engine
        static int Engine(string conf)
        {
            var stop = new ManualResetEvent(false); Action<PosixSignalContext> on = c => { c.Cancel = true; stop.Set(); };
            using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, on)) using (PosixSignalRegistration.Create(PosixSignal.SIGINT, on)) using (PosixSignalRegistration.Create(PosixSignal.SIGHUP, on))
            {
                Cfg.Load(conf); try { Directory.CreateDirectory(Cfg.DataDir); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("the history folder can't be made: " + e.Message); return 1; }
                bool taken; using (var mine = Lock(out taken))
                {
                    if (taken) { Program.Log("AdeeboMeter is already running with this history (" + Cfg.DataDir + ") - one engine is enough"); return 3; }
                    var m = new AdeeboMeter.Engine(); m.Start(); Hub.Mine = () => Mcp.MyReport(m); Door.Open(m); Hub.Start(); var often = new Timer(z => { try { Hub.Tick(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines: " + e.Message); } }, null, 90000, 60000); Service.Ready(); Program.Log("AdeeboMeter " + Program.Version + " is watching. History: " + Cfg.DataDir);
                    stop.WaitOne(); Runs.Save(true, true); Service.Stopping(); new Thread(() => { Thread.Sleep(35000); Program.Log("stopping took too long - ended"); Environment.Exit(0); }) { IsBackground = true }.Start();   /* what happened is on the disk already, line by line */
                    often.Dispose(); Hub.Stop(); Runner.Stop(); Host.Ending(); Door.Close(); m.Stop(); Program.Log("stopped"); return 0;
                }
            }
        }
        // held as long as this engine lives; the system lets it go by itself, also after a kill
        static FileStream Lock(out bool taken)
        {
            taken = false; string f = Path.Combine(Cfg.DataDir, "lock");
            try { return new FileStream(f, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException e) { if (Sys.HeldByAnother(e)) { taken = true; return null; } Program.Log("lock: " + e.Message + " - going on without it"); return null; }   /* a worn card that can only be read: watching goes on */
            catch (UnauthorizedAccessException e) { Program.Log("lock: " + e.Message + " - going on without it"); return null; }
        }

        // ---------- asking, and saying it in short
        static int Show(string tool, Dictionary<string, object> args, bool json, Action<Dictionary<string, object>> say)
        {
            var r = Door.Ask(tool, args); if (!r.Item1) { Console.Error.WriteLine(Plain(r.Item2)); return 1; } if (json || say == null) { Console.WriteLine(r.Item2); return 0; }
            var d = Json.Parse(r.Item2) as Dictionary<string, object>; if (d == null) { Console.Error.WriteLine("AdeeboMeter's answer couldn't be read."); return 1; } say(d); return 0;
        }
        static string Plain(string s) { return new string((s ?? "").Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray()); }   /* a Wi-Fi name can hold anything, also what moves a terminal's cursor */
        static object O(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        static string S(Dictionary<string, object> d, string k, string none = "") { var v = O(d, k); return v is string ? Plain((string)v) : v is double ? ((double)v).ToString("0.#", CultureInfo.InvariantCulture) : v is bool ? (bool)v ? "yes" : "no" : none; }
        static Dictionary<string, object> D(object v) { return v as Dictionary<string, object> ?? new Dictionary<string, object>(); }
        static List<object> Ls(Dictionary<string, object> d, string k) { return O(d, k) as List<object> ?? new List<object>(); }
        static void Away1(Dictionary<string, object> d) { Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "heard_from").Select(D)) Console.WriteLine("  " + S(x, "machine").PadRight(24) + (S(x, "until") == "" ? "can't tell" : "told until " + S(x, "until"))); }
        static void Status(Dictionary<string, object> d)
        {
            Console.WriteLine(S(d, "state").Replace('_', ' ') + " (" + S(d, "how_sure") + ") since " + S(d, "since", "-")); Console.WriteLine(S(d, "verdict")); var p = D(O(d, "path"));
            foreach (var h in new[] { "home_network", "provider", "names", "internet" }) { var x = D(O(p, h)); var l = O(x, "level"); Console.WriteLine("  " + (l is double && (double)l < 3 ? new[] { "ok  ", "look", "BAD " }[(int)(double)l] : "?   ") + "  " + h.Replace('_', ' ').PadRight(13) + S(x, "says")); } var on = O(d, "starts_with_system"); if (on != null) Console.WriteLine("  restart        " + (S(D(on), "on") == "yes" ? "starts with the system" : "doesn't start with the system - " + S(D(on), "why_not")));
        }
        static void Outages(Dictionary<string, object> d)
        {
            Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "outages").Select(D)) Console.WriteLine("  " + S(x, "start") + " - " + (S(x, "ongoing") == "yes" ? "now" : S(x, "end", "end not seen (still down at " + S(x, "still_down_at") + ")")) + (S(x, "minutes") != "" ? "  " + S(x, "minutes") + " min" : "") + "  " + S(x, "cause").Replace('_', ' '));
            foreach (var x in Ls(d, "also").Select(D)) Console.WriteLine("  " + S(x, "time") + "  " + S(x, "what"));
        }
        static void Events(Dictionary<string, object> d)
        {
            var l = Ls(d, "events").Select(D).ToList(); if (l.Count == 0) Console.WriteLine("Nothing new."); foreach (var x in l) Console.WriteLine(S(x, "id").PadLeft(6) + "  " + S(x, "time") + "  " + S(x, "kind").PadRight(9) + (S(x, "major") == "yes" ? "! " : "  ") + S(x, "what")); if (S(d, "more_waiting") == "yes") Console.WriteLine("There is more: adeebometer events " + S(d, "ask_next_with_after")); if (l.Count == 0 && S(d, "note").StartsWith("Numbers", StringComparison.Ordinal)) Console.WriteLine(S(d, "note"));
        }
        static void Device(Dictionary<string, object> d)
        {
            Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "wrong").Select(D).Skip(1)) Console.WriteLine("  " + S(x, "what")); Console.WriteLine();
            var s = D(O(d, "services")); Console.WriteLine("  services   " + (S(s, "known") == "yes" ? S(s, "watched") + " watched, " + Ls(s, "failed").Count + " failed, " + Ls(s, "restarting").Count + " starting again and again" : "not known here"));
            foreach (var x in Ls(d, "storage").Select(D)) { double u = O(x, "used_pct") is double ? (double)O(x, "used_pct") : 0; int n = (int)Math.Round(Math.Max(0, Math.Min(100, u)) / 5); Console.WriteLine("  storage    [" + new string('#', n) + new string('.', 20 - n) + "] " + S(x, "used_pct").PadLeft(4) + "%  " + Host.Size(O(x, "free_gb") is double ? (double)O(x, "free_gb") : 0) + " free  " + S(x, "mount") + (S(x, "read_only") == "yes" ? "  (read only)" : "") + (O(x, "full_in_days") != null ? "  (full in " + S(x, "full_in_days") + " days)" : "")); }
            var u2 = D(O(d, "updates")); Console.WriteLine("  updates    " + (S(u2, "known") == "yes" ? S(u2, "waiting") + " waiting, " + S(u2, "security") + " for security" + (S(u2, "kept_back") != "0" && S(u2, "kept_back") != "" ? ", " + S(u2, "kept_back") + " kept back" : "") : "not known here") + (S(u2, "restart_needed") == "yes" ? ", restart needed" : "")); var b = D(O(d, "started")); Console.WriteLine("  started    " + S(b, "at", "-") + (S(b, "why") != "" ? "  " + S(b, "why") : ""));
        }
        static void Vitals1(Dictionary<string, object> d)
        {
            Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "readings").Select(D)) Console.WriteLine("  " + (S(x, "unusual") == "yes" ? "! " : "  ") + S(x, "what").PadRight(40) + S(x, "says").PadRight(16) + (S(x, "usual") != "" ? "usually " + S(x, "usual") : "")); var c = Ls(d, "cores_pct"); if (c.Count > 0) Console.WriteLine("    each core: " + string.Join("  ", c.OfType<double>().Select(z => z.ToString("0", CultureInfo.InvariantCulture) + "%"))); if (S(d, "not_measured") != "") Console.WriteLine("    " + S(d, "not_measured")); if (S(d, "drive_is") != "") Console.WriteLine("    drive: " + S(d, "drive_is"));
        }
        static void Programs1(Dictionary<string, object> d) { Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "programs").Select(D).Take(30)) Console.WriteLine("  " + S(x, "name").PadRight(28) + (S(x, "processor_pct", "-") + "%").PadLeft(7) + (S(x, "memory_mb", "-") + " MB").PadLeft(10) + (S(x, "written_today_mb") == "" ? "" : "   wrote " + S(x, "written_today_mb") + " MB today") + (S(x, "restarted_by_the_system") != "" && S(x, "restarted_by_the_system") != "0" ? "   started again " + S(x, "restarted_by_the_system") + " times" : "") + (S(x, "grows") == "yes" ? "   grows" : "")); if (S(d, "note") != "") Console.WriteLine(S(d, "note")); }
        static void Sensors1(Dictionary<string, object> d) { Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "sensors").Select(D)) Console.WriteLine("  " + (S(x, "unusual") == "yes" ? "! " : "  ") + S(x, "what").PadRight(38) + S(x, "says").PadRight(14) + S(x, "goes").PadRight(9) + (S(x, "least_24h") == "" ? "" : "24 h: " + S(x, "least_24h") + " - " + S(x, "most_24h")).PadRight(24) + S(x, "name")); }
        static void Trend(Dictionary<string, object> d)
        {
            Console.WriteLine(S(d, "summary")); var l = Ls(d, "parts").Select(D).ToList(); double top = l.Select(x => O(x, "average") as double? ?? 0).DefaultIfEmpty(0).Max(); foreach (var x in l) { double v = O(x, "average") as double? ?? 0; Console.WriteLine("  " + S(x, "from").PadRight(17) + new string('#', top <= 0 ? 0 : (int)Math.Round(30 * Math.Max(0, v) / top)).PadRight(31) + S(x, "average") + "  (" + S(x, "least") + " - " + S(x, "most") + ")"); }
        }
        static void Moment(Dictionary<string, object> d) { Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "readings").Concat(Ls(d, "sensors")).Select(D)) Console.WriteLine("  " + S(x, "what").PadRight(40) + S(x, "says").PadRight(16) + (S(x, "hour_before") != "" ? "the hour before: " + S(x, "hour_before") : "")); foreach (var x in Ls(d, "events").Select(D)) Console.WriteLine("  " + S(x, "time") + "  " + S(x, "what")); }
        static void Around(Dictionary<string, object> d)
        {
            Console.WriteLine(S(d, "summary")); foreach (var x in Ls(d, "devices").Select(D)) Console.WriteLine("  " + (S(x, "here") == "yes" ? "here  " : "gone  ") + S(x, "address").PadRight(17) + S(x, "name", S(x, "kind", "-")).PadRight(30) + (S(x, "here") == "yes" ? "" : "last seen " + S(x, "last_seen"))); foreach (var x in Ls(d, "containers").Select(D)) Console.WriteLine("  container " + S(x, "id") + "  " + S(x, "main_program").PadRight(18) + S(x, "processor_pct") + "%  " + S(x, "memory_mb") + " MB"); foreach (var x in Ls(d, "backups").Select(D)) Console.WriteLine("  backup    " + S(x, "name") + "  " + S(x, "state") + "  " + S(x, "last"));
            var ai = D(O(d, "ai")); foreach (var x in Ls(ai, "models").Select(D)) Console.WriteLine("  AI model  " + S(x, "name") + (S(x, "loaded") == "yes" ? "  loaded" : "") + (S(x, "size_mb") != "" ? "  " + S(x, "size_mb") + " MB" : "")); if (S(ai, "how_it_runs") != "") Console.WriteLine("            " + S(ai, "how_it_runs")); if (Ls(ai, "programs").Count > 0) Console.WriteLine("  AI runs   " + Plain(string.Join(", ", Ls(ai, "programs")))); if (S(ai, "board") != "") Console.WriteLine("  AI board  " + S(ai, "board"));
        }
        // My Machines from the command line
        static int Machines(string[] a, bool json)
        {
            string what = a.Length == 0 ? "fresh" : a[0]; var q = new Dictionary<string, object> { { "do", what } }; if (what == "every") { double h; q["hours"] = a.Length > 1 && double.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out h) ? h : 0; } if (what == "join") { if (a.Length < 2) return Wrong("machines join takes the code from the other machine: K7QF-2M8P-9DXR."); q["code"] = a[1]; if (a.Length > 2) q["address"] = a[2]; } string why;
            if (what == "remove" || what == "always") { if (a.Length < 2) return Wrong("machines " + what + " takes a machine's name."); var v = Door.Machines(new Dictionary<string, object> { { "do", "view" } }, out why); var one = v == null ? null : Ls(D(O(v, "view")), "machines").Select(D).Where(m => S(m, "id") != "" && (S(m, "name").Equals(a[1], StringComparison.OrdinalIgnoreCase) || S(m, "id") == a[1])).ToList(); if (one != null && one.Count > 1) return Wrong("There is more than one \"" + a[1] + "\": " + string.Join(", ", one.Select(m => S(m, "id"))) + ". Give its number."); q["id"] = one == null || one.Count == 0 ? "-" : S(one[0], "id"); if (what == "always") q["on"] = one == null || one.Count == 0 || S(one[0], "always") != "yes"; }
            var d = Door.Machines(q, out why); if (d == null) { Console.Error.WriteLine(Plain(why)); return 1; } if (json) { Console.WriteLine(Json.Write(d)); return S(d, "problem") == "" ? 0 : 1; } if (S(d, "problem") != "") { Console.Error.WriteLine(S(d, "problem")); return 1; }
            string addr = S(d, "address"); if (what == "add") { Console.WriteLine("On the other machine, within five minutes:\n\n  code      " + S(d, "code") + "\n  address   " + addr + "\n\nWindows: Settings, My Machines. Linux: adeebometer machines join " + S(d, "code") + " " + addr.Split(',')[0]); return 0; }
            bool on = S(d, "on") == "yes", joined = S(d, "joined") == "yes"; if (!on && !joined) { Console.WriteLine("My Machines is off. adeebometer machines on: this one collects. adeebometer machines join CODE: this one sends to another."); return 0; } string trouble = S(d, "trouble");
            Console.WriteLine((on ? "This device collects, at " + addr + " port " + Mate.Port : "This device sends to " + S(d, "to") + (S(d, "sent") == "" ? "" : ", last " + When(S(d, "sent")))) + ". Every machine sends " + (S(d, "every") == "24" ? "once a day." : S(d, "every") == "1" ? "every hour." : "every " + S(d, "every") + " hours.")); if (trouble != "") Console.WriteLine(trouble); var all = Ls(D(O(d, "view")), "machines").Select(D).ToList(); if (all.Count < 2 && on) Console.WriteLine("No other machine yet: adeebometer machines add");
            foreach (var m in all) { var l = O(m, "lv"); bool late = S(m, "late") == "yes"; Console.WriteLine("  " + (late ? "away" : l is double && (double)l < 3 ? new[] { "ok  ", "look", "BAD " }[(int)(double)l] : "?   ") + "  " + S(m, "name").PadRight(18) + (S(m, "seen") == "" ? "nothing came yet" : S(m, "head")) + (S(m, "collects") == "yes" || S(m, "seen") == "" ? "" : "  (" + When(S(m, "seen")) + ")")); } return 0;
        }
        static string When(string utc) { var t = Report1.Time(utc); return t == DateTime.MinValue ? "" : t.ToLocalTime().ToString(t.ToLocalTime().Date == DateTime.Today ? "'today' HH:mm" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); }
        static void Health(Dictionary<string, object> d)
        {
            Console.WriteLine(S(d, "feels")); Action<string, string, string> row = (n, k, u) => { if (O(d, k) != null) Console.WriteLine("  " + n.PadRight(11) + S(d, k) + u); };
            row("heat", "heat_c", " °C"); row("processor", "cpu_pct", "%"); row("memory", "memory_pct", "% used"); row("disk", "disk_free_gb", " GB free"); row("up", "up_hours", " h"); row("model", "model", "");
        }
    }
}
