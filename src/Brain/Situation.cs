// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    // 22 Dec (the true-cause round): one judgement for every place that gives a verdict. Home, the phone, Ask, What's wrong?, The internet
    // is slow, It felt slow, Find out why and the provider's report read the same findings from here and only word them.
    // A pure function: numbers in, findings out. No text, no files, nothing sent, nothing measured. The rules it keeps:
    //   - lost replies need a count that can carry the claim: three misses, never one
    //   - one address going quiet or slow isn't the internet: a second address, DNS or the router has to fail as well before red
    //   - a router that passes traffic faster than it answers its own ping isn't slow
    //   - what wasn't measured is never cleared: it's in Missing, and it keeps the answer from being "fine"
    static class Situation
    {
        internal enum Part { Pc, Link, Line, Names, Web }
        internal enum Kind
        {
            None, Offline, NoAddress, Near, Cut, Down, DownVpn, Blocked, Quiet, SignIn, Unconfirmed, Proxy, NamesDown, NamesSlow,
            WifiWeak, WifiLow, LinkSlow, LinkLoss, LinkSwing, Flaky, RouterPing, Loss, Slow, Upload, OneAddress, Cpu, Memory, Disk, Driver, Held, Graphics, PcBusy,
            Thin, Download, Space   /* 22 Dec (truth test): a few unanswered checks, too few for a verdict; this PC's download fills the line; a drive with almost no room */
        }
        internal enum Sure { CantTell, Possible, Likely, Confirmed }
        internal sealed class Finding
        {
            public Kind K; public Part P; public int Lv; public Sure S; public double Ms = double.NaN, Pct = double.NaN; public int Lost, Sent, Late;   /* Late: of Lost, the ones that got through a second late - likely, not measured */
            public Part[] Or = new Part[0]; public string Who = ""; public bool VpnToo;   /* Or: where else it could be; VpnToo: the VPN is one of the places */
        }
        internal sealed class Result
        {
            public readonly List<Finding> Found = new List<Finding>();   /* the one that explains the most first; level 0 = worth knowing, no fault */
            public bool NoPc, NoDisk, NoRouter, NoNet, NoNames;   /* not measured (off, not started, unreadable) */
            public bool RouterQuiet;                      /* the router never answers ping: not a fault, and not a measurement */
            public bool Few;                              /* just joined: too few answers to say anything yet */
            public bool Vpn; public double UsualGw = double.NaN, UsualNet = double.NaN;   /* what it was judged against */
            public bool LinkClean;                        /* the hop to the router was measured, and nothing about it is doubtful: only then "your router answers normally" */
            public bool Wifi, NamesLately; public int Page;   /* already known, never asked for: a lookup failed in the last minutes; a test web page opened (1), didn't (-1) or wasn't tried lately (0) */
            public DateTime OutFrom, OutTo; public bool Out { get { return OutTo != default(DateTime); } }   /* the whole line was out in the last minutes, lookups and all: an outage, never a name server that comes and goes */
            public bool Doubt { get { return NamesLately || Out || Page < 0; } }   /* nothing is wrong this second, but it isn't plain fine either */
            public int Lv;                                /* 0 fine, 1 a look, 2 a problem, 3 can't tell */
            public Finding Top { get { return Found.Count > 0 && Found[0].Lv > 0 ? Found[0] : null; } }
            // the hop to the router as one colour: slow, losing replies, jumping, or slow over a weak signal
            public int Hop { get { int lv = 0; foreach (var f in Found) if (f.K == Kind.LinkSlow || f.K == Kind.LinkLoss || f.K == Kind.LinkSwing || f.K == Kind.WifiWeak) lv = Math.Max(lv, f.Lv); return lv; } }
            public Finding Get(Kind k) { foreach (var f in Found) if (f.K == k) return f; return null; }
            public bool Has(Kind k) { return Get(k) != null; }
            // the worst level of a part: 0 fine, 3 not measured
            public int Of(Part p)
            {
                int lv = 0; foreach (var f in Found) if (f.P == p && f.Lv > lv) lv = f.Lv; if (lv > 0) return lv;
                if (NoWayOut && p != Part.Pc && p != Part.Link) return 3;
                if (p == Part.Pc) return NoPc ? 3 : 0;
                if (p == Part.Link) return NoRouter && NoNet ? 3 : 0;
                if (p == Part.Names) return NoNames ? 3 : 0;
                return NoNet ? 3 : 0;
            }
            // nothing past this PC gets through: everything further out is unknown, and DNS failing is a result of it
            public bool NoWayOut { get { foreach (var f in Found) if (f.Lv > 0 && IsDead(f.K)) return true; return false; } }
            // the worst other fault, in another part than the first one (null: only one)
            public Finding Second { get { var t = Top; if (t != null) foreach (var f in Found) if (f != t && f.Lv > 0 && f.P != t.P) return f; return null; } }
            public Finding Worst(Part p) { foreach (var f in Found) if (f.P == p && f.Lv > 0) return f; return null; }
            public bool NetFault { get { foreach (var f in Found) if (f.Lv > 0 && f.P != Part.Pc) return true; return false; } }
        }
        internal static bool IsDead(Kind k) { return k == Kind.Offline || k == Kind.NoAddress || k == Kind.Near || k == Kind.Cut || k == Kind.Down || k == Kind.DownVpn || k == Kind.Blocked || k == Kind.Quiet || k == Kind.SignIn; }

        internal sealed class In
        {
            // this PC's own link
            public bool Offline, NoAddress, Joining, Wifi, Vpn, Proxied, HomeRouter = true; public int Signal = -1;
            // the router and the internet, as the background checks see them; Miss: the misses in a row up to now
            public int GwSent, GwLost, GwMiss, NetSent, NetLost, NetMiss, NetLostLately; public double GwMs = double.NaN, NetMs = double.NaN;
            public bool GwEver, NetEver, NetStale;
            // a second, independent address, asked only when the first one looks wrong
            public int OtherSent, OtherLost; public double OtherMs = double.NaN;
            // the same two hops over their last 120 answers, for loss too thin for a short count; Swing: the share of answers far over the hop's own quick ones
            public int GwLongLost, GwLongSent, NetLongLost, NetLongSent; public double GwSwing, NetSwing, GwHigh = double.NaN; public bool Few;
            // coming and going: over about the last ten minutes, how many checks were slow or unanswered, in how many spells of two or more, and
            // how many good ones came after the last. Before: what was said a moment ago - a finding clears at a lower line than it is raised at,
            // so one good or bad sample can't switch the headline (Judge stays pure: both come in from outside)
            public int NetBad, NetSpells, NetSpan, NetCalm, NetLate, NetLateLately, GwBad, GwSpells, GwSpan, GwCalm, NetLostKeep; public Result Before;
            // the router over the same stretch as the internet's window (SameSpan: these were filled). GwCover: it was asked all through it; GwSpells above
            // are its own there. Together: the bad internet checks that fell on one; DropNow: it dropped out, or wasn't asked, since the internet last answered
            public bool SameSpan, GwCover = true, GwDropNow, GwCoverFar = true; public int GwSpellsFar, GwTogether, NetDrops; public double GwMsSame = double.NaN, GwMsLong = double.NaN, NetMsLong = double.NaN;
            // the second address: Lost counts its pings; Up: how often it was reached at all (a connection resends what is lost by itself, so it
            // proves the address is there, never that nothing is lost); NoPing: it never answered a ping, so it says nothing about loss
            public int OtherUp = -1; public bool OtherNoPing;
            // Old: asked before the internet's own last answer, so it says nothing about the silence since; Gone: its newest try failed too
            public bool OtherOld, OtherGone;
            // the last lookups: failed, failed or slow, good ones since the last bad one, failures in a row; NamesFirst: they failed after the internet's last answer
            public int NamesOf, NamesFails, NamesBad, NamesCalm, NamesFailRun, Page; public bool NamesFirst, NamesLately; public DateTime OutFrom, OutTo;
            // names; SignIn: 0 not known, 1 a sign-in page answers, 2 the web test passes
            public bool NamesFailed; public double NamesMs = double.NaN; public int NamesN, SignIn; public bool Unconfirmed;
            // what this network is normally like, and what this PC sends
            public double UsualGw = double.NaN, UsualNet = double.NaN, UpMbps, RouterAdds = double.NaN;
            // what it takes in now, the internet's delay here while little was moving (the last 15 minutes), and the last speed test's download
            public double DownMbps, QuietMs = double.NaN, LineMbps = double.NaN;
            // room left: the Windows drive, and the fullest other one
            public double WinFreeGb = double.NaN, WinSizeGb = double.NaN, OtherFreeGb = double.NaN, OtherSizeGb = double.NaN; public string WinDrive = "", OtherDrive = "";
            // this PC now, and the share of the last two minutes each part was in trouble (NaN = not read)
            public double Cpu = double.NaN, Mem = double.NaN, Disk = double.NaN; public int MemLv;
            public double DiskShare = double.NaN, DiskMs = double.NaN, DriverShare = double.NaN, Driver = double.NaN, HeldShare = double.NaN, Held = double.NaN, GraphicsShare = double.NaN, Graphics = double.NaN;
            // 30 Dec (complaints: "Problem" over nothing): the share of the last two minutes the processor was flat out (over 88%) and busy (over 80%); on the battery it is meant to run slower
            public double CpuHot = double.NaN, CpuBusy = double.NaN; public bool OnBattery;
        }

        // how many misses it takes, and how many clean answers of the second address clear the line (a 5% chance of being luck)
        internal const int DeadAfter = 3, LossAfter = 3;
        // a good line loses about one reply in a hundred. The chance that it loses this many of this many is what a claim has to beat:
        // the internet is asked every few seconds to a minute, the router every two seconds, so the router's count has to be surer
        internal const double Stray = 0.01, LuckNet = 3e-4, LuckLink = 1e-5;
        internal static double Luck(int lost, int sent)
        {
            if (lost <= 0) return 1; if (sent <= 0 || lost > sent) return 0; double p = Math.Pow(1 - Stray, sent), below = 0;
            for (int i = 0; i < lost; i++) { below += p; p *= (double)(sent - i) / (i + 1) * Stray / (1 - Stray); }
            return Math.Max(0, 1 - below);
        }
        internal static bool LossSeen(int lost, int sent, double luck = LuckNet) { return lost >= LossAfter && sent > 0 && (double)lost / sent >= 0.05 && Luck(lost, sent) <= luck; }
        // the loss a page may show, in %: one lost reply is luck (it was 5% of the last 20 - "too much lost", "calls will break up" under
        // "Your internet is working well", 26 Dec), a few that could still be luck are "a little", and only a count that carries the claim is itself
        internal static double LossShown(double[] v)
        {
            int sent = v.Count(z => !double.IsNaN(z)), lost = v.Count(z => z > 0); if (sent == 0) return double.NaN; double pc = 100.0 * lost / sent;
            return lost <= 1 && sent >= 3 ? 0 : sent < 3 || LossSeen(lost, sent) || lost * 2 >= sent ? pc : Math.Min(pc, 2);
        }
        // the short count when it carries the claim, else the long one (still going on: something was lost lately too)
        static bool Pick(int l1, int s1, int l2, int s2, bool lately, double luck, out int lost, out int sent)
        {
            lost = l1; sent = s1; if (LossSeen(l1, s1, luck)) return true;
            if (!lately || !LossSeen(l2, s2, luck)) return false; lost = l2; sent = s2; return true;
        }
        // lost of sent in these answers. Four and more in a row that ended are an outage that's over (the log has it), not a line that loses replies
        internal static void Count(double[] v, out int lost, out int sent)
        {
            lost = 0; sent = 0; int run = 0;
            for (int i = 0; i <= v.Length; i++)
            {
                if (i < v.Length && double.IsNaN(v[i])) { run++; continue; }
                if (run > 0 && (run < 4 || i == v.Length)) { lost += run; sent += run; } run = 0; if (i < v.Length) sent++;
            }
        }
        internal static void Spells(double[] v, Func<double, bool> bad, out int n, out int spells, out int calm)
        {
            n = 0; spells = 0; calm = 0; int run = 0; foreach (var d in v) { if (bad(d)) { n++; run++; if (run == 2) spells++; if (run >= 2) calm = 0; } else { run = 0; calm++; } }
        }
        // raised after the second spell, while it's fresh; told until half the span (about five minutes) has passed without one
        static bool ComesAndGoes(int bad, int spells, int span, int calm, bool held) { return span >= 20 && (held ? spells >= 1 && bad >= 3 && calm <= span / 2 : spells >= 2 && bad >= 5 && calm <= span / 4); }
        static Finding Was(In x, Kind k) { var f = x.Before == null ? null : x.Before.Get(k); return f != null && f.Lv > 0 ? f : null; }
        // a level already said stays until the number is a fifth better than what raised it
        static int Hold(Finding was, int lv, Func<double, int> at, double ms) { return was == null || lv >= was.Lv ? lv : Math.Max(lv, Math.Min(was.Lv, at(ms * 1.25))); }
        // how much the answers jump: the share that took over 40 ms longer than the quickest quarter does, and what those took
        internal static double Swing(double[] v, out double high)
        {
            var x = new List<double>(); foreach (var d in v) if (!double.IsNaN(d)) x.Add(d); high = double.NaN; if (x.Count < 15) return 0;
            x.Sort(); double calm = x[x.Count / 4]; int n = 0; foreach (var d in x) if (d > calm + 40) n++;
            if (n > 0) high = x[x.Count - 1 - n / 2]; return (double)n / x.Count;
        }
        // a lookup is a few trips over the line: slow only when it takes much longer than the line itself does
        internal static bool NamesSlowAt(double ms, double line) { return ms > Math.Max(300, double.IsNaN(line) ? 0 : line * 2.5 + 100); }
        internal static bool Cleared(int lost, int sent, int otherLost, int otherSent)
        {
            if (sent <= 0 || otherSent <= 0) return false; double p = (double)lost / sent;
            if ((double)otherLost / otherSent > p / 3) return false;
            return p >= 1 ? otherLost < otherSent : Math.Pow(1 - p, otherSent) < 0.05;
        }
        // slow against a fixed line, and against what this network is normally like (a satellite's 600 ms is no fault there)
        internal static int SlowLv(double ms, double usual, double amber, double red, double atLeast)
        {
            if (double.IsNaN(ms)) return 0;
            if (!double.IsNaN(usual)) return ms > Math.Max(red, usual * 2.5) ? 2 : ms > Math.Max(atLeast, usual * 2) && ms > usual + atLeast / 2 ? 1 : 0;
            return ms > red ? 2 : ms > amber ? 1 : 0;
        }
        internal const double RouterAmber = 25, RouterRed = 50, NetAmber = 100, NetRed = 150, NetAmberVpn = 150, NetRedVpn = 250;

        internal static Result Judge(In x)
        {
            var r = new Result { Wifi = x.Wifi, Page = x.Page, NamesLately = x.NamesLately && !x.NamesFailed, OutFrom = x.OutFrom, OutTo = x.OutTo, Vpn = x.Vpn, UsualGw = x.UsualGw, UsualNet = x.UsualNet };
            Pc(x, r);
            r.NoRouter = x.GwSent == 0; r.Few = x.Few && x.NetMiss < DeadAfter && x.SignIn != 1; r.NoNet = x.NetStale || x.NetSent == 0 || r.Few; r.NoNames = !x.NamesFailed && double.IsNaN(x.NamesMs);
            r.RouterQuiet = !r.NoRouter && !x.GwEver && x.GwLost == x.GwSent;
            if (x.Offline) Add(r, x.NoAddress ? Kind.NoAddress : Kind.Offline, Part.Link, 2, Sure.Confirmed);
            else if (!x.Joining) Net(x, r);
            r.LinkClean = !r.NoRouter && !r.RouterQuiet && r.Of(Part.Link) == 0 && x.GwLost < 2 && Luck(x.GwLongLost, x.GwLongSent) > 0.01 && !(x.Wifi && x.Signal >= 0 && x.Signal < 40);
            /* a claim about the router reaches no further back than its own record: asked all through the same stretch, and no drop-out in it */
            if (x.SameSpan) { var far = r.Get(Kind.Loss); bool wide = far != null && far.Sent > x.NetSpan; if (!x.GwCover || x.GwSpells > 0 || wide && (!x.GwCoverFar || x.GwSpellsFar > 0)) r.LinkClean = false; }
            Weigh(r);
            if (r.Lv == 0 && (r.Doubt || r.NoPc || r.NoNet || x.Joining || r.Has(Kind.Unconfirmed) || r.Has(Kind.Proxy) && r.NoNames)) r.Lv = 3;
            return r;
        }
        // the order findings are said in, and the overall level; also after a caller added one of its own
        internal static void Weigh(Result r)
        {
            r.Found.Sort((a, b) => { int c = Weight(b).CompareTo(Weight(a)); return c != 0 ? c : ((int)a.K).CompareTo((int)b.K); });
            int lv = 0; foreach (var f in r.Found) lv = Math.Max(lv, f.Lv); r.Lv = lv;
        }
        static int Weight(Finding f)
        {
            int w = f.K == Kind.Space ? 30 : f.K == Kind.Thin ? 45 : IsDead(f.K) ? 90 : f.K == Kind.NamesDown ? 80 : f.P == Part.Pc ? 70 : f.P == Part.Link ? 60 : f.K == Kind.Loss || f.K == Kind.Flaky ? 50 : f.K == Kind.Upload || f.K == Kind.Download ? 49 : f.K == Kind.Slow ? 48 : 40;
            if (IsDead(f.K) && f.Lv > 0) return w + 200;   /* nothing online explains more than a busy PC, sure or not */
            return f.Lv == 2 ? w + 200 : f.Lv == 1 ? w + 100 : w;
        }
        static Finding Add(Result r, Kind k, Part p, int lv, Sure s) { var f = new Finding { K = k, P = p, Lv = lv, S = s }; r.Found.Add(f); return f; }

        static void Pc(In x, Result r)
        {
            r.NoPc = double.IsNaN(x.Cpu) || double.IsNaN(x.Mem); r.NoDisk = double.IsNaN(x.Disk) && double.IsNaN(x.DiskShare);   /* 30 Dec (Adeeb, his work PC): the disk alone unread is said, but the processor and the memory are still judged - it held the whole verdict at "Checking" for good */
            int cpu = CpuLv(x); if (cpu > 0) Add(r, Kind.Cpu, Part.Pc, cpu, Sure.Confirmed).Pct = x.Cpu;
            if (x.MemLv > 0) Add(r, Kind.Memory, Part.Pc, x.MemLv, Sure.Confirmed).Pct = x.Mem;
            Room(x, r); Shared(r, Kind.Disk, x.DiskShare, x.Disk, x.DiskMs); Shared(r, Kind.Driver, x.DriverShare, x.Driver, double.NaN);
            Shared(r, Kind.Held, x.HeldShare, x.Held, double.NaN, HeldMost(x)); Shared(r, Kind.Graphics, x.GraphicsShare, x.Graphics, double.NaN, 1);   /* full graphics memory may stutter: worth a look, never the problem by itself */
        }
        // the same line as every other part: a quarter of two minutes is worth a look, half of them the problem - and it still goes on now. Opening a big
        // program keeps a processor flat out for ten seconds, and that was red. Without the two minutes (a single picture of a moment): the number alone
        internal static int CpuLv(In x)
        {
            if (double.IsNaN(x.CpuHot)) return x.Cpu > 88 ? 2 : x.Cpu > 80 ? 1 : 0; if (!(x.Cpu > (Was(x, Kind.Cpu) != null ? 70 : 80))) return 0; return x.CpuHot >= 0.5 ? 2 : x.CpuBusy >= 0.25 ? 1 : 0;
        }
        // a few percent under full speed is felt by nobody, and on the battery a slower processor is how it's meant
        static int HeldMost(In x) { return double.IsNaN(x.Held) ? 2 : x.Held < 60 ? x.OnBattery ? 1 : 2 : x.Held < 80 && !x.OnBattery ? 1 : 0; }
        // almost no room: under 1 GB on the Windows drive programs can't save and the page file can't grow; under 2 GB it's close. A share alone
        // (17% free) is no fault. Another drive only stops what is saved there, so it's said and never raises the level
        internal static int RoomLv(double freeGb, double sizeGb) { return double.IsNaN(freeGb) ? 0 : freeGb < 1 ? 2 : freeGb < 2 || freeGb < 5 && freeGb < sizeGb * 0.03 ? 1 : 0; }
        internal static bool RoomGone(double freeGb, double sizeGb) { return freeGb < 1 && sizeGb >= 2 && freeGb < sizeGb * 0.05; }
        static void Room(In x, Result r)
        {
            int lv = RoomLv(x.WinFreeGb, x.WinSizeGb); if (lv > 0) { var f = Add(r, Kind.Space, Part.Pc, lv, Sure.Confirmed); f.Ms = x.WinFreeGb; f.Who = x.WinDrive; }
            else if (RoomGone(x.OtherFreeGb, x.OtherSizeGb)) { var f = Add(r, Kind.Space, Part.Pc, 0, Sure.Confirmed); f.Ms = x.OtherFreeGb; f.Who = x.OtherDrive; }
        }
        // the line It felt slow draws: a quarter of the two minutes is worth a look, half of them is the problem
        static void Shared(Result r, Kind k, double share, double pct, double ms, int most = 2)
        {
            if (!(share >= 0.25) || most == 0) return;
            var f = Add(r, k, Part.Pc, Math.Min(most, share >= 0.5 ? 2 : 1), Sure.Confirmed); f.Pct = pct; f.Ms = ms;
        }

        static void Net(In x, Result r)
        {
            bool gwDead = !r.NoRouter && !r.RouterQuiet && x.GwMiss >= DeadAfter, gwUp = !r.NoRouter && !r.RouterQuiet && !gwDead;
            // names failing and the internet's newest check unanswered are two witnesses of the same thing: the line, not DNS
            bool wasDns = Was(x, Kind.NamesDown) != null, twice = x.NamesFailed && !r.NoNet && !x.Proxied && x.NetEver;
            bool netDead = !r.NoNet && x.NetMiss >= Math.Min(twice ? 2 : DeadAfter, x.NetSent), oneAddress = netDead && !x.OtherOld && !x.OtherGone && Cleared(1, 1, x.OtherSent - Up(x), x.OtherSent);
            if (x.SignIn == 1) { Add(r, Kind.SignIn, Part.Web, 2, Sure.Confirmed); if (!gwDead) Link(x, r, gwUp, false); return; }
            if (netDead && !oneAddress && x.NetMiss < DeadAfter && !twice) { r.NoNet = true; netDead = false; }   /* one or two tries, all unanswered: not measured yet */
            if (oneAddress) { netDead = false; Say(Add(r, Kind.OneAddress, Part.Line, 0, Sure.Confirmed), x.NetMiss, x.NetSent, x.OtherMs); }
            if (netDead) { Dead(x, r, gwDead, gwUp); return; }
            // the first half minute: names fail and the internet hasn't answered since. An older answer doesn't vouch for now, so DNS isn't blamed yet
            if (twice && !oneAddress && !wasDns && (x.NetMiss > 0 || x.NamesFirst)) { var q = Add(r, Kind.Quiet, Part.Line, 1, Sure.CantTell); q.Or = new[] { Part.Line, Part.Names }; r.NoNames = true; if (gwUp) Link(x, r, true, false); return; }
            if (x.Unconfirmed) { Add(r, Kind.Unconfirmed, Part.Web, 0, Sure.CantTell); }

            bool linkBad = Link(x, r, gwUp && !gwDead, !r.NoNet && !oneAddress);
            if (!r.NoNet && !oneAddress && !linkBad) Line(x, r);
            Names(x, r, !r.NoNet);
            /* two and more of the last ten unanswered can still be luck, so no fault - but it isn't "all quiet" either */
            if (!r.NoNet && x.NetEver && x.NetLost >= 2 && x.NetLostLately >= 2 && x.NetSent <= 60 && !r.Has(Kind.Loss) && !r.Has(Kind.LinkLoss) && !r.Has(Kind.Flaky) && !r.Has(Kind.OneAddress)) Say(Add(r, Kind.Thin, Part.Line, 0, Sure.CantTell), Math.Min(10, x.NetLostLately), Math.Min(10, x.NetSent), x.NetMs);
            // a weak signal beside another fault can be part of it; alone, with quick answers, it's only worth knowing
            if (x.Wifi && x.Signal >= 0 && x.Signal < 30 && !r.Has(Kind.WifiWeak)) Add(r, Kind.WifiLow, Part.Link, r.NetFault || r.NoRouter && r.NoNet ? 1 : 0, Sure.Possible).Pct = x.Signal;
        }
        static void Say(Finding f, int lost, int sent, double ms) { f.Lost = lost; f.Sent = sent; f.Ms = ms; }

        static int Up(In x) { return x.OtherUp >= 0 ? x.OtherUp : x.OtherSent - x.OtherLost; }
        // nothing answers past this PC, or past the router: how far does it reach, and what can be ruled out?
        static void Dead(In x, Result r, bool gwDead, bool gwUp)
        {
            bool weak = x.Wifi && x.Signal >= 0 && x.Signal < 30; Finding f;
            bool backed = x.NamesFailed || x.OtherSent > 0 && !x.OtherOld;   /* a second thing failed too (the other address answering was handled before) */
            if (x.Proxied && !gwDead) { Add(r, Kind.Proxy, Part.Web, 0, Sure.Confirmed); r.NoNet = true; r.NoNames = true; if (gwUp) Link(x, r, true, false); return; }   /* the web goes through the proxy: a direct address can't answer, and neither can outside names */
            if (gwDead && x.HomeRouter) f = Add(r, Kind.Near, Part.Link, 2, Sure.Likely);
            else if (!gwUp || x.SameSpan && x.GwDropNow) { f = Add(r, Kind.Cut, Part.Line, backed || gwDead ? 2 : 1, Sure.CantTell); f.Or = new[] { Part.Link, Part.Line }; }   /* a router that never answers, the provider's own box, or no router check: the place can't be told */
            else if (!x.NetEver && x.Vpn && !x.NamesFailed && x.OtherSent == 0) { f = Add(r, Kind.Unconfirmed, Part.Web, 0, Sure.CantTell); r.NoNet = true; }   /* a tunnel that only blocks ping and 443 */
            else if (!backed) f = Add(r, Kind.Quiet, Part.Line, 1, Sure.Possible);
            else if (x.Vpn) { f = Add(r, Kind.DownVpn, Part.Line, 2, Sure.CantTell); }
            else if (!x.NamesFailed && !double.IsNaN(x.NamesMs)) f = Add(r, Kind.Blocked, Part.Line, 2, Sure.CantTell);
            else f = Add(r, Kind.Down, Part.Line, 2, Sure.Likely);
            Say(f, x.NetMiss, x.NetSent, double.NaN); f.VpnToo = x.Vpn;
            if (gwUp) Link(x, r, true, false);
            if (weak && !r.Has(Kind.WifiWeak)) Add(r, Kind.WifiLow, Part.Link, 1, Sure.Possible).Pct = x.Signal;
        }

        // the hop between this PC and the router; true when it explains what's slow or lost further out
        static bool Link(In x, Result r, bool gwUp, bool netKnown)
        {
            if (!gwUp) return false;
            bool weak = x.Wifi && x.Signal >= 0 && x.Signal < 40; Func<double, int> slowAt = v => SlowLv(v, x.UsualGw, RouterAmber, RouterRed, RouterAmber); int lv = Hold(Was(x, Kind.LinkSlow) ?? Was(x, Kind.WifiWeak), slowAt(x.GwMs), slowAt, x.GwMs);
            // replies lost on this hop, by its own count; or a few at both hops, when neither count is enough alone
            int gl, gs, nl = x.NetLost, ns = x.NetSent; if (x.NetLongSent > ns) { nl = x.NetLongLost; ns = x.NetLongSent; }
            bool loss = Pick(x.GwLost, x.GwSent, x.GwLongLost, x.GwLongSent, x.GwLost > 0, LuckLink, out gl, out gs);
            if (!loss && netKnown && x.GwLost + x.NetLost > 0)
            {
                int l2 = Math.Max(x.GwLost, x.GwLongLost), s2 = Math.Max(x.GwSent, x.GwLongSent);
                if (l2 >= 2 && nl >= 2 && (double)l2 / s2 >= 0.03 && (double)nl / ns <= 3.0 * l2 / s2 && LossSeen(l2 + nl, s2 + ns, LuckLink)) { loss = true; gl = l2; gs = s2; }
            }
            var wasL = Was(x, Kind.LinkLoss) ?? Was(x, Kind.WifiWeak); if (wasL != null && wasL.Sent == 0) wasL = null;
            if (!loss && wasL != null && x.GwLost > 0) { if (x.GwLongSent > x.GwSent) { gl = x.GwLongLost; gs = x.GwLongSent; } loss = gs > 0 && (double)gl / gs >= 0.03; }
            if (!loss && ComesAndGoes(x.GwBad, x.GwSpells, x.GwSpan, x.GwCalm, wasL != null) && (!netKnown || (x.SameSpan ? x.GwTogether > 0 : x.NetSpells > 0 || nl > 0))) { loss = true; gl = x.GwBad; gs = x.GwSpan; }
            bool ownPings = loss && netKnown && Cleared(gl, gs, nl, ns) && x.GwTogether == 0 && (x.NetSpan == 0 || Cleared(gl, gs, x.NetBad, x.NetSpan));   /* the internet through it comes back complete: the router only answers its own pings when it has time */
            if (ownPings) { loss = false; Say(Add(r, Kind.RouterPing, Part.Link, 0, Sure.Confirmed), gl, gs, x.GwMs); }
            // answers that jump: the average hides them, a call or a game doesn't - seen on the way through too, or it's the router's own habit
            bool wasS = Was(x, Kind.LinkSwing) != null, swing = x.GwSwing >= (wasS ? 0.15 : 0.25) && (!netKnown || x.NetSwing >= (wasS ? 0.1 : 0.2));
            // the router's own reply comes last in its queue: when the internet through it is quicker, the link is fine
            // both over the same stretch: a router that gets slower by the minute is ahead of the internet's middle, not slow to its own ping only
            if (lv == 0 && Crept(x.GwMs, x.GwMsLong, x.UsualGw, 15, Was(x, Kind.LinkSlow) != null)) lv = 1;
            double gwThen = double.IsNaN(x.GwMsSame) ? x.GwMs : x.GwMsSame;
            bool burst = slowAt(gwThen) == 0 && Was(x, Kind.LinkSlow) == null && Was(x, Kind.WifiWeak) == null;   /* only the last few answers: not a router getting slower yet */
            if (lv > 0 && netKnown && (x.NetMs < gwThen * 0.8 || burst && x.NetMs < x.GwMs * 0.8)) { if (!ownPings) Add(r, Kind.RouterPing, Part.Link, 0, Sure.Confirmed).Ms = x.GwMs; lv = 0; }
            else if (lv == 2 && !netKnown) lv = 1;   /* nothing to compare it with */
            if (lv == 0 && !loss && !swing) return false;
            if (loss) lv = Math.Max(lv, netKnown && (nl > 0 || x.GwTogether > 0) && ((double)gl / gs >= (wasL != null && wasL.Lv == 2 ? 0.07 : 0.1) || LossSeen(nl, ns)) ? 2 : 1); else if (lv == 0) lv = x.GwSwing >= 0.4 && netKnown && !(x.Wifi && x.DownMbps + x.UpMbps < 0.3) ? 2 : 1;   /* Wi-Fi with nothing to do naps between answers to save power: its answers jump, and nobody feels it */
            var f = Add(r, weak ? Kind.WifiWeak : loss ? Kind.LinkLoss : swing ? Kind.LinkSwing : Kind.LinkSlow, Part.Link, lv, netKnown ? Sure.Likely : Sure.Possible);
            Say(f, loss ? gl : 0, loss ? gs : 0, f.K == Kind.LinkSwing ? x.GwHigh : x.GwMs); if (weak) f.Pct = x.Signal;
            // what this hop loses or adds is there further out too; more than that starts past it
            bool moreLost = LossSeen(nl, ns) && (!loss || (double)nl / ns > 3.0 * gl / gs);
            if (x.SameSpan && x.NetBad - x.GwTogether >= 5) return false;   /* it also stopped while the router was there */
            return !moreLost && !(x.NetMs - x.GwMs > (x.Vpn ? NetRedVpn : NetRed));
        }

        // past the router
        internal static int NetSlow(In x, double ms) { return x.Vpn ? SlowLv(ms, x.UsualNet, NetAmberVpn, NetRedVpn, NetAmberVpn) : SlowLv(ms, x.UsualNet, NetAmber, NetRed, NetAmber); }
        static Part[] Elsewhere(In x) { return x.SameSpan && (!x.GwCover || x.GwSpells > 0) ? new[] { Part.Link, Part.Line } : new Part[0]; }
        // far over what is usual here for the whole stretch, though under the fixed line: 20 ms that became 75. Told until it's back near the usual
        static bool Crept(double ms, double lasting, double usual, double atLeast, bool held)
        {
            if (double.IsNaN(usual) || double.IsNaN(ms)) return false;
            return held ? ms > Math.Max(usual * 2, usual + atLeast * 0.6) && lasting > usual * 2 : lasting > Math.Max(usual * 3, usual + atLeast) && ms > Math.Max(usual * 2.5, usual + atLeast * 0.8);
        }
        static bool PickNet(In x, out int nl, out int ns)
        {
            nl = x.NetLost; ns = x.NetSent; if (x.NetLostLately > 0 && LossSeen(nl, ns)) return true;
            if (x.NetLostLately > 0 && LossSeen(x.NetLongLost, x.NetLongSent, LuckLink)) { nl = x.NetLongLost; ns = x.NetLongSent; return true; }   /* the long count is looked at far more often than it's new: it has to be surer */
            if (Was(x, Kind.Loss) == null || x.NetLostKeep == 0) return false; if (x.NetLongSent > ns) { nl = x.NetLongLost; ns = x.NetLongSent; } return ns > 0 && (double)nl / ns >= 0.03;
        }
        // this PC takes in a lot now, and the internet takes far longer to answer than it did a few minutes ago with little moving. Both have to be
        // measured: a big download that leaves the delay alone is no finding, and one far under the line's own speed doesn't fill it
        internal static bool Filled(In x)
        {
            double quiet = double.IsNaN(x.QuietMs) ? x.UsualNet : x.QuietMs; if (double.IsNaN(quiet) || double.IsNaN(x.NetMs) || !(x.DownMbps > 5)) return false;
            return x.NetMs > quiet + 40 && x.NetMs > quiet * 2.5 && !(x.LineMbps > 0 && x.DownMbps < x.LineMbps * 0.5);
        }
        // this PC's own upload fills the line: it sends, the router is known to queue then, and the delay is up now - not just always that high here
        internal static bool Queues(In x)
        {
            double quiet = double.IsNaN(x.QuietMs) ? x.UsualNet : x.QuietMs;
            return x.UpMbps > 2 && x.RouterAdds > 80 && x.NetMs > 80 && !(x.NetMs <= quiet + 40);
        }
        static void Line(In x, Result r)
        {
            bool tested = x.OtherSent > 0; double ms = x.NetMs; int ol = x.OtherNoPing ? 0 : x.OtherLost, os = x.OtherNoPing ? 0 : x.OtherSent;
            bool full = Filled(x);
            if (!(full && x.NetLostLately < 2)   /* slow while its own download runs isn't a line that comes and goes */ && ComesAndGoes(x.NetBad, x.NetSpells, x.NetSpan, x.NetCalm, Was(x, Kind.Flaky) != null) && !(x.OtherSent >= 9 && Cleared(x.NetBad, x.NetSpan, x.OtherSent - Up(x), x.OtherSent) && x.OtherMs < (x.Vpn ? NetAmberVpn : NetAmber)))
            { var c = Add(r, Kind.Flaky, Part.Line, x.NetBad * 3 >= x.NetSpan ? 2 : 1, Sure.Likely); Say(c, x.NetBad, x.NetSpan, ms); c.VpnToo = x.Vpn; c.Or = Elsewhere(x); return; }
            int nl, ns; bool both = ol > 0, seen = PickNet(x, out nl, out ns);
            if (seen && os >= 9 && !Cleared(nl, ns, ol, os) && !LossSeen(nl + ol, ns + os)) seen = false;   /* with the second address's answers added it could be luck again */
            if (!seen && both && x.NetLost >= 2 && x.NetLostLately > 0 && LossSeen(x.NetLost + ol, x.NetSent + os)) { seen = true; nl = x.NetLost; ns = x.NetSent; }   /* a few at each address: together they carry it */
            if (seen)
            {
                bool one = Cleared(nl, ns, ol, os);
                Say(Add(r, one ? Kind.OneAddress : Kind.Loss, Part.Line, one ? 0 : both && nl * 10 >= ns && LossSeen(nl + ol, ns + os, LuckLink) ? 2 : 1, one ? Sure.Confirmed : both ? Sure.Likely : Sure.Possible), nl, ns, one ? x.OtherMs : ms);
                r.Found[r.Found.Count - 1].VpnToo = x.Vpn;
            }
            else if (x.NetLate > 0 && x.NetLostLately + x.NetLateLately > 0)   /* 22 Dec: checks that got through a second late: loss is likely there, never confirmed */
            {
                int l = x.NetLost + x.NetLate; bool was = Was(x, Kind.Loss) != null && l >= 2 && (double)l / Math.Max(1, x.NetSent) >= 0.03;
                if ((LossSeen(l, x.NetSent) || was) && !(os >= 9 && Cleared(l, x.NetSent, ol, os))) { var c = Add(r, Kind.Loss, Part.Line, 1, Sure.Possible); Say(c, l, x.NetSent, ms); c.Late = x.NetLate; c.VpnToo = x.Vpn; }
            }
            Func<double, int> slowAt = v => NetSlow(x, v); int lv = Hold(Was(x, Kind.Slow), slowAt(ms), slowAt, ms); if (lv == 0 && Crept(ms, x.NetMsLong, x.UsualNet, 40, Was(x, Kind.Slow) != null)) lv = 1;
            if (lv > 0 && tested && x.OtherMs < Math.Min(ms / 2, x.Vpn ? NetAmberVpn : NetAmber)) { if (!r.Has(Kind.OneAddress)) Add(r, Kind.OneAddress, Part.Line, 0, Sure.Confirmed).Ms = x.OtherMs; return; }
            // this PC fills the line itself: it sends now, the router is known to queue then, and without that queue the line is quick
            if (Queues(x) && ms - x.RouterAdds < NetAmber) { Add(r, Kind.Upload, Part.Line, 1, Sure.Likely).Ms = x.RouterAdds; return; }
            if (full) { var d = Add(r, Kind.Download, Part.Line, 1, Sure.Likely); d.Ms = ms; d.Pct = double.IsNaN(x.QuietMs) ? x.UsualNet : x.QuietMs; return; }   /* Pct: the delay while it's quiet */
            if (lv > 0) { var f = Add(r, Kind.Slow, Part.Line, lv, tested ? Sure.Likely : Sure.Possible); f.Ms = ms; f.VpnToo = x.Vpn; }
        }

        static void Names(In x, Result r, bool netKnown)
        {
            // on and off: failures count once the internet itself didn't stop in that stretch; slow ones need more, as every server has a slow moment.
            // Told until five good lookups in a row
            var was = Was(x, Kind.NamesSlow); int fails = x.NetDrops > 0 ? 0 : x.NamesFails; bool unsteady = fails >= 2 && x.NamesCalm <= 3 || x.NamesBad - x.NamesFails + fails >= 5 && x.NamesCalm <= 2 || was != null && x.NamesCalm < 5 && x.NamesBad - x.NamesFails + fails >= 2;
            if (x.NamesFailed && !(unsteady && x.NamesFailRun < 2)) { if (!x.Proxied || x.NetEver) Add(r, Kind.NamesDown, Part.Names, 2, netKnown ? Sure.Confirmed : Sure.Possible); return; }
            // the middle of several lookups: one slow answer says nothing. Slow names delay the start of a page, they don't stop it
            bool slow = !double.IsNaN(x.NamesMs) && x.NamesN >= 2 && NamesSlowAt(was != null ? x.NamesMs * 1.25 : x.NamesMs, double.IsNaN(x.NetMs) ? x.UsualNet : x.NetMs);
            if (!slow && !unsteady) return;
            var f = Add(r, Kind.NamesSlow, Part.Names, 1, Sure.Confirmed); f.Ms = x.NamesMs; if (!slow) { f.Lost = x.NamesBad; f.Sent = x.NamesOf; }
        }
    }
}
