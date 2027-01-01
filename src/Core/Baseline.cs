// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== what's normal for each network ("slower than usual")
    static class Baseline
    {
        sealed class B { public string Key, Label; public double Gw = double.NaN, Net = double.NaN, Loss = double.NaN; public int N, NN, GN; }   /* GN: minutes the router itself was measured */   /* N: minutes the router was measured; NN: the internet (19 Dec: router-only minutes no longer make one internet minute "normal") */   /* NaN: never measured here (a router that never answers stays "unknown", never "0 ms") */
        static volatile List<B> list; static readonly object k = new object(), w = new object(); static long saveSeq, wroteSeq; static DateTime saved = DateTime.UtcNow, warned = DateTime.MinValue;
        public static void Forget() { lock (k) { list = new List<B>(); lock (w) wroteSeq = ++saveSeq; } Store.Delete("baselines.txt"); }
        public static void Rename(string from, string to)
        {
            Ensure();
            lock (k)
            {
                var f = list.FirstOrDefault(x => x.Key == from); if (f == null || from == to) return;
                var t = list.FirstOrDefault(x => x.Key == to);
                if (t == null) f.Key = to;
                else
                {   /* hunt 19 H1-16: both rows learned the same network - merged by how much each saw, never left split */
                    Func<double, int, double, int, double> mix = (a, na, b, nb) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : (a * na + b * nb) / Math.Max(1, na + nb);
                    t.Gw = mix(t.Gw, t.GN, f.Gw, f.GN); t.Net = mix(t.Net, t.NN, f.Net, f.NN); t.NN += f.NN; t.GN += f.GN; t.Loss = mix(t.Loss, t.N, f.Loss, f.N); t.N += f.N; list.Remove(f);
                }
                saved = DateTime.MinValue;
            }
        }
        static readonly List<double> recentGw = new List<double>(), recentNet = new List<double>(); static string recentKey = "";
        // review (perf): read outside lock k, and written outside it too (Normal, asked by the Home page's paint, takes k)
        static void Ensure()
        {
            if (list != null) return;
            var l = Store.Read("baselines.txt").Where(r => r.Length >= 6).Select(r => new B { Key = r[0], Label = r[1], Gw = Store.D(r[2]), Net = Store.D(r[3]), Loss = Store.D(r[4]), N = (int)Store.D(r[5]), NN = r.Length >= 7 ? (int)Store.D(r[6]) : (int)Store.D(r[5]), GN = r.Length >= 8 ? (int)Store.D(r[7]) : (int)Store.D(r[5]) }).ToList();
            lock (k) if (list == null) list = l;
        }
        // the name a network goes by (its Wi-Fi name, or "Ethernet via 192.168.1.1") - "" when not known (20 Dec: profiles, passport)
        internal static string LabelOf(string key) { Ensure(); lock (k) { var b = list.FirstOrDefault(x => x.Key == key); return b != null ? b.Label ?? "" : ""; } }
        public static void Warm() { try { Ensure(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("baselines: " + e.Message); } }
        public static void Minute(NetWatch m, string key, string label, double gw, double net, double loss)
        {
            if (key == "" || key == "offline") return;
            B b; List<string[]> copy = null; long seq = 0; Ensure();
            lock (k)
            {
                b = list.FirstOrDefault(x => x.Key == key);
                if (b == null)
                {
                    b = new B { Key = key, Label = label }; list.Add(b);
                    if (list.Count > 60) list.Remove(list.Where(x => x != b).OrderBy(x => x.N).First());   /* 19 Dec (T6-5): hotel and café networks don't pile up - the least known goes */
                }
                b.Label = label;
                // compare the last 5 minutes with what this network is normally like, before learning from them - minutes of
                // this network only: right after switching, the last network's minutes would make the new one look "slower"
                if (key != recentKey) { recentKey = key; recentGw.Clear(); recentNet.Clear(); }
                Keep(recentGw, gw); Keep(recentNet, net);
                if (b.N >= 120 && recentGw.Count >= 4 && (DateTime.UtcNow - warned).TotalMinutes > 30)
                {
                    double g5 = Avg(recentGw), n5 = Avg(recentNet);
                    if (b.GN >= 120 && !double.IsNaN(g5) && !double.IsNaN(b.Gw) && g5 > Math.Max(b.Gw * 2.5, b.Gw + 15))
                    { warned = DateTime.UtcNow; m.Events.Add(1, "base", "Slower than usual for " + label + ": your router answers in " + g5.ToString("0", CultureInfo.CurrentCulture) + " ms (normally " + b.Gw.ToString("0", CultureInfo.CurrentCulture) + " ms)."); Alerts.Raise("base", "net", 1, "Slower than usual on " + label, "The link to your router is " + (g5 / Math.Max(1, b.Gw)).ToString("0", CultureInfo.CurrentCulture) + "x slower than normal.", "link", "", 60); }
                    else if (b.NN >= 120 && !double.IsNaN(n5) && !double.IsNaN(b.Net) && n5 > Math.Max(b.Net * 2.5, b.Net + 40))
                    { warned = DateTime.UtcNow; m.Events.Add(1, "base", "Slower than usual for " + label + ": the internet answers in " + n5.ToString("0", CultureInfo.CurrentCulture) + " ms (normally " + b.Net.ToString("0", CultureInfo.CurrentCulture) + " ms)."); }
                }
                // learn: a slow average over roughly the last day of use
                double a = 1.0 / Math.Min(b.N + 1, 1440);
                // round 6 H6-L1: a minute that is itself "slower than usual" teaches at a tenth of the pace - hours of trouble no longer
                // become the new normal (and silence the alert); a lasting change (a new provider) is still learned, over days
                bool learnt = b.N >= 120;
                double ag = learnt && !double.IsNaN(b.Gw) && !double.IsNaN(gw) && gw > Math.Max(b.Gw * 2.5, b.Gw + 15) ? a * 0.1 : a;
                double an = learnt && !double.IsNaN(b.Net) && !double.IsNaN(net) && net > Math.Max(b.Net * 2.5, b.Net + 40) ? a * 0.1 : a;
                if (!double.IsNaN(gw)) b.Gw = double.IsNaN(b.Gw) ? gw : b.Gw + (gw - b.Gw) * ag;
                if (!double.IsNaN(net)) b.Net = double.IsNaN(b.Net) ? net : b.Net + (net - b.Net) * an;
                if (!double.IsNaN(loss)) b.Loss = double.IsNaN(b.Loss) ? loss : b.Loss + (loss - b.Loss) * a;
                if (!double.IsNaN(gw) || !double.IsNaN(net)) b.N++;   /* only minutes that measured something teach "normal" */
                if (!double.IsNaN(net)) b.NN++; if (!double.IsNaN(gw)) b.GN++;
                if (Clock.Since(saved).TotalMinutes >= 10) { saved = DateTime.UtcNow; copy = list.Select(x => new[] { x.Key, x.Label, Store.S(x.Gw), Store.S(x.Net), Store.S(x.Loss), x.N.ToString(CultureInfo.InvariantCulture), x.NN.ToString(CultureInfo.InvariantCulture), x.GN.ToString(CultureInfo.InvariantCulture) }).ToList(); seq = ++saveSeq; }
            }
            if (copy != null && Cfg.History) lock (w) { if (seq >= wroteSeq) { Store.Write("baselines.txt", copy); wroteSeq = seq; } }   /* T8-7 */
        }
        static void Keep(List<double> q, double v) { q.Add(v); while (q.Count > 5) q.RemoveAt(0); }
        static double Avg(List<double> q) { var v = q.Where(x => !double.IsNaN(x)).ToList(); return v.Count >= 4 ? v.Average() : double.NaN; }
        // the numbers behind Normal (Ask compares with them): NaN while this network is still being learned (under 120 minutes)
        public static void Usual(string key, out double gw, out double net)
        {
            gw = net = double.NaN; Ensure();
            lock (k) { var b = list.FirstOrDefault(x => x.Key == key); if (b == null || b.N < 120) return; gw = b.GN >= 120 ? b.Gw : double.NaN; net = b.NN >= 120 ? b.Net : double.NaN; }
        }
        // "normally 4 ms to your router, 21 ms to the internet" for the current network, or "" while still learning
        internal static string Say(bool shown, string en, params object[] a) { return shown ? L.F(en, a) : string.Format(en, a); }   /* shown = on a page, in your language; checks and reports stay English */
        public static string Normal(string key, bool shown = false)
        {
            Ensure();
            lock (k)
            {
                var b = list.FirstOrDefault(x => x.Key == key);
                if (b == null || b.N < 120) return b == null ? "" : Say(shown, L.N("Still learning what's normal here ({0} of 120 minutes)."), b.N);
                double bn = b.NN >= 120 ? b.Net : double.NaN, bg = b.GN >= 120 ? b.Gw : double.NaN;
                if (double.IsNaN(bg) && double.IsNaN(bn)) return "";
                string gw = bg.ToString("0", CultureInfo.CurrentCulture), inet = bn.ToString("0", CultureInfo.CurrentCulture);
                return double.IsNaN(bn) ? Say(shown, L.N("Normally {0} ms to your router on {1}."), gw, b.Label) : double.IsNaN(bg) ? Say(shown, L.N("Normally {0} ms to the internet on {1}."), inet, b.Label) : Say(shown, L.N("Normally {0} ms to your router and {1} ms to the internet on {2}."), gw, inet, b.Label);
            }
        }
    }

    // ================================================================== latency under load (bufferbloat), measured passively
    static class Bloat
    {
        static readonly List<double> idle = new List<double>(), busy = new List<double>(); static readonly object k = new object();
        static string net = "";   /* hunt 19 H1-17: samples belong to one network - a new one starts over */
        public static void Sample(double gwMs, double downMbps, double upMbps, string netKey = "")
        {
            lock (k) if ((netKey ?? "") != net) { net = netKey ?? ""; idle.Clear(); busy.Clear(); }
            bool loaded = (!double.IsNaN(upMbps) && upMbps > 2) || (!double.IsNaN(downMbps) && downMbps > 20);
            bool quiet = (double.IsNaN(upMbps) || upMbps < 0.3) && (double.IsNaN(downMbps) || downMbps < 1);
            lock (k)
            {
                if (loaded) { busy.Add(gwMs); if (busy.Count > 120) busy.RemoveAt(0); }
                else if (quiet) { idle.Add(gwMs); if (idle.Count > 120) idle.RemoveAt(0); }
            }
        }
        static double Median(IEnumerable<double> v) { return Ring.Middle(v.ToArray()); }
        // extra delay your own traffic adds at the router; NaN until there are enough busy and quiet samples
        public static double Extra(out int busyN)
        {
            lock (k) { busyN = busy.Count; return busy.Count >= 8 && idle.Count >= 8 ? Median(busy) - Median(idle) : double.NaN; }
        }
        public static string Story(bool shown = false)
        {
            int nb; double x = Extra(out nb);
            if (double.IsNaN(x)) return Baseline.Say(shown, L.N("Not measured yet - it needs a few minutes of both busy and quiet traffic ({0} busy samples so far)."), nb);
            if (x < 20) return Baseline.Say(shown, L.N("Your own downloads and uploads add only {0} ms on the way to your router. A queue further on, in the modem or the line, can't be seen here."), x.ToString("0", CultureInfo.CurrentCulture));
            if (x < 80) return Baseline.Say(shown, L.N("Your own traffic adds {0} ms at the router - noticeable in games and calls during big uploads."), x.ToString("0", CultureInfo.CurrentCulture));
            return Baseline.Say(shown, L.N("Your router adds {0} ms when your PC is busy uploading or downloading, so calls can stutter during big ones. A router with \"SQM\" or \"smart queue\" usually helps."), x.ToString("0", CultureInfo.CurrentCulture));
        }
    }
}
