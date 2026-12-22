// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;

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
            WifiWeak, WifiLow, LinkSlow, LinkLoss, RouterPing, Loss, Slow, Upload, OneAddress, Cpu, Memory, Disk, Driver, Held, Graphics, PcBusy
        }
        internal enum Sure { CantTell, Possible, Likely, Confirmed }
        internal sealed class Finding
        {
            public Kind K; public Part P; public int Lv; public Sure S; public double Ms = double.NaN, Pct = double.NaN; public int Lost, Sent;
            public Part[] Or = new Part[0]; public bool VpnToo;   /* Or: where else it could be; VpnToo: the VPN is one of the places */
        }
        internal sealed class Result
        {
            public readonly List<Finding> Found = new List<Finding>();   /* the one that explains the most first; level 0 = worth knowing, no fault */
            public bool NoPc, NoRouter, NoNet, NoNames;   /* not measured (off, not started, unreadable) */
            public bool RouterQuiet;                      /* the router never answers ping: not a fault, and not a measurement */
            public int Lv;                                /* 0 fine, 1 a look, 2 a problem, 3 can't tell */
            public Finding Top { get { return Found.Count > 0 && Found[0].Lv > 0 ? Found[0] : null; } }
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
            // names; SignIn: 0 not known, 1 a sign-in page answers, 2 the web test passes
            public bool NamesFailed; public double NamesMs = double.NaN; public int NamesN, SignIn; public bool Unconfirmed;
            // what this network is normally like, and what this PC sends
            public double UsualGw = double.NaN, UsualNet = double.NaN, UpMbps, RouterAdds = double.NaN;
            // this PC now, and the share of the last two minutes each part was in trouble (NaN = not read)
            public double Cpu = double.NaN, Mem = double.NaN, Disk = double.NaN; public int MemLv;
            public double DiskShare = double.NaN, DiskMs = double.NaN, DriverShare = double.NaN, Driver = double.NaN, HeldShare = double.NaN, Held = double.NaN, GraphicsShare = double.NaN, Graphics = double.NaN;
        }

        // how many misses it takes, and how many clean answers of the second address clear the line (a 5% chance of being luck)
        internal const int DeadAfter = 3, LossAfter = 3;
        internal static bool LossSeen(int lost, int sent) { return lost >= LossAfter && sent > 0 && (double)lost / sent >= 0.05; }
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
            var r = new Result();
            Pc(x, r);
            r.NoRouter = x.GwSent == 0; r.NoNet = x.NetStale || x.NetSent == 0; r.NoNames = !x.NamesFailed && double.IsNaN(x.NamesMs);
            r.RouterQuiet = !r.NoRouter && !x.GwEver && x.GwLost == x.GwSent;
            if (x.Offline) Add(r, x.NoAddress ? Kind.NoAddress : Kind.Offline, Part.Link, 2, Sure.Confirmed);
            else if (!x.Joining) Net(x, r);
            Weigh(r);
            if (r.Lv == 0 && (r.NoPc || r.NoNet || x.Joining || r.Has(Kind.Unconfirmed) || r.Has(Kind.Proxy) && r.NoNames)) r.Lv = 3;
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
            int w = IsDead(f.K) ? 90 : f.K == Kind.NamesDown ? 80 : f.P == Part.Pc ? 70 : f.P == Part.Link ? 60 : f.K == Kind.Loss ? 50 : f.K == Kind.Upload ? 49 : f.K == Kind.Slow ? 48 : 40;
            if (IsDead(f.K) && f.Lv > 0) return w + 200;   /* nothing online explains more than a busy PC, sure or not */
            return f.Lv == 2 ? w + 200 : f.Lv == 1 ? w + 100 : w;
        }
        static Finding Add(Result r, Kind k, Part p, int lv, Sure s) { var f = new Finding { K = k, P = p, Lv = lv, S = s }; r.Found.Add(f); return f; }

        static void Pc(In x, Result r)
        {
            r.NoPc = double.IsNaN(x.Cpu) || double.IsNaN(x.Mem) || double.IsNaN(x.Disk) && double.IsNaN(x.DiskShare);
            if (x.Cpu > 80) Add(r, Kind.Cpu, Part.Pc, x.Cpu > 88 ? 2 : 1, Sure.Confirmed).Pct = x.Cpu;
            if (x.MemLv > 0) Add(r, Kind.Memory, Part.Pc, x.MemLv, Sure.Confirmed).Pct = x.Mem;
            Shared(r, Kind.Disk, x.DiskShare, x.Disk, x.DiskMs); Shared(r, Kind.Driver, x.DriverShare, x.Driver, double.NaN);
            Shared(r, Kind.Held, x.HeldShare, x.Held, double.NaN); Shared(r, Kind.Graphics, x.GraphicsShare, x.Graphics, double.NaN);
        }
        // the line It felt slow draws: a quarter of the two minutes is worth a look, half of them is the problem
        static void Shared(Result r, Kind k, double share, double pct, double ms)
        {
            if (!(share >= 0.25)) return;
            var f = Add(r, k, Part.Pc, share >= 0.5 ? 2 : 1, Sure.Confirmed); f.Pct = pct; f.Ms = ms;
        }

        static void Net(In x, Result r)
        {
            bool gwDead = !r.NoRouter && !r.RouterQuiet && x.GwMiss >= DeadAfter, gwUp = !r.NoRouter && !r.RouterQuiet && !gwDead;
            bool netDead = !r.NoNet && x.NetMiss >= Math.Min(DeadAfter, x.NetSent), oneAddress = netDead && Cleared(1, 1, x.OtherLost, x.OtherSent);
            if (x.SignIn == 1) { Add(r, Kind.SignIn, Part.Web, 2, Sure.Confirmed); if (!gwDead) Link(x, r, gwUp, false); return; }
            if (netDead && !oneAddress && x.NetMiss < DeadAfter) { r.NoNet = true; netDead = false; }   /* one or two tries, all unanswered: not measured yet */
            if (oneAddress) { netDead = false; Say(Add(r, Kind.OneAddress, Part.Line, 0, Sure.Confirmed), x.NetMiss, x.NetSent, x.OtherMs); }
            if (netDead) { Dead(x, r, gwDead, gwUp); return; }
            if (x.Unconfirmed) { Add(r, Kind.Unconfirmed, Part.Web, 0, Sure.CantTell); }

            bool linkBad = Link(x, r, gwUp && !gwDead, !r.NoNet && !oneAddress);
            if (!r.NoNet && !oneAddress && !linkBad) Line(x, r);
            Names(x, r, !r.NoNet);
            // a weak signal beside another fault can be part of it; alone, with quick answers, it's only worth knowing
            if (x.Wifi && x.Signal >= 0 && x.Signal < 30 && !r.Has(Kind.WifiWeak)) Add(r, Kind.WifiLow, Part.Link, r.NetFault || r.NoRouter && r.NoNet ? 1 : 0, Sure.Possible).Pct = x.Signal;
        }
        static void Say(Finding f, int lost, int sent, double ms) { f.Lost = lost; f.Sent = sent; f.Ms = ms; }

        // nothing answers past this PC, or past the router: how far does it reach, and what can be ruled out?
        static void Dead(In x, Result r, bool gwDead, bool gwUp)
        {
            bool weak = x.Wifi && x.Signal >= 0 && x.Signal < 30; Finding f;
            bool backed = x.NamesFailed || x.OtherSent > 0;   /* a second thing failed too (the other address answering was handled before) */
            if (x.Proxied && !gwDead) { Add(r, Kind.Proxy, Part.Web, 0, Sure.Confirmed); r.NoNet = true; r.NoNames = true; if (gwUp) Link(x, r, true, false); return; }   /* the web goes through the proxy: a direct address can't answer, and neither can outside names */
            if (gwDead && x.HomeRouter) f = Add(r, Kind.Near, Part.Link, 2, Sure.Likely);
            else if (!gwUp) { f = Add(r, Kind.Cut, Part.Line, backed || gwDead ? 2 : 1, Sure.CantTell); f.Or = new[] { Part.Link, Part.Line }; }   /* a router that never answers, the provider's own box, or no router check: the place can't be told */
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
            bool weak = x.Wifi && x.Signal >= 0 && x.Signal < 40; int lv = SlowLv(x.GwMs, x.UsualGw, RouterAmber, RouterRed, RouterAmber);
            // the router's own reply comes last in its queue: when the internet through it is quicker, the link is fine
            if (lv > 0 && netKnown && x.NetMs < x.GwMs * 0.8) { Add(r, Kind.RouterPing, Part.Link, 0, Sure.Confirmed).Ms = x.GwMs; lv = 0; }
            else if (lv == 2 && !netKnown) lv = 1;   /* nothing to compare it with */
            bool loss = LossSeen(x.GwLost, x.GwSent) && (!netKnown || LossSeen(x.NetLost, x.NetSent));   /* lost at the router only: it answers its own pings when it has time */
            if (lv == 0 && !loss) return false;
            if (loss && lv < 2) lv = netKnown ? 2 : 1;
            var f = Add(r, weak ? Kind.WifiWeak : loss ? Kind.LinkLoss : Kind.LinkSlow, Part.Link, lv, netKnown ? Sure.Likely : Sure.Possible);
            Say(f, loss ? x.GwLost : 0, loss ? x.GwSent : 0, x.GwMs); if (weak) f.Pct = x.Signal;
            if (loss) return true;
            // a slow first hop explains the slowness behind it, as long as the rest of the way is quick
            return !(x.NetMs - x.GwMs > (x.Vpn ? NetRedVpn : NetRed)) && !LossSeen(x.NetLost, x.NetSent);
        }

        // past the router
        static void Line(In x, Result r)
        {
            bool tested = x.OtherSent > 0; double ms = x.NetMs;
            if (LossSeen(x.NetLost, x.NetSent) && x.NetLostLately > 0)
            {
                bool one = Cleared(x.NetLost, x.NetSent, x.OtherLost, x.OtherSent);
                bool both = x.OtherLost > 0;
                Say(Add(r, one ? Kind.OneAddress : Kind.Loss, Part.Line, one ? 0 : both && x.NetLost * 10 >= x.NetSent ? 2 : 1, one ? Sure.Confirmed : both ? Sure.Likely : Sure.Possible), x.NetLost, x.NetSent, one ? x.OtherMs : ms);
                r.Found[r.Found.Count - 1].VpnToo = x.Vpn;
            }
            int lv = x.Vpn ? SlowLv(ms, x.UsualNet, NetAmberVpn, NetRedVpn, NetAmberVpn) : SlowLv(ms, x.UsualNet, NetAmber, NetRed, NetAmber);
            if (lv > 0 && tested && x.OtherMs < Math.Min(ms / 2, x.Vpn ? NetAmberVpn : NetAmber)) { if (!r.Has(Kind.OneAddress)) Add(r, Kind.OneAddress, Part.Line, 0, Sure.Confirmed).Ms = x.OtherMs; return; }
            // this PC fills the line itself: it sends now, the router is known to queue then, and without that queue the line is quick
            if (x.UpMbps > 2 && x.RouterAdds > 80 && ms > 80 && ms - x.RouterAdds < NetAmber) { Add(r, Kind.Upload, Part.Line, 1, Sure.Likely).Ms = x.RouterAdds; return; }
            if (lv > 0) { var f = Add(r, Kind.Slow, Part.Line, lv, tested ? Sure.Likely : Sure.Possible); f.Ms = ms; f.VpnToo = x.Vpn; }
        }

        static void Names(In x, Result r, bool netKnown)
        {
            if (x.NamesFailed) { if (!x.Proxied || x.NetEver) Add(r, Kind.NamesDown, Part.Names, 2, netKnown ? Sure.Confirmed : Sure.Possible); return; }
            // the middle of several lookups: one slow answer says nothing. Slow names delay the start of a page, they don't stop it
            if (!double.IsNaN(x.NamesMs) && x.NamesN >= 2 && x.NamesMs > 300 && !(r.Has(Kind.Slow) && x.NamesMs < x.NetMs * 2)) Add(r, Kind.NamesSlow, Part.Names, 1, Sure.Confirmed).Ms = x.NamesMs;
        }
    }
}
