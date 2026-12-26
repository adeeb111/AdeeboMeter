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
    sealed partial class FullView
    {
        // ---------- What's running
        void RefreshProcs()
        {
            lastProcs = DateTime.UtcNow;
            List<AppStat> l; lock (M.L) l = M.Apps;
            bool same = l != null && ReferenceEquals(l, procs);   /* 28 Nov (perf): the sampler hands over a new list when it has new numbers - same list, nothing to redraw */
            procs = l ?? new List<AppStat>();
            if (!same) { procList.Invalidate(); procInfo.Invalidate(); }
            if (procSel != null) LoadProcConns(procSel);
            // where unknown programs live (once per name, off the UI thread)
            var todo = procs.Where(a => Explain.Find(a.Name) == null && Explain.Find(Monitor.RawOf(a.Name)) == null && !procWhere.ContainsKey(a.Name)).Select(a => new KeyValuePair<string, int>(a.Name, a.Pid)).ToList();
            if (todo.Count == 0 || whereBusy) return;
            whereBusy = true;
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin(L.T("Looking up where programs live")); try { 
                var res = new Dictionary<string, string>();
                foreach (var t in todo) { string path = ""; try { path = Native.ExePath(t.Value); } catch { } res[t.Key] = path == "" ? "" : Explain.Where(path); }
                try { BeginInvoke((Action)delegate { foreach (var kv in res) procWhere[kv.Key] = kv.Value; whereBusy = false; procList.Invalidate(); }); } catch { whereBusy = false; }
            } finally { __bz.End(); } });
        }
        string CatOf(AppStat a)
        {
            var e = Explain.Find(a.Name) ?? Explain.Find(Monitor.RawOf(a.Name));
            if (e != null) return e.Cat;
            string w; procWhere.TryGetValue(a.Name, out w);
            return w == "windows" ? Explain.Help : w == "programfiles" || w == "user" ? Explain.App : Explain.Other;
        }
        // the selected program's connections right now (TCP to where, ports it listens on, UDP ports) - off the UI thread
        List<Conn> procConns; volatile bool procConnBusy;
        void LoadProcConns(string name)
        {
            if (procConnBusy) return;
            // bug-hunt ML-143: the connection list the page already read in the last 10 seconds is used, not a fresh read of every table
            var snap = connSnap; if (snap != null && (DateTime.UtcNow - lastConns).TotalSeconds < 10) { procConns = snap.Where(c => c.Proc == name).ToList(); procInfo.Invalidate(); return; }
            procConnBusy = true;
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin(L.T("Listing this program's connections")); try { 
                List<Conn> l = null; try { l = M.Connections(true).Where(c => c.Proc == name).ToList(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("app connections: " + e.Message); l = ConnUnread; }   /* 19 Dec (T129-2): a failed read says so - never "reading..." forever */
                try { BeginInvoke((Action)delegate { procConnBusy = false; if (procSel == name) { procConns = l; procInfo.Invalidate(); } }); } catch (InvalidOperationException) { procConnBusy = false; }
            } finally { __bz.End(); } });
        }
        static readonly List<Conn> ConnUnread = new List<Conn>();
        static readonly string[] ConnReading = { "Connections", "reading..." }, ConnNone = { "Connections", "none right now - it isn't using the network" }, ConnMore = { "", "... and more. My Security › Connections shows them all" };
        static List<string[]> ConnRows(List<Conn> l)
        {
            var rows = new List<string[]>();
            if (l == null) { rows.Add(ConnReading); return rows; }
            if (ReferenceEquals(l, ConnUnread)) { rows.Add(new[] { "Connections", "couldn't read Windows' connection table just now - pick the program again" }); return rows; }
            var tcp = l.Where(c => c.Proto != "UDP" && c.State != "LISTEN" && c.State != "BOUND").ToList();   /* T152-1: an idle bound socket isn't a connection */ var lis = l.Where(c => c.State == "LISTEN").ToList(); var udp = l.Where(c => c.Proto == "UDP").ToList(); var uports = udp.Select(c => c.LocalPort).Distinct().OrderBy(p => p).ToList();
            if (l.Count == 0) { rows.Add(ConnNone); return rows; }
            /* 19 Dec (T94-5): every "and more" counts the same grouping it caps */
            var tg = tcp.GroupBy(c => (c.Host != "" ? c.Host : c.RemoteIp) + ":" + c.RemotePort.ToString(CultureInfo.InvariantCulture)).OrderByDescending(g => g.Count()).ToList();
            foreach (var g in tg.Take(20))
                rows.Add(new[] { "TCP to", g.Key + (g.Count() > 1 ? "  × " + g.Count() : "") + "  ·  " + string.Join(", ", g.Select(c => c.State).Distinct()) });
            if (tg.Count > 20) rows.Add(ConnMore);
            foreach (var c in lis.OrderBy(c => c.LocalPort).Take(10))
            {
                bool all = c.Local.StartsWith("0.0.0.0", StringComparison.Ordinal) || c.Local.StartsWith("[::]", StringComparison.Ordinal);
                rows.Add(new[] { "Listens on", "TCP port " + c.LocalPort.ToString(CultureInfo.InvariantCulture) + (all ? " - open to other devices (if Windows Firewall lets them in)" : c.Local.StartsWith("127.", StringComparison.Ordinal) || c.Local.StartsWith("[::1]", StringComparison.Ordinal) ? " - this PC only" : " - on " + c.Local) });
            }
            if (lis.Count > 10) rows.Add(new[] { "Listens on", "+" + (lis.Count - 10).ToString(CultureInfo.InvariantCulture) + " more ports" });
            if (udp.Count > 0) rows.Add(new[] { "UDP ports", string.Join(", ", uports.Take(16).Select(p => p.ToString(CultureInfo.InvariantCulture))) + (uports.Count > 16 ? " +" + (uports.Count - 16).ToString(CultureInfo.InvariantCulture) + " more" : "") + "  ·  calls, games, DNS and discovery use UDP" });
            return rows;
        }
        void SelectProc(AppStat a)
        {
            procSel = a.Name; procFacts = null; procPathSel = ""; procConns = null; procOther = null; LoadProcConns(a.Name); procInfo.AutoScrollPosition = Point.Empty; procList.Invalidate(); procInfo.Invalidate();
            string name = a.Name; int pid = a.Pid;
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin(L.T("Reading this program's details")); try { 
                string path = ""; try { path = Native.ExePath(pid); } catch { }
                var f = Explain.FileFacts(path);
                /* 19 Dec (T55-1): copies sharing this name, from another folder, are named - one with the same name can't hide inside the real one's row */
                List<string> other = null;
                try
                {
                    Dictionary<int, string> pn; lock (M.L) pn = M.PidNames;
                    var paths = (pn ?? new Dictionary<int, string>()).Where(kv => kv.Value == name && kv.Key != pid).Take(30).Select(kv => { try { return Native.ExePath(kv.Key) ?? ""; } catch { return ""; } }).Where(z => z != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    other = paths.Where(z => !string.Equals(z, path, StringComparison.OrdinalIgnoreCase)).Take(5).ToList();
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
                try { BeginInvoke((Action)delegate { if (procSel == name) { procFacts = f; procPathSel = path; procOther = other; procInfo.Invalidate(); } }); } catch { }
            } finally { __bz.End(); } });
        }
        sealed class ProcRow { public AppStat A; public Explain.Entry E; public string C; }
        List<AppStat> procRowsFor; string procRowsKey = ""; int procRowsCount; readonly Dictionary<string, List<ProcRow>> procRowsByCat = new Dictionary<string, List<ProcRow>>();
        bool procByCpu;   /* Review-1: the list says which way it's sorted - Memory (default) or CPU, a click on the header swaps */
        void PaintProcList(Graphics g)
        {
            g.TranslateTransform(procList.AutoScrollPosition.X, procList.AutoScrollPosition.Y);
            Begin(procList);
            float x = 40 * S, y = 2 * S, w = procList.ClientSize.Width - 60 * S, rh = 46 * S;
            string q = procSearch.Box.Text.Trim();
            // bug-hunt ML-142: filtered and sorted only when the list, the search or the order changes - not on every paint
            string pk = q + "|" + procByCpu; if (!ReferenceEquals(procRowsFor, procs) || pk != procRowsKey) { procRowsFor = procs; procRowsKey = pk; procRowsByCat.Clear();
            var items = procs.Where(a => a.Name != "Idle").Select(a => new ProcRow { A = a, E = Explain.Find(a.Name) ?? Explain.Find(Monitor.RawOf(a.Name)), C = CatOf(a) })
                             .Where(i => q == "" || i.A.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (i.E != null && (i.E.Friendly.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || i.E.Tag.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))).ToList();
            procRowsCount = items.Count;
            foreach (var grp in items.GroupBy(i => i.C)) procRowsByCat[grp.Key] = (procByCpu ? grp.OrderByDescending(i => i.A.Cpu).ThenByDescending(i => i.A.Mem) : grp.OrderByDescending(i => i.A.Mem)).ToList(); }
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                // 26 Dec (Adeeb: "a lot of UI issues still left"): one white card - its top is the header strip (procHead), so this starts above the view
                float tall = procRowsCount == 0 ? 48 * S : procRowsByCat.Values.Sum(l => l.Count == 0 ? 0 : 32 * S + l.Count * rh) + 10 * S; Kit.Box(g, new RectangleF(24 * S, -40 * S, w + 32 * S, tall + 42 * S));
                if (procRowsCount == 0) { g.DrawString(procs.Count == 0 ? Voice.P("Reading the process list...", "Loading...") : L.T("Nothing by that name."), Draw.fBody, muted, x, y + 8 * S); y += 48 * S; }
                foreach (var cat in Explain.CatOrder)
                {
                    List<ProcRow> rows; if (!procRowsByCat.TryGetValue(cat, out rows)) rows = new List<ProcRow>();
                    if (rows.Count == 0) continue;
                    y += 8 * S;
                    g.DrawString(L.T(cat) + "  ·  " + rows.Count, Draw.fTiny, muted, x, y); y += 24 * S;
                    foreach (var i in rows)
                    {
                        var a = i.A; var rr = new RectangleF(x - 10 * S, y, w + 20 * S, rh);
                        if (a.Name == procSel) Theme.Fill(g, new RectangleF(rr.X, rr.Y + 1 * S, rr.Width, rr.Height - 3 * S), 10 * S, Theme.BlueSoft);
                        Theme.Fill(g, new RectangleF(x, y + rh / 2 - 5 * S, 10 * S, 10 * S), 5 * S, i.E == null ? Theme.Grey : i.E.Close == 2 ? Theme.Red : i.E.Close == 3 ? Theme.C("#8250DF") : i.E.Close == 1 ? Theme.Amber : Theme.Green);
                        string title = i.E != null ? i.E.Friendly : a.Name;
                        string subl = (i.E != null ? i.E.Tag : "") + (a.Count > 1 ? (i.E != null ? "   ·   " : "") + L.F("{0} copies", a.Count) : "");
                        float tx = x + 20 * S, tw = w - 20 * S - 150 * S;
                        g.DrawString(title + (i.E != null && !string.Equals(i.E.Friendly, a.Name, StringComparison.OrdinalIgnoreCase) ? "  (" + a.Name + ")" : ""), Draw.fBodyB, ink, new RectangleF(tx, y + 5 * S, tw, 18 * S), nowrap);
                        g.DrawString(subl, Draw.fSmall, muted, new RectangleF(tx, y + 23 * S, tw, 18 * S), nowrap);
                        string mem = Draw.MemStr(a.Mem), cpu = a.CpuText("0.0");
                        var ms = g.MeasureString(mem, Draw.fBodyB); g.DrawString(mem, Draw.fBodyB, ink, x + w - 64 * S - ms.Width, y + 14 * S);
                        var cs = g.MeasureString(cpu, Draw.fBodyB); g.DrawString(cpu, Draw.fBodyB, sub, x + w - cs.Width, y + 14 * S);
                        if (!ReferenceEquals(i, rows[rows.Count - 1])) g.DrawLine(line, x, y + rh - 1, x + w, y + rh - 1);
                        var captured = a; ActNamed(procList, rr, delegate { SelectProc(captured); }, a.Name + "  " + mem + "  " + cpu);
                        y += rh;
                    }
                }
            }
            var need = new Size(0, (int)(y + 20 * S)); SetNeed(procList, need);
        }
        // the column header: its own strip above the list (procHead), lined up with the list's columns
        void PaintProcHead(Graphics g)
        {
            Begin(procHead);
            float x = 40 * S, w = procList.ClientSize.Width - 60 * S, hh = procHead.ClientSize.Height; Kit.Box(g, new RectangleF(24 * S, 6 * S, w + 32 * S, hh + 60 * S));
            using (var line = new Pen(Theme.Line2)) g.DrawLine(line, x, hh - 1, x + w, hh - 1);
            using (var muted = new SolidBrush(Theme.Muted)) using (var on = new SolidBrush(Theme.Ink))
            {
                g.DrawString(Kit.Sent("APP"), Draw.fTiny, muted, x + 20 * S, 16 * S);
                string mh = Kit.Sent("MEMORY") + (procByCpu ? "" : " ▼"), ch = Kit.Sent("CPU") + (procByCpu ? " ▼" : "");
                var mz = g.MeasureString(mh, Draw.fTiny); var cz = g.MeasureString(ch, Draw.fTiny);
                float mx = x + w - 64 * S - mz.Width, cx = x + w - cz.Width;
                g.DrawString(mh, Draw.fTiny, procByCpu ? muted : on, mx, 16 * S); g.DrawString(ch, Draw.fTiny, procByCpu ? on : muted, cx, 16 * S);
                ActNamed(procHead, new RectangleF(mx - 6 * S, 0, mz.Width + 12 * S, hh), delegate { procByCpu = false; procHead.Invalidate(); procList.Invalidate(); }, mh);
                ActNamed(procHead, new RectangleF(cx - 6 * S, 0, cz.Width + 12 * S, hh), delegate { procByCpu = true; procHead.Invalidate(); procList.Invalidate(); }, ch);
            }
        }
        void PaintProcInfo(Graphics g)
        {
            g.TranslateTransform(procInfo.AutoScrollPosition.X, procInfo.AutoScrollPosition.Y);
            Begin(procInfo);
            float x = 32 * S, y = 26 * S, w = procInfo.ClientSize.Width - 64 * S;
            // the story sits on a raised card that runs the panel's full height
            Kit.Box(g, new RectangleF(12 * S, 6 * S, procInfo.ClientSize.Width - 24 * S, Math.Max(procInfo.ClientSize.Height, procInfo.AutoScrollMinSize.Height) - 18 * S));
            var a = procs.FirstOrDefault(p => p.Name == procSel);
            if (a == null)
            {
                int total = procs.Sum(p => p.Count);
                // 26 Dec (Adeeb: "looks cluttered"): one line, and what the dots mean
                using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub))
                {
                    string head = L.T("What's running on this PC"), line = total == 0 ? L.T("Reading...") : L.F("{0} processes from {1} programs. Click one to see what it does.", total, procs.Count);
                    float hh = Draw.Measure(head, Draw.fTitle, (int)w).Height, lh = Draw.Measure(line, Draw.fBody, (int)w).Height; g.DrawString(head, Draw.fTitle, ink, new RectangleF(x, y, w, hh + 4)); y += hh + 4 * S; g.DrawString(line, Draw.fBody, sub, new RectangleF(x, y, w, lh + 4)); y += lh + 18 * S;
                    foreach (var d in new[] { Tuple.Create(Theme.Green, "Safe to close"), Tuple.Create(Theme.Amber, "Best left running"), Tuple.Create(Theme.Red, "Don't close it"), Tuple.Create(Theme.C("#8250DF"), "Managed by your IT team"), Tuple.Create(Theme.Grey, "Not in the guide") })
                    { Theme.Fill(g, new RectangleF(x + 2 * S, y + 5 * S, 10 * S, 10 * S), 5 * S, d.Item1); g.DrawString(L.T(d.Item2), Draw.fBody, sub, x + 22 * S, y); y += 28 * S; }
                }
            }
            else
            {
                var e = ProcEntry(a.Name, procFacts, procPathSel);
                string facts = a.Count + (a.Count == 1 ? " copy" : " copies") + "   ·   " + Draw.MemStr(a.Mem) + " memory   ·   " + a.CpuText("0.0") + " CPU";
                using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(facts, Draw.fMonoS, mb, x, y); y += 22 * S;
                { string pn = a.Name; MsLink(g, procInfo, L.T("Passport") + (L.IsRtl ? " ‹" : " ›"), x, y, delegate { OpenPassportByName(pn); }); y += 24 * S; }   /* 21 Dec: My Apps › Passport */
                y = ExplainPaint.Paint(g, e, x, y, w, false);
                y += 10 * S;
                var rows = new List<string[]>();
                rows.Add(new[] { "Program file", procFacts == null ? "reading..." : procPathSel != "" ? procPathSel : "hidden by Windows (protected process)" });
                if (procFacts != null && procFacts[0] != "") rows.Add(new[] { "Describes itself as", procFacts[0] });
                if (procFacts != null && procFacts[1] != "") rows.Add(new[] { "Publisher", procFacts[1] });
                if (procFacts != null) rows.Add(new[] { L.T("Where it lives"), Explain.WhereText(procPathSel == "" ? "" : procFacts[3]) });
                if (procOther != null && procOther.Count > 0) rows.Add(new[] { L.T("Same name, another file"), string.Join("\n", procOther) + "\n" + L.T("Programs with one name but different files - check the one that isn't where you expect.") });
                y = ExplainPaint.Section(g, "ON THIS PC", rows, x, y, w);
                y += 6 * S;
                y = ExplainPaint.Section(g, "ITS CONNECTIONS RIGHT NOW", ConnRows(procConns), x, y, w);
            }
            var need = new Size(0, (int)(y + 30 * S)); SetNeed(procInfo, need);
        }
    }
}
