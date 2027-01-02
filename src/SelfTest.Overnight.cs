// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027: the findings that were only partly fixed, each with the real fault that looks like it; and what a Pi at home saw while you were away
    static partial class SelfTest
    {
        static partial void OvernightTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            const double X = double.NaN; Action<List<string>> end = bad => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(10))); };
            T("partly fixed: packets sent again are judged against how many were sent", () =>
            {
                var bad = new List<string>(); Action<int, int, string> lv = (got, want, what) => { if (got != want) bad.Add(what + ": " + got + ", not " + want); };
                lv(Monitor.HealthLv(8, 2, 8, 10000, 0.01), 0, "8 of 10,000"); lv(Monitor.HealthLv(8, 2, 8, 40, 0.01), 2, "8 of 40"); lv(Monitor.HealthLv(8, 2, 8, 500, 0.01), 1, "8 of 500"); lv(Monitor.HealthLv(1, 2, 8, 2, 0.01), 0, "one is one");
                lv(Monitor.HealthLv(20, 5, 20, X, 0), 2, "traffic not counted"); lv(Monitor.HealthLv(20, 5, 20, 0, 0.1), 2, "no traffic counted"); lv(Monitor.HealthLv(X, 2, 8, 100, 0.01), 3, "not measured"); end(bad);
            });
            T("partly fixed: home's hours are never held against the office's", () =>
            {
                var bad = new List<string>(); var today = new DateTime(2027, 1, 1); var all = new List<Hourly.H>(); double worst;
                Action<int, int, double, string> day = (from, to, ms, on) => { for (int d = from; d <= to; d++) for (int h = 8; h < 20; h++) all.Add(new Hourly.H { T = today.AddDays(-d).AddHours(h), Net = ms, On = on }); };
                day(8, 35, 10, "office"); day(1, 7, 60, "home"); if (Ledger.SlowDays(all, today, out worst) > 0) bad.Add("a week at home on a slower line counts as slow");
                all.Clear(); day(8, 35, 10, "home"); day(1, 7, 60, "home"); int n = Ledger.SlowDays(all, today, out worst); if (n != 7 || Math.Abs(worst - 6) > 0.01) bad.Add("a really slow week: " + n + " days, " + worst);
                all.Clear(); day(8, 35, 10, ""); day(1, 7, 60, "home"); if (Ledger.SlowDays(all, today, out worst) != 7) bad.Add("lines from before the mark don't count any more"); if (Hourly.Mark("Home") == Hourly.Mark("Office") || Hourly.Mark("Home") != Hourly.Mark("Home") || Hourly.Mark("My Wi-Fi").Contains("Wi")) bad.Add("the mark"); end(bad);
            });
            T("partly fixed: an upload against the line, a modem of your own, its errors by the hour", () =>
            {
                var bad = new List<string>(); if (Tools.UploadRisk(4, 900) || Tools.UploadRisk(2, 5)) bad.Add("a small upload on a fast line"); if (!Tools.UploadRisk(4, 5) || !Tools.UploadRisk(4, X) || !Tools.UploadRisk(8, 10) || !Tools.UploadRisk(700, 900)) bad.Add("a full line");
                if (!IspReport.ModemLike("10.0.0.1", 1.5, 1) || !IspReport.ModemLike("192.168.100.1", 1, X)) bad.Add("a modem at home"); if (IspReport.ModemLike("10.0.0.1", 9, 1) || IspReport.ModemLike("10.44.7.23", 1.5, 1) || IspReport.ModemLike("100.64.0.1", 1, 1) || IspReport.ModemLike("80.1.2.1", 1, 1)) bad.Add("the provider's router taken for a modem");
                var t = new DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc); if (IspReport.ErrRate(50000, t, 50010, t.AddHours(1)) != 10 || IspReport.ErrRate(0, t, 9000, t.AddHours(2)) != 4500) bad.Add("errors an hour"); if (!double.IsNaN(IspReport.ErrRate(50000, t, 10, t.AddHours(1))) || !double.IsNaN(IspReport.ErrRate(X, t, 10, t.AddHours(1))) || !double.IsNaN(IspReport.ErrRate(1, t, 9, t.AddMinutes(2)))) bad.Add("a restart, a first reading or two minutes say nothing"); end(bad);
            });
            T("partly fixed: a shared provider address is seen on the path, and a silent machine isn't off", () =>
            {
                var bad = new List<string>(); if (Protocols.SharedHop(new[] { "192.168.1.1", "", "100.72.0.1", "1.1.1.1" }) != "100.72.0.1") bad.Add("a shared address"); if (Protocols.SharedHop(new[] { "192.168.1.1", "", "81.2.3.4" }) != "" || Protocols.SharedHop(new[] { "100.72.0.1", "81.2.3.4" }) != "") bad.Add("none on the path");
                if (Toolkit.Alive(IPAddress.Parse("127.0.0.1")) == "") bad.Add("this PC refuses or takes a connection, so it is on"); end(bad);
            });
            T("partly fixed: a check that couldn't read anything isn't fine in a flow, and the ready flows decide", () =>
            {
                var bad = new List<string>(); if (!FullView.CouldntCheck(new List<string[]> { new[] { "3", "a", "b", "", "u" } })) bad.Add("couldn't check"); if (FullView.CouldntCheck(new List<string[]> { new[] { "3", "a", "b", "", "i" } }) || FullView.CouldntCheck(new List<string[]> { new[] { "3", "a", "b", "", "u" }, new[] { "0", "a", "b", "", "m" } }) || FullView.CouldntCheck(null)) bad.Add("information or a judged row");
                foreach (var id in new[] { "morning-health", "why-did-it-drop" }) { var f = Flows.Ready.First(r => r[0] == id); string s = string.Join("\n", f); int i = s.IndexOf("ping $GATEWAY", StringComparison.Ordinal); if (i < 0 || s.IndexOf("if [ $LEVEL -ge 2 ]", i, StringComparison.Ordinal) < 0 || s.IndexOf("elif [ $LEVEL -eq 0 ]", i, StringComparison.Ordinal) < 0 || s.IndexOf("just above", StringComparison.Ordinal) >= 0) bad.Add(id); } end(bad);
            });

            // ---------- while you were away
            var z0 = new DateTime(2026, 12, 31, 22, 0, 0, DateTimeKind.Utc); Func<double, DateTime> at = h => z0.AddHours(h);
            Func<string, string, bool, double, List<object>, object> mac = (id, name, always, h, night) => Report1.Map("id", id, "name", name, "always", always, "at", Report1.At(at(h)), "night", night); var none = DateTime.MinValue;
            T("while you were away: an outage once although two saw it, its cause, a silent sensor, and a laptop's café left out", () =>
            {
                var bad = new List<string>(); var l = new List<object> {
                    mac("", "pi", true, 10, new List<object> { Overnight.Item("out", at(2), at(2.5), false, 2, "line", "", ""), Overnight.Item("quiet", at(4), none, true, 1, "", "balcony", ""), Overnight.Item("quiet", at(-9), at(-8), false, 1, "", "old", "") }),
                    mac("b", "shed-pi", true, 10, new List<object> { Overnight.Item("out", at(2.01), at(2.49), false, 2, "cant_tell", "", "") }), mac("c", "laptop", false, 10, new List<object> { Overnight.Item("out", at(5), at(6), false, 2, "router", "", "") }), mac("me", "this", true, 1, null) };
                var r = Overnight.Read(l, at(0), at(9), "me"); Overnight.Say(r, null); if (r.All.Count != 2 || r.All[0].By.Count != 2 || r.All[0].Cause != "line") bad.Add("seen: " + string.Join("|", r.All.Select(o => o.Kind + o.By.Count + o.Cause))); if (r.Lines.Count != 2 || !r.Lines[0][2].StartsWith("The internet was out for 30 min. The router was fine", StringComparison.Ordinal) || r.Lines[1][2] != "The sensor balcony stopped answering." || r.Lv != 2 || !r.Whole) bad.Add(string.Join("|", r.Lines.Select(s => string.Join(",", s)))); end(bad);
            });
            T("while you were away: quiet only when all of it was watched; a gap, an old report and an old version are said", () =>
            {
                var bad = new List<string>(); Func<List<object>, Overnight.Sum> read = l => { var r = Overnight.Read(l, at(0), at(9), ""); Overnight.Say(r, null); return r; }; var no = new List<object>();
                var a = read(new List<object> { mac("", "pi", true, 10, no) }); if (a.Lv != 0 || a.Lines[0][2] != "Nothing went wrong. pi watched all of it.") bad.Add("quiet: " + Overnight.Sentence(a));
                var b = read(new List<object> { mac("", "pi", true, 10, new List<object> { Overnight.Item("gap", at(3), at(4.5), false, 3, "", "", "") }) }); if (b.Lv != 3 || b.Whole || !Overnight.Sentence(b).Contains("pi didn't watch for 1 h 30 min.") || b.Lines[0][0] == "0") bad.Add("a gap: " + Overnight.Sentence(b));
                var c = read(new List<object> { mac("", "pi", true, 3, no) }); if (c.Lv != 3 || !Overnight.Sentence(c).Contains("Nothing newer from pi, so the rest isn't known.")) bad.Add("old: " + Overnight.Sentence(c));
                var d = read(new List<object> { mac("", "pi", true, 10, null) }); if (d.Lv != 3 || Overnight.Sentence(d) != "pi can't tell: AdeeboMeter there needs its update.") bad.Add("an old version: " + Overnight.Sentence(d)); var e = read(no); if (e.Lv != 3 || e.Lines.Count != 1) bad.Add("nobody");
                var f = read(new List<object> { mac("", "pi", true, 8.95, new List<object> { Overnight.Item("out", at(8), none, true, 2, "router", "", "") }) }); if (!Overnight.Sentence(f).Contains("The internet is out, 57 min so far.")) bad.Add("still out: " + Overnight.Sentence(f));
                var t = Overnight.Tell(b, at(10)); if (Report1.L(t, "not_watched").Count != 1 || Report1.L(t, "happened").Count != 0 || Report1.N(Report1.L(t, "heard_from")[0], "seconds_ago") != 0) bad.Add(Json.Write(t)); end(bad);
            });
            T("while you were away: what a machine says is cleaned, and one too old to say stays unknown", () =>
            {
                var bad = new List<string>(); var r = Report1.Clean(new Dictionary<string, object> { { "name", "pi" } }); if (Report1.Get(r, "night") != null) bad.Add("missing became nothing happened");
                var l = Overnight.Clean(Json.Parse("[{\"k\":\"out\",\"f\":\"2026-12-31T22:00:00Z\",\"t\":\"2026-12-31T21:00:00Z\"},{\"k\":\"evil\",\"f\":\"2026-12-31T22:00:00Z\"},{\"k\":\"note\",\"f\":\"x\"},5,{\"k\":\"out\",\"f\":\"2026-12-31T22:00:00Z\",\"t\":\"\",\"c\":\"<b>\",\"s\":\"a\\u001bb\",\"l\":9}]")); if (l.Count != 1 || Report1.S(l[0], "c") != "" || Report1.S(l[0], "s") != "ab" || Report1.N(l[0], "l") != 3) bad.Add(Json.Write(l));
                if (Overnight.Clean(Enumerable.Range(0, 99).Select(i => (object)Overnight.Item("note", at(i), none, false, 1, "", "", "x")).ToList()).Count != Overnight.Most) bad.Add("no limit"); end(bad);
            });
            T("while you were away: nothing on Home and nothing asked without a paired machine; every sentence in five languages", () =>
            {
                var bad = new List<string>(); bool on = Cfg.Machines; string was = L.Code; try
                {
                    Cfg.Machines = false; if (NightNow.Lines() != null || NightNow.Tell(DateTime.UtcNow) != null) bad.Add("shown without one"); var all = new List<object> { mac("", "pi", true, 7, new List<object> { Overnight.Item("out", at(1), at(2), false, 2, "line", "", ""), Overnight.Item("out", at(3), none, false, 2, "router", "", ""), Overnight.Item("quiet", at(1), at(2), false, 1, "", "s", ""), Overnight.Item("quiet", at(4), none, true, 1, "", "q", ""), Overnight.Item("gap", at(5), at(6), false, 3, "", "", "") }), mac("b", "old", true, 9, null) };
                    var r = Overnight.Read(all, at(0), at(9), ""); Overnight.Say(r, null); var en = r.Lines.Select(z => z[2]).ToList(); foreach (var c in new[] { "fr", "es", "ar", "bn", "zh" }) { L.Use(c); Overnight.Say(r, L.T); for (int i = 0; i < en.Count; i++) if (r.Lines[i][2] == en[i]) bad.Add(c + ": " + en[i]); }
                }
                finally { L.Use(was); Cfg.Machines = on; } end(bad);
            });
        }
    }
}
