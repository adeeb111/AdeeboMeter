// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Pages ready before you open them, part 3 (1.1.9, Adeeb 22 Dec: "The whole thing should be doing a soft run and showing me a
// view, I click somewhere I don't wait for it to be finished ... it should be saving that view until another run is completed").
//   - what: the rest of My Internet, My PC, My Apps and My Security, each page's last finished facts as one kept row (PageKeep.cs)
//   - made by the daily soft run: Network Doctor, Health, the security day (changes, camera and microphone, counts), the Windows
//     fixes and apps beside the locks, this week's attacked flaws, data by app, the 30-day comparison, the passports most used,
//     each app's use, the old temp files. All of them read this PC only
//   - made by the page itself: Internet traffic (counts and countries - never an address), the graphics card's last reading,
//     and a checked destination - only one you saved with Pin (a typed one is never saved)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    static partial class PageKeep
    {
        // what is worked out from History or shows what was used: "Delete all saved history now" takes these too
        internal static readonly string[] FromHistory = { "doctor", "compare", "secday", "passport", "appuse", "mynet", "bytes", "gpu", "dest", "stream" };
        /* 26 Dec: every kept answer, not only those worked out from History - they hold Wi-Fi names, addresses and program folders. The next quiet run makes them again */
        internal static void ForgetHistory() { ToolMemory.Forget(FromHistory.Select(z => Prefix + z).Concat(SoftRun.Jobs.Select(j => j.Id)).Concat(ToolMemory.Kept()).Distinct().ToList()); }

        // ================================================================== Streaming: what your internet carried this week, how its evenings
        // went (both from History - no traffic of its own), and whether the server of your newest saved link answers. No video is downloaded
        internal sealed class StreamDay { public double Best = -1, Ms = -1; public int EvMin, EvBad, Tried, Lost; public string Host = ""; }
        internal static StreamDay ReadStream(Toolkit.Run run)
        {
            var d = new StreamDay();
            for (int i = 0; i < 7 && !run.Stop; i++) StreamAdd(d, History.Load(DateTime.Today.AddDays(-i)).M);
            var l = StreamCheck.Links().FirstOrDefault(); Uri u;
            if (l != null && !Policy.NoOnline && !run.Stop && Uri.TryCreate(l[1], UriKind.Absolute, out u)) { var k = Sectors.Knock(u.Host, u.Port, 5, run); if (!run.Stop) { d.Host = u.Host; d.Tried = k.Ms.Count + k.Lost; d.Lost = k.Lost; d.Ms = k.Ms.Count == 0 ? -1 : k.Avg; } }
            return run.Stop ? null : d;
        }
        // one day's minutes (History's columns: 0 the second of the day, 4 down, 6 the internet's delay, 11 lost %). An evening is 18:00 to 23:00
        internal static void StreamAdd(StreamDay d, List<double[]> minutes)
        {
            foreach (var r in minutes)
            {
                if (r[4] > d.Best) d.Best = r[4]; if (r[0] < 18 * 3600 || r[0] >= 23 * 3600 || double.IsNaN(r[6]) && double.IsNaN(r[11])) continue;
                d.EvMin++; if (r[6] > 150 || r[11] >= 2) d.EvBad++;
            }
        }

        // ================================================================== Markets: the line to your broker, ten knocks (connect, then close)
        internal sealed class LineDay { public string Host = ""; public double Ms = -1; public int Tried, Lost, Refused; }
        internal static LineDay ReadLine(Func<bool> stop, Func<bool> online)
        {
            string host = Cfg.TradeHost; if (host == "" || Policy.NoOnline) return null; var l = LineCheck.Look(host, 10, stop); if (stop()) return null; return Heard(Of(host, l), online);
        }
        // no answer at all while this PC's own internet wasn't answering (or wasn't measured) says nothing about the broker: nothing is kept
        internal static LineDay Heard(LineDay d, Func<bool> online) { return d.Ms < 0 && d.Refused == 0 && d.Tried > 0 && !online() ? null : d; }
        internal static LineDay Of(string host, List<WatchKit.Sample> l) { double ms = Ring.Middle(l.Where(s => !double.IsNaN(s.Far)).Select(s => s.Far).ToArray()); return new LineDay { Host = host, Ms = double.IsNaN(ms) ? -1 : ms, Tried = l.Count(s => !s.NoProbe || s.Refused), Lost = l.Count(s => s.FarLost && !s.NoProbe && !s.Refused), Refused = l.Count(s => s.Refused) }; }
        // 0 good, 1 slow, 2 bad, 3 couldn't be asked - LineCheck.Decide's own lines, without a word about "now"
        internal static int LineLv(LineDay d) { return d == null || d.Tried == 0 || d.Refused >= d.Tried /* the server is there and said no to that port */ ? 3 : d.Ms < 0 ? 2 : d.Ms > 320 || d.Lost * 100 / d.Tried >= 6 && d.Lost > 1 ? 2 : d.Ms > 120 || d.Lost > 0 ? 1 : 0; }

        // ================================================================== Network Doctor
        internal sealed class Doc { public Doctor.Result R; public int Suspect = -1; }
        internal static Doc Of(Doctor.Result r)
        {
            if (r == null) return null; var ch = r.Changes.Where(c => c.Kind != "restart").Take(150).ToList();   /* the page shows 40, and the days' pins */
            return new Doc { Suspect = r.Suspect == null ? -1 : ch.IndexOf(r.Suspect), R = new Doctor.Result { Days = r.Days, Changes = ch, Suspect = r.Suspect, Why = r.Why, Capped = r.Capped, WhyT = r.WhyT, DataDays = r.DataDays, At = r.At, Snapshots = r.Snapshots, LogErr = r.LogErr } };
        }
        internal static Doctor.Result ToDoctor(Doc d)
        {
            if (d == null || d.R == null || d.R.Days.Count == 0) return null;
            if (d.Suspect >= 0 && d.Suspect < d.R.Changes.Count) d.R.Suspect = d.R.Changes[d.Suspect];   /* the page tells the suspect by the object */
            if (d.R.Suspect != null && d.R.Suspect.F == null) d.R.Suspect = null;
            return d.R;
        }
        internal static Doc ReadDoctor() { Doctor.SnapToday(); return Of(Doctor.Analyse(14)); }

        // ================================================================== PC Care: how much old temp there is (the clean-up counts again)
        internal sealed class Temp { public int Files; public long Bytes; public bool Partial; }
        internal static Temp ReadTemp() { var t = CareFix.ScanTemp(TimeSpan.FromMinutes(30)); return t == null || t.Refused ? null : new Temp { Files = t.Files, Bytes = t.Bytes, Partial = t.Partial }; }

        // ================================================================== Health
        internal sealed class HealthRows { public List<string[]> Rows = new List<string[]>(); }
        internal static HealthRows ReadHealth(Monitor m) { var r = HealthCheck.Run(m); return r == null || r.Count == 0 ? null : new HealthRows { Rows = r }; }

        // ================================================================== My Security: the last day (Overview and Privacy)
        internal sealed class SecDay { public List<Ledger.E> Changes = new List<Ledger.E>(); public List<SecWatch.Sess> Sess = new List<SecWatch.Sess>(); public List<PcKnows.Use> Loc = new List<PcKnows.Use>(); public int Online = -1, Listen = -1; }
        internal static SecDay ReadSecDay(Monitor m)
        {
            var d = new SecDay { Changes = SecWatch.Changes(DateTime.Now.AddHours(-24)), Sess = SecWatch.Sessions(DateTime.Today.AddDays(-7)), Loc = PcKnows.Uses("location") };
            try { d.Online = m.Connections(false).Where(c => c.State == "ESTABLISHED" && Watch.IsPublic(c.RemoteIp) && !string.IsNullOrEmpty(c.Proc)).Select(c => c.Proc).Distinct(StringComparer.OrdinalIgnoreCase).Count(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { Dictionary<int, string> names; lock (m.L) names = m.PidNames; d.Listen = Tables.Tcp(true, names, true).Where(c => c.State == "LISTEN").Select(c => SecWatch.ListenKey(c.Proc, c.Local, c.LocalPort)).Where(z => z != null).Distinct().Count(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return d;
        }
        // a kept day never says "in use now": what was open when it was kept ends there
        internal static SecDay Closed(SecDay d, DateTime at)
        {
            if (d == null) return null;
            foreach (var s in d.Sess) if (s.Open) s.Stop = at > s.Start ? at : s.Start.AddMinutes(1);
            foreach (var u in d.Loc) if (u.Now) { u.Now = false; u.At = at; }
            return d;
        }
        internal static SecDay Trim(SecDay d) { return new SecDay { Changes = d.Changes.Take(60).ToList(), Sess = d.Sess.Skip(Math.Max(0, d.Sess.Count - 200)).ToList(), Loc = d.Loc.Take(12).ToList(), Online = d.Online, Listen = d.Listen }; }

        // ================================================================== the Checkup's picture: the parts its checks don't have
        internal sealed class SecPic { public DateTime LastFix; public string[] Patch; public List<string[]> Apps = new List<string[]>(); }
        internal static SecPic Of(FullView.SecVisualData d) { return d == null || d.Waiting || d.Patch == null ? null : new SecPic { LastFix = d.LastFix, Patch = d.Patch, Apps = d.Apps.Take(40).ToList() }; }
        internal static SecPic ReadSecPic() { return Of(FullView.SecVisual(id => { var r = ToolMemory.Latest(SoftRun.SecPrefix + id, ToolMemory.View); return r == null ? null : r.Rows; })); }

        // ================================================================== World: the flaws attacked this week
        internal sealed class Flaws { public bool On; public List<WorldThreats.Flaw> List = new List<WorldThreats.Flaw>(); }
        internal static Flaws ReadFlaws()
        {
            DateTime at; var kev = PcSecure.Load(out at); bool on = kev.Count > 0 && Clock.Age(at).TotalDays <= 42;
            return new Flaws { On = on, List = on ? WorldThreats.Flaws(kev, PcSecure.Installed(), DateTime.Now, 7) : new List<WorldThreats.Flaw>() };
        }

        // ================================================================== Internet traffic: Windows' counts per app
        internal sealed class Bytes { public DateTime At; /* when Windows was asked - not when it was kept */ public string Net = ""; public List<AppBytes.Row> Day = new List<AppBytes.Row>(), Week = new List<AppBytes.Row>(), Month = new List<AppBytes.Row>(); }
        internal static Bytes Of(AppBytes.View v) { return v == null || v.State != AppBytes.State.Ready ? null : new Bytes { At = v.At, Net = v.Net, Day = v.Days[0], Week = v.Days[1], Month = v.Days[2] }; }   /* 22 Dec: every app - cut at 60, the totals came out too low */
        internal static AppBytes.View ToBytes(Bytes b, DateTime at)
        {
            if (b == null) return null; if (b.At != DateTime.MinValue && b.At < at) at = b.At; var v = new AppBytes.View { State = AppBytes.State.Ready, Net = b.Net, At = at };
            v.Days = new[] { at.Date == DateTime.Today ? b.Day : new List<AppBytes.Row>(), b.Week, b.Month }; return v;   /* yesterday's "today" isn't today */
        }
        internal static Bytes ReadBytes() { return Of(AppBytes.Read(DateTimeOffset.Now)); }

        // ================================================================== World outages: Compare my connections (30 days of History)
        internal sealed class Compared { public List<WorldOutages.Conn> List = new List<WorldOutages.Conn>(); }
        internal static Compared ReadCompare() { return new Compared { List = WorldOutages.Compare(30) }; }

        // ================================================================== Passport: the last opened, then the most used
        internal const int PassMax = 24;   /* 22 Dec: was 8, and the page offers 30 apps to click */
        internal sealed class Passes { public List<AppPassport.P> List = new List<AppPassport.P>(); }
        internal static AppPassport.P PassOf(List<AppPassport.P> l, Storage.App a)
        {
            if (l == null || a == null) return null;
            return l.FirstOrDefault(p => p.App != null && AppPassport.Same(p.App, a)) ?? l.FirstOrDefault(p => p.App != null && p.App.Name == a.Name && p.App.Publisher == a.Publisher && p.App.Install == a.Install);   /* updated since: the same app */
        }
        // p first, then the ones before it; History cut to what the page shows
        internal static Passes Add(List<AppPassport.P> was, AppPassport.P p)
        {
            var l = new List<AppPassport.P> { p }; if (was != null) l.AddRange(was.Where(z => z != p && z.App != null && PassOf(new List<AppPassport.P> { p }, z.App) == null));
            foreach (var z in l) if (z.History.Count > 6) z.History = z.History.Take(6).ToList();
            return new Passes { List = l.Take(PassMax).ToList() };
        }
        internal static List<Storage.App> PassPick(List<Storage.App> list, List<AppPassport.P> was, IEnumerable<string> programs)
        {
            var pick = new List<Storage.App>();
            if (was != null) foreach (var p in was) { var a = list.FirstOrDefault(z => PassOf(new List<AppPassport.P> { p }, z) != null); if (a != null && !pick.Contains(a)) pick.Add(a); }
            var probe = list.Select(a => { var p = new AppPassport.P { App = a }; if (a.Exe != "") p.Exes.Add(System.IO.Path.GetFileName(a.Exe)); return p; }).ToList();
            foreach (var n in programs) { if (pick.Count >= PassMax) break; var m = probe.FirstOrDefault(p => AppPassport.Mine(p, n)); if (m != null && !pick.Contains(m.App)) pick.Add(m.App); }
            return pick.Take(PassMax).ToList();
        }
        internal static Passes ReadPasses(Monitor m, Func<bool> stop)
        {
            var k = Unrow<Apps>(Kept("apps")); var list = k != null && k.List.Count > 0 ? k.List : Storage.InstalledApps(); var had = Unrow<Passes>(Kept("passport"));
            Func<string, double> num = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; };
            var used = AppTrack.Read(DateTime.Now.AddDays(-30), "", "").Where(c => c.Length >= 16).GroupBy(c => c[2], StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Sum(c => num(c[5]))).Take(40).Select(g => g.Key).ToList();
            var o = new Passes(); AppPassport.Src src = null;
            foreach (var a in PassPick(list, had == null ? null : had.List, used)) { if (stop()) return null; if (src == null) src = AppPassport.Sources(m); var p = AppPassport.Build(a, src); if (p.History.Count > 6) p.History = p.History.Take(6).ToList(); o.List.Add(p); }
            return o.List.Count == 0 ? null : o;
        }

        // ================================================================== My Apps: how each app was used (98 days of sessions, Windows' counts)
        internal sealed class UseRow { public string Key = ""; public FullView.AppUse Use; }
        internal sealed class Uses { public DateTime Since; public List<UseRow> List = new List<UseRow>(); }
        internal static Uses Of(Dictionary<string, FullView.AppUse> d, DateTime since) { return new Uses { Since = since, List = d.Select(kv => new UseRow { Key = kv.Key, Use = kv.Value }).ToList() }; }
        internal static Uses ReadUse(Func<bool> stop)
        {
            var k = Unrow<Apps>(Kept("apps")); var list = k != null && k.List.Count > 0 ? k.List : Storage.InstalledApps(); DateTime since;
            var d = FullView.AppsUseRead(list, new Dictionary<string, AppPassport.P>(StringComparer.Ordinal), stop, out since); return d == null || d.Count == 0 ? null : Of(d, since);
        }

        // ================================================================== Internet traffic: the last watch, as counts - no address is kept
        internal sealed class NetPlace { public string Cc = ""; public int Flows, Active; public List<string[]> Apps = new List<string[]>(); }
        internal sealed class NetView { public int Unique, Active, Truncated, Unplaced, NoList, Secure, Web, OtherPort, V4, V6; public List<NetPlace> Places = new List<NetPlace>(); public List<MyNet.AppRow> Apps = new List<MyNet.AppRow>(); }
        internal static NetView Of(MyNet.View v)
        {
            if (v == null || v.State != MyNet.State.Done || v.Samples == 0) return null;
            var o = new NetView { Unique = v.Unique, Active = v.Active, Truncated = v.Truncated, Unplaced = v.Unplaced, NoList = v.NoList, Secure = v.Secure, Web = v.Web, OtherPort = v.OtherPort, V4 = v.V4, V6 = v.V6, Apps = v.Apps.ToList() };
            foreach (var p in v.Places) o.Places.Add(new NetPlace { Cc = p.Cc, Flows = p.Flows, Active = p.Active, Apps = p.Apps.Select(a => new[] { a.Key, a.Value.ToString(CultureInfo.InvariantCulture) }).ToList() });
            return o;
        }
        internal static MyNet.View ToNet(NetView k, DateTime at)
        {
            if (k == null) return null; int n;
            var v = new MyNet.View { State = MyNet.State.Done, Started = at, Ended = at, Unique = k.Unique, Active = k.Active, Truncated = k.Truncated, Unplaced = k.Unplaced, NoList = k.NoList, Secure = k.Secure, Web = k.Web, OtherPort = k.OtherPort, V4 = k.V4, V6 = k.V6, Apps = k.Apps.Where(a => a.Name != null).ToList() };
            foreach (var p in k.Places.Where(p => p.Cc != "")) v.Places.Add(new MyNet.Place { Cc = p.Cc, Flows = p.Flows, Active = p.Active, Apps = p.Apps.Where(a => a.Length > 1).Select(a => new KeyValuePair<string, int>(a[0], int.TryParse(a[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0)).ToList() });
            return v;
        }

        // ================================================================== GPU: the card's last whole reading
        internal sealed class Gpu { public GpuNow.Snap S; public List<string[]> Eng = new List<string[]>(); }
        internal static Gpu Of(GpuNow.Snap s) { return s == null || !s.Real ? null : new Gpu { S = s, Eng = s.Eng.Select(e => new[] { e.Key, e.Value.ToString("R", CultureInfo.InvariantCulture) }).ToList() }; }
        internal static GpuNow.Snap ToGpu(Gpu g, DateTime at)
        {
            if (g == null || g.S == null || !g.S.Real || g.S.Name == "") return null; double v;
            foreach (var e in g.Eng) if (e.Length > 1 && double.TryParse(e[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) g.S.Eng[e[0]] = v;
            g.S.At = at; return g.S;
        }

        // ================================================================== Check a destination: a saved one's last result
        internal sealed class DestCard { public string Title = ""; public List<string[]> Rows = new List<string[]>(); }
        internal sealed class Dest
        {
            public string Target = "", Verdict = "", Input = "", Ip = "", TlsProto = "", TlsIssuer = "", Inspected = "", CertWhy = "", Cc = ""; public int Level = -1, Port; public bool NoReply; public double DnsMs = double.NaN, TcpMs = double.NaN, TlsMs = double.NaN, TtfbMs = double.NaN;
            public List<string[]> Story, Findings, Steps = new List<string[]>(); public List<string> HopCcs = new List<string>(); public List<DestCard> Cards = new List<DestCard>();
        }
        internal static Dest Of(DestResult r)
        {
            if (r == null || !r.Done || r.Verdict == "") return null;
            var d = new Dest { Target = r.Target, Verdict = r.Verdict, Input = r.Input, Ip = r.Ip, TlsProto = r.TlsProto, TlsIssuer = r.TlsIssuer, Inspected = r.Inspected, CertWhy = r.CertWhy, Cc = r.Cc, Level = r.Level, Port = r.Port, NoReply = r.NoReply, DnsMs = r.DnsMs, TcpMs = r.TcpMs, TlsMs = r.TlsMs, TtfbMs = r.TtfbMs, Story = r.Story, Findings = r.Findings, HopCcs = r.HopCcs };
            for (int i = 0; i < r.Lv.Length; i++) d.Steps.Add(new[] { r.Lv[i].ToString(CultureInfo.InvariantCulture), r.Val[i] ?? "" });
            foreach (var c in r.CardsCopy()) d.Cards.Add(new DestCard { Title = c.Key, Rows = c.Value }); return d;
        }
        internal static DestResult ToDest(Dest d, DateTime at)
        {
            if (d == null || d.Verdict == "") return null; int n;
            var r = new DestResult { Target = d.Target, Verdict = d.Verdict, Input = d.Input, Ip = d.Ip, TlsProto = d.TlsProto, TlsIssuer = d.TlsIssuer, Inspected = d.Inspected, CertWhy = d.CertWhy, Cc = d.Cc, Level = d.Level, Port = d.Port, NoReply = d.NoReply, DnsMs = d.DnsMs, TcpMs = d.TcpMs, TlsMs = d.TlsMs, TtfbMs = d.TtfbMs, Story = d.Story, Findings = d.Findings, HopCcs = d.HopCcs, At = at, Done = true };
            for (int i = 0; i < r.Lv.Length && i < d.Steps.Count; i++) if (d.Steps[i].Length > 1) { if (int.TryParse(d.Steps[i][0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) r.Lv[i] = n; r.Val[i] = d.Steps[i][1]; }
            foreach (var c in d.Cards) r.AddCard(c.Title, c.Rows); return r;
        }
    }
}
