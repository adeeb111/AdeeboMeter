// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 2 Jan 2027: what moves, moves on one timer that stops by itself; the keyboard, Motion off and a hidden page never start it
    static partial class SelfTest
    {
        static partial void MotionTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("motion: one timer, only while something moves; the speeds and the setting", () =>
            {
                var bad = new List<string>(); int was = Cfg.Motion, lv = Motion.TestLevel, n0 = Motion.Running; string pre = Cfg.Preset;
                try
                {
                    int a = 0, b = 0, ended = 0; Motion.Run(null, "t1", () => ++a < 3, () => ended++); Motion.Run(null, "t2", () => ++b < 2, () => ended++, 30); if (Motion.Running != n0 + 2 || !Motion.Ticking) bad.Add("didn't start");
                    var sw = System.Diagnostics.Stopwatch.StartNew(); while (Motion.Running > n0 && sw.ElapsedMilliseconds < 3000) { Application.DoEvents(); System.Threading.Thread.Sleep(1); } if (a != 3 || b != 2 || ended != 2) bad.Add("frames " + a + " " + b + " ended " + ended); if (n0 == 0 && Motion.Ticking) bad.Add("the timer runs on");
                    Motion.Run(null, "t3", () => true, () => ended++); Motion.Run(null, "t3", () => true, () => ended++); if (Motion.Running != n0 + 1 || ended != 3) bad.Add("the same one twice"); Motion.Stop(null, "t3"); if (ended != 4 || Motion.Running != n0) bad.Add("stop");
                    using (var gone = new Panel()) { Motion.Run(gone, "x", () => true); gone.Visible = false; Motion.Tick(); if (Motion.Running != n0) bad.Add("a hidden part keeps moving"); }
                    if (Motion.Out(0) != 0 || Motion.Out(1) != 1 || Motion.Out(0.3) < 0.75f || Motion.InOut(0.5) < 0.4f || Motion.InOut(0.5) > 0.6f || Motion.InOut(0.15) > 0.1f || Motion.Out(double.NaN) != 0) bad.Add("the curves"); float last = 0; for (int i = 1; i <= 50; i++) { float v = Motion.InOut(i / 50.0); if (v < last - 0.002f) bad.Add("a curve turns back"); last = v; }
                    Motion.TestLevel = -1; Cfg.Motion = 2; if (Motion.Level != 0) bad.Add("Off"); Cfg.Preset = "penny"; Cfg.Motion = 1; if (Motion.Level != 0) bad.Add("Penny mode moves"); Cfg.Preset = "x"; if (Motion.Level != 1 && !SystemInformation.TerminalServerSession || Motion.On) bad.Add("Reduced");
                    Cfg.Motion = 2; if (!Cfg.Lines().Contains("motion=2")) bad.Add("not saved"); Cfg.Motion = 0; if (Cfg.Lines().Any(l => l.StartsWith("motion=", StringComparison.Ordinal))) bad.Add("the default is written");
                }
                finally { Cfg.Motion = was; Cfg.Preset = pre; Motion.TestLevel = lv; }
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
            T("motion, Packet Journey: every step half way, the keyboard instant, sliding, letting go, the bits, Reduced, Off", () => { using (var icon = Theme.MakeIcon(32)) using (var v = new FullView(icon, M)) { string s = v.WalkMotionCheck(); if (s != "") throw new Exception(s); } });
            T("motion, Home: a ring, the needle, a count, waiting shapes and the map lines start, rest, and rest where Motion off does", () => { var v = new FullView(null, M); try { v.WindowState = FormWindowState.Normal; v.Opacity = 0; v.ShowInTaskbar = false; v.Size = new System.Drawing.Size(1180, 800); v.Show(); Application.DoEvents(); string s = v.HomeMotionCheck(); if (s != "") throw new Exception(s); } finally { v.Close(); v.Dispose(); } });
            T("motion, History: a day turns into another, the knob, the reading, flicking the days; they rest where Motion off does", () => { var v = new FullView(null, M); try { v.WindowState = FormWindowState.Normal; v.Opacity = 0; v.ShowInTaskbar = false; v.Size = new System.Drawing.Size(1180, 800); v.Show(); Application.DoEvents(); string s = v.HistoryMotionCheck(); if (s != "") throw new Exception(s); } finally { v.Close(); v.Dispose(); } });
            T("motion, Ask: the question box lights up only after 0.3 s, and Motion off reaches the page", () =>
            {
                string dir = AskFiles.Folder; if (dir == null) throw new Exception("this version's Ask page isn't beside the program");
                string css = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "adeeboask.css")), app = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "app.js")), own = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "mindbot.css"));
                if (!css.Contains("body:has(.typing) .ask::before { opacity: 0.85; transition: opacity 220ms ease-out 300ms; }")) throw new Exception("the 0.3 s wait");
                if (!css.Contains(":root[data-motion=\"off\"] .ask::before { transition-duration: 0s; }")) throw new Exception("Motion off");
                /* MindBot's own names: the sign it puts up while it works, and the box itself */
                if (!app.Contains("typing") || !own.Contains(".typing i") || !own.Contains(".ask {")) throw new Exception("MindBot's page names its waiting sign or its box differently now");
            });
            T("motion, everyday: the side bar, tabs, hover, press, done, hold, Undo; keyboard instant, Off the same picture", () => { var v = new FullView(null, M); try { v.WindowState = FormWindowState.Normal; v.Opacity = 0; v.ShowInTaskbar = false; v.Show(); Application.DoEvents(); string s = v.EverydayCheck(); if (s != "") throw new Exception(s); } finally { v.Close(); v.Dispose(); } });
        }
    }
}
