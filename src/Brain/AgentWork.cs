// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 22 Dec (Adeeb: the AI & Agents page is "very shallow"): the engine behind its five questions. Everything here is worked out
    // from what Agents.cs already reads (process list, processor time, memory, the graphics card) - no prompt, code, file name or
    // clipboard, and a command line only to recognise a program (as Agents.cs does), never kept or shown.
    //   AgentWork      - what each agent is doing: its passport, the programs it started, what it left running
    //   AgentTimeline  - what happened: one point a minute and the events, kept on disk
    //   AgentLook      - worth a look: findings, each with its evidence, what isn't known and a next step
    //   AgentPlan      - what fits now
    // Every value says where it comes from (AiBasis). Missing is never 0: V is NaN and Why says why.
    // The words a page shows (Title, Label, NotKnown, Next, Why) are fixed English texts: L.T(...) them; numbers sit beside them.
    enum AiBasis { Unknown, Measured, Reported, Estimated }
    sealed class AiVal
    {
        public readonly double V; public readonly AiBasis From; public readonly string Why;
        AiVal(double v, AiBasis from, string why) { bool no = double.IsNaN(v) || double.IsInfinity(v); V = no ? double.NaN : v; From = no ? AiBasis.Unknown : from; Why = why ?? ""; }
        public bool Known { get { return From != AiBasis.Unknown; } }
        public string Label { get { return Word(From); } }
        public static string Word(AiBasis b) { return b == AiBasis.Measured ? "Measured" : b == AiBasis.Reported ? "Reported" : b == AiBasis.Estimated ? "Estimated" : "Can't be known"; }
        public static AiVal Measured(double v, string why = "") { return new AiVal(v, AiBasis.Measured, why); }
        public static AiVal Reported(double v, string why = "") { return new AiVal(v, AiBasis.Reported, why); }
        public static AiVal Estimated(double v, string why = "") { return new AiVal(v, AiBasis.Estimated, why); }
        public static AiVal No(string why) { return new AiVal(double.NaN, AiBasis.Unknown, why); }
    }
    // one line of evidence: a fixed English label, its value (numbers and names), where it comes from
    sealed class AiFact { public string Label = "", Value = ""; public AiBasis From = AiBasis.Measured; public AiFact() { } public AiFact(string label, string value, AiBasis from = AiBasis.Measured) { Label = label; Value = value; From = from; } }

    static class AgentWork
    {
        // the kinds of program an agent starts, in this order; KindWord gives the words for a page
        public static readonly string[] Kinds = { "agent", "terminal", "git", "build", "test", "mcp", "node", "python", "other" };
        public static string KindWord(string kind)
        {
            switch (kind) { case "agent": return "The agent itself"; case "terminal": return "Terminal"; case "git": return "Git"; case "build": return "Compiler or build"; case "test": return "Test runner"; case "mcp": return "MCP server"; case "node": return "Node"; case "python": return "Python"; default: return "Other programs"; }
        }
        public sealed class KindUse { public string Kind = ""; public int Procs; public AiVal Cpu, MemMb; public List<string> Programs = new List<string>(); }
        // one process of an agent's family. ParentKey: the Key of the process that started it ("" for the root); Depth 0 = the root
        public sealed class Child { public int Pid, Depth; public string Key = "", ParentKey = "", Program = "", Kind = ""; public DateTime Started = DateTime.MinValue; public AiVal Cpu, MemMb; }
        public sealed class Passport
        {
            public string Key = "", Agent = "", Name = "", Icon = "", Status = "", Models = ""; public bool Local, Truncated; public DateTime ReadAt;
            public DateTime Started = DateTime.MinValue;     /* when its program started (Windows says); MinValue = not known */
            public DateTime Since;                          /* watched since: this session's first reading */
            public DateTime IdleSince = DateTime.MinValue;   /* MinValue = not idle now */
            public AiVal IdleForMin, ActiveMin, IdleMin;     /* this session */
            public AiVal ActiveTodayMin, IdleTodayMin;       /* today, every instance of this kind of agent */
            public AiVal Cpu, MemMb, MemPeakMb, GpuMb, GpuPeakMb, GpuPct, WriteMb, EnergyWh, TokensInToday, TokensOutToday; public int Procs, ProcsPeak, Conns, External;
            public List<KindUse> Groups = new List<KindUse>(); public List<Child> Tree = new List<Child>();   /* parents before their children */
        }
        // a process an agent started that is still running after the agent closed
        public sealed class Left { public string Agent = "", Instance = "", AgentKey = "", Key = "", Program = "", Kind = ""; public int Pid; public DateTime Closed, Started = DateTime.MinValue; public AiVal MemMb; }
        // what no reading can say, for every agent
        public static readonly string[] CantKnow = { "What it was asked, and what it answered", "Which files it read or sent", "Whether it is thinking or waiting for you", "What one task cost" };

        static volatile List<Passport> passports = new List<Passport>(); static volatile List<Left> left = new List<Left>();
        public static long Ver;   /* goes up after every reading */
        // cheap: the last reading, already in memory (every minute; every 5 s while Agents.PageOpen). Don't change the lists.
        public static List<Passport> Passports() { return passports; }
        public static Passport Of(string key) { return passports.FirstOrDefault(p => p.Key == key); }
        public static List<Left> LeftBehind() { return left; }
    }
}
