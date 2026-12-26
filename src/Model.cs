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
    sealed class Ring
    {
        readonly double[] a; int n, head; readonly object k = new object();
        public Ring(int size) { a = new double[size]; }
        public void Clear() { lock (k) { n = 0; head = 0; } }
        public void Add(double v) { lock (k) { a[head] = v; head = (head + 1) % a.Length; if (n < a.Length) n++; } }
        double At(int back) { return a[((head - 1 - back) % a.Length + a.Length) % a.Length]; }
        public double Last { get { lock (k) return n == 0 ? double.NaN : At(0); } }
        public double[] Values(int max)
        {
            lock (k)
            {
                int c = Math.Min(n, max); double[] r = new double[c];
                for (int i = 0; i < c; i++) r[i] = At(c - 1 - i);
                return r;
            }
        }
        // the middle value, NaN left out (NaN when nothing was measured)
        public static double Middle(double[] v)
        {
            var x = (v ?? new double[0]).Where(d => !double.IsNaN(d)).OrderBy(d => d).ToArray(); if (x.Length == 0) return double.NaN;
            return x.Length % 2 == 1 ? x[x.Length / 2] : (x[x.Length / 2 - 1] + x[x.Length / 2]) / 2;
        }
        public double Avg(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n), c = 0; double s = 0;
                for (int i = 0; i < m; i++) { double v = At(i); if (!double.IsNaN(v)) { s += v; c++; } }
                return c == 0 ? double.NaN : s / c;
            }
        }
        public double Max(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n); double r = double.NaN;
                for (int i = 0; i < m; i++) { double v = At(i); if (!double.IsNaN(v) && (double.IsNaN(r) || v > r)) r = v; }
                return r;
            }
        }
        public double Sum(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n); double s = 0;
                for (int i = 0; i < m; i++) { double v = At(i); if (!double.IsNaN(v)) s += v; }
                return s;
            }
        }
        public double Jitter(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n), c = 0; double s = 0, prev = double.NaN;
                for (int i = m - 1; i >= 0; i--)
                {
                    double v = At(i); if (double.IsNaN(v)) continue;
                    if (!double.IsNaN(prev)) { s += Math.Abs(v - prev); c++; }
                    prev = v;
                }
                return c == 0 ? double.NaN : s / c;
            }
        }
    }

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
    }

    // A small "what changed" log: only changes are recorded, kept for 2 hours (max 300 lines), in memory only.
    sealed class Timeline
    {
        public sealed class Ev { public DateTime T; public int Lv; public string Kind, Text; public DateTime Mono; public int Part = -1; }   /* Part (19 Dec, T4-10): which part of the path a verdict was about, 0 PC .. 3 DNS - read from the levels, never from the words */   /* T for showing the time; Mono for "how long ago" */
        readonly List<Ev> list = new List<Ev>(); readonly object k = new object();
        public void Clear() { lock (order) lock (k) list.Clear(); }   /* 22 Dec: "Delete all saved history" - recent events went on listing what was in memory */
        public void Add(int lv, string kind, string text) { Add(lv, kind, text, -1); }
        readonly object order = new object();   /* 19 Dec (T11-7): one event at a time from list to file to alert - two threads can't file them swapped; readers only wait on k */
        public void Add(int lv, string kind, string text, int part)
        {
            lock (order) AddInOrder(lv, kind, text, part);
        }
        void AddInOrder(int lv, string kind, string text, int part)
        {
            lock (k)
            {
                var now = DateTime.Now; var mono = Clock.Mono;
                // same text within 2 minutes: once - timed on the clock that never jumps (a DST or clock change must not hide events for an hour)
                if (list.Count > 0 && list[list.Count - 1].Text == text && (mono - list[list.Count - 1].Mono).TotalSeconds < 120) return;
                list.Add(new Ev { T = now, Lv = lv, Kind = kind, Text = text, Mono = mono, Part = part });
                var cut = mono.AddHours(-2); list.RemoveAll(e => e.Mono < cut);
                if (list.Count > 300) list.RemoveRange(0, list.Count - 300);
            }
            History.Event(lv, kind, text);   /* bug-hunt L-73: the file is written after the list's lock is let go */
            var ev = new Ev { T = DateTime.Now, Lv = lv, Kind = kind, Text = text };
            bool said = false;
            try { said = Alerts.OnEvent(ev); Calls.OnEvent(ev); } catch { }
            // 13 Dec: the 7-day history (Worth a look) - every change, quietly; not the app's own start, not one a balloon said
            if (!said && kind != "app") try { Notes.Log(kind, lv, text, "", kind == "wifi" ? "link" : kind == "pc" ? "procs" : ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
        public List<Ev> Recent(int n) { lock (k) { var r = list.Skip(Math.Max(0, list.Count - n)).ToList(); r.Reverse(); return r; } }
        public static string Ago(DateTime t) { return Ago(DateTime.Now - t); }
        /* Callers that measured on Clock.Mono pass the span, so a clock or DST change can't stretch or shrink it */
        public static string Ago(TimeSpan d)
        {
            if (d < TimeSpan.Zero) d = TimeSpan.Zero;   /* never "-59 min" */
            return d.TotalSeconds < 60 ? ((int)d.TotalSeconds) + " s" : d.TotalMinutes < 60 ? ((int)d.TotalMinutes) + " min" : ((int)d.TotalHours) + " h " + d.Minutes + " min";
        }
    }

    sealed class Snap
    {
        public string Hint = "";
        public List<Timeline.Ev> Recent = new List<Timeline.Ev>();
        // review 1.1.6 D1 #1/#10: a snapshot starts as "checking" - no green verdict, no 0 ms, until something was measured
        public int Level; public string Headline = AdeeboMeter.L.T("Checking your connection..."), Chip = "Checking", Flow = ""; public int Countdown; public bool Waiting = true, Offline;   /* Offline: no network at all (review 1.1.6 P1 #2 - the buddy reads this, not the translated headline) */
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
