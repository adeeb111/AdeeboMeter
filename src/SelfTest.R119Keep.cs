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
            T("r119 keep: a token read that ends after the history was deleted writes nothing; a locked month is read again, not lost", () => box(dir =>
            {
                var bad = new List<string>(); var past = DateTime.Today.AddDays(-1); var pos = new Dictionary<string, string[]>(); var got = new List<Tuple<string, DateTime, double[]>> { Tuple.Create("Codex", past, new[] { 0, 0, 100.0, 20, 5 }), Tuple.Create("Codex", DateTime.Today, new[] { 0, 0, 7.0, 3, 1 }) };
                string f = Path.Combine(dir, "aidays-" + past.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) + ".csv"), kp = File.Exists(Store.PathOf("ai-tokens-pos.txt")) ? File.ReadAllText(Store.PathOf("ai-tokens-pos.txt")) : null;
                bool tok = Cfg.AiTokens, watch = Cfg.AgentWatch; Cfg.AiTokens = Cfg.AgentWatch = true;
                try
                {
                    int ep = Days.Epoch; Days.Clear(); if (AgentTokens.Finish(ep, got, pos, new AgentTokens.Ids()) || all(dir).Contains("Codex") || Days.Today("Codex") != null) bad.Add("written after the deletion: " + all(dir));
                    File.WriteAllText(f, past.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ",Codex,9,1,1,1,1,4,5\r\n"); ep = Days.Epoch;
                    using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) if (AgentTokens.Finish(ep, got, pos, new AgentTokens.Ids()) || Days.Today("Codex") != null) bad.Add("a locked month was passed over");
                    if (!AgentTokens.Finish(ep, got, pos, new AgentTokens.Ids()) || !File.ReadAllText(f).Contains(",Codex,9,1,101,21,6,4,5")) bad.Add("not added once the file was free: " + File.ReadAllText(f)); var d = Days.Today("Codex"); if (d == null || d.TokIn != 7) bad.Add("today's part");
                    /* 22 Dec (outside review): a switch turned off while it read; two months, the second one can't be written */
                    string was = all(dir); Cfg.AiTokens = false; if (AgentTokens.Finish(ep, got, pos, new AgentTokens.Ids())) bad.Add("kept with counting off"); Cfg.AiTokens = true; Cfg.AgentWatch = false; if (AgentTokens.Finish(ep, got, pos, new AgentTokens.Ids())) bad.Add("kept with agent watching off"); Cfg.AgentWatch = true;
                    if (all(dir) != was || Days.Today("Codex").TokIn != 7) bad.Add("written with a switch off");
                    var old = new DateTime(past.Year, past.Month, 1).AddDays(-3); Func<DateTime, string> line = z => z.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ",Codex,9,1,1,1,1,4,5\r\n"; string f0 = Path.Combine(dir, "aidays-" + old.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) + ".csv"); File.WriteAllText(f0, line(old)); File.WriteAllText(f, line(past));
                    var both = new List<Tuple<string, DateTime, double[]>> { Tuple.Create("Codex", old, new[] { 0, 0, 100.0, 20, 5 }), Tuple.Create("Codex", past, new[] { 0, 0, 100.0, 20, 5 }) };
                    using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read)) if (AgentTokens.Finish(ep, both, pos, new AgentTokens.Ids())) bad.Add("passed over with half of it saved");
                    if (File.ReadAllText(f0) != line(old)) bad.Add("the first month wasn't put back: " + File.ReadAllText(f0));
                    if (!AgentTokens.Finish(ep, both, pos, new AgentTokens.Ids()) || !File.ReadAllText(f0).Contains(",Codex,9,1,101,21,6,4,5") || !File.ReadAllText(f).Contains(",Codex,9,1,101,21,6,4,5")) bad.Add("not added once, to both: " + File.ReadAllText(f0) + File.ReadAllText(f));
                }
                finally { Cfg.AiTokens = tok; Cfg.AgentWatch = watch; if (kp != null) File.WriteAllText(Store.PathOf("ai-tokens-pos.txt"), kp); else Store.Delete("ai-tokens-pos.txt"); }
                end(bad);
            }));
            T("r119 keep: with recording off no check made of history is due; a stopped watch says how long it really watched", () =>
            {
                var bad = new List<string>(); bool h = Cfg.History;
                try { Cfg.History = true; int on = SoftRun.Ids().Count(); Cfg.History = false; var off = SoftRun.Ids().ToList(); if (off.Any(id => PageKeep.FromHistory.Any(z => PageKeep.Prefix + z == id)) || on - off.Count < 5) bad.Add("due with recording off: " + on + " and " + off.Count); if (SoftRun.Due(off, id => DateTime.Now, DateTime.Now, -1).Count + SoftRun.Late(off, id => DateTime.Now, DateTime.Now).Count != 0) bad.Add("never caught up"); }
                finally { Cfg.History = h; }
                var v = new MyNet.View { Secs = 120, Elapsed = 5.2, State = MyNet.State.Done, Ended = DateTime.Now }; if (v.Watched != 5.2) bad.Add("stopped after 5 seconds: " + v.Watched); v.Places.Add(new MyNet.Place { Cc = "CA" });
                var c = MyNet.Carry(v, 9, MyNet.Live); if (c.Watched != 5.2) bad.Add("a live watch with nothing yet: " + c.Watched); end(bad);
            });
            T("r119 keep: Windows' data by app that was asked for before the deletion isn't kept after it", () =>
            {
                var bad = new List<string>(); var was = AppBytes.Current; try { AppBytes.TestSet(new AppBytes.View { State = AppBytes.State.Ready, At = DateTime.Now }); int e0 = ToolMemory.Epoch; PageKeep.ForgetHistory(); AppBytes.Forget(); if (ToolMemory.Epoch == e0) bad.Add("a question under way can't tell"); if (AppBytes.Current.State == AppBytes.State.Ready) bad.Add("still shown"); }
                finally { AppBytes.TestSet(was); } end(bad);
            });
            T("r119 keep: free space in a kept drive check is read now; its own download is never the provider's fault; an outage has no green number", () =>
            {
                var bad = new List<string>(); var k = Checkups.NowSpace(new List<string[]> { new[] { "0", "Samsung 990", "SSD - healthy", "", "w" }, new[] { "2", "Space on Q:", "0.9 GB free of 150 GB", "", "w" } });
                if (!k.Any(r => r[1] == "Samsung 990") || k.Any(r => r[1] == "Space on Q:") || k.Count(r => r[1].StartsWith("Space on ", StringComparison.Ordinal)) != PcHealth.SpaceRows().Count) bad.Add("kept space: " + string.Join("; ", k.Select(r => r[1] + " " + r[2])));
                var full = new ToolMemory.Res { Id = "disk", At = DateTime.Now, Rows = new List<string[]> { new[] { "0", "Samsung 990", "SSD - healthy", "", "w" }, new[] { "2", "Space on Q:", "0.9 GB free of 150 GB", "", "w" } } };
                if (ToolMemory.Level(full) != 2 || ToolMemory.Level(SectionSay.WithSpace(full, new List<string[]> { new[] { "0", "Space on Q:", "30 GB free of 150 GB", "", "w" } })) != 0) bad.Add("the Storage row stays red");
                using (var held = new System.Threading.ManualResetEvent(false)) using (var done = new System.Threading.ManualResetEvent(false))
                {
                    var hold = new System.Threading.Thread(() => HwLive.HoldForTest(() => { held.Set(); done.WaitOne(3000); })) { IsBackground = true }; hold.Start(); held.WaitOne(2000);
                    var w = System.Diagnostics.Stopwatch.StartNew(); HwLive.Drop(); HwLive.Release(); long ms = w.ElapsedMilliseconds; done.Set(); hold.Join(4000); if (ms > 500) bad.Add("the window waited " + ms + " ms for a hardware reading");
                }
                foreach (Situation.Kind kd in new[] { Situation.Kind.Down, Situation.Kind.Slow }) { var sr = new Situation.Result(); sr.Found.Add(new Situation.Finding { K = kd, Lv = 2 }); if (FullView.NothingAnswers(sr) != (kd == Situation.Kind.Down)) bad.Add("tile: " + kd); }
                end(bad);
            });
            T("r119 keep: programs open before the deletion are not written after it", () => box(dir =>
            {
                var bad = new List<string>(); var app = new List<AppStat> { new AppStat { Name = "zzbefore", Cpu = 20, Mem = 400L << 20 } };
                try
                {
                    AppTrack.ResetForTest(); AppHistory.ResetForTest(); AppHistory.Record(app, app, DateTime.Now); if (AppHistory.TrackedForTest != 1) bad.Add("nothing was tracked");
                    Ledger.Clear(); if (AppHistory.TrackedForTest != 0) bad.Add("the running hour stays"); AppTrack.Flush(); if (all(dir).Contains("zzbefore")) bad.Add("written at the close: " + all(dir));
                    AppHistory.Record(app, app, DateTime.Now); AppTrack.Flush(); if (!all(dir).Contains("zzbefore")) bad.Add("what comes after isn't kept");
                    var ev = new Timeline(); ev.Add(1, "net", "zz test"); ev.Clear(); if (ev.Recent(9).Count != 0) bad.Add("recent events stay");
                }
                finally { AppTrack.ResetForTest(); AppHistory.ResetForTest(); } end(bad);
            }));
            T("r119 keep: the drive walk waits for the picked hour, and for the soft run's own checks", () =>
            {
                var bad = new List<string>(); var d = new DateTime(2026, 12, 22, 10, 55, 0);
                if (DriveCheck.QuietMay(d, 11, true, 9999)) bad.Add("before the hour"); if (!DriveCheck.QuietMay(d.AddMinutes(6), 11, true, 300)) bad.Add("after the hour"); if (DriveCheck.QuietMay(d.AddMinutes(6), 11, false, 300)) bad.Add("before the soft run's checks");
                if (!DriveCheck.QuietMay(d, -1, false, 1800)) bad.Add("left alone for half an hour"); if (!DriveCheck.QuietMay(d, -2, false, 300)) bad.Add("no soft run: the weekly check as before"); end(bad);
            });
            T("r119 keep: a new install stays new until nearly every check has its answer", () =>
            {
                var bad = new List<string>(); var ids = Enumerable.Range(0, 68).Select(i => "c" + i).ToList();
                if (!SoftRun.NewHere(ids, id => int.Parse(id.Substring(1)) < 15 ? DateTime.Now : (DateTime?)null)) bad.Add("15 of 68 done isn't settled"); if (SoftRun.NewHere(ids, id => int.Parse(id.Substring(1)) < 64 ? DateTime.Now : (DateTime?)null)) bad.Add("4 left is"); end(bad);
            });
            T("2.0 keep: a screen reader's leftovers go once it is quiet, or once a minute while it never is - and never with no reader", () =>
            {
                var bad = new List<string>(); if (ReaderRest.Due(0, 99999, 99999)) bad.Add("with no reader"); if (ReaderRest.Due(50, 500, 3000)) bad.Add("while it is still reading");
                if (!ReaderRest.Due(50, 4000, 5000)) bad.Add("not when it has gone quiet"); if (!ReaderRest.Due(50, 100, 60000)) bad.Add("not after a minute of reading");
                if (ReaderRest.Late < 10 * 60000) bad.Add("the late look comes before Windows drops a reader that quit"); end(bad);
            });
            T("r119 keep: memory is tidied once a day with the window open too, never while someone is at the PC", () =>
            {
                var bad = new List<string>(); if (AppCtx.TrimFrom(false) != 72 || AppCtx.TrimFrom(true) != 99) bad.Add("the clean-up starts at another size");
                    Nics.Forget(); int nr = Nics.Reads; Nics.All(); Nics.All(); if (Nics.Reads - nr > 1) bad.Add("the adapters were read twice in a row");
                    int sr = 0; var sck = new Security.Check { Id = "share-test", Title = "t", Group = "pc", Run = (mm, ss) => { sr++; return new List<string[]> { new[] { "0", "a", "b", "", "" } }; } };
                    try { Security.Share = true; Security.RunOne(sck, null, null)[0][1] = "changed"; if (Security.RunOne(sck, null, null)[0][1] != "a" || sr != 1) bad.Add("a shared check was read twice or handed out changed"); } finally { Security.Share = false; }
                    Security.RunOne(sck, null, null); if (sr != 2) bad.Add("a pressed check answered from the background run"); Security.Unshare();
                    int nr3 = 0; var nck = new Security.Check { Id = "share-test-3", Title = "t", Group = "pc", Run = (mm, ss) => { nr3++; return new List<string[]> { new[] { "3", "a", "no answer", "", "w" } }; } };
                    try { Security.Share = true; Security.RunOne(nck, null, null); Security.RunOne(nck, null, null); if (nr3 != 2) bad.Add("a check that got no answer was shared as one"); } finally { Security.Share = false; Security.Unshare(); }
                    long hu, hh; if (!Native.MainHeap(out hu, out hh) || hu <= 0 || hh < hu) bad.Add("the main heap reads " + hu + " of " + hh);
                    if (!AppCtx.DailyTrim(25, false, 400) || !AppCtx.DailyTrim(25, true, 1900)) bad.Add("not after a day"); if (AppCtx.DailyTrim(25, true, 400) || AppCtx.DailyTrim(25, false, 10) || AppCtx.DailyTrim(5, false, 9000)) bad.Add("while the PC is in use, or too often");
                if (DriveCheck.DutyFor(false, false, 100) >= DriveCheck.DutyFor(false, false, 5) || DriveCheck.DutyFor(true, false, 5) > 1.5f) bad.Add("the drive walk's pace"); end(bad);
            });
            T("r119 keep: nothing runs in the background before the hour you picked", () =>
            {
                var bad = new List<string>(); var ten = new DateTime(2026, 12, 22, 10, 0, 0); if (SoftRun.HourCame(ten, 22)) bad.Add("at 10:00 with 22:00 picked"); if (!SoftRun.HourCame(ten.AddHours(12), 22) || !SoftRun.HourCame(ten, 10) || !SoftRun.HourCame(ten, -1)) bad.Add("held back too long"); end(bad);
            });
        }
    }
}
