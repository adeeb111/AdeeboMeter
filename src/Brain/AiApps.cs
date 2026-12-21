// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "yes, and only show it when you detect it's installed"): the AI & Agents page is on the bar only on a PC
    // that has an AI app - Ollama, LM Studio, Jan, GPT4All, the Claude or ChatGPT app - found in its usual install folder (all
    // readable without admin), or an AI app session in the last 30 days. Looked for at start and every 30 minutes, off the UI.
    static class AiApps
    {
        static readonly string[][] Where = {
            new[] { "Ollama", @"%LOCALAPPDATA%\Programs\Ollama\ollama.exe" }, new[] { "Ollama", @"%USERPROFILE%\.ollama\models" },
            new[] { "LM Studio", @"%LOCALAPPDATA%\Programs\LM Studio" }, new[] { "LM Studio", @"%USERPROFILE%\.lmstudio" },
            new[] { "Jan", @"%LOCALAPPDATA%\Programs\Jan" }, new[] { "GPT4All", @"%LOCALAPPDATA%\nomic.ai\GPT4All" }, new[] { "GPT4All", @"%USERPROFILE%\gpt4all" },
            new[] { "Claude", @"%LOCALAPPDATA%\AnthropicClaude" }, new[] { "ChatGPT", @"%LOCALAPPDATA%\Packages\OpenAI.ChatGPT-Desktop_*" },
            new[] { "Claude Code", @"%USERPROFILE%\.claude\projects" }, new[] { "Codex", @"%USERPROFILE%\.codex" }, new[] { "OpenClaw", @"%USERPROFILE%\.openclaw" }, new[] { "Gemini CLI", @"%USERPROFILE%\.gemini" },
            new[] { "AnythingLLM", @"%LOCALAPPDATA%\Programs\AnythingLLM" }, new[] { "KoboldCpp", @"%LOCALAPPDATA%\Programs\koboldcpp" } };
        static volatile string[] found = new string[0]; static DateTime next = DateTime.MinValue; static volatile bool busy;
        public static long Ver;   /* goes up when the list changes - the window rebuilds its bar */
        internal static string[] TestFound;   /* the self-test sets what was "found" */
        public static string[] Found { get { return TestFound ?? found; } }
        public static bool Shown { get { return Found.Length > 0; } }
        public static void Tick()
        {
            if (busy || DateTime.UtcNow < next || TestFound != null) return;
            busy = true; next = DateTime.UtcNow.AddMinutes(30);
            Task.Factory.StartNew(() =>
            {
                try
                {
                    var l = Look();
                    if (string.Join("|", l) != string.Join("|", found)) { found = l; System.Threading.Interlocked.Increment(ref Ver); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ai apps: " + e.Message); }
                finally { busy = false; }
            });
        }
        static string[] Look()
        {
            var l = new List<string>();
            foreach (var w in Where)
            {
                if (l.Contains(w[0])) continue;
                try
                {
                    string p = Environment.ExpandEnvironmentVariables(w[1]);
                    if (p.EndsWith("*", StringComparison.Ordinal)) { string dir = Path.GetDirectoryName(p); if (Directory.Exists(dir) && Directory.GetDirectories(dir, Path.GetFileName(p)).Length > 0) l.Add(w[0]); }
                    else if (File.Exists(p) || Directory.Exists(p)) l.Add(w[0]);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
            }
            try { foreach (var c in AppTrack.Read(DateTime.Now.AddDays(-30), "", "ai")) { string n = Pretty(c[2]); if (!l.Contains(n)) l.Add(n); if (l.Count > 12) break; } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return l.ToArray();
        }
        public static string Pretty(string proc)
        {
            switch ((proc ?? "").ToLowerInvariant())
            {
                case "ollama": case "ollama app": case "ollama_llama_server": return "Ollama";
                case "lm studio": case "lms": return "LM Studio";
                case "claude": return "Claude"; case "chatgpt": return "ChatGPT"; case "gpt4all": return "GPT4All";
                default: return proc ?? "";
            }
        }
    }
}
