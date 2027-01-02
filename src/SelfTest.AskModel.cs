// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Who words Ask's answers (src/Ask/AskModel.cs): what each model is sent, what is read back, the keys, and that readings wait
// for Send. A server on 127.0.0.1 stands in for all of them; no real key is used and nothing leaves this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        // answers every request with one status and body, and keeps what was asked
        sealed class FakeModel : IDisposable
        {
            readonly TcpListener ls = new TcpListener(IPAddress.Loopback, 0); volatile bool stop; public volatile int Code = 200, WaitMs; public volatile string Body = "{}", More = ""; public readonly List<string> Got = new List<string>();
            public string At { get { return "http://127.0.0.1:" + ((IPEndPoint)ls.LocalEndpoint).Port; } }
            public string Last { get { lock (Got) return Got.Count == 0 ? "" : Got[Got.Count - 1]; } } public int Count { get { lock (Got) return Got.Count; } }
            public FakeModel()
            {
                ls.Start(); new Thread(() =>
                {
                    while (!stop)
                        try
                        {
                            using (var c = ls.AcceptTcpClient())
                            {
                                var s = c.GetStream(); s.ReadTimeout = 3000; var ms = new MemoryStream(); var b = new byte[8192]; int need = -1;
                                while (true)
                                {
                                    string t = Encoding.UTF8.GetString(ms.ToArray()); int h = t.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                                    if (h >= 0 && need < 0) { var m = System.Text.RegularExpressions.Regex.Match(t.Substring(0, h), @"Content-Length: (\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); need = Encoding.UTF8.GetByteCount(t.Substring(0, h + 4)) + (m.Success ? int.Parse(m.Groups[1].Value) : 0); }
                                    if (need >= 0 && ms.Length >= need) { lock (Got) Got.Add(t); break; }
                                    int n = s.Read(b, 0, b.Length); if (n <= 0) break; ms.Write(b, 0, n);
                                }
                                for (int w = 0; w < WaitMs && !stop; w += 20) Thread.Sleep(20);
                                var body = Encoding.UTF8.GetBytes(Body); var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + Code + " X\r\n" + More + "Content-Type: application/json\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n"); s.Write(head, 0, head.Length); s.Write(body, 0, body.Length);
                            }
                        }
                        catch (SocketException) { } catch (IOException) { } catch (InvalidOperationException) { }
                }) { IsBackground = true }.Start();
            }
            public void Dispose() { stop = true; ls.Stop(); }
        }
        // the choice, its addresses and the key file, put back after
        static void WithModels(Action<FakeModel> f)
        {
            string ai = Cfg.AskAi, ad = Cfg.AskAiAddr, mo = Cfg.AskAiModels, c = AskModel.ClaudeAt, g = AskModel.GeminiAt, kf = Path.Combine(Program.DataDir, "askkeys.dat"); bool sh = Cfg.AskAiShow; byte[] was = File.Exists(kf) ? File.ReadAllBytes(kf) : null; var ch = AskModel.Changed;
            try { AskModel.Changed = null; using (var s = new FakeModel()) { AskModel.ClaudeAt = AskModel.GeminiAt = Cfg.AskAiAddr = s.At; Cfg.AskAiModels = ""; Cfg.AskAiShow = true; AskModel.ForgetKeys(); File.Delete(kf); f(s); } }
            finally { AskModel.ClaudeAt = c; AskModel.GeminiAt = g; Cfg.AskAi = ai; Cfg.AskAiAddr = ad; Cfg.AskAiModels = mo; Cfg.AskAiShow = sh; if (was != null) File.WriteAllBytes(kf, was); else File.Delete(kf); AskModel.ForgetKeys(); AskModel.Changed = ch; }
        }
        static void Pump(Func<bool> until, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!until() && sw.ElapsedMilliseconds < ms) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(10); } }

        static partial void AskModelTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            var one = new List<string[]> { new[] { "user", "why is it slow" } };
            T("ask model: what Claude, Gemini and a local model are sent, and what is read back", () => WithModels(s =>
            {
                var bad = new List<string>(); Action<string, bool> ok = (w, b) => { if (!b) bad.Add(w); }; const string key = "sk-test-only-123";
                ok("keys saved", AskModel.SetKey("claude", key) && AskModel.SetKey("gemini", key)); ok("no key for a local model", !AskModel.SetKey("local", key)); ok("a key with a line break", !AskModel.SetKey("claude", "a\r\nX: 1"));
                string file = File.ReadAllText(Path.Combine(Program.DataDir, "askkeys.dat")); ok("key in clear in its file", !file.Contains(key)); ok("key in the settings", !string.Join("\n", Cfg.Lines()).Contains(key));
                s.Body = "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"thinking\",\"thinking\":\"hidden\"},{\"type\":\"text\",\"text\":\"**Your** router is fine.\"}]}";
                var r = AskModel.Send(AskModel.Of("claude"), one, null); string q = s.Last;
                ok("Claude: " + r.Why + "|" + r.Text, r.Ok && r.Text == "Your router is fine."); ok("Claude's request", q.StartsWith("POST /v1/messages ", StringComparison.Ordinal) && q.Contains("x-api-key: " + key) && q.Contains("anthropic-version: 2026-10-21") && q.Contains("server-side-fallback-2026-07-01") && q.Contains("\"claude-opus-5-6\"") && q.Contains("why is it slow") && !q.Contains("temperature"));
                AskModel.SetModel("claude", "claude-haiku-4-5"); AskModel.Send(AskModel.Of("claude"), one, null); ok("an older model gets fields it doesn't know", !s.Last.Contains("output_config") && !s.Last.Contains("fallback"));
                s.Body = "{\"stop_reason\":\"refusal\",\"content\":[]}"; r = AskModel.Send(AskModel.Of("claude"), one, null); ok("a refusal: " + r.Why, !r.Ok && r.Why.Contains("declined"));
                s.Body = "{\"stop_reason\":\"max_tokens\",\"content\":[{\"type\":\"text\",\"text\":\"Half\"}]}"; r = AskModel.Send(AskModel.Of("claude"), one, null); ok("a cut answer", r.Ok && r.Text.Contains("cut off"));
                s.Body = "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"hidden\",\"thought\":true},{\"text\":\"Fine.\"}]}}]}"; r = AskModel.Send(AskModel.Of("gemini"), one, null); q = s.Last;
                ok("Gemini: " + r.Why + "|" + r.Text, r.Ok && r.Text == "Fine."); ok("Gemini's request", q.StartsWith("POST /v1beta/models/gemini-flash-latest:generateContent ", StringComparison.Ordinal) && q.Contains("x-goog-api-key: " + key) && !q.Substring(0, q.IndexOf('\n')).Contains(key));
                s.Body = "{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}"; ok("Gemini blocked", AskModel.Send(AskModel.Of("gemini"), one, null).Why.Contains("declined"));
                s.Body = "{\"data\":[{\"id\":\"qwen3:8b\"},{\"id\":\"nomic-embed-text\"}]}"; string why; var l = AskModel.Models(AskModel.Of("local"), out why); ok("the local list: " + string.Join(",", l), l.Count == 1 && l[0] == "qwen3:8b" && !s.Last.Contains(key));
                ok("no model chosen", AskModel.NotReady(AskModel.Of("local")) != ""); AskModel.SetModel("local", "qwen3:8b");
                s.Body = "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"<think>hm</think>All good.\"}}]}"; r = AskModel.Send(AskModel.Of("local"), one, null); ok("local: " + r.Why + "|" + r.Text, r.Ok && r.Text == "All good." && s.Last.Contains("\"qwen3:8b\"") && !s.Last.Contains(key));
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            }));
            T("ask model: each failure said plainly, never followed elsewhere, never with the key", () => WithModels(s =>
            {
                var bad = new List<string>(); AskModel.SetKey("claude", "sk-test-only-123"); s.Body = "{\"type\":\"error\",\"error\":{\"type\":\"some_error\",\"message\":\"sk-test-only-123 odd words\"}}";
                foreach (var z in new[] { "400|refused the request (400, some_error)", "401|accept your key", "402|credit", "404|no model called", "413|too long", "429|limit", "500|busy or down", "529|busy or down" })
                { var p = z.Split('|'); s.Code = int.Parse(p[0]); var r = AskModel.Send(AskModel.Of("claude"), one, null); if (r.Ok || !r.Why.Contains(p[1]) || r.Why.Contains("sk-test")) bad.Add(p[0] + ": " + r.Why); }
                using (var other = new FakeModel()) { s.Code = 307; s.More = "Location: " + other.At + "/v1/messages\r\n"; var r = AskModel.Send(AskModel.Of("claude"), one, null); if (r.Ok || other.Count > 0) bad.Add("a redirect was followed"); s.More = ""; }
                s.Code = 200; s.Body = "<html>sign in</html>"; if (AskModel.Send(AskModel.Of("claude"), one, null).Ok) bad.Add("a web page taken for an answer");
                Cfg.AskAiAddr = "http://127.0.0.1:" + R119ClosedPort(); AskModel.SetModel("local", "x"); var n = AskModel.Send(AskModel.Of("local"), one, null); if (!n.Why.Contains("start Ollama or LM Studio")) bad.Add("nobody there: " + n.Why);
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            }));
            T("ask model: the local address is this PC or the home network, and bad settings fall back", () =>
            {
                var bad = new List<string>(); foreach (var z in new[] { "localhost:1234|http://localhost:1234", "192.168.1.20:11434|http://192.168.1.20:11434", "http://10.0.0.5:80/v1|http://10.0.0.5:80", "8.8.8.8:11434|", "example.com|", "http://a:b@localhost:1|", "file:///c:/x|", "|" }) { var p = z.Split('|'); string g = AskModel.CleanAddr(p[0]); if (g != p[1]) bad.Add(p[0] + " -> " + g); }
                string was = Cfg.AskAi, ad = Cfg.AskAiAddr, mo = Cfg.AskAiModels;
                try { Cfg.Read("askai", "evil"); Cfg.Read("askaiaddr", "http://example.com"); Cfg.Read("askaimodels", "claude:ok-1;x:y;gemini:../v1;local:a b"); if (Cfg.AskAi != "mindbot" || Cfg.AskAiAddr != AskModel.Ollama || Cfg.AskAiModels != "claude:ok-1;local:a b") bad.Add(Cfg.AskAi + " " + Cfg.AskAiAddr + " " + Cfg.AskAiModels); }
                finally { Cfg.AskAi = was; Cfg.AskAiAddr = ad; Cfg.AskAiModels = mo; }
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
            T("ask model: readings wait for Send, typed words don't, and Stop and \"forget\" hold", () => WithModels(s =>
            {
                var bad = new List<string>(); Action<string, bool> ok = (w, b) => { if (!b) bad.Add(w); }; AskModel.SetKey("claude", "sk-test-only-123"); s.Body = "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"Hi.\"}]}";
                using (var w = AskWindow.ForTest(M))
                {
                    Dictionary<string, object> got = null; w.ReplyForTest = d => got = d; Func<string, string> f = k => got != null && got.ContainsKey(k) ? Convert.ToString(got[k]) : ""; int id = 1;
                    Action<string, string> ask = (q, facts) => { got = null; w.ModelAsk((double)id++, new Dictionary<string, object> { { "q", q }, { "facts", facts } }); };
                    Cfg.AskAi = "mindbot"; ask("hello", ""); ok("MindBot sends", f("off") == "True" && s.Count == 0);
                    Cfg.AskAi = "gemini"; ask("hello", ""); ok("no key: " + f("why"), f("why").Contains("key") && s.Count == 0);
                    Cfg.AskAi = "claude"; ask("hello", ""); Pump(() => got != null, 5000); ok("typed words: " + f("text") + f("why"), f("text") == "Hi." && s.Count == 1 && w.TalkNow == 2);
                    ask("why slow", "Ping 40 ms to HomeNet"); ok("readings left without asking", got == null && s.Count == 1); ok("the strip shows it all", (w.FullNow ?? "").Contains("Ping 40 ms to HomeNet") && w.FullNow.Contains("why slow") && w.FullNow.Contains(AskModel.Rules));
                    w.AnswerForTest(false); ok("Not now: " + f("why"), got != null && s.Count == 1 && w.TalkNow == 2);
                    ask("why slow", "Ping 40 ms to HomeNet"); w.AnswerForTest(true); Pump(() => got != null, 5000); ok("Send", f("text") == "Hi." && s.Count == 2 && s.Last.Contains("Ping 40 ms") && s.Last.Contains("hello") && w.TalkNow == 4);
                    Cfg.AskAiShow = false; ask("and now", "Ping 41 ms"); Pump(() => got != null, 5000); ok("asked though switched off", f("text") == "Hi." && s.Count == 3);
                    w.ForgetForTest(); ok("forget", w.TalkNow == 0); ask("again", ""); Pump(() => got != null, 5000); ok("an old chat went after forget", !s.Last.Contains("Ping 41") && s.Last.Contains("again"));
                    s.WaitMs = 8000; var sw = System.Diagnostics.Stopwatch.StartNew(); ask("long one", ""); Pump(() => s.Count == 5, 3000); w.StopJobs(); Pump(() => false, 200); ok("Stop", sw.ElapsedMilliseconds < 4000 && w.JobsNow == 0 && w.TalkNow == 2); s.WaitMs = 0;
                }
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            }));
        }
    }
}
