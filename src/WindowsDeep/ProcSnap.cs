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
        internal sealed class P { public int Pid; public string Name = ""; public long WorkingSet, Private; public int Handles; public TimeSpan Cpu; public long ReadBytes, WriteBytes; }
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

        public static List<P> Take()
        {
            if (off) return null;
            lock (k)
                for (int tries = 0; tries < 5; tries++)
                {
                    IntPtr buf = Marshal.AllocHGlobal(bufSize);
                    try
                    {
                        int need, st;
                        try { st = NtQuerySystemInformation(SystemProcessInformation, buf, bufSize, out need); }
                        catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) { off = true; return null; } throw; }
                        if (st == InfoLengthMismatch) { bufSize = Math.Min(64 << 20, Math.Max(bufSize * 2, need + 64 * 1024)); continue; }   /* programs started meanwhile: a bigger buffer, again */
                        if (st != 0) return null;
                        Taken++;
                        return Parse(buf, bufSize);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            return null;
        }
        static List<P> Parse(IntPtr buf, int len)
        {
            var l = new List<P>(400); long off0 = 0;
            while (off0 + Size <= len)
            {
                var at = new IntPtr(buf.ToInt64() + off0);
                var s = (Spi)Marshal.PtrToStructure(at, typeof(Spi));
                int pid = (int)s.UniqueProcessId.ToInt64();
                string raw = s.NamePtr != IntPtr.Zero && s.NameLength > 0 ? Marshal.PtrToStringUni(s.NamePtr, s.NameLength / 2) : pid == 0 ? "Idle" : "";
                l.Add(new P { Pid = pid, Name = ShortName(raw), WorkingSet = (long)s.WorkingSetSize.ToUInt64(), Private = (long)s.PrivatePageCount.ToUInt64(), Handles = (int)s.HandleCount,
                              Cpu = new TimeSpan(s.UserTime + s.KernelTime), ReadBytes = s.ReadTransferCount, WriteBytes = s.WriteTransferCount });
                if (s.NextEntryOffset == 0) break;
                off0 += s.NextEntryOffset;
            }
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
