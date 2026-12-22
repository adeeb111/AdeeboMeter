// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet (5 Dec 2026, Adeeb's go on the blueprint): who this PC talks to, watched only when asked.
// One watcher for the whole app - the My Internet tab and the Live Explorer both read it, neither starts its own.
//   Idle -> Observing -> Done (or Failed). One worker thread at a time, one sample a second, a session number on every
//   published view so a late sample from an old session is dropped. Snapshot = one sample; 30 s / 1 min / 2 min stop on their
//   own; Live runs until Stop. Leaving the section stops it (FullView), unless the Explorer is open.
// What it sees: Windows' TCP table (IPv4 and IPv6, no admin) - the remote address, port and owning app of each connection, at
// the moment of each sample. Short connections between samples can be missed; UDP/QUIC remote ends aren't in the table.
// Countries come from the registries' lists (RirCountry, read on this PC - addresses never leave it): where an address is
// REGISTERED, not where the server stands. Nothing is looked up online. Kept for the next opening (22 Dec): the
// counts per country and app only (PageKeep, "page:mynet") - never an address.
// Bounded: 5,000 connections kept in detail; past that only the per-country and per-app counts grow, and the view says so.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    static class MyNet
    {
        public enum State { Idle, Observing, Done, Failed }
        public const int MaxFlows = 5000, Live = -1;

        sealed class Flow { public string Key, Ip, App, Cc; public int Port; public DateTime First, Last; public int Seen; }

        // what the pages draw - a copy, never the live data
        public sealed class Place { public string Cc; public int Flows, Active; public List<KeyValuePair<string, int>> Apps = new List<KeyValuePair<string, int>>(); public List<string> Ips = new List<string>(); }
        public sealed class AppRow { public string Name; public int Flows, Active, Countries; }
        public sealed class Addr { public string Ip, App, Cc; public int Port, Conns; public bool Open; }   /* one remote address: its busiest app and port */
        public sealed class View
        {
            internal View Copy() { return (View)MemberwiseClone(); }   /* readers keep the one they hold - a change is a new view (20 Dec) */
            public int Gen, Secs, Samples, Unique, Active, Truncated, Unplaced, NoList; public State State; public string Error = "";
            public int Secure, Web, OtherPort, V4, V6;   /* the kept connections by remote port (443 / 80 / the rest) and by address family */
            public List<Addr> Top = new List<Addr>();   /* the busiest remote addresses, up to 8 */
            public DateTime Started, Ended; public double Elapsed, OldElapsed;   /* OldElapsed: how long the look that Old names lasted */ public double Watched { get { return Old != DateTime.MinValue && OldElapsed > 0 ? OldElapsed : Elapsed; } } public DateTime Old = DateTime.MinValue;   /* set: the lists are an earlier look's, from this time - this one has nothing yet */
            public List<Place> Places = new List<Place>(); public List<AppRow> Apps = new List<AppRow>();
            public List<string[]> UnplacedRows = new List<string[]>();   /* ip, app, why */
            public bool Running { get { return State == State.Observing; } }
        }

        static readonly object k = new object();
        static View view = new View { State = State.Idle };
        static int gen; static volatile bool stop; static Thread worker;
        public static volatile int Version;   /* goes up with every published view - pages redraw on a change */

        public static View Current { get { lock (k) return view; } }

        // start a session: secs 0 = one snapshot, 30/60/120 = timed, Live (-1) = until Stop. A running one is stopped first.
        public static void Start(Monitor m, int secs)
        {
            Thread old; int g;
            lock (k) { old = worker; stop = true; g = ++gen; }
            /* 19 Dec (H5-16): never waited for on the window's thread - the old worker sees the new generation and ends by itself; its
               samples are dropped by the generation check, and the country lists are counted per worker (Use/Release) */
            lock (k)
            {
                if (g != gen) return;   /* a newer Start came in while waiting */
                stop = false;
                view = Carry(view, g, secs);
                worker = new Thread(() => Run(m, g, secs)) { IsBackground = true, Name = "my internet", Priority = ThreadPriority.BelowNormal };
                worker.Start();
            }
            Version++;
        }
        public static void Stop() { lock (k) stop = true; }
        // 22 Dec: a new watch keeps the last one's lists on the page, with their time, until its own first sample is in
        internal static View Carry(View was, int g, int secs)
        {
            var v = was.Places.Count > 0 || was.Apps.Count > 0 ? was.Copy() : new View();
            if (v.Apps.Count > 0 || v.Places.Count > 0) v.Old = was.Old != DateTime.MinValue ? was.Old : was.Ended != DateTime.MinValue ? was.Ended : was.Started;
            if (v.Old != DateTime.MinValue) v.OldElapsed = was.OldElapsed > 0 ? was.OldElapsed : was.Elapsed;
            v.Gen = g; v.Secs = secs; v.State = State.Observing; v.Started = DateTime.Now; v.Ended = DateTime.MinValue; v.Elapsed = 0; v.Samples = 0; v.Error = ""; return v;
        }
        // the last kept look, when nothing was watched yet
        internal static void UseKept(View v) { lock (k) { if (view.State != State.Idle) return; v.Gen = gen; v.Old = v.Ended; view = v; } Version++; }
        // forget the session (the page's Clear, and quitting)
        public static void Clear() { lock (k) { stop = true; gen++; view = new View { Gen = gen, State = State.Idle }; } Version++; }   /* the worker gives the country lists back itself (RirCountry.Use / Release) */

        internal static bool Closing(string st) { return st == "TIME_WAIT" || st == "FIN_WAIT1" || st == "FIN_WAIT2" || st == "CLOSE_WAIT" || st == "CLOSING" || st == "LAST_ACK" || st == "CLOSED" || st == "DELETE_TCB"; }
        static void Run(Monitor m, int g, int secs)
        {
            var flows = new Dictionary<string, Flow>(StringComparer.Ordinal); var over = new HashSet<string>(StringComparer.Ordinal);   /* past the cap: counted once each (review 5 Dec - they were counted again every second) */
            var ccFlows = new Dictionary<string, int>(StringComparer.Ordinal); var appFlows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var t0 = Clock.Mono; int samples = 0, truncated = 0; string err = "";
            bool lists = Cfg.WorldCc && RirCountry.Fresh(); if (lists) RirCountry.Use();
            var lastOpen = new HashSet<string>(StringComparer.Ordinal);   /* hunt 19 H1-18/H5-4: what was open in the last good sample - the stopped view keeps it */
            try
            {
                while (true)
                {
                    var tick = Clock.Mono;
                    // hunt 19 H5-9: country lists that land (or are turned off) during a watch apply to it
                    bool want = Cfg.WorldCc && RirCountry.Fresh();
                    if (want != lists)
                    {
                        if (want) RirCountry.Use(); else RirCountry.Release();
                        lists = want; ccFlows.Clear();
                        foreach (var f0 in flows.Values) { f0.Cc = lists ? RirCountry.Country(f0.Ip) : ""; int n0; ccFlows.TryGetValue(f0.Cc, out n0); ccFlows[f0.Cc] = n0 + 1; }
                        if (over.Count > 0) { int n1; ccFlows.TryGetValue("", out n1); ccFlows[""] = n1 + over.Count; }
                    }
                    Dictionary<int, string> names; lock (m.L) names = m.PidNames;
                    List<Conn> now;
                    try { now = Tables.Tcp(false, names); err = ""; }
                    catch (InvalidOperationException e) { now = null; err = e.Message; }
                    if (now != null)
                    {
                        samples++; var stamp = DateTime.Now; HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal), open = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var c in now)
                        {
                            if (!Online.Shareable(c.RemoteIp) || c.State == "LISTEN") continue;
                            string key = c.Proto + "|" + c.RemoteIp + "|" + c.RemotePort + "|" + c.LocalPort + "|" + c.Pid;   /* one connection: the same app reaching the same server again is a new one */
                            if (!seen.Add(key)) continue;
                            if (!Closing(c.State)) open.Add(key);   /* hunt 19 H5-12: TIME_WAIT and the other closing states happened, but aren't open now */
                            Flow f;
                            if (flows.TryGetValue(key, out f)) { f.Last = stamp; f.Seen++; continue; }
                            if (over.Contains(key)) continue;
                            if (flows.Count >= MaxFlows && over.Count >= 200000) continue;   /* 19 Dec (H1-32): both full - can't tell new from seen, so nothing more is counted (never once a second) */
                            string app = AppName(c.Proc), cc = lists ? RirCountry.Country(c.RemoteIp) : "";
                            int n; ccFlows.TryGetValue(cc, out n); ccFlows[cc] = n + 1; appFlows.TryGetValue(app, out n); appFlows[app] = n + 1;
                            if (flows.Count >= MaxFlows) { truncated++; if (over.Count < 200000) over.Add(key); continue; }   /* counted above, not kept in detail */
                            flows[key] = new Flow { Key = key, Ip = c.RemoteIp, Port = c.RemotePort, App = app, Cc = cc, First = stamp, Last = stamp, Seen = 1 };
                        }
                        lastOpen = open;
                        Publish(g, secs, flows, open, ccFlows, appFlows, samples, truncated, lists, err, (Clock.Mono - t0).TotalSeconds, false);
                    }
                    else Publish(g, secs, flows, lastOpen, ccFlows, appFlows, samples, truncated, lists, err, (Clock.Mono - t0).TotalSeconds, false);
                    double el = (Clock.Mono - t0).TotalSeconds;
                    if (secs == 0 || (secs > 0 && el >= secs)) break;
                    bool st; lock (k) st = stop || g != gen; if (st) break;
                    int wait = Math.Max(50, 1000 - (int)(Clock.Mono - tick).TotalMilliseconds);
                    for (int w = 0; w < wait; w += 50) { Thread.Sleep(50); lock (k) st = stop || g != gen; if (st) break; }
                    lock (k) st = stop || g != gen; if (st) break;
                }
                Publish(g, secs, flows, lastOpen, ccFlows, appFlows, samples, truncated, lists, err, (Clock.Mono - t0).TotalSeconds, true);
            }
            catch (Exception e)
            {
                if (e is OutOfMemoryException) throw;
                Program.Log("my internet: " + e.Message);
                lock (k) if (g == gen) { var fv = view.Copy(); fv.State = State.Failed; fv.Error = Draw.Trunc(e.Message, 120); view = fv; }
                Version++;
            }
            finally { if (lists) RirCountry.Release(); }
        }

        // the view the pages read: counts per country and app, the unplaced list, active = in the latest sample
        static void Publish(int g, int secs, Dictionary<string, Flow> flows, HashSet<string> active, Dictionary<string, int> ccFlows, Dictionary<string, int> appFlows, int samples, int truncated, bool lists, string err, double elapsed, bool done)
        {
            var v = new View { Gen = g, Secs = secs, Samples = samples, Truncated = truncated, Error = err, Elapsed = elapsed, State = done ? State.Done : State.Observing };
            v.Unique = ccFlows.Values.Sum(); v.Active = active.Count;
            foreach (var grp in flows.Values.Where(f => f.Cc != "").GroupBy(f => f.Cc))
            {
                int all; ccFlows.TryGetValue(grp.Key, out all);
                v.Places.Add(new Place
                {
                    Cc = grp.Key, Flows = Math.Max(all, grp.Count()), Active = grp.Count(f => active.Contains(f.Key)),
                    Apps = grp.GroupBy(f => f.App).Select(a => new KeyValuePair<string, int>(a.Key, a.Count())).OrderByDescending(a => a.Value).Take(6).ToList(),
                    Ips = grp.OrderByDescending(f => f.Last).Select(f => f.Ip).Distinct().Take(12).ToList()
                });
            }
            /* 20 Dec: a country first seen past the 5,000 kept in detail is still a place - its count, without apps or addresses */
            foreach (var cf in ccFlows) if (cf.Key != "" && cf.Value > 0 && !v.Places.Any(p => p.Cc == cf.Key)) v.Places.Add(new Place { Cc = cf.Key, Flows = cf.Value });
            v.Places = v.Places.OrderByDescending(p => p.Flows).ToList();
            // review 5 Dec: one pass over the connections for every app's open-now and countries (it scanned them twice per app, each second)
            var act = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var ctr = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in flows.Values)
            {
                if (active.Contains(f.Key)) { int n; act.TryGetValue(f.App, out n); act[f.App] = n + 1; }
                if (f.Cc != "") { HashSet<string> hs; if (!ctr.TryGetValue(f.App, out hs)) ctr[f.App] = hs = new HashSet<string>(StringComparer.Ordinal); hs.Add(f.Cc); }
            }
            v.Apps = appFlows.OrderByDescending(a => a.Value).Take(40).Select(a =>
            {
                int an; act.TryGetValue(a.Key, out an); HashSet<string> cs; ctr.TryGetValue(a.Key, out cs);
                return new AppRow { Name = a.Key, Flows = a.Value, Active = an, Countries = cs == null ? 0 : cs.Count };
            }).ToList();
            foreach (var f in flows.Values)
            {
                if (f.Port == 443) v.Secure++; else if (f.Port == 80) v.Web++; else v.OtherPort++;
                if (f.Ip.Contains(":")) v.V6++; else v.V4++;
            }
            v.Top = flows.Values.GroupBy(f => f.Ip).Select(a => new Addr
            {
                Ip = a.Key, Conns = a.Count(), Cc = a.First().Cc, Open = a.Any(f => active.Contains(f.Key)),
                App = a.GroupBy(f => f.App).OrderByDescending(z => z.Count()).First().Key,
                Port = a.Where(f => f.App == a.GroupBy(z => z.App).OrderByDescending(z => z.Count()).First().Key).GroupBy(f => f.Port).OrderByDescending(z => z.Count()).First().Key   /* 19 Dec: the port the shown app uses, not another app's */
            }).OrderByDescending(a => a.Conns).ThenByDescending(a => a.Open).ThenBy(a => a.Ip, StringComparer.Ordinal).Take(8).ToList();
            var unplaced = flows.Values.Where(f => f.Cc == "").ToList();
            int unAll; ccFlows.TryGetValue("", out unAll); unAll = Math.Max(unAll, unplaced.Count);   /* the ones past the cap too */
            if (lists) { v.Unplaced = unAll; v.UnplacedRows = unplaced.OrderByDescending(f => f.Last).Take(30).Select(f => new[] { f.Ip, f.App, Unplaceable(f.Ip) }).ToList(); }
            else v.NoList = unAll;
            lock (k)
            {
                if (g != gen) return;   /* an older session's late sample */
                if (samples == 0 && view.Old != DateTime.MinValue) { var o = view.Copy(); o.State = v.State; o.Error = err; o.Elapsed = elapsed; v = o; }   /* no sample yet: the earlier lists stay */
                v.Started = view.Started; v.Ended = done ? DateTime.Now : DateTime.MinValue; view = v;
            }
            Version++;
        }

        // why an address has no country: the registries hand out some blocks without one (anycast pools, reserved space)
        static string Unplaceable(string ip) { return ip.Contains(":") ? "IPv6 block with no country in the registry lists" : "no country in the registry lists"; }

        // the names people know for the common ones (Windows hands over the file name: chrome, msedge, ms-teams)
        static readonly Dictionary<string, string> Nice = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "chrome", "Chrome" }, { "firefox", "Firefox" }, { "msedge", "Edge" }, { "msedgewebview2", "Edge WebView" }, { "brave", "Brave" }, { "opera", "Opera" },
            { "teams", "Teams" }, { "ms-teams", "Teams" }, { "outlook", "Outlook" }, { "olk", "Outlook" }, { "onedrive", "OneDrive" }, { "code", "VS Code" },
            { "slack", "Slack" }, { "zoom", "Zoom" }, { "discord", "Discord" }, { "spotify", "Spotify" }, { "steam", "Steam" }, { "whatsapp", "WhatsApp" }
        };
        public static string AppName(string proc)
        {
            if (string.IsNullOrEmpty(proc)) return "?";
            string p = proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? proc.Substring(0, proc.Length - 4) : proc;
            if (p.Length == 0) return "?";
            string nice; return Nice.TryGetValue(p, out nice) ? nice : p;
        }

        // for the self-test: the per-sample counting without Windows' table
        internal static View TestRun(List<List<Conn>> samples, Func<string, string> country)
        {
            var flows = new Dictionary<string, Flow>(StringComparer.Ordinal); var ccFlows = new Dictionary<string, int>(StringComparer.Ordinal); var appFlows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int truncated = 0, n = 0; HashSet<string> seen = new HashSet<string>(); int g; lock (k) g = ++gen;
            foreach (var now in samples)
            {
                n++; seen = new HashSet<string>(StringComparer.Ordinal); var stamp = DateTime.Now.AddSeconds(n);
                foreach (var c in now)
                {
                    if (!Online.Shareable(c.RemoteIp)) continue;
                    string key = c.Proto + "|" + c.RemoteIp + "|" + c.RemotePort + "|" + c.LocalPort + "|" + c.Pid; if (!seen.Add(key)) continue;
                    Flow f; if (flows.TryGetValue(key, out f)) { f.Last = stamp; f.Seen++; continue; }
                    string app = AppName(c.Proc), cc = country(c.RemoteIp); int x;
                    ccFlows.TryGetValue(cc, out x); ccFlows[cc] = x + 1; appFlows.TryGetValue(app, out x); appFlows[app] = x + 1;
                    if (flows.Count >= MaxFlows) { truncated++; continue; }
                    flows[key] = new Flow { Key = key, Ip = c.RemoteIp, Port = c.RemotePort, App = app, Cc = cc, First = stamp, Last = stamp, Seen = 1 };
                }
            }
            Publish(g, 30, flows, seen, ccFlows, appFlows, n, truncated, true, "", n, true);
            var v = Current; Clear(); return v;
        }
    }
}
