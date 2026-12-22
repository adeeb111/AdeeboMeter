// AdeeboMeter - Signed: is a program on this PC really from the publisher it claims? (WinVerifyTrust + the signer's name)
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdeeboMeter
{
    static class Signed
    {
        // AM-CG-222: a helper found in a folder anyone can write to (Local AppData) is only started when Windows says its
        // signature is valid AND the signer is who we expect - an exe dropped there by something else is refused
        public static bool By(string file, string publisher)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return false;
            try
            {
                if (!Valid(file)) return false;
                using (var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(file)))
                {
                    string o = c.GetNameInfo(X509NameType.SimpleName, false) ?? "";
                    if (o.Equals(publisher, StringComparison.OrdinalIgnoreCase)) return true;
                    /* 19 Dec (T12-13): the O= part read as its own line, never a substring of the whole subject (an escaped comma can't fake it) */
                    foreach (var part in c.SubjectName.Decode(X500DistinguishedNameFlags.UseNewLines).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    { string t = part.Trim(); if (t.StartsWith("O=", StringComparison.OrdinalIgnoreCase) && t.Substring(2).Trim().Trim('"').Equals(publisher, StringComparison.OrdinalIgnoreCase)) return true; }
                    return false;
                }
            }
            catch (Exception e) { if (!(e is CryptographicException || e is IOException || e is UnauthorizedAccessException || e is DllNotFoundException || e is EntryPointNotFoundException)) throw; return false; }
        }
        // who signed a program, when Windows says the signature is valid; "" when it isn't signed or the signature doesn't hold (My apps)
        public static string Name(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return "";
            try { if (!Valid(file)) return CatalogName(file); using (var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(file))) return (c.GetNameInfo(X509NameType.SimpleName, false) ?? "").Trim(); }
            catch (Exception e) { if (!(e is CryptographicException || e is IOException || e is UnauthorizedAccessException || e is DllNotFoundException || e is EntryPointNotFoundException)) throw; return ""; }
        }
        // 21 Dec (Ines: SecurityHealthSystray "no signature in its file"): Windows signs most of its own files in a list (a catalog)
        // instead of in the file. The file's hash is looked up in the lists Windows keeps, and the list's own signature must hold
        static string CatalogName(string file)
        {
            IntPtr adm = IntPtr.Zero, cat = IntPtr.Zero;
            try
            {
                if (!CryptCATAdminAcquireContext2(out adm, IntPtr.Zero, "SHA256", IntPtr.Zero, 0)) return "";
                byte[] h;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    uint n = 0; CryptCATAdminCalcHashFromFileHandle2(adm, fs.SafeFileHandle, ref n, null, 0); if (n == 0 || n > 128) return "";
                    h = new byte[n]; if (!CryptCATAdminCalcHashFromFileHandle2(adm, fs.SafeFileHandle, ref n, h, 0)) return "";
                }
                IntPtr prev = IntPtr.Zero; cat = CryptCATAdminEnumCatalogFromHash(adm, h, (uint)h.Length, 0, ref prev); if (cat == IntPtr.Zero) return "";
                var ci = new CATALOG_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(CATALOG_INFO)) }; if (!CryptCATCatalogInfoFromContext(cat, ref ci, 0) || !Valid(ci.wszCatalogFile)) return "";
                using (var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(ci.wszCatalogFile))) return (c.GetNameInfo(X509NameType.SimpleName, false) ?? "").Trim();
            }
            finally { if (cat != IntPtr.Zero) CryptCATAdminReleaseCatalogContext(adm, cat, 0); if (adm != IntPtr.Zero) CryptCATAdminReleaseContext(adm, 0); }
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CATALOG_INFO { public uint cbStruct; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string wszCatalogFile; }
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool CryptCATAdminAcquireContext2(out IntPtr adm, IntPtr subsystem, string algorithm, IntPtr policy, uint flags);
        [DllImport("wintrust.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr adm, Microsoft.Win32.SafeHandles.SafeFileHandle file, ref uint size, byte[] hash, uint flags);
        [DllImport("wintrust.dll", SetLastError = true)] static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr adm, byte[] hash, uint size, uint flags, ref IntPtr prev);
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool CryptCATCatalogInfoFromContext(IntPtr cat, ref CATALOG_INFO info, uint flags);
        [DllImport("wintrust.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool CryptCATAdminReleaseCatalogContext(IntPtr adm, IntPtr cat, uint flags);
        [DllImport("wintrust.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool CryptCATAdminReleaseContext(IntPtr adm, uint flags);
        // 19 Dec (T12-13): a revoked signer is refused. Revocation is asked from what Windows has cached (no network wait); when
        // Windows can't tell (offline, no list), the signature alone decides as before - only "revoked" is a no
        static bool Valid(string file)
        {
            int r = Verify(file, 1 /* WTD_REVOKE_WHOLECHAIN */, 0x1000 | 0x80 /* cache only, root left out */);
            if (r == 0) return true;
            if (r == unchecked((int)0x80092010) /* CRYPT_E_REVOKED */) return false;
            if (r == unchecked((int)0x80092012) || r == unchecked((int)0x80092013) || r == unchecked((int)0x800B010E)) return Verify(file, 0, 0x1000) == 0;   /* revocation unknown */
            return false;
        }
        static int Verify(string file, uint revoke, uint flags)
        {
            var fi = new FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(FILE_INFO)), pcwszFilePath = file };
            IntPtr pf = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FILE_INFO)));
            try
            {
                Marshal.StructureToPtr(fi, pf, false);
                var td = new TRUST_DATA { cbStruct = (uint)Marshal.SizeOf(typeof(TRUST_DATA)), dwUIChoice = 2 /* none */, fdwRevocationChecks = revoke, dwUnionChoice = 1 /* file */, pFile = pf, dwStateAction = 0, dwProvFlags = flags };
                Guid act = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");   /* WINTRUST_ACTION_GENERIC_VERIFY_V2 */
                return WinVerifyTrust(new IntPtr(-1), ref act, ref td);
            }
            finally { Marshal.DestroyStructure(pf, typeof(FILE_INFO)); Marshal.FreeHGlobal(pf); }   /* 20 Dec: the file name's copy too (StructureToPtr made it) - one leaked per file checked */
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FILE_INFO { public uint cbStruct; [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        struct TRUST_DATA { public uint cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice; public IntPtr pFile; public uint dwStateAction; public IntPtr hWVTStateData, pwszURLReference; public uint dwProvFlags, dwUIContext; public IntPtr pSignatureSettings; }
        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TRUST_DATA data);   /* 21 Dec PC test: "[MarshalAs(LPStruct)] ref Guid" passed a pointer to a pointer - Windows answered TRUST_E_PROVIDER_UNKNOWN for every file, so Edge, Teams and every signed program read "no signature" */
    }
}
