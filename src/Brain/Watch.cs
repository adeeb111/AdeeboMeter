// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // ================================================================== alerts: recorded, never popped up
    // 20 Dec (Adeeb: "no pop up stays, we should never disturb someone's normal use, we are silent observers"): every alert is a
    // line in What's happened and the event log - nothing more. Two kinds still show as a Windows notification, because people
    // asked for them as reminders: a slow connection to the broker (Trading) and a match about to start (Sports). Both behind
    // their own switch and the Notifications switch; quiet hours and presenting still hold them.
    static class Alerts
    {
        public static Action<string, string> Show = delegate { };   /* (title, text) - set by AppCtx */
        public static Func<string> HeldWhy;   /* "" when a balloon may show now, else why not ("Held: quiet hours") - set by AppCtx */
        static readonly Dictionary<string, DateTime> last = new Dictionary<string, DateTime>();
        static bool inetDownSaid;
        // A notification: a balloon when one may show, and always a line in Worth a look (Notes) with the same title and text -
        // or, when Windows or the settings hold the balloon back, the line with the reason. key: the cooldown's name (one
        // balloon per key per cooldown, shown or held). Returns true when it was recorded.
        public static bool Raise(string key, string kind, int lv, string title, string text, string act, string more, int cooldownMin)
        {
            bool balloon = Balloon(key);
            string held = !balloon ? "" : !Cfg.Alerts ? L.T("Held: notifications are off in Settings") : HeldWhy != null ? (HeldWhy() ?? "") : "";
            lock (last)
            {
                DateTime t; if (last.TryGetValue(key, out t) && Clock.Since(t).TotalMinutes < cooldownMin) return false;
                last[key] = DateTime.UtcNow;
                if (last.Count > 200) foreach (var old in last.Where(kv => (DateTime.UtcNow - kv.Value).TotalDays > 1).Select(kv => kv.Key).ToList()) last.Remove(old);   /* bug-hunt L-55: a day-old cooldown is over */
            }
            try { Notes.Add(kind, lv, title, text, act, more, held); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("notes: " + e.Message); }
            if (balloon && held == "") try { Show(title, text); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("alert: " + e.Message); }
            return true;
        }
        internal static bool Balloon(string key) { return key == "broker" || key.StartsWith("kickoff|", StringComparison.Ordinal); }
        // Windows drops in a row, internet gone, router hardware changed: learned from the timeline as it happens
        static readonly List<DateTime> drops = new List<DateTime>();
        // 1.1.8: the router is blamed only as Monitor blames it (a home router that missed 3 pings in a row - it writes that note just
        // before "the internet went quiet"), never from one lost ping or a provider's box going quiet
        static DateTime routerSilentAt = DateTime.MinValue;
        internal static bool RouterNoted(DateTime gwNoteAt, DateTime inetAt) { double s = (inetAt - gwNoteAt).TotalSeconds; return s >= 0 && s <= 5; }
        internal static string InetDownText(bool routerSilent) { return routerSilent ? "Your router isn't answering either. Check the Wi-Fi or cable first, then the router." : "No trouble seen at your router, so it's more likely the line or your provider. Check the modem's lights."; }
        // 1 Jan 2027: a router that never answers pings, isn't checked or went silent only just now is not "no trouble seen"
        internal static string InetDownText(bool routerSilent, bool answering) { return routerSilent || answering ? InetDownText(routerSilent) : "Whether it's your router or the line isn't clear: your router's answer isn't known. Look at the router first, then at the modem's lights."; }
        public static bool OnEvent(Timeline.Ev e)   /* true when it raised a notification (the history then has that line already) */
        {
            bool said = false;
            if (e.Kind == "wifi" && e.Lv == 2)
            {
                lock (drops) { drops.Add(e.T); drops.RemoveAll(t => (e.T - t).TotalMinutes > 10); if (drops.Count >= 3) said = Raise("drops", "wifi", 1, "Wi-Fi dropped " + drops.Count + " times in 10 minutes", "Move closer to the router. If you are already near it, try its other band: 2.4 GHz reaches farther, 5 GHz is often less crowded.", "link", "", 30); }
            }
            else if (e.Kind == "net" && e.Lv == 2 && (e.Text.IndexOf("hardware address", StringComparison.OrdinalIgnoreCase) >= 0 || e.Text.IndexOf("ARP spoofing", StringComparison.OrdinalIgnoreCase) >= 0)) /* both voices: the serious text is worded differently */ said = Raise("arp", "net", 2, "Your router's hardware address keeps changing", "Two devices may be answering as your router. A backup router does this, and so does someone posing as it. On a network you don't trust, disconnect or use a VPN.", "security", "", 60);
            else if (e.Kind == "gw" && e.Lv == 2) routerSilentAt = e.T;   /* Monitor's "your router isn't answering either": a home router, 3 misses in a row */
            else if (e.Kind == "inet" && e.Lv == 2) { said = Raise("inet", "net", 2, "The internet went quiet", InetDownText(RouterNoted(routerSilentAt, e.T), Cfg.GwSec > 0 && Monitor.GwAnswering), "", "", 20); inetDownSaid |= said; }
            else if (e.Kind == "inet" && e.Lv == 0 && e.Text.StartsWith("Internet back", StringComparison.Ordinal)) { if (inetDownSaid) { inetDownSaid = false; said = Raise("inetback", "net", 0, e.Text, "Every outage of the last 7 days is listed on this page.", "", "", 1); } }   /* round 6: "back" only follows a "went quiet" that was shown */
            return said;
        }
    }

    // ================================================================== meeting replay - numbers only
    // While a Teams call runs it keeps one small row a second (delay, loss, signal, link rate, traffic) and the network events.
    // When the call ends it says, in one sentence, what (if anything) went wrong - then forgets the rows. The replay itself writes
    // nothing to disk. 20 Dec (Adeeb: "we should keep records, no harm in it"): if a problem opens an incident during a call, the
    // flight recorder (Recorder.cs) keeps those minutes' numbers with the incident like any other - numbers only, nothing else.
    static class Calls
    {
        internal sealed class S { public DateTime T; public double Gw = double.NaN, Net = double.NaN, Down, Up, Cpu = double.NaN; public int Sig = -1, Rate; }
        static Monitor mon;   /* 21 Dec (diagnosis): who was uploading, read when the call ends */
        static readonly List<S> rows = new List<S>(); static readonly List<Timeline.Ev> evs = new List<Timeline.Ev>();
        static bool inCall; static DateTime started, startedUtc;   /* Hunt5: the length from UTC - a call across a clock change isn't an hour longer or shorter */
        public static readonly List<string[]> Summaries = new List<string[]>();   /* { when, sentence, level } newest first, max 10 */
        static readonly object k = new object();
        public static void Second(Monitor m, bool call, double gw, double net, int sig, int rate, double down, double up)
        {
            lock (k)
            {
                if (call)
                {
                    if (!inCall) { inCall = true; started = DateTime.Now; startedUtc = DateTime.UtcNow; rows.Clear(); evs.Clear(); }
                    if (rows.Count >= 4 * 3600) rows.RemoveAt(0);   /* 19 Dec (H1-36): the last 4 hours, rolling - the summary says so */
                    rows.Add(new S { T = DateTime.Now, Gw = gw, Net = net, Sig = sig, Rate = rate, Down = down, Up = up, Cpu = m != null ? m.Cpu.Last : double.NaN }); mon = m;
                }
                else if (inCall) { inCall = false; Summarise(); rows.Clear(); evs.Clear(); }
            }
        }
        public static void OnEvent(Timeline.Ev e) { lock (k) if (inCall && evs.Count < 500 && (e.Kind == "wifi" || e.Kind == "net" || e.Kind == "inet" || e.Kind == "gw" || e.Kind == "vpn")) evs.Add(e); }
        // 21 Dec: the provider only when the router kept answering while the internet checks were lost
        internal static string LossWhere(int lost, int bothLost, bool routerSeen) { return !routerSeen ? "your router doesn't answer pings, so where it was lost can't be told." : bothLost * 2 > lost ? "the router was silent too, so the trouble was between this PC and the router." : "the trouble was past your router (provider or VPN)."; }
        // 21 Dec: a call without one internet answer (the check off, or nothing came back) is not "a clean network"
        internal static string Unmeasured(bool routerSeen) { return routerSeen ? ": the link to your router was fine, but there is no internet measurement for it." : ": the network wasn't measured, so nothing can be said about it."; }
        // the sentence, from the call's seconds alone (1 Jan 2027: the internet's delay and how it jumps are judged too, checks are counted and not seconds,
        // an upload is named only when the delay rose with it, a roam only for the seconds around it). gwPace, netPace: seconds between two checks
        internal static string Say(List<S> rows, List<Timeline.Ev> evs, DateTime started, int mins, bool checking, double drv, int gwPace, int netPace, Func<string> uploader, out int lv)
        {
            lv = 0; var ci = CultureInfo.CurrentCulture; string hm = AdeeboMeter.Draw.Loc("HH:mm"), when = started.ToString(hm, ci), call = "Your " + mins + "-minute call"; Func<IEnumerable<double>, double> mid = v => { var a = v.Where(z => !double.IsNaN(z)).ToArray(); return a.Length == 0 ? double.NaN : Ring.Middle(a); };
            var worst = rows.Where(r => !double.IsNaN(r.Gw)).OrderByDescending(r => r.Gw).FirstOrDefault(); var drop = evs.FirstOrDefault(e => e.Lv == 2);
            if (drop != null) { lv = 2; return call + " at " + when + " broke at " + drop.T.ToString(hm, ci) + ": " + drop.Text; }
            foreach (var roam in evs.Where(e => Monitor.IsRoamText(e.Text)))
                if (rows.Any(r => r.Gw > 80 && r.T >= roam.T.AddSeconds(-5) && r.T <= roam.T.AddSeconds(20))) { lv = 1; return "Audio likely broke at " + roam.T.ToString(hm, ci) + " - Wi-Fi roamed to another access point mid-call."; }
            // what was lost: a check's answer stands until the next one, so the seconds are divided by the pace
            Func<S, bool> up = r => r.Up > 3; int lost = rows.Count(r => double.IsNaN(r.Net)); double lossPct = checking ? 100.0 * lost / rows.Count : 0, upBusy = rows.Count(up) * 100.0 / rows.Count;
            if (lossPct > 2 && Math.Round(lost / (double)netPace) >= 2)
            {
                lv = 1; int busy = rows.Count(up), lostBusy = rows.Count(r => up(r) && double.IsNaN(r.Net)); bool withUp = busy >= 20 && rows.Count - busy >= 20 && lostBusy / (double)busy > 2.0 * (lost - lostBusy) / (rows.Count - busy);
                return call + " lost " + lossPct.ToString("0.#", ci) + "% of internet checks - " + LossWhere(lost, rows.Count(r => double.IsNaN(r.Net) && double.IsNaN(r.Gw)), worst != null) + (withUp ? " Most were lost while this PC was uploading, so the upload may have filled the line." : "");
            }
            // an upload beside the call: only when the internet got slower with it. The call's own picture can be 3 Mb/s too
            double netBusy = mid(rows.Where(up).Select(r => r.Net)), netRest = mid(rows.Where(r => !up(r)).Select(r => r.Net));
            if (checking && upBusy > 20 && rows.Count(r => !up(r) && !double.IsNaN(r.Net)) >= 20 && netBusy >= netRest * 1.5 && netBusy - netRest >= 30)
            {
                lv = 1; string who = uploader(); return "While something was uploading (" + upBusy.ToString("0", ci) + "% of the call, more than 3 Mb/s) the internet took " + netBusy.ToString("0", ci) + " ms to answer, instead of " + netRest.ToString("0", ci) + " ms. " + (who != "" ? "Likely " + who + "." : "It can be the call's own picture, or a backup such as OneDrive.");
            }
            double spikes = Math.Round(rows.Count(r => r.Gw > 100) / (double)gwPace);
            if (spikes >= 3) { lv = 1; return "The link to your router slowed down " + spikes.ToString("0", ci) + " times, to " + worst.Gw.ToString("0", ci) + " ms at " + worst.T.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), ci) + (rows.Any(r => r.Sig >= 0) ? " - Wi-Fi trouble around then." : " - the cable, the Wi-Fi or the router was slow around then."); }
            double net = mid(rows.Select(r => r.Net)); var jumps = new List<double>(); for (int i = netPace; i < rows.Count; i += netPace) if (!double.IsNaN(rows[i].Net) && !double.IsNaN(rows[i - netPace].Net)) jumps.Add(Math.Abs(rows[i].Net - rows[i - netPace].Net)); double jump = jumps.Count >= 10 ? mid(jumps) : double.NaN;
            if (checking && jump > 30) { lv = 1; return call + " at " + when + " had an unsteady line: the delay kept jumping by about " + jump.ToString("0", ci) + " ms, so the sound may have broken up."; }
            if (checking && net > 300) { lv = 1; return call + " at " + when + " had a slow line: the internet took about " + net.ToString("0", ci) + " ms to answer, so people may have talked over each other."; }
            // 21 Dec (diagnosis): this PC's side of the call - the processor flat out, a driver stalling it
            var cpuRead = rows.Where(r => !double.IsNaN(r.Cpu)).ToList(); double cpuHot = cpuRead.Count < 20 ? 0 : cpuRead.Count(r => r.Cpu >= 95) * 100.0 / cpuRead.Count;
            if (cpuHot > 20) { lv = 1; return "This PC's processor was flat out for " + cpuHot.ToString("0", ci) + "% of the call. That alone can make sound and video stutter."; }
            if (drv >= Limits.DriverAmber) { lv = 1; return "A driver kept this PC busy during the call (" + drv.ToString("0.#", ci) + "% on interrupts) - that crackles and stutters even on a clean network."; }
            if (!checking) { lv = 3; return call + " at " + when + Unmeasured(worst != null); }
            return call + " at " + when + " had a clean network " + (mins > 240 ? "for its last 4 hours." : "the whole way.");
        }
        static void Summarise()
        {
            if (rows.Count < 20) return;
            var mins = Math.Max(1, (int)Math.Round((DateTime.UtcNow - startedUtc).TotalMinutes));   /* never a "0-minute call" */
            // loss only when the internet check really ran: with it off (Settings or policy) every sample is empty, which says nothing
            bool checking = Cfg.NetSec > 0 && !Policy.NoInternetCheck && rows.Any(r => !double.IsNaN(r.Net));
            var dp = PcRecord.Last(Math.Min(900, mins * 60 + 30)).Where(p => !double.IsNaN(p.Dpc)).Select(p => p.Dpc).ToList(); double drv = dp.Count >= 3 ? dp.Average() : double.NaN;
            int lv; string s = Say(rows, evs, started, mins, checking, drv, Math.Max(1, mon == null ? Cfg.GwSec : mon.GwSecNow), Math.Max(1, mon == null ? Cfg.NetSec : mon.NetSecNow), () => Dx.Uploader(mon), out lv);
            lock (Summaries)   /* readers lock the list itself (History page, Investigate) - so must the writer */
            {
                Summaries.Insert(0, new[] { DateTime.Now.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), s, lv.ToString(CultureInfo.InvariantCulture) });
                if (Summaries.Count > 10) Summaries.RemoveAt(Summaries.Count - 1);
            }
            if (lv == 1 || lv == 2) Alerts.Raise("call", "call", lv, "After your call", s, "", "", 5);
            else Notes.Log("call", lv, "After your call", s, "");   /* kept in History too, not only the last 10 in memory */
        }
    }

    // ================================================================== watch and suggest (never blocks - that needs admin)
    static class Watch
    {
        public sealed class Sug { public DateTime T; public string App = "", Path = "", Why = "", How = ""; public int Lv; }
        public static readonly List<Sug> List = new List<Sug>();
        static Dictionary<string, DateTime> seen; static HashSet<string> night; static DateTime learnStart; static readonly object k = new object(); static DateTime saved = DateTime.MinValue;
        public static void Forget() { lock (k) { seen = null; night = null; dirty = false; Store.Delete("seen-apps.txt"); } }
        static void Load()
        {
            if (seen != null) return;
            seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); night = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Store.Read("seen-apps.txt"))
            {
                DateTime t; if (!DateTime.TryParse(r[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) continue;
                if (r[0] == "#learn") learnStart = t; else seen[r[0]] = t;
                if (r.Length > 2 && r[2] == "n") night.Add(r[0]);
            }
            if (learnStart == DateTime.MinValue) learnStart = DateTime.UtcNow;
        }
        static void Save()
        {
            var rows = new List<string[]> { new[] { "#learn", learnStart.ToString("o", CultureInfo.InvariantCulture) } };
            rows.AddRange(seen.Select(kv => new[] { kv.Key, kv.Value.ToString("o", CultureInfo.InvariantCulture), night.Contains(kv.Key) ? "n" : "" }));
            if (Cfg.History) Store.Write("seen-apps.txt", rows);   /* 19 Dec (T8-7): History off writes nothing to disk */
        }
        // when a program in this folder was first seen online here (local time; MinValue: never seen). Windows' own "install date" is
        // written again at every update, so an earlier sight means updated, not installed
        internal static DateTime FirstSeen(string dir, string exe)
        {
            string d = (dir ?? "").Trim().TrimEnd('\\'), f = (exe ?? "").Trim(); if (d.Length < 4 && f.Length < 4) return DateTime.MinValue;
            lock (k) { Load(); var hit = seen.Where(x => (d.Length >= 4 && x.Key.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)) || (f.Length >= 4 && x.Key.Equals(f, StringComparison.OrdinalIgnoreCase))).Select(x => x.Value).DefaultIfEmpty(DateTime.MinValue).Min(); return hit == DateTime.MinValue ? hit : hit.ToLocalTime(); }
        }
        static bool Learning { get { return Clock.Since(learnStart).TotalHours < 24; } }
        // title: what happened, said whole ("setup.exe went online from your Downloads folder"); text: what it means for you;
        // more: the how-to-block steps, behind Details; act: a page for its Open button
        static void Add(int lv, string app, string path, string title, string text, string more, string act)
        {
            lock (List)
            {
                if (List.Any(s => s.Path == path && s.Why == title)) return;
                List.Insert(0, new Sug { T = DateTime.Now, App = app, Path = path, Why = title, How = more, Lv = lv });
                if (List.Count > 50) List.RemoveAt(List.Count - 1);
            }
            Alerts.Raise("watch|" + path, "app", lv, title, text, act, more, 24 * 60);
        }
        public static string HowToBlock(string path)
        {
            return "To block it: Windows Security → Firewall & network protection → Allow an app through firewall → untick it, or add an outbound rule for " + System.IO.Path.GetFileName(path) + " (needs admin - on a work PC, ask IT). AdeeboMeter only suggests; it never blocks anything.";
        }

        static readonly System.Text.RegularExpressions.Regex VerSeg = new System.Text.RegularExpressions.Regex(@"\d+(\.\d+){1,3}", System.Text.RegularExpressions.RegexOptions.Compiled);
        // a path with its version numbers taken out of the FOLDER names (the file name stays): one key per app across updates
        public static string Unversioned(string path)
        {
            string dir = System.IO.Path.GetDirectoryName(path) ?? "", file = System.IO.Path.GetFileName(path);
            return System.IO.Path.Combine(VerSeg.Replace(dir, "*"), file);
        }
        // when a program of this name was first seen online, from any folder; MinValue: never
        internal static DateTime Since(string proc)
        {
            lock (k)
            {
                Load(); var t = DateTime.MinValue;
                foreach (var z in seen) { string f = z.Key.Substring(z.Key.LastIndexOf('\\') + 1); if (f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) f = f.Substring(0, f.Length - 4); if (f.Equals(proc, StringComparison.OrdinalIgnoreCase) && (t == DateTime.MinValue || z.Value < t)) t = z.Value; }
                return t == DateTime.MinValue ? t : t.ToLocalTime();
            }
        }
        // From the Monitor's connection read (every few seconds): which programs talk to the internet, and is that new?
        public static void Conns(Monitor m, List<Conn> list)
        {
            if (!Cfg.Watch) return;
            lock (k)
            {
                Load(); bool changed = dirty; var now = DateTime.Now; bool atNight = now.Hour < 5;   /* 20 Dec: a change held back by the 30 s wait is still saved later */
                livePids.Clear();
                foreach (var g in list.Where(c => c.State == "ESTABLISHED" && IsPublic(c.RemoteIp)).GroupBy(c => c.Pid))
                {
                    if (g.Key == Program.MyPid) continue;   /* 22 Nov: AdeeboMeter warned about itself (a test build has no publisher yet) */
                    // memory hunt 13 Dec: a program's path (and its unversioned key) is read once per pid, not every 5 s for every
                    // connected program (OpenProcess + QueryFullProcessImageName + a regex); pids gone from this pass are pruned below
                    livePids.Add(g.Key);
                    // 19 Dec (H1-35): the cache holds the program's name too - a pid Windows reused for another program is read again
                    string pname = g.First().Proc ?? "";
                    string[] pk; if (!pidPath.TryGetValue(g.Key, out pk) || pk.Length < 3 || !string.Equals(pk[2], pname, StringComparison.OrdinalIgnoreCase)) { string ep = Native.ExePath(g.Key); pk = new[] { ep, ep == "" ? "" : Unversioned(ep), pname }; if (ep != "") pidPath[g.Key] = pk; }   /* H3-11: a path not read yet (still starting) is asked again next pass, never believed */
                    string path = pk[0]; if (path == "") continue;
                    var c0 = g.First();
                    // versioned folders (Teams, Discord, updaters: "app-1.0.9", "MSTeams_24123.1.2_x64") are the same app after an update
                    string key = pk[1]; DateTime was; if (key != path && seen.TryGetValue(path, out was) && !seen.ContainsKey(key)) seen[key] = was;
                    bool known = seen.ContainsKey(key) || seen.ContainsKey(path); string realPath = path; path = key;   /* facts come from the real file: the key has a * in it */
                    if (!known)
                    {
                        if (seen.Count > 2000) { foreach (var old in seen.OrderBy(x => x.Value).Take(200).Select(x => x.Key).ToList()) { seen.Remove(old); night.Remove(old); } }   /* capped: the oldest go */
                        seen[path] = DateTime.UtcNow; changed = true;
                        string[] facts = Explain.FileFacts(realPath); string where = Explain.Where(realPath);
                        bool odd = where == "downloads" || where == "temp" || path.IndexOf("\\Downloads\\", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("\\Temp\\", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool noName = facts.Length > 1 && string.IsNullOrEmpty(facts[1]); string signer = odd || Learning ? "" : SecWatch.SignerOf(realPath); string said; bool red = Unsigned(signer, noName, out said);
                        // temp-folder updaters are normal while it's still learning this PC: amber then, red afterwards
                        if (odd) Add(Learning ? 1 : 2, c0.Proc, path, (c0.Proc.StartsWith("pid ", StringComparison.Ordinal) ? Path.GetFileName(path) : c0.Proc) + " went online from " + (path.IndexOf("Downloads", StringComparison.OrdinalIgnoreCase) >= 0 ? "your Downloads folder" : "a temporary folder"), "Installed programs run from Program Files. If you didn't just download it, check what it is.", HowToBlock(path), "procs");
                        else if (!Learning) Add(red ? 2 : 1, c0.Proc, path, c0.Proc + " went online for the first time", "It talked to " + Draw.Trunc(c0.Host != "" ? c0.Host : c0.RemoteIp, 40) + "." + said + " Expected if you just installed or updated it. If not, look it up before you trust it.", HowToBlock(path), "procs");
                    }
                    if (atNight && !night.Contains(path))
                    {
                        night.Add(path); changed = true;
                        if (!Learning && known) Add(1, c0.Proc, path, c0.Proc + " was online at " + now.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), "The first time AdeeboMeter saw it online at night. Updates do this. A program you don't know shouldn't.", HowToBlock(path), "procs");
                    }
                }
                if (pidPath.Count > livePids.Count) { foreach (var gone in pidPath.Keys.Where(x => !livePids.Contains(x)).ToList()) pidPath.Remove(gone); }   /* memory hunt 13 Dec: a closed program's pid is forgotten (pid reuse) */
                if (changed && (DateTime.UtcNow - saved).TotalSeconds > 30) { saved = DateTime.UtcNow; Save(); dirty = false; } else dirty = changed;
            }
        }
        // memory hunt 13 Dec: pid -> { exe path, unversioned key } for the programs connected last pass (guarded by k)
        static readonly Dictionary<int, string[]> pidPath = new Dictionary<int, string[]>(); static readonly HashSet<int> livePids = new HashSet<int>();
        // 1 Jan 2027: from the file's signature, not from the company name written in it. signer: "" none, null couldn't be read. Red only when
        // the file neither is signed nor says who made it
        internal static bool Unsigned(string signer, bool noName, out string said)
        {
            said = signer == "" ? noName ? " Its file isn't signed, and doesn't say who made it." : " Its file isn't signed by a publisher." : ""; return signer == "" && noName;
        }
        // a big upload you didn't start (not during a call): flagged with the programs that were connected
        static int busySec; static DateTime upWarned = DateTime.MinValue; static bool dirty;   /* dirty: seen/night changed but not saved yet (guarded by k) */
        public static void Upload(Monitor m, double upMbps, bool call)
        {
            if (!Cfg.Watch) return;
            busySec = !double.IsNaN(upMbps) && upMbps > 5 && !call ? busySec + 1 : 0;
            if (busySec >= 60 && Clock.Since(upWarned).TotalMinutes > 30)   /* 20 Dec: >= - an upload that began during the 30-minute quiet was never flagged */
            {
                upWarned = DateTime.UtcNow;
                // bug-hunt ML-41: the programs holding the most connections to the internet - busy CPU isn't uploading
                string who;
                try { who = string.Join(", ", m.Connections(false).Where(c => c.State == "ESTABLISHED" && IsPublic(c.RemoteIp) && !string.IsNullOrEmpty(c.Proc)).GroupBy(c => c.Proc, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(3).Select(g => g.Key)); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; who = ""; }
                if (who == "") who = "(couldn't tell)";
                Add(1, "Upload", "upload|" + DateTime.Now.ToString("yyyyMMddHH", CultureInfo.InvariantCulture), "Your PC uploaded over 5 Mb/s for a minute", "Online then: " + who + ". Backups and OneDrive do this. If you didn't expect it, Live capture shows which program it is.", "", "live");
            }
        }
        public static bool IsPublic(string ip)
        {
            IPAddress a; if (string.IsNullOrEmpty(ip) || !IPAddress.TryParse(ip, out a)) return false;
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && a.IsIPv4MappedToIPv6) a = a.MapToIPv4();   /* ::ffff:192.168.1.1 is 192.168.1.1 */
            if (IPAddress.IsLoopback(a) || a.Equals(IPAddress.IPv6Any) || a.Equals(IPAddress.IPv6None)) return false;
            var b = a.GetAddressBytes();
            if (b.Length == 4) return !(b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] < 128) || b[0] >= 224 || b[0] == 0);
            return !(a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || (b[0] & 0xfe) == 0xfc);
        }
    }

    // ================================================================== new device on your network (from the ARP table - nothing is scanned)
    static class Devices
    {
        static Dictionary<string, HashSet<string>> known; static readonly object k = new object();
        public static readonly List<string[]> Joined = new List<string[]>();   /* { when, network, ip, mac, note } */
        public static DateTime QuietUntil = DateTime.MinValue;   /* after a ping sweep: learn what it found, without "new device" alerts */
        static Dictionary<string, DateTime> netSince;
        // Every new device is listed (What changed) and in Devices on this network - never announced.
        public static void Forget() { lock (k) { known = null; netSince = null; Store.Delete("devices.txt"); Store.Delete("device-nets.txt"); } }
        public static void Check(Monitor m)
        {
            // bug-hunt ML-83: the device lists are history too - History off deletes them (like air.txt), and they never grow without end
            if (!Cfg.History) { Picks.TidyInventory(true); lock (k) { known = null; netSince = null; try { foreach (var f in new[] { "devices.txt", "device-nets.txt" }) if (System.IO.File.Exists(Store.PathOf(f))) System.IO.File.Delete(Store.PathOf(f)); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("inventory clear: " + e.Message); } } return; }
            string key = Brain.NetKey, label = Brain.NetLabel; if (key == "" || key == "offline") return;
            List<Arp.Entry> table; try { table = Arp.Table(); } catch { return; }
            string gw; bool vpn; lock (m.L) { gw = m.Gateway; vpn = m.VpnUp; }
            table = Arp.OnNet(table, gw); try { Picks.SeeDevices(key, table, gw); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("inventory: " + e.Message); }
            lock (k)
            {
                if (known == null) { known = new Dictionary<string, HashSet<string>>(); foreach (var r in Store.Read("devices.txt", 40000))   /* 40 networks x 1,000: all of what it may write */ { HashSet<string> s; if (!known.TryGetValue(r[0], out s)) known[r[0]] = s = new HashSet<string>(); s.Add(r[1]); } }
                if (netSince == null) { netSince = new Dictionary<string, DateTime>(); foreach (var r in Store.Read("device-nets.txt")) { DateTime t; if (r.Length > 1 && DateTime.TryParse(r[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) netSince[r[0]] = t; } }
                HashSet<string> set; bool first = !known.TryGetValue(key, out set); if (first) known[key] = set = new HashSet<string>();
                DateTime since; if (!netSince.TryGetValue(key, out since)) { since = DateTime.Now; netSince[key] = since; Store.Write("device-nets.txt", netSince.Select(kv => new[] { kv.Key, kv.Value.ToString("o", CultureInfo.InvariantCulture) }).ToList()); }
                bool quiet = first || DateTime.UtcNow < QuietUntil || (DateTime.Now - since).TotalHours < 24;   /* learning: the first day on a network, and after a ping sweep */
                bool changed = false; int newHere = 0;
                foreach (var e in table.Where(x => x.Dynamic && x.Ip != gw))
                {
                    if (!set.Add(e.Mac)) continue;
                    changed = true;
                    if (first) continue;   /* the first visit to a network is its baseline, not a list of "new" devices */
                    if (++newHere > 10) continue;   /* after a sweep: ten listed, the rest counted below */
                    // always listed in What changed and on the timeline; the learning period only holds back the pop-up
                    bool rnd = Arp.Randomised(e.Mac);
                    string note = rnd ? "uses a private (random) hardware address - phones and laptops change it, so it may not be new" : "hardware address " + e.Mac;
                    if (quiet) note += " · learning this network (no alert)";
                    lock (Joined) { Joined.Insert(0, new[] { DateTime.Now.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture), label, e.Ip, e.Mac, note }); if (Joined.Count > 30) Joined.RemoveAt(Joined.Count - 1); }
                    m.Events.Add(3, "lan", "New on " + label + ": " + e.Ip + " (" + note + ")");
                }
                if (newHere > 10) m.Events.Add(3, "lan", (newHere - 10) + " more devices seen for the first time on " + label + " (after a sweep, or a busy network)");
                // at most 40 networks (the ones met longest ago go) and 1,000 addresses each (private, random addresses go first)
                foreach (var old in netSince.Where(kv => kv.Key != key).OrderByDescending(kv => kv.Value).Skip(39).Select(kv => kv.Key).ToList()) { netSince.Remove(old); known.Remove(old); changed = true; }   /* 19 Dec (H1-44): 39 others + this one = 40 */
                if (set.Count > 1000) { set.RemoveWhere(Arp.Randomised); if (set.Count > 1000) { var live = new HashSet<string>(table.Select(x => x.Mac)); set.RemoveWhere(x => !live.Contains(x)); } if (set.Count > 1000) { var keep = new HashSet<string>(set.Take(1000)); set.RemoveWhere(x => !keep.Contains(x)); } changed = true; }   /* round 6 H6-L9: over 1,000 - the devices here now stay known; never "the whole LAN is new" */
                if (changed) Store.Write("device-nets.txt", netSince.Select(kv => new[] { kv.Key, kv.Value.ToString("o", CultureInfo.InvariantCulture) }).ToList());
                if (changed) Store.Write("devices.txt", known.SelectMany(kv => kv.Value.Select(mac => new[] { kv.Key, mac })).ToList());
            }
            // no pop-up for a new device, ever (16 Nov): on a busy network it would be a storm - they are listed in What changed
        }
    }

    // ================================================================== watch a pinned destination all day (opt-in)
    static class Pinned
    {
        public static readonly Ring Ms = new Ring(2880);   /* 24 h at one ping per 30 s (NaN = no answer) */
        public static volatile string Host = ""; public static volatile bool Unresolved; static DateTime last = DateTime.MinValue; static volatile bool busy;
        public static void Tick()
        {
            string pin; lock (Cfg.Pins) pin = Cfg.Pins.FirstOrDefault();   /* bug-hunt L-52: under the lock the list's comment asks for */
            if (!Cfg.PinWatch || pin == null) { Host = ""; return; }
            if ((Clock.Mono - last).TotalSeconds < 30 || busy) return;
            last = Clock.Mono; busy = true; string h; int port; bool tls; string err;
            if (!DestCheck.Parse(pin, out h, out port, out tls, out err)) { busy = false; return; }
            if (h != Host) { Host = h; Ms.Clear(); }   /* bug-hunt L-53: a new destination starts a new day's line */
            Task.Factory.StartNew(() =>
            {
                try
                {   /* 19 Dec (T169-2): a name that doesn't resolve isn't a lost ping - said on the card, nothing filed */
                    System.Net.IPAddress ip0; bool lit = System.Net.IPAddress.TryParse(h, out ip0);
                    if (!lit && Resolve.Addresses(h, 3000).Length == 0) { Unresolved = true; return; }
                    Unresolved = false; Ms.Add(Monitor.PingMs(h));
                }
                finally { busy = false; }
            });
        }
    }

    // ================================================================== a crash leaves a note; the next start offers to report it
    static class Crash
    {
        public static string FilePath { get { return Path.Combine(Program.WriteDir, "AdeeboMeter-crash.txt"); } }
        public static void Write(object ex)
        {
            try { File.WriteAllText(FilePath, "AdeeboMeter " + Program.Version + " crashed " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\r\nWindows " + Environment.OSVersion.Version + ", CLR " + Environment.Version + "\r\n\r\n" + Clean(Convert.ToString(ex, CultureInfo.InvariantCulture))); }
            catch { }
        }
        // the report never carries your user name or folders
        public static string Clean(string s)
        {
            if (s == null) return "";
            string user = Environment.UserName, home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) s = s.Replace(home, "\u0004");   /* 19 Dec (T124-2): a placeholder no username can match; written as %USERPROFILE% at the end */
            if (!string.IsNullOrEmpty(user) && user.Length > 2) s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![A-Za-z0-9])" + System.Text.RegularExpressions.Regex.Escape(user) + @"(?![A-Za-z0-9])", "<user>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);   /* bug-hunt L-54: the name as a word, not inside others */
            // any other folder (D:\Clients\..., a share, OneDrive): only the file's own name is kept
            // (folder names with spaces too: everything up to the last backslash on the line, stopping only at a quote or a colon)
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![A-Za-z])([A-Za-z]:\\|\\\\|\u0004\\)[^""'<>|:*?\r\n]*\\", "<folder>\\");
            s = s.Replace("\u0004", "%USERPROFILE%");
            return s.Length > 6000 ? s.Substring(0, 6000) : s;
        }
        // only AdeeboMeter's own pages (the website, the source on GitHub) and Adeeb's PayPal donation link ever open
        static readonly char[] Slash = { '/' };
        static readonly string[] Donations = { "5CAD", "10CAD", "20CAD", "50CAD" };
        public static bool Allowed(string url)
        {
            // parsed, then host and path compared exactly - "AdeeboMeterEvil" or "AdeeboMeter@evil" never pass a prefix test
            Uri u; if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out u) || u.Scheme != Uri.UriSchemeHttps || u.UserInfo != "" || !u.IsDefaultPort) return false;
            var seg = u.AbsolutePath.Split(Slash, StringSplitOptions.RemoveEmptyEntries);
            string host = u.Host.ToLowerInvariant();
            if (host == "github.com") return seg.Length >= 2 && seg[0] == "adeeb111" && string.Equals(seg[1], "AdeeboMeter", StringComparison.OrdinalIgnoreCase);
            if (host == "adeeb111.github.io") return seg.Length >= 1 && seg[0] == "AdeeboMeter";
            if (MarketData.Providers.Any(p => p[2] == url)) return true;   /* the three "Get a free key" pages, each address exactly */
            if (host == "adeebometer.com" || host == "www.adeebometer.com") return true;   /* our own website */
            if (host == "www.bbc.co.uk" || host == "www.bbc.com") return seg.Length >= 1 && seg[0] == "sport";   /* AM-CG-271: BBC Sport stories on the Scores page, nothing else at the BBC */
            if (host == "paypal.me") return u.Query == "" && u.Fragment == "" && seg.Length >= 1 && seg[0] == "adeeb1111" && (seg.Length == 1 || (seg.Length == 2 && Array.IndexOf(Donations, seg[1]) >= 0));   /* exactly the five buttons */
            return false;
        }
        public static void OpenUrl(string url)
        {
            if (!Allowed(url)) return;   /* only our own pages */
            try { using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { } } catch (Exception e) { Program.Log("open: " + e.Message); }
        }
    }
}
