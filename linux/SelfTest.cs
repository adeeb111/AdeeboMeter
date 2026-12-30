// AdeeboMeter for Linux - the self-test (adeebometer selftest): the readings against made-up /proc and /sys files, the kept history
// against a power cut and a clock that jumps. Nothing is sent, and nothing outside a folder of its own is touched.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        static string root; static int bad, good;
        static void Put(string path, string text) { string f = root + path; Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, text); }
        static void Fresh() { root = Path.Combine(top, "root" + Guid.NewGuid().ToString("N").Substring(0, 6)); Directory.CreateDirectory(root); Cfg.Root = root; addr.Clear(); }
        static readonly Dictionary<string, List<IPAddress>> addr = new Dictionary<string, List<IPAddress>>(); static string top;
        static void Addr(string iface, params string[] ips) { addr[iface] = ips.Select(IPAddress.Parse).ToList(); }
        static void Nic(string n, bool link, params string[] more) { Put("/sys/class/net/" + n + "/carrier", link ? "1\n" : "0\n"); Put("/sys/class/net/" + n + "/operstate", link ? "up\n" : "down\n"); Put("/sys/class/net/" + n + "/ifindex", (10 + n.Length + n[0]).ToString(CultureInfo.InvariantCulture)); foreach (var m in more) Put("/sys/class/net/" + n + "/" + m, ""); }
        const string RouteHead = "Iface\tDestination\tGateway \tFlags\tRefCnt\tUse\tMetric\tMask\t\tMTU\tWindow\tIRTT\n";
        static string R(string i, string gw, int metric, string dest = "00000000", string mask = "00000000", string flags = "0003") { var b = IPAddress.Parse(gw).GetAddressBytes(); return i + "\t" + dest + "\t" + BitConverter.ToUInt32(b, 0).ToString("X8", CultureInfo.InvariantCulture) + "\t" + flags + "\t0\t0\t" + metric + "\t" + mask + "\t0\t0\t0\n"; }
        static string Holds(string text, string dir) { string kind, n = Host.Holder(text, dir, out kind); return kind == "" ? n : kind; }
        static void Is(object got, object want, string what) { string g = Convert.ToString(got, CultureInfo.InvariantCulture), w = Convert.ToString(want, CultureInfo.InvariantCulture); if (g != w) throw new InvalidOperationException(what + ": " + g + ", should be " + w); }
        static void T(string name, Action a) { try { a(); good++; Console.WriteLine("ok    " + name); } catch (Exception e) { bad++; Console.WriteLine("FAIL  " + name + " - " + (e is InvalidOperationException ? e.Message : e.ToString())); } }

        static partial void All(ref int failed, ref bool ran)
        {
            ran = true; string dir0 = Cfg.DataDir, root0 = Cfg.Root; top = Path.Combine(Path.GetTempPath(), "adeebometer-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(top); Links.AddressesOf = n => addr.ContainsKey(n) ? addr[n] : new List<IPAddress>();
            try { ToolTests(); LinkTests(); PiTests(); MachineTests(); T("a router that dropped out isn't turned into a bad line: short drops, and minutes after it is back", () =>
                {
                    int gw0 = Cfg.GwSec, net0 = Cfg.NetSec; bool h0 = Cfg.History; Cfg.History = false; Func<int, int, int, double, string> run = (drops, off, on, first) =>
                    {
                        double t = 0; Clock.Test(0); Cfg.GwSec = 2; Cfg.NetSec = 15; var e = new Engine { GwSecNow = 2, NetSecNow = 15, NetIcmpEver = true }; e.Refresh(new Link { Iface = "eth0", Gw = "192.168.1.1", Carrier = true, HasIp = true, Ip = "192.168.1.10" });
                        Action<int, bool, int> go = (sec, up, every) => { for (int i = 0; i < sec; i += 2) { t += 2; Clock.Test(t); e.ProbeAt = Clock.Mono; e.GwSample(up ? 2 : double.NaN); if (i % every == every - 2) e.NetSample(up ? 15 : double.NaN, "1.1.1.1", 1); } };
                        go(600, true, 14); for (int d = 0; d < drops; d++) { go(off, false, 8); go(60, true, 14); } go(on, true, 14); string head; e.JudgeForTest(out head); return head;
                    };
                    try { foreach (var s in new[] { run(3, 22, 0, 0), run(2, 30, 210, 0), run(2, 40, 270, 0) }) Is(s.Contains("comes and goes") || s.Contains("losing replies") || s.Contains("your provider"), false, s); } finally { Clock.Test(0); Cfg.GwSec = gw0; Cfg.NetSec = net0; Cfg.History = h0; }
                }); T("a silence that is over is left out, one that goes on stays", () => { double x = double.NaN; Func<double[], int, int, string> w = (v, span, min) => string.Join(" ", Engine.Without(v, span, (f, t) => t - f >= min).Select(d => double.IsNaN(d) ? "x" : d.ToString(CultureInfo.InvariantCulture))); Is(w(new[] { 1, x, x, x, 2, x, 3 }, 7, 3), "1 2 x 3", "over"); Is(w(new[] { 1, x, 2, x, x, x }, 6, 3), "1 x 2 x x x", "goes on"); Is(w(new[] { x, x, x, 1, 2 }, 3, 3), "1 2", "began before the span"); Is(w(new double[0], 5, 3), "", "none"); }); BodyTests(); HostTests(); WireTests(); KeepTests(); } finally { Cfg.DataDir = dir0; Cfg.Root = root0; try { Directory.Delete(top, true); } catch (IOException) { } }
            Console.WriteLine(good + " passed, " + bad + " failed"); failed = bad;
        }

        static void LinkTests()
        {
            T("the router: the lowest metric, never Docker, a bridge of containers or a VPN", () =>
            {
                Fresh(); Nic("eth0", true, "device"); Nic("wlan0", true, "device", "wireless/x"); Nic("docker0", true, "bridge/x"); Nic("veth12", true); Nic("wg0", true); Put("/sys/class/net/wg0/uevent", "DEVTYPE=wireguard\n"); Addr("eth0", "192.168.1.20"); Addr("wlan0", "192.168.1.21"); Addr("docker0", "172.17.0.1");
                Put("/proc/net/route", RouteHead + R("docker0", "172.17.0.9", 0) + R("wg0", "0.0.0.0", 0) + R("wlan0", "192.168.1.1", 600) + R("eth0", "192.168.1.254", 100) + R("eth0", "0.0.0.0", 100, "0001A8C0", "00FFFFFF", "0001"));
                Put("/proc/net/arp", "IP address HW type Flags HW address Mask Device\n192.168.1.254 0x1 0x2 AA:BB:cc:00:11:22 * eth0\n192.168.1.1 0x1 0x0 00:00:00:00:00:00 * wlan0\n"); var l = Links.Look();
                Is(l.Iface + " " + l.Gw + " " + l.Wifi + " " + l.Vpn + " " + l.Ip + " " + l.Mac, "eth0 192.168.1.254 False True 192.168.1.20 aa:bb:cc:00:11:22", "the way out");
                Put("/sys/class/net/eth0/carrier", "0"); Put("/proc/net/route", RouteHead + R("wlan0", "192.168.1.1", 600)); l = Links.Look(); Is(l.Iface + " " + l.Gw + " " + l.Wifi, "wlan0 192.168.1.1 True", "the cable out: over to Wi-Fi");
            });
            T("two ways out: the one Linux itself takes, whatever the metric; over a VPN the lowest metric", () =>
            {
                var out0 = Links.Out; try
                {
                    Fresh(); Nic("eth0", true, "device"); Nic("wlan0", true, "device", "wireless/x"); Nic("wg0", true); Addr("eth0", "192.168.1.20"); Addr("wlan0", "10.0.0.21"); Put("/proc/net/route", RouteHead + R("eth0", "192.168.1.254", 100) + R("wlan0", "10.0.0.1", 600)); Func<string, int> ix = n => (int)Sys.Num("/sys/class/net/" + n + "/ifindex");
                    Links.Out = to => ix("wlan0"); Is(Links.Look().Gw, "10.0.0.1", "a rule sends everything over Wi-Fi"); Links.Out = to => ix("wg0"); Is(Links.Look().Gw, "192.168.1.254", "over a VPN"); Links.Out = to => -1; Is(Links.Look().Gw, "192.168.1.254", "nowhere");
                }
                finally { Links.Out = out0; }
            });
            T("a bridge with a real adapter in it is a way out", () => { Fresh(); Nic("eth0", true, "device", "master/x"); Nic("br0", true, "bridge/x", "brif/eth0/x"); Addr("br0", "10.0.0.5"); Put("/proc/net/route", RouteHead + R("br0", "10.0.0.1", 0)); var l = Links.Look(); Is(l.Iface + l.Gw, "br010.0.0.1", "br0"); });
            T("no way out: no link, no address, a made-up address", () =>
            {
                Fresh(); Nic("eth0", false, "device"); Put("/proc/net/route", RouteHead); var l = Links.Look(); Is(l.Gw + l.Carrier + l.HasIp, "FalseFalse", "cable out"); Put("/sys/class/net/eth0/carrier", "1"); l = Links.Look(); Is(l.Carrier + " " + l.HasIp + " " + l.Up, "True False eth0", "a link, no address"); Addr("eth0", "169.254.3.4", "fe80::1"); l = Links.Look(); Is(l.MadeUp + " " + l.HasIp, "True False", "169.254");
                Fresh(); var e = Links.Look(); Is(e.Carrier + e.Gw + e.Iface, "False", "nothing to read at all");
            });
            T("IPv6 only: its router with the adapter's name; a rejected route isn't one", () =>
            {
                Fresh(); Nic("eth0", true, "device"); Addr("eth0", "2001:db8::5", "fe80::5"); string z = new string('0', 32);
                Put("/proc/net/ipv6_route", z + " 00 " + z + " 00 " + z + " ffffffff 00000001 00000000 00200200 lo\n" + z + " 00 " + z + " 00 fe800000000000000000000000000001 00000400 00000001 00000000 00000003 eth0\n"); var l = Links.Look(); Is(l.Gw + "|" + l.Gw6 + "|" + l.Ip, "|fe80::1%eth0|2001:db8::5", "way out");
            });
            T("name servers: systemd's helper is passed over, comments and junk aren't servers", () => { Fresh(); Put("/etc/resolv.conf", "# nameserver 9.9.9.9\nnameserver 127.0.0.53\noptions edns0\n"); Put("/run/systemd/resolve/resolv.conf", "nameserver 192.168.1.1\nnameserver 192.168.1.1\nnameserver nonsense\nnameserver fe80::1%eth0\n"); Is(string.Join(",", Links.Resolvers()), "192.168.1.1,fe80::1%eth0", "servers"); Put("/etc/resolv.conf", ""); File.Delete(root + "/run/systemd/resolve/resolv.conf"); Is(Links.Resolvers().Count, 0, "none"); });
            T("a mobile modem without a router's address is a way out that's never pinged", () => { Fresh(); Nic("wwan0", true, "device"); Addr("wwan0", "10.64.3.2"); Put("/proc/net/route", RouteHead + R("wwan0", "0.0.0.0", 700, flags: "0001")); var l = Links.Look(); Is(l.Gw, "wwan0", "router"); Is(Ping.Ms(l.Gw), -1, "ping"); });
        }

        static string Show(string id, string active, string result, int starts = 0, string name = "") { return "Id=" + id + "\nDescription=" + (name == "" ? id : name) + "\nLoadState=loaded\nActiveState=" + active + "\nSubState=x\nResult=" + result + "\nNRestarts=" + starts + "\n"; }
        static void HostTests()
        {
            var units0 = Host.Units; var apt0 = Host.Apt; var space0 = Host.Space; var jobs0 = Host.Jobs; double skipped = 0; Action<double> later = m => { skipped += m * 60; Clock.Test(skipped); };
            Func<List<string>> said = () => Ledger.After(0).Where(e => e.Kind == "service" || e.Kind == "storage" || e.Kind == "updates" || e.Kind == "restart").Select(e => e.Lv + " " + e.Text).ToList();
            try
            {
                Host.Apt = () => null; Host.Units = () => null; Host.Space = p => null; Host.Jobs = () => null;
                T("services: failed, crashing over and over, well again - each said once, and a one-off job on its way isn't well yet", () =>
                {
                    Fresh(); Data("host1"); Host.ResetForTest(); Host.Begin(null, false); Host.Look(); Is(Host.Now.Failed == null, true, "nobody to ask is not known, not none"); Is(((string)Mcp.Needs(Host.Now)["summary"]).Contains("Not known here"), true, "said"); Host.ResetForTest(); Is(Mcp.Needs(Host.Now)["level"], 3, "not looked yet isn't fine"); Host.Begin(null, false);
                    Host.Units = () => Show("backup.service", "failed", "exit-code", 0, "Nightly backup") + "\n" + Show("ssh.service", "active", "success") + "\n" + Show("adeebometer.service", "failed", "watchdog") + "\nId=gone.service\nLoadState=not-found\nActiveState=failed\n"; Host.Look(); Host.Look();
                    Is(string.Join("|", said()), "2 Nightly backup (backup.service) failed: it ended with an error.", "once"); Is(Host.Now.Services, 2, "counted"); Is(Mcp.Needs(Host.Now)["level"], 2, "level");
                    Host.ResetForTest(); Host.Begin(null, true); Host.Look(); Is(said().Count, 1, "the engine started again: the same trouble, not a new one");
                    Host.Units = () => Show("backup.service", "activating", "success", 0, "Nightly backup"); later(30); Host.Look(); Is(said().Count, 1, "on its way"); Host.Units = () => Show("backup.service", "inactive", "success", 0, "Nightly backup"); later(6); Host.Look(); Is(string.Join("|", said().Skip(1)), "0 Nightly backup (backup.service) is no longer failed.", "over"); 
                    int n = 5; Host.Units = () => Show("web.service", "active", "success", n); Host.Look(); Is(Host.Now.Looping.Count, 0, "old starts aren't news"); n = 7; later(2); Host.Look(); Is(Host.Now.Looping.Count, 0, "two"); n = 9; later(2); Host.Look(); Is(Host.Now.Looping.Count, 1, "four in four minutes"); Is(said().Last(), "2 web.service keeps stopping and being started again.", "said"); later(20); Host.Look(); later(1); Host.Look(); Is(Host.Now.Looping.Count, 0, "calm");
                    Host.ResetForTest(); Host.Begin(null, true); n = 1; Host.Units = () => Show("burst.service", "active", "success", n); for (int i = 0; i < 24; i++) { later(5); Host.Look(); } for (int i = 0; i < 4; i++) { n++; later(1); Host.Look(); } Is(Host.Now.Looping.Count, 1, "a burst"); for (int i = 0; i < 15; i++) { later(1); Host.Look(); } Is(Host.Now.Looping.Count, 0, "over after a quarter of an hour, however long it was well before");
                    n = 0; string state = "active"; Host.ResetForTest(); Host.Begin(null, true); Host.Units = () => Show("slow.service", state, "success", n); for (int i = 0; i < 40; i++) { if (i % 5 == 0) n++; later(1); Host.Look(); } Is(Host.Now.Looping.Count, 1, "every five minutes"); Is(said().Count(x => x.Contains("slow.service")), 1, "once");
                    state = "inactive"; later(6); Host.Look(); Is(said().Last(), "0 slow.service is stopped now.", "stopped by hand isn't well"); Is(Host.Now.Wrong.Count, 0, "and needs nobody");
                });
                T("a service that fails and recovers all day doesn't fill the history", () =>
                {
                    Fresh(); Data("host2"); Host.ResetForTest(); Host.Begin(null, false); for (int i = 0; i < 288; i++) { bool down = i % 2 == 0; Host.Units = () => Show("flap.service", down ? "failed" : "active", down ? "signal" : "success"); Host.Look(); later(5); } Is(said().Count < 30, true, said().Count + " lines in a day");
                    Fresh(); Data("host2b"); Host.ResetForTest(); Host.Begin(null, false); for (int i = 0; i < 48 * 5; i++) { string junk = "run-r" + (4096 + i).ToString("x") + ".service"; int at = i; Host.Units = () => Show(junk, "failed", "signal") + (at >= 48 * 4 ? "\n" + Show("database.service", "failed", "exit-code") : ""); Host.Look(); later(30); }
                    Is(said().Count(x => x.Contains("database.service")), 1, "the one that matters is written, whatever else fails"); Is(said().Count < 130, true, said().Count + " lines in five days"); Is(said().Count(x => x.Contains("more like")) <= 6, true, "there is more: once a day");
                });
                T("drives: each once, the drive's own state, what can't be seen is said, a small boot partition by its share", () =>
                {
                    var hid = new List<string>(); var m = Host.Mounts("1 0 179:2 / / ro,noatime - ext4 /dev/mmcblk0p2 rw\n2 1 179:1 / /boot/firmware ro - vfat /dev/mmcblk0p1 rw\n3 1 8:1 / /mnt/my\\040disk rw - ext4 /dev/sda1 ro,errors=remount-ro\n4 1 0:5 / /proc rw - proc proc rw\n5 1 7:1 / /snap/x ro - squashfs /dev/loop1 ro\n6 1 179:2 /var/x /var/lib/adeebometer rw - ext4 /dev/mmcblk0p2 rw\n7 1 8:2 / /home rw - ext4 /dev/sda2 rw\n8 7 0:9 /systemd/inaccessible/dir /home ro - tmpfs tmpfs rw\n9 1 0:44 / /mnt/nas rw - nfs4 nas:/x rw\n", hid);
                    Is(string.Join("|", m.Select(x => x.At + (x.ReadOnly ? " ro" : ""))), "/|/boot/firmware|/mnt/my disk ro", "drives"); Is(string.Join("|", hid), "/home", "hidden"); hid.Clear(); string mi = "1 0 179:2 / / ro - ext4 /dev/mmcblk0p2 ro\n2 1 0:50 / /var rw - tmpfs tmpfs rw\n"; Is(Holds(mi, "/var/lib/adeebometer") + " " + Holds(mi + "3 2 179:2 /x /var/lib/adeebometer rw - ext4 /dev/mmcblk0p2 rw\n", "/var/lib/adeebometer") + " " + Holds(mi, "/data"), "memory 179:2 179:2", "which drive holds the history"); m = Host.Mounts("1 0 8:1 / /mnt/a rw - ext4 /dev/sda1 rw,errors=remount-ro,emergency_ro\n2 0 0:40 / /tank rw - zfs tank rw\n3 0 0:41 / /tank/a rw - zfs tank/a rw\n", hid); Is(string.Join("|", m.Select(x => x.At + (x.ReadOnly ? " ro" : "") + (x.Hurt ? " hurt" : ""))), "/mnt/a ro hurt|/tank", "stopped by an error, and one pool once"); Is(Host.Level(0.4, 0.5) + " " + Host.Level(0.02, 0.5) + " " + Host.Level(0.005, 0.5) + " " + Host.Level(0.5, 100) + " " + Host.Level(50, 100), "0 1 2 2 0", "levels");
                });
                T("a drive that fills up: the days until it's full, only from days that lie on a line; and errors, and one turned read-only", () =>
                {
                    Func<double[], double> full = v => Host.FullIn(v.Select((x, i) => new KeyValuePair<double, double>(i, x)).ToList(), v.Last()); Is(Math.Round(full(new[] { 22.0, 20, 18, 16, 14, 12, 10 })), 5, "2 GB a day"); Is(full(new[] { 20.0, 18, 16, 14 }), double.NaN, "too few"); Is(full(new[] { 20.0, 5, 19, 6, 20, 7, 5 }), double.NaN, "up and down"); Is(full(new[] { 10.0, 10, 10, 10, 10, 10, 10 }), double.PositiveInfinity, "still"); Is(full(new[] { 20.0, 17, 14, 11, 8, 12, 12 }), double.PositiveInfinity, "tidied up since"); Is(full(new[] { 90.0, 90, 90, 90, 60, 30, 10 }), double.NaN, "one big copy");
                    Host.Units = () => null; Fresh(); Data("host3"); Host.ResetForTest(); Host.Begin(null, false); Clocks.Look(); double free = 40; Put("/proc/self/mountinfo", "1 0 8:1 / / rw - ext4 /dev/sda1 rw\n2 1 8:17 / /mnt/data rw - ext4 /dev/sdb1 rw\n"); Put("/sys/class/block/sdb1/dev", "8:17\n"); Put("/sys/fs/ext4/sdb1/errors_count", "0\n"); Host.Space = p => p == "/" ? new[] { 60.0, 100 } : new[] { free, 100 };
                    Action day = () => { wall = wall.AddDays(1); up += 86400; }; Func<List<string>> now = () => Host.Now.Wrong.Select(w => w.Item1 + " " + w.Item2).ToList();
                    for (int i = 0; i < 9; i++) { Host.Look(); day(); free -= 3; } Host.Look(); Is(string.Join("|", said()), "1 The disk at /mnt/data fills up: at this pace it is full in about 7 days.", "pace"); Is(Math.Floor(Host.Now.Rooms[1].FullIn), 4, "now"); Is(now().Count, 1, "the answer says it too");
                    for (int i = 0; i < 4; i++) { day(); later(10); free = Math.Max(0.5, free - 3); Host.Look(); } Is(string.Join("|", said().Skip(1)), "1 The disk at /mnt/data is almost full: 1.0 GB free.", "nearly full is no better pace"); int lines = said().Count;
                    synced = false; Host.ResetForTest(); Host.Begin(null, true); Host.Look(); for (int i = 0; i < 4; i++) { later(10); Host.Look(); } Is(said().Count, lines, "nothing is over because the clock isn't set"); synced = true;
                    string ro = "1 0 8:1 / / rw - ext4 /dev/sda1 rw\n2 1 8:17 / /mnt/data rw - ext4 /dev/sdb1 rw,emergency_ro\n"; Put("/sys/fs/ext4/sdb1/errors_count", "3\n"); Put("/proc/self/mountinfo", ro); Host.Look(); Is(said().Skip(lines).First(), "2 The disk at /mnt/data had an error, so Linux only lets it be read now. Copy what matters.", "read only"); Is(now().Any(x => x.Contains("only lets it be read")), true, "and the answer says it"); lines = said().Count;
                    Host.ResetForTest(); Host.Begin(null, true); Host.Look(); for (int i = 0; i < 4; i++) { later(10); Host.Look(); } Is(said().Skip(lines).Any(x => x.Contains("can be written again")), false, "still read only after the engine started again"); lines = said().Count; Put("/proc/self/mountinfo", "1 0 8:1 / / rw - ext4 /dev/sda1 rw\n"); later(60); Host.Look(); Is(said().Count, lines, "taken out: nothing is over");
                    later(7); Is(now().Any(x => x.Contains("haven't answered")), false, "asleep isn't hanging"); Host.LookServices(); Is(Host.Now.Rooms.Count, 0, "old readings aren't told as now"); Is(now().Any(x => x.Contains("haven't answered")), true, "and it says that the drives hang");
                    Put("/proc/self/mountinfo", "1 0 8:1 / / ro - btrfs /dev/sda1 ro\n"); Host.ResetForTest(); Host.Begin(null, true); Host.Look(); Is(now().Any(x => x.StartsWith("1 The disk can only be read now", StringComparison.Ordinal)), true, "its own disk: said also by an engine that never saw it written"); later(8); Host.LookServices(); Is(now().Any(x => x.Contains("Last known: The disk can only be read now")), true, "a hang doesn't hide what was known");
                });
                T("updates: counted from the lists that are there, security apart; said only after three days; a newer kernel asks for a restart", () =>
                {
                    int a, s; var names = Host.Count("The following packages have been kept back:\n  jq libc6\nReading package lists...\nInst libssl3 [3.0.1] (3.0.2 Debian-Security:13/stable-security [arm64])\nInst vim [9.1] (9.2 Debian:13.3/stable [arm64])\nConf vim (9.2 Debian:13.3/stable [arm64])\n", out a, out s); Is(a + " " + names.Count + " " + s, "2 1 2", "count");
                    Is(string.Join(" ", new[] { Host.Newer("6.18.70+rpt-rpi-v8", "6.18.65+rpt-rpi-v8"), Host.Newer("6.18.70+rpt-rpi-2712", "6.18.65+rpt-rpi-v8"), Host.Newer("6.18.60+rpt-rpi-v8", "6.18.65+rpt-rpi-v8"), Host.Newer("6.8.0-101-generic", "6.8.0-99-generic"), Host.Newer("6.8.0-101-generic", "6.8.0-101-generic") }), "True False False True False", "kernels"); Is(string.Join(" ", new[] { "6.8.0-51-generic-64k|6.8.0-51-generic-4k", "6.12.10-arm64-64k|6.12.10-arm64-16k", "6.6.51+rpt-rpi-v8|6.6.51+rpt-rpi-v7", "6.12.48+deb13u1-amd64|6.12.48+deb13-amd64", "6.12.57+deb13-arm64-16k|6.12.48+deb13-arm64-16k", "6.1.0-rpi8-rpi-v8|6.1.0-rpi7-rpi-v8", "6.1.0-28-amd64|6.1.0-9-amd64" }.Select(x => Host.Newer(x.Split('|')[0], x.Split('|')[1]) ? "1" : "0")), "0 0 0 0 1 1 1", "another kind of the same version is no newer one");
                    Host.Units = () => null; Fresh(); Data("host4"); Host.ResetForTest(); Host.Begin(null, false); Clocks.Look(); Host.Look(); Is(Host.Now.Waiting + " " + Mcp.Needs(Host.Now)["level"], "-1 3", "nothing can be read here: not fine"); Put("/var/lib/apt/lists/x_InRelease", "x"); Put("/proc/sys/kernel/osrelease", "6.18.65+rpt-rpi-v8\n"); Put("/lib/modules/6.18.70+rpt-rpi-v8/modules.dep", ""); Put("/lib/modules/6.18.80+rpt-rpi-2712/modules.dep", "");
                    Host.Apt = () => "Inst a (1 Debian-Security:13/stable-security [arm64])\n"; Host.Look(); Is(Host.Now.Security + " " + Host.Now.Restart + " " + said().Count, "1 True 0", "one, not news yet"); Is(Host.Now.RestartWhy.Contains("6.18.70+rpt-rpi-v8"), true, "why"); wall = wall.AddDays(4); up += 4 * 86400; Host.Look(); Is(string.Join("|", said()), "1 A security update has been waiting for 4 days.", "said"); Host.Apt = () => null; later(800); Host.Look(); Is(Host.Now.Security, -1, "apt didn't answer: not known"); Is(said().Count, 1, "and not over"); Host.Apt = () => Host.Broken; later(800); Host.Look(); Is(Host.Now.Wrong.Any(w => w.Item2.Contains("apt reports an error")), true, "broken is said"); Put("/lib/modules/6.18.100+rpt-rpi-v8/modules.dep", ""); Host.Look(); Is(Host.Now.RestartWhy.Contains("6.18.100+"), true, "the newest, by number");
                });
                T("why it started again: lost power, restarted in order, switched off, and the engine alone", () =>
                {
                    Is(Host.Leaving("12 reboot.target start waiting\n") + "|" + Host.Leaving("9 poweroff.target start waiting\n") + "|" + Host.Leaving("No jobs") + "|" + Host.Leaving(null), "restart|off||", "jobs");
                    Fresh(); Data("host5"); Put("/proc/sys/kernel/osrelease", "6.1.1-a\n"); Host.ResetForTest(); Host.Begin(null, false); Is(said().Count, 0, "the first ever"); Host.Jobs = () => "1 reboot.target start running\n"; Host.Ending(); Put("/proc/sys/kernel/osrelease", "6.1.2-a\n"); Host.ResetForTest(); Host.Begin(new Run { Clean = true }, false); Is(said().Last(), "3 This device started again. It was restarted in order: by someone or by an update. Its kernel changed: 6.1.1-a before, 6.1.2-a now.", "restart");
                    Host.Jobs = () => ""; Host.Ending(); Host.ResetForTest(); Host.Begin(new Run { Clean = true }, true); Host.Look(); Is(Host.Now.Why.StartsWith("It was restarted in order", StringComparison.Ordinal), true, "the engine alone: the device's own reason stays"); Host.ResetForTest(); Host.Begin(new Run { Clean = false }, false); Host.Look(); Is(Host.Now.Why, "It lost its power, was reset or froze: nothing shut it down.", "power"); int n = said().Count; Host.ResetForTest(); Host.Begin(new Run { Clean = true }, false); Is(said().Count - n, 1, "stopped by hand first"); Is(said().Last().Contains("isn't known"), true, "then it isn't known");
                });
            }
            finally { Host.Units = units0; Host.Apt = apt0; Host.Space = space0; Host.Jobs = jobs0; Clock.Test(0); Host.ResetForTest(); }
        }
        static void BodyTests()
        {
            string data = Path.Combine(top, "bodydata"); Directory.CreateDirectory(data); Cfg.DataDir = data;
            T("a Pi: heat, memory, power now and since the start", () =>
            {
                Fresh(); Put("/sys/class/thermal/thermal_zone0/type", "cpu-thermal\n"); Put("/sys/class/thermal/thermal_zone0/temp", "48312\n"); Put("/proc/meminfo", "MemTotal: 4000000 kB\nMemFree: 1 kB\nMemAvailable: 3000000 kB\n"); Put("/proc/device-tree/model", "Raspberry Pi 5 Model B Rev 1.0\0"); Put("/sys/devices/platform/soc/soc:firmware/get_throttled", "50005\n");
                var b = Body.Look(); Is(b.Heat, 48.312, "heat"); Is(b.MemPct, 25, "memory"); Is(b.Model, "Raspberry Pi 5 Model B Rev 1.0", "model"); Is(b.LowVoltage + " " + b.Slowed + " " + b.LowVoltageSince + " " + b.SlowedSince, "True True True True", "50005"); Is(b.Wrong()[0].Item1 + b.Wrong()[0].Item2, "2power", "worst first");
                Put("/sys/devices/platform/soc/soc:firmware/get_throttled", "0\n"); b = Body.Look(); Is(b.LowVoltage + " " + b.LowVoltageSince, "False False", "0"); Is(b.Wrong().Count(w => w.Item2 != "disk"), 0, "nothing wrong"); Put("/sys/class/thermal/thermal_zone0/temp", "86000"); Is(Body.Look().Wrong()[0].Item2, "heat", "86 degrees");
            });
            T("the Pi's own word on its power, asked the way vcgencmd asks", () =>
            {
                var q = Sys.ThrottledAsk(); Is(q.Length * 4 + " " + q[0] + " " + q[1] + " " + q[2].ToString("x") + " " + q[3] + " " + q[1030], "4124 4124 0 30080 4100 0", "the question");
                Func<string, uint, uint, long> says = (text, state, wrong) => { var m = Sys.ThrottledAsk(); m[1] = state; m[5] = wrong; Array.Clear(m, 6, 1024); var w = Encoding.ASCII.GetBytes(text); Buffer.BlockCopy(w, 0, m, 24, w.Length); return Sys.ThrottledSays(m); };
                Is(says("throttled=0x50005", 0x80000000, 0), 0x50005L, "50005"); Is(says("throttled=0x0\n", 0x80000000, 0), 0L, "0"); Is(says("throttled=0x50005", 0, 0), -1L, "not answered"); Is(says("throttled=0x0", 0x80000000, 1), -1L, "refused"); Is(says("error=1 error_msg=\"Command not registered\"", 0x80000000, 0), -1L, "another answer"); Is(says("", 0x80000000, 0), -1L, "nothing");
            });
            T("the voltage alarm alone says nothing about the past; nothing readable is unknown, not 0", () =>
            {
                Fresh(); Put("/sys/class/hwmon/hwmon1/name", "rpi_volt\n"); Put("/sys/class/hwmon/hwmon1/in0_lcrit_alarm", "1\n"); var b = Body.Look(); Is(b.LowVoltage + "|" + b.LowVoltageSince + "|" + b.Slowed, "True||", "alarm");
                Fresh(); b = Body.Look(); Is(double.IsNaN(b.Heat) + " " + double.IsNaN(b.MemPct) + " " + double.IsNaN(b.Cpu) + " " + (b.LowVoltage == null) + " " + b.Wrong().Count(w => w.Item2 != "disk"), "True True True True 0", "empty"); Put("/sys/class/thermal/thermal_zone0/temp", "-274000"); Is(double.IsNaN(Body.Look().Heat), true, "a broken sensor");
            });
            T("processor time from two looks", () => { long i, a; Is(Body.Times("cpu  10 0 10 70 10 0 0 0 0 0\ncpu0 1", out i, out a) + " " + i + " " + a, "True 80 100", "stat"); Is(Body.Times("intr 5", out i, out a), false, "junk"); });
        }

        static void WireTests()
        {
            T("DNS: no such name is a good answer; refused, someone else's answer and half an answer aren't", () =>
            {
                var q = Names.Question("a1b2.microsoft.com", 0x1234); Func<int, byte[]> ans = c => { var r = (byte[])q.Clone(); r[2] = 0x81; r[3] = (byte)(0x80 | c); return r; }; Is(Names.Code(q, ans(0), q.Length), 0, "found"); Is(Names.Code(q, ans(3), q.Length), 3, "no such name"); Is(Names.Code(q, ans(2), q.Length), 2, "server failed"); Is(Names.Code(q, ans(5), q.Length), 5, "refused");
                var o = ans(0); o[0] ^= 1; Is(Names.Code(q, o, q.Length), -1, "another number"); Is(Names.Code(q, q, q.Length), -1, "a question"); Is(Names.Code(q, ans(0), 8), -1, "cut off"); o = ans(0); o[14] ^= 1; Is(Names.Code(q, o, o.Length), -1, "another name"); Is(Names.Ms(new List<string>(), "x.com"), -1, "no server");
            });
            T("the sign-in page", () => { Is(SignIn.Kind("HTTP/1.1 200 OK\r\n\r\nMicrosoft Connect Test"), 3, "the real page"); Is(SignIn.Kind("HTTP/1.1 302 Found\r\nLocation: http://portal/\r\n\r\n"), 2, "sent elsewhere"); Is(SignIn.Kind("HTTP/1.0 200 OK\r\n\r\n<html><form>"), 2, "a form"); Is(SignIn.Kind("HTTP/1.0 200 OK\r\n\r\n<html>hi"), 1, "a page"); Is(SignIn.Kind("HTTP/1.1 503 x\r\n\r\n<html>"), 0, "an error"); Is(SignIn.Kind("SSH-2.0"), 0, "not a web server"); Is(SignIn.Kind(""), 0, "nothing"); });
            T("Wi-Fi: dBm to percent, the old file, the kernel's message", () =>
            {
                Is(Wifi.Pct(-50) + " " + Wifi.Pct(-70) + " " + Wifi.Pct(-110) + " " + Wifi.Pct(-20), "100 60 0 100", "percent"); int d; string f = "Inter-| sta-|   Quality        |\n face | tus | link level noise |\n wlan0: 0000   54.  -56.  -256        0      0\n"; Is(Wifi.Old(f, "wlan0", out d) + " " + d, "True -56", "file"); Is(Wifi.Old(f, "wlan1", out d), false, "another adapter");
                Func<int, byte[], byte[]> at = (t, v) => { var r = new byte[(4 + v.Length + 3) & ~3]; BitConverter.GetBytes((ushort)(4 + v.Length)).CopyTo(r, 0); BitConverter.GetBytes((ushort)t).CopyTo(r, 2); v.CopyTo(r, 4); return r; };
                var body = at(6, new byte[] { 1, 2, 3, 4, 5, 6 }).Concat(at(0x8000 | 21, at(13, new byte[] { 195 }).Concat(at(0x8000 | 14, at(5, BitConverter.GetBytes(4333u)))).ToArray())).ToArray(); var m = new byte[20 + body.Length]; BitConverter.GetBytes(m.Length).CopyTo(m, 0); BitConverter.GetBytes((ushort)30).CopyTo(m, 4); BitConverter.GetBytes(7).CopyTo(m, 8); body.CopyTo(m, 20);
                var l = new List<Dictionary<int, byte[]>>(); Is(Wifi.Parse(m, m.Length, 7, l), true, "more to come"); var n = new Wifi.Now(); Wifi.Station(l[0], n); Is(n.Dbm + " " + n.Pct + " " + n.Mbps.ToString(CultureInfo.InvariantCulture) + " " + n.Bssid, "-61 78 433.3 01:02:03:04:05:06", "station"); for (int cut = 0; cut < m.Length; cut++) { l.Clear(); Wifi.Parse(m, cut, 7, l); foreach (var x in l) Wifi.Station(x, new Wifi.Now()); }
                // the name from the list of networks seen: only of the one that is joined, whatever is cut off
                Func<int, byte[], byte[]> piece = (t, v) => { var o = new byte[(4 + v.Length + 3) & ~3]; BitConverter.GetBytes((ushort)(4 + v.Length)).CopyTo(o, 0); BitConverter.GetBytes((ushort)t).CopyTo(o, 2); v.CopyTo(o, 4); return o; }; var ies = new byte[] { 1, 2, 9, 9, 0, 4, 72, 111, 109, 101 };
                foreach (int state in new[] { 1, 0 }) { var bss = piece(6, ies).Concat(piece(9, BitConverter.GetBytes(state))).ToArray(); n = new Wifi.Now(); Wifi.Joined(new Dictionary<int, byte[]> { { 47, bss } }, n); Is(n.Ssid, state == 1 ? "Home" : "", "joined " + state); }
                for (int cut = 0; cut <= ies.Length; cut++) { n = new Wifi.Now(); Wifi.Joined(new Dictionary<int, byte[]> { { 47, piece(6, ies.Take(cut).ToArray()).Concat(piece(9, BitConverter.GetBytes(1))).ToArray() } }, n); Is(n.Ssid, cut == ies.Length ? "Home" : "", "cut " + cut); }
            });
        }

        // a made-up device: its own clock, its own seconds since the start, its own starts
        static double up; static DateTime wall; static bool synced;
        static void Data(string name) { Cfg.DataDir = Path.Combine(top, name); Directory.CreateDirectory(Cfg.DataDir); Cfg.History = true; up = 100; wall = new DateTime(2026, 12, 28, 1, 0, 0, DateTimeKind.Utc); synced = true; Clocks.Up = () => up; Clocks.Utc = () => wall; Clocks.Synced = () => synced; Clocks.Battery = () => false; Boot("A"); }
        static Run Boot(string id, bool stop = false) { if (stop) Runs.Save(true, true); Runs.ResetForTest(); Clocks.ResetForTest(); Ledger.ResetForTest(); Runs.BootForTest = id; var r = Runs.Begin(); Ledger.Open(r == null ? 0 : r.LastId); Clocks.Look(); Runs.Save(true); return r; }
        static void Go(double sec) { up += sec; wall = wall.AddSeconds(sec); Clocks.Look(); Runs.Save(true); }
        static List<Mcp.Gone> Outs(bool quiet = false) { var l = new List<Mcp.Gone>(); Mcp.Find(Ledger.After(0), quiet, l.Add); return l; }
        static string Z(DateTime t) { return t.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture); }
        static void Out(double sec, string cause = "line: x") { Ledger.Record("inet", 2, "quiet"); Ledger.Record("cause", 3, cause); Go(sec); Ledger.Record("inet", 0, "back"); }

        static void KeepTests()
        {
            Cfg.Root = ""; string f = Path.Combine(top, "m.csv"); Func<byte[], string> mend = b => { File.WriteAllBytes(f, b); Book.Mend(f); return Encoding.UTF8.GetString(File.ReadAllBytes(f)).Replace("\n", "/"); }; Func<string, byte[]> u = Encoding.UTF8.GetBytes; Func<Func<DateTime>> now = () => Clocks.Utc; var up0 = Clocks.Up; var utc0 = Clocks.Utc; var syn0 = Clocks.Synced; var bat0 = Clocks.Battery;
            T("a power cut's half line and zeros go, whole lines stay", () =>
            {
                Is(mend(u("a\nb\n")), "a/b/", "whole"); Is(mend(u("a\nb\nhal")), "a/b/", "half a line"); Is(mend(u("a\nb\n").Concat(new byte[9000]).ToArray()), "a/b/", "zeros"); Is(mend(new byte[5000]), "", "only zeros"); Is(mend(new byte[0]), "", "empty"); Is(mend(u("half")), "", "one half line"); Is(mend(u("a\n" + new string('x', 5000))), "a/", "a long half line"); Is(mend(u("a\nb").Concat(new byte[10]).Concat(u("\n")).ToArray()), "a/", "a line that ends in zeros");
            });
            T("lines written, read back after a start, numbers go on; a damaged line is left out, never misread", () =>
            {
                Data("keep"); Is(Ledger.Record("inet", 2, "quiet, \u001b[2J\nstill").Id, 1, "first number"); Ledger.Record("inet", 0, "back"); Boot("A"); Is(Ledger.LastId, 2, "last number"); long n; Is(Ledger.Since(1, "all", 10, out n).Count + " " + n, "1 2", "since 1"); Is(Ledger.Since(0, "all", 10, out n)[0].Text, "quiet,  [2J still", "one clean line"); Is(Ledger.Unended() == null, true, "no outage open"); Ledger.Record("inet", 2, "quiet"); Boot("A"); Is(Ledger.Unended().Id, 3, "one open");
                string file = Directory.GetFiles(Ledger.Dir)[0]; var t = File.ReadAllText(file).Split('\n'); t[1] = t[1].Replace("back", "bacK"); File.WriteAllText(file, string.Join("\n", t)); Is(string.Join(",", Ledger.After(0).Select(e => e.Id)), "1,3", "the changed one is gone"); File.WriteAllBytes(file, new byte[3000]); Boot("A"); Is(Ledger.Record("net", 3, "x").Id > 3, true, "a file of zeros: no number twice");
            });
            T("the clock is put right after hours, after days, twice: every line of that start gets its time once", () =>
            {
                Data("clock"); Go(60); Out(60); Runs.Save(true); up = 20; synced = false; wall = new DateTime(2026, 12, 25, 1, 0, 0, DateTimeKind.Utc); Boot("B"); Go(100); Out(600); Go(30 * 3600); wall = wall.AddHours(1); Clocks.Look(); Ledger.Record("net", 3, "after a wrong change"); Go(100);
                wall = wall.AddDays(4); Ledger.Record("net", 3, "between the jump and the look"); synced = true; Clocks.Look(); double right = Clocks.Seconds(wall) - up; Ledger.Record("net", 3, "after"); for (int i = 0; i < 2; i++)
                {
                    var l = Ledger.After(3).ToList(); Is(l.Count, 6, "lines"); Is(l.All(e => e.Sure), true, "all known"); Is(l.All(e => Math.Abs(Clocks.Seconds(e.Utc) - e.Up - right) < 2), true, "each at its right time"); Is(Z(Ledger.After(0).First().Utc), "12-28 01:01", "the line before stays"); var o = Outs(); Is(o.Count + " " + (o[1].To - o[1].From).TotalSeconds, "2 600", "the outage's length"); Boot("B");
                }
            });
            T("a clock nobody ever knew: the time is said to be unknown, between two that are known", () =>
            {
                Data("never"); Go(3600); synced = false; up = 10; wall = wall.AddHours(-10); Boot("B"); Go(60); Out(1200); Go(60); up = 10; synced = true; wall = new DateTime(2026, 12, 28, 14, 0, 0, DateTimeKind.Utc); Boot("C"); Go(60); var o = Outs().Single(); Is(o.Sure + " " + Z(o.Lo) + " " + Z(o.Hi) + " " + (o.To - o.From).TotalMinutes, "False 12-28 02:00 12-28 14:00 20", "outage");
                var w = Runs.Watched(new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc), wall); Is(string.Join(" ", w.Select(x => Z(x.Key) + "/" + Z(x.Value))), "12-28 01:00/12-28 02:00 12-28 14:00/12-28 14:01", "watched");
            });
            T("a device without any time server: starts and power cuts without a known clock, no crash", () =>
            {
                Data("noclock"); synced = false; Boot("A0"); Directory.Delete(Cfg.DataDir, true); Directory.CreateDirectory(Cfg.DataDir); Boot("A"); Go(60); Out(60); Boot("A"); Go(60); Out(60); up = 5; wall = wall.AddHours(1); Boot("B"); Go(60); Out(60); var o = Outs(); Is(o.Count + " " + o.All(x => x.Sure) + " " + Z(o[2].From), "3 True " + Z(wall.AddSeconds(-60)), "outages"); Is(Runs.Watched(DateTime.MinValue, DateTime.MaxValue).Count, 2, "watched");
            });
            T("a battery clock that's wrong: a time server's word moves all of that start", () =>
            {
                Data("batt"); synced = false; Clocks.Battery = () => true; up = 50; Boot("P"); wall = wall.AddHours(-5); Boot("P2"); Go(60); Out(600); Is(Ledger.After(0).Last().Sure, true, "believed for now"); Boot("P2"); Go(600); wall = wall.AddHours(5); synced = true; Go(1); double right = Clocks.Seconds(wall) - up; for (int i = 0; i < 2; i++) { Is(Ledger.After(0).All(e => Math.Abs(Clocks.Seconds(e.Utc) - e.Up - right) < 2), true, "moved"); Is(Math.Round(Runs.Watched(wall.AddMinutes(-15), wall).Sum(w => (w.Value - w.Key).TotalMinutes)), 15, "watched"); Boot("P2"); } Clocks.Battery = () => false;
            });
            T("outages: cause, a cut in the middle, going on, started again in the middle", () =>
            {
                Data("outs"); Go(60); Out(120, "blocked: x"); Ledger.Record("gw", 2, "router"); Ledger.Record("inet", 2, "quiet"); Go(200); Ledger.Record("inet", 0, "back"); Ledger.Record("inet", 2, "quiet"); Ledger.Record("cause", 3, "blocked: a"); Ledger.Record("cause", 3, "line: b"); Ledger.Record("cause", 3, "router: c"); Go(100); Ledger.Record("inet", 1, "moved"); Ledger.Record("inet", 2, "quiet"); Go(30); Boot("A"); Go(30); Ledger.Record("inet", 0, "back"); Ledger.Record("inet", 2, "quiet"); Go(5);
                Is(string.Join(" ", Outs(true).Select(o => o.Cause + "/" + o.Known + "/" + (o.To - o.From).TotalSeconds.ToString("0", CultureInfo.InvariantCulture))), "blocked/True/120 router/True/200 line/False/100 cant_tell/True/60 cant_tell/False/5", "outages"); Is(Mcp.Find(Ledger.After(1), false, g => { }), false, "one began before the first line read");
            });
            T("over two minutes: a line of its own, once, also after a start in between; the third in a week is major", () =>
            {
                Data("major"); Ledger.Record("inet", 2, "quiet"); Go(119); Ledger.Tick(true); Is(Ledger.LastId, 1, "not yet"); Boot("A"); Ledger.StillDown(Ledger.Unended()); Go(2); Ledger.Tick(true); Ledger.Tick(true); long n; Is(string.Join(",", Ledger.Since(1, "major", 9, out n).Select(e => e.Kind + e.Id)), "major2", "said once"); Boot("A"); Ledger.StillDown(Ledger.Unended()); Go(500); Ledger.Tick(true); Is(Ledger.LastId, 2, "not again"); Ledger.Record("inet", 0, "back"); Out(10); Out(10); Is(Ledger.Since(3, "major", 9, out n).Count(e => e.Kind == "inet"), 1, "the third"); Go(8 * 86400); Out(10); Is(Ledger.After(n).First().Sev, "", "a week later");
            });
            T("where to begin reading: a clock that was set back hides no outage, one that goes on is found, and a full file is read once", () =>
            {
                Data("begin"); Cfg.History = false; var day = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc); Func<double, int, string, string> li = (h, lv, kind) => "1,1.0," + day.AddHours(h).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) + ",1," + lv + ",," + kind + ",0,x"; Func<double, List<Mcp.Gone>> outs = h => { var l = new List<Mcp.Gone>(); Mcp.Find(Ledger.After(Ledger.Before(day.AddHours(h))), true, l.Add); return l; };
                var b = new Book("events", () => Ledger.Dir, 10, false); for (int i = 0; i < 8; i++) b.Add(li(10, 3, "net")); b.Add(li(22, 2, "inet")); b.Add(li(22.5, 0, "inet")); b.Add(li(21, 2, "inet")); b.Add(li(21.1, 0, "inet")); Ledger.ResetForTest(); Is(outs(21.5).Count(g => g.From >= day.AddHours(21.5)), 1, "set back");
                for (int i = 0; i < 8; i++) b.Add(li(30, 3, "net")); b.Add(li(40, 2, "inet")); for (int i = 0; i < 39; i++) b.Add(li(41 + i, 3, "service")); Ledger.ResetForTest(); Is(outs(75).Count + " " + outs(75)[0].Ongoing + " " + outs(75)[0].From.Hour, "1 True 16", "still going on"); b.Add(li(81, 0, "inet")); for (int i = 0; i < 60; i++) b.Add(li(90 + i, 3, "net")); Ledger.ResetForTest(); Is(outs(140).Count, 0, "over long before"); Is(Ledger.Before(day.AddHours(140)) > 90, true, "and nothing old is read again");
            });
            T("a clock changed by hand after a time server set it: what is written then still gets its right time", () =>
            {
                Data("hand"); Go(60); double right = Clocks.Seconds(wall) - up; wall = wall.AddHours(5); synced = false; Clocks.Look(); Is(Clocks.Set + " " + Clocks.Known, "False False", "not trusted"); Ledger.Record("net", 3, "x"); Go(60); wall = wall.AddHours(-5); synced = true; Clocks.Look(); Is(Clocks.Set, true, "set again"); Ledger.Record("net", 3, "y"); Is(Ledger.After(0).All(e => e.Sure && Math.Abs(Clocks.Seconds(e.Utc) - e.Up - right) < 2), true, "right");
            });
            T("numbers someone may have seen aren't given again; a half line that couldn't be cut at the start goes later", () =>
            {
                Data("again"); for (int i = 0; i < 3; i++) Ledger.Record("net", 3, "line " + i); string file = Directory.GetFiles(Ledger.Dir)[0]; var was = File.ReadAllBytes(file); int last = Array.LastIndexOf(was, (byte)10, was.Length - 2) + 1; foreach (int kind in new[] { 0, 1, 2 })
                {
                    var b = (byte[])was.Clone(); if (kind == 0) for (int i = last; i < b.Length; i++) b[i] = 0; else if (kind == 1) b[b.Length - 4] ^= 1; else b = b.Take(b.Length - 1).ToArray(); File.WriteAllBytes(file, b); File.WriteAllText(Path.Combine(Cfg.DataDir, "alive.txt"), ""); Boot("A"); Is(Ledger.Record("net", 3, "new").Id > 3, true, "kind " + kind); Is(Ledger.After(0).Last().Text, "new", "read back " + kind);
                }
                Data("torn"); Ledger.Record("net", 3, "a"); file = Directory.GetFiles(Ledger.Dir)[0]; File.AppendAllText(file, "2,half"); Ledger.Record("net", 3, "b"); Is(string.Join(",", Ledger.After(0).Select(e => e.Text)), "a,b", "after a half line");
            });
            T("the cause that came second is told too, and lines that are gone are said to be gone", () =>
            {
                Data("second"); Ledger.Record("inet", 2, "quiet"); Ledger.Record("cause", 3, "line: a"); Go(300); Ledger.Record("cause", 3, "router: b"); Go(600); Ledger.Record("inet", 0, "back"); var o = Outs().Single(); Is(o.Cause + " " + o.Then, "line router", "line, then router"); Cfg.NetSec = 15; var e = new Engine(); var r = Json.Parse(Mcp.Answer(e, "outages", new Dictionary<string, object> { { "hours", 1.0 } }).Item2) as Dictionary<string, object>; Is(((string)r["summary"]).Contains("the line first, then your router"), true, (string)r["summary"]);
                Func<double, string> note = a => (string)((Dictionary<string, object>)Json.Parse(Mcp.Answer(e, "events_since", new Dictionary<string, object> { { "after", a } }).Item2))["note"]; Is(note(0).Contains("no longer kept"), false, "all there"); string f0 = Directory.GetFiles(Ledger.Dir)[0]; File.Move(f0, f0.Replace("000001.csv", "009001.csv")); Is(note(0).Contains("no longer kept") + " " + note(9000).Contains("no longer kept"), "True False", "pruned");
            });
            T("how it feels: old readings aren't told as now, and heat alone isn't fine", () =>
            {
                Clock.Test(1000); var b = new Body { Heat = 50, MemPct = 40, DiskFreeGb = 9 }; Is(Mcp.Feels(b)["level"], 0, "fresh"); Is(Mcp.Feels(new Body { Heat = 50 })["level"], 3, "heat alone"); Clock.Test(1500); Is(Mcp.Feels(b)["level"] + " " + Mcp.Feels(b)["measured_seconds_ago"], "3 500", "old"); Clock.Test(0);
            });
            T("a start whose clock nobody set says so of its own lines", () => { Data("told"); long n; Ledger.Record("net", 3, "a"); Is(Ledger.Since(0, "all", 9, out n).Last().Told, true, "set"); synced = false; Boot("B"); Clocks.ResetForTest(); Clocks.Look(); Ledger.Record("net", 3, "b"); Is(Ledger.Since(0, "all", 9, out n).Last().Told, false, "not set"); synced = true; Clocks.Look(); Is(Ledger.Since(0, "all", 9, out n).Last().Told, true, "set later"); });
            T("a long history is read as a stream; the oldest files go", () =>
            {
                Data("long"); Cfg.History = false; var b = new Book("events", () => Ledger.Dir, 5000, false); for (int i = 1; i <= 23000; i++) b.Add("1," + (i * 60) + ".0," + new DateTime(2026, 1, 1).AddMinutes(i).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) + ",1,3,,net,0,line " + i); Cfg.History = true; Boot("A"); Is(b.Files().Count + " " + Ledger.LastId, "5 23000", "files"); Is(Ledger.After(22999).Single().Text, "line 23000", "the last"); Is(Ledger.After(0).Count(), 23000, "all"); long at = Ledger.Before(new DateTime(2026, 1, 1).AddMinutes(12000)); Is(at, 10000, "from a time"); b.Tidy(3, x => false); Is(b.Files().Count + " " + Ledger.After(0).First().Id, "3 10001", "oldest gone"); Is(Ledger.Record("net", 3, "x").Id, 23001, "goes on");
            });
            T("a folder that can't be written: lines wait, are in the answers, and are written later in order", () =>
            {
                Data("wait"); File.WriteAllText(Path.Combine(Cfg.DataDir, "ledger"), "in the way"); Ledger.Record("inet", 2, "one"); Ledger.Record("inet", 0, "two"); Is(Ledger.Waiting + " " + Ledger.After(0).Count(), "2 2", "waiting"); File.Delete(Path.Combine(Cfg.DataDir, "ledger")); Ledger.Record("inet", 2, "three"); Is(Ledger.Waiting, 0, "written"); Boot("A"); Is(string.Join(",", Ledger.After(0).Select(e => e.Text)), "one,two,three", "all of them");
            });
            T("a day, minute by minute: only that day's, in order, and nothing made up for a minute nobody measured", () =>
            {
                Data("day"); var v = new double[13]; for (int i = 0; i < 13; i++) v[i] = double.NaN; v[0] = 3; v[6] = -1; v[5] = 21.5; History.Minute(Clocks.Up(), v, "Home, sweet", "w", ""); v[0] = 2; History.Minute(Clocks.Up(), v, "Home", "w", "x"); DateTime first; int no, bad; var a = wall; Is(History.Between(a.AddHours(-1), a.AddHours(1), out first, out no, out bad).Count, 2, "both"); Is(first > a.AddHours(-1), true, "the first"); Is(History.Between(a.AddDays(-2), a.AddDays(-1), out first, out no, out bad).Count, 0, "another day");
                var d = (Dictionary<string, object>)Json.Parse(Mcp.Answer(null, "__day", new Dictionary<string, object> { { "day", wall.ToLocalTime().ToString("yyyy-MM-dd") } }).Item2); var m = (List<object>)((List<object>)d["minutes"])[0]; Is(m[1] == null && m[2] == null && m[7] == null, true, "not measured"); Is((double)m[6], 21.5, "the delay"); Is(m[13] as string, "Home  sweet", "the network"); Is((bool)d["kept"], true, "kept");
            });
            T("a clock set right by hand where only a battery vouched for it: what is written after it has the right time", () =>
            {
                Data("byhand"); synced = false; Clocks.Battery = () => true; Clocks.ResetForTest(); wall = wall.AddHours(5); Boot("H"); Clocks.Look(); Runs.Save(true); up += 120; wall = wall.AddSeconds(120).AddHours(-5); Clocks.Look(); up += 60; wall = wall.AddSeconds(60); Clocks.Look(); bool sure; var t0 = Runs.TimeOf(Runs.Me.N, up, wall, out sure); Is(Math.Abs((t0 - wall).TotalSeconds) < 2, true, "it says " + t0 + ", it is " + wall); synced = true; Clocks.Battery = () => false; Clocks.ResetForTest();
            });
            T("history that was overwritten isn't told as a day nobody watched", () =>
            {
                Data("zeros"); Directory.CreateDirectory(Path.Combine(Cfg.DataDir, "history")); File.WriteAllBytes(Path.Combine(Cfg.DataDir, "history", "minutes-000000000001.csv"), new byte[5000]); DateTime first; int no, bad; Is(History.Between(wall.AddHours(-1), wall.AddHours(1), out first, out no, out bad).Count, 0, "lines"); Is(bad > 0, true, "it is said");
            });
            T("damaged run files: no crash, no run's number twice", () => { Data("runs"); Go(100); Ledger.Record("net", 3, "x"); Boot("B"); int n = Runs.Me.N; Ledger.Record("net", 3, "y"); File.WriteAllText(Path.Combine(Cfg.DataDir, "alive.txt"), "\0\0"); File.WriteAllText(Path.Combine(Cfg.DataDir, "runs.txt"), "junk\n1\t2"); Is(Boot("C") == null, true, "nothing left of it"); Is(Runs.Me.N > n, true, "a new number"); Is(Ledger.After(0).Count(), 2, "lines still read"); });
            T("hot and cool all day: a few lines, and a sensor that's gone isn't good news", () =>
            {
                Data("heat"); Health.ResetForTest(); Clock.Test(0); double t = 0; var hot = new Body { Heat = 86 }; Action<Body, double> run = (b, min) => { for (int i = 0; i < min * 2; i++) { t += 30; Clock.Test(t); Health.Tick(b); } }; try { run(hot, 5); run(new Body(), 60); Is(Ledger.LastId, 1, "not known isn't over"); run(new Body { Heat = 60 }, 6); Is(Ledger.After(1).Single().Text, "It has cooled down.", "over"); for (int i = 0; i < 120; i++) { run(hot, 6); run(new Body { Heat = 60 }, 6); } Is(Ledger.LastId < 12, true, "a day of it: " + Ledger.LastId + " lines"); } finally { Clock.Test(-1); }
            });
            Clocks.Up = up0; Clocks.Utc = utc0; Clocks.Synced = syn0; Clocks.Battery = bat0; Runs.BootForTest = null;
        }
    }
}
