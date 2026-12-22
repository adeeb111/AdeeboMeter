// Which of the program's own readers leaves memory behind: each run twice on its own thread, private bytes after a full collection.
// Compiled together with src by qualify-memory.yml (/main:AdeeboMeter.MemProbe); prints ids and MB only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
namespace AdeeboMeter
{
    static class MemProbe
    {
        [DllImport("kernel32.dll")] static extern uint GetProcessHeaps(uint n, IntPtr[] h);
        [DllImport("kernel32.dll")] static extern UIntPtr HeapCompact(IntPtr h, uint f);
        static double Mb() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Thread.Sleep(150); return Native.PrivateBytes() / 1048576.0; }
        static void Compact() { var h = new IntPtr[256]; uint n = GetProcessHeaps(256, h); for (int i = 0; i < n && i < 256; i++) HeapCompact(h[i], 0); }
        static void One(string id, Action a)
        {
            var v = new List<double> { Mb() };
            for (int i = 0; i < 3; i++) { var t = new Thread(() => { try { a(); } catch (Exception e) { Console.WriteLine("   " + id + ": " + e.GetType().Name); } }, 1 << 20) { IsBackground = true }; t.Start(); if (!t.Join(60000)) { Console.WriteLine("   " + id + ": over 60 s"); return; } v.Add(Mb()); }
            Compact(); double c = Mb();
            Console.WriteLine(id.PadRight(26) + string.Join(" ", Enumerable.Range(1, 3).Select(i => (v[i] - v[i - 1]).ToString("+0.00;-0.00").PadLeft(8))) + "   now " + v[3].ToString("0.0") + "   heaps compacted " + c.ToString("0.0"));
        }
        [STAThread]
        static int Main()
        {
            Cfg.Mode = "pro"; Draw.Init(1f); var m = new Monitor(); m.RefreshInterfaces(); Console.WriteLine("start " + Mb().ToString("0.0"));
            One("nothing", () => { });
            One("Fam (installed fonts)", () => Draw.Fam("Nirmala UI", "Vrinda"));
            foreach (var c in Security.All.Where(z => z.Group == "pc")) { var k = c; One("sec " + k.Id, () => Security.RunOne(k, m, null)); }
            One("sec picture", () => FullView.SecVisual(id => null));
            One("apps", () => Storage.InstalledApps());
            foreach (var j in SoftRun.Jobs.Where(z => !z.Id.StartsWith(SoftRun.SecPrefix, StringComparison.Ordinal))) { var k = j; One("soft " + k.Id, () => k.Do(m, new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(40) })); }
            Console.Out.Flush(); Environment.Exit(0); return 0;
        }
    }
}
