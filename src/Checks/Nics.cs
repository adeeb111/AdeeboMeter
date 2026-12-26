// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Net.NetworkInformation;

namespace AdeeboMeter
{
    // 26 Dec (Adeeb: "taking one reading and showing it multiple places"): the PC's network adapters, read once for everything that asks
    // within two seconds - a page or a report asked Windows for the same list up to ten times. A changed address reads it again at once.
    // The live sampler (Monitor) reads its own.
    static class Nics
    {
        const long KeepMs = 2000;
        static readonly object k = new object(); static NetworkInterface[] kept; static long at; static bool wired;
        public static int Reads;   /* how often Windows was asked (the self-test) */
        public static NetworkInterface[] All()
        {
            lock (k)
            {
                long now = Clock.Mono.Ticks / TimeSpan.TicksPerMillisecond;
                if (kept == null || now - at >= KeepMs || now < at)
                {
                    kept = null; kept = NetworkInterface.GetAllNetworkInterfaces(); at = now; Reads++;
                    if (!wired) { wired = true; try { NetworkChange.NetworkAddressChanged += delegate { Forget(); }; } catch (NetworkInformationException) { } }
                }
                return (NetworkInterface[])kept.Clone();
            }
        }
        public static void Forget() { lock (k) kept = null; }
    }
}
