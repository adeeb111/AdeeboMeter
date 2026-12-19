// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    // What happened to this PC itself, for the 7-day history (Adeeb, 13 Dec: "PC rebooted, disk was full..."). Read from
    // Windows' own System log - which any user may read, no admin - and from the drives: Windows starting, who restarted
    // it, an unexpected shutdown (power cut, freeze, crash), updates installed, and a drive filling up. History only (Notes.Log):
    // none of these raises a balloon. Each log entry is read once (its record number is its key), so reading again adds nothing.
    static class PcEvents
    {
        static DateTime logAt = DateTime.MinValue, diskAt = DateTime.MinValue, diskDay; static int busy;
        static readonly System.Collections.Generic.Dictionary<string, int> diskLv = new System.Collections.Generic.Dictionary<string, int>();
        // from the app's minute tick: the log every 6 hours (and soon after start), the drives every 10 minutes - on a worker
        public static void Tick()
        {
            var now = DateTime.UtcNow;
            bool log = (now - logAt).TotalHours >= 6, disk = (now - diskAt).TotalMinutes >= 10;
            if (!log && !disk) return;
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            if (log) logAt = now; if (disk) diskAt = now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { if (log) ReadLog(); if (disk) Drives(); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc events: " + e.Message); }
                finally { Interlocked.Exchange(ref busy, 0); }
            });
        }

        // the System log, last 7 days: 6005 Windows started, 1074 a restart or shutdown someone asked for, 41 Kernel-Power (it
        // went down without shutting down cleanly), 19 Windows Update installed something
        internal static int ReadLog()
        {
            int added = 0;
            string q = "*[System[(EventID=6005 or EventID=1074 or EventID=41 or EventID=19) and TimeCreated[timediff(@SystemTime) <= " + (Notes.KeepDays * 86400000L).ToString(CultureInfo.InvariantCulture) + "]]]";
            try
            {
                using (var r = new EventLogReader(new EventLogQuery("System", PathType.LogName, q)))
                    for (int i = 0; i < 2000; i++)
                        using (var e = r.ReadEvent())
                        {
                            if (e == null) break;
                            if (e.TimeCreated == null || e.TimeCreated > DateTime.Now.AddMinutes(5)) continue;   /* T31-1: ahead of now - the clock moved */
                            string key = "sys:" + (e.RecordId.HasValue ? e.RecordId.Value.ToString(CultureInfo.InvariantCulture) : e.TimeCreated.Value.Ticks.ToString(CultureInfo.InvariantCulture));
                            var t = e.TimeCreated.Value; string prov = e.ProviderName ?? "";
                            var p = e.Properties;
                            Func<int, string> P = n => p != null && p.Count > n && p[n] != null ? Convert.ToString(p[n].Value, CultureInfo.InvariantCulture) ?? "" : "";
                            if (e.Id == 6005 && prov.Equals("EventLog", StringComparison.OrdinalIgnoreCase))
                                Notes.LogAt(t, key, "power", 3, "Windows started", "", "");
                            else if (e.Id == 41 && prov.IndexOf("Kernel-Power", StringComparison.OrdinalIgnoreCase) >= 0)
                                Notes.LogAt(t, key, "power", 2, "The PC went down without shutting down", "It lost power, froze or crashed. Windows noted it when it started again.", "");
                            else if (e.Id == 1074 && prov.IndexOf("User32", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                string who = Who(P(0)), how = P(4).ToLowerInvariant(), why = P(2);
                                string title = (how.Contains("power off") || how.Contains("shutdown") ? "Shut down by " : "Restart asked for by ") + who;
                                Notes.LogAt(t, key, "power", 3, title, why, "");
                            }
                            else if (e.Id == 19 && prov.IndexOf("WindowsUpdateClient", StringComparison.OrdinalIgnoreCase) >= 0)
                                Notes.LogAt(t, key, "update", 0, "Windows installed an update", Draw.Trunc(P(0), 120), "");
                            else continue;
                            added++;
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; if (!(e is EventLogException || e is UnauthorizedAccessException || e is TypeLoadException)) throw; }   /* no log, no right to read it, not Windows */
            return added;
        }
        // the program that asked for the restart, by a name a person knows
        internal static string Who(string path)
        {
            string n = Path.GetFileNameWithoutExtension((path ?? "").Split(' ')[0].Trim('"')) ?? "";
            string l = n.ToLowerInvariant();
            if (l == "trustedinstaller" || l == "mousocoreworker" || l == "wuauclt" || l == "usoclient" || l == "musnotification") return "Windows Update";
            if (l == "explorer" || l == "winlogon" || l == "startmenuexperiencehost" || l == "shellexperiencehost") return "you (Start menu)";
            if (l == "shutdown") return "a shutdown command";
            return n == "" ? "a program" : n;
        }

        // a drive filling up: under 10% free is worth a look, under 5% (or 2 GB) a problem; written when that changes, and once
        // a day while it stays
        static void Drives()
        {
            lock (diskLv) if (diskDay != DateTime.Today) { diskDay = DateTime.Today; diskLv.Clear(); }   /* a new day: a drive still full is said again */
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize < (2L << 30)) continue;
                    double pct = 100.0 * d.AvailableFreeSpace / d.TotalSize;
                    int lv = pct < 5 || d.AvailableFreeSpace < (2L << 30) ? 2 : pct < 10 ? 1 : 0;
                    string name = d.Name.TrimEnd('\\'); int was;
                    lock (diskLv) { if (!diskLv.TryGetValue(name, out was)) was = 0; diskLv[name] = lv; }
                    if (lv == 0 || lv == was) continue;
                    Notes.Log("disk", lv, "Drive " + name + (lv == 2 ? " is almost full" : " is getting full"),
                        Draw.MemStr(d.AvailableFreeSpace) + " free of " + Draw.MemStr(d.TotalSize) + " (" + pct.ToString("0", CultureInfo.CurrentCulture) + "%). Windows and apps slow down or fail when a drive fills up.", "storage");
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
