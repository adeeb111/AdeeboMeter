// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AdeeboMeter
{
    // ================================================================== EC P-384 keys and .adeebo files for a recipient
    // AdeeboMeter's own format (not independently reviewed - AM-CG-233): elliptic-curve Diffie-Hellman on NIST P-384.
    // A one-time sender key per file, but no forward secrecy: whoever later holds the recipient's private key opens every file sent to it.
    //  * The private key is a named key in Windows' own key storage for your account (Microsoft Software Key Storage
    //    Provider, no admin); AdeeboMeter keeps only its name and public half in keys-ec.txt.
    //  * Your public key travels as a small .adeebokey text file; its fingerprint is what you read out to check it.
    //  * A .adeebo file for recipients (format v1, mode 2):
    //      "ADEEBO" 0x01 0x02 | count (1) | per recipient: key id (8) | ephemeral public key length (2) + key | wrapped key (64)
    //      | IV (16) | AES-256-CBC( name length (2) | name | file ) | HMAC-SHA256 (32)
    //    A random 64-byte file key (AES key + HMAC key) is made per file; for each recipient a fresh one-time P-384 key
    //    agrees a secret with their public key, SHA-384(prefix | secret) -> 48 bytes, expanded with SHA-512 to the 64-byte
    //    pad the file key is XORed with (one-time, never reused). The HMAC covers the whole header, so a wrong key or a
    //    changed file is refused (whatever was decrypted on the way is thrown away, never shown or saved).
    static class EcKeys
    {
        public sealed class Key { public string Name = "", KeyName = "", Pub = ""; public DateTime Made;
            // the private key is in this PC's key store (a portable copy carries the list, not the keys made on another PC)
            public bool Here { get { try { return CngKey.Exists(KeyName); } catch (CryptographicException) { return false; } catch (PlatformNotSupportedException) { return false; } } } public string Id { get { return Fingerprint(Convert.FromBase64String(Pub)).Substring(0, 9); } } }
        static string IndexFile { get { return Path.Combine(Program.DataDir, "keys-ec.txt"); } }
        static readonly byte[] Magic2 = { (byte)'A', (byte)'D', (byte)'E', (byte)'E', (byte)'B', (byte)'O', 1, 2 }, Magic3 = { (byte)'A', (byte)'D', (byte)'E', (byte)'E', (byte)'B', (byte)'O', 1, 3 };
        static readonly byte[] Label = Encoding.ASCII.GetBytes("AdeeboMeter ECDH P-384 file key v1");

        public static bool Available
        {
            get { try { using (var k = CngKey.Create(CngAlgorithm.ECDiffieHellmanP384)) return k != null; } catch (Exception e) { if (!(e is CryptographicException || e is PlatformNotSupportedException || e is NotImplementedException || e is TypeLoadException || e is EntryPointNotFoundException || e is DllNotFoundException)) throw; return false; } }
        }
        // SEC-12 (security hunt): the only Windows key names AdeeboMeter makes (Create below) - a planted index line naming another
        // program's key is skipped, so it's never used to decrypt, put in a backup, or deleted
        public static bool OwnKeyName(string n) { return n != null && System.Text.RegularExpressions.Regex.IsMatch(n, "^AdeeboMeter-[0-9a-f]{12}$"); }
        public const int MaxKeys = 100;   /* AM-CG-236: the index holds this many - Create refuses the next one instead of losing it */
        public static List<Key> All()
        {
            var l = new List<Key>(); var odd = new List<string>();
            try
            {
                if (File.Exists(IndexFile))
                    foreach (var line in File.ReadLines(IndexFile).Take(MaxKeys * 2))   /* hunters17: read line by line, never the whole file */
                    {
                        if (line.Trim() == "") continue;
                        var p = line.Split('|'); DateTime t; if (p.Length != 5 || p[0] != "ec" || !DateTime.TryParseExact(p[4], "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) { odd.Add(line); continue; }
                        // a damaged line is left out of the list: the public key must be a whole P-384 key (104 bytes of valid base64)
                        byte[] pub; try { pub = Convert.FromBase64String(p[3]); } catch (FormatException) { odd.Add(line); continue; }
                        if (pub.Length != 104 || p[1].Trim() == "" || p[2].Trim() == "") { odd.Add(line); continue; }
                        if (!OwnKeyName(p[2])) { odd.Add(line); continue; }   /* SEC-12: only our own key store names - never another program's key */
                        l.Add(new Key { Name = p[1], KeyName = p[2], Pub = p[3], Made = t });
                    }
            }
            catch (IOException) { }
            lock (oddLock) oddLines = odd.Take(MaxKeys).ToList();   /* 19 Dec (T51-1): kept and written back as they are - a damaged line never erases the pointer to a key */
            Unreadable = odd.Count;
            return l;
        }
        // a name can come from a key backup someone else made: never a | or a line break in the index
        public static string SafeName(string n) { return Program.Plain(new string((n ?? "").Where(c => c != '|' && !char.IsControl(c)).ToArray())).Trim(); }   /* Plain: no right-to-left override or other format characters */
        static readonly object oddLock = new object(); static List<string> oddLines = new List<string>();
        public static volatile int Unreadable;   /* lines of the index that couldn't be read - My keys says so */
        static void Save(List<Key> l)
        {
            string tmp = Program.TmpFor(IndexFile);   /* written whole, then swapped in: a crash mid-write can't leave half a file */
            List<string> odd; lock (oddLock) odd = oddLines.ToList();
            Program.WriteFlushed(tmp, odd.Concat(l.Select(k => "ec|" + SafeName(k.Name) + "|" + SafeName(k.KeyName) + "|" + k.Pub + "|" + k.Made.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture))), null);
            Program.ReplaceFile(tmp, IndexFile);
        }
        public static Key Find(string q) { return All().FirstOrDefault(k => string.Equals(k.Name, q, StringComparison.OrdinalIgnoreCase) || string.Equals(k.KeyName, q, StringComparison.OrdinalIgnoreCase)); }
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "SHA-256 fingerprint")]
        public static string Fingerprint(byte[] pub)
        {
            using (var s = SHA256.Create()) { var h = s.ComputeHash(pub); var b = string.Join("", h.Take(15).Select(x => x.ToString("X2", CultureInfo.InvariantCulture))); return string.Join("-", Enumerable.Range(0, 6).Select(i => b.Substring(i * 5, 5))); }
        }
        // y² = x³ - 3x + b (mod p) for P-384 (FIPS 186-4 D.1.2.4), x and y below p - the blob is "ECK3", 48, then X and Y big-endian
        static readonly System.Numerics.BigInteger P384 = Big("fffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffeffffffff0000000000000000ffffffff"),
            B384 = Big("b3312fa7e23ee7e4988e056be3f82d19181d9c6efe8141120314088f5013875ac656398d8a2ed19d2a85c8edd3ec2aef");
        static System.Numerics.BigInteger Big(string hex) { return System.Numerics.BigInteger.Parse("0" + hex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture); }
        static System.Numerics.BigInteger Unsigned(byte[] b, int at) { var le = new byte[49]; for (int i = 0; i < 48; i++) le[i] = b[at + 47 - i]; return new System.Numerics.BigInteger(le); }
        internal static bool OnP384(byte[] blob)
        {
            if (blob == null || blob.Length != 104) return false;
            var x = Unsigned(blob, 8); var y = Unsigned(blob, 56); if (x >= P384 || y >= P384 || (x.IsZero && y.IsZero)) return false;
            var right = ((System.Numerics.BigInteger.ModPow(x, 3, P384) - 3 * x + B384) % P384 + P384) % P384;
            return System.Numerics.BigInteger.ModPow(y, 2, P384) == right;
        }
        static byte[] KeyId(byte[] pub) { using (var s = SHA256.Create()) return s.ComputeHash(pub).Take(8).ToArray(); }

        // a new P-384 key, kept by Windows for this user; exportable only so you can back it up
        public static Key Create(string name, byte[] importPrivate)
        {
            if (All().Count >= MaxKeys) throw new CryptographicException("you already have " + MaxKeys + " P-384 keys - delete one you no longer use first");
            string kn = "AdeeboMeter-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            var p = new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.AllowPlaintextExport, KeyCreationOptions = CngKeyCreationOptions.None, KeyUsage = CngKeyUsages.KeyAgreement, Provider = CngProvider.MicrosoftSoftwareKeyStorageProvider };
            if (importPrivate != null) p.Parameters.Add(new CngProperty(CngKeyBlobFormat.EccPrivateBlob.Format, importPrivate, CngPropertyOptions.None));
            using (var k = CngKey.Create(CngAlgorithm.ECDiffieHellmanP384, kn, p))
            {
                string nm = SafeName(name); if (nm.Length > 60) nm = nm.Substring(0, 60); if (nm == "") nm = "restored key";
                var key = new Key { Name = nm, KeyName = kn, Pub = Convert.ToBase64String(k.Export(CngKeyBlobFormat.EccPublicBlob)), Made = DateTime.Now };
                var l = All(); l.Add(key);
                try { Save(l); } catch { try { k.Delete(); } catch (CryptographicException) { } throw; }   /* L-4: no key left behind without its entry */
                return key;
            }
        }
        public static bool Delete(Key key)
        {
            try { if (OwnKeyName(key.KeyName) && CngKey.Exists(key.KeyName)) using (var k = CngKey.Open(key.KeyName)) k.Delete(); } catch (CryptographicException) { }
            var l = All(); int n = l.RemoveAll(x => x.KeyName == key.KeyName); Save(l); return n > 0;
        }
        public static string PublicFile(Key k)
        {
            return "ADEEBOMETER PUBLIC KEY v1\r\nname: " + k.Name + "\r\ntype: EC P-384 (opens .adeebo files)\r\nkey: " + k.Pub + "\r\nfingerprint: " + Fingerprint(Convert.FromBase64String(k.Pub)) + "\r\n";
        }
        // reads a .adeebokey file (or its text): the public key blob, checked to be a P-384 public key
        public static byte[] ReadPublic(string text, out string name)
        {
            name = ""; if (text == null || !text.StartsWith("ADEEBOMETER PUBLIC KEY v1", StringComparison.Ordinal)) return null;
            string b64 = ""; foreach (var line in text.Split('\n')) { var l = line.Trim(); if (l.StartsWith("key: ", StringComparison.Ordinal)) b64 = l.Substring(5).Trim(); else if (l.StartsWith("name: ", StringComparison.Ordinal)) name = l.Substring(6).Trim(); }
            try { var blob = Convert.FromBase64String(b64); if (blob.Length != 104) return null;   /* ECK3 header (8) + X and Y (48 each): anything else isn't a P-384 public key */
                using (var k = CngKey.Import(blob, CngKeyBlobFormat.EccPublicBlob)) return k.Algorithm == CngAlgorithm.ECDiffieHellmanP384 ? blob : null; }
            catch (Exception e) { if (!(e is FormatException || e is CryptographicException)) throw; return null; }
        }
        static byte[] Pad(byte[] secret)
        {
            using (var s = SHA512.Create()) return s.ComputeHash(secret.Concat(Encoding.ASCII.GetBytes("wrap")).ToArray());
        }
        static byte[] Agree(ECDiffieHellmanCng mine, byte[] theirPub, byte[] ephPub, byte[] recipPub)
        {
            mine.KeyDerivationFunction = ECDiffieHellmanKeyDerivationFunction.Hash; mine.HashAlgorithm = CngAlgorithm.Sha384;
            mine.SecretPrepend = Label.Concat(ephPub).Concat(recipPub).ToArray(); mine.SecretAppend = null;
            using (var other = CngKey.Import(theirPub, CngKeyBlobFormat.EccPublicBlob)) return mine.DeriveKeyMaterial(other);
        }

        // ---------- encrypt for P-384 recipients; decrypt with whichever of My keys it was made for
        public static void Encrypt(Stream input, string name, Stream output, IList<byte[]> recipients)
        {
            // the same key twice is one recipient; the header holds 1-20 (what Decrypt accepts)
            recipients = recipients.GroupBy(Convert.ToBase64String).Select(gr => gr.First()).ToList();
            if (recipients.Count < 1 || recipients.Count > 20) throw new CryptographicException("1 to 20 recipients per file - this has " + recipients.Count);
            var fileKey = new byte[64]; var iv = new byte[16]; using (var g = RandomNumberGenerator.Create()) { g.GetBytes(fileKey); g.GetBytes(iv); }
            try
            {
                var head = new List<byte>(Magic2) { (byte)recipients.Count };
                foreach (var rp in recipients)
                {
                    using (var eph = new ECDiffieHellmanCng(384))
                    {
                        var ephPub = eph.Key.Export(CngKeyBlobFormat.EccPublicBlob);
                        var secret = Agree(eph, rp, ephPub, rp); var pad = Pad(secret);
                        head.AddRange(KeyId(rp)); head.Add((byte)(ephPub.Length >> 8)); head.Add((byte)ephPub.Length); head.AddRange(ephPub);
                        head.AddRange(fileKey.Select((b, i) => (byte)(b ^ pad[i])));
                        Array.Clear(secret, 0, secret.Length); Array.Clear(pad, 0, pad.Length);
                    }
                }
                head.AddRange(iv);
                FileCrypt.Seal(input, name, output, head.ToArray(), fileKey.Take(32).ToArray(), fileKey.Skip(32).ToArray(), iv);
            }
            finally { Array.Clear(fileKey, 0, fileKey.Length); }
        }
        public static bool IsMode2(byte[] head8) { return head8.Length >= 8 && head8.Take(8).SequenceEqual(Magic2); }
        public static string Decrypt(Stream input, Stream output, out string keyUsed)
        {
            keyUsed = ""; var mine = All();
            var hb = new List<byte>(); Func<int, byte[]> take = n => { var b = new byte[n]; int got = 0; while (got < n) { int r = input.Read(b, got, n - got); if (r <= 0) throw new CryptographicException("file is cut short"); got += r; } hb.AddRange(b); return b; };
            if (!take(8).SequenceEqual(Magic2)) throw new CryptographicException("not a .adeebo file for recipients");
            int count = take(1)[0]; if (count < 1 || count > 20) throw new CryptographicException("damaged header");
            byte[] fileKey = null;
            for (int i = 0; i < count; i++)
            {
                var id = take(8); var lb = take(2); int el = lb[0] << 8 | lb[1]; if (el != 104) throw new CryptographicException("damaged header");
                var ephPub = take(el); var wrapped = take(64);
                // a one-time key must be a P-384 ECDH public key ("ECK3", 48-byte X and Y) - anything else is a damaged or crafted file
                if (ephPub[0] != 0x45 || ephPub[1] != 0x43 || ephPub[2] != 0x4B || ephPub[3] != 0x33 || ephPub[4] != 48 || ephPub[5] != 0 || ephPub[6] != 0 || ephPub[7] != 0) throw new CryptographicException("damaged header");
                if (!OnP384(ephPub)) throw new CryptographicException("damaged header");   /* bug-hunt ML-17: a point that isn't on the curve is a crafted file (invalid-curve attack) */
                if (fileKey != null) continue;
                // AM-CG-237: every entry for this key is tried - a stale entry whose Windows key is gone doesn't hide a restored copy
                var k = mine.FirstOrDefault(m => KeyId(Convert.FromBase64String(m.Pub)).SequenceEqual(id) && CngKey.Exists(m.KeyName)); if (k == null) continue;
                using (var ck = CngKey.Open(k.KeyName)) using (var dh = new ECDiffieHellmanCng(ck))
                {
                    var secret = Agree(dh, ephPub, ephPub, Convert.FromBase64String(k.Pub)); var pad = Pad(secret);
                    fileKey = wrapped.Select((b, j) => (byte)(b ^ pad[j])).ToArray(); keyUsed = k.Name;
                    Array.Clear(secret, 0, secret.Length); Array.Clear(pad, 0, pad.Length);
                }
            }
            if (fileKey == null) throw new CryptographicException("this file wasn't made for any of your keys");
            var iv = take(16);
            try { return FileCrypt.Open(input, output, hb.ToArray(), fileKey.Take(32).ToArray(), fileKey.Skip(32).ToArray(), iv); }
            finally { Array.Clear(fileKey, 0, fileKey.Length); }
        }

        // ---------- backup: the private key in a .adeebo (mode 3) protected by a recovery passphrase; restore = open it
        public static byte[] BackupBytes(Key k, string passphrase)
        {
            byte[] priv; using (var ck = CngKey.Open(k.KeyName)) priv = ck.Export(CngKeyBlobFormat.EccPrivateBlob);
            try
            {
                var payload = Encoding.UTF8.GetBytes(k.Name).Length.ToString(CultureInfo.InvariantCulture) + "|" + k.Name + "|";
                byte[] body = null;
                try { body = Encoding.UTF8.GetBytes(payload).Concat(priv).ToArray(); using (var o = new MemoryStream()) { FileCrypt.EncryptCode(new MemoryStream(body, false), "key", o, passphrase, FileCrypt.Iterations, Magic3); return o.ToArray(); } }
                finally { if (body != null) Array.Clear(body, 0, body.Length); }   /* AM-CG-243: cleared on every path, not only success */
            }
            finally { Array.Clear(priv, 0, priv.Length); }
        }
        public static bool IsBackup(byte[] head8) { return head8.Length >= 8 && head8.Take(8).SequenceEqual(Magic3); }
        // opens a key backup without touching Windows' key store: its name and the fingerprint you'd compare (AM-CG-239)
        public static string Peek(Stream input, string passphrase, out string fingerprint)
        {
            string name = null; string fp = null;
            Open(input, passphrase, (n, priv) => { name = n; var pub = new byte[104]; Buffer.BlockCopy(priv, 0, pub, 0, 104); pub[3] = 0x33; /* ECK4 private -> ECK3 public, X and Y stay */ fp = Fingerprint(pub); Array.Clear(pub, 0, pub.Length); });
            fingerprint = fp; return name;
        }
        public static Key Restore(Stream input, string passphrase)
        {
            Key made = null;
            Open(input, passphrase, (name, priv) =>
            {
                // AM-CG-240: names compare without case (as Find does): a second copy gets its own name
                var have = new HashSet<string>(All().Select(x => x.Name), StringComparer.OrdinalIgnoreCase); string nm = name;
                for (int i = 1; have.Contains(nm); i++) nm = name + (i == 1 ? " (restored)" : " (restored " + i + ")");
                made = Create(nm, priv);
            });
            return made;
        }
        static void Open(Stream input, string passphrase, Action<string, byte[]> use)
        {
            // a real key backup is under 1 KB: anything much bigger isn't one (and must not be decrypted into memory to find out)
            try { if (input.CanSeek && input.Length > 64 * 1024) throw new CryptographicException("this isn't a key backup (it's far too big)"); } catch (NotSupportedException) { }
            if (!input.CanSeek)
            {   /* L-5: a stream that can't say its length is read up to the cap first */
                var capped = new MemoryStream(); var cb = new byte[8192]; int got;
                while ((got = input.Read(cb, 0, cb.Length)) > 0) { capped.Write(cb, 0, got); if (capped.Length > 64 * 1024) throw new CryptographicException("this isn't a key backup (it's far too big)"); }
                capped.Position = 0; input = capped;
            }
            var o = new MemoryStream(); byte[] body = null, priv = null;
            try
            {
                FileCrypt.DecryptCode(input, o, passphrase, Magic3); body = o.ToArray();
                // the body is untrusted until it parses: "<name length>|<name>|<private key>", nothing else
                int bar = Array.IndexOf(body, (byte)'|'), nlen;
                if (bar <= 0 || bar > 4 || !int.TryParse(Encoding.ASCII.GetString(body, 0, bar), NumberStyles.None, CultureInfo.InvariantCulture, out nlen) || nlen < 0 || nlen > 240 || bar + 1 + nlen + 1 > body.Length || body[bar + 1 + nlen] != (byte)'|')
                    throw new CryptographicException("this key backup is damaged");
                string name = SafeName(Encoding.UTF8.GetString(body, bar + 1, nlen)); priv = body.Skip(bar + 1 + nlen + 1).ToArray();
                if (priv.Length < 104 + 48 || priv[0] != 0x45 || priv[1] != 0x43 || priv[2] != 0x4B || priv[3] != 0x34) throw new CryptographicException("this key backup is damaged");
                use(name, priv);
            }
            finally
            {
                // AM-CG-243: every copy of the private key this method owns is wiped, success or not - the stream's own buffer too
                if (priv != null) Array.Clear(priv, 0, priv.Length); if (body != null) Array.Clear(body, 0, body.Length);
                var gb = o.GetBuffer(); Array.Clear(gb, 0, gb.Length); o.Dispose();
            }
        }
    }
}
