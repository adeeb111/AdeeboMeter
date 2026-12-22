// What a running .NET Framework program's private bytes are made of, read from outside (memory map + ClrMD). Prints sizes and
// type names only, never any content of the program's memory.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Runtime;
static class P
{
    [StructLayout(LayoutKind.Sequential)] struct MBI { public ulong Base, AllocBase; public uint AllocProt, a1; public ulong Size; public uint State, Protect, Type, a2; }
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool b, int pid);
    [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr a, out MBI m, IntPtr n);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr got);
    static string MB(double b) { return (b / 1048576).ToString("0.00"); }
    static void Main(string[] a)
    {
        int pid = int.Parse(a[0]); bool deep = a.Length > 1 && a[1] == "deep";
        var h = OpenProcess(0x410, false, pid); var regs = new List<MBI>(); ulong at = 0; MBI m;
        while (VirtualQueryEx(h, (IntPtr)(long)at, out m, (IntPtr)Marshal.SizeOf<MBI>()) != IntPtr.Zero) { if (m.State == 0x1000) regs.Add(m); ulong n = m.Base + m.Size; if (n <= at || n >= 0x7fffffffffff) break; at = n; }
        using (var pr = Process.GetProcessById(pid)) Console.WriteLine("private bytes " + MB(pr.PrivateMemorySize64) + " MB");
        using var dt = DataTarget.AttachToProcess(pid, true); using var rt = dt.ClrVersions[0].CreateRuntime(); var heap = rt.Heap;
        var gc = new HashSet<ulong>(); var clr = new List<(ulong s, ulong e, string k)>();
        foreach (var s in heap.Segments) { clr.Add((s.CommittedMemory.Start & ~0xffffUL, s.CommittedMemory.End, "GC heap")); }
        foreach (var x in rt.EnumerateClrNativeHeaps()) if (x.MemoryRange.Length > 0) clr.Add((x.MemoryRange.Start & ~0xfffUL, x.MemoryRange.End, "CLR " + x.Kind));
        foreach (var t in rt.Threads) if (t.StackBase != 0) clr.Add((Math.Min(t.StackLimit, t.StackBase), Math.Max(t.StackLimit, t.StackBase), "stack"));
        var sum = new Dictionary<string, double>(); var other = new Dictionary<ulong, (double sz, uint prot)>(); var b8 = new byte[24]; var kinds = new Dictionary<ulong, string>();
        foreach (var r in regs)
        {
            string k;
            if (r.Type == 0x1000000) { if ((r.Protect & 0xcc) == 0) continue; k = "image pages that can be written"; }
            else if (r.Type == 0x40000) { k = "(mapped, not in private bytes)"; }
            else
            {
                k = clr.Where(z => z.s < r.Base + r.Size && z.e > r.Base).Select(z => z.k).FirstOrDefault();
                if (k == null && !kinds.TryGetValue(r.AllocBase, out k))
                {
                    IntPtr got; k = ReadProcessMemory(h, (IntPtr)(long)r.AllocBase, b8, (IntPtr)24, out got) && (long)got == 24 ? BitConverter.ToUInt32(b8, 16) == 0xffeeffee ? "native heap" : BitConverter.ToUInt32(b8, 16) == 0xddeeddee ? "native segment heap" : null : null;
                    if (k == null) k = (r.Protect & 0xf0) != 0 ? "other, runnable" : r.Size >= 0 ? "other" : ""; kinds[r.AllocBase] = k;
                }
                if (k == "other" || k == "other, runnable") { (double sz, uint p) o; other.TryGetValue(r.AllocBase, out o); other[r.AllocBase] = (o.sz + r.Size, r.Protect); }
            }
            double d; sum.TryGetValue(k, out d); sum[k] = d + r.Size;
        }
        Console.WriteLine("-- memory map, MB"); foreach (var s in sum.OrderByDescending(z => z.Value)) Console.WriteLine($"{MB(s.Value),9}  {s.Key}");
        Console.WriteLine("-- other blocks"); foreach (var o in other.OrderByDescending(z => z.Value.sz).Take(16)) Console.WriteLine($"{MB(o.Value.sz),9}  prot {o.Value.prot:x}"); Console.WriteLine($"  {other.Count} blocks, below 1 MB each: {MB(other.Values.Where(z => z.sz < 1048576).Sum(z => z.sz))}");
        Console.WriteLine("-- CLR native heaps by kind (range length)"); foreach (var g in rt.EnumerateClrNativeHeaps().GroupBy(z => z.Kind)) Console.WriteLine($"{MB(g.Sum(z => (double)z.MemoryRange.Length)),9}  {g.Key} x{g.Count()}");
        Console.WriteLine("-- GC segments (committed, reserved)"); foreach (var s in heap.Segments) Console.WriteLine($"{MB(s.CommittedMemory.Length),9} {MB(s.ReservedMemory.Length),9}  {s.Kind} objects {MB(s.ObjectRange.Length)}");
        var by = new Dictionary<string, (long n, double sz)>(); var big = new List<ClrObject>(); double free = 0, live = 0;
        foreach (var o in heap.EnumerateObjects()) { if (!o.IsValid) continue; if (o.IsFree) { free += o.Size; continue; } live += o.Size; string t = o.Type.Name ?? "?"; (long n, double sz) v; by.TryGetValue(t, out v); by[t] = (v.n + 1, v.sz + o.Size); if (o.Size >= 85000) big.Add(o); }
        Console.WriteLine($"-- .NET objects {MB(live)} MB, free space in between {MB(free)} MB"); foreach (var t in by.OrderByDescending(z => z.Value.sz).Take(deep ? 45 : 15)) Console.WriteLine($"{MB(t.Value.sz),9}  x{t.Value.n,-7} {t.Key}");
        Console.WriteLine($"-- objects of 85 KB and more: {big.Count}, {MB(big.Sum(z => (double)z.Size))} MB"); foreach (var o in big.OrderByDescending(z => z.Size).Take(25)) Console.WriteLine($"{MB(o.Size),9}  {o.Type}");
        if (!deep) return;
        var dom = rt.AppDomains.FirstOrDefault(z => z.Id != 0 && z.Modules.Any(x => (x.Name ?? "").Contains("AdeeboMeter"))) ?? rt.AppDomains[0];
        Func<ulong, HashSet<ulong>, double> reach = (root, seen) =>
        {
            double s = 0; var st = new Stack<ulong>(); st.Push(root);
            while (st.Count > 0) { ulong x = st.Pop(); if (x == 0 || !seen.Add(x)) continue; var o = heap.GetObject(x); if (!o.IsValid) continue; string tn = o.Type.Name ?? ""; if (tn == "System.RuntimeType" || tn.StartsWith("System.Reflection.") || tn == "System.AppDomain") continue; s += o.Size; foreach (var c in o.EnumerateReferenceAddresses(false, true)) st.Push(c); }
            return s;
        };
        // what each static field reaches (they overlap); the open window is not walked through, it is taken apart below
        var forms = new HashSet<ulong>(heap.EnumerateObjects().Where(o => o.IsValid && (o.Type.Name == "AdeeboMeter.FullView" || o.Type.Name == "AdeeboMeter.AppCtx" || o.Type.Name == "AdeeboMeter.Monitor")).Select(o => o.Address));
        Console.WriteLine("-- windows and samplers alive: " + string.Join(", ", forms.Select(f => heap.GetObject(f).Type.Name + (heap.GetObject(f).Type.GetFieldByName("disposed") != null ? "" : ""))));
        foreach (var w in heap.EnumerateObjects().Where(o => o.IsValid && o.Type.Name == "AdeeboMeter.FullView").ToList())
        {
            Console.WriteLine("-- what holds window " + w.Address.ToString("x"));
            using var stop = new System.Threading.CancellationTokenSource(20000);
            try { foreach (var (root, path) in new GCRoot(heap, new[] { w.Address }).EnumerateRootPaths(stop.Token).Take(6)) { var l = new List<string>(); for (var p = path; p != null && l.Count < 14; p = p.Next) l.Add(heap.GetObject(p.Object).Type?.Name ?? "?"); Console.WriteLine("   " + root.RootKind + ": " + string.Join(" > ", l)); } }
            catch (OperationCanceledException) { Console.WriteLine("   (stopped looking)"); }
        }
        var roots = new List<(double sz, string n)>();
        foreach (var mod in rt.EnumerateModules().Where(z => (z.Name ?? "").Contains("AdeeboMeter")))
            foreach (var (mt, tok) in mod.EnumerateTypeDefToMethodTableMap())
            {
                var t = rt.GetTypeByMethodTable(mt); if (t == null) continue;
                foreach (var f in t.StaticFields) { if (!f.IsObjectReference || !f.IsInitialized(dom)) continue; try { var o = f.ReadObject(dom); if (o.IsNull || forms.Contains(o.Address)) continue; double s = reach(o.Address, new HashSet<ulong>(forms)); if (s > 60000) roots.Add((s, t.Name + "." + f.Name)); } catch (Exception e) { Console.WriteLine("  unread " + t.Name + "." + f.Name + ": " + e.GetType().Name); } }
            }
        Console.WriteLine("-- reached from each static field, MB"); foreach (var r in roots.OrderByDescending(z => z.sz).Take(60)) Console.WriteLine($"{MB(r.sz),9}  {r.n}");
        foreach (var f in forms)
        {
            var o = heap.GetObject(f); var l = new List<(double, string)>();
            foreach (var x in o.Type.Fields) if (x.IsObjectReference) { var c = x.ReadObject(o.Address, false); if (!c.IsNull && !forms.Contains(c.Address)) l.Add((reach(c.Address, new HashSet<ulong>(forms)), x.Name + " (" + c.Type?.Name + ")")); }
            Console.WriteLine("-- fields of " + o.Type.Name + ", MB reached"); foreach (var r in l.OrderByDescending(z => z.Item1).Take(o.Type.Name.EndsWith("FullView") ? 45 : 20)) Console.WriteLine($"{MB(r.Item1),9}  {r.Item2}");
        }
    }
}
