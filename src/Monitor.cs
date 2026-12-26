// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

// a volatile field passed to Interlocked (CS0420) is safe: Interlocked is a full fence itself
#pragma warning disable 0420
namespace AdeeboMeter
{
    // ================================================================== Monitor: all reading happens here, off the UI thread
    sealed class Monitor : IDisposable
    {
        // the sampler/probe threads release their own counters as they exit; the two wait handles go once both have (bug-hunt L-42)
        public void Dispose() { Stop(); if (samplerT == null && probeT == null) { wake.Dispose(); stopping.Dispose(); } try { PcHealth.Release(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } }   /* bug-hunt L-278: the health counters go at exit too */
        public readonly object L = new object();
        public Ring Cpu = new Ring(120), Mem = new Ring(120), Commit = new Ring(120), Disk = new Ring(120);
        public Ring CpuUtil = new Ring(120);   /* % Processor Utility (Task Manager's CPU), NaN when Windows doesn't give it - shown only, never judged */
        public Ring Down = new Ring(120), Up = new Ring(120);
        public Ring GwPing = new Ring(30), NetPing = new Ring(30), Loss = new Ring(20), Dns = new Ring(12); internal readonly Ring NetLate = new Ring(20), GwLong = new Ring(120), NetLong = new Ring(120), GwHist = new Ring(3200), NetMark = new Ring(120), NetWhen = new Ring(120), OtherUp = new Ring(30); internal double GwSeq; internal DateTime NetOkAt = DateTime.MinValue, NamesFailAt = DateTime.MinValue, NamesBadAt = DateTime.MinValue, PageAt = DateTime.MinValue; internal int PageState; int tcpRun; internal bool ViaTcpNow;   /* the last 120 answers of each hop, for loss too thin for a short count */
        public long NetTries, NetLostN; int icmpMiss;   /* internet probes and lost ones since the network last changed (the Loss lab needs more than 20) */
        public Ring Retx = new Ring(120), Rst = new Ring(120), Fail = new Ring(120), Unreach = new Ring(120), UdpDrop = new Ring(120);

        public int Cores = Environment.ProcessorCount;
        public double TotalGB, UsedGB, CommitLimitGB, CommitUsedGB;
        public double DiskReadMBs = double.NaN, DiskWriteMBs = double.NaN;
        public string CFree = "";
        // Disk is the disk Windows runs from (the verdicts use it: a backup to another drive slows nothing); this is the busiest one, which is what's shown
        internal double DiskTop = double.NaN; internal volatile string DiskTopName = "";
        // the room on the drives: the Windows one, and the fullest other one. A maker's own recovery partition is full by design
        internal sealed class Drives { public string Win = "", Other = ""; public double WinFree = double.NaN, WinSize = double.NaN, OtherFree = double.NaN, OtherSize = double.NaN; }
        internal volatile Drives Room;
        internal static bool MakersOwn(string label) { string l = (label ?? "").ToLowerInvariant(); return l.Contains("recovery") || l.Contains("restore") || l.Contains("reserved") || l == "tools" || l == "image"; }
        internal void LookDrives()
        {
            try
            {
                var d = new Drives(); string sys = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\');
                foreach (var v in DriveInfo.GetDrives())
                    try
                    {
                        if (v.DriveType != DriveType.Fixed || !v.IsReady) continue; string n = v.Name.TrimEnd('\\'); double free = v.AvailableFreeSpace / 1073741824.0, size = v.TotalSize / 1073741824.0;
                        if (string.Equals(n, sys, StringComparison.OrdinalIgnoreCase)) { d.Win = n; d.WinFree = free; d.WinSize = size; continue; }
                        if (!Situation.RoomGone(free, size) || d.OtherFree <= free || MakersOwn(v.VolumeLabel) || Storage.CloudDrive(v)) continue; d.Other = n; d.OtherFree = free; d.OtherSize = size;
                    }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }   /* one unreadable drive never hides the rest */
                Room = d;
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public NetworkInterface Primary;
        public string Adapter = "", AdapterKind = "LAN" /* until LinkRead */, LinkSpeed = "", Gateway = "", DnsServer = "", IfaceId = "", Gateway6 = "";   /* Gateway6: an IPv6-only network's router (no IPv4 gateway at all) */
        public bool VpnUp; public string VpnName = "", VpnSet = ""; public int VpnMtu, PrimaryMtu; public bool PhysUp = true;   /* VpnSet: every VPN adapter that's up (an always-on one like Tailscale hid a work VPN connecting); PhysUp: a real cable or Wi-Fi adapter is up */
        DateTime linkReadAt = DateTime.MinValue; public bool LinkRead; /* 21 Dec: the adapters were read once - before that the kind isn't known (a Wi-Fi PC said "LAN - fine") */ public bool HasWifi; public int WifiSignal = -1; public string Ssid = "", WifiChannel = "";
        public bool GwEverReplied, NetEverReplied, DnsFailedLast; public int NetNeverN; /* probes in a row with no answer, on a network that has never answered */ public string Apipa = "";   /* an adapter that is up with only a 169.254 address: no answer from DHCP */
        // networks that block ping (many company and hotel networks): the internet check falls back to timing a TCP connection
        // to port 443 of the same address - opened and closed at once, nothing is sent over it
        public bool NetIcmpEver, NetViaTcp;
        // cable plugged in -> first answer from the gateway: 30-50 s is classic spanning tree on a port without "edge / port fast"
        readonly Dictionary<string, DateTime> ethUp = new Dictionary<string, DateTime>(); bool ethSeen; public string LinkWait = "";
        public string NetTarget = "1.1.1.1";
        public double DownBytesTotal; public double DayDown, DayUp; DateTime dayOf = DateTime.Today;
        public List<AppStat> Apps = new List<AppStat>();
        public Dictionary<int, string> PidNames = new Dictionary<int, string>();
        public Dictionary<string, string> IpNames = new Dictionary<string, string>();
        public bool CallLikely;
        public string LocalIp = "", Bssid = "", WifiState = ""; public int RxRate = -1;
        public readonly Timeline Events = new Timeline();

        // change tracking for the timeline (probe / sampler threads only)
        string pAdapter, pGw, pDns, pIp, pState, pBssid = "", pCh = ""; bool pVpn; int pRate = -1, pSig = -1;
        DateTime lastRoam = DateTime.MinValue, lastSigDrop = DateTime.MinValue, netDownSince, lastConnT = Clock.Mono, netDownMono;
        public bool NetQuiet { get { return netDown >= 3; } }
        int netDown, prevLevel = -1; DateTime redFrom = DateTime.MinValue; bool gwFlag, prevCall; double gwBase = double.NaN; int gwBaseN; string hint = "", gwBaseFor = "";
        HashSet<string> prevKeys; readonly Dictionary<string, DateTime> synFirst = new Dictionary<string, DateTime>();
        readonly Dictionary<string, DateTime> suppress = new Dictionary<string, DateTime>();
        volatile bool netChanged, netHard;   /* netHard: woke up or every connection dropped - start afresh even on the same network */
        NetworkAddressChangedEventHandler addrHandler; NetworkAvailabilityChangedEventHandler availHandler;

        public volatile bool HoverOpen;   /* the widget card is hovered: its detail cards need this second's numbers */
        DateTime lastFullSnap = DateTime.MinValue;
        // something on screen names apps right now: the hover card, a call, or a widget style that lists them
        bool AppsShown { get { return HoverOpen || CallLikely || Cfg.WidgetStyle == "speedapps" || Cfg.WidgetStyle == "engineer" || Cfg.WidgetStyle == "mine"; } }
        // memory hunt 13 Dec: the window is open AND in front (not covered or minimised) - only then the fast pace; FullView sets it
        // (call Nudge() when it turns true so the fast pace starts at once). Default true: same as before when nothing sets it.
        public volatile bool ViewActive = true;
        public volatile bool ViewOpen, ProcsTab;   /* ProcsTab: the What's running tab is showing - keep the process list at 2 s       // engineer view open: probe faster, read processes more often */
        public volatile Snap Latest = new Snap();
        public int Version;
        int countdown = 3; int level; string headline;   /* null until the first verdict: BuildSnap says "Waking up..." in the language picked now (2 Dec: it stayed English in Bengali) */
        int[] path = { 3, 3, 3, 3, 3 };

        long pIdle, pKern, pUser; bool cpuInit;
        long pRx = -1, pTx = -1; DateTime pNetT;
        long pRetx = -1, pRst, pFail, pUnr, pUdp;
        volatile PerformanceCounter pcIdle, pcRead, pcWrite;
        volatile DiskPdh pdh;   /* Hunt4: the disk numbers through PDH (one collect a second); the counters above are the fallback */
        volatile Pdh cpuPdh; readonly double[] cpuV = new double[1];   /* 21 Dec (Adeeb: "processor utility"): CPU busy as Task Manager - one number on every page */
        volatile bool stop;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ManualResetEvent stopping = new ManualResetEvent(false); Thread samplerT, probeT;

        public void Start()
        {
            // bug-hunt ML-34: a Stop() that timed out leaves its loops finishing - wait for them, never run two pairs at once
            if (samplerT != null || probeT != null)
            {
                if (!stop) return;   /* already running: never subscribe twice */
                bool ui = System.Windows.Forms.Application.MessageLoop;   /* R2-153: on the window's thread, a short look - never a 6 s freeze */
                foreach (var t in new[] { samplerT, probeT }) if (t != null && t != Thread.CurrentThread) t.Join(ui ? 200 : 3000);
                if ((samplerT != null && samplerT.IsAlive) || (probeT != null && probeT.IsAlive)) { Program.Log("monitor: the last loops haven't finished - not starting twice"); return; }
                samplerT = null; probeT = null;
            }
            stop = false; stopping.Reset(); Trading.Resume();
            Events.Add(3, "app", "AdeeboMeter started");
            addrHandler = delegate { netChanged = true; wake.Set(); };
            availHandler = delegate(object o, NetworkAvailabilityEventArgs e) { Events.Add(e.IsAvailable ? 0 : 2, "net", e.IsAvailable ? "Network is back" : Voice.P("Every network connection just dropped.", "All network connections dropped.")); netChanged = true; wake.Set(); };   /* 19 Dec (T5-11): a soft change - the same network coming back keeps its rings, so a flapping link reaches the outage log; another network is still started afresh (StillSameNet) */
            try { NetworkChange.NetworkAddressChanged += addrHandler; NetworkChange.NetworkAvailabilityChanged += availHandler; } catch { }
            RefreshInterfaces();
            var s = new Thread(SamplerLoop); s.IsBackground = true; s.Name = "sampler"; samplerT = s; s.StartLow();
            var p = new Thread(ProbeLoop); p.IsBackground = true; p.Name = "probe"; probeT = p; p.StartLow();
        }
        public void Stop()
        {
            stop = true; wake.Set(); stopping.Set();
            Trading.Stop(); try { Streams.End(DateTime.Now); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("streams end: " + e.Message); }   /* a stream playing at exit still gets its record */
            try { NetworkChange.NetworkAddressChanged -= addrHandler; NetworkChange.NetworkAvailabilityChanged -= availHandler; } catch { }
            // both finish their tick (the stop event wakes them) and release their counters - one shared 1.2 s at most, so
            // quitting never holds the window for long (bug-hunt ML-35: two Joins of 1.5 s each could take 3 s)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var t in new[] { samplerT, probeT }) if (t != null && t != Thread.CurrentThread) t.Join(Math.Max(0, 1200 - (int)sw.ElapsedMilliseconds));
            if (samplerT != null && !samplerT.IsAlive) samplerT = null; if (probeT != null && !probeT.IsAlive) probeT = null;   /* still running: Start() waits for them */
        }
        void Once(string key, int seconds, int lv, string kind, string text)
        {
            DateTime t;
            lock (suppress)
            {
                if (suppress.TryGetValue(key, out t) && (DateTime.Now - t).TotalSeconds < seconds) return;
                if (suppress.Count > 500) foreach (var old in suppress.Where(kv => (DateTime.Now - kv.Value).TotalHours >= 1).Select(kv => kv.Key).ToList()) suppress.Remove(old);   /* forget the old ones, never every window at once */
                if (suppress.Count > 2000) suppress.Clear();
                suppress[key] = DateTime.Now;
            }
            Events.Add(lv, kind, text);
        }
        public void Nudge() { wake.Set(); }

        // ---------- sampler: every second
        void SamplerLoop()
        {
            // the disk counters can take seconds to open (a damaged counter registry): opened beside the sampler, which runs
            // from the first second and shows the disk once they're ready
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                // 21 Dec: % Processor Utility (Task Manager's CPU on Windows 10/11, frequency-scaled) - GetSystemTimes stays the fallback
                try { var cq = Pdh.Open(new[] { @"\Processor Information(_Total)\% Processor Utility" }); if (cq != null) { if (stopping.WaitOne(0)) cq.Dispose(); else cpuPdh = cq; } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("cpu pdh: " + e.Message); }
                // Hunt4 (widget-only CPU, 1 Dec): one PDH query reads all three disk numbers in one look at the counters.
                // .NET's PerformanceCounter re-read and parsed the whole PhysicalDisk block once per counter - three times a second.
                try
                {
                    var q = DiskPdh.Open();
                    if (q != null) { if (stopping.WaitOne(0)) { q.Dispose(); return; } pdh = q; if (stopping.WaitOne(0)) { var pq0 = System.Threading.Interlocked.Exchange(ref pdh, null); if (pq0 != null) pq0.Dispose(); } return; }   /* 20 Dec: Stop between the check and the set left it open */
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("disk pdh: " + e.Message); }
                PerformanceCounter r = null, w = null, i = null;
                try
                {
                    r = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total");
                    w = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total");
                    i = new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total");
                    i.NextValue(); r.NextValue(); w.NextValue();
                    if (stopping.WaitOne(0)) throw new OperationCanceledException("stopped");   /* the sampler already ended: nobody would dispose them */
                    pcRead = r; pcWrite = w; pcIdle = i;   /* pcIdle last: the sampler starts using them when it is set */
                }
                catch (Exception e) { pcIdle = null; foreach (var pc in new[] { r, w, i }) if (pc != null) try { pc.Dispose(); } catch { } if (!(e is OperationCanceledException)) Program.Log("Disk counters unavailable: " + e.Message); }
            });
            while (!stop)
            {
                var t0 = Clock.Mono;
                try
                {
                    var cm = Cost.Start(); Tick(); Cost.Stop("sampler.counters", cm);
                    if (--countdown <= 0)
                    {
                        cm = Cost.Start(); Judge(); countdown = 10; Cost.Stop("sampler.verdict", cm);
                    }
                    cm = Cost.Start(); Latest = BuildSnap(); Mood.Track(Latest); Cost.Stop("sampler.snapshot", cm);   /* the outage and quiet clocks run here, every second - not only when something is drawn */
                    Interlocked.Increment(ref Version);
                    cm = Cost.Start(); Brain.Second(this); Cost.Stop("sampler.brain", cm);     /* history, usage, baselines, alerts, calls - arithmetic on what was just measured */
                    Cost.Tick();   /* 2 Dec: every 10 minutes, where the processor time went - one line in the log */
                }
                catch (Exception e) { Program.Log("sampler: " + e.Message); }
                int wait = 1000 - (int)(Clock.Mono - t0).TotalMilliseconds;
                if (wait > 0) stopping.WaitOne(wait);   /* Stop wakes it at once */
            }
            foreach (var pc in new[] { pcIdle, pcRead, pcWrite }) if (pc != null) try { pc.Dispose(); } catch { }
            var pq = pdh; pdh = null; if (pq != null) pq.Dispose();
            var cq2 = cpuPdh; cpuPdh = null; if (cq2 != null) cq2.Dispose();
        }

        public void Tick()
        {
            long idle, kern, user;
            if (Native.GetSystemTimes(out idle, out kern, out user))
            {
                if (cpuInit)
                {
                    long di = idle - pIdle, tot = (kern - pKern) + (user - pUser); double timeBusy = tot > 0 ? Clamp((tot - di) * 100.0 / tot) : 0;
                    var cq = cpuPdh; bool got = false; try { got = cq != null && cq.Read(cpuV) && !double.IsNaN(cpuV[0]); } catch (Exception e) { if (e is OutOfMemoryException) throw; got = false; }
                    // the verdicts and the kept history stay time-based (their limits were set on it; utility is busy x speed, so a held-back
                    // processor would never read maxed); Task Manager's utility is kept beside it for a page that shows it as such
                    Cpu.Add(timeBusy); CpuUtil.Add(got ? Clamp(cpuV[0]) : double.NaN);
                }
                pIdle = idle; pKern = kern; pUser = user; cpuInit = true;
            }
            var ms = new Native.MEMORYSTATUSEX();
            if (Native.GlobalMemoryStatusEx(ms))
            {
                TotalGB = ms.ullTotalPhys / 1073741824.0; UsedGB = (ms.ullTotalPhys - ms.ullAvailPhys) / 1073741824.0;
                CommitLimitGB = ms.ullTotalPageFile / 1073741824.0; CommitUsedGB = (ms.ullTotalPageFile - ms.ullAvailPageFile) / 1073741824.0;
                Mem.Add(ms.dwMemoryLoad); Commit.Add(CommitLimitGB > 0 ? CommitUsedGB * 100 / CommitLimitGB : double.NaN);
            }
            try
            {
                var pq = pdh; double pIdleV, pRd, pWr;
                if (pq != null) { if (pq.Read(out pIdleV, out pRd, out pWr)) { double all = Clamp(100 - pIdleV); Disk.Add(double.IsNaN(pq.Win) ? all : pq.Win); DiskTopName = pq.TopName; DiskTop = double.IsNaN(pq.Top) ? all : Math.Max(pq.Top, 0); DiskReadMBs = pRd / 1048576.0; DiskWriteMBs = pWr / 1048576.0; } else Disk.Add(double.NaN); }
                else if (pcIdle != null) { Disk.Add(Clamp(100 - pcIdle.NextValue())); DiskReadMBs = pcRead.NextValue() / 1048576.0; DiskWriteMBs = pcWrite.NextValue() / 1048576.0; }
                else Disk.Add(double.NaN);
            }
            catch { Disk.Add(double.NaN); }
            NetworkInterface ni; lock (L) ni = Primary;
            try
            {
                if (ni != null)
                {
                    var st = ni.GetIPStatistics(); long rx = st.BytesReceived, tx = st.BytesSent; DateTime now = Clock.Mono;
                    if (pRx >= 0 && rx >= pRx && tx >= pTx)
                    {
                        double sec = Math.Max(0.2, (now - pNetT).TotalSeconds);
                        /* 19 Dec (T85-4): after a gap (sleep, a stall) the graph starts again - one sample averaged over hours isn't "the last 30 seconds" */
                        if (sec > 10) { Down.Clear(); Up.Clear(); }
                        else { Down.Add((rx - pRx) * 8 / sec / 1e6); Up.Add((tx - pTx) * 8 / sec / 1e6); }
                        DownBytesTotal += rx - pRx;
                        // today's totals for the speed widget (like DU Meter): reset at midnight, this adapter's bytes while AdeeboMeter runs
                        if (DateTime.Today != dayOf) { dayOf = DateTime.Today; DayDown = 0; DayUp = 0; }
                        DayDown += rx - pRx; DayUp += tx - pTx;
                    }
                    pRx = rx; pTx = tx; pNetT = now;
                }
            }
            catch { pRx = -1; }
            try
            {
                var gp = IPGlobalProperties.GetIPGlobalProperties();
                var t4 = gp.GetTcpIPv4Statistics();
                long retx = t4.SegmentsResent, rst = t4.ResetsSent, fail = t4.FailedConnectionAttempts;
                try { var t6 = gp.GetTcpIPv6Statistics(); retx += t6.SegmentsResent; rst += t6.ResetsSent; fail += t6.FailedConnectionAttempts; } catch { }
                long unr = gp.GetIcmpV4Statistics().DestinationUnreachableMessagesReceived;
                long udp = gp.GetUdpIPv4Statistics().IncomingDatagramsDiscarded;
                if (pRetx >= 0) { Retx.Add(Math.Max(0, retx - pRetx)); Rst.Add(Math.Max(0, rst - pRst)); Fail.Add(Math.Max(0, fail - pFail)); Unreach.Add(Math.Max(0, unr - pUnr)); UdpDrop.Add(Math.Max(0, udp - pUdp)); }
                pRetx = retx; pRst = rst; pFail = fail; pUnr = unr; pUdp = udp;
            }
            catch { }
        }
        static double Clamp(double v) { return v < 0 ? 0 : v > 100 ? 100 : v; }
        // the middle of the last lookups that answered (the lower one of two): one slow answer is never "DNS is slow"
        internal static double DnsMedian(double[] last)
        {
            var ok = (last ?? new double[0]).Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList();
            return ok.Count == 0 ? double.NaN : ok[(ok.Count - 1) / 2];
        }

        int powerSlow = 1; DateTime powerAt = DateTime.MinValue;
        int PowerSlow(DateTime now)   /* read once a minute: 1 plugged in, 2 on battery, 3 with battery saver */
        {
            if ((now - powerAt).TotalSeconds < 60) return powerSlow; powerAt = now;
            try { Native.SYSTEM_POWER_STATUS ps; powerSlow = !Native.GetSystemPowerStatus(out ps) ? 1 : ps.SystemStatusFlag == 1 ? 3 : ps.ACLineStatus == 0 ? 2 : 1; }
            catch (EntryPointNotFoundException) { powerSlow = 1; }
            return powerSlow;
        }
        // ---------- probe: pings, DNS, Wi-Fi, processes, call detection
        void ProbeLoop()
        {
            int netFails = 0, ti = 0; string[] targets = { "1.1.1.1", "8.8.8.8" };
            var lastCpu = new Dictionary<int, TimeSpan>(); DateTime lastProcT = Clock.Mono, lastNet = DateTime.MinValue, lastProc = DateTime.MinValue, lastWifi = DateTime.MinValue, lastIf = Clock.Mono, lastGw = DateTime.MinValue, lastDns = DateTime.MinValue, lastProxy = DateTime.MinValue;
            while (!stop)
            {
                DateTime t0 = Clock.Mono; StoodStill(t0, 0);
                try
                {
                    bool vf = ViewOpen && ViewActive;   /* memory hunt 13 Dec: the fast pace only while the open window is also active */
                    bool fast = vf || CallLikely || (Streams.Active && Cfg.Preset != "penny");   /* a stream playing counts like a call: the internet check every 5 s */
                    // Every interval comes from Settings; the open engineer view (or a call) always gets the fast pace.
                    int gwSec = Cfg.GwSec == 0 ? 0 : Waking(t0) && double.IsNaN(wakeGw) ? 1 : vf ? (Cfg.GwSec >= 30 ? 5 : 2) : Cfg.GwSec,   /* Penny stays light with the window open too */   /* just woke: every second until the router answers */   /* Off means off, view open or not */ netSec = Cfg.NetSec == 0 || Policy.NoInternetCheck ? 0 : Waking(t0) && !double.IsNaN(wakeGw) ? WakeStepSec(t0) : fast ? Math.Min(5, Cfg.NetSec) : Cfg.NetSec,   /* the open view or a call: every 5 s at most */   /* the internet check off means off, view open or not */ wifiSec = Cfg.WifiSec == 0 ? 0 : vf ? 10 : Cfg.WifiSec, appsSec = Cfg.AppsSec == 0 ? 0 : vf ? 2 : Cfg.AppsSec, procSec = ProcEvery(Cfg.AppsSec, vf, ProcsTab, AppsShown);
                    // 19 Dec (T5-14): on battery the background pace eases off - twice as slow unplugged, three times with battery saver on.
                    // Never for the open window, a call or a stream: those keep their pace.
                    if (!fast) { int pm = PowerSlow(t0); bool wk = Waking(t0); if (pm > 1) { gwSec = BatteryPace(gwSec, pm, wk); netSec = BatteryPace(netSec, pm, wk); wifiSec *= pm; appsSec *= pm; } }   /* 19 Dec PC review: not in the 2 minutes after a wake - "router back" was found up to 3x slower */
                    GwSecNow = gwSec; NetSecNow = netSec;   /* the pace the rings fill at (the overlay plots them by time) */
                    /* review r2: an address event alone (a VPN reconnecting, a new IPv6 prefix, a DHCP renew) isn't a new network - everything
                       is asked afresh only when the adapter or the router changed, after waking, or when every connection dropped */
                    /* review r3: a VPN going on or off and another Wi-Fi with the same router address are new networks too; an event that
                       arrives during the refresh is kept (the flag is cleared first) */
                    // 1.1.8 network check: a change is handled before this round's pings, not after them - a ping sent on the old network
                    // after the event was seen counted as a miss there (three of them logged an outage the moment a VPN connected), and
                    // it's compared with the network this PC joined, so a change the 30 s refresh saw first is never lost
                    if (netChanged && !netHard)
                    {
                        netChanged = false;
                        RefreshInterfaces(); lastIf = t0; if (wifiSec > 0) ProbeWifi();
                        if (!StillSameNet()) netChanged = true;
                    }
                    if (netChanged) { NewNetwork(); lastProxy = DateTime.MinValue; lastNet = DateTime.MinValue; lastDns = DateTime.MinValue; lastIf = t0; lastWifi = t0; RefreshInterfaces(); if (wifiSec > 0) ProbeWifi(); joinedId = NetId(); }   /* a VPN or a new network: no "not answering" or "DNS failing" from the last one - both are asked afresh at once */
                    if (gwSec > 0 && (t0 - lastGw).TotalSeconds >= gwSec - 0.2)
                    {
                        lastGw = t0;
                        string gw; lock (L) gw = Gateway != "" ? Gateway : Gateway6;   /* an IPv6-only network: its router is the IPv6 one */
                        var cm = Cost.Start(); double g = PingMs(gw); Cost.Stop("probe.router-ping", cm); WakeStep(t0, !double.IsNaN(g), false);
                        GwSample(g);
                    }
                    if (netSec > 0 && (t0 - lastNet).TotalSeconds >= netSec - 0.2)
                    {
                        lastNet = t0; var cmNet = Cost.Start();
                        string tgt; lock (L) tgt = Gateway == "" && Gateway6 != "" ? V6Target : NetTarget;   /* IPv6-only (NAT64): an IPv4 address can't be reached at all */
                        double n = PingMs(tgt); ViaTcpNow = false;
                        if (!double.IsNaN(n)) { icmpMiss = 0; lock (L) { NetIcmpEver = true; NetViaTcp = false; } }
                        // ping answered before but not now: after 3 misses in a row try TCP 443 too - ICMP blocked later (a new
                        // firewall rule, a VPN) while the web still works must not read as "the internet went quiet"
                        else if (!NetIcmpEver || ++icmpMiss >= 3) { IPAddress tip; if (IPAddress.TryParse(tgt, out tip)) { n = GamePing.TcpMs(tip, 443, 1500); if (!double.IsNaN(n)) { ViaTcpNow = true; lock (L) NetViaTcp = true; } } }
                        int route = -1; IPAddress tip4; if (IPAddress.TryParse(tgt, out tip4) && tip4.AddressFamily == AddressFamily.InterNetwork) route = Routes.WindowsPick(tip4);   /* the adapter Windows sends it out of (a full-tunnel VPN moves it) */
                        if (StoodStill(Clock.Mono, 0)) n = double.NaN;   /* asked before a sleep, answered after it: says nothing about the time between */
                        NetSample(n, tgt, route); ViaTcpNow = false; LookTwice();   /* 22 Dec: only when this address looks wrong - another one is asked before anything is blamed */
                        if (!NetEverReplied && double.IsNaN(n) && ++netFails >= 2) { netFails = 0; ti = (ti + 1) % targets.Length; lock (L) NetTarget = targets[ti]; }
                        // a work network that only lets the web out through a proxy: ping and direct 443 never answer there. Windows'
                        // proxy for the connectivity page is asked only then, and at most every 10 minutes (it can read a PAC file)
                        /* review r2: only with a router that answers (offline all night it's never asked), on its own thread with a 5 s cap - a WPAD
                           search or PAC download never stalls the router pings and Wi-Fi checks; the newest answer lands when it's ready */
                        bool gwOk; lock (L) gwOk = GwEverReplied;
                        if (!NetEverReplied && double.IsNaN(n) && gwOk && (t0 - lastProxy).TotalMinutes >= 10 && System.Threading.Interlocked.CompareExchange(ref proxyBusy, 1, 0) == 0)
                        {
                            lastProxy = t0;
                            /* review r3: no wait at all (5 s of paused pings on work networks); the answer lands only on the network it was asked for */
                            int g0 = netGen;
                            new Thread(() => { try { bool px = ProxyFor(ConnectUrl); if (g0 == netGen) NetProxied = px; } finally { System.Threading.Interlocked.Exchange(ref proxyBusy, 0); } }) { IsBackground = true, Name = "proxy" }.StartLow(ThreadPriority.BelowNormal);
                        }
                        string gwNow; lock (L) gwNow = Gateway != "" ? Gateway : Gateway6;
                        // the DNS lookup skips the cache, so it reaches the DNS server: at most once a minute, every 15 s with the view open
                        if ((gwNow != "" || VpnUp) && ((t0 - lastDns).TotalSeconds >= (vf ? 15 : 60) - 0.2 || (Waking(t0) && !double.IsNaN(wakeGw) && (t0 - lastDns).TotalSeconds >= WakeStepSec(t0) - 0.2))) { lastDns = t0; ProbeDns(); bool dok; lock (L) dok = !DnsFailedLast; WakeStep(t0, false, dok); }   /* no way out: a DNS failure would only be noise */
                        Cost.Stop("probe.internet+dns", cmNet);
                    }
                    // internet check turned off: forget what it measured, so old pings and loss are never judged as now
                    if (netSec == 0 && Cfg.NetSec == 0 && netDown >= 3) { Events.Add(1, "inet", "Internet check switched off while the internet was quiet - the outage log stops here"); netDown = 0; }
                    if (Cfg.GwSec == 0) lock (L) if (GwEverReplied || !double.IsNaN(GwPing.Last)) { GwPing.Clear(); GwLong.Clear(); GwHist.Clear(); GwSeq = 0; GwEverReplied = false; GwAnswering = false; }   /* 22 Dec (R119 Mika): off is off - no older green stays */
                    if (netSec == 0 && Cfg.NetSec == 0) lock (L) if (!double.IsNaN(Dns.Last) || DnsFailedLast) { Dns.Clear(); DnsFailedLast = false; NamesFailAt = DateTime.MinValue; }
                    if (netSec == 0 && Cfg.NetSec == 0) lock (L) if (NetEverReplied || !double.IsNaN(NetPing.Last)) { NetPing.Clear(); ClearNet(); Loss.Clear(); NetLate.Clear(); NetTries = 0; NetLostN = 0; NetEverReplied = false; NetNeverN = 0; NetIcmpEver = false; NetViaTcp = false; netDown = 0; }
                    // 1.1.8: a VPN or another Wi-Fi that the regular refresh notices first (its address event came before the adapter was up,
                    // or never came) is a new network too - it used to change the VPN flag quietly and keep the old network's history
                    if ((t0 - lastIf).TotalSeconds >= IfEvery) { lastIf = t0; var cm = Cost.Start(); RefreshInterfaces(); WatchGatewayMac(); LearnIsp(); Cost.Stop("probe.adapters", cm); if (!StillSameNet()) { netChanged = true; wake.Set(); } }
                    if (wifiSec > 0 && (t0 - lastWifi).TotalSeconds >= wifiSec - 0.2) { lastWifi = t0; var cm = Cost.Start(); ProbeWifi(); Cost.Stop("probe.wifi", cm); if (!StillSameNet()) { netChanged = true; wake.Set(); } }
                    if (appsSec > 0 && (t0 - lastConnT).TotalSeconds >= appsSec - 0.2) { var cm = Cost.Start(); ProbeConns(); Cost.Stop("probe.connections", cm); }
                    if (procSec > 0 && (t0 - lastProc).TotalSeconds >= procSec - 0.2) { lastProc = t0; var cm = Cost.Start(); ProbeProcesses(lastCpu, ref lastProcT); Cost.Stop("probe.programs", cm); }
                    if (Cfg.Call || (ViewOpen && ViewActive)) { var cm = Cost.Start(); ProbeCall(); Cost.Stop("probe.call", cm); } else lock (L) CallLikely = false;
                    if (Streams.Active) { var cm = Cost.Start(); Streams.Tick(this); Cost.Stop("probe.stream", cm); }
                    if (Cfg.TradeLive) Trading.Ensure(this);   /* market open: the broker check runs on its own thread, every 2 s   // a stream playing: one look at the whole path every 5 s */
                }
                catch (Exception e) { Program.Log("probe: " + e.Message); }
                // Sleep until the next job is due (2 s with the view open or a call; 1 s just after waking; up to 30 s on Penny).
                /* memory hunt 13 Dec: the window counts only while active; the smallest interval that's on by Math.Min, not an array + LINQ every loop */
                int pace = Waking(Clock.Mono) ? 1 : (ViewOpen && ViewActive) || CallLikely ? 2 : Streams.Active ? Streams.SampleSec : MinOn(MinOn(MinOn(MinOn(Cfg.GwSec, Cfg.NetSec), Cfg.WifiSec), Cfg.AppsSec), IfEvery);
                int wait = Math.Max(Waking(Clock.Mono) ? 1 : 2, pace) * 1000 - (int)(Clock.Mono - t0).TotalMilliseconds;
                StoodStill(Clock.Mono, Math.Max(0, wait) / 1000); if (wait > 0) wake.WaitOne(wait);
            }
        }

        // memory hunt 13 Dec: the smaller of two intervals, a 0 (off) one ignored
        static int MinOn(int a, int b) { return a <= 0 ? b : b <= 0 ? a : Math.Min(a, b); }
        public const string V6Target = "2606:4700:4700::1111";   /* 1.1.1.1's IPv6 address: the internet check on an IPv6-only network */
        public const string ConnectUrl = "http://www.msftconnecttest.com/connecttest.txt";
        int proxyBusy; volatile int netGen; DateTime netJoinedAt = Clock.Mono; bool gwNoted; public volatile bool NetProxied;   /* netGen: goes up with each new network; netJoinedAt: when this one was joined */   /* web traffic from this PC goes through a proxy (asked only while the internet hasn't answered) */
        // the proxy Windows would use for a web address: true when it isn't a direct connection
        public static bool ProxyFor(string url)
        {
            /* one GetProxy call (IsBypassed asked it a second time); a proxy on this PC (127.0.0.1 - a security tool or a debugger)
               isn't a work network's way out: a dead line behind it stays red */
            try { var u = new Uri(url); var p = HttpSmall.Proxy(); if (p == null) return false; var via = p.GetProxy(u); return via != null && via != u && !via.Equals(u) && !via.IsLoopback; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return false; }
        }
        // ---------- 1.1.8 network rules, out of the probe loop so the self-test can drive them with made-up samples
        DateTime movedAt = DateTime.MinValue; bool woke;
        internal volatile int VpnWay = -1; volatile List<int> vpnIdx = new List<int>();   /* does the internet go through the VPN? 1 yes, 0 no (a split VPN: company traffic only), -1 not known */
        string joinedId; int okRoute;   /* joinedId: the network this PC last started fresh on; okRoute: the adapter the internet last answered through */
        // one router ping's answer (NaN = no answer)
        internal void GwSample(double g)
        {
            lock (L)
            {
                GwPing.Add(g); if (GwEverReplied || !double.IsNaN(g)) { GwLong.Add(g); GwHist.Add(g); GwSeq++; } GwAt = Clock.Mono; if (!double.IsNaN(g)) GwEverReplied = true; GwAnswering = !double.IsNaN(g);
                DateTime up;
                if (!double.IsNaN(g) && Primary != null && ethUp.TryGetValue(Primary.Id, out up) && up != DateTime.MinValue)
                {
                    ethUp[Primary.Id] = DateTime.MinValue; double secs = (DateTime.Now - up).TotalSeconds;
                    if (secs >= 20) { LinkWait = DateTime.Now.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + " - cable in, " + secs.ToString("0", CultureInfo.CurrentCulture) + " s until the network answered"; Events.Add(1, "lan", "Cable plugged in: " + secs.ToString("0", CultureInfo.CurrentCulture) + " s until the network answered (spanning tree without port fast?)"); }
                }
            }
        }
        // what a check someone started saw when it tried a web page (nothing is sent for this). Not during an outage: that says enough by itself
        internal void PageSaw(bool ok, int epoch) { var s = Sit; if (epoch != Epoch || !ok && s != null && s.NoWayOut) return; lock (L) { PageState = ok ? 1 : -1; PageAt = Clock.Mono; } }
        void ClearNet() { NetLong.Clear(); NetMark.Clear(); NetWhen.Clear(); tcpRun = 0; }
        void KeepNet(double n) { NetLong.Add(n); NetMark.Add(GwSeq); NetWhen.Add((Clock.Mono - DateTime.MinValue).TotalSeconds); }
        // 22 Dec (truth test: 30% loss called "all quiet"): where ping isn't answered a connection is the measurement, and Windows sends a lost
        // first packet again after 1 s - so 1,008 ms where 6 is usual was most likely a second try. Most likely, not measured: it stays an
        // answer and never counts in the loss figure. It is kept beside it (NetLate), and the judge says "may be getting lost"
        internal static bool SecondTry(double ms, double[] before)
        {
            if (double.IsNaN(ms) || ms < 990) return false; var ok = before.Where(v => !double.IsNaN(v)).ToArray(); if (ok.Length < 3) return false;
            double usual = Ring.Middle(ok); return usual < 400 && ms >= 990 + usual * 0.5 && ms <= 1100 + usual * 2;
        }
        // one internet probe's answer (NaN = no answer), and the adapter Windows sent it out of (-1 = not known)
        internal void NetSample(double n, string tgt, int route)
        {
            bool chg = netChanged;   /* a network change seen while this probe was out: its miss belongs to the old network */
            bool moved = double.IsNaN(n) && okRoute > 0 && route > 0 && route != okRoute && (movedAt == DateTime.MinValue || (Clock.Mono - movedAt).TotalSeconds > 120);   /* 21 Dec (Tomas 9): moving back and forth isn't a new network each time - a half-working VPN; its misses count */   /* the way out moved (a full-tunnel VPN took the route after its address event) */
            if (moved) { movedAt = Clock.Mono; netHard = true; netChanged = true; wake.Set(); Program.Log("monitor: the route to " + tgt + " moved to another adapter - checking afresh"); }
            if ((chg || moved) && double.IsNaN(n) || chg && woke) return;   /* never a miss, never an outage: the next round starts this network afresh */
            if (!double.IsNaN(n) && route > 0) okRoute = route;
            if (route > 0) VpnWay = vpnIdx.Contains(route) ? 1 : 0;
            lock (L) { bool late = ViaTcpNow && !NetIcmpEver && SecondTry(n, NetPing.Values(30)); NetPing.Add(n); netAt = Clock.Mono; if (!double.IsNaN(n)) NetEverReplied = true; else if (!NetEverReplied) NetNeverN++; if (!double.IsNaN(n)) NetOkAt = Clock.Mono;
                /* a lost ping rescued by a connection: the address is there, but nothing is known about loss - neither an answer nor a miss. After ten
                   of them in a row ping itself is blocked here, and the connections are the measurement */
                bool rescued = ViaTcpNow && NetIcmpEver && !double.IsNaN(n); if (rescued) tcpRun++; else if (!double.IsNaN(n)) tcpRun = 0;
                if (NetEverReplied && (!rescued || tcpRun > 10)) { KeepNet(n); Loss.Add(double.IsNaN(n) ? 1 : 0); NetLate.Add(late ? 1 : 0); NetTries++; if (double.IsNaN(n)) NetLostN++; } }
            if (!NetEverReplied) return;
            if (double.IsNaN(n) && netDown >= 1 && OtherAnswers()) { netDown = 0; NamesOurs(); }   /* 22 Dec: only the measuring address is quiet - another one answers, so it's no outage */
            else if (double.IsNaN(n))
            {
                NamesMiss(); if (++netDown > 3 && netDown <= 12 && !gwNoted && RouterSilentNow()) { gwNoted = true; Events.Add(2, "gw", AdeeboMeter.L.T("Your router isn't answering either.")); }   /* review r3: a slower router check catches up within the next misses */
                if (netDown == 3) { netDownSince = DateTime.Now; netDownMono = Clock.Mono; gwNoted = false; if (RouterSilentNow()) { gwNoted = true; Events.Add(2, "gw", AdeeboMeter.L.T("Your router isn't answering either.")); }   /* Outages.CauseOf: level 2 "gw" at the start = the router, not the provider */ Events.Add(2, "inet", Voice.P("The internet went quiet - no replies from " + tgt + ".", "Internet unreachable (no reply from " + tgt + ").")); }
            }
            else { if (netDown >= 3) Events.Add(0, "inet", "Internet back after " + Timeline.Ago(Clock.Mono - netDownMono) + " (down " + (DateTime.Now - (Clock.Mono - netDownMono)).ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + " - " + DateTime.Now.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + ")"); NamesBack(netDown >= 3); netDown = 0; }
        }
        // ---------- 22 Dec (the true cause): a second, independent address - and, on a network where nothing was confirmed yet, Windows'
        // sign-in test - asked only while the first address looks wrong. Nothing extra is sent on a healthy line.
        internal readonly Ring Other = new Ring(30); DateTime otherAt = DateTime.MinValue, signAt = DateTime.MinValue; int signBusy; internal volatile int SignInSeen;   /* 1 = a sign-in page answers instead of Windows' test page */
        internal DateTime OtherAt { get { return otherAt; } }
        internal static string OtherOf(string target) { return target == V6Target ? "2001:4860:4860::8888" : target == "8.8.8.8" ? "1.1.1.1" : "8.8.8.8"; }
        internal bool LooksWrong()
        {
            if (NetProxied) return false; double[] v; bool vpn; lock (L) { v = NetPing.Values(10); vpn = VpnUp; } if (v.Length < 2) return false;
            if (v.Count(double.IsNaN) >= 2 || double.IsNaN(v[v.Length - 1]) && double.IsNaN(v[v.Length - 2])) return true;
            double ug, un, ms = Ring.Middle(v.Skip(Math.Max(0, v.Length - 5)).ToArray()); Baseline.Usual(Brain.NetKey, out ug, out un);
            return Situation.SlowLv(ms, un, vpn ? Situation.NetAmberVpn : Situation.NetAmber, vpn ? Situation.NetRedVpn : Situation.NetRed, vpn ? Situation.NetAmberVpn : Situation.NetAmber) > 0;
        }
        internal void OtherForTest(double ms) { OtherSample(ms, ms); }
        // ping: its own answer or NaN; up: how long it took to reach it at all - by ping, or by a connection, which resends what gets lost and so says nothing about loss
        internal void OtherSample(double ping, double up) { lock (L) { Other.Add(ping); OtherUp.Add(up); otherAt = Clock.Mono; } }
        internal void LookTwice() { bool wrong = LooksWrong(); if (wrong) SecondLook(); if (SignInSeen == 1 || UnconfirmedNow || wrong && !NetIcmpEver) SignLook(); }
        internal bool OtherAnswers() { lock (L) return (Clock.Mono - otherAt).TotalSeconds <= 3 * Math.Max(NetSecNow, 5) + 10 && !double.IsNaN(OtherUp.Last); }
        internal void SecondLook(bool now = false)
        {
            string tgt; bool dead; double age = (Clock.Mono - otherAt).TotalSeconds;
            lock (L) { if (age > SituationNow.OtherKeepSec) { Other.Clear(); OtherUp.Clear(); } tgt = OtherOf(Gateway == "" && Gateway6 != "" ? V6Target : NetTarget); var o = OtherUp.Values(4); dead = o.Length == 4 && o.All(double.IsNaN); }
            if (dead && age < 60 && !now) return;   /* a dead line is asked once a minute, so the router's own pings aren't held up */
            double ping = PingMs(tgt), ms = ping; if (double.IsNaN(ms)) { IPAddress ip; if (IPAddress.TryParse(tgt, out ip)) ms = GamePing.TcpMs(ip, 443, 1500); }
            OtherSample(ping, ms);
            // three in a row: the measuring address is the dead thing, not the line - the other one takes over, with a fresh count
            lock (L) { var o = Other.Values(3); if (Other.Values(30).All(double.IsNaN)) o = OtherUp.Values(3);   /* it never answers ping: being reached has to do */ var v = NetPing.Values(3); if (Gateway != "" && o.Length == 3 && v.Length == 3 && v.All(double.IsNaN) && !o.Any(double.IsNaN)) { Program.Log("monitor: " + NetTarget + " went quiet while " + tgt + " answers - measuring with that one"); NetTarget = tgt; Loss.Clear(); ClearNet(); KeepNet(ms); NetPing.Add(ms); Loss.Add(0); NetEverReplied = true; Other.Clear(); OtherUp.Clear(); otherAt = DateTime.MinValue; netDown = 0; NamesOurs(); } }
        }
        // Windows' own sign-in test, on a network where no ping was ever answered: at most every 5 minutes, every minute while a page is up
        void SignLook()
        {
            if (!Cfg.Portal || Policy.NoOnline || (Clock.Mono - signAt).TotalSeconds < (SignInSeen == 1 ? 60 : 300) || System.Threading.Interlocked.CompareExchange(ref signBusy, 1, 0) != 0) return;
            int g0 = netGen; bool ever; lock (L) ever = NetEverReplied; signAt = Clock.Mono;
            new Thread(() => { try { bool page = BreakCheck.IsSignIn(BreakCheck.SignInPage(), ever); if (g0 == netGen) SignInSeen = page ? 1 : 0; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("sign-in look: " + e.Message); } finally { System.Threading.Interlocked.Exchange(ref signBusy, 0); } }) { IsBackground = true, Name = "signin" }.StartLow(ThreadPriority.BelowNormal);
        }
        // 22 Dec (truth test): when two of the last ten went unanswered it asks up to 24 times (12 s at most) - a line that loses one in five needs that many to prove it
        // a check someone started: up to 9 questions at once, only when the address looks wrong and the background hasn't asked enough
        internal void LookAgain()
        {
            if (Cfg.NetSec == 0 || Policy.NoInternetCheck || !LooksWrong()) return;
            var t0 = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 24 && t0.Elapsed.TotalSeconds < 12; i++) { double[] o; double[] v; lock (L) { o = (Clock.Mono - otherAt).TotalSeconds <= 60 ? Other.Values(30) : new double[0]; v = NetPing.Values(30); } bool dead = v.Length > 1 && double.IsNaN(v[v.Length - 1]) && double.IsNaN(v[v.Length - 2]); if (o.Length >= (dead ? 2 : v.Skip(Math.Max(0, v.Length - 10)).Count(double.IsNaN) >= 2 ? 24 : v.Count(double.IsNaN) >= 3 ? 9 : 3)) return; SecondLook(true); }
        }
        // a new network (or a VPN on or off, or a wake-up): nothing measured on the last one is judged on this one
        internal void NewNetwork()
        {
            /* 21 Dec (Tomas 11): after a sleep it isn't known that anything changed - the outage before the lid closed is a real one */
            bool slept = woke; woke = false;
            if (netDown >= 3) Events.Add(1, "inet", (slept ? "PC slept" : "Network changed") + " while the internet was quiet (down since " + netDownSince.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + ") - checking afresh");
            netChanged = false; netHard = false; netGen++; netJoinedAt = Clock.Mono; gwNoted = false; icmpMiss = 0; okRoute = 0; VpnWay = -1;
            lock (L) { NetPing.Clear(); ClearNet(); Loss.Clear(); NetLate.Clear(); NetTries = 0; NetLostN = 0; NetEverReplied = false; NetNeverN = 0; NetIcmpEver = false; NetViaTcp = false; netDown = 0; GwPing.Clear(); GwLong.Clear(); GwHist.Clear(); GwSeq = 0; GwEverReplied = false; Dns.Clear(); DnsFailedLast = false; NamesFailAt = DateTime.MinValue; NamesBadAt = DateTime.MinValue; namesOut = 0; namesOpen = false; namesPrev = DateTime.MinValue; OutEnd = DateTime.MinValue; PageAt = DateTime.MinValue; PageState = 0; Other.Clear(); OtherUp.Clear(); otherAt = DateTime.MinValue; }
            SignInSeen = 0; signAt = DateTime.MinValue; NetProxied = false; gwMacKey = ""; gwMac = "";   /* a new network: its router is judged on its own, never on the last network's */
            WinNet.Forget();   /* Windows' "internet?" answer about the last network isn't this one's (a sign-in page must not look confirmed) */
        }
        // what makes a network this one: the adapter, its router, every VPN that's up, and the Wi-Fi name (Ssid last)
        internal string NetId() { lock (L) return IfaceId + "|" + Gateway + "|" + Gateway6 + "|" + Adapter + "|" + VpnUp + "|" + VpnSet + "|" + Ssid; }
        // the same network: every part alike, except a Wi-Fi name not known on one side (Windows hid it for a moment)
        internal static bool SameNet(string joined, string now)
        {
            if (joined == null || joined == now) return true;
            int a = joined.LastIndexOf('|'), b = (now ?? "").LastIndexOf('|'); if (a < 0 || b < 0) return false;
            if (joined.Substring(0, a) != now.Substring(0, b)) return false;
            string s1 = joined.Substring(a + 1), s2 = now.Substring(b + 1);
            return s1 == "" || s2 == "" || s1 == s2;
        }
        bool StillSameNet()
        {
            string now = NetId();
            if (!SameNet(joinedId, now)) return false;
            if (joinedId == null || joinedId.EndsWith("|", StringComparison.Ordinal)) joinedId = now;   /* first look, or the Wi-Fi name just became known */
            return true;
        }
        internal bool NetChangePending { get { return netChanged; } }
        internal void AddressEventForTest() { netChanged = true; }
        internal int JudgeForTest(out string head) { Judge(); head = headline; return level; }
        // the router answered on this network before and its newest ping (a recent one) didn't
        // review r2: 3 misses in a row (one lost ping isn't a dead router), and only a home router - a private address. A first hop on
        // the provider's side (a bridge-mode modem or fibre box, Starlink bypass on 100.64.x, a public gateway) going quiet is the provider's outage
        internal bool RouterSilentNow()
        {
            lock (L)
            {
                if (!(GwEverReplied && !GwAnswering && GwAt != DateTime.MinValue && (Clock.Mono - GwAt).TotalSeconds <= Math.Max(30, 3 * GwSecNow) && GwSecNow > 0)) return false;
                var v = GwPing.Values(3); if (v.Length < 3 || !v.All(double.IsNaN)) return false;
                return HomeRouter(Gateway != "" ? Gateway : Gateway6);
            }
        }
        // a router at home: 10/8, 172.16/12, 192.168/16, fc00::/7 or fe80::/10 - not the 100.64/10 shared range a provider hands out
        internal static bool HomeRouter(string ip)
        {
            System.Net.IPAddress a; if (!System.Net.IPAddress.TryParse((ip ?? "").Split('%')[0], out a)) return false;
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6) return a.IsIPv6LinkLocal || (a.GetAddressBytes()[0] & 0xFE) == 0xFC;
            var b = a.GetAddressBytes(); return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
        }
        static readonly string[] virtWords = { "vethernet", "hyper-v", "wsl", "docker", "virtualbox", "vmware", "virtual ethernet", "default switch", "vmnet", "host-only", "wi-fi direct", "loopback" };
        // a virtual switch or adapter (WSL, Hyper-V, Docker, VirtualBox, VMware): always "up", never the way to the internet
        public static bool IsVirtualNic(string nameAndDescription)
        {
            string d = (nameAndDescription ?? "").ToLowerInvariant();
            foreach (var w in virtWords) if (d.Contains(w)) return true;
            return false;
        }
        public static bool IsVirtualNic(NetworkInterface n) { return n.NetworkInterfaceType == NetworkInterfaceType.Loopback || IsVirtualNic(n.Name + " " + n.Description); }
        // a real cable or Wi-Fi adapter with a link (Windows' "network available" counts the virtual ones, which are always up)
        // 22 Dec: inside a virtual machine the only adapter is a "virtual" one, and with an external Hyper-V switch it carries the PC's own
        // line: a router behind it says it's the way out (WSL's, Docker's and host-only switches have none)
        static bool HasRouter(NetworkInterface n) { return n.NetworkInterfaceType != NetworkInterfaceType.Loopback && (n.GetIPProperties().DhcpServerAddresses.Count > 0 || n.GetIPProperties().GatewayAddresses.Any(g => g.Address != null && !g.Address.Equals(System.Net.IPAddress.Any) && !g.Address.Equals(System.Net.IPAddress.IPv6Any))); }   /* or a network handed it its address: then only the way out is missing */
        public static bool RealNicUp()
        {
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                    if (n.OperationalStatus == OperationalStatus.Up && !IsVpn(n) && (!IsVirtualNic(n) || HasRouter(n)) && (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)) return true;
            }
            catch (NetworkInformationException) { return true; }   /* can't tell: don't claim "not connected" */
            return false;
        }

        public static double PingMs(string host)
        {
            if (string.IsNullOrEmpty(host)) return double.NaN;
            try { using (var p = new Ping()) { var r = p.Send(host, 1000); return r.Status == IPStatus.Success ? Math.Max(1, r.RoundtripTime) : double.NaN; } }
            catch { return double.NaN; }
        }

        static readonly string[] vpnWords = { "vpn", "anyconnect", "globalprotect", "pangp", "juniper", "pulse", "fortinet", "forti", "wireguard", "tap-windows", "zscaler", "openvpn", "netskope", "f5 ", "ivanti", "checkpoint", "check point", "tailscale", "wintun", "cloudflare", "nordlynx", "zerotier", "mullvad", "protonvpn", "expressvpn", "surfshark", "sonicwall", "barracuda" };
        public static bool IsVpn(NetworkInterface n)
        {
            string d = (n.Description + " " + n.Name).ToLowerInvariant();
            // dial-up style links: VPNs (PPTP, L2TP, SSTP, IKEv2) - but a PPPoE broadband link is the internet itself, not a VPN
            if (n.NetworkInterfaceType == NetworkInterfaceType.Ppp) return d.IndexOf("pppoe", StringComparison.Ordinal) < 0 && d.IndexOf("broadband", StringComparison.Ordinal) < 0;
            foreach (var w in vpnWords) if (d.Contains(w)) return true;
            return false;
        }

        public void RefreshInterfaces()
        {
            try
            {
                NetworkInterface best = null, vpn = null; string gw = ""; bool winBest = false, phys = false; var vpnIds = new List<string>(); var vpnIx = new List<int>();
                var all = NetworkInterface.GetAllNetworkInterfaces();
                lock (L)
                {
                    foreach (var n in all.Where(x => x.NetworkInterfaceType == NetworkInterfaceType.Ethernet))
                        if (n.OperationalStatus != OperationalStatus.Up) ethUp.Remove(n.Id);
                        else if (!ethUp.ContainsKey(n.Id)) ethUp[n.Id] = ethSeen ? DateTime.Now : DateTime.MinValue;   /* up when AdeeboMeter started = unknown */
                    ethSeen = true;
                }
                // the adapter Windows itself would use toward the internet wins (route metrics included): a USB link to a lab
                // switch that hands out a gateway must not become "your network" while the internet goes over Wi-Fi
                int winIdx = Routes.WindowsPick(IPAddress.Parse("1.1.1.1"));
                foreach (var n in all)
                {
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (IsVpn(n)) { if (vpn == null) vpn = n; vpnIds.Add(n.Id); try { vpnIx.Add(n.GetIPProperties().GetIPv4Properties().Index); } catch { } continue; }   /* (tunnel adapters too - they are often the VPN) */
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    if (!IsVirtualNic(n) || HasRouter(n)) phys = true;   /* with or without a router: Wi-Fi off and cable out leave none */
                    string g = "";
                    foreach (var ga in n.GetIPProperties().GatewayAddresses)
                        if (ga.Address.AddressFamily == AddressFamily.InterNetwork && !ga.Address.Equals(IPAddress.Any)) { g = ga.Address.ToString(); break; }
                    if (g == "") continue;
                    int idx = -1; try { var p4 = n.GetIPProperties().GetIPv4Properties(); if (p4 != null) idx = p4.Index; } catch (NetworkInformationException) { }
                    if (winIdx > 0 && idx == winIdx) { best = n; gw = g; winBest = true; continue; }
                    if (winBest) continue;
                    if (best == null || (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet && best.NetworkInterfaceType != NetworkInterfaceType.Ethernet)) { best = n; gw = g; }
                }
                // no IPv4 way out anywhere: an IPv6-only network (NAT64 hotspots, some company SSIDs) is still a network - its
                // adapter with an IPv6 default gateway and a global address counts as connected, never "Wi-Fi is off"
                string gw6 = "";
                if (best == null)
                    foreach (var n in all)
                    {
                        if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel || IsVpn(n)) continue;
                        IPInterfaceProperties ip6; try { ip6 = n.GetIPProperties(); } catch (NetworkInformationException) { continue; }
                        var g6 = ip6.GatewayAddresses.Select(x => x.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6 && !a.Equals(IPAddress.IPv6Any));
                        bool global = ip6.UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6 && !u.Address.IsIPv6LinkLocal && !u.Address.IsIPv6SiteLocal && !IPAddress.IsLoopback(u.Address));
                        if (g6 != null && global) { best = n; gw6 = g6.ToString(); break; }
                    }
                // carry-over D1-A3: plugged in / joined, but the router never gave an address - Windows makes one up (169.254.x.x)
                string apipa = "";
                if (best == null || gw == "")   /* review r2: on an IPv6-only way out too - a failed IPv4 DHCP is named, never a green verdict */
                    foreach (var n in all)
                    {
                        if (best != null && n.Id != best.Id) continue;   /* review r3: on an IPv6-only way out only that adapter's own 169.254 counts - not a lab cable on another port */
                        if (n.OperationalStatus != OperationalStatus.Up || (n.NetworkInterfaceType != NetworkInterfaceType.Ethernet && n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 && n.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet) || IsVpn(n) || IsVirtualNic(n)) continue;   /* a Hyper-V / WSL switch with a 169.254 address isn't the culprit */
                        IPInterfaceProperties ipa; try { ipa = n.GetIPProperties(); } catch (NetworkInformationException) { continue; }
                        if (ipa.UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.Address.GetAddressBytes()[0] == 169 && u.Address.GetAddressBytes()[1] == 254)) { apipa = n.Name; break; }
                    }
                /* 26 Dec: what Windows is asked is asked before the lock - Home waited 0.4 s for it */
                int mtu = 0, vmtu = 0; string dns = "", lip = ""; NetworkInformationException gone = null;
                if (best != null) try { mtu = best.GetIPProperties().GetIPv4Properties().Mtu; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                if (vpn != null) try { vmtu = vpn.GetIPProperties().GetIPv4Properties().Mtu; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                try
                {
                    if ((vpn ?? best) != null)
                    {
                        var ds = (vpn ?? best).GetIPProperties().DnsAddresses;
                        var d = ds.FirstOrDefault(z => z.AddressFamily == AddressFamily.InterNetwork) ?? ds.FirstOrDefault(z => z.AddressFamily == AddressFamily.InterNetworkV6 && !z.IsIPv6LinkLocal && !z.IsIPv6SiteLocal);   /* 20 Dec: an IPv6-only network has a DNS server too */
                        if (d != null) dns = d.ToString();
                    }
                    if (best != null)
                    {
                        var us = best.GetIPProperties().UnicastAddresses.Select(z => z.Address).ToList();
                        var u = us.FirstOrDefault(z => z.AddressFamily == AddressFamily.InterNetwork) ?? us.FirstOrDefault(z => z.AddressFamily == AddressFamily.InterNetworkV6 && !z.IsIPv6LinkLocal && !z.IsIPv6Teredo);   /* 20 Dec: IPv6 only - the PC's own global address, never the link-local one */
                        if (u != null) lip = u.ToString();
                    }
                }
                catch (NetworkInformationException e) { gone = e; }   /* the adapter went away meanwhile: said below, as before */
                lock (L)
                {
                    if (!LinkRead) { LinkRead = true; linkReadAt = Clock.Mono; } Apipa = apipa;
                    if (best == null || Primary == null || best.Id != Primary.Id) pRx = -1;
                    Primary = best;
                    if (best != null)
                    {
                        Adapter = best.Name; AdapterKind = best.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "LAN";
                        LinkSpeed = best.Speed > 0 ? (best.Speed >= 1000000000 ? (best.Speed / 1e9).ToString("0.#", CultureInfo.CurrentCulture) + " Gb/s" : (best.Speed / 1e6).ToString("0", CultureInfo.CurrentCulture) + " Mb/s") : "";
                        Gateway = gw; Gateway6 = gw6; IfaceId = best.Id;
                        PrimaryMtu = mtu;
                    }
                    else { Adapter = ""; Gateway = ""; Gateway6 = ""; LinkSpeed = ""; IfaceId = ""; }
                    vpnIdx = vpnIx; VpnUp = vpn != null; VpnName = vpn != null ? vpn.Description : ""; VpnMtu = vmtu; vpnIds.Sort(StringComparer.Ordinal); VpnSet = string.Join(",", vpnIds); PhysUp = phys;
                    if (gone == null) { DnsServer = dns; LocalIp = lip; }
                }
                if (gone != null) throw gone;
                string a2, k2, g2, d2, v2, ip2; bool vp2; lock (L) { a2 = Adapter; k2 = AdapterKind; g2 = Gateway; d2 = DnsServer; vp2 = VpnUp; v2 = VpnName; ip2 = LocalIp; }
                IfEvents(a2, k2, g2, d2, vp2, v2, ip2);
                try { var c = new DriveInfo("C"); string cf = (c.AvailableFreeSpace / 1073741824.0).ToString("0", CultureInfo.CurrentCulture) + " GB free of " + (c.TotalSize / 1073741824.0).ToString("0", CultureInfo.CurrentCulture) + " GB"; lock (L) CFree = cf; } catch { }
            }
            catch (Exception e) { Program.Log("interfaces: " + e.Message); }
        }

        // D1-A1: at logon Windows may still be joining the network when AdeeboMeter starts - no "offline" verdict and no
        // "No network connection" event in the first 45 s; if it's still offline after that, both come as before
        readonly DateTime bornMono = Clock.Mono; const int JoinGraceSec = 45;
        bool InJoinGrace { get { return (Clock.Mono - bornMono).TotalSeconds < JoinGraceSec; } }
        internal void IfEvents(string adapter, string kind, string gw, string dns, bool vpn, string vpnName, string ip)
        {
            if (pAdapter == null && adapter == "" && InJoinGrace) return;   /* not decided yet: the first event waits for the network or the grace's end */
            if (pAdapter == null)
            {
                Events.Add(adapter == "" ? 2 : 3, "net", adapter == "" ? "No network connection" : "On " + kind + (adapter != kind ? " (" + adapter + ")" : "") + (gw != "" ? ", gateway " + gw : "") + (vpn ? ", VPN up" : ""));
            }
            else
            {
                if (adapter != pAdapter) Events.Add(adapter == "" ? 2 : 1, "net", adapter == "" ? Voice.P("Lost the network - you're offline, boss.", "Network connection lost.") : "Switched to " + kind + " (" + adapter + ")");
                else
                {
                    if (ip != "" && ip != pIp) Events.Add(1, "net", "IP address changed" + (pIp != "" ? " " + pIp + " → " + ip : " to " + ip));
                    if (gw != "" && gw != pGw) Events.Add(1, "net", "Gateway changed to " + gw);
                }
                if (vpn != pVpn) Events.Add(vpn ? 0 : 1, "vpn", vpn ? "VPN connected (" + Draw.Trunc(vpnName, 30) + ")" : Voice.P("VPN dropped.", "VPN disconnected."));
                if (dns != "" && dns != pDns) Events.Add(1, "dns", "DNS server changed to " + dns + (vpn ? " (via VPN)" : ""));
            }
            pAdapter = adapter; pGw = gw; pDns = dns; pVpn = vpn; pIp = ip;
        }

        // Self-test only: replays a realistic sequence of changes through the same code paths.
        public string SimulateForTest(StringBuilder log)
        {
            IfEvents("Wi-Fi", "Wi-Fi", "10.0.0.1", "64.71.255.204", false, "", "10.0.0.82");
            IfEvents("Wi-Fi", "Wi-Fi", "10.0.0.1", "10.8.0.53", true, "Example VPN Client Adapter", "10.0.0.82");
            IfEvents("Wi-Fi", "Wi-Fi", "10.0.0.1", "10.8.0.53", false, "", "10.0.0.90");
            IfEvents("Ethernet", "LAN", "192.168.1.1", "192.168.1.1", false, "", "192.168.1.20");
            WifiEvents("connected", "aa:bb:cc:00:00:01", "36", 80, 866);
            WifiEvents("connected", "aa:bb:cc:00:00:02", "36", 78, 866);
            WifiEvents("connected", "aa:bb:cc:00:00:02", "36", 40, 144);
            WifiEvents("disconnected", "", "", -1, -1);
            lock (L) { HasWifi = true; WifiSignal = 40; }
            for (int i = 0; i < 10; i++) Retx.Add(12);
            Judge();
            foreach (var e in Events.Recent(50)) log.AppendLine("      [" + e.Kind + "] " + e.Text);
            return hint;
        }

        // adapters, the router's MAC and the ISP: every 10 s, every minute on Penny (a cable or Wi-Fi change still wakes the loop at once)
        int IfEvery { get { return Cfg.Preset == "penny" ? 60 : ViewOpen && ViewActive ? 10 : 30; } }   /* 19 Dec (H3-9): a covered window is paced like a closed one */   /* adapters, the ARP table and drives: 10 s with the window open, 30 s otherwise */
        void ProbeDns()
        {
            int r0 = resumes; double ms; int rc = DnsTimeBounded("www.microsoft.com", out ms); if (rc == -1) return;   /* -1: the last lookup is still out - no second one on top */
            // tool-run 22 Nov: "DNS is slow (22116417 ms)" - a lookup that spanned sleep is no measurement, answered or failed (R2-038);
            // a real slow answer stays (only one longer than 2 minutes - Windows gives up long before - is taken as a sleep too)
            if (resumes != r0 || ms > 120000) return;
            bool failed = rc != 0 && rc != 9003 && rc != 9501;
            // carry-over D1-A2: one failure is asked again (another name, 2 s later) before the headline turns red - a single lost
            // UDP packet isn't "DNS lost the phone book"
            if (failed) { System.Threading.Thread.Sleep(2000); double ms2; int rc2 = DnsTimeBounded("www.cloudflare.com", out ms2); /* -1 (the first is still waiting after 7 s) is a failure too */ if (resumes != r0) return; if (!(rc2 != 0 && rc2 != 9003 && rc2 != 9501)) { failed = false; ms = ms2; } }
            NamesSample(failed, ms);
        }
        // one lookup's answer. A lookup that failed while the pings failed too is the line's, not the name server's: it isn't kept as a DNS failure once the
        // line is back. The ping before it and the one after it decide (no ping goes out while a lookup waits)
        int namesOut; bool namesOpen; DateTime namesPrev = DateTime.MinValue, namesLineAt = DateTime.MinValue;   /* the line's failures at the end of Dns; the last one is still waiting for the next ping; the name server's own failure before that one */
        internal DateTime OutFrom, OutTo, OutStart = DateTime.MinValue, OutEnd = DateTime.MinValue;   /* the last outage that took the lookups down too: by the clock, and by the steady one */
        internal void NamesSample(bool failed, double ms)
        {
            lock (L)
            {
                if (!failed) { NamesFailAt = DateTime.MinValue; NamesStrip(); namesOpen = false; }
                else
                {
                    if (!DnsFailedLast) NamesFailAt = Clock.Mono;
                    if (netDown > 0 && !OtherAnswers()) { namesOut++; namesLineAt = Clock.Mono; } else { namesOut = 0; namesPrev = NamesBadAt; NamesBadAt = Clock.Mono; namesOpen = true; }
                }
                DnsFailedLast = failed; Dns.Add(failed ? double.NaN : ms);
            }
        }
        // the line's failures leave the kept lookups (call it under L)
        void NamesStrip()
        {
            if (namesOut == 0) return; var v = Dns.Values(12); int n = v.Length; while (n > 0 && namesOut > 0 && double.IsNaN(v[n - 1])) { n--; namesOut--; }
            namesOut = 0; Dns.Clear(); for (int i = 0; i < n; i++) Dns.Add(v[i]);
        }
        /* what a name lookup takes now. The last one failed: no number - never the last good one beside "DNS isn't answering" (22 Dec, outside test) */
        internal double NamesMs(int last) { lock (L) return DnsFailedLast ? double.NaN : Dns.Avg(last); }
        void NamesMiss() { lock (L) if (namesOpen) { namesOpen = false; NamesBadAt = namesPrev; namesOut++; namesLineAt = Clock.Mono; } }
        void NamesOurs() { lock (L) { if (namesOut > 0) NamesBadAt = namesLineAt; namesOut = 0; namesOpen = false; } }   /* only the measuring address was quiet: the lookups failed by themselves */
        void NamesBack(bool wasOut)
        {
            lock (L)
            {
                namesOpen = false; if (!wasOut) return;
                if (namesOut > 0 || NamesBadAt != DateTime.MinValue && NamesBadAt >= netDownMono.AddSeconds(-60)) { OutStart = netDownMono; OutEnd = Clock.Mono; OutTo = DateTime.Now; OutFrom = OutTo - (Clock.Mono - netDownMono); }
                if (namesOut > 0) { NamesStrip(); if (!double.IsNaN(Dns.Last) || Dns.Values(1).Length == 0) { DnsFailedLast = false; NamesFailAt = DateTime.MinValue; } }   /* nothing is known about names until the next lookup, at most a minute away */
            }
        }
        // 21 Dec (a timeout everywhere): the lookup on its own thread, 5 s at most - DnsQuery waits for Windows' own retries (10-30 s)
        // and held the router and internet pings behind it. 5 s without an answer is a failed lookup (1460 = timed out); a lookup
        // still out when the next is due skips that one (-1)
        static volatile int dnsOut;
        static int DnsTimeBounded(string name, out double ms)
        {
            ms = double.NaN; if (System.Threading.Interlocked.CompareExchange(ref dnsOut, 1, 0) != 0) return -1;
            double m = double.NaN; int rc = 0;
            var t = System.Threading.Tasks.Task.Factory.StartNew(() => { try { rc = DnsTime(name, out m); } finally { System.Threading.Interlocked.Exchange(ref dnsOut, 0); } }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
            if (!t.Wait(5000)) { ms = 5000; return 1460; }
            ms = m; return rc;
        }
        // A real lookup that skips the local cache, so it measures the DNS server itself.
        public static int DnsTime(string name, out double ms)
        {
            IntPtr res; var sw = Stopwatch.StartNew();
            int rc = Native.DnsQuery(name, 1, 0x8, IntPtr.Zero, out res, IntPtr.Zero);
            ms = sw.Elapsed.TotalMilliseconds;
            if (res != IntPtr.Zero) Native.DnsRecordListFree(res, 1);
            return rc;
        }

        // Wi-Fi from netsh, read in any Windows language: whether it IS Wi-Fi comes from the adapter, not from the text;
        // the signal is the one "NN%" value; SSID / BSSID are never translated; channel and state know the common translations.
        // A location-blocked netsh (Windows 11) keeps Wi-Fi as Wi-Fi with the signal unknown - never "LAN", never "weak".
        static readonly string[] ChanKeys = { "channel", "kanal", "canal", "canale", "kanaal", "kanał", "チャネル", "チャンネル", "канал", "信道", "通道", "채널", "القناة" }, StateKeys = { "state", "status", "état", "etat", "estado", "stato", "zustand", "staat", "stan", "状態", "состояние", "durum", "状态", "狀態", "상태", "الحالة" };
        public static string NormState(string v)
        {
            v = (v ?? "").Trim().ToLowerInvariant();
            foreach (var d in new[] { "disconn", "getrennt", "déconnect", "deconnect", "desconect", "disconness", "niet verbonden", "rozłącz" }) if (v.Contains(d)) return "disconnected";
            foreach (var d in new[] { "切断", "отключ", "bağlantı kesildi", "已断开", "已中斷", "연결 끊김", "끊어", "غير متصل", "منفصل" }) if (v.Contains(d)) return "disconnected";
            foreach (var c in new[] { "connected", "verbunden", "connecté", "connecte", "conectado", "connesso", "verbonden", "połączon", "接続", "подключ", "bağlandı", "bağlı", "已连接", "已連線", "연결됨", "متصل" }) if (v.Contains(c)) return "connected";
            return v;
        }
        public static void ParseWifi(string outp, out int sig, out string ssid, out string ch, out string bssid, out string state, out int rate)
        {
            sig = -1; rate = -1; ssid = ""; ch = ""; bssid = ""; state = ""; int rateSeen = 0;
            foreach (var line in (outp ?? "").Split('\n'))
            {
                var m = Regex.Match(line, @"^\s*([^:]+?)\s*:\s*(.+?)\s*$"); if (!m.Success) continue;
                string k = m.Groups[1].Value.Trim(), kl = k.ToLowerInvariant(), v = m.Groups[2].Value;
                var pct = Regex.Match(v, @"^(?:(\d{1,3})\s*%|%\s*(\d{1,3}))$");   /* "74%", or Turkish "%74" */
                if (pct.Success && sig < 0) { int x; if (int.TryParse(pct.Groups[1].Success ? pct.Groups[1].Value : pct.Groups[2].Value, out x) && x <= 100) sig = x; }
                else if (k == "SSID") ssid = Program.Plain(v);
                else if ((k == "BSSID" || k == "AP BSSID" || k.IndexOf("BSSID", StringComparison.OrdinalIgnoreCase) >= 0) && Regex.IsMatch(v, "^[0-9a-fA-F]{2}([:-][0-9a-fA-F]{2}){5}$")) bssid = v;   /* "BSSID du point d'accès" too */
                else if (ChanKeys.Contains(kl)) ch = v;
                else if (StateKeys.Contains(kl)) state = NormState(v);
                else if (rateSeen < 2 && LinkInfo.RateKind(k) > 0) { int rk = LinkInfo.RateKind(k); rateSeen++; if (rk == 1 || (rk == 3 && rateSeen == 1)) { double r = LinkInfo.RateOf(v); if (r >= 0) rate = (int)r; } }   /* the receive rate, in any language ("144,4" too) */
            }
        }
        public volatile bool WifiBlocked;
        public static volatile bool GwAnswering;   /* did the router's last ping answer? (alerts word themselves from it)   // Windows hides Wi-Fi details until Location is allowed */
        void ProbeWifi()
        {
            bool wifi; lock (L) wifi = AdapterKind == "Wi-Fi";
            if (!wifi) { lock (L) { HasWifi = false; WifiSignal = -1; } WifiBlocked = false; return; }
            try
            {
                int sig, rate; string ssid, ch, bssid, state;
                // Windows' Wi-Fi service first: no program started. netsh only when this Windows can't answer that way.
                if (!wlanApiOk && (Clock.Mono - wlanApiOff).TotalMinutes >= 10) { wlanApiOk = true; wlanApiFails = 0; }   /* give the Wi-Fi service another go now and then (a restarted service, a driver update) */
                string prim; lock (L) prim = Primary != null ? Primary.Id : null;
                WlanApi.Now now = null; int rc = wlanApiOk ? WlanApi.Current(out now, prim) : -1;
                if (rc == -2) { wlanApiFails = 0; if (++wifiEmpty >= 3) lock (L) { HasWifi = true; WifiSignal = -1; Ssid = ""; Bssid = ""; WifiChannel = ""; RxRate = -1; } return; }   /* no Wi-Fi adapter at this moment (waking up): not a reason to give up on the service */
                if (rc == 5) { WifiBlocked = true; wifiEmpty = 0; lock (L) { HasWifi = true; WifiSignal = -1; } return; }
                if (rc == 0 && now != null) { wlanApiFails = 0; WifiBlocked = false; sig = now.Signal; ssid = now.Ssid; ch = now.Channel; bssid = now.Bssid; state = now.State; rate = now.Rate; }
                else
                {
                    if (rc != 0 && wlanApiOk && ++wlanApiFails >= 3) { wlanApiOk = false; wlanApiOff = Clock.Mono; Program.Log("Wi-Fi: Windows' Wi-Fi service didn't answer (" + rc + ") - reading netsh instead"); }
                    string outp = Job.Run(Job.Netsh, "wlan show interfaces", 3000);
                    if (LinkInfo.Blocked(outp)) { WifiBlocked = true; wifiEmpty = 0; lock (L) { HasWifi = true; WifiSignal = -1; } return; }
                    WifiBlocked = false;
                    outp = LinkInfo.ActiveBlock(outp); ParseWifi(outp, out sig, out ssid, out ch, out bssid, out state, out rate);
                }
                // netsh that timed out or answered nothing (a busy PC) is not "Wi-Fi gone": keep the last reading for up to three
                // empty answers (the adapter itself going away is seen at once - it stops being the Wi-Fi adapter above)
                if (state == "" && sig < 0 && ssid == "") { if (++wifiEmpty < 3) return; lock (L) { HasWifi = true; WifiSignal = -1; Ssid = ""; Bssid = ""; WifiChannel = ""; RxRate = -1; } return; }   /* nothing seen 3 times: no stale network name */
                wifiEmpty = 0;
                lock (L) { HasWifi = true; WifiSignal = sig; Ssid = ssid; WifiChannel = ch; Bssid = bssid; WifiState = state; RxRate = rate; }
                WifiEvents(state, bssid, ch, sig, rate);
            }
            catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is IOException || e is TimeoutException)) throw; if (++wifiEmpty >= 3) lock (L) WifiSignal = -1; }   /* netsh failing isn't "no network": the name stays */
        }
        int wifiEmpty, wlanApiFails; bool wlanApiOk = true; DateTime wlanApiOff;   /* three failed answers from the Wi-Fi service: netsh for the next 10 minutes, then the service again */

        // ARP spoofing alarm: the router's hardware address should not change while you stay on the same network.
        string gwMacKey = "", gwMac = ""; readonly Dictionary<string, DateTime> gwMacSeen = new Dictionary<string, DateTime>();
        // after sleep the PC may wake on another network with the same router address: start fresh, as on a network change
        volatile int resumes;
        public int Epoch { get { return netGen + resumes; } }   /* 19 Dec (T5-8): changes with every new network and every wake - a run that sees it change measured two networks */
        public void Resumed() { woke = true; resumes++; wlanApiOk = true; wlanApiFails = 0; netHard = true; netChanged = true; wakeAt = Clock.Mono; wakeGw = double.NaN; wake.Set(); }
        // 22 Dec: modern standby (S0) often ends without a word from Windows, and 3 lost pings before it plus a good one 8 hours later
        // read as an 8 hour outage. These checks run every few seconds: when they stood still for minutes, the PC slept. Started afresh
        // like any wake, but without the wake-up report (standby can wake many times a night)
        DateTime aliveAt = DateTime.MinValue; int aliveWait;
        internal bool StoodStill(DateTime now, int waitSec)
        {
            DateTime was = aliveAt; int w = aliveWait; aliveAt = now; aliveWait = waitSec; if (was == DateTime.MinValue || (now - was).TotalSeconds < w + 150) return false;
            Program.Log("monitor: nothing ran for " + (now - was).TotalMinutes.ToString("0", CultureInfo.InvariantCulture) + " min - the PC slept, checking afresh");
            woke = true; resumes++; wlanApiOk = true; wlanApiFails = 0; netHard = true; netChanged = true; return true;
        }
        // the wake-up report: seconds from waking until the router, then DNS, answered - logged once per wake as a "wake" event
        DateTime wakeAt = DateTime.MinValue; double wakeGw = double.NaN;
        // review 1.1.6 P1 #9: while waiting for DNS after a wake, back off - every 1, 2, 4, 8 then 16 s - not a lookup and a ping every second for 2 minutes
        int WakeStepSec(DateTime t0) { int k = Math.Max(0, Math.Min(4, (int)((t0 - wakeAt).TotalSeconds / 10))); return 1 << k; }
        internal static int BatteryPace(int sec, int pm, bool waking) { return waking || pm <= 1 ? sec : sec * pm; }   /* the wake steps (1 s, then 1-16 s) keep their pace on battery */
        bool Waking(DateTime t0) { return wakeAt != DateTime.MinValue && (t0 - wakeAt).TotalSeconds < 120; }
        void WakeStep(DateTime t0, bool gwOk, bool dnsOk)
        {
            if (wakeAt == DateTime.MinValue || t0 < wakeAt) return;   /* asked before the wake (it said "router -1.3 s") */
            if (gwOk && double.IsNaN(wakeGw)) wakeGw = (t0 - wakeAt).TotalSeconds;
            // review 1.1.6 P1 #3: with the internet check off DNS isn't asked - the wake report ends on the router, never "DNS didn't answer"
            if ((Cfg.NetSec == 0 || Policy.NoInternetCheck) && !double.IsNaN(wakeGw))
            { Events.Add(wakeGw > 30 ? 1 : 3, "wake", "Back online after waking: router " + wakeGw.ToString("0.#", CultureInfo.InvariantCulture) + " s (DNS not checked - the internet check is off)"); wakeAt = DateTime.MinValue; return; }
            bool timeout = (t0 - wakeAt).TotalSeconds >= 120;
            if ((dnsOk && (!double.IsNaN(wakeGw) || !GwEverReplied)) || timeout)   /* a router that never answers ping: DNS alone says the network is back */
            {
                var c = CultureInfo.InvariantCulture; double dn = dnsOk ? (t0 - wakeAt).TotalSeconds : double.NaN;
                if (!double.IsNaN(wakeGw)) Events.Add(wakeGw > 30 || double.IsNaN(dn) ? 1 : 3, "wake", "Back online after waking: router " + wakeGw.ToString("0.#", c) + " s" + (double.IsNaN(dn) ? " · DNS didn't answer within 2 minutes" : " · DNS " + dn.ToString("0.#", c) + " s"));
                else if (!double.IsNaN(dn)) Events.Add(dn > 30 ? 1 : 3, "wake", "Back online after waking: DNS " + dn.ToString("0.#", c) + " s (the router doesn't answer ping, so its time isn't known)");
                else Events.Add(1, "wake", GwEverReplied ? "Woke up, but the router didn't answer within 2 minutes" : "Woke up, but neither DNS nor the router answered within 2 minutes");
                wakeAt = DateTime.MinValue;
            }
        }
        // Your provider's name: the first public router after your own is theirs, and its reverse-DNS name usually says so
        // (what "nslookup <hop>" would show). Learned once per network: a 6-hop trace toward 1.1.1.1 and one name lookup.
        public volatile string Isp = ""; string ispKey = ""; volatile bool ispBusy;
        int ispTries; string ispNet = "";   /* retries for one network: only a trace that reached no public router is tried again (twice at most) */
        readonly Dictionary<string, string> ispKnown = new Dictionary<string, string>();   /* network -> provider ("" = asked, no name): once per network for the session, switching back too */
        void LearnIsp()
        {
            if (Report.Active) return;   /* the report never names the provider: no trace needed */
            string key; bool vpn; lock (L) { key = IfaceId + "|" + Gateway + "|" + Ssid; vpn = VpnUp; }
            if (key == ispKey || ispBusy || Cfg.NetSec == 0 || vpn || Gateway == "") return;
            string known; lock (ispKnown) if (ispKnown.TryGetValue(key, out known)) { ispKey = key; Isp = known; Mood.Isp = known; return; }
            if (key != ispNet) { ispNet = key; ispTries = 0; } ispKey = key; ispBusy = true; Isp = ""; Mood.Isp = "";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool answered = false;
                try
                {
                    var hops = DestCheck.TraceHops(IPAddress.Parse("1.1.1.1"), 6);
                    var first = hops.Select(h => h.Item1).FirstOrDefault(ip => ip != null && DestCheck.Kind(ip) == "public");
                    if (first != null)
                    {
                        answered = true;   /* a public router answered: its name (or none) is the answer for this network */
                        // bug-hunt L-75: Windows' name lookup can't be cancelled - so a hung one is never joined by a second
                        string name = ""; var prev = ptrTask;
                        if (prev == null || prev.IsCompleted) { var t = Task.Factory.StartNew(() => { try { return Native.PtrName(first); } catch { return ""; } }); ptrTask = t; if (t.Wait(3000)) name = t.Result; }
                        string owner = name != first ? DestCheck.OwnerOf(name) : null;
                        if (owner != null && owner != "cloudflare.com" && owner != "Cloudflare") { Isp = owner; Mood.Isp = owner; Program.Log("provider: " + owner); }
                    }
                }
                catch (Exception e) { Program.Log("isp: " + e.Message); }
                if (answered || ispTries >= 2) lock (ispKnown) ispKnown[key] = Isp;   /* the final word for this network */
                else { ispTries++; ispKey = ""; }   /* no public router answered (a transient failure): try again at the next check, twice at most */
                ispBusy = false;
            });
        }
        static volatile Task<string> ptrTask;
        void WatchGatewayMac()
        {
            string gw, key; lock (L) { gw = Gateway; key = IfaceId + "|" + Gateway + "|" + Ssid; }
            if (gw == "") { gwMacKey = ""; gwMac = ""; return; }
            string mac = ""; try { mac = Arp.MacOf(gw); } catch { }
            if (mac == "") return;
            if (key != gwMacKey) { gwMacKey = key; gwMac = mac; return; }   /* new network: just learn it */
            if (mac != gwMac && !(gwMacSeen.ContainsKey(mac) && (Clock.Mono - gwMacSeen[mac]).TotalMinutes < 10))
            {
                // changed once: a replaced router, a failover pair, or another network that happens to share the address - say so plainly
                Events.Add(1, "net", "Your router's hardware address changed (" + gwMac + " → " + mac + ") - a new or restarted router, a failover pair, or a different network with the same address.");
                gwMacSeen[gwMac] = Clock.Mono; gwMac = mac;
            }
            else if (mac != gwMac)
            {
                gwMacSeen[gwMac] = Clock.Mono; gwFlips++;
                // round 6 M-2: said once, then at most every 30 minutes with a count - a failover pair (or a real spoof) flipping every
                // 10 s must not flood the timeline and the day's log that should prove it
                if ((Clock.Mono - gwFlipSaid).TotalMinutes < 30) { gwMac = mac; return; }
                int flips = gwFlips; gwFlips = 0; gwFlipSaid = Clock.Mono;
                Events.Add(2, "net", (flips > 1 ? "[" + flips + " flips since the last note] " : "") + Voice.P("Your router's hardware address keeps flipping (" + gwMac + " → " + mac + ") on the same network. If nobody swapped the router, someone may be pretending to be it (ARP spoofing). Use the VPN until you know.",
                                             "Gateway hardware address (MAC) flips " + gwMac + " → " + mac + " on the same network - possible ARP spoofing."));
                gwMac = mac;
            }
        }
        int gwFlips; DateTime gwFlipSaid = DateTime.MinValue;
        // After a drop, ask Windows' own log why (a few seconds later, so the event is written).
        void ExplainWifiDrop()
        {
            // bug-hunt L-74: a timer waits the 4 s, not a pool thread asleep
            Task.Delay(4000).ContinueWith(_ =>
            {
                try { string err; var rows = EvLog.WifiDrops(0.05, out err); if (rows.Count > 0) Events.Add(1, "wifi", "Why: " + rows[0][1]); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("wifi drop why: " + e.Message); }
            });
        }
        // round 6 H6-M1: a roam, channel, link-rate or signal note is written at most every 5 minutes per kind - a sawtooth signal
        // or a flapping roam can't fill the timeline (300 entries) and the day's log; the skipped ones are counted in the next note
        readonly Dictionary<string, DateTime> wifiSaid = new Dictionary<string, DateTime>(); readonly Dictionary<string, int> wifiSkipped = new Dictionary<string, int>();
        // review 1.1.6 P1 #4: a roam is found by its sentence in English or in the language in use - the event text is translated
        static readonly string[] RoamEn = { "Wi-Fi hopped to another access point", "Wi-Fi roamed to another access point" };
        public static bool IsRoamText(string t)
        {
            if (string.IsNullOrEmpty(t)) return false;
            foreach (var en in RoamEn) { if (t.IndexOf(en, StringComparison.OrdinalIgnoreCase) >= 0) return true; string tr = AdeeboMeter.L.T(en); if (tr != en && t.IndexOf(tr, StringComparison.OrdinalIgnoreCase) >= 0) return true; }
            return t.IndexOf("roam", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("hopped", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        void WifiNote(string kind, string text)
        {
            DateTime t; int n;
            if (wifiSaid.TryGetValue(kind, out t) && (Clock.Mono - t).TotalMinutes < 5) { wifiSkipped.TryGetValue(kind, out n); wifiSkipped[kind] = n + 1; return; }
            wifiSkipped.TryGetValue(kind, out n); wifiSkipped[kind] = 0; wifiSaid[kind] = Clock.Mono;
            Events.Add(1, "wifi", text + (n > 0 ? " (and " + n + " more like it in the last minutes)" : ""));
        }
        void WifiEvents(string state, string bssid, string ch, int sig, int rate)
        {
            var now = DateTime.Now;
            if (pState != null)
            {
                if (state != pState && state.StartsWith("disconnected", StringComparison.Ordinal)) { Events.Add(2, "wifi", Voice.P("Wi-Fi dropped.", "Wi-Fi disconnected.")); ExplainWifiDrop(); }
                else if (state != pState && pState.StartsWith("disconnected", StringComparison.Ordinal) && state == "connected") Events.Add(0, "wifi", "Wi-Fi reconnected");
                if (bssid != "" && pBssid != "" && bssid != pBssid) { lastRoam = now; WifiNote("roam", Voice.P("Wi-Fi hopped to another access point", "Wi-Fi roamed to another access point") + " (ch " + ch + ", signal " + sig + "%, from " + pBssid + " to " + bssid + ")"); }
                else if (ch != "" && pCh != "" && ch != pCh) WifiNote("chan", "Wi-Fi channel changed " + pCh + " → " + ch);
                if (rate > 0 && pRate >= 50 && rate < pRate * 0.5) WifiNote("rate", "Wi-Fi link rate dropped " + pRate + " → " + rate + " Mb/s");
                if (sig >= 0 && pSig >= 0 && pSig - sig >= 25) { lastSigDrop = now; WifiNote("sig", "Wi-Fi signal fell to " + sig + "% (was " + pSig + "%)"); }
            }
            pState = state; pBssid = bssid; pCh = ch; pRate = rate; pSig = sig;
        }

        // Connection bursts and connections stuck knocking (SYN_SENT), from the socket table - no capture.
        void ProbeConns()
        {
            var now = Clock.Mono; double sec = Math.Max(1, (now - lastConnT).TotalSeconds); lastConnT = now;
            Dictionary<int, string> names; Dictionary<string, string> ipn; lock (L) { names = PidNames; ipn = IpNames; }
            List<Conn> list; try { list = Tables.Tcp(false, names); } catch { return; }
            if (prevKeys != null)
                foreach (var g in list.Where(c => !prevKeys.Contains(c.Key)).GroupBy(c => c.Proc))
                {
                    int n = g.Count();
                    if (n >= 30) Once("burst|" + g.Key, 300, 1, "conn", g.Key + Voice.P(" went on a spree: ", " opened ") + n + " new connections in " + sec.ToString("0", CultureInfo.CurrentCulture) + " s");
                }
            var syn = new HashSet<string>();
            foreach (var c in list.Where(x => x.State == "SYN_SENT"))
            {
                syn.Add(c.Key); DateTime first;
                if (!synFirst.TryGetValue(c.Key, out first)) synFirst[c.Key] = now;
                else if ((now - first).TotalSeconds >= 6)
                {
                    string h; string host = !string.IsNullOrEmpty(c.RemoteIp) && ipn.TryGetValue(c.RemoteIp, out h) ? h : c.RemoteIp;
                    Once("syn|" + c.Proc + "|" + c.RemoteIp + "|" + c.RemotePort, 300, 1, "conn", c.Proc + " is stuck connecting to " + host + ":" + c.RemotePort + Voice.P(" - knocking, nobody answers.", " (SYN_SENT)."));
                }
            }
            foreach (var k in synFirst.Keys.Where(x => !syn.Contains(x)).ToList()) synFirst.Remove(k);
            if (prevKeys == null) prevKeys = new HashSet<string>(); else prevKeys.Clear();   /* memory hunt 13 Dec: one set, refilled - not a new one every pass (only the probe thread uses it) */
            foreach (var c in list) prevKeys.Add(c.Key);
            try { Watch.Conns(this, list); } catch (Exception e) { Program.Log("watch: " + e.Message); }
            try { Streams.Conns(this, list); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("streams: " + e.Message); }
        }

        static readonly Dictionary<string, string> friendly = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ms-teams", "Teams" }, { "teams", "Teams" }, { "chrome", "Chrome" }, { "msedge", "Edge" }, { "outlook", "Outlook" }, { "olk", "Outlook" },
            { "onedrive", "OneDrive" }, { "MsMpEng", "Defender" }, { "firefox", "Firefox" }, { "Code", "VS Code" }, { "WINWORD", "Word" },
            { "EXCEL", "Excel" }, { "POWERPNT", "PowerPoint" }, { "putty", "PuTTY" }, { "explorer", "Explorer" }, { "slack", "Slack" },
            { "Zoom", "Zoom" }, { "pycharm64", "PyCharm" }, { "AdeeboMeter", "AdeeboMeter" }, { "FoxitPDFReader", "Foxit PDF" }
        };
        public static string Friendly(string n) { string f; return friendly.TryGetValue(n, out f) ? f : n; }
        public static string RawOf(string fn) { foreach (var kv in friendly) if (kv.Value == fn) return kv.Key; return fn; }

        void ProbeProcesses(Dictionary<int, TimeSpan> lastCpu, ref DateTime lastT)
        {
            DateTime now = Clock.Mono; double el = (now - lastT).TotalSeconds; lastT = now;
            var groups = new Dictionary<string, AppStat>(); var names = new Dictionary<int, string>(); var cur = new Dictionary<int, TimeSpan>();
            long wasAt = procsAt; procsAt = DateTime.UtcNow.ToFileTimeUtc();
            Action<int, string, long, TimeSpan?, long> one = (pid, raw, ws, t, born) =>
            {
                string fn = Friendly(raw); names[pid] = fn;
                AppStat a; if (!groups.TryGetValue(fn, out a)) { a = new AppStat { Name = fn }; groups[fn] = a; }
                a.Count++; if (a.Count == 1) a.NoCpu = true; if (a.Pid == 0) a.Pid = pid;
                a.Mem += ws;
                if (t.HasValue) { cur[pid] = t.Value; TimeSpan pt; bool since = wasAt > 0 && born > wasAt; double sh = Culprit.Share(t.Value, !since && lastCpu.TryGetValue(pid, out pt) ? pt : (TimeSpan?)null, since, el, Cores); if (!double.IsNaN(sh)) { a.NoCpu = false; a.Cpu += sh; } }
            };
            // 2 Dec: one list from Windows, nothing opened (ProcSnap); Process only where that list isn't available
            var all = ProcSnap.Take();
            if (all != null) { foreach (var p in all) if (p.Pid != 0) one(p.Pid, p.Name, p.Mem, p.Cpu, p.Born); }
            else
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        if (p.Id == 0) continue;
                        long ws = 0; try { ws = p.WorkingSet64; } catch { }
                        TimeSpan? t = null; try { t = p.TotalProcessorTime; } catch { }
                        one(p.Id, p.ProcessName, ws, t, 0);
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            lastCpu.Clear(); foreach (var kv in cur) lastCpu[kv.Key] = kv.Value;
            lock (L) { Apps = groups.Values.ToList(); PidNames = names; appReads.Insert(0, new KeyValuePair<double, List<AppStat>>(el, Apps)); double kept = 0; int n = 0; while (n < appReads.Count && kept < 10) kept += Math.Max(0, appReads[n++].Key); if (n > 8) n = 8; appReads.RemoveRange(n, appReads.Count - n); }
        }
        readonly List<KeyValuePair<double, List<AppStat>>> appReads = new List<KeyValuePair<double, List<AppStat>>>();   /* the last 10 s of program readings, newest first (guarded by L) */
        long procsAt;   /* when the programs were last read, in Windows' own time (only the probe thread uses it) */

        void ProbeCall()
        {
            // Teams opens UDP media sockets (default 50000-50059) only while a call is running.
            bool call = false; Dictionary<int, string> names; lock (L) names = PidNames;
            if (!names.ContainsValue("Teams")) { lock (L) CallLikely = false; if (prevCall) Events.Add(0, "call", "Teams call ended (Teams closed)"); prevCall = false; return; }
            foreach (var u in Tables.Udp())
            {
                string n; if (!names.TryGetValue(u.Value, out n) || n != "Teams") continue;
                if (u.Key >= 50000 && u.Key <= 50059) { call = true; break; }
            }
            lock (L) CallLikely = call;
            if (call != prevCall) Events.Add(0, "call", call ? "Teams call started" : "Teams call ended");
            prevCall = call;
        }

        // Names for remote IPs, read from Windows' own DNS cache - no network traffic.
        public void RefreshIpNames() { lock (nameLook) RefreshIpNames0(); }   /* the Streams page and the engineer view can both ask: one at a time */
        void RefreshIpNames0()
        {
            var map = new Dictionary<string, string>(); var seen = new HashSet<string>(); int fresh = 0;
            IntPtr table;
            try
            {
                if (!Native.DnsGetCacheDataTable(out table)) return;
                IntPtr e = table; int count = 0; int P = IntPtr.Size;
                while (e != IntPtr.Zero)
                {
                    IntPtr next = Marshal.ReadIntPtr(e, 0), pName = Marshal.ReadIntPtr(e, P);
                    int type = Marshal.ReadInt16(e, 2 * P) & 0xFFFF;
                    string name = pName != IntPtr.Zero ? Marshal.PtrToStringUni(pName) : null;
                    if (name != null && (type == 1 || type == 28) && count++ < 3000)
                    {
                        // bug-hunt M-17: a name looked up in the last 5 minutes reuses its answer; at most 200 new lookups a refresh
                        string nk = type + "|" + name; seen.Add(nk); Tuple<DateTime, Dictionary<string, string>> c;
                        if (nameLook.TryGetValue(nk, out c) && (Clock.Mono - c.Item1).TotalMinutes < 5) { foreach (var kv in c.Item2) map[kv.Key] = kv.Value; }
                        else if (fresh < 200) { fresh++; var one = new Dictionary<string, string>(); LookupCached(name, (short)type, one); nameLook[nk] = Tuple.Create(Clock.Mono, one); foreach (var kv in one) map[kv.Key] = kv.Value; }
                        else if (c != null) foreach (var kv in c.Item2) map[kv.Key] = kv.Value;
                    }
                    if (pName != IntPtr.Zero) Native.DnsFree(pName, 0);
                    Native.DnsFree(e, 0);
                    e = next;
                }
            }
            catch (Exception ex) { Program.Log("dns cache: " + ex.Message); }
            foreach (var gone in nameLook.Keys.Where(z => !seen.Contains(z)).ToList()) nameLook.Remove(gone);   /* names that left Windows' cache */
            // Some Windows builds hand back an empty table from that API. Then read the same cache the way Windows' own
            // ipconfig /displaydns shows it - still offline, only while the engineer view is open, at most every 30 s.
            /* memory hunt 13 Dec: ViewOpen - as the comment says, only while the window is open (it ran every 2-5 min with only the widget) */
            if (map.Count == 0 && ViewOpen && !dnsCacheLocked && (Clock.Mono - lastDisplayDns).TotalSeconds >= (emptyDisplayDns >= 2 ? 300 : 120))   /* every 2 min; two empty answers in a row: every 5 min (bug-hunt M-17) */
            {
                lastDisplayDns = Clock.Mono;
                try
                {
                    string outp = Job.Run(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/displaydns", 5000) ?? "";
                    // Some Windows builds keep the DNS cache admin-only. Then stop asking: names come from live capture instead.
                    /* 19 Dec (T172-3): ipconfig's refusal is in the Windows language - a short answer (a heading and a sentence) with no record separators (dashes) or addresses is the refusal in any language; an empty cache is the heading alone */
                    bool refusal = outp.IndexOf("elevation", StringComparison.OrdinalIgnoreCase) >= 0 || (outp.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Count(z => z.Trim() != "") >= 2 && outp.Length < 600 && outp.IndexOf("-----", StringComparison.Ordinal) < 0 && !System.Text.RegularExpressions.Regex.IsMatch(outp, @"\b[0-9]{1,3}(\.[0-9]{1,3}){3}\b"));
                    if (refusal) { dnsCacheLocked = true; Program.Log("DNS cache is admin-only on this PC"); }
                    else { ParseDisplayDns(outp, map); emptyDisplayDns = map.Count == 0 ? emptyDisplayDns + 1 : 0; }
                }
                catch (Exception ex) { Program.Log("displaydns: " + ex.Message); }
            }
            if (map.Count == 0) { lock (L) if (IpNames.Count > 0) return; }   /* keep the last good names rather than blanking them */
            lock (L) IpNames = map;
        }
        readonly Dictionary<string, Tuple<DateTime, Dictionary<string, string>>> nameLook = new Dictionary<string, Tuple<DateTime, Dictionary<string, string>>>();   /* guarded by locking itself */
        DateTime lastDisplayDns = DateTime.MinValue; int emptyDisplayDns; public volatile bool dnsCacheLocked;
        static readonly char[] IpChars = { '.', ':' };
        // Each block starts with the queried name over a dashed line; any record line whose value is an IP maps that IP to the name.
        public static void ParseDisplayDns(string text, Dictionary<string, string> map)
        {
            if (string.IsNullOrEmpty(text)) return;
            string header = null, prev = null; int n = 0;
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("----", StringComparison.Ordinal)) { header = prev; continue; }
                if (line != "") prev = line;
                if (header == null || header.Length > 253) continue;
                int c = line.LastIndexOf(" : ", StringComparison.Ordinal); if (c < 0) continue;
                string v = line.Substring(c + 3).Trim(); IPAddress ip;
                if (v.IndexOfAny(IpChars) < 0 || !IPAddress.TryParse(v, out ip)) continue;
                string k = ip.ToString();
                if (!map.ContainsKey(k)) map[k] = header.TrimEnd('.');
                if (++n > 5000) break;
            }
        }
        static void LookupCached(string name, short type, Dictionary<string, string> map)
        {
            IntPtr res;
            if (Native.DnsQuery(name, type, 0x10 /*NO_WIRE_QUERY: cache only*/, IntPtr.Zero, out res, IntPtr.Zero) != 0 || res == IntPtr.Zero) return;
            try
            {
                int P = IntPtr.Size, typeOff = 2 * P, dataOff = 2 * P + 16;
                for (IntPtr r = res; r != IntPtr.Zero; r = Marshal.ReadIntPtr(r, 0))
                {
                    int t = Marshal.ReadInt16(r, typeOff) & 0xFFFF;
                    string ip = null;
                    if (t == 1) ip = new IPAddress((uint)Marshal.ReadInt32(r, dataOff)).ToString();
                    else if (t == 28) { var b = new byte[16]; Marshal.Copy(r + dataOff, b, 0, 16); ip = new IPAddress(b).ToString(); }
                    if (ip != null && !map.ContainsKey(ip)) map[ip] = name;
                }
            }
            finally { Native.DnsRecordListFree(res, 1); }
        }

        public List<Conn> Connections(bool includeIdle)
        {
            Dictionary<int, string> names; Dictionary<string, string> ipn; lock (L) { names = PidNames; ipn = IpNames; }
            var list = Tables.Tcp(includeIdle, names);
            if (includeIdle)
                foreach (var u in Tables.Udp())
                {
                    string n; names.TryGetValue(u.Value, out n);
                    list.Add(new Conn { Key = "U|" + u.Key + "|" + u.Value, Proto = "UDP", State = "BOUND", Local = "*:" + u.Key, Remote = "*", RemoteIp = "", LocalPort = u.Key, Pid = u.Value, Proc = n ?? "pid " + u.Value });
                }
            foreach (var c in list)
            {
                string h;
                if (!string.IsNullOrEmpty(c.RemoteIp) && ipn.TryGetValue(c.RemoteIp, out h)) { c.Host = h; c.HostFrom = "DNS cache"; }
                else if (c.State == "LISTEN") c.Host = "listening";
                else if (c.State == "BOUND") c.Host = "bound, not connected";
                else c.Host = c.RemoteIp;
            }
            return list;
        }

        // how often every program's processor time is read (the "who uses the most" line and the top lists come from it): with
        // only a widget that shows no apps at most every 15 s - the busy-PC line reads the last list, it never reads one itself
        internal static int ProcEvery(int appsSec, bool viewOpen, bool procsTab, bool appsShown) { return appsSec == 0 ? 0 : viewOpen ? (procsTab ? 2 : 4) : appsShown ? appsSec : Math.Max(appsSec, 15); }
        // ---------- verdict, every 10 s
        public List<AppStat> TopApps(bool byCpu, int n, bool closableOnly)
        {
            List<AppStat> apps; lock (L) apps = Apps;
            return apps.Where(a => a.Name != "Idle" && a.Name != "Memory Compression" && (!closableOnly || !notClosable.Contains(a.Name) && !Culprit.IsWindows(a.Name)))
                       .OrderByDescending(a => byCpu ? a.Cpu : a.Mem).Take(n).ToList();
        }
        static readonly HashSet<string> notClosable = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Idle", "System", "Registry", "Memory Compression", "svchost", "Defender", "csrss", "dwm", "Explorer", "lsass", "AdeeboMeter", "smss", "wininit", "services", "MsSense", "SearchHost", "Secure System", "MsMpEng" };

        public volatile Culprit.Pick Busiest;   /* who keeps the processor busy, made with every verdict (Culprit) */
        void Judge()
        {
            double cpu = Cpu.Avg(10), mem = Mem.Avg(10), com = Commit.Avg(10), disk = Disk.Avg(10);
            double gw, net, dns, loss, jit; bool hasWifi, vpn, netEver, gwEver, call, dnsFail, noV4, physUp; int sig; string gwAddr; string apipaNow;
            lock (L)
            {
                gwAddr = Gateway != "" ? Gateway : Gateway6;
                gw = GwPing.Avg(5); net = NetPing.Avg(3); dns = DnsMedian(Dns.Values(3)); loss = NetEverReplied ? Loss.Avg(10) * 100 : double.NaN; jit = NetPing.Jitter(10);
                hasWifi = HasWifi; sig = WifiSignal; vpn = VpnUp; netEver = NetEverReplied; gwEver = GwEverReplied; if (Cfg.WifiSec == 0) sig = -1;   /* the Wi-Fi check is off: an old signal is not a verdict */ call = CallLikely; dnsFail = DnsFailedLast; apipaNow = Apipa; noV4 = Gateway == "" && Gateway6 != ""; physUp = PhysUp;
            }
            // 5 Dec (Adeeb, from 1.1.7: "memory was full, the warning never went away"): memory over 90% alone was red for as long as
            // it stayed there - and Windows runs at 90%+ on many PCs with nothing wrong (cache, compressed memory). Now red only when it
            // hurts: Windows close to running out (commit over 92%), or memory over 95% while the disk is busy (swapping). Full but
            // calm is amber; "full" starts at 90% and ends below 85% (no flicker); amber that hasn't changed in 10 minutes is said
            // once on Home in a quiet line and stops colouring the corner (MemCalm)
            int memLv = MemLevel(mem, com, disk, ref memHigh);
            int cpuLv = cpu > 88 ? 2 : cpu > 80 ? 1 : 0;
            bool memCalm = MemCalm(memLv, cpuLv, mem, ref memOn, ref memSince, ref memLast, Clock.Mono); memCalmed = memCalm;   /* said once on Home; the corner's This PC dot and the buddy calm down too (review 5 Dec) */
            bool offline = Offline(gwAddr, vpn, physUp);   /* no way out at all: Wi-Fi off, cable out, airplane mode */
            bool joining = offline && InJoinGrace && pAdapter == null;   /* D1-A1: just started, never been online yet - give Windows a moment */
            if (joining) offline = false;
            if (offline && !offlineNow) Events.Add(1, "net", "No network on this PC (Wi-Fi off, cable out or airplane mode)");   /* 1.1.8: Outages.CauseOf - a gap you made isn't an outage */
            offlineNow = offline; noWayNow = offline && physUp && apipaNow == "";   /* 22 Dec: a link, but no router to go out through - never called "no cable" */
            int dnsN = Dns.Values(3).Count(v => !double.IsNaN(v));
            int never; bool icmpEver, proxied = NetProxied; lock (L) { never = NetNeverN; icmpEver = NetIcmpEver; }
            // a new network where only TCP 443 has answered (no ping reply, no name lookup yet): a sign-in page can accept TCP
            // and still block everything - not confirmed, so not green
            // review r2: a sign-in page answers DNS too, so a name lookup alone doesn't confirm it - Windows' own verdict (the network
            // icon's, read without sending anything: WinNet) saying "local network only" keeps it unconfirmed. Not behind a proxy,
            // where Windows' own test can fail while the web works.
            bool tcpOnly = Unconfirmed(netEver, icmpEver, dnsFail, dnsN, proxied, (Clock.Mono - netJoinedAt).TotalSeconds, WinNet.Internet);   /* review r3: Windows' "local only" is trusted for the first 10 minutes on a network - a network that blocks Windows' own test page must not stay "not confirmed" for good */
            tcpOnlyNow = tcpOnly;
            // 22 Dec (the true cause): the same judgement every page and check uses (Situation); this only words it for Home
            var x = SituationNow.Of(this); x.Joining = joining; x.Offline = offline; x.NoAddress = apipaNow != "" && !noV4; if (Cfg.NetSec == 0) x.NetStale = true;
            var sit = Situation.Judge(x); situation = sit; var f = sit.Top; Func<Situation.Kind, bool> has = k => f != null && f.K == k;
            int pc = sit.Of(Situation.Part.Pc), link = sit.Of(Situation.Part.Link), isp = sit.Of(Situation.Part.Line), dn = sit.Of(Situation.Part.Names), web = sit.Of(Situation.Part.Web);
            if (joining) link = 3; int inet = joining || isp == 3 || sit.NoNet ? 3 : Math.Max(isp, web == 3 ? 0 : web); if (inet < 2 && tcpOnly) inet = 3; if (sit.NoNet && isp == 0) isp = 3; if (joining) { isp = 3; dn = 3; }
            if (inet < 1 && (sit.Page < 0 || sit.Out)) inet = 3; if (dn == 0 && sit.NamesLately) dn = 3;   /* not plain green: see Doubt */
            if (sit.RouterQuiet && link == 0 && !hasWifi) link = 3;   /* a router that never answers ping: not a fault, not a measurement */
            path = new[] { pc == 3 ? 0 : pc, link, isp, dn, inet };
            proxiedNow = proxied && !netEver && inet == 3;

            var top = TopApps(false, 2, false); var topShut = TopApps(false, 2, true); List<AppStat> appsNow; lock (L) appsNow = Culprit.Over(appReads, 10); var busiest = Culprit.Of(appsNow, cpu); Busiest = busiest;   /* 21 Dec (Ines): who really uses the most, Windows' own parts too, by their plain names; topShut: the ones you can close */
            Func<List<AppStat>, string> two = l => l.Count == 0 ? AdeeboMeter.L.T("Your apps") : l.Count == 1 ? AdeeboMeter.L.Iso(Culprit.Said(l[0].Name) + " (" + Draw.MemStr(l[0].Mem) + ")") : AdeeboMeter.L.F("{0} and {1}", Culprit.Said(l[0].Name) + " (" + Draw.MemStr(l[0].Mem) + ")", Culprit.Said(l[1].Name));
            string t1 = top.Count > 0 ? Culprit.English(top[0].Name) + " (" + Draw.MemStr(top[0].Mem) + ")" : "your apps", t2 = top.Count > 1 ? Culprit.English(top[1].Name) : "";
            string hogs = t1 + (t2 != "" ? " and " + t2 : ""), hogsT = two(top);   /* hogs: the buddy's English line; hogsT: the plain one, in your language */
            string linkName = hasWifi ? "Wi-Fi" : AdeeboMeter.L.T("local network");   /* 24 Nov: the status sentences are templates, so they translate */
            waiting = false;
            if (joining) Set(0, Voice.P("Just woke up - waiting for Windows to join the network.", "Starting - waiting for Windows to join the network."));
            else if (f != null && f.Lv == 2 || f != null && !(call && jit > 30)) Set(f.Lv, HeadFor(f, x, sit, apipaNow, linkName, mem, cpu, busiest, hogs, hogsT) + SituationNow.Also(sit.Second));
            else if (call && jit > 30) Set(1, string.Format(Voice.P("Call getting wobbly (jitter {0}). If faces freeze, turn video off - audio will survive.", "Your call may stutter: the line is unsteady (the delay varies by {0}). If it does, turn video off."), Draw.Fmt(jit, "0", " ms")));
            else if (sit.Has(Situation.Kind.Unconfirmed) && (Clock.Mono - netJoinedAt).TotalSeconds < 45) { Set(0, AdeeboMeter.L.T("Checking your connection...")); waiting = true; }   /* 22 Dec: the first checks aren't back yet - no sign-in page is meant */
            else if (sit.Has(Situation.Kind.Unconfirmed)) { Set(0, AdeeboMeter.L.T("Connected, but the internet isn't confirmed yet. Open your browser: a sign-in page may be waiting.")); waiting = true; }
            else if (sit.Has(Situation.Kind.Proxy)) { Set(0, AdeeboMeter.L.T("Web pages go through a proxy on this network, so the internet can't be checked directly. No fault seen.")); waiting = true; }
            else if (call && sit.Lv == 0 && !sit.Has(Situation.Kind.Thin)) Set(0, Voice.P("Call looks smooth. Go impress them.", "No trouble seen on your side of this call."));   /* hunt 19 T15-1: a slow leg or a busy PC is said, even in a call */
            else if (noV4 && apipaNow != "") Set(1, AdeeboMeter.L.F("{0} is only half connected: the router gave it no IPv4 address, so some sites and apps may fail. Reconnect; if that doesn't help, restart the router.", apipaNow));
            // review 1.1.6 D1 #1: nothing past this PC measured yet (or every check is off) - say so, never a green "all quiet" from no data
            else if (sit.Few) { Set(0, AdeeboMeter.L.T("Checking your connection...")); waiting = true; }   /* the first seconds on a network: too early for "all quiet" */
            else if (sit.NoNet && (sit.NoRouter || sit.RouterQuiet) && sit.NoNames) { Set(0, Cfg.NetSec == 0 && Cfg.GwSec == 0 ? AdeeboMeter.L.T("Nothing measured - the router and internet checks are off in Settings.") : Cfg.NetSec == 0 && sit.RouterQuiet ? AdeeboMeter.L.T("Your router never answers checks and the internet check is off in Settings, so nothing is said about the connection.") : AdeeboMeter.L.T("Checking your connection...")); waiting = true; }
            // hunt 19 T15-1: the internet leg not measured (its check off or stale) - never "All quiet" over it
            else if (sit.NoNet) { Set(0, Cfg.NetSec == 0 ? AdeeboMeter.L.T("Your router answers - the internet check is off in Settings, so the internet isn't judged.") : AdeeboMeter.L.T("Your router answers - the internet hasn't been checked lately.")); waiting = true; }
            else if (sit.Doubt && f == null) { Set(0, SituationNow.DoubtText(sit)); waiting = true; }
            else if (sit.Has(Situation.Kind.Thin)) { Set(0, SituationNow.Thin(sit.Get(Situation.Kind.Thin))); waiting = true; }   /* never "All quiet" beside its own loss */
            else if (sit.Has(Situation.Kind.Space)) Set(0, SituationNow.Room(sit.Get(Situation.Kind.Space)));
            else if (memCalm) Set(0, AdeeboMeter.L.F("Memory use is high ({0}%), as usual on this PC, and it isn't causing trouble now. Closing {1} would free the most.", mem.ToString("0", CultureInfo.CurrentCulture), two(topShut)));   /* 19 Dec (T1-7): the reading now, not minutes the state doesn't really count */
            else if (sit.NoPc && PcRecord.Mine(this).Count >= 3) { Set(0, AdeeboMeter.L.T("Your connection looks fine. This PC's own numbers can't be read, so nothing is said about the PC.")); waiting = true; }
            else if (netEver && x.NetSent >= 5 && x.NetLost >= 2 && x.NetLostLately >= 2) { Set(0, SituationNow.Thin(new Situation.Finding { Lost = Math.Min(10, x.NetLostLately), Sent = Math.Min(10, x.NetSent) })); waiting = true; }   /* 22 Dec (outside test): "All quiet" beside its own 20% loss - too few for a verdict, but said */
            else if (cpu >= 70) Set(0, AdeeboMeter.L.F("Nothing is wrong, but the processor is {0}% busy.", cpu.ToString("0", CultureInfo.CurrentCulture)));   /* 22 Dec (outside test): "go get coffee" at 76% */
            else Set(0, Voice.P("All quiet. Nothing to fix - go get coffee.", "All quiet."));
            // the Investigate check that fits the headline's cause: a red PC first, then a lost or weak link (drops) vs a slow gateway (slow), then DNS, then a call in progress
            flow = level == 0 ? "" : f == null ? "calls" : f.P == Situation.Part.Pc ? "pc" : offline || has(Situation.Kind.Near) || has(Situation.Kind.WifiWeak) || has(Situation.Kind.LinkLoss) || has(Situation.Kind.LinkSwing) ? "drops" : f.P == Situation.Part.Names ? "site" : f.P == Situation.Part.Web || Situation.IsDead(f.K) ? "whats" : call ? "calls" : "slow";

            // gateway latency jumps (against its own calm baseline)
            if (!double.IsNaN(gw))
            {
                // bug-hunt ML-43: another network (another router, another Wi-Fi) starts its own baseline
                string gwNow; lock (L) gwNow = Gateway + "|" + Ssid;
                if (gwNow != gwBaseFor) { gwBaseFor = gwNow; gwBase = double.NaN; gwFlag = false; gwBaseN = 0; }
                // round 6 H6-L2: "normal" starts from the best of the first 10 answers (joining a busy network doesn't make busy
                // normal), then climbs slowly and falls quickly - a gateway that gets slower bit by bit still trips the 3x line
                if (double.IsNaN(gwBase)) gwBase = gw; else if (gwBaseN < 10) gwBase = Math.Min(gwBase, gw); gwBaseN++;
                if (!gwFlag && gw > Math.Max(30, gwBase * 3)) { gwFlag = true; Events.Add(1, "gw", "Your router got slow: " + gw.ToString("0", CultureInfo.CurrentCulture) + " ms (normally " + gwBase.ToString("0", CultureInfo.CurrentCulture) + " ms)"); }
                else if (gwFlag && gw < Math.Max(15, gwBase * 2)) { gwFlag = false; Events.Add(0, "gw", "Your router is quick again: " + gw.ToString("0", CultureInfo.CurrentCulture) + " ms"); }
                if (!gwFlag && gwBaseN >= 10) gwBase = gw > gwBase ? gwBase * 0.99 + gw * 0.01 : gwBase * 0.9 + gw * 0.1;
            }
            // red in / out
            int part = f == null || f.Lv < 2 ? -1 : f.P == Situation.Part.Pc ? 0 : f.P == Situation.Part.Link ? 1 : f.P == Situation.Part.Names ? 3 : 2;   /* which part made it red */
            if (prevLevel >= 0 && level == 2 && prevLevel != 2) Events.Add(2, "verdict", headline, part);
            else if (prevLevel == 2 && level != 2) { Events.Add(0, "verdict", level == 1 ? AdeeboMeter.L.T("Better now.") : Voice.P("Back to normal.", "Recovered."));   /* 26 Dec: "Back to normal. The processor is held back to 75%" */ if (redFrom != DateTime.MinValue) Moments.Back(DateTime.Now - redFrom); }
            if (level == 2 && prevLevel != 2) redFrom = DateTime.Now; else if (level != 2) redFrom = DateTime.MinValue;
            prevLevel = level;

            // cause hints: put two facts side by side, only when both are true now
            double retx = Retx.Avg(10); var now = DateTime.Now; string h = "";
            bool roamed = (now - lastRoam).TotalSeconds < 90, sigDropped = (now - lastSigDrop).TotalSeconds < 90;
            if (retx >= 5)
            {
                if (hasWifi && sig >= 0 && (sig < 50 || sigDropped)) h = "TCP retransmits (" + retx.ToString("0", CultureInfo.CurrentCulture) + "/s) started when Wi-Fi signal fell to " + sig + "%.";
                else if (roamed) h = "TCP retransmits (" + retx.ToString("0", CultureInfo.CurrentCulture) + "/s) right after a Wi-Fi roam - should settle in a few seconds.";
                else if (!double.IsNaN(gw) && gw > 30) h = "TCP retransmits with a slow gateway (" + gw.ToString("0", CultureInfo.CurrentCulture) + " ms): the local link is struggling, not the internet.";
                else if (cpu > 88) h = "TCP retransmits while the CPU is pegged: the PC may be too busy to keep up.";
                else if (!double.IsNaN(gw) && gw < 15) h = "TCP retransmits (" + retx.ToString("0", CultureInfo.CurrentCulture) + "/s) with a healthy local link: the loss is further out (ISP, VPN or the server).";
            }
            else if (dn >= 1 && vpn) h = "DNS goes through the VPN - the slow lookups are on the VPN side.";
            else if (inet >= 1 && roamed) h = "Packet loss right after a Wi-Fi roam - should settle in a few seconds.";
            else if (call && hasWifi && sig >= 0 && sig < 50) h = "Teams call on weak Wi-Fi (" + sig + "%): a cable or moving closer helps the most.";
            if (h != "" && h != hint) Once("hint|" + h.Substring(0, Math.Min(30, h.Length)), 600, 1, "hint", h);
            hint = h;
        }
        volatile Situation.Result situation; internal Situation.Result Sit { get { return situation; } } internal bool OfflineNow { get { return offlineNow; } } volatile bool noWayNow; internal bool NoWayNow { get { return noWayNow; } } internal bool UnconfirmedNow { get { return tcpOnlyNow; } } internal bool MemHigh { get { return memHigh; } } internal bool MemCalmed { get { return memCalmed; } } bool memCalmed;
        // Home's sentence for the first finding: what it is, how sure, and the first step that fits it
        string HeadFor(Situation.Finding f, Situation.In x, Situation.Result sit, string apipaNow, string linkName, double mem, double cpu, Culprit.Pick busiest, string hogs, string hogsT)
        {
            bool others = Whose.Others(this); Func<double, string> n = v => v.ToString("0", CultureInfo.CurrentCulture); string ms = Draw.Fmt(f.Ms, "0", " ms");
            string where = !sit.NoRouter && !sit.RouterQuiet && sit.LinkClean ? " " + AdeeboMeter.L.T(f.VpnToo ? "Your router answers normally, so it's past it: the VPN, the line or your provider." : "Your router answers normally, so it's past it: the line, your provider or beyond.") : "";
            switch (f.K)
            {
                case Situation.Kind.NoAddress: return Voice.Red(apipaNow + " is connected, but the router never gave it an address (it has a 169.254 one) - restart the router, or unplug and replug.", AdeeboMeter.L.F(others ? "{0} is connected, but the router gave it no address, so nothing will load. Reconnect; if that doesn't help, tell whoever runs this network." : "{0} is connected, but the router gave it no address, so nothing will load. Reconnect; if that doesn't help, restart the router.", apipaNow));
                case Situation.Kind.Offline: if (noWayNow) return AdeeboMeter.L.T("This PC is connected, but Windows has found no router to go out through, so nothing online loads. Disconnect and connect again."); return Voice.Red("You're not connected to any network, boss - Wi-Fi is off, the cable is out, or airplane mode is on.", "Not connected to any network (no Wi-Fi, no cable, or airplane mode).");
                case Situation.Kind.Near: return AdeeboMeter.L.F(others ? "Your router isn't answering, and neither is anything past it. Check the {0}, then tell whoever runs this network." : "Your router isn't answering, and neither is anything past it. Check the {0}, then restart the router.", linkName);
                case Situation.Kind.Cut: return AdeeboMeter.L.T("Nothing online answers. It could be your router, the modem or your provider - this PC can't tell which.");
                case Situation.Kind.Down: return Voice.Red("The internet isn't answering at all - your router is fine, so it's the line or your provider.", "The internet isn't answering, but your router is. It's likely the modem, the line or your provider.");
                case Situation.Kind.DownVpn: return AdeeboMeter.L.T("Nothing past your router answers while the VPN is on. Turn the VPN off for a moment: if the internet comes back, it was the VPN.");
                case Situation.Kind.Blocked: return AdeeboMeter.L.T("Your router answers, but nothing online connects. It could be a firewall or security program, the modem or your provider.");
                case Situation.Kind.Quiet: return AdeeboMeter.L.T(f.Or.Length > 0 ? "Website addresses just stopped being found. Checking whether the internet still answers." : "The internet isn't answering right now. Checking with a second address to be sure.");
                case Situation.Kind.SignIn: return AdeeboMeter.L.T("This network wants you to sign in first. Open your browser and its sign-in page should appear.");
                case Situation.Kind.WifiWeak: case Situation.Kind.WifiLow: return Voice.Red("Boss, your Wi-Fi is whispering (signal " + n(f.Pct) + "%). Move closer or plug in a cable.", string.Format(AdeeboMeter.L.T("Wi-Fi signal is weak ({0}%). Move closer to the router or use a cable."), n(f.Pct)));
                case Situation.Kind.LinkLoss: return SituationNow.LinkLost(f, sit.Wifi, linkName);
                case Situation.Kind.LinkSwing: return SituationNow.LinkJumps(sit.Wifi, linkName, ms);
                case Situation.Kind.LinkSlow: return Voice.Red("Found it: your " + linkName + " is dragging (gateway " + ms + ").", AdeeboMeter.L.F(others ? "Your router is slow to answer: {1} over the {0}. If it stays slow, tell whoever runs this network." : "Your router is slow to answer: {1} over the {0}. If it stays slow, restart the router.", linkName, ms));
                case Situation.Kind.Flaky: return AdeeboMeter.L.F("The internet comes and goes: {0} of the last {1} checks were slow or got no answer.", f.Lost, f.Sent) + where;
                case Situation.Kind.Loss: return (f.Late > 0 ? SituationNow.LateSay(f) : AdeeboMeter.L.F("The internet is losing replies: {0} of the last {1}.", f.Lost, f.Sent)) + where;
                case Situation.Kind.Slow: return AdeeboMeter.L.F("The internet is slow to answer ({0}).", ms) + where;
                case Situation.Kind.Upload: return AdeeboMeter.L.T("This PC's own upload is filling the line, so everything else waits. Pause it, or let it finish.");
                case Situation.Kind.Download: return SituationNow.Download(f);
                case Situation.Kind.Space: return SituationNow.Room(f);
                case Situation.Kind.NamesDown: return Voice.Red("The internet's there but DNS lost the phone book - sites won't open by name.", "Websites may not open: the service that finds their addresses (DNS) isn't answering.");
                case Situation.Kind.NamesSlow: if (f.Sent > 0) return SituationNow.Names(f); return Voice.Red("DNS is taking the scenic route (" + ms + ") - pages will be slow to start.", string.Format(AdeeboMeter.L.T("Websites are slow to start: finding their addresses (DNS) takes {0} ms."), n(f.Ms)));
                case Situation.Kind.Memory: return f.Lv < 2 ? AdeeboMeter.L.F("Memory is nearly full ({0}%) but Windows is coping - {1} use the most.", n(mem), hogsT) : Voice.Red("Your PC is cooked, boss - memory is full (" + n(mem) + "%), so Windows keeps swapping programs to the disk. " + hogs + " are the hungry ones.", AdeeboMeter.L.F("This PC is short of memory ({0}% used), which slows everything down. {1} use the most - close what you don't need.", n(mem), hogsT));
                case Situation.Kind.Cpu: return f.Lv < 2 ? Voice.P("Busy, but holding. Maybe don't open another big app just yet.", "This PC is busy but keeping up. Wait before you open another big app.") : Voice.Red(Culprit.Buddy(cpu, busiest), Culprit.Headline(cpu, busiest));
                case Situation.Kind.Disk: return AdeeboMeter.L.T("This PC's disk can't keep up, so programs wait for it. What's running shows what is using it.");
                case Situation.Kind.Driver: return AdeeboMeter.L.F("A driver keeps this PC's processor busy ({0}%), which can cause stutter. Update the Wi-Fi, sound and graphics drivers.", n(f.Pct));
                case Situation.Kind.Held: return AdeeboMeter.L.F("This PC's processor is held back to {0}% of its speed ({1}).", n(f.Pct), AdeeboMeter.L.T(HwLive.HeldWhyNow()));
                case Situation.Kind.Graphics: return AdeeboMeter.L.F("The graphics card's memory is full ({0}%), so games, video and windows may stutter.", n(f.Pct));
                default: return Voice.P("Network's a bit sleepy.", "The network is a little slow or losing replies.");
            }
        }
        // ---------- 1.1.8 verdict rules (pure: the self-test feeds them made-up numbers)
        // no way out at all. A VPN adapter that's always up (Tailscale, ZeroTier, WireGuard) is no way out once every real
        // adapter is down - Wi-Fi off behind one was "checking", never red
        internal static bool Offline(string gwAddr, bool vpn, bool physUp) { return gwAddr == "" && (!vpn || !physUp); }
        // the router is blamed only when it's a home router (a private address) that answered on this network and has missed
        // the last 5 pings (gw = the average of the last 5 that answered: NaN = none did), with nothing past it answering
        // either. A provider's first hop (a bridge-mode modem, 100.64.x, a public address) going quiet is the provider's outage.
        internal static bool RouterDown(bool gwEver, double gw, double net, string gwAddr) { return gwEver && double.IsNaN(gw) && double.IsNaN(net) && HomeRouter(gwAddr); }
        // the internet never answered on this network (ping or TCP 443): red only after 6 tries with the router answering - not
        // behind a proxy (the web goes through it), and not on a VPN whose DNS answers (the tunnel just blocks ping and 443)
        internal static int NeverLevel(bool gwEver, int never, bool proxied, bool vpnDnsOk) { return gwEver && never >= 6 && !proxied && !vpnDnsOk ? 2 : 3; }
        // DNS: failing = red, the middle of the last lookups slow = amber; behind a proxy the outside names are the proxy's to look
        // up (many work networks don't answer them inside), so a failure there is no verdict
        internal static int DnsLevel(bool dnsFail, double dnsMed, int dnsN, bool proxiedQuiet)
        {
            if (dnsFail) return proxiedQuiet ? 3 : 2;
            return double.IsNaN(dnsMed) ? 3 : dnsMed > 300 && dnsN >= 2 ? 2 : dnsMed > 100 ? 1 : 0;
        }
        // connected, but the internet isn't confirmed: only TCP answered (no ping) and no name was looked up yet, or - in the first
        // 10 minutes on a network, not behind a proxy - Windows' own "internet?" answer says "local network only", or hasn't come
        // in yet (first minute: the answer kept was about the last network, and a sign-in page must never flash green)
        internal static bool Unconfirmed(bool netEver, bool icmpEver, bool dnsFail, int dnsN, bool proxied, double secOnNet, Func<int> winNet)
        {
            if (!netEver || icmpEver || dnsFail) return false;
            if (dnsN == 0) return true;
            if (proxied || secOnNet >= 600) return false;
            int w = winNet(); return w == 0 || (w < 0 && secOnNet < 60);
        }
        void Set(int l, string h) { level = l; headline = h; }
        // memory's level: 2 only when it hurts (commit over 92%, or over 95% with the disk busy); "high" comes on at 90% and goes
        // off below 85%; 80% and up is worth a look
        internal static int MemLevel(double mem, double com, double disk, ref bool high)
        {
            if (!double.IsNaN(mem)) { if (!high && mem > 90) high = true; else if (high && mem < 85) high = false; }
            if (com > 92 || (mem > 95 && !double.IsNaN(disk) && disk > 50)) return 2;
            return high || mem > 80 ? 1 : 0;
        }
        // review 5 Dec: the calm-down covers any amber from memory alone (80%+), not only "full" (90%+) - before, going from 92%
        // down to 84% brought the amber back, and a PC sitting at 82% never calmed down. The 10 minutes start when memory first
        // turns amber; a red spike starts them again; they end when memory is clearly lower (under 75%) or has been under amber
        // for 10 minutes (review 5 Dec: hours at 77% then 85% said "nearly full for 190 min")
        internal static bool MemCalm(int memLv, int cpuLv, double mem, ref bool on, ref DateTime since, ref DateTime last, DateTime now)
        {
            if (on && memLv == 0 && (now - last).TotalMinutes >= MemCalmMin) on = false;
            if (memLv == 2 || (memLv >= 1 && !on)) since = now;
            if (memLv >= 1) { on = true; last = now; } else if (!double.IsNaN(mem) && mem < 75) on = false;
            return memLv == 1 && cpuLv == 0 && on && (now - since).TotalMinutes >= MemCalmMin;
        }
        bool memHigh, memOn; DateTime memSince, memLast; public const double MemCalmMin = 10;   /* memHigh: "full" (90% in, below 85% out) for the wording; memOn / memSince / memLast: memory amber, since when, last seen (MemCalm) */
        bool waiting = true; volatile bool offlineNow, tcpOnlyNow, proxiedNow;
        string flow = ""; DateTime netAt;
        public volatile int GwSecNow = 2, NetSecNow = 5;
        public DateTime GwAt; public DateTime NetAt { get { return netAt; } }   /* steady-clock time of the newest router / internet sample (old after sleep) */

        internal Snap BuildSnap()
        {
            var s = new Snap { Level = level, Headline = headline ?? AdeeboMeter.L.T("Waking up... give me ten seconds, boss."), Flow = flow, Countdown = countdown, Path = path, Hint = hint, Recent = Events.Recent(3) };
            s.Waiting = waiting && level == 0; s.Offline = offlineNow; s.Sit = situation;
            s.Chip = level == 2 ? Voice.ByLevel(2, "Needs you", "Problem") /* hunters13 display L-3: a real problem is named plainly */ : level == 1 ? AdeeboMeter.L.T("Busy") : s.Waiting ? AdeeboMeter.L.T("Checking") : Voice.P("All quiet", "OK");
            if (level == 0 && !s.Waiting) { string eve = Trading.EveningLine() ?? Views.ChipLine(); if (eve != null) s.Chip = eve; }   /* 17 Dec: never over "Checking" */
            var rm = Remote.Now; if (rm != null && rm.Active) s.Chip = AdeeboMeter.L.T("Phone linked") + " · " + s.Chip;   /* hunters12 display ML-2: words, not an emoji the font can't draw */   /* the widget shows a phone is connected, the whole time   // opt-in: the day's close, 17:30-19:00 - a problem always wins */
            s.Cpu = Cpu.Last; s.Mem = Mem.Last; s.DiskWin = Disk.Last; s.Disk = double.IsNaN(DiskTop) || DiskTop < s.DiskWin ? s.DiskWin : DiskTop; s.DiskName = DiskTopName; { var sit = Sit; s.OwnTraffic = sit != null && (sit.Has(Situation.Kind.Download) || sit.Has(Situation.Kind.Upload)); } s.Down = Down.Last; s.Up = Up.Last;
            s.DownHist = Down.Values(60); s.UpHist = Up.Values(60);
            s.MemText = UsedGB.ToString("0.0", CultureInfo.CurrentCulture) + " / " + TotalGB.ToString("0", CultureInfo.CurrentCulture) + " GB";
            s.DiskText = Draw.Fmt(s.Disk, "0", "% active");
            string gwS, adapter, speed, dnsSrv, vpnName, ssid, ch, target, cfree; bool hasWifi, vpn, netEver, viaTcp; int sig, vmtu, pmtu;
            double gw, net, dns, loss, jit, readMB, writeMB, downTot;
            lock (L)
            {
                gwS = Gateway; adapter = Adapter; speed = LinkSpeed; dnsSrv = DnsServer; vpnName = VpnName; ssid = Ssid; ch = WifiChannel; target = NetTarget; cfree = CFree;
                hasWifi = HasWifi; vpn = VpnUp; netEver = NetEverReplied; sig = WifiSignal; vmtu = VpnMtu; pmtu = PrimaryMtu; viaTcp = NetViaTcp;
                gw = GwPing.Last; net = NetPing.Last; dns = Dns.Last; loss = NetEverReplied ? Loss.Avg(10) * 100 : double.NaN; jit = NetPing.Jitter(10);
                s.Call = CallLikely; readMB = DiskReadMBs; writeMB = DiskWriteMBs; downTot = DownBytesTotal; s.TodayDown = DayDown; s.TodayUp = DayUp;
            }
            s.Ping = net; s.Jitter = jit; s.LossPct = loss; s.DnsMs = dns; s.GwMs = gw; s.NetHist = NetPing.Values(60);
            s.GwSteady = Ring.Middle(GwPing.Values(5)); s.PingSteady = Ring.Middle(NetPing.Values(5)); s.DnsSteady = Ring.Middle(Dns.Values(5)); s.CpuSteady = Ring.Middle(Cpu.Values(5));
            s.LossSteady = double.IsNaN(loss) ? double.NaN : Situation.LossShown(Loss.Values(30)); s.LossRaw = double.IsNaN(loss) ? double.NaN : Loss.Avg(30) * 100;
            string kindNow; bool linkRead, fresh; lock (L) { kindNow = AdapterKind; linkRead = LinkRead; fresh = (Clock.Mono - linkReadAt).TotalSeconds < 30; }   /* fresh: with the Wi-Fi reading off it never answers - don't wait for it for good */
            s.LinkWait = !hasWifi && (!linkRead || kindNow == "Wi-Fi" && fresh); s.Busiest = Busiest;   /* on Wi-Fi, but its radio isn't read yet: checking, never a cable that is fine */
            if (s.LinkWait && s.Path != null && s.Path.Length > 1 && s.Path[1] == 0) { s.Path = (int[])s.Path.Clone(); s.Path[1] = 3; }
            s.PathLabel = new[] { "PC", hasWifi || kindNow == "Wi-Fi" ? "Wi-Fi" : linkRead ? "LAN" : "Network", vpn ? "VPN" : "ISP", "DNS", "Internet" };
            string[] word = { "OK", "Slow", "Problem here", "Unknown" };
            s.PathMain = new[]
            {
                "CPU " + Draw.Fmt(s.Cpu, "0", "%") + " · RAM " + Draw.Fmt(s.Mem, "0", "%"),
                (hasWifi ? (sig >= 0 ? "signal " + sig + "% · " : "signal hidden by Windows · ") : "") + "gw " + Draw.Fmt(gw, "0", " ms"),   /* -1 = Windows won't say (location off) - never "signal -1%" */
                !double.IsNaN(net) && !double.IsNaN(gw) ? "+" + Math.Max(0, net - gw).ToString("0", CultureInfo.CurrentCulture) + " ms past router" : (vpn ? "tunnel up" : "-"),
                Draw.Fmt(dns, "0", " ms"),
                tcpOnlyNow ? "unconfirmed (TCP only)" : netEver ? Draw.Fmt(net, "0", " ms") + (viaTcp ? " (TCP)" : "") + " · loss " + Draw.Fmt(loss, "0", "%") : proxiedNow ? "goes through a proxy" : "no reply yet"
            };
            s.PathSub = new[]
            {
                word[path[0]] + " · " + Cores + " threads · " + TotalGB.ToString("0", CultureInfo.CurrentCulture) + " GB",
                word[path[1]] + " · " + (hasWifi ? (ssid != "" ? ssid : "Wi-Fi") + (ch != "" ? " ch " + ch : "") : adapter) + (gwS != "" ? " · " + gwS : ""),
                word[path[2]] + " · " + (vpn ? Draw.Trunc(vpnName, 24) + (vmtu > 0 ? " · MTU " + vmtu : "") : (Isp != "" ? Draw.Trunc(Isp, 22) : "no VPN") + (pmtu > 0 ? " · MTU " + pmtu : "")),
                word[path[3]] + " · " + (dnsSrv != "" ? dnsSrv : "no DNS server"),
                word[path[4]] + " · probe " + target
            };
            /* The top-apps lists and the hover detail cards are only looked at with the window open or the card hovered.
               Otherwise they're rebuilt every 10 s (Gamer's checks read the top apps) and the last ones are reused. */
            var prev = Latest;
            if (prev != null && !ViewOpen && !HoverOpen && (Clock.Mono - lastFullSnap).TotalSeconds < 10)
            {
                s.TopMem = prev.TopMem; s.TopCpu = prev.TopCpu; s.Details = prev.Details;
                AddAllHealth(s); return s;
            }
            lastFullSnap = Clock.Mono;
            s.TopMem = TopApps(false, 6, false); s.TopCpu = TopApps(true, 6, false);
            Func<List<AppStat>, bool, List<string[]>> rows = delegate(List<AppStat> l, bool c) { return l.Take(3).Select(a => new[] { a.Name + (a.Count > 1 ? " (" + a.Count + ")" : ""), c ? a.CpuText("0") : Draw.MemStr(a.Mem) }).ToList(); };
            s.Details["cpu"] = new Detail { Title = "CPU", TopTitle = "TOP BY CPU", Top = rows(s.TopCpu, true), Note = Voice.P("Above 88% for 10 s and I start nagging.", "Above 88% for 10 s turns AdeeboMeter red."),
                Lines = new List<string[]> { new[] { "Now", Draw.Fmt(s.Cpu, "0", "%") }, new[] { "10 s average", Draw.Fmt(Cpu.Avg(10), "0", "%") }, new[] { "10 s peak", Draw.Fmt(Cpu.Max(10), "0", "%") }, new[] { "Logical cores", Cores.ToString(CultureInfo.CurrentCulture) } } };
            s.Details["ram"] = new Detail { Title = "Memory", TopTitle = "TOP BY MEMORY", Top = rows(s.TopMem, false), Note = "Commit is the real \"can I open another app\" number.",
                Lines = new List<string[]> { new[] { "In use", UsedGB.ToString("0.0", CultureInfo.CurrentCulture) + " of " + TotalGB.ToString("0.0", CultureInfo.CurrentCulture) + " GB" }, new[] { "Commit", CommitUsedGB.ToString("0.0", CultureInfo.CurrentCulture) + " of " + CommitLimitGB.ToString("0.0", CultureInfo.CurrentCulture) + " GB" }, new[] { "Available", (TotalGB - UsedGB).ToString("0.0", CultureInfo.CurrentCulture) + " GB" }, new[] { "10 s peak", Draw.Fmt(Mem.Max(10), "0", "%") } } };
            s.Details["disk"] = new Detail { Title = "Disk", Note = "A busy disk often explains slow app launches.",
                Lines = new List<string[]> { new[] { "Active time", Draw.Fmt(s.Disk, "0", "%") }, new[] { "Read / write", Draw.Fmt(readMB, "0.0", "") + " / " + Draw.Fmt(writeMB, "0.0", " MB/s") }, new[] { "C:", cfree } } };
            s.Details["net"] = new Detail { Title = "Traffic", Note = "Who's talking to whom: click the tray icon.",
                Lines = new List<string[]> { new[] { "Adapter", Draw.Trunc(adapter, 24) }, new[] { "Link speed", speed == "" ? "-" : speed }, new[] { "Down / up now", Draw.Pair(s.Down, s.Up) }, new[] { "Since start", Draw.MemStr((long)downTot) + " down" } } };
            var pd = new Detail { Title = "Is it me or the network?", Note = "Gateway fast but internet slow = past your PC and " + (hasWifi ? "Wi-Fi" : "LAN") + ". Gateway slow = Wi-Fi or cable." };
            for (int i = 0; i < 5; i++) pd.Lines.Add(new[] { s.PathLabel[i], s.PathMain[i], path[i].ToString(CultureInfo.CurrentCulture) });
            pd.TopTitle = "WHAT CHANGED"; foreach (var e in s.Recent) pd.Top.Add(new[] { e.Text, e.T.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) });
            s.Details["path"] = pd;
            s.Details["call"] = new Detail { Title = "Meeting mode", Note = "On only while Teams has call media sockets open (UDP 50000-50059).",
                Lines = new List<string[]> { new[] { "Upload", Draw.Rate(s.Up, true) }, new[] { "Jitter", Draw.Fmt(jit, "0", " ms") }, new[] { "Loss", Draw.Fmt(loss, "0", "%") } } };
            AddAllHealth(s);
            return s;
        }
        void AddAllHealth(Snap s)
        {
            AddHealth(s, "TCP retransmits", Retx, true, " /s", 2, 8);
            AddHealth(s, "TCP resets sent", Rst, true, " /s", 1, 3);
            AddHealth(s, "Failed connection attempts", Fail, false, " /min", 5, 20);
            AddHealth(s, "ICMP unreachable received", Unreach, false, " /min", 5, 20);
            AddHealth(s, "UDP datagrams dropped", UdpDrop, false, " /min", 10, 50);
        }
        static void AddHealth(Snap s, string label, Ring r, bool perSec, string unit, double yl, double rl)
        {
            double v = perSec ? r.Avg(5) : r.Sum(60);
            int lv = double.IsNaN(v) ? 3 : v >= rl ? 2 : v >= yl ? 1 : 0;
            s.Health.Add(new[] { label, Draw.Fmt(v, perSec ? "0.0" : "0", unit), lv.ToString(CultureInfo.CurrentCulture) });
            s.HealthHist.Add(r.Values(60));
        }
    }

    // ================================================================== socket tables (no admin)
    static class Tables
    {
        static int Port(uint p) { return (int)(((p & 0xFF) << 8) | ((p >> 8) & 0xFF)); }
        static string State(int st)
        {
            switch (st)
            {
                case 1: return "CLOSED"; case 2: return "LISTEN"; case 3: return "SYN_SENT"; case 4: return "SYN_RCVD"; case 5: return "ESTABLISHED";
                case 6: return "FIN_WAIT1"; case 7: return "FIN_WAIT2"; case 8: return "CLOSE_WAIT"; case 9: return "CLOSING"; case 10: return "LAST_ACK";
                case 11: return "TIME_WAIT"; case 12: return "DELETE_TCB"; case 100: return "BOUND";
                default:
                    lock (oddStates) if (oddStates.Add(st)) Program.Log("TCP state number " + st + " seen (not in Windows' documented list)");
                    return "STATE " + st;
            }
        }
        static IntPtr Get(bool tcp, int af)
        {
            int len = 0, cls = tcp ? 5 : 1;
            uint size = tcp ? Native.GetExtendedTcpTable(IntPtr.Zero, ref len, true, af, cls, 0) : Native.GetExtendedUdpTable(IntPtr.Zero, ref len, true, af, cls, 0);
            if (size != 0 && size != 122 /*ERROR_INSUFFICIENT_BUFFER*/) return IntPtr.Zero;
            for (int i = 0; i < 3; i++)
            {
                len += 4096; IntPtr buf = Marshal.AllocHGlobal(len);
                uint rc = tcp ? Native.GetExtendedTcpTable(buf, ref len, true, af, cls, 0) : Native.GetExtendedUdpTable(buf, ref len, true, af, cls, 0);
                if (rc == 0) return buf;
                Marshal.FreeHGlobal(buf);
            }
            return IntPtr.Zero;
        }
        public static List<KeyValuePair<int, int>> Udp()
        {
            var r = new List<KeyValuePair<int, int>>();
            foreach (int af in new[] { 2, 23 })
            {
                IntPtr b = Get(false, af); if (b == IntPtr.Zero) continue;
                try
                {
                    int n = Marshal.ReadInt32(b), size = af == 2 ? 12 : 28;
                    for (int i = 0; i < n; i++)
                    {
                        IntPtr row = b + 4 + i * size;
                        r.Add(new KeyValuePair<int, int>(Port((uint)Marshal.ReadInt32(row, af == 2 ? 4 : 20)), Marshal.ReadInt32(row, af == 2 ? 8 : 24)));
                    }
                }
                finally { Marshal.FreeHGlobal(b); }
            }
            return r;
        }
        // every UDP socket with the address it's bound to (Terminal's ss - a 127.0.0.1-only service isn't "all interfaces")
        public sealed class UdpSock { public string Addr; public int Port, Pid; public bool V6; }
        public static List<UdpSock> UdpFull()
        {
            var r = new List<UdpSock>();
            foreach (int af in new[] { 2, 23 })
            {
                IntPtr b = Get(false, af); if (b == IntPtr.Zero) continue;
                try
                {
                    int n = Marshal.ReadInt32(b), size = af == 2 ? 12 : 28;
                    for (int i = 0; i < n; i++)
                    {
                        IntPtr row = b + 4 + i * size; IPAddress a;
                        if (af == 2) a = new IPAddress((uint)Marshal.ReadInt32(row, 0)); else { var by = new byte[16]; Marshal.Copy(row, by, 0, 16); a = new IPAddress(by); }
                        r.Add(new UdpSock { Addr = a.ToString(), V6 = af == 23, Port = Port((uint)Marshal.ReadInt32(row, af == 2 ? 4 : 20)), Pid = Marshal.ReadInt32(row, af == 2 ? 8 : 24) });
                    }
                }
                finally { Marshal.FreeHGlobal(b); }
            }
            return r;
        }
        public static List<Conn> Tcp(bool includeIdle, Dictionary<int, string> names) { return Tcp(includeIdle, names, false); }
        // loopback: the monitor leaves out this PC talking to itself; the shell's ss shows it (shell scrutiny #15)
        public static List<Conn> Tcp(bool includeIdle, Dictionary<int, string> names, bool loopback)
        {
            var list = new List<Conn>();
            Func<int, string> nm = delegate(int pid) { string s; return names.TryGetValue(pid, out s) ? s : (pid == 4 ? "System" : pid == 0 ? "Windows (no owner)" : "pid " + pid); };
            IntPtr b = Get(true, 2);   /* v4 row: state, laddr, lport, raddr, rport, pid */
            // bug-hunt ML-133: a table Windows wouldn't hand over is an error, said as one - not an empty, "nothing connected" list
            if (b == IntPtr.Zero) throw new InvalidOperationException("Windows didn't hand over its connection table just now");
            if (b != IntPtr.Zero)
                try
                {
                    int n = Marshal.ReadInt32(b);
                    for (int i = 0; i < n; i++)
                    {
                        IntPtr row = b + 4 + i * 24; int st = Marshal.ReadInt32(row, 0);
                        if (st == 0 || (st == 1 && Marshal.ReadInt32(row, 12) == 0)) st = 100;   /* undocumented 0 (or CLOSED) with no remote end: an idle bound socket */
                        bool idle = st == 2 || st == 100;
                        if (!includeIdle && idle) continue;
                        var la = new IPAddress((uint)Marshal.ReadInt32(row, 4)); var ra = new IPAddress((uint)Marshal.ReadInt32(row, 12));
                        int lp = Port((uint)Marshal.ReadInt32(row, 8)), rp = Port((uint)Marshal.ReadInt32(row, 16)), pid = Marshal.ReadInt32(row, 20);
                        if (!idle && !loopback && IPAddress.IsLoopback(ra)) continue;
                        string ls = la.ToString(), rs = ra.ToString(), lps = lp.ToString(), rps = rp.ToString(), loc = ls + ":" + lps, rem = rs + ":" + rps;   /* memory hunt 13 Dec: each address and port turned to text once per row, not 3 times */
                        list.Add(new Conn { Key = "T|" + loc + "|" + rem + "|" + pid, Proto = "TCP", State = State(st), Local = loc, Remote = idle ? "*" : rem, RemoteIp = idle ? "" : rs, RemotePort = rp, LocalPort = lp, Pid = pid, Proc = nm(pid) });
                    }
                }
                finally { Marshal.FreeHGlobal(b); }
            b = Get(true, 23);         /* v6 row: laddr16, scope, lport, raddr16, scope, rport, state, pid (56 bytes) */
            if (b != IntPtr.Zero)
                try
                {
                    int n = Marshal.ReadInt32(b);
                    for (int i = 0; i < n; i++)
                    {
                        IntPtr row = b + 4 + i * 56; int st = Marshal.ReadInt32(row, 48);
                        if (st == 0 || (st == 1 && Marshal.ReadInt64(row, 24) == 0 && Marshal.ReadInt64(row, 32) == 0)) st = 100;
                        bool idle = st == 2 || st == 100;
                        if (!includeIdle && idle) continue;
                        byte[] l = new byte[16], r = new byte[16]; Marshal.Copy(row, l, 0, 16); Marshal.Copy(row + 24, r, 0, 16);
                        var la = new IPAddress(l); var ra = new IPAddress(r);
                        int lp = Port((uint)Marshal.ReadInt32(row, 20)), rp = Port((uint)Marshal.ReadInt32(row, 44)), pid = Marshal.ReadInt32(row, 52);
                        if (!idle && !loopback && IPAddress.IsLoopback(ra)) continue;
                        string ls = la.ToString(), rs = ra.ToString(), lps = lp.ToString(), rps = rp.ToString();   /* memory hunt 13 Dec: each address and port turned to text once per row, not 3 times */
                        list.Add(new Conn { Key = "T6|" + ls + "|" + lps + "|" + rs + "|" + rps + "|" + pid, Proto = "TCP6", State = State(st), Local = "[" + ls + "]:" + lps, Remote = idle ? "*" : "[" + rs + "]:" + rps, RemoteIp = idle ? "" : rs, RemotePort = rp, LocalPort = lp, Pid = pid, Proc = nm(pid) });
                    }
                }
                finally { Marshal.FreeHGlobal(b); }
            return list;
        }
        public static readonly HashSet<int> oddStates = new HashSet<int>();
        public static bool OwnListener()
        {
            int me; using (var p = Process.GetCurrentProcess()) me = p.Id;
            return Tcp(true, new Dictionary<int, string>()).Any(c => c.Pid == me && c.State == "LISTEN");
        }
    }

    // Hunt4 (widget-only CPU): the three disk numbers from one PDH query - one collect a second instead of three full reads of
    // the PhysicalDisk counter block by PerformanceCounter. English counter names, so it works in any Windows language.
    // any set of counters in one PDH query (English paths, so any Windows language): one collect reads them all - a .NET
    // PerformanceCounter reads and parses its whole category block for every single value. A counter this PC doesn't have
    // reads NaN; null from Open = PDH isn't usable here (the caller falls back to PerformanceCounter).
    sealed class Pdh : IDisposable
    {
        [StructLayout(LayoutKind.Explicit)] struct FmtValue { [FieldOffset(0)] public uint CStatus; [FieldOffset(8)] public double Value; }
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string dataSource, IntPtr userData, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out FmtValue value);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        const uint FmtDouble = 0x200, NoCap100 = 0x8000;
        IntPtr q; IntPtr[] cs;
        Pdh() { }
        public static Pdh Open(string[] paths)
        {
            var d = new Pdh { cs = new IntPtr[paths.Length] };
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out d.q) != 0) return null;
                int ok = 0; for (int i = 0; i < paths.Length; i++) { IntPtr c; if (PdhAddEnglishCounter(d.q, paths[i], IntPtr.Zero, out c) == 0) { d.cs[i] = c; ok++; } }
                if (ok == 0 || PdhCollectQueryData(d.q) != 0) { d.Dispose(); return null; }
                return d;
            }
            catch (DllNotFoundException) { d.Dispose(); return null; } catch (EntryPointNotFoundException) { d.Dispose(); return null; }
        }
        // one collect, every value (a rate is over the time since the last Read); false = the collect failed
        public bool Read(double[] into)
        {
            for (int i = 0; i < into.Length; i++) into[i] = double.NaN;
            if (q == IntPtr.Zero || PdhCollectQueryData(q) != 0) return false;
            for (int i = 0; i < cs.Length && i < into.Length; i++)
            {
                FmtValue f; if (cs[i] == IntPtr.Zero || PdhGetFormattedCounterValue(cs[i], FmtDouble | NoCap100, IntPtr.Zero, out f) != 0 || (f.CStatus != 0 && f.CStatus != 1)) continue;   /* PDH_CSTATUS_VALID_DATA / NEW_DATA */
                if (!double.IsNaN(f.Value) && !double.IsInfinity(f.Value)) into[i] = f.Value;
            }
            return true;
        }
        // every instance of a wildcard counter, from the last Read (an item is 24 bytes: the name's address, the state at 8, the value at 16)
        [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, ref uint count, IntPtr items);
        public List<KeyValuePair<string, double>> Each(int i)
        {
            var l = new List<KeyValuePair<string, double>>(); if (q == IntPtr.Zero || i >= cs.Length || cs[i] == IntPtr.Zero) return l; uint size = 0, n = 0;
            try
            {
                if (PdhGetFormattedCounterArray(cs[i], FmtDouble | NoCap100, ref size, ref n, IntPtr.Zero) != 0x800007D2 || size == 0 || size > 65536) return l;   /* PDH_MORE_DATA: how much room it wants */
                IntPtr mem = Marshal.AllocHGlobal((int)size);
                try
                {
                    if (PdhGetFormattedCounterArray(cs[i], FmtDouble | NoCap100, ref size, ref n, mem) != 0) return l;
                    for (int k = 0; k < n; k++) { IntPtr it = new IntPtr(mem.ToInt64() + k * 24); int st = Marshal.ReadInt32(it, 8); if (st != 0 && st != 1) continue; l.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(it)) ?? "", BitConverter.Int64BitsToDouble(Marshal.ReadInt64(it, 16)))); }
                }
                finally { Marshal.FreeHGlobal(mem); }
            }
            catch (EntryPointNotFoundException) { }
            return l;
        }
        public void Dispose() { if (q != IntPtr.Zero) { PdhCloseQuery(q); q = IntPtr.Zero; } }
    }
    // the sampler's disk numbers (Hunt4): idle %, read and write bytes a second - one PDH collect a second
    sealed class DiskPdh : IDisposable
    {
        readonly Pdh p; readonly double[] v = new double[4];
        // 22 Dec (truth test): the average of all disks hides a full one (one of two flat out read 50%). Win: the disk Windows runs from, which is the one
        // that makes everything wait; Top: the busiest, by its drive letters. NaN when only the average could be read
        public double Win = double.NaN, Top = double.NaN; public string TopName = "";
        DiskPdh(Pdh p) { this.p = p; }
        public static DiskPdh Open()
        {
            var p = Pdh.Open(new[] { @"\PhysicalDisk(_Total)\% Idle Time", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", @"\PhysicalDisk(*)\% Idle Time" });
            return p == null ? null : new DiskPdh(p);
        }
        // false until two collects exist (a rate needs two) or when a read failed
        public bool Read(out double idle, out double read, out double write)
        {
            bool ok = p.Read(v); Win = Top = double.NaN; TopName = ""; if (ok) Each(p.Each(3), SysLetter, this); idle = v[0]; read = v[1]; write = v[2];
            return ok && !double.IsNaN(idle) && !double.IsNaN(read) && !double.IsNaN(write);
        }
        static readonly string SysLetter = (System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\').ToUpperInvariant();
        // the instances are "0 C: D:", "1 E:" and "_Total"; the values are the idle share
        internal static void Each(List<KeyValuePair<string, double>> all, string sys, DiskPdh into)
        {
            foreach (var kv in all)
            {
                if (kv.Key == "_Total" || double.IsNaN(kv.Value)) continue; double busy = Math.Max(0, Math.Min(100, 100 - kv.Value)); var w = kv.Key.ToUpperInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Skip(1).Contains(sys)) into.Win = busy;
                if (double.IsNaN(into.Top) || busy > into.Top) { into.Top = busy; into.TopName = w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()) : "disk " + kv.Key; }
            }
        }
        internal static DiskPdh ForTest() { return new DiskPdh(null); }
        public void Dispose() { if (p != null) p.Dispose(); }
    }
}
