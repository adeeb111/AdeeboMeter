// AdeeboMeter for Linux - the device in depth: heat and its fan, the real speed of the processor, volts and watts, what had to wait, the drive, the cable, the clock,
// and every program under its service's own name. Read twice a minute; what isn't there is unknown (NaN), never 0. Nothing is changed and no command line is ever kept.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // one thing that is measured: its name for a question, its unit, its words. The order is the order in the history file: only ever added to at the end
    sealed class Vital
    {
        public string Key, Unit, Words; public int Digits; Vital(string k, string u, string w, int d = 0) { Key = k; Unit = u; Words = w; Digits = d; }
        public static readonly Vital[] All = {
            new Vital("heat", " °C", "heat"), new Vital("fan", " turns a minute", "fan"), new Vital("fan_pct", "%", "fan drive"), new Vital("processor", "%", "processor"), new Vital("busiest_core", "%", "busiest core"), new Vital("clock_mhz", " MHz", "processor speed"), new Vital("clock_pct", "%", "processor speed, of its full speed"),
            new Vital("wait_processor", "%", "time something waited for the processor", 1), new Vital("wait_memory", "%", "time something waited for memory", 1), new Vital("wait_disk", "%", "time something waited for the drive", 1), new Vital("memory", "%", "memory used"), new Vital("swap", " MB", "swapped out"), new Vital("swapping", " MB a minute", "moved out of memory and back", 1),
            new Vital("volts", " V", "supply voltage", 2), new Vital("watts", " W", "power used by the board", 1), new Vital("low_power", "%", "time with too little voltage"), new Vital("slowed", "%", "time it slowed itself down"),
            new Vital("disk_read", " MB a minute", "read from the drive", 1), new Vital("disk_write", " MB a minute", "written to the drive", 1), new Vital("disk_ms", " ms", "time the drive takes for one job", 1), new Vital("disk_busy", "%", "time the drive was busy"),
            new Vital("net_errors", " a minute", "network errors", 1), new Vital("net_drops", " a minute", "packets dropped here", 1), new Vital("link", " Mbit/s", "speed of the connection"), new Vital("roams", " an hour", "changes of access point", 1), new Vital("clock_drift", " ppm", "drift of the clock", 1), new Vital("clock_battery", " V", "clock battery", 2) };
        public static int At(string key) { return Array.FindIndex(All, v => v.Key == key); }
        public string Say(double v) { return double.IsNaN(v) ? "not known" : v.ToString(Digits == 0 ? "0" : Digits == 1 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + Unit; }
    }

    static class Vitals
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly object k = new object();
        sealed class Counts { public double At = double.NaN, Swap, Read, Write, Ops, Ms, Busy, Err, Drop; public string Net = "", Disk = ""; public Dictionary<string, long[]> Cores = new Dictionary<string, long[]>(); } static Counts was = new Counts();
        public static string Iface = "", Disk = "", Card = ""; public static List<double> Cores = new List<double>(); static string bssid = ""; static readonly List<double> moves = new List<double>();
        internal static void ResetForTest() { was = new Counts(); bssid = ""; moves.Clear(); }
        static double D(string s) { double v; return double.TryParse(s, NumberStyles.Float, C, out v) ? v : double.NaN; }
        static double Num(string p) { long v = Sys.Num(p); return v == long.MinValue ? double.NaN : v; }
        static string Rel(string full) { return full.Substring(Cfg.Root.Length); }
        internal static double Wait(string what) { var m = Regex.Match(Sys.Read("/proc/pressure/" + what), @"some avg10=\S+ avg60=([0-9.]+)"); return m.Success ? D(m.Groups[1].Value) : double.NaN; }
        static double Field(string text, string name) { foreach (var l in text.Split('\n')) if (l.StartsWith(name, StringComparison.Ordinal) && l.Length > name.Length && (l[name.Length] == ':' || l[name.Length] == ' ')) return D(l.Substring(name.Length + 1).Replace("kB", "").Trim()); return double.NaN; }
        // the drive under a folder: mmcblk0, nvme0n1, sda
        internal static string DriveOf(string mountinfo, string folder)
        {
            string best = "", num = ""; foreach (var l in mountinfo.Split('\n')) { var f = l.Split(' '); if (f.Length < 6) continue; string at = f[4]; if ((folder == at || at == "/" || folder.StartsWith(at + "/", StringComparison.Ordinal)) && at.Length >= best.Length) { best = at; num = f[2]; } } if (num == "") return "";
            foreach (var d in Sys.Dirs("/sys/class/block").Select(Path.GetFileName)) if (Sys.Read("/sys/class/block/" + d + "/dev").Trim() == num) { string one = d; for (int i = 0; i < 3; i++) { var under = Sys.Dirs("/sys/class/block/" + one + "/slaves").Select(Path.GetFileName).FirstOrDefault(); if (under == null) break; one = under; } return Whole(one); } return "";
        }
        internal static string Whole(string part) { var m = Regex.Match(part, @"^(mmcblk\d+|nvme\d+n\d+)p\d+$"); return m.Success ? m.Groups[1].Value : Regex.IsMatch(part, @"^[shv]d[a-z]+\d+$") ? part.TrimEnd("0123456789".ToCharArray()) : part; }
        // the Pi 5's own meter: each rail's current and voltage. The board's watts are their sum; what USB devices take isn't in it
        internal static void Rails(string text, out double volts, out double watts)
        {
            volts = watts = double.NaN; if (string.IsNullOrEmpty(text)) return; var a = new Dictionary<string, double>(StringComparer.Ordinal); var v = new Dictionary<string, double>(StringComparer.Ordinal); foreach (Match m in Regex.Matches(text, @"(\S+?)_(A|V)\s+(?:current|volt)\(\d+\)=([0-9.]+)(?:A|V)")) (m.Groups[2].Value == "A" ? a : v)[m.Groups[1].Value] = D(m.Groups[3].Value);
            double x; if (v.TryGetValue("EXT5V", out x) && x > 0) volts = x; double sum = 0; int n = 0; foreach (var r in a) if (v.TryGetValue(r.Key, out x)) { sum += r.Value * x; n++; } if (n >= 5) watts = sum;
        }
        public static double[] Look(Body b, string iface, string ap)
        {
            var r = new double[Vital.All.Length]; for (int i = 0; i < r.Length; i++) r[i] = double.NaN; Action<string, double> put = (n, v) => r[Vital.At(n)] = v; lock (k)
            {
                double at = Clocks.Up(), sec = at - was.At; bool two = sec > 1 && sec < 600; var now = new Counts { At = at }; put("heat", b.Heat); put("processor", b.Cpu); put("memory", b.MemPct); if (b.LowVoltage != null) put("low_power", b.LowVoltage == true ? 100 : 0); if (b.Slowed != null) put("slowed", b.Slowed == true ? 100 : 0);
                // the fan: its turns, and how hard it is driven
                foreach (var h in Sys.Dirs("/sys/class/hwmon").Select(Rel).OrderBy(z => z, StringComparer.Ordinal)) foreach (var f in Sys.Dirs(h).Select(Path.GetFileName).Where(z => Regex.IsMatch(z, @"^fan\d+_input$"))) { double t = Num(h + "/" + f); if (t >= 0 && !(r[1] > t)) { r[1] = t; double p = Num(h + "/pwm1"); if (p >= 0) put("fan_pct", 100 * p / 255); } }
                // the real speed of each core, against the fastest it can. A Pi's Linux only says what it asked for; its firmware, which slows it down when it is hot, says what it is
                bool pi = Sys.Read("/proc/device-tree/model").StartsWith("Raspberry Pi", StringComparison.Ordinal);
                double sum = 0, top = 0; int nc = 0; foreach (var c in Sys.Dirs("/sys/devices/system/cpu").Select(Rel).Where(z => Regex.IsMatch(z, @"/cpu\d+$"))) { double f = Num(c + "/cpufreq/scaling_cur_freq"), m = Num(c + "/cpufreq/cpuinfo_max_freq"); if (!(f > 0) || !(m > 0)) continue; sum += f; top += m; nc++; } if (nc > 0) { double real = Hertz(Cfg.Root == "" ? pi ? Sys.Words("measure_clock arm") : "" : Sys.Read("/clock")) / 1000; if (real > 0) sum = real * nc; put("clock_mhz", sum / nc / 1000); put("clock_pct", Math.Min(100, 100 * sum / top)); }
                var cores = new SortedDictionary<int, double>(); foreach (var l in Sys.Read("/proc/stat").Split('\n').Where(z => Regex.IsMatch(z, @"^cpu\d+ "))) { long idle, all; int sp = l.IndexOf(' '); if (!Body.Times("cpu" + l.Substring(sp), out idle, out all)) continue; string n = l.Substring(3, sp - 3); now.Cores[n] = new[] { idle, all }; long[] o; if (was.Cores.TryGetValue(n, out o) && all > o[1]) cores[int.Parse(n, C)] = Math.Max(0, Math.Min(100, 100 * (1 - (double)(idle - o[0]) / (all - o[1])))); }
                if (cores.Count > 0) { Cores = cores.Values.ToList(); put("busiest_core", cores.Values.Max()); }
                put("wait_processor", Wait("cpu")); put("wait_memory", Wait("memory")); put("wait_disk", Wait("io")); string mem = Sys.Read("/proc/meminfo"), vm = Sys.Read("/proc/vmstat"); double st = Field(mem, "SwapTotal"), sf = Field(mem, "SwapFree"); if (st > 0) put("swap", (st - sf) / 1024);
                var sw = Sys.Read("/proc/swaps").Split('\n').Skip(1).Where(z => z.Trim() != "").ToList(); InMemory = sw.Count > 0 && sw.All(z => z.StartsWith("/dev/zram", StringComparison.Ordinal)); Missing = double.IsNaN(r[Vital.At("wait_disk")]) && pi ? "What had to wait isn't measured: this system starts with it off (psi=1 in /boot/firmware/cmdline.txt turns it on)." : ""; Kills = Field(vm, "oom_kill"); now.Swap = Field(vm, "pswpin") + Field(vm, "pswpout"); if (two && now.Swap >= was.Swap) put("swapping", (now.Swap - was.Swap) * Environment.SystemPageSize / 1048576.0 * 60 / sec);
                double volts, watts; Rails(Cfg.Root == "" ? Sys.Words("pmic_read_adc") : Sys.Read("/pmic"), out volts, out watts); put("volts", volts); put("watts", watts);
                // the drive that holds the history
                now.Disk = Disk = DriveOf(Sys.Read("/proc/self/mountinfo"), Cfg.DataDir); if (Disk != "") { Card = CardName(Disk); foreach (var l in Sys.Read("/proc/diskstats").Split('\n')) { var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (f.Length < 14 || f[2] != Disk) continue; now.Ops = D(f[3]) + D(f[7]); now.Read = D(f[5]); now.Write = D(f[9]); now.Ms = D(f[6]) + D(f[10]); now.Busy = D(f[12]);
                        if (two && was.Disk == Disk && now.Ops >= was.Ops && now.Write >= was.Write) { put("disk_read", (now.Read - was.Read) / 2048 * 60 / sec); put("disk_write", (now.Write - was.Write) / 2048 * 60 / sec); put("disk_busy", Math.Min(100, (now.Busy - was.Busy) / 10 / sec)); if (now.Ops - was.Ops >= 5) put("disk_ms", (now.Ms - was.Ms) / (now.Ops - was.Ops)); } } }
                // the connection
                now.Net = Iface = iface; if (iface != "") { string s = "/sys/class/net/" + iface; now.Err = Num(s + "/statistics/rx_errors") + Num(s + "/statistics/tx_errors"); now.Drop = Num(s + "/statistics/rx_dropped") + Num(s + "/statistics/tx_dropped"); if (two && was.Net == iface && now.Err >= was.Err && now.Drop >= was.Drop) { put("net_errors", (now.Err - was.Err) * 60 / sec); put("net_drops", (now.Drop - was.Drop) * 60 / sec); } double sp = Num(s + "/speed"); if (sp > 0 && sp < 1e6) put("link", sp); }
                if (ap != "") { if (bssid != "" && ap != bssid) moves.Add(at); moves.RemoveAll(t => at - t > 3600); put("roams", moves.Count); } bssid = ap;
                put("clock_drift", Sys.Drift()); foreach (var p in new[] { "/sys/class/rtc/rtc0/battery_voltage", "/sys/class/rtc/rtc0/device/battery_voltage" }) { double u = Num(p); if (u >= 0) { put("clock_battery", u / 1e6); break; } } was = now; return r;
            }
        }
        internal static double Hertz(string s) { var m = Regex.Match(s ?? "", @"frequency\(\d+\)=(\d+)"); return m.Success ? D(m.Groups[1].Value) : double.NaN; }
        public static volatile bool InMemory; public static volatile string Missing = "";   /* InMemory: what is swapped only gets pressed together (zram), no drive is touched */
        public static double Kills = double.NaN;   /* programs Linux ended because memory ran out, since the start */
        // what an SD card says of itself: its name and when it was made
        internal static string CardName(string d) { if (!d.StartsWith("mmcblk", StringComparison.Ordinal)) return Clean(Sys.Read("/sys/class/block/" + d + "/device/model")); string s = "/sys/class/block/" + d + "/device/", n = Clean(Sys.Read(s + "name")), t = Clean(Sys.Read(s + "date")), k0 = Clean(Sys.Read(s + "type")); return n == "" ? "" : (k0 == "SD" ? "SD card " : "") + n + (t == "" ? "" : ", made " + t); }
        internal static string Clean(string s) { s = new string((s ?? "").Where(c => !char.IsControl(c)).Select(c => { var u = char.GetUnicodeCategory(c); return c == '"' ? '\'' : u == UnicodeCategory.Format || u == UnicodeCategory.LineSeparator || u == UnicodeCategory.ParagraphSeparator ? ' ' : c; }).ToArray()).Trim(); return s.Length > 60 ? s.Substring(0, 60) : s; }
    }

    // who uses the device. A service goes by its own name ("buddy-hub"), a container by its number, anything else by the name of its program
    sealed class Prog { public string Name = "", Kind = "program", Group = ""; public double Cpu, Mb, WroteToday = double.NaN, WroteNow = double.NaN; public int Count; public DateTime Since = DateTime.MinValue; public string Main = ""; public List<double> Hours = new List<double>(); }
    static class Programs
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly object k = new object(); static readonly Dictionary<string, double> ticks = new Dictionary<string, double>(StringComparer.Ordinal); static readonly Dictionary<string, string[]> of = new Dictionary<string, string[]>(StringComparer.Ordinal); static double all;
        sealed class Wrote { public double Last, Today; public string Day = ""; } static readonly Dictionary<string, Wrote> wrote = new Dictionary<string, Wrote>(StringComparer.Ordinal); sealed class Grown { public int Hour = -1; public List<double> Mb = new List<double>(); } static readonly Dictionary<string, Grown> grown = new Dictionary<string, Grown>(StringComparer.Ordinal);
        public static double At = double.NaN; static volatile List<Prog> now = new List<Prog>(); public static List<Prog> Now { get { return now; } } internal static void ResetForTest() { lock (k) { ticks.Clear(); of.Clear(); wrote.Clear(); grown.Clear(); all = 0; now = new List<Prog>(); first = true; NoWrites = false; kept = double.NaN; } } static bool first = true; static double kept = double.NaN; public static volatile bool NoWrites;   /* a Pi starts with the memory counters off; then Linux books what is written to nobody */
        // "0::/system.slice/buddy-hub.service" - what it is called, what it is, where its counters are
        internal static string[] Group(string cgroup, string comm)
        {
            string p = cgroup.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("0::", StringComparison.Ordinal)).Select(l => l.Substring(3)).FirstOrDefault() ?? ""; var m = Regex.Match(p, @"(?:docker|libpod|cri-containerd|crio)[-/]([0-9a-f]{12})[0-9a-f]*"); if (m.Success) return new[] { m.Groups[1].Value, "container", p };
            m = Regex.Match(p, @"/([^/]+)\.service$"); if (m.Success && !m.Groups[1].Value.StartsWith("user@", StringComparison.Ordinal)) return new[] { Regex.Replace(m.Groups[1].Value, @"\\x([0-9a-f]{2})", z => ((char)Convert.ToInt32(z.Groups[1].Value, 16)).ToString()), "service", p }; return new[] { comm, "program", "" };
        }
        public static List<Prog> Look()
        {
            lock (k)
            {
                long idle, total; if (!Body.Times(Sys.Read("/proc/stat"), out idle, out total)) return now; double span = total - all; bool two = all > 0 && span > 0; all = total; double up = Clocks.Up(); int hour = (int)(up / 3600); string day = DateTime.Now.ToString("yyyy-MM-dd", C); var r = new Dictionary<string, Prog>(StringComparer.Ordinal); var seen = new HashSet<string>(StringComparer.Ordinal); var best = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var d in Sys.Dirs("/proc").Select(Path.GetFileName).Where(z => z.Length > 0 && z[0] >= '1' && z[0] <= '9'))
                {
                    string s = Sys.Read("/proc/" + d + "/stat"); int a = s.IndexOf('('), b = s.LastIndexOf(')'); if (a < 0 || b < a) continue; string comm = Vitals.Clean(s.Substring(a + 1, b - a - 1)); var f = s.Substring(b + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); double u, v, born; if (f.Length < 20 || !double.TryParse(f[11], NumberStyles.Float, C, out u) || !double.TryParse(f[12], NumberStyles.Float, C, out v) || !double.TryParse(f[19], NumberStyles.Float, C, out born) || f[1] == "2" || d == "2") continue;
                    string id = d + "." + f[19] + "." + comm; seen.Add(id); string[] g; if (!of.TryGetValue(id, out g)) of[id] = g = Group(Sys.Read("/proc/" + d + "/cgroup"), comm); Prog p; if (!r.TryGetValue(g[1] + g[0], out p)) r[g[1] + g[0]] = p = new Prog { Name = g[0], Kind = g[1], Group = g[2] }; p.Count++;
                    double had; if (two) p.Cpu += 100 * Math.Max(0, u + v - (ticks.TryGetValue(id, out had) ? had : u + v)) / span; ticks[id] = u + v; var m = Sys.Read("/proc/" + d + "/statm").Split(' '); double res, sh, mb = 0; if (m.Length > 2 && double.TryParse(m[1], NumberStyles.Float, C, out res) && double.TryParse(m[2], NumberStyles.Float, C, out sh)) mb = Math.Max(0, res - sh) * Environment.SystemPageSize / 1048576.0; p.Mb += mb;
                    double big; if (!best.TryGetValue(g[1] + g[0], out big) || mb > big) { best[g[1] + g[0]] = mb; p.Main = comm; } var t = DateTime.Now.AddSeconds(born / 100 - up); if (p.Since == DateTime.MinValue || t < p.Since) p.Since = t;
                }
                foreach (var x in ticks.Keys.Where(x => !seen.Contains(x)).ToList()) { ticks.Remove(x); of.Remove(x); }
                string ctl = Sys.Read("/sys/fs/cgroup/cgroup.controllers"); NoWrites = ctl != "" && !(" " + ctl.Trim() + " ").Contains(" memory "); if (first) foreach (var x in Store.Read("written.txt")) { double w, t; if (x.Length == 4 && double.TryParse(x[1], NumberStyles.Float, C, out w) && double.TryParse(x[2], NumberStyles.Float, C, out t)) wrote[x[0]] = new Wrote { Last = w, Today = t, Day = x[3] }; }
                foreach (var p in r.Values)
                {
                    if (p.Group != "" && !NoWrites) { string io = Sys.Read("/sys/fs/cgroup" + p.Group + "/io.stat"); if (io != "") { double w = Regex.Matches(io, @"wbytes=(\d+)").Cast<Match>().Sum(z => double.Parse(z.Groups[1].Value, C)); Wrote o; if (!wrote.TryGetValue(p.Group, out o)) wrote[p.Group] = o = new Wrote { Last = first ? w : 0, Day = day }; double more = w >= o.Last ? w - o.Last : w; o.Last = w; if (o.Day != day) { o.Day = day; o.Today = 0; } o.Today += more; p.WroteNow = more / 1048576; p.WroteToday = o.Today / 1048576; } }
                    Grown q; string key = p.Kind + p.Name; if (!grown.TryGetValue(key, out q)) grown[key] = q = new Grown(); if (q.Hour != hour) { q.Hour = hour; q.Mb.Add(p.Mb); if (q.Mb.Count > 48) q.Mb.RemoveAt(0); } else q.Mb[q.Mb.Count - 1] = Math.Min(q.Mb[q.Mb.Count - 1], p.Mb); p.Hours = q.Mb.ToList();
                }
                first = false; if (!NoWrites && (double.IsNaN(kept) || up - kept > 1800)) { kept = up; Store.Write("written.txt", wrote.Select(z => new[] { z.Key, z.Value.Last.ToString("0", C), z.Value.Today.ToString("0", C), z.Value.Day })); }
                foreach (var x in grown.Keys.Where(x => !r.ContainsKey(x)).ToList()) grown.Remove(x); foreach (var x in wrote.Keys.Where(x => !r.Values.Any(p => p.Group == x)).ToList()) if (wrote[x].Day != day) wrote.Remove(x); At = up; return now = r.Values.OrderByDescending(p => p.Mb).ToList();
            }
        }
        // memory that only ever goes one way: the least of every hour, eight hours long, with one step back allowed. A program that filled up once and stays there is none
        public static double Growth(Prog p) { var h = p.Hours; if (h.Count < 9) return 0; var l = h.Skip(h.Count - 9).ToList(); double by = l[8] - l[0]; if (by < 60 || l[8] < l[0] * 1.3) return 0; int back = 0; for (int i = 1; i < 9; i++) if (l[i] < l[i - 1] * 1.002) back++; return back <= 2 ? by : 0; }
    }
}
