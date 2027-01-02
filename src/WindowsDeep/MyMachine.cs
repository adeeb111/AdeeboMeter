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
    // back after hours away: the collector (a Pi) is asked once what it saw in that time. Nobody there yet (the Wi-Fi is still joining): again in a
    // minute, ten times at most, then it is said that it isn't known. Away (SecWatch.cs) knows when you were gone; nothing else is measured
    static class NightNow
    {
        static readonly object k = new object(); static DateTime of = DateTime.MinValue; static int tries, busy; static Overnight.Sum got; static string said = ""; public static volatile int Ver;
        public static void Tick(DateTime now)
        {
            var s = Away.Last; if (s == null) return; lock (k) { if (of != s.To) { of = s.To; tries = 0; got = null; said = ""; } if (got != null || tries >= 10) return; } if (System.Threading.Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            new System.Threading.Thread(() => { try { if (Mate.View()) Take(s); else lock (k) tries++; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("while you were away: " + e.Message); lock (k) tries++; } finally { System.Threading.Volatile.Write(ref busy, 0); Ver++; } }) { IsBackground = true, Name = "away", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }
        internal static void Take(Away.Sum s) { DateTime at; var r = Overnight.Read(Report1.L(Mate.Last(out at), "machines"), s.From.ToUniversalTime(), s.To.ToUniversalTime(), Mate.Id); lock (k) { of = s.To; got = r; said = ""; } Ver++; }
        // for Home: the lines in the window's language. Null: nothing to show (not away, no collector, or it is still being asked)
        public static List<string[]> Lines()
        {
            if (!MyMachine.On || Away.Last == null) return null; lock (k) { if (of != Away.Last.To) return null; if (got == null) return tries < 3 ? null : new List<string[]> { new[] { "3", "", L.F("{0} can't be reached, so what it saw isn't known.", Mate.HubName) } }; if (said != L.Code) { Overnight.Say(got, L.T); said = L.Code; } return got.Lines; }
        }
        // for the Terminal and the assistants: the time away, or the last 12 hours; from what the collector said last, with how old that is
        public static Dictionary<string, object> Tell(DateTime now)
        {
            if (!MyMachine.On) return null; var s = Away.Last; DateTime at; var all = Mate.Last(out at); if (all == null) return null;
            return Overnight.Tell(Overnight.Read(Report1.L(all, "machines"), s == null ? now.AddHours(-12) : s.From.ToUniversalTime(), s == null ? now : s.To.ToUniversalTime(), Mate.Id), now);
        }
        internal static void ResetForTest() { lock (k) { of = DateTime.MinValue; tries = 0; got = null; said = ""; } Ver++; }
    }

    static class MyMachine
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static DateTime looked = DateTime.MinValue; static bool wired;
        static void Wire() { if (wired) return; wired = true; Mate.Hide = b => Convert.ToBase64String(ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser)); Mate.Show = s => ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser); }
        public static bool On { get { Wire(); return Cfg.Machines && Mate.Joined; } }
        // looks once a minute whether it's time; the sending itself is Mate's, off this thread
        public static void Tick(Monitor m) { if (!Cfg.Machines || (DateTime.UtcNow - looked).TotalSeconds < 60 && looked <= DateTime.UtcNow) return; looked = DateTime.UtcNow; if (On && !Cfg.Paused) { Mate.Tick(() => Report(m)); NightNow.Tick(DateTime.UtcNow); } }
        // the side bar's mark: the worst of the others, from the last list
        internal static int Level() { if (!On) return 3; DateTime at; var l = Report1.L(Mate.Last(out at), "machines").Where(x => Report1.Get(x, "late") as bool? != true || Together.Silent(x)).Select(x => Together.Silent(x) ? 2 : Report1.N(x, "lv")).Where(v => v < 3).ToList(); return l.Count == 0 ? 3 : (int)l.Max(); }

        public static string Pair(string code, string address, Monitor m) { Wire(); return Mate.Join(code, address, Report(m)); }
        static string Gb(double bytes) { double g = bytes / 1073741824.0; return g >= 1000 ? (g / 1024).ToString("0.0", C) + " TB" : g.ToString(g < 10 ? "0.0" : "0", C) + " GB"; }
        // the free space of the days before: this PC notes it once a day anyway
        static List<object> Space(List<object> days, Dictionary<string, double> free) { int k = Array.IndexOf(Together.Nums, "free"); foreach (var d in days) { double f; var v = Report1.L(d, "v"); if (v.Count > k && v[k] == null && free.TryGetValue(Report1.S(d, "d"), out f)) v[k] = Math.Round(f, 1); } return days; }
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
            // they count: a PC with a red check never says that everything is fine. The drives were read just now, so their old check adds nothing
            try { var tiles = SectionSay.PcTiles(id => ToolMemory.Get(id, "", ToolMemory.View)).Where(t => t.Known).ToList(); group("Health checks", tiles.Select(t => row(t.Title, t.Line, t.Lv)).ToList()); foreach (var t in tiles.Where(t => !t.Info && (t.Lv == 1 || t.Lv == 2) && t.Id != "storage")) wrong.Add(new KeyValuePair<int, string>(t.Lv, t.Title + ": " + (t.Line == "" ? "worth a look" : t.Line))); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, checks: " + e.Message); }
            try { var g = GpuNow.Within(600); if (g != null && g.Name != "") { Func<double, string, string> num = (v, u) => double.IsNaN(v) ? "" : v.ToString("0", C) + u; group("Graphics card", new List<object> { row("Name", g.Name, 3), row("Busy", num(g.Busy, "%"), 3), row("Memory", double.IsNaN(g.HeldMb()) ? "" : (g.HeldMb() / 1024).ToString("0.0", C) + (double.IsNaN(g.RoomMb()) ? " GB" : " of " + (g.RoomMb() / 1024).ToString("0.0", C) + " GB"), 3), row("Heat", num(g.TempC, " \u00b0C"), g.TempC >= Limits.GpuHotC ? 1 : 3), row("Power", num(g.Watts, " W"), 3), row("Driver", g.Driver, 3) }); } } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, graphics: " + e.Message); }
            if (s != null) group("Busiest programs", s.TopMem.Take(6).Select(a => row(a.Name, (a.NoCpu ? "" : a.Cpu.ToString("0", C) + "% processor, ") + (a.Mem / 1048576.0).ToString("0", C) + " MB", 3)).ToList());
            bool laptop = false; string power = "", win1 = "Windows"; try { Native.SYSTEM_POWER_STATUS ps; if (Native.GetSystemPowerStatus(out ps) && ps.BatteryFlag < 128) { laptop = true; power = (ps.BatteryLifePercent <= 100 ? ps.BatteryLifePercent.ToString(C) + "%, " : "") + (ps.ACLineStatus == 1 ? "plugged in" : "on battery"); } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { win1 = FullView.WinFull(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } bool due = false; try { due = HwSpecs.RestartDue(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } double up = 0; try { up = Native.GetTickCount64() / 3600000.0; } catch (EntryPointNotFoundException) { }
            group("About it", new List<object> { row("Running for", up <= 0 ? "" : up < 48 ? up.ToString("0", C) + " h" : (up / 24).ToString("0", C) + " days", 3), row("Battery", power, 3), row("Updates", due ? "a restart is needed" : "", 1), row("Connection", m == null ? "" : m.AdapterKind + (m.Ssid != "" ? ", " + m.Ssid : ""), 3) });
            // the parts, from the kept read of the Hardware page; Windows' hardware service isn't asked for this
            double ram = double.NaN; try { var kept = PageKeep.Unrow<PageKeep.Hw>(PageKeep.Kept("hw")); var p = kept == null ? null : kept.Specs; if (p != null) { if (p.RamGb > 0) ram = p.RamGb; var f = kept.Facts; group("Parts", new List<object> { row("Model", (p.Maker + " " + p.Model).Trim(), 3), row("Processor", p.Cpu, 3), row("Cores", p.Cores > 0 ? p.Cores.ToString(C) + " (" + p.Threads.ToString(C) + " threads)" : "", 3), row("Memory", p.RamGb > 0 ? p.RamGb.ToString("0", C) + " GB" : "", 3), row("Network card", p.Nic, 3), row("Firmware", p.Bios, 3) }); if (f != null) group("Hardware trouble, last 30 days", new List<object> { row("Blue screens", f.BlueScreens < 0 ? "" : f.BlueScreens.ToString(C), f.BlueScreens > 0 ? 1 : 3), row("Power cut off", f.PowerOffs < 0 ? "" : f.PowerOffs.ToString(C), f.PowerOffs > 2 ? 1 : 3), row("Hardware errors", f.Whea < 0 ? "" : f.Whea.ToString(C), f.Whea > 0 ? 1 : 3), row("Drive errors", f.DiskErrors < 0 ? "" : f.DiskErrors.ToString(C), f.DiskErrors > 0 ? 1 : 3), row("Graphics card resets", f.GpuResets < 0 ? "" : f.GpuResets.ToString(C), f.GpuResets > 0 ? 1 : 3), row("Battery, of what it was", f.BatDesign > 0 && f.BatFull > 0 ? (100 * f.BatFull / f.BatDesign).ToString("0", C) + "%" : "", f.BatFull > 0 && f.BatDesign > 0 && 100 * f.BatFull / f.BatDesign < Limits.BatteryRed ? 1 : 3) }); } } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, parts: " + e.Message); }
            // its minutes: the last two days in quarters for the comparison, the last week in numbers, and the internet as this PC sees it
            var today = DateTime.Today; var mins = new List<Together.Min>(); string home = Brain.NetKey ?? ""; try { for (int i = 0; i < Report1.Days; i++) { var d = today.AddDays(-i); var h = History.Load(d); for (int j = 0; j < h.M.Count; j++) { var v = h.M[j]; var t = d.AddSeconds(v[0]); mins.Add(new Together.Min { Utc = h.Off[j] == int.MinValue ? t.ToUniversalTime() : DateTime.SpecifyKind(t.AddMinutes(-h.Off[j]), DateTimeKind.Utc), Cpu = v[2], Mem = v[3], Down = v[4], Gw = v[5], Net = v[6], Loss = v[11], MbDown = v[13], MbUp = v[14], Home = home != "" && home != "offline" && h.Net[j] == home && (j >= h.Link.Count || h.Link[j].IndexOf('v') < 0) }); } } } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, minutes: " + e.Message); }
            Func<IEnumerable<double>, double> mid = v => { var q = v.Where(z => !double.IsNaN(z)).OrderBy(z => z).ToList(); return q.Count == 0 ? double.NaN : q[q.Count / 2]; }; Func<double, string> msec = v => double.IsNaN(v) ? "" : v.ToString(v < 10 ? "0.#" : "0", C) + " ms"; double usual = mid(mins.Where(x => x.Home && x.Utc >= DateTime.UtcNow.AddHours(-24)).Select(x => x.Net)); int sig = m != null && m.HasWifi ? m.WifiSignal : -1; bool tun = m != null && m.VpnUp && m.VpnWay != 0; double lossNow = s == null ? double.NaN : s.LossSteady;
            var line1 = new List<object> { row("Router", s == null ? "" : msec(s.GwSteady), 3), row("Internet", s == null ? "" : msec(s.PingSteady), 3), row("Goes through", tun ? "a VPN" : "", 3), row("Usually today", msec(usual), 3), row("Loss", double.IsNaN(lossNow) ? "" : lossNow.ToString("0", C) + "%", lossNow >= 5 ? 1 : 3), row("Wi-Fi signal", sig >= 0 ? sig.ToString(C) + "%" : "", sig >= 0 && sig < 40 ? 1 : 3), row("Data today", s == null ? "" : ((s.TodayDown + s.TodayUp) / 1e9).ToString("0.0", C) + " GB", 3) }.Where(x => (string)((List<object>)x)[1] != "").ToList(); if (line1.Count > 0) more.Insert(0, Report1.Group("Internet, as it sees it", line1));
            double used = double.NaN, room = double.NaN; try { var w = new DriveInfo(sys == "" ? "C:" : sys); if (w.IsReady && w.TotalSize > 0) { room = w.AvailableFreeSpace / 1073741824.0; used = 100 * (1 - (double)w.AvailableFreeSpace / w.TotalSize); } } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } var free1 = new Dictionary<string, double>(); try { foreach (var r in Store.Read("space.txt")) if (r.Length >= 3 && r[1].TrimEnd('\\') == sys) free1[r[0]] = Store.D(r[2]); } catch (IOException) { }
            // the last days, from what History keeps
            var ev = new List<Ledger.E>(); try { ev = Ledger.Recent(Report1.Days).Where(e => e.T >= today.AddDays(1 - Report1.Days) && (e.Lv == 1 || e.Lv == 2)).ToList(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines, history: " + e.Message); } var began = DateTime.MinValue; try { began = Ledger.KnownFrom().Date; } catch (IOException) { }
            var days = Report1.Week(today, d => ev.Where(e => e.T.Date == d).Select(e => e.Lv).DefaultIfEmpty(d < began ? 3 : 0).Max()); var log = ev.OrderByDescending(e => e.T).Take(6).Select(e => (object)Report1.Map("t", Report1.At(e.T.ToUniversalTime()), "s", e.Text, "l", (double)e.Lv)).ToList();
            wrong = wrong.OrderByDescending(w => w.Key).ToList(); return Report1.Map("name", Report1.Word(Environment.MachineName, 40), "system", win1, "kind", laptop ? "laptop" : "pc", "app", "AdeeboMeter " + Program.Version, "at", Report1.At(DateTime.UtcNow), "lv", wrong.Count > 0 ? (double)wrong[0].Key : known ? 0.0 : 3.0, "head", wrong.Count > 0 ? wrong[0].Value : known ? "Everything is fine." : "It has only just started.", "line", wrong.Count > 1 ? wrong[1].Value : "", "bars", bars, "days", days, "log", log, "more", more,
                "strip", Together.Strip(mins, DateTime.UtcNow), "nums", Space(Together.Days(mins, today, used, room, d => double.NaN), free1), "facts", Report1.Map("cpu", s == null ? null : Report1.Num(s.Cpu), "mem", s == null ? null : Report1.Num(s.Mem), "ram", Report1.Num(ram), "disk", Report1.Num(used), "free", Report1.Num(room), "net", Report1.Num(double.IsNaN(usual) && s != null && !tun ? s.PingSteady : usual), "gw", s == null ? null : Report1.Num(s.GwSteady), "loss", Report1.Num(tun ? double.NaN : lossNow), "wifi", sig >= 0 ? (object)(double)sig : null, "restart", due ? 1.0 : 0.0, "up", up > 0 ? Report1.Num(up, 0) : null));
        }
    }
}
