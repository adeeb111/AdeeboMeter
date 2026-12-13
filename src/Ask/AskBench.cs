// Ask pilot bench: AdeeboMeter.exe --askbench. Measures, writes AdeeboMeter-askbench.txt next to the exe, and quits.
//   1. the app alone (widget only, no window) after a warm-up: the baseline
//   2. Ask opened: time until the page is ready; RAM of AdeeboMeter.exe and of the WebView2 processes it started
//   3. the 20 questions in ask/questions.txt plus a few extra: each answer, its kind, who answered (MindBot alone, or with AdeeboMeter's numbers
//      route), latency; for the first question of each kind the offered check is run (the bench answers Yes for
//      What's wrong? and the PC report only - they send test packets to the router and the internet, as the app does)
//   3b. MindBot's tabs (Chat, Memory with its map, Academy): each opened, measured and saved as a picture
//   4. Ask closed: RAM at 2, 10 and 30 s, and whether any WebView2 process is left
//   5. Network Lab opened the usual way (its Edge window), measured, then closed by the bench (only the processes on the
//      lab's own profile)
// All the time a heartbeat checks the window thread every 50 ms: the longest wait is how long the app could have
// looked hung. Every step has a timeout; the whole bench stops after 20 minutes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    static class AskBench
    {
        sealed class Mem { public double OwnPrivate, OwnWs, ViewPrivate, ViewWs; public int ViewProcs; public double Managed; public string Types = ""; }
        static readonly StringBuilder rep = new StringBuilder();
        static void W(string s) { rep.AppendLine(s); Program.Log("askbench: " + s); }
        static string Mb(double b) { return (b / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture); }

        // ---------- memory: this process, and every process under a root pid (the WebView2 browser and its children)
        /* off the window thread: a WMI query takes 100-200 ms, and the heartbeat must only see what Ask costs */
        static Task<Mem> MeasureOff(uint viewRoot, Func<string, bool> extra) { return Task.Factory.StartNew(() => Measure(viewRoot, extra)); }
        static Mem Measure(uint viewRoot, Func<string, bool> extra)
        {
            var m = new Mem();
            using (var me = Process.GetCurrentProcess()) { me.Refresh(); m.OwnPrivate = me.PrivateMemorySize64; m.OwnWs = me.WorkingSet64; }
            m.Managed = GC.GetTotalMemory(false);
            try
            {
                var rows = new List<Tuple<int, int, string, string>>();
                using (var q = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId, Name, CommandLine FROM Win32_Process WHERE Name='msedgewebview2.exe' OR Name='msedge.exe'"))
                    foreach (ManagementObject o in q.Get()) using (o) rows.Add(Tuple.Create(Convert.ToInt32(o["ProcessId"], CultureInfo.InvariantCulture), Convert.ToInt32(o["ParentProcessId"], CultureInfo.InvariantCulture), (o["Name"] as string) ?? "", (o["CommandLine"] as string) ?? ""));
                var mine = new HashSet<int>();
                int self = Process.GetCurrentProcess().Id;
                foreach (var r in rows) if (r.Item1 == viewRoot || (r.Item2 == self && r.Item3 == "msedgewebview2.exe") || (extra != null && extra(r.Item4))) mine.Add(r.Item1);
                for (int pass = 0; pass < 4; pass++) foreach (var r in rows) if (mine.Contains(r.Item2)) mine.Add(r.Item1);
                var byType = new SortedDictionary<string, double>(StringComparer.Ordinal);
                foreach (int pid in mine)
                {
                    try
                    {
                        using (var p = Process.GetProcessById(pid))
                        {
                            p.Refresh(); m.ViewPrivate += p.PrivateMemorySize64; m.ViewWs += p.WorkingSet64; m.ViewProcs++;
                            /* which kind of browser process: --type=renderer, gpu-process, utility (with its sub-type), crashpad-handler; none = the browser */
                            string cl = rows.Where(r => r.Item1 == pid).Select(r => r.Item4).FirstOrDefault() ?? "";
                            var t = System.Text.RegularExpressions.Regex.Match(cl, "--type=([\\w-]+)"); var u = System.Text.RegularExpressions.Regex.Match(cl, "--utility-sub-type=[\\w.]*?([A-Za-z]+)(Service)?\\b");
                            string k = t.Success ? t.Groups[1].Value + (u.Success ? ":" + u.Groups[1].Value : "") : "browser";
                            double v; byType.TryGetValue(k, out v); byType[k] = v + p.PrivateMemorySize64;
                        }
                    }
                    catch (ArgumentException) { } catch (InvalidOperationException) { }
                }
                m.Types = string.Join(", ", byType.Select(kv => kv.Key + " " + Mb(kv.Value)));
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; W("  (couldn't list browser processes: " + e.Message + ")"); }
            return m;
        }
        static string Line(string what, Mem m, Mem base0)
        {
            return what + ": AdeeboMeter.exe private " + Mb(m.OwnPrivate) + " MB (" + (m.OwnPrivate >= base0.OwnPrivate ? "+" : "") + Mb(m.OwnPrivate - base0.OwnPrivate) + "), working set " + Mb(m.OwnWs) +
                " MB, managed " + Mb(m.Managed) + " MB | browser processes " + m.ViewProcs + ": private " + Mb(m.ViewPrivate) + " MB, working set " + Mb(m.ViewWs) + " MB" + (m.Types != "" ? " [" + m.Types + "]" : "");
        }

        // ---------- the heartbeat: how late the window thread answers
        static System.Threading.Timer beat; static double worst; static int late100, late250, beats; static string worstWhen = "";
        static string phase = "start";
        static readonly Dictionary<string, double[]> byPhase = new Dictionary<string, double[]>(); static readonly List<string> phases = new List<string>();   /* window thread only */
        static void StartBeat(Control ui)
        {
            beat = new System.Threading.Timer(_ =>
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    ui.BeginInvoke((Action)(() =>
                    {
                        double ms = sw.Elapsed.TotalMilliseconds; beats++;
                        if (ms > 100) late100++; if (ms > 250) late250++;
                        if (ms > worst) { worst = ms; worstWhen = phase; }
                        double[] ph; if (!byPhase.TryGetValue(phase, out ph)) { ph = new double[4]; byPhase[phase] = ph; phases.Add(phase); }
                        ph[0]++; if (ms > 100) ph[1]++; if (ms > 250) ph[2]++; if (ms > ph[3]) ph[3] = ms;   /* beats, over 100, over 250, longest */
                    }));
                }
                catch (InvalidOperationException) { }
            }, null, 50, 50);
        }

        static Task Wait(int ms) { return Task.Delay(ms); }

        public static async void Run(Monitor m, Control ui, Action quit)
        {
            var all = Stopwatch.StartNew();
            var stopAll = new System.Windows.Forms.Timer { Interval = 20 * 60 * 1000 };
            stopAll.Tick += delegate { stopAll.Stop(); W("STOPPED: the bench ran 20 minutes."); Save(); quit(); }; stopAll.Start();
            try
            {
                W("Ask pilot bench - AdeeboMeter " + Program.Version + " - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                W("MindBot: " + Pin());
                string rv; var rd = WebView2Host.RuntimeDir(out rv); W("WebView2 Runtime: " + (rd == null ? "not found" : rv) + " | " + (Environment.Is64BitProcess ? "64-bit" : "32-bit") + " | " + Environment.OSVersion.VersionString + " | " + Environment.ProcessorCount + " CPUs");
                W("Budget (CLAUDE.md): AdeeboMeter.exe target 64 MB, hard maximum 99 MB. Browser processes are separate processes and are listed apart.");
                StartBeat(ui);
                phase = "warm-up"; await Wait(30000);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await Wait(2000);
                var base0 = await MeasureOff(0, null); W(""); W(Line("1. App alone (widget, no window, 30 s after start)", base0, base0));

                // 2. open
                phase = "opening Ask";
                var heard = new List<Dictionary<string, object>>(); TaskCompletionSource<Dictionary<string, object>> next = null;
                var w = AskWindow.Show(m); w.Bench = true;
                w.FromPage = d => { object t; d.TryGetValue("t", out t); if ((t as string) == "answered" || (t as string) == "heap") { heard.Add(d); var n = next; if (n != null) n.TrySetResult(d); } };
                var open = Stopwatch.StartNew();
                while (w.ReadyMs < 0 && open.ElapsedMilliseconds < 60000 && !w.IsDisposed) await Wait(100);
                W(""); W("2. Ask opened: " + (w.ReadyMs < 0 ? "NOT READY after 60 s" : "ready (page loaded, MindBot made, registry in) in " + open.ElapsedMilliseconds + " ms"));
                if (w.ReadyMs < 0) { Save(); quit(); return; }
                await Wait(3000);
                var opened = await MeasureOff(w.BrowserPid, null); W(Line("   open, idle", opened, base0));

                // 3. the questions
                phase = "answering";
                var qs = Questions(); var firstOfKind = new HashSet<string>(); var peak = opened; int n0 = 0;
                W(""); W("3. Questions (" + qs.Count + "). by: mindbot = MindBot alone; measure = MindBot asked AdeeboMeter for the numbers (its measure hook)");
                foreach (var q in qs)
                {
                    n0++; bool approve = q[0] != "extra" && firstOfKind.Add(q[0]);
                    next = new TaskCompletionSource<Dictionary<string, object>>();
                    w.Post(new Dictionary<string, object> { { "t", "ask" }, { "n", (double)n0 }, { "text", q[1] }, { "approve", approve } });
                    var done = await Task.WhenAny(next.Task, Task.Delay(approve ? 120000 : 30000));
                    var mm = await MeasureOff(w.BrowserPid, null); if (mm.OwnPrivate + mm.ViewPrivate > peak.OwnPrivate + peak.ViewPrivate) peak = mm;
                    if (done != next.Task) { W(" " + n0 + ". [" + q[0] + "] " + q[1] + " -> NO ANSWER in time"); continue; }
                    var a = next.Task.Result;
                    var lines = (a.ContainsKey("lines") ? a["lines"] as List<object> : null) ?? new List<object>();
                    var mb = a.ContainsKey("mindbot") ? a["mindbot"] as List<object> : null;
                    W(" " + n0 + ". [" + q[0] + "] " + q[1]);
                    W("    " + Num(a, "ms") + " ms, kind " + Str(a, "kind") + ", by " + Str(a, "by") + (a.ContainsKey("check") ? " | ran " + Str(a, "check") + " (bench said Yes): " + Num(a, "checkMs") + " ms, " + (a.ContainsKey("checkOk") && a["checkOk"] is bool && (bool)a["checkOk"] ? "ok" : "failed") : "") + " | page JS heap " + Mb(Num(a, "jsHeap")) + " MB");
                    if (mb != null) W("    MindBot said: " + Flat(mb));
                    W("    Shown: " + Flat(lines));
                }
                W(""); W(Line("   peak while answering", peak, base0));
            phase = "quiet after answering"; await Task.Delay(8000);   /* the window trims the browser's caches 4 s after the last answer */
            W(Line("   quiet 8 s after the last answer", await MeasureOff(w.BrowserPid, null), base0));
                W("   Requests refused (anything not the page's own folder): " + w.Blocked + (w.Blocked > 0 ? " - " + w.BlockedHosts : ""));

                // 3b. MindBot's tabs: each opened as a click would, measured, and pictured next to the report
                W(""); W("3b. Tabs (a picture of each: AdeeboMeter-askbench-<tab>.png)");
                w.TopMost = true;
                foreach (var pane in new[] { "chat", "mind", "academy" })
                {
                    phase = "tab " + pane;
                    next = new TaskCompletionSource<Dictionary<string, object>>();
                    var tt = Stopwatch.StartNew();
                    w.Post(new Dictionary<string, object> { { "t", "tab" }, { "pane", pane }, { "map", true } });
                    await Wait(2500);
                    w.Post(new Dictionary<string, object> { { "t", "heap" } });
                    await Task.WhenAny(next.Task, Task.Delay(5000));
                    var tm = await MeasureOff(w.BrowserPid, null);
                    string pic = Shot(w, pane);
                    W(Line("   " + pane + " (2.5 s after opening)", tm, base0) + " | page JS heap " + (next.Task.IsCompleted ? Mb(Num(next.Task.Result, "jsHeap")) : "?") + " MB | " + pic);
                }
                w.TopMost = false;

                // 3c. resting: the browser closes (as after 3 min in the background), then wakes; the chat must come back
                phase = "resting";
                W(""); W("3c. Resting (the browser closes after " + (AskWindow.RestAfterMs / 60000) + " min in the background) and waking");
                w.Rest(); await Wait(3000);
                W(Line("   resting, +3 s", await MeasureOff(0, null), base0) + (w.Resting ? "" : " | DID NOT REST"));
                phase = "waking"; var wake = Stopwatch.StartNew();
                w.Wake();
                while (w.ReadyMs < 0 && wake.ElapsedMilliseconds < 60000 && !w.IsDisposed) await Wait(100);
                W("   woke: page ready again in " + (w.ReadyMs < 0 ? "NOT READY after 60 s" : wake.ElapsedMilliseconds + " ms"));
                next = new TaskCompletionSource<Dictionary<string, object>>();
                w.Post(new Dictionary<string, object> { { "t", "heap" } });
                await Task.WhenAny(next.Task, Task.Delay(5000));
                object turns = next.Task.IsCompleted && next.Task.Result.ContainsKey("turns") ? next.Task.Result["turns"] : null;
                W("   chat after waking: " + (turns == null ? "? (the page didn't say)" : Convert.ToString(turns, CultureInfo.InvariantCulture) + " turns kept") + " | " + Line("awake", await MeasureOff(w.BrowserPid, null), base0));
                w.TopMost = true; await Wait(1500); W("   picture: " + Shot(w, "woke")); w.TopMost = false;

                // 4. close
                phase = "closing Ask";
                w.Close(); await Wait(2000);
                W(""); W(Line("4. Closed, +2 s", await MeasureOff(0, null), base0));
                await Wait(8000); W(Line("   closed, +10 s", await MeasureOff(0, null), base0));
                await Wait(20000); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await Wait(1000);
                W(Line("   closed, +30 s (after a GC)", await MeasureOff(0, null), base0));

                // 5. Network Lab, the same way the app opens it
                phase = "Network Lab";
                string labProfile = LabProfile(); string note = null;
                await Task.Factory.StartNew(() => { try { note = LabLink.Open(LabLink.PathJson(m, "server", "example.com", "Example", double.NaN, double.NaN, double.NaN), false); } catch (Exception e) { if (e is OutOfMemoryException) throw; note = e.Message; } });
                await Wait(10000);
                var lab = await MeasureOff(0, cl => labProfile != null && cl.IndexOf(labProfile, StringComparison.OrdinalIgnoreCase) >= 0);
                W(""); W("5. Network Lab (Edge app window, its own profile)" + (string.IsNullOrEmpty(note) ? "" : " - " + note)); W(Line("   open, 10 s", lab, base0));
                if (labProfile != null) foreach (var p in LabPids(labProfile)) { try { using (var pr = Process.GetProcessById(p)) pr.Kill(); } catch (ArgumentException) { } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

                beat.Dispose();
                W(""); W("Window thread heartbeat (every 50 ms, " + beats + " beats): longest wait " + worst.ToString("0", CultureInfo.InvariantCulture) + " ms (during " + worstWhen + "), " + late100 + " over 100 ms, " + late250 + " over 250 ms");
                foreach (var p in phases) { var ph = byPhase[p]; W("   " + p + ": " + ph[0].ToString("0", CultureInfo.InvariantCulture) + " beats, " + ph[1].ToString("0", CultureInfo.InvariantCulture) + " over 100 ms, " + ph[2].ToString("0", CultureInfo.InvariantCulture) + " over 250 ms, longest " + ph[3].ToString("0", CultureInfo.InvariantCulture) + " ms"); }
                W("Bench time " + (all.ElapsedMilliseconds / 1000) + " s");
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; W("BENCH FAILED: " + e); }
            stopAll.Stop(); Save(); quit();
        }

        /* the window as it is on screen (WebView2 draws through the compositor, so the screen is read, not the window) */
        static string Shot(Form w, string name)
        {
            try
            {
                string f = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? ".", "AdeeboMeter-askbench-" + name + ".png");
                var r = w.Bounds;
                using (var bmp = new System.Drawing.Bitmap(r.Width, r.Height))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, System.Drawing.Point.Empty, r.Size);
                    bmp.Save(f, System.Drawing.Imaging.ImageFormat.Png);
                }
                return Path.GetFileName(f);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return "no picture (" + e.Message + ")"; }
        }

        static string Str(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        static double Num(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v is double ? (double)v : -1; }
        static string Flat(List<object> l) { var s = string.Join(" / ", l.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))).Replace("\r", " ").Replace("\n", " "); return s.Length > 600 ? s.Substring(0, 600) + "..." : s; }

        static List<string[]> Questions()
        {
            var l = new List<string[]>();
            string f = Path.Combine(AskWindow.Folder, "questions.txt");
            foreach (var raw in File.ReadAllLines(f)) { var s = raw.Trim(); if (s == "" || s[0] == '#') continue; int b = s.IndexOf('|'); if (b > 0) l.Add(new[] { s.Substring(0, b), s.Substring(b + 1) }); }
            foreach (var x in new[] { "hi", "what can you do", "what does where's the break do", "run a speed test", "talk like a pirate", "switch to roast mood", "mi internet esta lento", "\u0986\u09AE\u09BE\u09B0 \u0987\u09A8\u09CD\u099F\u09BE\u09B0\u09A8\u09C7\u099F \u09A7\u09C0\u09B0", "asdkjh qwe" }) l.Add(new[] { "extra", x });
            return l;
        }
        static string Pin() { try { var p = Path.Combine(AskWindow.Folder, "MINDBOT-PIN.txt"); return File.Exists(p) ? File.ReadAllLines(p).FirstOrDefault(x => x.StartsWith("commit", StringComparison.Ordinal)) ?? "?" : "no pin file"; } catch (IOException) { return "?"; } }
        static string LabProfile() { try { return LabLink.Profile; } catch (Exception e) { if (e is OutOfMemoryException) throw; return null; } }
        static List<int> LabPids(string profile)
        {
            var l = new List<int>();
            using (var q = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='msedge.exe'"))
                foreach (ManagementObject o in q.Get()) using (o) { var cl = (o["CommandLine"] as string) ?? ""; if (cl.IndexOf(profile, StringComparison.OrdinalIgnoreCase) >= 0) l.Add(Convert.ToInt32(o["ProcessId"], CultureInfo.InvariantCulture)); }
            return l;
        }
        static void Save()
        {
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? ".", "AdeeboMeter-askbench.txt"), rep.ToString(), new UTF8Encoding(false)); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("askbench: couldn't save - " + e.Message); }
        }
    }
}
