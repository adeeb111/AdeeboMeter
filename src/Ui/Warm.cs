// The first opening of the big window took about 3 s: .NET compiles each piece of code the first time it runs, and the window
// needs hundreds at once (21 Dec, measured: 3.2 s of processor time, 1.6 s with these compiled before). So the biggest ones are
// compiled ahead, once, on a background thread: 30 s after the start when the PC isn't busy, or as soon as the pointer comes to
// the corner widget. Nothing is run or drawn, only compiled. A light PC does it on the pointer only.
using System;
using System.Reflection;
using System.Threading;

namespace AdeeboMeter
{
    static class Warm
    {
        static int begun;
        static Timer later;   /* kept, or the garbage collector takes the timer before it rings */
        // type: its methods (".ctor" = every constructor); a name that's gone is skipped, the self-test counts them
        internal const string List =
            "FullView: .cctor Tools2 .ctor PaintOutlookBody PaintOverview1 PaintSideNav CalcSpecs OnTimer2 PaintSpeedCard SelectTool EnsureToolbox2 PaintOvNow " +
            "PaintSetup ShowTab2 PaintWeek PaintOlLive PaintGateway MoneySpecs PaintWatch PaintSetupUses PaintWelcome FlowEnsure FieldUi AssistFor FlowParseBlocks " +
            "DrawGauge PaintReadings PaintFrontDoor MkWeekFacts PaintFinding PlaceTop0 FlowScript PaintFooter FillSpec DrawSymptom BuildInsidePage OverviewTick " +
            "GpuSigs ShowTab0 BuildLearnPage PaintQuickChecks PageBadge PaintFontChoice PaintHomeDisk PaintVerdictActs WPic CasualTick LogoNeedle ListUi " +
            "BuildCalcForm OutlookTick BuildPinBar UpdateBadges|" +
            "Kit: Icon Header|" +
            "Draw: Buddy Card Title TileCard SpeedCard GamerCard FieldTile MetricCard Hat SpeedChip Loc MarketTile Chip PathStrip TileChipNow Init EngineerCard " +
            "GameTile CallsCard|" +
            "LiveCapture: Snapshot|" +
            "MyMarket: Holiday|" +
            "Games: BuiltIn ApplyFile|" +
            "Paper: WeatherGlyph|" +
            "HwLive: Holding|" +
            "Notes: Put|" +
            "Glyphs: Parse Arc|" +
            "Ledger: Record|" +
            "Trig: Parse0|" +
            "Theme: Logo Gauge|" +
            "Mood: Quip|" +
            "Findings: All|" +
            "MarketData: ParseValet|" +
            "Weather: Load|" +
            "SectionSay: HomePc|" +
            "Sectors: PcCerts DownNow|" +
            "Sports: ReminderTick|" +
            "Flows: Split|" +
            "GpuNow: Verdict|" +
            "RoundBox: .ctor|" +
            "TermView: Relayout|" +
            "Markets: Holiday ";
        public static void Soon(Func<bool> busy)
        {
            if (Program.LowEnd || SelfTest.Running) return;
            int tries = 0;
            later = new Timer(delegate { if (begun != 0 || ++tries > 20) { later.Dispose(); return; } if (!busy()) { later.Dispose(); Go(); } }, null, 30000, 30000);
        }
        // the window is opening: too late to begin; one under way goes on (each piece it finishes is one less for the window)
        public static void Skip() { Interlocked.Exchange(ref begun, 1); }
        public static void Go()
        {
            if (Interlocked.Exchange(ref begun, 1) != 0) return;
            var t = new Thread(() =>
            {
                try { int bad; var sw = System.Diagnostics.Stopwatch.StartNew(); int n = Compile(out bad); Program.Log("window code made ready: " + n + " pieces in " + sw.ElapsedMilliseconds + " ms"); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("window code: " + e.Message); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "warm" };
            t.Start();
        }
        internal static int Compile(out int missing)
        {
            const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            int n = 0; missing = 0;
            foreach (var part in List.Split('|'))
            {
                int c = part.IndexOf(':'); var t = typeof(Warm).Assembly.GetType("AdeeboMeter." + part.Substring(0, c)); var names = part.Substring(c + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (t == null) { missing += names.Length; continue; }
                foreach (var name in names)
                {
                    var l = t.GetMember(name, MemberTypes.Method | MemberTypes.Constructor, F); if (l.Length == 0) missing++;   /* by name: the whole type's list isn't kept in memory */
                    foreach (var m in l) { var b = m as MethodBase; if (b == null || b.IsAbstract || b.ContainsGenericParameters) continue; System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(b.MethodHandle); n++; }
                }
            }
            return n;
        }
    }
}
