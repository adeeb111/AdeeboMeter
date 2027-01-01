// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // Full checkup (1.1.5, Adeeb: "full device - not only the internet speed but processes and disk too"). Every layer in
    // one run, on Home: this PC (uptime, pending reboot, every disk, memory, power, the busiest apps, then "My PC is slow"),
    // the network (the whole "What's wrong?" walk, which doesn't stop at a busy PC here), and - only if ticked - a speed
    // test. One report: the biggest problem first, then the next one, each fact with where it came from.
    static partial class Investigate
    {
        [ThreadStatic] static bool fullMode;
        public static volatile bool CheckupSpeed = true;   /* the Home tick; the caller turns it off on a capped or mobile connection */
        // hunt 19 T1-2: the tick counts only for the run Home started; a checkup from the phone or the Terminal decides here -
        // never on a phone hotspot, a data cap or Penny
        public static volatile bool SpeedTicked; public static Func<bool> Metered;

        static void Full(Monitor m, GuideRun r, Action changed)
        {
            r.Title = "Full checkup";
            var found = new List<KeyValuePair<int, string>>(); var always = new HashSet<string>(StringComparer.Ordinal);   /* level, finding - ranked at the end; always: what is always so on this PC (Rank) */
            Action<string> step = s => { r.Status = s; changed(); };

            // 1. this PC: the health checks
            step(L.T("Checking this PC..."));
            foreach (var h in HealthCheck.Run(m))
            {
                int lv; int.TryParse(h[0], NumberStyles.Integer, CultureInfo.CurrentCulture, out lv);
                r.Obs("w", lv, "1. This PC: " + h[1], h[2]);
                if (lv >= 1 && lv <= 2 && h.Length > 3 && h[3] != "") { string hs = h[1] + ": " + h[2] + " - " + h[3]; found.Add(new KeyValuePair<int, string>(lv, hs)); if (Rank.Standing("", h[1], h[2])) always.Add(hs); }
            }
            List<AppStat> top; lock (m.L) top = m.Apps.Where(a => a.Name != "AdeeboMeter" && a.Name != "Idle" && !a.NoCpu).OrderByDescending(a => a.Cpu).Take(3).ToList();
            foreach (var a in top) r.Obs("w", a.Cpu > 60 ? 1 : 0, "1. This PC: busy app", Culprit.English(a.Name) + " - " + a.Cpu.ToString("0", CultureInfo.CurrentCulture) + "% processor, " + (a.Mem / 1048576) + " MB");
            // 2. what slows this PC (processes, memory pressure, disk, heat, drivers, frozen apps)
            step(L.T("Looking at what slows this PC..."));
            var pc = new GuideRun(); Pc(m, pc, delegate { });
            foreach (var o in pc.ObservedCopy()) r.Obs(o[0], int.Parse(o[1], CultureInfo.InvariantCulture), "2. " + o[2], o[3]);
            if (pc.Lv >= 1 && pc.Lv <= 2 && pc.Finding != "") { found.Add(new KeyValuePair<int, string>(pc.Lv, pc.Finding)); if (pc.Tip) always.Add(pc.Finding); }
            // 3. the network, every layer
            step(L.T("Checking the network, layer by layer..."));
            var net = new GuideRun { Input = r.Input }; fullMode = true;
            try { Whats(m, net, changed); } finally { fullMode = false; }
            foreach (var o in net.ObservedCopy()) if (!o[2].StartsWith("1. This PC", StringComparison.Ordinal)) r.Obs(o[0], int.Parse(o[1], CultureInfo.InvariantCulture), "3. " + o[2], o[3]);
            if (net.Lv >= 1 && net.Lv <= 2 && net.Finding != "") found.Add(new KeyValuePair<int, string>(net.Lv, net.Finding));
            // 4. the speed test - only when ticked (it moves up to 1 GB)
            bool speed = SpeedTicked && CheckupSpeed; SpeedTicked = false;   /* 19 Dec (T41-1): never by default - "Check my connection" says nothing about a speed test that can use 1 GB */
            if (speed)
            {
                step(L.T("Speed test (download, then upload)..."));
                var run = new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(60) };   /* UTC, as every reader compares (hang hunt 13 Dec: local time put it 5 h in the past) */
                try
                {
                    foreach (var row in Toolkit.Guarded(rr => SpeedTest.Run("auto", rr), run, 150) ?? new List<string[]>())   /* hard stop at 150 s */
                    {
                        int lv; if (row.Length < 3 || !int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv) || lv < 0 || lv > 3 || row[1] == "") continue;
                        r.Obs(row.Length > 4 && row[4] != "" ? row[4] : "m", lv, "4. Speed: " + row[1], row[2]); if (lv == 3 && row[1] == "Speed test") r.NotEst.Add("Internet speed - " + row[2]);
                        if (lv >= 1 && lv <= 2) found.Add(new KeyValuePair<int, string>(lv, (row[1].IndexOf("speed", StringComparison.OrdinalIgnoreCase) >= 0 ? "" : "Speed test - ") + row[1] + ": " + row[2]));
                    }
                }
                catch (Exception e) { r.NotEst.Add("Speed test: " + e.Message); }
            }
            else r.NotEst.Add("Internet speed - not tested here (a speed test can use up to 1 GB); run Speed test in the Toolbox for it.");
            // 5. the parts between the internet and your files: a disk or a link slower than the plan caps every download
            {
                var spd = SpeedTest.Last; double wr = HwTests.LastNum("disk", 1);
                if (spd != null && !double.IsNaN(spd.Down) && Clock.Age(spd.T).TotalHours < 24 && !double.IsNaN(wr))
                {
                    bool cap = wr * 8 < spd.Down; r.Obs("m", cap ? 2 : 0, "5. Disk vs internet", HwSpecs.Fmt(wr) + " MB/s disk write = " + HwSpecs.Fmt(wr * 8) + " Mbps · internet " + HwSpecs.Fmt(spd.Down) + " Mbps");
                    if (cap) found.Add(new KeyValuePair<int, string>(2, "Your disk writes slower than your internet delivers (" + HwSpecs.Fmt(wr * 8) + " vs " + HwSpecs.Fmt(spd.Down) + " Mbps) - big downloads are limited by the disk, not your provider."));
                }
                var nl = HwTools.NetLinkIssue(m, HwSpecs.Get()); if (nl != null) { r.Obs("w", int.Parse(nl[0], CultureInfo.InvariantCulture), "5. " + nl[1], nl[2]); found.Add(new KeyValuePair<int, string>(int.Parse(nl[0], CultureInfo.InvariantCulture), nl[1] + ": " + nl[2] + " - " + nl[3])); }
            }
            // the report: biggest problem first
            bool out0 = net.LinkDead || Situation.Judge(SituationNow.Of(m)).NoWayOut && net.Lv == 2; var ranked = found.OrderByDescending(f => out0 && f.Value == net.Finding ? 9 : Rank.Of(f.Key, always.Contains(f.Value), false)).Select(f => f.Value).Distinct().ToList();
            int worst = found.Count == 0 ? 0 : found.Max(f => f.Key);
            // hunt 19 T39-1: information rows never outrank a problem; a part that couldn't be judged keeps "All clear" from being said
            var unjudged = new[] { pc, net }.Where(x => x.Lv == 3 && x.Finding != "").Select(x => x.Finding).ToList();
            if (ranked.Count == 0 && unjudged.Count > 0) r.Conclude(3, unjudged[0]); else
            r.Conclude(worst, ranked.Count == 0 ? "No problem found: this PC, its disks, the link, your router, the internet and website addresses (DNS) all look healthy."
                : ranked[0] + (ranked.Count > 1 ? "  Also: " + ranked[1] + (ranked.Count > 2 ? "  (+" + (ranked.Count - 2) + " more below)" : "") : ""));
            foreach (var n in pc.Next.Concat(net.Next).Distinct()) r.Next.Add(n);
            if (pc.GoTab != "" && pc.Lv >= net.Lv) { r.GoTab = pc.GoTab; r.GoLabel = pc.GoLabel; } else if (net.GoTab != "") { r.GoTab = net.GoTab; r.GoLabel = net.GoLabel; }
        }
    }
}
