// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 1 Jan 2027: the whole journey without a window - for the Terminal (journey), a command line and an AI assistant (packet_journey).
    // The same steps as the page (PacketWalk, PacketBits), in English. One check answers every question about it for five minutes
    static class PacketTell
    {
        static readonly object k = new object(); static DestResult kept; static string keptFor = ""; static DateTime keptAt = DateTime.MinValue;
        internal const string Ways = "all steps in short; a step's number, e.g. 14, or a layer, e.g. L2, gives those in full, with the frame bit by bit";

        internal static DestResult Kept(string target) { lock (k) { if (kept != null && (Clock.Mono - keptAt).TotalMinutes >= 5) { kept = null; keptFor = ""; } return kept != null && string.Equals(keptFor, (target ?? "").Trim(), StringComparison.OrdinalIgnoreCase) ? kept : null; } }
        internal static void Keep(string target, DestResult r) { lock (k) { kept = r; keptFor = (target ?? "").Trim(); keptAt = Clock.Mono; } }
        // the kept check, else a new one; null when it didn't finish in time
        internal static DestResult Get(string target, Monitor m)
        {
            var r = Kept(target); if (r != null) return r; r = new DestResult { Input = target };
            if (!Within.Run(Within.Dest, "journey", (stop, step) => DestCheck.Run(target, r, step, m)) || !r.Done) return null; Keep(target, r); return r;
        }
        internal static List<PacketWalk.Step> Steps(DestResult r) { bool was = L.English; L.English = true; try { return r.Net == null ? new List<PacketWalk.Step>() : PacketWalk.Of(r); } finally { L.English = was; } }
        // "" = all in short; "14" = that step; "L2" = the steps on that layer. null: no such step here
        internal static List<int> Pick(List<PacketWalk.Step> s, string which)
        {
            which = (which ?? "").Trim().ToUpperInvariant(); int n; if (which == "" || which == "ALL") return Enumerable.Range(0, s.Count).ToList();
            bool layer = which[0] == 'L'; if (!int.TryParse(layer ? which.Substring(1) : which, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return null;
            var l = Enumerable.Range(0, s.Count).Where(i => layer ? s[i].On == n : i + 1 == n).ToList(); return l.Count == 0 ? null : l;
        }
        internal static bool Full(string which) { which = (which ?? "").Trim(); return which != "" && !which.Equals("all", StringComparison.OrdinalIgnoreCase); }
        internal static string NoStep(List<PacketWalk.Step> s, string which) { return "No step \"" + Draw.Trunc(which, 20) + "\": this journey has steps 1 to " + s.Count + ", on layers " + string.Join(", ", s.Select(z => z.On).Distinct().OrderBy(z => z).Select(z => "L" + z)) + "."; }
        static readonly string[] Who = { "this PC", "access point or switch", "router", "internet", "server" };
        static string Place(int i) { return i >= 0 && i < Who.Length ? Who[i] : ""; }
        static object Tab(PacketWalk.Table t) { return t == null ? null : new Dictionary<string, object> { { "name", t.Name }, { "columns", t.Head.Cast<object>().ToList() }, { "rows", t.Rows.Select(r => (object)r.Cast<object>().ToList()).ToList() }, { "row_used", t.Hit >= 0 ? (object)(double)(t.Hit + 1) : null } }; }
        static List<object> Txt(IEnumerable<string> l) { return l.Cast<object>().ToList(); }

        internal static Dictionary<string, object> Json(DestResult r, string which, out string err)
        {
            var s = Steps(r); var at = Pick(s, which); err = s.Count == 0 ? "This check ended before a packet could be followed: " + (r.Verdict ?? "") : at == null ? NoStep(s, which) : ""; if (err != "") return null; bool full = Full(which);
            return new Dictionary<string, object> {
                { "target", r.Target ?? r.Input }, { "verdict", r.Verdict ?? "" }, { "level", (double)r.Level }, { "measured_at", r.At.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) }, { "steps_in_all", (double)s.Count },
                { "steps", at.Select(i => {
                    var z = s[i]; var o = new Dictionary<string, object> { { "step", (double)(i + 1) }, { "layer", PacketWalk.Osi[z.On] }, { "title", z.Title }, { "why", z.Why } }; if (z.From != z.To) { o["from"] = Place(z.From); o["to"] = Place(z.To); } if (z.Label != "") o["carries"] = z.Label; if (z.Lv == 1 || z.Lv == 2) o["level"] = (double)z.Lv;
                    if (z.Seen.Count > 0) o["read_on_this_pc"] = Txt(z.Seen); if (!full) return (object)o;
                    if (z.Does.Count > 0) o[z.Mine ? "what_happens" : "what_happens_unseen_from_here"] = Txt(z.Does); if (z.Calc.Count > 0) o["worked_out"] = Txt(z.Calc); if (z.T != null) o["table"] = Tab(z.T);
                    if (z.Frame.Count > 0) o["frame"] = z.Frame.Select(f => (object)new Dictionary<string, object> { { "header", f.Name }, { "fields", f.Cells.Select(c => (object)new Dictionary<string, object> { { "name", c.Name }, { "value", c.Val }, { "changed", c.New } }).ToList() }, { "bits", Tab(Bits(z, f, r)) } }).ToList();
                    return (object)o; }).ToList() },
                { "note", (full ? "" : "In short. Ask again with step=14, or step=L2 for a layer, within 5 minutes: nothing is measured again. ") + "read_on_this_pc was read or measured here; what happens past this PC is how networks work, not something seen." } };
        }
        static PacketWalk.Table Bits(PacketWalk.Step z, PacketWalk.Layer f, DestResult r) { return PacketBits.Of(f, r.Net, z.From == PacketWalk.PC || z.To == PacketWalk.PC); }

        // for the Terminal: text and how it is coloured (-1 a heading, 0 plain, 1 quiet, 2 a problem)
        internal static List<KeyValuePair<string, int>> Lines(DestResult r, string which, bool bits, out string err)
        {
            var o = new List<KeyValuePair<string, int>>(); var s = Steps(r); var at = Pick(s, which); err = s.Count == 0 ? "the check ended before a packet could be followed: " + (r.Verdict ?? "") : at == null ? NoStep(s, which) : ""; if (err != "") return o; bool full = Full(which);
            Action<string, int> add = (t, c) => o.Add(new KeyValuePair<string, int>(t, c)); Action<PacketWalk.Table> tab = t => { if (t == null) return; add("    " + t.Name, 1); var w = t.Head.Select((h, c) => Math.Min(44, Math.Max(h.Length, t.Rows.Max(x => c < x.Length ? x[c].Length : 0)))).ToArray(); Func<string[], string> row = x => string.Join("  ", x.Select((v, c) => c < w.Length ? v.PadRight(w[c]) : v)).TrimEnd(); add("      " + row(t.Head), 1); for (int i = 0; i < t.Rows.Count; i++) add((i == t.Hit ? "    > " : "      ") + row(t.Rows[i]), 0); };
            int ch = -1; foreach (int i in at)
            {
                var z = s[i]; if (!full) { if (z.Ch != ch && ch >= 0) add("", 1); ch = z.Ch; add((i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(3) + "  L" + z.On + "  " + z.Title.PadRight(28) + (z.Seen.Count > 0 ? "  " + z.Seen[0] : ""), z.Lv == 2 ? 2 : 0); continue; }
                add((i + 1) + ". " + z.Title + "  (" + PacketWalk.Osi[z.On] + ")", -1); add("  " + z.Why, 0); if (z.From != z.To) add("  " + Place(z.From) + " > " + Place(z.To) + (z.Label != "" ? ": " + z.Label : ""), 1);
                if (z.Seen.Count > 0) { add("  Read on this PC", 1); foreach (var x in z.Seen) add("    " + x, 0); } if (z.Calc.Count > 0) { add("  Worked out from it", 1); foreach (var x in z.Calc) add("    " + x, 0); }
                if (z.Does.Count > 0) { add(z.Mine ? "  What happens" : "  What happens (this PC can't see it)", 1); foreach (var x in z.Does) add("    " + x, 0); } tab(z.T);
                if (z.Frame.Count > 0) { add("  The frame now (* = changed)", 1); string pad = "    "; foreach (var f in z.Frame) { add(pad + f.Name + ": " + string.Join(", ", f.Cells.Select(c => c.Name + " " + c.Val + (c.New ? "*" : ""))), 0); pad += "  "; } if (bits) foreach (var f in z.Frame) tab(Bits(z, f, r)); }
                add("", 1);
            }
            return o;
        }
    }

    // Home's "Run all checks" without a window: start it, see how far it is, stop it, and read what each check last said
    static class AllChecks
    {
        static readonly Dictionary<string, string> names = new Dictionary<string, string> {
            { "disk", "Disk: who, health, space" }, { "pressure", "Memory, disk, heat, drivers" }, { "battery", "Battery health" }, { "drivers", "Drivers, device problems and USB history" }, { "winupdate", "What did Windows Update break?" }, { "crash", "Crashes and hangs (7 days)" }, { "bsod", "Blue screens and sudden restarts (30 days)" }, { "pcsecure", "Is this PC secure? - settings, Windows fixes, apps" }, { "unwanted", "Adware and unwanted programs - the usual signs" }, { "startup", "Start-up apps and boot time" }, { "tidy", "Quick tidy (you do it, I show where)" }, { "fullspeed", "Is this PC running at full speed?" }, { "charger", "Is my charger too weak?" }, { "woke", "What woke this PC?" }, { "browserext", "What can my browser extensions read?" }, { "bluetooth", "My Bluetooth devices" }, { "svcfail", "Services that failed to start (7 days)" }, { "gateway", "Your gateway and failover" }, { "dupip", "Is another device using my address?" }, { "roams", "Wi-Fi roams and drops (24 h)" }, { "clock", "The clock" } };   /* the Toolbox's own titles: read there they would need the window */
        internal static string Title(string id)
        {
            string n; if (names.TryGetValue(id, out n)) return n; if (!id.StartsWith(SoftRun.SecPrefix, StringComparison.Ordinal)) return id;
            var c = Security.All.FirstOrDefault(z => SoftRun.SecPrefix + z.Id == id); return c == null ? id : c.Title;
        }
        internal static Dictionary<string, object> Read()
        {
            bool on = SoftRun.Hand; var l = SoftRun.Ids().Where(id => !id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal)).Select(id => new { Id = id, R = ToolMemory.Latest(id, 7 * 1440) }).ToList();
            return new Dictionary<string, object> { { "running", on }, { "done", on ? (object)(double)SoftRun.HandAt : null }, { "of", on ? (object)(double)SoftRun.HandOf : null }, { "checking_now", on && !SoftRun.Now.StartsWith(PageKeep.Prefix, StringComparison.Ordinal) ? SoftRun.Now : "" },
                { "checks", l.Select(z => new { z.Id, z.R, Lv = z.R == null ? 3 : ToolMemory.Level(z.R) }).OrderBy(z => z.Lv == 2 ? 0 : z.Lv == 1 ? 1 : z.Lv == 0 ? 2 : 3).Select(z => (object)new Dictionary<string, object> { { "id", z.Id }, { "check", Title(z.Id) }, { "level", (double)z.Lv }, { "says", z.R == null ? "not checked in the last 7 days" : ToolMemory.Line(z.R) != "" ? ToolMemory.Line(z.R) : "no clear answer" }, { "checked_at", z.R == null ? "" : z.R.At.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) } }).ToList() },
                { "note", "Level: 0 fine, 1 worth a look, 2 problem, 3 not known. Each answer is that check's last one: see checked_at." } };
        }
        // "" when done; else why not
        internal static string Do(string action)
        {
            if (action == "stop") { if (!SoftRun.Hand) return "Nothing is running."; SoftRun.StopAll(); return ""; } if (action != "start") return "";
            return SoftRun.Hand ? "" : SoftRun.GoAll() ? "" : ToolMemory.Ready ? "A checkup or a repair is running: try again when it is done." : "AdeeboMeter is still starting: try again in a few seconds.";
        }
    }
}
