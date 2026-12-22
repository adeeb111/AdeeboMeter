# Test build only: after the window closes, let go of Windows' UI Automation providers and empty the heaps' caches; what each gives back goes to the log
import sys
from pathlib import Path
r = Path(sys.argv[1]); f = r / 'src/AppCtx.cs'; t = f.read_text(encoding='utf-8-sig'); a = 'if (deep) try { Native.SetProcessWorkingSetSize('
assert t.count(a) == 1; f.write_text(t.replace(a, 'if (deep) MemSwitch.Go();\n                    ' + a), encoding='utf-8-sig')
(r / 'src/zz_mem.cs').write_text('''using System; using System.Runtime.InteropServices;
namespace AdeeboMeter
{
    static class MemSwitch
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public uint Version, Flags; }
        [DllImport("UIAutomationCore.dll")] static extern int UiaDisconnectAllProviders();
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool HeapSetInformation(IntPtr heap, int kind, ref Info info, UIntPtr size);
        static string Mb() { return (Native.PrivateBytes() / 1048576.0).ToString("0.0"); }
        internal static void Go()
        {
            string s = "memswitch: collected " + Mb(); int hr = UiaDisconnectAllProviders(); s += ", providers let go (" + hr.ToString("x") + ") " + Mb();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); s += ", collected again " + Mb();
            var i = new Info { Version = 1 }; bool ok = HeapSetInformation(IntPtr.Zero, 3, ref i, (UIntPtr)8); Program.Log(s + ", heap caches emptied (" + ok + ") " + Mb());
        }
    }
}
''', encoding='utf-8')
