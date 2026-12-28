// AdeeboMeter for Linux - how the device itself is: heat, processor, memory, the disk that holds the history, and a Pi's power supply.
// What can't be read is unknown (NaN, null), never 0 and never "fine".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    sealed class Body
    {
        public double Heat = double.NaN, Cpu = double.NaN, MemPct = double.NaN, MemFreeMb = double.NaN, MemMb = double.NaN, DiskFreeGb = double.NaN, DiskGb = double.NaN, UpHours = double.NaN; public bool DiskReadOnly; public DateTime At = Clock.Mono; public long Power = -1; public string Model = "", PowerFrom = "";
        // the firmware's word: bit 0 too little voltage now, 1 slowed to protect itself, 2 held back, 3 near its heat limit; 16-19 the same since it started
        bool? Bit(int b) { return Power < 0 ? (bool?)null : (Power >> b & 1) == 1; }
        public bool? LowVoltage { get { return Bit(0); } } public bool? Slowed { get { return Power < 0 || PowerFrom == "alarm" ? (bool?)null : (Power & 0xE) != 0; } } public bool? LowVoltageSince { get { return Power < 0 || PowerFrom == "alarm" ? (bool?)null : (Power >> 16 & 1) == 1; } } public bool? SlowedSince { get { return Power < 0 || PowerFrom == "alarm" ? (bool?)null : (Power >> 16 & 0xE) != 0; } }

        static long wasIdle = -1, wasAll; static readonly object k = new object();
        public static Body Look()
        {
            var r = new Body(); lock (k)
            {
                foreach (var z in Sys.Dirs("/sys/class/thermal").Where(d => Path.GetFileName(d).StartsWith("thermal_zone", StringComparison.Ordinal)).Select(d => d.Substring(Cfg.Root.Length)).OrderBy(d => d, StringComparer.Ordinal))
                { long t = Sys.Num(z + "/temp"); if (t <= -40000 || t > 150000) continue; string type = Sys.Read(z + "/type").Trim(); if (double.IsNaN(r.Heat) || type.Contains("cpu")) r.Heat = t / 1000.0; if (type.Contains("cpu")) break; }
                long idle, all; if (Times(Sys.Read("/proc/stat"), out idle, out all)) { if (wasIdle >= 0 && all > wasAll && idle >= wasIdle) r.Cpu = Math.Max(0, Math.Min(100, 100.0 * (1 - (double)(idle - wasIdle) / (all - wasAll)))); wasIdle = idle; wasAll = all; }
                double tot = Mem("MemTotal"), av = Mem("MemAvailable"); if (tot > 0 && !double.IsNaN(av)) { r.MemMb = tot / 1024; r.MemFreeMb = av / 1024; r.MemPct = 100 * (1 - av / tot); }
                double up; if (double.TryParse(Sys.Read("/proc/uptime").Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out up)) r.UpHours = up / 3600; r.Model = Sys.Read("/proc/device-tree/model").Trim('\0', '\n', ' ');
                try { var d = new DriveInfo(Cfg.DataDir); r.DiskFreeGb = d.AvailableFreeSpace / 1073741824.0; r.DiskGb = d.TotalSize / 1073741824.0; r.DiskReadOnly = Sys.ReadOnly(Cfg.DataDir) || Sys.RefusedReadOnly; } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
                Supply(r); return r;
            }
        }
        static double Mem(string name) { foreach (var l in Sys.Read("/proc/meminfo").Split('\n')) if (l.StartsWith(name + ":", StringComparison.Ordinal)) { double v; return double.TryParse(l.Substring(name.Length + 1).Replace("kB", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; } return double.NaN; }
        internal static bool Times(string stat, out long idle, out long all)
        {
            idle = all = 0; var l = stat.Split('\n')[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (l.Length < 5 || l[0] != "cpu") return false; for (int i = 1; i < Math.Min(9, l.Length); i++) { long v; if (!long.TryParse(l[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return false; all += v; if (i == 4 || i == 5) idle += v; } return true;
        }
        static void Supply(Body r)
        {
            foreach (var soc in Sys.Dirs("/sys/devices/platform/soc").Concat(Sys.Dirs("/sys/devices/platform")).Where(d => d.EndsWith("firmware", StringComparison.Ordinal)))
            { string s = Sys.Read(soc.Substring(Cfg.Root.Length) + "/get_throttled").Trim(); long v; if (s != "" && long.TryParse(s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s.Substring(2) : s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) { r.Power = v; r.PowerFrom = "firmware"; return; } }
            if (Cfg.Root == "") { long m = Sys.Mailbox(); if (m >= 0) { r.Power = m; r.PowerFrom = "firmware"; return; } }   /* it says more than the alarm below: also what happened since the start */
            foreach (var h in Sys.Dirs("/sys/class/hwmon").Select(d => d.Substring(Cfg.Root.Length))) if (Sys.Read(h + "/name").Trim() == "rpi_volt") { long a = Sys.Num(h + "/in0_lcrit_alarm"); if (a == 0 || a == 1) { r.Power = a; r.PowerFrom = "alarm"; return; } }
        }
        // what of all that needs a person: level (1 worth a look, 2 a problem), kind, words. Nothing known is nothing said
        public List<Tuple<int, string, string>> Wrong()
        {
            var l = new List<Tuple<int, string, string>>(); Func<double, string, string> n = (v, f) => v.ToString(f, CultureInfo.InvariantCulture);
            if (LowVoltage == true) l.Add(Tuple.Create(2, "power", "The power supply gives too little voltage right now. A stronger one (or a shorter cable) fixes that; until then this device can slow down or stop."));
            else if (LowVoltageSince == true) l.Add(Tuple.Create(1, "power-was", "The power supply gave too little voltage at some moment since this device started."));
            if (Heat >= 85) l.Add(Tuple.Create(2, "heat", "It is too hot (" + n(Heat, "0") + " °C) and slows itself down. Give it air or a cooler.")); else if (Heat >= 80) l.Add(Tuple.Create(1, "heat", "It is hot (" + n(Heat, "0") + " °C). It slows itself down from here on."));
            if (DiskReadOnly) l.Add(Tuple.Create(2, "disk", "The disk can only be read now. Linux does that when an SD card fails: copy what matters and replace the card.")); else { int lv = Situation.RoomLv(DiskFreeGb, DiskGb); if (lv > 0) l.Add(Tuple.Create(lv, "disk", "The disk is almost full: " + n(DiskFreeGb, "0.0") + " GB free.")); }
            if (MemPct >= 95) l.Add(Tuple.Create(2, "memory", "Memory is full (" + n(MemPct, "0") + "% used).")); else if (MemPct >= 90) l.Add(Tuple.Create(1, "memory", "Memory is nearly full (" + n(MemPct, "0") + "% used)."));
            return l.OrderByDescending(x => x.Item1).ToList();
        }
    }
}
