// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// What Windows already knows and never says (1.1.9, Adeeb 19 Dec): each is a Toolbox tool that only reads - nothing is sent,
// nothing is changed, no admin:
//   fullspeed   is this PC running at full speed? cable, Wi-Fi band, screens, USB ports, memory, Battery saver
//   charger     does the battery drain while it's plugged in?
//   woke        what woke this PC, and was it at night?
//   headset     does the headset drop to phone quality in calls?
//   camuse      which apps used the camera, microphone or location last?
//   browserext  which browser extensions can read every page?
// The reading is apart from the judging, so the self-test can feed made-up answers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdeeboMeter
{
    static class PcKnows
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string[] R(int lv, string name, string val, string adv, string ev, string act) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev, act }; }
        static string F(double v, string f) { return v.ToString(f, CultureInfo.CurrentCulture); }
        static bool NoCall(Exception e) { return e is DllNotFoundException || e is EntryPointNotFoundException; }

        // ================================================================ is this PC running at full speed?
        public const string SpCable = "Network cable", SpWifi = "Wi-Fi band", SpScreen = "Screen", SpUsb = "USB port", SpRam = "Memory", SpSaver = "Battery saver", SpHeat = "Heat";   /* the Home card finds its sentence by these names */
        public static List<string[]> FullSpeed(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>();
            run.Status = L.T("Reading this PC's parts...");
            HwSpecs.Specs s = null; try { s = HwSpecs.Get(); } catch (TimeoutException) { }
            if (s != null && s.NicKind == "Cable") rows.Add(CableRow(s.NicMbps));
            if (!run.Stop) { var w = WifiBand(); if (w != null) rows.Add(w); }
            if (!run.Stop) rows.AddRange(ScreenRows(Screens()));
            if (!run.Stop) rows.AddRange(UsbRows(PcInside.Usb()));
            if (s != null) rows.Add(s.Channels == 1 && HwSpecs.IsVm(s) ? R(3, SpRam, "a virtual machine - its memory is the host PC's", "", "i") : s.Channels == 1 && HwSpecs.StickFits(s) ? R(1, SpRam, "one channel - about half the speed it could have", "A second matching stick lets the processor read both at once.", "w", "tool:ramcheck") : s.Channels <= 0 ? R(3, SpRam, "Windows doesn't say how the sticks are wired", "", "u") : R(0, SpRam, s.Channels == 1 ? (s.Soldered ? "one channel, soldered" : "one channel, no free slot") + " - as this PC was built" : s.Channels + " channels", "", "w"));
            rows.Add(SaverOn() ? R(1, SpSaver, "on - it slows this PC down on purpose", "Plug in, or turn it off in Settings.", "w", "fix:ms-settings:batterysaver") : R(0, SpSaver, "off", "", "w"));
            /* an idle PC is always cool: heat is judged only while the processor works, and the row says so */
            double cpu = m == null ? double.NaN : m.Cpu.Avg(10);
            if (!run.Stop && !double.IsNaN(cpu) && cpu >= 50) rows.Add(HeatRow(HwTools.Cpu(run)));
            else rows.Add(R(3, SpHeat, "not judged - this PC is resting", "Run this again while it's busy: an idle PC is always cool.", "i", "tool:cpuheld"));
            rows.Insert(0, FullVerdict(rows, run.Stop));
            return rows;
        }
        // the processor test's own verdict, and heat only when it names heat: on battery or in battery saver it is slower on purpose
        internal static string[] HeatRow(List<string[]> cpu)
        {
            var v = cpu.FirstOrDefault(r => r.Length > 2 && r[1] == "Verdict"); if (v == null || v[0] == "3") return R(3, SpHeat, "couldn't be measured", "", "u", "tool:cpuheld");
            if (v[0] == "0") return R(0, SpHeat, "busy now, and not held back", "", "m");
            return v[2].IndexOf("heat", StringComparison.OrdinalIgnoreCase) >= 0 ? R(1, SpHeat, v[2], "", "m", "tool:cpuheld") : R(3, SpHeat, "slower, but not by heat - " + v[2], "", "m", "tool:cpuheld");
        }
        internal static string[] FullVerdict(List<string[]> rows, bool stopped)
        {
            int slow = rows.Count(r => r[0] == "1" || r[0] == "2"), fine = rows.Count(r => r[0] == "0"), unread = rows.Count(r => r.Length > 4 && r[4] == "u");
            if (slow > 0) return R(1, "Verdict", slow + (slow == 1 ? " part is" : " parts are") + " running slower than " + (slow == 1 ? "it" : "they") + " could", "The amber rows say which, and what to do.", "i");
            if (stopped || fine == 0) return R(3, "Verdict", "couldn't read enough to say", "", "u");
            return R(0, "Verdict", "running at full speed" + (unread > 0 ? " - " + unread + " not readable" : ""), "", "i");
        }
        internal static string[] CableRow(double mbps)
        {
            if (double.IsNaN(mbps) || mbps <= 0) return R(3, SpCable, "Windows doesn't say its speed", "", "u");
            string v = mbps >= 1000 ? F(mbps / 1000, "0.#") + " Gb/s" : F(mbps, "0") + " Mb/s";
            return mbps <= 100 ? R(1, SpCable, "linked at " + v + " - most do 1 Gb/s", "Often the cable: one damaged pair is enough. Or the port: some routers, switches and adapters can't go faster. Try another cable (Cat 5e or better), then another port.", "w", "link") : R(0, SpCable, "linked at " + v, "", "w");
        }
        static string[] WifiBand()
        {
            WlanApi.Now now; int rc = WlanApi.Current(out now);
            if (rc == 5) return R(3, SpWifi, "hidden by Windows - location is off", LocationHint, "u", LocationFix);
            if (rc != 0 || now == null || now.State != "connected") return null;
            string err; return BandRow(now, WlanApi.List(false, out err));
        }
        public const string LocationHint = "Settings > Privacy & security > Location: turn on Location services and \"Let desktop apps access your location\". If the switch is grey, your company controls it.", LocationFix = "fix:ms-settings:privacy-location";
        // on 2.4 GHz while the same network is heard well enough on 5 or 6 GHz
        internal static string[] BandRow(WlanApi.Now now, List<WlanApi.Bss> air)
        {
            var me = air.FirstOrDefault(b => string.Equals(b.Bssid, now.Bssid, StringComparison.OrdinalIgnoreCase));
            string band = me != null ? me.Band : ""; int ch; if (band == "" && int.TryParse(now.Channel, NumberStyles.None, CultureInfo.InvariantCulture, out ch) && ch >= 1 && ch <= 14) band = "2.4 GHz";   /* 6 GHz reuses the low numbers, but then the access point is in the list */
            if (band == "") return R(3, SpWifi, "Windows doesn't say which band", "", "u");
            if (!band.StartsWith("2.4", StringComparison.Ordinal)) return R(0, SpWifi, band, "", "w");
            var better = now.Ssid == "" ? null : air.Where(b => b.Ssid == now.Ssid && !b.Band.StartsWith("2.4", StringComparison.Ordinal) && b.Band != "" && b.Rssi >= -67).OrderByDescending(b => b.Rssi).FirstOrDefault();
            // your own access point missing from the list, or not one faster network in it: the look around failed, or this adapter hears 2.4 GHz only
            if (better == null && (me == null || now.Ssid == "" || !air.Any(b => b.Band != "" && !b.Band.StartsWith("2.4", StringComparison.Ordinal)))) return R(3, SpWifi, "2.4 GHz - couldn't see the other bands", "", "u");
            return better == null ? R(0, SpWifi, "2.4 GHz - the faster bands aren't strong enough here", "", "w")
                : R(1, SpWifi, "on 2.4 GHz, but the same network is strong on " + better.Band + " (" + better.Rssi + " dBm)", "Turn Wi-Fi off and on. If it keeps coming back to 2.4 GHz: Device Manager > your Wi-Fi adapter > Advanced > Preferred band.", "w", "link");
        }

        // ---------- screens: the refresh rate in use against the best one offered at the same size
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE { public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString; public int StateFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName; public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput; public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName; public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string dev, int i, ref DISPLAY_DEVICE d, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string dev, int mode, ref DEVMODE m);
        internal sealed class ScreenMode { public string Name = ""; public int W, H, Hz, MaxHz; }
        static List<ScreenMode> Screens()
        {
            var l = new List<ScreenMode>();
            try
            {
                for (int i = 0; i < 16; i++)
                {
                    var d = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) }; if (!EnumDisplayDevicesW(null, i, ref d, 0)) break;
                    if ((d.StateFlags & 1) == 0) continue;   /* not part of the desktop */
                    var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) }; if (!EnumDisplaySettingsW(d.DeviceName, -1, ref cur)) continue;
                    var s = new ScreenMode { W = cur.dmPelsWidth, H = cur.dmPelsHeight, Hz = cur.dmDisplayFrequency, MaxHz = cur.dmDisplayFrequency };
                    for (int k = 0; k < 4000; k++)
                    {
                        var o = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) }; if (!EnumDisplaySettingsW(d.DeviceName, k, ref o)) break;
                        if (o.dmPelsWidth == s.W && o.dmPelsHeight == s.H && o.dmBitsPerPel == cur.dmBitsPerPel && (o.dmDisplayFlags & 2) == 0) s.MaxHz = Math.Max(s.MaxHz, o.dmDisplayFrequency);   /* interlaced left out */
                    }
                    var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) }; if (EnumDisplayDevicesW(d.DeviceName, 0, ref mon, 0)) s.Name = mon.DeviceString ?? "";
                    l.Add(s);
                }
            }
            catch (Exception e) { if (!NoCall(e)) throw; }
            return l;
        }
        internal static List<string[]> ScreenRows(List<ScreenMode> screens)
        {
            var rows = new List<string[]>(); int n = 0;
            foreach (var s in screens)
            {
                n++; string name = screens.Count > 1 ? SpScreen + " " + n : SpScreen; string size = s.W + " x " + s.H;
                if (s.Hz <= 1) { rows.Add(R(3, name, size + " - Windows uses its default rate", "", "u")); continue; }
                rows.Add(s.MaxHz > s.Hz + 5 ? R(1, name, "at " + s.Hz + " Hz, but it can do " + s.MaxHz + " Hz", "Settings > Display > Advanced display > Choose a refresh rate. On a laptop, a lower rate saves battery - that may be on purpose.", "w", "fix:ms-settings:display-advanced") : R(0, name, size + " at " + s.Hz + " Hz", "", "w"));
            }
            return rows;
        }
        // the USB tree already says which device sits in a port slower than itself (PcInside.SlowPort)
        internal static List<string[]> UsbRows(List<string[]> tree)
        {
            var slow = tree.Where(r => r.Length > 2 && r[2].Contains(PcInside.SlowPort)).ToList();
            if (slow.Count == 0) return new List<string[]> { tree.Any(r => r.Length > 2 && r[2].StartsWith("USB ", StringComparison.Ordinal)) ? tree.Any(r => r.Length > 4 && r[4] == "u") ? R(3, SpUsb, "every device that was read has the speed it can use - a controller or hub wouldn't answer", "", "u") : R(0, SpUsb, "every device has the speed it can use", "", "w") : R(3, SpUsb, "Windows didn't list the devices", "", "u") };
            return slow.Select(r => R(1, SpUsb, Regex.Replace(r[1].Trim(), @"^Port \d+: ", "") + " is in a slow port or on a slow cable", "It can do USB 3 (10 times faster). Use a blue or SS-marked port, plugged straight into the PC, with its own cable.", "w", "tool:usbtree")).ToList();
        }
        internal static bool SaverOn() { try { Native.SYSTEM_POWER_STATUS ps; return Native.GetSystemPowerStatus(out ps) && ps.SystemStatusFlag == 1; } catch (Exception e) { if (!NoCall(e)) throw; return false; } }

        // ================================================================ is the charger too weak?
        // Two ways: now (the battery's own meter, five readings), and while you worked: ChargeWatch looks once a minute and
        // keeps the last time the charge fell a lot while plugged in.
        static string ChargeFile { get { return Path.Combine(Program.DataDir, "charger.txt"); } }
        static DateTime cwSince = DateTime.MinValue; static int cwFrom = -1, cwLast = -1;
        public static void ChargeWatch()
        {
            Native.SYSTEM_POWER_STATUS ps; try { if (!Native.GetSystemPowerStatus(out ps)) return; } catch (Exception e) { if (!NoCall(e)) throw; return; }
            int pct = ps.BatteryLifePercent; if (ps.ACLineStatus != 1 || pct > 100) { cwFrom = -1; return; }
            if (cwFrom < 0 || pct > cwLast) { cwFrom = pct; cwSince = DateTime.Now; }   /* charging again: the count starts over */
            cwLast = pct;
            if (!Drained(cwFrom, pct, (DateTime.Now - cwSince).TotalHours)) return;
            try { SafeFile.WriteText(ChargeFile, string.Join("\t", new[] { DateTime.Now.ToString("o", CultureInfo.InvariantCulture), cwFrom.ToString(CultureInfo.InvariantCulture), pct.ToString(CultureInfo.InvariantCulture), ((int)(DateTime.Now - cwSince).TotalMinutes).ToString(CultureInfo.InvariantCulture) })); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("charger: " + e.Message); }
            cwFrom = -1;   /* written once a fall, not once a minute */
        }
        // 8% or more in under 4 hours, ending below 70%: a laptop set to stop at 80% drifts down from 100 on purpose
        internal static bool Drained(int from, int to, double hours) { return from - to >= 8 && to < 70 && hours > 0 && hours <= 4; }
        public static List<string[]> Charger(Toolkit.Run run)
        {
            Native.SYSTEM_POWER_STATUS ps;
            try { if (!Native.GetSystemPowerStatus(out ps)) return One(R(3, "Charger", "Windows didn't answer", "", "u")); } catch (Exception e) { if (!NoCall(e)) throw; return One(R(3, "Charger", "not readable here", "", "u")); }
            if ((ps.BatteryFlag & 128) != 0) return One(R(3, "Charger", "this PC has no battery", "", "w"));
            string[] kept = null; try { if (File.Exists(ChargeFile)) kept = File.ReadAllText(ChargeFile).Split('\t'); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            var rates = new List<double>();
            if (ps.ACLineStatus == 1) for (int i = 0; i < 5 && !run.Stop; i++) { run.Status = L.T("Reading the battery's own meter..."); double r = Drain(); if (!double.IsNaN(r)) rates.Add(r); if (i < 4) System.Threading.Thread.Sleep(1500); }
            return ChargerRows(ps.ACLineStatus == 1, ps.BatteryLifePercent, rates, kept, DateTime.Now);
        }
        static List<string[]> One(string[] r) { return new List<string[]> { r }; }
        const string ChargerHelp = "Use the charger that came with this PC, or one with at least the same watts. On USB-C the cable matters too: many carry only 60 W.";
        // rates: watts leaving the battery (0 = none) at each reading
        internal static List<string[]> ChargerRows(bool plugged, int pct, List<double> rates, string[] kept, DateTime now)
        {
            var rows = new List<string[]>(); DateTime at; int from, to, mins; bool past = false;
            if (kept != null && kept.Length >= 4 && DateTime.TryParse(kept[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at) && (now - at).TotalDays >= 0 && (now - at).TotalDays <= 30
                && int.TryParse(kept[1], NumberStyles.None, CultureInfo.InvariantCulture, out from) && int.TryParse(kept[2], NumberStyles.None, CultureInfo.InvariantCulture, out to) && int.TryParse(kept[3], NumberStyles.None, CultureInfo.InvariantCulture, out mins))
            { past = true; rows.Add(R(1, "While plugged in", "the battery fell from " + from + "% to " + to + "% in " + mins + " min on " + Day(at, DateTime.Now), "", "m")); }
            bool losing = rates.Count >= 3 && rates.All(r => r > 1), draining = losing && pct < 70;   /* from 70% up a laptop may be going down to its charge limit on purpose (Drained) */
            if (!plugged) rows.Add(R(3, "Right now", "on battery - plug in and run this again", "", "i"));
            else if (rates.Count < 3) rows.Add(R(3, "Right now", "the battery's meter didn't answer", "", "u"));
            else if (losing && !draining) rows.Add(R(3, "Right now", "plugged in, using " + F(rates.Average(), "0.#") + " W from the battery at " + pct + "%", "Many laptops do this on purpose to stay at a charge limit. Run this again below 70% to be sure.", "m"));
            else rows.Add(draining ? R(1, "Right now", "plugged in, yet losing " + F(rates.Average(), "0.#") + " W at " + pct + "%", "", "m") : R(0, "Right now", "plugged in, and the battery isn't draining", "", "m"));
            bool weak = draining || past && (!plugged || rates.Count < 3);
            rows.Insert(0, past && !weak ? R(1, "Verdict", losing ? "it couldn't keep up once in the last 30 days; not clear right now" : "keeping up now, but it couldn't once in the last 30 days", "If it happens again: " + ChargerHelp, "i") : weak ? R(1, "Verdict", "the charger or its cable can't keep up", ChargerHelp, "i") : !plugged || rates.Count < 3 || losing ? R(3, "Verdict", "no sign of a weak charger so far", "AdeeboMeter also notices it while you work.", "i") : R(0, "Verdict", "the charger keeps up", "", "i"));
            return rows;
        }
        static double Drain()
        {
            try
            {
                double w = double.NaN;
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\wmi", new ConnectionOptions { Timeout = TimeSpan.FromSeconds(5) }), new ObjectQuery("SELECT Discharging, DischargeRate FROM BatteryStatus"), new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(5), ReturnImmediately = true, Rewindable = false }))
                    using (var wmiSet1 = s.Get()) foreach (ManagementBaseObject o in wmiSet1) using (o) { bool d = o["Discharging"] is bool && (bool)o["Discharging"]; double mw = o["DischargeRate"] == null ? 0 : Convert.ToDouble(o["DischargeRate"], CultureInfo.InvariantCulture); w = (double.IsNaN(w) ? 0 : w) + (d && mw > 0 ? mw / 1000 : 0); }
                return w;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return double.NaN; }
        }

        // ================================================================ what woke this PC?
        // Windows writes one Power-Troubleshooter event per wake-up (when it slept, when it woke, what woke it).
        internal sealed class Wake { public DateTime Slept, Woke; public int Type; public string Text = "", By = ""; public bool You; }   /* Text: what Windows named; You: a key, the lid, the power button, a finger - and By says which */
        public static List<string[]> Woke()
        {
            var l = new List<Wake>(); var out507 = new List<Wake>(); bool modern = false;
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and (EventID=1) and TimeCreated[timediff(@SystemTime) <= 1209600000]]]") { ReverseDirection = true };
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q)) for (int i = 0; i < 200; i++) using (var e = r.ReadEvent(TimeSpan.FromSeconds(10))) { if (e == null) break; var w = ParseWake(e.ToXml()); if (w != null) l.Add(w); }
                {
                    var q2 = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=507) and TimeCreated[timediff(@SystemTime) <= 1209600000]]]");
                    using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q2)) for (int i = 0; i < 1000; i++) using (var e = r.ReadEvent(TimeSpan.FromSeconds(10))) { if (e == null) break; modern = true; var w = e.TimeCreated == null ? null : ParseExit(e.ToXml(), e.TimeCreated.Value); if (w != null) out507.Add(w); }
                }
            }
            catch (Exception e) { if (!(e is System.Diagnostics.Eventing.Reader.EventLogException || e is UnauthorizedAccessException || e is PlatformNotSupportedException || e is NotImplementedException)) throw; return One(R(3, "Wake-ups", "Windows' log couldn't be read", "", "u")); }
            return WakeRows(Merge(l, out507), modern);
        }
        // leaving modern standby (Kernel-Power 507) says what you touched; the other reasons are Windows' own short naps, not wake-ups
        internal static Wake ParseExit(string xml, DateTime at)
        {
            var c = Regex.Match(xml ?? "", @"<Data Name=['""]Reason['""]>(\d+)</Data>"); int code; if (!c.Success || !int.TryParse(c.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out code)) return null;
            string by = code == 1 ? "the power button" : code == 15 ? "the lid" : code == 31 ? "the keyboard" : code == 32 ? "the mouse" : code == 33 ? "the touchpad" : code == 44 ? "the fingerprint reader" : ""; if (by == "") return null;
            var d = Regex.Match(xml, @"<Data Name=['""]DurationInUs['""]>(\d+)</Data>"); double us; var w = new Wake { Woke = at, By = by, You = true };
            if (d.Success && double.TryParse(d.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out us) && us > 0 && us < 30 * 86400e6) w.Slept = at.AddMilliseconds(-us / 1000); return w;
        }
        // one wake-up can be in both lists: the named device stays, and what you touched is added to it. Only a scheduled task keeps
        // its own verdict: it woke the PC, whoever came after
        internal static List<Wake> Merge(List<Wake> l, List<Wake> exits)
        {
            foreach (var x in exits)
            {
                var same = l.FirstOrDefault(w => !w.You && Math.Abs((w.Woke - x.Woke).TotalSeconds) <= 10);
                if (same == null) l.Add(x); else if (same.Type != 6) { same.By = x.By; same.You = true; }
            }
            return l;
        }
        internal static Wake ParseWake(string xml)
        {
            var w = new Wake(); var d = new Dictionary<string, string>(StringComparer.Ordinal); string v;
            foreach (Match n in Regex.Matches(xml ?? "", @"<Data Name=['""](\w+)['""]>([^<]*)</Data>")) d[n.Groups[1].Value] = System.Net.WebUtility.HtmlDecode(n.Groups[2].Value);   /* Windows writes these flat; the build has no System.Xml */
            if (!d.TryGetValue("WakeTime", out v) || !DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out w.Woke)) return null;
            w.Woke = w.Woke.ToLocalTime(); if (d.TryGetValue("SleepTime", out v) && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out w.Slept)) w.Slept = w.Slept.ToLocalTime();
            if (d.TryGetValue("WakeSourceType", out v)) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out w.Type);
            if (d.TryGetValue("WakeSourceText", out v)) w.Text = Program.Plain(v).Trim(); return w;
        }
        // the source in plain words: Windows' own text when it names a device or a task
        internal static string WakeBy(Wake w) { return w.You && w.By != "" ? w.By + (w.Text != "" && !InputLike(w.Text) ? " (Windows also names " + Draw.Trunc(w.Text, 70) + ")" : "") : w.Type == 1 || w.Type != 6 && LidLike(w.Text) ? "the power button or lid" : w.Type == 6 ? "a scheduled task" + (w.Text != "" ? ": " + Draw.Trunc(w.Text, 90) : "") : w.Text != "" ? Draw.Trunc(w.Text, 90) : "Windows didn't record what"; }
        // a mouse, a keyboard, or the USB hub one is plugged into: someone may have touched it, and Windows doesn't say. Never "by itself"
        static readonly Regex inputLike = new Regex(@"mouse|keyboard|touch\s?(pad|screen)|trackpad|trackpoint|\bHID\b|fingerprint|USB.*(hub|host controller)|hub.*USB|USB (Input|Composite) Device|USB Receiver|(concentrat?eur|concentrador|集线器|হাব|موزع).*USB|USB.*(concentrat?eur|concentrador|集线器|হাব|موزع)|souris|clavier|pavé tactile|rat[oó]n|teclado|panel táctil|ماوس|لوحة (ال)?مفاتيح|মাউস|কীবোর্ড|鼠标|键盘|触摸板", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static bool InputLike(string device) { return inputLike.IsMatch(device ?? ""); }
        // the lid, the power or the sleep button as Windows names the device ("ACPI Lid"): only a person does that
        static readonly Regex lidLike = new Regex(@"ACPI.*(lid|button|couvercle|bouton|tapa|bot[oó]n|غطاء|زر|ঢাকনা|বোতাম|盖|按钮)|(couvercle|bouton|tapa|bot[oó]n|غطاء|زر|ঢাকনা|বোতাম|盖|按钮).*ACPI", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static bool LidLike(string device) { return lidLike.IsMatch(device ?? ""); }
        static bool Night(DateTime t) { return t.Hour >= 23 || t.Hour < 6; }
        internal static List<string[]> WakeRows(List<Wake> l, bool modern)
        {
            if (l.Count == 0) return One(modern ? R(3, "Wake-ups", "no key, lid or button woke it in 14 days - this PC naps lightly (modern standby), and Windows logs little else", "In Terminal (Admin), powercfg /sleepstudy makes Windows' own report.", "i") : R(3, "Wake-ups", "none logged in 14 days", "", "w"));
            var rows = new List<string[]>(); var c = CultureInfo.CurrentCulture;
            var odd = l.Where(w => Night(w.Woke) && w.Type != 1 && !w.You && (w.Type == 6 || !LidLike(w.Text))).ToList();   /* the button is someone, not a mystery */
            // 22 Dec (numbers): a wake-up Windows gave no cause for may have been you - it is not "by itself", and not an alarm
            int unknown = odd.RemoveAll(w => w.Type != 6 && w.Text == ""); int touched = odd.RemoveAll(w => w.Type != 6 && InputLike(w.Text)); Func<int, string> times = n => n + (n == 1 ? " time" : " times") + " at night ";
            string also = string.Join(" · ", new[] { touched == 0 ? "" : times(touched) + "by a mouse, keyboard or USB hub", unknown == 0 ? "" : times(unknown) + "with no cause recorded" }.Where(z => z != ""));
            string top = odd.Count == 0 ? "" : odd.GroupBy(WakeBy).OrderByDescending(g => g.Count()).First().Key;
            rows.Add(odd.Count == 0 && also != "" ? R(3, "Verdict", "woke " + also, touched > 0 ? "It could have been you: Windows doesn't say if someone touched it. If nobody did, untick \"Allow this device to wake the computer\" for it in Device Manager." : "Windows didn't record what woke it - it could have been you. The list below says when.", "w")
                : odd.Count == 0 ? R(0, "Verdict", l.Any(w => Night(w.Woke)) ? "only you woke it at night in 14 days" : "nothing woke it at night in 14 days", "", "w") : R(1, "Verdict", "woke " + odd.Count + (odd.Count == 1 ? " time" : " times") + " at night by itself - " + (odd.Count == 1 ? "" : "mostly ") + top + (also == "" ? "" : " · " + also),
                top.StartsWith("a scheduled task", StringComparison.Ordinal) ? "Settings > Power > Edit plan settings > Change advanced power settings > Sleep > Allow wake timers: Disable." : "Device Manager > that device > Power Management: untick \"Allow this device to wake the computer\".", "w"));
            foreach (var w in l.OrderByDescending(w => w.Woke).Take(30)) rows.Add(R(Night(w.Woke) && odd.Contains(w) ? 1 : 3, PcKnows.Fmt(w.Woke, "ddd d MMM HH:mm"), WakeBy(w), w.Slept > DateTime.MinValue && w.Woke > w.Slept ? "asleep for " + Span(w.Woke - w.Slept) : "", "w"));
            return rows;
        }
        static string Span(TimeSpan t) { return t.TotalHours >= 1 ? F(Math.Floor(t.TotalHours), "0") + " h " + t.Minutes + " min" : Math.Max(1, (int)t.TotalMinutes) + " min"; }

        // ================================================================ does the headset drop to phone quality in calls?
        // A classic Bluetooth headset can't play good sound and record at once: when its microphone opens, Windows switches it
        // to the hands-free profile (8 or 16 kHz). Read from Windows' audio list; nothing is recorded or played.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, out IntPtr o); [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store); }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out PROPERTYKEY k); [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v); }
        [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid Fmt; public int Pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public short vt, r1, r2, r3; public IntPtr p, p2; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);
        static readonly Guid DevKey = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), FormatKey = new Guid("f19f064d-082c-4e27-bc73-6882a1bb8e4c");
        internal sealed class Mic { public string Name = "", Bus = ""; public int Hz; }
        // the microphone apps use for calls (the default communications one); null: none, or not readable
        internal static Mic CallMic()
        {
            object en = null; IMMDevice dev = null; IPropertyStore st = null;
            try
            {
                en = new MMDeviceEnumerator(); if (((IMMDeviceEnumerator)en).GetDefaultAudioEndpoint(1 /*capture*/, 2 /*communications*/, out dev) != 0 || dev == null) return null;
                if (dev.OpenPropertyStore(0, out st) != 0 || st == null) return null;
                var m = new Mic { Name = Program.Plain(Prop(st, DevKey, 14)), Bus = Prop(st, DevKey, 24) };
                var k = new PROPERTYKEY { Fmt = FormatKey, Pid = 0 }; PROPVARIANT v;
                if (st.GetValue(ref k, out v) == 0) try { if (v.vt == 65 /*VT_BLOB*/ && (int)v.p.ToInt64() >= 8 && v.p2 != IntPtr.Zero) m.Hz = Marshal.ReadInt32(v.p2, 4); } finally { PropVariantClear(ref v); }   /* WAVEFORMATEX.nSamplesPerSec */
                return m;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("call mic: " + e.Message); return null; }
            finally { foreach (var o in new object[] { st, dev, en }) if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
        }
        static string Prop(IPropertyStore st, Guid fmt, int pid)
        {
            var k = new PROPERTYKEY { Fmt = fmt, Pid = pid }; PROPVARIANT v; if (st.GetValue(ref k, out v) != 0) return "";
            try { return v.vt == 31 /*VT_LPWSTR*/ ? Marshal.PtrToStringUni(v.p) ?? "" : ""; } finally { PropVariantClear(ref v); }
        }
        internal static bool PhoneQuality(Mic m) { return m != null && (m.Bus.IndexOf("BTHHFENUM", StringComparison.OrdinalIgnoreCase) >= 0 || m.Name.IndexOf("Hands-Free", StringComparison.OrdinalIgnoreCase) >= 0 || m.Bus.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) && m.Hz > 0 && m.Hz <= 16000); }
        public const string HeadsetHelp = "In the call app's audio settings, keep the headset as the speaker but pick the laptop's own microphone. The sound comes back at once.";
        public static List<string[]> Headset() { return HeadsetRows(CallMic(), Uses("microphone").FirstOrDefault(u => u.Now)); }
        internal static List<string[]> HeadsetRows(Mic m, Use inUse)
        {
            if (m == null) return One(R(3, "Microphone for calls", "none set, or Windows didn't answer", "", "u"));
            var rows = new List<string[]>(); string hz = m.Hz > 0 ? " - " + F(m.Hz / 1000.0, "0.#") + " kHz" : "";
            if (PhoneQuality(m)) rows.Add(inUse != null ? R(1, "Verdict", "your headset is at phone quality right now - " + inUse.App + " has its microphone open", HeadsetHelp, "w", "fix:ms-settings:sound") : R(1, "Verdict", "your headset will drop to phone quality in a call", "Bluetooth can't carry good sound and its microphone at the same time. " + HeadsetHelp, "w", "fix:ms-settings:sound"));
            else rows.Add(R(0, "Verdict", "calls use a microphone that doesn't lower your sound", "", "w"));
            rows.Add(R(3, "Microphone for calls", m.Name + hz, "", "w"));
            return rows;
        }

        // ================================================================ who used the camera, microphone or location?
        // Windows keeps the last time each app used them (the list behind Settings > Privacy). Only times - never what was seen,
        // heard or where.
        internal sealed class Use { public string What = "", App = ""; public DateTime At, Start, Stop; public bool Now; }   /* Start, Stop: the last use (1.1.9 My Security keeps each one) */
        const string Consent = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        internal static List<Use> Uses(string what)
        {
            var l = new List<Use>();
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                try
                {
                    using (var k = hive.OpenSubKey(Consent + what))
                    {
                        if (k == null) continue;
                        foreach (var n in k.GetSubKeyNames())
                            if (n == "NonPackaged") { using (var np = k.OpenSubKey(n)) if (np != null) foreach (var e in np.GetSubKeyNames()) using (var ek = np.OpenSubKey(e)) AddUse(l, what, e, true, ek); }
                            else using (var pk = k.OpenSubKey(n)) AddUse(l, what, n, false, pk);
                    }
                }
                catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; }
            /* one line per app: a program updated into a new folder is still the same app */
            return l.GroupBy(u => u.App, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(u => u.Now).ThenByDescending(u => u.At).First()).OrderByDescending(u => u.Now).ThenByDescending(u => u.At).ToList();
        }
        static void AddUse(List<Use> l, string what, string key, bool path, RegistryKey k)
        {
            if (k == null) return; object a = k.GetValue("LastUsedTimeStart"), b = k.GetValue("LastUsedTimeStop");
            var u = UseOf(what, key, path, a is long ? (long)a : 0, b is long ? (long)b : -1); if (u != null) l.Add(u);
        }
        internal static Use UseOf(string what, string key, bool path, long start, long stop)
        {
            if (start <= 0) return null; DateTime at; try { at = DateTime.FromFileTimeUtc(stop > start ? stop : start).ToLocalTime(); } catch (ArgumentOutOfRangeException) { return null; }
            DateTime st = at, sp = DateTime.MinValue; try { st = DateTime.FromFileTimeUtc(start).ToLocalTime(); if (stop > start) sp = DateTime.FromFileTimeUtc(stop).ToLocalTime(); } catch (ArgumentOutOfRangeException) { }
            return new Use { What = what, App = AppOf(key, path), At = at, Start = st, Stop = sp, Now = stop == 0 };
        }
        // "C:#Program Files#Zoom#bin#Zoom.exe" -> Zoom · "Microsoft.WindowsCamera_8wekyb3d8bbwe" -> Windows Camera
        internal static string AppOf(string key, bool path)
        {
            if (path) { int i = key.LastIndexOf('#'); return SectionSay.AppName(Program.Plain(i >= 0 ? key.Substring(i + 1) : key)); }
            string n = key; int us = n.IndexOf('_'); if (us > 0) n = n.Substring(0, us); int dot = n.LastIndexOf('.'); if (dot >= 0 && dot < n.Length - 1) n = n.Substring(dot + 1);
            return n == "MSTeams" ? "Teams" : Regex.Replace(n, "(?<=[a-z])(?=[A-Z])", " ");
        }
        public static readonly string[][] Senses = { new[] { "webcam", "Camera", "camera" }, new[] { "microphone", "Microphone", "mic" }, new[] { "location", "Location", "pin" } };   /* Windows' name, ours, the icon */
        public static List<string[]> CamUse()
        {
            var rows = new List<string[]>(); int any = 0;
            foreach (var s in Senses)
            {
                var l = Uses(s[0]); any += l.Count; rows.Add(R(-1, s[1].ToUpperInvariant(), l.Count == 0 ? "no app on record" : l.Count + (l.Count == 1 ? " app" : " apps"), "", "w"));
                foreach (var u in l.Take(12)) rows.Add(R(3, u.App, u.Now ? "using it now" : "last used " + When(u.At, DateTime.Now), "", "w"));
            }
            rows.Insert(0, any == 0 ? R(3, "Camera, microphone, location", "Windows keeps no record here", "", "u") : R(3, "Camera, microphone, location", "the last time each app used them", "Don't know an app? Turn it off in Settings > Privacy & security.", "w", "fix:ms-settings:privacy-webcam"));
            return rows;
        }
        // 22 Dec: "Nov 25" was 2022 - a date from another year always says which
        internal static string Day(DateTime t, DateTime now) { return t.ToString(Draw.Loc(t.Year == now.Year ? "d MMM" : "d MMM yyyy"), CultureInfo.CurrentCulture); }
        internal static string Fmt(DateTime t, string f) { return t.ToString(Draw.Loc(t.Year == DateTime.Now.Year ? f : f.Replace("MMM", "MMM yyyy")), CultureInfo.CurrentCulture); }
        internal static string When(DateTime t, DateTime now) { string hm = t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture); return t.Date == now.Date ? L.T("today") + " " + hm : t.Date == now.Date.AddDays(-1) ? L.T("yesterday") + " " + hm : Day(t, now); }

        // ================================================================ what can browser extensions read?
        // Only each extension's own description file is read - never history, passwords, cookies or pages.
        internal sealed class Ext { public string Browser = "", Name = "", Id = ""; public bool AllPages, Off; }
        static readonly string[][] Chromes = { new[] { "Chrome", @"Google\Chrome\User Data" }, new[] { "Edge", @"Microsoft\Edge\User Data" }, new[] { "Brave", @"BraveSoftware\Brave-Browser\User Data" }, new[] { "Vivaldi", @"Vivaldi\User Data" } };
        static readonly HashSet<string> BuiltIn = new HashSet<string> { "nmmhkkegccagdldgiimedpiccmgmieda" };   /* the Chrome store's own payment part: every Chrome has it and nobody installed it */
        // what the browser itself lists for a profile: id -> turned off. Its own parts are left out. null: not readable
        internal static Dictionary<string, bool> Listed(string prefs, string secure)
        {
            Dictionary<string, bool> r = null;
            foreach (var t in new[] { prefs, secure })
            {
                object o = t == null ? null : Json.Parse(t); foreach (var key in new[] { "extensions", "settings" }) { var d = o as Dictionary<string, object>; o = d != null && d.ContainsKey(key) ? d[key] : null; }
                var all = o as Dictionary<string, object>; if (all == null || all.Count == 0) continue; if (r == null) r = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (var kv in all)
                {
                    var x = kv.Value as Dictionary<string, object>; object v; if (x == null || !x.TryGetValue("location", out v) || !(v is double)) continue; int loc = (int)(double)v; if (loc == 5 || loc == 10) continue;
                    bool off = x.TryGetValue("state", out v) && v is double && (double)v == 0; if (x.TryGetValue("disable_reasons", out v)) off |= v is double && (double)v != 0 || v is List<object> && ((List<object>)v).Count > 0;
                    r[kv.Key] = off;
                }
            }
            return r != null && r.Count == 0 ? null : r;
        }
        internal static int Count(string browser) { bool found; int unread; return AllExts(out found, out unread).Count(e => e.Browser == browser && !e.Off); }
        public static List<string[]> Extensions() { bool found; int unread; var l = AllExts(out found, out unread); return ExtRows(l, found, unread); }
        static List<Ext> AllExts(out bool found, out int unread)
        {
            var l = new List<Ext>(); found = false; unread = 0; string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach (var b in Chromes)
            {
                string root = Path.Combine(local, b[1]); if (!Directory.Exists(root)) continue; found = true;
                foreach (var prof in Dirs(root).Where(d => { string n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal); }))
                {
                    var listed = Listed(Small(Path.Combine(prof, "Preferences")), Small(Path.Combine(prof, "Secure Preferences")));
                    foreach (var idDir in Dirs(Path.Combine(prof, "Extensions")))
                    {
                        string id = Path.GetFileName(idDir); if (BuiltIn.Contains(id) || id == "Temp" || listed != null && !listed.ContainsKey(id)) continue;   /* a folder the browser no longer lists is a leftover */
                        string ver, man = Newest(idDir, out ver); if (ver == null) continue; if (man == null) { unread++; continue; }
                        var e = ChromeExt(b[0], id, man, loc => Small(Path.Combine(Path.Combine(Path.Combine(ver, "_locales"), loc), "messages.json"))); if (e != null) { bool off; e.Off = listed != null && listed.TryGetValue(id, out off) && off; l.Add(e); }
                    }
                }
            }
            string ff = Path.Combine(roam, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff)) { found = true; foreach (var p in Dirs(ff)) { var t = Small(Path.Combine(p, "extensions.json")); if (t != null) l.AddRange(FirefoxExts(t)); else if (Dirs(Path.Combine(p, "extensions")).Length > 0) unread++; } }
            return l.GroupBy(e => e.Browser + "|" + e.Id).Select(g => g.OrderBy(e => e.Off).First()).ToList();
        }
        /* the newest version folder that can be read: 22 Dec, the newest one was half-written (or already emptied) for 4 of 9 and they were left out without a word */
        internal static string Newest(string idDir, out string ver)
        {
            var all = Dirs(idDir).OrderByDescending(d => { try { return Directory.GetLastWriteTimeUtc(d); } catch (IOException) { return DateTime.MinValue; } }).ToList(); ver = all.FirstOrDefault();
            foreach (var d in all) { var m = Small(Path.Combine(d, "manifest.json")); if (m != null && Json.Parse(m) is Dictionary<string, object>) { ver = d; return m; } }
            return null;
        }
        static string[] Dirs(string p) { try { return Directory.Exists(p) ? Directory.GetDirectories(p) : new string[0]; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return new string[0]; } }
        static string Small(string p)
        {
            try { var fi = new FileInfo(p); if (!fi.Exists || fi.Length > 4 << 20) return null; using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) return r.ReadToEnd(); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; return null; }
        }
        static string Str(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as string ?? "" : ""; }
        static List<string> Strs(Dictionary<string, object> d, string k) { object o; var l = d != null && d.TryGetValue(k, out o) ? o as List<object> : null; return l == null ? new List<string>() : l.OfType<string>().ToList(); }
        internal static bool EveryPage(IEnumerable<string> hosts) { return hosts.Any(h => h == "<all_urls>" || Regex.IsMatch(h, @"^(\*|https?|http\*)://(\*|\*\.\*)/")); }
        internal static Ext ChromeExt(string browser, string id, string manifest, Func<string, string> messages)
        {
            var d = Json.Parse(manifest) as Dictionary<string, object>; if (d == null || d.ContainsKey("theme")) return null;
            string name = Str(d, "name"); var mm = Regex.Match(name, @"^__MSG_(.+)__$");
            if (mm.Success)
            {
                name = ""; string loc = Str(d, "default_locale"); string t = loc == "" || loc.IndexOfAny(new[] { '\\', '/', '.', ':' }) >= 0 ? null : messages(loc); var md = t == null ? null : Json.Parse(t) as Dictionary<string, object>;
                if (md != null) foreach (var kv in md) if (string.Equals(kv.Key, mm.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) name = Str(kv.Value as Dictionary<string, object>, "message");
            }
            var hosts = Strs(d, "permissions").Concat(Strs(d, "host_permissions")).ToList(); object cs;
            if (d.TryGetValue("content_scripts", out cs) && cs is List<object>) foreach (var c in ((List<object>)cs).OfType<Dictionary<string, object>>()) hosts.AddRange(Strs(c, "matches"));
            return new Ext { Browser = browser, Id = id, Name = name == "" ? "(no name) " + id : Draw.Trunc(Program.Plain(name), 60), AllPages = EveryPage(hosts) };
        }
        internal static List<Ext> FirefoxExts(string json)
        {
            var l = new List<Ext>(); var d = Json.Parse(json) as Dictionary<string, object>; object ao; var a = d != null && d.TryGetValue("addons", out ao) ? ao as List<object> : null; if (a == null) return l;
            foreach (var x in a.OfType<Dictionary<string, object>>())
            {
                if (Str(x, "type") != "extension" || Str(x, "location") != "app-profile") continue;   /* the built-in ones live elsewhere */
                object o; string name = x.TryGetValue("defaultLocale", out o) ? Str(o as Dictionary<string, object>, "name") : ""; var perms = x.TryGetValue("userPermissions", out o) ? o as Dictionary<string, object> : null;
                l.Add(new Ext { Browser = "Firefox", Id = Str(x, "id"), Name = name == "" ? Str(x, "id") : Draw.Trunc(Program.Plain(name), 60), AllPages = EveryPage(Strs(perms, "origins")), Off = x.TryGetValue("active", out o) && o is bool && !(bool)o });
            }
            return l;
        }
        internal static List<string[]> ExtRows(List<Ext> l, bool found, int unread = 0)
        {
            if (!found) return One(R(3, "Browser extensions", "no browser this can read was found", "It reads Chrome, Edge, Brave, Vivaldi and Firefox.", "u"));
            int all = l.Count(e => e.AllPages && !e.Off); var rows = new List<string[]>();
            rows.Add(R(all > 0 || unread > 0 ? 3 : 0, "Verdict", l.Count == 0 ? (unread > 0 ? "none could be read" : "no extensions installed") : l.Count + (l.Count == 1 ? " extension, " : " extensions, ") + (all == 0 ? "none can read every page" : all + " can read every page you open"), all > 0 ? "Ad blockers and password managers need that. Remove any you don't use or don't remember adding." : "", "w"));
            if (unread > 0) rows.Add(R(1, "Not read", unread + (unread == 1 ? " more extension" : " more extensions") + " couldn't be read, so this list isn't complete", "The browser may be updating them. Try again in a minute, or open the browser's own extensions page.", "u"));
            foreach (var g in l.GroupBy(e => e.Browser)) { rows.Add(R(-1, g.Key.ToUpperInvariant(), g.Count() + (g.Count() == 1 ? " extension" : " extensions"), "", "w")); foreach (var e in g.OrderByDescending(e => e.AllPages).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)) rows.Add(R(3, e.Name, (e.AllPages ? "can read every page" : "only some sites, or none") + (e.Off ? " - turned off" : ""), "", "w")); }
            return rows;
        }
    }
}
