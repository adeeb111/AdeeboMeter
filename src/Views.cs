// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== Views (Adeeb, 14 Nov): one switch at the top changes the app
    // for what you're doing - which pages show, how hard it watches, what the corner widget shows, Details on or off. Five
    // ready-made (Everyday, Gamer, Streamer, Trader, Engineer) and any you make. Each view keeps your own changes: tweak the
    // Gamer view, switch to Trader and back, and it's as you left it. Learn is in every view. Replaces the Simple / Pro switch.
    static class Views
    {
        public static readonly string[][] BuiltIn = {
            new[] { "everyday", "Everyday", "Your PC and internet, nothing extra. Speed + status in the corner." },
            new[] { "gamer", "Gamer", "The Gamer Zone and the games you add, watched. Their ping in the corner." },
            new[] { "streamer", "Streamer", "Streaming quality and whose fault a dip was. Speed + status in the corner." },
            new[] { "trader", "Trader", "Your line to your broker and its delay, on the Trading page. Speed + status in the corner." },
            new[] { "sports", "Sports fan", "The teams you follow: live scores, what's next and the stream quality. The score in the corner." },   /* 28 Nov (Adeeb): Sports is its own view, not inside the others */
            new[] { "ai", "AI & Agents", "Your AI agents and local models: what they use, what they cost, and whether this PC has room for more. Speed + status in the corner." },   /* 22 Dec (Adeeb): its own view, like Gamer and Trader */
            new[] { "engineer", "Engineer", "Tools first: extra numbers on, the PC-to-internet strip, the engineer's card in the corner." },
            new[] { "everything", "Everything", "Every page up front - gaming, streaming and trading too. The corner follows what you're doing." },
            new[] { "play-watch", "Gamer + Streamer", "Your games and your streams. The corner follows what you're doing." },
            new[] { "play-trade", "Gamer + Trader", "Your games and your broker - or learning to trade. The corner follows what you're doing." },
            new[] { "watch-trade", "Streamer + Trader", "Your streams and your broker. Speed + status in the corner." } };
        // what makes a view: mode / hidden pages / preset / widget / details / calls / the pace (router, internet, Wi-Fi,
        // apps, game ping, game servers) - one line, '/' between
        public sealed class State
        {
            public string Mode = "simple", Hidden = "", Preset = "balanced", Widget = "auto", Nav = ""; public bool Details, Call = true;   /* Nav: the bar's order ("" = leave it) */
            public int Gw = 2, Net = 15, Wifi = 30, Apps = 5, GameBg = 30, GameSrv = 3;
            public string Line() { return string.Join("/", Mode, Hidden.Replace(",", "+"), Preset, Widget, Details ? "1" : "0", Call ? "1" : "0", I(Gw), I(Net), I(Wifi), I(Apps), I(GameBg), I(GameSrv), Nav.Replace(",", "+")); }
            static string I(int v) { return v.ToString(CultureInfo.InvariantCulture); }
            public static State Parse(string l)
            {
                var p = (l ?? "").Split('/'); if (p.Length < 12) return null;
                int[] n = new int[6]; for (int i = 0; i < 6; i++) if (!int.TryParse(p[6 + i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i]) || n[i] < 0 || n[i] > 3600) return null;
                return new State { Mode = p[0] == "pro" ? "pro" : "simple", Hidden = string.Join(",", p[1].Split('+').Where(z => Cfg.Hideable.Contains(z)).Distinct()), Preset = p[2] == "penny" || p[2] == "gamer" || p[2] == "custom" ? p[2] : "balanced", Widget = WidgetOk(p[3]), Details = p[4] == "1", Call = p[5] == "1", Gw = n[0], Net = n[1], Wifi = n[2], Apps = n[3], GameBg = n[4], GameSrv = Math.Max(1, Math.Min(5, n[5])), Nav = p.Length > 12 && p[12] != "" ? Cfg.NavClean(p[12].Replace("+", ",")) : "" };
            }
        }
        static string WidgetOk(string w) { return w != null && w != "" && AdeeboMeter.Corner.Known(w) ? w : "auto"; }   /* 19 Dec (T8-4): every style Settings offers (Markets, Data use, Weather, My widget too) - the same list wstyle accepts */
        // a ready-made view as it starts (the person's changes are kept on top of it)
        // 28 Nov (Adeeb: "why do I see sports in game and other places"): Sports is hideable now - shown only in its own view and in Everything
        // 25 Dec (2.0, Adeeb: "we are simplifying"): the short bar - the person's own sections, History and the Toolbox. Terminal, Lab,
        // Learn and Calculators are under More, one click away. Engineer and Everything keep the whole list
        const string Short = "home,check,pc,myapps,sec,time,toolbox"; static bool LongBar(string id) { return id == "engineer" || id == "everything"; }
        public static State Default(string id)
        {
            State s; string hideAll = "stream,trade,gamer,sports,ai";   /* 22 Dec (Adeeb): AI & Agents is its own view too - shown only there and in Everything */
            switch (id)
            {
                case "everyday": s = new State { Hidden = hideAll, Widget = "speedstatus", Nav = Short }; Pace(s, Program.LowEnd ? "penny" : "balanced"); break;   /* 25 Dec: the pace the first question gives it too */
                case "gamer": s = new State { Hidden = "stream,trade,sports,ai", Widget = "gamer", Nav = Short + ",gamer" }; Pace(s, "gamer"); break;
                case "streamer": s = new State { Hidden = "trade,gamer,sports,ai", Widget = "speedstatus", Nav = Short + ",stream" }; Pace(s, "balanced"); break;
                case "trader": s = new State { Hidden = "stream,gamer,sports,ai", Widget = "speedstatus", Nav = Short + ",trade" }; Pace(s, "balanced"); break;
                case "sports": s = new State { Hidden = "stream,trade,gamer,ai", Widget = "sports", Nav = Short + ",sports" }; Pace(s, "balanced"); break;
                case "ai": s = new State { Hidden = "stream,trade,gamer,sports", Widget = "speedstatus", Nav = Short + ",ai" }; Pace(s, "balanced"); break;
                case "engineer": s = new State { Mode = "pro", Hidden = "ai", Widget = "engineer", Details = true, Nav = "home,toolbox,shell,lab,check,pc,myapps,sec,time,learn" }; Pace(s, "balanced"); break;
                case "everything": s = new State { Mode = "pro", Hidden = "", Widget = "auto", Nav = "home,check,pc,myapps,sec,gamer,stream,trade,sports,toolbox,shell,lab,ai,time,learn" }; Pace(s, "balanced"); break;   /* 21 Dec (Adeeb): AI & Agents in Everything, always */
                case "play-watch": s = new State { Hidden = "trade,sports,ai", Widget = "auto", Nav = Short + ",gamer,stream" }; Pace(s, "gamer"); break;
                case "play-trade": s = new State { Hidden = "stream,sports,ai", Widget = "auto", Nav = Short + ",gamer,trade" }; Pace(s, "gamer"); break;
                case "watch-trade": s = new State { Hidden = "gamer,sports,ai", Widget = "speedstatus", Nav = Short + ",stream,trade" }; Pace(s, "balanced"); break;
                default: return null;
            }
            s.Nav = LongBar(id) ? Cfg.NavOrder(s.Nav) : Cfg.NavClean(s.Nav); return s;
        }
        static void Pace(State s, string preset)
        {
            // the same numbers Cfg.ApplyPreset uses
            s.Preset = preset;
            if (preset == "penny") { s.Gw = 30; s.Net = 300; s.Wifi = 120; s.Apps = 30; s.Call = false; s.GameBg = 60; s.GameSrv = 3; }
            else if (preset == "gamer") { s.Gw = 2; s.Net = 15; s.Wifi = 10; s.Apps = 5; s.Call = true; s.GameBg = 10; s.GameSrv = 5; }
            else { s.Gw = 2; s.Net = 15; s.Wifi = 30; s.Apps = 5; s.Call = true; s.GameBg = 30; s.GameSrv = 3; }
        }
        public static State Current()
        {
            return new State { Nav = Cfg.Nav, Mode = Cfg.Mode == "pro" ? "pro" : "simple", Hidden = Cfg.HiddenSecs, Preset = Cfg.Preset, Widget = Cfg.WidgetStyle, Details = Cfg.Details, Call = Cfg.Call, Gw = Cfg.GwSec, Net = Cfg.NetSec, Wifi = Cfg.WifiSec, Apps = Cfg.AppsSec, GameBg = Cfg.GameBgSec, GameSrv = Cfg.GameBgServers };
        }
        public static void Put(State s)
        {
            if (s.Nav != "") Cfg.Nav = s.Nav;
            Cfg.Mode = s.Mode; Cfg.HiddenSecs = s.Hidden; Cfg.Preset = s.Preset; Cfg.WidgetStyle = s.Widget; Cfg.Details = s.Details; Cfg.Call = s.Call;
            // review 1.1.6 P1 #10: a saved or imported view gets only the paces the Settings lists allow - never a ping every second
            Func<int, int, int[], int> ok = (v, def, a) => a.Contains(v) ? v : def;
            Cfg.GwSec = ok(s.Gw, 2, new[] { 2, 5, 10, 30, 0 }); Cfg.NetSec = ok(s.Net, 15, new[] { 15, 30, 60, 300, 0 }); Cfg.WifiSec = ok(s.Wifi, 10, new[] { 10, 30, 120, 0 }); Cfg.AppsSec = ok(s.Apps, 5, new[] { 5, 10, 30, 0 }); Cfg.GameBgSec = ok(s.GameBg, 30, new[] { 10, 30, 60, 0 }); Cfg.GameBgServers = ok(s.GameSrv, 3, new[] { 1, 3, 5 });
        }

        // ---------- the views kept: "id~name~state" between '|' (ready-made ones only once changed; yours always)
        static readonly object k = new object();
        static readonly Dictionary<string, string[]> kept = new Dictionary<string, string[]>(StringComparer.Ordinal);   /* id -> { name, state line } */
        public static string Line()
        {
            lock (k) return string.Join("|", kept.Select(kv => kv.Key + "~" + kv.Value[0].Replace("~", "-").Replace("|", "-") + "~" + kv.Value[1]));
        }
        public static void Load(string line)
        {
            lock (k)
            {
                kept.Clear();
                foreach (var e in (line ?? "").Split('|'))
                {
                    var p = e.Split('~'); if (p.Length != 3 || !IdOk(p[0]) || State.Parse(p[2]) == null) continue;
                    if (kept.Count >= 20) break;
                    kept[p[0]] = new[] { Clean(p[1]), p[2] };
                }
            }
        }
        // review 1.1.6 P1 #16: the one-time 1.1.6 bar change (Sports after Streaming, Toolbox second) for every kept view too
        public static void MigrateNav(Func<string, string> fix)
        {
            lock (k) foreach (var id in kept.Keys.ToList()) { var s = State.Parse(kept[id][1]); if (s == null || s.Nav == "") continue; string n = fix(s.Nav); if (n != s.Nav) { s.Nav = n; kept[id] = new[] { kept[id][0], s.Line() }; } }
        }
        // 22 Dec (Adeeb: AI & Agents "is showing to every view"): once, every kept view but Everything and its own hides the page; in
        // those two it is on the bar. Settings > Navigation shows it again in any view
        public static void MigrateAi()
        {
            lock (k) foreach (var id in kept.Keys.ToList()) { var s = State.Parse(kept[id][1]); if (s == null) continue; AiIn(id, ref s.Hidden, ref s.Nav); kept[id] = new[] { kept[id][0], s.Line() }; }
            string h = Cfg.HiddenSecs, n = Cfg.Nav; AiIn(Cfg.View, ref h, ref n); Cfg.HiddenSecs = h; Cfg.Nav = n;
        }
        static void AiIn(string id, ref string hidden, ref string nav)
        {
            bool shows = id == "everything" || id == "ai"; var h = hidden.Split(',').Where(z => z != "" && z != "ai").ToList(); if (!shows) h.Add("ai"); hidden = string.Join(",", h);
            var l = nav.Split(',').Where(z => z != "").ToList(); if (l.Count == 0 || !shows || l.Contains("ai") || l.Count >= Cfg.NavMax) return;
            l.Add("ai"); nav = Cfg.NavOrder(string.Join(",", l));
        }
        // once: a ready-made view whose bar is still the long one it came with gets the short one. A bar someone arranged, and a view
        // of their own, stay as they are
        public static void MigrateShort()
        {
            lock (k) foreach (var id in kept.Keys.ToList()) { var s = State.Parse(kept[id][1]); if (s == null) continue; string n = Shorter(id, s.Nav); if (n != s.Nav) { s.Nav = n; kept[id] = new[] { kept[id][0], s.Line() }; } }
            Cfg.Nav = Shorter(Cfg.View, Cfg.Nav);
        }
        internal static string Shorter(string id, string nav)
        {
            if (!IsBuiltIn(id) || LongBar(id)) return nav; string now = Default(id).Nav;
            return nav == now.Replace("time,toolbox", "toolbox,shell,lab,time,learn,calc") ? now : nav;
        }
        static bool IdOk(string id) { return id.Length > 0 && id.Length <= 24 && id.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'); }
        internal static string Clean(string n) { n = new string((n ?? "").Where(c => !char.IsControl(c) && c != '~' && c != '|' && c != '/').ToArray()).Trim(); return n.Length > 30 ? n.Substring(0, 30) : n; }
        public static bool IsBuiltIn(string id) { return BuiltIn.Any(b => b[0] == id); }
        public static string NameOf(string id)
        {
            var b = BuiltIn.FirstOrDefault(z => z[0] == id); if (b != null) return L.T(b[1]);
            lock (k) { string[] v; return kept.TryGetValue(id, out v) ? (v[0] == "My setup" ? L.T(v[0]) : v[0]) : id; }   /* 28 Nov: the first view is saved as "My setup" in English - shown in the app's language */
        }
        // the views to offer: the ready-made ones (Builtin), then yours
        public static List<string[]> All()
        {
            var l = BuiltIn.Select(b => new[] { b[0], b[1], b[2] }).ToList();
            lock (k) foreach (var kv in kept.Where(z => !IsBuiltIn(z.Key))) l.Add(new[] { kv.Key, kv.Value[0], Summary(State.Parse(kv.Value[1])) });
            return l;
        }
        public static string Summary(State s)
        {
            if (s == null) return "";
            // i18n ML-1: shown on your own view's card, in the app's language (the ready-made views' names and lines are table lines)
            var shown = new List<string>(); if (!Has(s.Hidden, "gamer")) shown.Add(L.T("Gamer Zone")); if (!Has(s.Hidden, "stream")) shown.Add(L.T("Streaming")); if (!Has(s.Hidden, "trade")) shown.Add(L.T("Trading"));
            return (shown.Count == 0 ? L.T("PC and internet") : string.Join(", ", shown)) + " · " + (s.Preset == "custom" ? L.T("your own pace") : s.Preset == "penny" ? L.T("Penny") : s.Preset == "gamer" ? L.T("Gamer pace") : L.T("Balanced")) + (s.Mode == "pro" ? " · " + L.T("every tool") : "");
        }
        static bool Has(string csv, string id) { return ("," + csv + ",").Contains("," + id + ","); }

        // remember the current settings under the view in use (called on every save, so a view keeps what you changed)
        public static void Remember()
        {
            string id = Cfg.View; if (id == "") return;
            lock (k) { string[] v; string name = kept.TryGetValue(id, out v) ? v[0] : NameOf(id); kept[id] = new[] { name, Current().Line() }; }
        }
        // switch: the current view keeps its state, the new one comes back as it was left (or as it starts)
        public static bool Switch(string id)
        {
            State s; lock (k) { string[] v; s = kept.TryGetValue(id, out v) ? State.Parse(v[1]) : null; }
            if (s == null) s = Default(id);
            if (s == null) return false;
            Remember();
            Cfg.View = id; Put(s); Policy.Apply();
            return true;
        }
        // "+ Make a view from what I have now"
        public static string Make(string name)
        {
            name = Clean(name); if (name == "") return null;
            string id; int i = 1; do { id = "my-" + i++; } while (IsBuiltIn(id) || Kept(id));
            lock (k) { if (kept.Count(z => !IsBuiltIn(z.Key)) >= 12) return null; kept[id] = new[] { name, Current().Line() }; }
            Cfg.View = id; return id;
        }
        // a ready-made view back as it starts (the one in use: its settings change now)
        public static void Reset(string id)
        {
            var d = Default(id); if (d == null) return;
            lock (k) kept.Remove(id);
            if (Cfg.View == id) { Put(d); Policy.Apply(); }
        }
        public static State KeptState(string id) { lock (k) { string[] v; return kept.TryGetValue(id, out v) ? State.Parse(v[1]) : null; } }
        static bool Kept(string id) { lock (k) return kept.ContainsKey(id); }
        public static void Delete(string id)
        {
            if (IsBuiltIn(id)) { lock (k) kept.Remove(id); return; }   /* a ready-made view: back to how it starts */
            lock (k) kept.Remove(id);
            if (Cfg.View == id) { Cfg.View = ""; Switch("everyday"); }   /* "" first: the removed view mustn't be remembered again on the way out */
        }
        // the first view: an upgrade keeps exactly what it had as "My setup"; a fresh install gets one from the first question
        public static void EnsureStarted()
        {
            if (Cfg.View != "") return;
            if (Cfg.Mode == "") Cfg.Mode = "simple";
            if (Cfg.Mode == "pro" && Cfg.HiddenSecs == "" && Cfg.Details) { Cfg.View = "engineer"; Remember(); return; }
            Make(L.T("My setup"));
        }
        // the view that fits the first question's answer
        public static string FromUses(ICollection<string> uses)
        {
            var main = uses.Where(u => u == "game" || u == "stream" || u == "trade" || u == "fix").ToList();
            if (uses.Count == 0) return "everything";   /* R2-10: nothing picked is "Show me everything" - every page, not fewer */
            if (main.Count == 0) return "everyday";
            if (main.Count == 1) return main[0] == "game" ? "gamer" : main[0] == "stream" ? "streamer" : main[0] == "trade" ? "trader" : "engineer";
            if (main.Count == 2 && !main.Contains("fix")) return main.Contains("game") && main.Contains("stream") ? "play-watch" : main.Contains("game") ? "play-trade" : "watch-trade";
            return "everything";   /* three or more, or troubleshooting with a group: every page */
        }
        // the corner's status words in a view made for it (the widget never changes by itself otherwise): the Streamer view
        // names what's playing and how it's going, the Trader view the broker line while the market is open
        public static string ChipLine()
        {
            if (Cfg.Corner != Moments.FollowView) return null;   /* the quiet corners never change their words by themselves */
            if (Cfg.View == "streamer" && Streams.Active)
            {
                Streams.Live l; lock (Streams.k) l = Streams.Now; if (l == null) return null;
                int n = l.S.Dips.Count; string what = l.S.What.Length > 18 ? l.S.What.Substring(0, 18) : l.S.What;
                return what + " · " + (n == 0 ? L.T("smooth") : n + (n == 1 ? L.T(" dip") : L.T(" dips")));
            }
            if (Cfg.View == "trader" && Trading.Watching)
            {
                WatchKit.Sample last; lock (Trading.k) last = Trading.Samples.LastOrDefault();
                if (last == null || double.IsNaN(last.Far)) return null;
                return L.T("Broker ") + last.Far.ToString("0", CultureInfo.CurrentCulture) + " ms";
            }
            return null;
        }
    }
}
