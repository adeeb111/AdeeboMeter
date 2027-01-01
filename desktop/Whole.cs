// One check of a destination, carried from the tools program to the window and kept for five minutes between two commands: everything "the whole journey"
// (src/Checks/PacketWalk.cs) is worked out from. One list of the parts, for writing and for reading. In both programs; and the words that only fit Windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 420: a volatile field by reference. Nobody else has the check in the hand here
#pragma warning disable 420
    sealed class Whole
    {
        readonly Dictionary<string, object> d; readonly bool put;
        Whole(Dictionary<string, object> d, bool put) { this.d = d; this.put = put; }
        object Get(string k) { object o; return d.TryGetValue(k, out o) ? o : null; }
        void S(string k, ref string v) { if (put) { if (!string.IsNullOrEmpty(v)) d[k] = v; } else v = Get(k) as string ?? ""; }
        void N(string k, ref double v) { if (put) { if (!double.IsNaN(v) && !double.IsInfinity(v)) d[k] = v; } else { object o = Get(k); v = o is double ? (double)o : double.NaN; } }
        void I(string k, ref int v) { if (put) d[k] = (double)v; else { object o = Get(k); if (o is double) v = (int)(double)o; } }
        void I(string k, ref long v) { if (put) d[k] = (double)v; else { object o = Get(k); if (o is double) v = (long)(double)o; } }
        void U(string k, ref uint v) { if (put) d[k] = (double)v; else { object o = Get(k); if (o is double) v = (uint)(double)o; } }
        void B(string k, ref bool v) { if (put) d[k] = v; else { object o = Get(k); v = o is bool && (bool)o; } }
        void T(string k, ref DateTime v) { if (put) d[k] = v.ToString("o", CultureInfo.InvariantCulture); else { DateTime t; if (DateTime.TryParse(Get(k) as string, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) v = t; } }
        void L(string k, ref string[] v) { if (put) { if (v != null) d[k] = v.Select(x => (object)(x ?? "")).ToList(); } else { var l = Get(k) as List<object>; if (l != null) v = l.Select(x => x as string ?? "").ToArray(); } }
        void M<X>(string k, ref List<X> v, Func<X> one, Action<Whole, X> each)
        {
            if (put) { if (v != null) d[k] = v.Select(x => { var q = new Dictionary<string, object>(); each(new Whole(q, true), x); return (object)q; }).ToList(); return; }
            var l = Get(k) as List<object>; if (l != null) v = l.OfType<Dictionary<string, object>>().Select(q => { var x = one(); each(new Whole(q, false), x); return x; }).ToList();
        }

        void All(DestResult r)
        {
            S("target", ref r.Target); S("verdict", ref r.Verdict); S("input", ref r.Input); T("at", ref r.At); L("val", ref r.Val); int lv = r.Level; I("level", ref lv); r.Level = lv;
            var n = r.Lv.Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray(); L("lv", ref n); int q; if (!put && n.Length == 8 && r.Val.Length == 8) r.Lv = n.Select(x => int.TryParse(x, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out q) ? q : -1).ToArray();
            N("dns_ms", ref r.DnsMs); N("tcp_ms", ref r.TcpMs); N("tls_ms", ref r.TlsMs); N("ttfb_ms", ref r.TtfbMs); S("ip", ref r.Ip); S("tls", ref r.TlsProto); S("issuer", ref r.TlsIssuer); S("inspected", ref r.Inspected); S("why", ref r.CertWhy); I("port", ref r.Port); B("no_reply", ref r.NoReply);
            S("addr", ref r.Addr); I("from_port", ref r.LocalPort); I("mss", ref r.Mss); I("window", ref r.Window); I("back_ttl", ref r.BackTtl); S("sni", ref r.Sni); string asked = Bare(r.Asked), head = Bare(r.Head); S("asked", ref asked); S("head", ref head); if (!put) { r.Asked = asked; r.Head = head; }
            M("certs", ref r.Certs, () => new CertView(), (w, c) => { w.S("name", ref c.Name); w.S("by", ref c.By); w.S("key", ref c.Key); w.S("sig", ref c.Sig); w.S("serial", ref c.Serial); w.S("print", ref c.Print); w.T("from", ref c.From); w.T("to", ref c.To); var l = c.Names.ToArray(); w.L("names", ref l); c.Names = l.ToList(); });
            M("placed", ref r.Placed, () => new WorldPath.H(), (w, h) => { w.I("n", ref h.N); w.S("ip", ref h.Ip); w.S("host", ref h.Host); w.S("asn", ref h.Asn); w.S("as", ref h.As); w.S("ix", ref h.Ix); w.S("city", ref h.City); w.S("cc", ref h.Cc); w.N("lat", ref h.Lat); w.N("lon", ref h.Lon); w.N("ms", ref h.Ms); });
            var suite = r.Suite == null ? null : r.Suite.Select(x => new List<string>(x)).ToList(); M("suite", ref suite, () => new List<string>(), (w, x) => { var a = x.ToArray(); w.L("x", ref a); x.Clear(); x.AddRange(a); }); if (!put && suite != null) r.Suite = suite.Select(x => x.ToArray()).ToArray();
            var hops = r.Hops == null ? null : r.Hops.Select(h => new Hop { Ip = h.Item1 ?? "", Ms = h.Item2, Lost = h.Item3 }).ToList(); M("hops", ref hops, () => new Hop(), (w, h) => { w.S("ip", ref h.Ip); w.N("ms", ref h.Ms); w.I("x", ref h.Lost); }); if (!put && hops != null) r.Hops = hops.Select(h => Tuple.Create(h.Ip == "" ? null : h.Ip, double.IsNaN(h.Ms) ? 0 : h.Ms, h.Lost)).ToList();
            var names = r.Names == null ? null : r.Names.Select(x => new Pair { K = x.Key, V = x.Value ?? "" }).ToList(); M("names", ref names, () => new Pair(), (w, p) => { w.S("k", ref p.K); w.S("v", ref p.V); }); if (!put && names != null) { var all = new Dictionary<string, string>(); foreach (var p in names) all[p.K] = p.V; r.Names = all; }
            if (put) { if (r.Net != null) { var f = new Dictionary<string, object>(); new Whole(f, true).Net(r.Net); d["net"] = f; } } else { var f = Get("net") as Dictionary<string, object>; if (f != null) { var x = new PacketWalk.Facts(); new Whole(f, false).Net(x); r.Net = x; } }
        }
        sealed class Hop { public string Ip = ""; public double Ms = double.NaN; public int Lost; } sealed class Pair { public string K = "", V = ""; }
        void Net(PacketWalk.Facts f)
        {
            S("adapter", ref f.Adapter); S("ip", ref f.Ip); S("mac", ref f.Mac); S("gw", ref f.Gw); S("gw_mac", ref f.GwMac); S("dhcp", ref f.Dhcp); S("dns", ref f.Dns); S("dns_mac", ref f.DnsMac); S("ssid", ref f.Ssid); S("bssid", ref f.Bssid); S("channel", ref f.Channel); S("sec", ref f.Sec); S("dst_mac", ref f.DstMac); S("screen", ref f.Screen); S("inner", ref f.Inner); S("isp", ref f.Isp);
            I("prefix", ref f.Prefix); I("signal", ref f.Signal); I("rate", ref f.Rate); I("mhz", ref f.Mhz); I("width", ref f.Width); I("rssi", ref f.Rssi); I("phy", ref f.Phy); I("tx", ref f.TxKbps); I("lease", ref f.Lease); I("wire", ref f.WireBps); B("wifi", ref f.Wifi); B("mobile", ref f.Mobile); B("vpn", ref f.Vpn); B("by_hand", ref f.ByHand);
            M("ways", ref f.Ways, () => new Routes.R(), Way); M("dns_ways", ref f.DnsWays, () => new Routes.R(), Way);
        }
        static void Way(Whole w, Routes.R r) { w.U("dest", ref r.Dest); w.U("mask", ref r.Mask); w.S("gateway", ref r.Gateway); w.S("iface", ref r.Iface); w.I("index", ref r.IfIndex); w.I("metric", ref r.Metric); w.I("prefix", ref r.Prefix); w.B("on_link", ref r.OnLink); w.B("vpn", ref r.Vpn); }
        // what signs someone in is never kept or handed on: only that it was there
        static string Bare(string head) { return Regex.Replace(head ?? "", @"(?im)^((?:set-)?cookie|(?:proxy-)?authorization)[ \t]*:.*$", "$1: (left out)"); }

        public static Dictionary<string, object> Put(DestResult r) { var d = new Dictionary<string, object>(); new Whole(d, true).All(r); return d; }
        public static DestResult Take(Dictionary<string, object> d) { if (d == null) return null; var r = new DestResult(); new Whole(d, false).All(r); r.Done = true; return r.Target == "" || r.Lv.Length != 8 || r.Val.Length != 8 ? null : r; }

        // ---------- the steps were written on Windows. What they say holds here too; only who does it has another name. The system's name is the same in
        // every language, so this also holds for a sentence that was translated
        static readonly string[][] says = { new[] { "Windows adds the other windows", "The desktop adds the other windows" }, new[] { "in Windows' own list", "in this system's own list" }, new[] { "the one Windows is set to", "the one this system is set to" }, new[] { "Windows says: ", "This system says: " }, new[] { "Windows doesn't say which one it is", "Linux doesn't say which one it is" }, new[] { "Windows'", "Linux's" }, new[] { "Windows", "Linux" } };
        public static string Words(string s) { if (s == null || s.IndexOf("Windows", StringComparison.Ordinal) < 0) return s ?? ""; foreach (var w in says) s = s.Replace(w[0], w[1]); return s; }
        static void Words(PacketWalk.Table t) { if (t == null) return; t.Name = Words(t.Name); foreach (var r in t.Rows) for (int i = 0; i < r.Length; i++) if (!Said(r)) r[i] = Words(r[i]); }
        static bool Said(string[] r) { return r.Length > 0 && (r[0] == "Got" || r[0] == "Sent"); }   /* what the other side wrote stays as it is */
        public static List<PacketWalk.Step> Words(List<PacketWalk.Step> l)
        {
            foreach (var s in l) { s.Title = Words(s.Title); s.Why = Words(s.Why); foreach (var q in new[] { s.Seen, s.Does, s.Calc }) for (int i = 0; i < q.Count; i++) q[i] = Words(q[i]); Words(s.T); } return l;
        }
    }
#pragma warning restore 420
}
