using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AdeeboMeter
{
    // Which country this PC is in, for the maps and the outage list (26 Dec 2026: someone in Bangladesh saw himself in Canada, the UK
    // and Australia). An internet address is a poor witness: providers share and buy address blocks, so the database that lists
    // them can name another country on every look. The clock and Windows' own country setting stay put, so they lead:
    //   the weather place you picked, then Windows' Country or region, then where the address is listed - the first whose clock
    //   is this PC's clock. None fits: the clock's own country when it has only one or two, else "" and no "You" on the map.
    // Nothing is asked online here.
    static class Here
    {
        // Windows time zone = its countries, the main one first ("~" stands for " Standard Time"). From Windows' own zone data (ICU)
        const string Zones =
            "AUS Central~=AU;AUS Eastern~=AU;Afghanistan~=AF;Alaskan~=US;Alberta~=CA;Aleutian~=US;Altai~=RU;Arab~=SA BH KW QA YE;Arabian~=AE OM;Arabic~=IQ;" +
            "Argentina~=AR;Astrakhan~=RU;Atlantic~=CA BM GL;Aus Central W.~=AU;Azerbaijan~=AZ;Azores~=PT GL;Bahia~=BR;Bangladesh~=BD BT;Belarus~=BY;" +
            "Bougainville~=PG;British Columbia~=CA;Canada Central~=CA;Cape Verde~=CV;Caucasus~=AM;Cen. Australia~=AU;Central America~=GT BZ CR EC HN NI SV;" +
            "Central Asia~=KZ IO KG;Central Brazilian~=BR;Central Europe~=HU AL CZ ME RS SI SK;Central European~=PL BA HR MK;Central Pacific~=SB AQ FM NC VU;" +
            "Central~=US CA MX;Central~ (Mexico)=MX;Chatham Islands~=NZ;China~=CN HK MO;Cuba~=CU;E. Africa~=KE AQ DJ ER ET KM MG SO TZ UG YT;E. Australia~=AU;" +
            "E. Europe~=MD;E. South America~=BR;Easter Island~=CL;Eastern~=US BS CA;Eastern~ (Mexico)=MX;Egypt~=EG;Ekaterinburg~=RU;FLE~=UA AX BG EE FI LT LV;" +
            "Fiji~=FJ;GMT~=GB ES FO GG IE IM JE PT;GTB~=RO CY GR;Georgian~=GE;Greenland~=GL;Greenwich~=IS BF CI GH GL GM GN GW LR ML MR SH SL SN TG;Haiti~=HT;" +
            "Hawaiian~=US CK PF;India~=IN;Iran~=IR;Israel~=IL;Jordan~=JO;Kaliningrad~=RU;Kamchatka~=RU;Korea~=KR;Libya~=LY;Line Islands~=KI;Lord Howe~=AU;" +
            "Magadan~=RU;Magallanes~=CL;Manitoba~=CA;Marquesas~=PF;Mauritius~=MU RE SC;Middle East~=LB;Montevideo~=UY;Morocco~=MA EH;Mountain~=US CA MX;" +
            "Mountain~ (Mexico)=MX;Myanmar~=MM CC;N. Central Asia~=RU;Namibia~=NA;Nepal~=NP;New Zealand~=NZ AQ;Newfoundland~=CA;Norfolk~=NF;North Asia East~=RU;" +
            "North Asia~=RU;North Korea~=KP;Omsk~=RU;Pacific SA~=CL;Pacific~=US CA;Pacific~ (Mexico)=MX;Pakistan~=PK;Paraguay~=PY;Qyzylorda~=KZ;" +
            "Romance~=FR BE DK ES;Russia Time Zone 10=RU;Russia Time Zone 11=RU;Russia Time Zone 3=RU;Russian~=RU UA;SA Eastern~=GF AQ BR FK SR;" +
            "SA Pacific~=CO BR CA EC JM KY PA PE;SA Western~=BO AG AI AW BB BL BQ BR CA CW DM DO GD GP GY KN LC MF MQ MS PR SX TT VC VG VI;" +
            "SE Asia~=TH AQ CX ID KH LA VN;Saint Pierre~=PM;Sakhalin~=RU;Samoa~=WS;Sao Tome~=ST;Saratov~=RU;Singapore~=SG BN ID MY PH;" +
            "South Africa~=ZA BI BW CD LS MW MZ RW SZ ZM ZW;South Sudan~=SS;Sri Lanka~=LK;Sudan~=SD;Syria~=SY;Taipei~=TW;Tasmania~=AU;Tocantins~=BR;" +
            "Tokyo~=JP ID PW TL;Tomsk~=RU;Tonga~=TO;Transbaikal~=RU;Turkey~=TR;Turks And Caicos~=TC;US Eastern~=US;US Mountain~=US CA MX;UTC+12=KI MH NR TV UM WF;" +
            "UTC+13=KI TK;UTC-02=BR GS;UTC-08=PN;UTC-09=PF;UTC-11=AS NU UM;Ulaanbaatar~=MN;Venezuela~=VE;Vladivostok~=RU;Volgograd~=RU;W. Australia~=AU;" +
            "W. Central Africa~=NG AO BJ CD CF CG CM DZ GA GQ NE TD TN;W. Europe~=DE AD AT CH GI IT LI LU MC MT NL NO SE SJ SM VA;W. Mongolia~=MN;" +
            "West Asia~=UZ AQ KZ MV TF TJ TM;West Bank~=PS;West Pacific~=PG AQ FM GU MP;Yakutsk~=RU;Yukon~=CA;";
        static readonly Dictionary<string, string[]> zoneCcs = Zones.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(z => z.Split('=')).ToDictionary(z => z[0].Replace("~", " Standard Time"), z => z[1].Split(' '), StringComparer.OrdinalIgnoreCase);
        static readonly object k = new object(); static string wx = "", geo = "", wxFor = null; static DateTime at = DateTime.MinValue;
        static string pickFor = null, picked = "";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetUserDefaultGeoName(StringBuilder name, int count);

        // address: the country your public address is listed in ("" when not known, or behind a VPN)
        public static string Country(string address)
        {
            string w, g; var tz = TimeZoneInfo.Local;
            lock (k)
            {
                string pl = Cfg.WeatherPlace ?? "";
                if (pl != wxFor || (DateTime.UtcNow - at).TotalSeconds > 60 || at > DateTime.UtcNow) { if (pl != wxFor) wx = OfPlace(pl); wxFor = pl; geo = Region(); at = DateTime.UtcNow; }
                w = wx; g = geo; string key = w + "|" + g + "|" + address + "|" + tz.Id;   /* pages ask while painting: worked out once */
                if (key != pickFor) { picked = Pick(w, g, address, tz); pickFor = key; }
                return picked;
            }
        }
        // the place to draw as "You": the listed spot when it is in your country, else your country alone (never another country)
        internal static Online.Place Home(Online.Place listed, string country)
        {
            return country == "" ? new Online.Place() : listed != null && listed.Cc.Equals(country, StringComparison.OrdinalIgnoreCase) ? listed : new Online.Place { Cc = country };
        }
        internal static string Pick(string weather, string region, string address, TimeZoneInfo tz)
        {
            var said = new[] { weather, region, address }.Select(Clean).Where(c => c != "").ToList();
            string[] own; if (tz == null || !zoneCcs.TryGetValue(tz.Id, out own)) return said.FirstOrDefault() ?? "";   /* a clock set to UTC says nothing about the place */
            var fit = said.FirstOrDefault(c => Fits(c, tz)); if (fit != null) return fit;
            return own.Length <= 2 ? own[0] : "";
        }
        // does one of the country's clocks run like this one: the same offset in January and in July
        internal static bool Fits(string cc, TimeZoneInfo tz)
        {
            int y = DateTime.UtcNow.Year; var a = new DateTime(y, 1, 15, 12, 0, 0, DateTimeKind.Utc); var b = new DateTime(y, 7, 15, 12, 0, 0, DateTimeKind.Utc);
            foreach (var z in zoneCcs)
            {
                if (Array.IndexOf(z.Value, cc) < 0) continue;
                if (z.Key.Equals(tz.Id, StringComparison.OrdinalIgnoreCase)) return true;
                try { var o = TimeZoneInfo.FindSystemTimeZoneById(z.Key); if (o.GetUtcOffset(a) == tz.GetUtcOffset(a) && o.GetUtcOffset(b) == tz.GetUtcOffset(b)) return true; }
                catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { } catch (System.Security.SecurityException) { }   /* an older Windows doesn't know the newest zones */
            }
            return false;
        }
        static string Clean(string cc) { cc = (cc ?? "").Trim().ToUpperInvariant(); return cc.Length == 2 && cc.All(c => c >= 'A' && c <= 'Z') ? cc : ""; }
        // Windows' Country or region (Settings > Time & language) - not the format setting beside it: en-US formats are used everywhere
        static string Region()
        {
            try { var sb = new StringBuilder(16); return GetUserDefaultGeoName(sb, sb.Capacity) > 0 ? Clean(sb.ToString()) : ""; }
            catch (EntryPointNotFoundException) { return ""; }   /* before Windows 10 1709 */
        }
        // "45.42;-75.7;Ottawa, Ontario, Canada" -> CA: the last part of the place's name
        internal static string OfPlace(string place)
        {
            var p = (place ?? "").Split(new[] { ';' }, 3); if (p.Length < 3 || p[2].IndexOf(',') < 0) return "";
            string n = p[2].Substring(p[2].LastIndexOf(',') + 1).Trim(); if (n == "") return "";
            foreach (var c in zoneCcs.Values.SelectMany(z => z).Distinct())
                try { var r = new RegionInfo(c); if (n.Equals(r.EnglishName, StringComparison.OrdinalIgnoreCase) || n.Equals(r.NativeName, StringComparison.OrdinalIgnoreCase)) return c; } catch (ArgumentException) { }
            return "";
        }
    }
}
