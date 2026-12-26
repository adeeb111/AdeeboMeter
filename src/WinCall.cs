// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AdeeboMeter
{
    // 26 Dec 2026: the few Windows features that exist only as "Windows Runtime" classes, called directly by their place in the
    // class's table, the way Ask/WebView2.cs calls the browser. They went through .NET's own layer for Store apps before, which
    // 1.1.8 never used. The places and ids are those in C:\Windows\System32\WinMetadata; slot 6 is a class's first own call
    static class WinCall
    {
        [DllImport("combase.dll")] static extern int RoInitialize(int type);
        [DllImport("combase.dll")] static extern void RoUninitialize();
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr cls, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr h, out int length);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int OutPtr(IntPtr self, out IntPtr v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int OutInt(IntPtr self, out int v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int OutLong(IntPtr self, out ulong v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int AtPtr(IntPtr self, int i, out IntPtr v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int NoArg(IntPtr self);

        internal static T Slot<T>(IntPtr o, int slot) where T : class
        {
            if (o == IntPtr.Zero) throw new InvalidOperationException("Windows gave nothing back");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T));
        }
        internal static void Ok(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1)); }
        internal static void Free(ref IntPtr o) { if (o != IntPtr.Zero) { Marshal.Release(o); o = IntPtr.Zero; } }
        // the thread is made ready for these calls; true: End is owed. A window's thread already is (its own way, which is fine)
        internal static bool Begin() { return RoInitialize(1) >= 0; }
        internal static void End(bool owed) { if (owed) RoUninitialize(); }
        internal static IntPtr Factory(string cls, string iid)
        {
            IntPtr h, f; Ok(WindowsCreateString(cls, cls.Length, out h));
            try { var g = new Guid(iid); Ok(RoGetActivationFactory(h, ref g, out f)); return f; } finally { WindowsDeleteString(h); }
        }
        internal static IntPtr As(IntPtr o, string iid) { IntPtr r; var g = new Guid(iid); Ok(Marshal.QueryInterface(o, ref g, out r)); return r; }
        internal static IntPtr Ptr(IntPtr o, int slot) { IntPtr v; Ok(Slot<OutPtr>(o, slot)(o, out v)); return v; }
        internal static int Int(IntPtr o, int slot) { int v; Ok(Slot<OutInt>(o, slot)(o, out v)); return v; }
        internal static ulong Long(IntPtr o, int slot) { ulong v; Ok(Slot<OutLong>(o, slot)(o, out v)); return v; }
        internal static string Text(IntPtr o, int slot)
        {
            IntPtr h = Ptr(o, slot); if (h == IntPtr.Zero) return "";
            try { int n; IntPtr b = WindowsGetStringRawBuffer(h, out n); return Marshal.PtrToStringUni(b, n); } finally { WindowsDeleteString(h); }
        }
        // waits for an answer Windows works on (IAsyncInfo: 7 its state, 8 its error, 9 stop); the answer itself is slot 8 of op
        // a question no longer needed: told to stop if it still runs, then let go
        internal static void Drop(ref IntPtr op)
        {
            if (op == IntPtr.Zero) return; IntPtr info = IntPtr.Zero;
            try { info = As(op, "00000036-0000-0000-c000-000000000046"); if (Int(info, 7) == 0) Slot<NoArg>(info, 9)(info); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            finally { Free(ref info); Free(ref op); }
        }
        internal static IntPtr Wait(IntPtr op, int ms)
        {
            IntPtr info = As(op, "00000036-0000-0000-c000-000000000046");
            try
            {
                var w = System.Diagnostics.Stopwatch.StartNew(); int st;
                while ((st = Int(info, 7)) == 0) { if (w.ElapsedMilliseconds > ms) { Slot<NoArg>(info, 9)(info); throw new TimeoutException("Windows didn't answer in " + ms / 1000 + " s"); } Thread.Sleep(15); }
                if (st == 3) Ok(Int(info, 8)); if (st != 1) throw new InvalidOperationException("Windows stopped the question");
                return Ptr(op, 8);
            }
            finally { Free(ref info); }
        }
    }
}
