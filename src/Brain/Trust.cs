// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;

namespace AdeeboMeter
{
    // 21 Dec: what lets an agent check an answer instead of believing it. Every JSON answer to an assistant or the Terminal's am ends
    // with one more field, "trust" (added - the answer's own fields stay as they were):
    //   all of them        source, version, schema_version, answered_at
    //   a diagnosis too    measured_at, age_seconds, sample_count and what was counted, confidence and why, sensors_missing,
    //                      limitations, and Windows commands that check the same thing (verify_with, at most three)
    // confidence here is about the evidence, in one scale for every tool: high, medium, low, unknown. High needs a direct test and at
    // least 20 fresh samples; one run is never high; nothing measured is unknown. The commands only read (ping and a name lookup send
    // a few packets) and were each run on Windows 11.
    static class Trust
    {
        internal const int High = 20, Medium = 5;
        internal static readonly string[] Full = { "status", "diagnose", "whats_wrong", "where_is_the_break", "check_destination", "pc_report", "correlate", "anomalies", "verify", "can_i_start", "compare", "gpu_now", "hardware_now", "run_check", "what_happened" };
        internal sealed class T
        {
            public string Conf = "unknown", Why = "nothing was measured", Counted = ""; public int Samples; public DateTime At = DateTime.Now; public double Age;
            public List<string> Missing = new List<string>(), Limits = new List<string>(); public List<string[]> Check = new List<string[]>();
        }
        // the confidence the samples allow: never more than asked for, never high on a few or an old reading
        internal static string Cap(string want, int samples, double age)
        {
            string[] rank = { "unknown", "low", "medium", "high" }; int w = Array.IndexOf(rank, want); if (w < 0) w = 0;
            int max = samples <= 0 ? 0 : samples < Medium ? 1 : samples < High ? 2 : 3; if (age > 60 && max > 1) max = 1;
            return rank[Math.Min(w, max)];
        }
        static object Get(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        static string Str(Dictionary<string, object> d, string k) { return Get(d, k) as string ?? ""; }
        static double Num(Dictionary<string, object> d, string k) { var v = Get(d, k); return v is double ? (double)v : double.NaN; }
        static List<Dictionary<string, object>> Rows(Dictionary<string, object> d, string k) { var l = Get(d, k) as List<object>; return l == null ? new List<Dictionary<string, object>>() : l.OfType<Dictionary<string, object>>().ToList(); }

        // ---------- the commands
        internal static string Router(Monitor m)
        {
            string gw = ""; if (m != null) lock (m.L) gw = m.Gateway ?? ""; IPAddress a; 
            return IPAddress.TryParse(gw, out a) ? a.ToString() : "<router address from: ipconfig>";
        }
        internal static List<string[]> Commands(string area, Monitor m)
        {
            Func<string, string, string[]> C = (run, cmp) => new[] { run, cmp };
            switch (area)
            {
                case "net": return new List<string[]> { C("ping -n 20 " + Router(m), "router delay and loss"), C("ping -n 20 1.1.1.1", "internet delay and loss"), C("Resolve-DnsName example.com -DnsOnly", "name lookups") };
                case "wifi": return new List<string[]> { C("netsh wlan show interfaces", "signal and link rate (Windows may ask for location access)"), C("ping -n 20 " + Router(m), "router delay and loss") };
                case "gpu": return new List<string[]> { C("nvidia-smi", "memory, temperature, clocks (NVIDIA only)"), C("Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion", "the card and its driver") };
                case "hw": return new List<string[]> { C("Get-CimInstance Win32_PhysicalMemory | Select-Object Capacity,Speed,ConfiguredClockSpeed", "memory speed"), C("Get-PhysicalDisk | Select-Object FriendlyName,HealthStatus", "disk health") };
                default: return new List<string[]> { C("Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter \"Name='_Total'\" | Select-Object PercentProcessorTime", "CPU now"), C("Get-CimInstance Win32_OperatingSystem | Select-Object FreePhysicalMemory,TotalVisibleMemorySize", "memory now (KB)"), C("Get-Process | Sort-Object CPU -Descending | Select-Object -First 10 Name,CPU", "the busiest programs since they started"), C("Get-CimInstance Win32_PerfRawData_PerfProc_Process | Sort-Object WorkingSetPrivate -Descending | Select-Object -First 10 Name,WorkingSetPrivate", "memory per process, as Task Manager counts it") };
            }
        }
        // Windows' own log for a past time
        internal static string[] LogFor(DateTime from, DateTime to)
        {
            return new[] { "Get-WinEvent -FilterHashtable @{LogName='System';Level=1,2,3;StartTime='" + from.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "';EndTime='" + to.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "'} -MaxEvents 20", "Windows' errors and warnings then" };
        }
        // a host as given by the caller goes into a command only when it is nothing but a host
        internal static bool PlainHost(string h) { return !string.IsNullOrEmpty(h) && h.Length <= 253 && h[0] != '-' && h.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '.' || c == '-' || c == ':'); }

        // ---------- one tool's evidence
        static int Probes(Monitor m, out double age)
        {
            age = double.NaN; if (m == null) return 0; var newest = m.NetAt; if (newest != DateTime.MinValue) age = Math.Max(0, (Clock.Mono - newest).TotalSeconds);
            return m.NetPing.Values(30).Length;
        }
        internal static T Of(string tool, Dictionary<string, object> a, Dictionary<string, object> d, Monitor m)
        {
            var t = new T(); double age; int net = Probes(m, out age), gw = m != null ? m.GwPing.Values(30).Length : 0, cpu = m != null ? m.Cpu.Values(120).Count(x => !double.IsNaN(x)) : 0; double nAge = double.IsNaN(age) ? 0 : age;
            switch (tool)
            {
                case "status":
                    {
                        t.Samples = net; t.Counted = net + " internet and " + gw + " router checks"; t.Age = nAge; t.At = DateTime.Now.AddSeconds(-nAge);
                        var ms = Get(d, "measured") as Dictionary<string, object>; if (ms != null) t.Missing.AddRange(ms.Where(x => x.Value == null).Select(x => x.Key)); var pc = Get(d, "pc") as Dictionary<string, object>; if (pc != null) t.Missing.AddRange(pc.Where(x => x.Value == null).Select(x => x.Key));
                        bool warm = Get(d, "still_warming_up") is bool && (bool)Get(d, "still_warming_up"); double lv = Num(d, "level");
                        t.Conf = Cap(warm || lv == 3 ? "low" : lv > 0 || t.Missing.Count > 0 ? "medium" : "high", Math.Min(net, gw), nAge); t.Why = warm ? "still warming up" : t.Counted;
                        t.Limits.Add("loss is over the last 10 checks, so it moves in steps of 10 points"); t.Limits.Add("a level says where to look, not the cause"); t.Check = Commands("net", m); break;
                    }
                case "diagnose":
                    {
                        string fam = Memory.Word(a, "family"), c = Str(d, "confidence"); bool line = new[] { "net", "nonet", "calls", "game", "all", "slow-net", "no-net" }.Contains(fam);
                        var ev = Rows(d, "evidence_for"); var miss = Get(d, "missing_evidence") as List<object>; if (miss != null) t.Missing.AddRange(miss.OfType<string>());
                        t.Samples = line ? net : cpu; t.Counted = t.Samples + (line ? " internet checks" : " CPU readings") + " behind " + ev.Count + " finding" + (ev.Count == 1 ? "" : "s"); bool kept = ev.Any(e => Get(e, "kept_answer") is bool && (bool)Get(e, "kept_answer"));
                        t.Conf = Cap(c == "confirmed" ? (kept ? "medium" : "high") : c == "likely" ? "medium" : c == "possible" ? "low" : "unknown", t.Samples, line ? nAge : 0); t.Why = Str(d, "confidence_why") + "; " + t.Counted;
                        if (kept) t.Limits.Add("some evidence is a kept answer - see each line's at"); t.Limits.Add("one run: run it again after a fix"); t.Check = Commands(line ? "net" : fam == "ai" ? "gpu" : "pc", m); break;
                    }
                case "whats_wrong":
                    {
                        var obs = Rows(d, "observed"); t.Missing.AddRange(obs.Where(o => Get(o, "level") == null || Num(o, "level") == 3).Select(o => Str(o, "what")).Distinct()); t.Samples = net; t.Counted = net + " internet checks and " + (obs.Count - t.Missing.Count) + " steps";
                        t.Conf = Cap(Str(d, "verdict") == "unknown" ? "unknown" : t.Missing.Count > 0 ? "low" : "medium", net, nAge); t.Why = "one run; " + t.Counted; t.Limits.Add("a problem that comes and goes can be missed by one run"); t.Check = Commands("net", m); break;
                    }
                case "where_is_the_break":
                    {
                        var st = Rows(d, "steps"); t.Missing.AddRange(st.Where(s => Num(s, "level") == 3).Select(s => Str(s, "step"))); t.Samples = net; t.Counted = net + " internet checks and " + (st.Count - t.Missing.Count) + " of " + st.Count + " steps tested";
                        t.Conf = Cap(st.Count == t.Missing.Count ? "unknown" : Str(d, "confidence") == "Confirmed" ? "high" : "medium", net, nAge); t.Why = Str(d, "confidence") + ": " + t.Counted; t.Limits.Add("a router or provider can ignore ping and still work"); t.Check = Commands("net", m); break;
                    }
                case "correlate":
                    {
                        var cov = Get(d, "coverage") as Dictionary<string, object>; double b = Num(cov, "seconds_before"), dur = Num(cov, "seconds_during"); if (double.IsNaN(b)) b = 0; if (double.IsNaN(dur)) dur = 0;
                        t.Samples = (int)(b + dur); t.Counted = b + " recorded seconds before and " + dur + " during"; t.Missing.AddRange(Rows(d, "measures").Where(x => Str(x, "result") == "not measured").Select(x => Str(x, "measure")));
                        var mv = Get(d, "moved_most") as List<object>; t.Conf = b < 1 || dur < 1 ? "unknown" : b >= 60 && dur >= High && mv != null && mv.Count > 0 ? "medium" : "low"; t.Why = t.Counted + "; moving together isn't proof, so never high";
                        DateTime s0; if (DateTime.TryParseExact(Str(d, "start"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out s0)) { t.At = s0; t.Age = Math.Max(0, (DateTime.Now - s0).TotalSeconds); t.Check.Add(LogFor(s0.AddMinutes(-10), s0.AddMinutes(20))); }
                        t.Limits.Add("things that moved together, not a cause"); break;
                    }
                case "anomalies":
                    {
                        double n = Num(d, "normal_hours"); t.Samples = double.IsNaN(n) ? 0 : (int)n; t.Counted = t.Samples + " earlier hours like this one"; t.Age = nAge; t.Conf = Cap("medium", t.Samples, nAge); t.Why = t.Counted + (t.Samples < Medium ? " - too few to know what is usual" : " against one reading now");
                        t.Limits.Add("unusual isn't the same as wrong"); t.Check = Commands("net", m).Take(2).Concat(Commands("pc", m).Take(1)).ToList(); break;
                    }
                case "verify":
                    {
                        var ms = Rows(d, "measures"); t.Missing.AddRange(ms.Where(x => Str(x, "result") == "not measured").Select(x => Str(x, "measure"))); t.Samples = 2; t.Counted = "one reading before and one after"; bool any = ms.Count > t.Missing.Count;
                        t.Conf = !any || Str(d, "verdict") == "inconclusive" ? "unknown" : "low"; t.Why = t.Counted + ": two moments can differ by chance"; t.Limits.Add("ask verify again in a few minutes - the same result twice is much stronger"); t.Limits.Add("something else may have changed meanwhile: differences"); t.Check = Commands("net", m).Take(2).Concat(Commands("pc", m).Take(1)).ToList(); break;
                    }
                case "can_i_start":
                    {
                        var ms = Get(d, "measured") as Dictionary<string, object>; if (ms != null) t.Missing.AddRange(ms.Where(x => x.Value == null || x.Value is string && (string)x.Value == "").Select(x => x.Key)); t.Samples = cpu; t.Counted = cpu + " CPU readings, the rest read once";
                        t.Conf = Cap(Str(d, "confidence"), cpu, 0); t.Why = t.Counted; t.Limits.Add("rules on the numbers now, not a forecast"); t.Check = Commands("pc", m).Take(2).ToList(); break;
                    }
                case "compare":
                    {
                        var counts = d.Where(x => x.Key.EndsWith("_minutes", StringComparison.Ordinal) && x.Value is double).Select(x => (double)x.Value).ToList(); if (counts.Count < 2) counts.AddRange(d.Where(x => x.Key.EndsWith("_hours", StringComparison.Ordinal) && x.Value is double).Select(x => (double)x.Value * 60)); bool none = d.Any(x => !x.Key.StartsWith("usual", StringComparison.Ordinal) && x.Value is string && (string)x.Value == "not enough data");
                        double least = counts.Count > 1 ? counts.Min() : 0; t.Samples = (int)least; t.Counted = least + " measured minutes in the smaller period"; t.Conf = none || least < 1 ? "unknown" : least < 30 ? "low" : least < 120 ? "medium" : "high"; t.Why = t.Counted; t.Limits.Add("a middle value hides short spikes: incidents has those"); t.Check = Commands(new[] { "cpu", "memory" }.Contains(Str(d, "metric")) ? "pc" : "net", m).Take(2).ToList(); break;
                    }
                case "gpu_now":
                case "hardware_now":
                    {
                        bool gpu = tool == "gpu_now", read = gpu ? d.ContainsKey("card") : d.Any(x => x.Value is Dictionary<string, object> || x.Value is List<object>); t.Samples = read ? 1 : 0; t.Counted = read ? "one reading" : "nothing read"; t.Conf = read ? "low" : "unknown"; t.Why = t.Counted + (read ? " - ask again to see if it holds" : "");
                        if (gpu) { foreach (var k in new[] { "busy_pct", "memory_used_mb", "temperature_c", "power_w" }) if (!d.ContainsKey(k)) t.Missing.Add(k); t.Missing.Add("frame_rate"); } else t.Missing.AddRange(new[] { "core_temperatures", "fan_speeds", "cpu_watts" });
                        t.Check = Commands(gpu ? "gpu" : "hw", m); break;
                    }
                case "run_check":
                    {
                        var rows = Rows(d, "rows"); t.Missing.AddRange(rows.Where(r => Str(r, "level") == "3").Select(r => Str(r, "name")).Take(8)); int got = rows.Count(r => Str(r, "level") != "3" && Str(r, "level") != "-1"); t.Samples = got; t.Counted = got + " result rows from one run"; t.Conf = Cap(t.Missing.Count > 0 ? "low" : "medium", got, 0); t.Why = t.Counted;
                        t.Limits.Add("one run"); string id = Str(d, "check"); string area = new[] { "ping", "mtr", "dig", "dnscmp", "dnsrace", "route", "gateway", "http", "https", "httptime", "tcpping", "bloat", "speedtest", "lag", "teams" }.Contains(id) ? "net" : new[] { "roams", "wifirate" }.Contains(id) ? "wifi" : new[] { "gpu", "gpucheck", "aiwhy" }.Contains(id) ? "gpu" : new[] { "pcwhy", "mypc", "pressure", "bg", "cpuheld", "leaks" }.Contains(id) ? "pc" : ""; if (area != "") t.Check = Commands(area, m); else t.Limits.Add("no matching Windows command is listed for this check"); break;
                    }
                case "what_happened":
                    {
                        var cov = Get(d, "coverage") as Dictionary<string, object>; double pct = Num(cov, "coverage_pct"), rec = Num(cov, "recorded_minutes"); t.Samples = double.IsNaN(rec) ? 0 : (int)rec; t.Counted = t.Samples + " recorded minutes, " + pct + "% of the time"; t.Conf = t.Samples == 0 ? "unknown" : pct >= 90 ? "medium" : "low"; t.Why = t.Counted + "; a reading of kept records, so never high";
                        DateTime f, to; if (DateTime.TryParseExact(Str(d, "from"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out f) && DateTime.TryParseExact(Str(d, "to"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out to)) { t.At = to; t.Age = Math.Max(0, (DateTime.Now - to).TotalSeconds); t.Check.Add(LogFor(f, to)); }
                        t.Check.Add(new[] { "Get-HotFix | Sort-Object InstalledOn -Descending | Select-Object -First 5", "Windows updates" }); if (pct < 100) t.Missing.Add("the minutes in coverage.gaps"); t.Limits.Add("programs are kept by the hour, sessions of agents from one minute"); break;
                    }
            }
            return t;
        }
        internal static Dictionary<string, object> Block(T t)
        {
            var d = new Dictionary<string, object> { { "source", "AdeeboMeter" }, { "version", Program.Version }, { "schema_version", AgentCard.Schema }, { "answered_at", Iso(DateTime.Now) } }; if (t == null) return d;
            d["measured_at"] = Iso(t.At); d["age_seconds"] = Math.Round(t.Age); d["sample_count"] = (double)t.Samples; d["counted"] = t.Counted; d["confidence"] = t.Conf; d["confidence_why"] = t.Why; d["sensors_missing"] = t.Missing.Distinct().Take(12).Cast<object>().ToList(); d["limitations"] = t.Limits.Take(3).Cast<object>().ToList();
            d["verify_with"] = t.Check.Take(3).Select(c => (object)new Dictionary<string, object> { { "run", c[0] }, { "compare", c[1] } }).ToList(); return d;
        }
        static string Iso(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture); }

        // ---------- added to an answer: its text is kept as it is and the field goes in before the last brace
        public static string Add(string tool, Dictionary<string, object> a, string text, Monitor m)
        {
            try
            {
                if (tool == "capabilities" || string.IsNullOrEmpty(text)) return text; bool full = Full.Contains(tool);
                if (tool == "check_destination" || tool == "pc_report") return text.TrimEnd() + "\n\n" + Lines(tool, a, m);
                string s = text.TrimEnd(); if (s.Length < 2 || s[0] != '{' || s[s.Length - 1] != '}') return text;
                Dictionary<string, object> d = null; if (full) { d = Json.ParseWhole(s) as Dictionary<string, object>; if (d == null) return text; }
                string body = s.Substring(0, s.Length - 1).TrimEnd(); return body + (body == "{" ? "" : ",") + "\"trust\":" + Json.Write(Block(full ? Of(tool, a, d, m) : null)) + "}";
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("trust " + tool + ": " + e.Message); return text; }   /* an answer never fails over its label */
        }
        static string Lines(string tool, Dictionary<string, object> a, Monitor m)
        {
            var cmds = Commands("pc", m); string h, e; int p; bool tls;
            if (tool == "check_destination")
            {
                cmds.Clear();
                if (DestCheck.Parse(Memory.Str(a, "target"), out h, out p, out tls, out e) && PlainHost(h)) { cmds.Add(new[] { "Resolve-DnsName " + h, "the addresses" }); cmds.Add(new[] { "Test-NetConnection " + h + " -Port " + p.ToString(CultureInfo.InvariantCulture), "the TCP connection" }); cmds.Add(new[] { "tracert -d -h 15 " + h, "the path" }); }
            }
            return "Trust: source AdeeboMeter " + Program.Version + ", schema " + AgentCard.Schema + ", measured " + Iso(DateTime.Now) + ", one run, so confidence is medium at most: a problem that comes and goes can be missed." + (cmds.Count > 0 ? "\nCheck it with Windows:\n" + string.Join("\n", cmds.Select(c => "  " + c[0] + "   (" + c[1] + ")")) : "");
        }
    }
}
