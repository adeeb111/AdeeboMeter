// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    // 25 Dec (Adeeb: "for trading, gaming, streaming we only taking account the internet not the PC"): is this PC up to it? One judge for the
    // three, with each one's own limits. Pure: everything it reads comes in, so the self-test holds it. It never says "fine" about a part
    // that wasn't read, and it starts nothing: the live numbers the app already has, and the soft run's kept answers.
    static class PcFit
    {
        internal sealed class In
        {
            public double Cpu = double.NaN, Mem = double.NaN, GpuBusy = double.NaN, GpuMem = double.NaN, Battery = double.NaN;   /* % */
            public bool GpuHot, Unplugged, Saver, Restart, DiskSlow, Playing; public string CpuTop = "", MemTop = "", GpuTop = "";   /* Playing: a game is running now - a busy PC is then the game itself */
            public int Parts = 3, Clock = 3;   /* kept levels: parts running slower than they could, the clock */
        }
        // Soft: worth a line, never the answer on the plate. App: the program to name in the line under it
        internal sealed class Find { public string Id = "", Icon = "", Head = "", Line = "", App = "", Go = ""; public int Lv; public bool Soft; }

        internal static List<Find> Judge(string use, In x)
        {
            var l = new List<Find>(); bool game = use == "game", trade = use == "trade", video = use == "video";
            Action<string, string, int, string, string, string, string> add = (id, icon, lv, head, line, app, go) => l.Add(new Find { Id = id, Icon = icon, Lv = lv, Head = head, Line = line, App = app, Go = go });
            // a film needs little; a game needs the processor to itself
            double look = game ? 60 : 75, bad = game ? 85 : 92;
            if (x.Playing ? x.Cpu >= 95 : x.Cpu >= look) add("cpu", "cpu", !x.Playing && x.Cpu >= bad ? 2 : 1, x.Playing ? "The processor is at its limit." : "Your PC is busy right now.", x.CpuTop != "" ? "{0} is working the most." : "Close what you don't need.", x.CpuTop, "procs");
            if (x.Mem >= 85) add("mem", "ram", x.Mem >= 92 ? 2 : 1, x.Mem >= 92 ? "Your PC's memory is nearly full." : "Your PC's memory is getting full.", x.MemTop != "" ? "{0} holds the most." : "Close what you don't need.", x.MemTop, "procs");
            if (x.DiskSlow) add("disk", "database", 1, "Your drive is slow right now.", "Something is reading or writing a lot.", "", "procs");
            if (!trade)
            {
                if (x.GpuHot) add("heat", "gpu", 1, "Your graphics card is too hot.", "It slows down to cool off. Give it air.", "", "gpu");
                if (game && x.GpuMem >= Limits.GpuMemFull) add("vram", "gpu", 1, "Your graphics memory is nearly full.", x.GpuTop != "" ? "{0} holds the most." : "A game starting now would stutter.", x.GpuTop, "gpu");
                if (game && x.Playing && x.GpuBusy >= 97) add("gpu", "gpu", 1, "The graphics card is at its limit.", "Lower the game's graphics for a smoother picture.", "", "gpu");
                else if (!x.Playing && x.GpuBusy >= (game ? 50 : 90)) add("gpu", "gpu", 1, "Something is using your graphics card.", x.GpuTop != "" ? "{0} is on it now." : "Close it first.", x.GpuTop, "gpu");
            }
            if (x.Unplugged && !double.IsNaN(x.Battery) && x.Battery < 20) add("battery", "bolt", x.Battery < 10 ? 2 : 1, "Your battery is running low.", "Plug in before you start.", "", "tool:battery");
            else if (x.Saver) add("saver", "bolt", 1, "Battery saver is slowing your PC.", "Plug in, or turn it off.", "", "tool:battery");
            else if (game && x.Unplugged) add("power", "bolt", 1, "Your PC is on battery.", "Games run slower. Plug in first.", "", "tool:battery");
            if (trade && x.Clock == 1 || trade && x.Clock == 2) add("clock", "clock", 1, "Your PC's clock is off.", "Orders are stamped with the time. Set it again.", "", "tool:clock");
            // Windows picks its own moment: that can't be in the middle of the market's day
            if (x.Restart) l.Add(new Find { Id = "restart", Icon = "clock", Lv = 1, Soft = !trade, Head = "Windows is waiting to restart.", Line = "Restart now, so it can't pick a bad moment.", Go = "care" });
            if (x.Parts == 1 || x.Parts == 2) l.Add(new Find { Id = "parts", Icon = "cpu", Lv = 1, Soft = true, Head = "A part of your PC runs slower than it could.", Line = "See which one, and what to do.", Go = "tool:fullspeed" });
            return l.OrderBy(f => f.Soft ? 1 : 0).ThenByDescending(f => f.Lv).ToList();
        }
        // which one the plate names: the PC when it is the worse of the two, or when the internet is fine or not known and the PC isn't. net: 0-3
        internal static bool PcLeads(int net, Find f) { return f != null && !f.Soft && (net == 0 || net == 3 && f.Lv == 2 || net < 3 && f.Lv > net); }
    }
}
