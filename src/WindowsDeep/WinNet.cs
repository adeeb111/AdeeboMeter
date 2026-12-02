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
        static readonly object k = new object(); static DateTime at = DateTime.MinValue; static int last = -1; static bool broken;
        // 1 = Windows says internet, 0 = Windows says only the local network (a sign-in page, or nothing past the router),
        // -1 = not known (not Windows, the service didn't answer). Asked at most every 10 s.
        public static int Internet()
        {
            lock (k)
            {
                if (broken) return -1;
                if ((DateTime.UtcNow - at).TotalSeconds < 10) return last;
                at = DateTime.UtcNow; object o = null;
                try
                {
                    var t = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), false); if (t == null) { broken = true; return last = -1; }
                    o = Activator.CreateInstance(t); var nlm = (INetworkListManager)o; int f;
                    if (nlm.GetConnectivity(out f) != 0) return last = -1;
                    last = (f & (V4Internet | V6Internet)) != 0 ? 1 : (f & (V4Local | V6Local)) != 0 ? 0 : -1;
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; broken = !(e is COMException); last = -1; }   /* no such COM class (Mono, a stripped Windows): stop asking */
                finally { if (o != null && Marshal.IsComObject(o)) try { Marshal.ReleaseComObject(o); } catch (ArgumentException) { } }
                return last;
            }
        }
    }
}
