// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== Wi-Fi advisor, Wi-Fi health with location off, look-alike networks
    // Runs only while Your Wi-Fi is open, on what LinkInfo already collected plus the pings the Monitor already sends.
    static class WifiAdvisor
    {
        public sealed class Extra
        {
            public List<string[]> Advice = new List<string[]>();     /* { level, text } */
            public List<string[]> Health = new List<string[]>();     /* rows for the "Wi-Fi health" card (location off or on) */
            public int Score = -1; public string ScoreText = "";
            public List<string[]> Twins = new List<string[]>();      /* { ssid, bssid, why } */
        }
        static readonly string[] LocationOff = { "3", "Windows hides the Wi-Fi name, signal and nearby networks because location is off for desktop apps (on a work PC, IT usually sets this). AdeeboMeter judges your Wi-Fi from what Windows still shows: the link to your router, link speed, adapter errors and Windows' drop log." };
        static readonly int[] Ch24 = { 1, 6, 11 };
        static long lastErr = -1; static DateTime lastErrAt;
        static string power = ""; static DateTime powerAt = DateTime.MinValue;

        // % of pings the router didn't answer; NaN when that says nothing: it ignores them while the internet through it works
        internal static double RouterLoss(double[] gw, double[] net)
        {
            if (gw.Length == 0) return double.NaN; int lost = gw.Count(double.IsNaN); if (lost == gw.Length && net.Skip(Math.Max(0, net.Length - 6)).Any(v => !double.IsNaN(v))) return double.NaN;
            return lost > 0 && LinkInfo.RouterLossLv(lost, gw.Length, net.Count(double.IsNaN), net.Length) == 3 ? double.NaN : 100.0 * lost / gw.Length;
        }
        public static Extra Fill(LinkSnap s, Monitor m)
        {
            var x = new Extra();
            if (!s.Wifi) return x;
            string ssid = s.Radio.Where(r => r[0] == "Network (SSID)").Select(r => r[1]).FirstOrDefault() ?? "-";
            int sig = -1; lock (m.L) sig = m.WifiSignal;
            NetworkInterface nic; lock (m.L) nic = m.Primary;

            // ---- health from what Windows never hides: the link to the router, link speed, adapter errors, drops
            double[] gw; lock (m.L) gw = m.GwPing.Values(30);
            var ok = gw.Where(v => !double.IsNaN(v)).ToList();
            double avg = ok.Count > 0 ? ok.Average() : double.NaN, jit = ok.Count > 2 ? ok.Zip(ok.Skip(1), (a, b) => Math.Abs(a - b)).Average() : double.NaN;
            double[] net; lock (m.L) net = m.NetPing.Values(30); int drops = s.Drops.Count(d => !EvLog.ByUser(d[1]));   /* switching Wi-Fi off yourself is no drop */
            double loss = RouterLoss(gw, net);
            long speed = 0; long errs = 0;
            try { if (nic != null) { speed = nic.Speed; var st = nic.GetIPStatistics(); errs = st.IncomingPacketsWithErrors + st.IncomingPacketsDiscarded + st.OutgoingPacketsWithErrors; } } catch { }
            double errPerMin = double.NaN;
            if (lastErr >= 0 && (DateTime.UtcNow - lastErrAt).TotalSeconds > 5) errPerMin = errs < lastErr ? double.NaN /* the adapter was reset: its counters started again */ : (errs - lastErr) / (DateTime.UtcNow - lastErrAt).TotalMinutes;
            if (lastErr < 0 || (DateTime.UtcNow - lastErrAt).TotalSeconds > 5) { lastErr = errs; lastErrAt = DateTime.UtcNow; }
            int score = 100;
            /* 19 Dec (T86-1/T87-1/T89-1/T89-2): far past a threshold costs more - a router answering in 500 ms, losing 90%, wobbling by
               half a second or dropping 50 times a day is "Struggling", never the same score as one just over the line */
            if (!double.IsNaN(avg)) { if (avg > 150) score -= 60; else if (avg > 50) score -= 40; else if (avg > 20) score -= 20; }
            if (!double.IsNaN(jit)) { if (jit > 100) score -= 50; else if (jit > 30) score -= 30; else if (jit > 10) score -= 15; }
            if (!double.IsNaN(loss) && loss > 1) score -= loss > 20 ? 60 : loss > 5 ? 30 : 15;
            if (speed > 0 && speed < 50000000) score -= speed < 6000000 ? 50 : speed < 20000000 ? 30 : 15;   /* T89-3: a crawl costs more than "a bit slow" */
            if (!double.IsNaN(errPerMin) && errPerMin > 10) score -= errPerMin > 1000 ? 50 : errPerMin > 100 ? 30 : 10;
            if (drops >= 10) score -= 50; else if (drops >= 3) score -= 25; else if (drops > 0) score -= 5;
            if (sig >= 0 && sig < 40) score -= sig < 15 ? 50 : sig < 25 ? 30 : 15;
            x.Score = Math.Max(0, score);
            // hunt 19 T12-1: nothing to subtract from because nothing was measured is not 100 - no score until the router answers
            if (double.IsNaN(avg) && double.IsNaN(jit) && double.IsNaN(loss)) { x.Score = -1; x.ScoreText = "Not measured yet - the router hasn't answered a ping."; }
            else x.ScoreText = x.Score >= 80 ? "Healthy - calls and video will be fine." : x.Score >= 55 ? "Usable, with rough patches - fine for browsing, calls may stutter." : "Struggling - expect stutters and drops.";
            x.Health.Add(new[] { "Router answers in", double.IsNaN(avg) ? "-" : avg.ToString("0", CultureInfo.CurrentCulture) + " ms", double.IsNaN(avg) ? "3" : avg > 50 ? "2" : avg > 20 ? "1" : "0" });
            x.Health.Add(new[] { "Jitter (how much it wobbles)", double.IsNaN(jit) ? "-" : jit.ToString("0", CultureInfo.CurrentCulture) + " ms", double.IsNaN(jit) ? "3" : jit > 30 ? "2" : jit > 10 ? "1" : "0" });
            x.Health.Add(new[] { "Lost pings to the router", double.IsNaN(loss) ? "-" : loss.ToString("0.#", CultureInfo.CurrentCulture) + " %", double.IsNaN(loss) ? "3" : loss > 5 ? "2" : loss > 1 ? "1" : "0" });
            x.Health.Add(new[] { "Link speed (falls as signal weakens)", speed > 0 ? (speed / 1e6).ToString("0", CultureInfo.CurrentCulture) + " Mb/s" : "-", speed <= 0 ? "3" : speed < 50000000 ? "1" : "0" });
            x.Health.Add(new[] { "Adapter errors", double.IsNaN(errPerMin) ? "measuring..." : errPerMin.ToString("0", CultureInfo.CurrentCulture) + " a minute", double.IsNaN(errPerMin) ? "3" : errPerMin > 10 ? "1" : "0" });
            x.Health.Add(new[] { "Drops in the last 24 hours", s.DropsErr != "" && s.Drops.Count == 0 ? "-" /* 21 Dec: Windows' log wasn't read - not known, never "0" in green */ : drops >= EvLog.DropsCap ? EvLog.DropsCap.ToString(CultureInfo.CurrentCulture) + "+" : drops.ToString(CultureInfo.CurrentCulture), drops >= 3 ? "2" : drops > 0 ? "1" : s.DropsErr != "" ? "3" : "0" });

            // ---- Windows' Wi-Fi power saving (a classic cause of laptop drops) - powercfg is read-only and needs no admin
            if ((DateTime.UtcNow - powerAt).TotalMinutes > 10)
            {
                powerAt = DateTime.UtcNow;
                try { power = Job.Run(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "powercfg.exe"), "/q SCHEME_CURRENT 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a", 4000); } catch { power = ""; }
            }
            var hex = Regex.Matches(power, @"0x0000000([0-3])\s*$", RegexOptions.Multiline).Cast<Match>().Select(mt => mt.Groups[1].Value).ToList();
            if (hex.Count >= 2)
            {
                var pls = SystemInformation.PowerStatus.PowerLineStatus; bool battery = pls == PowerLineStatus.Offline;
                /* 19 Dec (T47-5): power source unknown - only a setting that's high on both is advised */
                string v = pls == PowerLineStatus.Unknown ? (string.CompareOrdinal(hex[hex.Count - 1], hex[hex.Count - 2]) < 0 ? hex[hex.Count - 1] : hex[hex.Count - 2]) : battery ? hex[hex.Count - 1] : hex[hex.Count - 2];
                if (v == "3" || v == "2") x.Advice.Add(new[] { "1", L.T(v == "3" ? (battery ? "Windows' Wi-Fi power saving is set to maximum on battery." : "Windows' Wi-Fi power saving is set to maximum when plugged in.") : (battery ? "Windows' Wi-Fi power saving is set to medium on battery." : "Windows' Wi-Fi power saving is set to medium when plugged in.")) + " " + L.T("It often causes drops and lag on laptops. Fix: Control Panel → Power Options → Change plan settings → Advanced → Wireless Adapter Settings → Power Saving Mode → Maximum Performance.") }   /* 19 Dec (T26-4): in your language */);
            }

            if (s.LocationBlocked)
            {
                x.Advice.Insert(0, LocationOff);
                return x;
            }

            // ---- channel advice from the neighbour scan
            var aps = s.Aps; string band = s.MyBand ?? ""; int my = s.MyChannel;
            if (my > 0 && aps.Count > 0)
            {
                if (band.StartsWith("2.4", StringComparison.Ordinal))
                {
                    Func<int, double> load = c => aps.Where(a => a.Band == band && a.Channel > 0 && !SameNet(s.MyBssid, ssid, a.Bssid, a.Ssid) && !string.Equals(a.Bssid, s.MyBssid, StringComparison.OrdinalIgnoreCase) && LinkInfo.Overlaps(a.Channel, a.Width, c, 20, band)).Sum(a => Math.Max(5, a.Signal));
                    var best = Ch24.OrderBy(load).First();
                    if (best != my && load(best) < load(my) * 0.5) x.Advice.Add(new[] { "1", string.Format(L.T("Your router is on 2.4 GHz channel {0}, which you share with busy neighbours. Channel {1} is much quieter - change it in your router's Wi-Fi settings (only 1, 6 or 11 avoid overlap)."), my, best) });
                }
                else if (band.StartsWith("5", StringComparison.Ordinal))
                {
                    // the same candidates as Least crowded channel: 36-48 everywhere, upper and radar channels only when they're in use around here
                    var lc = WlanApi.LeastCrowded(aps, band, my, s.MyBssid);
                    Func<int, double> load = c => aps.Where(a => a.Band == band && !SameNet(s.MyBssid, ssid, a.Bssid, a.Ssid) && LinkInfo.Overlaps(a.Channel, a.Width, c, 20, band) && !string.Equals(a.Bssid, s.MyBssid, StringComparison.OrdinalIgnoreCase)).Sum(a => Math.Max(5, a.Signal));   /* bug-hunt M-18: neighbours on overlapping channels count too, as on 2.4 GHz */
                    var best = lc != null ? lc[0] : 36;
                    if (best != my && load(my) > 60 && load(best) < load(my) * 0.4) x.Advice.Add(new[] { "1", string.Format(L.T(load(best) == 0 ? "Neighbours crowd 5 GHz channel {0}. Channel {1} is empty here - set it in your router." : "Neighbours crowd 5 GHz channel {0}. Channel {1} is much quieter here - set it in your router."), my, best) });
                }
                // the same network on a better band
                if (band.StartsWith("2.4", StringComparison.Ordinal))
                {
                    var five = aps.Where(a => SameNet(s.MyBssid, ssid, a.Bssid, a.Ssid) && a.Band != "" && !a.Band.StartsWith("2.4", StringComparison.Ordinal) && a.Signal >= 40).OrderByDescending(a => a.Signal).FirstOrDefault();
                    if (five != null) x.Advice.Add(new[] { "1", string.Format(L.T("You're on 2.4 GHz, but \"{0}\" is also on {1} here at {2}% - faster and less crowded. Forget and rejoin the network, or give the 5 GHz band its own name in the router."), ssid, five.Band, five.Signal) });
                }
                // sticky client: clinging to a far access point while a much stronger one of the same network is near
                if (sig >= 0 && sig < 45)
                {
                    var near = aps.Where(a => SameNet(s.MyBssid, ssid, a.Bssid, a.Ssid) && !string.Equals(a.Bssid, s.MyBssid, StringComparison.OrdinalIgnoreCase) && a.Signal >= sig + 25).OrderByDescending(a => a.Signal).FirstOrDefault();
                    if (near != null) x.Advice.Add(new[] { "1", string.Format(L.T("Your PC clings to a far access point ({0}%) while another one of \"{1}\" is at {2}% nearby. Turning Wi-Fi off and on makes it pick the closer one; in the adapter's Advanced settings, a higher \"Roaming aggressiveness\" makes it switch by itself."), sig, ssid, near.Signal) });
                }
                // look-alike networks: same name, different maker and not a randomised address - an "evil twin" sign (or a neighbour's
                // same-named router). Not when your own access point uses a randomised (locally administered) address, not when both
                // makers are known and the same, and not on a big managed network (3+ of your maker's APs: batches differ there)
                string myOui = Oui(s.MyBssid);
                int mine = aps.Count(a => a.Ssid == ssid && Oui(a.Bssid) == myOui);
                if (myOui != "" && ssid != "-" && !Arp.Randomised(s.MyBssid))   /* bug-hunt ML-151: big networks too - a different maker's access point with your name is still worth a look */
                    foreach (var a in aps.Where(a => a.Ssid == ssid && Oui(a.Bssid) != "" && Oui(a.Bssid) != myOui && !Arp.Randomised(a.Bssid)))
                    {
                        string v1 = Toolkit.Vendor(s.MyBssid), v2 = Toolkit.Vendor(a.Bssid); if (v1 != "" && v1 == v2) continue; if ((v1 == "" || v2 == "") && mine >= 3) continue;   /* a big network with makers we can't name: not enough to say */
                        x.Twins.Add(new[] { a.Ssid, a.Bssid, string.Format(L.T("Same name as your network, but different hardware ({0}). Usually another access point bought separately or a neighbour's router with the same name - but it could be a fake one. If it shows a sign-in page you didn't expect, don't sign in."), a.Signal + "%" + (v2 != "" ? ", " + v2.Trim('(', ')') : "")) });
                    }
            }
            if (x.Advice.Count == 0 && (s.Aps.Count == 0 || s.MyChannel <= 0)) x.Advice.Add(new[] { "3", "Not enough seen to suggest anything - Windows didn't share the Wi-Fi scan or your channel." });   /* hunt 19 T12-1 */
            if (x.Advice.Count == 0) x.Advice.Add(new[] { "0", Voice.P("Nothing to tweak - your Wi-Fi is set up well.", "No changes suggested.") });
            return x;
        }
        // carry-over (100-bug #19/#20): another access point is "yours" only when it carries your name AND your maker's prefix
        // (or your own address is randomised, so the prefix says nothing) - a neighbour or an evil twin with your name is not
        internal static bool SameNet(string myBssid, string mySsid, string bssid, string ssid)
        {
            if (string.IsNullOrEmpty(mySsid) || ssid != mySsid) return false;
            string mo = Oui((myBssid ?? "").Replace('-', ':')), o = Oui((bssid ?? "").Replace('-', ':'));
            return mo == "" || Arp.Randomised(myBssid) || mo == o;
        }
        static string Oui(string bssid) { return string.IsNullOrEmpty(bssid) || bssid.Length < 8 ? "" : bssid.Substring(0, 8).ToLowerInvariant(); }
    }
}
