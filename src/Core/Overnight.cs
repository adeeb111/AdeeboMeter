// AdeeboMeter - what an always-on machine of your own (a Pi) saw while you were away: its outages, sensors that fell silent, its own troubles and
// the time it didn't watch. It comes with the report it sends anyway; nothing is measured for it. What nobody saw is said to be not known.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    static class Overnight
    {
        public const int Hours = 72, Most = 30; static readonly CultureInfo C = CultureInfo.InvariantCulture;
        // out: no internet; gap: that machine wasn't watching; quiet: a sensor that didn't answer; note: a trouble in its own words
        static readonly string[] Kinds = { "out", "gap", "quiet", "note" }, Causes = { "router", "line", "vpn", "blocked", "sign_in", "cant_tell" };
        public static Dictionary<string, object> Item(string kind, DateTime from, DateTime to, bool on, int lv, string cause, string name, string says) { return Report1.Map("k", kind, "f", Report1.At(from), "t", to == DateTime.MinValue ? "" : Report1.At(to), "o", on, "l", (double)lv, "c", cause, "n", name, "s", says); }
        // from another machine: known fields only. Null stays null: a machine too old to say is never one where nothing happened
        public static List<object> Clean(object night)
        {
            var l = night as List<object>; if (l == null) return null; var r = new List<object>();
            foreach (var x in l)
            {
                string k = Report1.S(x, "k"), c = Report1.S(x, "c"); DateTime f = Report1.Time(Report1.S(x, "f")), t = Report1.Time(Report1.S(x, "t")); double lv = Report1.N(x, "l"); if (Array.IndexOf(Kinds, k) < 0 || f == DateTime.MinValue || t != DateTime.MinValue && t < f) continue;
                r.Add(Item(k, f, t, Report1.Get(x, "o") as bool? == true, lv == 0 || lv == 1 || lv == 2 ? (int)lv : 3, Array.IndexOf(Causes, c) < 0 ? "" : c, Report1.Word(Report1.S(x, "n"), 60), Report1.Word(Report1.S(x, "s"), 200)));
            }
            return r.Skip(Math.Max(0, r.Count - Most)).ToList();
        }

        public sealed class One { public string Kind = "", Cause = "", Name = "", Says = "", Machine = ""; public DateTime From, To; public bool On, EndKnown; public int Lv; public double Minutes; public List<string> By = new List<string>(); }   /* UTC; Minutes: inside the time that was asked for */
        public sealed class Heard { public string Name = ""; public DateTime Until; public bool Knows; }   /* Until: what it said reaches to here; Knows: its version can tell */
        public sealed class Sum { public DateTime From, To; public List<One> All = new List<One>(); public List<Heard> From1 = new List<Heard>(); public List<string[]> Lines = new List<string[]>(); public int Lv = 3; public bool Whole; }   /* Lines: { level, when, words }. Whole: all of the time was watched by one of them */
        static bool Meet(One a, One b) { return a.From <= b.To.AddMinutes(1) && b.From <= a.To.AddMinutes(1); }
        // machines: as My Machines lists them. Only one that is always on and at home counts; a laptop's café says nothing about the home. me: this one
        public static Sum Read(List<object> machines, DateTime from, DateTime to, string me)
        {
            var r = new Sum { From = from, To = to }; var seen = new List<KeyValuePair<DateTime, DateTime>>();
            foreach (var m in machines ?? new List<object>())
            {
                string id = Report1.S(m, "id"); if (Report1.Get(m, "always") as bool? != true || me != "" && id == me) continue; var l = Report1.Get(m, "night") as List<object>; var at = Report1.Time(Report1.S(m, "at")); var h = new Heard { Name = Report1.S(m, "name"), Until = at, Knows = l != null && at != DateTime.MinValue }; r.From1.Add(h); if (!h.Knows) continue;
                DateTime a = from > at.AddHours(-Hours) ? from : at.AddHours(-Hours), b = at < to ? at : to; if (b <= a) continue; var gaps = new List<One>();
                foreach (var x in l)
                {
                    var o = new One { Kind = Report1.S(x, "k"), Cause = Report1.S(x, "c"), Name = Report1.S(x, "n"), Says = Report1.S(x, "s"), Machine = h.Name, From = Report1.Time(Report1.S(x, "f")), To = Report1.Time(Report1.S(x, "t")), On = Report1.Get(x, "o") as bool? == true, Lv = (int)Report1.N(x, "l") };
                    o.EndKnown = o.To != DateTime.MinValue && !o.On; if (o.On) o.To = at; else if (o.To == DateTime.MinValue) o.To = o.From; if (o.From >= to || o.To < from || o.To == from && o.From < from) continue; o.By.Add(h.Name);
                    o.Minutes = Math.Max(0, ((o.To > to ? to : o.To) - (o.From < from ? from : o.From)).TotalMinutes);
                    if (o.Kind == "gap") gaps.Add(o); var same = o.Kind != "out" ? null : r.All.FirstOrDefault(z => z.Kind == "out" && Meet(z, o)); if (same != null) { if (!same.By.Contains(h.Name)) same.By.Add(h.Name); continue; }   /* the same outage, seen by two: told once, in the first one's words */ r.All.Add(o);
                }
                var t = a; foreach (var g in gaps.OrderBy(z => z.From)) { if (g.From > t) seen.Add(new KeyValuePair<DateTime, DateTime>(t, g.From < b ? g.From : b)); if (g.To > t) t = g.To; } if (b > t) seen.Add(new KeyValuePair<DateTime, DateTime>(t, b));
            }
            var end = from; foreach (var s in seen.OrderBy(z => z.Key)) { if (s.Key > end.AddMinutes(2)) break; if (s.Value > end) end = s.Value; } r.Whole = end >= to.AddMinutes(-2);
            r.All = r.All.OrderBy(o => o.From).ToList(); return r;
        }

        // ---------- in words. T: the language of the window; the terminal and the assistants get English
        public static string Len(double min) { if (min < 1) return "< 1 min"; long m = (long)Math.Round(min); return m < 60 ? m.ToString(C) + " min" : m < 2880 ? (m / 60).ToString(C) + " h" + (m % 60 > 0 ? " " + (m % 60).ToString(C) + " min" : "") : (m / 1440).ToString(C) + " d" + (m % 1440 >= 60 ? " " + (m % 1440 / 60).ToString(C) + " h" : ""); }
        static string Cause(string c) { switch (c) { case "router": return "It was at home: the router or the way to it."; case "line": return "The router was fine: it was the line or the provider."; case "vpn": return "The router was fine: it may have been the VPN."; case "blocked": return "The router answered, but nothing online did."; case "sign_in": return "The network wanted a sign-in first."; default: return "The cause isn't known."; } }
        public static void Say(Sum r, Func<string, string> T)
        {
            bool days = (r.To - r.From).TotalHours > 24; Func<DateTime, string> at = t => t.ToLocalTime().ToString(days ? "ddd HH:mm" : "HH:mm", T == null ? C : CultureInfo.CurrentCulture); T = T ?? (s => s); Func<string, object[], string> F = (s, a) => string.Format(CultureInfo.CurrentCulture, T(s), a);
            r.Lines.Clear(); Action<int, string, string> add = (lv, when, s) => r.Lines.Add(new[] { lv.ToString(C), when, s }); var outs = r.All.Where(o => o.Kind == "out").ToList(); string first = r.From1.Where(h => h.Knows).Select(h => h.Name).FirstOrDefault() ?? "";
            if (outs.Count > 2) { var by = outs.GroupBy(o => o.Cause).ToList(); add(2, at(outs[0].From), F("The internet was out {0} times, {1} in all.", new object[] { outs.Count, Len(outs.Sum(o => o.Minutes)) }) + (by.Count == 1 ? " " + T(Cause(by[0].Key)) : "")); }
            else foreach (var o in outs) add(2, at(o.From), (o.On ? F("The internet is out, {0} so far.", new object[] { Len(o.Minutes) }) : o.EndKnown ? F("The internet was out for {0}.", new object[] { Len((o.To - o.From).TotalMinutes) }) : T("The internet went out. When it came back wasn't seen.")) + " " + T(Cause(o.Cause)));
            foreach (var o in r.All.Where(z => z.Kind == "quiet")) add(o.EndKnown ? 3 : 1, at(o.From), o.EndKnown ? F("The sensor {0} didn't answer for {1}.", new object[] { o.Name, Len((o.To - o.From).TotalMinutes) }) : F("The sensor {0} stopped answering.", new object[] { o.Name }));
            foreach (var o in r.All.Where(z => z.Kind == "note").OrderByDescending(z => z.Lv == 2)) add(o.Lv, at(o.From), (o.Machine == "" ? "" : o.Machine + ": ") + o.Says);
            bool trouble = r.Lines.Any(l => l[0] == "1" || l[0] == "2");
            // what wasn't watched. A machine that lost its power has said so itself
            foreach (var g in r.All.Where(z => z.Kind == "gap" && z.Minutes >= 2 && !r.All.Any(n => n.Kind == "note" && n.Machine == z.Machine && Math.Abs((n.From - z.To).TotalMinutes) <= 3))) add(3, at(g.From), F("{0} didn't watch for {1}.", new object[] { g.Machine, Len(g.Minutes) }));
            foreach (var h in r.From1) if (!h.Knows) add(3, "", h.Until == DateTime.MinValue ? F("{0} hasn't said anything yet.", new object[] { h.Name }) : F("{0} can't tell: AdeeboMeter there needs its update.", new object[] { h.Name })); else if (h.Until < r.To.AddMinutes(-15)) add(3, h.Until < r.From ? "" : at(h.Until), F("Nothing newer from {0}, so the rest isn't known.", new object[] { h.Name }));
            if (r.From1.Count == 0) add(3, "", T("No machine that is always on reports here.")); else if (!trouble && r.From1.Any(h => h.Knows && h.Until > r.From)) r.Lines.Insert(0, new[] { r.Whole ? "0" : "3", "", r.Whole ? F("Nothing went wrong. {0} watched all of it.", new object[] { first }) : T("No trouble in the part that was watched.") });
            r.Lv = trouble ? r.Lines.Where(l => l[0] == "1" || l[0] == "2").Max(l => l[0][0] - '0') : r.Lines.Any(l => l[0] == "0") ? 0 : 3;
        }
        public static string Sentence(Sum r) { return string.Join(" ", r.Lines.Take(5).Select(l => (l[1] == "" ? "" : l[1] + " ") + l[2])) + (r.Lines.Count > 5 ? " And " + (r.Lines.Count - 5).ToString(C) + " more." : ""); }
        // the same answer on the Pi and on the PC. Times are local; a cause only when it was seen
        public static Dictionary<string, object> Tell(Sum r, DateTime now)
        {
            Say(r, null); Func<DateTime, object> at = t => t == DateTime.MinValue ? null : (object)t.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", C);
            return Report1.Map("summary", Sentence(r), "level", (double)r.Lv, "from", at(r.From), "to", at(r.To), "all_of_it_watched", r.Whole,
                "happened", r.All.Where(o => o.Kind != "gap").Select(o => (object)Report1.Map("kind", o.Kind == "out" ? "no_internet" : o.Kind == "quiet" ? "sensor_silent" : "trouble", "start", at(o.From), "end", o.EndKnown && o.Kind != "note" ? at(o.To) : null, "ongoing", o.On, "minutes", o.Kind == "note" || !o.EndKnown && !o.On ? null : Report1.Num((o.To - o.From).TotalMinutes), "cause", o.Kind == "out" ? o.Cause == "" ? "cant_tell" : o.Cause : null, "sensor", o.Kind == "quiet" ? o.Name : null, "level", (double)o.Lv, "what", o.Kind == "note" ? o.Says : null, "seen_by", o.By.Select(z => (object)z).ToList())).ToList(),
                "not_watched", r.All.Where(o => o.Kind == "gap").Select(o => (object)Report1.Map("machine", o.Machine, "from", at(o.From), "to", at(o.To), "minutes", Report1.Num((o.To - o.From).TotalMinutes, 0))).ToList(),
                "heard_from", r.From1.Select(h => (object)Report1.Map("machine", h.Name, "until", h.Knows ? at(h.Until) : null, "seconds_ago", h.Until == DateTime.MinValue ? null : Report1.Num(Math.Max(0, (now - h.Until).TotalSeconds), 0), "can_tell", h.Knows, "reaches_the_end", h.Knows && h.Until >= r.To.AddMinutes(-15))).ToList());
        }
    }
}
