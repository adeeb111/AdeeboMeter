// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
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
            if (!Cfg.AiLook) { r.Add(new[] { "3", "Ollama", "Look at Ollama is off (Settings › AI & Agents) - the models can't be read", "", "u" }); }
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

        // ---------- the AI folders on disk, once a day with the soft run: size, and big files that are the same size in two places
        public static readonly string[][] Folders = {
            new[] { "Ollama models", @"%USERPROFILE%\.ollama\models" }, new[] { "LM Studio models", @"%USERPROFILE%\.lmstudio\models" }, new[] { "LM Studio models", @"%USERPROFILE%\.cache\lm-studio\models" },
            new[] { "Hugging Face cache", @"%USERPROFILE%\.cache\huggingface" }, new[] { "GPT4All models", @"%LOCALAPPDATA%\nomic.ai\GPT4All" }, new[] { "Jan models", @"%USERPROFILE%\jan\models" },
            new[] { "Claude Code", @"%USERPROFILE%\.claude" }, new[] { "Codex", @"%USERPROFILE%\.codex" }, new[] { "Claude app", @"%APPDATA%\Claude" }, new[] { "Gemini CLI", @"%USERPROFILE%\.gemini" } };
        public static void Daily()
        {
            if (!Cfg.History) return;
            var sizes = new Dictionary<string, long>(); var big = new List<Tuple<long, string>>(); var sw = Stopwatch.StartNew(); int files = 0;
            foreach (var f in Folders)
            {
                string dir = Environment.ExpandEnvironmentVariables(f[1]);
                if (f[0] == "Ollama models") { var env = Environment.GetEnvironmentVariable("OLLAMA_MODELS"); if (!string.IsNullOrEmpty(env)) dir = env; }
                if (!Directory.Exists(dir)) continue; long total = 0;
                try
                {
                    foreach (var p in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        if (++files > 300000 || sw.Elapsed.TotalSeconds > 30) break;   /* bounded: a huge cache can't hold the daily run up */
                        try { long len = new FileInfo(p).Length; total += len; if (len >= (1L << 30) && big.Count < 500) big.Add(Tuple.Create(len, f[0] + ": " + Path.GetFileName(p))); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
                long o; sizes.TryGetValue(f[0], out o); sizes[f[0]] = o + total;
            }
            if (sizes.Count == 0) return;
            string day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); var sb = new StringBuilder();
            foreach (var s in sizes) sb.Append(day).Append(',').Append(s.Key).Append(',').Append(s.Value.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            foreach (var d in Twice(big)) sb.Append(day).Append(",*twice,").Append(d.Replace(',', ' ')).Append("\r\n");
            try { Directory.CreateDirectory(Ledger.Dir); var f = Path.Combine(Ledger.Dir, "aistore-" + DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); var keep = File.Exists(f) ? File.ReadAllLines(f).Where(l => !l.StartsWith(day + ",", StringComparison.Ordinal)).ToList() : new List<string>(); File.WriteAllText(f, string.Join("\r\n", keep) + (keep.Count > 0 ? "\r\n" : "") + sb); }
            catch (IOException e) { Program.Log("ai storage: " + e.Message); }
        }
        // big files of exactly the same size in two places - very likely the same model kept twice
        internal static List<string> Twice(List<Tuple<long, string>> big)
        {
            return big.GroupBy(b => b.Item1).Where(g => g.Count() > 1).OrderByDescending(g => g.Key).Take(10)
                .Select(g => (g.Key / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB in " + string.Join(" and ", g.Select(x => x.Item2).Take(3))).ToList();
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
        static readonly Regex ClaudeUse = new Regex("\"usage\"\\s*:\\s*\\{([^{}]*)\\}", RegexOptions.Compiled), Num = new Regex("\"(input_tokens|output_tokens|cache_creation_input_tokens|cache_read_input_tokens|cached_input_tokens)\"\\s*:\\s*([0-9]+)", RegexOptions.Compiled);
        static readonly Regex MsgId = new Regex("\"id\"\\s*:\\s*\"(msg_[A-Za-z0-9]+)\"", RegexOptions.Compiled), Stamp = new Regex("\"timestamp\"\\s*:\\s*\"([0-9T:\\-\\.Z+]+)\"", RegexOptions.Compiled), CodexTotal = new Regex("\"total_token_usage\"\\s*:\\s*\\{([^{}]*)\\}", RegexOptions.Compiled);
        public static void Tick()
        {
            if (!Cfg.AiTokens || !Cfg.AgentWatch || !Cfg.History || busy || Clock.Mono < next) return;
            next = Clock.Mono.AddMinutes(10); busy = true;
            Task.Factory.StartNew(() => { try { Read(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tokens: " + e.Message); } finally { busy = false; } });
        }
        // 21 Dec (the outside review): bounded. A 64 KB buffer, one record at a time; at most 16 MB per file and 64 MB in all per
        // run, and 15 seconds - the rest waits for the next run. A record over 1 MB is skipped (and counted), never re-read.
        // Recent files first; a file seen for the first time counts from its start only if it began in the last 2 days,
        // otherwise from where it is now (no old tokens counted twice after a position was dropped).
        internal const int LineCap = 1 << 20; internal static long FileCap = 16L << 20, RunCap = 64L << 20; public static volatile int Skipped;
        static void Read()
        {
            var pos = Store.Read("ai-tokens-pos.txt", 6000).Where(r => r.Length >= 6).GroupBy(r => r[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var since = DateTime.Now.AddDays(-2); var sw = System.Diagnostics.Stopwatch.StartNew(); long run = 0;
            foreach (var src in new[] { new[] { "Claude Code", @"%USERPROFILE%\.claude\projects" }, new[] { "Codex", @"%USERPROFILE%\.codex\sessions" } })
            {
                string dir = Environment.ExpandEnvironmentVariables(src[1]); if (!Directory.Exists(dir)) continue;
                var files = new List<FileInfo>();
                try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.jsonl", SearchOption.AllDirectories)) { try { if (f.LastWriteTime >= since) files.Add(f); } catch (IOException) { } if (files.Count > 20000) break; } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
                foreach (var fi in files.OrderByDescending(f => f.LastWriteTime).Take(2000))
                {
                    if (run >= RunCap || sw.Elapsed.TotalSeconds > 15) break;
                    string[] p; long from; double pin = 0, pout = 0, pc = 0;
                    if (pos.TryGetValue(fi.FullName, out p)) { long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out from); double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out pin); double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out pout); double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out pc); }
                    else from = fi.CreationTime >= since ? 0 : fi.Length;
                    if (from > fi.Length) from = 0;   /* the file was cut short or replaced */
                    if (from == fi.Length) { pos[fi.FullName] = new[] { fi.FullName, from.ToString(CultureInfo.InvariantCulture), DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), pin.ToString("0", CultureInfo.InvariantCulture), pout.ToString("0", CultureInfo.InvariantCulture), pc.ToString("0", CultureInfo.InvariantCulture) }; continue; }
                    var sums = new Dictionary<DateTime, double[]>(); var seen = new HashSet<string>(); bool claude = src[0] == "Claude Code";
                    long end;
                    try
                    {
                        using (var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            end = Lines(fs, from, Math.Min(FileCap, RunCap - run), line => { if (claude) Claude1(line, sums, seen); else Codex1(line, sums, ref pin, ref pout, ref pc); });
                    }
                    catch (IOException) { continue; }
                    run += end - from;
                    foreach (var s1 in sums) Days.Add(src[0], 0, 0, s1.Value[0], s1.Value[1], s1.Value[2], s1.Key);
                    pos[fi.FullName] = new[] { fi.FullName, end.ToString(CultureInfo.InvariantCulture), DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), pin.ToString("0", CultureInfo.InvariantCulture), pout.ToString("0", CultureInfo.InvariantCulture), pc.ToString("0", CultureInfo.InvariantCulture) };
                }
            }
            Store.Write("ai-tokens-pos.txt", pos.Values.Where(r => { DateTime d; return !DateTime.TryParseExact(r[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d >= DateTime.Today.AddDays(-7); }).OrderByDescending(r => r[2], StringComparer.Ordinal).Take(5000));
            Days.Save();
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
        static void Claude1(string l, Dictionary<DateTime, double[]> r, HashSet<string> seen)
        {
            if (l.IndexOf("\"usage\"", StringComparison.Ordinal) < 0) return;
            var u = ClaudeUse.Match(l); if (!u.Success) return;
            var id = MsgId.Match(l); if (id.Success && !seen.Add(id.Groups[1].Value)) return;
            double tin = 0, tout = 0, tc = 0;
            foreach (Match m in Num.Matches(u.Groups[1].Value)) { double v = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); switch (m.Groups[1].Value) { case "input_tokens": case "cache_creation_input_tokens": tin += v; break; case "output_tokens": tout += v; break; case "cache_read_input_tokens": tc += v; break; } }
            var day = DayOf(l); double[] a; if (!r.TryGetValue(day, out a)) r[day] = a = new double[3]; a[0] += tin; a[1] += tout; a[2] += tc;
        }
        static void Codex1(string l, Dictionary<DateTime, double[]> r, ref double prevIn, ref double prevOut, ref double prevC)
        {
            if (l.IndexOf("total_token_usage", StringComparison.Ordinal) < 0) return;
            var u = CodexTotal.Match(l); if (!u.Success) return; double tin = 0, tout = 0, tc = 0;
            foreach (Match m in Num.Matches(u.Groups[1].Value)) { double v = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); if (m.Groups[1].Value == "input_tokens") tin = v; else if (m.Groups[1].Value == "output_tokens") tout = v; else if (m.Groups[1].Value == "cached_input_tokens") tc = v; }
            if (tin < prevIn || tout < prevOut) { prevIn = prevOut = prevC = 0; }
            var day = DayOf(l); double[] a; if (!r.TryGetValue(day, out a)) r[day] = a = new double[3];
            a[0] += Math.Max(0, (tin - tc) - (prevIn - prevC)); a[1] += tout - prevOut; a[2] += Math.Max(0, tc - prevC); prevIn = tin; prevOut = tout; prevC = tc;
        }
        // the self-test's way in: whole lists of lines
        internal static Dictionary<DateTime, double[]> Claude(IEnumerable<string> lines) { var r = new Dictionary<DateTime, double[]>(); var seen = new HashSet<string>(); foreach (var l in lines) Claude1(l, r, seen); return r; }
        internal static Dictionary<DateTime, double[]> Codex(IEnumerable<string> lines, ref double prevIn, ref double prevOut, ref double prevC) { var r = new Dictionary<DateTime, double[]>(); foreach (var l in lines) Codex1(l, r, ref prevIn, ref prevOut, ref prevC); return r; }
        static DateTime DayOf(string line) { var s = Stamp.Match(line); DateTime t; return s.Success && DateTime.TryParse(s.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t.ToLocalTime().Date : DateTime.Today; }
    }
}
