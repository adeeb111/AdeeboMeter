// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Flows (1.1.9, Adeeb 21 Dec: "we should be using it to make custom flows and also provide some ready made flows which human
// and agent can use ... store it separately as flow-output ... around 3 months"). A flow is still a Terminal script in
// /data/flows (the shell's own fence and limits run it); a few header lines say when it runs and what it keeps:
//   # @when daily 08:00        when: manual, daily HH:mm, weekly mon,fri HH:mm, every N (minutes), start, network, vpn,
//                              game, call, app NAME, history KIND, idle N (minutes), disk N (free % on Windows' drive)
//   # @missed run              a time missed while the PC was off: run when it's next on (run) or let it go (skip)
//   # @out html,json,history   what each run keeps (txt always): html report, json results, csv, pdf, a History line
//   # @on 1                    on or off (a flow an assistant proposes starts off and waits for the person)
//   # @limit 10 6              an event flow: at least 10 minutes between runs, at most 6 runs a day (Adeeb 21 Dec: "a setting
//                              of max runs otherwise it will keep piling up")
//   # @run back                an event flow: right away (now), or once the line is steady again (back)
//   # @by Claude               who proposed it (empty: the person)
// Each run keeps its results in /data/flow-output/<flow>/<yyyy-MM-dd_HHmmss>/ - 90 days and 200 MB by default, oldest first.
// Nothing pops up: a finding is a History line. This file is the part with no window: the store, the triggers and the
// scheduler's decisions, the kept results and the agents' questions. FullView.FlowRun.cs runs a flow.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class Flows
    {
        // ---------------------------------------------------------------- one flow's header
        public sealed class Meta
        {
            public string When = "manual", Missed = "run", By = "", Run = ""; public bool On = true; public int Gap = 10, Cap = 6;   /* Run: "" = the event's own default (Settles) */
            public HashSet<string> Out = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "html", "json", "history" };
            public Meta Copy() { return new Meta { When = When, Missed = Missed, By = By, On = On, Run = Run, Gap = Gap, Cap = Cap, Out = new HashSet<string>(Out, StringComparer.OrdinalIgnoreCase) }; }
        }
        static readonly string[] OutKinds = { "html", "json", "csv", "pdf", "history" };
        // the header lines out of a script: the rest is what the blocks and the shell see
        public static string Split(string text, out Meta m)
        {
            m = new Meta(); var keep = new List<string>(); bool outSeen = false;
            foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                var mm = Regex.Match(raw.Trim(), @"^#\s*@(when|missed|out|on|by|limit|run)\b\s*(.*)$", RegexOptions.IgnoreCase);
                if (!mm.Success) { keep.Add(raw); continue; }
                string k = mm.Groups[1].Value.ToLowerInvariant(), v = Trig.Digits(mm.Groups[2].Value.Trim());   /* QA r3 BUG-26: ٠٨:٣٠ and ০৮:৩০ read as 08:30 */
                if (k == "when") { var t = Trig.Parse(v); m.When = t == null ? "manual" : t.Text(); }
                else if (k == "missed") m.Missed = v.StartsWith("skip", StringComparison.OrdinalIgnoreCase) ? "skip" : "run";
                else if (k == "on") { bool b; if (Bool(v, out b)) m.On = b; }   /* QA r3 BUG-30: "false" was read as on; a word it doesn't know keeps the default */
                else if (k == "by") m.By = Regex.Replace(v, @"[^\w .@-]", "").Trim();
                else if (k == "run") m.Run = v.StartsWith("back", StringComparison.OrdinalIgnoreCase) ? "back" : v.StartsWith("now", StringComparison.OrdinalIgnoreCase) ? "now" : "";
                else if (k == "limit") { var p = v.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int a0, a1; if (p.Length > 0 && int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out a0)) m.Gap = Math.Max(1, Math.Min(1440, a0)); if (p.Length > 1 && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out a1)) m.Cap = Math.Max(1, Math.Min(96, a1)); }
                else if (k == "out") { if (!outSeen) { m.Out.Clear(); outSeen = true; } foreach (var o in v.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)) if (OutKinds.Contains(o.ToLowerInvariant())) m.Out.Add(o.ToLowerInvariant()); }
            }
            while (keep.Count > 0 && keep[0].Trim() == "") keep.RemoveAt(0);
            return string.Join("\n", keep);
        }
        // yes or no in a header: true/false, 1/0, on/off, yes/no (any case); false = not one of them
        public static bool Bool(string v, out bool b)
        {
            var w = (v ?? "").Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); b = false; if (w.Length == 0) return false;
            switch (w[0].ToLowerInvariant()) { case "1": case "true": case "on": case "yes": b = true; return true; case "0": case "false": case "off": case "no": return true; }
            return false;
        }
        // a script with something to run: a line that isn't empty, a # note or a #off step
        public static bool Runnable(string body) { return (body ?? "").Replace("\r", "").Split('\n').Any(z => z.Trim() != "" && !z.TrimStart().StartsWith("#", StringComparison.Ordinal)); }
        public static string Join(Meta m, string body)
        {
            var sb = new StringBuilder();
            sb.Append("# @when ").Append(m.When).Append('\n');
            if (m.Missed != "run") sb.Append("# @missed ").Append(m.Missed).Append('\n');
            sb.Append("# @out ").Append(string.Join(",", OutKinds.Where(o => m.Out.Contains(o)))).Append('\n');
            sb.Append("# @on ").Append(m.On ? "1" : "0").Append('\n');
            if (m.By != "") sb.Append("# @by ").Append(m.By).Append('\n');
            var t = Trig.Parse(m.When); if (t != null && t.Event) { sb.Append("# @limit ").Append(m.Gap.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(m.Cap.ToString(CultureInfo.InvariantCulture)).Append('\n'); if (m.Run != "") sb.Append("# @run ").Append(m.Run).Append('\n'); }
            return sb.Append((body ?? "").TrimStart('\n')).ToString();
        }

        // ---------------------------------------------------------------- when
        public sealed class Trig
        {
            public string Kind = "manual", Arg = ""; public int Min = -1, Days = 127, Every, N;   /* Days: bit 0 Sunday ... bit 6 Saturday */
            static readonly string[] Dn = { "sun", "mon", "tue", "wed", "thu", "fri", "sat" };
            // QA r3 BUG-26: every script's digits (Arabic-Indic, Eastern Arabic-Indic, Bengali...) as 0-9 - int.Parse threw on them
            public static string Digits(string s)
            {
                if (s == null) return null; StringBuilder sb = null;
                for (int i = 0; i < s.Length; i++) { char c = s[i]; if (c > 127 && char.IsDigit(c)) { double v = char.GetNumericValue(c); if (v >= 0 && v <= 9) { if (sb == null) sb = new StringBuilder(s); sb[i] = (char)('0' + (int)v); } } }
                return sb == null ? s : sb.ToString();
            }
            public static Trig Parse(string s)
            {
                try { return Parse0(Digits(s)); } catch (FormatException) { return null; } catch (OverflowException) { return null; }   /* never throws: a time it can't read is no time */
            }
            static Trig Parse0(string s)
            {
                var w = (s ?? "").Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (w.Length == 0) return new Trig();
                Func<string, int> HM = x => { var mm = Regex.Match(x, @"^([0-9]{1,2}):([0-9]{2})$"); if (!mm.Success) return -1; int h = int.Parse(mm.Groups[1].Value, CultureInfo.InvariantCulture), mi = int.Parse(mm.Groups[2].Value, CultureInfo.InvariantCulture); return h < 24 && mi < 60 ? h * 60 + mi : -1; };
                Func<string, int> Num = x => { int v; return int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : -1; };
                switch (w[0])
                {
                    case "manual": case "start": case "network": case "vpn": case "game": case "call": case "drop": case "wifidrop": case "router": case "bounce": case "lag": case "calltrouble": case "gpumem": case "gpuhot": return new Trig { Kind = w[0] };
                    case "daily": { int m = w.Length > 1 ? HM(w[1]) : -1; return m < 0 ? null : new Trig { Kind = "daily", Min = m }; }
                    case "weekly":
                        {
                            if (w.Length < 3) return null; int m = HM(w[2]); if (m < 0) return null; int days = 0;
                            foreach (var d in w[1].Split(',')) { int i = Array.IndexOf(Dn, d.Length >= 3 ? d.Substring(0, 3) : d); if (i < 0) return null; days |= 1 << i; }
                            return days == 0 ? null : new Trig { Kind = "daily", Min = m, Days = days };
                        }
                    case "every": { int n = w.Length > 1 ? Num(w[1]) : -1; return n < 5 || n > 10080 ? null : new Trig { Kind = "every", Every = n }; }
                    case "idle": { int n = w.Length > 1 ? Num(w[1]) : -1; return n < 1 || n > 1440 ? null : new Trig { Kind = "idle", N = n }; }
                    case "disk": { int n = w.Length > 1 ? Num(w[1]) : -1; return n < 1 || n > 90 ? null : new Trig { Kind = "disk", N = n }; }
                    case "app": case "history":
                        {
                            string a = w.Length > 1 ? Regex.Replace(string.Join(" ", w.Skip(1)), @"[^\w .,+-]", "").Trim() : "";
                            if (a == "" || a.Length > 60 || w[0] == "history" && a == "flow") return null;   /* a flow's own line never starts a flow: no loop */
                            return new Trig { Kind = w[0], Arg = a };
                        }
                }
                return null;
            }
            public string Text()
            {
                switch (Kind)
                {
                    case "daily": { string hm = (Min / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (Min % 60).ToString("00", CultureInfo.InvariantCulture); return Days == 127 ? "daily " + hm : "weekly " + string.Join(",", Enumerable.Range(0, 7).Where(i => (Days & (1 << i)) != 0).Select(i => Dn[i])) + " " + hm; }
                    case "every": return "every " + Every.ToString(CultureInfo.InvariantCulture);
                    case "idle": case "disk": return Kind + " " + N.ToString(CultureInfo.InvariantCulture);
                    case "app": case "history": return Kind + " " + Arg;
                    default: return Kind;
                }
            }
            public bool Timed { get { return Kind == "daily" || Kind == "every"; } }
            public bool Event { get { return !Timed && Kind != "manual"; } }
            // drops and bouncing: run once the line is steady again (it can be tested then); the rest right away
            public bool Settles { get { return Kind == "drop" || Kind == "wifidrop" || Kind == "router" || Kind == "bounce"; } }
            // the words the pages show
            public string Say()
            {
                var ci = CultureInfo.CurrentCulture;
                switch (Kind)
                {
                    case "daily":
                        {
                            string hm = DateTime.Today.AddMinutes(Min).ToString(Draw.Loc("HH:mm"), ci);
                            if (Days == 127) return string.Format(L.T("Every day at {0}"), hm);
                            if (Days == 62) return string.Format(L.T("Weekdays at {0}"), hm);
                            return string.Format(L.T("{0} at {1}"), string.Join(", ", Enumerable.Range(0, 7).Where(i => (Days & (1 << i)) != 0).Select(i => ci.DateTimeFormat.AbbreviatedDayNames[i])), hm);
                        }
                    case "every": return Every % 60 == 0 ? string.Format(L.T("Every {0} h"), Every / 60) : string.Format(L.T("Every {0} minutes"), Every);
                    case "start": return L.T("When AdeeboMeter starts");
                    case "network": return L.T("When the network changes");
                    case "vpn": return L.T("When a VPN connects");
                    case "game": return L.T("When a game starts");
                    case "drop": return L.T("When the internet drops");
                    case "wifidrop": return L.T("When Wi-Fi drops");
                    case "router": return L.T("When the router stops answering");
                    case "bounce": return L.T("When the connection keeps bouncing");
                    case "lag": return L.T("When a game lags");
                    case "calltrouble": return L.T("When a call has trouble");
                    case "gpumem": return L.T("When the GPU fills up");
                    case "gpuhot": return L.T("When the graphics card runs hot");
                    case "call": return L.T("When a call starts");
                    case "app": return string.Format(L.T("When {0} starts"), Arg);
                    case "history": return string.Format(L.T("When History records: {0}"), HistoryWord(Arg));
                    case "idle": return string.Format(L.T("When the PC is idle {0} min"), N);
                    case "disk": return string.Format(L.T("When free space drops below {0}%"), N);
                    default: return L.T("When I press Run");
                }
            }
        }
        // History's kinds, in words (the ones worth starting a flow on)
        public static readonly string[][] HistoryKinds = { new[] { "inet", "a dropout" }, new[] { "wifi", "Wi-Fi dropped" }, new[] { "gw", "the router stopped answering" }, new[] { "dns", "a new DNS server" }, new[] { "security", "a security line" }, new[] { "startup", "a new start-up item" }, new[] { "app", "an app online for the first time" }, new[] { "update", "an update" } };
        public static string HistoryWord(string kind) { var h = HistoryKinds.FirstOrDefault(z => z[0] == kind); return h != null ? L.T(h[1]) : kind; }

        // ---------------------------------------------------------------- where they live
        internal static string DirOverride, OutOverride; internal static bool Testing;
        public static string Dir { get { return DirOverride ?? Path.Combine(Program.DataDir, "flows"); } }
        public static string OutDir { get { return OutOverride ?? Path.Combine(Program.DataDir, "flow-output"); } }
        public static string SafeName(string s) { string n = Regex.Replace((s ?? "").Trim(), @"[^A-Za-z0-9_.-]+", "-").Trim('-', '.'); if (n.Length > 60) n = n.Substring(0, 60); return n == "" ? "my-flow" : n; }
        public static string FileOf(string name)
        {
            /* a file put in the folder by hand ("my flow.sh") was listed but couldn't be opened or run: its own name, when it's there */
            string n = (name ?? "").Trim(), s = SafeName(name); if (n != s && n != "" && n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0) { string f = Path.Combine(Dir, n + ".sh"); if (File.Exists(f)) return f; }
            return Path.Combine(Dir, s + ".sh");
        }
        // 21 Dec QA (BUG-01/02/06): the one way to pick a name no other flow has. The suffix always fits inside the 60 letters
        // (the base is cut first, so "-2", "-3"... never get cut off and repeat), and it ends: after 9999 tries a time stamp
        public static string FreeName(string wanted, string suffix = "-")
        {
            string b = SafeName(wanted); if (!File.Exists(FileOf(b))) return b;
            for (int i = 2; i < 10000; i++)
            {
                string tail = suffix + i.ToString(CultureInfo.InvariantCulture); string n = (b.Length + tail.Length > 60 ? b.Substring(0, 60 - tail.Length).TrimEnd('-', '.') : b) + tail;
                if (SafeName(n) == n && !File.Exists(FileOf(n))) return n;
            }
            string ts = "-" + DateTime.Now.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture); return (b.Length + ts.Length > 60 ? b.Substring(0, 60 - ts.Length) : b) + ts;
        }
        public const int MaxBytes = 512 * 1024;   /* what List and Read accept - Save refuses more, so a saved flow can always be opened again */

        public sealed class Info { public string Name = "", File = ""; public Meta M = new Meta(); public Trig T = new Trig(); public St S; public DateTime Next = DateTime.MinValue; }
        public static List<Info> List()
        {
            var l = new List<Info>(); string d = Dir;
            try
            {
                if (!Directory.Exists(d)) return l;
                foreach (var f in Directory.GetFiles(d, "*.sh").OrderBy(z => z, StringComparer.OrdinalIgnoreCase).Take(300))
                {
                    string text; try { var fi = new FileInfo(f); if (fi.Length > MaxBytes) continue; text = File.ReadAllText(f); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                    Meta m; Split(text, out m); var name = Path.GetFileNameWithoutExtension(f);
                    var i = new Info { Name = name, File = f, M = m, T = Trig.Parse(m.When) ?? new Trig(), S = StateOf(name) };
                    i.Next = m.On ? NextAt(i.T, i.S, DateTime.Now) : DateTime.MinValue; l.Add(i);   /* QA r3 BUG-27: off = no next run */
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return l;
        }
        public static string Read(string name, out Meta m, out string why)
        {
            m = new Meta(); why = null; string f = FileOf(name);
            try { if (!File.Exists(f)) { why = "no flow called " + SafeName(name); return null; } if (new FileInfo(f).Length > MaxBytes) { why = "over 512 KB"; return null; } return Split(File.ReadAllText(f), out m); }
            catch (IOException e) { why = e.Message; return null; } catch (UnauthorizedAccessException) { why = "no access"; return null; }
        }
        public static string Save(string name, Meta m, string body)
        {
            string text = Join(m, body); if (System.Text.Encoding.UTF8.GetByteCount(text) > MaxBytes) throw new IOException("the flow is over 512 KB - split it into smaller flows");   /* BUG-07: saved, then never readable */
            string f = FileOf(name); Directory.CreateDirectory(Dir);
            if (!Testing && !FullView.InData(f)) throw new IOException("/data/flows/" + Path.GetFileName(f) + " is a link or a name that isn't allowed");
            SafeFile.WriteText(f, text); Ver++; return f;
        }
        public static volatile int Ver;

        // ---------------------------------------------------------------- ready-made flows (the gallery; "Use it" copies one into /data/flows)
        // { name, when, what it does, the script }
        public static readonly string[][] Ready = {
            new[] { "morning-health", "daily 08:00", "Internet, PC, storage and security in one report.",
                "# Morning health - the router, the internet, names, then the PC, its space and its security\nping 1.1.1.1 10\nif [ $LEVEL -ge 2 ]; then\n  ping $GATEWAY 10\n  if [ $LEVEL -ge 2 ]; then\n    echo \"The router doesn't answer well either: start at home. Restart the router, and check the Wi-Fi or the cable.\"\n  elif [ $LEVEL -eq 0 ]; then\n    echo \"The router answers fine, so it's past your home: the line or your provider.\"\n  else\n    echo \"The internet isn't answering well. The router's pings don't settle whose side it is.\"\n  fi\nelse\n  dig example.com\nfi\nmypc\nspace\npcsecure\n" },
            new[] { "weekly-isp-report", "weekly fri 17:00", "Your provider's week: dropouts, delay and speed.",
                "# Weekly provider report - the month so far, and a speed test now\nmonth\nspeedtest\n" },
            new[] { "game-ready", "game", "Delay, loss and what runs in the background.",
                "# Game ready - right after a game starts\nprematch\nbg\n" },
            new[] { "call-ready", "call", "Internet, Teams' path and your headset before a call.",
                "# Call ready - when a call starts\nping 1.1.1.1 20\nteams\nheadset\n" },
            new[] { "storage-guard", "daily 20:00", "Free space, and what grew since yesterday.",
                "# Storage guard - free space and where it went\ndisk\nspace\n" },
            new[] { "security-evening", "daily 21:00", "What changed on this PC today.",
                "# Security evening - today's security lines, and what waits for connections\nam security_events hours=24\nlisten\n" },
            new[] { "vpn-before-after", "vpn", "Delay and loss with the VPN, and whether it's the slow part.",
                "# VPN check - when a VPN connects\nvpn\nping 1.1.1.1 20\n" },
            new[] { "lag-spike", "lag", "Right after a lag spike: the path, the delay and what else is busy.",
                "# Lag spike - while the game is still on\nlag\nping 1.1.1.1 20\nbg\n" },
            new[] { "call-trouble", "calltrouble", "Right after a call stutters: Teams' path, the delay and the headset.",
                "# Call trouble - while the call is still on\nping 1.1.1.1 20\nteams\nheadset\n" },
            new[] { "gpu-memory-full", "gpumem", "When the graphics card's memory is nearly full: who holds it, and the PC's memory.",
                "# Graphics memory full - who holds it\ngpustat who\ngpustat\nhwinfo mem\n" },
            new[] { "why-did-it-drop", "drop", "Router, internet and names right after a dropout.",
                "# Why did it drop? - right after History records a dropout\nping 1.1.1.1 10\nif [ $LEVEL -ge 2 ]; then\n  ping $GATEWAY 10\n  if [ $LEVEL -ge 2 ]; then\n    echo \"The router doesn't answer well either: look at home first, at the router, the Wi-Fi or the cable.\"\n  elif [ $LEVEL -eq 0 ]; then\n    echo \"The router answers fine, so it was past your home: the line or your provider.\"\n  else\n    echo \"The internet isn't answering well. The router's pings don't settle whose side it is.\"\n  fi\nelse\n  echo \"The internet answers again now.\"\n  dig example.com\nfi\nroams\n" } };
        public static string ReadyTitle(string name) { switch (name) { case "morning-health": return "Morning health"; case "weekly-isp-report": return "Weekly provider report"; case "game-ready": return "Game ready"; case "call-ready": return "Call ready"; case "storage-guard": return "Storage guard"; case "security-evening": return "Security evening"; case "vpn-before-after": return "VPN before and after"; case "why-did-it-drop": return "Why did it drop?"; case "lag-spike": return "Lag spike"; case "call-trouble": return "Call trouble"; case "gpu-memory-full": return "Graphics memory full"; } return name; }
        // a copy of a ready-made flow under a free name; returns its name
        public static string UseReady(string id)
        {
            var r = Ready.FirstOrDefault(z => z[0] == id); if (r == null) return null;
            string name = FreeName(r[0]);   /* was: stopped at -99 and overwrote it */
            Save(name, new Meta { When = r[1] }, r[3]); return name;
        }

        // ---------------------------------------------------------------- what the scheduler remembers (flows-state.txt)
        public sealed class St { public DateTime Last = DateTime.MinValue, Seen = DateTime.MinValue; public int Lv = -1, Runs; public string Said = "", Key = "", Day = "", When = ""; public bool CapSaid; }   /* Runs: event runs on Day; When: the trigger it was last seen with (QA r3) */
        const string StateFile = "flows-state.txt"; static Dictionary<string, St> state; static readonly object k = new object();
        static void LoadState()
        {
            if (state != null) return; state = new Dictionary<string, St>(StringComparer.OrdinalIgnoreCase); if (Testing) return;
            foreach (var r in Store.Read(StateFile, 1000))
            {
                if (r.Length < 6) continue; long a, b; int lv;
                long.TryParse(r[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out a); long.TryParse(r[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out b); int.TryParse(r[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv);
                int runs = 0; if (r.Length >= 8) int.TryParse(r[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out runs);
                state[r[0]] = new St { Last = a > 0 && a < DateTime.MaxValue.Ticks ? new DateTime(a, DateTimeKind.Local) : DateTime.MinValue, Seen = b > 0 && b < DateTime.MaxValue.Ticks ? new DateTime(b, DateTimeKind.Local) : DateTime.MinValue, Lv = lv, Key = r[4], Said = r[5], Day = r.Length >= 7 ? r[6] : "", Runs = runs, CapSaid = r.Length >= 9 && r[8] == "1", When = r.Length >= 10 ? r[9] : "" };
            }
        }
        static void SaveState() { if (Testing) return; Store.Write(StateFile, state.Select(x => new[] { x.Key, x.Value.Last.Ticks.ToString(CultureInfo.InvariantCulture), x.Value.Seen.Ticks.ToString(CultureInfo.InvariantCulture), x.Value.Lv.ToString(CultureInfo.InvariantCulture), x.Value.Key, x.Value.Said.Replace("\t", " "), x.Value.Day, x.Value.Runs.ToString(CultureInfo.InvariantCulture), x.Value.CapSaid ? "1" : "0", x.Value.When })); }   /* 21 Dec review: CapSaid kept, so "reached its N runs" isn't said again after a restart */
        public static St StateOf(string name) { lock (k) { LoadState(); St s; return state.TryGetValue(name, out s) ? new St { Last = s.Last, Seen = s.Seen, Lv = s.Lv, Said = s.Said, Key = s.Key, Day = s.Day, When = s.When, Runs = s.Day == DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ? s.Runs : 0 } : null; } }
        static St Mut(string name) { return Mut(name, DateTime.Now); }
        static St Mut(string name, DateTime seen) { St s; if (!state.TryGetValue(name, out s)) { s = new St { Seen = seen }; state[name] = s; } return s; }
        public static void Ran(string name, int lv, string said) { lock (k) { LoadState(); var s = Mut(name); s.Last = DateTime.Now; s.Lv = lv; s.Said = said ?? ""; SaveState(); } Ver++; }
        // a deleted flow's last run goes with it: a new flow with the same name hasn't run yet (22 Dec)
        public static void ForgetState(string name) { lock (k) { Forget(name); LoadState(); if (state.Remove(name)) SaveState(); } Ver++; }
        internal static void ResetForTest() { lock (k) { state = new Dictionary<string, St>(StringComparer.OrdinalIgnoreCase); running.Clear(); pending.Clear(); extra.Clear(); busyHeld.Clear(); gaveUpDay.Clear(); } }

        // the next time a timed flow runs (MinValue: on an event, or by hand)
        public static DateTime NextAt(Trig t, St s, DateTime now)
        {
            if (t.Kind == "every") { var last = s != null ? s.Last : DateTime.MinValue; var n = last == DateTime.MinValue ? now : last.AddMinutes(t.Every); return n < now ? now : n; }
            if (t.Kind != "daily") return DateTime.MinValue;
            for (int d = 0; d < 8; d++)
            {
                var day = now.Date.AddDays(d); if ((t.Days & (1 << (int)day.DayOfWeek)) == 0) continue;
                var at = day.AddMinutes(t.Min); if (at > now) return at;
            }
            return DateTime.MinValue;
        }

        // ---------------------------------------------------------------- the scheduler's decisions (AppCtx asks about twice a minute)
        public sealed class Sig
        {
            public List<Ledger.E> Events = new List<Ledger.E>(); public List<string[]> Started = new List<string[]>();   /* {program, kind} since the last look */
            public bool NetChanged, VpnUp, FirstLook, Bounce, Online = true, GpuMemFull, GpuHot; public double IdleSec, DiskFreePct = double.NaN; public string Busy = "";
            public DateTime OnlineSince = DateTime.MinValue;   /* QA r3 BUG-23: when Online last became true (MinValue: not known) */
            public List<string[]> Spikes = new List<string[]>();   /* {program, game|call, new lag spikes} since the last look */
        }
        static readonly HashSet<string> running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        sealed class Pend { public string Why = ""; public int More; public DateTime Last, First; }
        public const int PendMaxHours = 2;   /* QA r3 BUG-24: a run waiting for a steady line waits this long at most */
        static readonly Dictionary<string, string> gaveUpDay = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   /* said once a day a flow */
        internal static Action<string> GaveUp = name => { if (Testing) return; try { Notes.Log("flow", 1, "Flow " + name + " didn't run: no steady minute in " + PendMaxHours.ToString(CultureInfo.InvariantCulture) + " hours after its event", "It runs again at its next event once the line is steady.", "flows"); } catch (Exception e) { if (e is OutOfMemoryException) throw; } };
        // QA r3 BUG-22: a flow turned off or given a new When: nothing waits or is counted from before
        static void Forget(string name) { pending.Remove(name); extra.Remove(name); if (busyHeld.Count > 0) busyHeld.RemoveWhere(z => z.StartsWith(name + "|", StringComparison.OrdinalIgnoreCase)); }
        static readonly Dictionary<string, Pend> pending = new Dictionary<string, Pend>(StringComparer.OrdinalIgnoreCase);   /* waiting for the line to be steady */
        static readonly Dictionary<string, int> extra = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   /* events while it ran */
        static readonly HashSet<string> busyHeld = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   /* "name|slot": a timed run held back because the person was busy at its time */
        // the events that came while the flow ran (said in its result, never a run of their own)
        public static int TakeExtra(string name) { lock (k) { int n; if (!extra.TryGetValue(name, out n)) return 0; extra.Remove(name); return n; } }
        public static int RunsToday(string name) { var s = StateOf(name); return s == null ? 0 : s.Runs; }
        internal static Action<string, int> CapReached = (name, cap) => { try { Notes.Log("flow", 1, "Flow " + name + " reached its " + cap.ToString(CultureInfo.InvariantCulture) + " runs today", "It runs again tomorrow. Change how often it may run in Flow › When.", "flows"); } catch (Exception e) { if (e is OutOfMemoryException) throw; } };
        public static bool IsRunning(string name) { lock (k) return running.Contains(name); }
        public static bool Begin(string name) { lock (k) return running.Add(name); }
        public static void End(string name) { lock (k) running.Remove(name); }
        // the flows to start now, each with why: {name, why}. Missed and skipped times are noted here. An event flow: at least
        // Gap minutes between runs and Cap runs a day; an event while it runs is counted, not queued; a drop or a bounce can wait
        // until the line is steady (a minute with no new drop, and online) and then runs once for the lot.
        public static List<string[]> Due(List<Info> flows, DateTime now, Sig g)
        {
            var due = new List<string[]>(); string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            lock (k)
            {
                LoadState(); bool dirty = false;
                /* QA r3 BUG-25: a held-back time is looked at again only while it is the latest - older than the 7 days Due looks back, it goes */
                if (busyHeld.Count > 0) { string cut = ClockGuard.Cut(now.Date.AddDays(-8)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); busyHeld.RemoveWhere(z => string.CompareOrdinal(z.Substring(z.LastIndexOf('|') + 1), cut) < 0); }
                foreach (var f in flows)
                {
                    if (!f.M.On) { Forget(f.Name); continue; }
                    var s = Mut(f.Name, now); var t = f.T; string why = null; string tw = t.Text();
                    /* the clock went back (an hour in autumn, or it was set right): a time still ahead held every N and the gap until it came round again */
                    if (s.Last > now.AddMinutes(1)) { s.Last = now; dirty = true; }
                    if (s.Seen > now.AddMinutes(1)) { s.Seen = now; dirty = true; }
                    { Pend pa; if (pending.TryGetValue(f.Name, out pa) && pa.Last > now.AddMinutes(1)) pa.Last = pa.First = now; }
                    /* QA r3 BUG-21/22: a new When starts fresh - from its next time (a later time today still runs today, once), and
                       nothing waiting or counted under the old one carries over. A state from before (no When) just learns it */
                    if (s.When != tw) { if (s.When != "") { s.Seen = now; s.Key = ""; Forget(f.Name); } s.When = tw; dirty = true; }
                    if (t.Timed)
                    {
                        if (running.Contains(f.Name)) continue;
                        if (t.Kind == "daily")
                        {
                            /* 21 Dec review: the latest time it should have run, up to 7 days back - a missed weekly or late-evening run
                               still runs when the PC is next on (it looked at today's time only) */
                            var at = DateTime.MinValue;
                            for (int d = 0; d <= 7 && at == DateTime.MinValue; d++) { var day = now.Date.AddDays(-d); var a0 = day.AddMinutes(t.Min); if ((t.Days & (1 << (int)day.DayOfWeek)) != 0 && a0 <= now) at = a0; }
                            if (at == DateTime.MinValue) continue;
                            string key = at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            if (busyHeld.Count > 0) { string mine = f.Name + "|" + key; busyHeld.RemoveWhere(z => z.StartsWith(f.Name + "|", StringComparison.OrdinalIgnoreCase) && !z.Equals(mine, StringComparison.OrdinalIgnoreCase)); }   /* BUG-25: an older slot is never looked at again */
                            /* breakB 3: a later time already ran = the clock went back over it (autumn, or set right): it isn't a missed one. Up to tomorrow: a run just after midnight, then the clock back before it. Further ahead is a clock that was wrong, and doesn't count */
                            if (s.Key == key || string.CompareOrdinal(s.Key, key) > 0 && string.CompareOrdinal(s.Key, now.Date.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) <= 0) continue;
                            double late = (now - at).TotalMinutes; if (TimeZoneInfo.Local.IsInvalidTime(at)) late = Math.Max(0, late - 60);   /* spring: a time inside the skipped hour is due as it ends, not an hour late */
                            if (s.Seen > at) { s.Key = key; dirty = true; continue; }   /* made after that time: from the next one */
                            if (g.Busy != "") { if (late <= 20) busyHeld.Add(f.Name + "|" + key); continue; }   /* gaming or in a call: a little later */
                            bool wasBusy = busyHeld.Remove(f.Name + "|" + key);
                            string atWords = (at.Date == now.Date ? "" : at.ToString("ddd ", CultureInfo.InvariantCulture)) + at.ToString("HH:mm", CultureInfo.InvariantCulture);
                            if (late <= 20) why = t.Text();
                            else if (f.M.Missed == "run") why = t.Text() + " (missed at " + atWords + (wasBusy ? ", you were in a game or a call" : "") + ")";
                            else { s.Key = key; s.Said = "skipped the " + atWords + " run (" + (wasBusy ? "you were in a game or a call" : "the PC or AdeeboMeter was off, or the PC was asleep") + ")"; dirty = true; continue; }   /* 21 Dec review: the real reason */
                            s.Key = key; dirty = true;
                        }
                        else if (g.Busy == "" && (s.Last == DateTime.MinValue || (now - s.Last).TotalMinutes >= t.Every - 0.5)) why = t.Text();
                        if (why != null) due.Add(new[] { f.Name, why });
                        continue;
                    }
                    if (!t.Event) continue;
                    string ev = EventWhy(t, s, now, g);
                    bool back = f.M.Run == "back" || f.M.Run == "" && t.Settles;
                    if (s.Day != today) { s.Day = today; s.Runs = 0; s.CapSaid = false; dirty = true; }
                    /* QA r3 BUG-29: over today's cap first - nothing is kept waiting or counted for later (it survived to tomorrow) */
                    if (s.Runs >= f.M.Cap) { pending.Remove(f.Name); if (ev != null && !s.CapSaid) { s.CapSaid = true; dirty = true; if (!Testing && CapReached != null) CapReached(f.Name, f.M.Cap); } continue; }
                    if (ev != null && running.Contains(f.Name)) { int n0; extra.TryGetValue(f.Name, out n0); extra[f.Name] = n0 + 1; continue; }
                    Pend p; pending.TryGetValue(f.Name, out p); if (p != null && !back) { pending.Remove(f.Name); p = null; }   /* set to run at once since: nothing waits */
                    /* QA r3 BUG-23: steady = a minute with no new event AND a minute online without a break (OnlineSince), not a minute since the event */
                    bool steady = p != null && (now - p.Last).TotalSeconds >= 60 && g.Online && (g.OnlineSince == DateTime.MinValue || (now - g.OnlineSince).TotalSeconds >= 60) && !running.Contains(f.Name);
                    /* QA r3 BUG-24: never steady in 2 hours (the events kept coming - low disk does every look): it stops waiting, said once a day */
                    if (p != null && !steady && (now - p.First).TotalHours >= PendMaxHours)
                    {
                        pending.Remove(f.Name); p = null; string said; if (!gaveUpDay.TryGetValue(f.Name, out said) || said != today) { gaveUpDay[f.Name] = today; if (GaveUp != null) GaveUp(f.Name); }
                        if (ev != null) continue;   /* this event was part of the unsteady stretch */
                    }
                    if (ev != null && back) { if (p != null) { p.More++; p.Last = now; } else pending[f.Name] = new Pend { Why = ev, Last = now, First = now }; continue; }
                    bool fromPend = false;   /* 21 Dec review: the waiting run leaves the list only when it really starts (the gap check lost it) */
                    if (ev == null && back && steady) { fromPend = true; ev = p.Why + (p.More > 0 ? " (+" + p.More.ToString(CultureInfo.InvariantCulture) + " more)" : "") + ", once it was back"; }
                    if (ev == null) continue;
                    // how often, at most
                    if (s.Last != DateTime.MinValue && (now - s.Last).TotalMinutes < f.M.Gap) continue;
                    if (fromPend) pending.Remove(f.Name);
                    s.Runs++; s.Last = now; dirty = true;   /* the gap counts from the start, so a run that fails at once still waits */
                    due.Add(new[] { f.Name, ev });
                }
                if (dirty) SaveState();
            }
            return due;
        }
        static string EventWhy(Trig t, St s, DateTime now, Sig g)
        {
            Func<string, Ledger.E> Ev = kind => g.Events.FirstOrDefault(z => z.Kind == kind && z.Lv == 2);
            switch (t.Kind)
            {
                case "start": return g.FirstLook ? "AdeeboMeter started" : null;
                case "network": return g.NetChanged ? "the network changed" : null;
                case "vpn": return g.VpnUp ? "a VPN connected" : null;
                case "drop": { var e = Ev("inet"); return e != null ? "the internet dropped" : null; }
                case "wifidrop": { var e = Ev("wifi"); return e != null ? "Wi-Fi dropped" : null; }
                case "router": { var e = Ev("gw"); return e != null ? "the router stopped answering" : null; }
                case "bounce": return g.Bounce ? "the connection kept bouncing" : null;
                case "lag": { var a = g.Spikes.FirstOrDefault(z => z[1] == "game"); return a != null ? a[0] + " had " + a[2] + " lag spike" + (a[2] == "1" ? "" : "s") : null; }
                case "calltrouble": { var a = g.Spikes.FirstOrDefault(z => z[1] == "call"); return a != null ? "the call (" + a[0] + ") had " + a[2] + " lag spike" + (a[2] == "1" ? "" : "s") : null; }
                case "gpumem": return g.GpuMemFull ? "graphics memory was nearly full" : null;
                case "gpuhot": return g.GpuHot ? "the graphics card was held back by heat" : null;
                case "game": { var a = g.Started.FirstOrDefault(z => z[1] == "game"); return a != null ? a[0] + " started" : null; }
                case "call": { var a = g.Started.FirstOrDefault(z => z[1] == "call"); return a != null ? "a call started (" + a[0] + ")" : null; }
                case "app": { var a = g.Started.FirstOrDefault(z => t.Arg.Split(',').Any(n => n.Trim() != "" && z[0].IndexOf(n.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)); return a != null ? a[0] + " started" : null; }
                case "history": { var e = g.Events.FirstOrDefault(z => z.Kind == t.Arg && z.Kind != "flow" && (z.Lv == 1 || z.Lv == 2 || z.Kind == "update"));   /* 21 Dec review: an update is logged as a plain line (level 0) */ return e != null ? "History: " + Draw.Trunc(e.Text ?? t.Arg, 80) : null; }
                case "idle": return g.IdleSec >= t.N * 60 && (s.Last == DateTime.MinValue || (now - s.Last).TotalSeconds > g.IdleSec) ? "the PC was idle " + t.N.ToString(CultureInfo.InvariantCulture) + " min" : null;
                case "disk": return !double.IsNaN(g.DiskFreePct) && g.DiskFreePct < t.N ? "free space " + g.DiskFreePct.ToString("0", CultureInfo.InvariantCulture) + "%" : null;
            }
            return null;
        }

        // ---------------------------------------------------------------- one run's record, and what it keeps
        public sealed class Step { public int N; public string Title = "", Cmd = "", Summary = "", Branch = ""; public int State = -1; public double Secs; public int Times; public bool Inherited; }   /* State: -1 not run, 0 fine, 1 look, 2 problem, 3 error, 4 skipped; Inherited: a Repeat/Each showing what ran inside it (counted there, not again) */
        public sealed class Rec
        {
            public string Flow = "", Why = "", By = "", Blocked = "", Folder = ""; public DateTime Start = DateTime.Now; public double Secs; public int Worst = -1, Exit;
            public List<Step> Steps = new List<Step>(); public string Output = ""; public bool Stopped;
            public int Count(int st) { return Steps.Count(z => z.State == st && !z.Inherited); }   /* QA r3 BUG-38: each step once */
        }
        public static string StateWord(int st) { return st == 0 ? "fine" : st == 1 ? "worth a look" : st == 2 ? "problem" : st == 3 ? "didn't work" : st == 4 ? "skipped" : "not run"; }
        public static string Found(Rec r)
        {
            if (r.Blocked != "") return "not run: " + r.Blocked;
            int p = r.Count(2) + r.Count(3), l = r.Count(1);
            if (p > 0) return p == 1 ? "1 problem" : p.ToString(CultureInfo.InvariantCulture) + " problems";
            if (l > 0) return l == 1 ? "1 worth a look" : l.ToString(CultureInfo.InvariantCulture) + " worth a look";
            if (r.Stopped) return "stopped";
            /* QA r3 BUG-37: the run itself failed with no step to show it (exit 2, nothing recorded) - never "all fine" */
            if (r.Worst >= 2) return "didn't work" + (r.Exit != 0 ? " (exit code " + r.Exit.ToString(CultureInfo.InvariantCulture) + ")" : "");
            if (r.Steps.All(z => z.State == -1 || z.State == 4) && (r.Output.Trim() == "" || r.Steps.Count > 0)) return "nothing to run";   /* 22 Dec (Mika): an empty flow measured nothing */
            return "all fine";
        }
        public static Dictionary<string, object> Json(Rec r)
        {
            return new Dictionary<string, object> {
                { "flow", r.Flow }, { "why", r.Why }, { "by", r.By }, { "started", r.Start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "seconds", Math.Round(r.Secs, 1) },
                { "result", r.Worst < 0 ? "not run" : StateWord(Math.Min(3, r.Worst)) }, { "found", Found(r) }, { "blocked", r.Blocked }, { "stopped", r.Stopped },
                { "steps", r.Steps.Select(s => (object)new Dictionary<string, object> { { "n", (double)s.N }, { "title", s.Title }, { "command", s.Cmd }, { "result", StateWord(s.State) }, { "seconds", Math.Round(s.Secs, 1) }, { "summary", s.Summary }, { "branch", s.Branch }, { "inherited", s.Inherited } }).ToList() } };
        }
        static string H(string s) { return System.Net.WebUtility.HtmlEncode(s ?? ""); }
        public static string Html(Rec r)
        {
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(H(r.Flow)).Append("</title><style>body{font-family:'Segoe UI',system-ui,sans-serif;color:#16191E;background:#F1F3F6;margin:0;padding:28px}main{max-width:820px;margin:auto}");
            sb.Append(".c{background:#fff;border:1px solid #DDE1E7;border-radius:12px;padding:6px 16px;margin:14px 0}.r{display:flex;gap:12px;padding:9px 0;border-top:1px solid #EEF0F3}.r:first-child{border-top:0}.d{width:9px;height:9px;border-radius:5px;margin-top:6px;flex:none}");
            sb.Append(".m{color:#5A6270;font-size:13px}pre{white-space:pre-wrap;font:12px Consolas,monospace;background:#14171C;color:#E6E9ED;padding:14px;border-radius:10px;overflow:auto}</style></head><body><main>");
            sb.Append("<div class=\"m\">AdeeboMeter flow · ").Append(H(r.Start.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))).Append(" · ").Append(H(r.Why)).Append(" · ").Append(r.Secs.ToString("0", CultureInfo.InvariantCulture)).Append(" s</div>");
            sb.Append("<h1 style=\"margin:4px 0\">").Append(H(r.Flow)).Append("</h1><div style=\"font-weight:600\">").Append(H(Found(r))).Append("</div><div class=\"c\">");
            foreach (var s in r.Steps)
            {
                string col = s.State == 0 ? "#157A52" : s.State == 1 ? "#B7791F" : s.State == 2 || s.State == 3 ? "#B3261E" : "#AEB5BF";
                sb.Append("<div class=\"r\"><span class=\"d\" style=\"background:").Append(col).Append("\"></span><div style=\"flex:1\"><b>").Append(H(s.Title)).Append("</b> <span class=\"m\">").Append(H(StateWord(s.State))).Append(s.Secs > 0 ? " · " + s.Secs.ToString("0.0", CultureInfo.InvariantCulture) + " s" : "").Append("</span><div class=\"m\">").Append(H(s.Summary)).Append("</div><div class=\"m\" style=\"font-family:Consolas,monospace\">").Append(H(s.Cmd)).Append("</div></div></div>");
            }
            sb.Append("</div><h3>Output</h3><pre>").Append(H(r.Output.Length > 200000 ? r.Output.Substring(0, 200000) + "\n(cut at 200 KB - output.txt has it all)" : r.Output)).Append("</pre></main></body></html>");
            return sb.ToString();
        }
        static string Csv(Rec r)
        {
            Func<string, string> Q = s => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
            var sb = new StringBuilder("step,title,command,result,seconds,summary\r\n");
            foreach (var s in r.Steps) sb.Append(s.N.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Q(s.Title)).Append(',').Append(Q(s.Cmd)).Append(',').Append(StateWord(s.State)).Append(',').Append(s.Secs.ToString("0.0", CultureInfo.InvariantCulture)).Append(',').Append(Q(s.Summary)).Append("\r\n");
            return sb.ToString();
        }
        // the run's folder: output.txt always, the rest as the flow says (pdf is made by the window, which has the printer)
        public static string Keep(Rec r, Meta m)
        {
            /* QA r3 BUG-35: the run id (the folder's name) is unique across every flow - milliseconds, then -2, -3...; the first 17
               letters stay the start time, so Prune and older ids read as before */
            string stamp = r.Start.ToString("yyyy-MM-dd_HHmmss-fff", CultureInfo.InvariantCulture), fdir = Path.Combine(OutDir, SafeName(r.Flow)), dir;
            lock (keepK)
            {
                Func<string, bool> taken = n => { try { return Directory.Exists(OutDir) && Directory.GetDirectories(OutDir).Any(fd => Directory.Exists(Path.Combine(fd, n))); } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } };
                string id = stamp; for (int i = 2; taken(id) && i < 50; i++) id = stamp + "-" + i.ToString(CultureInfo.InvariantCulture);
                if (taken(id)) id = stamp + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                dir = Path.Combine(fdir, id); Directory.CreateDirectory(dir);
            }
            r.Folder = dir;
            SafeFile.WriteText(Path.Combine(dir, "output.txt"), r.Output ?? "");
            SafeFile.WriteText(Path.Combine(dir, "results.json"), AdeeboMeter.Json.Write(Json(r)));   /* always: the Outputs page and the agents read it */
            if (m.Out.Contains("html")) SafeFile.WriteText(Path.Combine(dir, "report.html"), Html(r));
            if (m.Out.Contains("csv")) SafeFile.WriteText(Path.Combine(dir, "results.csv"), Csv(r));
            /* 21 Dec review: the whole tree is walked at most hourly - between, the size it found plus what each run added */
            long added = 0; try { foreach (var f in Directory.GetFiles(dir)) added += new FileInfo(f).Length; } catch (IOException) { }
            long cap = (long)Math.Max(10, Cfg.FlowCapMb) << 20;
            bool look; lock (pruneK) { if (keptBytes >= 0) keptBytes += added; look = keptBytes < 0 || keptBytes > cap || (DateTime.Now - pruneAt).TotalHours >= 1; }
            if (look)
                try { Prune(DateTime.Now); } catch (IOException e) { Program.Log("flow output: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("flow output: " + e.Message); }
            return dir;
        }
        // 90 days (Settings), then the oldest runs until the folder fits its cap
        static readonly object keepK = new object(), pruneK = new object(); static DateTime pruneAt = DateTime.MinValue; static long keptBytes = -1;   /* the last full look: when, and the size it left (-1 unknown) */
        public static int Prune(DateTime now)
        {
            if (Cfg.Unread) return 0;   /* how long and how much to keep isn't known (ClockGuard.MayDelete) */
            if (!Directory.Exists(OutDir)) { lock (pruneK) { pruneAt = DateTime.Now; keptBytes = 0; } return 0; } int gone = 0; var cut = ClockGuard.Cut(now.AddDays(-Math.Max(1, Cfg.FlowKeepDays)));
            var runs = new List<Tuple<DateTime, string, long>>();
            foreach (var fd in Directory.GetDirectories(OutDir))
                foreach (var rd in Directory.GetDirectories(fd))
                {
                    DateTime t; string nm = Path.GetFileName(rd); if (nm.Length < 17 || !DateTime.TryParseExact(nm.Substring(0, 17), "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                    long sz = 0; foreach (var f in Directory.GetFiles(rd)) { try { sz += new FileInfo(f).Length; } catch (IOException) { } }
                    runs.Add(Tuple.Create(t, rd, sz));
                }
            long cap = (long)Math.Max(10, Cfg.FlowCapMb) << 20, total = runs.Sum(z => z.Item3);
            foreach (var r in runs.OrderBy(z => z.Item1))
            {
                if (r.Item1 >= cut && total <= cap) break;
                try { Directory.Delete(r.Item2, true); gone++; total -= r.Item3; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            foreach (var fd in Directory.GetDirectories(OutDir)) try { if (!Directory.EnumerateFileSystemEntries(fd).Any()) Directory.Delete(fd); } catch (IOException) { }
            lock (pruneK) { pruneAt = DateTime.Now; keptBytes = total; }
            return gone;
        }
        public static long OutBytes() { try { return Directory.Exists(OutDir) ? new DirectoryInfo(OutDir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0; } catch (IOException) { return 0; } catch (UnauthorizedAccessException) { return 0; } }

        // the kept runs, newest first: {folder, the parsed results.json}
        public sealed class Kept { public string Folder = "", Flow = "", Found = "", Why = "", By = ""; public DateTime Start; public double Secs; public int Worst = -1; public Dictionary<string, object> J; }
        public static List<Kept> Runs(string flow, int max)
        {
            var l = new List<Kept>(); var dirs = new List<string>();
            foreach (var fd in FlowDirs(flow)) { try { dirs.AddRange(Directory.GetDirectories(fd)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            foreach (var rd in dirs.OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Take(Math.Max(1, max) * 3)) { var kk = ReadKept(rd); if (kk != null) l.Add(kk); }
            return l.OrderByDescending(z => z.Start).Take(max).ToList();
        }
        // the flows' output folders (one flow's, or all)
        static string[] FlowDirs(string flow)
        {
            try { if (!Directory.Exists(OutDir)) return new string[0]; return flow == null ? Directory.GetDirectories(OutDir) : new[] { Path.Combine(OutDir, SafeName(flow)) }.Where(Directory.Exists).ToArray(); }
            catch (IOException) { return new string[0]; } catch (UnauthorizedAccessException) { return new string[0]; }
        }
        // one kept run's folder read; null when it has no readable results.json (QA r3 BUG-36: one bad file hides only itself)
        static Kept ReadKept(string rd)
        {
            try
            {
                string jf = Path.Combine(rd, "results.json"); if (!File.Exists(jf)) return null;
                var j = AdeeboMeter.Json.Parse(File.ReadAllText(jf)) as Dictionary<string, object>; if (j == null) return null;
                Func<string, string> S = key => { object v; return j.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; };
                DateTime t; DateTime.TryParseExact(S("started"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
                double secs; double.TryParse(S("seconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out secs);
                string res = S("result"); int w = res == "fine" ? 0 : res == "worth a look" ? 1 : res == "problem" || res == "didn't work" ? 2 : -1;
                return new Kept { Folder = rd, Flow = S("flow"), Found = S("found"), Why = S("why"), By = S("by"), Start = t, Secs = secs, Worst = w, J = j };
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
        }
        // QA r3 BUG-34/35: one run by its id, straight from its folder (however old) - every flow's with that id when no flow is named
        public static List<Kept> RunById(string flow, string id)
        {
            var l = new List<Kept>(); if (!Regex.IsMatch(id ?? "", @"^[A-Za-z0-9_-]{1,80}$")) return l;
            foreach (var fd in FlowDirs(flow)) { string rd = Path.Combine(fd, id); bool has; try { has = Directory.Exists(rd); } catch (Exception e) { if (e is OutOfMemoryException) throw; has = false; } if (!has) continue; var kk = ReadKept(rd); if (kk != null) l.Add(kk); }
            return l;
        }

        // ---------------------------------------------------------------- the agents' and the Terminal's questions (am flow_list ...)
        public static readonly string[] Tools = { "flow_list", "flow_results", "flow_run", "flow_propose" };
        // set by AppCtx: start a flow by name for an assistant (null: not started - why), off the window's thread
        public static Func<string, string, string> Starter;
        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a, string who)
        {
            switch (tool)
            {
                case "flow_list":
                    {
                        var rows = List().Select(f => (object)new Dictionary<string, object> { { "name", f.Name }, { "when", f.M.When }, { "when_words", f.T.Say() }, { "on", f.M.On }, { "proposed_by", f.M.By },
                            { "keeps", string.Join(",", f.M.Out) }, { "last_run", f.S == null || f.S.Last == DateTime.MinValue ? "" : f.S.Last.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "last_result", f.S == null ? "" : f.S.Said },
                            { "next_run", !f.M.On ? "off - doesn't run by itself" : f.Next == DateTime.MinValue ? (f.T.Kind == "manual" ? "when asked" : "on its event") : f.Next.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "running", IsRunning(f.Name) } }).ToList();
                        return Tuple.Create(true, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "flows", rows }, { "ready_made", Ready.Select(r => (object)new Dictionary<string, object> { { "name", r[0] }, { "when", r[1] }, { "what", r[2] } }).ToList() }, { "kept_days", (double)Cfg.FlowKeepDays }, { "note", "A flow is a Terminal script in /data/flows. flow_run starts one; flow_results reads what it found." } }));
                    }
                case "flow_results":
                    {
                        string flow = Memory.Str(a, "flow"); string id = Memory.Str(a, "run"); int n = (int)Math.Max(1, Math.Min(100, Memory.Num(a, "runs", 10)));
                        if (id != "")
                        {
                            var hits = RunById(flow == "" ? null : flow, id);
                            if (hits.Count == 0) return Tuple.Create(false, "No kept run " + id + (flow != "" ? " of " + flow : "") + ".");
                            if (hits.Count > 1) return Tuple.Create(false, "Run " + id + " is kept for more than one flow (" + string.Join(", ", hits.Select(z => Path.GetFileName(Path.GetDirectoryName(z.Folder)))) + ") - ask again with flow=<name>.");
                            var one = hits[0];
                            var d = new Dictionary<string, object>(one.J); string of = Path.Combine(one.Folder, "output.txt");
                            try { string o = File.Exists(of) ? File.ReadAllText(of) : ""; d["output"] = o.Length > 30000 ? o.Substring(0, 30000) + "\n(cut)" : o; } catch (IOException) { }
                            d["run"] = id; return Tuple.Create(true, AdeeboMeter.Json.Write(d));
                        }
                        var runs = Runs(flow == "" ? null : flow, n);
                        return Tuple.Create(true, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "runs", runs.Select(z => (object)new Dictionary<string, object> { { "run", Path.GetFileName(z.Folder) }, { "flow", z.Flow }, { "started", z.Start.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "why", z.Why }, { "found", z.Found }, { "seconds", Math.Round(z.Secs, 1) } }).ToList() }, { "note", runs.Count == 0 ? "No kept runs" + (flow != "" ? " of " + flow : "") + "." : "Ask again with run=<run> (and flow=) for one run's steps and output." } }));
                    }
                case "flow_run":
                    {
                        string name = Memory.Str(a, "flow"); if (name == "") return Tuple.Create(false, "Give flow: its name, e.g. flow=morning-health (flow_list lists them).");
                        name = Path.GetFileNameWithoutExtension(FileOf(name));   /* 22 Dec (security review): one name for the look and the start - "my flow" was looked at and my-flow started */
                        Meta m; string why; if (Read(name, out m, out why) == null) return Tuple.Create(false, why);
                        if (!m.On && m.By != "") return Tuple.Create(false, "This flow was proposed by " + m.By + " and waits for the person to turn it on.");
                        if (Starter == null) return Tuple.Create(false, "Flows can't run right now - AdeeboMeter is starting or closing.");
                        string said = Starter(name, who ?? "an assistant");
                        return said == null ? Tuple.Create(true, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "started", true }, { "flow", name }, { "note", "Running. Ask flow_results with flow=" + name + " in a minute or two." } })) : Tuple.Create(false, said);
                    }
                case "flow_propose":
                    {
                        string rawName = Memory.Str(a, "name"), name = SafeName(rawName), script = Memory.Str(a, "script"), when = Memory.Str(a, "when"), ready = Memory.Str(a, "ready");
                        /* 21 Dec (MCP audit): ready=<id> saves a copy of a ready-made flow - its script and its when unless given - still off, still by the agent */
                        if (ready != "")
                        {
                            var r = Ready.FirstOrDefault(z => z[0].Equals(ready.Trim(), StringComparison.OrdinalIgnoreCase));
                            if (r == null) return Tuple.Create(false, "No ready-made flow called " + ready + " - one of: " + string.Join(", ", Ready.Select(z => z[0])) + ".");
                            if (script.Trim() == "") script = r[3];
                            if (when == "") when = r[1];
                            if (rawName.Trim() == "") name = FreeName(r[0]);
                        }
                        /* QA r3 BUG-32: a script of its own needs a name (it became "my-flow"); a ready-made copy keeps its own name */
                        if ((ready == "" || rawName.Trim() != "") && !Regex.IsMatch(rawName, "[A-Za-z0-9]")) return Tuple.Create(false, "Give name: the flow's name in letters A-Z, digits, - or _ (e.g. name=evening-check) - or ready=<a ready-made flow from flow_list>.");
                        if (script.Trim() == "" || script.Length > 64 * 1024) return Tuple.Create(false, "Give script: the flow's Terminal lines (at most 64 KB), and name - or ready=<a ready-made flow from flow_list>; when is optional (e.g. daily 08:00, weekly mon 07:30, every 60, vpn, lag, history inet).");
                        var t = when == "" ? new Trig() : Trig.Parse(when); if (t == null) return Tuple.Create(false, "when isn't one AdeeboMeter knows: manual; daily 08:00, weekly mon,fri 17:00, every 60 (minutes, 5 or more); drop, wifidrop, router, bounce, lag, calltrouble, gpumem, gpuhot, vpn, network, game, call, app NAME, start, history KIND (inet, wifi, gw, dns, security, startup, app, update), idle 20, disk 10.");
                        if (File.Exists(FileOf(name))) { Meta old; string w2; Read(name, out old, out w2); if (old.By == "" || old.On) return Tuple.Create(false, "The person already has a flow called " + name + (old.On ? " and it is on" : "") + " - pick another name."); }
                        Meta ignore; string body = Split(script, out ignore);
                        if (!Runnable(body)) return Tuple.Create(false, "The script has nothing to run - only # notes or # @ header lines. Give the Terminal lines the flow runs (e.g. ping 1.1.1.1 10).");   /* QA r3 BUG-33 */
                        string agent = Regex.Replace(who ?? "an assistant", @"[^\w .@-]", "").Trim(); if (agent == "") agent = "an assistant";
                        Save(name, new Meta { When = t.Text(), On = false, By = agent }, body);
                        if (!Testing) try { Notes.Log("flow", 0, agent + " proposed a flow: " + name, "It waits, off, in Terminal › Flow until you look at it and turn it on.", "flows"); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                        return Tuple.Create(true, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "saved", true }, { "flow", name }, { "on", false }, { "when", t.Text() }, { "note", "Saved off. The person sees it in Flow and decides; it runs on its own only after they turn it on." } }));
                    }
            }
            return Tuple.Create(false, "unknown flow question");
        }
    }
}
