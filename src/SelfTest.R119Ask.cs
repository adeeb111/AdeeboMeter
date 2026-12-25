// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        static partial void R119AskTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("r119 ask: the window's size follows the screen's scale, fits a small screen, and is kept where it was left", () =>
            {
                var bad = new List<string>(); var frame = new Size(16, 39); var min = new Size(360, 440);
                Action<string, object, object> eq = (what, got, want) => { if (!Equals(got, want)) bad.Add(what + ": " + got + ", wanted " + want); };
                eq("100%", AskWindow.FirstBounds(new Rectangle(0, 0, 1920, 1040), 1f, frame), new Rectangle(1280, 217, 616, 799));
                eq("125%", AskWindow.FirstBounds(new Rectangle(0, 0, 1920, 1020), 1.25f, frame).Size, new Size(766, 960));
                eq("a second screen on the left", AskWindow.FirstBounds(new Rectangle(-1920, 0, 1920, 1040), 1f, frame).X, -640);
                var small = AskWindow.FirstBounds(new Rectangle(0, 0, 1366, 728), 1.5f, frame); if (!new Rectangle(0, 0, 1366, 728).Contains(small)) bad.Add("small laptop: " + small);
                var one = new[] { new Rectangle(0, 0, 1920, 1020) };
                eq("kept", AskWindow.KeptBounds("100,50,800,900", one, min), (Rectangle?)new Rectangle(100, 50, 800, 900));
                eq("kept, half off the edge", AskWindow.KeptBounds("1500,300,800,900", one, min), (Rectangle?)new Rectangle(1120, 120, 800, 900));
                eq("kept, bigger than the screen now", AskWindow.KeptBounds("0,0,3000,2000", one, min), (Rectangle?)one[0]);
                eq("kept on a screen that is gone", AskWindow.KeptBounds("2500,100,800,900", one, min), null);
                foreach (var junk in new[] { null, "", "1,2,3", "a,b,c,d", "0,0,0,0", "0,0,-5,100" }) eq("junk \"" + junk + "\"", AskWindow.KeptBounds(junk, one, min), null);
                string was = Cfg.AskAt;
                try { Cfg.Read("askat", "-10,20,700,800"); eq("setting read", Cfg.AskAt, "-10,20,700,800"); Cfg.Read("askat", "1,2;evil"); eq("bad setting", Cfg.AskAt, ""); if (!Cfg.Known.Contains("askat")) bad.Add("askat isn't a known setting"); }
                finally { Cfg.AskAt = was; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119: Ask says what a check is pointed at before you press Run", () =>
            {
                Func<string, string> q = t => AskWindow.What("run_check", new Dictionary<string, object> { { "id", "http" }, { "inputs", new List<object> { t, "" } } });
                if (!q("nas.local/admin").Contains("nas.local/admin")) throw new Exception("no address: " + q("nas.local/admin"));
                string l = q("good.example." + new string('a', 200) + ".evil.example\r\n\u202Ex"); if (!l.Contains("good.example") || !l.Contains("evil.example") || l.Contains("\n") || l.Contains("\u202E") || l.Length > 180) throw new Exception("long or hidden text: " + l);
                if (AskWindow.What("run_check", new Dictionary<string, object> { { "id", "mtu" } }).Contains(" on ")) throw new Exception("an address that isn't there");
            });
            T("r119: the catching-up card waits while the app wakes up, and never covers another program", () =>
            {
                if (FullView.CardDue(60, false, false)) throw new Exception("over another program");
                if (FullView.CardDue(4, true, true) || !FullView.CardDue(12, true, true)) throw new Exception("just woken: 4 s is waking, 12 s is a freeze");
                if (FullView.CardDue(2.5, true, false) || !FullView.CardDue(3.1, true, false)) throw new Exception("in use: from 3 s");
            });
            T("r119: the window's code is made ready before its first opening", () =>
            {
                int gone; int n = Warm.Compile(out gone); if (n < 90 || gone > 8) throw new Exception(n + " pieces, " + gone + " names no longer there - update Warm.List");
                sb.AppendLine("      " + n + " pieces ready, " + gone + " names gone");
            });
            T("r119: the window made narrower before it was ever shown, in Arabic and French (this ended the app)", () =>
            {
                bool ask = Cfg.AskOn; string was = L.Code;
                try
                {
                    Cfg.AskOn = true;
                    foreach (var code in new[] { "ar", "fr" })
                    {
                        L.Use(code);
                        using (var f = new FullView(SystemIcons.Application, M))
                        {
                            f.StartPosition = System.Windows.Forms.FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.CreateControl();
                            for (int w = 1500; w >= 950; w -= 1) f.Width = w;
                            f.Width = 1500; f.Debug("security", null, null); string bad = f.TestTabFit(); if (bad != "") throw new Exception(code + ": " + bad);
                        }
                    }
                }
                finally { Cfg.AskOn = ask; L.Use(was); }
            });
            T("r119: time since Windows started, also after 25 days", () =>
            {
                double up = Native.UpMs(), low = (uint)Environment.TickCount;
                if (up <= 0 || Math.Abs(up % 4294967296.0 - low) > 5000) throw new Exception("up " + up + " ms, the short count " + low);
            });
            T("r119: every question that takes an input says so to an assistant", () =>
            {
                var bad = new List<string>();
                foreach (var t in Mcp.Tools) if (t[2] != "" && ((Dictionary<string, object>)Mcp.Schema(t)["properties"]).Count == 0) bad.Add(t[0] + " (" + t[2] + ")");
                if (bad.Count > 0) throw new Exception("no input in the schema: " + string.Join(", ", bad));
            });
            T("r119: the list of the PC's parts has a file of its own", () =>
            {
                if (Store.PathOf(Parts.ListFile).Equals(FileCrypt.PartsFile, StringComparison.OrdinalIgnoreCase)) throw new Exception("file encryption deletes " + Parts.ListFile + " at every start");
            });
            T("r119: a real disk named like a cloud drive is still checked", () =>
            {
                foreach (var l in new[] { "Box", "MEGA", "sync", "Google Drive", "Dropbox (Home)" }) if (!Storage.CloudLabel(l)) throw new Exception("missed: " + l);
                foreach (var l in new[] { "", "Sync backup", "Box of photos", "Megan's disk", "Data" }) if (Storage.CloudLabel(l)) throw new Exception("taken for a cloud: " + l);
            });
        }
    }
}
