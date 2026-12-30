// AdeeboMeter's window on Linux - what this PC tells the user who is signed in: its parts, what runs, who talks to whom, its apps, how safe it is set up.
// Read from /proc, /sys and /etc only, never as root and never changed. What an ordinary user may not see is said as such, never as "fine".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static partial class Here
    {
        public static string Root = "", Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);   /* Root: another tree, for the self-test */
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static bool Told(Exception e) { return e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException; }
        internal static string Read(string p) { try { return File.ReadAllText(Root + p); } catch (Exception e) when (Told(e)) { return ""; } }
        static string Line(string p) { return Read(p).Replace("\0", " ").Trim().Split('\n')[0].Trim(); }
        static double Num(string p) { double v; return double.TryParse(Line(p), NumberStyles.Float, C, out v) ? v : double.NaN; }
        static bool There(string p) { return File.Exists(Root + p) || Directory.Exists(Root + p); }
        static List<string> In(string p) { try { return Directory.GetFileSystemEntries(Root + p).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToList(); } catch (Exception e) when (Told(e)) { return new List<string>(); } }
        static string LinkOf(string p) { try { return new FileInfo(Root + p).LinkTarget ?? ""; } catch (Exception e) when (Told(e)) { return ""; } }
        static string Real(string p) { try { var t = new FileInfo(Root + p).ResolveLinkTarget(true); return t == null ? Root + p : t.FullName; } catch (Exception e) when (Told(e)) { return ""; } }
        static string Last(string link) { return link.Substring(link.LastIndexOf('/') + 1); }
        static string Key(string text, string k, char by = ':') { foreach (var l in text.Split('\n')) { int i = l.IndexOf(by); if (i > 0 && l.Substring(0, i).Trim() == k) return l.Substring(i + 1).Trim().Trim('"'); } return ""; }
        internal static string Size(double bytes) { if (double.IsNaN(bytes) || bytes <= 0) return "-"; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0; while (bytes >= 1024 && i < 4) { bytes /= 1024; i++; } return bytes.ToString(bytes < 10 && i > 2 ? "0.0" : "0", C) + " " + u[i]; }
        static string Sold(double bytes) { double g = bytes / 1e9; return double.IsNaN(g) || g <= 0 ? "-" : g >= 1000 ? (g / 1000).ToString("0.#", C) + " TB" : g < 1 ? (g * 1000).ToString("0", C) + " MB" : g.ToString("0", C) + " GB"; }   /* a drive as it says on its box */

        // ---------- the parts
        static readonly Regex junk = new Regex(@"^(to be filled|default string|system (product|manufacturer|version)|not (specified|applicable)|(none|n/a|o\.e\.m\.|unknown|0+|\.+|x+)$|type1)", RegexOptions.IgnoreCase);
        static string Dmi(string k) { string s = Line("/sys/class/dmi/id/" + k); return junk.IsMatch(s) ? "" : s; }
        static string Join(params string[] a) { var r = new List<string>(); foreach (var s in a) if (s != "" && !r.Any(x => x.Contains(s, StringComparison.OrdinalIgnoreCase))) r.Add(s); return string.Join(" ", r); }
        static readonly Dictionary<string, string> pci = new Dictionary<string, string>();
        // a card's name from the system's own list (package pci.ids or hwdata), else its number
        internal static string Pci(string vendor, string device)
        {
            vendor = vendor.Replace("0x", "").ToLowerInvariant(); device = device.Replace("0x", "").ToLowerInvariant(); if (vendor == "") return ""; string k = vendor + ":" + device, r; lock (pci) if (pci.TryGetValue(k, out r)) return r; string v = "", d = "";
            foreach (var f in new[] { "/usr/share/misc/pci.ids", "/usr/share/hwdata/pci.ids" }) if (v == "" && File.Exists(Root + f)) try { foreach (var l in File.ReadLines(Root + f)) { if (l.StartsWith("C ", StringComparison.Ordinal)) break; if (l == "" || l[0] == '#') continue; if (l[0] != '\t') { if (v != "") break; if (l.StartsWith(vendor + " ", StringComparison.Ordinal)) v = l.Substring(4).Trim(); } else if (v != "" && l[1] != '\t' && l.Substring(1).StartsWith(device + " ", StringComparison.Ordinal)) { d = l.Substring(5).Trim(); break; } } } catch (Exception e) when (Told(e)) { }
            v = Regex.Replace(v, @",? (Corporation|Inc\.?|Co\.,? Ltd\.?|Semiconductor|Technology|Technologies|Ltd\.?)|\[.*\]", "").Trim(' ', ','); var b = Regex.Match(d, @"\[(.+)\]"); if (b.Success) d = b.Groups[1].Value; r = v == "" ? "number " + k : (v + " " + (d == "" ? "number " + device : d)).Trim(); lock (pci) pci[k] = r; return r;
        }
        // the name a screen carries in itself
        internal static string Screen(byte[] e) { for (int at = 54; at + 18 <= Math.Min(e.Length, 128); at += 18) if (e[at] == 0 && e[at + 1] == 0 && e[at + 3] == 0xFC) return Encoding.ASCII.GetString(e, at + 5, 13).Split('\n')[0].Trim(); return ""; }
        static byte[] Bytes(string p) { try { return File.ReadAllBytes(Root + p); } catch (Exception e) when (Told(e)) { return new byte[0]; } }
        static readonly Dictionary<string, string> arm = new Dictionary<string, string> { { "0xd03", "Cortex-A53" }, { "0xd05", "Cortex-A55" }, { "0xd07", "Cortex-A57" }, { "0xd08", "Cortex-A72" }, { "0xd0b", "Cortex-A76" }, { "0xd0c", "Neoverse-N1" }, { "0xd41", "Cortex-A78" }, { "0xd49", "Neoverse-N2" } };
        public static List<KeyValuePair<string, List<string[]>>> Parts()
        {
            var all = new List<KeyValuePair<string, List<string[]>>>(); List<string[]> f = null; Action<string> card = t => { f = new List<string[]>(); all.Add(new KeyValuePair<string, List<string[]>>(t, f)); }; Action<string, string> put = (n, v) => { if (v != "" && v != "-") f.Add(new[] { n, v }); };
            string os = Read("/etc/os-release"), cpu = Read("/proc/cpuinfo"), mem = Read("/proc/meminfo"), board = Line("/proc/device-tree/model"); Func<string, double> kb = k => { double v; return double.TryParse(Key(mem, k).Split(' ')[0], NumberStyles.Float, C, out v) ? v * 1024 : double.NaN; };
            card("This PC"); put("Model", board != "" ? board : Join(Dmi("sys_vendor"), Dmi("product_name"), Dmi("product_version"))); put("Main board", Join(Dmi("board_vendor"), Dmi("board_name"))); put("Firmware", Join(Dmi("bios_vendor"), Dmi("bios_version")) + (Dmi("bios_date") == "" ? "" : "  (" + Dmi("bios_date") + ")")); put("System", Key(os, "PRETTY_NAME", '=')); put("Linux kernel", Line("/proc/sys/kernel/osrelease"));
            card("Processor"); string name = Key(cpu, "model name"), part = Key(cpu, "CPU part"); put("Name", Regex.Replace(name, @"\((R|TM|tm)\)|\s+@.*$|\bCPU\b", "").Replace("  ", " ").Trim()); if (name == "" && arm.ContainsKey(part)) put("Name", "Arm " + arm[part]); int threads = cpu.Split('\n').Count(l => l.StartsWith("processor", StringComparison.Ordinal)); var cores = new HashSet<string>(); foreach (var b in cpu.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries)) if (Key(b, "core id") != "") cores.Add(Key(b, "physical id") + "/" + Key(b, "core id"));
            put("Cores", threads == 0 ? "" : cores.Count > 0 && cores.Count != threads ? cores.Count.ToString(C) + "  (" + threads.ToString(C) + " threads)" : threads.ToString(C)); double top = In("/sys/devices/system/cpu").Where(n => Regex.IsMatch(n, @"^cpu\d+$")).Select(n => Num("/sys/devices/system/cpu/" + n + "/cpufreq/cpuinfo_max_freq")).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max(); if (top > 0) put("Top speed", (top / 1e6).ToString("0.0", C) + " GHz"); if (cpu.Contains(" hypervisor")) put("Kind", "a virtual machine");
            card("Memory"); put("Size", Size(kb("MemTotal"))); put("Free for apps", Size(kb("MemAvailable"))); put("Swap space", Size(kb("SwapTotal")));
            card("Graphics"); var nv = In("/proc/driver/nvidia/gpus"); foreach (var n in nv) put("Graphics card", Key(Read("/proc/driver/nvidia/gpus/" + n + "/information"), "Model")); foreach (var n in In("/sys/class/drm").Where(x => Regex.IsMatch(x, @"^card\d+$")))
            {
                string d = "/sys/class/drm/" + n + "/device/", v = Line(d + "vendor"), drv = Last(LinkOf(d + "driver")); if (nv.Count > 0 && v == "0x10de") continue; string nm = Pci(v, Line(d + "device")); put("Graphics card", nm == "" ? drv : nm + (drv == "" ? "" : "  (" + drv + ")")); double vram = Num(d + "mem_info_vram_total"); if (!double.IsNaN(vram)) put("Its memory", Size(vram));
            }
            foreach (var n in In("/sys/class/drm").Where(x => Regex.IsMatch(x, @"^card\d+-"))) if (Line("/sys/class/drm/" + n + "/status") == "connected") put("Screen", Join(Screen(Bytes("/sys/class/drm/" + n + "/edid")), Line("/sys/class/drm/" + n + "/modes"), "(" + Regex.Replace(n, @"^card\d+-", "") + ")"));
            card("Drives"); foreach (var n in In("/sys/block")) { if (Regex.IsMatch(n, @"^(loop|ram|zram|dm-|md|sr|fd|nbd|zd|mmcblk\d+(boot|rpmb))")) continue; string d = "/sys/block/" + n + "/"; double sz = Num(d + "size") * 512; if (!(sz > 0)) continue; string vn = Line(d + "device/vendor"), md = Join(vn.StartsWith("0x", StringComparison.Ordinal) || vn == "ATA" ? "" : vn, Line(d + "device/model")); bool usb = Real("/sys/block/" + n).Contains("/usb"), sd = n.StartsWith("mmc", StringComparison.Ordinal); put(n, Join(md != "" ? md : Line(d + "device/name"), Sold(sz)) + "  ·  " + (usb ? "USB" : sd ? Line(d + "device/type") == "MMC" ? "built-in memory" : "memory card" : n.StartsWith("nvme", StringComparison.Ordinal) ? "NVMe SSD" : n.StartsWith("vd", StringComparison.Ordinal) || n.StartsWith("xvd", StringComparison.Ordinal) ? "virtual" : Num(d + "queue/rotational") == 0 ? "SSD" : "hard disk")); }
            card("Network"); foreach (var n in In("/sys/class/net")) { string d = "/sys/class/net/" + n + "/"; if (!There(d + "device")) continue; string nm = Line(d + "device/vendor").StartsWith("0x", StringComparison.Ordinal) ? Pci(Line(d + "device/vendor"), Line(d + "device/device")) : "", drv = Last(LinkOf(d + "device/driver")); double sp = Num(d + "speed"); bool wifi = There(d + "wireless") || There(d + "phy80211"); put(n, (nm == "" || nm.StartsWith("number", StringComparison.Ordinal) ? wifi ? "Wi-Fi" : "network" : nm) + (drv == "" ? "" : "  (" + drv + ")") + (Line(d + "carrier") != "1" ? "  ·  no link" : sp > 0 && sp < 1000000 ? "  ·  " + sp.ToString("0", C) + " Mb/s" : "")); }
            card("Battery"); int bats = 0; foreach (var n in In("/sys/class/power_supply")) { string d = "/sys/class/power_supply/" + n + "/"; if (Line(d + "type") != "Battery" || Line(d + "scope") == "Device") continue; double full = Num(d + "energy_full"), was = Num(d + "energy_full_design"), cyc = Num(d + "cycle_count"); if (double.IsNaN(full)) { full = Num(d + "charge_full"); was = Num(d + "charge_full_design"); } if (++bats > 1 || In("/sys/class/power_supply").Count(q => Line("/sys/class/power_supply/" + q + "/type") == "Battery" && Line("/sys/class/power_supply/" + q + "/scope") != "Device") > 1) put("Name", n); put("Charge level", Line(d + "capacity") + "%  " + Line(d + "status").ToLowerInvariant()); if (was > 0 && full > 0) put("Health", Math.Min(100, 100 * full / was).ToString("0", C) + "% of what it held when new"); if (cyc > 0) put("Times charged", cyc.ToString("0", C)); }
            card("Heat and fans"); foreach (var n in In("/sys/class/hwmon")) { string d = "/sys/class/hwmon/" + n + "/", who = Line(d + "name"); int k = 0; foreach (var i in In(d).Where(x => Regex.IsMatch(x, @"^(temp|fan)\d+_input$"))) { double v = Num(d + i); string lb = Line(d + i.Replace("_input", "_label")); if (double.IsNaN(v) || i[0] == 't' && (v < 1000 || v > 150000) || ++k > 6) continue; put(lb == "" ? who : who + ": " + lb, i[0] == 't' ? (v / 1000).ToString("0", C) + " °C" : v == 0 ? "stands still" : v.ToString("0", C) + " turns a minute"); } }
            return all.Where(c => c.Value.Count > 0).ToList();
        }
        public static bool Laptop { get { return In("/sys/class/power_supply").Any(n => Line("/sys/class/power_supply/" + n + "/type") == "Battery" && Line("/sys/class/power_supply/" + n + "/scope") != "Device"); } }

        // ---------- what runs. Processor: the share of the whole PC since the last look; memory: what is the program's own (shared parts left out)
        public sealed class App { public string Name; public int Count; public double Cpu, Mem; }
        static Dictionary<int, KeyValuePair<string, double>> was = new Dictionary<int, KeyValuePair<string, double>>(); static double wasAll;
        internal static bool Stat(string s, out string comm, out int parent, out double ticks)
        {
            comm = ""; parent = 0; ticks = 0; int a = s.IndexOf('('), b = s.LastIndexOf(')'); if (a < 0 || b < a) return false; comm = s.Substring(a + 1, b - a - 1); var f = s.Substring(b + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); double u, k; return f.Length > 13 && int.TryParse(f[1], out parent) && double.TryParse(f[11], NumberStyles.Float, C, out u) && double.TryParse(f[12], NumberStyles.Float, C, out k) && (ticks = u + k) >= 0;
        }
        static string NameOf(string pid, string comm) { bool part = comm.IndexOf(' ') > 0 || comm == "WebExtensions"; if (comm.Length < 15 && !part) return comm; string a = Read("/proc/" + pid + "/cmdline").Split('\0')[0].Split(' ')[0]; a = a.Substring(a.LastIndexOf('/') + 1); return a != "" && (part || a.StartsWith(comm, StringComparison.Ordinal)) ? a : comm; }   /* the kernel cuts a name after 15 letters; a browser gives its helpers names with a space ("Isolated Web Co") */
        static IEnumerable<string> Pids() { return In("/proc").Where(n => n[0] >= '1' && n[0] <= '9'); }
        public static List<App> Running() { if (wasAll == 0) { Once(); System.Threading.Thread.Sleep(500); } return Once(); }   /* a share needs two looks */
        static List<App> Once()
        {
            double all = 0; foreach (var x in Line("/proc/stat").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8)) { double v; if (double.TryParse(x, NumberStyles.Float, C, out v)) all += v; } var now = new Dictionary<int, KeyValuePair<string, double>>(); var r = new Dictionary<string, App>(); double d = all - wasAll; bool first = wasAll == 0 || d <= 0;
            foreach (var p in Pids())
            {
                string c; int parent; double t; if (!Stat(Read("/proc/" + p + "/stat"), out c, out parent, out t)) continue; int id = int.Parse(p, C); bool kernel = parent == 2 || id == 2; string n = kernel ? "Linux itself" : NameOf(p, c); now[id] = new KeyValuePair<string, double>(n, t); App a; if (!r.TryGetValue(n, out a)) r[n] = a = new App { Name = n }; a.Count++; KeyValuePair<string, double> o; if (!first) a.Cpu += 100 * Math.Max(0, t - (was.TryGetValue(id, out o) && o.Key == n ? o.Value : t)) / d; var m = Read("/proc/" + p + "/statm").Split(' '); double res, sh; if (m.Length > 2 && double.TryParse(m[1], NumberStyles.Float, C, out res) && double.TryParse(m[2], NumberStyles.Float, C, out sh)) a.Mem += Math.Max(0, res - sh) * Environment.SystemPageSize;
            }
            was = now; wasAll = all; return r.Values.ToList();
        }

        // ---------- who talks to whom
        public sealed class Talk { public string App = "", User = "", Proto; public IPAddress Here, There; public int Port, To; public bool Listens; public long Inode; }
        internal static IPAddress Ip(string hex) { var b = new byte[hex.Length / 2]; for (int w = 0; w < b.Length; w += 4) for (int i = 0; i < 4; i++) b[w + i] = byte.Parse(hex.Substring((w + 3 - i) * 2, 2), NumberStyles.HexNumber, C); var a = new IPAddress(b); return a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a; }   /* each group of four stands back to front */
        internal static List<Talk> Table(string text, string proto)
        {
            var r = new List<Talk>(); foreach (var l in text.Split('\n').Skip(1))
            {
                var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (f.Length < 10) continue; var a = f[1].Split(':'); var b = f[2].Split(':'); if (a.Length != 2 || b.Length != 2) continue; string st = f[3]; int to = int.Parse(b[1], NumberStyles.HexNumber, C); bool tcp = proto == "TCP", listens = tcp ? st == "0A" : to == 0; if (tcp && !listens && st != "01" && st != "02") continue; long ino; long.TryParse(f[9], out ino);
                r.Add(new Talk { Proto = proto, Here = Ip(a[0]), Port = int.Parse(a[1], NumberStyles.HexNumber, C), There = Ip(b[0]), To = to, Listens = listens, User = f[7], Inode = ino });
            }
            return r;
        }
        public static List<Talk> Talks()
        {
            var l = Table(Read("/proc/net/tcp"), "TCP").Concat(Table(Read("/proc/net/tcp6"), "TCP")).Concat(Table(Read("/proc/net/udp"), "UDP")).Concat(Table(Read("/proc/net/udp6"), "UDP")).ToList(); var who = new Dictionary<long, string>(); var want = new HashSet<long>(l.Select(t => t.Inode));
            foreach (var p in Pids()) { string dir = "/proc/" + p + "/fd"; string n = null; foreach (var fd in In(dir)) { string k = LinkOf(dir + "/" + fd); if (!k.StartsWith("socket:[", StringComparison.Ordinal)) continue; long ino; if (!long.TryParse(k.Substring(8).TrimEnd(']'), out ino) || !want.Contains(ino)) continue; if (n == null) { string c; int q; double t; n = Stat(Read("/proc/" + p + "/stat"), out c, out q, out t) ? NameOf(p, c) : ""; } who[ino] = n; } }
            var users = Users(); foreach (var t in l) { string n; if (who.TryGetValue(t.Inode, out n)) t.App = n; if (users.TryGetValue(t.User, out n)) t.User = n; } return l;
        }
        static Dictionary<string, string> Users() { var r = new Dictionary<string, string>(); foreach (var l in Read("/etc/passwd").Split('\n')) { var f = l.Split(':'); if (f.Length > 3 && !r.ContainsKey(f[2])) r[f[2]] = f[0]; } return r; }
        static readonly Dictionary<int, string> ports = new Dictionary<int, string> { { 21, "FTP" }, { 22, "SSH" }, { 23, "Telnet" }, { 25, "mail" }, { 53, "names (DNS)" }, { 67, "DHCP" }, { 68, "DHCP" }, { 80, "web" }, { 111, "NFS" }, { 123, "time" }, { 137, "Windows sharing" }, { 138, "Windows sharing" }, { 139, "Windows sharing" }, { 443, "web" }, { 445, "file sharing" }, { 546, "DHCP" }, { 631, "printing" }, { 853, "names (DNS)" }, { 993, "mail" }, { 1716, "KDE Connect" }, { 1883, "MQTT" }, { 2049, "NFS" }, { 2375, "Docker, without a lock" }, { 3306, "MySQL" }, { 3389, "remote desktop" }, { 5353, "devices nearby (mDNS)" }, { 5355, "names nearby (LLMNR)" }, { 5432, "PostgreSQL" }, { 5900, "remote desktop (VNC)" }, { 6379, "Redis" }, { 8080, "web" }, { 9200, "Elasticsearch" }, { 11211, "memcached" }, { 27017, "MongoDB" }, { 32400, "Plex" }, { 51820, "WireGuard" } };
        public static string PortName(int p) { string s; return ports.TryGetValue(p, out s) ? s : ""; }
        static readonly int[] risky = { 21, 23, 139, 445, 2049, 2375, 3306, 3389, 5432, 5900, 6379, 9200, 11211, 27017 }, quiet = { 67, 68, 123, 546, 5353, 5355 };
        // open to others: not only for this PC itself, nor for its own virtual machines. A UDP port in the range Linux hands out is mostly an app's own way out, not a door
        static readonly Regex inside = new Regex(@"^(virbr|docker|br-|veth|lxc|lxd|incus|cni|podman|vnet|flannel)");
        static HashSet<string> Inner() { var h = new HashSet<string>(); if (Root == "") try { foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()) if (inside.IsMatch(n.Name)) foreach (var a in n.GetIPProperties().UnicastAddresses) h.Add(a.Address.ToString()); } catch (System.Net.NetworkInformation.NetworkInformationException) { } return h; }
        public static List<Talk> Doors(List<Talk> l)
        {
            var inn = Inner(); var g = Line("/proc/sys/net/ipv4/ip_local_port_range").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); int lo = 32768, hi = 60999; if (g.Length == 2) { int.TryParse(g[0], out lo); int.TryParse(g[1], out hi); }
            return l.Where(t => t.Listens && !IPAddress.IsLoopback(t.Here) && !inn.Contains(t.Here.ToString()) && Array.IndexOf(quiet, t.Port) < 0 && (t.Proto == "TCP" || t.Port < lo || t.Port > hi || PortName(t.Port) != "")).GroupBy(t => t.Proto + t.Port).Select(q => q.OrderByDescending(t => t.App != "").First()).OrderBy(t => t.Port).ToList();
        }
        // out in the internet, not a printer or a drive at home
        public static bool Far(IPAddress a) { if (IPAddress.IsLoopback(a)) return false; var b = a.GetAddressBytes(); if (b.Length == 4) return !(b[0] == 10 || b[0] == 0 || b[0] == 127 || b[0] >= 224 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] >= 64 && b[1] < 128); return (b[0] & 0xE0) == 0x20; }

        // ---------- how safe it is set up
        static bool Runs(string unit) { return There("/sys/fs/cgroup/system.slice/" + unit) || There("/sys/fs/cgroup/systemd/system.slice/" + unit); }
        static bool Starts(string unit) { return In("/etc/systemd/system").Where(d => d.EndsWith(".wants", StringComparison.Ordinal)).Any(d => In("/etc/systemd/system/" + d).Contains(unit)); }
        // ssh's settings as sshd reads them: from the top, an Include where it stands, and the first word on a matter counts. A file closed to us before
        // that word was found: nobody knows what it says, so nothing after it may be believed either
        internal static string Ssh(string key, out bool hidden) { hidden = false; int left = 60; return Look("/etc/ssh/sshd_config", key, ref hidden, ref left) ?? ""; }
        static bool Closed(string p) { try { if (Directory.Exists(Root + p)) { Directory.GetFileSystemEntries(Root + p); return false; } using (File.OpenRead(Root + p)) return false; } catch (FileNotFoundException) { return false; } catch (DirectoryNotFoundException) { return false; } catch (Exception e) when (Told(e)) { return true; } }
        static string Look(string file, string key, ref bool hidden, ref int left)
        {
            if (left-- < 0) return null; if (Closed(file)) { hidden = true; return null; } foreach (var l in Read(file).Split('\n'))
            {
                var m = Regex.Match(l, @"^\s*(\w+)(?:\s*=\s*|\s+)(.+?)\s*$"); if (!m.Success) continue; string k = m.Groups[1].Value.ToLowerInvariant(), v = m.Groups[2].Value; if (k == "match") return null; if (k == key.ToLowerInvariant()) return Regex.Replace(v, @"\s+#.*$", "").Trim('"').ToLowerInvariant(); if (k != "include") continue;
                foreach (var raw in v.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)) { string p = raw.Trim('"'); if (p[0] != '/') p = "/etc/ssh/" + p; string dir = p.Substring(0, p.LastIndexOf('/')), pat = "^" + Regex.Escape(p.Substring(dir.Length + 1)).Replace("\\*", ".*").Replace("\\?", ".") + "$"; if (Closed(dir)) { hidden = true; return null; } foreach (var f in In(dir).Where(n => Regex.IsMatch(n, pat))) { string r = Look(dir + "/" + f, key, ref hidden, ref left); if (r != null || hidden) return r; } }
            }
            return null;
        }
        static bool Locked(string dev, int deep = 0) { string n = Last(Real(dev)); return Regex.IsMatch(Line("/sys/class/block/" + n + "/dm/uuid"), "^CRYPT-(LUKS|PLAIN|TCRYPT|BITLK|FVAULT)") || deep < 5 && In("/sys/class/block/" + n + "/slaves").Any(s => Locked("/dev/" + s, deep + 1)); }
        // security, waiting: how many updates; age: how old, in days, the list is that says so
        public static List<Tuple<int, string, string, string>> Safe(double security, double waiting, double age, bool known, bool restart)
        {
            var r = new List<Tuple<int, string, string, string>>(); Action<int, string, string, string> put = (a, b, c, d) => r.Add(Tuple.Create(a, b, c, d)); var doors = Doors(Talks());
            // a firewall counts as on only when its own program is there and running; rules loaded some other way can't be read without root
            bool ufw = Key(Read("/etc/ufw/ufw.conf"), "ENABLED", '=').ToLowerInvariant() == "yes" && (There("/usr/sbin/ufw") || There("/usr/bin/ufw")) && Starts("ufw.service"), fd = Runs("firewalld.service"), dock = Runs("docker.service"), maybe = !ufw && !fd && new[] { "nftables.service", "netfilter-persistent.service", "iptables.service" }.Any(u => Runs(u) || Starts(u)); int n = doors.Count;
            put(-1, "The way in", "", ""); put(ufw || fd ? 0 : maybe || n == 0 ? 3 : 1, "Firewall", ufw ? "on (ufw)" : fd ? "on (firewalld)" : maybe ? "can't tell: rules are loaded at the start, but only root can read what they block" : "none found" + (n == 0 ? ", and nothing on this PC is open to your network" : ", and " + (n == 1 ? "one door is" : n.ToString(C) + " doors are") + " open to your network"), ufw || fd || maybe || n == 0 ? "" : There("/etc/ufw") ? "Turn it on: sudo ufw enable" : "Install one: ufw or firewalld");
            foreach (var t in doors.Take(12)) { bool bad = Array.IndexOf(risky, t.Port) >= 0, past = ufw && dock && t.User == "root"; string what = PortName(t.Port), who = t.App != "" ? t.App : "a program of " + t.User; put(bad && (!ufw && !fd || past) ? 1 : 3, "Open door " + t.Port.ToString(C) + " " + t.Proto, who + (what == "" ? "" : ", " + what), !bad ? "" : past ? "Docker opens its ports past ufw. Close it if you don't use it." : ufw ? "" : fd ? "See if firewalld lets it through: sudo firewall-cmd --list-all" : "Others on your network can try this one. Close it if you don't use it."); } if (n > 12) put(3, "More open doors", (n - 12).ToString(C) + " more: see Connections", "");
            if (Runs("ssh.service") || Runs("sshd.service") || Starts("ssh.socket") || Starts("sshd.socket") || doors.Any(t => t.Port == 22 && t.Proto == "TCP"))
            {
                bool h1, h2, h3, h4; string root = Ssh("PermitRootLogin", out h1), pw = Ssh("PasswordAuthentication", out h2), kb = Ssh("KbdInteractiveAuthentication", out h3), pam = Ssh("UsePAM", out h4); if (kb == "" && !h3) kb = Ssh("ChallengeResponseAuthentication", out h3); const string shut = "can't tell: a settings file is closed to you";
                put(root == "yes" ? 2 : h1 ? 3 : 0, "SSH as root", root == "yes" ? "allowed" : h1 ? shut : root == "no" ? "not allowed" : "not with a password", root == "yes" ? "Set PermitRootLogin no in /etc/ssh/sshd_config, then restart ssh." : "");
                bool ask = !h2 && pw != "no", also = pw == "no" && kb != "no" && !h3 && pam == "yes", dark = h2 || pw == "no" && kb != "no" && (h3 || h4); put(ask || also ? 1 : dark ? 3 : 0, "SSH with a password", ask ? "allowed" : also ? "still allowed, through KbdInteractiveAuthentication" : dark ? shut : "no, keys only", ask ? "A password can be guessed, a key can't. Once your key works: PasswordAuthentication no." : also ? "Add KbdInteractiveAuthentication no, then restart ssh." : "");
            }
            bool old = known && age > 14; put(-1, "Updates", "", ""); put(!known ? 3 : security > 0 ? 1 : old ? 3 : 0, "Security updates", !known ? "can't be read here" : security > 0 ? security.ToString("0", C) + " waiting" : old ? "can't tell: the list is " + age.ToString("0", C) + " days old" : waiting > 0 ? "none waiting (" + waiting.ToString("0", C) + " others are)" : "none waiting", known && security > 0 ? "sudo apt update && sudo apt upgrade" : old ? "Get a new one: sudo apt update" : ""); if (restart) put(1, "Restart", "an update waits for one", "Until then the old version keeps running.");
            if (There("/etc/apt")) { bool auto = There("/usr/bin/unattended-upgrade") && Regex.IsMatch(Read("/etc/apt/apt.conf.d/20auto-upgrades"), "^\\s*APT::Periodic::Unattended-Upgrade\\s+\"[1-9]", RegexOptions.Multiline); put(auto ? 0 : 3, "Security updates by themselves", auto ? "on" : "off", auto ? "" : "sudo apt install unattended-upgrades"); }
            // every drive of this PC that holds files, not only the one Linux starts from
            put(-1, "If someone takes it", "", ""); var yes = new List<string>(); var no = new List<string>(); foreach (var l in Read("/proc/mounts").Split('\n')) { var f = l.Split(' '); if (f.Length < 3 || !f[0].StartsWith("/dev/", StringComparison.Ordinal) || f[0].StartsWith("/dev/loop", StringComparison.Ordinal) || Regex.IsMatch(f[1], "^/(boot|efi|media|run|snap|var/lib/(docker|snapd)|nix/store)(/|$)")) continue; (Locked(f[0]) ? yes : no).Add(f[1]); }
            bool sys = yes.Contains("/"), lap = Laptop; if (yes.Count + no.Count == 0) put(3, "Disk encryption", "can't tell", ""); else put(no.Count == 0 ? 0 : lap ? 1 : 3, "Disk encryption", no.Count == 0 ? "on" : yes.Count == 0 ? "off" : "on for " + string.Join(", ", yes.Distinct().Take(3)) + ", not for " + string.Join(", ", no.Distinct().Take(3)), no.Count == 0 ? "" : "Who takes the drive can read what isn't encrypted." + (sys ? "" : " Linux sets this up when it is installed.")); var sb = Bytes("/sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c"); if (sb.Length == 5) put(sb[4] == 1 ? 0 : 3, "Secure Boot", sb[4] == 1 ? "on" : "off", "");
            put(-1, "Inside", "", ""); bool se = There("/sys/fs/selinux/enforce"), aa = Line("/sys/module/apparmor/parameters/enabled") == "Y"; put(se ? Line("/sys/fs/selinux/enforce") == "1" ? 0 : 1 : aa ? 0 : 3, "Apps kept in bounds", se ? Line("/sys/fs/selinux/enforce") == "1" ? "SELinux is on" : "SELinux only warns" : aa ? "AppArmor is on" : "neither AppArmor nor SELinux", "");
            var roots = Read("/etc/passwd").Split('\n').Select(l => l.Split(':')).Where(f => f.Length > 3 && f[2] == "0" && f[0] != "root").Select(f => f[0]).ToList(); put(roots.Count > 0 ? 2 : 0, "A second root account", roots.Count > 0 ? string.Join(", ", roots) : "none", roots.Count > 0 ? "That is unusual: find out who made it." : "");
            var may = new List<string>(); foreach (var l in Read("/etc/group").Split('\n')) { var f = l.Split(':'); if (f.Length > 3 && f[3] != "" && Array.IndexOf(new[] { "sudo", "wheel", "admin", "docker" }, f[0]) >= 0) may.Add(string.Join(", ", f[3].Split(',')) + " (" + f[0] + ")"); } if (may.Count > 0) put(3, "May become root", string.Join(", ", may), "");
            var cpu = In("/sys/devices/system/cpu/vulnerabilities"); if (cpu.Count > 0) { var bad = cpu.Where(z => Regex.IsMatch(Line("/sys/devices/system/cpu/vulnerabilities/" + z), "vulnerable|no mitigation|no microcode", RegexOptions.IgnoreCase)).ToList(); put(bad.Count == 0 ? 0 : 3, "Processor flaws", bad.Count == 0 ? "each is covered" : "not fully covered: " + string.Join(", ", bad.Select(b => b.Replace('_', ' '))), bad.Count == 0 ? "" : "Updates of Linux and of the PC's firmware cover these."); } return r;
        }

        // ---------- the apps, and what starts by itself
        internal static Dictionary<string, string> Entry(string text) { var d = new Dictionary<string, string>(); bool on = false; foreach (var raw in text.Split('\n')) { string l = raw.Trim(); if (l.StartsWith("[", StringComparison.Ordinal)) { if (on) break; on = l == "[Desktop Entry]"; continue; } int i = l.IndexOf('='); if (on && i > 0 && l[0] != '#') d[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); } return d; }
        static string At(Dictionary<string, string> d, string k) { string s; return d.TryGetValue(k, out s) ? s : ""; }
        public static List<string[]> Apps(string lang)
        {
            string home = Root == "" ? Home : "/home"; var r = new List<string[]>(); var seen = new HashSet<string>(); foreach (var p in new[] { new[] { home + "/.local/share/applications", "yours" }, new[] { "/usr/local/share/applications", "by hand" }, new[] { "/var/lib/flatpak/exports/share/applications", "Flatpak" }, new[] { home + "/.local/share/flatpak/exports/share/applications", "Flatpak" }, new[] { "/var/lib/snapd/desktop/applications", "Snap" }, new[] { "/usr/share/applications", "system" } })
                foreach (var f in In(p[0]).Where(x => x.EndsWith(".desktop", StringComparison.Ordinal))) { if (!seen.Add(f)) continue; var d = Entry(Read(p[0] + "/" + f)); if (At(d, "Type") != "Application" || At(d, "NoDisplay") == "true" || At(d, "Hidden") == "true") continue; string n = At(d, "Name[" + lang + "]"), c = At(d, "Comment[" + lang + "]"); if (n == "") n = At(d, "Name"); if (c == "") c = At(d, "Comment"); if (n != "") r.Add(new[] { n, c, p[1], f }); } return r.OrderBy(a => a[0], StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        public static int Packages() { int n = Regex.Matches(Read("/var/lib/dpkg/status"), @"^Status: \S+ ok installed", RegexOptions.Multiline).Count; return n > 0 ? n : In("/var/lib/pacman/local").Count(x => x != "ALPM_DB_VERSION"); }
        // what was put in, renewed or taken out lately (Debian, Ubuntu and their kin)
        public static List<string[]> Lately() { var r = new List<string[]>(); foreach (var l in Read("/var/log/dpkg.log").Split('\n').Reverse()) { var f = l.Split(' '); if (f.Length < 6 || f[2] != "install" && f[2] != "upgrade" && f[2] != "remove") continue; r.Add(new[] { f[0] + " " + f[1].Substring(0, Math.Min(5, f[1].Length)), f[3].Split(':')[0], f[2] == "install" ? "installed" : f[2] == "upgrade" ? "renewed" : "removed", f[2] == "remove" ? f[4] : f[5] }); if (r.Count == 30) break; } return r; }
        public static List<string[]> Starts(string lang, string desk)
        {
            string home = Root == "" ? Home : "/home"; var r = new List<string[]>(); var seen = new HashSet<string>(); foreach (var p in new[] { home + "/.config/autostart", "/etc/xdg/autostart" }) foreach (var f in In(p).Where(x => x.EndsWith(".desktop", StringComparison.Ordinal))) { if (!seen.Add(f)) continue; var d = Entry(Read(p + "/" + f)); var only = At(d, "OnlyShowIn"); var not = At(d, "NotShowIn"); Func<string, bool> mine = s => s.Split(';').Any(x => x != "" && desk.Split(':').Contains(x, StringComparer.OrdinalIgnoreCase)); if (At(d, "Hidden") == "true" || At(d, "X-GNOME-Autostart-enabled") == "false" || only != "" && !mine(only) || not != "" && mine(not)) continue; string n = At(d, "Name[" + lang + "]"); r.Add(new[] { "app", n == "" ? At(d, "Name") : n, At(d, "Comment") }); }
            foreach (var p in new[] { "/etc/systemd/system/multi-user.target.wants", "/etc/systemd/system/graphical.target.wants", home + "/.config/systemd/user/default.target.wants" }) foreach (var f in In(p)) { if (!f.EndsWith(".service", StringComparison.Ordinal) || !seen.Add(f)) continue; string t = Read(p + "/" + f); if (t == "" && Root == "") t = Read(Real(p + "/" + f)); r.Add(new[] { "service", f.Substring(0, f.Length - 8), Key(t, "Description", '=') }); } return r.OrderBy(x => x[0]).ThenBy(x => x[1], StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // ---------- the system's own log since the start: errors, by who said them
        internal static List<string[]> Errors(string json) { var g = new Dictionary<string, string[]>(); foreach (var l in json.Split('\n')) { var d = l.StartsWith("{", StringComparison.Ordinal) ? Json.Parse(l) as Dictionary<string, object> : null; if (d == null) continue; object o; Func<string, string> s = k => d.TryGetValue(k, out o) ? o as string ?? "" : ""; string who = s("SYSLOG_IDENTIFIER"), msg = s("MESSAGE"); if (d.TryGetValue("MESSAGE", out o) && o is List<object>) msg = Encoding.UTF8.GetString(((List<object>)o).OfType<double>().Select(z => (byte)z).ToArray()); msg = Regex.Replace(msg, "\x1b\\[[0-9;]*[A-Za-z]", "");   /* a message with colours or odd letters comes as numbers */ if (who == "") who = s("_COMM"); if (msg == "") msg = "(no text)"; string[] e; if (!g.TryGetValue(who, out e)) g[who] = e = new[] { who, "0", "", "" }; e[1] = (int.Parse(e[1], C) + 1).ToString(C); e[2] = new string(msg.Where(c => !char.IsControl(c)).Take(300).ToArray()); double us; if (double.TryParse(s("__REALTIME_TIMESTAMP"), NumberStyles.Float, C, out us)) e[3] = DateTimeOffset.FromUnixTimeMilliseconds((long)(us / 1000)).LocalDateTime.ToString("yyyy-MM-dd HH:mm", C); } return g.Values.OrderByDescending(e => e[3], StringComparer.Ordinal).ToList(); }
        public static List<string[]> Log(out string note)
        {
            note = ""; var i = new ProcessStartInfo("journalctl") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = "/" }; foreach (var a in new[] { "-b", "-p", "err", "-n", "500", "-o", "json", "--output-fields=MESSAGE,SYSLOG_IDENTIFIER,_COMM", "--no-pager" }) i.ArgumentList.Add(a); try { using (var p = Process.Start(i)) { var e = p.StandardError.ReadToEndAsync(); var o = p.StandardOutput.ReadToEndAsync(); if (!p.WaitForExit(15000)) { p.Kill(); note = "slow"; return new List<string[]>(); } string er = e.Result; if (er.Contains("not seeing messages")) note = "part"; else if (p.ExitCode != 0 || er.Contains("No journal files")) note = "none"; if (o.Result.Count(z => z == '\n') >= 500) note = note == "" ? "many" : note + " many"; return Errors(o.Result); } } catch (System.ComponentModel.Win32Exception) { note = "none"; return new List<string[]>(); }
        }
    }
}
