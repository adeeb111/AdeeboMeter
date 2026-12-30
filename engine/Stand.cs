// AdeeboMeter's engine - the few names the shared core expects, in the form without a window: settings, texts, files. English only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // the settings, from adeebometer.conf (name=value, all optional)
    static class Cfg
    {
        public static string DataDir = Place.DataDir, RunDir = Place.RunDir, Group = "adeebometer", Root = "";   /* Root: a folder in front of /proc and /sys, for the tests */
        public static volatile int GwSec = 2, NetSec = 15, WifiSec = 30, HistoryDays = 30;
        public static volatile bool History = true, Portal = true, Device = true, Tools = true, Deep = true, Home = true, Sensors = true, Pins = true; public static volatile Dictionary<string, string> SensorNames = new Dictionary<string, string>(StringComparer.Ordinal); public static volatile string BackupFolder = "";
        // "bme280-76=Living room, 28-0316a2794cff=Fish tank"
        internal static Dictionary<string, string> Names(string v) { var d = new Dictionary<string, string>(StringComparer.Ordinal); foreach (var p in v.Split(',')) { int i = p.IndexOf('='); if (i < 1) continue; string n = new string(p.Substring(i + 1).Where(c => !char.IsControl(c)).ToArray()).Trim(); if (n != "") d[p.Substring(0, i).Trim()] = n.Length > 40 ? n.Substring(0, 40) : n; } return d; }
        public static void Load(string file)
        {
            string[] lines; try { if (!File.Exists(file)) { Program.Log("settings: there is no " + file + " - the usual ones are used"); return; } lines = File.ReadAllLines(file); } catch (IOException e) { Program.Log("settings: " + e.Message); return; } catch (UnauthorizedAccessException e) { Program.Log("settings: " + e.Message); return; }
            foreach (var raw in lines)
            {
                string l = raw.Trim(); if (l == "" || l[0] == '#') continue; int i = l.IndexOf('='); if (i < 0) { Program.Log("settings: not name=value: " + l); continue; }
                string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim(); int n; bool num = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                if (k == "router_seconds" && num && (n == 0 || n >= 1 && n <= 60)) GwSec = n; else if (k == "internet_seconds" && num && (n == 0 || n >= 5 && n <= 300)) NetSec = n; else if (k == "wifi_seconds" && num && (n == 0 || n >= 5 && n <= 600)) WifiSec = n;
                else if (k == "keep_days" && num && n >= 1 && n <= 365) HistoryDays = n; else if (k == "sign_in_check" && (v == "yes" || v == "no")) Portal = v == "yes"; else if (k == "device_checks" && (v == "yes" || v == "no")) Device = v == "yes"; else if (k == "tools" && (v == "yes" || v == "no")) Tools = v == "yes"; else if (k == "deep_checks" && (v == "yes" || v == "no")) Deep = v == "yes"; else if (k == "home_devices" && (v == "yes" || v == "no")) Home = v == "yes"; else if (k == "sensors" && (v == "yes" || v == "no")) Sensors = v == "yes"; else if (k == "sensor_pins" && (v == "yes" || v == "no")) Pins = v == "yes"; else if (k == "sensor_names") SensorNames = Names(v); else if (k == "backup_folder" && v.StartsWith("/", StringComparison.Ordinal)) BackupFolder = v; else Program.Log("settings: not understood: " + l);
            }
        }
    }
    static class Policy { public static bool NoOnline { get { return false; } } public static bool NoInternetCheck { get { return false; } } }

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
    static class EventHook { internal static void After(Timeline.Ev ev) { if (ev.Kind == "app") return; if (ev.Kind == "inet" && ev.Lv != 2) Open = false; if (ev.Kind == "inet" && ev.Lv == 0 && !double.IsNaN(Unseen)) { Ledger.Record("inet", 1, "The internet is back. It came back while AdeeboMeter wasn't running, so when isn't known", Unseen, null); Unseen = double.NaN; return; } Ledger.Record(ev.Kind, ev.Lv, ev.Kind == "inet" && ev.Lv == 0 ? System.Text.RegularExpressions.Regex.Replace(L.Here(ev.Text), @" \(down [^)]*\)$", "") /* times in words would stay wrong when the clock is set later; the line has its own */ : L.Here(ev.Text), Clocks.Up() - (ev.Kind == "inet" && ev.Lv == 2 && Silent != null ? Silent() : 0), null); if (ev.Kind == "inet" && ev.Lv == 2) Open = true; }
        internal static volatile bool Open;   /* an outage's first line is written and its last isn't: only then is it said, and its cause written, or the cause would stand before its outage */
        internal static double Unseen = double.NaN;   /* started again in the middle of an outage, and nothing asked yet: until when it was seen */
        internal static Func<double> Silent;   /* seconds since the first unanswered check: an outage starts there, not when it was sure */ }
    static class Notes { public static void Log(string kind, int lv, string title, string text, string act) { Ledger.Record(kind, lv, title); } }

    static class Program
    {
        public const string Version = Place.Version;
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
            try { using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)) using (var w = new StreamWriter(f, enc ?? new UTF8Encoding(false))) { foreach (var l in lines) w.WriteLine(l); w.Flush(); f.Flush(true); } }
            catch (IOException) { if (path.EndsWith(".tmp", StringComparison.Ordinal)) try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } throw; }   /* a full disk: no half copies that fill it further */
        }
        // one step for a reader, and for a power cut: the new file is on the disk, then its name is, then the folder
        public static void ReplaceFile(string tmp, string dst) { File.Move(tmp, dst, true); Sys.SyncDir(Path.GetDirectoryName(dst)); }
        internal static void WriteWhole(string file, string text) { string t = TmpFor(file); WriteFlushed(t, new[] { text }, null); ReplaceFile(t, file); }
    }
}
