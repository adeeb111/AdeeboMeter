// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// The Privacy page without a window (1 Jan 2027): the same facts as one answer, for the Terminal (privacy, am privacy), the
// command line (AdeeboMeter.exe --tool privacy) and the assistants. Read-only; site= looks a name up on this PC only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    static class PrivacyNow
    {
        static string At(DateTime t) { return t == DateTime.MinValue ? "" : t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); }
        static List<object> Names(IEnumerable<string> l) { return l.Distinct(StringComparer.OrdinalIgnoreCase).Select(z => (object)z).ToList(); }
        internal static Dictionary<string, object> Read(DateTime now, string site)
        {
            var d = new Dictionary<string, object>(); bool on = SecWatch.Watching; d["watching"] = on; var ses = SecWatch.Sessions(now.AddHours(-24));
            d["camera_now"] = !on ? null : Names(ses.Where(s => s.Open && s.Sense == "webcam").Select(s => s.App)); d["microphone_now"] = !on ? null : Names(ses.Where(s => s.Open && s.Sense != "webcam").Select(s => s.App));
            d["last_24_hours"] = ses.OrderByDescending(s => s.Start).Take(50).Select(s => (object)new Dictionary<string, object> { { "what", s.Sense == "webcam" ? "camera" : "microphone" }, { "app", s.App }, { "start", At(s.Start) }, { "minutes", Math.Round(((s.Open ? now : s.Stop) - s.Start).TotalMinutes, 1) } }).ToList();
            d["learning"] = AppNet.Learning(now);
            d["unusual_7_days"] = AppNet.Events(now.AddDays(-7)).Take(50).Select(e => (object)new Dictionary<string, object> { { "time", At(e.T) }, { "app", AppNet.Nice(e.App) }, { "kind", e.Kind }, { "what", AppNet.Say(e) } }).ToList();
            int day = AppNet.DayOf(now); d["apps_online"] = AppNet.Apps().OrderByDescending(a => a.Last).Take(30).Select(a => (object)App(a, day)).ToList();
            var n = Trackers.Last; d["dns_filter"] = n == null || n.Err != "" ? null : new Dictionary<string, object> { { "tested", At(n.At) }, { "server", n.Server }, { "answers", n.Cats.Select(c => (object)new Dictionary<string, object> { { "what", c.Title }, { "answer", c.Say } }).ToList() } };
            if (!string.IsNullOrEmpty(site))
            {
                var a = Trackers.Check(site); d["site"] = a.Is < 0 ? null : new Dictionary<string, object> { { "name", a.Host }, { "tracker", a.Is == 1 ? "yes" : a.Is == 2 ? "no, by your own mark" : "on no list here" }, { "listed_as", a.Rule }, { "owner", a.Owner }, { "source", a.From == "you" ? "your own list" : a.From == "built" ? "built-in list" : a.From == "list" ? "HaGeZi Light list" : "" }, { "list_updated", a.List ? At(a.At) : "" } };
            }
            d["note"] = on ? "Observations, not warnings. Two things at the same time don't prove a link. An app with no site names is unknown, not clean." : "Not being watched: Watch my security or History is off, or recording is paused. Empty lists here mean unknown."; return d;
        }
        // one app's own line here and in app_passport
        internal static Dictionary<string, object> App(AppNet.App a, int day)
        {
            double un = AppNet.Unseen(new[] { a });
            return new Dictionary<string, object> { { "app", AppNet.Nice(a.Name) }, { "first_seen", At(a.First) }, { "last_seen", At(a.Last) }, { "days_online_of_14", (double)a.Days.Count(z => z.D > day - 14) }, { "unseen_pct", double.IsNaN(un) ? (object)"" : Math.Round(un) }, { "countries", Names(a.Cc.Keys.Select(AppNet.Land)) }, { "trackers", Names(a.Trk.Keys) }, { "site_names", a.Named > 0 ? "some seen" : "unknown" } };
        }
        // the same in words, for the Terminal: text, level (0 good, 1 look, 3 plain, -1 a heading)
        internal static List<KeyValuePair<string, int>> Lines(DateTime now)
        {
            var l = new List<KeyValuePair<string, int>>(); Action<string, int> add = (t, lv) => l.Add(new KeyValuePair<string, int>(t, lv)); var ses = SecWatch.Sessions(now.AddHours(-24)); var open = ses.Where(s => s.Open).ToList();
            add("CAMERA AND MICROPHONE", -1); bool w = SecWatch.Watching; add(!w ? "not being watched: Watch my security or History is off, or recording is paused" : open.Count == 0 ? "nothing is using them now" : string.Join(", ", open.Select(s => s.App + " (" + (s.Sense == "webcam" ? "camera" : "microphone") + ")").Distinct()) + " now", !w ? 1 : open.Count == 0 ? 0 : 3);
            foreach (var s in ses.Where(s => !s.Open).OrderByDescending(s => s.Start).Take(6)) add(s.Start.ToString("HH:mm", CultureInfo.InvariantCulture) + "  " + s.App + "  " + (s.Sense == "webcam" ? "camera" : "microphone") + "  " + Math.Round((s.Stop - s.Start).TotalMinutes) + " min", 3);
            var ev = AppNet.Events(now.AddDays(-7)); add("UNUSUAL, LAST 7 DAYS", -1); if (ev.Count == 0) add(!w ? "not being watched" : AppNet.Learning(now) ? "still learning what is normal" : "nothing", !w || AppNet.Learning(now) ? 3 : 0); foreach (var e in ev.Take(8)) add(At(e.T) + "  " + AppNet.Say(e), 3); if (ev.Count > 8) add("and " + (ev.Count - 8) + " more: am privacy", 3);
            add("APPS ONLINE", -1); int day = AppNet.DayOf(now); var apps = AppNet.Apps().OrderByDescending(a => a.Last).Take(8).ToList(); if (apps.Count == 0) add("none seen yet", 3);
            foreach (var a in apps) { double un = AppNet.Unseen(new[] { a }); add(AppNet.Nice(a.Name).PadRight(26) + " last " + At(a.Last) + (double.IsNaN(un) ? "" : "  unseen " + Math.Round(un).ToString(CultureInfo.InvariantCulture) + "%"), 3); }
            return l;
        }
    }
}
