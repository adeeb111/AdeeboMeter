using System.Threading;

namespace AdeeboMeter
{
    // 26 Dec: Thread.Start waits until the new thread has begun. One created below normal gets no turn on a busy PC, so the
    // window that started it stood still for up to 16 seconds. It begins at normal priority and is lowered right after
    static class Low
    {
        internal static void StartLow(this Thread t, ThreadPriority p = ThreadPriority.BelowNormal)
        {
            t.Start(); try { t.Priority = p; } catch (ThreadStateException) { /* it has finished already */ }
        }
    }
}
