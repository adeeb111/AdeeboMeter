// AdeeboMeter's window on Linux - My Machines: the page (drawn by src/Look/MachinesView.cs, as on Windows) and its part of Settings.
// The engine does the work; without a word from Settings it's off, and the side bar doesn't show it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    static partial class Win
    {
        static readonly MachinesView all = new MachinesView(); static Dictionary<string, object> mates; static DateTime matesAt = DateTime.MinValue; static bool matesBusy; static string matesSaid = "", mateCode = "", mateAddr = ""; static DateTime codeAt = DateTime.MinValue; static bool joining;
        static readonly Field codeBox = new Field { Name = "code", Hint = "K7QF-2M8P-9DXR" }, addrBox = new Field { Name = "addr", Hint = "192.168.1.40" };
        static bool MatesOn { get { return D.B("machines.on"); } }
        static bool Together1 { get { return Tab == "machines" || Tab == "mcompare" || Tab == "mdetail"; } }
        static object[][] Shown { get { return MatesOn || Together1 ? Secs : Secs.Where(s => (string)s[0] != "machines").ToArray(); } }
        // one word to the engine, off the paint. The list comes along when the page or Settings is open
        static void Mates(string what, params object[] more)
        {
            if (matesBusy) return; matesBusy = true; var q = Report1.Map(more); q["do"] = what; new Thread(() =>
            {
                Dictionary<string, object> d = null; try { d = Link.Machines(q); if (d != null && Report1.S(d, "problem") == "" && what != "view" && what != "fresh" && what != "add") d = Link.Machines(Report1.Map("do", "view")) ?? d; } catch (Exception e) { Program.Log(e.ToString()); }
                Invoke(() =>
                {
                    matesBusy = false; matesAt = DateTime.UtcNow; if (d == null) { matesSaid = "AdeeboMeter's engine didn't answer. It may be older than this window."; Repaint(); return; } matesSaid = Report1.S(d, "problem"); if (what == "add" && matesSaid == "") { mateCode = Report1.S(d, "code"); mateAddr = Report1.S(d, "address"); codeAt = DateTime.UtcNow; } if (what == "join" && matesSaid == "") { joining = false; codeBox.Text = addrBox.Text = ""; }
                    var view = Report1.Get(d, "view") as Dictionary<string, object> ?? (what == "add" || matesSaid != "" ? all.All : null); if (what != "add" && matesSaid == "" || mates == null) mates = d; all.All = view; all.Me = Report1.S(d, "me"); all.Trouble = Report1.S(d, "trouble"); if (Report1.S(d, "at") != "") all.At = Report1.Time(Report1.S(d, "at")); Repaint();
                });
            }) { IsBackground = true, Name = "machines" }.Start(); Repaint();
        }
        internal static Action<Action> Invoke = a => a();
        static void MatesSoon() { if (!matesBusy && (DateTime.UtcNow - matesAt).TotalSeconds > (mates == null ? 5 : 300)) Mates("view"); }
        static float MachinesPage(Graphics g, float x, float y, float w)
        {
            MatesSoon(); if (mates != null && !Now.Get(mates, "on").Equals(true) && !Now.Get(mates, "joined").Equals(true)) { y = Line(g, x, y, w, L.T("My Machines is off. Switch it on in Settings.")); return Btn(g, L.T("Open Settings"), x, y, true, () => Go("settings")).Bottom + 12 * S; }
            all.Busy = matesBusy; all.Act = Act; all.Repaint = Repaint; all.Check = () => Mates("fresh"); all.Say = Say.It; all.Page = Tab == "mcompare" ? 1 : Tab == "mdetail" ? 2 : 0; all.Open = p => Go(p == 1 ? "mcompare" : p == 2 ? "mdetail" : "machines"); return all.Paint(g, x, y, w);
        }
        static float MachinesSet(Graphics g, float x, float y, float w)
        {
            T(g, L.T("My Machines"), Draw.fHead, Theme.Ink, x + 2 * S, y, w); y += 28 * S; if (D.Trouble != "") return Line(g, x, y, w, L.T("AdeeboMeter's engine isn't running.")); MatesSoon(); bool on = mates != null && Now.Get(mates, "on").Equals(true), joined = mates != null && Now.Get(mates, "joined").Equals(true);
            string is1 = on ? "on" : joined || joining ? "join" : "off"; y = Pills(g, x, y, w, new[] { new[] { "off", L.T("Off") }, new[] { "on", L.T("This one collects") }, new[] { "join", L.T("It sends to another one") } }, is1, s => { if (s == is1) return; mateCode = ""; joining = s == "join"; if (on) Mates("off"); else if (joined) Mates("leave"); else if (s == "on") Mates("on"); Repaint(); });
            y = Line(g, x, y, w, matesSaid != "" ? L.T(matesSaid) : L.T(is1 == "on" ? "The others leave their report here. This device keeps the history, so pick one that is always on." : is1 == "join" ? joined ? "This one sends its report by itself. It never waits for others." : "Type the code from the machine that collects." : "See your other computers in one place. Read only, and only on your home network."));
            if (is1 == "join" && !joined) { codeBox.Enter = addrBox.Enter = () => Mates("join", "code", codeBox.Text, "address", addrBox.Text); float bw = Math.Min(190 * S, (w - 120 * S) / 2); Box(g, codeBox, Mir(new RectangleF(x, y, bw, 34 * S), x, w)); Box(g, addrBox, Mir(new RectangleF(x + bw + 10 * S, y, bw, 34 * S), x, w)); string t = L.T(matesBusy ? "Pairing..." : "Pair"); float pw = Mw(t, Draw.fBtn) + 28 * S; Btn(g, t, L.IsRtl ? x + w - 2 * bw - 20 * S - pw : x + 2 * bw + 20 * S, y, true, codeBox.Enter); y += 42 * S; return Line(g, x, y, w, L.T("The address is only needed when it isn't found by itself.")) + 4 * S; }
            if (!on && !joined) return y + 4 * S; T(g, L.T("How often to collect"), Draw.fBodyB, Theme.Ink, x + 2 * S, y, w); y += 24 * S; double ev = Report1.N(mates, "every"); y = Pills(g, x, y, w, new[] { new[] { "24", L.T("Once a day") }, new[] { "12", L.T("Every 12 hours") }, new[] { "6", L.T("Every 6 hours") }, new[] { "1", L.T("Every hour") } }, double.IsNaN(ev) ? "24" : ev.ToString("0", C), s => Mates("every", "hours", double.Parse(s, C)));
            var l = Report1.L(all.All, "machines"); foreach (var m in l) { string id = Report1.S(m, "id"), n = Report1.S(m, "name"); if (id == "" && on || id == all.Me) continue; if (id == "") { T(g, n, Draw.fBodyB, Theme.Ink, x + 2 * S, y + 8 * S, w * 0.6f); T(g, L.T("collects"), Draw.fBody, Theme.Sub, L.IsRtl ? x : x + w * 0.6f, y + 8 * S, w * 0.4f, StringAlignment.Far); y += 38 * S; continue; } T(g, n + "  \u00b7  " + Report1.S(m, "system"), Draw.fBody, Theme.Ink, L.IsRtl ? x + 260 * S : x + 2 * S, y + 8 * S, w - 262 * S); string rm = L.T("Remove"); float rw = Mw(rm, Draw.fBtn) + 28 * S; string al = L.T("Always on"); bool yes = Now.Get(m, "always") as bool? == true; float aw2 = Mw(al, Draw.fBody) + 26 * S; var ar = new RectangleF(L.IsRtl ? x + rw + 10 * S : x + w - rw - 10 * S - aw2, y + 2 * S, aw2, 30 * S); var ac = Kit.Pick(g, ar, yes); T(g, al, Draw.fBody, ac, ar.X, ar.Y + (ar.Height - Draw.fBody.GetHeight()) / 2, aw2, StringAlignment.Center); Act(ar, al, () => Mates("always", "id", id, "on", !yes)); Btn(g, rm, L.IsRtl ? x : x + w - rw, y, false, () => Mates("remove", "id", id)); y += 40 * S; }
            bool code = mateCode != "" && (DateTime.UtcNow - codeAt).TotalMinutes < 5; if (code) { var r = new RectangleF(x, y, w, 74 * S); Theme.Fill(g, r, Kit.RBtn * S, Theme.Soft); T(g, L.Iso(mateCode) + (mateAddr == "" ? "" : "     " + L.Iso(mateAddr)), Draw.fBig, Theme.Ink, x + 16 * S, y + 10 * S, w - 32 * S); T(g, L.T("Type this in Settings on the other machine. It works once, for five minutes."), Draw.fSmall, Theme.Sub, x + 16 * S, y + 46 * S, w - 32 * S); y += 84 * S; }
            string ad = L.T(code ? "Another code" : "Add a machine"); float aw = Mw(ad, Draw.fBtn) + 28 * S; Btn(g, ad, L.IsRtl ? x + w - aw : x, y, !code, () => Mates("add")); return y + 48 * S;
        }
    }
}
