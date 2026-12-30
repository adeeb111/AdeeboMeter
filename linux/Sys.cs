// AdeeboMeter for Linux - the few calls .NET has no name for. 64-bit only (x64 and ARM64: the same layouts).
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AdeeboMeter
{
    static class Sys
    {
        [DllImport("libc", SetLastError = true)] static extern int open(byte[] path, int flags);
        [DllImport("libc", SetLastError = true)] static extern int fsync(int fd);
        [DllImport("libc", SetLastError = true)] static extern int close(int fd);
        [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, nuint req, uint[] arg);
        [DllImport("libc", SetLastError = true)] static extern int adjtimex(byte[] t);
        [DllImport("libc", SetLastError = true)] static extern int statvfs(byte[] path, byte[] buf);
        [DllImport("libc")] static extern uint geteuid();
        [DllImport("libc")] static extern int clock_gettime(int id, long[] t);
        // seconds since the device started, asleep or not: it never jumps, whatever the date does
        public static double BootSeconds() { var t = new long[2]; return clock_gettime(7, t) == 0 ? t[0] + t[1] / 1e9 : 0; }
        [DllImport("libc", SetLastError = true)] internal static extern int chmod(byte[] path, uint mode);
        [DllImport("libc", SetLastError = true)] internal static extern int chown(byte[] path, uint uid, uint gid);
        [DllImport("libc", SetLastError = true)] static extern int getsockopt(int fd, int level, int name, byte[] val, ref int len);
        internal static byte[] Z(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
        // "Debian GNU/Linux 13 (trixie)"
        public static string Name() { try { foreach (var l in System.IO.File.ReadLines(Cfg.Root + "/etc/os-release")) if (l.StartsWith("PRETTY_NAME=", StringComparison.Ordinal)) return l.Substring(12).Trim('"', '\'', ' '); } catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { } return Place.Name; }
        // the processor by its name, and its threads
        public static string Cpu(out int threads) { threads = Environment.ProcessorCount; try { foreach (var l in System.IO.File.ReadLines(Cfg.Root + "/proc/cpuinfo")) if (l.StartsWith("model name", StringComparison.Ordinal)) return l.Substring(l.IndexOf(':') + 1).Trim(); } catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { } return ""; }
        public static uint Uid { get { return geteuid(); } }
        // a file's name is only safe once its folder is written too
        public static void SyncDir(string dir) { int fd = open(Z(dir), 0x80000); if (fd < 0) return; fsync(fd); close(fd); }
        // the kernel's own answer: has a time server set this clock? (STA_UNSYNC). A Pi has no clock battery
        public static bool ClockSynced() { var b = new byte[256]; int r = adjtimex(b); if (r < 0) return false; int status = BitConverter.ToInt32(b, 40); return (status & 0x40) == 0; }
        // how far this clock runs off by itself, as the kernel has learned it from the time servers (parts in a million); NaN: nobody ever set it
        public static double Drift() { var b = new byte[256]; if (adjtimex(b) < 0 || (BitConverter.ToInt32(b, 40) & 0x40) != 0) return double.NaN; return BitConverter.ToInt64(b, 16) / 65536.0; }
        // a question to the firmware in words, as "vcgencmd" asks it; "" = no answer. Only what reads is ever asked
        public static string Words(string what)
        {
            int fd = open(Z("/dev/vcio_gencmd"), 0x80000); if (fd < 0) fd = open(Z("/dev/vcio"), 0x80000);   /* before June 2026 there was only this one */ if (fd < 0) return ""; try { var m = new uint[1031]; m[0] = 4124; m[2] = 0x00030080; m[3] = 4100; var w = Encoding.ASCII.GetBytes(what + "\0"); Buffer.BlockCopy(w, 0, m, 24, w.Length); if (ioctl(fd, 0xC0086400u, m) < 0 || m[1] != 0x80000000 || m[5] != 0) return ""; var b = new byte[4096]; Buffer.BlockCopy(m, 24, b, 0, b.Length); int end = Array.IndexOf(b, (byte)0); return Encoding.ASCII.GetString(b, 0, end < 0 ? b.Length : end); } finally { close(fd); }
        }
        // the two wires on a Pi's pins (/dev/i2c-1): write, then read back without letting anyone in between. null: nobody there, or Linux itself looks after that address
        [DllImport("libc", SetLastError = true, EntryPoint = "ioctl")] static extern int ioctlN(int fd, nuint req, nint arg);
        public static volatile bool I2cStuck;
        public static byte[] I2c(int addr, byte[] write, int read)
        {
            int fd = open(Z("/dev/i2c-1"), 0x80002); if (fd < 0) return null; nint mem = Marshal.AllocHGlobal(48 + write.Length + read + 8); try
            {
                if (ioctlN(fd, 0x0703, addr) < 0) return null; nint w = mem + 48, r = w + write.Length; int n = 0; Marshal.Copy(write, 0, w, write.Length); Action<int, int, nint> msg = (flags, len, at) => { nint m = mem + 16 + n * 16; Marshal.WriteInt16(m, (short)addr); Marshal.WriteInt16(m, 2, (short)flags); Marshal.WriteInt16(m, 4, (short)len); Marshal.WriteIntPtr(m, 8, at); n++; };
                if (write.Length > 0) msg(0, write.Length, w); if (read > 0) msg(1, read, r); if (n == 0) return null; Marshal.WriteIntPtr(mem, mem + 16); Marshal.WriteInt32(mem, 8, n); if (ioctlN(fd, 0x0707, mem) < 0) { if (Marshal.GetLastWin32Error() == 110) I2cStuck = true; return null; } var b = new byte[read]; Marshal.Copy(r, b, 0, read); return b;
            }
            finally { Marshal.FreeHGlobal(mem); close(fd); }
        }
        // the drive that holds a folder is read-only now (a worn SD card is turned read-only by Linux itself)
        public static bool ReadOnly(string dir) { var b = new byte[256]; if (statvfs(Z(dir), b) != 0) return false; return (BitConverter.ToUInt64(b, 72) & 1) != 0; }
        // a write was refused because the disk can only be read: newer kernels turn a failing card read-only without saying so in statvfs. Until a write works again
        public static volatile bool RefusedReadOnly; public static void Wrote(Exception e) { if (e == null) RefusedReadOnly = false; else if (e is IOException && (e.HResult == 30 || (e.HResult & 0xFFFF) == 30)) RefusedReadOnly = true; }
        // the firmware's power word through its mailbox: -1 = no answer. Since June 2026 Raspberry Pi OS keeps /dev/vcio for root and gives
        // the group video /dev/vcio_gencmd, which only passes commands in words on - the way "vcgencmd get_throttled" asks
        internal static uint[] ThrottledAsk() { var m = new uint[1031]; m[0] = 4124; m[2] = 0x00030080; m[3] = 4100; var w = System.Text.Encoding.ASCII.GetBytes("get_throttled\0"); Buffer.BlockCopy(w, 0, m, 24, w.Length); return m; }
        internal static long ThrottledSays(uint[] m)
        {
            if (m[1] != 0x80000000 || m[5] != 0) return -1; var b = new byte[64]; Buffer.BlockCopy(m, 24, b, 0, b.Length); string s = System.Text.Encoding.ASCII.GetString(b); int end = s.IndexOf('\0'); if (end >= 0) s = s.Substring(0, end); s = s.Trim(); uint v;
            return s.StartsWith("throttled=0x", StringComparison.Ordinal) && uint.TryParse(s.Substring(12), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : -1;
        }
        public static long Mailbox()
        {
            int words = open(Z("/dev/vcio_gencmd"), 0x80000); if (words >= 0) try { var q = ThrottledAsk(); if (ioctl(words, 0xC0086400u, q) >= 0) { long v = ThrottledSays(q); if (v >= 0) return v; } } finally { close(words); }
            int fd = open(Z("/dev/vcio"), 0x80000); if (fd < 0) return -1;
            try { var m = new uint[] { 32, 0, 0x00030046, 4, 0, 0, 0, 0 }; if (ioctl(fd, 0xC0086400u, m) < 0 || m[1] != 0x80000000) return -1; return m[5]; }
            finally { close(fd); }
        }
        // ---------- a file: what is it (never following a link), and is it still the same one
        [DllImport("libc", SetLastError = true)] internal static extern int statx(int dir, byte[] path, int flags, uint mask, byte[] buf);
        [DllImport("libc", SetLastError = true)] internal static extern int link(byte[] from, byte[] to);
        [DllImport("libc", SetLastError = true)] internal static extern int unlink(byte[] path);
        // kind: "" nothing there, "socket", "other"; id: the file itself, whatever it's called
        internal static string What(string path, out string id)
        {
            id = ""; var b = new byte[256]; if (statx(-100, Z(path), 0x100, 0x7ff, b) != 0) { int e = Marshal.GetLastWin32Error(); return e == 2 || e == 20 ? "" : "other"; }
            id = BitConverter.ToUInt32(b, 136) + ":" + BitConverter.ToUInt32(b, 140) + ":" + BitConverter.ToUInt64(b, 32); return (BitConverter.ToUInt16(b, 28) & 0xF000) == 0xC000 ? "socket" : "other";
        }
        // when a file last changed on this drive: a copy that keeps the old date of its file (rsync -a) still counts as new. Unix seconds, NaN: not known
        internal static double Changed(string path) { var b = new byte[256]; return statx(-100, Z(path), 0x100, 0x7ff, b) != 0 ? double.NaN : BitConverter.ToInt64(b, 96); }
        // this start of the system, and whether it has a clock battery: a PC has one, so its time is right without a time server too. A Pi's clock chip, where there is one, mostly has none
        public static string BootId() { return Read("/proc/sys/kernel/random/boot_id").Trim(); }
        public static bool HasBattery() { return Read("/sys/class/rtc/rtc0/hctosys").Trim() == "1" && !Read("/proc/device-tree/model").Contains("Raspberry Pi") && DateTime.UtcNow > new DateTime(2026, 12, 1); }
        public static bool HeldByAnother(IOException e) { return (e.HResult & 0xffff) == 11 || e.HResult == 11; }   /* EWOULDBLOCK: someone else holds this file */
        // who is on the other end of a local socket: user, group and every other group
        public static bool Peer(int fd, out int pid, out uint uid, out uint gid, out uint[] groups)
        {
            pid = 0; uid = gid = uint.MaxValue; groups = new uint[0]; var b = new byte[12]; int n = 12; if (getsockopt(fd, 1, 17, b, ref n) != 0 || n < 12) return false;
            pid = BitConverter.ToInt32(b, 0); uid = BitConverter.ToUInt32(b, 4); gid = BitConverter.ToUInt32(b, 8);
            var g = new byte[4096]; n = g.Length; if (getsockopt(fd, 1, 59, g, ref n) == 0) { groups = new uint[n / 4]; for (int i = 0; i < groups.Length; i++) groups[i] = BitConverter.ToUInt32(g, i * 4); }
            return true;
        }
        // a group's number by its name; -1 = there is none
        public static long GroupId(string name)
        {
            try { foreach (var l in File.ReadLines("/etc/group")) { var f = l.Split(':'); uint id; if (f.Length >= 3 && f[0] == name && uint.TryParse(f[2], out id)) return id; } } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return -1;
        }
        // a small file from /proc or /sys; "" when it isn't there or can't be read
        public static string Read(string path) { try { return File.ReadAllText(Cfg.Root + path); } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; } }
        public static long Num(string path) { long v; return long.TryParse(Read(path).Trim(), out v) ? v : long.MinValue; }
        public static string[] Dirs(string path) { try { return Directory.Exists(Cfg.Root + path) ? Directory.GetFileSystemEntries(Cfg.Root + path) : new string[0]; } catch (IOException) { return new string[0]; } catch (UnauthorizedAccessException) { return new string[0]; } }
    }
}
