// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdeeboMeter
{
    // 1 Jan 2027 (Adeeb: "as a network engineer I will go till the bits and even the air modulation, frequency"): the journey's
    // lowest floor. Every header field with its bits, and how the link turns bits into radio or into volts. What Windows reads is
    // kept apart from what is worked out from it; a field only a capture could tell says so.
    // one certificate of the chain, in plain values: the certificate itself is let go right away
    sealed class CertView
    {
        public string Name = "", By = "", Key = "", Sig = "", Serial = "", Print = ""; public DateTime From, To; public List<string> Names = new List<string>();
        static CertView One(X509Certificate2 c)
        {
            var v = new CertView { Name = Cn(c, false), By = Cn(c, true), From = c.NotBefore, To = c.NotAfter, Sig = c.SignatureAlgorithm.FriendlyName ?? "" }; int bits = 0; string oid = c.PublicKey.Oid.Value, kind = oid == "1.2.840.10045.2.1" ? "ECC" : oid == "1.2.840.113549.1.1.1" ? "RSA" : c.PublicKey.Oid.FriendlyName;
            try { if (kind == "ECC") using (var k = c.GetECDsaPublicKey()) bits = k.KeySize; else if (kind == "RSA") using (var k = c.GetRSAPublicKey()) bits = k.KeySize; } catch (CryptographicException) { } catch (NotSupportedException) { }
            v.Key = kind + (bits > 0 ? " " + bits + " bits" : ""); v.Serial = Pairs(c.SerialNumber); using (var sha = SHA256.Create()) v.Print = Pairs(BitConverter.ToString(sha.ComputeHash(c.RawData)).Replace("-", ""));
            foreach (X509Extension e in c.Extensions) if (e.Oid.Value == "2.5.29.17") v.Names = Dns(e.RawData); return v;
        }
        static string Cn(X509Certificate2 c, bool by) { var n = c.GetNameInfo(X509NameType.SimpleName, by); return string.IsNullOrEmpty(n) ? (by ? c.Issuer : c.Subject) : n; }
        static string Pairs(string hex) { hex = (hex ?? "").ToLowerInvariant(); return string.Join(":", Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2))); }
        // the DNS names in a SubjectAltName, read from its bytes: Windows words the extension in its own language
        internal static List<string> Dns(byte[] b)
        {
            var l = new List<string>(); int p = 0; if (b == null || b.Length < 2 || b[p++] != 0x30) return l; if (Len(b, ref p) < 0) return l;
            while (p < b.Length) { int tag = b[p++], n = Len(b, ref p); if (n < 0 || p + n > b.Length) break; if (tag == 0x82) l.Add(Program.Plain(System.Text.Encoding.ASCII.GetString(b, p, n))); p += n; } return l;
        }
        static int Len(byte[] b, ref int p) { if (p >= b.Length) return -1; int n = b[p++]; if (n < 0x80) return n; int k = n & 0x7f; if (k == 0 || k > 3 || p + k > b.Length) return -1; n = 0; while (k-- > 0) n = n << 8 | b[p++]; return n; }
        public static List<CertView> Of(X509Certificate2 leaf, X509Chain chain)
        {
            var l = new List<CertView>();
            try { if (chain != null) foreach (X509ChainElement e in chain.ChainElements) { l.Add(One(e.Certificate)); if (l.Count >= 8) break; } if (l.Count == 0 && leaf != null) l.Add(One(leaf)); } catch (CryptographicException e) { Program.Log("journey certificate: " + e.Message); } return l;
        }
    }

    static class PacketBits
    {
        public const string NotRead = "needs a capture", Hidden = "can't be seen from here";
        static string[] F(string name, int bits, string val, string hex, string bin) { return new[] { name, bits.ToString(CultureInfo.InvariantCulture), val, hex, bin }; }
        static string[] Unknown(string name, int bits) { return F(name, bits, NotRead, "", ""); }
        static string[] Num(string name, int bits, long v, string say = null)
        {
            string b = Convert.ToString(v, 2).PadLeft(bits, '0'), h = bits % 8 == 0 ? Hex(v, bits / 8) : ""; return F(name, bits, say ?? v.ToString(CultureInfo.InvariantCulture), h, Groups(b));
        }
        static string Hex(long v, int bytes) { var s = new List<string>(); for (int i = bytes - 1; i >= 0; i--) s.Add(((v >> (8 * i)) & 0xff).ToString("x2", CultureInfo.InvariantCulture)); return string.Join(" ", s); }
        static string Groups(string b) { if (b.Length <= 4) return b; var s = new List<string>(); int first = b.Length % 8; if (first > 0) s.Add(b.Substring(0, first)); for (int i = first; i < b.Length; i += 8) s.Add(b.Substring(i, 8)); return string.Join(" ", s); }
        static string[] Bytes(string name, byte[] b, string val) { return F(name, b.Length * 8, val, string.Join(" ", b.Select(z => z.ToString("x2", CultureInfo.InvariantCulture))), string.Join(" ", b.Select(z => Convert.ToString(z, 2).PadLeft(8, '0')))); }
        static string[] Mac(string name, string mac)
        {
            var p = (mac ?? "").Split(':'); byte v; if (p.Length != 6 || !p.All(z => byte.TryParse(z, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))) return Unknown(name, 48);
            return Bytes(name, p.Select(z => byte.Parse(z, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray(), mac);
        }
        static string[] Addr(string name, string ip, int bits) { IPAddress a; return IPAddress.TryParse(ip, out a) && a.GetAddressBytes().Length * 8 == bits ? Bytes(name, a.GetAddressBytes(), ip) : Unknown(name, bits); }
        static string[] Port(string name, string p) { int v; return int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out v) && v > 0 && v < 65536 ? Num(name, 16, v) : Unknown(name, 16); }

        // one layer of the frame, field by field, in the order it is sent. null: a layer with no fixed header here
        public static PacketWalk.Table Of(PacketWalk.Layer l, PacketWalk.Facts f, bool here = true)   /* here: the frame leaves or reaches this PC; a later one no capture on it can show */
        {
            var t = new PacketWalk.Table { Head = new[] { "Field", "Bits", "Value", "Hex", "Binary" } }; var r = t.Rows; Func<string, string> c = n => { var z = l.Cells.FirstOrDefault(q => q.Name == n); return z == null ? "" : z.Val; }; int ttl;
            if (l.Name == "Ethernet")
            {
                string ty = c("Type"); r.Add(Mac("Destination MAC", c("To MAC"))); r.Add(Mac("Source MAC", c("From MAC"))); r.Add(Num("Type", 16, ty == "ARP" ? 0x0806 : ty == "IPv6" ? 0x86dd : 0x0800, ty)); r.Add(Unknown("FCS (CRC-32), after the data", 32));
            }
            else if (l.Name == "Wi-Fi")
            {
                bool open = f.Sec == "Open"; r.Add(Bytes("Frame control", new byte[] { 0x88, (byte)(open ? 0x01 : 0x41) }, "QoS data, to the access point" + (open ? "" : ", encrypted"))); r.Add(Unknown("Duration", 16)); r.Add(Mac("Receiver", c("Receiver"))); r.Add(Mac("Transmitter", c("Transmitter"))); r.Add(Mac("Destination", c("Destination")));
                r.Add(Unknown("Sequence control", 16)); r.Add(Unknown("QoS control", 16)); if (!open) r.Add(Unknown("Encryption header (packet number)", 64)); r.Add(Bytes("LLC and SNAP", new byte[] { 0xaa, 0xaa, 3, 0, 0, 0 }, "what follows is an EtherType")); r.Add(Unknown("FCS (CRC-32), after the data", 32));
            }
            else if (l.Name == "IP")
            {
                IPAddress a; string to = c("To"), from = c("From"); bool six = IPAddress.TryParse(to, out a) && a.GetAddressBytes().Length == 16 || IPAddress.TryParse(from, out a) && a.GetAddressBytes().Length == 16; string pr = c("Carries"); int proto = pr == "TCP" ? 6 : pr == "UDP" ? 17 : -1; bool hasTtl = int.TryParse(c("TTL"), NumberStyles.None, CultureInfo.InvariantCulture, out ttl);
                if (six)
                {
                    r.Add(Num("Version", 4, 6)); r.Add(Unknown("Traffic class", 8)); r.Add(Unknown("Flow label", 20)); r.Add(Unknown("Payload length", 16)); r.Add(proto < 0 ? Unknown("Next header", 8) : Num("Next header", 8, proto, proto + " (" + pr + ")")); r.Add(hasTtl ? Num("Hop limit", 8, ttl) : Unknown("Hop limit", 8)); r.Add(Addr("Source", from, 128)); r.Add(Addr("Destination", to, 128));
                }
                else
                {
                    r.Add(Num("Version", 4, 4)); r.Add(Num("Header length", 4, 5, "5 (x 4 = 20 bytes)")); r.Add(Unknown("DSCP and ECN", 8)); r.Add(Unknown("Total length", 16)); r.Add(Unknown("Identification", 16)); r.Add(Unknown("Flags", 3)); r.Add(Unknown("Fragment offset", 13));
                    r.Add(hasTtl ? Num("TTL", 8, ttl) : Unknown("TTL", 8)); r.Add(proto < 0 ? Unknown("Protocol", 8) : Num("Protocol", 8, proto, proto + " (" + pr + ")")); r.Add(Unknown("Header checksum", 16)); r.Add(Addr("Source", from, 32)); r.Add(Addr("Destination", to, 32));
                }
            }
            else if (l.Name == "TCP")
            {
                string say = c("Says"); int fl = say == "SYN" ? 0x02 : say == "SYN-ACK" ? 0x12 : say == "ACK" ? 0x10 : -1; r.Add(Port("Source port", c("From port"))); r.Add(Port("Destination port", c("To port"))); r.Add(Unknown("Sequence number", 32)); r.Add(say == "SYN" ? Num("Acknowledgment number", 32, 0) : Unknown("Acknowledgment number", 32));
                r.Add(Unknown("Data offset", 4)); r.Add(Num("Reserved", 4, 0)); r.Add(fl < 0 ? Unknown("Flags", 8) : Num("Flags", 8, fl, say)); r.Add(Unknown("Window", 16)); r.Add(Unknown("Checksum", 16)); r.Add(Num("Urgent pointer", 16, 0));
            }
            else if (l.Name == "UDP") { r.Add(Port("Source port", c("From port"))); r.Add(Port("Destination port", c("To port"))); r.Add(Unknown("Length", 16)); r.Add(Unknown("Checksum", 16)); }
            else if (l.Name == "ARP")
            {
                bool ask = c("Asks") != ""; string[] w = (ask ? c("Asks") : c("Says")).TrimEnd('?').Split(' '); r.Add(Num("Hardware type", 16, 1, "1 (Ethernet)")); r.Add(Num("Protocol type", 16, 0x0800, "IPv4")); r.Add(Num("MAC length", 8, 6)); r.Add(Num("IP length", 8, 4)); r.Add(Num("Operation", 16, ask ? 1 : 2, ask ? "1 (request)" : "2 (reply)"));
                if (ask) { r.Add(Mac("Sender MAC", f.Mac)); r.Add(Addr("Sender IP", c("Tell"), 32)); r.Add(Bytes("Target MAC", new byte[6], "empty: this is the question")); r.Add(Addr("Target IP", w[w.Length - 1], 32)); }
                else { r.Add(Mac("Sender MAC", w[w.Length - 1])); r.Add(Addr("Sender IP", w[0], 32)); r.Add(Mac("Target MAC", f.Mac)); r.Add(Addr("Target IP", f.Ip, 32)); }
            }
            else return null;
            if (!here) foreach (var z in r) if (z[2] == NotRead) z[2] = Hidden;
            t.Name = l.Name + ": " + r.Sum(z => int.Parse(z[1], CultureInfo.InvariantCulture)) + " bits"; return t;
        }

        // ---------- the radio
        public sealed class Mod { public int Gen, Width, Streams, Mcs, Qam, Num, Den, Sub; public double Gi, Symbol, Mbps, BitsPerSymbol; }   /* Qam: bits a point carries; Symbol and Gi in microseconds */
        static readonly int[][] Steps = { new[] { 1, 1, 2 }, new[] { 2, 1, 2 }, new[] { 2, 3, 4 }, new[] { 4, 1, 2 }, new[] { 4, 3, 4 }, new[] { 6, 2, 3 }, new[] { 6, 3, 4 }, new[] { 6, 5, 6 }, new[] { 8, 3, 4 }, new[] { 8, 5, 6 }, new[] { 10, 3, 4 }, new[] { 10, 5, 6 }, new[] { 12, 3, 4 }, new[] { 12, 5, 6 } };
        public static int GenOf(int phy) { return phy == 7 ? 4 : phy == 8 ? 5 : phy == 10 ? 6 : phy == 11 ? 7 : 0; }   /* DOT11_PHY_TYPE */
        // every setting that gives exactly this link speed: generation known, width at most the access point's. The widest first
        public static List<Mod> Match(int gen, int width, double mbps)
        {
            var res = new List<Mod>(); if (gen < 4 || mbps <= 0) return res; int top = gen == 4 ? 7 : gen == 5 ? 9 : gen == 6 ? 11 : 13;
            foreach (int w in new[] { 320, 160, 80, 40, 20 })
            {
                if (w > Math.Max(20, width) || w > (gen == 4 ? 40 : gen == 7 ? 320 : 160)) continue; int sc = gen >= 6 ? (w == 20 ? 234 : w == 40 ? 468 : w == 80 ? 980 : w == 160 ? 1960 : 3920) : w == 20 ? 52 : w == 40 ? 108 : w == 80 ? 234 : 468;
                foreach (double gi in gen >= 6 ? new[] { 0.8, 1.6, 3.2 } : new[] { 0.4, 0.8 }) for (int ss = 1; ss <= 4; ss++) for (int m = 0; m <= top; m++)
                {
                    if (gen == 5 && m == 9 && (w == 20 && ss != 3)) continue; var q = Steps[m]; double sym = (gen >= 6 ? 12.8 : 3.2) + gi, bits = Math.Floor((double)sc * q[0] * ss * q[1] / q[2] + 1e-9), r = bits / sym;
                    if (Math.Abs(r - mbps) < 0.6) res.Add(new Mod { Gen = gen, Width = w, Streams = ss, Mcs = m, Qam = q[0], Num = q[1], Den = q[2], Sub = sc, Gi = gi, Symbol = sym, Mbps = r, BitsPerSymbol = bits });
                }
            }
            return res;
        }
        public static string QamName(int bits) { return bits == 1 ? "BPSK" : bits == 2 ? "QPSK" : (1 << bits) + "-QAM"; }
        // the channel's two edges in MHz; false when the channel number doesn't settle it (40 MHz on 2.4 GHz, 320 MHz)
        public static bool Edges(int mhz, int width, out int lo, out int hi)
        {
            lo = mhz - 10; hi = mhz + 10; if (width <= 20) return true; if (width > 160) return false; int n = width / 20, first, last;
            if (mhz >= 5170 && mhz <= 5330) { first = 5180; last = 5320; } else if (mhz >= 5490 && mhz <= 5730) { first = 5500; last = 5720; } else if (mhz >= 5735 && mhz <= 5895) { first = 5745; last = 5885; } else if (mhz >= 5945 && mhz <= 7125) { first = 5955; last = 7115; } else return false;
            if ((mhz - first) % 20 != 0) return false; int a = first + (mhz - first) / 20 / n * n * 20, b = a + (n - 1) * 20; if (b > last) return false; lo = a - 10; hi = b + 10; return true;
        }

        // what the radio step shows: read from Windows first, then what follows from it
        public static void Air(PacketWalk.Facts f, PacketWalk.Step z)
        {
            var c = CultureInfo.CurrentCulture; int gen = GenOf(f.Phy);
            if (f.Mhz > 0)
            {
                int lo, hi; z.Seen.Add("Band: " + (f.Mhz < 2500 ? "2.4 GHz" : f.Mhz < 5925 ? "5 GHz" : "6 GHz")); z.Seen.Add("Main channel: " + (f.Channel != "" ? f.Channel + ", " : "") + "centred on " + f.Mhz.ToString("N0", c) + " MHz");
                z.Seen.Add("Channel width: " + f.Width + " MHz" + (Edges(f.Mhz, f.Width, out lo, out hi) ? ", " + lo.ToString("N0", c) + " to " + hi.ToString("N0", c) + " MHz" : ""));
                z.Calc.Add("Wavelength: " + (29979.2458 / f.Mhz).ToString("0.0", c) + " cm");
            }
            else if (f.Channel != "") z.Seen.Add("Channel: " + f.Channel);
            if (gen > 0) z.Seen.Add("Standard: " + (gen == 4 ? "802.11n (Wi-Fi 4)" : gen == 5 ? "802.11ac (Wi-Fi 5)" : gen == 6 ? "802.11ax (Wi-Fi 6)" : "802.11be (Wi-Fi 7)"));
            if (f.Rssi < 0) { z.Seen.Add("Signal from the access point: " + f.Rssi + " dBm"); double nw = Math.Pow(10, f.Rssi / 10.0) * 1e6; z.Calc.Add("That signal is: " + (nw >= 1 ? nw.ToString("0.#", c) + " nanowatts" : (nw * 1000).ToString("0.##", c) + " picowatts")); }
            double tx = f.TxKbps / 1000.0; if (tx > 0) z.Seen.Add("Sending speed: " + tx.ToString("0.#", c) + " Mbps");
            var all = Match(gen, f.Width, tx); if (all.Count == 0) { z.Does.Add("Each point of the modulation carries a few bits: 1 on a weak signal, 10 or 12 on a strong one"); return; }
            var m = all[0]; bool sure = all.All(q => q.Qam == m.Qam && q.Num == m.Num && q.Den == m.Den && q.Width == m.Width && q.Streams == m.Streams && q.Gi == m.Gi);
            if (!sure) { z.Calc.Add("Modulation: " + string.Join(" or ", all.Select(q => QamName(q.Qam) + " " + q.Num + "/" + q.Den + " at " + q.Width + " MHz with " + q.Streams + (q.Streams == 1 ? " stream" : " streams")).Distinct().Take(3))); z.Calc.Add("This speed fits each of these, and Windows doesn't say which one it is"); return; }
            z.Qam = m.Qam; z.Calc.Add("Modulation: " + QamName(m.Qam) + ", " + m.Qam + (m.Qam == 1 ? " bit" : " bits") + " a point"); z.Calc.Add("Error correction: " + m.Num + " of every " + m.Den + " bits are data (MCS " + (gen == 4 ? m.Mcs + 8 * (m.Streams - 1) : m.Mcs) + ")");
            z.Calc.Add("Streams: " + m.Streams + (m.Streams == 1 ? "" : " at once, from separate antennas")); z.Calc.Add("Carriers: " + m.Sub.ToString("N0", c) + " carry data, " + (gen >= 6 ? "78.125" : "312.5") + " kHz apart");
            z.Calc.Add("One symbol: " + m.Symbol.ToString("0.0", c) + " µs, of which " + m.Gi.ToString("0.0", c) + " µs is a guard against echoes"); z.Calc.Add("Bits in one symbol: " + m.BitsPerSymbol.ToString("N0", c) + " (" + m.Sub + " x " + m.Qam + " x " + m.Num + "/" + m.Den + " x " + m.Streams + ")");
        }
        // copper Ethernet, by speed: how the bits become volts
        public static void Wire(PacketWalk.Facts f, PacketWalk.Step z)
        {
            double mb = f.WireBps / 1e6; if (mb > 0) z.Seen.Add("Link speed: " + (mb >= 1000 ? (mb / 1000).ToString("0.#", CultureInfo.CurrentCulture) + " Gb/s" : mb.ToString("0", CultureInfo.CurrentCulture) + " Mb/s"));
            string how = mb == 100 ? "3 voltage levels (MLT-3), 125 million symbols a second on one pair" : mb == 1000 ? "5 voltage levels (PAM-5), 125 million symbols a second on all four pairs" : mb == 2500 ? "16 voltage levels (PAM-16), 200 million symbols a second on all four pairs" : mb == 5000 ? "16 voltage levels (PAM-16), 400 million symbols a second on all four pairs" : mb == 10000 ? "16 voltage levels (PAM-16), 800 million symbols a second on all four pairs" : "";
            if (how != "") z.Calc.Add("On copper: " + how); z.Calc.Add("One bit lasts: " + (mb > 0 ? (1000 / mb).ToString("0.##", CultureInfo.CurrentCulture) + " ns" : "?"));
        }
    }
}
