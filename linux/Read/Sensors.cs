// AdeeboMeter for Linux - sensors on and around the device: warmth, humidity, air pressure, light, CO2, dust ... Whatever Linux itself knows (hwmon, iio, 1-wire),
// and the common ones on a Raspberry Pi's pins that nobody set up a driver for, asked directly. What isn't there isn't mentioned. Nothing has to be set.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // one thing a sensor can measure. Factor: from Linux's own unit (iio) to ours
    sealed class Sense
    {
        public string Key, Unit, Words; public int Digits; public double Low, High, Iio;
        Sense(string k, string u, string w, int d, double low, double high, double iio) { Key = k; Unit = u; Words = w; Digits = d; Low = low; High = high; Iio = iio; }
        public static readonly Sense[] All = {
            new Sense("temperature", " °C", "temperature", 1, -210, 1800, 0.001), new Sense("humidity", "%", "humidity", 0, 0, 100, 0.001), new Sense("pressure", " hPa", "air pressure", 1, 300, 1200, 10), new Sense("light", " lux", "light", 0, 0, 200000, 1),
            new Sense("co2", " ppm", "CO2", 0, 200, 40000, 10000), new Sense("dust1", " µg/m³", "fine dust PM1", 1, 0, 5000, 1), new Sense("dust25", " µg/m³", "fine dust PM2.5", 1, 0, 5000, 1), new Sense("dust10", " µg/m³", "dust PM10", 1, 0, 5000, 1), new Sense("uv", "", "UV index", 1, 0, 30, 1),
            new Sense("distance", " m", "distance", 2, 0, 1000, 1), new Sense("voltage", " V", "voltage", 2, -1000, 1000, 0.001), new Sense("current", " A", "current", 2, -1000, 1000, 0.001), new Sense("power", " W", "power", 1, -10000, 10000, 0.001), new Sense("battery", "%", "battery", 0, 0, 100, 1) };
        public static Sense Of(string k) { return All.FirstOrDefault(z => z.Key == k); }
        public string Say(double v) { return double.IsNaN(v) ? "not known" : (Math.Abs(v) < 0.0005 ? 0 : v).ToString(Digits == 0 ? "0" : Digits == 1 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + Unit; }
    }
    // Id: the sensor ("bme280-76"), the same after every start; Part: which of several of one kind; Around: it feels the surroundings, not the inside of the device
    sealed class Felt { public string Id = "", Part = ""; public Sense Kind; public bool Around; public double Value; public string Key { get { return Id + "/" + Kind.Key + (Part == "" ? "" : "." + Part); } } }

    static class Sensors
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly object k = new object(); public const int Most = 40;
        internal static void ResetForTest() { lock (k) { chips.Clear(); others.Clear(); looks = 0; rest = 0; } Bus = Sys.I2c; Wait = Thread.Sleep; }
        static double Num(string p) { double v; return double.TryParse(Sys.Read(p).Trim(), NumberStyles.Float, C, out v) ? v : double.NaN; }
        static string Safe(string s) { s = Regex.Replace((s ?? "").Trim().ToLowerInvariant(), "[^a-z0-9_-]+", "-").Trim('-'); return s.Length > 30 ? s.Substring(0, 30) : s; }
        static string Real(string p) { try { var t = new DirectoryInfo(Cfg.Root + p).ResolveLinkTarget(true); return t == null ? p : t.FullName; } catch (IOException) { return p; } catch (UnauthorizedAccessException) { return p; } }
        static string Pin(string real) { var m = Regex.Match(real, @"/(\d+)-00([0-9a-f]{2})(/|$)"); if (m.Success) return (m.Groups[1].Value == "1" ? "" : m.Groups[1].Value + "-") + m.Groups[2].Value; m = Regex.Match(real, @"/spi(\d+)\.(\d+)(/|$)"); return m.Success ? "spi" + m.Groups[1].Value + "-" + m.Groups[2].Value : ""; }   /* where it sits: its address on the two wires (with the bus, when it isn't the one on the pins), or its place on SPI */
        static List<string> Under(string dir) { return Sys.Dirs(dir).Select(Path.GetFileName).OrderBy(z => z.Length).ThenBy(z => z, StringComparer.Ordinal).ToList(); }
        static void Put(List<Felt> l, string id, string part, string kind, double v, bool around) { var s = Sense.Of(kind); if (double.IsNaN(v) || v < s.Low || v > s.High || id == "" || l.Count >= Most) return; var f = new Felt { Id = id, Part = Safe(part), Kind = s, Value = v, Around = around }; if (!l.Any(z => z.Key == f.Key)) l.Add(f); }
        // two of the same name: the second gets a number, always in the order of where they sit
        static string Own(HashSet<string> had, string id) { if (id == "") return ""; string t = id; for (int i = 2; !had.Add(t); i++) t = id + "-" + i.ToString(C); return t; }

        public static List<Felt> Look() { lock (k) { var l = new List<Felt>(); var had = new HashSet<string>(StringComparer.Ordinal); Wire(l); Iio(l, had); Hwmon(l, had); Batteries(l); if (Cfg.Pins) Pins(l); return l; } }

        // ---------- 1-wire: the thermometers on a cable (DS18B20). 85.0 is what one says before it has measured
        static void Wire(List<Felt> l)
        {
            foreach (var d in Under("/sys/bus/w1/devices").Where(z => Regex.IsMatch(z, "^(10|22|28|3b|42)-[0-9a-f]+$")))
            {
                string s = Sys.Read("/sys/bus/w1/devices/" + d + "/temperature").Trim(); if (s == "") { var m = Regex.Match(Sys.Read("/sys/bus/w1/devices/" + d + "/w1_slave"), @"crc=[0-9a-f]+ YES[\s\S]*t=(-?\d+)"); s = m.Success ? m.Groups[1].Value : ""; }
                double v; if (double.TryParse(s, NumberStyles.Float, C, out v) && v != 85000) Put(l, d, "", "temperature", v / 1000, true);
            }
        }
        // ---------- iio: Linux's own drivers for air, light, gas and voltages
        static readonly string[,] iio = { { "temp", "temperature" }, { "humidityrelative", "humidity" }, { "pressure", "pressure" }, { "illuminance", "light" }, { "concentration_co2", "co2" }, { "massconcentration_pm1", "dust1" }, { "massconcentration_pm2p5", "dust25" }, { "massconcentration_pm10", "dust10" }, { "uvindex", "uv" }, { "distance", "distance" }, { "voltage", "voltage" }, { "current", "current" }, { "power", "power" } };
        static void Iio(List<Felt> l, HashSet<string> had)
        {
            const string at = "/sys/bus/iio/devices"; foreach (var d in Under(at).Where(z => z.StartsWith("iio:device", StringComparison.Ordinal)))
            {
                var f = Under(at + "/" + d); string name = Safe(Sys.Read(at + "/" + d + "/name")), pin = Pin(Real(at + "/" + d)); if (name == "" || f.Any(z => z.StartsWith("in_accel", StringComparison.Ordinal) || z.StartsWith("in_anglvel", StringComparison.Ordinal))) continue;   /* a motion sensor's warmth is its own */
                string id = Own(had, name + (pin == "" ? "" : "-" + pin)); bool adc = f.Any(z => z.StartsWith("in_voltage", StringComparison.Ordinal));
                foreach (var x in f)
                {
                    var m = Regex.Match(x, @"^in_(temp|humidityrelative|pressure|illuminance|concentration_co2|massconcentration_pm(?:1|2p5|10)|uvindex|distance|voltage|current|power)(\d*)((?:_[a-z]+)*?)_(input|raw)$"); if (!m.Success) continue; string kind = ""; for (int i = 0; i < iio.GetLength(0); i++) if (iio[i, 0] == m.Groups[1].Value) kind = iio[i, 1];
                    string dir = at + "/" + d + "/in_" + m.Groups[1].Value, one = dir + m.Groups[2].Value + m.Groups[3].Value; double v; if (m.Groups[4].Value == "input") v = Num(one + "_input");
                    else { if (f.Contains(Path.GetFileName(one) + "_input")) continue; Func<string, double> also = z => { double y = Num(one + z); return double.IsNaN(y) ? Num(dir + z) : y; }; double off = also("_offset"); v = (Num(one + "_raw") + (double.IsNaN(off) ? 0 : off)) * also("_scale"); }   /* no scale: nobody knows what the number means */
                    Put(l, id, m.Groups[2].Value + m.Groups[3].Value.Replace("_", ""), kind, v * Sense.Of(kind).Iio, !(adc && kind == "temperature"));
                }
            }
        }
        // ---------- hwmon: chips of the device itself, and thermometers on the two wires. The processor's own heat is in "vitals" already
        static readonly HashSet<string> known = new HashSet<string> { "cpu_thermal", "cpu-thermal", "coretemp", "k10temp", "zenpower", "acpitz", "rpi_volt", "pwmfan", "w1_slave_temp", "drivetemp" };   /* w1: read as 1-wire already. drivetemp: asking can keep a hard disk from ever going to sleep */
        static void Hwmon(List<Felt> l, HashSet<string> had)
        {
            foreach (var d in Under("/sys/class/hwmon"))
            {
                string at = "/sys/class/hwmon/" + d, name = Safe(Sys.Read(at + "/name")), pin = Pin(Real(at)); if (name == "" || known.Contains(name) || name.Contains("thermal") || Sys.Read(at + "/device/power/runtime_status").Trim() == "suspended") continue; bool pi = Sys.Read("/proc/device-tree/model") != ""; if (pi && name == "jc42") name = "mcp9808";   /* the same chip under its other name; one that sleeps isn't woken */ var f = Under(at); if (l.Any(z => z.Id == name + "-" + pin)) continue;   /* the same chip came by iio */
                bool around = pin != "" && name != "jc42" && name != "spd5118" && pi; string id = Own(had, name + (pin == "" ? "" : "-" + pin)); foreach (var x in f)
                {
                    var m = Regex.Match(x, @"^(temp|humidity|in|curr|power)(\d+)_(input|average)$"); if (!m.Success || !around && x != "temp1_input") continue; string t = m.Groups[1].Value, label = Sys.Read(at + "/" + t + m.Groups[2].Value + "_label"); double v = Num(at + "/" + x);
                    Put(l, id, around && m.Groups[2].Value != "1" ? label == "" ? m.Groups[2].Value : label : "", t == "temp" ? "temperature" : t == "in" ? "voltage" : t == "curr" ? "current" : t, v / (t == "power" ? 1e6 : 1000), around);
                }
            }
        }
        static void Batteries(List<Felt> l) { foreach (var d in Under("/sys/class/power_supply")) { string at = "/sys/class/power_supply/" + d; string t = Sys.Read(at + "/type").Trim(); if ((t == "Battery" || t == "UPS") && Sys.Read(at + "/scope").Trim() != "Device") Put(l, Safe(d), "", "battery", Num(at + "/capacity"), false); } }

        // ---------- the pins of a Raspberry Pi: the two wires (I2C 1). Only addresses where a known sensor sits are asked, a chip Linux has a driver for never,
        // and a command is only sent to something that has shown it is no output (a relay board or a servo board can sit at the same address)
        internal static Func<int, byte[], int, byte[]> Bus = Sys.I2c; internal static Action<int> Wait = Thread.Sleep;   /* address, what to write, how many to read back: null = nobody answered */
        static int looks; static double rest; sealed class Chip { public int Addr, Idle; public string Name = ""; public Func<Chip, double[]> Read; public byte[] Cal, Cal2; public int Lost; } static readonly HashSet<int> others = new HashSet<int>();   /* something else sits there: not asked again before the next start */ static readonly SortedDictionary<int, Chip> chips = new SortedDictionary<int, Chip>();   /* Read: °C, %, hPa, ppm */
        static bool Pi { get { return Sys.Read("/proc/device-tree/model").StartsWith("Raspberry Pi", StringComparison.Ordinal); } }
        // what to do so that sensors on the pins can be seen; "" = nothing
        public static string Hint { get { if (!Pi || !Cfg.Pins) return ""; bool wires = Sys.Dirs("/dev").Any(z => z.EndsWith("/i2c-1", StringComparison.Ordinal)), one = Sys.Dirs("/sys/bus/w1").Length > 0; return wires && one ? "" : "Sensors on the pins are only seen once their connection is on: sudo raspi-config, Interface Options, " + (wires ? "1-Wire" : one ? "I2C" : "I2C (or 1-Wire for thermometers on a cable)") + ", then a restart."; } }
        static void Pins(List<Felt> l)
        {
            if (!Pi || Clocks.Up() < rest) return; Func<int, bool> taken = a => Sys.Dirs("/sys/bus/i2c/devices/1-00" + a.ToString("x2", C)).Any(z => z.EndsWith("/driver", StringComparison.Ordinal)); var kinds = new[] { "temperature", "humidity", "pressure", "co2" };
            if (looks++ % 10 == 0) foreach (int a in new[] { 0x18, 0x38, 0x44, 0x45, 0x62, 0x76, 0x77 }) { if (chips.ContainsKey(a) || others.Contains(a) || taken(a)) continue; var c = Find(a); if (Sys.I2cStuck) { Sys.I2cStuck = false; rest = Clocks.Up() + 900; Program.Log("sensors: the two wires on the pins hang - next try in 15 minutes"); return; } if (c != null) { chips[a] = c; Program.Log("sensors: " + c.Name + " at 0x" + a.ToString("x2", C)); } }
            foreach (var c in chips.Values.ToList())
            {
                if (taken(c.Addr)) { chips.Remove(c.Addr); continue; } double[] v = null; try { v = c.Read(c); } catch (IndexOutOfRangeException) { } if (Sys.I2cStuck) { Sys.I2cStuck = false; rest = Clocks.Up() + 900; return; }
                if (v == null) { if (++c.Lost >= 30) chips.Remove(c.Addr); continue; } c.Lost = 0; for (int i = 0; i < v.Length; i++) Put(l, c.Name + "-" + c.Addr.ToString("x2", C), "", kinds[i], v[i], true);
            }
        }
        static byte[] Reg(int a, int reg, int n) { var b = Bus(a, new[] { (byte)reg }, n); return b != null && b.Length == n ? b : null; }
        static bool Set(int a, params byte[] b) { return Bus(a, b, 0) != null; }
        // a sensor that is told what to do by commands gives nothing (or only ones) when it is just read. What answers is something else, and gets no command
        static bool Quiet(int a) { var b = Bus(a, new byte[0], 2); return b == null || b.All(z => z == 0xFF); }
        internal static byte Crc(byte[] b, int from, int n) { int c = 0xFF; for (int i = from; i < from + n; i++) { c ^= b[i]; for (int j = 0; j < 8; j++) c = (c & 0x80) != 0 ? (c << 1 ^ 0x31) & 0xFF : c << 1; } return (byte)c; }
        static bool Sums(byte[] b) { if (b == null || b.Length % 3 != 0) return false; for (int i = 0; i < b.Length; i += 3) if (Crc(b, i, 2) != b[i + 2]) return false; return true; }
        static byte[] Ask(int a, int ms, int n, params byte[] cmd) { if (!Set(a, cmd)) return null; Wait(ms); var b = Bus(a, new byte[0], n); return b != null && b.Length == n ? b : null; }
        // factory numbers of a real sensor: none empty, and no pattern. An output board that gives the right first byte by chance fails here, before anything is written
        static bool Factory(byte[] c, params int[] words) { return c != null && c.Distinct().Count() >= 10 && words.All(i => U(c, i) != 0 && U(c, i) != 0xFFFF); }
        static Chip Not(int a) { others.Add(a); return null; }
        static Chip Find(int a)
        {
            if (a == 0x76 || a == 0x77)
            {
                var was = Bus(a, new byte[0], 1); if (was == null) return null; var id = Reg(a, 0xD0, 1); if (id == null) return null; bool bme = id[0] == 0x60; if (id[0] == 0xD0 || id[0] == 0 && was[0] < 16) { Set(a, was[0]); return Not(a); }   /* a switch between wires says back what it is told: as it was */
                var again = Reg(a, 0xD0, 1); if (again == null) return null; if (again[0] != id[0]) return Not(a);
                if (bme || id[0] == 0x56 || id[0] == 0x57 || id[0] == 0x58) { var c = Reg(a, 0x88, 26); var h = bme ? Reg(a, 0xE1, 7) : new byte[7]; if (c == null || h == null) return null; return !Factory(c, 0, 6) || bme && h.Distinct().Count() < 4 ? Not(a) : new Chip { Addr = a, Name = bme ? "bme280" : "bmp280", Cal = c, Cal2 = bme ? h : null, Read = Bme280 }; }
                if (id[0] == 0x61) { var c = Reg(a, 0x8A, 23); var h = Reg(a, 0xE1, 14); if (c == null || h == null) return null; return !Factory(c, 0, 4) || h.Distinct().Count() < 7 ? Not(a) : new Chip { Addr = a, Name = "bme680", Cal = c, Cal2 = h, Read = Bme680 }; } return Not(a);
            }
            if (a == 0x18) { var m = Reg(a, 6, 2); var d = Reg(a, 7, 2); if (m == null || d == null) return null; return m[0] == 0 && m[1] == 0x54 && d[0] == 4 ? new Chip { Addr = a, Name = "mcp9808", Read = c => { var b = Reg(c.Addr, 5, 2); if (b == null) return null; int v = (b[0] & 0x1F) << 8 | b[1]; return new[] { (v >= 4096 ? v - 8192 : v) / 16.0 }; } } : Not(a); }
            if (a == 0x44 || a == 0x45) { if (!Quiet(a)) return Not(a); if (Sums(Ask(a, 12, 6, 0xFD))) return new Chip { Addr = a, Name = "sht4x", Read = c => Sht(Ask(c.Addr, 12, 6, 0xFD), 125, -6) }; return Sums(Ask(a, 20, 6, 0x24, 0x00)) ? new Chip { Addr = a, Name = "sht3x", Read = c => Sht(Ask(c.Addr, 20, 6, 0x24, 0x00), 100, 0) } : null; }   /* the SHT4x first: for it the other's command is "heat yourself" */
            if (a == 0x38) { var b = Bus(a, new byte[0], 7); if (b == null || b.Length != 7 || (b[0] & 0x88) != 0x08 || b.All(z => z == b[0])) return null; return Aht(new Chip { Addr = a }) == null ? null : new Chip { Addr = a, Name = "aht20", Read = Aht }; }   /* seven times the same is a board with relays or keys */
            if (a == 0x62) { if (!Quiet(a)) return Not(a); if (!Sums(Ask(a, 2, 3, 0xE4, 0xB8))) return null; return new Chip { Addr = a, Name = "scd4x", Read = Scd }; } return null;
        }
        static double[] Sht(byte[] b, double by, double less) { if (!Sums(b)) return null; return new[] { -45 + 175.0 * (b[0] << 8 | b[1]) / 65535, Math.Max(0, Math.Min(100, less + by * (b[3] << 8 | b[4]) / 65535)) }; }
        static double[] Aht(Chip c) { var b = Ask(c.Addr, 85, 7, 0xAC, 0x33, 0x00); if (b == null || (b[0] & 0x80) != 0 || Crc(b, 0, 6) != b[6]) return null; double h = b[1] << 12 | b[2] << 4 | b[3] >> 4, t = (b[3] & 15) << 16 | b[4] << 8 | b[5]; return new[] { t / 1048576 * 200 - 50, h / 1048576 * 100 }; }
        // it measures by itself every five seconds once it was told to; that only happens when nobody else did
        static double[] Scd(Chip c)
        {
            var r = Ask(c.Addr, 2, 3, 0xE4, 0xB8); if (!Sums(r)) return null; if (((r[0] << 8 | r[1]) & 0x7FF) == 0) { if (++c.Idle == 3) Set(c.Addr, 0x21, 0xB1); return null; }   /* told once, never again: a program of the owner may want it otherwise */
            var b = Ask(c.Addr, 2, 9, 0xEC, 0x05); if (!Sums(b)) return null; return new[] { -45 + 175.0 * (b[3] << 8 | b[4]) / 65535, 100.0 * (b[6] << 8 | b[7]) / 65535, double.NaN, b[0] << 8 | b[1] };
        }
        static int U(byte[] b, int i) { return b[i] | b[i + 1] << 8; } static int S(byte[] b, int i) { return (short)U(b, i); }
        // Bosch's own sums (data sheets). A sensor that another program keeps running is only read; a sleeping one is woken for one measurement
        static double[] Bme280(Chip c)
        {
            var m = Reg(c.Addr, 0xF4, 1); if (m == null) return null; if ((m[0] & 3) == 0) { if (c.Cal2 != null) Set(c.Addr, 0xF2, 1); if (!Set(c.Addr, 0xF4, 0x25)) return null; Wait(15); } var b = Reg(c.Addr, 0xF7, c.Cal2 == null ? 6 : 8); if (b == null) return null; int p = b[0] << 12 | b[1] << 4 | b[2] >> 4, t = b[3] << 12 | b[4] << 4 | b[5] >> 4; if (t == 0x80000) return null;
            double fine; double temp = Bme280T(c.Cal, t, out fine); return new[] { temp, c.Cal2 == null || (b[6] << 8 | b[7]) == 0x8000 ? double.NaN : Bme280H(c.Cal[25], c.Cal2, b[6] << 8 | b[7], fine), p == 0x80000 ? double.NaN : Bme280P(c.Cal, p, fine) / 100 };
        }
        internal static double Bme280T(byte[] c, int adc, out double fine) { double a = (adc / 16384.0 - U(c, 0) / 1024.0) * S(c, 2), b = adc / 131072.0 - U(c, 0) / 8192.0; fine = a + b * b * S(c, 4); return fine / 5120; }
        internal static double Bme280P(byte[] c, int adc, double fine) { double a = fine / 2 - 64000, b = a * a * S(c, 16) / 32768; b += a * S(c, 14) * 2; b = b / 4 + S(c, 12) * 65536.0; a = (S(c, 10) * a * a / 524288 + S(c, 8) * a) / 524288; a = (1 + a / 32768) * U(c, 6); if (a == 0) return double.NaN; double p = (1048576.0 - adc - b / 4096) * 6250 / a; return p + (S(c, 22) * p * p / 2147483648 + p * S(c, 20) / 32768 + S(c, 18)) / 16; }
        internal static double Bme280H(int h1, byte[] c, int adc, double fine) { int h2 = S(c, 0), h3 = c[2], h4 = (sbyte)c[3] * 16 | c[4] & 15, h5 = (sbyte)c[5] * 16 | c[4] >> 4, h6 = (sbyte)c[6]; double h = fine - 76800; h = (adc - (h4 * 64.0 + h5 / 16384.0 * h)) * (h2 / 65536.0 * (1 + h6 / 67108864.0 * h * (1 + h3 / 67108864.0 * h))); h *= 1 - h1 * h / 524288; return Math.Max(0, Math.Min(100, h)); }
        static double[] Bme680(Chip c)
        {
            var m = Reg(c.Addr, 0x74, 1); if (m == null) return null; if ((m[0] & 3) == 0) { Set(c.Addr, 0x72, 1); if (!Set(c.Addr, 0x74, 0x25)) return null; Wait(40); } var b = Reg(c.Addr, 0x1D, 10); if (b == null || (b[0] & 0x80) == 0 && (m[0] & 3) == 0) return null;
            return Bme680(c.Cal, c.Cal2, b[2] << 12 | b[3] << 4 | b[4] >> 4, b[5] << 12 | b[6] << 4 | b[7] >> 4, b[8] << 8 | b[9]);
        }
        internal static double[] Bme680(byte[] c, byte[] e, int ap, int at, int ah)
        {
            double t1 = U(e, 8), t2 = S(c, 0), t3 = (sbyte)c[2], a = (at / 16384.0 - t1 / 1024) * t2, b = at / 131072.0 - t1 / 8192, fine = a + b * b * t3 * 16, t = fine / 5120;
            double p1 = U(c, 4), p2 = S(c, 6), p3 = (sbyte)c[8], p4 = S(c, 10), p5 = S(c, 12), p7 = (sbyte)c[14], p6 = (sbyte)c[15], p8 = S(c, 18), p9 = S(c, 20), p10 = c[22], x = fine / 2 - 64000, y = x * x * p6 / 131072; y += x * p5 * 2; y = y / 4 + p4 * 65536; x = (p3 * x * x / 16384 + p2 * x) / 524288; x = (1 + x / 32768) * p1; double p = double.NaN;
            if (x != 0) { p = (1048576.0 - ap - y / 4096) * 6250 / x; p += (p9 * p * p / 2147483648 + p * p8 / 32768 + p / 256 * (p / 256) * (p / 256) * p10 / 131072 + p7 * 128) / 16; }
            double h1 = e[2] << 4 | e[1] & 15, h2 = e[0] << 4 | e[1] >> 4, h3 = (sbyte)e[3], h4 = (sbyte)e[4], h5 = (sbyte)e[5], h6 = e[6], h7 = (sbyte)e[7], q = ah - (h1 * 16 + h3 / 2 * t), r = q * (h2 / 262144 * (1 + h4 / 16384 * t + h5 / 1048576 * t * t)), h = r + (h6 / 16384 + h7 / 2097152 * t) * r * r; return new[] { t, Math.Max(0, Math.Min(100, h)), p / 100 };
        }
    }
}
