// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdeeboMeter
{
    // What is wrong with this certificate, or with this handshake: one reader, one set of words, for every tool that meets TLS.
    // Do is what helps - never "trust the root" and never "turn a check off".
    static class TlsWhy
    {
        internal sealed class Found
        {
            public string Kind = "", Say = "", Do = "", Ver = "";   /* Kind "" = nothing wrong found */
            public bool Bad { get { return Kind != ""; } }
        }
        static Found F(string kind, string say, string fix) { return new Found { Kind = kind, Say = say, Do = fix }; }
        static string Day(DateTime t) { return t.ToString(Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture); }
        static string Cn(X509Certificate2 c) { return Draw.Trunc(c.GetNameInfo(X509NameType.SimpleName, false), 40); }

        // others: the certificates the server sent besides its own; null = not known (only Windows' stores are looked at)
        internal static Found Read(X509Certificate2 leaf, List<X509Certificate2> others, SslPolicyErrors errs, string host)
        {
            if (leaf == null) return new Found();
            var now = DateTime.Now;
            if (now > leaf.NotAfter) return F("expired", "the certificate expired on " + Day(leaf.NotAfter), "The server's owner has to renew it. If every site says this, this PC's date is wrong.");
            if (now < leaf.NotBefore) return F("notyet", "the certificate isn't valid before " + Day(leaf.NotBefore), "Check this PC's date first. If that's right, the server's owner put the certificate in too early.");
            if ((errs & SslPolicyErrors.RemoteCertificateNameMismatch) != 0) return F("name", "the certificate is for " + Names(leaf) + ", not for " + host, "The wrong name was typed, the name points at another server, or the server has the wrong certificate.");
            if (errs == SslPolicyErrors.None) return new Found();
            bool missing, trusted; string missingName; var chain = CertChain.Walk(leaf, others ?? new List<X509Certificate2>(), out missing, out trusted, out missingName);
            return Chain(chain, missing, trusted, missingName, others != null);
        }

        // straight from a handshake's own check: the certificates the server sent are in the chain's extra store
        internal static Found Of(X509Certificate c, X509Chain ch, SslPolicyErrors e, string host)
        {
            if (e == SslPolicyErrors.None || c == null) return new Found();
            using (var x = new X509Certificate2(c)) { var f = Read(x, ch == null ? null : ch.ChainPolicy.ExtraStore.Cast<X509Certificate2>().ToList(), e, host); return f.Bad ? f : F("other", "Windows doesn't trust the certificate (" + e + ")", "HTTPS check shows which part fails."); }
        }

        // the walked chain: the first link that breaks, by the reason an app gives up on it
        internal static Found Chain(List<CertChain.Link> chain, bool missing, bool trusted, string missingName, bool known)
        {
            var leaf = chain[0]; Func<CertChain.Link, string, string> has = (l, p) => l.Bad.FirstOrDefault(b => b.StartsWith(p, StringComparison.Ordinal));
            if (has(leaf, "expired") != null) return F("expired", "the certificate " + has(leaf, "expired"), "It has to be renewed.");
            if (has(leaf, "not valid until") != null) return F("notyet", "the certificate isn't valid before " + Day(leaf.Cert.NotBefore), "Check this PC's date first.");
            if (NotServer(leaf.Cert)) return F("notserver", "the certificate wasn't made for a server", "Its 'used for' list has no server authentication. The server needs a certificate made for servers.");
            var weak = chain.Select(l => has(l, "weak")).FirstOrDefault(x => x != null); if (weak != null) return F("weak", weak, "Apps refuse it. The server needs a new certificate.");
            var forged = chain.FirstOrDefault(l => has(l, "the signature") != null || has(l, "its own signature") != null || has(l, "it isn't allowed") != null);
            if (forged != null) return F("other", "one certificate in the chain wasn't properly signed by the one above it", "A wrong file on the server, or a changed one.");
            var old = chain.Skip(1).FirstOrDefault(l => has(l, "expired") != null); if (old != null) return F("above", "the certificate is in date, but the one above it (" + Cn(old.Cert) + ") " + has(old, "expired"), "The server's owner has to put in the issuer's current file.");
            if (missing)
            {
                string who = Draw.Trunc(CertChain.Cn(missingName), 50);
                if (chain[chain.Count - 1].Cert != null && LikelyMiddle(chain[chain.Count - 1].Cert, missingName))
                    return F("middle", known ? "the server didn't send the certificate that signed it (" + who + "), and this PC doesn't have it" : "the certificate that signed it (" + who + ") isn't on this PC", "The server's owner has to add the issuer's chain file.");
                return F("privateroot", "it's signed by " + who + ", which this PC doesn't know", Private);
            }
            if (!trusted)
            {
                var top = chain[chain.Count - 1].Cert;
                if (chain.Count == 1 && CertChain.SelfSigned(top)) return F("self", "the certificate is self-signed - the server vouches for itself", "Normal for a router, a printer or a test server you own. On a public site, don't go on.");
                return F("privateroot", "it's signed by " + Cn(top) + ", which this PC doesn't know", Private);
            }
            return new Found();
        }
        const string Private = "Normal for a company's or a home lab's own servers: ask whoever runs it. On a public site, something in the middle may be answering in its place - don't go on.";

        // ---------- is it this PC, or a sign-in page? Asked before a site or a network is blamed for a bad certificate (1 Jan 2027)
        // kind = Found.Kind; clockOff = compared with a time server (null: not compared). "" = neither: the certificate itself is the fault
        internal const string PcClock = "clock", PcClockMaybe = "clock?", SignInFirst = "signin";
        internal static string Ours(string kind, bool? clockOff, bool signIn)
        {
            if (string.IsNullOrEmpty(kind)) return "";
            if (signIn) return SignInFirst;
            if (kind != "expired" && kind != "notyet" && kind != "above") return "";   /* a wrong clock only breaks dates */
            return clockOff == true ? PcClock : clockOff == null ? PcClockMaybe : "";
        }
        // the same, asked now: Windows' own test address says whether a sign-in page is in the way and what time it is (the sign-in
        // page check's switches turn both off)
        internal static string OursNow(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return "";
            bool ask = Cfg.Portal && !Policy.NoOnline, signIn = ask && BreakCheck.IsSignIn(BreakCheck.SignInPage(), false); bool? off = null;
            if (ask && !signIn && (kind == "expired" || kind == "notyet" || kind == "above")) { var r = WhyFails.Clock().FirstOrDefault(x => x[1] == "Your clock"); if (r != null) off = r[0] == "2"; }
            return Ours(kind, off, signIn);
        }
        // the end of a sentence about a site this PC doesn't trust: who it is that gets the warning
        internal static string WhoSees(string kind, string ours)
        {
            return ours == SignInFirst ? "this network's sign-in page answered instead - open a browser, accept it, then check again"
                : ours == PcClock ? "this PC's clock is wrong, so the site may be fine - set the clock, then check again"
                : ours == PcClockMaybe ? "visitors get a warning, unless this PC's clock is wrong (it couldn't be compared)"
                : kind == "expired" || kind == "notyet" || kind == "name" || kind == "above" || kind == "weak" || kind == "notserver" ? "visitors get a warning"
                : "this PC doesn't trust it. Visitors may see the same, unless something on this PC or this network answers in its place - compare from another network";
        }

        // A chain apps on other devices can fail on though this PC trusts it: an issuer came from Windows' own store, not from the server
        internal static string NotSent(X509Certificate2 leaf, List<X509Certificate2> others)
        {
            bool missing, trusted; string missingName; var chain = CertChain.Walk(leaf, others, out missing, out trusted, out missingName);
            if (missing || !trusted) return "";
            for (int i = 1; i < chain.Count; i++) if (!CertChain.SelfSigned(chain[i].Cert) && chain[i].From.StartsWith("Windows' store", StringComparison.Ordinal)) return Cn(chain[i].Cert);
            return "";
        }
        /* A root is said to be missing, never a middle one, when its name says root - or when the certificate below it gives no
           address to fetch its issuer from, which every public middle certificate's child does (AIA, "CA issuers") */
        internal static bool LikelyMiddle(X509Certificate2 below, string issuer)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(CertChain.Cn(issuer) ?? "", @"\broot\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return false;
            var x = below.Extensions.Cast<X509Extension>().FirstOrDefault(e => e.Oid != null && e.Oid.Value == "1.3.6.1.5.5.7.1.1"); if (x == null) return false;
            var want = new byte[] { 6, 8, 0x2B, 6, 1, 5, 5, 7, 0x30, 2 }; var d = x.RawData;   /* id-ad-caIssuers, in the raw bytes: Format's words change with Windows' language */
            for (int i = 0; i + want.Length <= d.Length; i++) { int k = 0; while (k < want.Length && d[i + k] == want[k]) k++; if (k == want.Length) return true; }
            return false;
        }
        internal static bool NotServer(X509Certificate2 c)
        {
            var eku = c.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
            return eku != null && eku.EnhancedKeyUsages.Count > 0 && !eku.EnhancedKeyUsages.Cast<Oid>().Any(o => o.Value == "1.3.6.1.5.5.7.3.1" || o.Value == "2.5.29.37.0");
        }
        // the names it covers (an app reads these, not the subject): two at most, the rest counted
        internal static string Names(X509Certificate2 c)
        {
            var l = new List<string>(); var san = c.Extensions.Cast<X509Extension>().FirstOrDefault(x => x.Oid != null && x.Oid.Value == "2.5.29.17");
            if (san != null) try { l = DnsNames(san.RawData); } catch (IndexOutOfRangeException) { l.Clear(); } catch (ArgumentException) { l.Clear(); }
            if (l.Count == 0) return Cn(c);
            return string.Join(", ", l.Take(2)) + (l.Count > 2 ? " and " + (l.Count - 2).ToString(CultureInfo.CurrentCulture) + " more" : "");
        }
        // 22 Dec (security review): the bytes are the server's. A length that isn't one (-1) ends the reading: a negative one stepped back for ever
        internal static List<string> DnsNames(byte[] d)
        {
            var l = new List<string>(); int p = 1, all = Len(d, ref p); if (all < 0) return l; int end = all > d.Length - p ? d.Length : p + all;
            while (p < end && p < d.Length) { int tag = d[p++], n = Len(d, ref p); if (n < 0 || n > d.Length - p) break; if (tag == 0x82) l.Add(System.Text.Encoding.ASCII.GetString(d, p, n)); else if (tag == 0x87 && (n == 4 || n == 16)) l.Add(new IPAddress(d.Skip(p).Take(n).ToArray()).ToString()); p += n; }
            return l;
        }
        static int Len(byte[] d, ref int p) { int n = d[p++]; if (n < 0x80) return n; int k = n & 0x7F, v = 0; if (k == 0 || k > 4) return -1; while (k-- > 0) v = v << 8 | d[p++]; return v < 0 ? -1 : v; }

        // No certificate came, or Windows gave up before looking at it: what one plain hello of our own got back
        internal static Found NoHandshake(IPAddress a, int port, string sni, CertChain.Hello h, bool tls12)
        {
            if (h.Version >= 0x0300 && h.Version < 0x0303) return Old(h.Version);
            if (h.Error == "not a TLS answer") return F("nottls", "something answers on port " + port + ", but it doesn't speak TLS", "Try http:// instead of https://, or another port.");
            if (h.Version == 0 && tls12)
            {
                /* nothing modern answered: one more hello offering TLS 1.0, only to name the problem - nothing is ever sent over it */
                var o = CertChain.ReadHello(a, port, sni, 0x0301); if (o.Version >= 0x0300 && o.Version < 0x0303) return Old(o.Version);
            }
            if (h.Alert >= 0) return F("refused", "the server refused the handshake (TLS alert " + h.Alert + Alert(h.Alert) + ")", h.Alert == 112 ? "It has no site by that name. Check the name." : "It accepts none of the versions or ciphers Windows offers, or it only lets in PCs with their own certificate.");
            if (h.Version == 0) return h.Error == "the server's answer took too long" ? F("silent", "the port is open, but no TLS answer came in time", "The server is hung or overloaded, or it isn't a TLS port.") : F("closed", "the server closed the connection before any certificate", "It isn't a TLS port, the service behind it is down, or a firewall cuts the handshake.");
            return new Found();
        }
        static Found Old(int v) { string n = CertChain.VersionName(v); return new Found { Kind = "oldtls", Ver = n, Say = "the server only speaks " + n + ", which Windows and browsers no longer allow", Do = "The server needs an update - nothing on this PC is wrong." }; }
        static string Alert(int n) { return n == 40 ? ", no shared settings" : n == 42 || n == 116 ? ", it wants a certificate from this PC" : n == 70 ? ", no shared version" : n == 71 ? ", security too low" : n == 80 ? ", an error inside the server" : n == 112 ? ", it doesn't know that name" : ""; }
    }
}
