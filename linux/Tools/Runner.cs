// AdeeboMeter for Linux - a tool someone asked the engine for: this same program once more, for this one test. One at a time, ended at its
// limit, and what it found until then still counts. Its memory goes with it: the engine stays as small as before.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    static class Runner
    {
        static readonly object k = new object(); static string on = ""; static double since, speedAt = double.NegativeInfinity; static Process now; static bool over;
        const int Rest = 60;   /* seconds between two speed tests: each can take 500 MB */
        static double Sec { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }
        public static Tuple<bool, string> Run(string tool, string[] args)
        {
            var t = NetTools.Find(tool); if (t == null) return Tuple.Create(false, "This system has no tool \"" + tool + "\".");
            lock (k)
            {
                if (over) return Tuple.Create(false, "AdeeboMeter is stopping."); if (on != "") return Tuple.Create(false, "Another test is running (" + on.Replace('_', ' ') + ", " + Math.Round(Sec - since).ToString(CultureInfo.InvariantCulture) + " s so far). One at a time: try again in a moment.");
                double left = Rest - (Sec - speedAt); if (tool == "speed_test" && left > 0) return Tuple.Create(false, "A speed test ran a moment ago. The next one can start in " + Math.Ceiling(left).ToString(CultureInfo.InvariantCulture) + " s: each can use up to 500 MB."); on = tool; since = Sec;
            }
            try { return Go(t, args); } finally { lock (k) { on = ""; now = null; if (tool == "speed_test") speedAt = Sec; } }
        }
        static Tuple<bool, string> Go(NetTools.Tool t, string[] args)
        {
            var i = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true }; i.ArgumentList.Add(t.Id); foreach (var a in args) i.ArgumentList.Add(a); i.ArgumentList.Add("--live");
            var s = new Sheet(); string answer = null; var clock = Stopwatch.StartNew();
            using (var p = new Process { StartInfo = i })
            {
                p.OutputDataReceived += (o, e) =>
                {
                    if (string.IsNullOrEmpty(e.Data) || e.Data.Length > 200000) return; var d = Json.Parse(e.Data) as Dictionary<string, object>; if (d == null) return; object v, n, l;
                    lock (s) if (d.TryGetValue("answer", out v) && v is Dictionary<string, object>) answer = Json.Write(v); else if (d.TryGetValue("level", out l) && l is double && d.TryGetValue("name", out n) && n is string && d.TryGetValue("value", out v) && v is string) s.Row((int)(double)l, (string)n, (string)v);
                };
                p.ErrorDataReceived += (o, e) => { }; if (!p.Start()) return Tuple.Create(false, "The test couldn't be started."); lock (k) { now = p; if (over) Kill(p); } p.StandardInput.Close(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                bool whole = p.WaitForExit((t.Limit + 5) * 1000); if (!whole) { Kill(p); p.WaitForExit(2000); } else p.WaitForExit(1000);
                lock (s) { if (answer != null) return Tuple.Create(true, answer); if (s.Rows.Count == 0) return Tuple.Create(false, whole ? "The test ended without an answer." : "The test took too long and was stopped."); return Tuple.Create(true, NetTools.Answer(t.Id, args, s, false, clock.Elapsed.TotalSeconds)); }
            }
        }
        static void Kill(Process p) { try { p.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } catch (AggregateException) { } }
        public static void Stop() { lock (k) { over = true; if (now != null) Kill(now); } }
    }
}
