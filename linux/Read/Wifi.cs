// AdeeboMeter for Linux - the Wi-Fi name and signal, asked from the kernel (nl80211), else /proc/net/wireless. A scan is only asked for by the tool wifi_nearby.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AdeeboMeter
{
    static class Wifi
    {
        public sealed class Now { public string Ssid = "", Bssid = ""; public int Pct = -1, Dbm, Mhz; public double Mbps = double.NaN, TxMbps = double.NaN; public int Width, Gen; }   /* Width: of the channel, in MHz; Gen: Wi-Fi 4 to 7, 0 = nobody said */
        [DllImport("libc", SetLastError = true)] static extern int socket(int f, int t, int p);
        [DllImport("libc", SetLastError = true)] static extern int bind(int fd, byte[] a, int n);
        [DllImport("libc", SetLastError = true)] static extern nint send(int fd, byte[] b, nint n, int flags);
        [DllImport("libc", SetLastError = true)] static extern nint recv(int fd, byte[] b, nint n, int flags);
        [DllImport("libc", SetLastError = true)] static extern int setsockopt(int fd, int l, int o, long[] v, int n);
        [DllImport("libc")] static extern int close(int fd);
        const int Genl = 16, CtrlId = 0x10, GetFamily = 3, GetInterface = 5, GetStation = 17, GetScan = 32, ABss = 47, BInfo = 6, BStatus = 9, BBeacon = 11, AIfindex = 3, AMac = 6, AStaInfo = 21, AFreq = 38, ASsid = 52, SSignal = 7, SAvg = 13, SRx = 14, STx = 8, RBit = 1, RBit32 = 5, AWidth = 159;
        static int family;

        // Windows' own scale, so a percent means the same on both: -100 dBm is 0, -50 is 100
        internal static int Pct(int dbm) { return Math.Max(0, Math.Min(100, 2 * (dbm + 100))); }
        // null = not on Wi-Fi, or nobody says
        public static Now Look(string iface)
        {
            var r = Kernel(iface); if (r != null && r.Pct >= 0) return r; int dbm;
            if (Old(Sys.Read("/proc/net/wireless"), iface, out dbm)) { if (r == null) r = new Now(); r.Dbm = dbm; r.Pct = Pct(dbm); } return r;
        }
        internal static bool Old(string text, string iface, out int dbm)
        {
            dbm = 0; foreach (var l in text.Split('\n')) { int i = l.IndexOf(':'); if (i < 0 || l.Substring(0, i).Trim() != iface) continue; var c = l.Substring(i + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); double v; if (c.Length < 3 || !double.TryParse(c[2].TrimEnd('.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v >= 0 || v < -120) return false; dbm = (int)v; return true; } return false;
        }
        static Now Kernel(string iface)
        {
            long ix = Sys.Num("/sys/class/net/" + iface + "/ifindex"); if (ix <= 0) return null; int fd = socket(16, 3 | 0x80000, Genl); if (fd < 0) return null;
            try
            {
                setsockopt(fd, 1, 20, new long[] { 2, 0 }, 16); var me = new byte[12]; me[0] = 16; if (bind(fd, me, 12) != 0) return null;
                if (family == 0) { foreach (var m in Talk(fd, Message(CtrlId, 1, GetFamily, 1, Attr(2, Encoding.ASCII.GetBytes("nl80211\0"))))) { byte[] v; if (m.TryGetValue(1, out v) && v.Length >= 2) family = BitConverter.ToUInt16(v, 0); } if (family == 0) return null; }
                var r = new Now(); var id = Attr(AIfindex, BitConverter.GetBytes((int)ix)); foreach (var m in Talk(fd, Message(family, 1, GetInterface, 2, id))) About(m, r); foreach (var m in Talk(fd, Message(family, 0x301, GetStation, 3, id))) Station(m, r);
                if (r.Ssid == "") foreach (var m in Talk(fd, Message(family, 0x301, GetScan, 4, id))) Joined(m, r);   /* some kernels leave the name out above when the router tells no country: it stands in their list of networks seen, beside the one that's joined. No scan is started */
                return r;
            }
            finally { close(fd); }
        }
        internal static void About(Dictionary<int, byte[]> m, Now r) { byte[] v; if (m.TryGetValue(ASsid, out v)) r.Ssid = Clean(v); if (m.TryGetValue(AFreq, out v) && v.Length >= 4) r.Mhz = BitConverter.ToInt32(v, 0); if (m.TryGetValue(AWidth, out v) && v.Length >= 4) { int w = BitConverter.ToInt32(v, 0); r.Width = w == 0 || w == 1 ? 20 : w == 2 ? 40 : w == 3 ? 80 : w == 4 || w == 5 ? 160 : w == 13 ? 320 : 0; } }
        internal static void Joined(Dictionary<int, byte[]> m, Now r)
        {
            byte[] v, st, ie; if (!m.TryGetValue(ABss, out v)) return; var b = Attrs(v, 0, v.Length); if (!b.TryGetValue(BStatus, out st) || st.Length < 4 || BitConverter.ToInt32(st, 0) != 1 || !b.TryGetValue(BInfo, out ie) && !b.TryGetValue(BBeacon, out ie)) return;
            for (int at = 0; at + 2 <= ie.Length && at + 2 + ie[at + 1] <= ie.Length; at += 2 + ie[at + 1]) if (ie[at] == 0) { r.Ssid = Clean(ie.AsSpan(at + 2, ie[at + 1]).ToArray()); return; }
        }
        internal static void Station(Dictionary<int, byte[]> m, Now r)
        {
            byte[] v; if (!m.TryGetValue(AStaInfo, out v)) return; var s = Attrs(v, 0, v.Length); byte[] g; if ((s.TryGetValue(SAvg, out g) || s.TryGetValue(SSignal, out g)) && g.Length >= 1) { int d = (sbyte)g[0]; if (d < 0) { r.Dbm = d; r.Pct = Pct(d); } }
            if (s.TryGetValue(SRx, out g)) r.Mbps = Rate(g, r); if (s.TryGetValue(STx, out g)) r.TxMbps = Rate(g, r);
            if (m.TryGetValue(AMac, out v) && v.Length == 6) r.Bssid = string.Join(":", v.Select(x => x.ToString("x2", CultureInfo.InvariantCulture)));
        }
        // a speed, and with it the kind of Wi-Fi that speaks it: 2 = Wi-Fi 4's own number, 6 = 5's, 13 = 6's, 19 = 7's
        static double Rate(byte[] g, Now r)
        {
            var q = Attrs(g, 0, g.Length); byte[] b; int gen = q.ContainsKey(19) ? 7 : q.ContainsKey(13) ? 6 : q.ContainsKey(6) ? 5 : q.ContainsKey(2) ? 4 : 0; if (gen > r.Gen) r.Gen = gen; return q.TryGetValue(RBit32, out b) && b.Length >= 4 ? BitConverter.ToUInt32(b, 0) / 10.0 : q.TryGetValue(RBit, out b) && b.Length >= 2 ? BitConverter.ToUInt16(b, 0) / 10.0 : double.NaN;
        }
        // ---------- everyone around (the tool wifi_nearby)
        public sealed class Seen { public string Ssid = "", Bssid = "", Lock = ""; public int Dbm = -100, Mhz; public double Ago; public bool Joined; }
        public static string Band(int mhz) { return mhz < 3000 ? "2.4" : mhz < 5930 ? "5" : "6"; }
        public static int Channel(int mhz) { return mhz == 2484 ? 14 : mhz < 3000 ? (mhz - 2407) / 5 : mhz < 5930 ? (mhz - 5000) / 5 : (mhz - 5950) / 5; }
        // asks for a new look around - the kernel (needs root), else NetworkManager (a signed-in user, or the engine: install.sh lets it) - and
        // reads the kernel's list. fresh: there was a new look; without one the list is only what was seen last
        public static List<Seen> Around(string iface, System.Threading.CancellationToken stop, out bool fresh)
        {
            fresh = false; var r = new List<Seen>(); long ix = Sys.Num("/sys/class/net/" + iface + "/ifindex"); if (ix <= 0) return r; int fd = socket(16, 3 | 0x80000, Genl); if (fd < 0) return r;
            try
            {
                setsockopt(fd, 1, 20, new long[] { 2, 0 }, 16); var me = new byte[12]; me[0] = 16; if (bind(fd, me, 12) != 0) return r; byte[] v; foreach (var m in Talk(fd, Message(CtrlId, 1, GetFamily, 1, Attr(2, Encoding.ASCII.GetBytes("nl80211\0"))))) if (m.TryGetValue(1, out v) && v.Length >= 2) family = BitConverter.ToUInt16(v, 0); if (family == 0) return r;
                var id = Attr(AIfindex, BitConverter.GetBytes((int)ix)); int seq = 10; Func<List<Seen>> read = () => { seq++; return Talk(fd, Message(family, 0x301, GetScan, seq, id)).Select(One).Where(x => x != null).ToList(); };
                var t = System.Diagnostics.Stopwatch.StartNew(); if (Trigger(fd, id) || Manager(iface)) while (t.Elapsed.TotalSeconds < 10 && !fresh) { if (stop.WaitHandle.WaitOne(500)) return r; r = read(); fresh = r.Any(x => x.Ago < t.Elapsed.TotalSeconds - 0.2); }
                if (fresh) stop.WaitHandle.WaitOne(1500);   /* the last channels */ r = read(); return r;
            }
            finally { close(fd); }
        }
        // the network this device is on, out of the kernel's own list: no new look. null = it isn't in it
        public static Seen Mine(string iface)
        {
            long ix = Sys.Num("/sys/class/net/" + iface + "/ifindex"); if (ix <= 0 || family == 0) return null; int fd = socket(16, 3 | 0x80000, Genl); if (fd < 0) return null;
            try { setsockopt(fd, 1, 20, new long[] { 2, 0 }, 16); var me = new byte[12]; me[0] = 16; return bind(fd, me, 12) != 0 ? null : Talk(fd, Message(family, 0x301, GetScan, 5, Attr(AIfindex, BitConverter.GetBytes((int)ix)))).Select(One).FirstOrDefault(x => x != null && x.Joined); } finally { close(fd); }
        }
        static bool Trigger(int fd, byte[] id) { var q = Message(family, 5, 33, 9, id); if (send(fd, q, q.Length, 0) < 0) return false; var b = new byte[4096]; int n = (int)recv(fd, b, b.Length, 0); return n >= 20 && BitConverter.ToUInt16(b, 4) == 2 && BitConverter.ToInt32(b, 16) == 0; }
        static bool Manager(string iface)
        {
            var i = new System.Diagnostics.ProcessStartInfo("nmcli") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }; foreach (var a in new[] { "-w", "8", "device", "wifi", "rescan", "ifname", iface }) i.ArgumentList.Add(a);
            try { using (var p = System.Diagnostics.Process.Start(i)) { p.OutputDataReceived += (o, e) => { }; p.ErrorDataReceived += (o, e) => { }; p.BeginOutputReadLine(); p.BeginErrorReadLine(); if (!p.WaitForExit(10000)) { p.Kill(); return false; } return p.ExitCode == 0; } } catch (System.ComponentModel.Win32Exception) { return false; }   /* no NetworkManager here */
        }
        internal static Seen One(Dictionary<int, byte[]> m)
        {
            byte[] v; if (!m.TryGetValue(ABss, out v)) return null; var b = Attrs(v, 0, v.Length); var r = new Seen(); if (!b.TryGetValue(2, out v) || v.Length < 4) return null; r.Mhz = BitConverter.ToInt32(v, 0); if (b.TryGetValue(1, out v) && v.Length == 6) r.Bssid = string.Join(":", v.Select(x => x.ToString("x2", CultureInfo.InvariantCulture)));
            if (b.TryGetValue(7, out v) && v.Length >= 4) r.Dbm = BitConverter.ToInt32(v, 0) / 100; if (b.TryGetValue(10, out v) && v.Length >= 4) r.Ago = BitConverter.ToUInt32(v, 0) / 1000.0; if (b.TryGetValue(BStatus, out v) && v.Length >= 4) r.Joined = BitConverter.ToInt32(v, 0) == 1;
            bool key = b.TryGetValue(5, out v) && v.Length >= 2 && (BitConverter.ToUInt16(v, 0) & 0x10) != 0; r.Lock = key ? "WEP, unsafe" : "open"; byte[] ie; if (!b.TryGetValue(BInfo, out ie) && !b.TryGetValue(BBeacon, out ie)) return r;
            for (int at = 0; at + 2 <= ie.Length && at + 2 + ie[at + 1] <= ie.Length; at += 2 + ie[at + 1])
            {
                var e = ie.AsSpan(at + 2, ie[at + 1]); if (ie[at] == 0 && r.Ssid == "") r.Ssid = Clean(e.ToArray()); else if (ie[at] == 48) r.Lock = Rsn(e); else if (ie[at] == 221 && e.Length >= 4 && e[0] == 0 && e[1] == 0x50 && e[2] == 0xF2 && e[3] == 1 && r.Lock.StartsWith("WEP", StringComparison.Ordinal)) r.Lock = "WPA, old";
            }
            return r;
        }
        // which way of signing in: 8, 24 = WPA3's, 18 = open but encrypted, 1, 3, 5, 11-13 = a company's
        static string Rsn(ReadOnlySpan<byte> e)
        {
            int at = 6; if (at + 2 > e.Length) return "WPA2"; at += 2 + 4 * (e[at] | e[at + 1] << 8); if (at + 2 > e.Length) return "WPA2"; int n = e[at] | e[at + 1] << 8; at += 2; bool two = false, three = false, own = false, work = false;
            for (int i = 0; i < n && at + 4 <= e.Length; i++, at += 4) { int k = e[at + 3]; if (k == 8 || k == 24) three = true; else if (k == 18) own = true; else if (k == 2 || k == 6) two = true; else work = true; } return three ? two ? "WPA2 and WPA3" : "WPA3" : own ? "open, encrypted" : work && !two ? "company sign-in" : "WPA2";
        }
        static string Clean(byte[] b) { return new string(Encoding.UTF8.GetString(b).Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? ' ' : c).ToArray()).Trim(); }
        static byte[] Attr(int type, byte[] v) { var r = new byte[(4 + v.Length + 3) & ~3]; BitConverter.GetBytes((ushort)(4 + v.Length)).CopyTo(r, 0); BitConverter.GetBytes((ushort)type).CopyTo(r, 2); v.CopyTo(r, 4); return r; }
        static byte[] Message(int type, int flags, int cmd, int seq, byte[] attr) { var r = new byte[20 + attr.Length]; BitConverter.GetBytes(r.Length).CopyTo(r, 0); BitConverter.GetBytes((ushort)type).CopyTo(r, 4); BitConverter.GetBytes((ushort)flags).CopyTo(r, 6); BitConverter.GetBytes(seq).CopyTo(r, 8); r[16] = (byte)cmd; r[17] = type == CtrlId ? (byte)1 : (byte)0; attr.CopyTo(r, 20); return r; }
        internal static Dictionary<int, byte[]> Attrs(byte[] b, int at, int end) { var d = new Dictionary<int, byte[]>(); while (at + 4 <= end) { int n = BitConverter.ToUInt16(b, at), t = BitConverter.ToUInt16(b, at + 2) & 0x3FFF; if (n < 4 || at + n > end) break; d[t] = b.AsSpan(at + 4, n - 4).ToArray(); at += (n + 3) & ~3; } return d; }
        static List<Dictionary<int, byte[]>> Talk(int fd, byte[] ask)
        {
            var r = new List<Dictionary<int, byte[]>>(); if (send(fd, ask, ask.Length, 0) < 0) return r; bool dump = (ask[7] & 3) == 3; int seq = BitConverter.ToInt32(ask, 8); var b = new byte[32768];
            for (int go = 0; go < 64; go++) { int n = (int)recv(fd, b, b.Length, 0); if (n <= 0) return r; bool more = Parse(b, n, seq, r); if (!more || !dump) return r; } return r;
        }
        // false: that was the last of it
        internal static bool Parse(byte[] b, int n, int seq, List<Dictionary<int, byte[]>> into)
        {
            int at = 0; while (at + 16 <= n) { int len = BitConverter.ToInt32(b, at), type = BitConverter.ToUInt16(b, at + 4); if (len < 16 || at + len > n) return false; if (BitConverter.ToInt32(b, at + 8) == seq) { if (type == 2 || type == 3) return false; if (len >= 20) into.Add(Attrs(b, at + 20, at + len)); } at += (len + 3) & ~3; } return true;
        }
    }
}
