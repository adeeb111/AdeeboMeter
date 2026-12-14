// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // Work that ran out of time but couldn't be stopped (a DNS lookup, a WMI call, a tool stuck in Windows) is let go - its
    // thread carries on until Windows answers. This counts them (isolation hunt 13 Dec, "timed-out work piling up"): past a
    // limit new work of that kind is refused at once instead of adding threads that would hang the same way, and the log says
    // so. Each one is taken off the count when it really ends.
    static class Stuck
    {
        public const int MaxDns = 16, MaxWork = 8;
        static int dns, work;
        public static int Dns { get { return Volatile.Read(ref dns); } }
        public static int Work { get { return Volatile.Read(ref work); } }
        public static bool DnsFull { get { return Dns >= MaxDns; } }
        public static bool WorkFull { get { return Work >= MaxWork; } }
        // a task that missed its deadline: counted until it ends
        public static void LetGo(Task t, bool isDns, string what)
        {
            int n = isDns ? Interlocked.Increment(ref dns) : Interlocked.Increment(ref work);
            if (n == (isDns ? MaxDns : MaxWork)) Program.Log("stuck: " + n + (isDns ? " name lookups" : " tasks") + " still waiting on Windows (" + what + ") - new ones are refused until some end");
            t.ContinueWith(_ => { if (isDns) Interlocked.Decrement(ref dns); else Interlocked.Decrement(ref work); }, TaskContinuationOptions.ExecuteSynchronously);
        }
        // the same for a thread let go: Ended() is called by the thread when it finally finishes
        public static void LetGoThread(string what)
        {
            int n = Interlocked.Increment(ref work);
            if (n == MaxWork) Program.Log("stuck: " + n + " tasks still waiting on Windows (" + what + ") - new ones are refused until some end");
        }
        public static void Ended() { Interlocked.Decrement(ref work); }
    }
}
