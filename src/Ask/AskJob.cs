// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// One check the person let Ask run (22 Dec 2026): it can be stopped - "cancel" in the chat, the window closing, Ask turned
// off, AdeeboMeter quitting. Only this check's own Toolkit.Run is told to stop, never one from the Toolbox or an assistant.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    sealed class AskJob
    {
        readonly bool wasOn = Cfg.AskOn; readonly List<Toolkit.Run> runs = new List<Toolkit.Run>(); volatile bool stopped; volatile List<string> got;
        public readonly DateTime At = DateTime.UtcNow; public readonly string Name; public readonly object Id; public readonly ManualResetEventSlim Ended = new ManualResetEventSlim(false);
        public AskJob(object id, string call, Dictionary<string, object> a) { Id = id; Name = NameOf(call, a); }
        public bool Stopped { get { return stopped; } }
        // true: stop now (Ask turned off while it ran counts too; the bench runs with Ask off from the start)
        public bool Off() { if (!stopped && wasOn && !Cfg.AskOn) Stop(); return stopped; }
        public void Stop() { lock (runs) { stopped = true; foreach (var r in runs) r.Stop = true; } var h = Halt; if (h != null) h(); }
        public Action Halt; public bool Quiet;   /* a model's answer (AskModel): what ends its request; Quiet: the strip with Stop waits 4 s, so a quick answer doesn't move the page */
        public void Add(Toolkit.Run r) { lock (runs) { runs.Add(r); if (stopped) r.Stop = true; } }
        public static bool Can(string call) { return call == "run_check" || Mcp.Measures(call); }
        internal static readonly Tuple<bool, string> Told = Tuple.Create(false, "Stopped.");

        static string Str(Dictionary<string, object> a, string k) { object v; return a != null && a.TryGetValue(k, out v) ? v as string ?? "" : ""; }
        static string NameOf(string call, Dictionary<string, object> a)
        {
            if (call == "model") return Str(a, "who"); if (call == "whats_wrong") return "What's wrong?"; if (call == "where_is_the_break") return "Where's the break?"; if (call == "diagnose") return "the diagnosis"; if (call == "pc_report") return "the check of this PC";
            if (call == "check_destination") return "the check of " + Draw.Trunc(Program.Plain(Str(a, "target")), 60); if (Str(a, "id") == "speedtest") return "the speed test"; return "the " + Draw.Trunc(Program.Plain(Str(a, "id")), 40) + " check";
        }
        // what a stopped check had measured: figures only. Its verdict, score and advice are left out - they were for a whole check
        public void Keep(Tuple<bool, string> r) { got = r != null && r.Item1 ? Measured(r.Item2) : new List<string>(); }
        static readonly Regex Judged = new Regex(@"\b(?:verdict|result|overall|summary|conclusion|score|grade|rating|finding|headline|quality|stopped|not (?:run|started|reached|finished|measured|available)|didn't|couldn't|cancell?ed)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static List<string> Measured(string text)
        {
            var l = new List<string>(); Action<string, string, string> add = (n, v, lv) =>
            {
                n = Program.Plain(n ?? "").Trim(); v = Program.Plain(v ?? "").Trim(); if (n == "" || !v.Any(char.IsDigit) || lv != "0" && lv != "1" && lv != "2" || Judged.IsMatch(n) || Judged.IsMatch(v)) return;
                string s = n + ": " + Draw.Trunc(v, 90); if (!l.Contains(s)) l.Add(s);
            };
            Dictionary<string, object> d = null; if ((text ?? "").TrimStart().StartsWith("{", StringComparison.Ordinal)) try { d = Json.ParseWhole(text) as Dictionary<string, object>; } catch (FormatException) { return l; }
            if (d != null)
            {
                foreach (var part in new[] { "rows", "steps", "observed", "evidence_for" })
                {
                    object o; var rows = d.TryGetValue(part, out o) ? o as List<object> : null; if (rows == null) continue;
                    foreach (var x in rows.OfType<Dictionary<string, object>>())
                    {
                        object lv; x.TryGetValue("level", out lv); string n = Str(x, "name"); if (n == "") n = Str(x, "step"); if (n == "") n = Str(x, "what"); string v = Str(x, "value"); if (v == "") v = Str(x, "seen");
                        add(n, v, lv is double ? ((double)lv).ToString("0", CultureInfo.InvariantCulture) : lv as string ?? "");
                    }
                }
                return l;
            }
            foreach (var line in (text ?? "").Split('\n').Skip(1)) { var m = Regex.Match(line, @"^\s*(?:\[([0-9])\] )?([^:\[]{2,40}): (.+?)(?: - .*)?\r?$"); if (m.Success) add(m.Groups[2].Value, m.Groups[3].Value, m.Groups[1].Success ? m.Groups[1].Value : "0"); }
            return l;
        }
        // off the window's thread: waits a moment for the checks to end, then says what happened
        public static string Say(List<AskJob> jobs, int ms = 3000)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms); var say = new List<string>();
            foreach (var j in jobs)
            {
                bool ended = j.Ended.Wait(Math.Max(0, (int)(until - DateTime.UtcNow).TotalMilliseconds)); var g = j.got; string s = "Stopped: " + j.Name + (j.Name.EndsWith("?", StringComparison.Ordinal) ? "" : ".");
                if (!ended) s += "\nOne step of it can't be interrupted: it runs out by itself, and what it finds isn't used.";
                else if (g != null && g.Count > 0) s += "\nMeasured before that. The check wasn't finished, so this is no conclusion:\n" + string.Join("\n", g.Take(6).Select(x => "• " + x)) + (g.Count > 6 ? "\n• and " + (g.Count - 6) + " more" : "");
                else s += "\nThere is no result from it.";
                say.Add(s);
            }
            return string.Join("\n", say);
        }
    }
}
