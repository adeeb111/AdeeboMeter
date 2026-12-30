// AdeeboMeter - how busy the Windows drive is, asked from the drive itself. For PCs where Windows' performance counters are off or damaged
// (company policies do that). No admin rights: the drive is opened without any access to what is on it, only its own count is read.
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AdeeboMeter
{
    sealed class DiskIo : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr templ);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inb, int inLen, byte[] outb, int outLen, out int got, IntPtr ov);
        const uint DiskPerformance = 0x70020; internal const int Size = 88;   /* IOCTL_DISK_PERFORMANCE, DISK_PERFORMANCE */
        SafeFileHandle h; byte[] last; int misses;
        public double Busy = double.NaN, ReadMBs = double.NaN, WriteMBs = double.NaN, Ms = double.NaN;

        // two answers make a number: the first call only gives the start
        public void Read()
        {
            Busy = ReadMBs = WriteMBs = Ms = double.NaN; if (misses > 5 && misses++ % 60 != 0) return;   /* a drive that never answers is asked once a minute */
            try
            {
                if (h == null || h.IsInvalid) { string root = (System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\'); h = CreateFileW("\\\\.\\" + root, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); }
                var b = new byte[Size + 8]; int got; if (h.IsInvalid || !DeviceIoControl(h, DiskPerformance, IntPtr.Zero, 0, b, b.Length, out got, IntPtr.Zero) || got < 64) { misses++; Close(); return; }
                misses = 0; if (last != null) Between(last, b, this); last = b;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; misses++; Close(); }
        }
        // bytes read and written, then reading, writing, idle time (all in 100 ns), the two counts, and at 56 when it was asked
        internal static void Between(byte[] a, byte[] b, DiskIo into)
        {
            Func<int, double> d = at => BitConverter.ToInt64(b, at) - BitConverter.ToInt64(a, at); double span = d(56), idle = d(32), ops = (double)BitConverter.ToUInt32(b, 40) - BitConverter.ToUInt32(a, 40) + BitConverter.ToUInt32(b, 44) - BitConverter.ToUInt32(a, 44);
            if (span < 1e6 || span > 6e8 || d(0) < 0 || d(8) < 0 || idle < 0 || ops < 0) return;   /* asked twice at once, a long sleep between them, or it began counting anew */
            into.Busy = Math.Max(0, Math.Min(100, 100 - 100 * idle / span)); into.ReadMBs = d(0) / 1048576 / (span / 1e7); into.WriteMBs = d(8) / 1048576 / (span / 1e7); into.Ms = ops < 1 ? 0 : Math.Max(0, (d(16) + d(24)) / 1e4 / ops);
        }
        void Close() { last = null; if (h != null) { h.Dispose(); h = null; } }
        public void Dispose() { Close(); }
    }
}
