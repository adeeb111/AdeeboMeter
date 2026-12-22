// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    // 22 Dec: an answer keeps its stated limit on a busy PC too (pc_report took 142 s of its 60, diagnose over 150). The work runs
    // on its own thread; at the limit it is told to stop, given 2 s, then let go: it ends at its next step and starts nothing new.
    static class Within
    {
        internal sealed class Up : Exception { public Up() : base("the time allowed is over") { } }
        internal const int Report = 60, Break = 60, Whats = 60, Dest = 60, Diagnose = 120;   /* seconds: what the questions' own texts promise */

        // true: the work finished. stop says whether to go on; step throws Up on the work's own thread once the time is over
        internal static bool Run(double seconds, string name, Action<Func<bool>, Action> work)
        {
            if (Stuck.WorkFull) throw new InvalidOperationException(Stuck.Work + " earlier checks are still stuck waiting on Windows - try again later or restart AdeeboMeter");
            bool over = false; int gone = 0; Exception err = null; Thread th = null; Func<bool> stop = () => Volatile.Read(ref over); Action step = () => { if (stop() && Thread.CurrentThread == th) throw new Up(); };
            th = new Thread(() => { try { work(stop, step); } catch (Up) { } catch (Exception e) { err = e; } finally { if (Interlocked.Exchange(ref gone, 2) == 1) Stuck.Ended(); } }) { IsBackground = true, Name = name };
            th.Start(); bool inTime = th.Join((int)Math.Max(0, (seconds - 2) * 1000));
            if (!inTime) { Volatile.Write(ref over, true); if (!th.Join(2000) && Interlocked.CompareExchange(ref gone, 1, 0) == 0) { Stuck.LetGoThread(name); Program.Log(name + " let go after " + seconds + " s"); return false; } }
            if (err != null) { if (err is OutOfMemoryException) throw err; throw new InvalidOperationException(err.Message, err); }
            return inTime;
        }
        // one part of a report with a deadline: its value, or a TimeoutException the report already says as "couldn't be read"
        internal static T Part<T>(Toolkit.Run run, string name, Func<Toolkit.Run, T> f)
        {
            if (run == null || run.Deadline == DateTime.MinValue) return f(run);
            double left = (run.Deadline - DateTime.UtcNow).TotalSeconds; if (left < 1 || run.Stop) throw new TimeoutException("not read in the time allowed");
            T got = default(T); var own = new Toolkit.Run { Deadline = run.Deadline };
            bool whole; try { whole = Run(left, name, (stop, step) => { T g = f(own); if (!stop()) got = g; }); } catch (InvalidOperationException e) { if (e.InnerException is TimeoutException) throw new TimeoutException(e.InnerException.Message, e); throw; }
            if (!whole) { own.Stop = true; throw new TimeoutException("not read in the time allowed"); }
            return got;
        }
        // what an answer that was cut says: what is missing, and how to get it
        internal static void Say(Dictionary<string, object> d, int seconds, IEnumerable<string> missing, string how)
        {
            d["complete"] = false; d["stopped_after_seconds"] = (double)seconds; d["not_measured"] = missing.Cast<object>().ToList(); d["to_get_the_rest"] = how;
        }
    }
}
