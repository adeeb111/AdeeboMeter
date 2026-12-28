// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // what an outage is, how it's read from the timeline's lines, and what made it - shared by the Windows app and the Linux engine
    static partial class Outages
    {
        // Cause (1.1.8, Adeeb 2 Dec: "my internet was turned off by me - how would you tell?"): "" = a real outage (the PC still had
        // its network, the internet stopped answering); "you" = Wi-Fi turned off or disconnected on this PC (Windows' Wi-Fi log
        // says by the user), or "That was me"; "sleep" = the PC slept; "nonet" = no network on this PC at all (Wi-Fi off, cable
        // out, airplane mode); "moved" = it changed networks; "router" = the router stopped answering too (home, not the provider). Only real ones count - in verdicts, the 7-day count, the ISP report.
        public sealed class O { public DateTime From, To; public bool Ongoing, EndUnseen; public string Cause = "", Before = ""; public bool Marked; public bool Counts { get { return Cause == ""; } } public TimeSpan Len { get { var d = To - From; return d < TimeSpan.Zero ? TimeSpan.Zero : d; } } /* local times: a DST fall-back mid-outage must not give a negative length */ }
        // only a time that can't be right is counted back: before this version existed, ahead of now, or any while the clock isn't
        // trusted (a PC that hibernated may have stood still on the other clock, so a plain difference proves nothing)
        internal static DateTime RightTime(Timeline.Ev e, DateTime now, DateTime mono, bool clockGood)
        {
            if (e.Mono == default(DateTime) || (clockGood && e.T >= ClockGuard.Floor && e.T <= now.AddMinutes(5))) return e.T;
            var t = now - (mono - e.Mono); return Math.Abs((t - e.T).TotalMinutes) < 5 ? e.T : t;
        }
        // what made a gap (see O.Cause): the PC's own events around its start, Windows' Wi-Fi log, and "That was me"
        internal static string CauseOf(O o, List<Timeline.Ev> evs, List<DateTime> userWifiOff, HashSet<string> mine)
        {
            if (mine.Contains(Key(o.From))) { o.Marked = true; return "you"; }
            Func<double, double, Func<Timeline.Ev, bool>, bool> near = (before, after, f) => evs.Any(e => e.T >= o.From.AddSeconds(-before) && e.T <= o.From.AddSeconds(after) && f(e));
            if (userWifiOff.Any(t => t >= o.From.AddSeconds(-180) && t <= o.From.AddSeconds(60))) return "you";
            if (near(300, 120, e => e.Kind == "power" && e.Text.StartsWith("PC going to sleep", StringComparison.Ordinal))) return "sleep";
            if (near(120, 30, e => e.Kind == "net" && e.Text.StartsWith("No network on this PC", StringComparison.Ordinal))) return "nonet";   /* 19 Dec (H1-34): Wi-Fi turned off while troubleshooting, minutes in, doesn't make a real outage home-made */
            // the router stopped answering too (Monitor writes a level-2 "gw" note beside "the internet went quiet"): home, not the provider
            if (near(30, Math.Min(180, Math.Max(60, 4 * Cfg.GwSec)), e => e.Kind == "gw" && e.Lv == 2)) return "router";   /* review r3: the router note can land a few misses after the start - 19 Dec: a few misses at today's pace, not 3 minutes always */
            if (o.EndUnseen && evs.Any(e => e.Kind == "inet" && e.Lv == 1 && e.Text.StartsWith("Network changed", StringComparison.Ordinal) && e.T >= o.From && e.T <= (o.To > o.From ? o.To : o.From).AddMinutes(30))) return "moved";   /* 17 Dec (T5-5): the change has to come while it was quiet (or just after), not any time in 12 h */
            return "";
        }
        public static string CauseText(string c)
        {
            switch (c) { case "you": return "you turned it off"; case "sleep": return "the PC was asleep"; case "nonet": return "no network on this PC (Wi-Fi off, cable out or airplane mode)"; case "moved": return "this PC changed networks"; case "router": return "your router wasn't answering"; default: return ""; }
        }
        static string Key(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture); }
        static readonly HashSet<string> noMarks = new HashSet<string>();
        // went quiet (level 2) ... back (level 0) -> one outage; a quiet with no "back" yet is ongoing
        // A "went quiet" long after another with no "back" between (the app closed, the PC slept, the check was switched
        // off): the first one's end wasn't seen - it's listed without a made-up length. An open one at the end is ongoing
        // only while the internet is still quiet now.
        public static List<O> Pair(List<Timeline.Ev> inet, DateTime now) { return Pair(inet, now, true); }
        public static List<O> Pair(List<Timeline.Ev> inet, DateTime now, bool quietNow)
        {
            var r = new List<O>(); O open = null; DateTime lastQuiet = DateTime.MinValue;
            foreach (var e in inet)
            {
                if (e.Lv == 2 && open != null && (e.T - lastQuiet).TotalMinutes > 10) { open.To = lastQuiet; open.EndUnseen = true; r.Add(open); open = null; }
                if (e.Lv == 2) { lastQuiet = e.T; if (open == null) open = new O { From = e.T }; }
                else if (e.Lv == 0 && open != null) { open.To = e.T; r.Add(open); open = null; }
                // "network changed" / "check switched off" (level 1): the outage's end wasn't seen - never a made-up end time
                else if (e.Lv == 1 && open != null) { open.To = lastQuiet; open.EndUnseen = true; r.Add(open); open = null; }
            }
            if (open != null) { if (quietNow) { open.To = now; open.Ongoing = true; } else { open.To = lastQuiet; open.EndUnseen = true; } r.Add(open); }
            r.Reverse();
            return r;
        }
        public static string Text(O o)
        {
            if (o.Cause != "") return o.From.ToString(AdeeboMeter.Draw.Loc("ddd d MMM  HH:mm"), CultureInfo.CurrentCulture) + "  ·  " + CauseText(o.Cause) + " - not counted";
            var c = CultureInfo.CurrentCulture;
            string len = o.Len.TotalMinutes < 1 ? Math.Max(1, (int)o.Len.TotalSeconds) + " s" : o.Len.TotalHours < 1 ? (int)o.Len.TotalMinutes + " min" : (int)o.Len.TotalHours + " h " + o.Len.Minutes + " min";
            if (o.EndUnseen) return o.From.ToString(AdeeboMeter.Draw.Loc("ddd d MMM  HH:mm"), c) + "  ·  end not seen (AdeeboMeter was closed, the PC slept or the network changed)";
            return o.From.ToString(AdeeboMeter.Draw.Loc("ddd d MMM  HH:mm"), c) + " - " + (o.Ongoing ? "now" : o.To.ToString(AdeeboMeter.Draw.Loc("HH:mm"), c)) + "  ·  " + len + (o.Ongoing ? " so far" : "");
        }
    }
}
