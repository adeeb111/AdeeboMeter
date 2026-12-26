// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AdeeboMeter
{
    // 2 Dec (widget-only CPU on the real PC): every program's name, memory, processor time and disk bytes in ONE call to Windows -
    // the same list Task Manager reads, no program opened. Process.GetProcesses() read that list too (and turned every thread of
    // every program into an object), then each TotalProcessorTime opened the program again - about 300 opens every 15 s with only
    // the widget, every 4 s with the window open - and each protected program threw an exception that listed every process
    // once more first. null when Windows won't give the list (Mono, Wine): the callers fall back to Process.
    static class ProcSnap
    {
        internal sealed class P { public int Pid, Parent; public string Name = ""; public long WorkingSet, Own, Private, Born; public long Mem { get { return Own > 0 ? Own : WorkingSet; } } /* 21 Dec (Ines): Own = the memory only this program holds (Task Manager's figure). The working set counts shared pages once per copy: all programs added up to 23 GB on a 16 GB PC */ public int Handles; public TimeSpan Cpu; public long ReadBytes, WriteBytes; }   /* 21 Dec: Parent and Born (start time, 100 ns) for Agents - one list, no second enumeration */
        // SYSTEM_PROCESS_INFORMATION (winternl.h; the same fields .NET's own reader uses), without the threads that follow each entry
        [StructLayout(LayoutKind.Sequential)]
        struct Spi
        {
            public uint NextEntryOffset, NumberOfThreads; public long WorkingSetPrivateSize; public uint HardFaultCount, NumberOfThreadsHighWatermark; public ulong CycleTime;
            public long CreateTime, UserTime, KernelTime; public ushort NameLength, MaximumNameLength; public IntPtr NamePtr; public int BasePriority;
            public IntPtr UniqueProcessId, InheritedFromUniqueProcessId; public uint HandleCount, SessionId; public UIntPtr UniqueProcessKey, PeakVirtualSize, VirtualSize;
            public uint PageFaultCount; public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivatePageCount;
            public long ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int need);
        const int SystemProcessInformation = 5; const int InfoLengthMismatch = unchecked((int)0xC0000004);
        static readonly int Size = Marshal.SizeOf(typeof(Spi));
        static int bufSize = 256 * 1024; static volatile bool off; static readonly object k = new object();
        public static int Taken;   /* how many lists were read (the self-test checks the pace) */

        // 26 Dec: the list some other part read in the last few seconds, or a new one - for those who only want names and memory
        static List<P> last; static long lastAt;
        public static List<P> Recent(int sec) { lock (k) if (last != null && Clock.Mono.Ticks - lastAt < sec * TimeSpan.TicksPerSecond) return new List<P>(last); return Take(); }
        public static List<P> Take()
        {
            if (off) return null;
            lock (k)
            {
                for (int tries = 0; tries < 5; tries++)
                {
                    // memory hunt 13 Dec: one buffer kept for every list (guarded by k), made again only when it has to grow - not
                    // a fresh 256 KB+ allocation each time
                    if (buf == IntPtr.Zero || bufHave < bufSize)
                    {
                        if (buf != IntPtr.Zero) { Marshal.FreeHGlobal(buf); buf = IntPtr.Zero; bufHave = 0; }
                        buf = Marshal.AllocHGlobal(bufSize); bufHave = bufSize;
                    }
                    int need, st;
                    try { st = NtQuerySystemInformation(SystemProcessInformation, buf, bufHave, out need); }
                    catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) { off = true; Marshal.FreeHGlobal(buf); buf = IntPtr.Zero; bufHave = 0; return null; } throw; }
                    if (st == InfoLengthMismatch) { bufSize = Math.Min(64 << 20, Math.Max(bufHave * 2, need + 64 * 1024)); continue; }   /* programs started meanwhile: a bigger buffer, again */
                    if (st != 0) return null;
                    Taken++;
                    var got = Parse(buf, bufHave);
                    // 19 Dec (H3-10): a spike's big buffer goes back once the list is small again - never kept for the app's life
                    if (bufHave > (1 << 20) && need > 0 && need < bufHave / 4) { Marshal.FreeHGlobal(buf); buf = IntPtr.Zero; bufHave = 0; bufSize = Math.Max(256 * 1024, need * 2); }
                    last = got; lastAt = Clock.Mono.Ticks; return got;
                }
            }
            return null;
        }
        static IntPtr buf; static int bufHave;   /* memory hunt 13 Dec: the kept buffer and its size (guarded by k) */
        // memory hunt 13 Dec: pid -> (start time, name) from the last list: a program still running keeps its one name string,
        // not a new one (two, with ShortName) every list; two maps swapped each time, so a closed program's pid is forgotten
        static Dictionary<int, KeyValuePair<long, string>> names = new Dictionary<int, KeyValuePair<long, string>>(), namesNext = new Dictionary<int, KeyValuePair<long, string>>();
        static List<P> Parse(IntPtr buf, int len)
        {
            var l = new List<P>(400); long off0 = 0;
            namesNext.Clear();
            while (off0 + Size <= len)
            {
                var at = new IntPtr(buf.ToInt64() + off0);
                var s = (Spi)Marshal.PtrToStructure(at, typeof(Spi));
                int pid = (int)s.UniqueProcessId.ToInt64();
                KeyValuePair<long, string> nk; string nm;
                if (names.TryGetValue(pid, out nk) && nk.Key == s.CreateTime) nm = nk.Value;
                else
                {
                    string raw = s.NamePtr != IntPtr.Zero && s.NameLength > 0 ? Marshal.PtrToStringUni(s.NamePtr, s.NameLength / 2) : pid == 0 ? "Idle" : "";
                    nm = ShortName(raw);
                }
                namesNext[pid] = new KeyValuePair<long, string>(s.CreateTime, nm);
                l.Add(new P { Pid = pid, Parent = (int)s.InheritedFromUniqueProcessId.ToInt64(), Born = s.CreateTime, Name = nm, WorkingSet = (long)s.WorkingSetSize.ToUInt64(), Own = s.WorkingSetPrivateSize, Private = (long)s.PrivatePageCount.ToUInt64(), Handles = (int)s.HandleCount,
                              Cpu = new TimeSpan(s.UserTime + s.KernelTime), ReadBytes = s.ReadTransferCount, WriteBytes = s.WriteTransferCount });
                if (s.NextEntryOffset == 0) break;
                off0 += s.NextEntryOffset;
            }
            var sw = names; names = namesNext; namesNext = sw;
            return l;
        }
        // the name as Process.ProcessName gives it: no folder, no ".exe"
        internal static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int slash = name.LastIndexOf('\\'); if (slash >= 0) name = name.Substring(slash + 1);
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
        }
    }
}
