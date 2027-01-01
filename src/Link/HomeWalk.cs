// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Walk my home (1.1.9, Lab): stand in a room, tap its name, wait 10 seconds. Each room gets the Wi-Fi's signal, band and access
// point, and the delay and loss to your own router - then one plain verdict a room, and one for the home. Rooms, not a heat
// map (it replaces the walk test that was on Your Wi-Fi, which said a room was bad but not why): a laptop doesn't know where it is indoors, and a smooth map would be partly made up.
// Only your router is pinged (20 small ones a room). Two walks are kept, so moving the router shows before and after.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;

namespace AdeeboMeter
{
    static class HomeWalk
    {
        public const int Seconds = 10;
        public sealed class Room { public string Name = "", Band = "", Ap = "", Net = ""; public int Signal = -1, Rssi, BestRssi; public double Ms = double.NaN, Jitter = double.NaN, Loss = double.NaN; public bool Hidden; public DateTime At = DateTime.Now; }
        /* Signal: Windows' 0-100, -1 unknown · Rssi: dBm, 0 unknown · BestRssi: the strongest access point with the same network name here · Hidden: location is off */
        public sealed class Walk { public DateTime At = DateTime.Now; public List<Room> Rooms = new List<Room>(); }
        public const int MaxRooms = 24;

        // one room, on a worker thread. null: not on Wi-Fi
        public static Room Measure(string name, Monitor m, Func<bool> stop, Action<int> left)
        {
            IPAddress gw; string gate; lock (m.L) gate = m.Gateway; bool hasGw = IPAddress.TryParse(gate ?? "", out gw);
            var sig = new List<int>(); var dbm = new List<int>(); var gap = new List<int>(); var ms = new List<double>(); int sent = 0, lost = 0; var r = new Room { Name = name }; bool wifi = false;
            WlanApi.Now first; int rc0 = WlanApi.Current(out first); if (rc0 == -2 || rc0 == 0 && (first == null || first.State != "connected")) return null;
            /* Windows' list of access points can be a minute old - the last room's. So: the signal is the live one of the connection, a
               fresh scan is asked for in every room, and the list is only used once that scan is in, against itself (how much stronger is
               another access point of the same network) */
            WlanApi.ScanSoon();
            using (var ping = new Ping())
                for (int i = 0; i < Seconds && !stop(); i++)
                {
                    left(Seconds - i); var t0 = Clock.Mono;
                    WlanApi.Now now; int rc = WlanApi.Current(out now);
                    if (rc == 5) { r.Hidden = true; wifi = true; }
                    else if (rc == 0 && now != null && now.State == "connected")
                    {
                        wifi = true; if (now.Signal >= 0) { sig.Add(now.Signal); dbm.Add(Dbm(now.Signal)); } r.Ap = now.Bssid; r.Net = now.Ssid;
                        string err; var air = WlanApi.List(true, out err); var me = air.FirstOrDefault(b => string.Equals(b.Bssid, now.Bssid, StringComparison.OrdinalIgnoreCase));
                        if (me != null) r.Band = me.Band; if (me != null && now.Ssid != "" && i >= 6) gap.Add(air.Where(b => b.Ssid == now.Ssid || b == me).Max(b => b.Rssi) - me.Rssi);   /* 20 Dec: a hidden network's beacons have no name - this AP alone is always in the list */
                    }
                    for (int k = 0; k < 2 && hasGw; k++)
                    {
                        sent++;
                        try { var a = ping.Send(gw, 450, new byte[32]); if (a != null && a.Status == IPStatus.Success) ms.Add(a.RoundtripTime); else lost++; }
                        catch (Exception e) { if (!(e is PingException || e is InvalidOperationException)) throw; lost++; }
                    }
                    int rest = 1000 - (int)(Clock.Mono - t0).TotalMilliseconds; if (rest > 0) Thread.Sleep(rest);
                }
            if (!wifi) return null;
            if (sig.Count > 0) r.Signal = (int)Math.Round(sig.Average()); if (dbm.Count > 0) r.Rssi = Mid(dbm); if (dbm.Count > 0 && gap.Count > 0) r.BestRssi = r.Rssi + Math.Max(0, Mid(gap));
            if (ms.Count > 0) { r.Ms = ms.Average(); r.Jitter = ms.Count > 1 ? ms.Skip(1).Select((v, i) => Math.Abs(v - ms[i])).Average() : 0; }
            /* a router that never answers a ping isn't losing packets - it's ignoring them */
            if (sent > 0 && ms.Count > 0) r.Loss = 100.0 * lost / sent; r.At = DateTime.Now; return r;
        }
        internal static int Dbm(int quality) { return quality <= 0 ? -100 : quality >= 100 ? -50 : quality / 2 - 100; }   /* Windows' own scale: 0% is -100 dBm, 100% is -50 dBm or better */
        static int Mid(List<int> l) { return (int)Math.Round(Ring.Middle(l.Select(v => (double)v).ToArray())); }   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */

        // ---------- judged: 0 good, 1 so-so, 2 bad, 3 can't tell. The kind says which advice fits
        public static bool Weak(Room r) { return r.Rssi != 0 ? r.Rssi <= -70 : r.Signal >= 0 && r.Signal < 60; }   /* Windows' percent: 60% is about -70 dBm */
        static bool VeryWeak(Room r) { return r.Rssi != 0 ? r.Rssi <= -78 : r.Signal >= 0 && r.Signal < 44; }
        /* 20 pings a room: one or two lost is luck on any Wi-Fi, three (15%) is not */
        static bool Rough(Room r) { return !double.IsNaN(r.Ms) && (r.Ms > 30 || r.Jitter > 15 || r.Loss >= 15); }
        public static string Kind(Room r)
        {
            bool known = r.Rssi != 0 || r.Signal >= 0;
            if (known && Weak(r) && r.Rssi != 0 && r.BestRssi != 0 && r.BestRssi - r.Rssi >= 12) return "stuck";
            if (known && Weak(r)) return "weak"; if (Rough(r)) return known ? "air" : "rough"; if (!known && double.IsNaN(r.Ms)) return "unknown"; return "good";
        }
        public static int Level(Room r) { string k = Kind(r); return k == "good" ? 0 : k == "unknown" ? 3 : k == "weak" && VeryWeak(r) || r.Loss >= 20 ? 2 : 1; }
        // a room in a few words (page texts, translated)
        public static string Says(Room r)
        {
            switch (Kind(r))
            {
                case "stuck": return L.T("Holding on to a far access point");
                case "weak": return L.T("Weak signal");
                case "air": return L.T("Strong signal, but the air is busy");
                case "rough": return L.T("Slow to reach the router");
                case "unknown": return L.T("Couldn't tell");
                default: return L.T("Good");
            }
        }
        // the home in one sentence, and what to do
        public static string[] Verdict(Walk w)
        {
            if (w == null || w.Rooms.Count == 0) return new[] { "3", "", "" };
            var k = w.Rooms.Select(r => new { r, kind = Kind(r), lv = Level(r) }).ToList(); int bad = k.Count(x => x.lv == 1 || x.lv == 2);
            if (k.All(x => x.lv == 3)) return new[] { "3", L.T("Couldn't tell from this walk"), L.T("Windows hid the signal and the router didn't answer.") };
            if (bad == 0 && k.Any(x => x.lv == 3)) return new[] { "0", string.Format(L.T("Your Wi-Fi is good where it could be measured. Not measured: {0}"), string.Join(", ", k.Where(x => x.lv == 3).Select(x => x.r.Name).Take(3))), L.T("Walk those rooms again.") };
            if (bad == 0) return w.Rooms.Count < 3 ? new[] { "0", L.T("Good so far - walk a few more rooms"), "" } : new[] { "0", L.T("Your Wi-Fi is good in every room you walked"), L.T("If the internet still feels slow, look at your provider, not the Wi-Fi.") };
            string top = k.Where(x => x.lv == 1 || x.lv == 2).GroupBy(x => x.kind).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(x => x.lv)).First().Key; string names = string.Join(", ", k.Where(x => x.kind == top && x.lv != 0).OrderByDescending(x => x.lv).Select(x => x.r.Name).Take(3)); int lv = k.Max(x => x.lv == 3 ? 0 : x.lv);
            string head = string.Format(top == "weak" ? L.T("The signal doesn't reach well: {0}") : top == "stuck" ? L.T("This PC won't let go of a far access point: {0}") : top == "air" ? L.T("The signal is strong but the air is busy: {0}") : L.T("The router is slow to answer: {0}"), names);
            string todo = top == "weak" ? L.T("Move the router to the middle of the home, or put a mesh point halfway to these rooms.") : top == "stuck" ? L.T("Turn Wi-Fi off and on there. If it keeps happening, update the Wi-Fi driver.") : top == "air" ? L.T("It isn't distance. Use 5 GHz, change the router's channel, and keep it away from microwaves and Bluetooth gear.") : L.T("Turn on location for desktop apps to see whether it's the signal.");
            return new[] { lv.ToString(CultureInfo.InvariantCulture), head, todo };
        }
        public static bool OtherNet(Room a, Room b) { return a.Net != "" && b.Net != "" && a.Net != b.Net; }
        // this room in the walk before: how many dBm better (+) or worse (-); null when it can't be compared
        public static int? Change(Walk before, Room r) { var o = before == null ? null : before.Rooms.FirstOrDefault(x => string.Equals(x.Name, r.Name, StringComparison.CurrentCultureIgnoreCase)); return o == null || o.Rssi == 0 || r.Rssi == 0 || OtherNet(o, r) ? (int?)null : r.Rssi - o.Rssi; }

        // ---------- kept in walk.txt: two walks, a line a room. Lines from before 1.1.9 (the old walk test on Your Wi-Fi: room, delay,
        // jitter, loss, link speed, signal, when, network) are read as one walk, so no room anyone measured is lost
        const string Mark = "#walk", RoomMark = "#room";
        internal static List<string[]> Write(List<Walk> walks)
        {
            var c = CultureInfo.InvariantCulture; var l = new List<string[]>(); Func<double, string> d = v => double.IsNaN(v) ? "" : v.ToString("0.##", c);
            foreach (var w in walks.Where(w => w.Rooms.Count > 0).Reverse().Take(2).Reverse())
            {
                l.Add(new[] { Mark, w.At.Ticks.ToString(c) });
                foreach (var r in w.Rooms) l.Add(new[] { RoomMark, r.Name, r.Signal.ToString(c), r.Rssi.ToString(c), r.BestRssi.ToString(c), r.Band, r.Ap, d(r.Ms), d(r.Jitter), d(r.Loss), r.Hidden ? "1" : "0", r.At.Ticks.ToString(c), r.Net });
            }
            return l;
        }
        internal static List<Walk> Read(List<string[]> rows)
        {
            var c = CultureInfo.InvariantCulture; var l = new List<Walk>(); Func<string, int> n = s => { int v; return int.TryParse(s, NumberStyles.Integer, c, out v) ? v : 0; };
            Func<string, double> d = s => { double v; return double.TryParse(s, NumberStyles.Float, c, out v) ? v : double.NaN; }; Func<string, DateTime> t = s => { long v; return long.TryParse(s, NumberStyles.None, c, out v) && v < DateTime.MaxValue.Ticks ? new DateTime(v) : DateTime.MinValue; };
            foreach (var f in rows)
            {
                if (f.Length >= 2 && f[0] == Mark) { l.Add(new Walk { At = t(f[1]) }); continue; }
                Room r = null;
                if (f.Length >= 12 && f[0] == RoomMark) r = new Room { Name = Program.Plain(f[1]), Signal = n(f[2]), Rssi = n(f[3]), BestRssi = n(f[4]), Band = f[5], Ap = f[6], Ms = d(f[7]), Jitter = d(f[8]), Loss = d(f[9]), Hidden = f[10] == "1", At = t(f[11]), Net = f.Length > 12 ? f[12] : "" };
                else if (f.Length >= 6 && f[0] != RoomMark) { int sg; r = new Room { Name = Program.Plain(f[0]), Ms = d(f[1]), Jitter = d(f[2]), Loss = d(f[3]), Signal = int.TryParse(f[5], NumberStyles.Integer, c, out sg) ? sg : -1, At = f.Length > 6 ? t(f[6]) : DateTime.MinValue, Net = f.Length > 7 ? f[7] : "" }; }
                if (r == null || r.Name == "") continue; if (l.Count == 0) l.Add(new Walk { At = r.At }); if (l[l.Count - 1].Rooms.Count < MaxRooms) l[l.Count - 1].Rooms.Add(r);
            }
            return l;
        }
        public static List<Walk> Load() { return Read(Store.Read("walk.txt")); }
        public static void Save(List<Walk> walks) { Store.Write("walk.txt", Write(walks)); }
    }
}
