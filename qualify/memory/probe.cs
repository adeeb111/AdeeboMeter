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
        // the drive walk on a made-up tree 420 folders deep (it goes 400 deep at most), on a stack of this many KB
        static int Deep(int kb)
        {
            string top = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-deep"); System.IO.Directory.CreateDirectory(top); int cut = top.Count(c => c == '\\'), deepest = 0;
            Storage.LinkRootsFor = new string[0]; Storage.DataRootsFor = new string[0];
            Storage.ListFor = (path, folders) => { int d = path.TrimEnd('\\').Count(c => c == '\\') - cut; if (d > deepest) deepest = d; return folders ? d < 420 ? new[] { new Storage.Entry { Name = "f" + d, Attr = System.IO.FileAttributes.Directory } } : new Storage.Entry[0] : new[] { new Storage.Entry { Name = "a.txt", Length = 10, WriteUtc = DateTime.UtcNow.Ticks } }; };
            Storage.Scan s = null; var t = new Thread(() => { s = Storage.Run(top, new Storage.Progress(), new string[0], TimeSpan.FromSeconds(60)); }, kb << 10); t.Start(); t.Join();
            Console.WriteLine("stack " + kb + " KB: walked, deepest folder listed " + deepest + ", files seen " + (s == null ? -1 : s.Files)); return 0;
        }
        [StructLayout(LayoutKind.Sequential)] struct HEnt { public IntPtr Data; public uint Cb; public byte Over, Region; public ushort Flags; public IntPtr a, b, c; }
        [DllImport("kernel32.dll")] static extern bool HeapWalk(IntPtr h, ref HEnt e);
        [DllImport("kernel32.dll")] static extern bool HeapLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool HeapUnlock(IntPtr h);
        // native heap blocks in use by size, and what is free inside the heaps
        static Dictionary<uint, long> Blocks(out double busy, out double free)
        {
            var d = new Dictionary<uint, long>(); double b = 0, f = 0; var hs = new IntPtr[256]; uint n = GetProcessHeaps(256, hs); var sizes = new uint[400000]; int k = 0;
            for (int i = 0; i < n && i < 256; i++) { var e = new HEnt(); if (!HeapLock(hs[i])) continue; while (HeapWalk(hs[i], ref e)) { if ((e.Flags & 4) != 0) { b += e.Cb; if (k < sizes.Length) sizes[k++] = e.Cb; } else if ((e.Flags & 3) == 0) f += e.Cb; } HeapUnlock(hs[i]); }
            for (int i = 0; i < k; i++) { long c; d.TryGetValue(sizes[i], out c); d[sizes[i]] = c + 1; }
            busy = b / 1048576; free = f / 1048576; return d;
        }
        static void Pump(double secs) { var end = DateTime.UtcNow.AddSeconds(secs); while (DateTime.UtcNow < end) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(15); } }
        // does a full collection wait for the processor test's low-priority workers when the PC is busy? the gaps a normal thread sees
        static long Spin(int n) { uint x = 2463534242; for (int i = 0; i < n; i++) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; } return x == 0 ? n + 1 : n; }
        static int Busy()
        {
            string me = System.Reflection.Assembly.GetExecutingAssembly().Location; int cores = Environment.ProcessorCount; Console.WriteLine("cores " + cores);
            foreach (int others in new[] { 0, cores })
                foreach (string kind in new[] { "none", "the app's test", "copy, below normal", "copy, normal" })
                    for (int turn = 0; turn < 2; turn++)
                    {
                        var ps = new List<System.Diagnostics.Process>(); for (int i = 0; i < others; i++) ps.Add(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(me, "burn") { UseShellExecute = false }));
                        Thread.Sleep(500); bool stop = false; double gap = 0, gcMax = 0; int gcs = 0;
                        var tick = new Thread(() => { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!stop) { sw.Restart(); Thread.Sleep(15); gap = Math.Max(gap, sw.Elapsed.TotalMilliseconds); } }); tick.Start();
                        var gc = new Thread(() => { while (!stop) { var sw = System.Diagnostics.Stopwatch.StartNew(); GC.Collect(); gcMax = Math.Max(gcMax, sw.Elapsed.TotalMilliseconds); gcs++; Thread.Sleep(150); } }); gc.Start();
                        if (kind == "none") Thread.Sleep(5000); else if (kind == "the app's test") HwTests.Cpu(null);
                        else { var ts = new List<Thread>(); long sum = 0; for (int i = 0; i < cores; i++) { var t = new Thread(() => { long c = 0; while (!stop) c += Spin(100000); Interlocked.Add(ref sum, c); }) { Priority = kind == "copy, normal" ? ThreadPriority.Normal : ThreadPriority.BelowNormal }; ts.Add(t); t.Start(); } Thread.Sleep(5000); stop = true; foreach (var t in ts) t.Join(); }
                        stop = true; tick.Join(); gc.Join(); foreach (var p in ps) { try { p.Kill(); } catch (InvalidOperationException) { } p.Dispose(); }
                        Console.WriteLine("busy: other programs " + others + ", workers " + kind.PadRight(20) + " longest gap " + gap.ToString("0") + " ms, longest collection " + gcMax.ToString("0") + " ms of " + gcs);
                    }
            return 0;
        }
        static int Pages(bool uia)
        {
            // a screen reader's view of the window, asked all the time from another program, as the outside examiners do
            if (uia) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("python", "..\\qualify\\memory\\walk.py " + System.Diagnostics.Process.GetCurrentProcess().Id) { UseShellExecute = false });
            Cfg.Mode = "pro"; Cfg.SetupDone = true; Cfg.DriveWeekly = false; Draw.Init(1f); var m = new Monitor(); m.RefreshInterfaces(); m.Start(); Pump(3); double busy, free;
            using (var icon = Theme.MakeIcon(32))
                for (int round = 1; round <= 3; round++)
                {
                    double was = Mb(); Console.WriteLine("---- window " + round + ", before it opens " + was.ToString("0.0")); var before = Blocks(out busy, out free);
                    var fv = new FullView(icon, m); var weak = new WeakReference(fv); fv.WindowState = System.Windows.Forms.FormWindowState.Normal; fv.Bounds = new System.Drawing.Rectangle(0, 0, 1900, 1000); fv.Show(); Pump(4);
                    foreach (var pg in new[] { "overview", "toolbox", "flows", "shell" }.Concat(FullView.PageNames().Select(z => z.Key).Where(z => z != "storage" && z != "overview" && z != "toolbox" && z != "flows" && z != "shell")))
                    {
                        try { fv.TestShow(pg); } catch (Exception e) { Console.WriteLine("  " + pg + ": " + e.GetType().Name + " " + e.Message); }
                        Pump(uia ? 5 : 1.5); double now = Mb(); var b = Blocks(out busy, out free);
                        Console.WriteLine(("w" + round + " " + pg).PadRight(16) + now.ToString("0.0").PadLeft(7) + (now - was).ToString("+0.0;-0.0").PadLeft(7) + "   .NET " + (GC.GetTotalMemory(false) / 1048576.0).ToString("0.0") + "   native in use " + busy.ToString("0.0") + ", free inside " + free.ToString("0.0"));
                        if (now - was > 2) foreach (var q in b.Select(z => { long c; before.TryGetValue(z.Key, out c); return new { z.Key, n = z.Value - c }; }).OrderByDescending(z => z.n * (double)z.Key).Take(7)) Console.WriteLine("        " + (q.n * (double)q.Key / 1048576).ToString("0.00") + " MB: " + q.n + " x " + q.Key);
                        was = now; before = b;
                    }
                    fv.Close(); fv.Dispose(); fv = null; Pump(2); double c1 = Mb(); Blocks(out busy, out free); Compact(); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Console.WriteLine("closed (window still held: " + weak.IsAlive + ") " + c1.ToString("0.0") + ", native in use " + busy.ToString("0.0") + ", free inside " + free.ToString("0.0") + ", heaps compacted " + Mb().ToString("0.0"));
                }
            Console.Out.Flush(); Environment.Exit(0); return 0;
        }
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "stack") return Deep(int.Parse(args[1]));
            if (args.Length == 1 && args[0] == "burn") { var end = DateTime.UtcNow.AddSeconds(30); while (DateTime.UtcNow < end) Spin(100000); return 0; }
            if (args.Length == 1 && args[0] == "busy") return Busy();
            if (args.Length == 1 && (args[0] == "pages" || args[0] == "uia")) return Pages(args[0] == "uia");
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
