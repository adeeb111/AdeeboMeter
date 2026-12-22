// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // worth a look: only from numbers that were read
    static class AgentLook
    {
        // Id: idle_memory, left_behind, memory_growing, memory_full, heavy_together, crash_loop. Level 1 worth a look, 2 problem.
        // Key: the instance ("" = the whole PC or a kind of agent)
        public sealed class Finding { public string Id = "", Title = "", Agent = "", Instance = "", Key = "", NotKnown = "", Next = ""; public int Level = 1; public List<AiFact> Evidence = new List<AiFact>(); }
        static volatile List<Finding> now = new List<Finding>();
        public static List<Finding> Now() { return now; }   /* cheap; changes with AgentWork.Ver */
    }
    // what fits now
    static class AgentPlan
    {
        // Id: agent, model, call, build. Verdict: fits, tight, not_now, unknown (VerdictWord gives the words)
        public sealed class Answer { public string Id = "", Title = "", Agent = "", Verdict = "unknown", Why = "", Caveat = ""; public double SizeGb = double.NaN; public int Sessions; public List<AiFact> Facts = new List<AiFact>(); }
        public static string VerdictWord(string v) { return v == "fits" ? "Fits" : v == "tight" ? "Tight" : v == "not_now" ? "Not now" : "Not known yet"; }
        public static long Ver;   /* goes up when the past sessions were read; the numbers of now change with AgentWork.Ver */
        // cheap: from what is in memory. Claude Code, Codex, a call, a big build, then the usual model sizes
        public static List<Answer> Now() { return new List<Answer>(); }
        public static Answer Agent(string agent) { return new Answer { Id = "agent", Agent = agent }; }
        public static Answer Model(double sizeGb) { return new Answer { Id = "model", SizeGb = sizeGb }; }
    }
}
