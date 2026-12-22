// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec (the wrong-answer round): two places never give two answers to one question, and an answer says how sure it is
    static partial class SelfTest
    {
        static partial void R119AnswersTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> End = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            Func<double, double, double, double, double, PcRecord.Pt> Pt = (cpu, mem, commit, faults, limit) => new PcRecord.Pt { T = DateTime.Now, Cpu = cpu, Mem = mem, Commit = commit, Faults = faults, Limit = limit, Busy = 5, DiskMs = 2, Perf = 100, Dpc = 1, Net = 20, Gw = 3 };
            T("r119 answers: one reason for a held-back processor, and a plan's name isn't misread", () =>
            {
                var bad = new List<string>();
                if (HwLive.PlanSaves("ASUS Recommended") || HwLive.PlanSaves("Balanced") || HwLive.PlanSaves("") || HwLive.PlanSaves(null)) bad.Add("a plan that doesn't save power");
                foreach (var p in new[] { "Power saver", "Quiet", "Eco mode", "Lenovo Battery Saver" }) if (!HwLive.PlanSaves(p)) bad.Add(p);
                if (HwLive.HeldWhy(77, false, false, "ASUS Recommended") != "a firmware limit: heat or power") bad.Add("firmware: " + HwLive.HeldWhy(77, false, false, "ASUS Recommended"));
                if (HwLive.HeldWhy(77, true, true, "") != "battery saver" || HwLive.HeldWhy(100, false, true, "Eco") != "running on battery" || HwLive.HeldWhy(100, false, false, "Eco") != "the power plan" || HwLive.HeldWhy(double.NaN, false, false, "Balanced") != "heat or a power limit") bad.Add("the order");
                string said = HwTools.HeldSaid(new HwTests.CpuResult { PerfAvg = 72, PerfFirst = 72, PerfLast = 72, Limit = 77 }, false, false, "ASUS Recommended"); if (!said.Contains("firmware") || !said.Contains("77%") || said.Contains("plan")) bad.Add("the test said: " + said);
                End(bad);
            });
            T("r119 answers: a past crash is never what holds this PC back now", () =>
            {
                var bad = new List<string>(); int lv; var f = new HwLive.Facts { Whea = 0, BlueScreens = 1, GpuResets = 0 };
                var h = HwLive.Holding(null, f, new HwLive.Live { Limit = 77 }, null); if (h.Count != 2 || h[0].Where != "cpu") bad.Add("order: " + string.Join(" | ", h.Select(z => z.Text)));
                if (HwLive.Headline(h, out lv) != "1 thing is holding this PC back" || !HwLive.Said(h).Contains("Not what slows it now: Windows crashed")) bad.Add("said: " + HwLive.Said(h));
                var d = HwLive.ToDict("", null, f, new HwLive.Live { Limit = 77 }, null); if (((List<object>)d["holding_back"]).Count != 1 || ((List<object>)d["errors_in_30_days"]).Count != 1) bad.Add("the assistants' lists");
                End(bad);
            });
            T("r119 answers: pages read back with room left isn't a full memory", () =>
            {
                var bad = new List<string>();
                if (Limits.Short(81, 62, 900) || Limits.Short(79, double.NaN, 900) || Limits.Short(95, 62, 10)) bad.Add("called short");
                if (!Limits.Short(91, 62, 900) || !Limits.Short(60, 95, 0) || !Limits.Short(60, 88, 900)) bad.Add("not called short");
                var x = new Situation.In { Cpu = 20, Mem = 81, Disk = 5 }; PcRecord.Into(x, Enumerable.Range(0, 20).Select(i => Pt(20, 81, 62, 900, 100)).ToList()); if (x.MemLv != 0) bad.Add("the judge: " + x.MemLv);
                x = new Situation.In { Cpu = 20, Mem = 93, Disk = 5 }; PcRecord.Into(x, Enumerable.Range(0, 20).Select(i => Pt(20, 93, 70, 900, 100)).ToList()); if (x.MemLv != 2) bad.Add("a real shortage: " + x.MemLv);
                End(bad);
            });
            T("r119 answers: the provider's report judges this PC as Home does, and never clears what it didn't measure", () =>
            {
                var bad = new List<string>(); Func<PcRecord.Pt, string[]> Row = p => IspReport.PcRow(Enumerable.Range(0, 20).Select(i => p).ToList());
                var held = Row(Pt(79, 79, 62, 5, 77)); if (held[0] == "0" || held[2].Contains("isn't the computer") || !held[2].Contains("held back")) bad.Add("held back: " + held[0] + " " + held[2]);
                var fine = Row(Pt(20, 40, 40, 5, 100)); if (fine[0] != "0" || !fine[2].Contains("isn't the computer")) bad.Add("fine: " + fine[0] + " " + fine[2]);
                var none = new PcRecord.Pt { T = DateTime.Now, Cpu = double.NaN, Mem = double.NaN, Commit = double.NaN, Busy = double.NaN, DiskMs = double.NaN, Faults = double.NaN, Perf = double.NaN, Dpc = double.NaN, Limit = double.NaN };
                var blind = Row(none); if (blind[0] != "3" || blind[2].Contains("isn't the computer")) bad.Add("blind: " + blind[0] + " " + blind[2]);
                var part = Row(new PcRecord.Pt { T = DateTime.Now, Cpu = 10, Mem = double.NaN, Commit = double.NaN, Busy = 5, DiskMs = 2, Faults = double.NaN, Perf = 100, Dpc = 1, Limit = 100 }); if (part[0] != "3" || part[2].Contains("isn't the computer")) bad.Add("partly: " + part[0] + " " + part[2]);
                End(bad);
            });
            T("r119 answers: the week's slow spells - the line's minutes only, joined, never an outage, a VPN or another network", () =>
            {
                var bad = new List<string>(); var date = new DateTime(2026, 12, 20); var day = new History.Day();
                Action<int, double, double, double, string, string> Add = (min, gw, net, loss, key, link) => { var x = Enumerable.Repeat(double.NaN, 15).ToArray(); x[0] = min * 60; x[1] = 1; x[2] = 10; x[3] = 40; x[5] = gw; x[6] = net; x[11] = loss; day.M.Add(x); day.Net.Add(key); day.Link.Add(link); };
                for (int i = 0; i < 30; i++) Add(1200 + i, 3, i == 7 ? 180 : 160, 10, "home", "");
                for (int i = 0; i < 5; i++) Add(1300 + i, 3, 20, 0, "home", ""); for (int i = 0; i < 5; i++) Add(1310 + i, 3, 200, 50, "home", "v"); for (int i = 0; i < 5; i++) Add(1320 + i, 3, 200, 50, "cafe", ""); for (int i = 0; i < 5; i++) Add(1330 + i, 3, 200, 100, "home", "");
                var o = new Outages.O { From = date.AddMinutes(1330), To = date.AddMinutes(1336) };
                var l = IspReport.Slow(date, day, "home", 20, new List<Outages.O> { o }); if (l.Count != 1 || l[0].Minutes != 30 || l[0].Ms != 180) bad.Add(l.Count + " spells: " + string.Join(" | ", l.Select(IspReport.SpellText)));
                else { string s = IspReport.SpellText(l[0]); if (!s.Contains("20:00-20:29") || !s.Contains("30 minutes") || s.Contains("outage")) bad.Add(s); }
                End(bad);
            });
            T("r119 answers: the security check counts a Windows that didn't answer, and never says fine for it", () =>
            {
                var rows = new List<string[]> { new[] { "0", "Firewall", "on", "", "w", "" }, new[] { "3", "Windows fixes", "Windows didn't answer within 10 seconds", "", "i", "" } };
                var v = PcSecure.Verdict(rows, false)[0]; if (v[0] == "0" || !v[2].Contains("1 part couldn't be checked")) throw new InvalidOperationException(v[0] + " " + v[2]);
            });
            T("r119 answers: averages weigh by time, and nothing to compare is can't tell", () =>
            {
                var bad = new List<string>(); double w = AgentDoor.CpuOf(new[] { Tuple.Create(300.0, 35.0), Tuple.Create(2.0, 0.0), Tuple.Create(2.0, 0.0) }); if (Math.Abs(w - 10500 / 304.0) > 0.01) bad.Add("average " + w);
                if (AgentDoor.CpuOf(new Tuple<double, double>[0]) != 0 || AgentDoor.CpuOf(new[] { Tuple.Create(0.0, 10.0), Tuple.Create(0.0, 20.0) }) != 15) bad.Add("no minutes");
                foreach (var c in new[] { new[] { 0, 0, 0 }, new[] { 0, 90, 0 }, new[] { 90, 0, 0 }, new[] { 90, 90, 0 } }) if (!Proof.CantTell(c[0], c[1], c[2]).StartsWith(Proof.NoCompare, StringComparison.Ordinal)) bad.Add(string.Join(",", c));
                if (Proof.CantTell(90, 90, 4) != "") bad.Add("a recording there");
                End(bad);
            });
            T("r119 answers: two figures for a held-back processor are each said for what they are", () =>
            {
                var bad = new List<string>(); Func<double, string> Said = p => HwTools.HeldSaid(new HwTests.CpuResult { PerfAvg = p, PerfFirst = p, PerfLast = p, Limit = 77 }, false, false, "Balanced");
                if (Said(86).Contains("allows") || !Said(86).Contains("The limit itself is set to 77%") || !Said(86).Contains("short bursts")) bad.Add("86: " + Said(86));
                if (Said(72).Contains("bursts") || !Said(72).Contains("77%")) bad.Add("72: " + Said(72));
                End(bad);
            });
            T("r119 answers: Replay's headline and its dots follow one rule", () =>
            {
                var bad = new List<string>(); double pct; int pc, lan, net;
                if (FullView.ReplayWhy("Held:75", out pct) != Situation.Kind.Held || pct != 75) bad.Add("Held:75");
                if (FullView.ReplayWhy("NamesSlow", out pct) != Situation.Kind.NamesSlow || !double.IsNaN(pct) || FullView.ReplayWhy("", out pct) != Situation.Kind.None || FullView.ReplayWhy("7:1", out pct) != Situation.Kind.None || FullView.ReplayWhy("Nonsense", out pct) != Situation.Kind.None) bad.Add("codes");
                pc = lan = net = 0; if (FullView.ReplayDots(2, Situation.Kind.Held, ref pc, ref lan, ref net) != 2 || pc != 2 || lan != 0 || net != 0) bad.Add("held back: " + pc + lan + net);
                pc = lan = net = 0; if (FullView.ReplayDots(1, Situation.Kind.LinkLoss, ref pc, ref lan, ref net) != 1 || pc != 0 || lan != 1) bad.Add("link");
                pc = lan = net = 0; if (FullView.ReplayDots(2, Situation.Kind.Loss, ref pc, ref lan, ref net) != 2 || net != 2 || pc != 0) bad.Add("line");
                pc = lan = net = 0; if (FullView.ReplayDots(1, Situation.Kind.NamesSlow, ref pc, ref lan, ref net) != 1 || pc + lan + net != 0) bad.Add("names");
                pc = 2; lan = 0; net = 3; if (FullView.ReplayDots(0, Situation.Kind.None, ref pc, ref lan, ref net) != 2) bad.Add("a red reading under a fine headline");
                pc = lan = 0; net = 3; if (FullView.ReplayDots(3, Situation.Kind.None, ref pc, ref lan, ref net) != 0) bad.Add("not judged isn't a problem");
                var r = Situation.Judge(new Situation.In { Cpu = 55, Mem = 77, Disk = 5, HeldShare = 1, Held = 75 }); var f = r.Worst(Situation.Part.Pc); if (f == null || f.K != Situation.Kind.Held) bad.Add("the judge");
                if (!Brain.WhyCode(r).StartsWith(r.Top.K.ToString(), StringComparison.Ordinal) || Brain.WhyCode(null) != "") bad.Add("why: " + Brain.WhyCode(r));
                string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-why-" + Guid.NewGuid().ToString("N")), was = History.DirOverride;
                try
                {
                    History.DirOverride = dir; System.IO.Directory.CreateDirectory(dir); var at = new DateTime(2026, 12, 20, 3, 48, 0); var v = Enumerable.Repeat(1.0, 14).ToArray();
                    string old = History.MinuteLine(at.AddMinutes(1), v, "aa", 1, 2, "w", ""); System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "2026-12-20.csv"), History.MinuteLine(at, v, "aa", 1, 2, "w", "Held:75") + "\r\n" + old.Substring(0, old.Length - 1) + "\r\n"); var d = History.Load(at.Date);
                    if (d.M.Count != 2 || d.Why.Count != 2 || d.Why[0] != "Held:75" || d.Why[1] != "" || d.Link[0] != "w") bad.Add("kept: " + d.M.Count + " " + string.Join("|", d.Why));
                }
                finally { History.DirOverride = was; try { System.IO.Directory.Delete(dir, true); } catch (System.IO.IOException) { } }
                End(bad);
            });
            T("r119 answers: Home's PC number is the one the judge named", () =>
            {
                var bad = new List<string>(); var held = new Situation.Finding { K = Situation.Kind.Held, Lv = 2, Pct = 75 }; var mem = new Situation.Finding { K = Situation.Kind.Memory, Lv = 2, Pct = 93 };
                if (FullView.PcTileMemory(2, held, 77, 52) || FullView.PcTileMemory(2, held, 90, 52)) bad.Add("memory shown for a held-back processor");
                if (!FullView.PcTileMemory(2, mem, 93, 99)) bad.Add("a memory fault without its number"); if (FullView.PcTileMemory(1, null, 77, 10)) bad.Add("nothing named");
                if (!FullView.PcTileMemory(0, null, 88, 20) || FullView.PcTileMemory(0, null, 77, 20) || FullView.PcTileMemory(0, null, double.NaN, 20)) bad.Add("nothing wrong");
                End(bad);
            });
            T("r119 answers: a start-up app with no publisher is a reading, and Reading... has an end", () =>
            {
                var bad = new List<string>(); if (PcMore.PublisherSaid("") != "publisher not given" || PcMore.PublisherSaid(null) != "publisher not given" || PcMore.PublisherSaid("Contoso") != "Contoso") bad.Add("publisher");
                var t = (Dictionary<string, object>)((Dictionary<string, object>)Json.ParseWhole(Trust.Add("run_check", new Dictionary<string, object>(), "{\"check\":\"startup\",\"rows\":[{\"level\":\"3\",\"name\":\"App\",\"value\":\"" + PcMore.PublisherSaid("") + "\",\"evidence\":\"w\"}]}", new Monitor())))["trust"]; if (((List<object>)t["sensors_missing"]).Count != 0) bad.Add("called missing");
                var at = new DateTime(2026, 12, 22, 4, 0, 0); if (FullView.StartupLate(DateTime.MinValue, at) || FullView.StartupLate(at, at.AddSeconds(FullView.StartupWaitSec - 1)) || !FullView.StartupLate(at, at.AddSeconds(FullView.StartupWaitSec))) bad.Add("the wait");
                End(bad);
            });
            T("r119 answers: trust - a grey fact isn't a missing sensor, and every answer says how sure it is", () =>
            {
                var bad = new List<string>(); var none = new Dictionary<string, object>(); var m = new Monitor();
                Func<string, string, Dictionary<string, object>> Tr = (tool, json) => (Dictionary<string, object>)((Dictionary<string, object>)Json.ParseWhole(Trust.Add(tool, none, json, m)))["trust"];
                Func<string, string, string, string> Rw = (l, v, ev) => "{\"level\":\"" + l + "\",\"name\":\"" + (v == "" ? "Empty" : v) + "\",\"value\":\"" + v + "\",\"evidence\":\"" + ev + "\"}";
                var t = Tr("run_check", "{\"check\":\"mypc\",\"rows\":[" + string.Join(",", Rw("-1", "HEAD", ""), Rw("3", "585 cycles", "w"), Rw("0", "on", "w"), Rw("3", "couldn't be read", "u"), Rw("3", "Teams", "i")) + "]}");
                var miss = (List<object>)t["sensors_missing"]; if (miss.Count != 1 || (string)miss[0] != "couldn't be read" || (double)t["sample_count"] != 3 || (string)t["confidence"] != "medium") bad.Add("run_check: " + Json.Write(t));
                t = Tr("what_happened", "{\"incidents\":[{\"id\":7,\"probable\":\"Can't tell: there is no recording\"}],\"coverage\":{\"coverage_pct\":100,\"recorded_minutes\":600}}"); if (!((List<object>)t["sensors_missing"]).Any(z => ((string)z).Contains("incident 7"))) bad.Add("what_happened: " + Json.Write(t));
                foreach (var tool in Memory.Tools.Concat(Mcp.Tools.Select(x => x[0])).Distinct().Where(x => x != "capabilities" && x != "check_destination" && x != "pc_report"))
                {
                    t = Tr(tool, "{\"x\":1}"); string c = t.ContainsKey("confidence") ? (string)t["confidence"] : "-", why = t.ContainsKey("confidence_why") ? (string)t["confidence_why"] : "";
                    if (why == "" || !new[] { "high", "medium", "low", "unknown", Trust.NotRated }.Contains(c) || (c == Trust.NotRated) != (why == Trust.NotRatedWhy) || c == "high" || c == "medium") bad.Add(tool + ": " + c + " / " + why);
                }
                t = Tr("isp_passport", "{\"months\":[{\"month\":\"2026-12\",\"hours_measured\":200,\"problem_minutes\":10},{\"month\":\"2026-11\",\"hours_measured\":3,\"problem_minutes\":null}]}"); if ((string)t["confidence"] != "high" || ((List<object>)t["sensors_missing"]).Count != 1) bad.Add("isp_passport: " + Json.Write(t));
                t = Tr("sessions", "{\"sessions\":[1,2,3,4],\"coverage\":{\"coverage_pct\":20}}"); if ((string)t["confidence"] != "low") bad.Add("little recorded: " + t["confidence"]);
                End(bad);
            });
        }
    }
}
