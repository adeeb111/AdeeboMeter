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
        sealed class Far { public string Id = "", Name = "", System = ""; public byte[] Key; public DateTime Added; public Dictionary<string, object> Report; public DateTime Seen = DateTime.MinValue; public SortedDictionary<string, int> Days = new SortedDictionary<string, int>(StringComparer.Ordinal); }
        static readonly object k = new object(); static List<Far> all = new List<Far>(); static bool read, on; static string id = ""; static int every = 24; static byte[] codeKey; static string code = ""; static double codeTill = double.NaN; static volatile bool stop; static Thread waiter; static int talks; static volatile string open = "";
        internal static Func<Dictionary<string, object>> Mine = () => new Dictionary<string, object>();
        public static bool On { get { lock (k) { Load(); return on; } } }
        static string FileOf(string machine) { return "machine-" + machine + ".txt"; }
        static void Load()
        {
            if (read) return; read = true; foreach (var r in Store.Read(List1))
            {
                int n; if (r[0] == "on") on = r[1] == "1"; else if (r[0] == "id") id = r[1]; else if (r[0] == "every" && int.TryParse(r[1], NumberStyles.None, C, out n) && Mate.Hours.Contains(n)) every = n;
                else if (r[0] == "machine" && r.Length >= 6) { var f = new Far { Id = r[1], Name = r[2], System = r[3], Added = Report1.Time(r[4]), Key = FarLine.UnHex(r[5]) }; if (f.Key == null || f.Key.Length != FarLine.KeyLen || f.Id.Length != 16 || FarLine.UnHex(f.Id) == null) continue; all.Add(f); LoadReport(f); }
            }
            if (id == "") id = FarLine.Hex(FarLine.Random(8));
        }
        static void Save() { Store.Write(List1, new[] { new[] { "on", on ? "1" : "0" }, new[] { "id", id }, new[] { "every", every.ToString(C) } }.Concat(all.Select(f => new[] { "machine", f.Id, f.Name, f.System, Report1.At(f.Added), FarLine.Hex(f.Key) }))); }
        static void LoadReport(Far f)
        {
            var l = Store.Read(FileOf(f.Id)); foreach (var r in l) { int lv; if (r[0] == "seen") f.Seen = Report1.Time(r[1]); else if (r[0] == "day" && r.Length > 2 && int.TryParse(r[2], NumberStyles.None, C, out lv)) f.Days[r[1]] = lv; } try { f.Report = Json.ParseWhole(Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(l.Where(r => r[0] == "v").Select(r => r[1]))))) as Dictionary<string, object>; } catch (FormatException) { }
        }
        static void SaveReport(Far f) { string s = Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Write(f.Report))); Store.Write(FileOf(f.Id), new[] { new[] { "seen", Report1.At(f.Seen) } }.Concat(f.Days.Select(d => new[] { "day", d.Key, d.Value.ToString(C) })).Concat(Enumerable.Range(0, (s.Length + 3999) / 4000).Select(i => new[] { "v", s.Substring(i * 4000, Math.Min(4000, s.Length - i * 4000)) }))); }
        internal static void ResetForTest() { Stop(); lock (k) { all = new List<Far>(); read = on = false; id = code = ""; every = 24; codeKey = null; codeTill = double.NaN; } }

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
                case "remove": return Remove(Report1.S(q, "id")) ? Report1.Map("ok", true) : No("There is no such machine.");
                default: return No("That can't be asked here.");
            }
        }
        // its clock may be wrong: when it came is told by this one. A day keeps the worst that was ever said of it
        static void Take(Far f, Dictionary<string, object> r)
        {
            lock (k)
            {
                if (!all.Contains(f)) return; f.Report = r; f.Seen = DateTime.UtcNow; bool other = false; string n = Report1.S(r, "name"), sy = Report1.S(r, "system"); if (n != "" && n != f.Name) { f.Name = n; other = true; } if (sy != "" && sy != f.System) { f.System = sy; other = true; } if (other) Save();
                string today = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", C); foreach (var d in Report1.L(r, "days")) { int lv = (int)Report1.N(d, "l"), was; string day = Report1.S(d, "d"); if (lv < 0 || lv > 2 || string.CompareOrdinal(day, today) > 0) continue; f.Days[day] = f.Days.TryGetValue(day, out was) ? Math.Max(was, lv) : lv; }
                string old = DateTime.Today.AddDays(-KeepDays).ToString("yyyy-MM-dd", C); foreach (var d in f.Days.Keys.Where(z => string.CompareOrdinal(z, old) < 0).ToList()) f.Days.Remove(d); SaveReport(f);
            }
        }
        // everything the page shows. late: it should have sent by now, so it's off, asleep or away
        public static Dictionary<string, object> View()
        {
            var me = Report1.Clean(Mine()); lock (k)
            {
                Load(); var l = new List<object> { One("", me, DateTime.UtcNow, false, Report1.L(me, "days")) }; foreach (var f in all.OrderBy(z => z.Added)) { var days = Enumerable.Range(0, 30).Select(i => DateTime.Today.AddDays(i - 29).ToString("yyyy-MM-dd", C)).ToList(); int first = days.FindIndex(z => f.Days.ContainsKey(z)); l.Add(One(f.Id, f.Report ?? Report1.Map("name", f.Name, "system", f.System), f.Seen, f.Seen == DateTime.MinValue || (DateTime.UtcNow - f.Seen).TotalHours > every * 1.25 + 0.5, days.Skip(first < 0 ? 23 : Math.Min(first, 23)).Select(z => { int lv; return (object)Report1.Map("d", z, "l", f.Days.TryGetValue(z, out lv) ? (double)lv : 3.0); }).ToList())); }
                return Report1.Map("collector", Report1.Word(Environment.MachineName, 40), "every", (double)every, "now", Report1.At(DateTime.UtcNow), "machines", l);
            }
        }
        static object One(string id1, Dictionary<string, object> r, DateTime seen, bool late, List<object> days) { var m = new Dictionary<string, object>(r); m["id"] = id1; m["seen"] = seen == DateTime.MinValue ? "" : Report1.At(seen); m["late"] = late; m["collects"] = id1 == ""; m["days"] = days; return m; }

        // ---------- what the owner does here: adeebometer machines, or the window's Settings
        public static string NewCode(out string address) { address = string.Join(", ", HomeNet.Own().Select(o => o[0].ToString()).Take(3)); lock (k) { Load(); if (all.Count >= MostMachines) return ""; code = FarLine.NewCode(); codeKey = FarLine.CodeKey(code); codeTill = Clocks.Up() + CodeMinutes * 60; return code; } }
        public static bool SetEvery(int hours) { if (!Mate.Hours.Contains(hours)) return false; lock (k) { Load(); every = hours; Save(); } return true; }
        public static bool Remove(string who) { lock (k) { Load(); var f = all.FirstOrDefault(z => z.Id == who); if (f == null) return false; all.Remove(f); Save(); Store.Delete(FileOf(f.Id)); Notes.Log("machines", 3, f.Name + " was let go: its reports are deleted.", "", ""); return true; } }
        static void Switch(bool to) { lock (k) { Load(); if (on == to) return; on = to; if (!to) { codeKey = null; code = ""; } Save(); } if (to) Start(); else Stop(); Notes.Log("machines", 3, to ? "This device collects for My Machines now." : "This device no longer collects for My Machines.", "", ""); }
        // one word from the owner over the local door. what: state, on, off, add, every, remove, join, leave, view, fresh
        internal static Dictionary<string, object> Do(Dictionary<string, object> q)
        {
            string what = Report1.S(q, "do"), bad = ""; Dictionary<string, object> view = null; string c = "", at = ""; if (what == "on") { if (Mate.Joined) bad = "This device sends to " + Mate.HubName + " already. Let it leave first: adeebometer machines leave"; else Switch(true); }
            else if (what == "off") Switch(false); else if (what == "add") { if (On) c = NewCode(out at); else if (Mate.Joined) { c = Mate.NewCode(out at); if (c == "") bad = Mate.Trouble; } else bad = "Switch My Machines on first."; if (c == "" && bad == "") bad = "There are too many machines already."; }
            else if (what == "every") { int h = (int)Report1.N(q, "hours"); if (!Mate.Hours.Contains(h)) bad = "That can be 24, 12, 6 or 1 hours."; else if (On) SetEvery(h); else if (Mate.Joined) { if (!Mate.SetEvery(h)) bad = Mate.Trouble; } else bad = "Switch My Machines on first."; }
            else if (what == "remove") { string w = Report1.S(q, "id"); if (On) { if (!Remove(w)) bad = "There is no such machine."; } else if (!Mate.Joined) bad = "Switch My Machines on first."; else if (!Mate.Remove(w)) bad = Mate.Trouble == "" ? "There is no such machine." : Mate.Trouble; }
            else if (what == "join") { bad = On ? "This device collects itself. Switch that off first: adeebometer machines off" : Mate.Join(Report1.S(q, "code"), Report1.S(q, "address"), Mine()); if (bad == "") Mate.Send(Mine); }
            else if (what == "leave") Mate.Leave(); else if (what != "view" && what != "fresh" && what != "state") bad = "There is no \"" + Report1.Word(what, 20) + "\"."; DateTime when = DateTime.UtcNow;
            if (bad == "" && (what == "view" || what == "fresh")) { if (On) view = View(); else if (Mate.Joined) { if (what == "fresh") Mate.Fresh(Mine); else Mate.View(); view = Mate.Last(out when); } }
            bool h2 = On; string net = string.Join(", ", HomeNet.Own().Select(o => o[0].ToString()).Take(3)); int n; lock (k) n = all.Count; return Report1.Map("on", h2, "joined", Mate.Joined, "to", Mate.HubName, "every", (double)(h2 ? EveryNow : Mate.Every), "count", (double)n, "problem", bad, "trouble", h2 ? open == "yes" || open == "" ? "" : "The port can't be opened: " + open : Mate.Joined ? Mate.Trouble : "", "code", c, "address", c == "" ? net : at, "view", view, "at", view == null || when == DateTime.MinValue ? "" : Report1.At(when), "me", h2 ? "" : Mate.Id, "sent", Mate.Sent == DateTime.MinValue ? "" : Report1.At(Mate.Sent));
        }
        // for the window's side bar: is it on, and does one of the others need a look? Asked every second, so only what's in memory
        internal static Dictionary<string, object> Short()
        {
            DateTime at; double lv = 3; bool h = On, j = !h && Mate.Joined; if (h) lock (k) { foreach (var f in all) { double v = f.Report == null || (DateTime.UtcNow - f.Seen).TotalHours > every * 1.25 + 0.5 ? 3 : Report1.N(f.Report, "lv"); if (v < 3 && (lv == 3 || v > lv)) lv = v; } } else if (j) foreach (var m in Report1.L(Mate.Last(out at), "machines")) { double v = Report1.Get(m, "late") as bool? == true ? 3 : Report1.N(m, "lv"); if (v < 3 && (lv == 3 || v > lv)) lv = v; }
            return Report1.Map("on", h || j, "level", lv);
        }
        static int EveryNow { get { lock (k) return every; } }
        public static void Tick() { if (!On && Mate.Joined) Mate.Tick(Mine); }
    }
}
