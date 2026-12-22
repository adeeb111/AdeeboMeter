// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // 21 Dec (the AI agent view): the local AI lab - the models on this PC (Ollama's list with Look at Ollama on, LM Studio's
    // files), whether each fits the graphics card now, how much of a loaded model is on the CPU (slower), a speed test you
    // start (one short answer from your own Ollama: tokens per second, time to the first token, load time), and the model and
    // agent folders on disk once a day (size, growth, the same big file twice). Ollama is asked on 127.0.0.1 only.
    static class AgentLab
    {
        public sealed class Model { public string Name = "", Where = ""; public double Mb; public string Fit = ""; }   /* Fit: gpu, partly, no */
        static volatile List<Model> models = new List<Model>(); static DateTime modelsAt = DateTime.MinValue; static volatile bool busy;
        static DateTime psAt = DateTime.MinValue;
        public static List<Model> Models() { return models; }
        // 21 Dec (duplicate reads): Ollama's /api/ps, one cached read for everyone - the loaded models with their size and how much
        // of it sits in the graphics card's memory. {name, size bytes, size_vram bytes}; empty when Ollama isn't answering
        static readonly object psK = new object(); static List<Tuple<string, double, double>> psList = new List<Tuple<string, double, double>>();
        public static List<Tuple<string, double, double>> Ps(int maxSec)
        {
            lock (psK)
            {
                if (Clock.Since(psAt).TotalSeconds <= maxSec) return psList;
                psAt = DateTime.UtcNow; var l = new List<Tuple<string, double, double>>();
                try
                {
                    var j = Json.Parse(HttpSmall.Get("http://127.0.0.1:11434/api/ps", 64) ?? "") as Dictionary<string, object>; object ms;
                    if (j != null && j.TryGetValue("models", out ms) && ms is List<object>)
                        foreach (var x in ((List<object>)ms).OfType<Dictionary<string, object>>().Take(20)) { object n, sz, v; x.TryGetValue("name", out n); x.TryGetValue("size", out sz); x.TryGetValue("size_vram", out v); l.Add(Tuple.Create((n as string) ?? "?", sz is double ? (double)sz : 0, v is double ? (double)v : 0)); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
                psList = l; return l;
            }
        }
        // how much of the loaded models is on the CPU: 1 - size_vram / size (with Look at Ollama on)
        public static double OnCpu()
        {
            if (!Cfg.AiLook) return double.NaN;
            var l = Ps(50); double size = l.Sum(z => z.Item2), vram = l.Sum(z => z.Item3);
            return size > 0 ? Math.Max(0, 100 * (1 - vram / size)) : double.NaN;
        }
        // the installed models and whether each fits now: every 5 minutes while the page is open
        public static void Refresh(double freeVramMb, double freeRamMb, double gpuTotalMb)
        {
            if (busy || Clock.Since(modelsAt).TotalMinutes < 5) { Fit(models, freeVramMb, freeRamMb, gpuTotalMb); return; }
            modelsAt = DateTime.UtcNow; busy = true;
            Task.Factory.StartNew(() =>
            {
                try
                {
                    var l = new List<Model>();
                    if (Cfg.AiLook)
                        try
                        {
                            var j = Json.Parse(HttpSmall.Get("http://127.0.0.1:11434/api/tags", 256)) as Dictionary<string, object>; object ms;
                            if (j != null && j.TryGetValue("models", out ms) && ms is List<object>)
                                foreach (var x in ((List<object>)ms).OfType<Dictionary<string, object>>().Take(40)) { object n, s; x.TryGetValue("name", out n); x.TryGetValue("size", out s); if (n is string && s is double) l.Add(new Model { Name = (string)n, Where = "Ollama", Mb = (double)s / 1048576 }); }
                        }
                        catch (Exception e) { if (e is OutOfMemoryException) throw; }
                    foreach (var dir in new[] { @"%USERPROFILE%\.lmstudio\models", @"%USERPROFILE%\.cache\lm-studio\models" }.Select(Environment.ExpandEnvironmentVariables))
                        try { if (Directory.Exists(dir)) foreach (var f in Directory.EnumerateFiles(dir, "*.gguf", SearchOption.AllDirectories).Take(200)) { var fi = new FileInfo(f); if (fi.Length > (200L << 20)) l.Add(new Model { Name = Path.GetFileNameWithoutExtension(f), Where = "LM Studio", Mb = fi.Length / 1048576.0 }); } }
                        catch (Exception e) { if (e is OutOfMemoryException) throw; }
                    models = l.OrderBy(m => m.Mb).ToList();
                }
                finally { busy = false; }
            });
            Fit(models, freeVramMb, freeRamMb, gpuTotalMb);
        }
        // a model needs about its file size plus 15% and half a GB (the context and the runtime): in the card's free memory it runs on
        // the GPU; with the free RAM too it runs, partly on the CPU (slower); otherwise not now
        // the one rule for "does it fit now" (GB; NaN = not known): the model list, Can I start and What fits right now all ask it.
        // gpu: on the card with room. tight: within 15% of the card's free memory. partly: with the free memory too (2 GB left for
        // Windows) - it runs, slower. no: more than both. unknown: the number that would decide isn't known
        internal static string FitOf(double needGb, double freeVramGb, double freeRamGb)
        {
            bool card = !double.IsNaN(freeVramGb), ram = !double.IsNaN(freeRamGb); if (double.IsNaN(needGb) || !card && !ram) return "unknown";
            if (card && needGb <= freeVramGb * 0.85) return "gpu"; if (card && needGb <= freeVramGb) return "tight"; if (!ram) return "unknown";
            return needGb <= (card ? Math.Max(0, freeVramGb) : 0) + Math.Max(0, freeRamGb - 2) ? "partly" : "no";
        }
        internal static void Fit(List<Model> l, double freeVramMb, double freeRamMb, double gpuTotalMb)
        {
            foreach (var m in l)
            {
                m.Fit = FitOf((m.Mb * 1.15 + 512) / 1024, freeVramMb / 1024, freeRamMb / 1024);
                if (double.IsNaN(gpuTotalMb) && m.Fit != "no" && m.Fit != "unknown") m.Fit = "partly";   /* no known graphics card: the CPU does the work */
            }
        }

        // ---------- the speed test: one short answer from your own Ollama (you press the button)
        public sealed class Speed { public DateTime At; public string Model = ""; public double TokS = double.NaN, FirstMs = double.NaN, LoadMs = double.NaN, OnCpuPct = double.NaN, VramFreeMb = double.NaN, SharedMb = double.NaN; public string Error = "", Other = ""; }   /* 21 Dec (diagnosis): what the PC was doing during the run, kept with it */
        public static volatile Speed LastSpeed; public static volatile bool Testing;
        public static void Test(Action done)
        {
            if (Testing) return; Testing = true;
            Task.Factory.StartNew(() =>
            {
                var r = new Speed { At = DateTime.Now };
                try
                {
                    string model = Loaded(); if (model == "") { var m = models.Where(x => x.Where == "Ollama" && x.Fit != "no").OrderBy(x => x.Mb).FirstOrDefault(); model = m != null ? m.Name : ""; }
                    if (model == "") r.Error = "No Ollama model to test (turn on Look at Ollama, and pull a model).";
                    else
                    {
                        r.Model = model;
                        string body = "{\"model\":\"" + model.Replace("\\", "").Replace("\"", "") + "\",\"prompt\":\"Describe a sunny sky in two short sentences.\",\"stream\":false,\"options\":{\"num_predict\":80}}";
                        var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:11434/api/generate"); req.Method = "POST"; req.ContentType = "application/json"; req.Proxy = null; req.Timeout = 180000; req.ReadWriteTimeout = 180000;
                        var b = Encoding.UTF8.GetBytes(body); using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
                        string text; using (var resp = req.GetResponse()) using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) text = rd.ReadToEnd();
                        var j = Json.Parse(text) as Dictionary<string, object>;
                        Func<string, double> N = key => { object v; return j != null && j.TryGetValue(key, out v) && v is double ? (double)v : double.NaN; };
                        double ec = N("eval_count"), ed = N("eval_duration"), ld = N("load_duration"), pd = N("prompt_eval_duration");
                        if (ec > 0 && ed > 0) r.TokS = ec / (ed / 1e9);
                        r.LoadMs = ld / 1e6; r.FirstMs = (double.IsNaN(ld) ? 0 : ld / 1e6) + (double.IsNaN(pd) ? 0 : pd / 1e6);
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; r.Error = e is WebException ? "Ollama didn't answer on this PC (is it running?)" : e.Message; }
                finally { Testing = false; }
                if (r.Error == "") Context(r);
                LastSpeed = r; if (r.Error == "") Keep(r);
                if (done != null) done();
            });
        }
        static string Loaded() { var l = Ps(5); return l.Count > 0 ? l[0].Item1 : ""; }
        static void Context(Speed r)
        {
            try
            {
                r.OnCpuPct = OnCpu(); var g = GpuNow.Get(5);
                if (g != null && g.Real) { r.VramFreeMb = g.FreeMb(); r.SharedMb = g.SharedUsedMb; var o = g.Apps.FirstOrDefault(a => a.DedMb >= 1024 && a.Name.IndexOf("ollama", StringComparison.OrdinalIgnoreCase) < 0); if (o != null) r.Other = o.Name + " " + GpuNow.Gb(o.DedMb); }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ai speed context: " + e.Message); }
        }
        // the last run against the model's own last 5: slower by a third or more, and what differed (21 Dec, diagnosis)
        public static string Slower()
        {
            var l = Speeds(); if (l.Count < 3) return "";
            var last = l[l.Count - 1]; double now = P(last, 2); if (double.IsNaN(now) || last.Length < 2) return "";
            DateTime at; if (!DateTime.TryParseExact(last[0], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out at) || (DateTime.Now - at).TotalHours > 24) return "";   /* an old test says nothing about now */
            var before = l.Take(l.Count - 1).Where(x => x.Length > 2 && x[1] == last[1]).Select(x => P(x, 2)).Where(v => !double.IsNaN(v)).Reverse().Take(5).OrderBy(v => v).ToList();
            if (before.Count < 2) return ""; double usual = Ring.Middle(before.ToArray());   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */ if (now >= usual * 0.67) return "";
            string why = ""; double oc = P(last, 5), sh = P(last, 7);
            if (!double.IsNaN(oc) && oc >= 20) why = ", " + Math.Round(oc).ToString(CultureInfo.InvariantCulture) + "% of the model on the processor";
            else if (last.Length > 8 && last[8] != "") why = ", " + last[8] + " held the graphics card";
            else if (!double.IsNaN(sh) && sh >= 1024) why = ", " + GpuNow.Gb(sh) + " spilled into shared memory";
            return last[1] + " " + F(now) + " tok/s (usually " + F(usual) + ")" + why;
        }
        // the "Why is my AI model slow?" tool: where the loaded models sit, the graphics card's room, the last speed against usual
        public static List<string[]> WhyRows()
        {
            var r = new List<string[]>(); Func<int, string, string, string, string[]> R = (lv, n, v, a) => new[] { lv.ToString(CultureInfo.InvariantCulture), n, v, a, "m" };
            if (!Cfg.AiLook) { r.Add(new[] { "3", "Ollama", "Look at Ollama is off (Settings › History & data) - the models can't be read", "", "u" }); }
            var ps = Cfg.AiLook ? Ps(30) : new List<Tuple<string, double, double>>(); double oc = OnCpu();
            if (Cfg.AiLook && ps.Count == 0) r.Add(R(3, "Loaded models", "none right now - run the model, then check again", ""));
            foreach (var m in ps.Take(4)) { double cpu = m.Item2 > 0 ? Math.Max(0, 100 * (1 - m.Item3 / m.Item2)) : double.NaN; r.Add(double.IsNaN(cpu) ? R(3, m.Item1, "Ollama didn't say how big it is, so where it runs isn't known", "") : R(cpu >= 20 ? 1 : 0, m.Item1, GpuNow.Gb(m.Item2 / 1048576) + " · " + Math.Round(cpu).ToString(CultureInfo.InvariantCulture) + "% on the processor", cpu >= 20 ? "Part of the model didn't fit the graphics card - that part runs many times slower. Close what holds the card, or use a smaller model." : "")); }
            var g = GpuNow.Get(5);
            if (g != null && g.Real)
            {
                r.Add(R(!g.Integrated && g.MemPct() >= Limits.GpuMemFull ? 1 : 0, "Graphics card memory", g.Integrated ? GpuNow.Gb(g.SharedUsedMb) + " borrowed from the PC" : GpuNow.Gb(g.DedUsedMb) + " of " + GpuNow.Gb(g.DedTotalMb) + " used", ""));
                var o = g.Apps.FirstOrDefault(a => a.DedMb >= 1024 && a.Name.IndexOf("ollama", StringComparison.OrdinalIgnoreCase) < 0);
                if (o != null) r.Add(R((!g.Integrated && g.MemPct() >= Limits.GpuMemFull) || oc >= 20 ? 1 : 0, "Also on the card", o.Name + " holds " + GpuNow.Gb(o.DedMb), "Closing it gives the model that room."));
            }
            else r.Add(new[] { "3", "Graphics card", "not readable on this PC", "", "u" });
            string sl = Slower(); var sp = Speeds();
            if (sl != "") r.Add(R(1, "Last speed test", sl, "AI & Agents › Speed test runs it again after a fix."));
            else if (sp.Count > 0) { var l = sp[sp.Count - 1]; r.Add(R(0, "Last speed test", (l.Length > 2 ? l[2] : "?") + " tok/s · " + (l.Length > 1 ? l[1] : "") + " · " + l[0].Replace('T', ' '), "")); }
            else r.Add(R(3, "Last speed test", "none yet - AI & Agents › Speed test", ""));
            int bad = r.Count(x => x[0] == "1" || x[0] == "2");
            bool unread = !Cfg.AiLook || ps.Count == 0;   /* no model was read: "nothing found" would be a guess */
            r.Insert(0, R(bad > 0 ? 1 : unread ? 3 : 0, "Verdict", !double.IsNaN(oc) && oc >= 20 ? Math.Round(oc).ToString(CultureInfo.InvariantCulture) + "% of the model runs on the processor - that's why it's slow." : sl != "" ? "Slower than usual: " + sl + "." : bad > 0 ? "The graphics card is short of room for the model." : unread ? "Not measured - no loaded model could be read (run the model, then check again)." : "Nothing slowing the model was found right now.", ""));
            return r;
        }
        static double P(string[] r, int i) { double v; return r.Length > i && double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        static void Keep(Speed r)
        {
            var l = Store.Read("ai-speed.txt", 200); l.Add(new[] { r.At.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), r.Model, F(r.TokS), F(r.FirstMs), F(r.LoadMs), F(r.OnCpuPct), F(r.VramFreeMb), F(r.SharedMb), (r.Other ?? "").Replace('\t', ' ').Replace('\n', ' ') }); Store.Write("ai-speed.txt", l.Skip(Math.Max(0, l.Count - 100)));
        }
        static string F(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        public static List<string[]> Speeds() { return Store.Read("ai-speed.txt", 200); }

        // ---------- the AI folders on disk, once a day with the soft run: size, and big files kept in two places
        public static readonly string[][] Folders = {
            new[] { "Ollama models", @"%USERPROFILE%\.ollama\models" }, new[] { "LM Studio models", @"%USERPROFILE%\.lmstudio\models" }, new[] { "LM Studio models", @"%USERPROFILE%\.cache\lm-studio\models" },
            new[] { "Hugging Face cache", @"%USERPROFILE%\.cache\huggingface" }, new[] { "GPT4All models", @"%LOCALAPPDATA%\nomic.ai\GPT4All" }, new[] { "Jan models", @"%USERPROFILE%\jan\models" },
            new[] { "Claude Code", @"%USERPROFILE%\.claude" }, new[] { "Codex", @"%USERPROFILE%\.codex" }, new[] { "Claude app", @"%APPDATA%\Claude" }, new[] { "Gemini CLI", @"%USERPROFILE%\.gemini" } };
        public static void Daily()
        {
            if (!Cfg.History || Cfg.Paused) return;
            var dirs = new List<string[]>();
            foreach (var f in Folders)
            {
                string dir = Environment.ExpandEnvironmentVariables(f[1]);
                if (f[0] == "Ollama models") { var env = Environment.GetEnvironmentVariable("OLLAMA_MODELS"); if (!string.IsNullOrEmpty(env)) dir = env; }
                dirs.Add(new[] { f[0], dir });
            }
            Measure(dirs, 300000, 20, 60, 1L << 30, () => Cfg.Paused || !Cfg.History);
        }
        internal sealed class Big { public long Bytes; public string Label, Path; }
        // each folder has its own time and file budget. 22 Dec: a folder not read to its end (time, too many files, a folder inside
        // it that can't be opened) was saved as if that was its whole size; now its last full size stays and "*part" says so
        internal static void Measure(List<string[]> dirs, int maxFiles, double secsEach, double secsAll, long bigFrom, Func<bool> stop)
        {
            var full = new Dictionary<string, long>(); var part = new Dictionary<string, string>(); var big = new List<Big>(); var sw = Stopwatch.StartNew();
            foreach (var f in dirs)
            {
                if (stop()) return;   /* paused, or history switched off: nothing is written */
                if (!Directory.Exists(f[1])) continue;
                long total = 0; string why = "no time left"; double secs = Math.Min(secsEach, secsAll - sw.Elapsed.TotalSeconds);
                if (secs <= 0 || !Walk(f[1], maxFiles, secs, stop, f[0], big, bigFrom, out total, out why)) { part[f[0]] = why; continue; }
                long o; full.TryGetValue(f[0], out o); full[f[0]] = o + total;
            }
            foreach (var n in part.Keys) full.Remove(n);   /* a name with two folders is whole only when both were */
            if (full.Count == 0 && part.Count == 0) return;
            var cmp = Stopwatch.StartNew(); bool all; var twice = Twice(big, () => stop() || cmp.Elapsed.TotalSeconds > 15, out all);
            if (stop()) return;
            foreach (var p in part) Program.Log("ai storage: " + p.Key + " wasn't read to its end (" + p.Value + ") - its last full size is kept");
            string day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            try
            {
                Directory.CreateDirectory(Ledger.Dir); var file = Path.Combine(Ledger.Dir, "aistore-" + day.Substring(0, 7) + ".csv");
                File.WriteAllLines(file, Merge(File.Exists(file) ? File.ReadAllLines(file) : new string[0], day, full, part.Keys, twice, all && part.Count == 0));
            }
            catch (IOException e) { Program.Log("ai storage: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("ai storage: " + e.Message); }
        }
        // the month's lines with today's put in: a full size replaces today's earlier one, a partial one leaves it
        internal static List<string> Merge(IEnumerable<string> was, string day, Dictionary<string, long> full, ICollection<string> part, List<string> twice, bool sure)
        {
            var r = was.Where(l => { if (!l.StartsWith(day + ",", StringComparison.Ordinal)) return l.Length > 0; var c = l.Split(','); return c.Length >= 3 && (part.Contains(c[1]) || c[1] == "*twice" && !sure); }).ToList();
            foreach (var s in full) r.Add(day + "," + s.Key + "," + s.Value.ToString(CultureInfo.InvariantCulture));
            foreach (var p in part) r.Add(day + ",*part," + p);
            foreach (var d in twice) { string l = day + ",*twice," + d.Replace(',', ' '); if (!r.Contains(l)) r.Add(l); }
            return r;
        }
        // every file under a folder; false = not all of it was read (why says it). Links and junctions inside it aren't followed
        internal static bool Walk(string dir, int maxFiles, double secs, Func<bool> stop, string name, List<Big> big, long bigFrom, out long total, out string why)
        {
            total = 0; why = ""; int files = 0, shut = 0; var sw = Stopwatch.StartNew(); var todo = new Stack<DirectoryInfo>();
            string root = dir; try { root = Path.GetFullPath(dir); } catch (ArgumentException) { } catch (NotSupportedException) { }
            if (root.Length > 2 && root[1] == ':') root = @"\\?\" + root;   /* paths over 260 letters too (model caches have them) */
            todo.Push(new DirectoryInfo(root)); bool first = true;
            while (todo.Count > 0)
            {
                var d = todo.Pop();
                try
                {
                    foreach (var e in d.EnumerateFileSystemInfos())
                    {
                        if (stop()) { why = "stopped"; return false; }
                        if (sw.Elapsed.TotalSeconds > secs) { why = "it took over " + Math.Round(secs).ToString(CultureInfo.InvariantCulture) + " s"; return false; }
                        var at = e.Attributes; if ((at & FileAttributes.ReparsePoint) != 0 && AdeeboMeter.Storage.IsLink(e.FullName)) continue;
                        var sub = e as DirectoryInfo; if (sub != null) { todo.Push(sub); continue; }
                        if (++files > maxFiles) { why = "over " + maxFiles.ToString(CultureInfo.InvariantCulture) + " files"; return false; }
                        long len; try { len = ((FileInfo)e).Length; } catch (FileNotFoundException) { continue; }   /* gone since it was listed */
                        total += len;
                        if (len >= bigFrom && big.Count < 500 && ((int)at & (0x400000 | 0x40000 | 0x1000)) == 0) big.Add(new Big { Bytes = len, Label = name + ": " + e.Name, Path = e.FullName });   /* a file kept only in the cloud is never opened */
                    }
                }
                catch (DirectoryNotFoundException) { if (first) shut++; }   /* a folder inside it that went away meanwhile holds nothing */
                catch (IOException) { shut++; } catch (UnauthorizedAccessException) { shut++; } catch (System.Security.SecurityException) { shut++; }
                first = false;
            }
            if (shut > 0) why = shut.ToString(CultureInfo.InvariantCulture) + " folder" + (shut == 1 ? "" : "s") + " in it couldn't be opened";
            return shut == 0;
        }
        // big files kept twice. 22 Dec: the same size alone was called the same file; now 16 spots of each are read and must match,
        // and one file under two names (a hard link) isn't two. all = every pair was looked at
        internal static List<string> Twice(List<Big> big, Func<bool> stop, out bool all)
        {
            var r = new List<string>(); all = true;
            foreach (var g in big.GroupBy(b => b.Bytes).Where(g => g.Count() > 1).OrderByDescending(g => g.Key))
            {
                var ids = new HashSet<string>(); var same = new Dictionary<string, List<string>>();
                foreach (var b in g)
                {
                    if (stop()) { all = false; return r; }
                    string id, print; if (!Spots(b.Path, b.Bytes, out id, out print)) { all = false; continue; }
                    if (!ids.Add(id)) continue;
                    List<string> l; if (!same.TryGetValue(print, out l)) same[print] = l = new List<string>(); l.Add(b.Label);
                }
                foreach (var l in same.Values.Where(x => x.Count > 1)) { r.Add((g.Key / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB in " + string.Join(" and ", l.Take(3))); if (r.Count >= 10) return r; }
            }
            return r;
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct FileId { public uint Attr; public long Created, Accessed, Written; public uint Serial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out FileId info);
        // which file it is on the drive, and a print of 16 spots of 64 KB (its start and end too); false = couldn't be read, or it changed
        static bool Spots(string path, long size, out string id, out string print)
        {
            id = print = ""; const int Spot = 65536, N = 16;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.RandomAccess))
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    FileId i; if (fs.Length != size || !GetFileInformationByHandle(fs.SafeFileHandle, out i)) return false;
                    id = i.Serial.ToString("x8", CultureInfo.InvariantCulture) + i.IndexHigh.ToString("x8", CultureInfo.InvariantCulture) + i.IndexLow.ToString("x8", CultureInfo.InvariantCulture);
                    var buf = new byte[Spot]; bool whole = size <= (long)Spot * N; int spots = whole ? (int)((size + Spot - 1) / Spot) : N;
                    for (int s = 0; s < spots; s++)
                    {
                        long at = whole ? (long)s * Spot : (size - Spot) * s / (N - 1); int want = (int)Math.Min(Spot, size - at), have = 0, n;
                        fs.Seek(at, SeekOrigin.Begin); while (have < want && (n = fs.Read(buf, have, want - have)) > 0) have += n;
                        if (have < want) return false; sha.TransformBlock(buf, 0, have, null, 0);
                    }
                    sha.TransformFinalBlock(buf, 0, 0); print = Convert.ToBase64String(sha.Hash); return true;
                }
            }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } catch (EntryPointNotFoundException) { return false; } catch (DllNotFoundException) { return false; }
        }
        // per folder: size on the first and last day kept in the time asked; and the "same file twice" lines of the last day
        public static List<Tuple<string, long, long>> Storage(DateTime from, out List<string> twice)
        {
            twice = new List<string>(); var first = new Dictionary<string, long>(); var lastV = new Dictionary<string, long>(); string lastDay = "";
            try
            {
                if (Directory.Exists(Ledger.Dir))
                    foreach (var f in Directory.GetFiles(Ledger.Dir, "aistore-????-??.csv").OrderBy(x => x, StringComparer.Ordinal))
                        foreach (var line in File.ReadLines(f))
                        {
                            var c = line.Split(','); if (c.Length < 3) continue; DateTime d;
                            if (!DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d < from) continue;
                            if (c[1] == "*twice") { if (c[0] != lastDay) twice.Clear(); twice.Add(c[2]); lastDay = c[0]; continue; }
                            if (c[1] == "*part") continue;   /* a folder not read to its end that day: its size stays the last full one */
                            long v; if (!long.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) continue;
                            if (!first.ContainsKey(c[1])) first[c[1]] = v; lastV[c[1]] = v; if (string.CompareOrdinal(c[0], lastDay) > 0) { lastDay = c[0]; twice.Clear(); }
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return lastV.Select(x => Tuple.Create(x.Key, first[x.Key], x.Value)).OrderByDescending(x => x.Item3).ToList();
        }
    }

    // 21 Dec (Adeeb: "read only token counts"): with Count tokens on (off by default), the token numbers Claude Code and Codex
    // write in their own logs on this PC - only the numbers are taken; no prompt, answer or file name is kept. Read from where the
    // last read stopped, every 10 minutes; each day's sums go to the agent's day line (Days).
    static class AgentTokens
    {
        static DateTime next = DateTime.MinValue; static volatile bool busy;
        static readonly Regex Num = new Regex("\"(input_tokens|output_tokens|cached_input_tokens)\"\\s*:\\s*([0-9]+)", RegexOptions.Compiled);
        static readonly Regex Stamp = new Regex("\"timestamp\"\\s*:\\s*\"([0-9T:\\-\\.Z+]+)\"", RegexOptions.Compiled), CodexTotal = new Regex("\"total_token_usage\"\\s*:\\s*\\{([^{}]*)\\}", RegexOptions.Compiled);
        const string OnFile = "ai-tokens-on.txt", IdsFile = "ai-tokens-ids.txt", PosFile = "ai-tokens-pos.txt"; static int marked = -1;   /* 1: the mark is there, 0: it's gone, -1: not looked yet */
        static bool On { get { return Cfg.AiTokens && Cfg.AgentWatch && Cfg.History && !Cfg.Paused; } }
        public static void Tick()
        {
            if (!On) { if (marked != 0) { Store.Delete(OnFile); marked = File.Exists(Store.PathOf(OnFile)) ? -1 : 0; } return; }
            if (marked != 1) { if (!MarkOn(OnFile, DateTime.Now)) return; marked = 1; }
            if (busy || Clock.Mono < next) return;
            next = Clock.Mono.AddMinutes(10); busy = true;
            Task.Factory.StartNew(() => { try { Read(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tokens: " + e.Message); } finally { busy = false; } });
        }
        // 22 Dec: when counting was last switched on. A mark that is there stays (a restart isn't a switch); one dated ahead of now
        // (the clock was wrong) is written again. False = it can't be read or written now: nothing is counted until it can
        internal static bool MarkOn(string file, DateTime now)
        {
            DateTime at; if (!Mark(file, out at)) return false; if (at != DateTime.MinValue && at <= now.AddMinutes(5)) return true;
            Store.Write(file, new[] { new[] { now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) } });
            return Mark(file, out at) && at != DateTime.MinValue;
        }
        // a file that holds one time (Store.Read passes over a line of one column). MinValue: no file; false: it's there but can't be read
        internal static bool Mark(string file, out DateTime at)
        {
            at = DateTime.MinValue; string f = Store.PathOf(file), l;
            try { if (!File.Exists(f)) return true; using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var rd = new StreamReader(fs)) l = rd.ReadLine(); }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
            DateTime t; if (DateTime.TryParse((l ?? "").Split('\t')[0], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t)) at = t; return true;
        }
        // 22 Dec: nothing written before this is ever added: the last "Delete all saved history", the moment counting was last
        // switched on, or the end of a pause - the latest of them. MaxValue: not known now, so nothing is read
        internal static DateTime NotBefore
        {
            get
            {
                DateTime on, cleared; if (!Mark(OnFile, out on) || on == DateTime.MinValue || !Mark("ledger-cleared.txt", out cleared)) return DateTime.MaxValue;
                return Latest(on, cleared, Ledger.Cleared(), Cfg.PausedUntil);   /* a pause still running never gets here (On) */
            }
        }
        internal static DateTime Latest(params DateTime[] t) { return t.Max(); }
        // 21 Dec (the outside review): bounded. A 64 KB buffer, one record at a time; at most 16 MB per file and 64 MB in all per
        // run, and 15 seconds - the rest waits for the next run. A record over 1 MB is skipped (and counted), never re-read.
        // Recent files first; a file seen for the first time counts from its start only if it began in the last 2 days,
        // otherwise from where it is now (no old tokens counted twice after a position was dropped).
        internal const int LineCap = 1 << 20; internal static long FileCap = 16L << 20, RunCap = 64L << 20; public static volatile int Skipped;
        static void Read()
        {
            int epoch = Days.Epoch; var from = NotBefore; DateTime none; if (from == DateTime.MaxValue || !Mark(IdsFile, out none) || !Mark(PosFile, out none)) return;   /* a file in use: the next run, or everything would be counted again */
            var pos = Store.Read(PosFile, 6000).Where(r => r.Length >= 6).GroupBy(r => r[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var ids = new Ids(Store.Read(IdsFile, Ids.Max)); var got = new List<Tuple<string, DateTime, double[]>>();
            ReadIn(Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\.claude\projects"), Environment.ExpandEnvironmentVariables(@"%USERPROFILE%\.codex\sessions"), pos, ids, from,
                () => Days.Epoch != epoch || !On, (agent, day, t) => got.Add(Tuple.Create(agent, day.Date, new[] { 0, 0, t[0], t[1], t[2] })));
            Finish(epoch, got, pos, ids);
        }
        // 22 Dec: the counts, the places reached and the ids go in together or not at all - the history deleted meanwhile, counting turned
        // off, or a past day's file in use: nothing is written, and what is still wanted is read again
        static readonly object gate = new object();
        internal static void Settle() { lock (gate) { } }   /* the deletion waits here for a write under way, then deletes it too */
        internal static bool Finish(int epoch, List<Tuple<string, DateTime, double[]>> got, Dictionary<string, string[]> pos, Ids ids)
        {
            lock (gate)
            {
            if (Days.Epoch != epoch || !On) return false;   /* 22 Dec: On - counting or agent watching switched off while it read: nothing of it is kept */
            if (!Days.AddPast(got.Where(x => x.Item2 < DateTime.Today).ToList(), epoch)) return false;
            Days.AddToday(got.Where(x => x.Item2 >= DateTime.Today).ToList(), epoch);
            if (ids.Changed) Store.Write(IdsFile, ids.Rows());
            Store.Write(PosFile, pos.Values.Where(r => { DateTime d; return !DateTime.TryParseExact(r[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d >= DateTime.Today.AddDays(-7); }).OrderByDescending(r => r[2], StringComparer.Ordinal).Take(5000));
            Days.Save(); return true;
            }
        }
        static string[] Row(string file, long at, double pin, double pout, double pc) { return new[] { file, at.ToString(CultureInfo.InvariantCulture), DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), pin.ToString("0", CultureInfo.InvariantCulture), pout.ToString("0", CultureInfo.InvariantCulture), pc.ToString("0", CultureInfo.InvariantCulture) }; }
        // the reading itself (the self-test gives it folders of its own). stop: the history was deleted or counting went off meanwhile -
        // what was just read isn't added and the reading ends
        internal static void ReadIn(string claudeDir, string codexDir, Dictionary<string, string[]> pos, Ids ids, DateTime notBefore, Func<bool> stop, Action<string, DateTime, double[]> add)
        {
            var since = DateTime.Now.AddDays(-2); var sw = System.Diagnostics.Stopwatch.StartNew(); long run = 0;
            foreach (var src in new[] { new[] { "Claude Code", claudeDir }, new[] { "Codex", codexDir } })
            {
                string dir = src[1]; if (!Directory.Exists(dir)) continue; bool claude = src[0] == "Claude Code";
                var files = new List<FileInfo>();
                try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.jsonl", SearchOption.AllDirectories)) { try { if (f.LastWriteTime >= since) files.Add(f); } catch (IOException) { } if (files.Count > 20000) break; } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
                foreach (var fi in files.OrderByDescending(f => f.LastWriteTime).Take(2000))
                {
                    if (stop()) return;
                    if (run >= RunCap || sw.Elapsed.TotalSeconds > 15) break;
                    string[] p; long from; double pin = 0, pout = 0, pc = 0;
                    if (pos.TryGetValue(fi.FullName, out p)) { long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out from); double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out pin); double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out pout); double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out pc); }
                    else if (fi.CreationTime >= since) from = 0;
                    else { from = fi.Length; if (!claude) pin = -1; }   /* -1: an old Codex session's totals so far aren't known; the first one read is where counting starts (22 Dec: all of it was added) */
                    if (from > fi.Length) from = 0;   /* the file was cut short or replaced */
                    if (from == fi.Length) { pos[fi.FullName] = Row(fi.FullName, from, pin, pout, pc); continue; }
                    var sums = new Dictionary<DateTime, double[]>(); long end; bool whole = true;
                    try
                    {
                        using (var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            end = Lines(fs, from, Math.Min(FileCap, RunCap - run), line => { if (claude) Claude1(line, sums, ids, notBefore); else Codex1(line, sums, ref pin, ref pout, ref pc, notBefore); });
                    }
                    catch (IOException) { end = from; whole = false; } catch (UnauthorizedAccessException) { end = from; whole = false; }
                    if (stop()) return;
                    run += end - from;
                    if (whole || claude) foreach (var s1 in sums) add(src[0], s1.Key, s1.Value);   /* a Claude file that failed half way: its ids are remembered, so what was read is added now; Codex goes by its totals and is read again */
                    if (whole) pos[fi.FullName] = Row(fi.FullName, end, pin, pout, pc);
                }
            }
        }
        // whole lines from a position, one at a time, through a 64 KB buffer; returns where the last whole line ended.
        // A line longer than LineCap is skipped to its end (counted in Skipped). At most `budget` bytes are read.
        internal static long Lines(Stream fs, long from, long budget, Action<string> each)
        {
            fs.Seek(from, SeekOrigin.Begin); var buf = new byte[65536]; var line = new MemoryStream(); bool over = false; long at = from, done = from, read = 0; int n;
            while (read < budget && (n = fs.Read(buf, 0, (int)Math.Min(buf.Length, budget - read))) > 0)
            {
                read += n; int start = 0;
                for (int i = 0; i < n; i++)
                {
                    if (buf[i] != (byte)'\n') continue;
                    if (!over) { line.Write(buf, start, i - start); if (line.Length > LineCap) over = true; }
                    if (over) Skipped++; else each(Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length));
                    line.SetLength(0); over = false; start = i + 1; done = at + i + 1;
                }
                if (!over && start < n) { line.Write(buf, start, n - start); if (line.Length > LineCap) { over = true; line.SetLength(0); } }
                at += n;
            }
            if (over && done == from && read >= budget) return at;   /* gaps4: one record bigger than the whole budget - passed over, or it was read again every 10 minutes for ever */
            return done;
        }
        // 22 Dec: which messages were counted, and how much of each - across files, runs and restarts. Claude Code writes one message
        // several times while it streams and copies messages into other session files; each was counted again. Only a hash of the id
        // and the numbers are kept, the newest 8,000, and only in memory while a read runs.
        internal sealed class Ids
        {
            internal const int Max = 8000; sealed class R { public double In, Out, Cached; public long Seq; }
            Dictionary<ulong, R> map = new Dictionary<ulong, R>(); long seq; internal bool Changed;
            internal int Count { get { return map.Count; } }
            internal Ids() { }
            internal Ids(IEnumerable<string[]> rows)
            {
                foreach (var r in rows) { ulong h; if (r.Length >= 4 && ulong.TryParse(r[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h)) map[h] = new R { In = Store.D(r[1]), Out = Store.D(r[2]), Cached = Store.D(r[3]), Seq = ++seq }; }
            }
            // FNV-1a, 64 bits: the same on every PC and in every version (string.GetHashCode isn't)
            internal static ulong Hash(string id) { ulong h = 14695981039346656037UL; unchecked { foreach (char c in id) { h ^= c; h *= 1099511628211UL; } } return h; }
            // the message's numbers in, what isn't counted yet out
            internal void New(string id, ref double tin, ref double tout, ref double tc)
            {
                ulong h = Hash(id); R r; if (!map.TryGetValue(h, out r)) { if (map.Count >= Max * 2) Trim(); map[h] = r = new R(); Changed = true; }
                r.Seq = ++seq; double a = Math.Max(0, tin - r.In), b = Math.Max(0, tout - r.Out), c = Math.Max(0, tc - r.Cached);
                if (a > 0 || b > 0 || c > 0) { r.In += a; r.Out += b; r.Cached += c; Changed = true; }
                tin = a; tout = b; tc = c;
            }
            void Trim() { map = map.OrderByDescending(x => x.Value.Seq).Take(Max).ToDictionary(x => x.Key, x => x.Value); }
            internal List<string[]> Rows() { if (map.Count > Max) Trim(); return map.OrderBy(x => x.Value.Seq).Select(x => new[] { x.Key.ToString("x16", CultureInfo.InvariantCulture), x.Value.In.ToString("0", CultureInfo.InvariantCulture), x.Value.Out.ToString("0", CultureInfo.InvariantCulture), x.Value.Cached.ToString("0", CultureInfo.InvariantCulture) }).ToList(); }
        }
        // one record read once from left to right: message.id, the numbers directly inside message.usage and the record's own
        // timestamp. Everything else (what was said, tool input, tool results) is passed over, so a "usage" in there isn't counted;
        // objects and lists inside usage are passed over too (22 Dec: with them there, the message counted as nothing)
        sealed class Rec
        {
            readonly string s; int i; public string Id = "", Time = ""; public bool Usage; public double In, Out, Cached;
            public Rec(string line) { s = line; }
            public bool Read() { Ws(); return i < s.Length && s[i] == '{' && Obj(0); }
            void Ws() { while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n' || s[i] == '\uFEFF')) i++; }
            // a string: from the character after its quote to the one before its last quote
            bool Str(out int a, out int n) { a = ++i; n = 0; while (i < s.Length) { char c = s[i]; if (c == '\\') { i += 2; continue; } if (c == '"') { n = i - a; i++; return true; } i++; } return false; }
            bool Is(int a, int n, string w) { return n == w.Length && string.CompareOrdinal(s, a, w, 0, n) == 0; }
            bool Skip()
            {
                int a, n, deep = 0;
                while (i < s.Length)
                {
                    char c = s[i];
                    if (c == '"') { if (!Str(out a, out n)) return false; if (deep == 0) return true; continue; }
                    if (c == '{' || c == '[') deep++;
                    else if (c == '}' || c == ']') { if (deep == 0) return true; if (--deep == 0) { i++; return true; } }   /* at depth 0 it closes what this value is in: a number or a word ends here */
                    else if (c == ',' && deep == 0) return true;
                    i++;
                }
                return false;
            }
            // at: 0 the record, 1 message, 2 message.usage
            bool Obj(int at)
            {
                i++; Ws(); if (i < s.Length && s[i] == '}') { i++; return true; }
                while (i < s.Length)
                {
                    int k, kn, v, vn; if (s[i] != '"' || !Str(out k, out kn)) return false;
                    Ws(); if (i >= s.Length || s[i] != ':') return false; i++; Ws(); if (i >= s.Length) return false; char c = s[i];
                    if (at == 0 && c == '"' && Is(k, kn, "timestamp")) { if (!Str(out v, out vn)) return false; if (vn < 64) Time = s.Substring(v, vn); }
                    else if (at == 0 && c == '{' && Is(k, kn, "message")) { if (!Obj(1)) return false; }
                    else if (at == 1 && c == '"' && Is(k, kn, "id")) { if (!Str(out v, out vn)) return false; if (vn < 512) Id = s.Substring(v, vn); }
                    else if (at == 1 && c == '{' && Is(k, kn, "usage")) { Usage = true; if (!Obj(2)) return false; }
                    else if (at == 2 && c >= '0' && c <= '9')
                    {
                        v = i; if (!Skip()) return false; double d;
                        if (i - v < 20 && double.TryParse(s.Substring(v, i - v).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                        {
                            if (Is(k, kn, "input_tokens") || Is(k, kn, "cache_creation_input_tokens")) In += d;
                            else if (Is(k, kn, "output_tokens")) Out += d;
                            else if (Is(k, kn, "cache_read_input_tokens")) Cached += d;
                        }
                    }
                    else if (!Skip()) return false;
                    Ws(); if (i >= s.Length) return false; if (s[i] == '}') { i++; return true; }
                    if (s[i] != ',') return false; i++; Ws();
                }
                return false;
            }
        }
        static void Claude1(string l, Dictionary<DateTime, double[]> r, Ids ids, DateTime notBefore)
        {
            if (l.IndexOf("\"usage\"", StringComparison.Ordinal) < 0) return;
            var u = new Rec(l); if (!u.Read() || !u.Usage) return;
            double tin = u.In, tout = u.Out, tc = u.Cached; if (u.Id != "") ids.New(u.Id, ref tin, ref tout, ref tc);
            var at = Time(u.Time); if (at < notBefore || tin + tout + tc <= 0) return;   /* an old line's id is remembered above, so a later copy of it adds nothing */
            double[] a; if (!r.TryGetValue(at.Date, out a)) r[at.Date] = a = new double[3]; a[0] += tin; a[1] += tout; a[2] += tc;
        }
        static void Codex1(string l, Dictionary<DateTime, double[]> r, ref double prevIn, ref double prevOut, ref double prevC, DateTime notBefore)
        {
            if (l.IndexOf("total_token_usage", StringComparison.Ordinal) < 0) return;
            var u = CodexTotal.Match(l); if (!u.Success) return; double tin = 0, tout = 0, tc = 0;
            foreach (Match m in Num.Matches(u.Groups[1].Value)) { double v = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); if (m.Groups[1].Value == "input_tokens") tin = v; else if (m.Groups[1].Value == "output_tokens") tout = v; else if (m.Groups[1].Value == "cached_input_tokens") tc = v; }
            var s = Stamp.Match(l); var at = Time(s.Success ? s.Groups[1].Value : "");
            if (prevIn < 0 || at < notBefore) { prevIn = tin; prevOut = tout; prevC = tc; return; }   /* the totals move on, nothing is added */
            if (tin < prevIn || tout < prevOut) { prevIn = prevOut = prevC = 0; }
            double[] a; if (!r.TryGetValue(at.Date, out a)) r[at.Date] = a = new double[3];
            a[0] += Math.Max(0, (tin - tc) - (prevIn - prevC)); a[1] += tout - prevOut; a[2] += Math.Max(0, tc - prevC); prevIn = tin; prevOut = tout; prevC = tc;
        }
        // the self-test's way in: whole lists of lines
        internal static Dictionary<DateTime, double[]> Claude(IEnumerable<string> lines) { return Claude(lines, new Ids(), DateTime.MinValue); }
        internal static Dictionary<DateTime, double[]> Claude(IEnumerable<string> lines, Ids ids, DateTime notBefore) { var r = new Dictionary<DateTime, double[]>(); foreach (var l in lines) Claude1(l, r, ids, notBefore); return r; }
        internal static Dictionary<DateTime, double[]> Codex(IEnumerable<string> lines, ref double prevIn, ref double prevOut, ref double prevC) { return Codex(lines, ref prevIn, ref prevOut, ref prevC, DateTime.MinValue); }
        internal static Dictionary<DateTime, double[]> Codex(IEnumerable<string> lines, ref double prevIn, ref double prevOut, ref double prevC, DateTime notBefore) { var r = new Dictionary<DateTime, double[]>(); foreach (var l in lines) Codex1(l, r, ref prevIn, ref prevOut, ref prevC, notBefore); return r; }
        // a record's own time, here; one without a time counts as now
        static DateTime Time(string stamp) { DateTime t; return DateTime.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t.ToLocalTime() : DateTime.Now; }
    }
}
