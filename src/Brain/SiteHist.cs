// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb agreed: pinned sites, off by default): a history of the destinations you pinned (Check a destination, up to 5).
    // Every 10 minutes each one: how long its name took to look up, the connection to its port, the TLS handshake and the
    // certificate (days left, and when it changed). Nothing is sent after the handshake - no page is asked for, no browsing is
    // read. Off by default (Settings > History & data). sites-yyyy-MM.csv in the ledger folder, kept as long as programs are.
    static class SiteHist
    {
        public const string Header = "time,site,ok,lookup_ms,connect_ms,tls_ms,cert_days_left,cert_id,problem,network";
        static DateTime next = DateTime.MinValue; static volatile bool busy; static readonly object k = new object();
        public static void Tick(Monitor m = null)
        {
            if (!Cfg.SiteHist || !Cfg.History || Report.Active || busy || Clock.Mono < next) return;
            List<string> pins; lock (Cfg.Pins) pins = Cfg.Pins.Take(5).ToList(); if (pins.Count == 0) return;
            next = Clock.Mono.AddMinutes(10); busy = true; string net = Brain.NetLabel ?? "";
            if (Brain.NetKey == "offline") { busy = false; return; }
            // 1 Jan 2027: while this PC's own internet is quiet nothing is asked or written - every site "didn't answer" in an outage at home
            Func<bool> away = () => m != null && (m.OfflineNow || m.NetQuiet || m.NetEverReplied && double.IsNaN(m.NetPing.Last)); if (away()) { busy = false; return; }
            Task.Factory.StartNew(() =>
            {
                try { foreach (var p in pins) { string line = Check(p, net, away); if (line != null) Write(line); } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("site history: " + e.Message); }
                finally { busy = false; }
            });
        }
        static string Check(string pin, string net, Func<bool> away)
        {
            string h; int port; bool tls; string err;
            if (!DestCheck.Parse(pin, out h, out port, out tls, out err)) return null;
            if (port <= 0) port = 443; tls = tls && (port == 443 || pin.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase));   /* host:22 is no TLS site */
            var sw = Stopwatch.StartNew(); IPAddress ip; double look = double.NaN, conn = double.NaN, hand = double.NaN, days = double.NaN; string cid = "", problem = ""; bool papers = false; int certLv = 3;
            if (!IPAddress.TryParse(h, out ip)) { var a = Resolve.Addresses(h, 4000); look = sw.Elapsed.TotalMilliseconds; ip = a.FirstOrDefault(); if (ip == null) problem = "name not found"; }
            if (ip != null)
                try
                {
                    using (var c = new TcpClient(ip.AddressFamily))
                    {
                        sw.Restart(); var t = c.ConnectAsync(ip, port);
                        if (!t.Wait(5000) || !c.Connected) problem = "no answer on port " + port;
                        else
                        {
                            conn = sw.Elapsed.TotalMilliseconds;
                            if (tls)
                            {
                                X509Certificate2 cert = null; SslPolicyErrors errs = SslPolicyErrors.None; string why = "";
                                using (var ssl = new SslStream(c.GetStream(), false, (o, ce, ch, e) => { if (ce != null) cert = new X509Certificate2(ce); errs = e; why = TlsWhy.Of(ce, ch, e, h).Say; return true; }))   /* only looked at - nothing is sent over it */
                                {
                                    sw.Restart(); var a = ssl.AuthenticateAsClientAsync(h);
                                    if (!a.Wait(6000)) problem = "TLS handshake didn't finish";
                                    else { hand = sw.Elapsed.TotalMilliseconds; if (cert != null) { days = Math.Floor((cert.NotAfter - DateTime.Now).TotalDays); certLv = Limits.CertLv(cert.NotBefore, cert.NotAfter, DateTime.Now); cid = cert.Thumbprint.Substring(0, Math.Min(12, cert.Thumbprint.Length)); } if (errs != SslPolicyErrors.None) { papers = true; problem = why != "" ? why : "certificate: " + errs; } }
                                }
                                if (cert != null) cert.Dispose();
                            }
                        }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; problem = (e.InnerException ?? e).Message; }
            Func<double, string> F = v => double.IsNaN(v) ? "" : v.ToString("0", CultureInfo.InvariantCulture);
            bool ok = problem == ""; if (!ok && !papers && away()) return null;   /* this PC lost its internet meanwhile: not the site's fault */
            Notice(port == 443 ? h : h + ":" + port, ok ? "1" : papers ? "2" : "0", problem, days, certLv, cid);
            return string.Join(",", new[] { DateTime.Now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), h, ok ? "1" : "0", F(look), F(conn), F(hand), F(days), cid, problem, net }.Select(x => (x ?? "").Replace(',', ' ').Replace('\r', ' ').Replace('\n', ' ')));
        }
        // the record: a site failing after it worked (minor), its certificate changed (a change), near its end (minor, once a week)
        static void Notice(string site, string state, string problem, double days, int certLv, string cid)
        {
            lock (k)
            {
                var st = Store.Read("sites-last.txt", 50); var row = st.FirstOrDefault(r => r.Length >= 4 && r[0] == site);
                string oldCid = row != null ? row[2] : "", warned = row != null ? row[3] : "", wk = DateTime.Today.AddDays(-(int)DateTime.Today.DayOfWeek).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                foreach (var s in Words(site, row == null ? "1" : row[1], state, problem, days, certLv, oldCid, cid, warned == wk))
                {
                    if (s[2] == "ends") warned = wk; try { Notes.Log(s[0], s[1] == "1" ? 1 : 0, s[3], "", "changes"); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                }
                st.RemoveAll(r => r.Length >= 1 && r[0] == site); st.Add(new[] { site, state, cid != "" ? cid : oldCid, warned }); Store.Write("sites-last.txt", st);
            }
        }
        // what to write: { kind, level, which, text }. was and now: 1 answers, 0 doesn't, 2 answers but its certificate isn't right
        internal static List<string[]> Words(string site, string was, string now, string problem, double days, int certLv, string oldCid, string cid, bool warned)
        {
            var r = new List<string[]>(); Func<double, string> N = d => d.ToString("0", CultureInfo.InvariantCulture) + (d == 1 ? " day" : " days");
            if (now == "0" && was != "0") r.Add(new[] { "site", "1", "down", site + " didn't answer: " + problem });
            if (now != "0" && was == "0") r.Add(new[] { "site", "0", "up", site + " answers again" });
            if (now == "2" && was != "2") r.Add(new[] { "site", "1", "papers", site + " answers, but there is a problem with its certificate: " + problem });
            if (now == "1" && was == "2") r.Add(new[] { "site", "0", "papers", site + "'s certificate is fine again" });
            if (cid != "" && oldCid != "" && cid != oldCid) r.Add(new[] { "change", "0", "new", site + " has a new certificate (" + (double.IsNaN(days) ? "days left not known" : days < 0 ? "already ended" : N(days) + " left") + ")" });
            if (!double.IsNaN(days) && (certLv == 1 || certLv == 2) && !warned) r.Add(new[] { "site", "1", "ends", site + "'s certificate " + (days < 0 ? "ended " + N(-days) + " ago" : days < 1 ? "ends today" : "ends in " + N(days)) });
            return r;
        }
        static string FileOf(DateTime t) { return Path.Combine(Ledger.Dir, "sites-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        static void Write(string line) { try { Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(FileOf(DateTime.Now), line + "\r\n"); } catch (IOException e) { Program.Log("site history: " + e.Message); } }
        public static List<string[]> Read(DateTime from, string site)
        {
            var r = new List<string[]>();
            try
            {
                if (Directory.Exists(Ledger.Dir))
                    foreach (var f in Directory.GetFiles(Ledger.Dir, "sites-????-??.csv").OrderBy(x => x, StringComparer.Ordinal))
                        foreach (var s in File.ReadLines(f))
                        {
                            var c = s.Split(','); if (c.Length < 10) continue; DateTime t;
                            if (!DateTime.TryParseExact(c[0], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < from) continue;
                            if (site != "" && c[1].IndexOf(site, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            r.Add(c); if (r.Count >= 30000) return r;
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("site history read: " + e.Message); }
            return r;
        }
    }
}
