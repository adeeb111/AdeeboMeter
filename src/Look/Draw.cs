// AdeeboMeter - the type and the measuring every page and window draws with (28 Dec: a file of its own - the Linux window compiles it too)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // All fonts made once; nothing is created per paint (a lesson from topogram).
    static partial class Draw
    {
        // review 1.1.6 P4 #7: "h tt" on a Windows format with no AM/PM (French, German, Arabic) loses morning vs evening -
        // there, use the 24-hour clock instead
        public static string Tt(string f)
        {
            var d = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat;
            if (!string.IsNullOrEmpty(d.AMDesignator) && !string.IsNullOrEmpty(d.PMDesignator)) return f;
            return f.Replace("h:mm tt", "H:mm").Replace("h tt", "H':00'").Replace(" tt", "").Replace("tt", "");
        }
        // Adeeb, 28 Nov: dates and times on screen follow the Windows region (Settings > Time & language > Region), not one
        // fixed style. A display format written either way ("ddd d MMM HH:mm" or "ddd, MMM d h:mm tt") comes out in the
        // region's clock (12 or 24 hours, from its short time) and its order (month first like en-US, day first like en-GB
        // or fr-FR) - year-first regions (Japanese, Chinese, Korean) get their own month-day and year-month-day, the day name
        // after (QA AM-CG-117-005). Machine formats (files, logs, anything parsed back) use InvariantCulture and never come
        // through here. The cache is kept per region and its clock and date patterns (QA AM-CG-117-006: a changed clock in the
        // same region kept the old one); AppCtx clears .NET's copy of the region when Windows says it changed.
        static readonly Dictionary<string, string> locFmt = new Dictionary<string, string>(); static object locCi; static string locSt, locSd;
        static readonly System.Text.RegularExpressions.Regex yFirst = new System.Text.RegularExpressions.Regex(
            @"(?<![dMy])(?:(?:(?<wd>dddd?),? )?(?:(?<m>MMMM?) d(?<y>,? yyyy)?|d (?<m>MMMM?)(?<y> yyyy)?)|(?<my>MMMM? yyyy))(?![dMy])");
        public static string Loc(string f)
        {
            if (string.IsNullOrEmpty(f)) return f;
            var ci = System.Globalization.CultureInfo.CurrentCulture; var d = ci.DateTimeFormat; string r;
            lock (locFmt)
            {
                if (!ReferenceEquals(locCi, ci) || locSt != d.ShortTimePattern || locSd != d.ShortDatePattern) { locFmt.Clear(); locCi = ci; locSt = d.ShortTimePattern; locSd = d.ShortDatePattern; }
                if (locFmt.TryGetValue(f, out r)) return r;
            }
            string st = d.ShortTimePattern ?? "";
            bool h12 = st.Contains("h") && !string.IsNullOrEmpty(d.AMDesignator);
            string s = f;
            if (h12)
            {
                s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![Hh])HH:mm:ss(?! ?tt)", "h:mm:ss tt");
                s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![Hh])HH:mm(?!:| ?tt)", "h:mm tt");
            }
            else
            {
                s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![Hh])h:mm:ss ?tt", "HH:mm:ss");
                s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![Hh])h:mm ?tt", "HH:mm");
                s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![Hh])h ?tt", "HH':00'");
            }
            char first = ' '; foreach (char c in d.ShortDatePattern ?? "") if (c == 'd' || c == 'M' || c == 'y') { first = c; break; }
            Func<string, string, string> sw = (a, b) => System.Text.RegularExpressions.Regex.Replace(s, a, b);
            const string NoM = "(?<!M)", NoD = "(?<!d)";
            if (first == 'M')
            {
                s = sw(NoD + @"dddd d MMMM(?!M)", "dddd, MMMM d");
                s = sw(NoD + @"\bd MMMM yyyy", "MMMM d, yyyy");
                s = sw(NoD + @"ddd d MMM yyyy", "ddd, MMM d, yyyy");
                s = sw(NoD + @"\bd MMM yyyy", "MMM d, yyyy");
                s = sw(NoD + @"ddd d MMM(?!M)", "ddd, MMM d");
                s = sw(NoD + @"\bd MMM(?!M)", "MMM d");
            }
            else if (first == 'y')
            {
                // one pass, so a region's own pattern put in is never matched again (Korean's month-day is "MMMM d'일'")
                string md = d.MonthDayPattern ?? "M/d", ym = d.YearMonthPattern ?? "yyyy/M";
                string ymd = System.Text.RegularExpressions.Regex.Replace(d.LongDatePattern ?? "", @"[\s,]*\bd{3,4}\b[\s,]*", " ").Trim();   /* the day name comes from the format */
                if (ymd.IndexOf('y') < 0 || ymd.IndexOf('d') < 0) ymd = d.ShortDatePattern ?? "yyyy/M/d";
                s = yFirst.Replace(s, m =>
                {
                    if (m.Groups["my"].Success) return ym;
                    string core = m.Groups["y"].Success ? ymd : md, wd = m.Groups["wd"].Value;
                    return wd == "" ? core : core + " (" + wd + ")";
                });
            }
            else if (first == 'd')
            {
                s = sw(@"dddd, MMMM d\b(?!d)", "dddd d MMMM");
                s = sw(NoM + @"MMMM d, yyyy", "d MMMM yyyy");
                s = sw(@"ddd, MMM d, yyyy", "ddd d MMM yyyy");
                s = sw(NoM + @"MMM d, yyyy", "d MMM yyyy");
                s = sw(@"ddd, MMM d\b(?!d)", "ddd d MMM");
                s = sw(NoM + @"MMM d\b(?!d)", "d MMM");
            }
            lock (locFmt) locFmt[f] = s;
            return s;
        }
        // a status dot that doesn't rely on colour alone: a problem carries a bar across it, a "worth a look" a short upright
        // stroke - red / amber / green still tell apart for colour-blind eyes and in high contrast
        public static void LvDot(Graphics g, int lv, float x, float y, float w, float h)
        {
            using (var b = new SolidBrush(Theme.Lv(lv))) g.FillEllipse(b, x, y, w, h);
            if (w < 8 * S || (lv != 1 && lv != 2)) return;
            using (var p = new Pen(Theme.HighContrast ? SystemColors.Window : Color.White, Math.Max(1.5f, w / 6)))
            {
                float cx = x + w / 2, cy = y + h / 2;
                if (lv == 2) g.DrawLine(p, x + w * 0.25f, cy, x + w * 0.75f, cy); else g.DrawLine(p, cx, y + h * 0.25f, cx, y + h * 0.62f);
            }
        }
        public static float S = 1;
        public static float Base = 1;   /* the screen's own scale; the window adds its zoom on top (Cfg.Zoom), the corner widget never does */
        // switch the drawing scale: each scale's fonts are made once and kept, so swapping is instant
        // 5 Dec (Adeeb: Bangla -> English left the text in the wrong type): a set is kept per scale AND per type - the language's
        // script and Settings > Text. Before, the sets were per scale only: the widget (screen scale) and the window (zoom) each
        // kept one, a language change remade only the one in use, and the other could come back in the old language's type.
        static readonly Dictionary<string, Font[]> sets = new Dictionary<string, Font[]>();
        static int K(float s) { return (int)Math.Round(s * 1000); }
        static string SetKey(float s, string fk) { return K(s).ToString(CultureInfo.InvariantCulture) + "|" + fk; }
        static Font[] Grab() { return new[] { fName, fHead, fBody, fBodyB, fMono, fMonoS, fTiny, fPill, fSmall, fBig, fTitle, fInput, fHero, fValue, fCardNum, fZ, fBtn }; }
        static void Put(Font[] a) { fName = a[0]; fHead = a[1]; fBody = a[2]; fBodyB = a[3]; fMono = a[4]; fMonoS = a[5]; fTiny = a[6]; fPill = a[7]; fSmall = a[8]; fBig = a[9]; fTitle = a[10]; fInput = a[11]; fHero = a[12]; fValue = a[13]; fCardNum = a[14]; fZ = a[15]; fBtn = a[16]; }
        public static void Use(float s)
        {
            if (fName == null) { Init(s); return; }
            string fk = FontKey();
            if (K(s) == K(S) && fk == fontKey) return;   /* the usual case: nothing to do */
            if (fontKey != null) sets[SetKey(S, fontKey)] = Grab();   /* what's in use now stays, for a switch back */
            Font[] f; if (sets.TryGetValue(SetKey(s, fk), out f)) { Put(f); S = s; if (fk != fontKey) { PickFamilies(); LogFonts("kept set"); } fontKey = fk; return; }   /* review 5 Dec: UiFam & co follow a kept set too (the newspaper's figures read them) */
            // 1.1.6 PC test: an old set is kept, never disposed - a button made with it still holds one, and a disposed font
            // throws "Parameter is not valid" on its next paint. Zoom steps times the few types keep the sets few.
            fName = null; Init(s); sets[SetKey(s, fontKey)] = Grab(); LogFonts("new set");
        }
        public static float ViewBase = 1;   /* the scale of the screen the window is on (28 Nov: it can differ from the widget's screen) */
        public static float ViewScale { get { return ViewBase * Math.Max(80, Math.Min(175, Cfg.Zoom)) / 100f; } }
        public static Font fName, fHead, fBody, fBodyB, fMono, fMonoS, fTiny, fPill, fSmall, fBig, fTitle, fInput;
        static readonly Bitmap measureBmp = new Bitmap(1, 1);
        static Graphics measureG;
        public static Font fHero, fValue, fCardNum, fZ, fBtn;   /* fBtn: buttons and tabs (Barlow Bold)   // fCardNum: the 26 px number on the Gamer / metric cards; fZ: the sleeping buddy's "z" */
        public static string Fam(params string[] names)
        {
            try
            {
                using (var ifc = new InstalledFontCollection())
                {
                    var have = new HashSet<string>(ifc.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                    foreach (var n in names) if (have.Contains(n)) return n;
                }
            }
            catch (Exception e) { Program.Log("fonts: " + e.Message); }
            return names[names.Length - 1];
        }
        // Barlow (assets\fonts, SIL Open Font License - OFL-Barlow.txt): the same type as the website and the phone app (23 Nov).
        // 24 Nov: one step heavier than the website - Windows draws Barlow thinner than a browser does (Adeeb: "looks thinner on my
        // PC"): Barlow SemiBold for the writing, Barlow Bold for labels and buttons, Barlow Semi Condensed Bold for headings and big
        // numbers. Their digits are the fixed-width ones (remapped when the fonts were made), so live numbers never jitter.
        // Loaded once from the exe into this process only (nothing installed); Arabic and Bengali keep Windows' own faces.
        static System.Drawing.Text.PrivateFontCollection brand;
        public static string UiFam = "Segoe UI", UiSemi = "Segoe UI", UiDisp = "Segoe UI";
        public static FontStyle UiFamStyle = FontStyle.Regular, UiSemiStyle = FontStyle.Bold, UiDispStyle = FontStyle.Bold;
        static void LoadBrand()
        {
            if (brand != null) return;   /* once per process: a zoom change makes new sizes, not new copies of the font files */
            try
            {
                var pfc = LoadSet("Barlow-SemiBold", "Barlow-Bold", "BarlowSemiCondensed-SemiBold", "BarlowSemiCondensed-Bold");
                brand = pfc;
                foreach (var f in pfc.Families)
                {
                    if (f.Name == "Barlow SemiBold") { UiFam = f.Name; UiFamStyle = FontStyle.Regular; }
                    else if (f.Name == "Barlow Bold") { UiSemi = f.Name; UiSemiStyle = FontStyle.Regular; }
                    else if (f.Name == "Barlow Semi Condensed" && f.IsStyleAvailable(FontStyle.Bold)) { UiDisp = f.Name; UiDispStyle = FontStyle.Bold; }
                }
                // one missing weight borrows its neighbour, so the type stays one family
                if (UiSemi == "Segoe UI" && UiFam != "Segoe UI") { UiSemi = UiFam; UiSemiStyle = FontStyle.Bold; }
                if (UiDisp == "Segoe UI" && UiSemi != "Segoe UI") { UiDisp = UiSemi; UiDispStyle = UiSemiStyle; }
                brandFams = new object[] { UiFam, UiFamStyle, UiSemi, UiSemiStyle, UiDisp, UiDispStyle };
            }
            catch (Exception e) { Program.Log("Barlow font: " + e.Message); UiFam = UiSemi = UiDisp = "Segoe UI"; UiFamStyle = FontStyle.Regular; UiSemiStyle = UiDispStyle = FontStyle.Bold; }
        }
        // the fonts in the exe, by name, into this process only
        static System.Drawing.Text.PrivateFontCollection LoadSet(params string[] names)
        {
            var asm = typeof(Draw).Assembly; var pfc = new System.Drawing.Text.PrivateFontCollection();
            foreach (var w in names)
                // R2-080: each font on its own - a damaged one never takes the others with it
                try
                {
                    using (var rs = asm.GetManifestResourceStream("AdeeboMeter.font." + w + ".gz"))
                    {
                        if (rs == null) { Program.Log("font " + w + ": not in the exe"); continue; }
                        byte[] data; using (var gz = new System.IO.Compression.GZipStream(rs, System.IO.Compression.CompressionMode.Decompress)) using (var ms = new MemoryStream()) { gz.CopyTo(ms); data = ms.ToArray(); }
                        IntPtr mem = Marshal.AllocCoTaskMem(data.Length); Marshal.Copy(data, 0, mem, data.Length);   /* kept for the life of the process: GDI+ and GDI read the font from it */
                        pfc.AddMemoryFont(mem, data.Length);
                        uint n; Native.AddFontMemResourceEx(mem, (uint)data.Length, IntPtr.Zero, out n);   /* the same font for GDI (Windows text boxes and labels) */
                    }
                }
                catch (Exception fe) { Program.Log("font " + w + ": " + fe.Message); }   /* GDI+ reports a bad font file as OutOfMemoryException too */
            return pfc;
        }
        // 19 Dec (Adeeb: "not everyone likes our font"): Settings > Text > Easy to read - Atkinson Hyperlegible (Braille Institute,
        // SIL Open Font License), made so every letter and digit looks different from the others. Its digits were remapped to the
        // fixed-width ones, like Barlow's. Loaded only when picked: nobody who keeps Barlow pays for it.
        static System.Drawing.Text.PrivateFontCollection reading; static string readingFam;
        public const string ReadingName = "Atkinson Hyperlegible AM";
        static void LoadReading()
        {
            if (reading != null) return;
            try { reading = LoadSet("AtkinsonHyperlegibleAM-Regular", "AtkinsonHyperlegibleAM-Bold"); foreach (var f in reading.Families) if (f.Name == ReadingName) readingFam = f.Name; if (readingFam == null) Program.Log("reading font: not loaded - Windows' type is used"); }
            catch (Exception e) { Program.Log("reading font: " + e.Message); reading = new System.Drawing.Text.PrivateFontCollection(); }
        }
        // 5 Dec (Adeeb): Settings > Text - "AdeeboMeter" (Barlow, as the website) or "Windows" (Segoe UI). Arabic, Bengali and
        // Chinese always use Windows' faces: Barlow has none of their letters.
        static object[] brandFams; static string winSemi;
        static void PickFamilies()
        {
            if (Cfg.TextFont == "reading")
            {
                LoadReading();
                if (readingFam != null) { UiFam = readingFam; UiFamStyle = FontStyle.Regular; UiSemi = readingFam; UiSemiStyle = FontStyle.Bold; UiDisp = readingFam; UiDispStyle = FontStyle.Bold; return; }
            }
            if (Cfg.TextFont == "brand" && brandFams != null)
            {
                var b = brandFams; UiFam = (string)b[0]; UiFamStyle = (FontStyle)b[1]; UiSemi = (string)b[2]; UiSemiStyle = (FontStyle)b[3]; UiDisp = (string)b[4]; UiDispStyle = (FontStyle)b[5];
                return;
            }
            if (winSemi == null) winSemi = Fam("Segoe UI Semibold", "Segoe UI");   /* once: it lists the installed fonts */
            UiFam = "Segoe UI"; UiFamStyle = FontStyle.Regular;
            UiSemi = winSemi; UiSemiStyle = winSemi == "Segoe UI" ? FontStyle.Bold : FontStyle.Regular;
            UiDisp = "Segoe UI"; UiDispStyle = FontStyle.Bold;
        }
        public static FontFamily UiFamilyName() { return UiFamily(UiFam); }
        // a sample of each Text choice in its own type, for the chips that offer them ("brand", "windows", "reading")
        public static Font FaceFont(string id, float px)
        {
            string fam = null; FontStyle st = FontStyle.Regular;
            if (id == "reading") { LoadReading(); fam = readingFam; }
            else if (id == "brand" && brandFams != null) { fam = (string)brandFams[0]; st = (FontStyle)brandFams[1]; }
            return new Font(UiFamily(fam ?? "Segoe UI"), Px(px), st, GraphicsUnit.Pixel);
        }
        // 19 Dec PC review: an installed family is made once and kept - it was a new FontFamily (never disposed) for every font
        // made, up to three per paint (language sheet, Text chips, welcome card). A Font doesn't dispose the family it was given.
        static readonly Dictionary<string, FontFamily> famCache = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        internal static int FamCacheCount { get { lock (famCache) return famCache.Count; } }
        static FontFamily UiFamily(string name)
        {
            lock (famCache)
            {
                FontFamily c; if (famCache.TryGetValue(name ?? "", out c)) return c;
                /* the bundled ones too: .Families hands out a new array of new FontFamily objects on every call */
                if (brand != null) foreach (var f in brand.Families) if (f.Name == name) { c = f; break; }
                if (c == null && reading != null) foreach (var f in reading.Families) if (f.Name == name) { c = f; break; }
                if (c == null) c = new FontFamily(name);
                if (famCache.Count < 16) famCache[name] = c;   /* a handful of names in practice */
                return c;
            }
        }
        static string bengaliFontFamily;
        static string chineseFontFamily;
        public static string ChineseFontFamily { get { return chineseFontFamily ?? (chineseFontFamily = Fam("Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "Segoe UI")); } }
        // 28 Nov: a face that can draw this text - Chinese, Bengali or Arabic characters (a name, a translated line) get their
        // script's font even where the design asked for Segoe UI or Georgia; GDI+ would otherwise draw empty boxes
        public static string FamFor(string text, string fallback)
        {
            foreach (char c in text ?? "") { if (c >= 0x4E00 && c <= 0x9FFF || c >= 0x3000 && c <= 0x30FF || c >= 0xFF00 && c <= 0xFFEF) return ChineseFontFamily; if (c >= 0x0980 && c <= 0x09FF) return BengaliFontFamily; if (c >= 0x0600 && c <= 0x06FF) return Fam("Segoe UI", "Tahoma"); }
            return fallback;
        }
        public static string LangFamily { get { return L.Code == "bn" ? BengaliFontFamily : L.Code == "zh" ? ChineseFontFamily : "Segoe UI"; } }   /* review 1.1.6 U1 #16: report and freeze card */
        internal static string BengaliFontFamily { get { return bengaliFontFamily ?? (bengaliFontFamily = Fam("Nirmala UI", "Vrinda", "Segoe UI")); } }
        // 24 Nov (Adeeb: "very small fonts still have the pixelated issue"): ClearType grid-fitting snaps each letter to whole
        // pixels, and a size like 11.5 or 13.75 px (half sizes times 125%) leaves the strokes landing between pixels - the small
        // text came out uneven. Every size is now a whole pixel, and nothing goes under 12 px.
        public static float Px(float px) { return Math.Max(12f, (float)Math.Round(px)); }
        static Font Ui(string fam, float px, FontStyle st) { px = Px(px); return L.IsRtl || L.Code == "bn" || L.Code == "zh" ? new Font(LangFamily, px, st, GraphicsUnit.Pixel) : new Font(UiFamily(fam), px, st, GraphicsUnit.Pixel); }
        // the self-test's language pass switches fonts for bn / ar and back: it keeps the set it started with and puts it back
        // the fonts in use now, in a fixed order - a language change swaps controls' fonts from one set to the next (review 5 Dec)
        public static Font[] FontsNow() { return Grab(); }
        sealed class SameFont : IEqualityComparer<Font> { public static readonly SameFont One = new SameFont(); public bool Equals(Font a, Font b) { return ReferenceEquals(a, b); } public int GetHashCode(Font f) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(f); } }
        // 5 Dec (the Bangla -> English font bug, Windows only): one log line per change of font set, so a PC session can see
        // which type was picked for which language and Text choice
        static string lastFontLog = "";
        static void LogFonts(string how)
        {
            string l = "fonts: " + how + " lang=" + L.Code + " text=" + Cfg.TextFont + " key=" + (fontKey ?? "") + " scale=" + S.ToString("0.###", CultureInfo.InvariantCulture) + " body=" + (fBody != null ? fBody.FontFamily.Name + " " + fBody.Size.ToString("0.#", CultureInfo.InvariantCulture) : "-") + " btn=" + (fBtn != null ? fBtn.FontFamily.Name : "-") + " uifam=" + UiFam + " brand=" + (brandFams != null ? "loaded" : "none");
            if (l != lastFontLog) { lastFontLog = l; Program.Log(l); }
        }
        public static object SaveFonts() { return new object[] { Grab(), S, fontKey }; }
        public static void RestoreFonts(object saved) { var o = (object[])saved; Put((Font[])o[0]); S = (float)o[1]; fontKey = (string)o[2]; PickFamilies(); }
        // which script the current fonts are for: "" = Barlow (English, French, Spanish), else the face Arabic, Bengali or Chinese use
        static string fontKey;
        static string FontKey() { return L.IsRtl || L.Code == "bn" || L.Code == "zh" ? LangFamily : Cfg.TextFont == "windows" ? "windows" : Cfg.TextFont == "reading" ? "reading" : ""; }
        // after a language or Text change: the set for this scale and the new type (made once, then kept)
        public static void UseLanguageFonts() { if (fName != null) Use(S); }
        public static void Init(float s)
        {
            if (fName != null) return;
            S = s; LoadBrand(); PickFamilies();
            string mono = Fam("Cascadia Mono", "Consolas"), tb = "Segoe UI";
            // one family, three weights, the same roles as the website: headings and big numbers in Barlow Semi Condensed Bold,
            // labels and buttons in Barlow Bold, the writing in Barlow SemiBold (24 Nov). Barlow is narrower than Inter, so the
            // sizes are half a pixel up to keep the same reading size. Monospace is for code and captures only.
            fName = Ui(UiDisp, 13.5f * S, UiDispStyle);
            fHead = Ui(UiSemi, 14f * S, UiSemiStyle);
            fBody = Ui(UiFam, 13.5f * S, UiFamStyle);
            fBodyB = Ui(UiSemi, 13f * S, UiSemiStyle);
            fSmall = Ui(UiFam, 13f * S, UiFamStyle);
            fMono = new Font(mono, Px(12f * S), FontStyle.Regular, GraphicsUnit.Pixel);
            fMonoS = new Font(mono, Px(11f * S), FontStyle.Regular, GraphicsUnit.Pixel);
            fTiny = Ui(UiSemi, 12f * S, UiSemiStyle);
            fPill = Ui(UiSemi, 11.5f * S, UiSemiStyle);
            fBig = Ui(UiDisp, 21 * S, UiDispStyle);
            fTitle = Ui(UiDisp, 17 * S, UiDispStyle);
            fHero = Ui(UiDisp, 31 * S, UiDispStyle);
            fValue = Ui(UiDisp, 15 * S, UiDispStyle);
            fCardNum = Ui(UiDisp, 27 * S, UiDispStyle); fBtn = Ui(UiSemi, 13f * S, UiSemiStyle); fZ = new Font(tb, 5f * S, FontStyle.Bold, GraphicsUnit.Pixel);
            fInput = Ui(UiFam, 13.5f * S, UiFamStyle);
            fontKey = FontKey();
            lock (measureBmp)   /* 28 Nov: the old one leaked a GDI+ object on every scale change - swapped under the same lock Measure uses */
            {
                var ng = Graphics.FromImage(measureBmp); ng.TextRenderingHint = WindowText; ng.TextContrast = Contrast;   /* measured as the windows draw */
                var old = measureG; measureG = ng; if (old != null) old.Dispose();
            }
        }
        // pages measure the same text on every repaint - remember the answers (cleared when it gets big or the scale changes)
        static readonly Dictionary<string, SizeF> measured = new Dictionary<string, SizeF>(); static readonly Queue<string> measuredOrder = new Queue<string>();
        // 28 Nov (perf): up to 3000 whole paragraphs stayed after the big window closed - only the window uses them
        public static void ClearMeasured() { lock (measureBmp) { measured.Clear(); measuredOrder.Clear(); } }
        public static SizeF Measure(string t, Font f, int width)
        {
            t = t ?? ""; string key = f.Name + "|" + f.Size.ToString("R", CultureInfo.InvariantCulture) + "|" + (int)f.Style + "|" + width.ToString(CultureInfo.InvariantCulture) + "|" + t;   /* the font's own name, size and style (its hash ignores the family) */
            lock (measureBmp)
            {
                SizeF sz; if (measured.TryGetValue(key, out sz)) return sz;
                measureG.TextRenderingHint = WindowText;   /* 19 Dec PC review: measured as drawn - the Easy to read face is drawn without grid-fitting */
                sz = width > 0 ? measureG.MeasureString(t, f, width) : measureG.MeasureString(t, f);
                // bug-hunt L-262: the oldest thousand go when it's full - the rest of the page's text stays measured
                if (measured.Count >= 1000) for (int i = 0; i < 300 && measuredOrder.Count > 0; i++) measured.Remove(measuredOrder.Dequeue());   /* memory hunt 13 Dec: at most 1000 kept (was 3000 - whole paragraphs as keys), the oldest 300 go */
                measured[key] = sz; measuredOrder.Enqueue(key); return sz;
            }
        }
        // the corner widget can be drawn a little bigger (tray menu > Bigger widget): same layout, scaled when drawn, so text stays sharp
        public static float WidgetK { get { return Cfg.BigWidget ? 1.3f : 1f; } }
        static Graphics PrepW(Bitmap b) { var g = Prep(b); g.ScaleTransform(WidgetK, WidgetK); return g; }
        static Graphics Prep(Bitmap b) { var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = ImageText; g.TextContrast = Contrast; g.Clear(Color.Transparent); return g; }
        /* 19 Dec (T1-11): one decimal under 10, chosen after rounding - 9.96 is "10", never "10.0" (the widget's rule, ea74d78b) */
        public static string D1(double v, IFormatProvider c) { return v.ToString(Math.Round(v, 1, MidpointRounding.AwayFromZero) < 10 ? "0.0" : "0", c); }
        public static string Fmt(double v, string f, string unit) { return double.IsNaN(v) ? "-" : v.ToString(f, CultureInfo.CurrentCulture) + unit; }
        // the app's own font has no emoji (an empty box): a text with one is drawn in Windows' emoji font, in one colour (EmojiF), and
        // Plain leaves out skin tones and joined parts, which would be drawn as extra signs. No such font: "(emoji)"
        static readonly System.Text.RegularExpressions.Regex EmojiExtra = new System.Text.RegularExpressions.Regex("\uFE0F|\uD83C[\uDFFB-\uDFFF]|\u200D(?:\uD83C[\uDC00-\uDFFF]|\uD83D[\uDC00-\uDFFF]|\uD83E[\uDC00-\uDFFF]|[\u2600-\u27BF])");
        static FontFamily emojiFam; static bool emojiLooked; static readonly Dictionary<string, Font> emojiFonts = new Dictionary<string, Font>();
        static FontFamily EmojiFam() { if (!emojiLooked) { emojiLooked = true; try { emojiFam = new FontFamily("Segoe UI Emoji"); } catch (ArgumentException) { } } return emojiFam; }
        static bool HasEmoji(string s) { return s != null && (s.IndexOf('\uD83C') >= 0 || s.IndexOf('\uD83D') >= 0 || s.IndexOf('\uD83E') >= 0); }
        public static Font EmojiF(string s, Font f)
        {
            if (!HasEmoji(s) || EmojiFam() == null) return f;
            string key = f.Size.ToString(CultureInfo.InvariantCulture) + "|" + f.Unit + "|" + f.Bold; Font e;
            if (!emojiFonts.TryGetValue(key, out e)) { if (emojiFonts.Count > 12) return f; emojiFonts[key] = e = new Font(EmojiFam(), f.Size, f.Bold ? FontStyle.Bold : FontStyle.Regular, f.Unit); }
            return e;
        }
        static readonly System.Text.RegularExpressions.Regex EmojiRun = new System.Text.RegularExpressions.Regex("(?:\uD83C[\uDC00-\uDFFF]|\uD83D[\uDC00-\uDFFF]|\uD83E[\uDC00-\uDFFF])(?:[\uFE0F\u200D]|\uD83C[\uDC00-\uDFFF]|\uD83D[\uDC00-\uDFFF]|\uD83E[\uDC00-\uDFFF])*");
        public static string Plain(string s) { return s == null ? "" : !HasEmoji(s) ? s : EmojiFam() == null ? EmojiRun.Replace(s, "(emoji)") : EmojiExtra.Replace(s, ""); }
        public static string Trunc(string s, int n)
        {
            if (s == null) return ""; if (s.Length <= n) return s;
            int cut = Math.Max(0, n - 1); if (cut > 0 && char.IsHighSurrogate(s[cut - 1])) cut--;   /* never half an emoji */
            return s.Substring(0, cut) + "…";
        }
        /* 19 Dec (T4-11): under 1 MB in KB (never "0 MB"), and the unit chosen after rounding (never "1024 MB") */
        public static string MemStr(long b)
        {
            double mb = b / 1048576.0;
            if (b < 1048576) return Math.Max(0, Math.Round(b / 1024.0)).ToString("0", CultureInfo.CurrentCulture) + " KB";
            if (Math.Round(mb) >= 1024) return (b / 1073741824.0).ToString("0.0", CultureInfo.CurrentCulture) + " GB";
            return mb.ToString("0", CultureInfo.CurrentCulture) + " MB";
        }
        public static string Word(int l) { return l == 2 ? "Problem" : l == 1 ? "Busy" : "OK"; }
    }
}
