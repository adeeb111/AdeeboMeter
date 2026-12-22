// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec, the outside review (findings 9 to 20): what was deleted never returns, what happened with recording off is never
    // written, one answer to "does this model fit", snapshots an agent can trust, and the hour you picked
    static partial class SelfTest
    {
        static partial void R119KeepTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            Action<Action<string>> box = act =>
            {
                string keep = Ledger.DirOverride, dir = Path.Combine(Path.GetTempPath(), "am-keep-" + Guid.NewGuid().ToString("N").Substring(0, 8)); bool hist = Cfg.History, dt = Days.Testing, tt = AgentTimeline.Testing; Directory.CreateDirectory(dir);
                try { Ledger.DirOverride = dir; Cfg.History = true; Days.Testing = false; AgentTimeline.Testing = true; AgentTimeline.Clear(); Days.ResetForTest(); act(dir); }
                finally { AgentTimeline.Clear(); Ledger.DirOverride = keep; Cfg.History = hist; Days.Testing = dt; AgentTimeline.Testing = tt; Days.ResetForTest(true); try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            };
            Func<DateTime, double, AgentTimeline.Point> pt = (t, cpu) => new AgentTimeline.Point { T = t, Agents = 1, Cpu = cpu };
            Func<string, string> all = dir => string.Join("|", Directory.GetFiles(dir).Select(f => File.ReadAllText(f)));
            T("r119 keep: agents' statistics deleted with the history don't come back at quit", () => box(dir =>
            {
                var bad = new List<string>(); var t = DateTime.Now;
                Days.Add("Claude Code", 60, 5); Days.Save(); AgentTimeline.Add(pt(t.AddMinutes(-3), 11), t.AddMinutes(-3)); AgentTimeline.Say(new AgentTimeline.Event { T = t, Kind = "started", Agent = "Claude Code" });
                if (!all(dir).Contains("Claude Code,60")) bad.Add("today's minutes weren't kept to begin with: " + all(dir)); int before = Days.Epoch;
                if (Ledger.Clear() != 0) bad.Add("a file was left");
                if (Days.Epoch == before) bad.Add("a read under way can't tell the history was deleted"); Days.Save(); AgentTimeline.Flush();
                if (all(dir).Trim('|', ' ') != "") bad.Add("written again after the deletion: " + all(dir)); if (Days.Since(DateTime.Today).Count != 0 || Days.Today("Claude Code") != null) bad.Add("still in memory");
                Days.Add("Claude Code", 2, 0); Days.Save(); if (!all(dir).Contains("Claude Code,2,")) bad.Add("what comes after the deletion isn't kept: " + all(dir)); end(bad);
            }));
            T("r119 keep: what agents did with recording off is shown, and never written once it is on again", () => box(dir =>
            {
                var bad = new List<string>(); var t = DateTime.Now; Cfg.History = false;
                Days.Add("Codex", 30, 1); AgentTimeline.Add(pt(t.AddMinutes(-10), 77), t.AddMinutes(-10)); AgentTimeline.Add(pt(t.AddMinutes(-8), 78), t.AddMinutes(-8)); AgentTimeline.Say(new AgentTimeline.Event { T = t.AddMinutes(-9), Kind = "started", Agent = "Codex" });
                Days.Save(); AgentTimeline.Flush(); var d = Days.Today("Codex"); if (d == null || d.Minutes != 30) bad.Add("not shown while the app is open");
                Cfg.History = true; Days.Add("Codex", 5, 1); AgentTimeline.Add(pt(t.AddMinutes(-4), 12), t.AddMinutes(-4)); AgentTimeline.Say(new AgentTimeline.Event { T = t.AddMinutes(-3), Kind = "closed", Agent = "Codex" }); Days.Save(); AgentTimeline.Flush();
                string s = all(dir); if (s.Contains("Codex,35") || s.Contains(",77") || s.Contains(",78") || s.Contains("started")) bad.Add("the time with recording off was written: " + s);
                if (!s.Contains("Codex,5,") || !s.Contains(",12,") || !s.Contains("closed")) bad.Add("the time with recording on wasn't: " + s); d = Days.Today("Codex"); if (d == null || d.Minutes != 35) bad.Add("today's total on the page"); end(bad);
            }));
            T("r119 keep: Can I start, What fits right now and the model list give one answer about a model", () =>
            {
                var bad = new List<string>(); var say = new Dictionary<string, string[]> { { "gpu", new[] { "ready", "fits" } }, { "tight", new[] { "reduce", "tight" } }, { "partly", new[] { "reduce", "tight" } }, { "no", new[] { "no", "not_now" } }, { "unknown", new[] { "unknown", "unknown" } } }; var seen = new HashSet<string>();
                foreach (double file in new[] { 2, 5, 6.3, 20, 42, 90 }) foreach (double vram in new[] { double.NaN, 0.5, 7, 22 }) foreach (double ram in new[] { double.NaN, 1, 16, 48 })
                        {
                            double need = file * 1.15 + 0.5; string f = AgentLab.FitOf(need, vram, ram), at = file + " GB, card " + vram + ", memory " + ram; seen.Add(f);
                            var door = (string)AgentDoor.Decide("local_model", file, double.NaN, new AgentDoor.In { Cpu = 5, VramFree = vram, RamFree = ram, Cores = 8 })["verdict"];
                            var plan = AgentPlan.ModelIn(file, need, new AgentPlan.Env { At = DateTime.Now, Cpu = 5, RamFree = ram, Card = double.IsNaN(vram) ? null : new GpuNow.Snap { Real = true, DedTotalMb = 8 * 1024 + vram * 1024, DedUsedMb = 8 * 1024 } }).Verdict;
                            var l = new List<AgentLab.Model> { new AgentLab.Model { Mb = file * 1024 } }; AgentLab.Fit(l, vram * 1024, ram * 1024, double.IsNaN(vram) ? double.NaN : 32768);
                            if (door != say[f][0] || plan != say[f][1] || l[0].Fit != f) bad.Add(at + ": " + f + " / " + door + " / " + plan + " / " + l[0].Fit);
                        }
                if (seen.Count != 5) bad.Add("not every answer was tried: " + string.Join(",", seen)); if (AgentLab.FitOf(23.5, 7, 48) != "partly") bad.Add("20 GB file, 7 GB card, 48 GB memory: " + AgentLab.FitOf(23.5, 7, 48)); end(bad.Take(6).ToList());
            });
            T("r119 keep: a snapshot's id belongs to this run, and one over a day old is refused", () =>
            {
                var bad = new List<string>(); Func<string, Dictionary<string, object>, Tuple<bool, string>> ask = (tool, a) => AgentDoor.Answer(tool, a, M);
                Func<string> take = () => (string)((Dictionary<string, object>)Json.Parse(ask("snapshot", new Dictionary<string, object>()).Item2))["id"]; string one = take(), two = take();
                if (one == two || !System.Text.RegularExpressions.Regex.IsMatch(one, "^s[0-9]+-[0-9a-f]{8}$")) bad.Add("ids: " + one + ", " + two);
                Func<string, bool> ok = id => ask("verify", new Dictionary<string, object> { { "id", id } }).Item1;
                if (!ok(one)) bad.Add("a fresh one is refused"); if (ok(one.Split('-')[0]) || ok(one.Split('-')[0] + "-00000000")) bad.Add("an id from another run is taken");
                AgentDoor.AgeForTest(one, 23); if (!ok(one)) bad.Add("23 hours old is refused"); AgentDoor.AgeForTest(one, 1.1); if (ok(one)) bad.Add("over 24 hours old is taken"); if (!ok(two)) bad.Add("the other one went with it"); end(bad);
            });
            T("r119 keep: memory is tidied once a day with the window open too, never while someone is at the PC", () =>
            {
                var bad = new List<string>(); if (!AppCtx.DailyTrim(25, false, 400) || !AppCtx.DailyTrim(25, true, 1900)) bad.Add("not after a day"); if (AppCtx.DailyTrim(25, true, 400) || AppCtx.DailyTrim(25, false, 10) || AppCtx.DailyTrim(5, false, 9000)) bad.Add("while the PC is in use, or too often");
                if (DriveCheck.DutyFor(false, false, 100) >= DriveCheck.DutyFor(false, false, 5) || DriveCheck.DutyFor(true, false, 5) > 1.5f) bad.Add("the drive walk's pace"); end(bad);
            });
            T("r119 keep: nothing runs in the background before the hour you picked", () =>
            {
                var bad = new List<string>(); var ten = new DateTime(2026, 12, 22, 10, 0, 0); if (SoftRun.HourCame(ten, 22)) bad.Add("at 10:00 with 22:00 picked"); if (!SoftRun.HourCame(ten.AddHours(12), 22) || !SoftRun.HourCame(ten, 10) || !SoftRun.HourCame(ten, -1)) bad.Add("held back too long"); end(bad);
            });
        }
    }
}
