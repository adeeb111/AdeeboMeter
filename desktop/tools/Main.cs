// AdeeboMeter's tools on Linux - the program: "adeebometer-tools list", "adeebometer-tools run <tool>" with the boxes as a JSON list on stdin (a password
// never stands on a command line, where every user of this machine could read it). Rows come as the engine's do, one JSON object a line, with the advice.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        internal static readonly FullView One = new FullView(); static readonly HashSet<string> Asks = new HashSet<string> { "owners", "asexplore" };   /* they ask public registers: pressing Run is the yes */
        static HashSet<string> Good() { using (var r = new StreamReader(typeof(FullView).Assembly.GetManifestResourceStream("list.txt"))) return new HashSet<string>(r.ReadToEnd().Split('\n').Where(l => l != "" && l[0] != '#' && l[0] != '=' && l[0] != '+').SelectMany(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))); }
        // id, title, boxes ("Name - e.g. ...|..."), which of them are secret
        internal static List<string[]> Listed(out string missing) { var g = Good(); var l = One.Tools2().Where(t => g.Contains(t.Id) && t.Do != null).ToList(); missing = string.Join(" ", g.Except(l.Select(t => t.Id))); return l.Select(t => new[] { t.Id, t.Title, string.Join("|", t.Id == "board" ? t.Inputs.Take(1) : t.Inputs), string.Concat(t.Inputs.Select(i => SecretInput(i) ? '1' : '0')) }).ToList(); }
        // the page Check a destination: what it says, each step, then the details
        static List<string[]> Dest(string to, Toolkit.Run run)
        {
            var d = new DestResult(); var t = new Thread(() => DestCheck.Run(to, d, () => { int i = d.Running; run.Status = d.Note ?? (i >= 0 && i < 8 ? DestResult.Steps[i] + "..." : ""); }, M)) { IsBackground = true }; t.Start(); while (!t.Join(200)) if (run.Stop) return new List<string[]>(); var l = new List<string[]>(); if (d.Verdict != "") l.Add(new[] { Math.Max(0, d.Level).ToString(CultureInfo.InvariantCulture), "In plain words", d.Verdict, "" });
            var f = d.Findings; if (f != null) foreach (var x in f) if (x.Length > 1 && x[0] != "") l.Add(new[] { x[1], "Found", x[0], "" }); l.Add(new[] { "-1", "Step by step", "", "" }); for (int i = 0; i < 8; i++) if (d.Lv[i] >= 0) l.Add(new[] { d.Lv[i].ToString(CultureInfo.InvariantCulture), DestResult.Steps[i], d.Val[i] ?? "", "" });
            foreach (var c in d.CardsCopy()) { l.Add(new[] { "-1", c.Key, "", "" }); foreach (var x in c.Value) if (x.Length > 1 && x[1] != "?") l.Add(new[] { x.Length > 2 && x[2] != "" ? x[2] : "3", x[0], x[1], "" }); } return l;
        }
        internal static List<string[]> Go(string id, string[] a, Toolkit.Run r)
        {
            if (id == "dest") return Dest(a.Length > 0 ? a[0] : "", r);
            var t = One.Tools2().FirstOrDefault(x => x.Id == id && x.Do != null && Good().Contains(id)); if (t == null) return Bad("there is no tool \"" + id + "\" here"); if (Asks.Contains(id)) Online.Start();
            var b = new string[Math.Max(5, t.Inputs.Length)]; for (int i = 0; i < b.Length; i++) b[i] = i < a.Length ? a[i] ?? "" : ""; return t.Do(b, r);
        }
    }
    static class ToolsProgram
    {
        // the texts were written for Windows. What they say about the thing measured holds here too; where to click in Windows doesn't, so that advice is left out
        static readonly string[][] Say = { new[] { "Windows' trusted roots", "this system's trusted roots" }, new[] { "Windows' own stores", "this system's own store" }, new[] { "a root Windows trusts", "a root this system trusts" }, new[] { "a chain Windows trusts", "a chain this system trusts" }, new[] { "trusted by Windows", "trusted by this system" }, new[] { "Trusted by Windows", "Trusted by this system" }, new[] { "(as Windows built the chain)", "(as this system built the chain)" }, new[] { "msftconnecttest.com (as Windows does)", "msftconnecttest.com" }, new[] { "Windows error", "error" }, new[] { "Windows trusts it", "This system trusts it" }, new[] { " (Settings › Privacy & online lookups)", "" }, new[] { " as Windows shows it", "" }, new[] { "Windows itself", "the system itself" } };
        internal static string[] Linux(string[] r)
        {
            var x = r.Concat(new[] { "", "", "", "" }).Take(4).ToArray(); for (int i = 1; i < 4; i++) { x[i] = x[i] ?? ""; foreach (var s in Say) x[i] = x[i].Replace(s[0], s[1]); }
            if (x[2].Contains("Windows 10 has no TLS 1.3") || x[1].Contains("(NRPT)") || x[2].StartsWith("Windows didn't share them", StringComparison.Ordinal) || x[2].Contains("Trading page") || x[1] == "Watching") return null; if (x[3].Contains("Windows") && !x[3].Contains("Linux")) x[3] = string.Join(" ", Regex.Split(x[3], @"(?<=[.!?])\s+").Where(s => !s.Contains("Windows"))); return x;
        }
        static string Where() { return string.Join(" < ", new System.Diagnostics.StackTrace().GetFrames().Select(f => f.GetMethod()).Where(m => m != null && m.DeclaringType != null && m.DeclaringType.Namespace == "AdeeboMeter" && m.DeclaringType != typeof(ToolsProgram)).Select(m => m.DeclaringType.Name + "." + m.Name).Take(4)); }
        static readonly object k = new object(); static bool done;
        static void Out(int lv, string n, string v, string adv) { lock (k) { if (done) return; Console.Out.WriteLine(Json.Write(new Dictionary<string, object> { { "level", (double)lv }, { "name", n }, { "value", v }, { "advice", adv } })); Console.Out.Flush(); } }
        static void End(int code) { lock (k) done = true; Environment.Exit(code); }
        static int Main(string[] a)
        {
            if (a.Length == 1 && a[0] == "list") { string none; var l = FullView.Listed(out none); foreach (var t in l) Console.WriteLine(string.Join("\t", t)); if (none != "") { Console.Error.WriteLine("not in the app any more: " + none); return 1; } return 0; }
            if (a.Length != 2 || a[0] != "run") { Console.Error.WriteLine("adeebometer-tools list | run <tool>   (the boxes on stdin: [\"example.com\",\"443\"])"); return 2; }
            // AB_TRACE=1: every try to call Windows is said, also one the tool swallows - a "no" that was really a call that isn't there is a wrong answer
            if (Environment.GetEnvironmentVariable("AB_TRACE") == "1") { NativeLibrary.SetDllImportResolver(typeof(ToolsProgram).Assembly, (n, a1, p) => { if (n != "libc") Console.Error.WriteLine("WINDOWS " + n + " " + Where()); return IntPtr.Zero; }); AppDomain.CurrentDomain.FirstChanceException += (o, e) => { if (e.Exception is PlatformNotSupportedException || e.Exception is NullReferenceException) Console.Error.WriteLine("WINDOWS " + e.Exception.GetType().Name + " " + Where()); }; }
            var given = Json.Parse(Console.In.ReadToEnd()) as List<object>; var q = given == null ? new string[0] : given.Select(o => Convert.ToString(o, CultureInfo.InvariantCulture)).ToArray();
            var run = new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(240) }; Action<PosixSignalContext> on = c => { c.Cancel = true; run.Stop = true; new Thread(() => { Thread.Sleep(3000); End(0); }) { IsBackground = true }.Start(); };
            using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, on)) using (PosixSignalRegistration.Create(PosixSignal.SIGINT, on))
            {
                new Thread(() => { string was = ""; while (true) { Thread.Sleep(300); string s = run.Status ?? ""; if (s != was) { was = s; lock (k) if (!done) { Console.Out.WriteLine(Json.Write(new Dictionary<string, object> { { "status", s } })); Console.Out.Flush(); } } if (DateTime.UtcNow > run.Deadline.AddSeconds(5)) { Out(2, "Stopped", "it took more than 4 minutes", ""); End(1); } } }) { IsBackground = true }.Start();
                try
                {
                    FullView.M = new Monitor(); Nix.Fill(FullView.M); var rows = FullView.Go(a[1], q, run) ?? new List<string[]>(); if (rows.Count == 0) Out(3, run.Stop ? "Stopped" : "Nothing to show", "", "");
                    foreach (var r in rows) { var x = Linux(r); int lv; if (x == null || !int.TryParse(x[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out lv)) continue; Out(lv > 3 ? -1 : lv, x[1], x[2], x[3]); }
                }
                catch (Exception e) { while (e.InnerException != null && (e is AggregateException || e is TypeInitializationException)) e = e.InnerException; Out(2, "It didn't work", e is DllNotFoundException || e is PlatformNotSupportedException ? "this isn't possible on Linux yet" : e.Message, ""); if (Environment.GetEnvironmentVariable("AB_TRACE") == "1") Console.Error.WriteLine(e); }
                End(0); return 0;
            }
        }
    }
}
