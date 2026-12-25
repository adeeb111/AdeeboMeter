// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Text;

namespace AdeeboMeter
{
    // 19 Dec PC review fixes - My apps, events, What's happened
    static partial class SelfTest
    {
        static partial void Pc19eTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("pc19: My apps - crashes matched by the program's path, a capped read says at least", () =>
            {
                var bad = new List<string>();
                Func<string, string, string> ev = (name, path) => "<Event><EventData><Data Name='AppName'>" + name + "</Data><Data Name='AppVersion'>1.0</Data>" + (path != "" ? "<Data Name='AppPath'>" + path + "</Data>" : "") + "</EventData></Event>";
                var log = FullView.AppsParseCrashes(new[] {
                    ev("Update.exe", @"C:\Users\u\AppData\Local\Other\Update.exe"),   /* another app's Update.exe */
                    ev("Update.exe", @"C:\Program Files\Acme\Update.exe"),
                    ev("acme.exe", @"\\?\C:\Program Files\Acme\bin\acme.exe"),
                    ev("acme.exe", ""),                                                /* no path: by name */
                    "<Event><EventData><Data>notanexe</Data></EventData></Event>" });
                if (log.Ev.Count != 4) bad.Add(log.Ev.Count + " events parsed, not 4");
                else if (log.Ev[2][1] != @"C:\Program Files\Acme\bin\acme.exe" || log.Ev[0][0] != "Update.exe") bad.Add("parsed " + log.Ev[2][0] + " / " + log.Ev[2][1]);
                var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "update.exe", "acme.exe" };
                int n = FullView.AppsCountCrashes(log, exes, @"C:\Program Files\Acme\", "");
                if (n != 3) bad.Add(n + " crashes for Acme, not 3 (another app's Update.exe counted?)");
                if (FullView.AppsCountCrashes(log, exes, "", "") != 4) bad.Add("no folder and no program: by name, all 4");
                if (FullView.AppsCrashText(3, true) == FullView.AppsCrashText(3, false) || FullView.AppsCrashText(0, true) == FullView.AppsCrashText(0, false)) bad.Add("a capped read reads like a full count");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: My apps - Windows' estimate is \"about\" under Size and in the total; facts keyed per install", () =>
            {
                var bad = new List<string>();
                var est = new Storage.App { Name = "Acme", RegKb = 1024 * 1024 }; var walked = new Storage.App { Name = "Acme", Measured = 1L << 30, RegKb = 1024 * 1024 };
                if (!FullView.AppsEstimated(est) || FullView.AppsEstimated(walked)) bad.Add("estimate not told from a counted folder");
                if (FullView.AppsSizeText(est.Known, true) == FullView.AppsSizeText(est.Known, false)) bad.Add("an estimate prints like a count");
                if (FullView.AppsSizeText(est.Known, true).IndexOf(Storage.Size(est.Known), StringComparison.Ordinal) < 0) bad.Add("the size went missing: " + FullView.AppsSizeText(est.Known, true));
                var user = new Storage.App { Name = "Acme", Publisher = "Acme Inc", Install = @"C:\Users\u\AppData\Local\Programs\Acme" };
                var machine = new Storage.App { Name = "Acme", Publisher = "Acme Inc", Install = @"C:\Program Files\Acme" };
                if (FullView.AppKey(user) == FullView.AppKey(machine)) bad.Add("a per-user and a machine-wide install share one key");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: My apps in Arabic - rows mirrored, each size kept with its unit", () =>
            {
                var bad = new List<string>(); string was = L.Code;
                try
                {
                    L.Use("ar");
                    var r = FullView.AppsM(new RectangleF(10, 5, 20, 8), 0, 100);
                    if (Math.Abs(r.X - 70) > 0.01 || r.Width != 20 || r.Y != 5) bad.Add("not mirrored: " + r);
                    var p = FullView.AppsM(new PointF(90, 3), 0, 100); if (Math.Abs(p.X - 10) > 0.01) bad.Add("point not mirrored: " + p);
                    string sz = FullView.AppsSizeText(21L << 30, false);
                    if (!sz.StartsWith(L.Lrm, StringComparison.Ordinal) || !sz.EndsWith(L.Lrm, StringComparison.Ordinal)) bad.Add("\"21 GB\" not kept in one piece");
                    L.Use("en");
                    if (FullView.AppsM(new RectangleF(10, 5, 20, 8), 0, 100).X != 10) bad.Add("mirrored in English");
                }
                finally { L.Use(was); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("21 Dec: every page's buttons - inside the page, never over each other, the ones that only move around pressed", () =>
            {
                var bad = new List<string>(); string was = L.Code;
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                try
                {
                    bad.AddRange(fv.ButtonSweep(true).Select(z => "English: " + z));
                    L.Use("ar"); bad.AddRange(fv.ButtonSweep(false).Select(z => "Arabic: " + z));
                }
                finally { L.Use(was); fv.Close(); fv.Dispose(); }
                if (bad.Count > 0) throw new InvalidOperationException(bad.Count + " - " + string.Join("; ", bad.Take(40)));
            });
            T("1.1.9: Passport - kept apps as tiles, the ones with a problem first, a click opens one; one row above an open passport", () =>
            {
                string bad; string was = L.Code;
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                try { L.Use("en"); bad = fv.PassTilesCheck(); }
                finally { L.Use(was); fv.Close(); fv.Dispose(); }
                if (bad != "") throw new InvalidOperationException(bad);
            });
            T("21 Dec: the new pages in Arabic - drawn mirrored, their click areas with them, text and icons kept readable", () =>
            {
                var bad = new List<string>(); string was = L.Code;
                var fv = new FullView(null, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                try
                {
                    L.Use("ar"); bad.AddRange(fv.MirTest().Select(z => "Arabic: " + z));
                    L.Use("en"); bad.AddRange(fv.MirTest().Select(z => "English: " + z));
                }
                finally { L.Use(was); fv.Close(); fv.Dispose(); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: a shutdown in another Windows language is never called a restart", () =>
            {
                var bad = new List<string>();
                if (PcEvents.Kind1074("power off") != "Shut down by " || PcEvents.Kind1074("restart") != "Restart asked for by ") bad.Add("English");
                if (PcEvents.Kind1074("Arr\u00eater") != "Shut down by " || PcEvents.Kind1074("Ausschalten") != "Shut down by " || PcEvents.Kind1074("apagar") != "Shut down by ") bad.Add("French, German or Spanish shutdown");
                if (PcEvents.Kind1074("Red\u00e9marrer") != "Restart asked for by " || PcEvents.Kind1074("Neu starten") != "Restart asked for by ") bad.Add("French or German restart");
                if (PcEvents.Kind1074("\u518d\u8d77\u52d5") != "Shutdown or restart asked for by " || PcEvents.Kind1074("") != "Shutdown or restart asked for by ") bad.Add("an unknown word was guessed");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: What's happened - the page gets copies, a line folding meanwhile can't break its paint", () =>
            {
                var bad = new List<string>(); string was = Notes.File;
                try
                {
                    Notes.File = "notes-selftest-pc19e.txt"; Store.Delete(Notes.File); Notes.Reload();   /* not the user's own list */
                    var t0 = DateTime.Now.AddMinutes(-20); if (t0.AddMinutes(5).Date != t0.Date) t0 = DateTime.Today;   /* both times on one day, or they don't fold */
                    Notes.LogAt(t0, "", "wifi", 1, "Wi-Fi dropped", "", "");
                    var got = Notes.Recent(); var line = got.FirstOrDefault(n => n.Kind == "wifi");
                    if (line == null) bad.Add("the line wasn't kept");
                    else
                    {
                        int before = line.Times.Count;
                        using (IEnumerator<DateTime> e = line.Times.GetEnumerator())   /* boxed: a struct enumerator in a using is a read-only copy */
                        {
                            e.MoveNext();
                            Notes.LogAt(t0.AddMinutes(5), "", "wifi", 1, "Wi-Fi dropped", "", "");   /* folds into the same line: its Times changes */
                            try { e.MoveNext(); } catch (InvalidOperationException) { bad.Add("the handed-out Times was changed under the walk"); }
                        }
                        if (line.Times.Count != before) bad.Add("the copy changed");
                        var again = Notes.Recent().FirstOrDefault(n => n.Kind == "wifi");
                        if (again == null || again.Times.Count != 2) bad.Add("the fold didn't happen");
                        else if ((again.Of ?? again) != (line.Of ?? line)) bad.Add("two copies of one line don't lead to the same live line (Details would close)");
                    }
                }
                finally { Notes.File = was; Notes.Reload(); Store.Delete("notes-selftest-pc19e.txt"); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
