// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    enum AiSpan { Min5, Min30, Hour, Today, Days7 }
    static class AgentTimeline
    {
        public sealed class Part { public string Name = ""; public double Cpu = double.NaN, MemMb = double.NaN, GpuMb = double.NaN; }
        // NaN = not read. Cpu and GpuPct are % of the whole PC. Gap: nothing was read between the point before and this one (don't join them)
        public sealed class Point { public DateTime T; public int Agents; public double Cpu = double.NaN, MemMb = double.NaN, GpuMb = double.NaN, GpuPct = double.NaN, PcCpu = double.NaN, PcMemPct = double.NaN, PcGpuMb = double.NaN; public bool Gap; public List<Part> By = new List<Part>(); }
        // Kind: started, running (was already open), closed, crashed, tool_started, tool_ended, memory, left. Value: processes left / memory %; NaN = none
        public sealed class Event { public DateTime T; public string Kind = "", Agent = "", Instance = "", Program = "", ProgramKind = ""; public double Value = double.NaN; public int Level; }
        public static string EventWord(string kind)
        {
            switch (kind) { case "started": return "Started"; case "running": return "Was already running"; case "closed": return "Closed"; case "crashed": return "Crashed"; case "tool_started": return "Started a program"; case "tool_ended": return "Its program ended"; case "memory": return "Memory almost full"; case "left": return "Left programs running"; default: return ""; }
        }
        // Ready false: still being read (lists empty). Notes: fixed English texts (nothing kept, history off, some events left out...)
        public sealed class View { public AiSpan Span; public DateTime From, To; public bool Ready; public List<Point> Points = new List<Point>(); public List<Event> Events = new List<Event>(); public AiVal MinutesRead = AiVal.No("Not read yet"); public List<string> Notes = new List<string>(); }
        public static long Ver;   /* goes up when a new View is ready */
        // cheap: the last view of that span in memory; asks for a fresh one in the background when it is old. Points oldest first
        // (at most 300), events newest first (at most 500)
        public static View Read(AiSpan span) { return new View { Span = span }; }
    }
}
