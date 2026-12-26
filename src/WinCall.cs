// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AdeeboMeter
{
    // 26 Dec 2026: the few Windows features that exist only as "Windows Runtime" classes, as ordinary COM interfaces: .NET makes the
    // calls and does the counting. Ids and order are those in C:\Windows\System32\WinMetadata; _3, _4 ... are members not used here,
    // and the first three of each are the ones every such class has
    static class WinCall
    {
        [DllImport("combase.dll")] static extern int RoInitialize(int type);
        [DllImport("combase.dll")] static extern void RoUninitialize();
        [DllImport("combase.dll")] static extern int RoGetActivationFactory([MarshalAs(UnmanagedType.HString)] string cls, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

        [ComImport, Guid("9d11e77f-9ea6-47af-a6ec-46784c5ba254"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAppInstance
        {
            void _3(); void _4(); void _5(); void _6();
            [PreserveSig] int GetActivatedEventArgs(out IActivated args);
        }
        [ComImport, Guid("cf651713-cd08-4fd8-b697-a281b6544e2e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IActivated
        {
            void _3(); void _4(); void _5();
            [PreserveSig] int Kind(out int kind);
        }
        [ComImport, Guid("5074f851-950d-4165-9c15-365619481eea"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface INetwork
        {
            void _3(); void _4(); void _5(); void _6();
            [PreserveSig] int GetInternetConnectionProfile(out IProfile profile);
        }
        [ComImport, Guid("71ba143c-598e-49d0-84eb-8febaedcc195"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IProfile
        {
            void _3(); void _4(); void _5();
            [PreserveSig] int ProfileName([MarshalAs(UnmanagedType.HString)] out string name);
        }
        /* times are file times; the states are two numbers, both 0 = don't care */
        [ComImport, Guid("578c2528-4cd9-4161-8045-201cfd5b115c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IProfileUsage
        {
            void _3(); void _4(); void _5();
            [PreserveSig] int GetAttributedNetworkUsageAsync(long from, long to, long states, out IUsageAsked op);
        }
        /* the id of "an answer to come: a list of AttributedNetworkUsage", made from its parts the way Windows makes it (UUID 5) */
        [ComImport, Guid("9d8a4113-e7f3-552d-9a8c-1c25e2137253"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IUsageAsked
        {
            void _3(); void _4(); void _5(); void _6(); void _7();
            [PreserveSig] int GetResults(out IUsageList list);
        }
        [ComImport, Guid("6e7c44ad-7753-5437-9f79-970d391ff7c4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IUsageList
        {
            void _3(); void _4(); void _5();
            [PreserveSig] int GetAt(int i, out IUsage usage);
            [PreserveSig] int Size(out int n);
        }
        [ComImport, Guid("f769b039-eca2-45eb-ade1-b0368b756c49"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IUsage
        {
            void _3(); void _4(); void _5();
            [PreserveSig] int BytesSent(out ulong v);
            [PreserveSig] int BytesReceived(out ulong v);
            [PreserveSig] int AttributionName([MarshalAs(UnmanagedType.HString)] out string name);
        }
        [ComImport, Guid("00000036-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAsync
        {
            void _3(); void _4(); void _5(); void _6();
            [PreserveSig] int Status(out int st);
            [PreserveSig] int ErrorCode(out int hr);
            [PreserveSig] int Cancel();
        }

        internal static void Ok(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1)); }
        internal static void Free(object o) { if (o != null) Marshal.ReleaseComObject(o); }
        // the thread is made ready for these calls; true: End is owed. A window's thread already is (its own way, which is fine)
        internal static bool Begin() { return RoInitialize(1) >= 0; }
        internal static void End(bool owed) { if (owed) RoUninitialize(); }
        internal static T Factory<T>(string cls) where T : class { object f; var g = typeof(T).GUID; Ok(RoGetActivationFactory(cls, ref g, out f)); return (T)f; }
        // a question no longer needed: told to stop if it still runs, then let go
        internal static void Drop(object op)
        {
            if (op == null) return;
            try { var a = (IAsync)op; int st; if (a.Status(out st) >= 0 && st == 0) a.Cancel(); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            finally { Free(op); }
        }
        // waits for an answer Windows works on; the caller then takes it with GetResults
        internal static void Wait(object op, int ms)
        {
            var a = (IAsync)op; var w = System.Diagnostics.Stopwatch.StartNew(); int st, hr;
            for (;;)
            {
                Ok(a.Status(out st)); if (st != 0) break;
                if (w.ElapsedMilliseconds > ms) { a.Cancel(); throw new TimeoutException("Windows didn't answer in " + ms / 1000 + " s"); }
                Thread.Sleep(15);
            }
            if (st == 3) { Ok(a.ErrorCode(out hr)); Ok(hr); }
            if (st != 1) throw new InvalidOperationException("Windows stopped the question");
        }
    }
}
