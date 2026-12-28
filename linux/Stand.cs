// AdeeboMeter for Linux - the few names the shared files expect, in their Linux form: settings, texts, files, and the Windows-only
// parts of the ledger as empty stand-ins. English only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // the settings, from /etc/adeebometer.conf (name=value, all optional)
    static class Cfg
    {
        public static string DataDir = "/var/lib/adeebometer", RunDir = "/run/adeebometer", Group = "adeebometer", Root = "";   /* Root: a folder in front of /proc and /sys, for the tests */
        public static volatile int GwSec = 2, NetSec = 15, WifiSec = 30, HistoryDays = 30;
        public static volatile bool History = true, Portal = true, Alerts, Unread;
        public static volatile string MajorOff = "";
        public static bool Paused { get { return false; } }
        public static void Save() { }
        public static void Load(string file)
        {
            string[] lines; try { if (!File.Exists(file)) return; lines = File.ReadAllLines(file); } catch (IOException e) { Program.Log("settings: " + e.Message); return; } catch (UnauthorizedAccessException e) { Program.Log("settings: " + e.Message); return; }
            foreach (var raw in lines)
            {
                string l = raw.Trim(); if (l == "" || l[0] == '#') continue; int i = l.IndexOf('='); if (i < 0) { Program.Log("settings: not name=value: " + l); continue; }
                string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim(); int n; bool num = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                if (k == "router_seconds" && num && (n == 0 || n >= 1 && n <= 60)) GwSec = n; else if (k == "internet_seconds" && num && (n == 0 || n >= 5 && n <= 300)) NetSec = n; else if (k == "wifi_seconds" && num && (n == 0 || n >= 5 && n <= 600)) WifiSec = n;
                else if (k == "keep_days" && num && n >= 1 && n <= 365) HistoryDays = n; else if (k == "sign_in_check" && (v == "yes" || v == "no")) Portal = v == "yes"; else Program.Log("settings: not understood: " + l);
            }
        }
    }
    static class Policy { public static bool NoOnline { get { return false; } } public static bool NoInternetCheck { get { return false; } } }
    static class Report { public const bool Active = false; }

    // the texts are the app's own; on this side there is no PC and no Windows
    static class L
    {
        public static string T(string en) { return Here(en ?? ""); }
        public static string F(string en, params object[] a) { return Here(string.Format(CultureInfo.InvariantCulture, en, a)); }
        public static string N(string en) { return en; }
        public static string Iso(string s) { return s; }
        internal static string Here(string s) { return s.Replace("This PC", "This device").Replace("this PC", "this device").Replace("your PC", "this device").Replace("PC slept", "Device slept").Replace(", but Windows has found no router", ", but there is no router"); }
    }
    static class Voice { public static string P(string fun, string plain) { return L.T(plain); } public static string Red(string fun, string plain) { return L.T(plain); } }
    static class Draw
    {
        public static string Loc(string f) { return f; }
        public static string Fmt(double v, string f, string unit) { return double.IsNaN(v) ? "-" : v.ToString(f, CultureInfo.InvariantCulture) + unit; }
        public static string Trunc(string s, int n) { return s == null ? "" : s.Length <= n ? s : s.Substring(0, Math.Max(0, n - 1)) + "…"; }
    }
    static class Low { internal static void StartLow(this Thread t, ThreadPriority p = ThreadPriority.BelowNormal) { t.Start(); } }
    static class Brain { public static volatile string NetKey = "", NetLabel = ""; }
    static class Alerts { public static bool Raise(string key, string kind, int lv, string title, string text, string act, string more, int minutes) { return false; } }
    // every new line in the timeline goes to the ledger, the one place it's kept
    static class EventHook { internal static void After(Timeline.Ev ev) { if (ev.Kind != "app") Notes.Log(ev.Kind, ev.Lv, L.Here(ev.Text), "", ""); } }
    static class Notes
    {
        public sealed class N { public DateTime T; public string Kind = "", Title = "", Text = "", More = "", Act = "", Held = "", Key = ""; public int Lv, Count = 1; public bool Quiet; public string Sev = ""; public List<DateTime> Times = new List<DateTime>(); internal N Copy() { var c = (N)MemberwiseClone(); c.Times = new List<DateTime>(Times); return c; } }
        public const int KeepDays = 7, FoldHours = 3, TimesKept = 40;
        public static string Fold(N n) { return n.Kind + "|" + n.Title; }
        public static void Log(string kind, int lv, string title, string text, string act) { Ledger.Record(DateTime.Now, kind, lv, title, text, true); }
        public static void MarkMajor(string kind, DateTime t) { }
    }
    static class Recorder { public static void Start(long id) { } public static void Touch(long id, DateTime t) { } public static void Finish(long id) { } public static string FileOf(long id) { return ""; } public static int Clear() { return 0; } public static void Renumber(List<Tuple<long, long, DateTime>> l) { } public static int Mend(List<KeyValuePair<long, DateTime>> l) { return 0; } }
    static class IncNotes { public static void Renumber(Func<long, DateTime, long> f) { } }
    static class Agents { public static void Clear() { } }
    static class AppTrack { public static void Forget() { } }
    static class AgentTimeline { public static void Clear() { } }
    static class Keep { public static void Nightly() { } }
    static class Passport { public static void Roll() { } }

    static class Program
    {
        public const string Version = "2.0.0-linux.1";
        public static string DataDir { get { return Cfg.DataDir; } }
        static readonly object k = new object(); static string last = ""; static int again; static DateTime lastAt;
        // to the journal, by standard error; the same line over and over is counted, not repeated
        public static void Log(string s)
        {
            s = (s ?? "").Replace('\r', ' ').Replace('\n', ' '); lock (k)
            {
                if (s == last && (Clock.Mono - lastAt).TotalMinutes < 10) { again++; return; }
                try { if (again > 0) Console.Error.WriteLine("(the last line " + again.ToString(CultureInfo.InvariantCulture) + " more times)"); Console.Error.WriteLine(s); } catch (IOException) { }
                last = s; again = 0; lastAt = Clock.Mono;
            }
        }
        public static string TmpFor(string dst) { return dst + "." + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp"; }
        internal static void WriteFlushed(string path, IEnumerable<string> lines, Encoding enc)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)) using (var w = new StreamWriter(f, enc ?? new UTF8Encoding(false))) { foreach (var l in lines) w.WriteLine(l); w.Flush(); f.Flush(true); }
        }
        // one step for a reader, and for a power cut: the new file is on the disk, then its name is, then the folder
        public static void ReplaceFile(string tmp, string dst) { File.Move(tmp, dst, true); Sys.SyncDir(Path.GetDirectoryName(dst)); }
        internal static void WriteWhole(string file, string text) { string t = TmpFor(file); WriteFlushed(t, new[] { text }, null); ReplaceFile(t, file); }
    }
}
