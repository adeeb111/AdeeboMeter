// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // ================================================================== "It feels slow": the last minutes of this PC, kept in memory
    // Brain reads the PC's counters every 5 s anyway; they go into a 15-minute ring next to the network's own numbers. When
    // something feels slow, the last 2 minutes are frozen and judged three ways: the internet, this PC, or the site / app itself.
    // Nothing leaves the PC; program names only - never window titles (they hold mail subjects and file names).
    static class PcRecord
    {
        internal sealed class Pt
        {
            public DateTime T; public long Mono; public double DiskMBs = double.NaN, Commit = double.NaN, Cpu, Busy, DiskMs, Faults, Perf, Dpc, Net, Gw, Down, Up, Mem; public bool Lost, GwLost; public string TopCpu = "", TopIo = ""; public double TopCpuPct;
            public double GpuSpill = double.NaN; public double GpuMem = double.NaN, GpuBusy = double.NaN, Limit = double.NaN; public string TopGpu = "";   /* 21 Dec (diagnosis): the graphics card (GpuNow's last read, when under 70 s old) and the firmware limit */
        }
        internal sealed class Capture { public DateTime T; public string Who = "", Text = "", Cause = "", Culprit = "", Fix = ""; public int Lv; public bool PcBlind;   /* T80-1: the PC's counters weren't readable - never cleared */ public List<Pt> Pts = new List<Pt>(); }
        static readonly List<Pt> ring = new List<Pt>(); static readonly object k = new object();
        static DateTime lastNetAt, lastGwAt;
        // a steady clock for keeping and windowing samples: moving the wall clock back can't keep old samples "in the future" (PC-008)
        static long MonoNow() { return System.Diagnostics.Stopwatch.GetTimestamp(); }
        static double MonoSecs(long a, long b) { return (b - a) / (double)System.Diagnostics.Stopwatch.Frequency; }

        // from Brain's PC job, every 5 s (15 s on Penny)
        public static void Add(Monitor m, Dictionary<string, double> pv)
        {
            owner = m;
            var p = new Pt { T = DateTime.Now, Mono = MonoNow(), Cpu = m.Cpu.Last, Mem = m.Mem.Last, Down = m.Down.Last, Up = m.Up.Last };
            // PC-006: a network reading counts once - at the sample after its probe - not again at every PC tick until the next probe
            DateTime nat = m.NetAt, gat = m.GwAt; bool freshNet = nat != lastNetAt, freshGw = gat != lastGwAt; lastGwAt = gat;
            p.Net = freshNet ? m.NetPing.Last : double.NaN; p.Gw = freshGw ? m.GwPing.Last : double.NaN;
            double v; p.DiskMs = pv.TryGetValue("diskms", out v) ? v : double.NaN; if (double.IsNaN(p.DiskMs)) p.DiskMs = m.DiskOwnMs; p.Faults = pv.TryGetValue("faults", out v) ? v : double.NaN; p.Perf = pv.TryGetValue("perf", out v) ? v : double.NaN;
            double i1, i2; p.Dpc = pv.TryGetValue("dpc", out i1) && pv.TryGetValue("intr", out i2) && !double.IsNaN(i1) && !double.IsNaN(i2) ? i1 + i2 : double.NaN;
            p.Busy = pv.TryGetValue("idle", out v) && !double.IsNaN(v) ? Math.Max(0, Math.Min(100, 100 - v)) : double.NaN; double wd = m.Disk.Avg(5); if (!double.IsNaN(wd)) p.Busy = wd;   /* 22 Dec: the Windows disk alone, not the average of all of them */
            if (pv.TryGetValue("dbytes", out v) && !double.IsNaN(v)) p.DiskMBs = v / 1048576;
            double cm, lim; if (pv.TryGetValue("commit", out cm) && pv.TryGetValue("limit", out lim) && lim > 0 && !double.IsNaN(cm)) p.Commit = 100 * cm / lim;
            p.Lost = freshNet && double.IsNaN(m.NetPing.Last) && m.NetPing.Values(60).Length > 0 && !m.OtherAnswers(); lastNetAt = nat; p.GwLost = freshGw && double.IsNaN(m.GwPing.Last) && m.GwEverReplied && NetWatch.HomeRouter(m.Gateway != "" ? m.Gateway : m.Gateway6);
            lock (m.L) { var top = m.Apps.Where(a => a.Name != "AdeeboMeter" && a.Name != "Idle" && a.Name != "_Total" && !a.NoCpu).OrderByDescending(a => a.Cpu).FirstOrDefault(); if (top != null) { p.TopCpu = top.Name; p.TopCpuPct = top.Cpu; } }
            p.TopIo = PcHealth.TopIo();
            p.Limit = pv.TryGetValue("plimit", out v) ? v : double.NaN;
            var gs = GpuNow.Last; if (gs != null && gs.Real && !gs.Integrated && Clock.Age(gs.At).TotalSeconds <= 70) { p.GpuMem = gs.MemPct(); p.GpuSpill = gs.SharedUsedMb; p.GpuBusy = gs.Busy; var ga = gs.Apps.FirstOrDefault(); if (ga != null && ga.DedMb >= 1024) p.TopGpu = ga.Name; }
            lock (k) { ring.Add(p); while (ring.Count > 0 && MonoSecs(ring[0].Mono, p.Mono) > 15 * 60) ring.RemoveAt(0); }
        }
        // the last two minutes for the monitor that records them ([] for any other one); read again only when a new point came in
        static volatile Monitor owner; static Pt mineAt; static List<Pt> mine = new List<Pt>();
        internal static List<Pt> Mine(Monitor m)
        {
            if (m == null || owner != m) return new List<Pt>(); var n = Newest(); if (n == null || n.Mono != 0 && MonoSecs(n.Mono, MonoNow()) > 60) return new List<Pt>();
            lock (k) if (ReferenceEquals(n, mineAt)) return mine;
            var l = Last(120); lock (k) { mineAt = n; mine = l; } return l;
        }
        // the PC's share of trouble in those minutes, for Situation: the same lines Judge draws below. NaN where nothing was read
        internal static void Into(Situation.In x, List<Pt> pts)
        {
            Func<Func<Pt, bool>, Func<Pt, bool>, double> s = (read, f) => pts.Any(read) ? Share(pts, read, f) : double.NaN;
            x.DiskShare = s(p => !double.IsNaN(p.Busy) || !double.IsNaN(p.DiskMs), DiskBusy); x.Disk = Avg(pts, p => p.Busy); x.DiskMs = Peak(pts, p => p.DiskMs);
            x.DriverShare = s(p => !double.IsNaN(p.Dpc), p => p.Dpc > Limits.DriverRed); x.Driver = Avg(pts, p => p.Dpc);
            x.HeldShare = s(p => !double.IsNaN(p.Perf) || !double.IsNaN(p.Limit), p => !double.IsNaN(HeldTo(p)) && p.Cpu > 50); x.Held = Avg(pts, HeldTo);
            x.GraphicsShare = s(p => !double.IsNaN(p.GpuMem), GpuShort); x.Graphics = Peak(pts, p => p.GpuMem);
            double mem = s(p => !double.IsNaN(p.Mem) || !double.IsNaN(p.Commit), p => Limits.Short(p.Mem, p.Commit, p.Faults)); if (mem >= 0.5) x.MemLv = 2; else if (mem >= 0.25 && x.MemLv == 0) x.MemLv = 1;   /* the commit or the pages read back, never "well used" alone */
        }
        // the internet's delay while this PC moved little, over the last 15 minutes: the middle of at least five answers, else not known
        internal static double QuietNet(Monitor m) { return owner != m ? double.NaN : QuietOf(Last(900)); }
        internal static double QuietOf(List<Pt> pts) { var v = pts.Where(p => !double.IsNaN(p.Net) && p.Down < 2 && p.Up < 1).Select(p => p.Net).ToArray(); return v.Length >= 5 ? Ring.Middle(v) : double.NaN; }
        // 30 Dec: "can't keep up" needs both - a fast drive is 95% busy and still answers at once, and one that slept takes 60 ms for a single request
        internal static bool DiskBusy(Pt p) { return p.Busy > 90 && !(p.DiskMs <= Limits.DiskMsAmber) || p.DiskMs > Limits.DiskMsRed && !(p.Busy < 20); }
        // a game fills the graphics card's memory on purpose. It's short when it is full and programs had to move into the PC's own memory
        internal static bool GpuShort(Pt p) { return p.GpuMem >= Limits.GpuMemFull && !(p.GpuSpill < 1024); }
        internal static Pt Newest() { lock (k) return ring.Count == 0 ? null : ring[ring.Count - 1]; }
        internal static List<Pt> Last(double seconds) { long now = MonoNow(); lock (k) return ring.Where(p => p.Mono == 0 ? (DateTime.Now - p.T).TotalSeconds <= seconds : MonoSecs(p.Mono, now) <= seconds).ToList(); }

        // ---------- the verdict over a window of samples
        static double Share(List<Pt> pts, Func<Pt, bool> f) { var n = pts.Count; return n == 0 ? 0 : (double)pts.Count(f) / n; }
        // hunt 19 T12-5: a share over the points where that counter was read - unread points don't dilute it
        static double Share(List<Pt> pts, Func<Pt, bool> read, Func<Pt, bool> f) { var m = pts.Where(read).ToList(); return m.Count == 0 ? 0 : (double)m.Count(f) / m.Count; }
        static double Peak(List<Pt> pts, Func<Pt, double> f) { var x = pts.Select(f).Where(z => !double.IsNaN(z)).ToList(); return x.Count == 0 ? double.NaN : x.Max(); }
        static double Avg(List<Pt> pts, Func<Pt, double> f) { var x = pts.Select(f).Where(z => !double.IsNaN(z)).ToList(); return x.Count == 0 ? double.NaN : x.Average(); }
        // the speed the processor was held to (% of base): its measured speed when that was low, else what the firmware allowed
        // (% Performance Limit, 100 = no limit) - NaN when it wasn't held back
        static double HeldTo(Pt p)
        {
            if (!(p.Cpu > 50)) return double.NaN;   /* with little to do it slows down by itself */
            if (p.Perf > 0 && p.Perf < Limits.PerfLow) return p.Perf;   /* 0 = not reported */
            return HwLive.Live.Slowed(p.Limit, p.Perf) ? p.Limit : double.NaN;
        }
        static string Most(IEnumerable<string> names) { return names.Where(n => !string.IsNullOrEmpty(n)).GroupBy(n => n).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? ""; }
        // 21 Dec (Ines): the program behind a maxed-out processor - only one that had a fair share of it, in at least half of those moments
        internal static string CpuWho(List<Pt> pts)
        {
            var hot = pts.Where(p => p.Cpu > 90).ToList(); string w = Most(hot.Where(p => p.TopCpuPct <= 0 || Culprit.Fair(p.TopCpuPct, p.Cpu)).Select(p => p.TopCpu));
            return w != "" && hot.Count(p => p.TopCpu == w) * 2 >= hot.Count ? w : "";
        }
        // sit: what Home sees at the same moment - a line that is down, names that fail, a sign-in page aren't in the pings alone
        internal static Capture Judge(List<Pt> pts, DateTime at) { return Judge(pts, at, null); }
        internal static Capture Judge(List<Pt> pts, DateTime at, Situation.Result sit)
        {
            var c = new Capture { T = at, Pts = pts };
            if (pts.Count < 3) { c.Who = "unknown"; c.Lv = 3; c.Text = L.T("Not enough of a record yet - AdeeboMeter keeps the last minutes once it has run for a little while. Press it again next time it feels slow."); return c; }
            // i18n ML-5: the verdict is shown in the tray note and the tool - every sentence is one table line, the numbers as {0}
            // PC-003: memory pressure is a full memory, by Home's rule (1 Jan 2027: 92% used with nothing read back is memory well used); pages read back only count with it (on their own they're often files being opened)
            double memS = Share(pts, p => !double.IsNaN(p.Mem) || !double.IsNaN(p.Commit), p => Limits.Short(p.Mem, p.Commit, p.Faults)), pageS = Share(pts, p => !double.IsNaN(p.Faults), p => p.Faults > Limits.PagesRed && Limits.Short(p.Mem, p.Commit, p.Faults)), cpuS = Share(pts, p => !double.IsNaN(p.Cpu), p => p.Cpu > 90);
            Func<Pt, bool> diskBusy = DiskBusy;
            double diskS = Share(pts, p => !double.IsNaN(p.Busy) || !double.IsNaN(p.DiskMs), diskBusy), heldS = Share(pts, p => !double.IsNaN(HeldTo(p)) && p.Cpu > 50), dpcS = Share(pts, p => p.Dpc > Limits.DriverRed);
            // PC-004: the internet and the router are judged each against its own readings
            int inetN = pts.Count(p => !double.IsNaN(p.Net) || p.Lost), lost = pts.Count(p => p.Lost), gwLost = Enumerable.Range(0, pts.Count).Count(i => pts[i].GwLost && Enumerable.Range(Math.Max(0, i - 2), 5).Any(j => j < pts.Count && pts[j].Lost)); if (gwLost < Situation.LossAfter) gwLost = 0; int gwN = pts.Count(p => !double.IsNaN(p.Gw)) + gwLost;   /* the router's silence counts only together with the internet's: many routers skip a ping of their own */
            double ug, un; bool tun = sit != null ? sit.Vpn : owner != null && owner.VpnUp && owner.VpnWay != 0; if (sit != null) { ug = sit.UsualGw; un = sit.UsualNet; } else Baseline.Usual(Brain.NetKey, out ug, out un);   /* slow is what it is on Home: a line that is always far away isn't slow for being far */
            Func<double, bool> netRed = v => Situation.SlowLv(v, un, tun ? Situation.NetAmberVpn : Situation.NetAmber, tun ? Situation.NetRedVpn : Situation.NetRed, tun ? Situation.NetAmberVpn : Situation.NetAmber) == 2, gwRed = v => Situation.SlowLv(v, ug, Situation.RouterAmber, Situation.RouterRed, Situation.RouterAmber) == 2;
            double inetS = inetN == 0 ? 0 : (double)pts.Count(p => p.Lost && lost >= Situation.LossAfter || netRed(p.Net)) / inetN, gwS = gwN == 0 ? 0 : (double)(pts.Count(p => gwRed(p.Gw)) + gwLost) / gwN;
            double gwMid = Ring.Middle(pts.Select(p => p.Gw).ToArray()), netMid = Ring.Middle(pts.Select(p => p.Net).ToArray()); if (netMid < gwMid * 0.8) gwS = gwN == 0 ? 0 : (double)gwLost / gwN;   /* 22 Dec: traffic passes faster than the router answers its own ping - the router isn't slow */
            if (sit != null && (sit.Has(Situation.Kind.OneAddress) || sit.Has(Situation.Kind.Proxy))) { inetS = 0; if (netRed(netMid) || double.IsNaN(netMid)) inetN = sit.Has(Situation.Kind.Proxy) ? 0 : inetN; }   /* only the measuring address, or everything goes through a proxy */
            var nf = sit == null ? null : sit.Found.FirstOrDefault(f => f.Lv > 0 && f.P != Situation.Part.Pc && f.K != Situation.Kind.WifiLow);
            bool unsure = sit != null && (sit.Has(Situation.Kind.Unconfirmed) || sit.Has(Situation.Kind.Proxy));
            // what keeps the internet from being called fine, though its pings were: no page was tried, a lookup failed or a reply went missing
            var doubts = new List<string>(); if (sit == null || sit.Page == 0) doubts.Add(L.T("opening web pages wasn't tried")); else if (sit.Page < 0) doubts.Add(L.T("a test web page didn't open")); if (sit != null && sit.Out) doubts.Add(L.T("the internet was out a few minutes ago")); if (sit != null && sit.NamesLately) doubts.Add(L.T("finding website addresses (DNS) failed a few minutes ago"));
            bool cleared = doubts.Count == 0 && lost == 0;
            bool netKnown = inetN > 0 || gwN > 0 || nf != null, netBad = inetS >= 0.25 || gwS >= 0.25 || nf != null, quiet = gwLost > 0 && (double)gwLost / gwN >= 0.6 * lost / Math.Max(1, inetN), near = gwS >= 0.25 && gwS >= inetS || quiet && inetS >= 0.25;
            var pc = new List<Tuple<double, string, string, string, double>>();   /* share, cause, culprit, fix, tie-break */
            if (memS > 0 || pageS > 0) pc.Add(Tuple.Create(Math.Max(pageS, memS), string.Format(L.T("memory was {0}% full"), HwSpecs.Fmt(Peak(pts, p => p.Mem))) + (Peak(pts, p => p.Commit) > 92 ? " " + string.Format(L.T("({0}% of what Windows promised programs)"), HwSpecs.Fmt(Peak(pts, p => p.Commit))) : "") + " - " + L.T("Windows swaps programs out to the disk and back") + (double.IsNaN(Peak(pts, p => p.Faults)) ? "" : " " + string.Format(L.T("({0} pages/s read back at worst)"), HwSpecs.Fmt(Peak(pts, p => p.Faults)))), "", L.T("close the heaviest app (Hardware nerds > Why is this PC struggling? shows how much each one frees), or add memory"), 0.05));
            // PC-007: the program doing the disk work while the disk was struggling, not across the whole two minutes
            if (diskS > 0) pc.Add(Tuple.Create(diskS, string.Format(L.T("the disk was {0}% busy, up to {1} ms per request"), Peak(pts, p => p.Busy) >= 99 ? "100" : HwSpecs.Fmt(Peak(pts, p => p.Busy)), HwSpecs.Fmt(Peak(pts, p => p.DiskMs))), Most(pts.Where(diskBusy).Select(p => p.TopIo)), L.T("let it finish, or move that job to the night (Hardware nerds > Disk speed shows if the disk itself is slow)"), 0.0));
            string cpuWho = CpuWho(pts);
            if (cpuS > 0) pc.Add(Tuple.Create(cpuS, string.Format(L.T("the processor was maxed out ({0}%)"), HwSpecs.Fmt(Peak(pts, p => p.Cpu))), cpuWho == "" ? "" : Culprit.Said(cpuWho), cpuWho == "" ? L.T("What's running shows who - no single program stood out") : Culprit.CanClose(cpuWho) ? L.T("close or pause that program") : L.T("let it finish - it isn't one to close"), 0.0));
            if (heldS > 0) pc.Add(Tuple.Create(heldS, string.Format(L.T("the processor was held back to {0}% of its speed ({1})"), HwSpecs.Fmt(Avg(pts.Where(p => !double.IsNaN(HeldTo(p)) && p.Cpu > 50).ToList(), HeldTo)), L.T(HwLive.HeldWhyNow(Avg(pts, p => p.Limit)))), "", L.T("plug in, clear the vents, and pick Best performance in Settings > Power"), 0.0));
            double gpuS = Share(pts, p => !double.IsNaN(p.GpuMem), GpuShort);   /* 21 Dec: the graphics card's memory full - games, video and the desktop stutter */
            if (gpuS > 0) pc.Add(Tuple.Create(gpuS, string.Format(L.T("the graphics card's memory was {0}% full"), HwSpecs.Fmt(Peak(pts, p => p.GpuMem))), Most(pts.Where(GpuShort).Select(p => p.TopGpu)), L.T("close or pause the program holding the graphics card (My PC › Hardware shows who)"), 0.05));
            if (dpcS > 0) pc.Add(Tuple.Create(dpcS, string.Format(L.T("a driver kept the processor busy ({0}% on interrupts) - stutter, crackling sound, mouse lag"), HwSpecs.Fmt(Peak(pts, p => p.Dpc))), "", L.T("update the Wi-Fi, audio and graphics drivers"), 0.0));
            // the line first, then the order: a nudge can't lift a part over the line (PC-003)
            var best = pc.Where(t => t.Item1 >= 0.25).OrderByDescending(t => t.Item1 + t.Item5).FirstOrDefault(); bool pcBad = best != null;
            bool pcBlind = Share(pts, p => double.IsNaN(p.Busy) && double.IsNaN(p.DiskMs) && double.IsNaN(p.Faults)) > 0.5;   /* the processor and the memory in use come without Windows' counters: they don't clear the disk */
            string when = string.Format(L.T("At {0}:"), at.ToString("t", CultureInfo.CurrentCulture)) + " ";
            // PC-005: replies that never came are loss, not "? ms"
            double netAvg = Avg(pts, p => p.Net);
            bool netOff = Cfg.NetSec <= 0;   /* Rosa 8: "off" is only said when it is off */
            string netNow = !netKnown ? (netOff ? L.T("the internet wasn't measured (the background checks are off)") : L.T("the internet wasn't measured in those minutes")) : inetN == 0 ? string.Format(L.T("the internet wasn't measured, the router answered in {0} ms"), HwSpecs.Fmt(Avg(pts, p => p.Gw)))
                : double.IsNaN(netAvg) ? string.Format(L.T("the internet didn't answer at all ({0} lost replies)"), lost) : string.Format(L.T("the internet answered in {0} ms"), HwSpecs.Fmt(netAvg)) + (lost > 0 ? " " + string.Format(lost == 1 ? L.T("with {0} lost reply") : L.T("with {0} lost replies"), lost) : "");
            string pcStats = string.Format(L.T("processor {0}%, disk {1}% busy"), HwSpecs.Fmt(Avg(pts, p => p.Cpu)), HwSpecs.Fmt(Avg(pts, p => p.Busy)));
            string pcFine = pcBlind ? L.T("Windows didn't share this PC's own numbers, so I can't say whether the PC was fine.") : string.Format(L.T("The PC itself was fine: {0}."), pcStats);
            c.PcBlind = pcBlind;
            if (pcBad)
            {
                c.Cause = best.Item2; c.Culprit = best.Item3; c.Fix = best.Item4; c.Lv = best.Item1 >= 0.5 ? 2 : 1;
                c.Who = netBad ? "both" : "pc";
                if (nf != null && (Situation.IsDead(nf.K) || nf.K == Situation.Kind.SignIn || nf.K == Situation.Kind.NamesDown) && NetFix(nf, sit) != "") c.Fix = NetFix(nf, sit);   /* nothing opens until this is right: the network's step first */
                // PC-001: an unmeasured internet isn't cleared
                string nw = NetWords(nf); if (nw == "" && nf != null && Situation.IsDead(nf.K)) nw = L.T("nothing past your router answered"); c.Text = when + (netBad ? L.T("both this PC and the internet.") : netKnown && cleared && !unsure ? L.T("this PC, not the internet.") : L.T("this PC.")) + " " + Up(c.Cause) + (c.Culprit != "" ? " - " + string.Format(L.T("mostly {0}"), c.Culprit) : "") + ". " + (netBad ? nw != "" ? Up(nw) + "." : string.Format(L.T("The internet was slow too ({0})."), netNow) : Up(netNow) + ".") + " " + string.Format(L.T("Try: {0}."), c.Fix);
            }
            else if (netBad)
            {
                c.Who = "internet"; c.Lv = Math.Max(inetS, gwS) >= 0.5 ? 2 : 1;
                c.Cause = quiet ? string.Format(L.T("your router, or the way to it, didn't answer ({0} lost replies)"), gwLost) : near ? string.Format(L.T("your router / Wi-Fi was slow to answer ({0} ms)"), HwSpecs.Fmt(Avg(pts, p => p.Gw))) : double.IsNaN(netAvg) ? string.Format(L.T("the internet beyond your router didn't answer ({0} lost replies)"), lost)
                    : lost > 0 ? string.Format(L.T("the internet beyond your router was slow or dropped replies ({0} ms, {1} lost)"), HwSpecs.Fmt(netAvg), lost) : string.Format(L.T("the internet beyond your router was slow or dropped replies ({0} ms)"), HwSpecs.Fmt(netAvg));
                string nw = NetWords(nf), nx = NetFix(nf, sit); if (nw != "" && !(quiet && nf.P != Situation.Part.Link)) { c.Cause = nw; c.Lv = nf.Lv; } else if (quiet) nx = "";
                else if (sit != null && !sit.LinkClean && !near) { c.Cause = netNow; if (nf != null) c.Lv = nf.Lv; }   /* the router isn't cleared for that stretch: what was measured, not "beyond your router" */
                else if (nf != null) c.Lv = Math.Max(c.Lv, nf.Lv);
                c.Text = when + (pcBlind ? L.T("the internet.") : L.T("the internet, not this PC.")) + " " + Up(c.Cause) + ". " + pcFine;   /* PC-002: only cleared when it was read */
                if (sit != null && nf != null && nf == sit.Top && sit.Second != null && sit.Second.P != Situation.Part.Pc) c.Text += SituationNow.Also(sit.Second);   /* two faults on the way out: both are said */
                c.Fix = nx != "" ? nx : near ? L.T(sit != null && !sit.Wifi ? "check the cable, or try another port on the router" : "move closer to the router or use a cable") : L.T("if it keeps happening, Report for my provider puts the numbers together");
            }
            else if (pcBlind)
            {
                c.Who = "unknown"; c.Lv = 3;
                c.Text = when + string.Format(L.T("{0}, but this PC's own counters (memory, disk) weren't readable for most of the 2 minutes - so I can't clear the PC. Press it again; if it keeps saying this, Windows' performance counters are switched off."), Up(netNow));
            }
            else if (!netKnown || inetN == 0 || unsure)   /* hunt 19 T12-5: the router alone says nothing about the internet */
            {   /* PC-001: the PC was fine; the internet is unknown, so it can't be put on the site or app either */
                c.Who = "notpc"; c.Lv = 3;
                c.Text = when + string.Format(netOff ? L.T("not this PC - {0}. The internet wasn't measured (the background checks are off), so it could be the internet or the site / app.") : L.T("not this PC - {0}. The internet wasn't measured in those minutes, so it could be the internet or the site / app."), pcStats);
                c.Fix = netOff ? L.T("turn the background checks on (Settings) so next time the internet is measured too") : L.T("wait a minute and check again - the internet is measured by then");
            }
            else if (!cleared)
            {   /* quick pings alone don't put it on the site or app */
                c.Who = "notpc"; c.Lv = 3;
                c.Text = when + (doubts.Count > 0 ? string.Format(L.T("not this PC - {0}. Can't tell whether it was the internet or the site / app: {1}, but {2}."), pcStats, netNow, string.Join(", ", doubts)) : string.Format(L.T("not this PC - {0}. Can't tell whether it was the internet or the site / app: {1}."), pcStats, netNow));
                c.Fix = sit == null || sit.Page == 0 ? L.T("run The internet is slow under What's wrong? - it tries a web page too") : L.T("check again in a few minutes");
            }
            else
            {
                c.Who = "app"; c.Lv = 1;
                c.Text = when + string.Format(L.T("not this PC and not the internet - both were fine ({0}, {1}). The slowness is most likely the site or app itself - its servers, or the app's own work."), pcStats, netNow) + " " + L.T("A test web page opened too.");
                c.Fix = L.T("try another site or app: if only this one is slow, it's on their side");
            }
            return c;
        }
        // the network's fault in this answer's words, when it's more than a slow or missing ping ("" = the ping sentences say it)
        static string NetWords(Situation.Finding f)
        {
            if (f == null) return "";
            switch (f.K)
            {
                case Situation.Kind.Offline: return L.T("this PC wasn't connected to any network");
                case Situation.Kind.NoAddress: return L.T("the router gave this PC no address");
                case Situation.Kind.Near: return L.T("your router wasn't answering, and neither was anything past it");
                case Situation.Kind.Cut: return L.T("nothing online answered - the router, the modem or your provider");
                case Situation.Kind.DownVpn: return L.T("nothing past your router answered while the VPN was on");
                case Situation.Kind.Blocked: return L.T("nothing online connected - a firewall, the modem or your provider");
                case Situation.Kind.SignIn: return L.T("this network wants you to sign in first");
                case Situation.Kind.NamesDown: return L.T("website addresses couldn't be found (DNS)");
                case Situation.Kind.Quiet: return f.Or.Length > 0 ? L.T("website addresses stopped being found, and the internet hadn't answered since") : "";
                case Situation.Kind.NamesSlow: if (f.Sent > 0) return string.Format(L.T("finding website addresses (DNS) worked on and off ({0} of the last {1} lookups failed or were slow)"), f.Lost, f.Sent); return string.Format(L.T("finding website addresses (DNS) took {0} ms"), HwSpecs.Fmt(f.Ms));
                case Situation.Kind.Upload: return L.T("this PC's own upload was filling the line");
                case Situation.Kind.Download: return L.T("a download on this PC was filling the line");
                case Situation.Kind.LinkLoss: return string.Format(L.T("replies went missing between this PC and your router ({0} of the last {1})"), f.Lost, f.Sent);
                case Situation.Kind.LinkSwing: return string.Format(L.T("your router's answers were jumping about (some took {0} ms)"), HwSpecs.Fmt(f.Ms));
                case Situation.Kind.Flaky: return string.Format(L.T("the internet came and went ({0} of the last {1} checks were slow or got no answer)"), f.Lost, f.Sent);
                case Situation.Kind.Loss: return string.Format(f.Late > 0 ? L.T("{0} of the last {1} internet checks failed or took a second longer than usual") : L.T("the internet lost {0} of the last {1} replies"), f.Lost, f.Sent);
                default: return "";
            }
        }
        static string NetFix(Situation.Finding f, Situation.Result sit)
        {
            if (f == null) return "";
            switch (f.K)
            {
                case Situation.Kind.Offline: return L.T("join a Wi-Fi network, or check the cable");
                case Situation.Kind.NoAddress: case Situation.Kind.Near: case Situation.Kind.Cut: return L.T(owner != null && Whose.Others(owner) ? "check the cable or the Wi-Fi, then tell whoever runs this network" : "check the cable or the Wi-Fi, then restart the router");
                case Situation.Kind.DownVpn: return L.T("turn the VPN off for a moment: if it works then, it was the VPN");
                case Situation.Kind.SignIn: return L.T("open your browser and sign in to this network");
                case Situation.Kind.NamesDown: case Situation.Kind.NamesSlow: return L.T("disconnect and reconnect; if that doesn't help, try another DNS server");
                case Situation.Kind.LinkSwing: case Situation.Kind.LinkLoss: return L.T(sit != null && !sit.Wifi ? "check the cable, or try another port on the router" : "move closer to the router or use a cable");
                case Situation.Kind.Upload: return L.T("pause the upload, or let it finish");
                case Situation.Kind.Download: return L.T("pause the download, or let it finish");
                default: return "";
            }
        }
        internal static string WhoText(string who) { return who == "pc" ? L.T("this PC") : who == "both" ? L.T("this PC and the internet") : who == "internet" ? L.T("the internet / your router") : who == "app" ? L.T("the site or app itself") : who == "notpc" ? L.T("not this PC - the rest isn't clear") : L.T("not sure"); }   /* PC-010 */
        static string Up(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        // ---------- pressing "It feels slow": freeze the last 2 minutes, judge, keep the last 30
        static readonly object fk = new object();
        public static Capture FeltSlow()
        {
            var own = owner; var c = Judge(Last(150), DateTime.Now, own == null ? null : SituationNow.Fresh(own));
            if (c.Pts.Count >= 3) lock (fk)
                {
                    try
                    {
                        var path = Store.PathOf("feltslow.txt"); var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
                        lines.Add(c.T.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "\t" + c.Who + "\t" + c.Lv.ToString(CultureInfo.InvariantCulture) + "\t" + Clean(c.Text) + "\t" + Series(c.Pts));
                        while (lines.Count > 30) lines.RemoveAt(0);
                        FullView.WriteSafe(path, string.Join("\n", lines) + "\n", false);
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("feltslow: " + e.Message); }
                }
            lock (fk) { lastTry = c; if (c.Pts.Count >= 3) lastCap = c; }
            return c;
        }
        // PC-012: the last press and the last press with a full record are kept apart, so the result view shows what was just pressed
        static Capture lastCap, lastTry;
        internal static Capture Latest { get { lock (fk) return lastCap; } }
        internal static Capture LastTry { get { lock (fk) return lastTry; } }
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '); }
        internal static List<string[]> Earlier()
        {
            var r = new List<string[]>();
            try { var path = Store.PathOf("feltslow.txt"); if (File.Exists(path)) foreach (var l in File.ReadAllLines(path)) { var p = l.Split('\t'); if (p.Length >= 4) r.Add(p); } }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return r;
        }
        // "CPU 12 15 95 ; Disk 5 8 99 ; Ping 14 15 210" - one number per sample, so a picture, the CSV and an AI can all read it
        internal static string Series(List<Pt> pts)
        {
            Func<double, string> n = v => double.IsNaN(v) ? "-" : Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
            var take = pts.Skip(Math.Max(0, pts.Count - 30)).ToList(); var sb = new StringBuilder();
            sb.Append("CPU ").Append(string.Join(" ", take.Select(p => n(p.Cpu)).ToArray()));
            sb.Append(" ; Disk ").Append(string.Join(" ", take.Select(p => n(p.Busy)).ToArray()));
            sb.Append(" ; Memory ").Append(string.Join(" ", take.Select(p => n(p.Mem)).ToArray()));
            sb.Append(" ; Ping ").Append(string.Join(" ", take.Select(p => p.Lost ? "x" : n(p.Net)).ToArray()));
            if (take.Count > 0) sb.Append(" ; Seconds ").Append(string.Join(" ", take.Select(p => n((p.T - take[0].T).TotalSeconds)).ToArray()));   /* PC-009: when each reading was taken */
            return sb.ToString();
        }

        // ---------- the tool: the last time it felt slow (or right now, if never pressed)
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        internal static List<string[]> Rows(bool now)
        {
            var rows = new List<string[]>();
            var c = now ? FeltSlow() : (LastTry ?? FeltSlow());
            rows.Add(R(c.Lv, "Verdict", c.Text, c.Fix == "" ? "" : "Try: " + c.Fix, c.Pts.Count >= 3 ? "m" : "u"));
            var full = Latest; if (c.Pts.Count < 3 && full != null) rows.Add(R(3, "Last full record", full.T.ToString(AdeeboMeter.Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture) + ": " + full.Text, "", "m"));
            if (c.Pts.Count >= 3)
            {
                var pts = c.Pts;
                rows.Add(R(c.Who == "pc" || c.Who == "both" ? 2 : c.Who == "unknown" || c.Who == "notpc" ? 3 : 0, "Who", WhoText(c.Who), "", "i"));
                // PC-011: a part with no readable sample is unknown (3), never green
                Func<double, bool, int> lvOf = (pk, bad) => double.IsNaN(pk) ? 3 : bad ? 1 : 0;
                rows.Add(R(lvOf(Peak(pts, p => p.Cpu), Peak(pts, p => p.Cpu) > 90), "Processor", "average " + HwSpecs.Fmt(Avg(pts, p => p.Cpu)) + "% · peak " + HwSpecs.Fmt(Peak(pts, p => p.Cpu)) + "%" + (Most(pts.Select(p => p.TopCpu)) != "" ? " · busiest: " + Most(pts.Select(p => p.TopCpu)) : ""), "", "m"));
                rows.Add(R(double.IsNaN(Peak(pts, p => p.Busy)) && double.IsNaN(Peak(pts, p => p.DiskMs)) ? 3 : Peak(pts, p => p.Busy) > 90 || Peak(pts, p => p.DiskMs) > 50 ? 1 : 0, "Disk", "busy " + HwSpecs.Fmt(Avg(pts, p => p.Busy)) + "% on average · up to " + HwSpecs.Fmt(Peak(pts, p => p.DiskMs)) + " ms per request" + (Most(pts.Select(p => p.TopIo)) != "" ? " · busiest: " + Most(pts.Select(p => p.TopIo)) : ""), "", "m"));
                rows.Add(R(double.IsNaN(Peak(pts, p => p.Faults)) && double.IsNaN(Peak(pts, p => p.Mem)) ? 3 : pts.Any(p => Limits.Short(p.Mem, p.Commit, p.Faults)) ? 1 : 0, "Memory", HwSpecs.Fmt(Avg(pts, p => p.Mem)) + "% in use (peak " + HwSpecs.Fmt(Peak(pts, p => p.Mem)) + "%) · read back from disk up to " + HwSpecs.Fmt(Peak(pts, p => p.Faults)) + " pages/s", "", "m"));
                var work = pts.Where(p => p.Cpu > 50).ToList(); double perf = Avg(work.Count > 0 ? work : pts, p => p.Perf); if (!double.IsNaN(perf)) rows.Add(R(PcHealth.SpeedLv(perf, work.Count > 0 ? 100 : 0), "Processor speed", HwSpecs.Fmt(perf) + "% of its rated speed" + (work.Count == 0 && perf < Limits.PerfLow ? " - it had little to do" : ""), "", "m"));
                double dpc = Peak(pts, p => p.Dpc); if (!double.IsNaN(dpc)) rows.Add(R(dpc > 15 ? 1 : 0, "Driver interrupts", "up to " + HwSpecs.Fmt(dpc) + "% of the processor", "", "m"));
                int lostN = pts.Count(p => p.Lost); double netA = Avg(pts, p => p.Net), gwA = Avg(pts, p => p.Gw);
                string inet = !double.IsNaN(netA) ? HwSpecs.Fmt(netA) + " ms on average · " + lostN + " lost replies" : lostN > 0 ? "no replies - " + lostN + " lost" : "not measured";   /* PC-005 */
                rows.Add(R(c.Who == "internet" || c.Who == "both" ? 1 : c.Who == "notpc" ? 3 : double.IsNaN(netA) && lostN == 0 && double.IsNaN(gwA) ? 3 : 0, "Internet", inet + (double.IsNaN(gwA) ? "" : " · router " + HwSpecs.Fmt(gwA) + " ms"), "", "m"));
                // PC-009: the real spacing - 5 s normally, 15 s on Penny, longer if the PC was asleep
                var gaps = pts.Zip(pts.Skip(1), (a, b) => (b.T - a.T).TotalSeconds).Where(g => g > 0).OrderBy(g => g).ToList(); double step = gaps.Count > 0 ? Ring.Middle(gaps.ToArray()) : 5;   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
                rows.Add(R(3, "Timeline (about " + HwSpecs.Fmt(step) + " s steps)", Series(pts), "", "m"));
                rows.Add(R(3, "Judged on", pts.First().T.ToString("T", CultureInfo.CurrentCulture) + " - " + pts.Last().T.ToString("T", CultureInfo.CurrentCulture) + " · " + pts.Count + " readings · a part counts as the cause when it's over its line for a quarter of them: processor over 90%, memory over 90% full, more than 300 pages/s read back, disk over 90% busy or 50 ms per request, processor below 60% of its speed while busy, drivers over 15%; the internet: over 150 ms, the router over 50 ms, or lost replies", "", "i"));
            }
            string pat = Pattern(); if (pat != "") rows.Add(R(3, "Pattern", pat, "", "m"));
            foreach (var e in Earlier().AsEnumerable().Reverse().Skip(c.Pts.Count >= 3 ? 1 : 0).Take(8))
            {
                DateTime t; DateTime.TryParse(e[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t); int lv; if (!int.TryParse(e[2], out lv)) lv = 0;
                rows.Add(R(e[1] == "unknown" || e[1] == "notpc" ? 3 : Math.Max(0, Math.Min(lv, 2)), "Earlier: " + t.ToString(AdeeboMeter.Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture), WhoText(e[1]), "", "m"));
            }
            return rows;
        }
        // how often each side was to blame, over the saved presses - the pattern beats any single moment
        internal static string Pattern()
        {
            var e = Earlier(); if (e.Count < 3) return "";
            int pc = e.Count(x => x[1] == "pc" || x[1] == "both"), net = e.Count(x => x[1] == "internet" || x[1] == "both"), app = e.Count(x => x[1] == "app");
            return "Of the last " + e.Count + " times it felt slow: this PC " + pc + "×, the internet " + net + "×, the site / app " + app + "×.";
        }
    }
}
