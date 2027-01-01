// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // Certificates and files: read a certificate, a PFX, a CSR, a hash, Base64 or a JWT - all on this PC, nothing sent.
    // Private keys are never exported, shown or written anywhere; a PFX password is used once and not kept.
    [SuppressMessage("Performance", "CA1861", Justification = "result rows, built once per run")]
    static class CertTools
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        const long MaxFile = 1 << 20;

        // a path to a file, or the PEM / Base64 text pasted straight in
        internal static byte[] Input(string s, List<string[]> rows, out string label)
        {
            label = ""; s = (s ?? "").Trim().Trim('"');
            if (s == "") { rows.Add(R(2, "File", "type or paste the file's full path - or paste the text itself", "Tip: Shift + right-click the file in Explorer › Copy as path.", "u")); return null; }
            if (s.Contains("-----BEGIN") || (s.Length > 40 && Regex.IsMatch(s, @"^[A-Za-z0-9+/=\s]+$"))) { label = "pasted text"; return Encoding.ASCII.GetBytes(s); }
            try
            {
                if (NetPath.Is(s) || s.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(s)) { rows.Add(R(2, "File", "type the file's full path, e.g. C:\\certs\\server.cer", "Network paths (\\\\server\\share) aren't read - copy the file here first.", "u")); return null; }
                var fi = new FileInfo(s); if (!fi.Exists) { rows.Add(R(2, "File", "not found: " + Draw.Trunc(s, 80), "", "u")); return null; }
                if (fi.Length > MaxFile) { rows.Add(R(2, "File", "bigger than 1 MB - not a certificate", "", "u")); return null; }
                label = fi.Name; return File.ReadAllBytes(fi.FullName);
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw; rows.Add(R(2, "File", Draw.Trunc(e.Message, 100), "", "u")); return null; }
        }
        // every PEM block of one kind, or the whole thing as DER
        // a plain certificate - never a .pfx (whose opening imports its key), a PKCS#7 bundle or junk
        internal static bool IsCertOnly(byte[] data) { try { return X509Certificate2.GetCertContentType(data) == X509ContentType.Cert; } catch (CryptographicException) { return false; } }
        public static List<byte[]> Blocks(byte[] data, string kind)
        {
            var l = new List<byte[]>(); string t = Encoding.ASCII.GetString(data);
            /* 19 Dec (T7-6): a plain scan, BEGIN to the next END - many BEGINs with no END are read once, never quadratically */
            string b0 = "-----BEGIN " + kind + "-----", e0 = "-----END " + kind + "-----"; int at = 0;
            while (l.Count < 200 && (at = t.IndexOf(b0, at, StringComparison.Ordinal)) >= 0)
            {
                int body = at + b0.Length, end = t.IndexOf(e0, body, StringComparison.Ordinal); if (end < 0) break;
                int nextBegin = t.IndexOf(b0, body, StringComparison.Ordinal); if (nextBegin >= 0 && nextBegin < end) { at = nextBegin; continue; }
                string b64 = t.Substring(body, end - body);
                if (b64.All(ch => char.IsWhiteSpace(ch) || char.IsLetterOrDigit(ch) || ch == '+' || ch == '/' || ch == '='))
                    try { l.Add(Convert.FromBase64String(new string(b64.Where(ch => !char.IsWhiteSpace(ch)).ToArray()))); } catch (FormatException) { }
                at = end + e0.Length;
            }
            if (l.Count == 0 && !t.Contains("-----BEGIN"))
            {
                if (data.Length > 0 && data[0] == 0x30 && (kind != "CERTIFICATE" || IsCertOnly(data))) l.Add(data);   /* 20 Dec: a .pfx is DER too - opening it as a certificate imports its private key into Windows */
                else try { l.Add(Convert.FromBase64String(Regex.Replace(t, @"\s", ""))); } catch (FormatException) { }
            }
            return l;
        }
        static string Hex(byte[] b) { return string.Concat(b.Select(x => x.ToString("X2", CultureInfo.InvariantCulture))); }
        static void Describe(List<string[]> rows, X509Certificate2 c, string label)
        {
            var now = DateTime.Now;             bool expired = now > c.NotAfter, early = now < c.NotBefore; int soon = Limits.CertLv(c.NotBefore, c.NotAfter, now);
            rows.Add(R(expired || early ? 2 : Math.Max(soon, Weakness(c) != "" ? 1 : 0), label,   /* still valid is amber, as in Certificate chain */   /* bug-hunt ML-92: not valid yet is refused today, like expired */ c.GetNameInfo(X509NameType.SimpleName, false) + " - " + Verdict(c), "", "m"));
            rows.Add(R(3, "Subject", c.Subject, "Who it is for.", "m"));
            bool self = c.Subject == c.Issuer;
            rows.Add(R(3, "Issued by", c.Issuer + (self ? " (itself - self-signed)" : ""), self ? "Who vouches for it - here, nobody but itself: apps trust it only if it's added to their trust list (normal for devices and private CAs)." : "Who vouches for it.", "m"));
            rows.Add(R(expired || early ? 2 : soon, "Valid", c.NotBefore.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " to " + c.NotAfter.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (expired ? " · EXPIRED " + CertChain.ExpiredAgo(c.NotAfter, now).Substring(8) : early ? " · not valid yet (starts in " + Math.Max(1, (int)Math.Ceiling((c.NotBefore - now).TotalDays)) + " days)" : " · expires in " + CertChain.Until(c.NotAfter - now)),
                early ? "Its start date is still ahead - or this PC's clock is behind." : "Outside these dates every app refuses it.", "m"));
            string ka = KeyName(c); int bits = KeyBits(c);
            rows.Add(R(ka == "RSA" && bits > 0 && bits < 2048 ? 1 : 3, "Key", ka + (bits > 0 ? (ka == "ECDSA" ? " P-" + bits : " " + bits) : ""), ka == "RSA" && bits > 0 && bits < 2048 ? "Under 2048 bits is weak; most systems refuse it now." : "The public half of the key pair - the server proves it holds the private half.", "m"));
            string sa = c.SignatureAlgorithm.FriendlyName ?? c.SignatureAlgorithm.Value;
            bool weakSig = WeakSeal(sa, SelfSigned(c));
            rows.Add(R(weakSig ? 1 : 3, "Signature", sa, weakSig ? "SHA-1 and MD5 signatures are no longer trusted by browsers." : SelfSigned(c) ? "It signed itself (a root) - nobody checks a root's own seal, so SHA-1 here is fine." : "How the issuer signed it - the seal on the passport.", "m"));
            rows.Add(R(3, "Serial number", c.SerialNumber, "Its ID - revocation lists name certificates by this.", "m"));
            foreach (var e in c.Extensions)
            {
                string v = Draw.Trunc(e.Format(false), 400);
                if (e.Oid.Value == "2.5.29.15") rows.Add(R(3, "Key usage", v, "What the key may do (sign, encrypt, sign other certificates).", "m"));
                else if (e.Oid.Value == "2.5.29.37") rows.Add(R(3, "Used for", v, "The jobs it is allowed: server, client sign-in, code signing...", "m"));
                else if (e.Oid.Value == "2.5.29.17") rows.Add(R(3, "Names (SAN)", v, "The names it is valid for - browsers check the name you typed against these, not the subject.", "m"));
            }
            var bc = c.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault();
            rows.Add(R(3, "Is it a CA?", bc != null && bc.CertificateAuthority ? "yes - it can sign other certificates" + (bc.HasPathLengthConstraint ? " (at most " + bc.PathLengthConstraint + " level" + (bc.PathLengthConstraint == 1 ? "" : "s") + " below it)" : "") : "no - an end certificate (a server, a person, a device)", "CA:true means it vouches for others; a site's own certificate should say no.", "m"));
            string fp; using (var h = SHA256.Create()) fp = Hex(h.ComputeHash(c.RawData));
            rows.Add(new[] { "3", "SHA-256 fingerprint", fp, "Click to copy. The same certificate always has the same fingerprint - compare it with what the owner tells you.", "m", "copy:" + fp });
            rows.Add(R(3, "SHA-1 thumbprint", c.Thumbprint, "What Windows shows as Thumbprint.", "m"));
        }
        // one plain line with a smile - or a plain one, in Serious voice
        public static string Verdict(X509Certificate2 c)
        {
            var now = DateTime.Now; int days = (int)Math.Floor((c.NotAfter - now).TotalDays);
            if (now > c.NotAfter) { string ago = CertChain.ExpiredAgo(c.NotAfter, now); return Voice.P(ago + ". This pumpkin used to be a carriage.", ago + "."); }
            if (now < c.NotBefore) return Voice.P("not valid until " + c.NotBefore.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + ". It's from the future - or your clock is from the past.", "not valid until " + c.NotBefore.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + ".");
            string left = CertChain.Until(c.NotAfter - now); int soon = Limits.CertLv(c.NotBefore, c.NotAfter, now);
            if (soon == 2) { return Voice.P("expires in " + left + ". This one is about to turn into a pumpkin.", "expires in " + left + " - renew it now."); }
            if (soon == 1) return Voice.P("expires in " + left + ". Time to book the renewal.", "expires in " + left + " - renew it soon.");
            string weak = Weakness(c);   /* 17 Dec (T14-3): a weak key or SHA-1 seal isn't "nothing to do" */
            if (weak != "") return "valid for " + left + " more, but " + weak + " - most systems refuse it now; replace it.";
            return Voice.P("good for " + More(left) + ". Nothing to do.", "valid for " + More(left) + ".");
        }
        static string More(string left) { int i = left.IndexOf(' '); return i < 0 ? left : left.Substring(0, i) + " more" + left.Substring(i); }   /* "12 days" -> "12 more days" */
        internal static string Weakness(X509Certificate2 c)
        {
            string ka = KeyName(c); int bits = KeyBits(c); string sa = c.SignatureAlgorithm.FriendlyName ?? c.SignatureAlgorithm.Value ?? "";
            if (ka == "RSA" && bits > 0 && bits < 2048) return "its key is weak (RSA " + bits + ")";
            string wk = CertChain.WeakKey(c); if (wk != null) return "its key is weak (" + wk.Replace("weak key: ", "").Split('(')[0].Trim() + ")";   /* P-192, P-224 and DSA, as Certificate chain says */
            if (WeakSeal(sa, SelfSigned(c))) return "it's signed with " + sa.ToUpperInvariant().Replace("RSA", " RSA").Trim();
            return "";
        }
        /* 19 Dec PC review: a self-signed certificate's (a root's) own SHA-1 seal is never checked - DigiCert Global Root CA and
           other trusted roots are sha1RSA and are fine; only a seal made by an issuer counts */
        internal static bool SelfSigned(X509Certificate2 c) { return c.SubjectName.RawData.SequenceEqual(c.IssuerName.RawData); }
        internal static bool WeakSeal(string sa, bool selfSigned)
        {
            sa = sa ?? ""; return (sa.StartsWith("sha1", StringComparison.OrdinalIgnoreCase) || sa.StartsWith("md5", StringComparison.OrdinalIgnoreCase)) && !selfSigned;
        }
        static string KeyName(X509Certificate2 c)
        {
            string o = c.PublicKey.Oid.Value;
            return o == "1.2.840.113549.1.1.1" ? "RSA" : o == "1.2.840.10045.2.1" ? "ECDSA" : o == "1.3.101.112" ? "Ed25519" : (c.PublicKey.Oid.FriendlyName ?? o);
        }
        static int KeyBits(X509Certificate2 c)
        {
            try { using (var r = c.GetRSAPublicKey()) if (r != null) return r.KeySize; } catch (CryptographicException) { }
            try { using (var e = c.GetECDsaPublicKey()) if (e != null) return e.KeySize; } catch (CryptographicException) { } catch (NotSupportedException) { }
            return 0;
        }

        // every certificate in a file or pasted text: PEM (one or many), DER, or a .p7b bundle. A PFX is refused here - it holds a
        // private key and needs its password (Check a PFX / P12). null after a row saying what's wrong.
        internal static List<X509Certificate2> LoadCerts(string input, List<string[]> rows, out string label)
        {
            var data = Input(input, rows, out label); if (data == null) return null;
            var certs = new List<X509Certificate2>();
            { int nb = Blocks(data, "CERTIFICATE").Count(); if (nb > 10) rows.Add(R(1, "Left out", (nb - 10) + " more certificates in the file - 10 are read at most", "", "m")); }   /* 19 Dec (T60-4): the cut is said */
            foreach (var b in Blocks(data, "CERTIFICATE").Take(10)) try { if (X509Certificate2.GetCertContentType(b) == X509ContentType.Cert) certs.Add(new X509Certificate2(b)); } catch (CryptographicException) { }
            if (certs.Count == 0) foreach (var b in Blocks(data, "PKCS7").Take(2)) certs.AddRange(P7b(b));
            if (certs.Count == 0)
            {
                X509ContentType ct; try { ct = X509Certificate2.GetCertContentType(data); } catch (CryptographicException) { ct = X509ContentType.Unknown; }
                if (ct == X509ContentType.Pkcs7) certs.AddRange(P7b(data));
                else if (ct == X509ContentType.Pfx) { rows.Add(R(2, label, "a PFX / P12 - it holds a private key under a password", "Use Check a PFX / P12 for it.", "u")); return null; }
            }
            if (certs.Count == 0) { rows.Add(R(2, label, "no certificate found in it", "", "u")); return null; }
            return certs;
        }
        // ---------- Inspect a certificate file (.cer .crt .pem .der, or a chain in one PEM)
        public static List<string[]> Inspect(string input)
        {
            var rows = new List<string[]>(); string label; var data = Input(input, rows, out label); if (data == null) return rows;
            if (Encoding.ASCII.GetString(data).Contains("PRIVATE KEY")) rows.Add(R(1, "Private key inside", "this file also holds a private key", "Keep it safe - anyone with it can pretend to be this server. AdeeboMeter doesn't read or show the key.", "m"));
            var certs = new List<X509Certificate2>();
            // only plain certificates: a PFX handed in here would otherwise have its private key imported into the user's key store
            { int nb = Blocks(data, "CERTIFICATE").Count(); if (nb > 10) rows.Add(R(1, "Left out", (nb - 10) + " more certificates in the file - 10 are read at most", "", "m")); }   /* 19 Dec (T60-4): the cut is said */
            foreach (var b in Blocks(data, "CERTIFICATE").Take(10)) try { if (X509Certificate2.GetCertContentType(b) == X509ContentType.Cert) certs.Add(new X509Certificate2(b)); } catch (CryptographicException) { }
            // a .p7b (PKCS#7 bundle: certificates only, never a key) - binary or "-----BEGIN PKCS7-----"
            if (certs.Count == 0) foreach (var b in Blocks(data, "PKCS7").Take(2)) certs.AddRange(P7b(b));
            if (certs.Count == 0)
            {
                X509ContentType ct; try { ct = X509Certificate2.GetCertContentType(data); } catch (CryptographicException) { ct = X509ContentType.Unknown; }
                if (ct == X509ContentType.Pkcs7) certs.AddRange(P7b(data));
                else if (ct == X509ContentType.Pfx) { rows.Add(R(2, label, "this is a PFX / P12 (a certificate with its private key, under a password)", "Use Check a PFX / P12 - it asks for the password, keeps it only while it reads the file, and never shows or saves the key.", "u")); return rows; }
            }
            if (certs.Count == 0)
            {
                string t = Encoding.ASCII.GetString(data);
                rows.Add(R(2, label, t.Contains("CERTIFICATE REQUEST") ? "this is a certificate request (CSR) - use Decode a CSR" : data.Length > 3 && data[0] == 0x30 && data.Length > 1000 && !t.Contains("BEGIN") ? "not a certificate - if it's a .pfx / .p12, use Check a PFX" : "no certificate found in it", "", "u"));
                return rows;
            }
            rows.Add(R(0, label, certs.Count == 1 ? "1 certificate" : certs.Count + " certificates (a chain)", "Read on this PC - nothing is sent. Revocation isn't checked here (that needs the internet); HTTP and TLS inspector checks a live site.", "m"));
            for (int i = 0; i < certs.Count; i++) Describe(rows, certs[i], certs.Count == 1 ? "Certificate" : "Certificate " + (i + 1));
            if (certs.Count > 1 && Blocks(data, "CERTIFICATE").Any())   /* a .p7b bundle has no order of its own */
                for (int i = 0; i + 1 < certs.Count; i++) if (certs[i].Issuer != certs[i + 1].Subject) rows.Add(R(1, "Chain order", "certificate " + (i + 1) + " isn't issued by certificate " + (i + 2), "Servers should send their own certificate first, then each issuer in turn.", "m"));
            foreach (var c in certs) c.Dispose();
            return rows;
        }

        // the certificates in a PKCS#7 bundle (.p7b). Such a bundle holds no private key, so nothing reaches a key store.
        static List<X509Certificate2> P7b(byte[] b)
        {
            var l = new List<X509Certificate2>();
            // only a real PKCS #7 bundle is imported: a PFX wrapped in a PKCS7 header would put its key in Windows' key store
            try { X509ContentType kind; try { kind = X509Certificate2.GetCertContentType(b); } catch (CryptographicException) { kind = X509ContentType.Unknown; } if (kind != X509ContentType.Pkcs7) return l; } catch (Exception e) { if (e is OutOfMemoryException) throw; return l; }
            try { var col = new X509Certificate2Collection(); col.Import(b); foreach (X509Certificate2 c in col) { if (l.Count < 10 && !c.HasPrivateKey) l.Add(c); else c.Dispose(); } }
            catch (CryptographicException) { }
            return l;
        }

        // ---------- Hash a file and compare: SHA-256, SHA-1 and MD5 at once, against what the download page says
        [SuppressMessage("Security", "CA5350", Justification = "SHA-1 shown only to compare with a published checksum")]
        [SuppressMessage("Security", "CA5351", Justification = "MD5 shown only to compare with a published checksum")]
        internal static bool Comparable(int digits) { return digits == 32 || digits == 40 || digits == 64 || digits == 96 || digits == 128; }
        public static List<string[]> Hash(string path, string expected, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string p = (path ?? "").Trim().Trim('"');
            if (p == "" || NetPath.Is(p) || p.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(p)) { rows.Add(R(2, "File", "type the file's full path - e.g. C:\\Downloads\\setup.exe", "Shift + right-click the file in Explorer › Copy as path.", "u")); return rows; }
            FileInfo fi; try { fi = new FileInfo(p); if (!fi.Exists) { rows.Add(R(2, "File", "not found", "", "u")); return rows; } } catch (Exception e) { if (!(e is ArgumentException || e is NotSupportedException || e is IOException || e is UnauthorizedAccessException)) throw; rows.Add(R(2, "File", Draw.Trunc(e.Message, 90), "", "u")); return rows; }
            // SHA-384 and SHA-512 too, when the pasted hash is that long (96 or 128 hex digits) - on request, not every time
            string ex = Regex.Replace(expected ?? "", @"(?<=\b[0-9a-fA-F]{2}) (?=[0-9a-fA-F]{2}\b)", "");
            bool big = Regex.IsMatch(ex, @"\b([0-9a-fA-F]{96}|[0-9a-fA-F]{128})\b");
            using (var s256 = SHA256.Create()) using (var s1 = SHA1.Create()) using (var m5 = MD5.Create()) using (var s384 = SHA384.Create()) using (var s512 = SHA512.Create())
            {
                try
                {
                    using (var f = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
                    {
                        var buf = new byte[1 << 20]; int n; long done = 0;
                        while ((n = f.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (run.Stop) { rows.Add(R(1, "Stopped", "stopped by you", "", "m")); return rows; }
                            s256.TransformBlock(buf, 0, n, null, 0); s1.TransformBlock(buf, 0, n, null, 0); m5.TransformBlock(buf, 0, n, null, 0); if (big) { s384.TransformBlock(buf, 0, n, null, 0); s512.TransformBlock(buf, 0, n, null, 0); } done += n;
                            run.Status = string.Format(L.T("Reading {0}%..."), (done * 100 / Math.Max(1, fi.Length)));
                        }
                        s256.TransformFinalBlock(buf, 0, 0); s1.TransformFinalBlock(buf, 0, 0); m5.TransformFinalBlock(buf, 0, 0); if (big) { s384.TransformFinalBlock(buf, 0, 0); s512.TransformFinalBlock(buf, 0, 0); }
                    }
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; rows.Add(R(2, "File", Draw.Trunc(e.Message, 90), "", "u")); return rows; }
                string a = Hex(s256.Hash), b = Hex(s1.Hash), c = Hex(m5.Hash), d384 = big ? Hex(s384.Hash) : "", d512 = big ? Hex(s512.Hash) : "";
                // the hash out of whatever was pasted ("SHA256: e3b0...", certutil's "SHA256 hash of f.txt:" line, spaced pairs):
                // runs of hex 32-128 long; certutil's spaced pairs are joined first. Never the letters of the words around it.
                string pasted = (expected ?? "").Trim(); var joined = Regex.Replace(pasted, @"(?<=\b[0-9a-fA-F]{2}) (?=[0-9a-fA-F]{2}\b)", "");
                var tokens = Regex.Matches(joined, @"\b[0-9a-fA-F]{32,128}\b").Cast<Match>().Select(x => x.Value.ToUpperInvariant()).ToList();
                string want = pasted == "" ? "" : tokens.Count > 0 ? tokens[0] : "?";
                if (want == "?") rows.Add(R(1, "Not a hash", "what you pasted has no hash in it (32 to 128 letters 0-9 and a-f)", "Copy the SHA-256 value from the download page - not the file name or the page address.", "m"));   /* hunters17 NET-L8 */
                else if (want != "")
                {
                    string which = tokens.Contains(a) ? "SHA-256" : big && tokens.Contains(d512) ? "SHA-512" : big && tokens.Contains(d384) ? "SHA-384" : tokens.Contains(b) ? "SHA-1" : tokens.Contains(c) ? "MD5" : null;
                    if (which == null && !tokens.Any(x => Comparable(x.Length))) rows.Add(R(1, "Can't compare", "what you pasted is " + want.Length + " digits long - MD5 is 32, SHA-1 40, SHA-256 64, SHA-384 96 and SHA-512 128", "Part of it is missing, or it's another kind of hash (SHA-224 is 56). Copy the whole SHA-256 value from the download page.", "m"));
                    else rows.Add(which != null ? R(0, "Matches", which + " is the same as the one you pasted", which == "SHA-256" || which == "SHA-384" || which == "SHA-512" ? "The file is exactly what was published." : which + " is old; a match is still good evidence the download isn't damaged, but SHA-256 is the one to trust.", "m")
                        : R(2, "DOESN'T MATCH", (big ? "none of the five is the hash you pasted" : "none of the three is the hash you pasted"), "The file is damaged or not the one published - download it again from the official page. Check you copied the whole hash.", "m"));
                }
                rows.Add(R(3, fi.Name, fi.Length.ToString("N0", CultureInfo.CurrentCulture) + " bytes", "", "m"));
                rows.Add(new[] { "3", "SHA-256", a, "Click to copy. A fingerprint changes completely if even one bit of the file changes.", "m", "copy:" + a });
                if (big) { rows.Add(new[] { "3", "SHA-384", d384, "", "m", "copy:" + d384 }); rows.Add(new[] { "3", "SHA-512", d512, "", "m", "copy:" + d512 }); }
                rows.Add(R(3, "SHA-1", b, "", "m")); rows.Add(R(3, "MD5", c, "", "m"));
            }
            return rows;
        }

        // ---------- Convert a certificate between PEM (text) and DER (binary) - a new file next to it, never over it
        public static List<string[]> ConvertCert(string input)
        {
            var rows = new List<string[]>(); string label; var data = Input(input, rows, out label); if (data == null) return rows;
            string t = Encoding.ASCII.GetString(data);
            if (t.Contains("PRIVATE KEY") || label == "pasted text") { rows.Add(R(2, "Not converted", t.Contains("PRIVATE KEY") ? "the file holds a private key - AdeeboMeter never writes keys" : "type the path of a file - the new file goes next to it", "", "u")); return rows; }
            var certs = Blocks(data, "CERTIFICATE"); X509Certificate2 c = null;
            try { if (certs.Count > 0) c = new X509Certificate2(certs[0]); } catch (CryptographicException) { }
            if (c == null) { rows.Add(R(2, label, "no certificate found in it", "", "u")); return rows; }
            using (c)
            {
                bool toPem = !t.Contains("-----BEGIN"); string src = input.Trim().Trim('"'), dir = Path.GetDirectoryName(src), stem = Path.GetFileNameWithoutExtension(src), ext = toPem ? ".pem" : ".der";
                string outp = Path.Combine(dir, stem + ext); for (int i = 1; File.Exists(outp) && i < 100; i++) outp = Path.Combine(dir, stem + "-" + i + ext);
                var bytes = toPem ? Encoding.ASCII.GetBytes("-----BEGIN CERTIFICATE-----\r\n" + Regex.Replace(Convert.ToBase64String(c.RawData), ".{64}", "$0\r\n").TrimEnd() + "\r\n-----END CERTIFICATE-----\r\n") : c.RawData;
                try { SafeFile.WriteNew(outp, bytes); }   /* bug-hunt ML-2 */
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; rows.Add(R(2, "Couldn't write", Draw.Trunc(e.Message, 90), "", "m")); return rows; }
                rows.Add(new[] { "0", toPem ? "PEM (text) written" : "DER (binary) written", outp, (certs.Count > 1 ? "Only the first of " + certs.Count + " certificates. " : "") + "PEM is the text form (-----BEGIN CERTIFICATE-----), DER the binary one - same certificate. Click to show it in its folder.", "m", "show:" + outp });
            }
            return rows;
        }

        // ---------- Check a PFX / P12: what's inside, is the key there and does it match, is the chain complete - nothing exported
        public static List<string[]> Pfx(string input, string password)
        {
            var rows = new List<string[]>(); string label; var data = Input(input, rows, out label); if (data == null) return rows;
            var col = new X509Certificate2Collection();
            try { col.Import(data, password ?? "", (X509KeyStorageFlags)32 /* EphemeralKeySet: the key never touches disk */); }
            catch (CryptographicException e)
            {
                bool pw = e.Message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0 || (uint)e.HResult == 0x80070056;
                rows.Add(R(2, label, pw ? "wrong password" : "couldn't open it - " + Draw.Trunc(e.Message, 80), pw ? "" : "Check the password first. Otherwise it isn't a PFX / P12, or was made with an algorithm Windows can't read (older OpenSSL used RC2 / 3DES; newer uses AES - both are fine on Windows 10 and 11).", "m")); return rows;
            }
            try
            {
                var keyed = col.Cast<X509Certificate2>().Where(c => c.HasPrivateKey).ToList();
                rows.Add(R(keyed.Count == 1 ? 0 : 1, label, col.Count + " certificates · " + (keyed.Count == 0 ? "NO private key" : keyed.Count == 1 ? "1 with its private key" : keyed.Count + " with private keys"), keyed.Count == 0 ? "Without the key a server can't use it - export again with \"include the private key\"." : "The key was checked in memory only - it's never exported, shown or saved.", "m"));
                foreach (var c in keyed)
                {
                    /* hunters17: the key is proved to belong to this certificate - it signs a test, the certificate's public key checks it */
                    bool usable = false, pair = false; var probe = Encoding.ASCII.GetBytes("adeebometer key check");
                    try { using (var r = c.GetRSAPrivateKey()) if (r != null) { usable = true; using (var pub = c.GetRSAPublicKey()) pair = pub != null && pub.VerifyData(probe, r.SignData(probe, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); } } catch (CryptographicException) { }
                    if (!usable) try { using (var e = c.GetECDsaPrivateKey()) if (e != null) { usable = true; using (var pub = c.GetECDsaPublicKey()) pair = pub != null && pub.VerifyData(probe, e.SignData(probe, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256); } } catch (CryptographicException) { } catch (NotSupportedException) { }
                    rows.Add(R(pair ? 0 : 2, "Key", pair ? "matches the certificate and is usable for " + c.GetNameInfo(X509NameType.SimpleName, false) : usable ? "present, but it doesn't match this certificate" : "present but Windows can't use it", usable && !pair ? "The file pairs a certificate with someone else's key - a server can't use it. Export it again from where the certificate was made." : "", "m"));
                }
                if (col.Count > 10) rows.Add(R(1, "Left out", (col.Count - 10) + " more certificates in the file - 10 are described at most", "", "m"));
                foreach (var c in col.Cast<X509Certificate2>().OrderBy(c => c.HasPrivateKey ? 0 : 1).Take(10)) Describe(rows, c, c.HasPrivateKey ? "Certificate (with key)" : c.Subject == c.Issuer ? "Root CA" : "Issuer");
                var leaf = keyed.FirstOrDefault();
                if (leaf != null)
                {
                    // the chain from the PFX's own certificates and Windows' stores as they are - never Windows' chain builder, which would
                    // quietly download a missing middle certificate from the internet (and then call an incomplete PFX complete)
                    CertChain.Ladder(rows, leaf, col.Cast<X509Certificate2>().Where(c => !ReferenceEquals(c, leaf)).ToList(), false);
                }
            }
            finally { foreach (var c in col) c.Dispose(); }
            return rows;
        }

        // ---------- Decode a CSR (PKCS#10): who it asks for, which names, which key
        sealed class Der { public int Tag, Pos, Start, Len; public int End { get { return Start + Len; } } }
        static Der Read(byte[] b, int p)
        {
            if (p + 2 > b.Length) return null; int tag = b[p], l = b[p + 1], s = p + 2;
            if ((l & 0x80) != 0) { int k = l & 0x7F; if (k < 1 || k > 3 || s + k > b.Length) return null; l = 0; for (int i = 0; i < k; i++) l = l << 8 | b[s + i]; s += k; }
            return s + l <= b.Length ? new Der { Tag = tag, Pos = p, Start = s, Len = l } : null;
        }
        static List<Der> Kids(byte[] b, Der d) { var l = new List<Der>(); int p = d.Start; while (p < d.End) { var k = Read(b, p); if (k == null) break; l.Add(k); p = k.End; } return l; }
        static string Oid(byte[] b, Der d)
        {
            if (d.Len < 1) return ""; var sb = new StringBuilder(); int f = b[d.Start]; sb.Append(f / 40 >= 2 ? 2 : f / 40).Append('.').Append(f / 40 >= 2 ? f - 80 : f % 40); long v = 0;
            bool open = false;   /* L-6: an arc too big for 63 bits, or cut off at the end, marks the OID as damaged */
            for (int i = d.Start + 1; i < d.End; i++) { if (v > (long.MaxValue >> 7)) return sb.Append(".? (damaged)").ToString(); v = (v << 7) + (b[i] & 0x7F); open = (b[i] & 0x80) != 0; if (!open) { sb.Append('.').Append(v.ToString(CultureInfo.InvariantCulture)); v = 0; } }
            if (open) sb.Append(".? (cut off)");
            return sb.ToString();
        }
        static readonly Dictionary<string, string> Algs = new Dictionary<string, string> {
            { "1.2.840.113549.1.1.1", "RSA" }, { "1.2.840.10045.2.1", "EC" }, { "1.3.101.112", "Ed25519" }, { "1.2.840.10045.3.1.7", "P-256" }, { "1.3.132.0.34", "P-384" }, { "1.3.132.0.35", "P-521" },
            { "1.2.840.113549.1.1.11", "SHA-256 with RSA" }, { "1.2.840.113549.1.1.12", "SHA-384 with RSA" }, { "1.2.840.113549.1.1.13", "SHA-512 with RSA" }, { "1.2.840.113549.1.1.5", "SHA-1 with RSA (weak)" },
            { "1.2.840.10045.4.3.2", "ECDSA with SHA-256" }, { "1.2.840.10045.4.3.3", "ECDSA with SHA-384" }, { "1.2.840.10045.4.3.4", "ECDSA with SHA-512" }, { "1.2.840.113549.1.1.10", "RSA-PSS" } };
        static string Alg(string o) { string n; return Algs.TryGetValue(o, out n) ? n : o; }
        public static List<string[]> Csr(string input)
        {
            var rows = new List<string[]>(); string label; var data = Input(input, rows, out label); if (data == null) return rows;
            var blocks = Blocks(data, "CERTIFICATE REQUEST"); if (blocks.Count == 0) blocks = Blocks(data, "NEW CERTIFICATE REQUEST");
            var b = blocks.FirstOrDefault(); Der top = b != null ? Read(b, 0) : null;
            var parts = top != null && top.Tag == 0x30 ? Kids(b, top) : null;
            var info = parts != null && parts.Count == 3 && parts[0].Tag == 0x30 ? Kids(b, parts[0]) : null;
            if (info == null || info.Count < 3) { rows.Add(R(2, label, "not a certificate request (PKCS#10)", Encoding.ASCII.GetString(data).Contains("BEGIN CERTIFICATE-----") ? "This is a certificate - use Inspect a certificate." : "", "u")); return rows; }
            string subject; try { subject = new X500DistinguishedName(b.Skip(info[1].Pos).Take(info[1].End - info[1].Pos).ToArray()).Name; } catch (CryptographicException) { subject = "(unreadable)"; }
            rows.Add(R(0, label, "a certificate request", "Read on this PC - nothing is sent. Its signature isn't checked here.", "m"));
            rows.Add(R(3, "Asks for", subject == "" ? "(empty subject - names are in SAN only)" : subject, "", "m"));
            var spki = Kids(b, info[2]); if (spki.Count == 2)
            {
                var alg = Kids(b, spki[0]); string ka = alg.Count > 0 ? Alg(Oid(b, alg[0])) : "?", extra = "";
                if (ka == "EC" && alg.Count > 1 && alg[1].Tag == 6) extra = " " + Alg(Oid(b, alg[1]));
                if (ka == "RSA") { var bs = spki[1]; var rsa = Read(b, bs.Start + 1); var ints = rsa != null ? Kids(b, rsa) : null; if (ints != null && ints.Count > 0) { int len = ints[0].Len; if (len > 0 && b[ints[0].Start] == 0) len--; extra = " " + (len * 8) + " bits"; if (len * 8 < 2048) ka += " (weak)"; } }
                rows.Add(R(ka.Contains("weak") ? 1 : 3, "Key", ka + extra, ka.Contains("weak") ? "Under 2048 bits - most CAs refuse it." : "", "m"));
            }
            var names = new List<string>();
            if (info.Count > 3 && info[3].Tag == 0xA0)
                foreach (var attr in Kids(b, info[3]))
                {
                    var ak = Kids(b, attr); if (ak.Count < 2 || Oid(b, ak[0]) != "1.2.840.113549.1.9.14") continue;
                    foreach (var exts in Kids(b, ak[1])) foreach (var ext in Kids(b, exts))
                        {
                            var ek = Kids(b, ext); if (ek.Count < 2 || Oid(b, ek[0]) != "2.5.29.17") continue;
                            var os = ek[ek.Count - 1]; var gn = Read(b, os.Start); if (gn == null) continue;
                            foreach (var n in Kids(b, gn))
                            {
                                if (n.Tag == 0x82) names.Add("DNS " + Encoding.ASCII.GetString(b, n.Start, n.Len));
                                else if (n.Tag == 0x87 && (n.Len == 4 || n.Len == 16)) names.Add("IP " + new IPAddress(b.Skip(n.Start).Take(n.Len).ToArray()));
                                else if (n.Tag == 0x81) names.Add("email " + Encoding.ASCII.GetString(b, n.Start, n.Len));
                                else if (n.Tag == 0x86) names.Add("URI " + Encoding.ASCII.GetString(b, n.Start, n.Len));
                            }
                        }
                }
            rows.Add(R(names.Count == 0 ? 1 : 3, "Names (SAN)", names.Count == 0 ? "none" : string.Join(", ", names.Take(50)), names.Count == 0 ? "Browsers ignore the subject's CN - without SAN names the certificate won't work for a website." : "", "m"));
            var sig = Kids(b, parts[1]); if (sig.Count > 0) { string sa = Alg(Oid(b, sig[0])); rows.Add(R(sa.Contains("weak") ? 1 : 3, "Signed with", sa, "", "m")); }
            return rows;
        }

        // ---------- Decode Base64 or a JWT: text, a hint about what the bytes are, a token's claims and dates (signature not checked)
        static byte[] B64(string s)
        {
            s = Regex.Replace(s ?? "", @"\s", "").Replace('-', '+').Replace('_', '/'); s = s.TrimEnd('=');
            if (s.Length == 0 || s.Length % 4 == 1 || !Regex.IsMatch(s, @"^[A-Za-z0-9+/]+$")) return null;
            try { return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4)); } catch (FormatException) { return null; }
        }
        public static List<string[]> Decode(string input)
        {
            var rows = new List<string[]>(); string s = (input ?? "").Trim(); if (s.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) s = s.Substring(7).Trim();
            if (s == "" || s.Length > 50000) { rows.Add(R(2, "Text", s == "" ? "paste Base64 text or a JWT (eyJ...)" : "too long (50,000 characters at most)", "", "u")); return rows; }
            var p = s.Split('.');
            if (p.Length == 3 && s.StartsWith("eyJ", StringComparison.Ordinal))
            {
                var h = B64(p[0]); var b = B64(p[1]);
                if (h != null && b != null)
                {
                    string hs = Encoding.UTF8.GetString(h), bs = Encoding.UTF8.GetString(b);
                    string alg = Regex.Match(hs, "\"alg\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value; bool unsigned = p[2] == "" || alg.Equals("none", StringComparison.OrdinalIgnoreCase);
                    if (unsigned) rows.Add(R(1, "JWT", "NOT signed" + (alg != "" ? " (alg " + Draw.Trunc(alg, 20) + ")" : "") + " - anyone can write or change it", "A server should refuse a token without a signature. Don't trust these claims.", "m"));
                    else rows.Add(R(0, "JWT", "a signed token · " + alg, "The signature is NOT checked - AdeeboMeter has no key. Don't trust these claims for security decisions. A token is a password while it's valid: don't paste live ones into other tools.", "m"));
                    rows.Add(R(3, "Header", Draw.Trunc(hs, 600), "", "m"));
                    rows.Add(R(3, "Claims", Draw.Trunc(bs, 2000), "", "m"));
                    foreach (var k in new[] { "iat", "nbf", "exp" })
                    {
                        var m = Regex.Match(bs, "\"" + k + "\"\\s*:\\s*(\\d{9,13})(?!\\d)"); if (!m.Success) continue;
                        long n = long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); if (m.Groups[1].Value.Length >= 12) n /= 1000;   /* some issuers write milliseconds */
                        var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(n).ToLocalTime();
                        bool exp = k == "exp" && t < DateTime.Now; rows.Add(R(exp ? 1 : 3, L.T(k == "iat" ? "Issued" : k == "nbf" ? "Not before" : "Expires"), t.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy, HH:mm"), CultureInfo.CurrentCulture) + (exp ? " · " + L.T("EXPIRED") : ""), "", "m"));   /* i18n ML-7: names, date and EXPIRED in the app's language and region */
                    }
                    return rows;
                }
            }
            var d = B64(s); if (d == null) { rows.Add(R(2, "Text", "not Base64 or a JWT", "Base64 uses A-Z a-z 0-9 + / (or - _) and = at the end.", "u")); return rows; }
            bool text = d.All(x => x == 9 || x == 10 || x == 13 || x >= 32);
            string hint = d.Length > 4 && d[0] == 0x30 && (d[1] & 0x80) != 0 ? "Binary ASN.1 (DER) - probably a certificate, key or CSR: paste it into Inspect a certificate or Decode a CSR." : d.Length > 2 && d[0] == 0x1F && d[1] == 0x8B ? "Gzip-compressed data." : d.Length > 3 && d[0] == 0x50 && d[1] == 0x4B ? "A ZIP file (or .docx / .xlsx)." : d.Length > 3 && d[0] == 0x89 && d[1] == 0x50 ? "A PNG image." : "";
            rows.Add(R(0, "Decoded", d.Length + " bytes" + (text ? " of text" : " of binary"), hint, "m"));
            rows.Add(R(3, text ? "Text" : "Bytes", text ? Draw.Trunc(Encoding.UTF8.GetString(d), 3000) : string.Join(" ", d.Take(256).Select(x => x.ToString("x2", CultureInfo.InvariantCulture))) + (d.Length > 256 ? " …" : ""), "", "m"));
            return rows;
        }

        // ---------- Certificate commands: certutil, PowerShell and (when it's installed) openssl, filled in - click to copy
        static string[] Cmd(string name, string cmd, string why) { return new[] { "3", name, cmd, why, "", "copy:" + cmd }; }
        static readonly string[] OpensslSpots = { @"C:\Program Files\Git\usr\bin\openssl.exe", @"C:\Program Files\OpenSSL-Win64\bin\openssl.exe" };
        static readonly char[] Unsafe = { '"', '\'', '`', '$', ';', '&', '|', '<', '>', '\r', '\n' };
        // what PowerShell also reads as quotes (curly and low-9 quotes), control characters, and \\server paths (certutil
        // -urlfetch on a share would hand your Windows sign-in to that server)
        public static bool PsSafe(string f)
        {
            if (string.IsNullOrEmpty(f) || f.StartsWith("\\\\", StringComparison.Ordinal) || f.StartsWith("//", StringComparison.Ordinal)) return false;
            foreach (char ch in f) if (char.IsControl(ch) || (ch >= '\u2018' && ch <= '\u201F') || ch == '\u2032' || ch == '\u2033' || ch == '\uFF02' || ch == '\uFF07') return false;
            return true;
        }
        public static string FindOpenssl()
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { var f = Path.Combine(d.Trim().Trim('"'), "openssl.exe"); if (d.Trim() != "" && File.Exists(f)) return f; } catch (ArgumentException) { }
            foreach (var f in OpensslSpots) if (File.Exists(f)) return f;
            return null;
        }
        public static List<string[]> Commands(string file)
        {
            var rows = new List<string[]>(); string f = (file ?? "").Trim().Trim('"');
            if (f == "") f = "C:\\certs\\server.cer";
            else if (f.Length > 240 || f.IndexOfAny(Unsafe) >= 0 || f.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !PsSafe(f)) { rows.Add(R(2, "File", f.Length > 240 ? "that path is too long" : "that path has characters that aren't safe in a command", "", "u")); return rows; }
            // single-quoted for PowerShell: inside '...' nothing runs - only a quote could end it, and every quote-like character is refused above
            string stem = Path.Combine(Path.GetDirectoryName(f) ?? "", Path.GetFileNameWithoutExtension(f)), os = FindOpenssl();
            Func<string, string> sq = x => "'" + x.Replace("'", "''") + "'"; string q = sq(f);
            rows.Add(new[] { "0", "How to use", "click a command to copy it, then paste it into PowerShell", "Commands are filled in with your file. Nothing runs from here. Exporting a private key is left out on purpose - do that only on the server that owns it. Click this line to open PowerShell.", "w", "ps:" });
            rows.Add(R(4, "Look at a certificate", "", "", "m"));
            rows.Add(Cmd("Everything in it", "certutil -dump " + q, "Subject, issuer, dates, names, key, extensions."));
            rows.Add(Cmd("Check the chain and revocation", "certutil -verify -urlfetch " + q, "Builds the chain and asks the CA's revocation lists (needs the internet)."));
            rows.Add(Cmd("Fingerprint", "(Get-PfxCertificate " + q + ").Thumbprint", "The SHA-1 thumbprint Windows shows."));
            rows.Add(R(4, "Convert", "", "", "m"));
            rows.Add(Cmd("DER -> PEM (text)", "certutil -encode " + q + " " + sq(stem + ".pem"), "Base64 text form, for Linux, network gear and web servers."));
            rows.Add(Cmd("PEM -> DER (binary)", "certutil -decode " + q + " " + sq(stem + ".der"), "Binary form - what Windows calls .cer (DER encoded)."));
            rows.Add(R(4, "Files and hashes", "", "", "m"));
            rows.Add(Cmd("SHA-256 of a file", "certutil -hashfile " + q + " SHA256", "Compare with the hash on the download page."));
            rows.Add(Cmd("Same in PowerShell", "Get-FileHash " + q + " -Algorithm SHA256", ""));
            rows.Add(R(4, "Windows' certificate stores", "", "", "m"));
            rows.Add(Cmd("My certificates", "Get-ChildItem Cert:\\CurrentUser\\My | Format-List Subject, NotAfter, Thumbprint", "No admin needed for your own store."));
            rows.Add(Cmd("Trusted roots", "Get-ChildItem Cert:\\CurrentUser\\Root | Sort NotAfter | Format-Table NotAfter, Subject -AutoSize", ""));
            rows.Add(Cmd("Open the manager", "certmgr.msc", "Your own certificates; the machine store (certlm.msc) needs admin."));
            if (os != null)
            {
                string o = "& " + sq(os);
                rows.Add(R(4, "openssl (found on this PC)", os, "", "m"));
                rows.Add(Cmd("Read a certificate", o + " x509 -in " + q + " -noout -text", ""));
                rows.Add(Cmd("Read a CSR", o + " req -in " + q + " -noout -text -verify", "Also checks the CSR's signature."));
                rows.Add(Cmd("What's in a PFX", o + " pkcs12 -in " + q + " -info -nokeys", "-nokeys: the certificates only, never the key."));
                rows.Add(Cmd("A live server's chain", o + " s_client -connect example.com:443 -servername example.com -showcerts", "Type the server's name in both places."));
                rows.Add(Cmd("New key and CSR", o + " req -new -newkey rsa:2048 -nodes -keyout " + sq(stem + ".key") + " -out " + sq(stem + ".csr"), "The .key file is your private key - keep it on the server that will use it."));
            }
            else rows.Add(R(3, "openssl", "not found on this PC", "Not needed - certutil and PowerShell above cover the everyday jobs. Git for Windows includes openssl if you have it installed elsewhere.", "m"));
            return rows;
        }
    }
}
