// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // ================================================================== item 3 (Adeeb, 15 Nov): watch the board, the uptime report, the certificate
    // calendar, and the OBS link. The board's log (data\board-log.txt) holds one line per check: when, host:port, ms or "down".
    // Watching re-runs the board's list every N minutes while AdeeboMeter runs (data\board-watch.txt); nothing runs when it's closed.
    static partial class Sectors
    {
        static readonly object wk = new object(); static DateTime lastWatch = DateTime.MinValue; static volatile bool watching;
        static string WatchFile { get { return Path.Combine(Program.DataDir, "board-watch.txt"); } }
        static string LogFile { get { return Path.Combine(Program.DataDir, "board-log.txt"); } }
        public static void Watch(out int minutes, out string list)
        {
            minutes = 0; list = "";
            try { if (!File.Exists(WatchFile)) return; var l = File.ReadAllLines(WatchFile); if (l.Length > 0) int.TryParse(l[0], NumberStyles.None, CultureInfo.InvariantCulture, out minutes); if (l.Length > 1) list = l[1]; }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // a file written whole: next to it first, then swapped in - a crash or a full disk never leaves half a file
        internal static void WriteWhole(string path, string text)
        {
            FullView.WriteSafe(path, text, false);
        }
        // R2-08: says whether it took - "stopped" is only shown when the watch file is really gone
        static bool SetWatch(int minutes, string list)
        {
            try { if (minutes <= 0) { if (File.Exists(WatchFile)) { File.SetAttributes(WatchFile, FileAttributes.Normal); File.Delete(WatchFile); } return !File.Exists(WatchFile); } WriteWhole(WatchFile, minutes.ToString(CultureInfo.InvariantCulture) + "\n" + (list ?? "").Replace("\n", " ") + "\n"); return true; }
            catch (IOException e) { Program.Log("watch: " + e.Message); return false; } catch (UnauthorizedAccessException e) { Program.Log("watch: " + e.Message); return false; }
        }
        // ---------- 1.1.6 Home's watch warnings: read from what the board and the calendar already wrote - Home never checks
        static readonly Dictionary<string, Tuple<DateTime, DateTime>> seenCerts = new Dictionary<string, Tuple<DateTime, DateTime>>(StringComparer.OrdinalIgnoreCase);   /* ends, starts (MinValue: not kept then) */
        static string CertFile { get { return Path.Combine(Program.DataDir, "cert-dates.txt"); } }
        // the calendar's last answer per site (host [tab] expiry, UTC), kept so Home can count the days without a handshake
        static void SaveCerts() { SaveCerts(null); }
        // keepOnly: the whole watch list (a run of the default list) - a site taken off it stops being counted (19 Dec, T51-3)
        static void SaveCerts(ICollection<string> keepOnly)
        {
            lock (wk)
            {
                try
                {
                    foreach (var line in File.Exists(CertFile) ? File.ReadAllLines(CertFile).Take(500) : new string[0]) { string h; DateTime d, f; if (CertLine(line, out h, out d, out f) && !seenCerts.ContainsKey(h)) seenCerts[h] = Tuple.Create(d, f); }
                    if (keepOnly != null) foreach (var gone in seenCerts.Keys.Where(h => !keepOnly.Contains(h)).ToList()) seenCerts.Remove(gone);
                    SafeFile.WriteText(CertFile, string.Join("\n", seenCerts.Take(500).Select(kv => kv.Key + "\t" + kv.Value.Item1.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) + (kv.Value.Item2 == DateTime.MinValue ? "" : "\t" + kv.Value.Item2.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)))));
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        // one line of the kept list: host [tab] ends [tab] starts (starts since 1 Jan 2027)
        internal static bool CertLine(string line, out string host, out DateTime ends, out DateTime starts)
        {
            var p = (line ?? "").TrimEnd('\r').Split('\t'); host = p[0]; ends = starts = DateTime.MinValue; if (p.Length < 2 || p.Length > 3 || !DateTime.TryParse(p[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out ends)) return false;
            if (p.Length == 3 && !DateTime.TryParse(p[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out starts)) starts = DateTime.MinValue; return true;
        }
        // near its end for what it is: a 6-day certificate with 5 days left isn't worth a reminder (Limits.CertLv). Start not known = the days alone
        internal static bool EndsSoon(DateTime ends, DateTime starts, DateTime now, int days) { return (ends - now).TotalDays <= days && (starts == DateTime.MinValue || Limits.CertLv(starts, ends, now) > 0); }
        // sites whose certificate expires within `days` (or already has): host, expiry, when the calendar last looked
        public static List<Tuple<string, DateTime>> CertsDue(int days, out DateTime checkedAt)
        {
            var o = new List<Tuple<string, DateTime>>(); checkedAt = DateTime.MinValue; bool fileRead = false;
            try
            {
                if (!File.Exists(CertFile)) { bool r0; o.AddRange(PcCerts(days, out r0)); return o.OrderBy(z => z.Item2).ToList(); } checkedAt = File.GetLastWriteTime(CertFile);
                // Home paints this every second: the file is read again only when it changed (PC-pass review, 21 Nov)
                lock (certCacheLock) if (certCache != null && certCacheAt == checkedAt && certCacheDays == days && certCacheDay == DateTime.Today) return new List<Tuple<string, DateTime>>(certCache);
                foreach (var line in File.ReadAllLines(CertFile).Take(500)) { string h; DateTime d, f; if (CertLine(line, out h, out d, out f) && EndsSoon(d.ToLocalTime(), f == DateTime.MinValue ? f : f.ToLocalTime(), DateTime.Now, days)) o.Add(Tuple.Create(h, d.ToLocalTime())); }
                fileRead = true;
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            bool ready; o.AddRange(PcCerts(days, out ready)); o = o.OrderBy(z => z.Item2).ToList();
            /* 19 Dec (T63-1): a calendar that couldn't be read this time isn't kept as "nothing due" - the next paint reads it again */
            if (ready && fileRead) lock (certCacheLock) { certCache = new List<Tuple<string, DateTime>>(o); certCacheAt = checkedAt; certCacheDays = days; certCacheDay = DateTime.Today; }   /* not kept while this PC's own are still being read */
            return o;
        }
        // 1.1.8 plan S4: this PC's own certificates (yours, with their private key - a VPN or Wi-Fi sign-in, a code-signing
        // certificate) that end within `days`; expired ones aren't nagged about. Read once a day.
        static List<Tuple<string, DateTime, DateTime>> pcCerts; static DateTime pcCertsDay; static DateTime pcCertsRetry = DateTime.MinValue;   /* T63-1: a failed read is tried again 10 min later, not tomorrow */
        // 2 Dec (the freeze at the first Home paint, a busy PC): the certificate store is never opened on the window's thread - a
        // paint gets what was read (nothing yet: ready = false) and the read happens on a worker; the window warms it when it opens
        static volatile bool pcCertsBusy;
        static List<Tuple<string, DateTime>> PcCerts(int days, out bool ready)
        {
            bool stale; lock (certCacheLock) stale = pcCerts == null || pcCertsDay != DateTime.Today || (pcCertsRetry != DateTime.MinValue && DateTime.Now >= pcCertsRetry);
            ready = !stale;
            if (stale && System.Windows.Forms.Application.MessageLoop)
            {
                if (!pcCertsBusy) { pcCertsBusy = true; System.Threading.Tasks.Task.Factory.StartNew(() => { try { bool r1; PcCerts(days, out r1); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc certs: " + e.Message); } finally { pcCertsBusy = false; } }); }
                lock (certCacheLock) return pcCerts == null ? new List<Tuple<string, DateTime>>() : pcCerts.Where(t => t.Item2 > DateTime.Now && EndsSoon(t.Item2, t.Item3, DateTime.Now, days)).Select(t => Tuple.Create(t.Item1, t.Item2)).ToList();   /* one that ended since yesterday's read isn't listed as ending */
            }
            ready = true;
            bool need; lock (certCacheLock) need = pcCerts == null || pcCertsDay != DateTime.Today || (pcCertsRetry != DateTime.MinValue && DateTime.Now >= pcCertsRetry);
            if (need)   /* 19 Dec (H4-16): the store is read outside the lock - a paint never waits for it */
                {
                    var l = new List<Tuple<string, DateTime, DateTime>>(); bool failed = false;
                    try
                    {
                        using (var st = new System.Security.Cryptography.X509Certificates.X509Store(System.Security.Cryptography.X509Certificates.StoreName.My, System.Security.Cryptography.X509Certificates.StoreLocation.CurrentUser))
                        {
                            st.Open(System.Security.Cryptography.X509Certificates.OpenFlags.ReadOnly | System.Security.Cryptography.X509Certificates.OpenFlags.OpenExistingOnly);
                            // a renewed certificate leaves the old one in the store until it ends: only the newest per subject counts, so a
                            // certificate that was already renewed isn't nagged about
                            var newest = new Dictionary<string, Tuple<string, DateTime, DateTime>>(StringComparer.OrdinalIgnoreCase);
                            foreach (var c in st.Certificates.Cast<System.Security.Cryptography.X509Certificates.X509Certificate2>().Take(200))
                                try { Tuple<string, DateTime, DateTime> was; if (c.HasPrivateKey && (!newest.TryGetValue(c.Subject, out was) || c.NotAfter > was.Item2)) newest[c.Subject] = Tuple.Create("This PC: " + Draw.Trunc(c.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false), 60), c.NotAfter, c.NotBefore); }
                                finally { c.Reset(); }
                            l.AddRange(newest.Values.Where(t => t.Item2 > DateTime.Now));
                        }
                    }
                    catch (System.Security.Cryptography.CryptographicException e) { Program.Log("pc certs: " + e.Message); failed = true; }
                    catch (System.Security.SecurityException e) { Program.Log("pc certs: " + e.Message); failed = true; }
                    lock (certCacheLock) { pcCerts = l; pcCertsDay = DateTime.Today; pcCertsRetry = failed ? DateTime.Now.AddMinutes(10) : DateTime.MinValue; }
                    if (failed) ready = false;
                }
            lock (certCacheLock) return pcCerts.Where(t => t.Item2 > DateTime.Now && EndsSoon(t.Item2, t.Item3, DateTime.Now, days)).Select(t => Tuple.Create(t.Item1, t.Item2)).ToList();
        }
        static readonly object certCacheLock = new object(); static List<Tuple<string, DateTime>> certCache; static DateTime certCacheAt, certCacheDay; static int certCacheDays;
        // hosts the board found down at least `run` checks in a row, the newest check last: target, down since, how many
        static string downKey = ""; static List<Tuple<string, DateTime, int>> downCache = new List<Tuple<string, DateTime, int>>();
        public static List<Tuple<string, DateTime, int>> DownNow(int run)
        {
            try
            {
                var fi = new FileInfo(LogFile); if (!fi.Exists) return new List<Tuple<string, DateTime, int>>();
                string key = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks + "|" + run; lock (wk) if (key == downKey) return downCache;
                string[] lines; using (var fs = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { if (fs.Length > 400000) fs.Seek(-400000, SeekOrigin.End); using (var sr = new StreamReader(fs)) lines = sr.ReadToEnd().Split('\n'); }
                var last = new Dictionary<string, List<Tuple<DateTime, bool>>>(StringComparer.OrdinalIgnoreCase);
                foreach (var l in lines)
                {
                    var p = l.TrimEnd('\r').Split('\t'); DateTime t; if (p.Length < 3 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                    List<Tuple<DateTime, bool>> v; if (!last.TryGetValue(p[1], out v)) last[p[1]] = v = new List<Tuple<DateTime, bool>>(); v.Add(Tuple.Create(t, p[2] == "down"));
                }
                var o = new List<Tuple<string, DateTime, int>>();
                foreach (var kv in last)
                {
                    int n = 0; DateTime since = DateTime.MinValue;
                    for (int i = kv.Value.Count - 1; i >= 0 && kv.Value[i].Item2; i--) { n++; since = kv.Value[i].Item1; }
                    if (n >= run && Clock.Age(kv.Value[kv.Value.Count - 1].Item1).TotalDays < 2) o.Add(Tuple.Create(kv.Key, since, n));   /* two days old: a host nobody watches any more */
                }
                lock (wk) { downKey = key; downCache = o.OrderBy(z => z.Item2).ToList(); return downCache; }
            }
            catch (IOException) { return new List<Tuple<string, DateTime, int>>(); } catch (UnauthorizedAccessException) { return new List<Tuple<string, DateTime, int>>(); }
        }
        static void Log(string target, Knocks k) { Log(target, k, true); }
        static void Log(string target, Knocks k, bool auto)
        {
            lock (wk)
                try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\t" + target + "\t" + (k.Ms.Count == 0 ? "down" : Math.Round(k.Avg, 1).ToString(CultureInfo.InvariantCulture)) + "\t" + (auto ? "auto" : "manual") + "\n"); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // 1 Jan 2027: a host that didn't answer is written down as down only when this PC itself was connected: the internet for a host
        // out there, the home network for one at home. Otherwise it's this PC that was offline, and nothing is written.
        internal static bool Logged(bool answered, bool home, bool wayOut, bool lan) { return answered || (home ? lan : wayOut); }
        static bool HomeHost(string h)
        {
            System.Net.IPAddress a; if (!System.Net.IPAddress.TryParse((h ?? "").Trim('[', ']'), out a)) return h.IndexOf('.') < 0 || System.Text.RegularExpressions.Regex.IsMatch(h, @"\.(local|lan|home|internal|arpa)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return !AdeeboMeter.Watch.IsPublic(a.ToString());
        }
        static bool WayOut() { return new[] { "1.1.1.1", "8.8.8.8" }.Any(x => !double.IsNaN(BreakCheck.TcpMs(System.Net.IPAddress.Parse(x), 443))); }
        static bool RouterAnswers()
        {
            try
            {
                foreach (var n in Nics.All().Where(z => z.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up))
                    foreach (var g in n.GetIPProperties().GatewayAddresses)
                        if (g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any))
                            using (var p = new System.Net.NetworkInformation.Ping()) if (p.Send(g.Address, 1500).Status == System.Net.NetworkInformation.IPStatus.Success) return true;
            }
            catch (System.Net.NetworkInformation.NetworkInformationException) { } catch (System.Net.NetworkInformation.PingException) { } catch (InvalidOperationException) { }
            return false;
        }
        // called once a minute from the UI timer: when the interval is up, one quiet background pass (3 tries per target)
        public static void WatchTick()
        {
            if (watching) return; int m; string list; Watch(out m, out list); if (m <= 0 || Clock.Age(lastWatch).TotalMinutes < m) return;
            lastWatch = DateTime.Now; watching = true;
            new Thread(() =>
            {
                try
                {
                    var items = list.Split(ListSep, StringSplitOptions.RemoveEmptyEntries).ToList();
                    if (items.Count == 0) { string[] pins; lock (Cfg.Pins) pins = Cfg.Pins.ToArray(); items = pins.Select(Security.HostOf).Where(x => x != null).Distinct().ToList(); }
                    var run = new Toolkit.Run(); var done = new List<Tuple<string, int, Knocks>>();
                    foreach (var it in items.Take(16)) { int still; string sl; Watch(out still, out sl); if (still <= 0) break; string h; int p; if (Split(it, 443, out h, out p)) done.Add(Tuple.Create(h, p, Knock(h, p, 3, run))); }
                    bool? way = null; if (done.Any(d => d.Item3.Ms.Count == 0)) way = done.Any(d => d.Item3.Ms.Count > 0 && !HomeHost(d.Item1)) || WayOut();
                    bool lan = way == true || done.Any(d => d.Item3.Ms.Count > 0) || (way == false && RouterAnswers());
                    foreach (var d in done) if (Logged(d.Item3.Ms.Count > 0, HomeHost(d.Item1), way == true, lan)) Log(d.Item1 + ":" + d.Item2, d.Item3);
                    Trim();
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("board watch: " + e.Message); }
                finally { watching = false; }
            }) { IsBackground = true }.StartLow(ThreadPriority.BelowNormal);
        }
        // the log keeps 35 days
        static void Trim()
        {
            lock (wk)
                try
                {
                    if (!File.Exists(LogFile)) return; string cut = ClockGuard.Cut(DateTime.Now.AddDays(-35)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    string first; using (var rd = new StreamReader(LogFile)) first = rd.ReadLine() ?? "";
                    if (string.CompareOrdinal(first, cut) >= 0 && new FileInfo(LogFile).Length < 2000000) return;
                    // bug-hunt L-269: over 2 MB, the oldest lines go until it's 1.5 MB - so the next pass finds it small and leaves it alone
                    var keep = File.ReadAllLines(LogFile).Where(l => string.CompareOrdinal(l, cut) >= 0).ToList(); long size = keep.Sum(l => (long)l.Length + 1); int drop = 0;
                    while (size > 1500000 && drop < keep.Count) { size -= keep[drop].Length + 1; drop++; }
                    WriteWhole(LogFile, string.Join("\n", keep.Skip(drop).ToArray()) + "\n");
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // ---------- servers: the uptime report from the board's log
        static string ManualNote(Dictionary<string, int> manual, string host) { int n; return manual.TryGetValue(host, out n) ? n + " check" + (n == 1 ? "" : "s") + " you ran by hand not counted" : ""; }
        public static List<string[]> Uptime(string days)
        {
            var rows = new List<string[]>(); int d; if (!int.TryParse((days ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out d) || d < 1) d = 7; d = Math.Min(35, d);
            var since = DateTime.Now.AddDays(-d); var by = new Dictionary<string, List<Tuple<DateTime, double>>>(StringComparer.OrdinalIgnoreCase); var manual = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            lock (wk)
                try
                {
                    if (File.Exists(LogFile))
                        foreach (var l in File.ReadAllLines(LogFile))
                        {
                            var p = l.Split(Tab); DateTime t; if (p.Length < 3 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < since) continue;
                            // R2-07: uptime is the scheduled checks only - a check you ran by hand (often because something was
                            // wrong) would skew it; those are counted apart
                            if (p.Length > 3 && p[3] == "manual") { int mc; manual.TryGetValue(p[1], out mc); manual[p[1]] = mc + 1; continue; }
                            double ms; if (p[2] == "down") ms = double.NaN; else if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out ms)) continue;
                            List<Tuple<DateTime, double>> x; if (!by.TryGetValue(p[1], out x)) by[p[1]] = x = new List<Tuple<DateTime, double>>(); x.Add(Tuple.Create(t, ms));
                        }
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            int wm; string wl; Watch(out wm, out wl);
            if (by.Count == 0 && manual.Count > 0) { rows.Add(R(3, "Uptime report", "only checks you ran by hand so far (" + manual.Values.Sum() + ") - uptime counts scheduled checks", "Run the Service board with a number of minutes in its second box to start scheduled checks.", "u")); return rows; }
            if (by.Count == 0) { rows.Add(R(3, "Uptime report", "no checks recorded yet", "Run the Service board with a number of minutes in its second box - it keeps watching while AdeeboMeter runs and logs every check here.", "u")); return rows; }
            rows.Add(R(3, "Period", "last " + d + " day" + (d == 1 ? "" : "s") + " · " + by.Values.Sum(v => v.Count) + " checks" + (wm > 0 ? " · watching every " + wm + " min" : " · watching is off"), "", "m"));
            foreach (var kv in by.OrderBy(z => z.Key, StringComparer.OrdinalIgnoreCase))
            {
                var ok = kv.Value.Where(z => !double.IsNaN(z.Item2)).Select(z => z.Item2).OrderBy(z => z).ToList(); double up = 100.0 * ok.Count / kv.Value.Count;
                var lastDown = kv.Value.LastOrDefault(z => double.IsNaN(z.Item2));
                string p50 = ok.Count > 0 ? Math.Round(ok.Count % 2 == 1 ? ok[ok.Count / 2] : (ok[ok.Count / 2 - 1] + ok[ok.Count / 2]) / 2).ToString(CultureInfo.InvariantCulture) : "-", p95 = ok.Count > 0 ? Math.Round(ok[Math.Min(ok.Count - 1, (int)(ok.Count * 0.95))]).ToString(CultureInfo.InvariantCulture) : "-";
                // 17 Dec (T15-4): one or two checks can't stand for "100% up for 7 days" - green only when the checks span most of the period
                double spanH = (kv.Value[kv.Value.Count - 1].Item1 - kv.Value[0].Item1).TotalHours;
                bool thin = kv.Value.Count < 12 || spanH < d * 24 * 0.5;
                rows.Add(R(up < 99 ? 2 : up < 99.9 ? 1 : thin ? Levels.Unknown : 0, kv.Key + (thin ? " (too few checks to call it)" : ""), (ok.Count == kv.Value.Count ? "100" : Math.Min(99.99, Math.Floor(up * 100) / 100).ToString(up >= 99.95 ? "0.00" : "0.0", CultureInfo.InvariantCulture)) + "% up · " + kv.Value.Count + " scheduled checks · p50 " + p50 + " ms · p95 " + p95 + " ms" + (lastDown != null ? " · last down " + lastDown.Item1.ToString(AdeeboMeter.Draw.Loc("ddd d MMM HH:mm"), CultureInfo.CurrentCulture) : ""), ManualNote(manual, kv.Key), "m"));
            }
            return rows;
        }

        internal static string[] CalRow(string site, int days, string by, TlsWhy.Found bad) { return CalRow(site, days, by, bad, days < 0 ? 2 : Limits.CertLv(DateTime.Now.AddDays(days - 365), DateTime.Now.AddDays(days + 0.5), DateTime.Now)); }   /* how long it was made for isn't known: as a year's */
        internal static string[] CalRow(string site, int days, string by, TlsWhy.Found bad, int soon)   /* 22 Dec: a wrong name or an unknown signer is red, however many days are left */
        {
            return R(days < 0 || bad.Bad ? 2 : soon, site, (days < 0 ? "expired" + (days <= -2 ? " " + (-days) + " days ago" : "") : days == 0 ? "expires today" : "expires in " + days + " days") + " · " + by + (bad.Bad && days >= 0 ? " · " + bad.Say : ""), bad.Bad && days >= 0 ? bad.Do : soon > 0 && days >= 0 ? "Renew it now - automatic renewals run well before this; if this one didn't, check why." : "", "m");
        }
        // ---------- servers: every certificate you watch, and the days it has left
        public static List<string[]> CertCalendar(string list, Toolkit.Run run)
        {
            var rows = new List<string[]>(); var items = (list ?? "").Split(ListSep, StringSplitOptions.RemoveEmptyEntries).ToList(); bool whole = items.Count == 0;
            if (items.Count == 0)
            {
                string[] pins; lock (Cfg.Pins) pins = Cfg.Pins.ToArray(); items.AddRange(pins.Select(Security.HostOf).Where(x => x != null));
                int m; string wl; Watch(out m, out wl); items.AddRange(wl.Split(ListSep, StringSplitOptions.RemoveEmptyEntries));
                try { string dir = Path.Combine(Program.DataDir, "servers"); if (Directory.Exists(dir)) items.AddRange(Directory.GetFiles(dir, "*.txt").Select(f => Path.GetFileNameWithoutExtension(f))); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            var hosts = items.Select(i => { string h; int p; return Split(i, 443, out h, out p) ? (h.Contains(":") ? "[" + h + "]" : h) + (p == 443 ? "" : ":" + p.ToString(CultureInfo.InvariantCulture)) : null;   /* R2-05: IPv6 keeps its brackets, so the port stays a port */ }).ToList();
            /* 19 Dec (T52-2): a name that couldn't be read and the sites past 20 are said, never left out quietly */
            int unreadable = hosts.Count(h => h == null); hosts = hosts.Where(h => h != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            int over = Math.Max(0, hosts.Count - 20); hosts = hosts.Take(20).ToList();
            if (unreadable > 0) rows.Add(R(1, "Not a site", unreadable + " of what you typed isn't a host name or address - left out", "", "u"));
            if (over > 0) rows.Add(R(1, "Too many", "only the first 20 sites were checked - " + over + " more weren't", "Run it again with the rest typed in the box.", "u"));
            if (hosts.Count == 0) { rows.Add(R(3, "Certificate calendar", "type the sites to watch, e.g. mail.example.com, vpn.example.com", "Or pin sites, or add them to the Service board - they show here by themselves.", "u")); return rows; }
            var got = new List<Tuple<string, int, string, TlsWhy.Found, int>>();
            foreach (var h in hosts)
            {
                if (run.Stop) break; run.Status = h + "..."; string hh; int hp; Split(h, 443, out hh, out hp); string iss, exp, fp; DateTime na, from; TlsWhy.Found bad; Cert(hh, hp, out iss, out exp, out fp, out na, out bad, out from);
                if (na == DateTime.MinValue) { rows.Add(R(3, h, "no certificate read - " + (!bad.Bad && bad.Say != "" ? bad.Say : "connected, but no secure handshake on port " + hp), "", "m")); continue; }
                var left = na - DateTime.Now; int days = left.Ticks < 0 ? -(int)Math.Floor(-left.TotalDays)   /* whole days gone, as the HTTPS check counts them */ : (int)Math.Floor(left.TotalDays);   /* expired an hour ago = expired, not "0 days left" */
                got.Add(Tuple.Create(h, left.Ticks < 0 && days == 0 ? -1 : days, iss, bad, Limits.CertLv(from, na, DateTime.Now)));
                lock (wk) seenCerts[h] = Tuple.Create(na, from);
            }
            if (got.Count > 0) SaveCerts(whole && !run.Stop ? hosts : null);   /* T51-3: a run that read nothing (or was stopped) doesn't count as "last looked" */
            foreach (var g in got.OrderBy(z => z.Item2))
                rows.Insert(rows.Count - rows.Count(r => r[2].StartsWith("no certificate", StringComparison.Ordinal)), CalRow(g.Item1, g.Item2, g.Item3, g.Item4, g.Item5));
            return rows;
        }

        // ---------- streamers: OBS on this PC, through its own websocket (Tools > WebSocket Server Settings in OBS) - AdeeboMeter
        // connects out to 127.0.0.1:4455 as a client and only asks; it never starts, stops or changes anything in OBS.
        public static List<string[]> Obs(Monitor m, string password, string port, Toolkit.Run run)
        {
            var rows = new List<string[]>(); int p; if (!int.TryParse((port ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out p) || p <= 0 || p > 65535) p = 4455;
            string stage = "connect";   /* AM-CG-152: which step failed decides what to tell you */
            using (var ws = new ClientWebSocket())
            {
                try
                {
                    run.Status = L.T("Connecting to OBS on this PC...");
                    using (var cts = new CancellationTokenSource(6000)) { var ct = ws.ConnectAsync(new Uri("ws://127.0.0.1:" + p.ToString(CultureInfo.InvariantCulture)), cts.Token); while (!ct.Wait(100)) if (run.Stop) { cts.Cancel(); throw new OperationCanceledException(); } }
                    stage = "hello";
                    string hello = Recv(ws, run); if (!Op(hello, 0)) throw new InvalidDataException("not OBS");
                    stage = "auth";
                    string auth = "";
                    var ch = Regex.Match(hello, "\"challenge\"\\s*:\\s*\"([^\"]+)\""); var sa = Regex.Match(hello, "\"salt\"\\s*:\\s*\"([^\"]+)\"");
                    if (ch.Success && sa.Success)
                    {
                        if (string.IsNullOrEmpty(password)) { rows.Add(R(1, "OBS", "asks for a password", "Type the password from OBS > Tools > WebSocket Server Settings in the first box. It isn't saved.", "u")); return rows; }
                        using (var sha = SHA256.Create()) { string secret = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(password + sa.Groups[1].Value))); auth = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(secret + ch.Groups[1].Value))); }
                    }
                    Send(ws, "{\"op\":1,\"d\":{\"rpcVersion\":1" + (auth != "" ? ",\"authentication\":\"" + auth + "\"" : "") + ",\"eventSubscriptions\":0}}");
                    string id = Recv(ws, run); if (!Op(id, 2)) { rows.Add(R(2, "OBS", "refused the password", "Check it in OBS > Tools > WebSocket Server Settings > Show connect info.", "u")); return rows; }
                    run.Status = L.T("Reading OBS's stream and stats..."); stage = "ask";
                    // AM-CG-151: the real time between the two readings, not an assumed 3 s
                    string s1 = Ask(ws, "GetStreamStatus", "1", run); var gap = System.Diagnostics.Stopwatch.StartNew(); string st1 = Ask(ws, "GetStats", "2", run); for (int w = 0; w < 30 && !run.Stop; w++) Thread.Sleep(100); string s2 = Ask(ws, "GetStreamStatus", "3", run); double secs = gap.Elapsed.TotalSeconds;
                    if (run.Stop) { rows.Add(R(3, "OBS link", "stopped", "", "i")); return rows; }
                    if (!Ok(s1) || !Ok(st1) || !Ok(s2)) { rows.Add(R(1, "OBS link", "connected, but OBS didn't return its numbers", "Update OBS to 28 or newer, then run it again.", "u")); return rows; }
                    bool live = Regex.IsMatch(s1, "\"outputActive\"\\s*:\\s*true");
                    double cpu = J(st1, "cpuUsage"), fps = J(st1, "activeFps"), rLag = J(st1, "renderSkippedFrames"), rTot = J(st1, "renderTotalFrames"), eLag = J(st1, "outputSkippedFrames"), eTot = J(st1, "outputTotalFrames");
                    double sk = J(s2, "outputSkippedFrames"), tot = J(s2, "outputTotalFrames"), cong = J(s2, "outputCongestion"), b1 = J(s1, "outputBytes"), b2 = J(s2, "outputBytes");
                    // a stream that started or stopped between the two readings has no rate (the bytes counter restarted)
                    bool live2 = Regex.IsMatch(s2, "\"outputActive\"\\s*:\\s*true");
                    double kbps = live && live2 && !double.IsNaN(b1) && !double.IsNaN(b2) && b2 > b1 && secs > 0.5 ? (b2 - b1) * 8 / secs / 1000 : double.NaN;
                    int warn = 0; var s = m.Latest;
                    rows.Add(R(live ? 0 : 3, "Streaming", live ? "live" + (!double.IsNaN(kbps) ? " · sending " + Math.Round(kbps) + " kbps right now" : "") : "not live right now (the numbers below are OBS's since it started)", "", "m"));
                    /* 19 Dec (T84-2): the last 3 s (between the two readings) count, not only the rate since the stream started - a stream
                       dropping everything now isn't hidden behind two good hours */
                    double sk1 = J(s1, "outputSkippedFrames"), tot1 = J(s1, "outputTotalFrames");
                    double nowDrop = live && live2 && !double.IsNaN(sk1) && !double.IsNaN(tot1) && tot - tot1 > 0 ? 100 * Math.Max(0, sk - sk1) / (tot - tot1) : double.NaN;
                    double netDrop = tot > 0 ? 100 * sk / tot : double.NaN; if (!double.IsNaN(nowDrop) && (double.IsNaN(netDrop) || nowDrop > netDrop)) netDrop = nowDrop;
                    bool nd = netDrop >= 1; if (nd) warn++;
                    rows.Add(R(double.IsNaN(netDrop) ? 3 : nd ? 2 : 0, "Dropped (network)", double.IsNaN(netDrop) ? "-" : netDrop.ToString("0.0", CultureInfo.InvariantCulture) + "% of frames" + (!double.IsNaN(cong) ? " · congestion " + Math.Round(cong * 100) + "%" : ""), nd ? "The upload can't keep up: lower the bitrate (Ready to stream? suggests a safe one), use a cable, or pause uploads." : "", "m"));
                    double encDrop = eTot > 0 ? 100 * eLag / eTot : double.NaN; bool ed = encDrop >= 1; if (ed) warn++;
                    rows.Add(R(double.IsNaN(encDrop) ? 3 : ed ? 1 : 0, "Skipped (encoding)", double.IsNaN(encDrop) ? "-" : encDrop.ToString("0.0", CultureInfo.InvariantCulture) + "% of frames", ed ? "The encoder can't keep up - not the network: use the GPU encoder (NVENC, QuickSync, AMF) or a faster preset." : "", "m"));
                    double renDrop = rTot > 0 ? 100 * rLag / rTot : double.NaN; bool rd = renDrop >= 1; if (rd) warn++;
                    rows.Add(R(double.IsNaN(renDrop) ? 3 : rd ? 1 : 0, "Lagged (rendering)", double.IsNaN(renDrop) ? "-" : renDrop.ToString("0.0", CultureInfo.InvariantCulture) + "% of frames" + (!double.IsNaN(fps) ? " · " + Math.Round(fps) + " fps" : ""), rd ? "The GPU is busy (often the game): cap the game's frame rate, or lower OBS's canvas." : "", "m"));
                    rows.Add(R(!double.IsNaN(cpu) && cpu > 80 ? 1 : 3, "OBS's CPU", double.IsNaN(cpu) ? "-" : Math.Round(cpu) + "%", "", "m"));
                    rows.Add(R(3, "Your network right then", "upload " + SpeedTest.Mbps(s.Up) + " Mbps · router " + (double.IsNaN(s.GwMs) ? "-" : Math.Round(s.GwMs) + " ms") + " · internet " + (double.IsNaN(s.Ping) ? "-" : Math.Round(s.Ping) + " ms")   /* L-270 */, "", "m"));
                    bool known = !double.IsNaN(netDrop) || !double.IsNaN(encDrop) || !double.IsNaN(renDrop);
                    rows.Insert(0, R(!known ? 3 : warn == 0 ? 0 : 1, "OBS link", !known ? "connected, but no frame counts yet - start streaming or recording, then run it again" : warn == 0 ? "connected - no drops worth worrying about" : warn + " thing" + (warn == 1 ? "" : "s") + " dropping frames - each has its cause below", "Only asks OBS; never starts, stops or changes anything.", "i"));
                }
                catch (Exception e)
                {
                    if (e is OutOfMemoryException) throw;
                    rows.Clear(); if (run.Stop || e is OperationCanceledException || e.InnerException is OperationCanceledException) { rows.Add(R(3, "OBS link", run.Stop ? "stopped" : "OBS didn't answer in time", run.Stop ? "" : "OBS may be busy - try again in a moment.", "i")); return rows; }
                    if (stage == "connect") rows.Add(R(1, "OBS link", "can't reach OBS on this PC (port " + p + ")", "Open OBS, then Tools > WebSocket Server Settings > Enable WebSocket server. OBS 28 or newer has it built in.", "u"));
                    else if (stage == "hello") rows.Add(R(1, "OBS link", "something answered on port " + p + ", but it isn't OBS's websocket", "Check the port in OBS > Tools > WebSocket Server Settings.", "u"));
                    else if (stage == "auth") rows.Add(R(2, "OBS link", "OBS closed the connection while signing in", "Usually a wrong password - check it in OBS > Tools > WebSocket Server Settings > Show connect info.", "u"));
                    else rows.Add(R(1, "OBS link", "connected, but OBS stopped answering while being asked for its numbers", "Update OBS to 28 or newer and try again.", "u"));
                }
            }
            return rows;
        }
        // whitespace-tolerant JSON checks: "op": 2 and "op":2 are the same message
        static bool Op(string json, int op) { return Regex.IsMatch(json ?? "", "\"op\"\\s*:\\s*" + op.ToString(CultureInfo.InvariantCulture) + "\\b"); }
        static bool Ok(string json) { return Regex.IsMatch(json ?? "", "\"result\"\\s*:\\s*true"); }
        static string Recv(ClientWebSocket ws, Toolkit.Run run)
        {
            var buf = new byte[65536]; var sb = new StringBuilder(); WebSocketReceiveResult r;
            do { if (run.Stop) throw new OperationCanceledException(); Task<WebSocketReceiveResult> t; using (var cts = new CancellationTokenSource(5000)) { t = ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token); while (!t.Wait(100)) if (run.Stop) { cts.Cancel(); throw new OperationCanceledException(); } r = t.Result; } sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count)); } while (!r.EndOfMessage);
            return sb.ToString();
        }
        static void Send(ClientWebSocket ws, string json) { var b = Encoding.UTF8.GetBytes(json); ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, new CancellationTokenSource(5000).Token).Wait(); }
        static string Ask(ClientWebSocket ws, string type, string id, Toolkit.Run run) { Send(ws, "{\"op\":6,\"d\":{\"requestType\":\"" + type + "\",\"requestId\":\"" + id + "\"}}"); for (int i = 0; i < 5; i++) { string r = Recv(ws, run); if (Regex.IsMatch(r, "\"requestId\"\\s*:\\s*\"" + id + "\"")) return r; } return ""; }
        static double J(string json, string key) { var mm = Regex.Match(json ?? "", "\"" + key + "\"\\s*:\\s*(-?[0-9.eE+-]+)"); double v; return mm.Success && double.TryParse(mm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
    }
}
