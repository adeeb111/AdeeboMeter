// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== small data types
    sealed class AppStat { public string Name; public double Cpu; public long Mem; public int Count, Pid; public bool NoCpu; /* 21 Dec: no second reading yet - its CPU isn't known (0 until then), so it is shown as a dash and never named */ public string CpuText(string f) { return NoCpu ? "-" : Cpu.ToString(f, System.Globalization.CultureInfo.CurrentCulture) + "%"; } }

    sealed class Conn
    {
        public string Key, Proc, Proto, Local, Remote, State, RemoteIp, Host = "", HostFrom = "";
        public int Pid, LocalPort, RemotePort;
    }

    sealed class Detail
    {
        public string Title = "", Note = "", TopTitle = "";
        public List<string[]> Lines = new List<string[]>(), Top = new List<string[]>();
        // 30 Dec (Adeeb: "enhance and simplify the side panels"): one big number, a word for it, a bar or the last minute, and who is behind it
        public string Big = "", Sub = "", Word = ""; public int Lv = 3; public double Pct = double.NaN; public double[] Hist, Hist2; public bool Dots;   /* Dots: each line starts with its level */
        public List<double> Share = new List<double>();   /* how full each Top line's bar is, 0-1 */
    }

    // what else happens with a new line in the timeline (the Linux engine has its own)
    static class EventHook
    {
        internal static void After(Timeline.Ev ev)
        {
            bool said = false;
            try { said = Alerts.OnEvent(ev); Calls.OnEvent(ev); } catch { }
            // 13 Dec: the 7-day history (Worth a look) - every change, quietly; not the app's own start, not one a balloon said
            if (!said && ev.Kind != "app") try { Notes.Log(ev.Kind, ev.Lv, ev.Text, "", ev.Kind == "wifi" ? "link" : ev.Kind == "pc" ? "procs" : ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
    }

    sealed class Snap
    {
        public string Hint = "";
        public List<Timeline.Ev> Recent = new List<Timeline.Ev>();
        // review 1.1.6 D1 #1/#10: a snapshot starts as "checking" - no green verdict, no 0 ms, until something was measured
        public int Level; public string Headline = AdeeboMeter.L.T("Checking your connection..."), Chip = "Checking", Flow = ""; public int Countdown; public bool Waiting = true, Limited, Offline; public int PcLv { get { return Path != null && Path.Length > 0 ? Path[0] : 3; } }   /* what the verdict says about this PC: every page shows this one */ public string WaitWord { get { return AdeeboMeter.L.T(Limited ? "No fault seen" : "Checking"); } }   /* 30 Dec: "Checking" only while something is */   /* Offline: no network at all (review 1.1.6 P1 #2 - the buddy reads this, not the translated headline) */
        // 17 Dec (the "waiting shown as fine" family): the level to SHOW - unknown (grey) while it's still checking, never green.
        // Every dot, pill, ring and colour reads this; Level stays what the checks found (0 also while nothing is known yet).
        public int Shown { get { return Waiting && Level == 0 ? Levels.Unknown : Level; } }
        public int[] Path = { 3, 3, 3, 3, 3 };
        public string[] PathLabel = { "PC", "LAN", "ISP", "DNS", "Internet" }, PathMain = new string[5], PathSub = new string[5];
        public double Cpu = double.NaN, Mem = double.NaN, Disk = double.NaN, DiskWin = double.NaN, Down = double.NaN, Up = double.NaN, Ping = double.NaN, Jitter = double.NaN, LossPct = double.NaN, DnsMs = double.NaN;
        public double[] DownHist = Array.Empty<double>(), UpHist = Array.Empty<double>(), NetHist = Array.Empty<double>();   /* NetHist: the internet check, last 60 */
        public double GwMs = double.NaN;
        // hunt 19 H1-8: the middle of the last five samples (and loss over the last 30) - Ask judges these, so one spike is not "the slow part"
        public double GwSteady = double.NaN, PingSteady = double.NaN, DnsSteady = double.NaN, CpuSteady = double.NaN, LossSteady = double.NaN, LossRaw = double.NaN;   /* Raw: as counted; Steady: what a page may judge by (Situation.LossShown) */
        public bool Call; public double TodayDown, TodayUp;   /* bytes since midnight (while AdeeboMeter ran) */
        public bool OwnTraffic;   /* this PC's own download or upload fills the line */
        public string MemText = "", DiskText = "", DiskName = "";   /* Disk: the busiest one, DiskName its letters; DiskWin: the one Windows runs from (what the verdicts judge) */
        public Dictionary<string, Detail> Details = new Dictionary<string, Detail>();
        public List<string[]> Health = new List<string[]>();
        public List<double[]> HealthHist = new List<double[]>();
        public List<AppStat> TopMem = new List<AppStat>(), TopCpu = new List<AppStat>(); public Culprit.Pick Busiest; internal Situation.Result Sit; public bool LinkWait;   /* Busiest: who keeps the processor busy (Culprit); Sit: the shared judgement behind the headline; LinkWait: cable or Wi-Fi isn't known yet */
    }
}
