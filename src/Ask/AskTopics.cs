// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask (21 Dec 2026, Adeeb: "make sure ask knows all of this and he can drive it, specially he should be able to create the
// flows, instruct how to create flows or suggest flow creation" and "ask should help how to connect claude, gpt or other llms").
// The questions about the app itself ("=? id" in knowledge/ask.txt, read by Ask.Topic): flows (make, list, run, results),
// the new pages (GPU, Hardware, Find out why for AI models, My Security, My Apps, AI & Agents) and connecting an AI
// assistant. Each answer is a few lines and chips; a chip is a named call the window runs (AskWindow.Run):
//   open:<page>        opens that page in AdeeboMeter (settings:ai = Settings on AI assistants)
//   flow_ready:<id>    sets up a ready-made flow, on - AdeeboMeter's own Run / Not now strip asks first (it changes something)
//   copy_mcp_setup     copies the same setup Settings copies
//   an Mcp tool        flow_run, gpu_now, hardware_now, agents, run_check (through Mcp.RunForAsk; level 2 asks first)
// Nothing here runs anything by itself: the person presses a chip, and the strip, for anything that sends or changes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class AskTopics
    {
        public const string FlowsPage = "Toolbox › My checks";   /* the same flows are in Terminal › Flow */
        static Dictionary<string, object> Chip(string label, string call, Dictionary<string, object> args = null)
        {
            var d = new Dictionary<string, object> { { "label", label }, { "call", call } };
            if (args != null) d["args"] = args;
            return d;
        }
        static Dictionary<string, object> Open(string label, string page) { return Chip(label, "open:" + page); }
        static string Title(string id) { return Flows.ReadyTitle(id); }
        static string[] ReadyOf(string id) { return Flows.Ready.FirstOrDefault(z => z[0] == id); }
        static string Low(string s) { return string.IsNullOrEmpty(s) ? "" : char.ToLowerInvariant(s[0]) + s.Substring(1); }

        // the pages a chip may open: the window's own pages, and Settings on AI assistants
        internal static bool PageKnown(string page) { return page == "settings" || page == "settings:ai" || (page.StartsWith("settings:", StringComparison.Ordinal) && AskDo.SettingKnown(page.Substring(9))) || FullView.PageNames().Any(p => p.Key == page); }

        // ---------------------------------------------------------------- the question -> { text, chips, offer }
        // null: not a question about the app (MindBot and the measure hook have it)
        internal static Dictionary<string, object> Answer(string q)
        {
            var g = Ask.Topic(q); if (g == null) return null;
            return AnswerFor(g.Intent, q);
        }
        internal static Dictionary<string, object> AnswerFor(string intent, string q)
        {
            var chips = new List<object>(); string text;
            switch (intent)
            {
                case "flow_make": text = HowToMake(q, chips); break;
                case "flow_list": text = ListFlows(chips); break;
                case "flow_run": text = RunFlow(q, chips); break;
                case "flow_results": text = FlowResults(q, chips); break;
                case "connect": text = Connect(q, System.Windows.Forms.Application.ExecutablePath, Cfg.McpLevel); chips.Add(Open("Open AI assistants settings", "settings:ai")); chips.Add(Chip("Copy the setup", "copy_mcp_setup")); break;
                case "feat_gpu":
                    text = "GPU (My PC › GPU): how busy the graphics card is per engine (AI, 3D, video), its memory and which programs hold it, and - where NVIDIA's nvidia-smi is installed - temperature, power and clocks.";
                    chips.Add(Chip("Read the graphics card now", "gpu_now")); chips.Add(Open("Open GPU", "gpu")); chips.Add(SetUpChip("gpu-memory-full", "Keep evidence when graphics memory fills")); break;
                case "feat_hw":
                    text = "Hardware (My PC › Hardware): what is inside this PC and what holds it back - the processor's speed now against resting, memory in use and each stick's speed against its rating, disks, board, BIOS and Secure Boot, screens' refresh, and hardware errors in 30 days.";
                    chips.Add(Chip("Read the hardware now", "hardware_now")); chips.Add(Open("Open Hardware", "hw")); break;
                case "feat_aiwhy":
                    text = "Why is my AI model slow? (Toolbox, a Find-out-why check): each loaded model, how much of it runs on the processor instead of the graphics card, the card's memory, and what else holds it. Part of a model on the processor runs many times slower.";
                    chips.Add(Chip("Find out why (AI model)", "run_check", new Dictionary<string, object> { { "id", "aiwhy" }, { "inputs", new List<object>() } })); chips.Add(Open("Open AI & Agents", "ai")); break;
                case "feat_sec":
                    text = "My Security: Overview (what changed on this PC), Connections (who this PC talks to), Privacy, Checkup (Windows' locks, missing fixes, risky apps) and World. It never says \"secure\": it says what it found, and what it couldn't check.";
                    chips.Add(Open("Open My Security", "secview")); chips.Add(Open("Open the Checkup", "security")); chips.Add(SetUpChip("security-evening", "Check security every evening")); break;
                case "feat_apps":
                    text = "My Apps: All apps (what each one used and who it talks to), Passport (one app's story: where it connects, when it first went online) and Start-up (what starts with Windows).";
                    chips.Add(Open("Open My Apps", "apps")); chips.Add(Open("Open Passport", "passport")); chips.Add(Open("Open Start-up", "startup")); break;
                case "feat_ai":
                    text = "AI & Agents: the AI agents and models running now (Claude Code, Codex, Ollama...) with every process each started - processor, memory, graphics card - and their problems (a crash loop, graphics memory full, a model partly on the processor); History and cost too.";
                    chips.Add(Chip("What are they doing now", "agents")); chips.Add(Open("Open AI & Agents", "ai")); break;
                default: return null;
            }
            chips.RemoveAll(c => c == null);
            var offer = chips.Cast<Dictionary<string, object>>().FirstOrDefault(c => !((string)c["call"]).StartsWith("open:", StringComparison.Ordinal) && (string)c["call"] != "copy_mcp_setup");
            var r = new Dictionary<string, object> { { "topic", intent }, { "text", text }, { "chips", chips } };
            if (offer != null) r["offer"] = offer;
            return r;
        }

        // ---------------------------------------------------------------- flows
        // a flow of this ready-made one already there (its name, or name-2...), or null
        internal static Flows.Info Existing(string readyId, List<Flows.Info> flows = null)
        {
            var re = new Regex("^" + Regex.Escape(readyId) + "(-[0-9]+)?$", RegexOptions.IgnoreCase);
            return (flows ?? Flows.List()).FirstOrDefault(f => re.IsMatch(f.Name));
        }
        // the chip that sets a ready-made flow up - none when the person has it already
        static Dictionary<string, object> SetUpChip(string readyId, string label)
        {
            if (ReadyOf(readyId) == null || Existing(readyId) != null) return null;
            return Chip(label, "flow_ready:" + readyId);
        }
        // which ready-made flow a question names ("lag", "morning", "drop"...), or null
        static readonly string[][] ReadyWords = {
            new[] { "lag-spike", @"\b(lag|lags|lagging|laggy|spike|spikes|ping)\b" }, new[] { "why-did-it-drop", @"\b(drop|drops|dropped|dropping|dropout|disconnect\w*|cut|cuts)\b" },
            new[] { "call-trouble", @"\b(call trouble|stutter\w*|choppy|robotic)\b" }, new[] { "call-ready", @"\b(call|calls|teams|zoom|meeting)\b" },
            new[] { "gpu-memory-full", @"\b(gpu|graphics|vram)\b" }, new[] { "morning-health", @"\b(morning|daily|every day|health)\b" },
            new[] { "weekly-isp-report", @"\b(isp|provider|weekly|week)\b" }, new[] { "storage-guard", @"\b(storage|disk|space)\b" },
            new[] { "security-evening", @"\b(security|evening)\b" }, new[] { "vpn-before-after", @"\bvpn\b" }, new[] { "game-ready", @"\b(game|games|gaming)\b" } };
        internal static string ReadyNamed(string q)
        {
            string t = (q ?? "").ToLowerInvariant();
            foreach (var w in ReadyWords) if (Regex.IsMatch(t, w[1])) return w[0];
            return null;
        }

        static string HowToMake(string q, List<object> chips)
        {
            string named = ReadyNamed(q);
            var lines = new List<string> {
                "A flow is a list of AdeeboMeter checks that runs by itself and keeps what it finds as evidence.",
                "1. Open " + FlowsPage + " (or Terminal › Flow) and press + New flow - or Use it on a ready-made one.",
                "2. When: when you press Run, at a time (every day at 08:00), or on an event - a lag spike, a dropout, a call that stutters, a VPN connecting.",
                "3. Steps: pick the checks top to bottom; If lets a step depend on what the one before found.",
                "4. Save, and turn it On. Every run is kept " + Cfg.FlowKeepDays.ToString(CultureInfo.InvariantCulture) + " days in Outputs, and a finding is a line in History." };
            var flows = Flows.List();
            var ready = new List<string>();
            if (named != null) ready.Add(named);
            foreach (var id in new[] { "lag-spike", "why-did-it-drop", "call-trouble", "morning-health" }) if (!ready.Contains(id)) ready.Add(id);
            var free = ready.Where(id => Existing(id, flows) == null).Take(3).ToList();
            if (free.Count > 0) lines.Add("Or I can set up a ready-made one now - " + string.Join("; ", free.Select(id => Title(id) + ": " + Low(ReadyOf(id)[2]).TrimEnd('.'))) + ".");
            if (named != null && Existing(named, flows) != null) lines.Add("You already have the " + Title(named) + " flow (" + (Existing(named, flows).M.On ? "on" : "off") + ").");
            foreach (var id in free) chips.Add(Chip("Set up " + Title(id), "flow_ready:" + id));
            chips.Add(Open("Open My checks", "flows"));
            return string.Join("\n", lines);
        }

        static string FlowLine(Flows.Info f)
        {
            string when = f.T.Kind == "manual" ? "when you press Run" : Low(f.T.Say());
            string last = f.S == null || f.S.Last == DateTime.MinValue ? "not run yet" : "last run " + f.S.Last.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + (f.S.Said != "" ? ": " + Draw.Trunc(f.S.Said, 80) : "");
            string state = f.M.On ? "on" : f.M.By != "" ? "off - proposed by " + f.M.By + ", waits for you" : "off";
            return "• " + f.Name + " - " + state + ", " + when + "; " + last;
        }
        static string ListFlows(List<object> chips)
        {
            var flows = Flows.List();
            if (flows.Count == 0)
            {
                foreach (var id in new[] { "lag-spike", "why-did-it-drop", "morning-health" }) chips.Add(Chip("Set up " + Title(id), "flow_ready:" + id));
                chips.Add(Open("Open My checks", "flows"));
                return "No flows yet. A flow runs checks by itself (at a time, or when something happens) and keeps what it found. Ready-made ones: " + string.Join(", ", Flows.Ready.Select(r => Title(r[0]))) + ".";
            }
            var lines = new List<string> { flows.Count == 1 ? "You have 1 flow:" : "You have " + flows.Count.ToString(CultureInfo.InvariantCulture) + " flows:" };
            lines.AddRange(flows.Take(8).Select(FlowLine));
            if (flows.Count > 8) lines.Add("... and " + (flows.Count - 8).ToString(CultureInfo.InvariantCulture) + " more in " + FlowsPage + ".");
            foreach (var f in flows.Where(z => z.M.On || z.M.By == "").Take(2)) chips.Add(Chip("Run " + f.Name + " now", "flow_run", new Dictionary<string, object> { { "flow", f.Name } }));
            chips.Add(Open("Open My checks", "flows"));
            return string.Join("\n", lines);
        }
        // the person's flow a question names: the most of its name's words in the question
        internal static Flows.Info FlowNamed(string q, List<Flows.Info> flows)
        {
            var qw = new HashSet<string>(Regex.Split((q ?? "").ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length >= 3 && w != "flow" && w != "flows" && w != "run" && w != "the"));
            Flows.Info best = null; int bn = 0;
            foreach (var f in flows)
            {
                var nw = Regex.Split(f.Name.ToLowerInvariant() + " " + Title(Regex.Replace(f.Name, "-[0-9]+$", "")).ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length >= 3).Distinct();
                int n = nw.Count(qw.Contains); if (n > bn) { bn = n; best = f; }
            }
            return best;
        }
        static string RunFlow(string q, List<object> chips)
        {
            var flows = Flows.List(); var f = FlowNamed(q, flows);
            if (f == null)
            {
                string named = ReadyNamed(q);
                if (named != null && Existing(named, flows) == null)
                {
                    chips.Add(Chip("Set up " + Title(named), "flow_ready:" + named)); chips.Add(Open("Open My checks", "flows"));
                    return "You don't have the " + Title(named) + " flow yet. Set it up and it runs by itself " + Low(Flows.Trig.Parse(ReadyOf(named)[1]).Say()) + "; you can run it any time too.";
                }
                if (flows.Count == 0) { chips.Add(Open("Open My checks", "flows")); return "No flows yet - ask \"how do I make a flow\", or start from a ready-made one in " + FlowsPage + "."; }
                foreach (var x in flows.Take(4)) chips.Add(Chip("Run " + x.Name, "flow_run", new Dictionary<string, object> { { "flow", x.Name } }));
                return "Which one? " + string.Join(", ", flows.Take(8).Select(x => x.Name)) + ".";
            }
            if (!f.M.On && f.M.By != "") { chips.Add(Open("Open My checks", "flows")); return f.Name + " was proposed by " + f.M.By + " and waits for you: read its steps in " + FlowsPage + " and turn it on first."; }
            chips.Add(Chip("Run " + f.Name + " now", "flow_run", new Dictionary<string, object> { { "flow", f.Name } })); chips.Add(Open("Open My checks", "flows"));
            return f.Name + (f.M.On ? " runs by itself " + (f.T.Kind == "manual" ? "only when you press Run" : Low(f.T.Say())) : " is off") + ". Run it now? It takes seconds to a few minutes, using only checks that change nothing; what it finds goes to " + FlowsPage + " › Outputs.";
        }
        static string FlowResults(string q, List<object> chips)
        {
            var flows = Flows.List(); var f = FlowNamed(q, flows);
            var runs = Flows.Runs(f != null ? f.Name : null, 5);
            chips.Add(Open("Open My checks", "flows"));
            if (runs.Count == 0) return "No runs kept yet" + (f != null ? " of " + f.Name : "") + " - run a flow, or turn one on.";
            var lines = new List<string> { "The last " + (runs.Count == 1 ? "run" : runs.Count.ToString(CultureInfo.InvariantCulture) + " runs") + (f != null ? " of " + f.Name : "") + ", newest first:" };
            foreach (var r in runs)
                lines.Add("• " + r.Flow + ", " + r.Start.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + " - " + (r.Found != "" ? Draw.Trunc(r.Found, 100) : Flows.StateWord(r.Worst)) + (r.Why != "" ? " (" + Draw.Trunc(r.Why, 50) + ")" : ""));
            lines.Add("Each run's report and files: " + FlowsPage + " › Outputs.");
            return string.Join("\n", lines);
        }

        // ---------------------------------------------------------------- "why did it lag" -> keep evidence next time
        // the ready-made flow that keeps evidence of this problem, and its chip's words; null when none fits
        internal static string[] NextFor(string intent, string q)
        {
            bool gpu = Regex.IsMatch(q ?? "", @"\b(gpu|graphics|vram|video memory)\b", RegexOptions.IgnoreCase);
            switch (intent)
            {
                case "game": return new[] { "lag-spike", "Keep evidence next time it lags" };
                case "drops": case "down": return new[] { "why-did-it-drop", "Keep evidence next time it drops" };
                case "calls": return new[] { "call-trouble", "Keep evidence next time a call stutters" };
                case "pc": return gpu ? new[] { "gpu-memory-full", "Keep evidence when graphics memory fills" } : null;
                case "disk": return new[] { "storage-guard", "Watch free space every evening" };
                case "slow": return new[] { "weekly-isp-report", "Keep a weekly report on your provider" };
                case "vpn": return new[] { "vpn-before-after", "Check the VPN each time it connects" };
            }
            return null;
        }
        // the line under a "why" answer, and the chip (null when the flow is there already)
        internal static Dictionary<string, object> NextOffer(string intent, string q, out string line)
        {
            line = null; var n = NextFor(intent, q); if (n == null) return null;
            var r = ReadyOf(n[0]); if (r == null) return null;
            var have = Existing(n[0]);
            if (have != null) { line = "Your " + Title(n[0]) + " flow is already set up (" + (have.M.On ? "on" : "off") + ") - what it caught is in " + FlowsPage + " › Outputs."; return null; }
            line = "For next time: the " + Title(n[0]) + " flow runs by itself " + Low(Flows.Trig.Parse(r[1]).Say()) + " and keeps what it finds as evidence (" + Low(r[2]).TrimEnd('.') + ").";
            return Chip(n[1], "flow_ready:" + n[0]);
        }

        // ---------------------------------------------------------------- set up a ready-made flow (the person pressed Run on the strip)
        // never a second copy: one already there is said, not made again
        internal static string SetUpReady(string id)
        {
            var r = ReadyOf(id); if (r == null) return "No ready-made flow called " + id + ".";
            var have = Existing(id);
            if (have != null) return "You already have the " + Title(id) + " flow (" + have.Name + ", " + (have.M.On ? "on" : "off - turn it on in " + FlowsPage) + "), so I didn't make a second one. What it found is in " + FlowsPage + " › Outputs.";
            string name = Flows.UseReady(id); if (name == null) return "Couldn't set up " + Title(id) + ".";
            var t = Flows.Trig.Parse(r[1]) ?? new Flows.Trig(); var m = new Flows.Meta();
            string when = t.Timed ? Low(t.Say()) : Low(t.Say()) + (t.Event ? " (at most every " + m.Gap.ToString(CultureInfo.InvariantCulture) + " min, " + m.Cap.ToString(CultureInfo.InvariantCulture) + " times a day)" : "");
            return "Done: the " + Title(id) + " flow is set up and on. It runs by itself " + when + " - " + Low(r[2]).TrimEnd('.') + ". Each run is kept " + Cfg.FlowKeepDays.ToString(CultureInfo.InvariantCulture) + " days in " + FlowsPage + " › Outputs, and a finding is a line in History. Turn it off there any time.";
        }

        // ---------------------------------------------------------------- connecting an AI assistant
        // only what AdeeboMeter itself supports: the helper "AdeeboMeter.exe --mcp" (Program.cs, Mcp.Serve) and the setup
        // Settings copies (Mcp.SetupJson); the levels as Settings › General › AI assistants says them
        internal static string Connect(string q, string exe, int level)
        {
            string t = (q ?? "").ToLowerInvariant();
            bool gpt = Regex.IsMatch(t, @"\b(chat ?gpt|gpt|openai)\b"), codex = t.Contains("codex"), desk = t.Contains("desktop"), code = Regex.IsMatch(t, @"claude ?code"),
                 claude = t.Contains("claude"), other = Regex.IsMatch(t, @"\b(cursor|vs ?code|copilot|gemini|ollama|llama|other)\b");
            bool all = !(gpt || codex || claude || other);
            var l = new List<string> { "AdeeboMeter talks to AI assistants over MCP: the assistant starts \"" + Mcp.Stable(exe) + "\" --mcp on this PC, and that asks the running AdeeboMeter. Nothing is opened to the network." };
            l.Add("1. Settings › General › AI assistants: choose how much - Look (readings, history, the PC report; nothing sent or changed), Look and run checks (also What's wrong?, Where's the break? and the Toolbox checks - test traffic only) or Act (also flush DNS and watch a destination; it asks you first). It is " + Mcp.LevelName(level) + " now.");
            l.Add("2. Leaving Off copies the setup: " + Mcp.SetupJson(exe) + (StoreCopy.AgentMoves ? " " + StoreCopy.AliasOff : ""));
            if (all || claude && !code || desk) l.Add("Claude Desktop: paste it into its config (the mcpServers part) and restart Claude.");
            if (all || code || codex || other) l.Add((code ? "Claude Code" : codex ? "Codex" : other ? "Other apps (Cursor, VS Code, Gemini...)" : "Claude Code, Codex and other MCP apps") + ": add a local (stdio) MCP server named adeebometer whose command is the exe above with the argument --mcp - the same two things the setup holds.");
            if (gpt) l.Add("ChatGPT (the app or the website) can't start a program on your PC, so it can't use AdeeboMeter directly. OpenAI's Codex, which runs on your PC, can - as above.");
            l.Add("Then ask the assistant something like \"what's wrong with my internet\" - it starts with status and can offer you a flow to keep evidence.");
            return string.Join("\n", l);
        }
    }
}
