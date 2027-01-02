// AdeeboMeter's engine - the machine that collects (My Machines): the one place where the others leave their report. Off until its owner
// switches it on. Then it waits at one port, for machines of the same home network only, and only for those it was paired with.
// What it can be asked: take my report, show me all, a code for a new machine, how often, let one go. Nothing that touches a machine.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static class Hub
    {
        public const int MostMachines = 24, MostTalks = 6, TalkMs = 15000, CodeMinutes = 5, KeepDays = 400; const string List1 = "machines.txt";
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        sealed class Far { public string Id = "", Name = "", System = ""; public byte[] Key; public DateTime Added; public bool Always; public SortedDictionary<string, double[]> Nums = new SortedDictionary<string, double[]>(StringComparer.Ordinal); public SortedDictionary<string, string[]> Strips = new SortedDictionary<string, string[]>(StringComparer.Ordinal);   /* Always: a server - silent is a trouble. Strips: a UTC day in quarters: internet, router, own load */ public Dictionary<string, object> Report; public DateTime Seen = DateTime.MinValue; public SortedDictionary<string, int> Days = new SortedDictionary<string, int>(StringComparer.Ordinal); }
        static readonly object k = new object(); static List<Far> all = new List<Far>(); static Far self = new Far { Id = "self" }; static bool read, on; static string id = ""; static int every = 24; static byte[] codeKey; static string code = ""; static double codeTill = double.NaN; static volatile bool stop; static Thread waiter; static int talks; static volatile string open = "";
        internal static Func<Dictionary<string, object>> Mine = () => new Dictionary<string, object>();
        public static bool On { get { lock (k) { Load(); return on; } } }
        static string FileOf(string machine) { return "machine-" + machine + ".txt"; }
        static void Load()
        {
            if (read) return; read = true; foreach (var r in Store.Read(List1))
            {
                int n; if (r[0] == "on") on = r[1] == "1"; else if (r[0] == "id") id = r[1]; else if (r[0] == "every" && int.TryParse(r[1], NumberStyles.None, C, out n) && Mate.Hours.Contains(n)) every = n;
                else if (r[0] == "machine" && r.Length >= 6) { var f = new Far { Id = r[1], Name = r[2], System = r[3], Added = Report1.Time(r[4]), Key = FarLine.UnHex(r[5]), Always = r.Length > 6 && r[6] == "1" }; if (f.Key == null || f.Key.Length != FarLine.KeyLen || f.Id.Length != 16 || FarLine.UnHex(f.Id) == null) continue; all.Add(f); LoadReport(f); }
            }
            if (id == "") id = FarLine.Hex(FarLine.Random(8)); LoadReport(self);
        }
        static void Save() { Store.Write(List1, new[] { new[] { "on", on ? "1" : "0" }, new[] { "id", id }, new[] { "every", every.ToString(C) } }.Concat(all.Select(f => new[] { "machine", f.Id, f.Name, f.System, Report1.At(f.Added), FarLine.Hex(f.Key), f.Always ? "1" : "0" }))); }
        static void LoadReport(Far f)
        {
            var l = Store.Read(FileOf(f.Id)); foreach (var r in l) { int lv; if (r[0] == "seen") f.Seen = Report1.Time(r[1]); else if (r[0] == "day" && r.Length > 2 && int.TryParse(r[2], NumberStyles.None, C, out lv)) f.Days[r[1]] = lv; else if (r[0] == "num" && r.Length > 2) f.Nums[r[1]] = r[2].Split(';').Select(z => { double v; return double.TryParse(z, NumberStyles.Float, C, out v) ? v : double.NaN; }).ToArray(); else if (r[0] == "strip" && r.Length > 4 && r[2].Length == Together.PerDay && r[3].Length == Together.PerDay && r[4].Length == Together.PerDay) f.Strips[r[1]] = new[] { r[2], r[3], r[4] }; } try { f.Report = Json.ParseWhole(Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(l.Where(r => r[0] == "v").Select(r => r[1]))))) as Dictionary<string, object>; } catch (FormatException) { }
        }
        static void SaveReport(Far f) { string s = Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Write(f.Report))); Store.Write(FileOf(f.Id), new[] { new[] { "seen", Report1.At(f.Seen) } }.Concat(f.Days.Select(d => new[] { "day", d.Key, d.Value.ToString(C) })).Concat(f.Nums.Select(d => new[] { "num", d.Key, string.Join(";", d.Value.Select(v => double.IsNaN(v) ? "" : v.ToString("0.#", C))) })).Concat(f.Strips.Select(d => new[] { "strip", d.Key, d.Value[0], d.Value[1], d.Value[2] })).Concat(Enumerable.Range(0, (s.Length + 3999) / 4000).Select(i => new[] { "v", s.Substring(i * 4000, Math.Min(4000, s.Length - i * 4000)) }))); }
        internal static void ResetForTest() { Stop(); lock (k) { all = new List<Far>(); self = new Far { Id = "self" }; kept = saved = double.NaN; read = on = false; id = code = ""; every = 24; codeKey = null; codeTill = double.NaN; } }

        // ---------- open only while it is switched on
        public static void Start() { lock (k) { Load(); if (!on || waiter != null) return; stop = false; waiter = new Thread(Wait) { IsBackground = true, Name = "machines" }; waiter.Start(); } }
        public static void Stop() { Thread w; lock (k) { w = waiter; waiter = null; stop = true; } if (w != null) w.Join(3000); open = ""; }
        static void Wait()
        {
            string said = null; while (!stop)
            {
                try
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)) using (var u = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        s.Bind(new IPEndPoint(IPAddress.Any, Mate.PortNow)); s.Listen(8); u.Bind(new IPEndPoint(IPAddress.Any, Mate.PortNow)); open = "yes"; if (said != "") Program.Log("my machines: collecting for the paired machines of this home network (port " + Mate.PortNow.ToString(C) + ")"); said = ""; var b = new byte[256];
                        while (!stop)
                        {
                            var l = new List<Socket> { s, u }; Socket.Select(l, null, null, 1000000); if (l.Contains(s)) Let(s.Accept());
                            if (l.Contains(u)) { EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n; try { n = u.ReceiveFrom(b, ref from); } catch (SocketException) { continue; } if (Encoding.ASCII.GetString(b, 0, n) == FarLine.Hello + "who collects?" && HomeNet.Here(((IPEndPoint)from).Address)) try { u.SendTo(Encoding.ASCII.GetBytes(FarLine.Hello + "me"), from); } catch (SocketException) { } }
                        }
                    }
                }
                catch (SocketException e) { open = e.Message; if (e.Message != said) Program.Log("my machines: the port can't be opened (" + e.Message + ") - tried again every half minute"); said = e.Message; for (int i = 0; i < 30 && !stop; i++) Thread.Sleep(1000); }
            }
        }
        static void Let(Socket s)
        {
            bool taken = false; try
            {
                if (!HomeNet.Here(((IPEndPoint)s.RemoteEndPoint).Address)) return;   /* from outside: not a word */ if (Interlocked.Increment(ref talks) > MostTalks) { Interlocked.Decrement(ref talks); return; }
                new Thread(() => { try { using (s) Talk(new FarLine.Wire(s, TalkMs)); } catch (Exception e) { if (e is OutOfMemoryException) throw; if (!(e is SocketException || e is ObjectDisposedException)) Program.Log("my machines, a talk: " + e.Message); } finally { Interlocked.Decrement(ref talks); } }, 512 * 1024) { IsBackground = true, Name = "machine" }.Start(); taken = true;
            }
            catch (SocketException) { }
            finally { if (!taken) s.Dispose(); }
        }
        static void Talk(FarLine.Wire w)
        {
            string h = w.Next(80); if (h == null || !h.StartsWith(FarLine.Hello, StringComparison.Ordinal)) return; string cn = h.Substring(FarLine.Hello.Length); if (cn.Length != 32 || FarLine.UnHex(cn) == null) return; string sn = FarLine.Hex(FarLine.Random(16)); if (!w.Send(sn)) return; string p = w.Next(80); if (p == null) return;
            // who is it? It gave no name: the one whose key makes this proof
            Far who = null; byte[] key = null; lock (k) { foreach (var f in all) if (FarLine.Same(p, FarLine.Proof(f.Key, "machine", cn, sn))) { who = f; key = f.Key; } if (who == null && CodeOpen && FarLine.Same(p, FarLine.Proof(codeKey, "machine", cn, sn))) key = codeKey; } if (key == null) { w.Send("no"); return; }
            if (!w.Send(FarLine.Proof(key, "home", cn, sn))) return; string l = w.Next(FarLine.MaxLine), t = l == null ? null : FarLine.Open(key, "in", cn, sn, l); var q = t == null ? null : Json.ParseWhole(t) as Dictionary<string, object>; if (q == null) return;
            var a = who == null ? Join(q, key) : Answer(who, q); w.Send(FarLine.Seal(key, "out", cn, sn, Json.Write(a)));
        }
        static bool CodeOpen { get { return codeKey != null && Clocks.Up() < codeTill; } }
        static Dictionary<string, object> No(string why) { return Report1.Map("no", why); }
        static Dictionary<string, object> Join(Dictionary<string, object> q, byte[] used)
        {
            if (Report1.S(q, "op") != "join") return No("Pair this machine first."); lock (k)
            {
                if (!CodeOpen || !ReferenceEquals(used, codeKey)) return No(Mate.Gone); if (all.Count >= MostMachines) return No("There are " + MostMachines.ToString(C) + " machines already: let one go first.");
                codeKey = null; code = ""; var f = new Far { Id = FarLine.Hex(FarLine.Random(8)), Key = FarLine.Random(FarLine.KeyLen), Name = Report1.Word(Report1.S(q, "name"), 40), System = Report1.Word(Report1.S(q, "system"), 80), Added = DateTime.UtcNow }; if (f.Name == "") f.Name = "A machine"; all.Add(f); Save(); Notes.Log("machines", 3, f.Name + " was paired: its report comes here now.", "", "");
                return Report1.Map("id", f.Id, "key", FarLine.Hex(f.Key), "hub", id, "name", Report1.Word(Environment.MachineName, 40), "every", (double)every);
            }
        }
        static Dictionary<string, object> Answer(Far who, Dictionary<string, object> q)
        {
            switch (Report1.S(q, "op"))
            {
                case "report": var r = Report1.Get(q, "report") as Dictionary<string, object>; if (r == null) return No("No report came."); Take(who, Report1.Clean(r)); return Report1.Map("ok", true, "every", (double)every);
                case "view": return View();
                case "code": { string at, c = NewCode(out at); return c == "" ? No("There are too many machines already.") : Report1.Map("code", c, "address", at); }
                case "every": return SetEvery((int)Report1.N(q, "hours")) ? Report1.Map("ok", true) : No("That can be 24, 12, 6 or 1 hours.");
                case "always": return SetAlways(Report1.S(q, "id"), Report1.Get(q, "on") as bool? == true) ? Report1.Map("ok", true) : No("There is no such machine.");
                case "remove": return Remove(Report1.S(q, "id")) ? Report1.Map("ok", true) : No("There is no such machine.");
                default: return No("That can't be asked here.");
            }
        }
        // its clock may be wrong: when it came is told by this one. A day keeps the worst that was ever said of it
        static void Take(Far f, Dictionary<string, object> r)
        {
            lock (k)
            {
                if (f != self && !all.Contains(f)) return; f.Report = r; f.Seen = DateTime.UtcNow; bool other = false; string n = Report1.S(r, "name"), sy = Report1.S(r, "system"); if (f != self && n != "" && n != f.Name) { f.Name = n; other = true; } if (f != self && sy != "" && sy != f.System) { f.System = sy; other = true; } if (other) Save();
                string today = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", C); foreach (var d in Report1.L(r, "days")) { int lv = (int)Report1.N(d, "l"), was; string day = Report1.S(d, "d"); if (lv < 0 || lv > 2 || string.CompareOrdinal(day, today) > 0) continue; f.Days[day] = f.Days.TryGetValue(day, out was) ? Math.Max(was, lv) : lv; }
                string old = DateTime.Today.AddDays(-KeepDays).ToString("yyyy-MM-dd", C); foreach (var d in f.Days.Keys.Where(z => string.CompareOrdinal(z, old) < 0).ToList()) f.Days.Remove(d); Keep(f, r, today, old); if (f == self) { if (Clocks.Up() - saved < 3600) return; saved = Clocks.Up(); }   /* its own comes with every look at the page: written once an hour */ SaveReport(f);
            }
        }
        // the numbers of a year, a line a day; the quarters of a bit more than a month. A later report fills in what an earlier one couldn't know
        static void Keep(Far f, Dictionary<string, object> r, string today, string old)
        {
            foreach (var d in Report1.L(r, "nums")) { string day = Report1.S(d, "d"); if (string.CompareOrdinal(day, today) > 0) continue; double[] was; if (!f.Nums.TryGetValue(day, out was) || was.Length != Together.Nums.Length) { var w = Enumerable.Repeat(double.NaN, Together.Nums.Length).ToArray(); if (was != null) Array.Copy(was, w, Math.Min(was.Length, w.Length)); was = w; } var v = Report1.L(d, "v"); for (int i = 0; i < was.Length && i < v.Count; i++) if (v[i] is double) was[i] = Together.Nums[i] == "heat" && was[i] > (double)v[i] ? was[i] : (double)v[i]; f.Nums[day] = was; } foreach (var d in f.Nums.Keys.Where(z => string.CompareOrdinal(z, old) < 0).ToList()) f.Nums.Remove(d);
            var s = Report1.Get(r, "strip"); var from = Report1.Time(Report1.S(s, "from")); if (from == DateTime.MinValue || from > DateTime.UtcNow.AddDays(1)) return; string[] p = { Report1.S(s, "net"), Report1.S(s, "gw"), Report1.S(s, "load") }; for (int i = 0; i < p[0].Length; i++) { if (p[0][i] == '.' && p[1][i] == '.') continue; var t = from.AddMinutes(i * Together.Quarter); string day = t.ToString("yyyy-MM-dd", C); string[] q; if (!f.Strips.TryGetValue(day, out q)) f.Strips[day] = q = new[] { new string('.', Together.PerDay), new string('.', Together.PerDay), new string('0', Together.PerDay) }; int at = (int)t.TimeOfDay.TotalMinutes / Together.Quarter; for (int j = 0; j < 3; j++) { var c = q[j].ToCharArray(); c[at] = p[j][i]; q[j] = new string(c); } }
            string gone = DateTime.UtcNow.AddDays(-35).ToString("yyyy-MM-dd", C); foreach (var d in f.Strips.Keys.Where(z => string.CompareOrdinal(z, gone) < 0).ToList()) f.Strips.Remove(d);
        }
        // what was kept, as the page reads it: the last week in quarters, the last month in numbers
        static void Past(Dictionary<string, object> m, Far f) { var a = DateTime.UtcNow.Date.AddDays(1 - Together.ShowDays - 1); var b = new[] { new StringBuilder(), new StringBuilder(), new StringBuilder() }; for (var d = a; d <= DateTime.UtcNow.Date; d = d.AddDays(1)) { string[] q; f.Strips.TryGetValue(d.ToString("yyyy-MM-dd", C), out q); for (int j = 0; j < 3; j++) b[j].Append(q == null ? new string(j == 2 ? '0' : '.', Together.PerDay) : q[j]); } m["strip"] = Report1.Map("from", Report1.At(a), "net", b[0].ToString(), "gw", b[1].ToString(), "load", b[2].ToString()); string from = DateTime.Today.AddDays(-29).ToString("yyyy-MM-dd", C); m["nums"] = f.Nums.Where(z => string.CompareOrdinal(z.Key, from) >= 0).Select(z => (object)Report1.Map("d", z.Key, "v", z.Value.Select(v => Report1.Num(v)).ToList())).ToList(); }
        // everything the page shows. late: it should have sent by now, so it's off, asleep or away
        public static Dictionary<string, object> View()
        {
            var me = Report1.Clean(Mine()); lock (k)
            {
                Load(); Take(self, me); var l = new List<object> { One(self, me, DateTime.UtcNow, false, Month(self)) }; foreach (var f in all.OrderBy(z => z.Added)) { l.Add(One(f, f.Report ?? Report1.Map("name", f.Name, "system", f.System), f.Seen, f.Seen == DateTime.MinValue || (DateTime.UtcNow - f.Seen).TotalHours > every * 1.25 + 0.5, Month(f))); }
                return Report1.Map("collector", Report1.Word(Environment.MachineName, 40), "every", (double)every, "now", Report1.At(DateTime.UtcNow), "machines", l);
            }
        }
        internal static List<object> Others() { lock (k) { Load(); return all.OrderBy(z => z.Added).Select(f => (object)Report1.Map("id", f.Id, "name", f.Name, "always", f.Always, "at", Report1.S(f.Report, "at"), "night", Report1.Get(f.Report, "night"))).ToList(); } }
        static List<object> Month(Far f) { var days = Enumerable.Range(0, 30).Select(i => DateTime.Today.AddDays(i - 29).ToString("yyyy-MM-dd", C)).ToList(); int first = days.FindIndex(z => f.Days.ContainsKey(z)); return days.Skip(first < 0 ? 23 : Math.Min(first, 23)).Select(z => { int lv; return (object)Report1.Map("d", z, "l", f.Days.TryGetValue(z, out lv) ? (double)lv : 3.0); }).ToList(); }
        static object One(Far f, Dictionary<string, object> r, DateTime seen, bool late, List<object> days) { string id1 = f == self ? "" : f.Id; var m = new Dictionary<string, object>(r); Past(m, f); m["always"] = f.Always || f == self; m["id"] = id1; m["seen"] = seen == DateTime.MinValue ? "" : Report1.At(seen); m["late"] = late; m["collects"] = id1 == ""; m["days"] = days; return m; }

        // ---------- what the owner does here: adeebometer machines, or the window's Settings
        public static string NewCode(out string address) { address = string.Join(", ", HomeNet.Own().Select(o => o[0].ToString()).Take(3)); lock (k) { Load(); if (all.Count >= MostMachines) return ""; code = FarLine.NewCode(); codeKey = FarLine.CodeKey(code); codeTill = Clocks.Up() + CodeMinutes * 60; return code; } }
        public static bool SetEvery(int hours) { if (!Mate.Hours.Contains(hours)) return false; lock (k) { Load(); every = hours; Save(); } return true; }
        public static bool SetAlways(string who, bool on1) { lock (k) { Load(); var f = all.FirstOrDefault(z => z.Id == who); if (f == null) return false; f.Always = on1; Save(); return true; } }
        public static bool Remove(string who) { lock (k) { Load(); var f = all.FirstOrDefault(z => z.Id == who); if (f == null) return false; all.Remove(f); Save(); Store.Delete(FileOf(f.Id)); Notes.Log("machines", 3, f.Name + " was let go: its reports are deleted.", "", ""); return true; } }
        static void Switch(bool to) { lock (k) { Load(); if (on == to) return; on = to; if (!to) { codeKey = null; code = ""; } Save(); } if (to) Start(); else Stop(); Notes.Log("machines", 3, to ? "This device collects for My Machines now." : "This device no longer collects for My Machines.", "", ""); }
        // one word from the owner over the local door. what: state, on, off, add, every, remove, join, leave, view, fresh
        internal static Dictionary<string, object> Do(Dictionary<string, object> q)
        {
            string what = Report1.S(q, "do"), bad = ""; Dictionary<string, object> view = null; string c = "", at = ""; if (what == "on") { if (Mate.Joined) bad = "This device sends to " + Mate.HubName + " already. Let it leave first: adeebometer machines leave"; else Switch(true); }
            else if (what == "off") Switch(false); else if (what == "add") { if (On) c = NewCode(out at); else if (Mate.Joined) { c = Mate.NewCode(out at); if (c == "") bad = Mate.Trouble; } else bad = "Switch My Machines on first."; if (c == "" && bad == "") bad = "There are too many machines already."; }
            else if (what == "every") { int h = (int)Report1.N(q, "hours"); if (!Mate.Hours.Contains(h)) bad = "That can be 24, 12, 6 or 1 hours."; else if (On) SetEvery(h); else if (Mate.Joined) { if (!Mate.SetEvery(h)) bad = Mate.Trouble; } else bad = "Switch My Machines on first."; }
            else if (what == "always") { string w = Report1.S(q, "id"); bool to = Report1.Get(q, "on") as bool? == true; if (On ? !SetAlways(w, to) : !Mate.Joined || !Mate.SetAlways(w, to)) bad = On || Mate.Trouble == "" ? "There is no such machine." : Mate.Trouble; }
            else if (what == "remove") { string w = Report1.S(q, "id"); if (On) { if (!Remove(w)) bad = "There is no such machine."; } else if (!Mate.Joined) bad = "Switch My Machines on first."; else if (!Mate.Remove(w)) bad = Mate.Trouble == "" ? "There is no such machine." : Mate.Trouble; }
            else if (what == "join") { bad = On ? "This device collects itself. Switch that off first: adeebometer machines off" : Mate.Join(Report1.S(q, "code"), Report1.S(q, "address"), Mine()); if (bad == "") Mate.Send(Mine); }
            else if (what == "leave") Mate.Leave(); else if (what != "view" && what != "fresh" && what != "state") bad = "There is no \"" + Report1.Word(what, 20) + "\"."; DateTime when = DateTime.UtcNow;
            if (bad == "" && (what == "view" || what == "fresh")) { if (On) view = View(); else if (Mate.Joined) { if (what == "fresh") Mate.Fresh(Mine); else Mate.View(); view = Mate.Last(out when); } }
            bool h2 = On; string net = string.Join(", ", HomeNet.Own().Select(o => o[0].ToString()).Take(3)); int n; lock (k) n = all.Count; return Report1.Map("on", h2, "joined", Mate.Joined, "to", Mate.HubName, "every", (double)(h2 ? EveryNow : Mate.Every), "count", (double)n, "problem", bad, "trouble", h2 ? open == "yes" || open == "" ? "" : "The port can't be opened: " + open : Mate.Joined ? Mate.Trouble : "", "code", c, "address", c == "" ? net : at, "view", view, "at", view == null || when == DateTime.MinValue ? "" : Report1.At(when), "me", h2 ? "" : Mate.Id, "sent", Mate.Sent == DateTime.MinValue ? "" : Report1.At(Mate.Sent));
        }
        // for the window's side bar: is it on, and does one of the others need a look? Asked every second, so only what's in memory
        internal static Dictionary<string, object> Short()
        {
            DateTime at; double lv = 3; bool h = On, j = !h && Mate.Joined; if (h) lock (k) { foreach (var f in all) { double v = f.Report == null || (DateTime.UtcNow - f.Seen).TotalHours > every * 1.25 + 0.5 ? f.Always ? 2 : 3 : Report1.N(f.Report, "lv"); if (v < 3 && (lv == 3 || v > lv)) lv = v; } } else if (j) foreach (var m in Report1.L(Mate.Last(out at), "machines")) { double v = Report1.Get(m, "late") as bool? == true ? Together.Silent(m) ? 2 : 3 : Report1.N(m, "lv"); if (v < 3 && (lv == 3 || v > lv)) lv = v; }
            return Report1.Map("on", h || j, "level", lv);
        }
        static int EveryNow { get { lock (k) return every; } }
        static double kept = double.NaN, saved = double.NaN;
        public static void Tick() { bool on1 = On; if (!on1 && Mate.Joined) Mate.Tick(Mine); if (on1 && !(Clocks.Up() - kept < 6 * 3600)) { kept = Clocks.Up(); var me = Report1.Clean(Mine()); lock (k) Take(self, me); } }   /* its own days too, also when nobody opens the page */
    }
}
