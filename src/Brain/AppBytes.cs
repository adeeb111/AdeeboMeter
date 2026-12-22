// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Data by app (1.1.9, Adeeb 19 Dec): how much each app sent and received - today, 7 days, 30 days. Windows counts this itself
// all the time (Settings > Network & internet > Data usage); this only asks it, so nothing of ours runs in the background and
// the days AdeeboMeter was closed are in it too.
//   - asked through Windows' own connection profile (Windows.Networking.Connectivity), by name at run time: the app builds
//     with the compiler that ships in Windows, which has no Windows Runtime references. No admin
//   - for the connection in use only. Read when the page opens, never sent. The last counts are kept for the page
//     (PageKeep, "page:bytes") only while history is recorded, and Delete all saved history takes them
//   - a PC that refuses (a policy, an old Windows) says so on the page, with the way to Windows' own list
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    static class AppBytes
    {
        public enum State { Idle, Ready, Offline, Refused }
        public sealed class Row { public string Name = ""; public long Down, Up; public bool New; public long All { get { return Down + Up; } } }
        public sealed class View
        {
            public State State; public string Net = "", Why = ""; public bool Wiring;   /* Wiring: a Windows type or call wasn't there - ours to fix, the self-test fails on it */
            public List<Row>[] Days = { new List<Row>(), new List<Row>(), new List<Row>() };   /* today, 7 days, 30 days - biggest first */
            public DateTime At;
        }
        static readonly object k = new object(); static View view = new View(); static bool busy; static DateTime asked = DateTime.MinValue;
        public static volatile int Version;
        public static View Current { get { lock (k) return view; } }
        public static bool Busy { get { lock (k) return busy; } }

        // ask again when the answer is over 5 minutes old; the older one stays up meanwhile
        public static void Refresh() { Refresh(false); }
        public static void Refresh(bool again)   /* again: Check again pressed - asked however new the answer is */
        {
            lock (k) { if (busy || !again && asked != DateTime.MinValue && (Clock.Mono - asked).TotalMinutes < 5) return; busy = true; asked = Clock.Mono; }
            Version++; int ep = ToolMemory.Epoch;
            Task.Factory.StartNew(() =>
            {
                View v = null;
                try { v = Read(DateTimeOffset.Now); }
                finally { lock (k) { busy = false; if (ep != ToolMemory.Epoch) v = null;   /* 22 Dec: asked before "Delete all saved history" - its answer came after it and was kept again */ if (v != null) view = v; if (v == null || v.State != State.Ready) asked = DateTime.MinValue; } Version++; }   /* 20 Dec: only a real answer starts the 5 minutes - Offline or Refused asks again on the next look (reconnected) */
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        // 21 Dec PC test: the passport and All apps read Current before the traffic card had ever asked Windows - an empty
        // answer said "not in Windows' count" for Edge (4.9 GB that week). Off the window's thread only: asks, waits up to waitMs
        public static View Fresh(int waitMs)
        {
            Refresh(); var sw = System.Diagnostics.Stopwatch.StartNew();
            while (Busy && sw.ElapsedMilliseconds < waitMs) Thread.Sleep(100);
            return Current;
        }

        internal static View Read(DateTimeOffset now)
        {
            var v = new View { At = now.LocalDateTime };
            try
            {
                var p = Static("NetworkInformation", "GetInternetConnectionProfile"); if (p == null) { v.State = State.Offline; return v; }
                v.Net = Program.Plain(Convert.ToString(Need(Win("ConnectionProfile").GetProperty("ProfileName"), "ProfileName").GetValue(p, null), CultureInfo.InvariantCulture) ?? "").Trim();
                var today = new DateTimeOffset(now.LocalDateTime.Date);
                var t = Ask(p, today, now); var week = Ask(p, now.AddDays(-7), now); var before = Ask(p, now.AddDays(-30), now.AddDays(-7)); var month = Ask(p, now.AddDays(-30), now);
                v.Days = Judge(t, week, before, month); v.State = State.Ready;
            }
            catch (Exception e)
            {
                if (e is OutOfMemoryException) throw;
                var x = e; while ((x is TargetInvocationException || x is AggregateException) && x.InnerException != null) x = x.InnerException;
                v.State = State.Refused; v.Why = Draw.Trunc(x.Message, 120); v.Wiring = x is MissingMemberException || x is TypeLoadException || x is ArgumentException || x is InvalidCastException || x is NullReferenceException;
                Program.Log("data by app: " + x.GetType().Name + " " + x.Message);
            }
            return v;
        }

        // ---------- Windows' side, by name
        const string Ns = "Windows.Networking.Connectivity";
        static T Need<T>(T x, string what) where T : class { if (x == null) throw new MissingMemberException("no " + what); return x; }
        static Type Win(string name) { return Need(Type.GetType(Ns + "." + name + ", " + Ns + ", ContentType=WindowsRuntime", false), name); }
        static object Static(string type, string method) { return Need(Win(type).GetMethod(method, Type.EmptyTypes), method).Invoke(null, null); }
        static List<KeyValuePair<string, long[]>> Ask(object profile, DateTimeOffset from, DateTimeOffset to)
        {
            var l = new List<KeyValuePair<string, long[]>>(); if (to <= from) return l;
            Type states = Win("NetworkUsageStates"), item = Win("AttributedNetworkUsage"), list = typeof(IReadOnlyList<>).MakeGenericType(item);
            var op = Need(Win("ConnectionProfile").GetMethod("GetAttributedNetworkUsageAsync"), "GetAttributedNetworkUsageAsync").Invoke(profile, new object[] { from, to, Activator.CreateInstance(states) });
            var ext = Need(Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", false), "WindowsRuntimeSystemExtensions");
            var asTask = Need(ext.GetMethods().FirstOrDefault(m => m.Name == "AsTask" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1"), "AsTask");
            var task = (Task)asTask.MakeGenericMethod(list).Invoke(null, new[] { op });
            if (!task.Wait(15000)) throw new TimeoutException("Windows didn't answer in 15 s");
            var all = task.GetType().GetProperty("Result").GetValue(task, null) as IEnumerable; if (all == null) return l;
            PropertyInfo id = Need(item.GetProperty("AttributionId"), "AttributionId"), down = Need(item.GetProperty("BytesReceived"), "BytesReceived"), up = Need(item.GetProperty("BytesSent"), "BytesSent");
            foreach (var o in all) l.Add(new KeyValuePair<string, long[]>(id.GetValue(o, null) as string ?? "", new[] { Num(down.GetValue(o, null)), Num(up.GetValue(o, null)) }));
            return l;
        }
        static long Num(object o) { decimal d = Convert.ToDecimal(o, CultureInfo.InvariantCulture); return d <= 0 ? 0 : d >= long.MaxValue / 4 ? long.MaxValue / 4 : (long)d; }

        // ---------- ours: one row per app, the biggest first, and which are new
        // new: used the internet in the last 7 days (1 MB or more) and not once in the 23 days before. With nothing on record
        // from before (a new network, a fresh Windows) no app is called new
        internal static List<Row>[] Judge(List<KeyValuePair<string, long[]>> today, List<KeyValuePair<string, long[]>> week, List<KeyValuePair<string, long[]>> before, List<KeyValuePair<string, long[]>> month)
        {
            var r = new[] { Sum(today), Sum(week), Sum(month) }; var old = new HashSet<string>(Sum(before).Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
            if (old.Count < 3) return r;
            var fresh = new HashSet<string>(r[1].Where(x => x.Name != "" && x.Name != "Windows" && x.All >= 1 << 20 && !old.Contains(x.Name)).Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var l in r) foreach (var x in l) x.New = fresh.Contains(x.Name);
            return r;
        }
        static List<Row> Sum(List<KeyValuePair<string, long[]>> l)
        {
            var d = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in l) { string n = NameOf(kv.Key); Row r; if (!d.TryGetValue(n, out r)) d[n] = r = new Row { Name = n }; r.Down += kv.Value[0]; r.Up += kv.Value[1]; }
            return d.Values.Where(r => r.All > 0).OrderByDescending(r => r.All).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "gh", "GitHub CLI" }, { "git-remote-https", "Git" }, { "git", "Git" }, { "claude", "Claude" }, { "node", "Node.js" }, { "python", "Python" }, { "WhatsAppDesktop", "WhatsApp" },
            { "svchost", "Windows" }, { "System", "Windows" }, { "ntoskrnl", "Windows" }, { "lsass", "Windows" } };
        // Windows' id for an app: a program's path (\device\harddiskvolume3\...\msedge.exe), a Store app's package
        // (Claude_pzs8sxrjxfjjc), a word of its own (System) or nothing at all ("" here: the page says Windows doesn't say)
        internal static string NameOf(string id)
        {
            id = Program.Plain(id ?? "").Trim(); if (id == "") return ""; string n, nice;
            if (id.IndexOf('\\') >= 0)
            {
                int e = id.LastIndexOf(".exe", StringComparison.OrdinalIgnoreCase); string p = e > 0 ? id.Substring(0, e) : id;   /* "...\svchost.exe [netsvcs]": the part after the program goes */
                if (p.IndexOf(@"\googleupdater\", StringComparison.OrdinalIgnoreCase) >= 0) return "Google Updater";
                n = p.Substring(p.LastIndexOf('\\') + 1); if (n == "") return "";
                return Names.TryGetValue(n, out nice) ? nice : SectionSay.AppName(n);
            }
            if (id.StartsWith("S-1-", StringComparison.Ordinal)) return "";
            int us = id.IndexOf('_'); string pk = us > 0 ? id.Substring(0, us) : id; n = pk.Substring(pk.LastIndexOf('.') + 1);
            if (Names.TryGetValue(n, out nice)) return nice;
            return us > 0 ? PcKnows.AppOf(id, false) : Draw.Trunc(id, 40);
        }
        internal static void Forget() { lock (k) { view = new View(); asked = DateTime.MinValue; } Version++; }
        internal static void TestSet(View v) { lock (k) { view = v; asked = Clock.Mono; } Version++; }   /* the self-test's and the pictures' made-up answer */
    }
}
