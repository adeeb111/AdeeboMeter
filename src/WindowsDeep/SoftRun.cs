// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// The daily soft run (1.1.9, Adeeb 19 Dec: "a soft run before you open the page, every day once and with low priority ... and
// you click run again and all the stuff will do in front of you. And if it can't finish, show old data").
//   - what: the read-only checks PC Care, My Internet and Security show. Each answer goes to ToolMemory as it finishes, with its
//     time - a page opens with them at once, and a run cut short loses nothing. The oldest answer is refreshed first
//   - when: once a day, while the PC has been idle 5 minutes (or after an hour you pick), on mains power, no game or full-screen
//     app, PC not busy - the weekly drive check's own rules (DriveCheck.Quiet). The two never run together
//   - 22 Dec (Adeeb: "whatever takes longer should have been inside soft run, I mean more than 2 seconds"): every page's check that
//     can take over 2 seconds is a job here, or says why not in SoftPages (the self-test holds it)
//     22 Dec: an answer a day old, or none, is caught up on while the PC is in use, one check every few seconds (Late, below)
//   - how light: one check at a time, on a thread in Windows' background mode, each with its own time limit; 5 minutes a day at
//     most (2 and 10 in Settings). Coming back to the PC stops it
//   - never: a speed test. Every check reads this PC only, but three: Where's the break? sends a few pings and a lookup (22 Dec); 25 Dec: ten empty
//     connections to the broker you picked, and five to the server of your newest saved stream link,
//     and with Trading shown the clock check, which asks the sign-in page check's own address for the time. Nothing runs when AdeeboMeter is closed
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AdeeboMeter
{
    static class SoftRun
    {
        public const double FreshHours = 20;   /* an answer younger than this is today's */
        public const string SecPrefix = "sec:";   /* a Security check's kept answer: sec:<check id> */
        internal sealed class Job { public string Id = ""; public int Secs = 45; public Func<Monitor, Toolkit.Run, List<string[]>> Do; }
        static Job J(string id, int secs, Func<Monitor, Toolkit.Run, List<string[]>> f) { return new Job { Id = id, Secs = secs, Do = f }; }
        // the same calls the Toolbox makes (FullView.Tools2); the self-test checks that every id is a tool there with no boxes to fill
        static List<Job> jobs;
        internal static List<Job> Jobs
        {
            get
            {
                if (jobs != null) return jobs;
                var l = new List<Job> {
                    // PC Care's own cards
                    J("disk", 45, (m, r) => PcHealth.Disk(m)), J("pressure", 45, (m, r) => PcHealth.Pressure(m)), J("battery", 45, (m, r) => PcHealth.Battery()), J("drivers", 60, (m, r) => Picks.Drivers(r)),
                    J("winupdate", 60, (m, r) => UpdateBreak.Run()), J("crash", 45, (m, r) => PcHealth.Crashes()), J("bsod", 45, (m, r) => PcMore.BlueScreens()), J("pcsecure", 60, (m, r) => PcSecure.Run(m, r)),
                    J("unwanted", 60, (m, r) => Unwanted.Check(m, r)), J("startup", 45, (m, r) => PcMore.Startup()), J("tidy", 60, (m, r) => MoreTools.Tidy(m, r)),
                    // what Windows knows and never says
                    J("fullspeed", 45, (m, r) => PcKnows.FullSpeed(m, r)), J("charger", 30, (m, r) => PcKnows.Charger(r)), J("woke", 30, (m, r) => PcKnows.Woke()), J("browserext", 30, (m, r) => PcKnows.Extensions()),
                    J("bluetooth", 30, (m, r) => OverTime.Bluetooth()), J("svcfail", 30, (m, r) => MoreTools.FailedServices()),
                    // My Internet: the parts that only read this PC
                    J("gateway", 30, (m, r) => RoutingTools.Gateway(m)), J("dupip", 30, (m, r) => OverTime.DuplicateIp(m)), J("roams", 30, (m, r) => Investigate.Roams(m)) };
                foreach (var c in Security.All.Where(c => c.Group == "pc")) { var ck = c; l.Add(J(SecPrefix + ck.Id, 30, (m, r) => Security.RunOne(ck, m, null))); }
                // 1.1.9 (21 Dec): the slow part of My apps, Hardware and Your Wi-Fi, kept whole for the page (PageKeep.cs)
                l.Add(J(PageKeep.Prefix + "hw", 60, (m, r) => PageRows(PageKeep.ReadHw())));
                l.Add(J(PageKeep.Prefix + "wifi", 45, (m, r) => PageRows(PageKeep.ReadWifi(m))));
                l.Add(J(PageKeep.Prefix + "break", 45, (m, r) => PageRows(PageKeep.ReadBreak(m, () => r.Stop))));
                l.Add(J(PageKeep.Prefix + "apps", 120, (m, r) => PageRows(PageKeep.ReadApps(null))));
                // 22 Dec: the rest of the pages whose check can take over 2 seconds (PageKeepMore.cs; which page shows which: SoftPages.cs)
                l.Add(J(PageKeep.Prefix + "health", 60, (m, r) => PageRows(PageKeep.ReadHealth(m))));
                l.Add(J(PageKeep.Prefix + "temp", 45, (m, r) => PageRows(PageKeep.ReadTemp())));
                l.Add(J(PageKeep.Prefix + "secpic", 60, (m, r) => PageRows(PageKeep.ReadSecPic())));
                l.Add(J(PageKeep.Prefix + "flaws", 45, (m, r) => PageRows(PageKeep.ReadFlaws())));
                l.Add(J(PageKeep.Prefix + "bytes", 60, (m, r) => Recorded() ? PageRows(PageKeep.ReadBytes()) : null));
                l.Add(J(PageKeep.Prefix + "secday", 45, (m, r) => Recorded() ? PageRows(PageKeep.Trim(PageKeep.ReadSecDay(m))) : null));
                l.Add(J(PageKeep.Prefix + "doctor", 90, (m, r) => Recorded() ? PageRows(PageKeep.ReadDoctor()) : null));
                l.Add(J(PageKeep.Prefix + "compare", 60, (m, r) => Recorded() ? PageRows(PageKeep.ReadCompare()) : null));
                l.Add(J(PageKeep.Prefix + "appuse", 90, (m, r) => Recorded() ? PageRows(PageKeep.ReadUse(() => r.Stop)) : null));
                l.Add(J(PageKeep.Prefix + "passport", 90, (m, r) => Recorded() ? PageRows(PageKeep.ReadPasses(m, () => r.Stop)) : null));
                // 25 Dec (Adeeb: "shouldn't it also be done during the soft run like security"): the line a stream needs, and the line to your broker
                l.Add(J(PageKeep.Prefix + "stream", 45, (m, r) => Recorded() ? PageRows(PageKeep.ReadStream(r)) : null));
                l.Add(J("clock", 30, (m, r) => WhyFails.Clock(false)));   /* orders are stamped with it; asks only what the sign-in page check asks, and only if that is on */
                l.Add(J(PageKeep.Prefix + "line", 40, (m, r) => PageRows(PageKeep.ReadLine(() => r.Stop, () => { var x = SituationNow.Of(m); return x.NetSent > 0 && x.NetMiss == 0 && !x.NetStale; }))));
                return jobs = l;
            }
        }
        // 22 Dec: with recording off or paused, the checks made of History have nothing to keep: they are not due - they stayed overdue for
        // ever, were started every minute, and the drive check waited behind them
        internal static IEnumerable<string> Ids() { bool rec = Recorded(); return Jobs.Select(j => j.Id).Where(Wanted).Where(id => rec || !PageKeep.FromHistory.Any(z => PageKeep.Prefix + z == id)); }
        // a hidden section's checks never run, and there is no line to check before a broker is picked
        static bool Wanted(string id) { return id == "clock" ? !Cfg.Off("trade") : id == PageKeep.Prefix + "stream" ? !Cfg.NavOff("stream") : id != PageKeep.Prefix + "line" || Cfg.TradeHost != "" && !Policy.NoOnline && !Cfg.Off("trade"); }
        internal static bool Recorded() { return Cfg.History && !Cfg.Paused; }   /* recording off or paused: nothing made of History is kept */
        static List<string[]> PageRows(object o) { return o == null ? null : PageKeep.Rows(o); }   /* nothing read: "couldn't check", and the page reads by itself */
        public static volatile bool Running, Ended;   /* Ended: a run is over and its memory not given back yet (AppCtx.MemoryTick) */ public static volatile string Now = "";
        static Monitor mon; static DateTime nextLook = DateTime.MinValue, usedDay = DateTime.MinValue; static double usedSec;
        static readonly HashSet<string> stuck = new HashSet<string>(StringComparer.Ordinal);
        static readonly HashSet<string> slowToday = new HashSet<string>(StringComparer.Ordinal);   /* 20 Dec: ran out of time today - not asked again until tomorrow, and the last good answer stays */
        public static void Wire(Monitor m) { mon = m; }
        // 26 Dec: today's minutes used so far, kept - a restart gave the day another five
        internal const string UsedFile = "softrun.txt"; static bool usedRead;
        static void Used()
        {
            if (usedRead) return; usedRead = true; long d; double s; var r = Store.Read(UsedFile, 2).FirstOrDefault();
            if (r != null && r.Length >= 2 && long.TryParse(r[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out d) && d == DateTime.Today.Ticks && double.TryParse(r[1], NumberStyles.Float, CultureInfo.InvariantCulture, out s) && s > 0) { usedDay = DateTime.Today; usedSec = s; }
        }
        static void KeepUsed() { try { Store.Write(UsedFile, new[] { new[] { usedDay.Ticks.ToString(CultureInfo.InvariantCulture), usedSec.ToString("0", CultureInfo.InvariantCulture) } }); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("soft run: " + e.Message); } }

        // which checks still need today's answer, oldest (or never run) first. now: the PC's clock; hour < 0: "while I'm away",
        // otherwise an answer from before today's hour isn't today's, and nothing is due before it
        internal static List<string> Due(IEnumerable<string> ids, Func<string, DateTime?> at, DateTime now, int hour)
        {
            if (hour >= 0 && now.Hour < hour) return new List<string>();
            DateTime line = hour >= 0 ? now.Date.AddHours(hour) : now.AddHours(-FreshHours);
            return ids.Select(id => new { id, t = at(id) }).Where(x => x.t == null || x.t.Value < line || x.t.Value > now.AddMinutes(5)).OrderBy(x => x.t ?? DateTime.MinValue).Select(x => x.id).ToList();
        }
        // the checks whose answer is a day old or missing: caught up on while the PC is in use (DriveCheck.Gentle)
        internal static List<string> Late(IEnumerable<string> ids, Func<string, DateTime?> at, DateTime now) { return ids.Where(id => DriveCheck.Late(at(id), now, 1)).OrderBy(id => at(id) ?? DateTime.MinValue).ToList(); }
        // 22 Dec: with an hour picked, nothing runs in the background before it - catching up neither
        internal static bool HourCame(DateTime now, int hour) { return hour < 0 || now.Hour >= hour; }
        // the drives' catch-up goes after this one: nothing late is left, or today's minutes are used
        internal static bool CaughtUp()
        {
            if (!ToolMemory.Ready || Running) return false; Used(); if (usedDay == DateTime.Today && usedSec >= Cfg.SoftMin * 60 - 5) return true;
            var l = Late(Ids(), KeptAt, DateTime.Now); lock (slowToday) l.RemoveAll(slowToday.Contains); return l.Count == 0;
        }
        // 22 Dec: a new install until nearly every check has an answer. It was "until the first one has": after 15 of 68 the rest waited
        // out the ten minutes of an older install, with the pages empty
        internal static bool NewHere(IEnumerable<string> ids, Func<string, DateTime?> at) { return ids.Count(id => at(id) == null) > 5; }
        static DateTime? KeptAt(string id) { var r = ToolMemory.Latest(id, 7 * 1440); return r == null ? (DateTime?)null : r.At; }

        public static void Tick()
        {
            if (SelfTest.Running || Clock.Mono < nextLook) return;
            nextLook = Clock.Mono.AddMinutes(1);
            PcKnows.ChargeWatch();   /* one power read a minute - a charger that can't keep up shows only while you work */
            if (Cfg.SoftHour == -2 || Running || Hand || FullView.CareBusy || !ToolMemory.Ready) return;
            bool fresh = NewHere(Ids(), KeptAt); if (DriveCheck.Busy && !fresh) return;   /* 22 Dec: on a new install the first walk took a quarter of an hour, and every other page stayed empty behind it */
            if (!HourCame(DateTime.Now, Cfg.SoftHour)) return;
            bool away = Cfg.SoftHour < 0, late = false, settled = DriveCheck.SettledIn(fresh ? 2 : 10);   /* a new install: the pages are ready within minutes */
            if (!DriveCheck.Quiet(away ? 300 : 0)) { if (!settled || !DriveCheck.Gentle()) return; late = true; away = false; }
            Used(); if (usedDay != DateTime.Today) { usedDay = DateTime.Today; usedSec = 0; lock (slowToday) slowToday.Clear(); }
            if (usedSec >= Cfg.SoftMin * 60) return;
            var due = late ? Late(Ids(), KeptAt, DateTime.Now) : Due(Ids(), KeptAt, DateTime.Now, Cfg.SoftHour); lock (slowToday) due.RemoveAll(slowToday.Contains); if (due.Count == 0) return;
            Running = true;
            new Thread(() =>
            {
                int done = 0;
                try { done = Go(due, away, late); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("soft run: " + e.Message); }   /* a thread's escaped error would close the app */
                finally { Now = ""; KeepUsed(); Running = false; if (done >= due.Count) Security.Unshare();   /* cut short: the next part still uses the answers, 15 minutes at most */ Ended = true; Program.Log((late ? "soft run (catching up): " : "soft run: ") + done + " of " + due.Count + " checks, " + (int)usedSec + " s used today" + (took.Count > 0 ? "; seconds each: " + string.Join(", ", took) : "")); took.Clear(); }
            }) { IsBackground = true, Name = "soft run" }.StartLow(ThreadPriority.Lowest);
        }
        // ---------------------------------------------------------------- by hand (Home › Run all checks, 1 Jan 2027)
        // Every check once, oldest answer first, one at a time and below everything else's priority. Nothing waits for an idle PC
        // and it doesn't use up the day's minutes. A quiet run in progress gives way; a weekly drive check pauses by itself
        public static volatile bool Hand; static volatile bool handStop; public static volatile int HandAt, HandOf;
        public static void StopAll() { handStop = true; }
        public static bool GoAll() { return GoAll(Ids().OrderBy(id => KeptAt(id) ?? DateTime.MinValue).ToList()); }
        internal static bool GoAll(List<string> ids)
        {
            if (Hand || FullView.CareBusy || !ToolMemory.Ready || ids.Count == 0) return false;
            handStop = false; HandAt = 0; HandOf = ids.Count; Hand = true;
            new Thread(() =>
            {
                int done = 0; var t0 = Clock.Mono; bool mine = false;
                try
                {
                    for (int i = 0; Running && i < 60; i++) Thread.Sleep(250);   /* the quiet run stops at its next half second */
                    if (Running) { Program.Log("all checks: the quiet run didn't stop"); return; }
                    Running = mine = true; Security.Unshare();   /* read again, not the quiet run's answers */
                    foreach (var id in ids)
                    {
                        if (handStop) break; HandAt++; var job = Jobs.First(j => j.Id == id); lock (stuck) if (stuck.Contains(id)) continue;
                        Now = id; int since = ToolMemory.Epoch; List<string[]> rows; bool finished = RunOne(job, job.Secs, false, out rows, true);
                        if (!finished && (rows == null || KeptAt(id) != null)) continue;   /* stopped, or a good answer from before */
                        if (!Recorded() && PageKeep.FromHistory.Any(z => PageKeep.Prefix + z == id)) continue;
                        ToolMemory.Put(id, null, rows, since); done++; if (finished) lock (slowToday) slowToday.Remove(id);
                        if (finished && !id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal)) try { Daily.Note(id, rows); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("daily: " + e.Message); }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("all checks: " + e.Message); }
                finally { Now = ""; if (mine) { Running = false; Security.Unshare(); Ended = true; } Hand = false; Program.Log("all checks by hand: " + done + " of " + ids.Count + (handStop ? ", stopped" : "") + ", " + (int)(Clock.Mono - t0).TotalSeconds + " s"); }
            }) { IsBackground = true, Name = "all checks" }.StartLow(ThreadPriority.BelowNormal);
            return true;
        }
        static DateTime drivesOn = DateTime.MinValue;
        static readonly List<string> took = new List<string>();   /* 22 Dec: each check's own time, in the log - what a page would have waited */
        static int Go(List<string> due, bool away, bool late)
        {
            int done = 0;
            if (drivesOn != DateTime.Today) { drivesOn = DateTime.Today; try { Daily.Drives(); if (Cfg.History) { Parts.Daily(); HwEvents.Daily(); AgentLab.Daily(); } } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("daily drives: " + e.Message); } }   /* and the parts: a battery, disk or memory swapped, wear, health */   /* the drives' line, once a day */
            foreach (var id in due)
            {
                for (int i = 0; late && i < 30 && !DriveCheck.Gentle(); i++) Thread.Sleep(1000);   /* 22 Dec: a busy moment is waited out - it ended the whole run after 0 or 15 of 68 checks */
                double left = Cfg.SoftMin * 60 - usedSec; if (Hand || left < 5 || Cfg.SoftHour == -2 || FullView.CareBusy || !(late ? DriveCheck.Gentle() : DriveCheck.Quiet(away ? 60 : 0))) break;
                var job = Jobs.First(j => j.Id == id); lock (stuck) if (stuck.Contains(id)) continue;
                Now = id; int since = ToolMemory.Epoch; var t0 = Clock.Mono; List<string[]> rows; bool finished = RunOne(job, Math.Min(job.Secs, left), away, out rows);
                double sec = (Clock.Mono - t0).TotalSeconds; usedSec += sec; took.Add(id + " " + sec.ToString("0.0", CultureInfo.InvariantCulture));
                if (!finished) { bool slow; lock (slowToday) slow = slowToday.Contains(id); if (slow) continue; if (rows == null) break; if (KeptAt(id) != null) continue; }   /* you came back: asked again next time. Out of time: a good answer from before is never written over */
                if (!Recorded() && PageKeep.FromHistory.Any(z => PageKeep.Prefix + z == id)) continue;   /* recording turned off or paused while it was read */
                var had = KeptAt(id); ToolMemory.Put(id, null, rows, since); done++;
                if (since == ToolMemory.Epoch && KeptAt(id) == had) lock (slowToday) slowToday.Add(id);   /* 22 Dec: "couldn't check" never replaces a good answer - and isn't asked again each minute, only tomorrow */
                if (finished && !id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal)) try { Daily.Note(id, rows); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("daily: " + e.Message); }   /* 20 Dec: the dated summary, a year */
                Thread.Sleep(late ? 2000 : 400);
            }
            return done;
        }
        // one check on its own background-mode thread. True: its answer. False with rows: no answer in time (kept as "couldn't
        // check", so one stuck check doesn't take every day's minutes). False without rows: told to stop
        static bool RunOne(Job job, double secs, bool away, out List<string[]> rows, bool byHand = false)
        {
            var run = new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(secs) }; var box = new object[2]; rows = null;
            var th = new Thread(() =>
            {
                bool bg = !Hand && DriveCheck.Background(true); Security.Share = true;   /* asked for by hand: Windows' background mode would make you wait */
                try { box[0] = job.Do(mon, run) ?? new List<string[]>(); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; box[1] = e; }
                finally { if (bg) DriveCheck.Background(false); lock (stuck) stuck.Remove(job.Id); }
            }) { IsBackground = true, Name = "soft run " + job.Id };
            lock (stuck) stuck.Add(job.Id); th.StartLow(ThreadPriority.Lowest);
            var t0 = Clock.Mono;
            while (!th.Join(500))
            {
                if (away && DriveCheck.IdleSeconds() < 5 || byHand && handStop || Hand && !byHand) { run.Stop = true; th.Join(3000); return false; }
                if ((Clock.Mono - t0).TotalSeconds > secs) { run.Stop = true; th.Join(3000); lock (slowToday) slowToday.Add(job.Id); Program.Log("soft run " + job.Id + ": no answer in " + (int)secs + " s"); rows = Couldnt("didn't answer in " + (int)secs + " s"); return false; }   /* 20 Dec: a check stopped half way is never kept as its answer */
            }
            if (box[1] != null) { Program.Log("soft run " + job.Id + ": " + ((Exception)box[1]).Message); rows = Couldnt("Windows didn't answer this check"); return false; }
            rows = (List<string[]>)box[0]; if (rows == null || rows.Count == 0) rows = Couldnt("no result");
            return true;
        }
        static List<string[]> Couldnt(string why) { return new List<string[]> { new[] { "3", "Couldn't check", why, "", "u" } }; }
    }
}
