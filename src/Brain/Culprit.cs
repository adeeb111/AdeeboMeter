// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Ines: "winlogon uses the most" at 0%, "Edge uses the most" above Defender at twice as much): the one place that
    // says which program keeps the processor busy. Home, the headline, the tray, Ask, the checks and the assistants all read it,
    // so one screen can't name three. Nobody is named before there is a real reading, or for a small share of the load, and a
    // part of Windows is called what it is - never something to close.
    static class Culprit
    {
        internal enum Kind { Wait, None, App, Windows }
        internal sealed class Pick
        {
            public Kind K = Kind.Wait; public AppStat App; public string Name = "";   /* Name: plain English ("Edge", "a group of Windows services (svchost)") */
            public bool CanClose;   /* an ordinary program: "close or pause it" is fair advice */
            public bool Named { get { return K == Kind.App || K == Kind.Windows; } }
        }
        // a fair share: a quarter of what the processor is doing, and at least 5% of the whole processor
        internal static bool Fair(double app, double total) { return !double.IsNaN(app) && app >= 5 && (double.IsNaN(total) || app >= total / 4); }

        static readonly string[][] Plain = {
            new[] { "Defender", "Windows' own security check (Defender)" }, new[] { "MsMpEng", "Windows' own security check (Defender)" }, new[] { "MpDefenderCoreService", "Windows' own security check (Defender)" }, new[] { "NisSrv", "Windows' own security check (Defender)" },
            new[] { "svchost", "a group of Windows services (svchost)" }, new[] { "System", "Windows itself and its drivers (System)" },
            new[] { "SearchIndexer", "Windows' search indexing" }, new[] { "SearchProtocolHost", "Windows' search indexing" }, new[] { "SearchFilterHost", "Windows' search indexing" },
            new[] { "TiWorker", "Windows Update" }, new[] { "TrustedInstaller", "Windows Update" }, new[] { "MoUsoCoreWorker", "Windows Update" } };
        // parts of Windows that the guide calls "leave it" or doesn't know
        static readonly HashSet<string> Parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "WmiPrvSE", "Explorer", "explorer", "audiodg", "spoolsv", "dllhost", "conhost", "taskhostw", "sihost", "ctfmon", "RuntimeBroker",
            "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "ApplicationFrameHost", "LockApp", "backgroundTaskHost", "smartscreen", "dasHost", "CompatTelRunner", "SecurityHealthService", "SecurityHealthSystray", "SgrmBroker", "LogonUI", "WerFault" };
        static Explain.Entry Guide(string name) { return Explain.Find(name) ?? Explain.Find(Monitor.RawOf(name)); }
        static string[] PlainOf(string name) { return Plain.FirstOrDefault(p => string.Equals(p[0], name, StringComparison.OrdinalIgnoreCase)); }
        internal static bool IsWindows(string name)
        {
            if (string.IsNullOrEmpty(name)) return false; if (PlainOf(name) != null || Parts.Contains(name)) return true;
            var e = Guide(name); return e != null && e.Close == 2;
        }
        // closing it is fair advice: not a part of Windows, not one the guide says to leave or that IT manages, not this app
        internal static bool CanClose(string name)
        {
            if (string.IsNullOrEmpty(name) || name == "AdeeboMeter" || IsWindows(name)) return false;
            var e = Guide(name); return e == null || e.Close == 0;
        }
        internal static string English(string name) { var p = PlainOf(name); return p != null ? p[1] : IsWindows(name) ? "a part of Windows (" + name + ")" : name; }
        internal static string Said(string name) { var p = PlainOf(name); return p != null ? L.T(p[1]) : IsWindows(name) ? L.F("a part of Windows ({0})", name) : name; }

        // 22 Dec (truth test: "AdeeboMeter uses the most" right after its own check, 7-Zip at 80%): the headline's percent is a 10 s
        // average, so the program it names is judged over at least as long - one short reading's burst never wins. Newest first.
        internal static List<AppStat> Over(List<KeyValuePair<double, List<AppStat>>> reads, double secs)
        {
            double all = 0; var sum = new Dictionary<string, double>(); var used = new List<KeyValuePair<double, List<AppStat>>>();
            foreach (var r in reads) { if (all >= secs) break; if (r.Key <= 0) continue; used.Add(r); all += r.Key; }
            if (used.Count == 0) return reads.Count > 0 ? reads[0].Value : new List<AppStat>(); if (used.Count == 1) return used[0].Value;
            foreach (var r in used) foreach (var a in r.Value) if (!a.NoCpu && !double.IsNaN(a.Cpu) && a.Cpu > 0) { double v; sum.TryGetValue(a.Name, out v); sum[a.Name] = v + a.Cpu * r.Key; }
            // only programs still running can be named; a program's share is of the whole time, not only of the readings it was in
            return used[0].Value.Select(a => { double v; bool has = sum.TryGetValue(a.Name, out v); return new AppStat { Name = a.Name, Mem = a.Mem, Count = a.Count, Pid = a.Pid, NoCpu = a.NoCpu && !has, Cpu = has ? v / all : 0 }; }).ToList();
        }
        // a program's share of the processor since the last reading. One that started since then has no earlier number: all it has
        // used is new (a build starts hundreds of short ones - they counted as nothing). NaN: not known
        internal static double Share(TimeSpan now, TimeSpan? before, bool startedSince, double secs, int cores)
        {
            if (secs <= 0 || (!before.HasValue && !startedSince)) return double.NaN;
            return Math.Max(0, (now - (before ?? TimeSpan.Zero)).TotalSeconds / secs / Math.Max(1, cores) * 100);
        }
        internal static Pick Of(List<AppStat> apps, double total)
        {
            var known = (apps ?? new List<AppStat>()).Where(a => a != null && a.Name != "Idle" && a.Name != "_Total" && !a.NoCpu && !double.IsNaN(a.Cpu)).ToList();
            if (known.Count == 0 || known.All(a => a.Cpu <= 0)) return new Pick();
            var top = known.OrderByDescending(a => a.Cpu).First();
            if (!Fair(top.Cpu, total)) return new Pick { K = Kind.None };
            return new Pick { K = IsWindows(top.Name) ? Kind.Windows : Kind.App, App = top, Name = English(top.Name), CanClose = CanClose(top.Name) };
        }
        // the headline's own pick (made every 10 s) while it has one, so a check run beside it names the same program
        internal static Pick Of(Monitor m)
        {
            var b = m.Busiest; if (b != null && b.K != Kind.Wait) return b;
            List<AppStat> apps; lock (m.L) apps = m.Apps; double c = m.Cpu.Avg(10); return Of(apps, double.IsNaN(c) ? m.Cpu.Last : c);
        }
        internal static Pick Of(Snap s) { return s.Busiest ?? Of(s.TopCpu, s.Cpu); }

        // "This PC is busy - the processor is at 97%. ..." in your language
        internal static string Headline(double cpu, Pick p)
        {
            string c = cpu.ToString("0", CultureInfo.CurrentCulture);
            if (p == null || p.K == Kind.Wait) return L.F("This PC is busy - the processor is at {0}%. Working out which program uses it...", c);
            if (p.K == Kind.None) return L.F("This PC is busy - the processor is at {0}%. No single program stands out.", c);
            return p.K == Kind.Windows ? L.F("This PC is busy - the processor is at {0}%. The biggest part is {1}.", c, Said(p.App.Name)) : L.F("This PC is busy - the processor is at {0}%. {1} uses the most.", c, p.App.Name);
        }
        internal static string Buddy(double cpu, Pick p)
        {
            string s = "CPU is running a marathon (" + cpu.ToString("0", CultureInfo.CurrentCulture) + "%). ";
            return s + (p == null || p.K == Kind.Wait ? "Working out who's running..." : p.K == Kind.None ? "No single program to blame - it's a crowd." : p.K == Kind.Windows ? "Mostly " + p.Name + " - leave it to finish." : p.Name + " is doing the running.");
        }
        // a check row's end (tool output stays English): " - most: Edge (41%)"
        internal static string Row(Pick p) { return p == null || p.K == Kind.Wait ? "" : p.K == Kind.None ? " - no single program stands out" : " - most: " + p.Name + " (" + p.App.Cpu.ToString("0", CultureInfo.CurrentCulture) + "%)"; }
    }
}
