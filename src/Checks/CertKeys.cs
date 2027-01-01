// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // ================================================================== Certificates and keys
    // My keys live in Windows' own certificate store for your account (Current User › Personal - no admin), marked with the
    // name "AdeeboMeter: ...". Windows protects the private keys; AdeeboMeter lists and uses them and never writes a private
    // key to a file of its own. The only way a private key leaves is "Back up private key": a password-protected PFX, with a
    // recovery passphrase made for you and shown once. Recipients are other people's public certificates, kept as .cer files.
    // Everything is offline except "Compare file vs live server" (one TLS handshake).
    static class CertKeys
    {
        public const string Prefix = "AdeeboMeter: ";
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        // Key backups, CSRs and public keys you hand to others: Documents\AdeeboMeter, where you can find them, Explorer's "Show"
        // can see them (a Store copy's AppData is virtualised) and no uninstall removes them. A portable copy keeps its own.
        public static string OutDir
        {
            get
            {
                string d = Program.Portable ? Path.Combine(Program.DataDir, "certs") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AdeeboMeter");
                if (string.IsNullOrEmpty(Path.GetDirectoryName(d)) || d.StartsWith("AdeeboMeter", StringComparison.Ordinal)) d = Path.Combine(Program.DataDir, "certs");   /* no Documents folder (a locked-down profile) */
                Directory.CreateDirectory(d); return d;
            }
        }
        static string RecipDir { get { var d = Path.Combine(Program.DataDir, "recipients"); Directory.CreateDirectory(d); return d; } }
        static string Safe(string s, int max) { s = new string((s ?? "").Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.' || c == '@').ToArray()).Trim(); return s.Length > max ? s.Substring(0, max) : s; }
        static string Pem(string label, byte[] der) { var b = Convert.ToBase64String(der); var sb = new StringBuilder("-----BEGIN " + label + "-----\r\n"); for (int i = 0; i < b.Length; i += 64) sb.Append(b.Substring(i, Math.Min(64, b.Length - i))).Append("\r\n"); return sb.Append("-----END " + label + "-----\r\n").ToString(); }

        // ---------- the store
        public static List<X509Certificate2> Mine()
        {
            using (var st = new X509Store(StoreName.My, StoreLocation.CurrentUser))
            {
                st.Open(OpenFlags.ReadOnly);
                return st.Certificates.Cast<X509Certificate2>().Where(c => c.HasPrivateKey && (c.FriendlyName ?? "").StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(c => c.FriendlyName, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
        public static string NameOf(X509Certificate2 c) { return (c.FriendlyName ?? "").StartsWith(Prefix, StringComparison.Ordinal) ? c.FriendlyName.Substring(Prefix.Length) : c.GetNameInfo(X509NameType.SimpleName, false); }
        static X509Certificate2 Find(string nameOrThumb)
        {
            string q = (nameOrThumb ?? "").Trim();
            return Pick(c => string.Equals(c.Thumbprint, q, StringComparison.OrdinalIgnoreCase) || string.Equals(NameOf(c), q, StringComparison.OrdinalIgnoreCase));
        }
        public static X509Certificate2 MyEncryptionCert() { return Pick(c => Purpose(c) == "encrypt"); }
        // carry-over (100-bug #165): the first match is handed back; every other certificate read from the store is disposed, not left to the finalizer
        static X509Certificate2 Pick(Func<X509Certificate2, bool> match)
        {
            var all = Mine(); var hit = all.FirstOrDefault(match);
            foreach (var c in all) if (!ReferenceEquals(c, hit)) c.Dispose();
            return hit;
        }
        static string Purpose(X509Certificate2 c)
        {
            var eku = c.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
            if (eku != null && eku.EnhancedKeyUsages.Cast<Oid>().Any(o => o.Value == "1.3.6.1.5.5.7.3.1")) return "server";
            if (eku != null && eku.EnhancedKeyUsages.Cast<Oid>().Any(o => o.Value == "1.3.6.1.5.5.7.3.2")) return "client";
            return "encrypt";
        }
        // a new RSA key, kept in Windows with a certificate wrapped around it (self-signed until a CA signs a CSR for it)
        public static X509Certificate2 Create(string name, string preset, IList<string> sans, int days)
        {
            using (var rsa = RSA.Create(3072))
            {
                var req = new CertificateRequest("CN=" + Cn(name), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                Decorate(req, preset, sans);
                using (var c = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(days)))
                    return Persist(c, name);
            }
        }
        static string Cn(string s) { string t = (s ?? "").Trim(); bool wild = t.StartsWith("*.", StringComparison.Ordinal); return (wild ? "*." : "") + Safe(wild ? t.Substring(2) : t, wild ? 62 : 64).Replace(",", " ").Replace("=", " "); }   /* a wildcard name keeps its leading "*." */
        static void Decorate(CertificateRequest req, string preset, IList<string> sans)
        {
            bool server = preset == "https" || preset == "lab", client = preset == "mtls";
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(server || client ? X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment : X509KeyUsageFlags.KeyEncipherment | X509KeyUsageFlags.DataEncipherment | X509KeyUsageFlags.DigitalSignature, true));
            if (server || client) req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(server ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2") }, false));
            if (sans != null && sans.Count > 0)
            {
                var b = new SubjectAlternativeNameBuilder();
                foreach (var s in sans) { IPAddress ip; if (IPAddress.TryParse(s, out ip)) b.AddIpAddress(ip); else b.AddDnsName(s); }
                req.CertificateExtensions.Add(b.Build());
            }
            req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
        }
        // into Windows' store: the key is kept by Windows for this user, marked exportable only so you can back it up
        static X509Certificate2 Persist(X509Certificate2 withKey, string name)
        {
            var pwb = new byte[18]; using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(pwb); var pw = Convert.ToBase64String(pwb); Array.Clear(pwb, 0, pwb.Length);   /* L-3: a real random password */   /* only for the hand-over to Windows, then gone */
            var pfx = withKey.Export(X509ContentType.Pfx, pw);
            var stored = new X509Certificate2(pfx, pw, X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
            Array.Clear(pfx, 0, pfx.Length);
            stored.FriendlyName = Prefix + Safe(name, 60);
            using (var st = new X509Store(StoreName.My, StoreLocation.CurrentUser)) { st.Open(OpenFlags.ReadWrite); st.Add(stored); }
            return stored;
        }
        static readonly char[] SanSep = { ',', ' ', ';' };
        // 19 Dec (T52-1): what Sans would leave out - a name it can't carry, or past the 30th - is asked about, never dropped quietly
        static string SansProblem(string s)
        {
            var all = (s ?? "").Split(SanSep, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var bad = all.Where(x => !(Games.ValidHost(x) || x.StartsWith("*.", StringComparison.Ordinal) && Games.ValidHost(x.Substring(2)))).ToList();
            if (bad.Count > 0) return "not a name a certificate can carry: " + string.Join(", ", bad.Take(3).Select(b => Safe(b, 40))) + (bad.Count > 3 ? " and " + (bad.Count - 3) + " more" : "") + " - fix or remove " + (bad.Count == 1 ? "it" : "them");
            if (all.Count > 30) return all.Count + " names - a certificate here carries 30 at most";
            return "";
        }
        static List<string> Sans(string s)
        {
            return (s ?? "").Split(SanSep, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => Games.ValidHost(x) || x.StartsWith("*.", StringComparison.Ordinal) && Games.ValidHost(x.Substring(2))).Distinct(StringComparer.OrdinalIgnoreCase).Take(30).ToList();
        }

        // ---------- the tools
        public static List<string[]> MyKeys()
        {
            var rows = new List<string[]>(); var l = Mine(); var ec = EcKeys.All();
            if (EcKeys.Unreadable > 0) rows.Add(R(1, "Key list", EcKeys.Unreadable + " line(s) of the P-384 key list couldn't be read - kept as they are, not shown", "The keys themselves stay in Windows; a backup restored from another PC or a hand edit can do this.", "w"));   /* 19 Dec (T51-1) */
            foreach (var k in ec)
            {
                if (!k.Here)
                {
                    // listed (a portable copy's list travels) but its private key lives on the PC that made it - nothing to do here
                    rows.Add(R(-1, k.Name.ToUpperInvariant(), "made on another PC - its private key is there, not on this one · fingerprint " + EcKeys.Fingerprint(Convert.FromBase64String(k.Pub)), "", "w"));
                    rows.Add(new[] { "3", "Copy public key", "a .adeebokey file to send", "", "w", "key:pub:ec:" + k.KeyName });
                    continue;
                }
                rows.Add(R(-1, k.Name.ToUpperInvariant(), "for files encrypted to you · EC P-384 (opens .adeebo files - AdeeboMeter only) · made " + k.Made.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + " · fingerprint " + EcKeys.Fingerprint(Convert.FromBase64String(k.Pub)), "", "w"));
                rows.Add(new[] { "3", "Copy public key", "a .adeebokey file to send - only AdeeboMeter uses it", "", "w", "key:pub:ec:" + k.KeyName });
                rows.Add(new[] { "3", "Back up private key", "an encrypted .adeebo backup, with a strong recovery passphrase shown once", "", "w", "key:backup:ec:" + k.KeyName });
                rows.Add(new[] { "3", "Delete", "remove it from Windows - asks first", "", "w", "key:del:ec:" + k.KeyName });
            }
            if (l.Count == 0 && ec.Count == 0) rows.Add(R(3, "My keys", "none yet - make one with New key", "Kept by Windows for your account (Current User › Personal). AdeeboMeter never keeps a private key itself.", "w"));
            foreach (var c in l)
            {
                string p = Purpose(c); double days = (c.NotAfter - DateTime.Now).TotalDays;
                rows.Add(R(-1, NameOf(c).ToUpperInvariant(), (p == "server" ? "server certificate" : p == "client" ? "client certificate (mTLS)" : "for files encrypted to you") + " · RSA " + RsaBits(c) + " · " + (c.Subject == c.Issuer ? "self-signed" : "from " + c.GetNameInfo(X509NameType.SimpleName, true)) + " · expires " + c.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + (DateTime.Now < c.NotBefore ? " (NOT VALID YET - from " + c.NotBefore.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + ")" : days < 0 ? " (EXPIRED)" : Limits.CertLv(c.NotBefore, c.NotAfter, DateTime.Now) > 0 ? " (soon)" : ""), "", "w"));   /* 19 Dec (T34-1) */
                rows.Add(new[] { "3", "Copy public key", "a .cer someone needs to encrypt a file for you - copied, and saved in AdeeboMeter's certs folder", "", "w", "key:pub:" + c.Thumbprint });
                rows.Add(new[] { "3", "Back up private key", "a password-protected .pfx for a new PC, with a strong recovery passphrase shown once", "", "w", "key:backup:" + c.Thumbprint });
                rows.Add(new[] { "3", "Delete", "remove it from Windows - asks first", "", "w", "key:del:" + c.Thumbprint });
                c.Dispose();
            }
            return rows;
        }
        // purpose: encrypt (files to you) | server | client
        public static List<string[]> NewKey(string name, string purpose, string type)
        {
            var rows = new List<string[]>(); string n = Safe(name, 60);
            if (n == "") { rows.Add(R(2, "Name", "give the key a name - e.g. Adeeb work", "", "")); return rows; }
            if (Find(n) != null || EcKeys.Find(n) != null) { rows.Add(R(2, "Name", "you already have a key called " + n, "", "")); return rows; }
            string p = (purpose ?? "").Trim().ToLowerInvariant(), ty = (type ?? "").Trim().ToLowerInvariant().Replace("-", "").Replace(" ", "");
            /* 19 Dec (T9-8): a purpose or type it doesn't know is asked about, never guessed into another kind of key */
            if (!(p == "" || p.StartsWith("enc", StringComparison.Ordinal) || p.StartsWith("file", StringComparison.Ordinal) || p.StartsWith("serv", StringComparison.Ordinal) || p.StartsWith("cli", StringComparison.Ordinal) || p == "mtls"))
            { rows.Add(R(2, "Purpose", "\"" + Safe(purpose, 30) + "\" isn't one I know - type files, server or client", "", "")); return rows; }
            if (ty.StartsWith("standard", StringComparison.Ordinal) || ty.StartsWith("rsa", StringComparison.Ordinal)) ty = "";
            else if (ty.StartsWith("p384", StringComparison.Ordinal)) ty = "p384";   /* "P-384 (.adeebo ...)" as the field's hint spells it */
            if (!(ty == "" || ty == "p384" || ty == "ec" || ty == "ecp384" || ty == "strongest"))
            { rows.Add(R(2, "Type", "\"" + Safe(type, 30) + "\" isn't one I make - type RSA or P-384", "", "")); return rows; }
            bool files = !p.StartsWith("serv", StringComparison.Ordinal) && !p.StartsWith("cli", StringComparison.Ordinal) && p != "mtls";
            { string no = files ? "" : KindProblem(ty); if (no != "") { rows.Add(R(2, "Type", no, "", "")); return rows; } }   /* 22 Dec: it made an RSA key and said nothing */
            if (files && (ty == "p384" || ty == "ec" || ty == "ecp384" || ty == "strongest"))
            {
                if (!EcKeys.Available) { rows.Add(R(2, "EC P-384", "this Windows can't make P-384 keys here", "", "w")); return rows; }
                try { var k = EcKeys.Create(n, null); rows.Add(R(0, "Made", n + " · EC P-384 · kept by Windows for your account · fingerprint " + EcKeys.Fingerprint(Convert.FromBase64String(k.Pub)), "Files encrypted to this key are .adeebo files - only AdeeboMeter opens them. Anyone who later gets this private key (or its backup and passphrase) can open every file ever sent to it - keep the backup safe. Next: Copy public key (in My keys) and send the .adeebokey file.", "w")); }
                catch (CryptographicException e) { rows.Add(R(2, "New key", e.Message, "", "w")); }
                return rows;
            } string preset = p.StartsWith("serv", StringComparison.Ordinal) ? "lab" : p.StartsWith("cli", StringComparison.Ordinal) || p == "mtls" ? "mtls" : "encrypt";
            try { using (var c = Create(n, preset, null, 3 * 365)) rows.Add(R(0, "Made", n + " · RSA 3072 · kept by Windows for your account", NextStep(preset), "w")); }
            catch (CryptographicException e) { rows.Add(R(2, "New key", e.Message, "", "w")); }
            return rows;
        }
        internal static string KindProblem(string ty) { return ty == "" ? "" : "P-384 is for files only. A server or client key is made as RSA here - leave the type empty"; }
        internal static string NextStep(string preset) { return preset == "encrypt" ? "Next: Copy public key (in My keys) and send it to anyone who'll encrypt files for you." : "Next: Generate a CSR with this key's name, and send that to your CA."; }
        // CSR: for a saved key, or a new one made now
        public static List<string[]> Csr(string keyName, string names, string subject)
        {
            var rows = new List<string[]>(); var sans = Sans(names); string kn = Safe(keyName, 60);
            { string sp = SansProblem(names); if (sp != "") { rows.Add(R(2, "Names", sp, "", "")); return rows; } }
            if (kn == "") { rows.Add(R(2, "Key", "type a key name - an existing one from My keys, or a new name to make one", "", "")); return rows; }
            if (sans.Count == 0) { rows.Add(R(2, "Names", "type the DNS names and IP addresses the certificate is for - e.g. vpn.example.com, 10.0.0.5", "", "")); return rows; }
            string cn = string.IsNullOrWhiteSpace(subject) ? sans[0] : subject.Trim();
            var key = Find(kn); bool made = false;
            try
            {
                if (key == null) { key = Create(kn, "lab", sans, 30); made = true; }
                using (var rsa = key.GetRSAPrivateKey())
                {
                    if (rsa == null) { rows.Add(R(2, "Key", "\"" + kn + "\" isn't an RSA key - a request is made from an RSA key in My keys", "", "")); return rows; }   /* carry-over (100-bug #172) */
                    var req = new CertificateRequest(Dn(cn), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); Decorate(req, "lab", sans);
                    string pem = Pem("CERTIFICATE REQUEST", req.CreateSigningRequest());
                    string file = Path.Combine(OutDir, Safe(kn, 40).Replace(' ', '-') + ".csr"); SafeFile.WriteText(file, pem);
                    rows.Add(new[] { "0", "CSR ready", Path.GetFileName(file) + " - send it to your CA", "", "m", "show:" + file });
                    rows.Add(new[] { "3", "Copy the CSR text", "for CAs that want it pasted", "", "m", "copy:" + pem });
                    rows.Add(R(3, "For", Dn(cn) + " · names: " + string.Join(", ", sans), made ? "A new key, " + kn + ", was made for it and kept by Windows. When the CA sends the certificate back, use Check certificate and key - it puts the two together." : "The key is " + kn + " from My keys.", "m"));
                }
            }
            catch (CryptographicException e) { rows.Add(R(2, "CSR", e.Message, "", "m")); }
            finally { if (key != null) key.Dispose(); }
            return rows;
        }
        static string Dn(string s)
        {
            s = (s ?? "").Trim(); if (s.IndexOf('=') > 0) { try { return new X500DistinguishedName(s).Name; } catch (CryptographicException) { } }
            return "CN=" + Cn(s);
        }
        static readonly string[][] Presets = { new[] { "https", "Local HTTPS", "397" }, new[] { "lab", "Lab server", "730" }, new[] { "mtls", "mTLS client", "397" } };
        public static List<string[]> SelfSigned(string preset, string names)
        {
            var rows = new List<string[]>(); string p = (preset ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            var pr = Presets.FirstOrDefault(x => x[0] == p || string.Equals(x[1].Replace(" ", ""), p, StringComparison.OrdinalIgnoreCase) || (p.StartsWith("local", StringComparison.Ordinal) && x[0] == "https") || (p.StartsWith("client", StringComparison.Ordinal) && x[0] == "mtls"));
            if (pr == null) { rows.Add(R(2, "Preset", "type Local HTTPS, Lab server or mTLS client", "", "")); return rows; }
            { string sp = SansProblem(names); if (sp != "") { rows.Add(R(2, "Names", sp, "", "")); return rows; } }
            var sans = Sans(names);
            if (pr[0] == "https") { foreach (var x in new[] { "localhost", "127.0.0.1" }) if (!sans.Contains(x)) sans.Add(x); }
            if (sans.Count == 0) { rows.Add(R(2, "Names", pr[0] == "mtls" ? "type a name for this client - e.g. lab-client-01" : "type the names it's for - e.g. lab01.lab, 10.0.0.5", "", "")); return rows; }
            string name = pr[1] + " - " + sans[0]; if (Find(name) != null) name += " " + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
            try
            {
                using (var c = Create(name, pr[0], sans, int.Parse(pr[2], CultureInfo.InvariantCulture)))
                {
                    string file = Path.Combine(OutDir, Safe(sans[0], 40).Replace('*', '_') + "-" + pr[0] + ".cer"); SafeFile.WriteText(file, Pem("CERTIFICATE", c.RawData));
                    rows.Add(R(0, "Made", name + " · valid " + pr[2] + " days · names: " + string.Join(", ", sans), "The certificate and its key are in My keys (kept by Windows).", "w"));
                    rows.Add(new[] { "3", "Certificate for the lab", Path.GetFileName(file) + " - the public part, to copy to the server or client", "", "m", "show:" + file });
                    rows.Add(R(1, "Trust", "not trusted anywhere yet - you decide", "Browsers and clients will warn until you add this certificate to their trusted list. AdeeboMeter never adds anything to Windows' trusted roots - do it only on lab machines, by double-clicking the .cer.", ""));
                }
            }
            catch (CryptographicException e) { rows.Add(R(2, "Self-signed", e.Message, "", "w")); }
            return rows;
        }
        static X509Certificate2 Load(string input)
        {
            // the same rules as every certificate box: pasted text, or a full local path (never \\server\share - Windows would send
            // your sign-in to it), at most 1 MB
            var why = new List<string[]>(); string label; byte[] data = CertTools.Input(input, why, out label);
            if (data == null) throw new CryptographicException(why.Count > 0 ? why[0][2] : "no certificate given");
            string t = Encoding.ASCII.GetString(data); var m = Regex.Match(t, "-----BEGIN CERTIFICATE-----([A-Za-z0-9+/=\\s]+)-----END CERTIFICATE-----");
            var raw = m.Success ? Convert.FromBase64String(Regex.Replace(m.Groups[1].Value, "\\s", "")) : data;
            if (!CertTools.IsCertOnly(raw)) throw new CryptographicException("not a certificate (a .pfx or .p12 holds a private key - give the .cer)");   /* 20 Dec: never imported */
            return new X509Certificate2(raw);
        }
        static int RsaBits(X509Certificate2 c) { try { using (var r = c.GetRSAPublicKey()) return r != null ? r.KeySize : 0; } catch (CryptographicException) { return 0; } }
        static bool SameKey(X509Certificate2 a, X509Certificate2 b) { return a.PublicKey.EncodedKeyValue.RawData.SequenceEqual(b.PublicKey.EncodedKeyValue.RawData); }
        // the certificate your CA sent back: which of My keys it belongs to - and, if you say so, put the two together in Windows
        public static List<string[]> Match(string certIn, string install)
        {
            var rows = new List<string[]>(); X509Certificate2 cert;
            try { cert = Load(certIn); } catch (Exception e) { if (!(e is CryptographicException || e is IOException || e is FormatException || e is UnauthorizedAccessException)) throw; rows.Add(R(2, "Certificate", "couldn't read it - a .cer, .crt or .pem file, or paste the PEM text", "", "")); return rows; }
            using (cert)
            {
                rows.Add(R(3, "Certificate", cert.GetNameInfo(X509NameType.SimpleName, false) + " · from " + cert.GetNameInfo(X509NameType.SimpleName, true) + " · expires " + cert.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture), "", "m"));
                var mine = Mine(); var key = mine.FirstOrDefault(k => SameKey(k, cert));
                if (key == null) { rows.Add(R(2, "Matching key", "none of My keys matches this certificate", "It was made for a different key - from a different CSR, or a key on another PC. If you expected a match, look on the PC that made the CSR; if that key is gone, make a new CSR and ask the CA to issue again.", "m")); foreach (var k in mine) k.Dispose(); return rows; }
                rows.Add(R(0, "Matching key", NameOf(key) + " - this certificate belongs to it", "", "m"));
                if (DateTime.Now < cert.NotBefore) rows.Add(R(2, "Valid from", cert.NotBefore.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy HH:mm"), CultureInfo.CurrentCulture) + " - not valid yet; anything using it now is refused", "", "m"));   /* T34-1 */
                else if (DateTime.Now > cert.NotAfter) rows.Add(R(2, "Expired", cert.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture), "", "m"));
                if (key.Thumbprint == cert.Thumbprint) rows.Add(R(0, "Already together", "this exact certificate is already in My keys", "", "m"));
                else if (string.Equals((install ?? "").Trim(), "yes", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        using (var rsa = key.GetRSAPrivateKey()) using (var both = rsa == null ? null : cert.CopyWithPrivateKey(rsa)) using (var stored = both == null ? null : Persist(both, NameOf(key) + " (" + cert.GetNameInfo(X509NameType.SimpleName, true) + ")"))
                            if (stored == null) rows.Add(R(2, "Put together", "the matching key isn't an RSA key Windows can hand over - nothing was changed", "", "m")); else   /* carry-over (100-bug #172) */
                            rows.Add(R(0, "Put together", "the CA's certificate and your key are now one entry in My keys: " + NameOf(stored), "Use Back up private key on it to get a .pfx for the server.", "m"));
                    }
                    catch (CryptographicException e) { rows.Add(R(2, "Put together", e.Message, "", "m")); }
                }
                else rows.Add(R(3, "Next", "type yes in the second box and run again to put them together in My keys", "", ""));
                foreach (var k in mine) k.Dispose();
            }
            return rows;
        }
        // the certificate you meant to deploy vs what the server actually sends
        public static List<string[]> Live(string certIn, string server)
        {
            var rows = new List<string[]>(); X509Certificate2 want;
            try { want = Load(certIn); } catch (Exception e) { if (!(e is CryptographicException || e is IOException || e is FormatException || e is UnauthorizedAccessException)) throw; rows.Add(R(2, "Certificate", "couldn't read it - a .cer, .crt or .pem file, or paste the PEM text", "", "")); return rows; }
            string sv = (server ?? "").Trim(); Uri su;   /* a pasted URL works too: https://vpn.example.com:8443/ -> vpn.example.com:8443 */
            if (sv.IndexOf("://", StringComparison.Ordinal) > 0 && Uri.TryCreate(sv, UriKind.Absolute, out su) && su.Host != "") sv = (su.HostNameType == UriHostNameType.IPv6 ? "[" + su.Host.Trim('[', ']') + "]" : su.IdnHost) + ":" + su.Port.ToString(CultureInfo.InvariantCulture);
            string h; int port; if (!Lab.Split(sv, 443, out h, out port) || !Games.ValidHost(h)) { want.Dispose(); rows.Add(R(2, "Server", "type the server - e.g. vpn.example.com or 10.0.0.5:8443", "", "")); return rows; }
            var sent = new List<X509Certificate2>(); SslPolicyErrors errs = SslPolicyErrors.None; string hsErr = "";
            try
            {
                using (var tc = Toolkit.Open(h, port, 6000))
                {
                    if (tc == null) { want.Dispose(); rows.Add(R(2, h + ":" + port, "couldn't connect - " + (Toolkit.OpenWhy != "" ? Toolkit.OpenWhy : "no answer in 6 s"), "", "m")); return rows; }
                    using (var ssl = new SslStream(tc.GetStream(), false, (o, c, ch, e) => { errs = e; if (ch != null) foreach (var el in ch.ChainElements) sent.Add(new X509Certificate2(el.Certificate)); else if (c != null) sent.Add(new X509Certificate2(c)); return e == SslPolicyErrors.None; }))
                    {
                        var hs = System.Threading.Tasks.Task.Factory.StartNew(() => ssl.AuthenticateAsClient(h));
                        // carry-over (8502674 review): on a timeout close the socket and let the handshake end before reading what it collected -
                        // otherwise the callback can still be adding certificates while they're read and disposed below
                        if (!hs.Wait(8000)) { hsErr = "the TLS handshake didn't finish in 8 s"; try { tc.Close(); } catch (Exception) { } try { hs.Wait(3000); } catch (AggregateException) { } }
                    }
                }
            }
            catch (Exception e) { if (!(e is SocketException || e is IOException || e is AggregateException || e is System.Security.Authentication.AuthenticationException)) throw; var ie = e is AggregateException && e.InnerException != null ? e.InnerException : e; hsErr = "the TLS handshake failed: " + Draw.Trunc(ie.Message, 90); }
            var why = sent.Count > 0 ? TlsWhy.Read(sent[0], sent.Skip(1).ToList(), errs, h) : new TlsWhy.Found();
            using (want)
            {
                if (sent.Count == 0) { rows.Add(R(2, h + ":" + port, hsErr != "" ? hsErr : "no certificate came back - not a TLS port?", "", "m")); return rows; }
                bool same = sent[0].Thumbprint == want.Thumbprint;
                rows.Add(R(same ? 0 : 2, "The server presents", same ? "exactly this certificate" : "a DIFFERENT certificate: " + sent[0].GetNameInfo(X509NameType.SimpleName, false) + " · from " + sent[0].GetNameInfo(X509NameType.SimpleName, true) + " · expires " + sent[0].NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture),
                    same ? "" : SameKey(sent[0], want) ? "Same key, different certificate - an older or newer copy is still loaded (restart the service, or check which certificate the binding uses)." : "Not even the same key - the new certificate isn't bound to this port yet, or another server answers on this name.", "m"));
                for (int i = 1; i < sent.Count; i++) rows.Add(R(sent[i].NotAfter < DateTime.Now ? 2 : 3, i == sent.Count - 1 && sent[i].Subject == sent[i].Issuer ? "Root (as Windows built the chain)" : "Intermediate (as Windows built the chain)",   /* review 1.1.6 P2 #9: Windows may add these from its own store - not necessarily what the server sent */ sent[i].GetNameInfo(X509NameType.SimpleName, false) + " · expires " + sent[i].NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + (sent[i].NotAfter < DateTime.Now ? " · EXPIRED" : ""), "", "m"));
                if (hsErr != "" && errs == SslPolicyErrors.None && !why.Bad) rows.Add(R(1, "Handshake", hsErr, "The certificate came back, but the connection didn't finish setting up - the server may want a TLS version or cipher Windows won't offer.", ""));   /* carry-over: the handshake's own result */
                rows.Add(R(errs == SslPolicyErrors.None ? 0 : 1, "Windows trusts it", errs == SslPolicyErrors.None ? "yes" : "no - " + (why.Bad ? why.Say : errs.ToString()), why.Do, "m"));
                foreach (var c in sent) c.Dispose();
            }
            return rows;
        }
        // other people's public certificates, to encrypt files for them: add (a .cer and a name) or list
        public static List<string[]> Recipients(string certIn, string name)
        {
            var rows = new List<string[]>(); string n = Safe(name, 40);
            if (!string.IsNullOrWhiteSpace(certIn))
            {
                if (n == "") { rows.Add(R(2, "Name", "type the person's name - you'll pick them by it when you encrypt", "", "")); return rows; }
                if (n.Equals("code", StringComparison.OrdinalIgnoreCase)) { rows.Add(R(2, "Name", "\"code\" means \"share with a code\" when you encrypt - give them another name", "", "")); return rows; }
                var why = new List<string[]>(); string lbl; var raw = CertTools.Input(certIn, why, out lbl);
                if (raw == null) { rows.AddRange(why); return rows; }
                string txt = lbl == "pasted text" ? certIn.Trim().Trim('"') : Encoding.UTF8.GetString(raw); string kn;
                var ecPub = EcKeys.ReadPublic(txt, out kn);
                // a key changing under the same name is how someone else's key slips in: never silently
                string ecFile = Path.Combine(RecipDir, n + ".adeebokey"), cerFile = Path.Combine(RecipDir, n + ".cer");
                if (ecPub != null)
                {
                    // AM-CG-223: a different key under a name that's already saved waits until you confirm its fingerprint -
                    // until then files for this name keep using the key you already had
                    string on; var old = File.Exists(ecFile) ? EcKeys.ReadPublic(SafeFile.ReadText(ecFile), out on) : null;
                    if ((old != null && !old.SequenceEqual(ecPub)) || (old == null && File.Exists(cerFile)))
                    {
                        SafeFile.WriteText(PendFile(n), txt.Trim() + "\r\n");
                        rows.Add(R(1, "Not used yet", n + " already has " + (old != null ? "a P-384 key (" + EcKeys.Fingerprint(old) + ")" : "a standard (RSA) key") + " - the new one (" + EcKeys.Fingerprint(ecPub) + ") waits for you", "Call them and read the new fingerprint together. Only then press Use the new key - until then files for " + n + " keep using the old one.", ""));
                        rows.Add(new[] { "3", "Use the new key", n + " · " + EcKeys.Fingerprint(ecPub), "", "", "recip:keep:" + n });
                        rows.Add(new[] { "3", "Throw it away", "keep the key you had", "", "", "recip:drop:" + n });
                        return rows;
                    }
                    SafeFile.WriteText(ecFile, txt.Trim() + "\r\n"); DropPending(n);
                    rows.Add(R(0, "Saved", n + " · EC P-384 (.adeebo files)", "Check the fingerprint with them by phone once: " + EcKeys.Fingerprint(ecPub), ""));
                }
                else try
                {
                    using (var c = Load(certIn))
                    {
                        if (RsaBits(c) == 0) {   /* 20 Dec: PublicKey.Key throws on an EC certificate in .NET Framework */ rows.Add(R(2, "Certificate", "it needs an RSA key (this one isn't)", "", "")); return rows; }
                        string oldName = null; if (File.Exists(cerFile)) try { using (var oc = Load(cerFile)) if (oc.Thumbprint != c.Thumbprint) oldName = oc.GetNameInfo(X509NameType.SimpleName, false) + " · " + CerPrint(oc); } catch (CryptographicException) { }
                        if (oldName != null)
                        {
                            SafeFile.WriteText(PendFile(n), Pem("CERTIFICATE", c.RawData));
                            rows.Add(R(1, "Not used yet", n + " already has a certificate (" + oldName + ") - the new one (" + CerPrint(c) + ") waits for you", "Call them and read the new fingerprint together. Only then press Use the new key - until then files for " + n + " keep using the old one.", ""));
                            rows.Add(new[] { "3", "Use the new key", n + " · " + CerPrint(c), "", "", "recip:keep:" + n });
                            rows.Add(new[] { "3", "Throw it away", "keep the certificate you had", "", "", "recip:drop:" + n });
                            return rows;
                        }
                        if (File.Exists(ecFile)) rows.Add(R(1, "Two keys", n + " also has a P-384 key - files for " + n + " keep using that one (delete " + n + ".adeebokey to use this certificate)", "", ""));
                        SafeFile.WriteText(cerFile, Pem("CERTIFICATE", c.RawData)); DropPending(n);
                        rows.Add(R(0, "Saved", n + " · " + c.GetNameInfo(X509NameType.SimpleName, false) + " · expires " + c.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture), "Check the fingerprint with them by phone once: SHA-256 " + BitConverter.ToString(Sha(c.RawData)).Replace("-", ":").Substring(0, 23) + "...", ""));
                    }
                }
                catch (Exception e) { if (!(e is CryptographicException || e is IOException || e is FormatException || e is UnauthorizedAccessException)) throw; rows.Add(R(2, "Certificate", "couldn't read it - the .cer they sent you, or paste its text", "", "")); return rows; }
            }
            var files = Directory.GetFiles(RecipDir, "*.cer").Concat(Directory.GetFiles(RecipDir, "*.adeebokey")).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var pf in Directory.GetFiles(RecipDir, "*.pending").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string pn = Path.GetFileNameWithoutExtension(pf), pp = PendPrint(pn); if (pp == null) continue;
                rows.Add(R(1, pn + " - new key waiting", pp + " · not used until you confirm it", "Check this fingerprint with " + pn + " by phone first.", ""));
                rows.Add(new[] { "3", "Use the new key", pn + " · " + pp, "", "", "recip:keep:" + pn });
                rows.Add(new[] { "3", "Throw it away", "keep the key " + pn + " already had", "", "", "recip:drop:" + pn });
            }
            rows.Add(R(-1, "SAVED RECIPIENTS", files.Count == 0 ? "none yet" : files.Count.ToString(CultureInfo.InvariantCulture), "", ""));
            foreach (var f in files.Where(x => x.EndsWith(".adeebokey", StringComparison.OrdinalIgnoreCase))) { string nm; byte[] pb; try { pb = EcKeys.ReadPublic(SafeFile.ReadText(f), out nm); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is FormatException)) throw; rows.Add(R(1, Path.GetFileNameWithoutExtension(f), "couldn't be read - " + e.Message, "", "")); continue; }   /* carry-over (round-2): one bad file is shown, never the whole list lost */
                if (pb != null) rows.Add(R(3, Path.GetFileNameWithoutExtension(f), "EC P-384 · .adeebo files · fingerprint " + EcKeys.Fingerprint(pb), "", "")); else rows.Add(R(1, Path.GetFileNameWithoutExtension(f), "isn't a key this PC can read - skipped", "", "")); }
            foreach (var f in files.Where(x => x.EndsWith(".cer", StringComparison.OrdinalIgnoreCase))) { try { using (var c = Load(f)) rows.Add(R(c.NotAfter < DateTime.Now ? 1 : 3, Path.GetFileNameWithoutExtension(f), c.GetNameInfo(X509NameType.SimpleName, false) + " · expires " + c.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture), "", "")); } catch (CryptographicException) { rows.Add(R(1, Path.GetFileNameWithoutExtension(f), "isn't a certificate this PC can read - skipped", "", "")); } catch (FormatException) { rows.Add(R(1, Path.GetFileNameWithoutExtension(f), "isn't a certificate this PC can read - skipped", "", "")); } catch (IOException e) { rows.Add(R(1, Path.GetFileNameWithoutExtension(f), "couldn't be read - " + e.Message, "", "")); } catch (UnauthorizedAccessException e) { rows.Add(R(1, Path.GetFileNameWithoutExtension(f), "couldn't be read - " + e.Message, "", "")); } }
            return rows;
        }
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "SHA-256 fingerprint for display")]
        static byte[] Sha(byte[] d) { using (var s = SHA256.Create()) return s.ComputeHash(d); }
        static string PendFile(string n) { return Path.Combine(RecipDir, n + ".pending"); }
        public static string CerPrint(X509Certificate2 c) { return "SHA-256 " + BitConverter.ToString(Sha(c.RawData)).Replace("-", ":").Substring(0, 23) + "..."; }
        // the fingerprint of a key that's waiting for confirmation, or null when nothing (readable) waits
        public static string PendPrint(string name)
        {
            string f = PendFile(Safe(name, 40)); if (!File.Exists(f)) return null;
            try
            {
                string txt = SafeFile.ReadText(f), kn; var ec = EcKeys.ReadPublic(txt, out kn); if (ec != null) return "EC P-384 · " + EcKeys.Fingerprint(ec);
                using (var c = Load(f)) return c.GetNameInfo(X509NameType.SimpleName, false) + " · " + CerPrint(c);
            }
            catch (Exception e) { if (!(e is CryptographicException || e is IOException || e is FormatException || e is UnauthorizedAccessException)) throw; return null; }
        }
        // you confirmed the fingerprint: the waiting key replaces the old one
        public static bool ConfirmPending(string name)
        {
            string n = Safe(name, 40), f = PendFile(n); if (!File.Exists(f)) return false;
            string txt = SafeFile.ReadText(f), kn;
            if (EcKeys.ReadPublic(txt, out kn) != null) SafeFile.WriteText(Path.Combine(RecipDir, n + ".adeebokey"), txt);
            else { using (var c = Load(f)) SafeFile.WriteText(Path.Combine(RecipDir, n + ".cer"), Pem("CERTIFICATE", c.RawData)); }
            File.Delete(f); return true;
        }
        public static void DropPending(string name) { try { var f = PendFile(Safe(name, 40)); if (File.Exists(f)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        // which key a name encrypts to, as you'd read it to them on the phone
        public static string UsedPrint(string name)
        {
            var ec = EcRecipient(name); if (ec != null) return "EC P-384 · " + EcKeys.Fingerprint(ec);
            using (var c = Recipient(name)) return c == null ? "" : CerPrint(c);
        }
        // the typed name is a saved name exactly (the file name keeps only letters, digits, space, - _ . @ and 40 characters)
        static bool SavedAs(string name) { string t = (name ?? "").Trim(); return t != "" && string.Equals(Safe(t, 40), t, StringComparison.OrdinalIgnoreCase); }
        public static byte[] EcRecipient(string name)
        {
            if (!SavedAs(name)) return null;   /* hunt 19 T9-3: "A/B" or a 41st letter never lands on another person's key */
            string f = Path.Combine(RecipDir, Safe(name, 40) + ".adeebokey"); if (!File.Exists(f)) return null; string nm;
            return EcKeys.ReadPublic(SafeFile.ReadText(f), out nm);
        }
        public static X509Certificate2 Recipient(string name)
        {
            if (!SavedAs(name)) return null;
            string f = Path.Combine(RecipDir, Safe(name, 40) + ".cer"); if (!File.Exists(f)) return null;
            try { return Load(f); } catch (CryptographicException) { return null; }
        }
        // ---------- key actions (rows in My keys)
        public static List<string[]> PublicKey(string thumb)
        {
            var rows = new List<string[]>(); using (var c = Find(thumb))
            {
                if (c == null) { rows.Add(R(2, "Key", "not found", "", "w")); return rows; }
                string pem = Pem("CERTIFICATE", c.RawData), file = Path.Combine(OutDir, Safe(NameOf(c), 40).Replace(' ', '-') + "-public.cer");
                SafeFile.WriteText(file, pem);
                rows.Add(new[] { "0", "Public key of " + NameOf(c), Path.GetFileName(file) + " - send this file; it's safe to share", "", "w", "show:" + file });
                rows.Add(new[] { "3", "Copy as text", "the same, to paste into an email or chat", "", "w", "copy:" + pem });
            }
            return rows;
        }
        public static List<string[]> Backup(string thumb)
        {
            var rows = new List<string[]>(); using (var c = Find(thumb))
            {
                if (c == null) { rows.Add(R(2, "Key", "not found", "", "w")); return rows; }
                string pass = FileCrypt.NewCode(), file = FileCrypt.FreeName(OutDir, Safe(NameOf(c), 40).Replace(' ', '-') + "-backup.pfx");
                try { var pfx = c.Export(X509ContentType.Pfx, pass); SafeFile.WriteBytes(file, pfx); Array.Clear(pfx, 0, pfx.Length); }
                catch (CryptographicException e) { rows.Add(R(2, "Back up", e.Message + " - this key was made not to leave the PC", "", "w")); return rows; }
                Program.Log("key backup written (" + Path.GetFileName(file) + ")");
                rows.Add(new[] { "0", "Backup", Path.GetFileName(file) + " - copy it somewhere safe (a USB stick, your own cloud)", "Windows locks a .pfx with older, weaker protection than AdeeboMeter's own files, so the long passphrase is what keeps it safe - never store the two together.", "w", "show:" + file });   /* bug-hunt M-2 */
                rows.Add(new[] { "1", "Recovery passphrase", pass, "Save it in your password manager now - AdeeboMeter doesn't keep it. Without it the backup can't be opened, by anyone.", "k", "copy:" + pass });
                rows.Add(R(3, "On a new PC", "double-click the .pfx: Current User · type the passphrase exactly as shown (with the dashes, in capitals) · tick \"Mark this key as exportable\" if you'll ever back it up again · let Windows pick the store", "Then it's in My keys there too. (Check a PFX in the Toolbox only reads a file - it doesn't import it.)", ""));
            }
            return rows;
        }
        public static bool Delete(string thumb)
        {
            using (var st = new X509Store(StoreName.My, StoreLocation.CurrentUser))
            {
                st.Open(OpenFlags.ReadWrite);
                var c = st.Certificates.Cast<X509Certificate2>().FirstOrDefault(x => x.Thumbprint == thumb && (x.FriendlyName ?? "").StartsWith(Prefix, StringComparison.Ordinal));   /* only AdeeboMeter's own keys */
                if (c == null) return false;
                st.Remove(c);
                // the certificate is gone from the store - the private key it pointed to goes too, never left behind orphaned
                try
                {
                    if (c.HasPrivateKey)
                    {
                        var k = c.GetRSAPrivateKey();
                        var cng = k as RSACng; if (cng != null) cng.Key.Delete();
                        var csp = k as RSACryptoServiceProvider; if (csp != null) { csp.PersistKeyInCsp = false; csp.Clear(); }
                        if (k == null)   /* bug-hunt ML-18: an EC certificate's key (ECDSA, kept by CNG) goes too */
                        {
                            var ek = c.GetECDsaPrivateKey() as ECDsaCng; if (ek != null) ek.Key.Delete();
                        }
                    }
                }
                catch (CryptographicException e) { Program.Log("key delete (private key): " + e.Message); }
                Program.Log("key deleted: " + NameOf(c)); c.Reset(); return true;   /* L-9 */
            }
        }
    }
}
