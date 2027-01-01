// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "wire everything in Terminal and headless CLI as well"): the GPU and Hardware pages as two commands that
    // only read. gpustat [who|hist|-j] and hwinfo [cpu|mem|disk|board|screens|errors] [-j]. In a flow each one sets $LEVEL
    // like a check does (0 fine, 1 worth a look, 2 problem). The assistants and  AdeeboMeter.exe --tool  ask gpu_now and
    // hardware_now - the same answers.
    sealed partial class FullView
    {
        void ShRows(ShCtx c, List<string[]> rows)
        {
            foreach (var r in rows)
            {
                if (r[0] == "-1") { OL(c, ""); OL(c, r[1], ShCyan); continue; }
                int lv; int.TryParse(r[0], out lv); Color col = lv == 2 ? ShRed : lv == 1 ? ShAmber : r[1] == "Verdict" && lv == 0 ? ShGreen : ShFg;
                O(c, ("  " + r[1].Trim() + ":").PadRight(30), ShBlue); OL(c, r[2], col);
            }
            if (AgentInput.Measured(rows)) ToolLevel(null, rows, -1); else NoLevel();
        }
        int GpuStat(List<string> a, ShCtx c)
        {
            if (a.Contains("--help") || a.Contains("-h")) { OL(c, "gpustat [who|hist] [-j] - the graphics card now: busy per engine, its memory and who holds it, temperature, power, clocks, what holds it back. who: the programs on it. hist: the last 24 hours (one line a minute). -j: JSON. Reads only."); return 0; }
            var s = GpuNow.Get(2);
            if (a.Contains("-j") || a.Contains("--json")) { OL(c, AdeeboMeter.Json.Write(GpuNow.ToDict(s))); int lj; GpuNow.Verdict(s, out lj); lock (Env.Vars) Env.Vars["LEVEL"] = (lj == 3 ? -1 : lj).ToString(CultureInfo.InvariantCulture); return 0; }
            if (a.Contains("who"))
            {
                if (s == null || !s.Real) { OL(c, "no graphics card was read", ShDim); return 1; }
                OL(c, "PROGRAM".PadRight(34) + "MEMORY".PadLeft(10) + "BUSY".PadLeft(8), ShDim);
                foreach (var p in s.Apps.Take(20)) OL(c, Draw.Trunc(p.Name, 33).PadRight(34) + GpuNow.Gb(p.DedMb).PadLeft(10) + (Math.Round(p.Busy).ToString(CultureInfo.InvariantCulture) + "%").PadLeft(8));
                OL(c, "total".PadRight(34) + GpuNow.Gb(s.DedUsedMb).PadLeft(10) + " of " + GpuNow.Gb(s.DedTotalMb), ShDim);
                ToolLevel(null, GpuNow.Rows(s), -1); return 0;   /* 21 Dec: $LEVEL as the other commands */
            }
            if (a.Contains("hist"))
            {
                var h = GpuNow.History(DateTime.Now.AddHours(-24));
                if (s != null && s.Real) { string me = GpuNow.AdapterKey(s.Name); h = h.Where(z => z.Adapter == "" || z.Adapter == me).ToList(); foreach (var z in h) if (z.Adapter == "") z.MemMb = double.NaN; else if (s.Integrated) z.MemMb = z.SharedMb; }   /* this card's own lines; a built-in one borrows memory (QA-018, QA-034) */
                if (h.Count == 0) { OL(c, Cfg.GpuHistory ? "no history yet - one line is kept each minute" : "GPU history is off (Settings › History & data)", ShDim); ToolLevel(null, null, 0); return 0; }
                var b = GpuNow.Stats(h.Select(z => z.Busy)); var m = GpuNow.Stats(h.Select(z => z.MemMb)); var t = GpuNow.Stats(h.Select(z => z.TempC));
                Func<double[], string, string> L3 = (v, u) => double.IsNaN(v[0]) ? "-" : "low " + Math.Round(v[0]) + u + " · usual " + Math.Round(v[1]) + u + " · high " + Math.Round(v[2]) + u;
                OL(c, "last 24 hours, " + h.Count + " minutes kept", ShDim);
                O(c, "  busy:".PadRight(14), ShBlue); OL(c, L3(b, "%")); O(c, "  memory:".PadRight(14), ShBlue); OL(c, double.IsNaN(m[0]) ? "-" : "low " + GpuNow.Gb(m[0]) + " · usual " + GpuNow.Gb(m[1]) + " · high " + GpuNow.Gb(m[2]));
                O(c, "  temperature:".PadRight(14), ShBlue); OL(c, L3(t, "°C"));
                foreach (var hr in h.GroupBy(z => z.T.ToString("yyyy-MM-dd HH", CultureInfo.InvariantCulture)).Skip(Math.Max(0, h.Select(z => z.T.Hour).Distinct().Count() - 24)))
                {
                    double mb = hr.Max(z => double.IsNaN(z.Busy) ? 0 : z.Busy); int n = (int)Math.Round(mb / 5);
                    OL(c, "  " + hr.Key.Substring(11) + ":00  " + new string('#', n).PadRight(20) + " " + Math.Round(mb) + "%" + (hr.Any(z => !double.IsNaN(z.MemMb)) ? "  " + GpuNow.Gb(hr.Max(z => double.IsNaN(z.MemMb) ? 0 : z.MemMb)) : ""), ShFg);
                }
                ToolLevel(null, null, 0); return 0;   /* the past judges nothing: 0 */
            }
            ShRows(c, GpuNow.Rows(s)); return 0;
        }
        int HwInfo(List<string> a, ShCtx c)
        {
            if (a.Contains("--help") || a.Contains("-h")) { OL(c, "hwinfo [cpu|mem|disk|board|screens|errors] [-j] - what's inside this PC and what holds it back: the processor's speed now, resting, driver time, threads waiting; memory in use, compressed, paging and each stick's speed; disks; board, BIOS, Secure Boot; screens and their refresh; hardware errors in 30 days. Fans, core temperatures and CPU watts need admin - not read. Reads only."); return 0; }
            string part = new[] { "cpu", "mem", "disk", "board", "screens", "errors" }.FirstOrDefault(a.Contains) ?? "", no = a.FirstOrDefault(z => z != part && z != "-j" && z != "--json");
            if (no != null) { Err(c, "hwinfo: no part \"" + no + "\" - one of: cpu, mem, disk, board, screens, errors"); return 2; }
            var hs = HwLive.Specs();
            var f = HwLive.GetFacts(false); var l = HwLive.Get(3); var g = part == "" ? GpuNow.Get(5) : null;
            if (a.Contains("-j") || a.Contains("--json")) { OL(c, AdeeboMeter.Json.Write(HwLive.ToDict(part, hs, f, l, g))); ToolLevel(null, HwLive.Rows(part, hs, f, l, g), -1); return 0; }   /* 21 Dec: $LEVEL as without -j */
            ShRows(c, HwLive.Rows(part, hs, f, l, g)); return 0;
        }
    }
}
