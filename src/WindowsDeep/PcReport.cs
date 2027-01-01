// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== "Check my PC" (28 Nov, Adeeb: "as a normal person I want to know my PC")
    // The used-laptop check, turned toward your own PC and wired to everything useful the app already has: what's inside, is
    // it held back (processor, memory, graphics, power plan, startup), the disk (kind, space, health, wear, errors), the
    // battery and its wear over time, how stable it is (crashes, failed services, hardware errors, a waiting restart), what
    // changed lately (Network Doctor), and the plugs (network link, USB power, screens). Each row names the tool that digs
    // deeper - a click opens it. Read-only, no admin; what Windows keeps to itself says so.
    static class PcReport
    {
        static string[] R(int lv, string name, string val, string adv, string ev, string act) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val ?? "", adv ?? "", ev ?? "", act ?? "" }; }
        static string F(double v) { return HwSpecs.Fmt(v); }
        static int Lv(string[] r) { int l; return r != null && int.TryParse(r[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out l) ? l : 3; }
        static string[] Verdict(List<string[]> rows) { return rows == null ? null : rows.FirstOrDefault(x => x.Length > 1 && x[1] == "Verdict"); }
        // 22 Dec: a part that isn't read in the time allowed is a part that couldn't be read - the rows before it stand
        static string[] Safe(Toolkit.Run run, Func<Toolkit.Run, List<string[]>> f, string what) { return Safe(() => Within.Part(run, "my pc " + what, f), what); }
        static string[] Safe(Func<List<string[]>> f, string what)
        {
            try { return Verdict(f()); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc " + what + ": " + e.Message); return null; }
        }

        public static List<string[]> Run(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>(); var issues = new List<Tuple<int, string, string>>();   /* level, what, the tool that helps */
            Func<bool> stop = () => run != null && run.Stop;
            Action<string> sec = t => rows.Add(R(-1, t, "", "", "", ""));
            Action<int, string, string, string, string, string> add = (lv, name, val, adv, ev, act) =>
            { rows.Add(R(lv, name, val, adv, ev, act)); if (lv == 1 || lv == 2) issues.Add(Tuple.Create(lv, name.TrimEnd(':') + ": " + val, act)); };   /* "Free space on C:" read "Free space on C:: 5% free" */
            Action<string[], string, string> take = (v, title, act) => { if (v != null) add(Lv(v), title, v[2], v[3], v[4], act); else add(3, title, "couldn't be read here", "", "u", act); };
            HwSpecs.Specs s;
            try { s = Within.Part(run, "my pc parts", r => HwSpecs.Get()); }
            catch (TimeoutException e) { rows.Add(R(3, "This PC", e.Message, "", "u", "")); return rows; }

            // ---------- what it is
            if (run != null) run.Status = L.T("Reading what's inside...");
            sec("WHAT'S INSIDE");
            add(3, "Model", (s.Maker + " " + s.Model).Trim(), "", "w", "tool:hwmap");
            add(3, "Processor", s.Cpu + (s.Cores > 0 ? " · " + s.Cores + " cores" : ""), "", "w", "tool:hwmap");
            add(s.RamGb > 0 && s.RamGb < 8 ? 1 : 3, "Memory", HwTools.Gb(s.RamGb) + " " + HwSpecs.RamTypeOf(s) + " · " + HwSpecs.ChText(s), s.RamGb > 0 && s.RamGb < 8 ? "8 GB is the comfortable minimum for Windows and a browser." : "", "w", "tool:ramcheck");
            /* 19 Dec (T97-1/T99-1): a disk Windows warns about is never the one cut - warned disks come first, and the rest are counted */
            var inDisks = s.Disks.Where(d => d.Bus != "USB" && d.Bus != "Virtual").OrderByDescending(d => d.Health == 2 ? 2 : d.Health == 1 ? 1 : 0).ThenByDescending(d => d.System).ToList();
            if (inDisks.Count > 3) add(3, "More disks", "+" + (inDisks.Count - 3) + " (no warning from Windows)", "", "w", "tool:disk");
            foreach (var d in inDisks.Take(3))
                add(d.Health == 1 ? 1 : d.Health == 2 ? 2 : 3, d.System ? "Windows disk" : "Disk", d.Name + " · " + F(d.Gb) + " GB " + d.Media + (d.Health == 1 ? " · Windows warns about it" : d.Health == 2 ? " · Windows says it's failing" : ""),
                    d.Health == 2 ? "Back up now - Windows' own health check says this disk is failing." : d.Health == 1 ? "Back up soon and watch it - Windows has a warning for this disk." : "", "w", "tool:disk");
            foreach (var g in s.Gpus.Where(g => !g.Software)) add(3, g.Integrated ? "Built-in graphics" : "Graphics card", g.Name + (g.Integrated ? "" : " · " + HwTools.Gb(g.DedicatedMb / 1024)), "", "w", "tool:gpucheck");
            if (stop()) return Done(rows, issues, true);

            // ---------- is it held back
            sec("SPEED - IS ANYTHING HOLDING IT BACK?");
            if (run != null) run.Status = L.T("Testing the processor (3 seconds)...");
            take(Safe(run, r => HwTools.Cpu(r), "cpu"), "Processor", "tool:cpuheld");
            if (stop()) return Done(rows, issues, true);
            if (run != null) run.Status = L.T("Measuring memory...");
            take(Safe(run, r => HwTools.Ram(r), "ram"), "Memory", "tool:ramcheck");
            take(Safe(run, r => HwTools.Gpu(), "gpu"), "Graphics", "tool:gpucheck");
            List<string[]> hidden = null; try { hidden = Within.Part(run, "my pc hidden", r => HwTools.Hidden(m)); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc hidden: " + e.Message); add(3, "Power plan, start-up and free space", "couldn't be read", "", "u", "tool:hidden"); }   /* hunt 19 T4-3: a part that failed says so */
            Func<string, string[]> hid = name => hidden == null ? null : hidden.FirstOrDefault(x => x[1].StartsWith(name, StringComparison.Ordinal));
            var pw = hid("Power"); if (pw != null) add(Lv(pw), "Power plan", pw[2], pw[3], pw[4], "tool:hidden");
            var st = hid("Start with Windows"); if (st != null) add(Lv(st), "Starts with Windows", st[2], st[3], st[4], "tool:tidy");
            if (hidden != null) foreach (var b in hidden.Where(x => x[1].StartsWith("Browser:", StringComparison.Ordinal) && x[0] == "1")) add(1, b[1], b[2], b[3], b[4], "tool:bg");
            string pat = PcRecord.Pattern(); if (pat != "") add(3, "When it felt slow before", pat, "", "m", "tool:feltslow");
            if (stop()) return Done(rows, issues, true);

            // ---------- storage
            if (run != null) run.Status = L.T("Checking the disk...");
            sec("STORAGE");
            var on = hid("Windows is on"); if (on != null) add(Lv(on), "Windows is on", on[2], on[3], on[4], "tool:diskspeed");
            var fs = hid("Free space"); if (fs != null) add(Lv(fs), fs[1], fs[2], fs[3], fs[4], "tool:space");
            try
            {
                var en = Within.Part(run, "my pc endurance", r => PcInside.Endurance(""));
                var life = en.FirstOrDefault(x => x[1] == "Life used"); if (life != null && Lv(life) != 3) add(Lv(life), "SSD life used", life[2], life[3], life[4], "tool:endurance");
                var pace = en.FirstOrDefault(x => x[1] == "At this pace"); if (pace != null) add(3, "SSD life left", pace[2], pace[3], pace[4], "tool:endurance");
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc endurance: " + e.Message); add(3, "Disk wear", "couldn't be read", "", "u", "tool:endurance"); }
            List<Tuple<string, string, int>> errs = null; try { errs = Within.Part(run, "my pc errors", r => HwTools.Errors(30)); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc errors: " + e.Message); add(3, "Hardware and power-off errors (30 days)", "couldn't be read", "", "u", "tool:events"); }
            if (errs == null) add(3, "Disk errors (30 days)", "couldn't be read", "", "u", "tool:events");
            else
            {
                var de = errs.Where(e => (e.Item1 == "disk" || e.Item1 == "reset") && e.Item3 > 0).ToList();
                if (de.Count == 0 && errs.Any(e => (e.Item1 == "disk" || e.Item1 == "reset") && e.Item3 < 0)) add(3, "Disk errors (30 days)", "couldn't be read", "", "u", "tool:events");   /* review: an unreadable log is never "none" */
                else if (de.Count == 0 && errs.Any(e => e.Item1 == "diskgone")) add(1, "Disk errors (30 days)", "none from the disks here now · " + errs.First(e => e.Item1 == "diskgone").Item3 + " from a disk that isn't connected now", HwTools.GoneWhy, "w", "tool:events");
                else if (de.Count == 0 && errs.Any(e => e.Item1 == "diskout")) add(3, "Disk errors (30 days)", "none from this PC's own disks · " + errs.First(e => e.Item1 == "diskout").Item3 + " from a removable one", "A USB stick or card pulled out while in use writes these too. Copy what matters off it.", "w", "tool:events");
                else add(HwTools.DiskErrLv(errs), "Disk errors (30 days)", de.Count == 0 ? "none" : string.Join(" · ", de.Select(e => e.Item3 + " " + e.Item2)), HwTools.DiskErrSay(errs), "w", "tool:events");
            }
            if (stop()) return Done(rows, issues, true);

            // ---------- battery
            if ((System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0)   /* Unknown (255) counts as no battery */
            {
                if (run != null) run.Status = L.T("Reading the battery report...");
                sec("BATTERY");
                try { foreach (var b in Within.Part(run, "my pc battery", r => PcHealth.Battery()).Where(x => x[1] != "Battery" || x[0] != "3").Take(6)) add(Lv(b), b[1], b[2], b[3], b[4], "tool:battery"); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc battery: " + e.Message); add(3, "Battery", "couldn't be read", "", "u", "tool:battery"); }
            }

            // ---------- stability
            if (run != null) run.Status = L.T("Reading Windows' logs...");
            sec("STABILITY");
            var lr = hid("Last restart"); if (lr != null) add(Lv(lr), "Last restart", lr[2], lr[3], lr[4], "");
            var rp = hid("Restart waiting"); if (rp != null) add(Lv(rp), rp[1], rp[2], rp[3], rp[4], "tool:winupdate");
            try
            {
                var cr = Within.Part(run, "my pc crashes", r => PcHealth.Crashes()); var bad = cr.Where(x => x[0] == "1" || x[0] == "2").ToList();
                if (bad.Count == 0 && cr.Any(x => x.Length > 4 && x[4] == "u")) add(3, "Crashes and hangs (7 days)", "couldn't be read", "", "u", "tool:crash");   /* review: the Application log didn't answer - not "none" */
                else add(bad.Count == 0 ? 0 : bad.Max(x => Lv(x)), "Crashes and hangs (7 days)", bad.Count == 0 ? "none" : string.Join(" · ", bad.Take(3).Select(x => x[1] + " " + x[2])), "", "w", "tool:crash");
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc crashes: " + e.Message); add(3, "Crashes and hangs (7 days)", "couldn't be read", "", "u", "tool:crash"); }
            try { var sv = Within.Part(run, "my pc services", r => MoreTools.FailedServices()).FirstOrDefault(); if (sv != null) add(Lv(sv), "Windows services (7 days)", sv[2], sv[3], sv[4], "tool:svcfail"); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc services: " + e.Message); add(3, "Failed services", "couldn't be read", "", "u", "tool:svcfail"); }
            if (errs != null && errs.Where(Hard).All(e => e.Item3 < 0) && errs.Any(Hard)) add(3, "Hardware and power-off errors (30 days)", "couldn't be read", "", "u", "tool:events");
            else if (errs != null)
            {
                var he = errs.Where(e => Hard(e) && e.Item3 > 0).ToList();
                bool unread = errs.Any(e => Hard(e) && e.Item3 < 0);   /* review r2: one log unread - never "none" */
                if (he.Count == 0 && unread) add(3, "Hardware and power-off errors (30 days)", "couldn't be read", "", "u", "tool:events");
                else add(he.Count > 0 ? 1 : 0, "Hardware and power-off errors (30 days)", he.Count == 0 ? "none" : string.Join(" · ", he.Select(ErrSaid)) + (unread ? " · one log couldn't be read" : ""), he.Count > 0 ? (he.Any(e => e.Item1 == "bsod") ? "A blue screen is Windows stopping, often because of a driver: the Blue screens tool says why. " : "") + "Sudden power-offs are often a battery, a loose power cable or overheating; hardware errors point at a part." : "", "w", "tool:events");
            }
            if (stop()) return Done(rows, issues, true);

            // ---------- what changed lately (Network Doctor)
            if (run != null) run.Status = L.T("Lining up what changed...");
            sec("WHAT CHANGED LATELY");
            try
            {
                var dr = Within.Part(run, "my pc doctor", r => { Doctor.SnapToday(); return Doctor.Analyse(14); });
                int nBoot = dr.Changes.Count(c => c.Kind == "restart"), nCrash = dr.Changes.Count(c => c.Kind == "crash"), nRest = dr.Changes.Count - nBoot - nCrash;   /* 19 Dec (T145-1): restarts and crashes counted apart from changes */
                add(3, "Changes in 14 days", dr.Changes.Count == 0 ? "none recorded" : (dr.Capped ? "at least " : "") + nRest + " (updates, drivers, apps, settings, hardware)" + (nCrash > 0 ? " · " + nCrash + " crashes or power losses" : "") + (nBoot > 0 ? " · " + nBoot + " restarts" : ""), "", "w", "doctor");
                if (dr.Suspect != null) add(1, "Suspect", dr.Suspect.What + " · " + PcKnows.Fmt(dr.Suspect.T, "ddd d MMM"), dr.Why, "w", "doctor");
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc doctor: " + e.Message); add(3, "Changes", "couldn't be read here", "", "u", "doctor"); }
            if (UpdateBreak.Strong != "") add(1, "Windows update", UpdateBreak.Strong, "", "w", "tool:winupdate");

            // ---------- plugs: network link, USB power, screens
            if (run != null) run.Status = L.T("Checking the network link, USB and screens...");
            sec("CONNECTIONS");
            var nl = HwTools.NetLinkIssue(m, s);
            if (nl == null) { var sp = SpeedTest.Last; nl = NetFine(s, sp == null ? double.NaN : sp.Down); } add(Lv(nl), nl[1], nl[2], nl[3], nl[4], "tool:netcap");
            try { var u = Within.Part(run, "my pc usb", r => PcInside.Usb()).FirstOrDefault(); if (u != null && u[1] == "Power budget") add(Lv(u), "USB power", u[2], u[3], u[4], "tool:usbtree"); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc usb: " + e.Message); add(3, "USB power", "couldn't be read", "", "u", "tool:usbtree"); }
            try { foreach (var sc in Within.Part(run, "my pc screens", r => PcInside.Edids()).Where(x => x[0] == "0").OrderByDescending(x => x[3] != "" ? 1 : 0).Take(3)) add(   /* T97-1: a screen with advice is never the one cut */sc[3] != "" ? 1 : 0, "Screen: " + sc[1], sc[2], sc[3], sc[4], "tool:edid"); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my pc screens: " + e.Message); add(3, "Screens", "couldn't be read", "", "u", "tool:edid"); }
            if (stop()) return Done(rows, issues, true);

            // ---------- 1.1.8 plan S: the security check's answer in one row (its own tool has every line)
            if (run != null) run.Status = L.T("Reading this PC's security settings...");
            sec("SECURITY");
            var ps = Safe(run, r => PcSecure.Run(m, r), "pcsecure");
            if (ps != null) add(Lv(ps), "Is this PC secure?", ps[2], "", "i", "tool:pcsecure"); else add(3, "Is this PC secure?", "couldn't be read here", "", "u", "tool:pcsecure");
            return Done(rows, issues, false);
        }

        // the answer first: how it is, the biggest thing, and where to go - then everything else
        // no fault in the link: cleared only when its speed was read and a speed test says what the internet does
        internal static string[] NetFine(HwSpecs.Specs s, double test)
        {
            string what = s.NicKind == "" ? "" : s.NicKind + (s.NicMbps > 0 ? " · " + F(s.NicMbps) + " Mbps" : ""); bool known = s.NicMbps > 0 && !double.IsNaN(test);
            return new[] { known ? "0" : "3", "Network link", (what == "" ? "" : what + " - ") + (known ? "not what's holding your internet back" : double.IsNaN(test) ? "not judged: no speed test yet" : "not judged: Windows didn't say its speed"), known ? "" : "Run a speed test, then this compares the two.", known ? "w" : "u" };
        }
        static bool Hard(Tuple<string, string, int> e) { return e.Item1 == "whea" || e.Item1 == "power" || e.Item1 == "bsod"; }
        internal static string ErrSaid(Tuple<string, string, int> e) { return e.Item3 + " " + (e.Item3 != 1 ? e.Item2 : e.Item1 == "whea" ? "hardware error (WHEA)" : e.Item2.EndsWith("s", StringComparison.Ordinal) ? e.Item2.Substring(0, e.Item2.Length - 1) : e.Item2); }
        internal static List<string[]> Done(List<string[]> rows, List<Tuple<int, string, string>> issues, bool stopped)
        {
            var worst = issues.OrderByDescending(i => i.Item1).ToList();
            /* review: a part that couldn't be read ("u") means "good shape" can't be said */
            var unread = rows.Where(x => x.Length > 4 && x[0] == "3" && x[4] == "u").Select(x => x[1].ToLowerInvariant()).Distinct().ToList();
            string verdict = worst.Count == 0 && stopped ? "Stopped early - nothing wrong in the parts that were checked."
                : worst.Count == 0 && unread.Count > 0 ? "Nothing wrong found - but some parts couldn't be read: " + string.Join(", ", unread.Take(3)) + (unread.Count > 3 ? " +" + (unread.Count - 3) + " more" : "")
                : worst.Count == 0 ? "No problem found: nothing is holding this PC back, and Windows looks stable."   /* hunt 19 T4-3: no claim about parts that weren't judged (a desktop has no battery) */
                : worst[0].Item1 == 2 ? worst.Count + (worst.Count == 1 ? " thing needs" : " things need") + " attention - the most important: " + worst[0].Item2
                : worst.Count + (worst.Count == 1 ? " small thing" : " small things") + " to look at - first: " + worst[0].Item2;
            if (worst.Count > 0 && unread.Count > 0) verdict += " · not read: " + string.Join(", ", unread.Take(3)) + (unread.Count > 3 ? " +" + (unread.Count - 3) + " more" : "");   /* T97-5: the unread parts are said with a finding too */
            var top = new List<string[]>();
            if (stopped) top.Add(R(3, "Stopped", "the check was stopped before it finished - the rows below are what it had", "", "i", ""));
            top.Add(R(worst.Count == 0 ? (stopped || unread.Count > 0 ? 3 : 0) : worst[0].Item1, "Verdict", verdict, worst.Count > 0 && worst[0].Item3 != "" ? "Click a row to open the tool that digs deeper." : "", "i", worst.Count > 0 ? worst[0].Item3 : ""));
            top.AddRange(rows); return top;
        }
    }
}
