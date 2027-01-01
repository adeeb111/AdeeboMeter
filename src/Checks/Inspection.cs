// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography.X509Certificates;

namespace AdeeboMeter
{
    // Is HTTPS being opened and inspected on the way? Public websites' certificates chain up to a root from Microsoft's
    // public list (the "Third-Party Root Certification Authorities" store). A company proxy or a man-in-the-middle re-signs
    // traffic with its own root, which someone added to this PC's trusted roots by hand or by policy - and which is NOT on
    // Microsoft's public list. A root found only in the machine or user Root store is then matched by thumbprint against
    // Mozilla's list plus Windows' own Microsoft roots - never by name. Read-only: nothing is changed or sent.
    static class Inspection
    {
        // "" = not inspected (or can't tell); otherwise the name of the root that signed it
        public static string InspectedBy(X509Certificate2 leaf) { bool sure; return InspectedBy(leaf, out sure); }
        // 19 Dec (T4-5): sure = false when it couldn't tell (the chain doesn't reach a root this PC trusts, or reading it failed) -
        // a caller that says "not opened on the way" needs sure
        public static string InspectedBy(X509Certificate2 leaf, List<X509Certificate2> sent) { bool sure; return InspectedBy(leaf, sent, out sure); }
        public static string InspectedBy(X509Certificate2 leaf, out bool sure) { return InspectedBy(leaf, new List<X509Certificate2>(), out sure); }
        // sent: the other certificates that came with it, so the walk to the root doesn't need this PC to know the middle one already
        public static string InspectedBy(X509Certificate2 leaf, List<X509Certificate2> sent, out bool sure)
        {
            sure = false;
            try
            {
                /* Walked with this PC's own stores only. Windows' chain builder (X509Chain) would download a missing
                   middle certificate from the address inside the certificate - a request nobody asked for. */
                bool missing, trusted; string missingName;
                var chain = CertChain.Walk(leaf, sent, out missing, out trusted, out missingName);
                if (missing || !trusted || chain.Count == 0) return "";   /* doesn't reach a root this PC trusts: can't tell */
                var root = chain[chain.Count - 1].Cert; sure = true;
                if (OnPublicList(root)) return "";
                return root.GetNameInfo(X509NameType.SimpleName, false);
            }
            catch { return ""; }
        }
        // Windows' own list of every root Microsoft trusts (the Certificate Trust List it downloads with its updates) is kept in
        // the registry, signed by Microsoft: a public root newer than this version's snapshot is found there. Read once.
        static byte[] ctl; static DateTime ctlAt; static readonly object ctlLock = new object();   /* T66-1: an empty read is tried again after 10 min */
        static bool InWindowsList(X509Certificate2 root)
        {
#if LINUX
            return Nix.PublicRoot(root);
#endif
            byte[] tp; try { tp = root.GetCertHash(); } catch (System.Security.Cryptography.CryptographicException) { return false; }
            lock (ctlLock)
            {
                if (ctl == null || (ctl.Length == 0 && Clock.Age(ctlAt).TotalMinutes >= 10))
                {
                    ctl = Array.Empty<byte>(); ctlAt = DateTime.Now;
                    try
                    {
                        using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\SystemCertificates\AuthRoot\AutoUpdate"))
                        { var b = k != null ? k.GetValue("EncodedCtl") as byte[] : null; if (b != null && b.Length < 8 * 1024 * 1024) ctl = b; }
                    }
                    catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is System.IO.IOException)) throw; }
                }
                if (tp.Length != 20 || ctl.Length < 22) return false;
                for (int i = 0; i + 22 <= ctl.Length; i++)   /* each entry: OCTET STRING (04 14) and the 20-byte SHA-1 thumbprint */
                {
                    if (ctl[i] != 0x04 || ctl[i + 1] != 0x14 || ctl[i + 2] != tp[0]) continue;
                    int j = 1; while (j < 20 && ctl[i + 2 + j] == tp[j]) j++;
                    if (j == 20) return true;
                }
                return false;
            }
        }
        // a root everyone's Windows trusts: Mozilla's list or Windows' own, by thumbprint. read = false: Windows' list wasn't there to ask
        internal static bool PublicRoot(X509Certificate2 root, out bool read)
        {
            bool known = IsWellKnown(root) || InWindowsList(root);
#if LINUX
            read = true;
#else
            lock (ctlLock) read = ctl != null && ctl.Length > 0;
#endif
            return known;
        }
        static bool OnPublicList(X509Certificate2 root)
        {
            bool readAny = false;   /* bug-hunt L-266: a store that can't be read doesn't count as "not there" */
            foreach (var loc in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
                try
                {
                    using (var st = new X509Store(StoreName.AuthRoot, loc))
                    {
                        st.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly); readAny = true;
                        // AuthRoot isn't only Microsoft's list: Group Policy's "Third-Party Root CAs" land there too - so the same
                        // thumbprint test as for any other root
                        if (st.Certificates.Cast<X509Certificate2>().Any(c => c.Thumbprint == root.Thumbprint)) return IsWellKnown(root) || InWindowsList(root);
                    }
                }
                catch { }
            // Windows fills the public list on demand, so a root missing from it can also just be "not downloaded yet":
            // only call it inspection when the root sits in the machine's or user's own trusted roots
            foreach (var loc in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
                try
                {
                    using (var st = new X509Store(StoreName.Root, loc))
                    {
                        st.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly); readAny = true;
                        var mine = st.Certificates.Cast<X509Certificate2>().FirstOrDefault(c => c.Thumbprint == root.Thumbprint);
                        if (mine != null) return IsWellKnown(root) || InWindowsList(root);
                    }
                }
                catch { }
            // no store could be read at all: the built-in list decides, never a blind "public"
            if (!readAny) return IsWellKnown(root) || InWindowsList(root);
            return true;
        }
        // the public roots, by SHA-1 thumbprint (Mozilla's root list, the August 2026 ca-certificates release). Only a thumbprint
        // counts: a name (O=DigiCert Inc) is chosen by whoever makes the root, so an interception root can borrow any of them.
        static readonly HashSet<string> Public = new HashSet<string>((
            "010C0695A6981914FFBF5FC6B0B695EA29E912A6 022D0582FA88CE140C0679DE7F1410E945D7A56D 06083F593F15A104A069A46BA903D006B7970991 07E032E020B72C3F192F0628A2593A19A70F069E " +
            "093C61F38B8BDC7D55DF7538020500E125F5C836 0BBEC2272249CB39AADB355C53E38CAE78FFB6FE 0D44DD8C3C8C1A1A58756481E90F2E2AFFB3D26E 0F36385B811A25C39B314E83CAE9346670CC74B4 " +
            "0FF9407618D3D76A4B98F0A8359E0CFD27ACCCED 17F3DE5E9F0F19E98EF61F32266E20C407AE30EE 18523B0D0637E4D63ADF23E498FB5B16FB867448 1B8EEA5796291AC939EAB80A811A7373C0937967 " +
            "1F24C630CDA418EF2069FFAD4FDD5F463A1B69AA 1F5B98F0E3B5F7743CEDE6B0367D32CDF4094167 26F993B4ED3D2827B0B94BA7E9151DA38D92E532 28F97816197AFF182518AA44FEC1A0CE5CB64C8A " +
            "2B8F1B57330DBBA2D07A6C51F70EE90DDAB9AD8E 2D0D5214FF9EAD9924017420476E6C852727F543 2DB070EE7194AF696817DB79CE589FA06B96F787 2F783D255218A74A653971B52CA29C45156FE919 " +
            "3143649BECCE27ECED3A3F0B8F0DE4E891DDEECA 39B46CD5FE8006EBE22F4ABB0833A0AFDBB9DD84 3BF68B09AE2A927BBAE38D3F1195D9E6440C45E2 47BEABC922EAE80E78783462A79F45C254FDE68B " +
            "4812BD923CA8C43906E7306D2796E6A4CF222E7D 490A7574DE870A47FE58EEF6C76BEBC60B124099 4CDD51A3D1F5203214B0C6C532230391C746426D 53A2B04BCA6BD645E6398A8EC40DD2BF77C3A290 " +
            "54D3ACB3BD5756F6859DCEE5C321E2D4AD83D093 55A6723ECBF2ECCDC3237470199D2ABE11E381D1 5773A5615D80B2E6AC3882FC680731AC9FB5925A 58A2D0EC2052815BC1F3F86402244EC28E024B02 " +
            "58E8ABB0361533FB80F79B1B6D29D3FF8D5F00F0 590D2D7D884F402E617EA562321765CF17D894E9 5A8CEF45D7A69859767A8C8B4496B578CF474B1A 5B6E68D0CC15B6A05F1EC15FAE02FC6B2F5D6F74 " +
            "5F3B8CF2F810B37D78B4CEEC1919C37334B9C774 61DB8C2159690390D87C9C128654CF9D3DF4DD07 62FFD99EC0650D03CE7593D2ED3F2D32C9E3E54A 63CFB6C1272B56E4888E1C239AB62E814724C3C7 " +
            "6A92E4A8EE1BEC964537E3295749CD96E3E5D260 6BA0B098E171EF5AADFE4815807710F4BD6F0B28 6F9AD5D5DFE82CEBBE3707EE4F4F52582941D1FE 73A5E64A3BFF8316FF0EDCCC618A906E4EAE4D74 " +
            "743AF0529BD032A0F44A83CDD4BAA97B7C2EC49A 77D30367B5E00C15F60C3861DF7CE13B92464D47 7A1F222D72B2C3198744DB6169E8A64BD70D440E 7E04DE896A3E666D00E687D33FFAD93BE83D349E " +
            "8094640EB5A7A1CA119C1FDDD59F810263A7FBD1 81340ABE4CCDCECCE77DCC8AD457E245A0775DCE 841A69FBF5CD1A2534133DE3F8FCB899D0C914B7 89D483034F9E9A48805F7237D4A9A6EFCB7C1FD1 " +
            "89DF74FE5CF40F4A80F9E3377D54DA91E101318E 8DA7F965EC5EFC37910F1C6E59FDC1CC6A6EDE16 8F6BF2A9274ADA14A0C4F48E6127F9C01E785DD1 925A8F8D2C6D04E0665F596AFF22D863E8256F3F " +
            "93057A8815C64FCE882FFA9116522878BC536417 96C91B0B95B4109842FAD0D82279FE60FAB91683 999A64C37FF47D9FAB95F14769891460EEC4C3C5 9CBB4853F6A4F6D352A4E83252556013F5ADAF65 " +
            "9EBC751042B302F381F4F73062D48FC3A751B2DD 9F5FD91A546DF50C71F0EE7ABD1749988473E239 9F744E9F2B4DBAEC0F312C50B6563B8E2D93C311 9FF1718D92D59AF37D7497B4BC6F84680BBAB666 " +
            "A050EE0F2871F427B2126D6F509625BACC8642AF A14B48D943EE0A0E40904F3CE0A4C09193515D3F A3A1B06F2461234AE336A5C237FCA6FFDDF0D73A A54650C562EA959A1AA7046F1758C729533D03FA " +
            "A55BD8476C8F19F74CF46D6BB6C2798222DF548B A78849DC5D7C758C8CDE399856B3AAD0B2A57135 AD98F9F3E47D753B65D482B3A45217BB6EF5E438 AFE5D244A8D1194230FF479FE2F897BBCD7A8CB4 " +
            "B4D607C2A595BC5BF4674DC9DC6F6F0A007AA535 B51C067CEE2B0C3DF855AB2D92F4FE39D4E70F0E B52E884E40C111FB50C7E24FAC182BBD6815D234 B561EBEAA4DEE4254B691A98A55747C234C7D971 " +
            "B5EC39F3A16637AEC3059457E2BE11BEB7A17F36 B7AB3308D1EA4477BA1480125A6FBDA936490CBB B80E26A9BFD2B23BC0EF46C9BAC7BBF61D0D4141 B999CDD173508AC44705089C8C88FBBEA02B40CD " +
            "BA29416077983FF4F3EFF231053B2EEA6D4D45FD BCB0C19DE9989270193857E98DA7B45D6EEE0148 BDB1B93CD5978D45C6261455F8DB95C75AD153AF C0F896C5A93B01062107DA184248BCE99D88D5EC " +
            "C3197C3924E654AF1BC4AB20957AE2C30E13026A C88344C018AE9FCCF187B78F22D1C5D74584BAE5 CABD2A79A1076A31F21D253635CB039D4329A5E8 CBBA83C8C15A5DF1F9736FCAD7EF2813064A077D " +
            "CF9E876DD3EBFC422697A3B5A37AA076A9062348 CFE970840FE0730F9DF60C7F2C4BEE2046349CBB D1CBCA5DB2D52A7F693B674DE5F05A1D0C957DF0 D3DD483E2BBF4C05E8AF10F5FA7626CFD3DC3092 " +
            "D5EC8D7B4CBA79F4E7E8CB9D6BAE77831003216A D69B561148F01C77C54578C10926DF5B856976AD DAFAF7FA6684EC068F1450BDC7C281A5BCA96457 DD50C0F779B3642E74A2B89D9FD340DDBBF0F24F " +
            "DDFB16CD4931C973A2037D3FC83A4D7D775D05E4 DF3C24F9BFD666761B268073FE06D1CC8D4F82A4 DF717EAA4AD94EC9558499602D48DE5FBCF03A25 E011845E34DEBE8881B99CF61626D1961FC3B931 " +
            "E252FA953FEDDB2460BD6E28F39CCCCF5EB33FDE E2B8294B5584AB6B58C290466CAC3FB8398F8483 E58C1CC4913B38634BE9106EE3AD8E6B9DD9814A EC2C834072AF269510FF0EF203EE3170F6789DCA " +
            "EC503507B215C4956219E2A89A5B42992C4C2C20 EC8A396C40F02EBC4275D49FAB1C1A5B67BED29A EDE571802BC892B95B833CD232683F09CDA01E46 F33E783CACDFF4A2CCAC67556956D7E5163CE1ED " +
            "F373B387065A28848AF2F34ACE192BDDC78E9CAC F42786EB6EB86D88316702FBBA66A45300AA7AA6 F517A24F9A48C6C9F8A200269FDC0F482CAB3089 F6108407D6F8BB67980CC2E244C2EBAE1CEF63BE " +
            "F69CDBB0FCF60213B65232A6A3913F1670DAC3E1 F6B11C1A8338E97BDBB3A8C83324E02D9C7F2666 F700342594886831E434873F70FE86B3869FF06E F9E16DDC0189CFD58245633EC5377DC2EB936F2B " +
            "FB97967CEF8D986306C03BB611F8E01397A298D3"
            + " " + WindowsOwn).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        // roots Windows ships in its own Root store that Mozilla's list doesn't carry - Microsoft's own, used by Windows Update and
        // other Microsoft services: Root Authority, Root Certificate Authority (2001), 2010, 2011, and the ECC Product Root 2018
        const string WindowsOwn = "A43489159A520F0D93D032CCAF37E7FE20A8B419 CDD4EEAE6000AC7F40C3802C171E30148030C072 3B1EFD3A66EA28B16697394703A72CA340A05BD5 8F43288AD272F3103B6FB1428485EA3014C0BCFE 06F1AA330B927B753A40E68CDF22E34BCBEF3352";
        internal static int PublicCount { get { return Public.Count; } }
        internal static bool PublicThumb(string t) { return Public.Contains(t ?? ""); }
        internal static bool IsWellKnown(X509Certificate2 root) { return root.Subject == root.Issuer && Public.Contains(root.Thumbprint ?? ""); }
    }
}
