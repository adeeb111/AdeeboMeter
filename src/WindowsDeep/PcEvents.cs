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
                        using (var e = r.ReadEvent(TimeSpan.FromSeconds(10)))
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
                                string who = Who(P(0)), why = P(2);
                                string title = Kind1074(P(4)) + who;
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
        // 19 Dec PC review: event 1074's shutdown type (param5) is written in Windows' own language - there is no untranslated
        // field for it (the reason code says why, not restart or off). The words of the languages we know are matched; any
        // other is said neutrally, never guessed as a restart (French and German shutdowns were all "Restart asked for by").
        internal static string Kind1074(string type)
        {
            string how = (type ?? "").ToLowerInvariant();
            foreach (var w in new[] { "power off", "shutdown", "shut down", "arr\u00eat", "hors tension", "\u00e9teindre", "apagar", "apagado", "ausschalten", "herunterfahren", "spegn", "arresto", "desligar", "uitschakelen", "afsluiten" })
                if (how.Contains(w)) return "Shut down by ";
            foreach (var w in new[] { "restart", "red\u00e9marr", "reinici", "neu starten", "neustart", "riavvi", "opnieuw opstarten" })
                if (how.Contains(w)) return "Restart asked for by ";
            return "Shutdown or restart asked for by ";
        }
        // the program that asked for the restart, by a name a person knows
        internal static string Who(string path)
        {
            /* 19 Dec PC review: "C:\Program Files\x\x.exe (HOST)" - cut at ".exe" or the trailing " (...)", not the first space ("Program") */
            string pth = (path ?? "").Trim().Trim('"'); int exe = pth.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe > 0) pth = pth.Substring(0, exe + 4); else { int par = pth.LastIndexOf(" (", StringComparison.Ordinal); if (par > 0) pth = pth.Substring(0, par); }
            string n = Path.GetFileNameWithoutExtension(pth.Trim('"')) ?? "";
            string l = n.ToLowerInvariant();
            if (l == "trustedinstaller" || l == "mousocoreworker" || l == "wuauclt" || l == "usoclient" || l == "musnotification") return "Windows Update";
            if (l == "explorer" || l == "winlogon" || l == "startmenuexperiencehost" || l == "shellexperiencehost") return "you (Start menu)";
            if (l == "shutdown") return "a shutdown command";
            return n == "" ? "a program" : n;
        }

        // a drive filling up: under 10% free is worth a look, under 5% (or 5 GB) a problem (Limits.Drive); written when that changes, and once
        // a day while it stays
        static void Drives()
        {
            lock (diskLv) if (diskDay != DateTime.Today) { diskDay = DateTime.Today; diskLv.Clear(); }   /* a new day: a drive still full is said again */
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize < (2L << 30)) continue;
                    if (Storage.CloudDrive(d)) continue;   /* 21 Dec PC test: Google Drive's G: reports the C: drive's space - "Drive G: is getting full" was C: said twice */
                    double pct = 100.0 * d.AvailableFreeSpace / d.TotalSize;
                    int lv = PcHealth.SpaceLv(d); bool win = d.Name.TrimEnd('\\').Equals(HwSpecs.SystemLetter() + ":", StringComparison.OrdinalIgnoreCase);
                    string name = d.Name.TrimEnd('\\'); int was;
                    lock (diskLv) { if (!diskLv.TryGetValue(name, out was)) was = 0; diskLv[name] = lv; }
                    if (lv == 0 || lv == 3 || lv == was) continue;
                    /* 21 Dec PC test: diskLv lives in memory, so each start of the app said it again (17 times in a day) - the key keeps it to once a day per drive and level */
                    Notes.LogAt(DateTime.Now, "disk|" + name + "|" + lv + "|" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "disk", lv, "Drive " + name + (lv == 2 || !win ? " is almost full" : " is getting full"),
                        Draw.MemStr(d.AvailableFreeSpace) + " free of " + Draw.MemStr(d.TotalSize) + " (" + pct.ToString("0", CultureInfo.CurrentCulture) + "%). " + (win ? "Windows and apps slow down or fail when this drive fills up." : "Saving to this drive may fail."), "storage");
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
