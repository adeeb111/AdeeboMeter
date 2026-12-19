// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Runtime.InteropServices;

namespace AdeeboMeter
{
    // ================================================================== Windows' own "is there internet?" (the network icon's answer)
    // Windows already checks every network it joins (the same msftconnecttest.com request its tray icon uses). Reading its answer
    // sends nothing new, needs no admin, and keeps Settings' promise that the sign-in page check runs only inside a check you
    // start. A hotel or airport sign-in page answers TCP, so a first TCP reply alone must never read as green (review r2).
    static class WinNet
    {
        [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetworkListManager
        {
            [PreserveSig] int GetNetworks(int flags, [MarshalAs(UnmanagedType.IUnknown)] out object list);
            [PreserveSig] int GetNetwork(Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object net);
            [PreserveSig] int GetNetworkConnections([MarshalAs(UnmanagedType.IUnknown)] out object list);
            [PreserveSig] int GetNetworkConnection(Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object conn);
            [PreserveSig] int get_IsConnectedToInternet(out short yes);
            [PreserveSig] int get_IsConnected(out short yes);
            [PreserveSig] int GetConnectivity(out int flags);
        }
        const int V4Local = 0x20, V4Internet = 0x40, V6Local = 0x200, V6Internet = 0x400;
        static readonly object k = new object(); static DateTime at = DateTime.MinValue; static volatile int last = -1; static volatile bool broken;
        // 1 = Windows says internet, 0 = Windows says only the local network (a sign-in page, or nothing past the router),
        // -1 = not known (not Windows, the service didn't answer). Never waits: the answer kept from the last ask is returned, and a
        // fresh one is asked on a worker at most every 10 s (review r3: the Windows network service can be slow just after waking -
        // the sampler must never stop for it)
        static volatile bool asking; static volatile int gen;
        public static int Internet()
        {
            if (broken) return -1;
            bool due; lock (k) { due = !asking && (DateTime.UtcNow - at).TotalSeconds >= 10; if (due) { asking = true; at = DateTime.UtcNow; } }
            if (due) new System.Threading.Thread(Ask) { IsBackground = true, Name = "winnet", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
            return last;
        }
        // 1.1.8: the PC joined another network (or a VPN went on or off): the answer kept was about the last one - a sign-in page
        // must not borrow the last network's "internet" for 10 s. The next ask goes out at once; one already out can't land.
        public static void Forget() { lock (k) { gen++; last = -1; at = DateTime.MinValue; asking = false; } }   /* 19 Dec (T78-4): a new network asks at once, even while the old ask is still out (its answer can't land) */
        internal static int Last { get { return last; } }
        // an answer lands only on the network it was asked on
        internal static void Land(int askedGen, int v) { lock (k) if (askedGen == gen) last = v; }
        internal static int Gen { get { return gen; } }
        static void Ask()
        {
            object o = null; int g0 = gen;
            try
            {
                var t = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), false); if (t == null) { broken = true; last = -1; return; }
                o = Activator.CreateInstance(t); var nlm = (INetworkListManager)o; int f;
                Land(g0, nlm.GetConnectivity(out f) != 0 ? -1 : (f & (V4Internet | V6Internet)) != 0 ? 1 : (f & (V4Local | V6Local)) != 0 ? 0 : -1);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; broken = e is TypeLoadException || e is NotSupportedException || e is DllNotFoundException || e is EntryPointNotFoundException; Land(g0, -1); }   /* only "there's no such thing here" (Mono, a stripped Windows) stops the asking; a refusal or a busy service is asked again later */
            finally { if (o != null && Marshal.IsComObject(o)) try { Marshal.ReleaseComObject(o); } catch (ArgumentException) { } lock (k) if (gen == g0) asking = false; }
        }
    }
}
