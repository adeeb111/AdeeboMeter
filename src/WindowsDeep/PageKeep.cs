// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Pages ready before you open them, part 2 (1.1.9, Adeeb 21 Dec: "You see pc care and everywhere we do a soft run and present
// the information and ask the user to run again, why not give the same treatment to my apps, hardware and wifi info").
//   - what: the slow part of three pages - My apps (the installed apps with their sizes, what starts with Windows and who
//     signed it), Hardware (WMI's specs, the memory sticks, the screens, 30 days of hardware errors) and Your Wi-Fi (the
//     nearby networks, the driver, 24 h of drops and DHCP trouble). Live numbers (CPU, memory, signal, link speed) stay live
//   - how: three more jobs of the daily soft run (SoftRun.cs) - the same quiet rules, the same minutes. Each answer is one
//     kept row in ToolMemory ("page:<id>", the page's facts as JSON) with its time
//   - the page: opens on the kept answer at once and says when it was read; Check again reads again in front of you. Only
//     with nothing kept does the page read by itself. 22 Dec (Adeeb: "people will only open the app for quick look ... if someone
//     needs to look something that badly they can do check again"): an old answer is shown with its age, never read again on opening
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace AdeeboMeter
{
    static partial class PageKeep
    {
        public const string Prefix = "page:";
        public const double ReadyHours = 36;   /* PC Care's own line (CareReadyHours): older than this, the page says "may be out of date" */

        // ---------- what a page does when it opens: 0 show the kept answer only, 1 show it and read again, 2 read (nothing kept)
        internal static int Plan(DateTime keptAt, bool refresh) { return keptAt == DateTime.MinValue ? 2 : refresh ? 1 : 0; }   /* 22 Dec: however old - the soft run reads it again, or Check again does */
        internal static int Plan(ToolMemory.Res r, bool refresh) { return Plan(r == null ? DateTime.MinValue : r.At, refresh); }

        // the self-test: no real read is made (the page still says it is reading), and each page's fresh reads are counted
        internal static volatile bool Testing;
        static readonly Dictionary<string, int> asked = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static void Asked(string page) { lock (asked) { int n; asked.TryGetValue(page, out n); asked[page] = n + 1; } }
        internal static int AskedCount(string page) { lock (asked) { int n; return asked.TryGetValue(page, out n) ? n : 0; } }

        // the kept answer (off the window's thread: the first ask reads the file)
        internal static ToolMemory.Res Kept(string page) { return ToolMemory.Get(Prefix + page, "", ToolMemory.View); }
        internal static void Keep(string page, object o) { Keep(page, o, null); }
        internal static void Keep(string page, object o, string skip) { if (o != null) ToolMemory.Put(Prefix + page, null, Rows(o, skip)); }   /* skip: a field left out (a reading's own copy of the kept part) */
        internal static List<string[]> Rows(object o) { return Rows(o, null); }
        static List<string[]> Rows(object o, string skip) { var p = Pack(o); var d = p as Dictionary<string, object>; if (d != null && skip != null) d.Remove(skip); return new List<string[]> { new[] { "3", "kept page", Json.Write(p), "", "i" } }; }
        internal static T Unrow<T>(ToolMemory.Res r) where T : class
        {
            var rows = r == null ? null : r.Rows; if (rows == null || rows.Count == 0 || rows[0].Length < 3) return null;   /* asked once: a kept page is unpacked on every ask */
            try { return Unpack(typeof(T), Json.Parse(rows[0][2])) as T; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("kept page " + r.Id + ": " + e.GetType().Name); return null; }
        }

        // ---------- a page's facts to JSON and back: the public fields of plain classes, lists of them, text, numbers, times
        internal static object Pack(object o)
        {
            if (o == null) return null;
            if (o is string) return o; if (o is bool) return o;
            if (o is int) return (double)(int)o; if (o is long) { long n = (long)o; return Math.Abs(n) < (1L << 52) ? (object)(double)n : n.ToString(CultureInfo.InvariantCulture); }   /* a graphics card's id is a 64-bit number: kept exactly, as text */ if (o is double) return o; if (o is float) return (double)(float)o;
            if (o is DateTime) return ((DateTime)o).ToString("o", CultureInfo.InvariantCulture);
            var arr = o as string[]; if (arr != null) return arr.Select(s => (object)(s ?? "")).ToList();
            var set = o as HashSet<string>; if (set != null) return set.Select(s => (object)(s ?? "")).ToList();
            var list = o as IList; if (list != null) { var l = new List<object>(); foreach (var x in list) l.Add(Pack(x)); return l; }
            var t = o.GetType(); if (t.IsPrimitive || o is IDictionary || o is Delegate) return null;
            var d = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) { var v = Pack(f.GetValue(o)); if (v != null) d[f.Name] = v; }
            return d;
        }
        internal static object Unpack(Type t, object v)
        {
            if (v == null) return null; t = Nullable.GetUnderlyingType(t) ?? t;
            if (t == typeof(string)) return v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture);
            if (t == typeof(bool)) return v is bool ? v : (object)null;
            if (t == typeof(double)) return v is double ? v : (object)null;
            if (t == typeof(float)) return v is double ? (object)(float)(double)v : null;
            if (t == typeof(int)) return v is double ? (object)(int)Math.Max(int.MinValue, Math.Min(int.MaxValue, (double)v)) : null;
            if (t == typeof(long)) { long n; return v is double ? (object)(long)(double)v : v is string && long.TryParse((string)v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (object)n : null; }
            if (t == typeof(DateTime)) { DateTime at; return v is string && DateTime.TryParseExact((string)v, "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at) ? (object)at : null; }
            var lv = v as List<object>;
            if (t == typeof(string[])) return lv == null ? null : lv.Select(x => x as string ?? "").ToArray();
            if (t == typeof(int[])) return lv == null ? null : lv.Select(x => x is double ? (int)(double)x : 0).ToArray();
            if (t == typeof(HashSet<string>)) return lv == null ? null : new HashSet<string>(lv.OfType<string>(), StringComparer.OrdinalIgnoreCase);
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { if (lv == null) return null; var l = (IList)Activator.CreateInstance(t); Fill(l, t.GetGenericArguments()[0], lv); return l; }
            var dv = v as Dictionary<string, object>; if (dv == null || t.IsPrimitive || t.IsAbstract) return null;
            object o; try { o = Activator.CreateInstance(t, true); } catch (MissingMethodException) { return null; }
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object fv; if (!dv.TryGetValue(f.Name, out fv) || fv == null) continue;
                var ft = f.FieldType;
                if (ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(List<>) && f.IsInitOnly) { var have = f.GetValue(o) as IList; var src = fv as List<object>; if (have != null && src != null) { have.Clear(); Fill(have, ft.GetGenericArguments()[0], src); } continue; }   /* a readonly list: filled where it is */
                var x = Unpack(ft, fv); if (x != null) f.SetValue(o, x);
            }
            return o;
        }
        static void Fill(IList l, Type et, List<object> src) { foreach (var x in src) { var u = Unpack(et, x); if (u != null) l.Add(u); } }

        // ================================================================== My apps (and Start-up)
        internal sealed class Apps
        {
            public DateTime At; public List<Storage.App> List = new List<Storage.App>();
            public DateTime ScanAt = DateTime.MinValue; public string ScanDrive = ""; public List<string> Drives = new List<string>();
            public List<Startup.Item> Start = new List<Startup.Item>(); public List<string[]> Signers = new List<string[]>();   /* { program's full path, signer ("" none, "?" no file) } */
        }
        // the installed apps with My storage's kept walk of every drive (known: the walk already in memory), what starts with
        // Windows and who signed it - the same reads My apps and Start-up made on opening
        internal static Apps ReadApps(Storage.Scan known)
        {
            var k = new Apps { At = DateTime.Now }; string drive = FullView.SystemDriveOf();
            var s = known != null && known.Drive == drive ? known : Storage.Kept(drive); var apps = Storage.InstalledApps();
            var all = s; if (s != null) { k.Drives.Add(s.Drive); k.ScanAt = s.At; k.ScanDrive = s.Drive; }
            foreach (var d in Storage.Drives())
            {
                if (string.Equals(d.Name, drive, StringComparison.OrdinalIgnoreCase) || Storage.CloudDrive(d)) continue;
                var o = Storage.Kept(d.Name); if (o == null) continue;
                if (all == null) all = new Storage.Scan { Drive = drive };
                else if (all == s) all = new Storage.Scan { Drive = s.Drive, At = s.At, Data = s.Data, Installs = new Dictionary<string, long>(s.Installs, StringComparer.OrdinalIgnoreCase) };
                foreach (var kv in o.Installs) all.Installs[kv.Key] = kv.Value;
                k.Drives.Add(o.Drive);
            }
            k.List = Storage.Fill(apps, all);
            ReadStart(k);
            return k;
        }
        internal static void ReadStart(Apps k)
        {
            k.Start = Startup.List(); k.Signers.Clear();
            foreach (var full in FullView.StartupPrograms(k.Start))
            { k.Signers.Add(new[] { full, System.IO.File.Exists(full) ? Signed.Name(full) : "?" }); }
        }

        // ================================================================== Where's the break? (22 Dec, Adeeb: "My internet to My
        // security should have done a soft run"): the last walk, the page's own or the daily one, with its time
        internal sealed class Break
        {
            public DateTime At; public string Lang = "", Verdict = "", Why = "", Basis = ""; public int BreakAt = -1, Level = -1; public bool Sure, Proxied, Captive, Others, VpnPart;
            public List<string[]> Steps = new List<string[]>(), Layers = new List<string[]>(), Facts = new List<string[]>();   /* { level, value }, { id, state, level, line }, { layer id, then the fact's own } */
        }
        internal static Break Of(BreakResult r, LayerResult lr)
        {
            var b = new Break { At = DateTime.Now, Lang = Cfg.Lang, Verdict = r.Verdict, Why = r.Why, Basis = r.Basis, BreakAt = r.BreakAt, Level = r.Level, Sure = r.Sure, Proxied = r.Proxied, Captive = r.Captive, Others = r.Others, VpnPart = r.VpnPart };
            for (int i = 0; i < r.Lv.Length; i++) b.Steps.Add(new[] { r.Lv[i].ToString(CultureInfo.InvariantCulture), r.Val[i] });
            if (lr != null && lr.Done) foreach (var l in lr.Layers) { b.Layers.Add(new[] { l.Id, l.State.ToString(CultureInfo.InvariantCulture), l.Lv.ToString(CultureInfo.InvariantCulture), l.Line }); foreach (var f in l.FactsCopy()) b.Facts.Add(new[] { l.Id }.Concat(f.Select(z => z ?? "")).ToArray()); }
            return b;
        }
        internal static BreakResult ToBreak(Break b, out LayerResult lr)
        {
            lr = null; if (b == null || b.Verdict == "" || b.Lang != Cfg.Lang) return null;   /* its words are in the language it ran in */
            var r = new BreakResult { At = b.At, BreakAt = b.BreakAt, Level = b.Level, Sure = b.Sure, Basis = b.Basis, Proxied = b.Proxied, Captive = b.Captive, Others = b.Others, VpnPart = b.VpnPart, Verdict = b.Verdict, Why = b.Why, Done = true };
            int n; for (int i = 0; i < r.Lv.Length && i < b.Steps.Count; i++) if (b.Steps[i].Length > 1) { if (int.TryParse(b.Steps[i][0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) r.Lv[i] = n; r.Val[i] = b.Steps[i][1]; }
            if (b.Layers.Count == 0) return r;
            lr = new LayerResult { Done = true };
            foreach (var l in lr.Layers)
            {
                var k = b.Layers.FirstOrDefault(z => z.Length > 3 && z[0] == l.Id); if (k == null) continue;
                if (int.TryParse(k[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) l.State = n; if (int.TryParse(k[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) l.Lv = n; l.Line = k[3];
                foreach (var f in b.Facts.Where(z => z.Length > 1 && z[0] == l.Id)) l.Facts.Add(f.Skip(1).ToArray());
            }
            return r;
        }
        // the daily one: the first walk only (a few pings and one lookup), never while the internet check is off or an IT team allows no online checks
        internal static Break ReadBreak(Monitor m, Func<bool> stop)
        {
            if (m == null || Cfg.NetSec == 0 || Policy.NoOnline) return null;
            var r = new BreakResult(); BreakCheck.Run(m, r, MyNet.Current.Top.ToList(), delegate { }, stop); return r.Done && r.Verdict != "" && !stop() ? Of(r, null) : null;
        }
        // ================================================================== Hardware
        internal sealed class Hw { public DateTime At; public HwSpecs.Specs Specs; public HwLive.Facts Facts; }
        internal static Hw ReadHw()
        {
            var sp = HwLive.Specs(); var f = HwLive.GetFacts(true);
            return sp == null || f == null ? null : new Hw { At = DateTime.Now, Specs = sp, Facts = f };
        }

        // ================================================================== Your Wi-Fi: the air (LinkInfo.Air)
        internal static LinkInfo.Air ReadWifi(Monitor m) { return LinkInfo.ReadAir(m); }
    }
}
