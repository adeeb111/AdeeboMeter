// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== Languages
    // Each language is one table packed in the exe (knowledge/lang-<code>.txt): the English text, a tab, the translation.
    // L.T(english) returns the translation, or the English when there's none - so a half-done table never breaks a screen,
    // it only leaves English where it isn't translated yet. English is the source; nothing is ever fetched from the internet.
    static class L
    {
        public static readonly string[][] Languages = {
            new[] { "en", "English" }, new[] { "fr", "Français (Canada)" },
            new[] { "es", "Español" }, new[] { "ar", "العربية" }, new[] { "bn", "বাংলা" }, new[] { "zh", "简体中文" }
        };
        public static bool IsRtl { get { return Code == "ar"; } }

        // The first strong letter sets the base direction for a mixed-script label.
        // English fallback and protocol-first text keep their left-to-right order.
        public static bool RunsRtl(string text)
        {
            foreach (char c in text ?? "")
                if (char.IsLetter(c)) return (c >= '\u0600' && c <= '\u08ff');
            return false;
        }
        // 2 Dec (Arabic test: "الحاسوب مشغول هذاrustc يستخدم"): a name put into a right-to-left sentence - an app, an adapter,
        // "Chrome (1.2 GB)" - is wrapped in left-to-right marks (U+200E) so it stays one piece beside the Arabic around it.
        // Not FSI/PDI (U+2068/2069): GDI+ DrawString draws those as boxes (measured: "a"+FSI+PDI+"b" is 3x as wide as "ab");
        // an LRM has no width. Only text with a Latin letter: a bare number already sits right in Arabic, and "94%" stays glued.
        public const string Lrm = "‎";
        public static string Iso(string s)
        {
            if (!IsRtl || string.IsNullOrEmpty(s) || s.StartsWith(Lrm, StringComparison.Ordinal)) return s;
            foreach (char c in s) if (c < '؀' && char.IsLetter(c)) return Lrm + s + Lrm;
            return s;
        }
        // the translated sentence with its pieces filled in, each name kept apart in Arabic (Iso) - the one place headlines go through
        public static string F(string en, params object[] args)
        {
            var a = new object[args == null ? 0 : args.Length];
            for (int i = 0; i < a.Length; i++) { var s = args[i] as string; a[i] = s != null ? Iso(s) : args[i]; }
            return string.Format(T(en), a);
        }
        // an English text kept in a static list and translated where it's drawn (L.T then): a list filled with L.T at start keeps
        // the language it started in after a switch. Returns the English as it is; tools/langcheck.py lists L.N("...") like L.T.
        public static string N(string en) { return en; }
        static Dictionary<string, string> map;   /* null = English */
        public static string Code = "en";
        public static void Use(string code)
        {
            Code = Languages.Any(l => l[0] == code) ? code : "en"; map = null; Lines.LangChanged();   /* the buddy speaks the new language too */
            if (Code == "en") return;
            try { map = Parse(Knowledge.RawText("lang-" + Code)); if (LastBad > 0) Program.Log("language " + Code + ": " + LastBad + " line(s) without a tab skipped"); if (map.Count == 0) { Program.Log("language " + Code + ": the table is empty - English"); map = null; Code = "en"; } }
            catch (Exception e) { if (!Recoverable(e)) throw; Program.Log("language " + Code + ": " + e.Message); Code = "en"; }
        }
        // bug-hunt R2-009: a damaged table (a bad gzip throws InvalidDataException, an IOException) means English, never a crash at start
        static bool Recoverable(Exception e) { return e is InvalidOperationException || e is System.IO.IOException || e is System.IO.InvalidDataException || e is ArgumentException || e is FormatException || e is NotSupportedException; }
        public static List<string> LastDupes = new List<string>(); public static int LastBad;
        public static Dictionary<string, string> Parse(string text)
        {
            // bug-hunt L-315/316: an empty translation is kept (T() still falls back to English, and the self-test can see it), and
            // an English line given twice is noted - the first translation stays
            var d = new Dictionary<string, string>(StringComparer.Ordinal); var dup = new List<string>(); int bad = 0;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r'); if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t'); if (tab <= 0) { bad++; continue; }   /* R2-177: counted, and logged by Use */
                string k = line.Substring(0, tab); if (d.ContainsKey(k)) { dup.Add(k); continue; }
                d[k] = line.Substring(tab + 1);
            }
            LastDupes = dup; LastBad = bad;
            return d;
        }
        // 28 Nov (Adeeb: Bengali stayed on buttons after going back to English): the current language's words -> their English
        // keys, taken just before a switch, so captions made earlier can be put in the new language
        public static Dictionary<string, string> Reverse()
        {
            var r = new Dictionary<string, string>(StringComparer.Ordinal); var m = map; if (m == null) return r;
            string had;   /* two texts, one translation: captions start with a capital, so that one wins ("Ask", never "ask") */
            foreach (var kv in m) if (kv.Value.Trim().Length > 0 && (!r.TryGetValue(kv.Value, out had) || (char.IsLower(had[0]) && char.IsUpper(kv.Key[0])))) r[kv.Value] = kv.Key;
            return r;
        }
        [ThreadStatic] internal static bool English;   /* this thread writes for a command line or an assistant: English whatever the window speaks */
        public static string T(string en)
        {
            var m = map; if (m == null || English || string.IsNullOrEmpty(en)) return en;
            string v; return m.TryGetValue(en, out v) && v.Trim().Length > 0 ? v : en;
        }
        // another language's word, for the picker's preview (that table read once, kept)
        static readonly Dictionary<string, Dictionary<string, string>> others = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        static Dictionary<string, string> Table(string code)
        {
            if (code == "en" || !Languages.Any(l => l[0] == code)) return null;
            lock (others)
            {
                Dictionary<string, string> d; if (others.TryGetValue(code, out d)) return d;
                others.Clear();   /* bug-hunt R2-178: one other table at a time - hovering the picker doesn't pin every language in memory */
                try { d = Parse(Knowledge.RawText("lang-" + code)); } catch (Exception e) { if (!Recoverable(e)) throw; d = new Dictionary<string, string>(); }
                others[code] = d; return d;
            }
        }
        public static string In(string code, string en) { var m = Table(code); string v; return m != null && en != null && m.TryGetValue(en, out v) && v.Trim().Length > 0 ? v : en; }
        // how much of the app is translated - the "#coverage NN" line tools/langcheck.py keeps in the table; -1 when it isn't there
        static readonly Dictionary<string, int> coverage = new Dictionary<string, int>(StringComparer.Ordinal);   /* R2-078: read once per language, not per repaint */
        public static int Coverage(string code)
        {
            if (code == "en") return 100;
            lock (coverage) { int c; if (coverage.TryGetValue(code ?? "", out c)) return c; }
            int r = Coverage1(code); lock (coverage) coverage[code ?? ""] = r; return r;
        }
        static int Coverage1(string code)
        {
            try
            {
                foreach (var line in (Knowledge.RawText("lang-" + code) ?? "").Split('\n'))
                {
                    if (!line.StartsWith("#coverage ", StringComparison.Ordinal)) { if (line.Length > 0 && line[0] != '#') break; continue; }
                    int p; return int.TryParse(line.Substring(10).Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out p) ? Math.Max(0, Math.Min(100, p)) : -1;
                }
            }
            catch (Exception e) { if (!Recoverable(e)) throw; }
            return -1;
        }
        public static int Count { get { var m = map; return m == null ? 0 : m.Count; } }
    }
}
