// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    // Situation judges numbers; this hands it the live ones (nothing is measured here) and keeps the one line about a second fault
    // that Home, Ask and the checks share. "Also(...)" is said after the first finding, so two faults are both named.
    static class SituationNow
    {
        internal static Situation.In Of(Monitor m)
        {
            var x = new Situation.In(); var snap = m.Latest; double[] gw, net, names, loss, late, other, gwL, netL, gwAll, marks, whens, otherUp; double gwSeq; bool sentLate; string gwAddr; DateTime netAt, otherAt, okAt; bool icmpEver, dnsFail; int never;
            lock (m.L)
            {
                gwAddr = m.Gateway != "" ? m.Gateway : m.Gateway6; gw = m.GwPing.Values(30); net = m.NetPing.Values(30); names = m.Dns.Values(12); loss = m.Loss.Values(30); late = m.NetLate.Values(30); other = m.Other.Values(30); gwL = m.GwLong.Values(120); netL = m.NetLong.Values(120); marks = m.NetMark.Values(120); whens = m.NetWhen.Values(120); gwSeq = m.GwSeq; gwAll = m.GwHist.Values(marks.Length == 0 ? 0 : (int)Math.Max(0, Math.Min(3200, gwSeq - marks[0] + 8))); otherUp = m.OtherUp.Values(30); sentLate = m.NamesFailAt > m.NetOkAt; okAt = m.NetOkAt; otherAt = m.OtherAt; netAt = m.NetAt;
                x.Wifi = m.HasWifi || m.AdapterKind == "Wi-Fi"; x.Signal = Cfg.WifiSec == 0 ? -1 : m.WifiSignal; x.Vpn = m.VpnUp && m.VpnWay != 0;   /* a split VPN carries company traffic only: the internet isn't in it */ x.GwEver = m.GwEverReplied; x.NetEver = m.NetEverReplied || net.Any(v => !double.IsNaN(v));
                dnsFail = m.DnsFailedLast; icmpEver = m.NetIcmpEver; never = m.NetNeverN; x.NoAddress = m.Apipa != "";
            }
            x.GwEver |= gw.Any(v => !double.IsNaN(v)); x.HomeRouter = gwAddr == "" || Monitor.HomeRouter(gwAddr); x.Offline = m.OfflineNow || snap != null && snap.Offline; x.Proxied = m.NetProxied;
            try { Baseline.Usual(Brain.NetKey, out x.UsualGw, out x.UsualNet); } catch (System.IO.IOException) { }
            x.Before = m.Sit; Rings(x, gw, net, loss, gwL, netL, never, Math.Max(20, Math.Min(120, 600 / Math.Max(1, m.NetSecNow))));
            Same(x, gwAll, gwSeq, netL, marks, whens, Math.Max(20, Math.Min(120, 600 / Math.Max(1, m.NetSecNow))), Math.Max(3, 3 * m.GwSecNow / Math.Max(1, m.NetSecNow)));
            x.NetLate = late.Count(v => v > 0); x.NetLateLately = late.Skip(Math.Max(0, late.Length - 10)).Count(v => v > 0);
            x.NetStale = Cfg.NetSec == 0 && net.Length == 0 || netAt != default(DateTime) && (Clock.Mono - netAt).TotalSeconds > 3 * Math.Max(Cfg.NetSec, 15) + 10;
            if ((Clock.Mono - otherAt).TotalSeconds < OtherKeepSec) { x.OtherOld = otherAt < okAt; x.OtherGone = otherUp.Length > 0 && double.IsNaN(otherUp[otherUp.Length - 1]);   /* 22 Dec (outside test): answers from before an outage vouched for the line for 3 minutes, and DNS got the blame */ x.OtherSent = other.Length; x.OtherLost = other.Count(double.IsNaN); x.OtherUp = otherUp.Length == other.Length ? otherUp.Count(v => !double.IsNaN(v)) : -1; x.OtherNoPing = x.OtherLost == x.OtherSent && x.OtherUp > 0; x.OtherMs = Middle(x.OtherNoPing ? otherUp : other, 5); }
            else if (!x.NetEver && never >= 6) { x.OtherSent = never / 2; x.OtherLost = never / 2; }   /* never an answer here: the check itself switches between two addresses */
            if (m.OutEnd != DateTime.MinValue && (Clock.Mono - m.OutEnd).TotalSeconds < LatelySec) { x.OutFrom = m.OutFrom; x.OutTo = m.OutTo; }
            x.NamesFailed = dnsFail; var n5 = names.Skip(Math.Max(0, names.Length - 5)).ToArray(); x.NamesMs = Monitor.DnsMedian(n5); x.NamesN = n5.Count(v => !double.IsNaN(v)); Lookups(x, names); x.NamesFirst = dnsFail && sentLate; x.NamesLately = !dnsFail && m.NamesBadAt != DateTime.MinValue && (Clock.Mono - m.NamesBadAt).TotalSeconds < LatelySec && (x.OutTo == default(DateTime) || m.NamesBadAt >= m.OutEnd || m.NamesBadAt < m.OutStart.AddSeconds(-60)); x.Page = m.PageAt != DateTime.MinValue && (Clock.Mono - m.PageAt).TotalSeconds < 2 * LatelySec ? m.PageState : 0; x.SignIn = m.SignInSeen; x.Unconfirmed = m.UnconfirmedNow;
            int nb; x.RouterAdds = Bloat.Extra(out nb); double up = m.Up.Avg(10); x.UpMbps = double.IsNaN(up) ? 0 : up;
            double dn = m.Down.Avg(10); x.DownMbps = double.IsNaN(dn) ? 0 : dn; if (x.DownMbps > 5) { x.QuietMs = PcRecord.QuietNet(m); var sp = SpeedTest.Last; if (sp != null && !double.IsNaN(sp.Down) && Clock.Age(sp.T).TotalDays < 7) x.LineMbps = sp.Down; }
            var rm = m.Room; if (rm != null) { x.WinDrive = rm.Win; x.WinFreeGb = rm.WinFree; x.WinSizeGb = rm.WinSize; x.OtherDrive = rm.Other; x.OtherFreeGb = rm.OtherFree; x.OtherSizeGb = rm.OtherSize; }
            double com = m.Commit.Avg(10); x.Cpu = m.Cpu.Avg(10); x.Mem = m.Mem.Avg(10); x.Disk = m.Disk.Avg(10); bool high = m.MemHigh; int lv = Monitor.MemLevel(x.Mem, com, x.Disk, ref high);
            x.MemLv = lv == 2 ? 2 : lv == 1 && high && !m.MemCalmed ? 1 : 0;   /* memory well used isn't short of it */
            var pts = PcRecord.Mine(m); if (pts.Count >= 3) PcRecord.Into(x, pts);
            else { var d = m.Disk.Values(20).Where(v => !double.IsNaN(v)).ToArray(); if (d.Length >= 10) x.DiskShare = (double)d.Count(v => v > 90) / d.Length; }
            return x;
        }
        // the counts the judge needs, from the kept answers (span: about ten minutes of internet checks)
        internal static void Rings(Situation.In x, double[] gw, double[] net, double[] loss, double[] gwL, double[] netL, int never, int span)
        {
            x.GwSent = gw.Length; x.GwMiss = Miss(gw); if (x.GwEver && x.GwMiss < Situation.DeadAfter) Situation.Count(gw, out x.GwLost, out x.GwSent); else x.GwLost = gw.Count(double.IsNaN); if (x.GwEver) Situation.Count(gwL, out x.GwLongLost, out x.GwLongSent); x.GwSwing = Situation.Swing(gw, out x.GwHigh); double nh; x.NetSwing = Situation.Swing(net, out nh); x.GwMs = Middle(gw, 15);   /* half a minute: a few seconds of Wi-Fi wobble is not a slow link */
            x.NetSent = net.Length; x.NetMiss = Miss(net); x.NetMs = Middle(net, 7); if (!x.NetEver) x.NetMiss = Math.Max(x.NetMiss, Math.Min(never, 30));
            if (loss.Length > 0) { x.NetSent = loss.Length; x.NetLost = loss.Count(v => v > 0); x.NetLostLately = loss.Skip(Math.Max(0, loss.Length - 10)).Count(v => v > 0); } else x.NetLost = net.Count(double.IsNaN); if (x.NetEver) Situation.Count(netL, out x.NetLongLost, out x.NetLongSent); if (x.NetEver && x.NetLongLost == 0) x.NetLost = Math.Min(x.NetLost, x.NetMiss);   /* only an outage that's over: nothing is being lost now */
            x.Few = net.Length > 0 && net.Length < 3;
            x.NetLostKeep = netL.Skip(Math.Max(0, netL.Length - 20)).Count(double.IsNaN); if (!x.NetEver) return;
            var t = netL.Skip(Math.Max(0, netL.Length - span)).ToArray(); x.NetSpan = t.Length; Situation.Spells(t, v => double.IsNaN(v) || Situation.NetSlow(x, v) == 2, out x.NetBad, out x.NetSpells, out x.NetCalm);
            if (x.GwEver && !x.SameSpan) { x.GwSpan = gwL.Length; Situation.Spells(gwL, double.IsNaN, out x.GwBad, out x.GwSpells, out x.GwCalm); }
        }
        // the lookups one by one (the median hides a server that answers every other time)
        internal static void Lookups(Situation.In x, double[] names)
        {
            double line = double.IsNaN(x.NetMs) ? x.UsualNet : x.NetMs; x.NamesOf = names.Length; x.NamesFails = names.Count(double.IsNaN); x.NamesFailRun = Miss(names); x.NamesBad = 0; x.NamesCalm = 0;
            foreach (var v in names) if (double.IsNaN(v) || Situation.NamesSlowAt(v, line)) { x.NamesBad++; x.NamesCalm = 0; } else x.NamesCalm++;
        }
        // the router beside the internet, over the same stretch. mark: how many router answers there were when each internet check came in, so the two
        // line up by order, not by guess; a check with none beside it is a gap (up to 'gap' of them are the router's slower pace)
        internal static void Same(Situation.In x, double[] gw, double gwSeq, double[] net, double[] mark, double[] when, int span, int gap)
        {
            int n = net.Length; if (n == 0 || mark.Length != n || !x.GwEver || !x.NetEver) return; x.SameSpan = true;
            bool flat = when.Length == n && when[n - 1] - when[0] < 5 && mark[0] == mark[n - 1];   /* all handed over at once: no order to line up by */
            double first = gwSeq - gw.Length; Func<int, double> from = i => flat ? first : i > 0 ? mark[i - 1] : Math.Max(0, mark[0] - 8);
            // the router's drop-outs: two and more unanswered in a row, by their place in its record
            var runs = new List<int[]>(); int a = -1; for (int i = 0; i <= gw.Length; i++) { bool miss = i < gw.Length && double.IsNaN(gw[i]); if (miss && a < 0) a = i; if (!miss && a >= 0) { if (i - a >= 2) runs.Add(new[] { a, i }); a = -1; } }
            Func<int, bool> covered = s =>
            {
                if (flat) return gw.Length > 0; if (from(s) < first - 0.5 || gwSeq - from(s) < 1 && when[n - 1] - when[s] > 20) return false; int none = 0;
                for (int i = Math.Max(1, s); i < n; i++) { none = mark[i] == mark[i - 1] ? none + 1 : 0; if (none > gap && when[i] - when[i - none] > 20) return false; } return true;
            };
            int far = 0, mid = Math.Max(0, n - span); x.GwCoverFar = covered(far); x.GwCover = covered(mid);
            Func<int, int> at = s => (int)Math.Max(0, Math.Min(gw.Length, from(s) - first)); int m0 = at(mid);
            x.GwSpellsFar = runs.Count(r => r[1] > at(far)); var part = gw.Skip(m0).ToArray(); x.GwSpan = part.Length; Situation.Spells(part, double.IsNaN, out x.GwBad, out x.GwSpells, out x.GwCalm);
            var win = net.Skip(mid).ToArray(); x.NetSpan = win.Length; /* the long middle is only asked for once the short one is over twice the usual */
            x.NetMsLong = win.Length >= 20 && !(x.NetMs <= x.UsualNet * 2) ? Ring.Middle(win) : double.NaN; x.GwMsLong = win.Length >= 20 && !(x.GwMs <= x.UsualGw * 2) ? Ring.Middle(part) : double.NaN;
            x.GwMsSame = flat ? double.NaN : Ring.Middle(gw.Skip(at(Math.Max(0, n - 7))).ToArray());
            x.GwTogether = 0; x.NetDrops = 0; int row = 0, lastOk = -1;
            for (int i = mid; i < n; i++)
            {
                bool no = double.IsNaN(net[i]); if (!no) lastOk = i; row = no ? row + 1 : 0; if (row == 3) x.NetDrops++; if (!no && Situation.NetSlow(x, net[i]) < 2) continue;
                double lo = from(i) - first - 2, hi = (flat ? gwSeq : mark[i]) - first + 2; if (runs.Any(r => r[1] > lo && r[0] < hi)) x.GwTogether++;
            }
            if (lastOk < n - 1) { int s = Math.Max(mid, lastOk); double lo = (flat || lastOk < 0 ? from(s) : mark[lastOk]) - first; x.GwDropNow = !covered(s) || runs.Any(r => r[1] - r[0] >= 3 && r[1] > lo); }
        }
        internal const int OtherKeepSec = 180, LatelySec = 300;
        static int Miss(double[] v) { int n = 0; for (int i = v.Length - 1; i >= 0 && double.IsNaN(v[i]); i--) n++; return n; }
        static double Middle(double[] v, int n) { return Ring.Middle(v.Skip(Math.Max(0, v.Length - n)).ToArray()); }
        // for a check someone started: a second look at another address first, when this one looks wrong and nobody asked it lately
        internal static Situation.Result Fresh(Monitor m) { m.LookAgain(); var x = Of(m); x.WinFreeGb = x.OtherFreeGb = double.NaN;   /* these checks read the drives themselves; a full drive is no reason the internet is slow */ return Situation.Judge(x); }

        // the short line about another fault (translated; the checks use the English)
        internal static string AlsoEn(Situation.Finding f)
        {
            if (f == null) return "";
            switch (f.K)
            {
                case Situation.Kind.Memory: return "This PC is also short of memory.";
                case Situation.Kind.Disk: return "This PC's disk also can't keep up.";
                case Situation.Kind.Driver: return "A driver is also keeping this PC's processor busy.";
                case Situation.Kind.Held: return "This PC's processor is also held back.";
                case Situation.Kind.Graphics: return "The graphics card's memory is also full.";
                case Situation.Kind.Cpu: case Situation.Kind.PcBusy: return "This PC is also very busy.";
                case Situation.Kind.WifiWeak: case Situation.Kind.WifiLow: return "The Wi-Fi signal is also weak.";
                case Situation.Kind.LinkSlow: return "Your router is also slow to answer.";
                case Situation.Kind.LinkLoss: return "Replies also go missing between this PC and your router.";
                case Situation.Kind.LinkSwing: return "Your router's answers also jump about.";
                case Situation.Kind.Flaky: return "The internet also comes and goes.";
                case Situation.Kind.Loss: return f.Late > 0 ? "Some internet checks also failed or took a second longer than usual." : "The internet is also losing replies.";
                case Situation.Kind.Slow: return "The internet is also slow to answer.";
                case Situation.Kind.Upload: return "This PC's own upload is also filling the line.";
                case Situation.Kind.Download: return "A download on this PC is also filling the line.";
                case Situation.Kind.Space: return "The Windows drive is also almost full.";
                case Situation.Kind.NamesDown: return "Website addresses also can't be found (DNS).";
                case Situation.Kind.NamesSlow: return f.Sent > 0 ? "Finding website addresses (DNS) also works on and off." : "Finding website addresses (DNS) is also slow.";
                case Situation.Kind.SignIn: return "This network also wants you to sign in first.";
                case Situation.Kind.Quiet: if (f.Or.Length > 0) return "Website addresses just stopped being found."; return "The internet also isn't answering.";
                default: return Situation.IsDead(f.K) ? "The internet also isn't answering." : "";
            }
        }
        // the same fault said on its own (translated): for a place whose first sentence isn't about it
        internal static string Plain(Situation.Finding f, bool wifi)
        {
            string ms = Draw.Fmt(f.Ms, "0", " ms"), link = wifi ? "Wi-Fi" : L.T("local network");
            switch (f.K)
            {
                case Situation.Kind.Loss: return f.Late > 0 ? LateSay(f) : L.F("The internet is losing replies: {0} of the last {1}.", f.Lost, f.Sent);
                case Situation.Kind.Flaky: return L.F("The internet comes and goes: {0} of the last {1} checks were slow or got no answer.", f.Lost, f.Sent);
                case Situation.Kind.Slow: return L.F("The internet is slow to answer ({0}).", ms);
                case Situation.Kind.LinkLoss: return LinkLost(f, wifi, link);
                case Situation.Kind.LinkSwing: return LinkJumps(wifi, link, ms);
                case Situation.Kind.LinkSlow: return L.F("Your router is slow to answer: {1} over the {0}. If it stays slow, restart the router.", link, ms);
                case Situation.Kind.WifiWeak: return string.Format(L.T("Wi-Fi signal is weak ({0}%). Move closer to the router or use a cable."), f.Pct.ToString("0", System.Globalization.CultureInfo.CurrentCulture));
                case Situation.Kind.Upload: return L.T("This PC's own upload is filling the line, so everything else waits. Pause it, or let it finish.");
                case Situation.Kind.Download: return Download(f);
                case Situation.Kind.NamesSlow: return Names(f);
                case Situation.Kind.NamesDown: return L.T("Websites may not open: the service that finds their addresses (DNS) isn't answering.");
                case Situation.Kind.SignIn: return L.T("This network wants you to sign in first. Open your browser and its sign-in page should appear.");
                default: return "";
            }
        }
        internal static string Download(Situation.Finding f) { return L.F("A download on this PC is filling the line: the internet takes {0} ms to answer, {1} ms when it's quiet. Calls and games feel that until it's done.", f.Ms.ToString("0", System.Globalization.CultureInfo.CurrentCulture), f.Pct.ToString("0", System.Globalization.CultureInfo.CurrentCulture)); }
        // two decimals under 1 GB: "0 GB free" says nothing
        internal static string Room(Situation.Finding f) { string gb = f.Ms.ToString(f.Ms < 1 ? "0.00" : "0.0", System.Globalization.CultureInfo.CurrentCulture); return f.Lv > 0 ? L.F("The Windows drive ({0}) has only {1} GB free. Programs may fail to save and updates can't install. Free some space.", f.Who, gb) : L.F("Nothing is wrong right now, but drive {0} has only {1} GB free, so saving there may fail.", f.Who, gb); }
        internal static string Thin(Situation.Finding f) { return L.F("{0} of the last {1} internet checks got no answer. That's too few to call it a fault, so it keeps watching.", f.Lost, f.Sent); }
        // "move closer" is Wi-Fi advice: on a cable it's the cable
        internal static string LinkLost(Situation.Finding f, bool wifi, string link) { return L.F(wifi ? "Replies go missing between this PC and your router ({0} of the last {1}), over the {2}. Move closer or check the cable." : "Replies go missing between this PC and your router ({0} of the last {1}), over the {2}. Check the cable, or try another port on the router.", f.Lost, f.Sent, link); }
        internal static string LinkJumps(bool wifi, string link, string ms) { return L.F(wifi ? "Your router's answers over the {0} jump about: some take {1}. Calls and games feel that first. Move closer or check the cable." : "Your router's answers over the {0} jump about: some take {1}. Calls and games feel that first. Check the cable, or try another port on the router.", link, ms); }
        // fine this second, with something just before that keeps it from plain green
        internal static string DoubtText(Situation.Result sit) { return sit.Page < 0 ? L.T("The connection answers, but a test web page didn't open a few minutes ago. Some websites may not open.") : sit.Out && !sit.NamesLately ? OutText(sit) : L.T("Finding website addresses (DNS) failed a few minutes ago. It works again now."); }
        static string OutText(Situation.Result sit)
        {
            string a = sit.OutFrom.ToString(Draw.Loc("HH:mm"), System.Globalization.CultureInfo.CurrentCulture), b = sit.OutTo.ToString(Draw.Loc("HH:mm"), System.Globalization.CultureInfo.CurrentCulture);
            return a == b ? L.F("The internet was out for a moment at {0}. It works again now.", b) : L.F("The internet was out from {0} to {1}. It works again now.", a, b);
        }
        // the same for the guided checks and Ask (their texts stay English); "" when a page test is all that's in doubt
        internal static string DoubtEn(Situation.Result sit)
        {
            if (sit.NamesLately) return "Website lookups (DNS) failed a few minutes ago. They work again now, but it can't tell yet whether that's over.";
            var thin = sit.Get(Situation.Kind.Thin); if (!sit.Out && thin != null) return Lost(thin) + " internet checks got no answer. That's too few to call it a fault, and too many to call it fine.";
            if (!sit.Out) return ""; string a = sit.OutFrom.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), b = sit.OutTo.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            return "The internet was out " + (a == b ? "for a moment at " + b : "from " + a + " to " + b) + ". It works again now, but it can't tell yet whether that's over.";
        }
        // nothing online works, for the checks (English, like every row)
        internal static string OutEn(Situation.Finding f)
        {
            switch (f.K)
            {
                case Situation.Kind.Offline: return "This PC isn't connected to any network.";
                case Situation.Kind.NoAddress: return "This PC is connected, but the router gave it no address.";
                case Situation.Kind.Near: return "Your router isn't answering, and neither is anything past it.";
                case Situation.Kind.Down: return "The internet isn't answering, but your router is. It's likely the modem, the line or your provider.";
                case Situation.Kind.DownVpn: return "Nothing past your router answers while the VPN is on. It could be the VPN, the line or your provider.";
                case Situation.Kind.Blocked: return "Your router answers, but nothing online connects. It could be a firewall or security program, the modem or your provider.";
                case Situation.Kind.SignIn: return "This network wants you to sign in first.";
                default: return "Nothing online answers. It could be the router, the modem or your provider - this PC can't tell which.";
            }
        }
        internal static string Names(Situation.Finding f) { return f.Sent > 0 ? L.F("Finding website addresses (DNS) works on and off: {0} of the last {1} lookups failed or were slow.", f.Lost, f.Sent) : L.F("Websites are slow to start: finding their addresses (DNS) takes {0} ms.", f.Ms.ToString("0", System.Globalization.CultureInfo.CurrentCulture)); }
        internal static string Also(Situation.Finding f) { string e = AlsoEn(f); return e == "" ? "" : " " + L.T(e); }
        // the finding a "is it my PC / is it the network" answer needs beside the first one
        internal static string LateSay(Situation.Finding f) { return L.F("{0} of the last {1} internet checks failed or took a second longer than usual. Packets may be getting lost.", f.Lost, f.Sent); }
        internal static string Lost(Situation.Finding f) { return f.Lost.ToString(System.Globalization.CultureInfo.CurrentCulture) + " of the last " + f.Sent.ToString(System.Globalization.CultureInfo.CurrentCulture); }
    }
}
