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
        static volatile string psJson = ""; static DateTime psAt = DateTime.MinValue;
        public static List<Model> Models() { return models; }
        // how much of the loaded models is on the CPU: 1 - size_vram / size, from Ollama's /api/ps (with Look at Ollama on)
        public static double OnCpu()
        {
            if (!Cfg.AiLook) return double.NaN;
            if ((DateTime.UtcNow - psAt).TotalSeconds > 50) { psAt = DateTime.UtcNow; try { psJson = HttpSmall.Get("http://127.0.0.1:11434/api/ps", 64) ?? ""; } catch (Exception e) { if (e is OutOfMemoryException) throw; psJson = ""; } }
            double size = 0, vram = 0;
            try { var j = Json.Parse(psJson) as Dictionary<string, object>; object ms; if (j != null && j.TryGetValue("models", out ms) && ms is List<object>) foreach (var x in ((List<object>)ms).OfType<Dictionary<string, object>>()) { object s, v; if (x.TryGetValue("size", out s) && s is double) size += (double)s; if (x.TryGetValue("size_vram", out v) && v is double) vram += (double)v; } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return size > 0 ? Math.Max(0, 100 * (1 - vram / size)) : double.NaN;
        }
        // the installed models and whether each fits now: every 5 minutes while the page is open
        public static void Refresh(double freeVramMb, double freeRamMb, double gpuTotalMb)
        {
            if (busy || (DateTime.UtcNow - modelsAt).TotalMinutes < 5) { Fit(models, freeVramMb, freeRamMb, gpuTotalMb); return; }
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
        internal static void Fit(List<Model> l, double freeVramMb, double freeRamMb, double gpuTotalMb)
        {
            foreach (var m in l)
            {
                double need = m.Mb * 1.15 + 512;
                m.Fit = !double.IsNaN(freeVramMb) && need <= freeVramMb ? "gpu" : need <= (double.IsNaN(freeVramMb) ? 0 : freeVramMb) + Math.Max(0, freeRamMb - 2048) ? "partly" : "no";
                if (double.IsNaN(gpuTotalMb) && m.Fit != "no") m.Fit = "partly";   /* no known graphics card: the CPU does the work */
            }
        }

        // ---------- the speed test: one short answer from your own Ollama (you press the button)
        public sealed class Speed { public DateTime At; public string Model = ""; public double TokS = double.NaN, FirstMs = double.NaN, LoadMs = double.NaN; public string Error = ""; }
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
                LastSpeed = r; if (r.Error == "") Keep(r);
                if (done != null) done();
            });
        }
        static string Loaded()
        {
            try { var j = Json.Parse(HttpSmall.Get("http://127.0.0.1:11434/api/ps", 64)) as Dictionary<string, object>; object ms; if (j != null && j.TryGetValue("models", out ms) && ms is List<object>) { var x = ((List<object>)ms).OfType<Dictionary<string, object>>().FirstOrDefault(); object n; if (x != null && x.TryGetValue("name", out n) && n is string) return (string)n; } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return "";
        }
        static void Keep(Speed r)
        {
            var l = Store.Read("ai-speed.txt", 200); l.Add(new[] { r.At.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), r.Model, F(r.TokS), F(r.FirstMs), F(r.LoadMs) }); Store.Write("ai-speed.txt", l.Skip(Math.Max(0, l.Count - 100)));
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
            if (!Cfg.AiTokens || !Cfg.History || busy || DateTime.UtcNow < next) return;
            next = DateTime.UtcNow.AddMinutes(10); busy = true;
            Task.Factory.StartNew(() => { try { Read(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tokens: " + e.Message); } finally { busy = false; } });
        }
        static void Read()
        {
            var pos = Store.Read("ai-tokens-pos.txt", 5000).Where(r => r.Length >= 3).ToDictionary(r => r[0], r => r, StringComparer.OrdinalIgnoreCase);
            var since = DateTime.Now.AddDays(-2);
            foreach (var src in new[] { new[] { "Claude Code", @"%USERPROFILE%\.claude\projects" }, new[] { "Codex", @"%USERPROFILE%\.codex\sessions" } })
            {
                string dir = Environment.ExpandEnvironmentVariables(src[1]); if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir, "*.jsonl", SearchOption.AllDirectories).Take(5000))
                {
                    FileInfo fi; try { fi = new FileInfo(f); if (fi.LastWriteTime < since) continue; } catch (IOException) { continue; }
                    string[] p; long from = 0; double prevIn = 0, prevOut = 0, prevC = 0;
                    if (pos.TryGetValue(f, out p)) { long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out from); if (p.Length >= 6) { double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out prevIn); double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out prevOut); double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out prevC); } }
                    if (from > fi.Length) from = 0; if (from == fi.Length) continue;
                    var lines = new List<string>(); long end = from;
                    try
                    {
                        using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            fs.Seek(from, SeekOrigin.Begin); var buf = new byte[Math.Min(fs.Length - from, 64L << 20)]; int n = 0, got; while (n < buf.Length && (got = fs.Read(buf, n, buf.Length - n)) > 0) n += got;
                            int lastNl = Array.LastIndexOf(buf, (byte)'\n', Math.Max(0, n - 1)); if (lastNl < 0) continue;
                            lines.AddRange(Encoding.UTF8.GetString(buf, 0, lastNl).Split('\n')); end = from + lastNl + 1;
                        }
                    }
                    catch (IOException) { continue; }
                    var sums = src[0] == "Claude Code" ? Claude(lines) : Codex(lines, ref prevIn, ref prevOut, ref prevC);
                    foreach (var s in sums) Days.Add(src[0], 0, 0, s.Value[0], s.Value[1], s.Value[2], s.Key);
                    pos[f] = new[] { f, end.ToString(CultureInfo.InvariantCulture), DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), prevIn.ToString("0", CultureInfo.InvariantCulture), prevOut.ToString("0", CultureInfo.InvariantCulture), prevC.ToString("0", CultureInfo.InvariantCulture) };
                }
            }
            Store.Write("ai-tokens-pos.txt", pos.Values.Where(r => { DateTime d; return !DateTime.TryParseExact(r[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d >= DateTime.Today.AddDays(-7); }).Take(4000));
            Days.Save();
        }
        // Claude Code: each answer's "usage" (in = input + cache creation, cached = cache reads, out), one count per message id
        internal static Dictionary<DateTime, double[]> Claude(IEnumerable<string> lines)
        {
            var r = new Dictionary<DateTime, double[]>(); var seen = new HashSet<string>();
            foreach (var l in lines)
            {
                if (l.IndexOf("\"usage\"", StringComparison.Ordinal) < 0) continue;
                var u = ClaudeUse.Match(l); if (!u.Success) continue;
                var id = MsgId.Match(l); if (id.Success && !seen.Add(id.Groups[1].Value)) continue;
                double tin = 0, tout = 0, tc = 0;
                foreach (Match m in Num.Matches(u.Groups[1].Value)) { double v = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); switch (m.Groups[1].Value) { case "input_tokens": case "cache_creation_input_tokens": tin += v; break; case "output_tokens": tout += v; break; case "cache_read_input_tokens": tc += v; break; } }
                var day = DayOf(l); double[] a; if (!r.TryGetValue(day, out a)) r[day] = a = new double[3]; a[0] += tin; a[1] += tout; a[2] += tc;
            }
            return r;
        }
        // Codex: the session's running total ("total_token_usage") - what it grew by since the last read
        internal static Dictionary<DateTime, double[]> Codex(IEnumerable<string> lines, ref double prevIn, ref double prevOut, ref double prevC)
        {
            var r = new Dictionary<DateTime, double[]>();
            foreach (var l in lines)
            {
                if (l.IndexOf("total_token_usage", StringComparison.Ordinal) < 0) continue;
                var u = CodexTotal.Match(l); if (!u.Success) continue; double tin = 0, tout = 0, tc = 0;
                foreach (Match m in Num.Matches(u.Groups[1].Value)) { double v = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); if (m.Groups[1].Value == "input_tokens") tin = v; else if (m.Groups[1].Value == "output_tokens") tout = v; else if (m.Groups[1].Value == "cached_input_tokens") tc = v; }
                if (tin < prevIn || tout < prevOut) { prevIn = prevOut = prevC = 0; }   /* a new running total */
                var day = DayOf(l); double[] a; if (!r.TryGetValue(day, out a)) r[day] = a = new double[3];
                a[0] += Math.Max(0, (tin - tc) - (prevIn - prevC)); a[1] += tout - prevOut; a[2] += Math.Max(0, tc - prevC); prevIn = tin; prevOut = tout; prevC = tc;
            }
            return r;
        }
        static DateTime DayOf(string line) { var s = Stamp.Match(line); DateTime t; return s.Success && DateTime.TryParse(s.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t.ToLocalTime().Date : DateTime.Today; }
    }
}
