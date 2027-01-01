// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask (8 Dec 2026, Adeeb: "it needs to do one job better"): a question in your own words, answered from what AdeeboMeter
// is measuring right now. One job - what's wrong, and where - not a chat.
//   1. Understand: a small meaning model built from knowledge/ask.txt (example questions per problem, words that mean the
//      same). Each question becomes weighted words, word pairs and letter triples (a typo still lands); the closest example
//      wins. English only - a question in another language is told so plainly, never guessed at.
//   2. Answer: rules over numbers the Monitor already has (router, internet, DNS, loss, jitter, CPU, memory) and the normal
//      this network has taught Baseline. Nothing is sent, nothing new is measured, no model runs in the background.
//   3. Act: one or two next steps, routed by FullView.FixGo (the case that runs the right checks, or the tool).
// The model is built the first time someone asks (a few KB) and kept; answering is a few microseconds.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class Ask
    {
        // 17 Dec (T30-3): 3 is "not measured" - never told as a warning; only 1 and 2 are problems
        static bool Bad(int lv) { return lv == 1 || lv == 2; }
        public sealed class Fact { public string Name = "", Icon = "", Value = "", Usual = ""; public int Lv = 3; public float Frac; }
        public sealed class Reply
        {
            public string Intent = "", Title = "", Sub = ""; public int Lv = 3;
            public readonly List<Fact> Facts = new List<Fact>();
            public readonly List<string[]> Acts = new List<string[]>();   /* { label, FixGo route } - the first is the main one */
        }
        public sealed class Guess
        {
            public string Intent = "", Next = ""; public double Score, Second, Known = 1;
            public bool English { get { return Known >= 0.5; } }
            public bool Off;   /* hunt 19 H1-7: the problem is said not to be there ("not slow any more"), or it asks who/which - never a sure answer */
            public bool Sure { get { return Intent != "" && English && !Off && Score >= 0.5 && Score - Second >= 0.12; } }
        }

        // ---------- the meaning model
        internal sealed class Model
        {
            public readonly Dictionary<string, string> Syn = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> Idf = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly List<KeyValuePair<string, Dictionary<string, double>>> Ex = new List<KeyValuePair<string, Dictionary<string, double>>>();
            public readonly HashSet<string> Vocab = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Topics = new HashSet<string>(StringComparer.Ordinal);   /* "=? id": a question about the app (Ask answers it), not a problem */
            public double Unknown;
        }
        static Model model; static readonly object k = new object();
        static readonly HashSet<string> Stop = new HashSet<string>(("a an the my our your is are am was were be been it its this that i i'm im me we you to of and or so very really just too in on " +
            "at for with from by why what whats what's how does do did doesnt doesn't can could would should will keep keeps keeping kept all always again get gets getting " +
            "got any some there here then than when today now right please help problem problems issue issues super much tonight lately anymore").Split(' '), StringComparer.Ordinal);
        static readonly string[] Suffixes = { "ing", "ed", "es", "s", "ly" };

        internal static string Stem(string w)
        {
            foreach (var suf in Suffixes)
                if (w.Length > suf.Length + 2 && w.EndsWith(suf, StringComparison.Ordinal))
                {
                    // 19 Dec (21270582): "es" only after s, x, z, ch, sh (boxes, switches) - "games" is game + s, not "gam"
                    if (suf == "es" && !System.Text.RegularExpressions.Regex.IsMatch(w, "(s|x|z|ch|sh)es$")) continue;
                    w = w.Substring(0, w.Length - suf.Length); break;
                }
            if (w.Length > 3 && w[w.Length - 1] == w[w.Length - 2] && w[w.Length - 1] != 'l' && w[w.Length - 1] != 's') w = w.Substring(0, w.Length - 1);   /* "lagg" -> "lag" */
            return w;
        }
        static List<string> Words(string text, Dictionary<string, string> syn)
        {
            var sb = new StringBuilder();
            // 19 Dec: "wi-fi" and "e-mail" are one word; "isn't" is "is not"; "it's" is "it"; a number on its own says nothing about the question
            string t0 = System.Text.RegularExpressions.Regex.Replace((text ?? "").ToLowerInvariant().Replace('\u2019', '\''), "(?<=[a-z])-(?=[a-z])", "");
            t0 = System.Text.RegularExpressions.Regex.Replace(t0, "\\b(can|won)'t\\b", m0 => m0.Groups[1].Value == "can" ? "can not" : "will not");
            t0 = System.Text.RegularExpressions.Regex.Replace(t0, "n't\\b", " not");
            t0 = System.Text.RegularExpressions.Regex.Replace(t0, "'(s|re|ve|ll|d|m)\\b", "");
            foreach (char c in t0)
                sb.Append((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '\'' ? c : ' ');
            var outp = new List<string>();
            foreach (var w0 in sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string w = w0.Trim('\''); if (w == "" || Stop.Contains(w) || w.All(char.IsDigit)) continue;
                string c, st = Stem(w);
                outp.Add(syn.TryGetValue(w, out c) || syn.TryGetValue(st, out c) ? c : st);
            }
            return outp;
        }
        static Dictionary<string, double> Feats(List<string> ws)
        {
            var f = new Dictionary<string, double>(StringComparer.Ordinal);
            Action<string, double> add = (key, v) => { double o; f.TryGetValue(key, out o); f[key] = o + v; };
            foreach (var t in ws)
            {
                add("w:" + t, 1.0);
                string s = "^" + t + "$"; for (int i = 0; i + 3 <= s.Length; i++) add("c:" + s.Substring(i, 3), 0.2);   /* letter triples: "netflx" still meets "netflix" */
            }
            for (int i = 0; i + 1 < ws.Count; i++) add("b:" + ws[i] + "_" + ws[i + 1], 0.6);
            return f;
        }
        static Dictionary<string, double> Vec(Model m, Dictionary<string, double> f)
        {
            var v = new Dictionary<string, double>(f.Count, StringComparer.Ordinal); double n = 0;
            foreach (var kv in f) { double idf; if (!m.Idf.TryGetValue(kv.Key, out idf)) idf = m.Unknown; double x = kv.Value * idf; v[kv.Key] = x; n += x * x; }
            n = Math.Sqrt(n); if (n <= 0) return v;
            foreach (var key in v.Keys.ToList()) v[key] /= n;
            return v;
        }
        internal static int Examples { get { var m = Load(); return m.Ex.Count(e => !m.Topics.Contains(e.Key)); } }   /* the problems' examples (MindBot gets these) */
        // 21 Dec (Ask: flows, the new pages, connecting an assistant): a question about the app itself - never measured, never
        // a problem for MindBot, and Ctrl+K with Ask off leaves it to the search
        internal static bool IsTopic(string intent) { return !string.IsNullOrEmpty(intent) && Load().Topics.Contains(intent); }
        // which app question it is, or null: the same reading as Understand, without the problem-only "said not to be there"
        // rule ("which flows are on", "list my flows" are fine questions here)
        internal static Guess Topic(string question)
        {
            var g = Understand(question);
            return IsTopic(g.Intent) && g.English && g.Score >= 0.45 && g.Score - g.Second >= 0.1 ? g : null;
        }
        static Model Load()
        {
            lock (k) { if (model == null) { model = Build(Knowledge.RawText("ask")); if (model.Ex.Count == 0) Program.Log("ask: no examples in the built-in ask list - Ctrl+K questions can't be understood"); } return model; }   /* ask.txt is inside the exe: it can't change while it runs */
        }
        internal static void Reset(string text) { lock (k) model = text == null ? null : Build(text); }   /* the self-test's own model, then back */
        internal static Model Build(string text)
        {
            var m = new Model(); string cur = null; var raw = new List<KeyValuePair<string, string>>();
            foreach (var l0 in (text ?? "").Split('\n'))
            {
                string l = l0.Trim(); if (l == "" || l.StartsWith("#", StringComparison.Ordinal)) continue;
                if (l.StartsWith("~", StringComparison.Ordinal))
                {
                    int c = l.IndexOf(':'); if (c < 0) continue; string canon = l.Substring(1, c - 1).Trim();
                    m.Syn[Stem(canon)] = canon;
                    foreach (var w in l.Substring(c + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) { m.Syn[w] = canon; m.Syn[Stem(w)] = canon; }
                    continue;
                }
                if (l.StartsWith("==", StringComparison.Ordinal)) { cur = l.Substring(2).Trim(); continue; }
                if (l.StartsWith("=?", StringComparison.Ordinal)) { cur = l.Substring(2).Trim(); m.Topics.Add(cur); continue; }
                if (cur != null) raw.Add(new KeyValuePair<string, string>(cur, l));
            }
            var feats = raw.Select(r => new KeyValuePair<string, Dictionary<string, double>>(r.Key, Feats(Words(r.Value, m.Syn)))).ToList();
            var df = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var f in feats) foreach (var key in f.Value.Keys) { int o; df.TryGetValue(key, out o); df[key] = o + 1; }
            int n = Math.Max(1, feats.Count);
            foreach (var kv in df) { m.Idf[kv.Key] = Math.Log(1 + (double)n / kv.Value); if (kv.Key.StartsWith("w:", StringComparison.Ordinal)) m.Vocab.Add(kv.Key.Substring(2)); }
            m.Unknown = Math.Log(1 + n) * 0.25;   /* a word no example has counts a little: it pulls the score down, it doesn't sink it */
            foreach (var f in feats) m.Ex.Add(new KeyValuePair<string, Dictionary<string, double>>(f.Key, Vec(m, f.Value)));
            return m;
        }

        // the problems and their example sentences, as data for MindBot (Host.problems, MindBot issue #5): MindBot reads the
        // question against them and says which one it is, so AdeeboMeter does not read the sentence again
        internal static List<KeyValuePair<string, List<string>>> Problems()
        {
            var outp = new List<KeyValuePair<string, List<string>>>(); List<string> cur = null;
            foreach (var l0 in (Knowledge.RawText("ask") ?? "").Split('\n'))
            {
                string l = l0.Trim(); if (l == "" || l.StartsWith("#", StringComparison.Ordinal) || l.StartsWith("~", StringComparison.Ordinal)) continue;
                if (l.StartsWith("==", StringComparison.Ordinal)) { cur = new List<string>(); outp.Add(new KeyValuePair<string, List<string>>(l.Substring(2).Trim(), cur)); continue; }
                if (l.StartsWith("=?", StringComparison.Ordinal)) { cur = null; continue; }   /* the app's own questions are not problems */
                if (cur != null) cur.Add(l);
            }
            return outp;
        }
        // a problem MindBot already read (ctx.kind from Host.problems): the Guess the answer rules take, no second reading
        public static Guess Given(string intent, bool sure)
        {
            var g = new Guess(); if (string.IsNullOrEmpty(intent) || !Problems().Any(p => p.Key == intent)) return g;
            g.Intent = intent; g.Score = sure ? 1 : 0.4; g.Second = 0; g.Known = 1; return g;
        }

        // which problem a question is about (Intent "" = none). Known: the share of its words the model knows - under half
        // and it's taken for another language
        public static Guess Understand(string question) { return Understand(question, Load()); }
        internal static Guess Understand(string question, Model m)   /* m: the problems' own examples, or AskDo's wider list */
        {
            var g = new Guess();
            if (question != null && question.Length > 300) { g.Known = 0.5; return g; }   /* 19 Dec (H1-22): a pasted paragraph is a search, not a question - no typo hunt per word on the window's thread */
            if (NonLatin(question)) { g.Known = 0; return g; }
            var ws = Words(question, m.Syn);
            if (ws.Count == 0 || m.Ex.Count == 0) return g;
            g.Off = Denied(question);
            int known = 0;
            for (int i = 0; i < ws.Count; i++)
            {
                if (m.Vocab.Contains(ws[i])) { known++; continue; }
                string fix = Typo(m, ws[i]); if (fix != null) { ws[i] = fix; known++; }   /* "netflx" -> video, "bufering" -> buffer */
            }
            g.Known = (double)known / ws.Count;
            var q = Vec(m, Feats(ws)); var best = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var ex in m.Ex)
            {
                double s = 0; foreach (var kv in q) { double x; if (ex.Value.TryGetValue(kv.Key, out x)) s += kv.Value * x; }
                double o; if (!best.TryGetValue(ex.Key, out o) || s > o) best[ex.Key] = s;
            }
            var top = best.OrderByDescending(kv => kv.Value).Take(2).ToList();
            if (top.Count == 0 || top[0].Value <= 0) return g;
            g.Intent = top[0].Key; g.Score = top[0].Value; g.Second = top.Count > 1 ? top[1].Value : 0; g.Next = top.Count > 1 ? top[1].Key : "";
            return g;
        }
        // a sentence with a word none of the examples has ("sam", "capital", "wife"), or with none that says what it is about ("what did i tell you")
        internal static bool Strange(string text, Model m) { var ws = Words(text, m.Syn); return ws.Count == 0 || ws.Any(w => !m.Vocab.Contains(w)); }
        // hunt 19 H1-7: "my internet is not slow", "wifi isn't dropping any more", "who is on my network", "which apps use the internet" -
        // a negation right before a symptom (but "not working", "won't load" are the problem itself), or a who/which/list question
        // (the same reading is MindBot issue #4, so AdeeboAsk and the other apps get it from the shared engine; this stays until Ctrl+K moves onto MindBot)
        static readonly HashSet<string> Nots = new HashSet<string>("not no never isnt isn't arent aren't wasnt wasn't doesnt doesn't dont don't wont won't cant can't cannot nolonger".Split(' '), StringComparer.Ordinal);
        static readonly string[] Symptoms = { "slow", "down", "drop", "lag", "laggy", "buffer", "freez", "froze", "broken", "disconnect", "crash", "stutter", "choppy", "jitter" };
        internal static bool Denied(string q)
        {
            var t = Regex.Split((q ?? "").ToLowerInvariant().Replace('\u2019', '\'').Replace("no longer", "nolonger"), @"[^a-z']+").Where(w => w != "").ToList();
            if (t.Count > 0 && (t[0] == "who" || t[0] == "which" || t[0] == "list" || (t[0] == "what" && t.Count > 1 && (t[1] == "apps" || t[1] == "devices" || t[1] == "programs")))) return true;
            for (int i = 0; i < t.Count; i++)
            {
                if (!Nots.Contains(t[i])) continue;
                for (int j = i + 1; j < t.Count && j <= i + 3; j++)
                {
                    string w = t[j]; if (w == "be" || w == "being" || w == "really" || w == "very" || w == "as" || w == "so" || w == "that" || w == "too") continue;
                    if (w == "down" || Symptoms.Any(x => x != "down" && w.StartsWith(x, StringComparison.Ordinal))) return true;   /* "can't download" is a problem */
                    break;
                }
            }
            return false;
        }
        // a word one letter off a word the model knows (two for long words) - the known word, or null
        static string Nm(string p) { string n = System.IO.Path.GetFileName((p ?? "").TrimEnd('\\')); return n != "" ? n : p ?? ""; }   /* a folder's name; a drive root is itself (C:\ had no name) - 20 Dec */
        static string Typo(Model m, string w)
        {
            if (w.Length < 4 || w.All(char.IsDigit)) return null;
            int lim = w.Length >= 7 ? 2 : 1; string best = null; int bd = lim + 1;
            foreach (var v in m.Vocab.Concat(m.Syn.Keys))
            {
                if (Math.Abs(v.Length - w.Length) > lim || v.Length == 0 || v[0] != w[0]) continue;   /* 20 Dec: only words with its first letter compete - a closer one with another letter hid the right one */
                int d = FullView.EditDist(w, v, lim + 1); if (d < bd) { bd = d; best = v; }
            }
            if (best == null || best[0] != w[0]) return null;   /* hunt 19 H1-7: a typo keeps its first letter - "restart" is not "start" */
            string c; return m.Syn.TryGetValue(best, out c) ? c : best;
        }
        // more letters from another script than a-z: Arabic, Bengali, Chinese...
        static bool NonLatin(string q)
        {
            int latin = 0, other = 0;
            foreach (char c in q ?? "") { if (!char.IsLetter(c)) continue; if (c < 128) latin++; else other++; }
            return other > latin;
        }

        // ---------- the answer: rules over the numbers already measured
        // usualGw / usualNet: what this network is normally like (NaN while Baseline is still learning); dropsToday: the times
        // the internet went quiet today
        public static Reply Answer(string intent, Snap s, double usualGw, double usualNet, int dropsToday, bool yesterday = false)
        {
            var r = new Reply { Intent = intent ?? "" };
            if (r.Intent == "disk") return DiskAnswer(r);   /* 14 Dec: from the weekly drive check - no network needed */
            if (s == null || s.Offline)
            {
                bool noAddr = s != null && s.Sit != null && s.Sit.Has(Situation.Kind.NoAddress);
                r.Lv = s == null ? 3 : 2; r.Title = s == null ? "Still starting - ask again in a few seconds" : noAddr ? "Connected, but the router gave this PC no address" : "This PC has no network right now";
                r.Sub = s == null ? "" : noAddr ? "Reconnect first; if that doesn't help, restart the router" : "Wi-Fi off, cable out or airplane mode - nothing past this PC can answer";
                r.Acts.Add(new[] { "Find where it breaks", "guide:whats" }); return r;
            }
            bool kg = !double.IsNaN(usualGw), kn = !double.IsNaN(usualNet);   /* the same "slower than usual" line Baseline draws */
            // hunt 19 H1-8: the steady values (middle of the last five, loss over 30) when there are any - one spike is not the answer
            double gwV = Steady(s.GwSteady, s.GwMs), netV = Steady(s.PingSteady, s.Ping), dnsV = Steady(s.DnsSteady, s.DnsMs), cpuV = Steady(s.CpuSteady, s.Cpu), lossV = Steady(s.LossSteady, s.LossPct);
            Fact router = Ms("Router", "wifi", gwV, usualGw, 100, kg ? Math.Max(usualGw * 2.5, usualGw + 15) : 30, kg ? Math.Max(60, usualGw * 4) : 60, s.Path.Length > 1 ? s.Path[1] : 3);
            Fact inet = Ms("Internet", "world", netV, usualNet, 300, kn ? Math.Max(usualNet * 2.5, usualNet + 40) : 100, kn ? Math.Max(250, usualNet * 4) : 250, s.Path.Length > 4 ? s.Path[4] : 3);
            Fact dns = Ms("Names (DNS)", "dest", dnsV, double.NaN, 1000, 300, 800, s.Path.Length > 3 ? s.Path[3] : 3);
            Fact loss = Pct("Loss", "traffic", lossV, 10, 1, 5);
            Fact jit = Ms("Jitter", "speed", s.Jitter, double.NaN, 100, 30, 60, 3);
            Fact cpu = Pct("CPU", "cpu", cpuV, 100, 80, 92);
            Fact mem = Pct("Memory", "cpu", s.Mem, 100, 80.5, 95);   /* 19 Dec: amber above 80%, as on the rest of the app (Monitor.MemLevel) */
            // 22 Dec (the true cause): Home's own judgement when there is one, else the same rules over these numbers - Ask only words it
            var sit = s.Sit ?? Situation.Judge(Numbers(s, gwV, netV, dnsV, cpuV, lossV, usualGw, usualNet)); if (s.Sit == null) foreach (var lf in sit.Found) if (lf.Sent == 200) { lf.Lost /= 2; lf.Sent = 100; }   /* said as the percentage it is */
            router.Lv = sit.NoRouter || double.IsNaN(gwV) && sit.Of(Situation.Part.Link) == 0 ? 3 : sit.Of(Situation.Part.Link); cpu.Lv = double.IsNaN(cpuV) ? 3 : LvOf(sit, Situation.Kind.Cpu); mem.Lv = double.IsNaN(s.Mem) ? 3 : LvOf(sit, Situation.Kind.Memory);
            var lossF = sit.Get(Situation.Kind.Loss) ?? sit.Get(Situation.Kind.LinkLoss); loss.Lv = sit.NoNet || double.IsNaN(lossV) ? 3 : lossF != null ? lossF.Lv : 0; if (lossF != null) loss.Value = lossF.Lost + " of " + lossF.Sent + (lossF.Late > 0 ? " lost or a second late" : "");
            var upF = sit.Get(Situation.Kind.Upload) ?? sit.Get(Situation.Kind.Download); int lineLv = Math.Max(LvOf(sit, Situation.Kind.Slow), upF != null ? upF.Lv : 0); inet.Lv = sit.NoWayOut && sit.Of(Situation.Part.Line) == 2 ? 2 : sit.NoNet || double.IsNaN(netV) ? 3 : lineLv; if (sit.NoWayOut && double.IsNaN(netV)) inet.Value = "no answer";
            dns.Lv = sit.NoNames ? 3 : sit.Of(Situation.Part.Names); if (sit.Has(Situation.Kind.NamesDown)) dns.Value = "no answer";
            bool waiting = s.Waiting && sit.Top == null && double.IsNaN(s.GwMs) && double.IsNaN(s.Ping);
            string id = r.Intent;
            if (waiting)
            {
                r.Lv = 3; r.Title = "Still measuring - ask again in a few seconds"; r.Facts.AddRange(new[] { router, inet, dns });
                r.Acts.Add(new[] { "What's wrong?", CaseOf(id) }); return r;
            }
            if (id == "pc")
            {
                var disk = Pct("Disk busy", "cpu", WinDisk(s), 100, 80, 98);   /* hunt 19 H1-6: a disk pinned at 100% is red */ if (s.Sit != null && disk.Lv != 3) disk.Lv = 0;   /* Home's judgement is the one that counts: what it found is put on below */
                r.Facts.AddRange(new[] { cpu, mem, disk });
                var room = DriveRoom();   /* 14 Dec: a nearly full drive slows a PC too (updates, the page file, temp files) */
                if (room != null) r.Facts.Add(room);
                var who = Culprit.Of(s); string whoSay = who.K == Culprit.Kind.None ? "No single program stands out" : !who.Named ? "" : (who.K == Culprit.Kind.Windows ? "The biggest part is " : "Busiest app: ") + who.Name + " (" + who.App.Cpu.ToString("0", CultureInfo.InvariantCulture) + "%)";   /* 21 Dec: the same pick as the headline */
                var df = sit.Get(Situation.Kind.Disk); if (df != null) { disk.Lv = Math.Max(disk.Lv == 3 ? 0 : disk.Lv, df.Lv); if (!double.IsNaN(df.Pct)) disk.Value = N0(df.Pct) + "%"; }
                var pcTop = sit.Worst(Situation.Part.Pc);
                if (pcTop != null && pcTop.Lv == 2) PcSay(r, pcTop, whoSay);
                else if (disk.Lv == 2) Say(r, 2, "Your disk is flat out", "Everything that reads or writes waits on it - see what's using it");
                else if (room != null && room.Lv == 2) Say(r, 2, "Your drive is nearly full", "Windows needs free space for updates, the page file and temp files - see what fills it");
                else if (pcTop != null && pcTop.K != Situation.Kind.Cpu && pcTop.K != Situation.Kind.Memory) PcSay(r, pcTop, whoSay);
                else if (cpu.Lv == 1 || mem.Lv == 1 || disk.Lv == 1) Say(r, 1, "Your PC is busy, not stuck", whoSay);
                else
                {
                    /* 19 Dec (T17-4): the kept PC Care answers count too - Home and PC Care lead with them, Ask mustn't say all is well beside them */
                    SectionSay.Tile kept = null;
                    try { kept = SectionSay.PcTiles(t => ToolMemory.Latest(t, 7 * 1440)).Where(t => t.Known && !t.Info && t.Lv == 2).FirstOrDefault(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                    if (kept != null) { Say(r, 1, "Right now it has room - but a recent check found a problem", kept.Title + ": " + kept.Line); r.Acts.Add(new[] { "Open Health", "care" }); }
                    else if (cpu.Lv == 3 || mem.Lv == 3 || disk.Lv == 3) Say(r, 3, "Can't call it fine yet - some of it isn't measured", "Not measured: " + string.Join(", ", new[] { cpu, mem, disk }.Where(f => f.Lv == 3).Select(f => f.Name.ToLowerInvariant())));   /* 19 Dec (T45-1) */
                    else Say(r, 0, "Your PC has room to spare right now", "Processor, memory and disk all have headroom");
                }
                r.Acts.Add(new[] { "What's wrong?", CaseOf(id) }); r.Acts.Add(new[] { "See what's using it", "procs" });
                if (room != null && Bad(room.Lv)) r.Acts.Add(new[] { "Open My storage", "storage" });
                return r;
            }
            var top = sit.Top; bool lineNow = top != null && (sit.NoWayOut || lossF != null || top.K == Situation.Kind.NamesDown || top.K == Situation.Kind.SignIn);
            if (id == "drops" && (yesterday || dropsToday > 0 || !lineNow))   /* a dead or losing line right now is the answer, whatever the log says */
            {
                string when = yesterday ? "yesterday" : "today";
                bool blind = dropsToday == 0 && !yesterday && sit.NoNet && !sit.NoWayOut;   /* nothing watched: no drops seen isn't no drops */
                var d = new Fact { Name = "Went quiet " + when, Icon = "wifioff", Value = dropsToday.ToString(CultureInfo.InvariantCulture) + (dropsToday == 1 ? " time" : " times"), Lv = dropsToday >= 3 ? 2 : dropsToday >= 1 ? 1 : 0, Frac = Math.Min(1f, dropsToday / 6f) };
                r.Facts.AddRange(new[] { d, router, loss });
                if (dropsToday > 0) Say(r, d.Lv, "The internet went quiet " + d.Value + " " + when, router.Lv == 2 ? "and the link to your router is slow now - start with the Wi-Fi" : "Each one is in the outage log, with how long it lasted");
                else if (router.Lv == 2) Say(r, 2, "No drops " + when + ", but the link to your router is slow now", "Weak Wi-Fi drops first - check the signal");
                else if (yesterday) Say(r, 0, "No drops yesterday", "Nothing in the outage log for that day");
                else if (blind) { d.Lv = 3; d.Value = "not watched"; Say(r, 3, "Can't say - the internet isn't being checked", Cfg.NetSec == 0 ? "The internet check is off in Settings, so a drop wouldn't be seen" : "Ask again in a minute"); }
                else Say(r, 0, "No drops today so far", "If it happens, AdeeboMeter notes the time and how long it lasted");
                r.Acts.Add(new[] { "What's wrong?", CaseOf(id) }); r.Acts.Add(new[] { "Check the Wi-Fi link", "link" });
                return r;
            }
            bool realtime = id == "game" || id == "calls" || id == "trade";
            bool seen = router.Lv != 3 && !sit.NoNet && !sit.NoNames;   /* 22 Dec: "The network is fine" stood over three lines of "not measured" */
            // the network, from your PC outwards: the first part that's wrong is the answer, and a second fault is said after it
            if (top != null && top.P == Situation.Part.Pc && top.Lv == 2)
            {
                bool netOk = seen && !sit.NetFault && sit.LinkClean && !sit.Doubt, named = realtime || id == "site";   /* named: a game, a call, a site - its own servers weren't asked, so the network isn't vouched for beyond what was measured */ string its = top.K == Situation.Kind.Cpu ? "the processor is at " + cpu.Value : top.K == Situation.Kind.Memory ? "memory is at " + mem.Value + " and Windows is swapping to disk" : top.K == Situation.Kind.Disk ? "its disk can't keep up, so programs wait" : top.K == Situation.Kind.Driver ? "a driver keeps the processor busy" : top.K == Situation.Kind.Held ? "the processor is held back to " + N0(top.Pct) + "% of its speed" : "the graphics card's memory is full";
                Say(r, 2, netOk && realtime ? "Your internet might not be the problem" : (top.K == Situation.Kind.Memory ? "Your PC is short of memory" : top.K == Situation.Kind.Cpu ? "Your PC is the busy one" : "Your PC is holding things up") + (netOk ? ", not the internet" : sit.NetFault ? " - and the network has a fault too" : sit.Doubt ? " - and the network isn't cleared" : " - the network isn't fully measured"), (!netOk ? "" : id == "site" ? "Your router and the internet answer in time; " : "The network is fine; ") + (netOk ? its : char.ToUpperInvariant(its[0]) + its.Substring(1)) + (netOk && named ? ". The " + (id == "site" ? "site or app" : "service") + " itself wasn't asked" : ""));
            }
            else if (top != null && top.P != Situation.Part.Pc && !(realtime && Bad(jit.Lv) && top.Lv == 1)) NetSay(r, top, sit, realtime);
            else if (realtime && Bad(jit.Lv)) Say(r, jit.Lv, "Replies arrive unevenly (jitter)", "Games and calls feel this more than downloads do");
            else if (top != null) PcSay(r, top, "");
            else if (sit.Has(Situation.Kind.Unconfirmed)) Say(r, 3, "Connected, but the internet isn't confirmed yet", "A sign-in page may be waiting - open your browser");
            else if (sit.Has(Situation.Kind.Proxy)) Say(r, 3, "Web pages go through a proxy here - no fault seen", "The internet can't be checked directly on this network");
            else if (sit.NoNet || sit.NoNames || sit.NoRouter || cpu.Lv == 3 || loss.Lv == 3 || (realtime && jit.Lv == 3)) Say(r, 3, "Can't call it fine yet - some of it isn't measured", "Not measured: " + string.Join(", ", new[] { sit.NoRouter ? router : null, inet, dns, loss, cpu }.Concat(realtime ? new[] { jit } : new Fact[0]).Where(f => f != null && f.Lv == 3).Select(f => f.Name)) + " - the case measures them");   /* hunt 19 H1-5: unmeasured is not fine */
            else if (sit.Page < 0) Say(r, 3, "Can't call it fine - a test web page didn't open", "The router and the internet answer, but a test page didn't open a few minutes ago. A firewall, a security program or a proxy can do that");
            else if (sit.Out && !sit.NamesLately) Say(r, 3, "It works now, but the internet was out a few minutes ago", SituationNow.DoubtEn(sit) + " Ask again in a few minutes");
            else if (sit.NamesLately) Say(r, 3, "It works now, but names failed a few minutes ago", "Finding website addresses (DNS) got no answer then, so some sites may not have opened. Ask again in a few minutes");
            else if (id == "vpn") Say(r, 0, s.PathLabel.Length > 2 && s.PathLabel[2] == "VPN" ? "The VPN is up and the path through it looks fine" : "No VPN is up right now", "The case checks the tunnel, the routes and the names");
            else if (realtime || id == "site") Say(r, 0, "Nothing looks wrong between this PC and the internet", "The " + (id == "site" ? "site or app" : "service") + " itself wasn't asked - it can still be down. What's wrong? checks more");
            else Say(r, 0, "Nothing looks wrong right now", (sit.Page > 0 ? "A test web page opened too. " : "Opening web pages wasn't tried. ") + "If it comes and goes, the case looks back at the last 30 minutes too");
            if (top != null && sit.Second != null) { string also = SituationNow.AlsoEn(sit.Second); if (also != "") r.Sub = r.Sub + (r.Sub.EndsWith(".", StringComparison.Ordinal) ? " " : ". ") + also; }
            // the three numbers that tell this story
            if (realtime) r.Facts.AddRange(cpu.Lv == 2 && router.Lv < 2 && loss.Lv == 0 ? new[] { inet, jit, cpu } : mem.Lv == 2 && router.Lv < 2 && loss.Lv == 0 ? new[] { inet, jit, mem } : new[] { inet, jit, loss });
            else if (id == "site") r.Facts.AddRange(new[] { dns, router, inet });
            else r.Facts.AddRange(new[] { router, dns, Bad(loss.Lv) ? loss : inet });
            if (r.Title.Contains("memory") && !r.Facts.Contains(mem)) r.Facts.Add(mem);
            r.Acts.Add(new[] { "What's wrong?", CaseOf(id) });
            if (r.Lv >= 1 && r.Title.StartsWith("Names", StringComparison.Ordinal)) r.Acts.Add(new[] { "DNS race", "tool:dnsrace" });   /* 19 Dec (T10-1): the DNS race - "dns" is no tool */
            else if (r.Lv >= 1 && top != null && top.P == Situation.Part.Link) r.Acts.Add(new[] { "Check the Wi-Fi link", "link" });
            else if (id == "game") r.Acts.Add(new[] { "Open Gaming", "gamer" });
            else if (cpu.Lv == 2 || mem.Lv == 2) r.Acts.Add(new[] { "See what's using the PC", "procs" });
            return r;
        }
        // Windows' drive: how full, as a fact (null when Windows doesn't say)
        static Fact DriveRoom()
        {
            try
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows); if (win == "") return null; string drive = System.IO.Path.GetPathRoot(win) ?? ""; if (drive == "") return null;
                var di = new System.IO.DriveInfo(drive); long tot = di.TotalSize, free = di.TotalFreeSpace; if (tot <= 0) return null;
                double used = 100.0 * (tot - free) / tot;
                return new Fact { Name = drive.TrimEnd('\\') + " free", Icon = "disk", Value = Storage.Size(free), Lv = Limits.Drive(free, tot), Frac = (float)Math.Max(0.02, used / 100) };
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
        }
        // what fills Windows' drive, from its last check: free space, what grew, the biggest folders
        static Reply DiskAnswer(Reply r)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows), drive = win != "" ? System.IO.Path.GetPathRoot(win) ?? "C:\\" : "C:\\";
            long tot = 0, free = 0;
            try { var di = new System.IO.DriveInfo(drive); tot = di.TotalSize; free = di.TotalFreeSpace; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var scan = Storage.Kept(drive); var h = DriveCheck.HistoryOf(drive); var fill = DriveCheck.FillsUp(h); var grew = DriveCheck.Grew(h, 1);
            double usedPct = tot > 0 ? 100.0 * (tot - free) / tot : double.NaN;
            var f1 = new Fact { Name = drive.TrimEnd('\\') + " used", Icon = "disk", Value = double.IsNaN(usedPct) ? "not measured" : usedPct.ToString("0", CultureInfo.InvariantCulture) + "%", Lv = Limits.Drive(free, tot), Frac = double.IsNaN(usedPct) ? 0 : (float)Math.Max(0.02, usedPct / 100) };
            r.Facts.Add(f1);
            if (fill != null) r.Facts.Add(new Fact { Name = "Grows", Icon = "time", Value = "+" + Storage.Size(fill.PerWeek) + " a week", Lv = fill.Weeks < 13 ? 1 : 0, Frac = (float)Math.Max(0.02, Math.Min(1, 13 / Math.Max(1, fill.Weeks))) });
            if (grew.Count > 0) r.Facts.Add(new Fact { Name = "Grew most", Icon = "disk", Value = Nm(grew[0].Path) + " " + (grew[0].Delta >= 0 ? "+" : "-") + Storage.Size(Math.Abs(grew[0].Delta)), Lv = 3 });
            string sub = "";
            if (scan != null) { var big = DriveCheck.Biggest(scan, 3); if (big.Count > 0) sub = "From the check of " + scan.At.ToString("d MMM", CultureInfo.InvariantCulture) + ": " + string.Join(", ", big.Select(b => Nm(b.Key) + " " + Storage.Size(b.Value))); }
            else sub = "Not checked yet - My storage looks in a few minutes";
            Say(r, f1.Lv == 3 ? 3 : f1.Lv, tot > 0 ? drive.TrimEnd('\\') + " has " + Storage.Size(free) + " left" + (fill != null && fill.Weeks < 104 ? " - full in about " + (fill.Weeks < 8 ? (fill.Weeks < 1.5 ? "1 week" : (int)Math.Round(fill.Weeks) + " weeks") : (int)Math.Round(fill.Weeks / 4.35) + " months") : "") : "Can't read the drive's space right now", sub);
            r.Acts.Add(new[] { "Open My storage", "storage" }); r.Acts.Add(new[] { "My apps", "apps" });
            return r;
        }
        static int LvOf(Situation.Result s, Situation.Kind k) { var f = s.Get(k); return f == null ? 0 : f.Lv; }
        static string N0(double v) { return v.ToString("0", CultureInfo.InvariantCulture); }
        // a snapshot without Home's judgement (a replay, an assistant, the self-test): its numbers, for the same rules
        static Situation.In Numbers(Snap s, double gw, double net, double dns, double cpu, double loss, double usualGw, double usualNet)
        {
            var x = new Situation.In { GwMs = gw, NetMs = net, NamesMs = dns, NamesN = double.IsNaN(dns) ? 0 : 3, Cpu = cpu, Mem = s.Mem, Disk = WinDisk(s), UsualGw = usualGw, UsualNet = usualNet, GwEver = !double.IsNaN(gw), NetEver = !double.IsNaN(net), GwSent = double.IsNaN(gw) ? 0 : 10, NetSent = double.IsNaN(net) ? 0 : 100 };
            if (!double.IsNaN(loss)) { x.NetSent = double.IsNaN(net) ? 0 : 200; x.NetLost = (int)Math.Round(loss * 2);   /* only a percentage was handed over, already counted by whoever measured it: it's taken as said, not weighed again as a handful of replies */ x.NetLostLately = x.NetLost; }
            x.MemLv = s.Mem > 95 ? 2 : s.Mem > 90 ? 1 : 0; double wd = WinDisk(s); x.DiskShare = double.IsNaN(wd) ? double.NaN : wd >= 98 ? 1 : 0; return x;
        }
        static double WinDisk(Snap s) { return double.IsNaN(s.DiskWin) ? s.Disk : s.DiskWin; }   /* a copy to another drive isn't "your disk is flat out" */
        // the PC's own fault, in Ask's words
        static void PcSay(Reply r, Situation.Finding f, string who)
        {
            switch (f.K)
            {
                case Situation.Kind.Cpu: Say(r, f.Lv, f.Lv == 2 ? "Your processor is flat out" : "Your PC is busy, not stuck", who); break;
                case Situation.Kind.Memory: Say(r, f.Lv, "Memory is nearly full", f.Lv == 2 ? "Windows is swapping to disk - apps open slowly" : "Windows is coping for now - close what you don't need"); break;
                case Situation.Kind.Disk: Say(r, f.Lv, f.Lv == 2 ? "Your disk is flat out" : "Your disk is busy at times", "Everything that reads or writes waits on it - see what's using it"); break;
                case Situation.Kind.Driver: Say(r, f.Lv, "A driver is keeping your processor busy", "That can cause stutter and crackling sound - update the Wi-Fi, sound and graphics drivers"); break;
                case Situation.Kind.Space: Say(r, f.Lv, "Your drive is nearly full", "Windows needs free space for updates, the page file and temp files - see what fills it"); break;
                case Situation.Kind.Held: Say(r, f.Lv, "Your processor is held back", "It runs at " + N0(f.Pct) + "% of its speed - " + HwLive.HeldWhyNow()); break;
                default: Say(r, f.Lv, "Your graphics card's memory is full", "Games, video and windows may stutter - close what's holding it"); break;
            }
        }
        // the network's fault: the first broken part and the first step that fits it
        static void NetSay(Reply r, Situation.Finding f, Situation.Result sit, bool realtime)
        {
            switch (f.K)
            {
                case Situation.Kind.Near: Say(r, f.Lv, "Your router isn't answering", "Nothing past it answers either - check the cable or the Wi-Fi, then restart the router"); break;
                case Situation.Kind.Cut: Say(r, f.Lv, "Nothing online answers", "It could be the router, the modem or your provider - this PC can't tell which"); break;
                case Situation.Kind.Down: Say(r, f.Lv, "The internet is down past your router", "Your router answers, so it's likely the modem, the line or your provider"); break;
                case Situation.Kind.DownVpn: Say(r, f.Lv, "Nothing past your router answers with the VPN on", "Turn the VPN off for a moment - if the internet comes back, it was the VPN; if not, the line or your provider"); break;
                case Situation.Kind.Blocked: Say(r, f.Lv, "Nothing online connects, though names are found", "A firewall or security program could block it, or it's the modem or your provider"); break;
                case Situation.Kind.Quiet: if (f.Or.Length > 0) Say(r, f.Lv, "Website addresses just stopped being found", "The internet hasn't answered since, so it can be the line or DNS - ask again in a minute"); else Say(r, f.Lv, "The internet isn't answering right now", "Only one address was asked so far - ask again in a minute"); break;
                case Situation.Kind.SignIn: Say(r, f.Lv, "This network wants you to sign in first", "Open your browser - its sign-in page should appear"); break;
                case Situation.Kind.NamesDown: Say(r, f.Lv, "Names can't be looked up - DNS isn't answering", sit.NoNet ? "Websites won't open until it does" : "The internet itself answers, but websites won't open until DNS does"); break;
                case Situation.Kind.NamesSlow: if (f.Sent > 0) { Say(r, f.Lv, "Names work on and off - DNS", SituationNow.Lost(f) + " lookups failed or were slow, so some sites won't open at the first try"); break; } Say(r, f.Lv, "Names are slow - DNS, not your connection", sit.Second == null && !sit.NoNet ? "The internet itself answers in time; looking up names is the wait" : "Looking up names adds " + N0(f.Ms) + " ms to every new site"); break;
                case Situation.Kind.WifiWeak: case Situation.Kind.WifiLow: Say(r, f.Lv, "The link to your router is the slow part", "The Wi-Fi signal is weak (" + N0(f.Pct) + "%) - move closer or use a cable"); break;
                case Situation.Kind.LinkSwing: Say(r, f.Lv, "The link to your router is unsteady", "Its answers jump about, and some take " + N0(f.Ms) + " ms - calls and games feel that first. " + (sit.Wifi ? "Move closer, or use a cable" : "Check the cable")); break;
                case Situation.Kind.LinkSlow: case Situation.Kind.LinkLoss: Say(r, f.Lv, f.Lv == 2 ? "The link to your router is the slow part" : "The link to your router is a little slow", f.Sent > 0 ? SituationNow.Lost(f) + " replies from it went missing - everything past it waits on this" : "Wi-Fi or cable - everything past it waits on this"); break;
                case Situation.Kind.Flaky: Say(r, f.Lv, "The internet comes and goes", SituationNow.Lost(f) + " checks were slow or got no answer" + (f.VpnToo ? (sit.LinkClean ? " - the VPN, the line or your provider" : " - it could be your router, the VPN, the line or your provider") : sit.LinkClean ? " - the modem, the line or your provider" : " - it could be your router, the modem, the line or your provider")); break;
                case Situation.Kind.Loss: if (f.Late > 0) { Say(r, f.Lv, "Packets may be getting lost on the way", SituationNow.Lost(f) + " internet checks failed or took a second longer than usual. That usually means a packet was sent twice, but it isn't measured here"); break; } Say(r, realtime ? 2 : f.Lv, "Packets are getting lost on the way", SituationNow.Lost(f) + " replies never came. " + (realtime ? "That's what makes games jump and voices break" : "They are sent again, so pages crawl")); break;
                case Situation.Kind.Download: Say(r, f.Lv, "A download on this PC is filling the line", "The internet takes " + N0(f.Ms) + " ms to answer, " + N0(f.Pct) + " ms when it's quiet - calls and games feel that until it's done"); break;
                case Situation.Kind.Upload: Say(r, f.Lv, "Your own upload is filling the line", "Pause it or let it finish - everything else waits behind it"); break;
                default: if (!sit.LinkClean && !sit.NoRouter && !sit.RouterQuiet) { Say(r, f.Lv, "The internet is slow to answer", f.VpnToo ? "It could be your router, the VPN, the line or your provider - try once with the VPN off" : "It could be your router, the modem, the line or your provider"); break; }
                    Say(r, f.Lv, "The delay starts past your router", f.VpnToo ? "The VPN, your provider or beyond - try once with the VPN off" : "Your provider or the internet beyond" + (sit.LinkClean ? " - your router answers in time" : "")); break;
            }
        }
        static void Say(Reply r, int lv, string title, string sub) { r.Lv = lv; r.Title = title; r.Sub = sub ?? ""; }
        // the case that runs the right checks ("down" has no case: the layer-by-layer check)
        internal static string CaseOf(string intent)
        {
            if (intent == "down") return "guide:whats";
            return Cases.Symptoms.Any(x => x[0] == intent) ? "case:" + intent : "case:full";
        }
        // a time in ms: level from the warn / bad limits, or from the Monitor's own path judgement when that's worse
        static Fact Ms(string name, string icon, double v, double usual, double scale, double warn, double bad, int pathLv)
        {
            var f = new Fact { Name = name, Icon = icon };
            if (double.IsNaN(v)) { f.Value = "not measured"; f.Lv = 3; return f; }
            f.Value = v.ToString("0", CultureInfo.InvariantCulture) + " ms";
            if (!double.IsNaN(usual)) f.Usual = "usual " + usual.ToString("0", CultureInfo.InvariantCulture) + " ms";   /* 19 Dec (H1-24): with its unit */
            f.Lv = v >= bad ? 2 : v >= warn ? 1 : 0;
            if (pathLv >= 1 && pathLv <= 2 && pathLv > f.Lv && f.Lv >= 1) f.Lv = pathLv;   /* hunt 19 H1-9: the path can make a slow number worse, never paint a fast one red */
            f.Frac = (float)Math.Max(0.02, Math.Min(1, v / scale)); return f;
        }
        static double Steady(double steady, double raw) { return double.IsNaN(steady) ? raw : steady; }
        static Fact Pct(string name, string icon, double v, double scale, double warn, double bad)
        {
            var f = new Fact { Name = name, Icon = icon };
            if (double.IsNaN(v)) { f.Value = "not measured"; f.Lv = 3; return f; }
            double r1 = Math.Round(v, 1);   /* 19 Dec: rounded first - 9.96 is "10%", not "10.0%" */
            f.Value = r1.ToString(r1 < 10 && r1 != Math.Floor(r1) ? "0.0" : "0", CultureInfo.InvariantCulture) + "%";
            f.Lv = v >= bad ? 2 : v >= warn ? 1 : 0; f.Frac = (float)Math.Max(0.02, Math.Min(1, v / scale)); return f;
        }
    }
}
