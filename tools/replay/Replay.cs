// AdeeboMeter - the verdict replay: seeded, made-up samples through the live network rules, every judge input, finding, path,
// headline and event written out. Run before and after a change to the rules: the two files must be the same. The Linux engine runs
// it too; there the "N" lines (the network) must match and the "P" lines (the PC, the words) are left out.
// Built beside the app's own source with its own Main (tools/replay/run.sh). Never part of a release.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace AdeeboMeter
{
    static class VerdictReplay
    {
        // a generator of its own: the same numbers on every runtime
        sealed class Dice { ulong s; public Dice(int seed) { s = (ulong)seed * 2654435761UL + 88172645463325252UL; } public double D() { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return (s % 1000000007UL) / 1000000007.0; } public bool P(double p) { return D() < p; } public int I(int n) { return (int)(D() * n); } public double Near(double m, double w) { return Math.Max(1, m + (D() - 0.5) * 2 * w); } }
        static readonly string[] PcFields = { "Cpu", "CpuHot", "CpuBusy", "OnBattery", "Mem", "Disk", "MemLv", "DiskShare", "DiskMs", "DriverShare", "Driver", "HeldShare", "Held", "GraphicsShare", "Graphics", "WinFreeGb", "WinSizeGb", "OtherFreeGb", "OtherSizeGb", "WinDrive", "OtherDrive" };
        static string V(object o)
        {
            if (o == null) return "null"; if (o is double) { double d = (double)o; return double.IsNaN(d) ? "nan" : Math.Round(d, 3).ToString("0.###", CultureInfo.InvariantCulture); }
            if (o is DateTime) return (DateTime)o == default(DateTime) ? "none" : "set"; if (o is Array) return string.Join("/", ((Array)o).Cast<object>().Select(V)); return Convert.ToString(o, CultureInfo.InvariantCulture);
        }
        static string Plain(string t) { return System.Text.RegularExpressions.Regex.Replace(t ?? "", @"from \d\d:\d\d to \d\d:\d\d|for a moment at \d\d:\d\d|\d\d:\d\d", "HH:MM"); }
        static readonly string[] Phases = { "good", "good", "good", "slow", "lossy", "verylossy", "router", "line", "names", "tcponly", "change", "wake", "jumpy", "weak", "oneaddress", "flaky", "offline", "vpn", "signin", "ipv6", "publicgw", "proxy", "page", "busy", "nogw", "slownames", "noaddress", "standstill", "quietrouter" };

        static void Scene(int seed, StringBuilder o)
        {
            var r = new Dice(seed); var m = New(); double t = 0; Clock.Test(t); string ph = "good"; int left = 90; bool wifi = r.P(0.5), vpn = false, gwUp = true, netUp = true, quietGw = r.P(0.1), tcp = false; string gw = "192.168.1.1", gw6 = ""; double sinceNet = 0, sinceDns = 0, sinceIf = 0; int evs = 0; bool learnt = r.P(0.4); Brain.NetKey = "replay-" + seed; double gBase = r.Near(3, 2), nBase = r.Near(20, 12);
            if (learnt) for (int i = 0; i < 130; i++) Baseline.Minute(m.Inner, Brain.NetKey, "x", gBase, nBase, 0);
            Setup(m, gw, gw6, wifi, wifi ? 80 : -1, vpn, true, "", true); m.Address(gw, wifi, vpn, "192.168.1.20");
            o.Append("== ").Append(seed).Append(learnt ? " learnt" : "").Append(quietGw ? " quietgw" : "").Append(wifi ? " wifi" : "").Append('\n');
            for (int step = 0; step < 1100; step++)
            {
                t += 2; Clock.Test(t); sinceNet += 2; sinceDns += 2; sinceIf += 2;
                if (--left <= 0)
                {
                    string was = ph; ph = Phases[r.I(Phases.Length)]; left = r.P(0.25) ? 4 + r.I(12) : 20 + r.I(200); o.Append("phase ").Append(ph).Append(' ').Append(step).Append('\n');
                    if (was == "offline" || was == "noaddress" || was == "vpn" || was == "ipv6" || was == "publicgw" || was == "proxy" || was == "signin") { vpn = false; gw = "192.168.1.1"; gw6 = ""; m.NetProxied = false; m.SignInSeen = 0; m.NewNetwork(); }
                    if (ph == "change") { gw = "10.0." + r.I(200) + ".1"; m.NewNetwork(); } else if (ph == "wake") { m.Resumed(); m.NewNetwork(); } else if (ph == "vpn") { vpn = true; m.NewNetwork(); }
                    else if (ph == "ipv6") { gw = ""; gw6 = "fe80::1"; m.NewNetwork(); } else if (ph == "publicgw") { gw = "100.64.0.1"; m.NewNetwork(); } else if (ph == "offline") { gw = ""; gw6 = ""; } else if (ph == "noaddress") { gw = ""; }
                    else if (ph == "proxy") { m.NewNetwork(); m.NetProxied = true; } else if (ph == "signin") { m.NewNetwork(); m.SignInSeen = 1; } else if (ph == "page") m.PageSaw(r.P(0.5), m.Epoch); else if (ph == "standstill") { t += 400; Clock.Test(t); if (m.StoodStill(Clock.Mono, 0)) m.NewNetwork(); }
                    tcp = ph == "tcponly" || ph == "vpn" && r.P(0.3); if (ph == "tcponly" && r.P(0.5)) m.NewNetwork();
                    Setup(m, gw, gw6, wifi, wifi ? (ph == "weak" ? 15 + r.I(25) : 70 + r.I(25)) : -1, vpn, ph != "offline", ph == "noaddress" ? "eth0" : "", true); m.Address(gw != "" ? gw : gw6, wifi, vpn, "192.168.1.20");
                }
                m.StoodStill(Clock.Mono, 2);
                gwUp = ph != "router" && ph != "offline" && ph != "noaddress"; netUp = gwUp && ph != "line" && ph != "signin" && ph != "proxy";
                double load = ph == "busy" ? r.Near(30, 12) : r.Near(1, 0.9), up = ph == "busy" && seed % 2 == 0 ? r.Near(12, 6) : 0.2;
                m.Cpu.Add(r.Near(ph == "busy" && seed % 3 == 0 ? 92 : 20, 8)); m.Mem.Add(r.Near(seed % 7 == 0 ? 93 : 50, 3)); m.Commit.Add(55); m.Disk.Add(r.Near(8, 7)); m.Down.Add(load); m.Up.Add(up);
                bool any = gw != "" || gw6 != "";
                if (any && ph != "nogw")
                {
                    double g = !gwUp || quietGw || ph == "quietrouter" ? double.NaN : ph == "jumpy" ? (r.P(0.35) ? r.Near(120, 60) : r.Near(gBase, 1)) : ph == "weak" ? (r.P(0.12) ? double.NaN : r.Near(45, 30)) : ph == "slow" && seed % 2 == 1 ? r.Near(90, 25) : ph == "busy" ? r.Near(40, 30) : r.P(0.003) ? double.NaN : r.Near(gBase, 1.5);
                    m.GwSample(Math.Round(g)); if (!double.IsNaN(g)) Bloat.Sample(g, load, up, Brain.NetKey);
                }
                if (sinceNet >= (ph == "busy" ? 4 : 14) && any)
                {
                    sinceNet = 0; double n = !netUp ? double.NaN : ph == "slow" ? r.Near(260, 90) : ph == "lossy" ? (r.P(0.18) ? double.NaN : r.Near(nBase, 5)) : ph == "verylossy" ? (r.P(0.45) ? double.NaN : r.Near(nBase, 5)) : ph == "flaky" ? (step / 20 % 3 == 0 ? double.NaN : r.Near(nBase, 5)) : ph == "oneaddress" ? double.NaN : ph == "weak" ? (r.P(0.15) ? double.NaN : r.Near(nBase + 50, 40)) : ph == "jumpy" ? r.Near(nBase + 60, 60) : ph == "busy" ? r.Near(nBase + 120, 70) : r.P(0.005) ? double.NaN : r.Near(nBase, 5);
                    if (!double.IsNaN(n)) n = Math.Round(n); if (tcp && !double.IsNaN(n)) { m.ViaTcpNow = true; lock (m.L) m.NetViaTcp = true; if (r.P(0.15)) n += 1000; } else if (!double.IsNaN(n)) lock (m.L) { m.NetIcmpEver = true; m.NetViaTcp = false; }
                    m.NetSample(n, "1.1.1.1", ph == "vpn" ? 7 : r.P(0.01) ? 9 : 3); m.ViaTcpNow = false; if (m.NetChangePending) m.NewNetwork();
                    bool wrong = m.LooksWrong(); o.Append("N wrong ").Append(wrong ? '1' : '0').Append(m.OtherAnswers() ? '1' : '0').Append(m.RouterSilentNow() ? '1' : '0').Append('\n');
                    if (wrong && r.P(0.9)) { double b = ph == "oneaddress" ? r.Near(nBase, 5) : !netUp ? double.NaN : ph == "slow" ? r.Near(250, 90) : r.P(ph == "lossy" ? 0.15 : ph == "verylossy" ? 0.4 : 0.02) ? double.NaN : r.Near(nBase, 6); if (!double.IsNaN(b)) b = Math.Round(b); m.OtherSample(tcp ? double.NaN : b, b); }
                    if (sinceDns >= 60) { sinceDns = 0; bool bad = !netUp || ph == "names" || ph == "slownames" && r.P(0.3); m.NamesSample(bad, bad ? double.NaN : Math.Round(r.Near(ph == "slownames" ? 700 : 25, 10))); }
                }
                if (step % 5 == 4) Dump(m, o, ref evs);
            }
            m.Quit();
        }
        static void Dump(Meter m, StringBuilder o, ref int evs)
        {
            string head; int lv = m.JudgeForTest(out head); var x = m.Input(); var sit = m.Sit;
            var n = new StringBuilder(); var p = new StringBuilder();
            foreach (var f in typeof(Situation.In).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).OrderBy(f => f.Name, StringComparer.Ordinal))
            { if (f.Name == "Before") continue; (PcFields.Contains(f.Name) ? p : n).Append(' ').Append(f.Name).Append('=').Append(V(f.GetValue(x))); }
            o.Append("N in").Append(n).Append('\n').Append("P in").Append(p).Append('\n');
            Func<Situation.Finding, string> say = f => f.K + ":" + f.P + ":" + f.Lv + ":" + f.S + ":" + V(f.Ms) + ":" + V(f.Pct) + ":" + f.Lost + "/" + f.Sent + "/" + f.Late + ":" + string.Join("+", f.Or.Select(z => z.ToString())) + ":" + f.VpnToo;
            o.Append("N found ").Append(string.Join(" ", sit.Found.Where(f => f.P != Situation.Part.Pc).Select(say))).Append(" doubt=").Append(sit.Doubt).Append(" quiet=").Append(sit.RouterQuiet).Append(sit.NoRouter).Append(sit.NoNet).Append(sit.NoNames).Append(sit.Few).Append(sit.LinkClean).Append('\n');
            o.Append("P found ").Append(string.Join(" ", sit.Found.Where(f => f.P == Situation.Part.Pc).Select(say))).Append(" lv=").Append(lv).Append('/').Append(sit.Lv).Append(" head=").Append(Plain(head)).Append('\n');
            var path = m.PathNow(); o.Append("N path ").Append(string.Join("", path.Skip(1))).Append(" off=").Append(m.OfflineNow).Append(m.UnconfirmedNow).Append('\n'); o.Append("P path ").Append(path[0]).Append(m.WaitingNow()).Append('\n');
            var all = m.Events.Recent(300); all.Reverse(); foreach (var e in all.Skip(Math.Min(evs, all.Count))) o.Append(e.Kind == "inet" || e.Kind == "gw" || e.Kind == "net" ? "N ev " : "P ev ").Append(e.Lv).Append(' ').Append(e.Kind).Append(' ').Append(Plain(e.Text)).Append('\n'); evs = all.Count;
        }
        static int Main(string[] a)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            int from = a.Length > 1 ? int.Parse(a[1], CultureInfo.InvariantCulture) : 1, to = a.Length > 2 ? int.Parse(a[2], CultureInfo.InvariantCulture) : 60;
            Prepare(Path.GetFullPath(a.Length > 3 ? a[3] : "replay-data"));
            using (var w = new StreamWriter(a[0], false, new UTF8Encoding(false))) for (int s = from; s <= to; s++) { var o = new StringBuilder(); Scene(s, o); w.Write(o.ToString()); }
            Environment.Exit(0); return 0;
        }

#if LINUX
        static Meter New() { return new Meter(new Engine(true)); }
        static void Prepare(string dir) { Directory.CreateDirectory(dir); Cfg.DataDir = dir; Cfg.History = false; }
#else
        static Meter New() { return new Meter(new Monitor()); }
        static void Prepare(string dir) { Directory.CreateDirectory(dir); Program.Dir = dir; Cfg.History = false; Cfg.Alerts = false; Cfg.Quiet = false; Voice.Serious = true; typeof(WinNet).GetField("broken", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, true); }   /* Windows' own answer: "not known", always */
#endif
        static void Setup(Meter m, string gw, string gw6, bool wifi, int sig, bool vpn, bool phys, string apipa, bool read)
        {
            lock (m.L) { var i = m.Inner; i.Gateway = gw; i.Gateway6 = gw6; i.HasWifi = wifi; i.AdapterKind = wifi ? "Wi-Fi" : "LAN"; i.WifiSignal = sig; i.VpnUp = vpn; i.PhysUp = phys; i.Apipa = apipa; i.LinkRead = read; i.Adapter = gw == "" && gw6 == "" ? "" : "eth0"; }
        }
        // one face for the Windows monitor and the Linux engine
        sealed class Meter
        {
#if LINUX
            public readonly Engine Inner; public Meter(Engine m) { Inner = m; } public Situation.In Input() { return SituationNow.Net(Inner); }
            public int[] PathNow() { return Inner.PathForTest(); } public string WaitingNow() { return ""; }
#else
            public readonly Monitor Inner; public Meter(Monitor m) { Inner = m; } public Situation.In Input() { return SituationNow.Of(Inner); }
            public int[] PathNow() { return Inner.BuildSnap().Path; } public string WaitingNow() { var s = Inner.BuildSnap(); return s.Waiting + s.Chip + s.Flow; }
#endif
            public object L { get { return Inner.L; } } public Ring Cpu { get { return Inner.Cpu; } } public Ring Mem { get { return Inner.Mem; } } public Ring Commit { get { return Inner.Commit; } } public Ring Disk { get { return Inner.Disk; } } public Ring Down { get { return Inner.Down; } } public Ring Up { get { return Inner.Up; } }
            public Timeline Events { get { return Inner.Events; } } public Situation.Result Sit { get { return Inner.Sit; } } public bool OfflineNow { get { return Inner.OfflineNow; } } public bool UnconfirmedNow { get { return Inner.UnconfirmedNow; } } public int Epoch { get { return Inner.Epoch; } }
            public bool NetProxied { set { Inner.NetProxied = value; } } public int SignInSeen { set { Inner.SignInSeen = value; } } public bool ViaTcpNow { set { Inner.ViaTcpNow = value; } } public bool NetViaTcp { set { Inner.NetViaTcp = value; } } public bool NetIcmpEver { set { Inner.NetIcmpEver = value; } } public bool NetChangePending { get { return Inner.NetChangePending; } }
            public void GwSample(double g) { Inner.GwSample(g); } public void NetSample(double n, string t, int r) { Inner.NetSample(n, t, r); } public void OtherSample(double p, double u) { Inner.OtherSample(p, u); } public void NamesSample(bool f, double ms) { Inner.NamesSample(f, ms); } public void NewNetwork() { Inner.NewNetwork(); } public void Resumed() { Inner.Resumed(); } public void PageSaw(bool ok, int e) { Inner.PageSaw(ok, e); }
            public bool StoodStill(DateTime now, int w) { return Inner.StoodStill(now, w); } public bool LooksWrong() { return Inner.LooksWrong(); } public bool OtherAnswers() { return Inner.OtherAnswers(); } public bool RouterSilentNow() { return Inner.RouterSilentNow(); } public int JudgeForTest(out string h) { return Inner.JudgeForTest(out h); }
            public void Address(string gw, bool wifi, bool vpn, string ip) { Inner.IfEvents(gw == "" ? "" : "eth0", wifi ? "Wi-Fi" : "LAN", gw, "9.9.9.9", vpn, "vpn", gw == "" ? "" : ip); } public void Quit() { }
        }
    }
}
