// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// "Something you may not know" (Home, 1.1.9): one finding at a time from the tools' kept answers, in one sentence - the things a
// tool knew and nobody opened it to see. Nothing runs here. Got it puts a finding away for good; a changed one (another screen
// rate, one more extension) is a new finding.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class Findings
    {
        public sealed class One { public string Key = "", Text = "", Tool = ""; public DateTime At; }
        static string V(string[] r, int i) { return r != null && r.Length > i ? r[i] ?? "" : ""; }
        public static List<One> All(Func<string, ToolMemory.Res> get)
        {
            var l = new List<One>(); Action<ToolMemory.Res, string, string> add = (r, key, text) => l.Add(new One { Key = key, Text = text, Tool = r.Id, At = r.At });
            var ch = get("charger"); if (ch != null && ch.Rows.Any(r => V(r, 1) == "Verdict" && V(r, 0) == "1")) add(ch, "charger", L.T("The battery drains while it's plugged in. The charger or its cable can't keep up."));
            var f = get("fullspeed");
            if (f != null) foreach (var r in f.Rows.Where(r => V(r, 0) == "1"))
            {
                string n = V(r, 1), v = V(r, 2);
                if (n == PcKnows.SpCable) add(f, "cable", L.T("Your network cable runs at a tenth of the usual speed. It's often a bad cable, or a port on the router or this PC that can't go faster."));
                else if (n.StartsWith(PcKnows.SpScreen, StringComparison.Ordinal)) { var m = Regex.Match(v, @"at (\d+) Hz.*?(\d+) Hz"); if (m.Success) add(f, "screen:" + m.Groups[1].Value + ">" + m.Groups[2].Value, string.Format(L.T("Your screen runs at {0} Hz. It can do {1} Hz."), m.Groups[1].Value, m.Groups[2].Value)); }
                else if (n == PcKnows.SpUsb) { int cut = v.IndexOf(" is in a slow port", StringComparison.Ordinal); string d = cut > 0 ? v.Substring(0, cut) : v; add(f, "usb:" + d, string.Format(L.T("{0} is plugged in where it runs slow."), d)); }
                else if (n == PcKnows.SpRam) add(f, "ram", L.T("Your memory runs at about half speed: one stick instead of two."));
                else if (n == PcKnows.SpWifi) add(f, "band", L.T("Your Wi-Fi is on the slow band, and the fast one is strong here."));
            }
            var w = get("woke"); if (w != null) { var v = w.Rows.FirstOrDefault(r => V(r, 1) == "Verdict" && V(r, 0) == "1"); var m = v == null ? Match.Empty : Regex.Match(V(v, 2), @"^woke (\d+) time"); if (m.Success) add(w, "woke", string.Format(L.T(m.Groups[1].Value == "1" ? "This PC woke up once at night by itself." : "This PC woke up {0} times at night by itself."), m.Groups[1].Value)); }
            var e = get("browserext"); if (e != null) { var v = e.Rows.FirstOrDefault(r => V(r, 1) == "Verdict"); var m = v == null ? Match.Empty : Regex.Match(V(v, 2), @", (\d+) can read every page"); if (m.Success) add(e, "ext:" + m.Groups[1].Value, string.Format(L.T(m.Groups[1].Value == "1" ? "{0} browser extension can read every page you open." : "{0} browser extensions can read every page you open."), m.Groups[1].Value)); }
            return l;
        }
        static string Clean(string k) { return (k ?? "").Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim(); }
        public static One Next(Func<string, ToolMemory.Res> get, string gone) { var g = new HashSet<string>((gone ?? "").Split('|'), StringComparer.Ordinal); return All(get).FirstOrDefault(o => !g.Contains(Clean(o.Key))); }
        // the newest 60 are remembered
        public static string Gone(string gone, string key) { var l = (gone ?? "").Split('|').Where(z => z != "" && z != Clean(key)).ToList(); l.Add(Clean(key)); return string.Join("|", l.Skip(Math.Max(0, l.Count - 60))); }
    }
}
