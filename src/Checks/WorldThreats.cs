// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Security › World (1.1.9, Adeeb 21 Dec: "a view of cyber incidents same as you collect outages in world map ... I don't need
// a continuous view ... a snapshot same as outages"). One request to adeebometer.com's Live service (/threats) when you press
// Refresh, and only with Settings › Privacy & online lookups › World threat snapshot on. The service reads Cloudflare Radar's
// public attack figures for the last 7 days and the 7 before (the share of web attacks aimed at each country, and the share
// that comes from each) at most every 3 hours and gives everyone the same copy - nothing about this PC goes with the request;
// "your country" is matched here. The answer is kept (threats-last.json) and the page opens on it.
// "Comes from" is where the attacking machine sits - often a hijacked PC or a rented server - never who is behind it.
// The flaws attacked this week come from CISA's list this PC already keeps (Security lists), matched with the installed apps.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    static class WorldThreats
    {
        public const string Url = "https://adeebometer-live.orkoadeeb.workers.dev/threats";
        public sealed class Share { public string Cc = "", Name = ""; public double Pct, Prev = double.NaN; public int Rank; }
        public sealed class Snap { public DateTime At, Fetched; public bool NotSetUp; public string Why = ""; public List<Share> Target = new List<Share>(), Origin = new List<Share>(); }
        public sealed class Flaw { public string Cve = "", Name = "", Product = "", App = ""; public DateTime Added; public int State; public bool NoDate; }   /* State: 2 on this PC and not updated since, 0 updated since, 3 not on this PC */
        static string LastFile { get { return Path.Combine(Program.DataDir, "threats-last.json"); } }
        public static bool Allowed { get { return Cfg.ThreatMap && !Policy.NoOnline; } }

        static object P(object o, string key) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(key, out v) ? v : null; }
        static string S(object o, string key) { var v = P(o, key); return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }
        static double D(object o, string key) { double v; return double.TryParse(S(o, key), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        static List<Share> Shares(object block)
        {
            var l = new List<Share>(); var a = block as List<object>; if (a == null) return l;
            foreach (var o in a.Take(250))
            {
                string cc = S(o, "cc").ToUpperInvariant(); if (cc.Length != 2) continue; double pct = D(o, "pct"); if (double.IsNaN(pct) || pct < 0 || pct > 100) continue;
                l.Add(new Share { Cc = cc, Name = Draw.Trunc(S(o, "name"), 60), Pct = pct, Prev = D(o, "prev") });
            }
            l = l.OrderByDescending(x => x.Pct).ToList(); for (int i = 0; i < l.Count; i++) l[i].Rank = i + 1;
            return l;
        }
        // null: not the service's answer
        public static Snap Parse(string json)
        {
            var d = Json.Parse(json ?? "") as Dictionary<string, object>; if (d == null) return null;
            var s = new Snap(); double at = D(d, "at"); if (at > 0 && at < 4e12) s.At = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(at).ToLocalTime();
            var radar = P(d, "radar"); if (radar == null) return null;
            if (S(radar, "error") == "not set up") { s.NotSetUp = true; return s; }
            if (S(radar, "error") != "") { s.Why = Draw.Trunc(S(radar, "error"), 80); return s; }
            s.Target = Shares(P(radar, "target")); s.Origin = Shares(P(radar, "origin"));
            return s;
        }

        static readonly object k = new object(); static Snap last; static bool lastRead;
        public static volatile int Ver;
        public static Snap Last()
        {
            lock (k)
            {
                if (lastRead) return last; lastRead = true;
                try { if (File.Exists(LastFile) && new FileInfo(LastFile).Length < 2000000) { last = Parse(File.ReadAllText(LastFile)); if (last != null) last.Fetched = File.GetLastWriteTime(LastFile); } }
                catch (IOException e) { Program.Log("threats: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("threats: " + e.Message); }
                return last;
            }
        }
        // one request to the Live service; "" when it worked, otherwise why not (the kept answer stays)
        public static string Refresh()
        {
            if (Policy.NoOnline) return L.T("Your IT team turned online lookups off.");
            if (!Cfg.ThreatMap) return L.T("Turn on World threat snapshot in Settings › Privacy & online lookups first.");
            string j;
            try { j = HttpSmall.Get(Url, 600); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return L.T("Couldn't reach the threat snapshot:") + " " + Draw.Trunc(e.Message, 80); }
            var s = Parse(j); if (s == null) return L.T("The threat snapshot didn't look right - kept the last one.");
            s.Fetched = DateTime.Now;
            lock (k) { last = s; lastRead = true; } Ver++;
            try { SafeFile.WriteText(LastFile, j); } catch (IOException e) { Program.Log("threats: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("threats: " + e.Message); }
            return "";
        }
        public static void Forget() { lock (k) { last = null; lastRead = true; } try { if (File.Exists(LastFile)) File.Delete(LastFile); } catch (IOException) { } catch (UnauthorizedAccessException) { } Ver++; }
        public static Share Of(List<Share> l, string cc) { return string.IsNullOrEmpty(cc) ? null : l.FirstOrDefault(x => x.Cc.Equals(cc, StringComparison.OrdinalIgnoreCase)); }

        // the flaws added to CISA's list in the last `days`, each matched with the installed apps (Names, as the checkup does)
        public static List<Flaw> Flaws(List<PcSecure.Kev> kev, List<PcSecure.App> apps, DateTime today, int days)
        {
            var l = new List<Flaw>();
            foreach (var x in kev.Where(z => (today.Date - z.Added.Date).TotalDays <= days).OrderByDescending(z => z.Added).Take(40))
            {
                var hit = apps.Where(a => PcSecure.Names(a, x)).OrderBy(a => a.Installed).FirstOrDefault();
                var f = new Flaw { Cve = x.Cve, Name = x.Name, Product = (x.Vendor + " " + x.Product).Trim(), Added = x.Added, State = 3 };
                if (hit != null) { f.App = hit.Name; f.NoDate = hit.Installed == DateTime.MinValue; f.State = !f.NoDate && hit.Installed >= x.Added ? 0 : 2; }   /* NoDate: Windows doesn't say when it was installed, so "update it" can only be "check the version" */
                l.Add(f);
            }
            return l.OrderBy(f => f.State == 2 ? 0 : f.State == 0 ? 1 : 2).ThenByDescending(f => f.Added).ToList();
        }
    }
}
