// AdeeboMeter - this PC in My Machines: what it says of itself, from what the app knows anyway. It goes out to the machine that collects (a Pi or
// a Linux PC of your own) and never listens. Off until it's switched on in Settings. The line itself is src/Core/Machines.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace AdeeboMeter
{
    static class MyMachine
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static DateTime looked = DateTime.MinValue; static bool wired;
        static void Wire() { if (wired) return; wired = true; Mate.Hide = b => Convert.ToBase64String(ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser)); Mate.Show = s => ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser); }
        public static bool On { get { Wire(); return Cfg.Machines && Mate.Joined; } }
        // looks once a minute whether it's time; the sending itself is Mate's, off this thread
        public static void Tick(Monitor m) { if (!Cfg.Machines || (DateTime.UtcNow - looked).TotalSeconds < 60 && looked <= DateTime.UtcNow) return; looked = DateTime.UtcNow; if (On && !Cfg.Paused) Mate.Tick(() => Report(m)); }
        // the side bar's mark: the worst of the others, from the last list
        internal static int Level() { if (!On) return 3; DateTime at; var l = Report1.L(Mate.Last(out at), "machines").Where(x => Report1.Get(x, "late") as bool? != true).Select(x => Report1.N(x, "lv")).Where(v => v < 3).ToList(); return l.Count == 0 ? 3 : (int)l.Max(); }

        public static string Pair(string code, string address, Monitor m) { Wire(); return Mate.Join(code, address, Report(m)); }
        static string Gb(double bytes) { double g = bytes / 1073741824.0; return g >= 1000 ? (g / 1024).ToString("0.0", C) + " TB" : g.ToString(g < 10 ? "0.0" : "0", C) + " GB"; }
        internal static Dictionary<string, object> Report(Monitor m)
        {
            var s = m == null ? null : m.Latest; var wrong = new List<KeyValuePair<int, string>>(); var bars = new List<object>(); var more = new List<object>(); bool known = s != null && !s.Waiting; if (known && (s.Level == 1 || s.Level == 2)) wrong.Add(new KeyValuePair<int, string>(s.Level, s.Headline));
            Action<string, List<object>> group = (n, r) => { r = r.Where(x => ((string)((List<object>)x)[1]) != "").ToList(); if (r.Count > 0) more.Add(Report1.Group(n, r)); }; Func<string, string, int, object> row = (a, b, l) => Report1.Row(a, b ?? "", l);
            if (s != null) { if (!double.IsNaN(s.Cpu)) bars.Add(Report1.Bar("Processor", s.Cpu, s.Cpu.ToString("0", C) + "%", 0)); if (!double.IsNaN(s.Mem)) bars.Add(Report1.Bar("Memory", s.Mem, s.Mem.ToString("0", C) + "%", 0)); }
            // the drives: the one Windows runs from counts, another one only when nothing fits on it any more
            var drives = new List<object>(); string sys = ""; try { sys = (Path.GetPathRoot(Environment.SystemDirectory) ?? "").TrimEnd('\\'); } catch (ArgumentException) { }
            try
            {
                foreach (var d in DriveInfo.GetDrives()) try
                    {
                        if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize < (2L << 30) || Storage.CloudDrive(d)) continue; double free = d.AvailableFreeSpace, size = d.TotalSize; string n = d.Name.TrimEnd('\\'); bool win = string.Equals(n, sys, StringComparison.OrdinalIgnoreCase); int lv = win ? Limits.Drive(free, size) : PcHealth.OtherFull(d) ? 1 : 0;
                        drives.Add(row(n, Gb(free) + " free of " + Gb(size), lv == 1 || lv == 2 ? lv : 3)); if (win) bars.Add(Report1.Bar("Disk " + n, 100 * (1 - free / size), (100 * (1 - free / size)).ToString("0", C) + "%", lv)); if (lv == 1 || lv == 2) wrong.Add(new KeyValuePair<int, string>(lv, "Drive " + n + (lv == 2 ? " is almost full: " : " is getting full: ") + Gb(free) + " free of " + Gb(size) + "."));
                    }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (s != null && !double.IsNaN(s.PingSteady)) bars.Add(Report1.Bar("Internet", Math.Min(100, s.PingSteady / 2), s.PingSteady.ToString("0", C) + " ms", s.Path != null && s.Path.Length > 4 && s.Path[4] < 3 ? s.Path[4] : 0)); group("Drives", drives);
            // the kept checks of this PC's health, never run for this
            try { group("Health checks", SectionSay.PcTiles(id => ToolMemory.Get(id, "", ToolMemory.View)).Where(t => t.Known).Select(t => row(t.Title, t.Line, t.Lv)).ToList()); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, checks: " + e.Message); }
            try { var g = GpuNow.Within(600); if (g != null && g.Name != "") { Func<double, string, string> num = (v, u) => double.IsNaN(v) ? "" : v.ToString("0", C) + u; group("Graphics card", new List<object> { row("Name", g.Name, 3), row("Busy", num(g.Busy, "%"), 3), row("Memory", double.IsNaN(g.HeldMb()) ? "" : (g.HeldMb() / 1024).ToString("0.0", C) + (double.IsNaN(g.RoomMb()) ? " GB" : " of " + (g.RoomMb() / 1024).ToString("0.0", C) + " GB"), 3), row("Heat", num(g.TempC, " \u00b0C"), g.TempC >= Limits.GpuHotC ? 1 : 3), row("Power", num(g.Watts, " W"), 3), row("Driver", g.Driver, 3) }); } } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, graphics: " + e.Message); }
            if (s != null) group("Busiest programs", s.TopMem.Take(6).Select(a => row(a.Name, (a.NoCpu ? "" : a.Cpu.ToString("0", C) + "% processor, ") + (a.Mem / 1048576.0).ToString("0", C) + " MB", 3)).ToList());
            bool laptop = false; string power = "", win1 = "Windows"; try { Native.SYSTEM_POWER_STATUS ps; if (Native.GetSystemPowerStatus(out ps) && ps.BatteryFlag < 128) { laptop = true; power = (ps.BatteryLifePercent <= 100 ? ps.BatteryLifePercent.ToString(C) + "%, " : "") + (ps.ACLineStatus == 1 ? "plugged in" : "on battery"); } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { win1 = FullView.WinFull(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } bool due = false; try { due = HwSpecs.RestartDue(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } double up = 0; try { up = Native.GetTickCount64() / 3600000.0; } catch (EntryPointNotFoundException) { }
            group("About it", new List<object> { row("Running for", up <= 0 ? "" : up < 48 ? up.ToString("0", C) + " h" : (up / 24).ToString("0", C) + " days", 3), row("Battery", power, 3), row("Updates", due ? "a restart is needed" : "", 1), row("Connection", m == null ? "" : m.AdapterKind + (m.Ssid != "" ? ", " + m.Ssid : ""), 3) });
            // the last days, from what History keeps
            var today = DateTime.Today; var ev = new List<Ledger.E>(); try { ev = Ledger.Recent(Report1.Days).Where(e => e.T >= today.AddDays(1 - Report1.Days) && (e.Lv == 1 || e.Lv == 2)).ToList(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, history: " + e.Message); } var began = DateTime.MinValue; try { began = Ledger.KnownFrom().Date; } catch (IOException) { }
            var days = Report1.Week(today, d => ev.Where(e => e.T.Date == d).Select(e => e.Lv).DefaultIfEmpty(d < began ? 3 : 0).Max()); var log = ev.OrderByDescending(e => e.T).Take(6).Select(e => (object)Report1.Map("t", Report1.At(e.T.ToUniversalTime()), "s", e.Text, "l", (double)e.Lv)).ToList();
            wrong = wrong.OrderByDescending(w => w.Key).ToList(); return Report1.Map("name", Report1.Word(Environment.MachineName, 40), "system", win1, "kind", laptop ? "laptop" : "pc", "app", "AdeeboMeter " + Program.Version, "at", Report1.At(DateTime.UtcNow), "lv", wrong.Count > 0 ? (double)wrong[0].Key : known ? 0.0 : 3.0, "head", wrong.Count > 0 ? wrong[0].Value : known ? "Everything is fine." : "It has only just started.", "line", wrong.Count > 1 ? wrong[1].Value : "", "bars", bars, "days", days, "log", log, "more", more);
        }
    }
}
