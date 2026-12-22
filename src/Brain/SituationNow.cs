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
            var x = new Situation.In(); var snap = m.Latest; double[] gw, net, names, loss, other, gwL, netL; string gwAddr; DateTime netAt, otherAt; bool icmpEver, dnsFail; int never;
            lock (m.L)
            {
                gwAddr = m.Gateway != "" ? m.Gateway : m.Gateway6; gw = m.GwPing.Values(30); net = m.NetPing.Values(30); names = m.Dns.Values(3); loss = m.Loss.Values(30); other = m.Other.Values(30); gwL = m.GwLong.Values(120); netL = m.NetLong.Values(120); otherAt = m.OtherAt; netAt = m.NetAt;
                x.Wifi = m.HasWifi || m.AdapterKind == "Wi-Fi"; x.Signal = Cfg.WifiSec == 0 ? -1 : m.WifiSignal; x.Vpn = m.VpnUp && m.VpnWay != 0;   /* a split VPN carries company traffic only: the internet isn't in it */ x.GwEver = m.GwEverReplied; x.NetEver = m.NetEverReplied || net.Any(v => !double.IsNaN(v));
                dnsFail = m.DnsFailedLast; icmpEver = m.NetIcmpEver; never = m.NetNeverN; x.NoAddress = m.Apipa != "";
            }
            x.GwEver |= gw.Any(v => !double.IsNaN(v)); x.HomeRouter = gwAddr == "" || Monitor.HomeRouter(gwAddr); x.Offline = m.OfflineNow || snap != null && snap.Offline; x.Proxied = m.NetProxied;
            try { Baseline.Usual(Brain.NetKey, out x.UsualGw, out x.UsualNet); } catch (System.IO.IOException) { }
            x.Before = m.Sit; Rings(x, gw, net, loss, gwL, netL, never, Math.Max(20, Math.Min(120, 600 / Math.Max(1, m.NetSecNow))));
            x.NetStale = Cfg.NetSec == 0 && net.Length == 0 || netAt != default(DateTime) && (Clock.Mono - netAt).TotalSeconds > 3 * Math.Max(Cfg.NetSec, 15) + 10;
            if ((Clock.Mono - otherAt).TotalSeconds < OtherKeepSec) { x.OtherSent = other.Length; x.OtherLost = other.Count(double.IsNaN); x.OtherMs = Middle(other, 5); }
            else if (!x.NetEver && never >= 6) { x.OtherSent = never / 2; x.OtherLost = never / 2; }   /* never an answer here: the check itself switches between two addresses */
            x.NamesFailed = dnsFail; x.NamesMs = Monitor.DnsMedian(names); x.NamesN = names.Count(v => !double.IsNaN(v)); x.SignIn = m.SignInSeen; x.Unconfirmed = m.UnconfirmedNow;
            int nb; x.RouterAdds = Bloat.Extra(out nb); double up = m.Up.Avg(10); x.UpMbps = double.IsNaN(up) ? 0 : up;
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
            if (x.GwEver) { x.GwSpan = gwL.Length; Situation.Spells(gwL, double.IsNaN, out x.GwBad, out x.GwSpells, out x.GwCalm); }
        }
        internal const int OtherKeepSec = 180;
        static int Miss(double[] v) { int n = 0; for (int i = v.Length - 1; i >= 0 && double.IsNaN(v[i]); i--) n++; return n; }
        static double Middle(double[] v, int n) { return Ring.Middle(v.Skip(Math.Max(0, v.Length - n)).ToArray()); }
        // for a check someone started: a second look at another address first, when this one looks wrong and nobody asked it lately
        internal static Situation.Result Fresh(Monitor m) { m.LookAgain(); return Situation.Judge(Of(m)); }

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
                case Situation.Kind.Loss: return "The internet is also losing replies.";
                case Situation.Kind.Slow: return "The internet is also slow to answer.";
                case Situation.Kind.Upload: return "This PC's own upload is also filling the line.";
                case Situation.Kind.NamesDown: return "Website addresses also can't be found (DNS).";
                case Situation.Kind.NamesSlow: return "Finding website addresses (DNS) is also slow.";
                case Situation.Kind.SignIn: return "This network also wants you to sign in first.";
                default: return Situation.IsDead(f.K) ? "The internet also isn't answering." : "";
            }
        }
        internal static string Also(Situation.Finding f) { string e = AlsoEn(f); return e == "" ? "" : " " + L.T(e); }
        // the finding a "is it my PC / is it the network" answer needs beside the first one
        internal static string Lost(Situation.Finding f) { return f.Lost.ToString(System.Globalization.CultureInfo.CurrentCulture) + " of the last " + f.Sent.ToString(System.Globalization.CultureInfo.CurrentCulture); }
    }
}
