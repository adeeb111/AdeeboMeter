// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // ================================================================== the brain: what the Monitor's numbers mean over time
    // Runs on the Monitor's own once-a-second thread and only does arithmetic on numbers already measured - no new packets,
    // no new processes. Once a minute it writes the history line, adds up data usage, learns what's normal for this network
    // and decides whether anything deserves an alert. Everything it keeps lives on this PC.
    static class Brain
    {
        // ---------- the network we're on (told apart by the router's hardware address - works with location off)
        public static volatile string NetKey = "", NetLabel = "";
        static DateTime lastKey = DateTime.MinValue; static readonly Dictionary<string, string> gwMacs = new Dictionary<string, string>(); static string lastGw = "", lastSsid = ""; internal static string GwNow { get { return lastGw ?? ""; } }
        static void LearnNetwork(Monitor m)
        {
            string gw, ssid, kind; lock (m.L) { gw = m.Gateway; ssid = m.Ssid; kind = m.AdapterKind; }
            ssid = new string((ssid ?? "").Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray());   /* 19 Dec (H1-38): a tab or newline in a Wi-Fi name would make the saved key differ from this one */
            // round 6 H6-L3: a new gateway or Wi-Fi name is looked at now (the first minute after a roam belongs to the new network)
            if ((Clock.Mono - lastKey).TotalSeconds < 60 && NetKey != "" && gw == lastGw && ssid == lastSsid) return;
            lastKey = Clock.Mono; lastGw = gw; lastSsid = ssid;
            // hunt 19 T5-1: an IPv6-only network has its router in Gateway6 - learned as itself, not as "offline"
            if (gw == "") { string g6; lock (m.L) g6 = m.Gateway6 ?? ""; string ad; bool direct; lock (m.L) { ad = m.Adapter; direct = m.OnLink; } if (g6 != "") { gw = g6; } else if (direct) { NetKey = "direct@" + ad.Replace('\t', ' ').Replace('|', ' '); NetLabel = ad; return; } else { NetKey = "offline"; NetLabel = "Offline"; return; } }
            string mac = ""; try { mac = Arp.MacOf(gw); } catch { }
            // one missed ARP read must not split a network into two rows: remember the router's MAC per gateway address
            // 19 Dec: remembered per router address AND Wi-Fi name/link kind - another network with the same 192.168.1.1 never borrows it
            string macKey = gw + "|" + ssid + "|" + kind;
            if (mac != "") gwMacs[macKey] = mac; else gwMacs.TryGetValue(macKey, out mac);
            // without the router's hardware address, the address alone would merge every 192.168.1.1 network: the Wi-Fi name goes with it.
            // When the hardware address turns up later, what was learned under the stand-in key moves to it instead of starting over.
            string fallback = (gw + (ssid != "" ? "@" + ssid : "")).Replace(':', '-');
            string key = !string.IsNullOrEmpty(mac) ? mac.Replace(':', '-') : fallback;
            if (!string.IsNullOrEmpty(mac)) Baseline.Rename(fallback, key);   /* hunt 19 H1-16: whenever the address is known, not only while still on that network */
            NetKey = key;
            NetLabel = ssid != "" ? ssid : (kind == "Wi-Fi" ? "Wi-Fi" : kind) + " via " + gw;
        }

        // ---------- one-minute accumulation
        static int minute = -1, n, worst, knownS; static double cpu, mem, down, up, gw, net, wifi, rx, gwMax, netMax, mbDown, mbUp; static int gwBad, gwN, netN, wifiN, rxN, lossN, lossBad, cpuN, memN, downN, upN;   /* each average over its own real samples */
        static string minuteKey = "", minuteLabel = "", minuteLink = "", minuteWhy = ""; static bool mixed;   /* the network the minute's samples belong to (19 Dec) */
        static DateTime lastGwAt, lastNetAt, minuteAt, lastNetAtTrack; static DateTime lastSecond = DateTime.MinValue;   /* a new sample = a new probe (by its time), never "the value changed"; minuteAt: the minute the samples belong to */
        public static void Second(Monitor m)
        {
            try
            {
                LearnNetwork(m);
                var now = DateTime.Now; int mm = now.Hour * 60 + now.Minute;
                bool otherDay = minute >= 0 && mm == minute && now.Date != minuteAt.Date;   /* 19 Dec (H1-37): the same clock minute on another day (slept 24 h, clock moved) is a new minute */
                if (minute >= 0 && mm == minute && !otherDay && NetKey != minuteKey) mixed = true;   /* 19 Dec: the network changed inside this minute */
                if (minute >= 0 && (mm != minute || otherDay) && n > 0) Flush(m, minuteAt);   /* stamped with its own minute: after sleep, not the minute of waking */
                if (mm != minute || otherDay) { minute = mm; minuteAt = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind); Reset(); minuteKey = NetKey; minuteLabel = NetLabel; minuteLink = LinkCode(m); mixed = false; }   /* T5-9: the link as measured, not as of a wake */
                n++;
                var s = m.Latest; if (!s.Waiting && s.Level >= 0 && s.Level <= 2) { if (s.Level > worst) { worst = s.Level; minuteWhy = WhyCode(m.Sit); } knownS++; }   /* 19 Dec (T35-1): a second still checking says nothing about the minute */
                double cv = m.Cpu.Last, mv = m.Mem.Last; if (!double.IsNaN(cv)) { cpu += cv; cpuN++; } if (!double.IsNaN(mv)) { mem += mv; memN++; }
                double d = m.Down.Last, u = m.Up.Last;
                // hunters12 data ML8: the data counted is the rate times the time it covered - a late tick (a busy PC) counts its 1.6 s,
                // not 1 s; a gap over 5 s (sleep, a stall) counts 5 at most
                var nowM = Clock.Mono; double dt = lastSecond == DateTime.MinValue ? 1 : Math.Max(0.2, Math.Min(5, (nowM - lastSecond).TotalSeconds)); lastSecond = nowM;
                if (!double.IsNaN(d)) { down += d; downN++; mbDown += d / 8 * dt; }
                if (!double.IsNaN(u)) { up += u; upN++; mbUp += u / 8 * dt; }
                double g = m.GwPing.Last, t = m.NetPing.Last;
                DateTime gAt = m.GwAt, tAt = m.NetAt;
                if (gAt != lastGwAt) { if (!double.IsNaN(g)) { gw += g; gwN++; gwMax = Math.Max(gwMax, g); Bloat.Sample(g, d, u, NetKey); } else if (m.GwEverReplied) gwBad++; lastGwAt = gAt; }
                if (tAt != lastNetAt) { if (double.IsNaN(t)) lossBad++; else { net += t; netN++; netMax = Math.Max(netMax, t); } lossN++; lastNetAt = tAt; }
                int sig, rate; bool call; lock (m.L) { sig = m.WifiSignal; rate = m.RxRate; call = m.CallLikely; }
                if (sig >= 0) { wifi += sig; wifiN++; }
                if (rate > 0) { rx += rate; rxN++; }
                Calls.Second(m, call, g, t, sig, rate, d, u);
                Recorder.Second(g, t, tAt, sig, rate, d, u, cv, mv); Ledger.Tick(); AppTrack.Second(m, g, t, tAt != lastNetAtTrack, sig, cv); lastNetAtTrack = tAt;   /* 20 Dec: the flight recorder's last 10 minutes; incidents close, the internet down 2 min turns major */
                Watch.Upload(m, u, call);
                Pinned.Tick(); DevWatch.Tick();
                // the PC itself, lightly: counters every 5 s, frozen windows every 10 s, disk users every minute, leaks every 5 min, free space every 6 h
                tick++;
                // (off the sampler thread: reading counters the first time can take seconds, and the corner widget must never wait)
                int k = Cfg.Preset == "penny" ? 3 : 1;   /* Penny watches the PC three times less often */
                if (tick % (5 * k) == 0) Bg("pc.counters", delegate { var pv = PcHealth.Sample(); PcRecord.Add(m, pv); double dm = pv["diskms"], pf = pv["faults"]; lock (pcLock) { if (!double.IsNaN(dm)) { diskMs += dm; diskN++; } if (!double.IsNaN(pf)) { faults += pf; faultN++; } } });
                // 20 Dec: one job a tick - each on a tick no other one uses (the counters take every 5th, from 0). The frozen windows,
                // disk users, leaks and free space all fell on the counters' tick and were skipped every time
                if (tick % (10 * k) == 3) Bg("pc.frozen-windows", delegate { PcHealth.HungTick(m); });
                if (tick % (60 * k) == 31) Bg("pc.disk-users", PcHealth.IoTick);
                if (tick % (60 * k) == 16) Bg("pc.drive-room", m.LookDrives);
                if (tick % (30 * k) == 7) Bg("pc.router-mac", delegate { RoutingTools.GwTick(m); });
                if (tick % (300 * k) == 152) Bg("pc.leaks", PcHealth.LeakTick);
                if (tick % 21600 == 24) Bg("pc.space", PcHealth.SpaceTick);
            }
            catch (Exception e) { Program.Log("brain: " + e.Message); }
        }
        static int tick; static double diskMs, faults; static int diskN, faultN; static readonly object pcLock = new object(); static int pcBusy;
        // one PC job at a time, on a background thread, lowest priority; skipped if the previous one is still running
        // one long-lived, lowest-priority worker for the PC jobs (not a new thread every 5 s); a job that comes while the last
        // one still runs is skipped
        static System.Threading.Thread bgThread; static readonly System.Threading.AutoResetEvent bgGo = new System.Threading.AutoResetEvent(false); static volatile Action bgJob; static volatile string bgName = "";
        static void Bg(string name, Action a)
        {
            if (System.Threading.Interlocked.CompareExchange(ref pcBusy, 1, 0) != 0) return;
            bgName = name; bgJob = a;
            if (bgThread == null)
            {
                bgThread = new System.Threading.Thread(() =>
                {
                    while (true)
                    {
                        bgGo.WaitOne(); var job = bgJob; bgJob = null; string jn = bgName; var cm = Cost.Start();
                        try { if (job != null) job(); } catch (Exception e) { Program.Log("pc job: " + e.Message); } finally { Cost.Stop(jn, cm); System.Threading.Interlocked.Exchange(ref pcBusy, 0); }   /* 19 Dec (H5-19): counted even when it threw */
                    }
                }) { IsBackground = true, Name = "pc jobs" };
                bgThread.StartLow(System.Threading.ThreadPriority.Lowest);
            }
            bgGo.Set();
        }
        static void Reset() { lock (pcLock) { diskMs = faults = 0; diskN = faultN = 0; } n = 0; worst = 0; minuteWhy = ""; knownS = 0; cpu = mem = down = up = gw = net = wifi = rx = gwMax = netMax = mbDown = mbUp = 0; gwBad = gwN = netN = wifiN = rxN = lossN = lossBad = cpuN = memN = downN = upN = 0; }
        // 1.1.8 Compare my connections: how this minute reached the router (w Wi-Fi, m mobile, e cable) and whether a VPN was up (v)
        internal static string LinkCode(Monitor m) { string k; bool v; lock (m.L) { k = m.AdapterKind; v = m.VpnUp && m.VpnWay != 0; }   /* a split VPN carries company traffic only: these minutes are the line's own */ return (k == "Wi-Fi" ? "w" : k == "Mobile" ? "m" : "e") + (v ? "v" : ""); }
        // what the judge named, with its figure: "Held:75"
        internal static string WhyCode(Situation.Result r) { var f = r == null ? null : r.Top; return f == null ? "" : f.K + (double.IsNaN(f.Pct) ? "" : ":" + Math.Round(f.Pct).ToString(CultureInfo.InvariantCulture)); }
        static void Flush(Monitor m, DateTime t)
        {
            if (Report.Active) return;   /* --report: watch only - nothing goes into the history, usage or device lists */
            try { AgentTokens.Tick(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ai tokens: " + e.Message); }   /* asked while paused too: it notes that counting stopped, and reads nothing */
            bool rec = !Cfg.Paused;   /* 21 Dec: Pause recording - nothing goes into the history while paused; data counts on (for your cap) */
            if (!rec) Away.Here(DateTime.Now, DriveCheck.IdleSeconds());   /* paused isn't away */
            if (rec)
            {
                try { Agents.Tick(m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("agents: " + e.Message); }   /* 21 Dec: the AI agents (each minute; every 5 s while their page is open) */
                try { SiteHist.Tick(m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("site history: " + e.Message); }
                try { SecWatch.Minute(m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("security watch: " + e.Message); }   /* 21 Dec: My Security's watchers */
                try { AppTrack.Minute(m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("sessions: " + e.Message); }   /* 21 Dec: each program's sessions */
                try { AppHistory.Minute(m.Latest); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("app history: " + e.Message); }   /* 20 Dec: the busiest programs, kept by the hour */
            }
            double dAvg, fAvg; lock (pcLock) { dAvg = diskN > 0 ? diskMs / diskN : double.NaN; fAvg = faultN > 0 ? faults / faultN : double.NaN; }   /* 19 Dec: read under the lock the PC job writes them with */
            double gwAvg = gwN > 0 ? gw / gwN : double.NaN, netAvg = netN > 0 ? net / netN : double.NaN, loss = lossN > 0 ? 100.0 * lossBad / lossN : double.NaN;
            if (rec) History.Minute(t, new[] { knownS > 0 ? worst : 3, cpuN > 0 ? cpu / cpuN : double.NaN, memN > 0 ? mem / memN : double.NaN, downN > 0 ? down / downN : double.NaN, gwAvg, netAvg, wifiN > 0 ? wifi / wifiN : -1, upN > 0 ? up / upN : double.NaN,   /* AM-CG-266: not measured stays empty, never a 0 */ gwN > 0 ? gwMax : double.NaN, netN > 0 ? netMax : double.NaN, loss, rxN > 0 ? rx / rxN : double.NaN, mbDown, mbUp }, minuteKey != "" ? minuteKey : NetKey, dAvg, fAvg, mixed || minuteLink == "" ? LinkCode(m) : minuteLink, minuteWhy, gwN + gwBad > 0 ? 100.0 * gwBad / (gwN + gwBad) : double.NaN);
            string fk = mixed || minuteKey == "" ? NetKey : minuteKey, fl = mixed || minuteKey == "" ? NetLabel : minuteLabel;
            Usage.Add(minuteKey != "" ? minuteKey : NetKey, minuteKey != "" ? minuteLabel : NetLabel, mbDown, mbUp, t);   /* data used counts for the network the minute began on */
            if (!mixed) Baseline.Minute(m, fk, fl, gwAvg, netAvg, loss);   /* a minute that spans two networks teaches neither what's normal */
            if ((DateTime.Now - t).TotalMinutes >= 2) return;   /* 19 Dec (T5-9): a minute flushed after sleep - its hourly jobs would run on the network of waking */
            if (t.Minute % 10 == 0) Task.Factory.StartNew(() => { try { Devices.Check(m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("devices: " + e.Message); } });   /* bug-hunt L-321: like AirLog below */
            if (t.Minute == 5) Task.Factory.StartNew(() => { try { AirLog.Record(m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("air: " + e.Message); } });   /* neighbour wars: once an hour */
            if (t.Minute == 20 && Cfg.History && (Cfg.Preset != "penny" || t.Hour == 12)) UpdateBreak.Background();   /* what Windows Update changed: once an hour, in the background */
            if (t.Minute == 35 && Cfg.History) Task.Factory.StartNew(() => { try { Doctor.SnapToday(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("doctor: " + e.Message); } });   /* Network Doctor's daily snapshot (once a day - it returns at once when today's exists) */
        }
    }

    static partial class Store   /* reading and writing them: Core/Store.cs */
    {
        static readonly System.Text.RegularExpressions.Regex HalfCopy = new System.Text.RegularExpressions.Regex(@"\.[0-9a-f]{12}\.tmp$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // hunt 19 H10-5: "Delete all saved history" - what Brain learned from it goes too (usage, normal, apps and devices seen)
        // returns how many files couldn't go: one held open by another program never stops the rest, and is said (22 Dec)
        public static int ForgetAll()
        {
            Usage.Forget(); Baseline.Forget(); Watch.Forget(); SecWatch.Forget(); AppNet.Forget(); Devices.Forget(); Picks.ForgetInventory(); Outages.ForgetMine();
            var gone = new List<string> { "usage.txt", AppNet.FileName, "baselines.txt", "seen-apps.txt", "devices.txt", "device-nets.txt", "inventory.txt", "daily-last.txt", "daily-disk.txt", "incident-notes.txt" };   /* deleted above or by the page's button: looked at again below */
            foreach (var f in new[] { "walk.txt", "watched-devices.txt", "charger.txt", "ai-speed.txt", "ai-tokens-pos.txt", "ai-tokens-ids.txt", "space.txt", "app-versions.txt", "sites-last.txt" }) { Delete(f); gone.Add(f); }   /* the AI speed tests, and where the token counts had got to, are history too */
            // 26 Dec: what checks and the Lab logged by day, and half-written copies a crash left behind. What you made yourself stays: pins, links, hosts, names
            WorldOutages.ForgetLog(); gone.Add("outages-log.txt");
            foreach (var f in new[] { "board-log.txt", "streamchecks.txt", "before-after.txt", @"lab\path-log.txt", @"lab\paths.txt", @"lab\lab.html" }) { Delete(f); gone.Add(f); }
            int left = gone.Count(f => File.Exists(PathOf(f)));
            foreach (var d in new[] { Program.DataDir, PathOf("lab") })
                try { if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, "*.tmp")) if (HalfCopy.IsMatch(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalSeconds > 60) File.Delete(f); }
                catch (IOException e) { left++; Program.Log("forget: " + e.Message); } catch (UnauthorizedAccessException e) { left++; Program.Log("forget: " + e.Message); }
            try { foreach (var f in Directory.GetFiles(Program.DataDir, "storage-*")) try { File.Delete(f); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; left++; Program.Log("forget " + Path.GetFileName(f) + ": " + e.Message); } }
            catch (IOException e) { left++; Program.Log("forget: " + e.Message); } catch (UnauthorizedAccessException e) { left++; Program.Log("forget: " + e.Message); }
            return left;   /* 19 Dec (H2-29): the kept walks of your drives (file names in them) go too */
        }
    }

    // ================================================================== data usage per day and network (DU Meter's job), kept 400 days
    static class Usage
    {
        sealed class Row { public string Day, Key, Label; public double Down, Up; }
        static volatile List<Row> rows; static readonly object k = new object(), w = new object(); static DateTime saved = DateTime.UtcNow; static bool capWarned; static long saveSeq, wroteSeq; static int warming;
        public static void Forget() { lock (k) { rows = new List<Row>(); lock (w) wroteSeq = ++saveSeq; } Store.Delete("usage.txt"); }
        // review (perf): the file is read outside lock k (which the widget's paint takes), and the first read is started on a
        // worker - paint never waits on the disk (until it's in, the widget's "today" shows 0 for a moment)
        static void Ensure()
        {
            if (rows != null) return;
            var r = Store.Read("usage.txt").Where(z => z.Length >= 5).Select(z => new Row { Day = z[0], Key = z[1], Label = z[2], Down = Store.D(z[3]), Up = Store.D(z[4]) }).ToList();
            lock (k) if (rows == null) rows = r;
        }
        public static void Warm() { if (rows == null && System.Threading.Interlocked.Exchange(ref warming, 1) == 0) System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { Ensure(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("usage: " + e.Message); } finally { warming = 0; } }); }
        public static void Add(string key, string label, double mbDown, double mbUp) { Add(key, label, mbDown, mbUp, DateTime.Today); }
        public static void Add(string key, string label, double mbDown, double mbUp, DateTime when)   /* 19 Dec (H1-37): the minute's own day - 23:59 is yesterday's, flushed at 00:00 */
        {
            Ensure(); bool due;
            lock (k)
            {
                string day = when.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var r = rows.FirstOrDefault(x => x.Day == day && x.Key == key);
                if (r == null) { r = new Row { Day = day, Key = key, Label = label }; rows.Add(r); }
                r.Down += mbDown; r.Up += mbUp; r.Label = label;
                due = Clock.Since(saved).TotalMinutes >= 5;
            }
            if (due) Save();
            if (Cfg.CapGB > 0)
            {
                double month = Month(null) / 1000;
                if (month >= Cfg.CapGB * 0.8 && !capWarned) { capWarned = true; Alerts.Raise("cap", "usage", 1, "You've used " + month.ToString("0.#", CultureInfo.CurrentCulture) + " GB of your " + Cfg.CapGB + " GB this month", "That's " + Math.Floor(100 * month / Cfg.CapGB).ToString("0", CultureInfo.CurrentCulture) + "% of the monthly cap you set in Settings. Data usage is on this page.", "", "", 24 * 60); }
                if (month < Cfg.CapGB * 0.8) capWarned = false;
            }
        }
        // the rows are copied under lock k; the disk write happens outside it (w keeps two saves from writing at once, and an
        // older copy never lands after a newer one)
        public static void Save()
        {
            List<string[]> copy; long seq;
            lock (k)
            {
                if (rows == null) return; saved = DateTime.UtcNow;
                string cut = ClockGuard.Cut(DateTime.Today.AddDays(-400)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                rows.RemoveAll(x => string.CompareOrdinal(x.Day, cut) < 0);
                copy = rows.Select(x => new[] { x.Day, x.Key, x.Label, Store.S(x.Down), Store.S(x.Up) }).ToList(); seq = ++saveSeq;
            }
            if (!Cfg.History) return;   /* 19 Dec (T8-7): History off - "nothing is written to disk": kept in memory for this run only */
            lock (w) { if (seq < wroteSeq) return; Store.Write("usage.txt", copy); wroteSeq = seq; }
        }
        // today's MB down and up, every network - for the widget; worked out at most every 5 s
        static double[] todayDU = { 0, 0 }; static DateTime todayAt;
        public static double[] TodayDU()
        {
            if (rows == null) { if (System.Windows.Forms.Application.MessageLoop) { Warm(); return todayDU; } Ensure(); }   /* paint (the UI thread): never reads the file itself */
            lock (k)
            {
                if ((DateTime.UtcNow - todayAt).TotalSeconds < 5) return todayDU;
                string day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); double d = 0, u = 0;
                foreach (var x in rows) if (x.Day == day) { d += x.Down; u += x.Up; }
                todayDU = new[] { d, u }; todayAt = DateTime.UtcNow; return todayDU;
            }
        }
        // a network's name as last seen (its Wi-Fi name, or "LAN via 192.168.1.1"); the key itself when it was never named
        public static string LabelOf(string key) { Ensure(); lock (k) { var r = rows.LastOrDefault(x => x.Key == key && !string.IsNullOrEmpty(x.Label)); return r != null ? r.Label : key; } }
        // MB down + up; key null = every network
        public static double Today(string key) { return Sum(key, DateTime.Today, DateTime.Today); }
        static double monthAll = double.NaN; static DateTime monthAt;   /* the widget's hover asks every second: kept 30 s */
        public static double Month(string key)
        {
            var t = DateTime.Today;
            if (key == null) { if (rows == null) { if (System.Windows.Forms.Application.MessageLoop) { Warm(); return double.IsNaN(monthAll) ? 0 : monthAll; } Ensure(); } lock (k) if (!double.IsNaN(monthAll) && (DateTime.UtcNow - monthAt).TotalSeconds < 30) return monthAll; double v = Sum(null, new DateTime(t.Year, t.Month, 1), t); lock (k) { monthAll = v; monthAt = DateTime.UtcNow; } return v; }
            return Sum(key, new DateTime(t.Year, t.Month, 1), t);
        }
        static double Sum(string key, DateTime from, DateTime to)
        {
            Ensure();
            lock (k)
            {
                string a = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), b = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return rows.Where(x => (key == null || x.Key == key) && string.CompareOrdinal(x.Day, a) >= 0 && string.CompareOrdinal(x.Day, b) <= 0).Sum(x => x.Down + x.Up);
            }
        }
        // per network this month: label, MB down, MB up
        public static List<string[]> MonthByNetwork()
        {
            Ensure();
            lock (k)
            {
                var t = DateTime.Today; string a = new DateTime(t.Year, t.Month, 1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return rows.Where(x => string.CompareOrdinal(x.Day, a) >= 0).GroupBy(x => x.Key)
                    .Select(g => new[] { g.Last().Label, Store.S(g.Sum(x => x.Down)), Store.S(g.Sum(x => x.Up)) })
                    .OrderByDescending(x => Store.D(x[1]) + Store.D(x[2])).ToList();
            }
        }
        public static string Mb(double mb) { return Math.Round(mb) >= 1000 ? (mb / 1000).ToString("0.0", CultureInfo.CurrentCulture) + " GB" : mb.ToString("0", CultureInfo.CurrentCulture) + " MB"; }   /* hunters12 L3: 999.6 MB is "1.0 GB", not "1000 MB" */
    }
}
