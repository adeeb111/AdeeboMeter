// AdeeboMeter's window on Linux - Learn and Network Lab. The lessons, their pictures and the lab are the Windows app's own (knowledge/learn.txt,
// terms.txt, docs/lab.html; the drawing is picked out of src/Ui at the build, pick-learn.py): one text for both systems.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    sealed class Rec { public string Id = ""; public readonly Dictionary<string, string> F = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); public string this[string k] { get { string v; return F.TryGetValue(k, out v) ? v : ""; } } }
    static class Lessons
    {
        static List<Rec> Parse(string text)
        {
            var l = new List<Rec>(); Rec r = null; foreach (var raw in text.Split('\n')) { string s = raw.TrimEnd('\r'); if (s.StartsWith("== ", StringComparison.Ordinal)) { l.Add(r = new Rec { Id = s.Substring(3).Split('|')[0].Trim() }); continue; } int c; if (r == null || s == "" || s[0] == '#' || (c = s.IndexOf(": ", StringComparison.Ordinal)) < 1) continue; r.F[s.Substring(0, c).Trim()] = s.Substring(c + 2); } return l;
        }
        // left out: how the Windows app is used, and Windows' own insides
        static List<Rec> all, terms; public static List<Rec> All { get { return all ?? (all = Parse(Knowledge.RawText("learn")).Where(t => t["kind"] != "using" && t["kind"] != "windows" && t.Id != "wam").ToList()); } } public static List<Rec> Terms { get { return terms ?? (terms = Parse(Knowledge.RawText("terms")).Where(t => t["friendly"] != "" && (t["friendly"] + t["tag"] + t["what"] + t["how"] + t["why"] + t["without"]).IndexOf("Windows", StringComparison.Ordinal) < 0).GroupBy(t => t["friendly"]).Select(q => q.First()).OrderBy(t => t["friendly"], StringComparer.OrdinalIgnoreCase).ToList()); } }
        public static readonly string[][] Cards = {
            new[] { "basics", "Start here", "How apps use the internet - in plain words.", "star" }, new[] { "protocol", "How your packets talk", "DNS, DHCP, TCP, TLS, Wi-Fi... two lines and a picture each.", "traffic" }, new[] { "provider", "Inside the internet", "BGP, OSPF and IS-IS, MPLS, L3VPNs, multicast TV, how Netflix and live football reach you.", "route" },
            new[] { "mobile", "Inside the mobile network", "Towers, the 4G and 5G cores (MME, AMF, SMF, UPF), attach, sessions, NSA vs SA.", "phone" }, new[] { "crypto", "Locks and keys", "Hashes, keys, signatures, certificates and the padlock - why HTTPS works, and why it breaks.", "lock" }, new[] { "apps", "Teams and office apps", "What a call or a sync really does on the network.", "app" },
            new[] { "streaming", "Streaming", "How video reaches you, why it buffers, and which part is slow - with three games.", "speed" }, new[] { "investing", "Money & investing", "Bull and bear markets, orders and spreads, dividends, bonds, crypto, inflation, compound growth, budgets and scams - learning, never advice. Seven games.", "chart" } };
        // what was answered right, in the user's own folder: one word a line
        static HashSet<string> done; static string Book { get { return Path.Combine(Cfg.Dir, "learned"); } }
        public static HashSet<string> Done { get { if (done == null) { done = new HashSet<string>(StringComparer.Ordinal); try { if (File.Exists(Book)) done.UnionWith(File.ReadAllLines(Book).Where(z => z != "")); } catch (IOException) { } catch (UnauthorizedAccessException) { } } return done; } }
        public static void Right(string id) { if (Done.Add(id)) try { Directory.CreateDirectory(Cfg.Dir); File.WriteAllLines(Book + ".tmp", Done.OrderBy(z => z, StringComparer.Ordinal)); File.Move(Book + ".tmp", Book, true); } catch (IOException e) { Program.Log("learn: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("learn: " + e.Message); } }
        internal static int Hash(string s) { unchecked { int h = 17; foreach (char c in s ?? "") h = h * 31 + c; return h; } }   /* the answers stand in the same order as on Windows */
    }
    static partial class Win
    {
        static string card = "", lesson = ""; static readonly Dictionary<string, string> said = new Dictionary<string, string>(); static readonly Field termBox = new Field { Name = "terms" };
        // "without the games": the Windows cards' last sentence speaks of them
        static string Plain(string s) { return L.T(s); }
        static float BackTo(Graphics g, float x, float y, float w, string to, Action go) { float bw = Draw.Measure(L.T(to), Draw.fHead, 0).Width + 46 * S; var br = new RectangleF(L.IsRtl ? x + w - bw : x, y, bw, 36 * S); Kit.Back(g, to, br.X, y, "learn", Hot(br)); Act(br, "back", () => { go(); field = null; scroll["learn"] = 0; Repaint(); }); Ring(g, br, "back", 10 * S); return y + 50 * S; }
        internal static bool LearnBack() { if (Tab != "learn" || card == "" && lesson == "") return false; if (lesson != "") lesson = ""; else card = ""; scroll["learn"] = 0; return true; }
        internal static void OpenLesson(string id) { var t = Lessons.All.FirstOrDefault(z => z.Id == id); if (t == null) return; Go("learn"); card = t["kind"]; lesson = id; scroll["learn"] = 0; }
        static float Learn(Graphics g, float x, float y, float w)
        {
            if (lesson != "") { var t = Lessons.All.FirstOrDefault(z => z.Id == lesson); if (t != null) return Lesson(g, t, x, y, w); lesson = ""; } var cd = Lessons.Cards.FirstOrDefault(c => c[0] == card); if (cd == null)
            {
                int n = Lessons.All.Count(t => t["check"] != ""), ok = Lessons.All.Count(t => t["check"] != "" && Lessons.Done.Contains(t.Id)); if (ok > 0) { T(g, L.F("{0} of {1} questions answered right", ok.ToString(C), n.ToString(C)), Draw.fBody, Theme.Sub, x + 2 * S, y, w); Bar(g, new RectangleF(x + 2 * S, y + 24 * S, w - 4 * S, 6 * S), 100.0 * ok / n, 0); y += 44 * S; }
                return Tiles(g, x, y, w, L.T("Lessons"), 270, 78, Lessons.Cards.Select(c => Tuple.Create(c[3] == "chart" ? "g:chart" : c[3], c[1], Games(L.T(c[2])), (Action)(() => { card = c[0]; scroll["learn"] = 0; Repaint(); }))).ToList());
            }
            y = BackTo(g, x, y, w, "Learn", () => { card = ""; }); T(g, L.T(cd[1]), Draw.fBig, Theme.Ink, x, y, w); y += 36 * S; var rows = Lessons.All.Where(t => t["kind"] == card).Select(t => new Row { Lv = Lessons.Done.Contains(t.Id) ? 0 : 3, Icon = Lessons.Done.Contains(t.Id) ? "check" : "learn", Head = L.T(t["title"]), Line = L.T(t["tag"]), Go = () => { lesson = t.Id; scroll["learn"] = 0; Repaint(); } }).ToList(); return Rows(g, x, y, w, rows);
        }
        // the games aren't here yet, so a card doesn't promise them: its last sentence, or the part after the last dash
        static string Games(string s) { if (L.Code != "en") return s.IndexOf(" - ", StringComparison.Ordinal) > 0 && Lessons.Cards.Any(c => c[2].Contains("three games") && L.T(c[2]) == s) ? s.Substring(0, s.LastIndexOf(" - ", StringComparison.Ordinal)) : s; return s.Replace(" - with three games.", ".").Replace(" Seven games.", ""); }
        static float Lesson(Graphics g, Rec t, float x, float y, float w)
        {
            var cd = Lessons.Cards.First(c => c[0] == t["kind"]); y = BackTo(g, x, y, w, cd[1], () => { lesson = ""; card = cd[0]; }); y += Tw(g, L.T(t["title"]), Draw.fBig, Theme.Ink, x, y, w) + 6 * S; if (t["tag"] != "") y += Tw(g, L.T(t["tag"]), Draw.fHead, Theme.Dark ? Theme.BlueDark : Theme.Blue, x, y, w) + 10 * S; if (t["line"] != "" && t["line"] != t["tag"]) y += Tw(g, L.T(t["line"]), Draw.fBody, Theme.Sub, x, y, w) + 12 * S;
            if (t["ladder"] != "") { float h; using (var gm = Graphics.FromImage(probe)) h = LessonArt.DrawKnowledgeLadder(gm, null, t["ladder"], 0, 0, w - 32 * S); Card(g, new RectangleF(x, y, w, h + 20 * S)); LessonArt.DrawKnowledgeLadder(g, null, t["ladder"], x + 16 * S, y + 12 * S, w - 32 * S); y += h + 34 * S; } if (t["pic"] != "") y = LessonArt.MoneyPic(g, t["pic"], x, y, w) + 8 * S;
            if (t["more"] != "") { T(g, L.T("How it works"), Draw.fHead, Theme.Ink, x, y, w); y += 26 * S; y += Tw(g, L.T(t["more"]), Draw.fBody, Theme.Sub, x, y, w) + 14 * S; }
            if (t["breaks"] != "") { string s = L.T("If it goes wrong:") + "  " + L.T(t["breaks"]); float h = Draw.Measure(s, Draw.fBody, (int)(w - 28 * S)).Height; Theme.Fill(g, new RectangleF(x, y, w, h + 20 * S), 10 * S, Theme.LvSoft(1)); Tw(g, s, Draw.fBody, Theme.Dark ? Theme.Ink : Theme.LvText(1), x + 14 * S, y + 10 * S, w - 28 * S); y += h + 34 * S; } if (t["check"] != "") y = Quiz(g, t, x, y, w);
            var l = Lessons.All.Where(z => z["kind"] == t["kind"]).ToList(); int at = l.IndexOf(t); if (at < l.Count - 1) { var nx = l[at + 1]; string s = L.T("Next") + ":  " + L.T(nx["title"]); float bw = Math.Min(w, Mw(s, Draw.fBtn) + 28 * S); Btn(g, s, L.IsRtl ? x + w - bw : x, y, false, () => { lesson = nx.Id; scroll["learn"] = 0; Repaint(); }); y += 46 * S; } return y;
        }
        static readonly Bitmap probe = new Bitmap(4, 4);   /* to measure a picture before its card is drawn */
        static float Quiz(Graphics g, Rec t, float x, float y, float w)
        {
            var p = t["check"].Split('|').Select(z => z.Trim()).ToArray(); if (p.Length < 3) return y; string pick; said.TryGetValue(t.Id, out pick); if (pick == null && Lessons.Done.Contains(t.Id)) pick = p[1]; var o = p.Skip(1).Where(z => z != "").OrderBy(z => Lessons.Hash(t.Id + z)).ToList(); bool two = w > 560 * S; float ow = two ? (w - 46 * S) / 2 : w - 32 * S, qh = Draw.Measure(L.T(p[0]), Draw.fBodyB, (int)(w - 32 * S)).Height, oh = o.Max(z => Draw.Measure(L.T(z), Draw.fBody, (int)(ow - 24 * S)).Height) + 20 * S; int rows = two ? (o.Count + 1) / 2 : o.Count;
            Card(g, new RectangleF(x, y, w, 44 * S + qh + rows * (oh + 10 * S) + (pick != null ? 34 * S : 8 * S))); T(g, L.T("Check yourself"), Draw.fSmall, Theme.Muted, x + 16 * S, y + 11 * S, w - 32 * S); Tw(g, L.T(p[0]), Draw.fBodyB, Theme.Ink, x + 16 * S, y + 32 * S, w - 32 * S); float oy = y + 42 * S + qh;
            for (int i = 0; i < o.Count; i++) { string s = o[i]; var r = Mir(new RectangleF(x + 16 * S + (two ? i % 2 * (ow + 14 * S) : 0), oy + (two ? i / 2 : i) * (oh + 10 * S), ow, oh), x, w); bool right = s == p[1]; Theme.Fill(g, r, 10 * S, pick != null && right ? Theme.LvSoft(0) : pick == s ? Theme.LvSoft(2) : Hot(r) && pick == null ? Theme.RowSel : Theme.Soft); if (pick != null && right) Theme.Stroke(g, r, 10 * S, Theme.Green, 2); Tw(g, L.T(s), Draw.fBody, Theme.Ink, r.X + 12 * S, r.Y + 10 * S, r.Width - 24 * S); if (pick == null) { Act(r, s, () => { said[t.Id] = s; if (right) Lessons.Right(t.Id); }); Ring(g, r, s, 10 * S); } }
            y = oy + rows * (oh + 10 * S); if (pick != null) { T(g, pick == p[1] ? L.T("Right.") : L.T("Not quite - the answer is") + ": " + L.T(p[1]), Draw.fBody, Theme.LvText(pick == p[1] ? 0 : 2), x + 16 * S, y, w - 32 * S); y += 28 * S; } return y + 18 * S;
        }
        static float TermsPage(Graphics g, float x, float y, float w)
        {
            termBox.Hint = "DNS, MTU, jitter..."; Box(g, termBox, Mir(new RectangleF(x, y, Math.Min(360 * S, w), 38 * S), x, w)); y += 54 * S; string q = termBox.Text.Trim(); var l = Lessons.Terms.Where(t => q == "" || new[] { t["friendly"], L.T(t["friendly"]), t["tag"], L.T(t["tag"]) }.Any(z => z.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).OrderByDescending(t => q != "" && t["friendly"].StartsWith(q, StringComparison.OrdinalIgnoreCase)).ToList(); if (l.Count == 0) { T(g, L.T("Nothing matches - try another word."), Draw.fBody, Theme.Muted, x + 2 * S, y, w); return y + 40 * S; }
            foreach (var t in l.Take(q == "" ? 60 : 25)) { var ps = new[] { t["tag"], t["what"], t["why"] }.Where(z => z != "").Select(z => L.T(z)).ToArray(); float h = 40 * S + ps.Sum(z => Draw.Measure(z, Draw.fBody, (int)(w - 32 * S)).Height + 6 * S); if (y + h + oy > view.Y && y + oy < view.Bottom) { Card(g, new RectangleF(x, y, w, h)); T(g, L.T(t["friendly"]), Draw.fHead, Theme.Ink, x + 16 * S, y + 10 * S, w - 32 * S); float ty = y + 34 * S; for (int i = 0; i < ps.Length; i++) ty += Tw(g, ps[i], Draw.fBody, i == 0 ? Theme.Ink : Theme.Sub, x + 16 * S, ty, w - 32 * S) + 6 * S; } y += h + 10 * S; } if (q == "" && l.Count > 60) { T(g, L.F("{0} more: type to find one", (l.Count - 60).ToString(C)), Draw.fBody, Theme.Muted, x + 2 * S, y, w); y += 30 * S; } return y;
        }

        // ---------- Network Lab: a page of its own in the browser, made here from what this PC knows; the page asks nothing of any network
        static string Papers { get { string d = ""; try { foreach (var l in File.ReadLines(Path.Combine(Path.GetDirectoryName(Cfg.Dir), "user-dirs.dirs"))) if (l.StartsWith("XDG_DOCUMENTS_DIR=", StringComparison.Ordinal)) d = l.Substring(18).Trim('"').Replace("$HOME", Here.Home); } catch (IOException) { } catch (UnauthorizedAccessException) { } if (d == "" || !Directory.Exists(d) || d == Here.Home + "/") d = Path.Combine(Here.Home, "Documents"); return d; } }
        static float LabPage(Graphics g, float x, float y, float w)
        {
            y = Line(g, x, y, w, L.T("Draw your network the way an engineer would, then break one thing and watch the packet stop where it fails. It opens in your browser; nothing is sent.")); var j = Of("lab"); Action<string> open = v => Begin("lab", (k, put, stop) => MakeLab(v, s => { k.Status = s; Repaint(); }, put, stop)); if (j != null && (j.On || j.Rows.Count > 0)) y = Results(g, x, y, w, j) + 4 * S;
            y = Tiles(g, x, y, w, L.T("Start"), 250, 70, new List<Tuple<string, string, string, Action>> { Tuple.Create("lab", "Open the lab", "Your drawings, or a new one.", (Action)(() => open(""))), Tuple.Create("g:pulse", "Break it", "One thing fails. Can you find it?", (Action)(() => open("break"))) });
            return Tiles(g, x, y, w, L.T("Your own network"), 250, 70, new List<Tuple<string, string, string, Action>> { Tuple.Create("devices", "See my LAN", "Every device, and how fast each answers.", (Action)(() => open("lan"))), Tuple.Create("route", "My path", "The way to the internet now, router by router.", (Action)(() => open("path"))), Tuple.Create("wifi", "Wi-Fi around you", "The networks this PC hears, by channel.", (Action)(() => open("wifi"))) });
        }
        static void MakeLab(string v, Action<string> status, Action<int, string, string, string> put, System.Threading.CancellationToken stop)
        {
            string dir = Path.Combine(Papers, "AdeeboMeter"), file = Path.Combine(dir, "network-lab.html"), wifi = ""; if (v == "wifi") { status(L.T("Looking around...")); wifi = Tools.Whole("wifi_nearby", stop); } status(L.T(v == "lan" ? "Asking the devices on your network who they are (about 8 s)..." : v == "path" ? "Following the way there..." : "Making the page...")); string bad = Tools.Lab(v, file, wifi, status, stop); if (stop.IsCancellationRequested) return; status(""); if (bad != "") { put(2, "The lab couldn't be made", bad, ""); return; }
            // not in a hidden folder: a browser from the Snap store may not read those
            var i = new ProcessStartInfo("xdg-open") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }; i.ArgumentList.Add(file); try { var p = Process.Start(i); p.BeginOutputReadLine(); p.BeginErrorReadLine(); if (p.WaitForExit(4000) && p.ExitCode != 0) put(1, "No browser opened", file, "Open this file yourself."); else put(0, "It is open in your browser", file, "Drawings you make stay in that browser."); } catch (System.ComponentModel.Win32Exception) { put(1, "No browser opened", file, "Open this file yourself."); }
        }
    }
}
