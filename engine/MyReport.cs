// AdeeboMeter's engine - what this machine says of itself in My Machines: the answers it gives anyway, put together. Nothing is measured for it.
// What a machine doesn't have stays out: a Pi sends heat, fan, volts, watts, its card and its sensors; a plain PC only what it has.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    static partial class Mcp
    {
        static List<object> Rs(object d, string k) { return Report1.L(d, k); }
        internal static Dictionary<string, object> MyReport(Engine m)
        {
            var host = Host.Now; var b = m.Body ?? new Body(); var feel = Feels(b); var need = Needs(host); var vit = Inside.Now(); var net = m.Latest; Func<object, string, double> N0 = Report1.N; Func<object, string, string> S = Report1.S;
            // the worst first: the device's own words, and the network's
            var wrong = Rs(need, "wrong").Concat(Rs(feel, "wrong")).Select(w => Tuple.Create((int)N0(w, "level"), S(w, "what"))).Where(w => w.Item2 != "" && (w.Item1 == 1 || w.Item1 == 2)).ToList(); if (!net.Waiting && (net.Lv == 1 || net.Lv == 2) && net.Head != "") wrong.Add(Tuple.Create(net.Lv, net.Head));
            wrong = wrong.GroupBy(w => w.Item2).Select(g => g.First()).OrderByDescending(w => w.Item1).ToList(); bool known = N0(feel, "level") < 3; int lv = wrong.Count > 0 ? wrong[0].Item1 : known ? 0 : 3;
            string head = wrong.Count > 0 ? wrong[0].Item2 : known ? "Everything is fine." : "It has only just started.", line = wrong.Count > 1 ? wrong[1].Item2 + (wrong.Count > 2 ? " And " + (wrong.Count - 2).ToString(C) + " more." : "") : "";
            var bars = new List<object>(); Action<string, double, string, int> bar = (n, p, s, l) => { if (!double.IsNaN(p)) bars.Add(Report1.Bar(n, p, s, l)); }; Func<string, int> of = kind => { var w = Rs(feel, "wrong").FirstOrDefault(z => S(z, "kind") == kind); return w == null ? 0 : (int)N0(w, "level"); }; Func<double, string> pc = v => v.ToString("0", C) + "%";
            bar("Processor", b.Cpu, pc(b.Cpu), 0); bar("Memory", b.MemPct, pc(b.MemPct), of("memory")); var root = host.Rooms.FirstOrDefault(r => r.At == "/") ?? host.Rooms.FirstOrDefault(); bool card = Rs(vit, "readings").Count > 0 && S(vit, "drive_is").StartsWith("SD", StringComparison.Ordinal); if (root != null && root.Gb > 0) { double u = 100 * (1 - root.FreeGb / root.Gb); bar(card ? "SD card" : "Disk", u, pc(u), root.Lv); }
            if (!double.IsNaN(b.Heat)) bar("Heat", b.Heat, b.Heat.ToString("0", C) + " °C", of("heat")); double ms = net.Waiting ? double.NaN : m.NetPing.Avg(5); if (!double.IsNaN(ms)) bar("Internet", Math.Min(100, ms / 2), ms.ToString("0", C) + " ms", net.Path[4] < 3 ? net.Path[4] : 0);
            var more = new List<object>(); Action<string, List<object>> group = (n, r) => { r = r.Where(x => ((string)((List<object>)x)[1]) != "").ToList(); if (r.Count > 0) more.Add(Report1.Group(n, r)); };
            group("Heat, power and speed", Rs(vit, "readings").Select(v => (object)Report1.Row(Up1(S(v, "what")), S(v, "says") + (!double.IsNaN(N0(v, "usual")) && Report1.Get(v, "unusual") as bool? == true ? ", not as usual" : ""), Report1.Get(v, "unusual") as bool? == true ? 1 : 3)).ToList());
            if (Cfg.Deep && Cfg.Sensors && Monitor.TryEnter(reading, 5000)) try { group("Sensors", Rs(Senses.Tell(), "sensors").Select(s => (object)Report1.Row(Up1(S(s, "what")) + (S(s, "sensor") == "" ? "" : ", " + S(s, "sensor")), S(s, "says") + (S(s, "goes") == "rising" || S(s, "goes") == "falling" ? ", " + S(s, "goes") : "") + (double.IsNaN(N0(s, "least_24h")) ? "" : " (24 h: " + N0(s, "least_24h").ToString("0.#", C) + " to " + N0(s, "most_24h").ToString("0.#", C) + ")"), Report1.Get(s, "unusual") as bool? == true ? 1 : 3)).ToList()); } finally { Monitor.Exit(reading); }
            group("Drives", host.Rooms.Where(r => r.Gb > 0).OrderByDescending(r => r.Gb).Take(12).Select(r => (object)Report1.Row(r.At, Host.Size(r.FreeGb) + " free of " + Host.Size(r.Gb) + (double.IsNaN(r.FullIn) ? "" : ", full in about " + Math.Max(1, Math.Round(r.FullIn)).ToString("0", C) + " days"), r.Lv == 1 || r.Lv == 2 ? r.Lv : 3)).ToList());
            var sv = new List<object>(); if (host.Failed != null) { sv.Add(Report1.Row("Services", host.Services.ToString(C) + " watched, " + (host.Failed.Count == 0 ? "none failed" : host.Failed.Count.ToString(C) + " failed"), host.Failed.Count > 0 ? 2 : 0)); foreach (var f in host.Failed.Take(6)) sv.Add(Report1.Row(f.Name == "" ? f.Id : f.Name, "failed", 2)); foreach (var f in (host.Looping ?? new List<Unit>()).Take(6)) sv.Add(Report1.Row(f.Name == "" ? f.Id : f.Name, "keeps starting again", 2)); }
            if (host.Waiting >= 0) sv.Add(Report1.Row("Updates", host.Waiting == 0 ? "none waiting" : host.Waiting.ToString(C) + " waiting" + (host.Security > 0 ? ", " + host.Security.ToString(C) + " for security" : ""), host.Security > 0 ? 1 : 3)); if (host.Restart == true) sv.Add(Report1.Row("Restart", "needed", 1)); group("Services and updates", sv);
            group("Busiest programs", Rs(Inside.Who(), "programs").OrderByDescending(p => N0(p, "memory_mb")).Take(6).Select(p => (object)Report1.Row(S(p, "name"), (double.IsNaN(N0(p, "processor_pct")) ? "" : N0(p, "processor_pct").ToString("0", C) + "% processor, ") + N0(p, "memory_mb").ToString("0", C) + " MB", Report1.Get(p, "grows") as bool? == true ? 1 : 3)).ToList());
            var home = Home.Tell(); var ar = new List<object>(); int here = Rs(home, "devices").Count(d => Report1.Get(d, "here") as bool? == true); if (here > 0) ar.Add(Report1.Row("Devices at home now", here.ToString(C))); var ad = Report1.Get(home, "ad_blocker"); if (ad != null) ar.Add(Report1.Row(S(ad, "name"), Report1.Get(ad, "answers") as bool? == true ? "answers" : "doesn't answer", Report1.Get(ad, "answers") as bool? == true ? 0 : 2));
            foreach (var c in Rs(home, "containers").Take(12)) ar.Add(Report1.Row("Container " + S(c, "id"), S(c, "main_program") + ", " + N0(c, "memory_mb").ToString("0", C) + " MB")); foreach (var a in Rs(Report1.Get(home, "ai"), "models").Take(6)) ar.Add(Report1.Row(S(a, "name"), Report1.Get(a, "loaded") as bool? == true ? "loaded" : "ready")); foreach (var q in Rs(home, "backups").Take(6)) ar.Add(Report1.Row(S(q, "name"), S(q, "last") == "" ? S(q, "state") : "last " + S(q, "last"))); group("Around it", ar);
            var ab = new List<object> { Report1.Row("Model", b.Model ?? ""), Report1.Row("System", Sys.Name()), Report1.Row("Kernel", host.Kernel ?? ""), Report1.Row("Running for", double.IsNaN(b.UpHours) ? "" : Len(b.UpHours * 60)), Report1.Row("Last start", host.Why ?? "") }; string kind, gw, ssid; lock (m.L) { kind = m.AdapterKind; gw = m.Gateway; ssid = m.Ssid; } ab.Add(Report1.Row("Connection", kind + (ssid != "" ? ", " + ssid : ""))); group("About it", ab);
            // the last days, from what was written down anyway
            var today = DateTime.Today; DateTime from = today.AddDays(1 - Report1.Days), utc = from.ToUniversalTime(); var ev = new List<Ledger.E>(); if (Monitor.TryEnter(reading, 10000)) try { ev = Ledger.After(Ledger.Before(utc)).Where(e => e.Sure && e.T >= from && e.Kind != "verdict" && e.Kind != "cause").ToList(); } finally { Monitor.Exit(reading); } var seen = Runs.Watched(utc, Clocks.Utc());
            var days = Report1.Week(today, d => { DateTime a = d.ToUniversalTime(), z = d.AddDays(1).ToUniversalTime(); return ev.Where(e => e.T.Date == d && (e.Lv == 1 || e.Lv == 2)).Select(e => e.Lv).DefaultIfEmpty(seen.Any(w => w.Key < z && w.Value > a) ? 0 : 3).Max(); });
            var log = ev.Where(e => e.Lv == 1 || e.Lv == 2).OrderByDescending(e => e.Id).Take(6).Select(e => (object)Report1.Map("t", Report1.At(e.Utc), "s", e.Text, "l", (double)e.Lv)).ToList();
            return Report1.Map("name", Report1.Word(Environment.MachineName, 40), "system", Sys.Name(), "kind", (b.Model ?? "").StartsWith("Raspberry Pi", StringComparison.Ordinal) ? "pi" : "linux", "app", "AdeeboMeter " + Program.Version, "at", Report1.At(DateTime.UtcNow), "lv", (double)lv, "head", head, "line", line, "bars", bars, "days", days, "log", log, "more", more);
        }
        static string Up1(string s) { return s == "" ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
    }
}
