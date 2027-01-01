// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "we have a lot of features - use them to do better diagnosis", the diagnosis audit): the evidence the newer
    // features collect, put where the diagnosis already looks - Decide's facts (so knowledge/decide.txt can name them), the
    // upload verdicts (which app is uploading), and the one diagnosis shape every checkup answer carries (confidence and why,
    // when it started, what's affected, what's less likely and why, what couldn't be measured, whether the fix worked).
    // Nothing here measures anything new: it reads what the app already keeps.
    static class Dx
    {
        public static volatile bool InCheckup;   /* a checkup keeps its own diagnosis; its flow steps don't keep theirs */
        // ---------------------------------------------------------------- the uploader
        internal static readonly string[] SyncApps = { "OneDrive", "Dropbox", "GoogleDriveFS", "Google Drive", "googledrivesync", "iCloudDrive", "iCloud", "MEGAsync", "Box", "Backblaze", "bztransmit", "bzserv", "CrashPlan", "Acronis", "Veeam", "Syncthing", "Nextcloud", "pCloud", "Steam", "steamwebhelper", "EpicGamesLauncher", "Battle.net", "qbittorrent", "uTorrent", "BitTorrent", "Transmission", "obs64", "OBS Studio" };
        internal static bool IsSync(string name) { name = name ?? ""; return SyncApps.Any(s => name.StartsWith(s, StringComparison.OrdinalIgnoreCase)); }
        // who is most likely sending right now: an open sync / backup / streaming app with connections first, then the program holding the most
        // connections - said as "likely" (Windows doesn't give per-app bytes a second without admin)
        public static string Uploader(Monitor m)
        {
            if (m == null) return "";
            try
            {
                List<string> open; lock (m.L) open = m.Apps.Where(a => a.Name != null).Select(a => a.Name).ToList();
                var conns = m.Connections(false).Where(c => !string.IsNullOrEmpty(c.Proc)).GroupBy(c => c.Proc, StringComparer.OrdinalIgnoreCase).Select(g => Tuple.Create(g.Key, g.Count())).OrderByDescending(t => t.Item2).ToList();
                Func<string, int> held = n => conns.Where(t => t.Item1.StartsWith(n, StringComparison.OrdinalIgnoreCase) || n.StartsWith(t.Item1, StringComparison.OrdinalIgnoreCase)).Sum(t => t.Item2);
                var sync = open.Where(IsSync).Distinct(StringComparer.OrdinalIgnoreCase).Select(n => Tuple.Create(n, held(n))).Where(t => t.Item2 > 0).OrderByDescending(t => t.Item2).FirstOrDefault();
                if (sync != null) return sync.Item1;   /* only one with open connections - an idle sync app isn't evidence */
                var top = conns.FirstOrDefault(t => t.Item1 != "AdeeboMeter" && t.Item1 != "System" && t.Item2 >= 6);
                return top != null ? top.Item1 : "";
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("dx uploader: " + e.Message); return ""; }
        }
        public static string PauseWords(Monitor m) { string u = Uploader(m); return u != "" ? "Pause " + u + " (the likely uploader)" : "Pause OneDrive, a backup or the big upload"; }

        // ---------------------------------------------------------------- facts for knowledge/decide.txt
        // gpu_mem_full gpu_holder gpu_hot gpu_maxed gpu_reset_recent driver_time fw_limit mem_grower ram_slow hw_errors uploader
        // ai_on_cpu ai_slower single_channel screen_slow - each only when its evidence was read (absent = not known, never "fine")
        public static void AddFacts(Dictionary<string, string> f, Monitor m)
        {
            Try(() =>
            {
                var g = GpuNow.Within(120); if (g == null || !g.Real) return;
                if (!g.Integrated && g.MemPct() >= Limits.GpuMemFull && !(g.SharedUsedMb < 1024))   /* games and AI models fill it on purpose: it's short when programs had to move into the PC's own memory (as PcRecord.GpuShort) */
                    f["gpu_mem_full"] = GpuNow.Gb(g.DedUsedMb) + " of " + GpuNow.Gb(g.DedTotalMb);
                string front = GameFinder.Front(); var big = g.Apps.FirstOrDefault(a => a.DedMb >= 1024 && !IsGame(a.Name) && !IsRunner(a.Name) && !string.Equals(a.Name, front, StringComparison.OrdinalIgnoreCase)); if (big != null) f["gpu_holder"] = big.Name + " " + GpuNow.Gb(big.DedMb);
                if (g.Hot()) f["gpu_hot"] = double.IsNaN(g.TempC) ? "held back by heat" : Math.Round(g.TempC).ToString(CultureInfo.InvariantCulture) + "°C";
                if (g.Busy >= 97) f["gpu_maxed"] = Math.Round(g.Busy).ToString(CultureInfo.InvariantCulture) + "%";
            });
            Try(() =>
            {
                var e = HwErrors.Get(); if (e == null || !e.Read) return;
                var r = e.When.FirstOrDefault(w => w.Item2 == "gpureset" && (DateTime.Now - w.Item1).TotalHours <= 24); if (r != null) f["gpu_reset_recent"] = r.Item1.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture);
                int n = Math.Max(0, e.Whea) + Math.Max(0, e.BlueScreens); if (n > 0) f["hw_errors"] = (e.BlueScreens > 0 ? e.BlueScreens + " blue screen" + (e.BlueScreens == 1 ? "" : "s") : "") + (e.BlueScreens > 0 && e.Whea > 0 ? ", " : "") + (e.Whea > 0 ? e.Whea + " hardware error" + (e.Whea == 1 ? "" : "s") : "") + " in 30 days";
            });
            Try(() =>
            {
                var pts = PcRecord.Last(120); if (pts.Count < 3) return;
                var d = pts.Where(p => !double.IsNaN(p.Dpc)).Select(p => p.Dpc).ToList(); if (d.Count >= 3 && d.Average() >= Limits.DriverAmber) f["driver_time"] = d.Average().ToString("0.#", CultureInfo.InvariantCulture) + "%";
                var l = pts.Where(p => p.Cpu > 50 && !double.IsNaN(p.Limit) && p.Limit > 0 && !(p.Perf > 100)).Select(p => p.Limit).ToList(); if (l.Count >= 3 && l.Average() < Limits.FwLimit) f["fw_limit"] = Math.Round(100 - l.Average()).ToString(CultureInfo.InvariantCulture) + "%";   /* the counter is the speed allowed (100 = none held back) */
            });
            Try(() =>
            {
                var hs = HwSpecs.Get(); var slow = hs.Rams.FirstOrDefault(r => !r.MtsGuessed && r.RatedMts > 0 && r.Mts > 0 && r.Mts + 100 < r.RatedMts);
                if (slow != null) f["ram_slow"] = slow.Mts.ToString("#,0", CultureInfo.InvariantCulture) + " of " + slow.RatedMts.ToString("#,0", CultureInfo.InvariantCulture) + " MT/s";
                if (hs.Channels == 1 && !hs.Soldered && hs.RamSticks >= 1) f["single_channel"] = hs.RamSticks + " stick" + (hs.RamSticks == 1 ? "" : "s");   /* 21 Dec: a ceiling, never the lead for a sudden slowdown */
            });
            Try(() => { var hf = HwLive.FactsNow; if (hf == null) return; var sc = hf.Screens.FirstOrDefault(z => z.Hz > 0 && z.MaxHz > z.Hz + 5); if (sc != null) f["screen_slow"] = sc.Name + " at " + sc.Hz + " of " + sc.MaxHz + " Hz"; });
            Try(() => { var g = AppTrack.Grower(); if (g != null) f["mem_grower"] = g; });
            Try(() => { string u = Uploader(m); if (u != "") f["uploader"] = u; double up = m.Up.Avg(10); if (Situation.Queues(SituationNow.Of(m)) /* 1 Jan 2027: sending 2.5 Mbps in a call isn't a full line - the delay has to be up now */) f["uploading_now"] = up.ToString("0.0", CultureInfo.CurrentCulture) + " Mbps"; });   /* 22 Dec: a sync app that is only connected isn't filling the line */
            Try(() => { if (Cfg.AiLook) { double oc = AgentLab.OnCpu(); if (!double.IsNaN(oc) && oc >= 20) f["ai_on_cpu"] = Math.Round(oc).ToString(CultureInfo.InvariantCulture) + "%"; } });
            Try(() => { string s = AgentLab.Slower(); if (s != "") f["ai_slower"] = s; });
            Try(() => Sequence(f, Ledger.Events(DateTime.Now.AddDays(-7))));
        }
        // the order things happened in (7 days of History): Wi-Fi drops that started after a network driver update, and a VPN that
        // fell right after the Wi-Fi did (the VPN isn't the cause then) - "wifi_after_driver", "vpn_after_wifi"
        internal static void Sequence(Dictionary<string, string> f, List<Ledger.E> ev)
        {
            Func<Ledger.E, bool> drop = e => e.Kind == "wifi" && e.Lv == 2;
            var drv = ev.Where(e => e.Text.StartsWith("Driver updated:", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(e.Text, "Wi-?Fi|Wireless|WLAN|802\\.11|Killer|AX2\\d\\d|BE2\\d\\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).OrderByDescending(e => e.T).FirstOrDefault();
            if (drv != null)
            {
                double daysAfter = Math.Max(0.5, (DateTime.Now - drv.T).TotalDays), daysBefore = Math.Max(0.5, 7 - daysAfter);
                int after = ev.Count(e => drop(e) && e.T > drv.T), before = ev.Count(e => drop(e) && e.T < drv.T);
                if (after >= 3 && after / daysAfter >= 2 * Math.Max(0.3, before / daysBefore)) f["wifi_after_driver"] = drv.Text.Substring("Driver updated:".Length).Trim() + " (" + drv.T.ToString(Draw.Loc("d MMM"), CultureInfo.CurrentCulture) + ") - " + after + " Wi-Fi drops since";
            }
            var vd = ev.Where(e => e.Kind == "vpn" && (e.Lv == 1 || e.Lv == 2) && (DateTime.Now - e.T).TotalHours <= 24).ToList();
            int follow = vd.Count(v => ev.Any(w => drop(w) && w.T <= v.T && (v.T - w.T).TotalSeconds <= 90));
            if (vd.Count > 0 && follow * 2 >= vd.Count) f["vpn_after_wifi"] = follow + " of " + vd.Count;
        }
        // the model runner is what the AI checkup is about and the game is what the game checkup is about - neither "holds" the card from them
        internal static bool IsRunner(string proc) { proc = proc ?? ""; return new[] { "ollama", "llama", "lmstudio", "lm studio", "lms", "koboldcpp" }.Any(x => proc.StartsWith(x, StringComparison.OrdinalIgnoreCase)); }
        static bool IsGame(string proc) { return Games.All.Any(g => g.Exes.Any(x => proc.StartsWith(x, StringComparison.OrdinalIgnoreCase))); }
        static void Try(Action a) { try { a(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("dx facts: " + e.Message); } }

        // is an incident of these kinds about this area? The network's areas with the network's kinds, the PC's with the PC's
        static readonly string[] NetKinds = { "inet", "gw", "wifi", "dns", "net", "vpn", "base", "lan", "call", "route", "stream", "site", "slow" }, NetAreas = { "Network", "Wi-Fi", "Connection", "Call quality", "Router", "VPN", "Site", "Web", "Names", "Proxy", "Game" };
        internal static bool SameSide(string area, string kinds) { bool net = NetAreas.Contains(area); return (kinds ?? "").Split(',').Where(z => z != "").Any(z => NetKinds.Contains(z) == net); }
        // what running it again says: improved (something is fixed and nothing new is wrong), mixed (both), worse (only new trouble), unchanged, pending (first run)
        internal static string Verified(int lv, string since)
        {
            bool isFixed = since.Contains(L.T("fixed") + ":"), isNew = since.Contains(L.T("new") + ":"), still = since.Contains(L.T("still there") + ":");
            if (isFixed) return isNew ? "mixed" : "improved"; if (lv != 1 && lv != 2) return "none"; return since == "" ? "pending" : isNew && !still ? "worse" : "unchanged";
        }
        // ---------------------------------------------------------------- the one diagnosis shape (on Checkups.Verdict)
        // confirmed: a rule led and a direct test run in this checkup is what it matched (not kept facts or other rows); likely: a rule or >= 2 measured findings and the competing areas
        // measured clear; possible: one finding, or the competitors weren't measured; insufficient: nothing that matters was read
        public static void Shape(Checkups.Verdict v, Monitor m)
        {
            int bad = v.All.Count(x => x.Lv == 1 || x.Lv == 2), fine = v.Areas.Count(a => a.Lv == 0), unknown = v.Areas.Count(a => a.Lv == 3);
            int same = v.HeadArea == "" ? bad : v.All.Count(x => (x.Lv == 1 || x.Lv == 2) && x.Area == v.HeadArea);   /* 22 Dec: a slow disk and a lost packet don't support each other */
            if (v.Areas.Count > 0 && bad == 0 && (fine == 0 || v.Lv == 3)) { v.Confidence = "insufficient"; v.Basis = "nothing that matters could be read" + (v.Missing.Count > 0 ? " (" + string.Join(", ", v.Missing.Take(3)) + ")" : ""); }
            else if (v.Lv == 0) { v.Confidence = unknown == 0 ? "likely" : "possible"; v.Basis = fine + " area" + (fine == 1 ? "" : "s") + " measured fine" + (unknown > 0 ? ", " + unknown + " not measured" : ""); }
            else if (v.Led && v.LedTested && fine >= 1) { v.Confidence = "confirmed"; v.Basis = "a rule matched what a test in this checkup measured, and " + fine + " other area" + (fine == 1 ? " was" : "s were") + " measured fine"; }
            else if ((v.Led || same >= 2) && fine >= 1) { v.Confidence = "likely"; v.Basis = same + " finding" + (same == 1 ? "" : "s") + " point the same way, and " + fine + " other area" + (fine == 1 ? " was" : "s were") + " measured fine"; }
            else { v.Confidence = "possible"; v.Basis = same <= 1 ? "one finding" : same + " findings"; v.Basis += fine == 0 ? ", and the other causes weren't measured clear" : ""; }
            foreach (var a in v.Areas.Where(a => a.Lv == 0)) v.Against.Add(a.Name + ": " + (a.Line != "" ? a.Line : "measured fine"));
            try { var inc = Ledger.OpenNow(); var on = v.HeadArea != "" ? new List<string> { v.HeadArea } : v.Areas.Where(a => a.Lv == 1 || a.Lv == 2).Select(a => a.Name).ToList(); if (inc != null && v.Lv >= 1 && on.Any(a => SameSide(a, inc.Kinds))) v.Started = inc.Start;   /* 1 Jan 2027: an open incident about the disk says nothing about when the internet got slow */ } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { foreach (var o in AppTrack.OpenNow().Where(o => o[1] == "game" || o[1] == "call" || o[1] == "ai").Take(4)) v.Affected.Add(o[0]); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            v.Verify = Verified(v.Lv, v.Since);
        }
        // cut by its time limit: what wasn't read, and how to get it (what was read is kept a while and isn't measured twice)
        internal static Dictionary<string, object> ToDict(Checkups.Verdict v, int seconds)
        {
            var d = ToDict(v); if (v.NotRun.Count == 0) return d;
            Within.Say(d, seconds, v.NotRun, "Ask the same again: what was read just now is kept for a while and most of it isn't measured twice. Or run one with run_check (in the Terminal: its name)."); return d;
        }
        public static Dictionary<string, object> ToDict(Checkups.Verdict v)
        {
            return new Dictionary<string, object> {
                { "checkup", v.Id }, { "headline", v.Sentence }, { "level", (double)v.Lv }, { "confidence", v.Confidence }, { "confidence_why", v.Basis },
                { "started", v.Started == DateTime.MinValue ? "" : v.Started.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "affected", v.Affected.Cast<object>().ToList() },
                { "evidence_for", v.Why.Select(f => (object)new Dictionary<string, object> { { "area", f.Area }, { "what", f.Kept && f.Name.EndsWith(" now", StringComparison.Ordinal) ? f.Name.Substring(0, f.Name.Length - 4) + " when last read" : f.Name }, { "value", f.Val }, { "level", (double)f.Lv }, { "source", f.Src }, { "kept_answer", f.Kept }, { "at", f.At == DateTime.MinValue ? "" : f.At.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) } }).ToList() },
                { "less_likely", v.Against.Cast<object>().ToList() }, { "what_to_do", v.Do.Select(d => (object)d.Key).ToList() }, { "also", v.Also },
                { "verification", v.Verify }, { "since_last_time", v.Since }, { "missing_evidence", v.Missing.Cast<object>().ToList() }, { "stopped", v.Stopped },
                { "note", "One diagnosis from what this PC measured and kept - every line names where it came from. confidence: confirmed (a fresh direct test backs a rule), likely, possible, insufficient (key inputs couldn't be read). Run it again after a fix: verification turns improved, unchanged, worse (only new trouble) or mixed." } };
        }
        // a diagnosis is kept in History (and joins the open incident) - kind "diagnosis", never a change and never opening one by itself
        public static void Keep(Checkups.Verdict v)
        {
            if (v == null || v.Stopped || v.Lv == 3) return;
            try { Notes.Log("diagnosis", v.Lv, v.Title + ": " + v.Sentence, v.Confidence + (v.Basis != "" ? " - " + v.Basis : ""), "checkup:" + v.Id); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("dx keep: " + e.Message); }
        }
        public static void KeepFlow(string flow, GuideRun r)
        {
            if (r == null || r.Lv < 1 || r.Lv > 2 || r.Finding == "") return;
            try { Notes.Log("diagnosis", r.Lv, r.Title + ": " + r.Finding, "", "guide:" + flow); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("dx keep flow: " + e.Message); }
        }
        // what was diagnosed lately (kept in History): the "diagnoses" question - read only, nothing is measured
        public static Tuple<bool, string> Kept(Dictionary<string, object> a)
        {
            double w = Memory.Num(a, "window_minutes", 60); w = Math.Max(1, Math.Min(1440, w)); var from = DateTime.Now.AddMinutes(-w);
            var l = Notes.Recent().Where(n => n.Kind == "diagnosis" && n.T >= from).OrderByDescending(n => n.T).Take(30)
                .Select(n => (object)new Dictionary<string, object> { { "time", n.T.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "level", (double)n.Lv }, { "headline", n.Title }, { "confidence", n.Text }, { "from", n.Act } }).ToList();
            var lv = Checkups.LastVerdict; object last = lv != null && lv.At >= from && lv.Confidence != "" ? (object)ToDict(lv) : "";
            return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "window_minutes", w }, { "diagnoses", l }, { "last", last },
                { "note", l.Count == 0 ? "Nothing was diagnosed in this window - diagnose <family> runs one (game, pc, net, nonet, calls, site, update, healthy, ai, all)." : "Each line is a finished checkup or investigation, kept in History; last is the newest checkup in full." } }));
        }
        // a fresh diagnosis for an assistant or the command line: the checkup of that family, in the one shape
        public static Tuple<bool, string> Run(string family, Monitor m, Func<string, string[], Toolkit.Run, List<string[]>> tool)
        {
            string id = CheckupOf(family); if (id == "") return Tuple.Create(false, "No family \"" + family + "\" - one of: " + string.Join(", ", Families.Select(f => f[0])));
            var d = Checkups.Find(id); if (d == null) return Tuple.Create(false, "No checkup " + id);
            if (d.Ask != "" && d.Id == "site") return Tuple.Create(false, "site needs a website - use run_check http, or the Terminal: checkup site example.com");
            var v = Checkups.Run(d, m, "", tool, t => t, null, Within.Off, Within.Diagnose);
            return Tuple.Create(!v.Stopped || v.Sentence != "", Json.Write(ToDict(v, Within.Diagnose)));
        }
        // the families agents and the Terminal ask for, and the checkup each runs
        internal static readonly string[][] Families = {
            new[] { "game", "game" }, new[] { "pc", "slow-pc" }, new[] { "net", "slow-net" }, new[] { "nonet", "no-net" }, new[] { "calls", "calls" }, new[] { "site", "site" },
            new[] { "update", "after-update" }, new[] { "healthy", "healthy" }, new[] { "ai", "ai" }, new[] { "all", "all" } };   /* no stream checkup exists, so no stream family (it errored) */
        public static string CheckupOf(string family)
        {
            family = (family ?? "").Trim().ToLowerInvariant(); var f = Families.FirstOrDefault(x => x[0] == family || x[1] == family);
            return f != null ? f[1] : "";
        }
    }
}
