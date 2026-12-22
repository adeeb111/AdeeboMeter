// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // awk for Terminal (shell scrutiny #28/#29/#74): a small, honest awk - BEGIN and END run once, patterns (/re/, comparisons,
    // && || !), expressions with concatenation and arithmetic, fields ($1, $NF, $(i+1), assignable), variables, arrays
    // (count[$1]++ ... for (k in count)), if / while / for, next / exit / break / continue, print and printf, and the usual
    // functions: length substr index split tolower toupper sprintf int sqrt sub gsub match. FS " " (the default) splits on runs of
    // whitespace, one other character splits on it, anything longer is a regular expression. What it doesn't know it says so.
    sealed class ShellAwk
    {
        public Action<string> Out; public Func<bool> Cancelled;
        // QA 21 Dec round 4: values are typed, as POSIX awk's - a number stays a number until it's printed (with OFMT) or
        // joined (with CONVFMT), a "string" written in the program stays a string through assignments, input that looks like a
        // number (fields, split, -v) is a strnum, and an unset variable is both "" and 0
        struct V { public string S; public double D; public byte T; }
        const byte TU = 0, TN = 1, TS = 2, TSN = 3;   /* uninitialised, number, string, strnum */
        static V Vn(double d) { V v; v.S = null; v.D = d; v.T = TN; return v; }
        static V Vs(string s) { V v; v.S = s ?? ""; v.D = 0; v.T = TS; return v; }
        static readonly V VU = default(V);
        static readonly Regex StrNumRx = new Regex(@"^[ \t\n\r\f\v]*([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)[ \t\n\r\f\v]*$", RegexOptions.CultureInvariant);
        static V Vi(string s)
        {
            s = s ?? ""; V v; v.S = s; v.D = 0; v.T = TS; double d;
            if (s.Length > 0 && s.Length < 400) { var m = StrNumRx.Match(s); if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) { v.D = d; v.T = TSN; } }
            return v;
        }
        double N(V v) { return v.T == TN || v.T == TSN ? v.D : v.T == TU ? 0 : Num(v.S); }
        string S(V v) { return v.T == TN ? NumStr(v.D, "CONVFMT") : v.S ?? ""; }
        string OutS(V v) { return v.T == TN ? NumStr(v.D, "OFMT") : v.S ?? ""; }
        static bool True(V v) { return v.T == TN || v.T == TSN ? v.D != 0 : v.T == TS && v.S != ""; }
        static bool Numish(V v) { return v.T != TS; }
        bool inNum;
        string NumStr(double d, string which)
        {
            if (double.IsNaN(d)) return "nan"; if (double.IsInfinity(d)) return d > 0 ? "inf" : "-inf";
            if (d == Math.Floor(d) && Math.Abs(d) < 1e16) return ((long)d).ToString(CultureInfo.InvariantCulture);   /* hunters17 shell L13: whole numbers print whole, as gawk */
            if (d == Math.Floor(d) && Math.Abs(d) < 1e30) return d.ToString("F0", CultureInfo.InvariantCulture);
            if (inNum) return CFloat(d, 'g', 6);
            inNum = true;
            try { string fmt = S(Var(which)); return fmt == "%.6g" ? CFloat(d, 'g', 6) : Printf(new List<V> { Vs(fmt), Vn(d) }); }
            finally { inNum = false; }
        }

        readonly Dictionary<string, V> vars = new Dictionary<string, V>(StringComparer.Ordinal);
        readonly Dictionary<string, Dictionary<string, V>> arrs = new Dictionary<string, Dictionary<string, V>>(StringComparer.Ordinal);
        List<string> f = new List<string> { "" }; long nr, fnr; long steps;
        internal bool BeginOnly { get { return rules.Count == 0 && ends.Count == 0; } }   /* test6: awk 'BEGIN{...}' reads nothing (POSIX), so it never asks for input */
        readonly List<Action> begins = new List<Action>(), ends = new List<Action>(); readonly List<KeyValuePair<Func<bool>, Action>> rules = new List<KeyValuePair<Func<bool>, Action>>();
        sealed class Next : Exception { } sealed class NextFile : Exception { } sealed class Exit : Exception { public int Code; } sealed class Brk : Exception { } sealed class Cont : Exception { }
        // an assignable place - a variable, an array element or a field. Key is worked out once per use, so b[a++]++ and
        // $(i++) += 2 run a++ / i++ once (QA 21 Dec round 4)
        struct LK { public string S; public int I; }
        sealed class LV { public Func<LK> Key; public Func<LK, V> Get; public Action<LK, V> Set; }
        static Func<V> Reader(LV lv) { return () => lv.Get(lv.Key()); }
        static readonly Func<LK> NoKey = () => default(LK);

        public ShellAwk(string program, string fs, IEnumerable<KeyValuePair<string, string>> pre)
        {
            vars["FS"] = Vs(fs ?? " "); vars["OFS"] = Vs(" "); vars["ORS"] = Vs("\n"); vars["SUBSEP"] = Vs("\u001c"); vars["CONVFMT"] = Vs("%.6g"); vars["OFMT"] = Vs("%.6g");
            foreach (var kv in pre) vars[kv.Key] = Vi(kv.Value);   /* -v name=value is input: a strnum */
            toks = Lex(program);
            /* records are lines here: another RS was taken and changed nothing */
            for (int i = 0; i + 1 < toks.Count; i++) if (toks[i].K == K.Id && toks[i].S == "RS" && toks[i + 1].K == K.Op && toks[i + 1].S == "=" && !(i + 2 < toks.Count && toks[i + 2].K == K.Str && toks[i + 2].S == "\n")) throw new FormatException("RS can't be changed here - a record is a line (tr ';' '\\n' | awk ... splits at something else)");
            if (vars.ContainsKey("RS") && !pre.All(z => z.Key != "RS" || z.Value == "\n")) throw new FormatException("RS can't be changed here - a record is a line (tr ';' '\\n' | awk ... splits at something else)");
            Program();
        }
        // runs the program over the lines; the exit code
        public int Run(IEnumerable<string> lines) { return Run(new[] { new KeyValuePair<string, IEnumerable<string>>("", lines) }); }
        // file by file: FNR starts again and FILENAME is its name; NR runs on (a finding of the shell fix check)
        bool inEnd;
        public int Run(IEnumerable<KeyValuePair<string, IEnumerable<string>>> inputs)
        {
            try
            {
                try { foreach (var b in begins) b(); } catch (Next) { throw new FormatException("next can't be used in BEGIN"); } catch (NextFile) { throw new FormatException("nextfile can't be used in BEGIN"); }
                if (rules.Count > 0 || ends.Count > 0)
                    foreach (var inp in inputs)
                    {
                        vars["FILENAME"] = Vs(inp.Key); fnr = 0;
                        try
                        {
                            foreach (var line in inp.Value)
                            {
                                nr++; fnr++; SetRecord(line);
                                if ((nr & 0x3FF) == 0) Watch(nr);   /* QA 29 Nov: Ctrl+C and the memory guard on every 1024th line, even when no rule loops or prints */
                                try { foreach (var r in rules) if (r.Key == null || r.Key()) r.Value(); }
                                catch (Next) { }
                            }
                        }
                        catch (NextFile) { }
                    }
                inEnd = true;
                try { foreach (var e in ends) e(); } catch (Next) { throw new FormatException("next can't be used in END"); } catch (NextFile) { throw new FormatException("nextfile can't be used in END"); }
                return 0;
            }
            // exit in BEGIN or a rule runs END once; exit inside END stops there (hunt-5: END used to run a second time)
            catch (Exit x) { if (!inEnd && x.Code != 130) { inEnd = true; try { foreach (var e in ends) e(); } catch (Exit x2) { return x2.Code; } catch (Next) { } } return x.Code; }
            catch (Brk) { throw new FormatException("break outside a loop"); }
            catch (Cont) { throw new FormatException("continue outside a loop"); }
        }
        void Tick() { if (++steps > 20000000) throw new FormatException("stopped after 20 million steps (an endless loop?)"); if ((steps & 0xFFFF) == 0) Watch(steps); }
        void Watch(long n)
        {
            if (Cancelled != null && Cancelled()) throw new Exit { Code = 130 };
            if ((n & 0xFFFF) == 0 && GC.GetTotalMemory(false) > 200L * 1048576) throw new FormatException("the arrays hold over 200 MB - stopped to keep AdeeboMeter light (count fewer keys, or narrow the input with grep first)");
        }
        // QA 29 Nov: the parser nests at most 100 deep - ( ! - $ if while for ?: and a=b=c (a StackOverflowException can't be caught)
        int depth;
        void Deep() { if (++depth > 100) throw new FormatException("nested more than 100 deep"); }

        // ---------- regular expressions: POSIX classes translated, leftmost-longest matches, built once (FS, split, match, sub, gsub)
        sealed class ARx
        {
            public Regex R; public string Tr; public bool Alt; readonly Dictionary<int, Regex> atLeast = new Dictionary<int, Regex>();
            /* a match at the start position at least n characters long (\G is not within n - 1 characters back - a bounded look) */
            public Regex AtLeast(int n) { Regex r; if (atLeast.TryGetValue(n, out r)) return r; if (atLeast.Count > 32) atLeast.Clear(); return atLeast[n] = new Regex(@"\G(?:" + Tr + @")(?<!\G[\s\S]{0," + (n - 1).ToString(CultureInfo.InvariantCulture) + "})", RegexOptions.None, TimeSpan.FromSeconds(2)); }
        }
        readonly Dictionary<string, ARx> rxs = new Dictionary<string, ARx>(StringComparer.Ordinal);
        ARx Rx(string s) { ARx r; if (rxs.TryGetValue(s, out r)) return r; if (rxs.Count > 64) rxs.Clear(); return rxs[s] = MkRx(s); }
        static ARx MkRx(string s)
        {
            string tr = AwkRe(s);
            try { return new ARx { R = new Regex(tr, RegexOptions.None, TimeSpan.FromSeconds(2)), Tr = tr, Alt = HasAlt(s) }; }
            catch (ArgumentException e) { throw new FormatException("a pattern isn't valid - " + e.Message); }
        }
        static readonly Dictionary<string, string> PosixCls = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "alpha", "a-zA-Z" }, { "digit", "0-9" }, { "alnum", "a-zA-Z0-9" }, { "upper", "A-Z" }, { "lower", "a-z" }, { "space", @" \t\n\r\f\v" }, { "blank", @" \t" },
            { "punct", @"!-/:-@\[-`{-~" }, { "xdigit", "0-9A-Fa-f" }, { "cntrl", @"\x00-\x1f\x7f" }, { "print", @"\x20-\x7e" }, { "graph", @"\x21-\x7e" }
        };
        // [[:alpha:]] and the rest become .NET ranges; a [ inside brackets is a plain [ (.NET would read -[...] as subtraction)
        static string AwkRe(string s)
        {
            if (s.IndexOf('[') < 0) return s;
            var sb = new StringBuilder(); int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length) { sb.Append(c).Append(s[i + 1]); i += 2; continue; }
                if (c != '[') { sb.Append(c); i++; continue; }
                sb.Append('['); i++;
                if (i < s.Length && s[i] == '^') { sb.Append('^'); i++; }
                if (i < s.Length && s[i] == ']') { sb.Append(@"\]"); i++; }
                while (i < s.Length)
                {
                    c = s[i];
                    if (c == ']') { sb.Append(']'); i++; break; }
                    if (c == '\\' && i + 1 < s.Length) { sb.Append(c).Append(s[i + 1]); i += 2; continue; }
                    if (c == '[' && i + 1 < s.Length && (s[i + 1] == ':' || s[i + 1] == '=' || s[i + 1] == '.'))
                    {
                        if (s[i + 1] != ':') throw new FormatException("[= =] and [. .] in a pattern aren't supported here");
                        int e = s.IndexOf(":]", i + 2, StringComparison.Ordinal); string cls;
                        if (e < 0) throw new FormatException("a [: class isn't closed in the pattern");
                        string name = s.Substring(i + 2, e - i - 2);
                        if (!PosixCls.TryGetValue(name, out cls)) throw new FormatException("[:" + name + ":] isn't a character class");
                        sb.Append(cls); i = e + 2; continue;
                    }
                    if (c == '[') { sb.Append(@"\["); i++; continue; }
                    sb.Append(c); i++;
                }
            }
            return sb.ToString();
        }
        static bool HasAlt(string s)
        {
            bool br = false;
            for (int i = 0; i < s.Length; i++) { char c = s[i]; if (c == '\\') { i++; continue; } if (br) { if (c == ']') br = false; continue; } if (c == '[') { br = true; if (i + 1 < s.Length && s[i + 1] == '^') i++; if (i + 1 < s.Length && s[i + 1] == ']') i++; continue; } if (c == '|') return true; }
            return false;
        }
        // POSIX: the leftmost match, and of those the longest. .NET takes the first alternative that fits, so with a | in the
        // pattern it asks again for a match at the same place at least one character longer, until there is none (each ask is a step)
        bool Find(ARx a, string s, int start, out int idx, out int len)
        {
            idx = -1; len = 0; if (start > s.Length) return false;
            var m = a.R.Match(s, start); if (!m.Success) return false;
            idx = m.Index; len = m.Length;
            if (!a.Alt) return true;
            while (idx + len < s.Length)
            {
                Tick(); var m2 = a.AtLeast(len + 1).Match(s, idx);
                if (!m2.Success || m2.Length <= len) break;
                len = m2.Length;
            }
            return true;
        }
        // sub / gsub: no empty match right after a match (gsub(/.*/, "X") on "abc" is "X", as POSIX)
        string Replace(ARx a, string s, string rep, bool all, out int n)
        {
            n = 0; var sb = new StringBuilder(); int pos = 0, lastEnd = -1, idx, len;
            while (pos <= s.Length && Find(a, s, pos, out idx, out len))
            {
                Tick();
                if (len == 0 && idx == lastEnd)
                {
                    if (idx >= s.Length) break;
                    sb.Append(s, pos, idx + 1 - pos); pos = idx + 1; continue;
                }
                sb.Append(s, pos, idx - pos).Append(AwkRep(rep, s.Substring(idx, len))); n++;
                if (sb.Length > 8 * 1024 * 1024) throw new FormatException("a string over 8 M characters - stopped");   /* 19 Dec (T110-4): the same cap as joining strings */
                if (len == 0) { if (idx < s.Length) sb.Append(s[idx]); pos = idx + 1; }
                else { pos = idx + len; lastEnd = pos; }
                if (!all) break;
            }
            if (pos < s.Length) sb.Append(s, pos, s.Length - pos);
            return sb.ToString();
        }

        // ---------- values
        static readonly Regex NumLex = new Regex(@"\G(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?", RegexOptions.CultureInvariant);
        static readonly Regex NumRx = new Regex(@"^\s*[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?", RegexOptions.CultureInvariant);
        static double Num(string s) { var m = NumRx.Match(s ?? ""); double d; return m.Success && double.TryParse(m.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }

        // ---------- records and fields
        void SetRecord(string line) { f = new List<string> { line }; f.AddRange(Split(line, VarS("FS"), false)); }
        List<string> Split(string s, string fs, bool isRe)
        {
            if (!isRe && fs == " ") return s.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var l = new List<string>(); if (s == "") return l;
            if (fs == "") { foreach (char c in s) l.Add(c.ToString()); return l; }   /* QA 21 Dec round 4: an empty separator - each character */
            if (!isRe && fs.Length == 1 && fs != "\\") return s.Split(fs[0]).ToList();
            // a regular expression: fields between its non-empty matches (captures don't become fields - QA 21 Dec round 4)
            var a = Rx(fs); int pos = 0, start = 0, idx, len;
            while (pos <= s.Length && Find(a, s, pos, out idx, out len))
            {
                Tick();
                if (len == 0) { pos = idx + 1; continue; }
                l.Add(s.Substring(start, idx - start)); start = pos = idx + len;
            }
            l.Add(s.Substring(start)); return l;
        }
        // hunters17 low: a field number or NF from a number like 1e20 became int.MinValue, and NF=2000000000 added two billion
        // empty fields - both are an error now, as in gawk ("too large")
        const int MaxField = 100000;
        static int FieldNo(double d) { if (double.IsNaN(d) || d < 0) throw new FormatException("a field number below 0"); if (d > MaxField) throw new FormatException("a field number over 100,000"); return (int)d; }
        string Field(int i) { if (i < 0) throw new FormatException("a field number below 0"); return i < f.Count ? f[i] : ""; }
        void SetField(int i, string v)
        {
            if (i == 0) { SetRecord(v); return; }
            if (i > MaxField) throw new FormatException("a field number over 100,000");
            while (f.Count <= i) f.Add(""); f[i] = v; f[0] = string.Join(VarS("OFS"), f.Skip(1));
        }
        V Var(string n)
        {
            switch (n) { case "NR": return Vn(nr); case "FNR": return Vn(fnr); case "NF": return Vn(f.Count - 1); }
            V v; return vars.TryGetValue(n, out v) ? v : VU;
        }
        string VarS(string n) { return S(Var(n)); }
        void SetVar(string n, V v)
        {
            if (n == "NF") { int k = FieldNo(N(v)); while (f.Count - 1 > k && f.Count > 1) f.RemoveAt(f.Count - 1); while (f.Count - 1 < k) f.Add(""); f[0] = string.Join(VarS("OFS"), f.Skip(1)); return; }
            if (n == "NR") { nr = (long)N(v); return; }
            if (n == "FNR") { fnr = (long)N(v); return; }
            vars[n] = v;
        }
        Dictionary<string, V> Arr(string n) { Dictionary<string, V> a; if (!arrs.TryGetValue(n, out a)) arrs[n] = a = new Dictionary<string, V>(StringComparer.Ordinal); return a; }
        V ArrGet(string n, string k) { var a = Arr(n); V v; if (a.TryGetValue(k, out v)) return v; a[k] = VU; return VU; }   /* QA 21 Dec round 4: a["k"] read creates it, as awk */

        // ---------- tokens
        enum K { Num, Str, Re, Id, Op, Sep, End }
        sealed class Tk { public K K; public string S; public override string ToString() { return S; } }
        readonly List<Tk> toks; int p;
        // one escape of a "string", i at the character after the backslash: \n \t \r \a \b \f \v, \033 octal, \x41 hexadecimal; any other keeps its backslash
        internal static void Esc(string s, ref int i, StringBuilder sb)
        {
            char n = s[i++]; int k = "ntrabfv\\\"/".IndexOf(n); if (k >= 0) { sb.Append("\n\t\r\a\b\f\v\\\"/"[k]); return; }
            int v = 0, d = 0; if (n >= '0' && n <= '7') { v = n - '0'; while (d < 2 && i < s.Length && s[i] >= '0' && s[i] <= '7') { v = v * 8 + (s[i++] - '0'); d++; } sb.Append((char)(v & 255)); return; }
            if (n == 'x') { while (d < 2 && i < s.Length && Uri.IsHexDigit(s[i])) { v = v * 16 + Uri.FromHex(s[i++]); d++; } if (d > 0) { sb.Append((char)v); return; } }
            sb.Append('\\').Append(n);
        }
        static List<Tk> Lex(string s)
        {
            var l = new List<Tk>(); int i = 0;
            Func<bool> valueBefore = () => { if (l.Count == 0) return false; var t = l[l.Count - 1]; return t.K == K.Num || t.K == K.Str || (t.K == K.Id && !Keywords.Contains(t.S)) || t.S == ")" || t.S == "]" || t.S == "$" || t.S == "++" || t.S == "--"; };
            while (i < s.Length)
            {
                char ch = s[i];
                if (ch == ' ' || ch == '\t' || ch == '\r') { i++; continue; }
                if (ch == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { i += 2; continue; }
                if (ch == '\n' || ch == ';') { l.Add(new Tk { K = K.Sep, S = ch == ';' ? ";" : "\n" }); i++; continue; }
                if (ch == '#') { while (i < s.Length && s[i] != '\n') i++; continue; }
                if (char.IsDigit(ch) || (ch == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))) { var m = NumLex.Match(s, i);   /* hunters17 shell L15: matched in place - Substring(i) copied the rest of the program per number */ l.Add(new Tk { K = K.Num, S = m.Value }); i += m.Length; continue; }
                if (char.IsLetter(ch) || ch == '_') { int j = i; while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++; l.Add(new Tk { K = K.Id, S = s.Substring(i, j - i) }); i = j; continue; }
                if (ch == '"')
                {
                    var sb = new StringBuilder(); i++;
                    while (i < s.Length && s[i] != '"') { if (s[i] == '\\' && i + 1 < s.Length) { i++; if (s[i] == '\n') { i++; continue; } Esc(s, ref i, sb); continue; } sb.Append(s[i++]); }
                    if (i >= s.Length) throw new FormatException("a \" isn't closed"); i++; l.Add(new Tk { K = K.Str, S = sb.ToString() }); continue;
                }
                if (ch == '/' && !valueBefore())
                {
                    var sb = new StringBuilder(); i++;
                    while (i < s.Length && s[i] != '/') { if (s[i] == '\\' && i + 1 < s.Length) { if (s[i + 1] == '/') { sb.Append('/'); i += 2; continue; } sb.Append(s[i]).Append(s[i + 1]); i += 2; continue; } sb.Append(s[i++]); }
                    if (i >= s.Length) throw new FormatException("a /regex/ isn't closed"); i++; l.Add(new Tk { K = K.Re, S = sb.ToString() }); continue;
                }
                string[] ops = { "+=", "-=", "*=", "/=", "%=", "^=", "==", "!=", "<=", ">=", "&&", "||", "++", "--", "!~", "**" };
                string two = i + 1 < s.Length ? s.Substring(i, 2) : "";
                if (ops.Contains(two)) { l.Add(new Tk { K = K.Op, S = two == "**" ? "^" : two }); i += 2; continue; }
                if ("+-*/%^=<>!~(){}[],$?:".IndexOf(ch) >= 0) { l.Add(new Tk { K = K.Op, S = ch.ToString() }); i++; continue; }
                throw new FormatException("unexpected '" + ch + "'");
            }
            l.Add(new Tk { K = K.End, S = "" }); return l;
        }
        Tk Peek(int k = 0) { return toks[Math.Min(p + k, toks.Count - 1)]; }
        bool Is(string s) { var t = Peek(); return (t.K == K.Op || t.K == K.Id) && t.S == s; }
        void Expect(string s) { if (!Is(s)) throw new FormatException("expected '" + s + "' near '" + Peek().S + "'"); p++; }
        void Seps() { while (Peek().K == K.Sep) p++; }
        bool Semi() { return Peek().K == K.Sep && Peek().S == ";"; }
        void ForSemi() { Nls(); if (!Semi()) throw new FormatException("expected ';' in for ( ; ; ) near '" + Peek().S + "'"); p++; Nls(); }
        void Nls() { while (Peek().K == K.Sep && Peek().S == "\n") p++; }

        // ---------- program: BEGIN { } · pattern { } · { } · END { }
        void Program()
        {
            Seps();
            while (Peek().K != K.End)
            {
                if (Is("BEGIN")) { p++; Nls(); begins.Add(Block()); }
                else if (Is("END")) { p++; Nls(); ends.Add(Block()); }
                else if (Is("{")) rules.Add(new KeyValuePair<Func<bool>, Action>(null, Block()));
                else
                {
                    var e = Expr(true); Func<bool> pat = () => True(e());
                    if (Is(",")) throw new FormatException("range patterns (p1, p2) aren't supported here");
                    rules.Add(new KeyValuePair<Func<bool>, Action>(pat, Is("{") ? Block() : () => Print(new List<Func<V>>())));
                }
                Seps();
            }
        }
        Action Block()
        {
            Expect("{"); var l = new List<Action>(); Seps();
            while (!Is("}")) { if (Peek().K == K.End) throw new FormatException("a { isn't closed"); l.Add(Stmt()); Seps(); }
            p++; return () => { foreach (var a in l) a(); };
        }
        Action Simple(Action a) { if (!(Peek().K == K.Sep || Is("}") || Peek().K == K.End)) throw new FormatException("unexpected '" + Peek().S + "'"); return a; }
        Action Stmt() { Deep(); try { return Stmt0(); } finally { depth--; } }
        Action Stmt0()
        {
            Tick();
            if (Is("{")) return Block();
            if (Is("if"))
            {
                p++; Expect("("); var c = Expr(true); Expect(")"); Nls(); var then = Stmt(); int save = p; Seps(); Action els = null;
                if (Is("else")) { p++; Nls(); els = Stmt(); } else p = save;
                return () => { if (True(c())) then(); else if (els != null) els(); };
            }
            if (Is("while"))
            {
                p++; Expect("("); var c = Expr(true); Expect(")"); Nls(); var body = Stmt();
                return () => { while (True(c())) { Tick(); try { body(); } catch (Brk) { break; } catch (Cont) { } } };
            }
            if (Is("for"))
            {
                p++; Expect("(");
                if (Peek().K == K.Id && Peek(1).S == "in" && Peek(2).K == K.Id && Peek(3).S == ")")
                {
                    string v = Peek().S, an = Peek(2).S; p += 4; Nls(); var body = Stmt();
                    return () => { foreach (var k in Arr(an).Keys.ToList()) { Tick(); SetVar(v, Vi(k)); try { body(); } catch (Brk) { break; } catch (Cont) { } } };
                }
                /* QA 21 Dec round 4: ; is lexed as a separator, so for (i = 0; i < n; i++) never parsed */
                Func<V> init = Semi() ? null : Expr(true); ForSemi(); Func<V> cond = Semi() ? null : Expr(true); ForSemi(); Func<V> step = Is(")") ? null : Expr(true); Expect(")"); Nls(); var b2 = Stmt();
                return () => { if (init != null) init(); while (cond == null || True(cond())) { Tick(); try { b2(); } catch (Brk) { break; } catch (Cont) { } if (step != null) step(); } };
            }
            if (Is("nextfile")) { p++; return Simple(() => { throw new NextFile(); }); }   /* round 6 D2-23 */
            if (Is("next")) { p++; return Simple(() => { throw new Next(); }); }
            if (Is("exit")) { p++; var e = Peek().K == K.Sep || Is("}") || Peek().K == K.End ? null : Expr(true); return Simple(() => { throw new Exit { Code = e == null ? 0 : (int)N(e()) }; }); }
            if (Is("break")) { p++; return Simple(() => { throw new Brk(); }); }
            if (Is("continue")) { p++; return Simple(() => { throw new Cont(); }); }
            if (Is("delete")) { p++; if (Peek().K != K.Id) throw new FormatException("delete needs an array"); string an = Peek().S; p++; if (Is("[")) { var sub = Subscript(); return Simple(() => Arr(an).Remove(sub())); } return Simple(() => Arr(an).Clear()); }
            if (Is("getline")) throw new FormatException("getline isn't supported here - pipe the input in");
            if (Is("print") || Is("printf"))
            {
                bool pf = Peek().S == "printf"; p++; var args = new List<Func<V>>();
                bool paren = Is("(") && ParenList(); if (paren) p++;
                if (!(Peek().K == K.Sep || Is("}") || Peek().K == K.End || (paren && Is(")"))))
                { args.Add(Expr(false)); while (Is(",")) { p++; Nls(); args.Add(Expr(false)); } }
                if (paren) Expect(")");
                if (Is(">") || Is("|")) throw new FormatException("print to a file or a command isn't supported here - put > file after the whole awk command");
                if (pf && args.Count == 0) throw new FormatException("printf needs a format");
                return Simple(pf ? (Action)(() => Out(Printf(args.Select(z => z()).ToList()))) : () => Print(args));
            }
            var ex = Expr(true); return Simple(() => { ex(); });
        }
        // print (a, b): a parenthesised list - not (a) b
        bool ParenList() { int depth = 0; for (int k = p; k < toks.Count; k++) { var s = toks[k].S; if (toks[k].K == K.Op && s == "(") depth++; else if (toks[k].K == K.Op && s == ")") { if (--depth == 0) { var nx = toks[Math.Min(k + 1, toks.Count - 1)]; return nx.K == K.Sep || nx.K == K.End || nx.S == "}"; } } } return false; }
        void Print(List<Func<V>> args) { Out((args.Count == 0 ? Field(0) : string.Join(VarS("OFS"), args.Select(a => OutS(a())))) + VarS("ORS")); }   /* numbers print with OFMT (QA 21 Dec round 4) */
        Func<string> Subscript() { Expect("["); var l = new List<Func<V>> { Expr(true) }; while (Is(",")) { p++; l.Add(Expr(true)); } Expect("]"); if (l.Count == 1) { var one = l[0]; return () => S(one()); } return () => string.Join(VarS("SUBSEP"), l.Select(z => S(z()))); }

        // ---------- expressions, lowest to highest: assignment, ?:, ||, &&, in, ~ !~, comparison, concatenation, + -, * / %, unary, ^, ++ --, $
        Func<V> Expr(bool gt) { return Assign(gt); }
        Func<V> Assign(bool gt) { Deep(); try { return Assign0(gt); } finally { depth--; } }
        Func<V> Assign0(bool gt)
        {
            int save = p; var lv = TryLValue();
            if (lv != null && Peek().K == K.Op && new[] { "=", "+=", "-=", "*=", "/=", "%=", "^=" }.Contains(Peek().S) && !(Peek().S == "=" && Peek(1).S == "="))
            {
                string op = Peek().S; p++; Nls(); var rhs = Assign(gt);
                return () =>
                {
                    var k = lv.Key(); V v = rhs();   /* the place is worked out once: b[i++] += 2 runs i++ once */
                    if (op != "=") { double a = N(lv.Get(k)), b = N(v); v = Vn(op == "+=" ? a + b : op == "-=" ? a - b : op == "*=" ? a * b : op == "/=" ? Div(a, b) : op == "%=" ? Mod(a, b) : Math.Pow(a, b)); }
                    lv.Set(k, v); return v;
                };
            }
            p = save; return Ternary(gt);
        }
        Func<V> Ternary(bool gt)
        {
            var c = Or(gt); if (!Is("?")) return c;
            p++; var a = Assign(gt); Expect(":"); var b = Assign(gt); return () => True(c()) ? a() : b();
        }
        static readonly V One = Vn(1), Zero = Vn(0);
        // QA 29 Nov: a || b || c ..., a && b ..., a b c ..., a + b ..., a * b ... run as a list - a long chain is a loop, not one
        // closure inside the next (that recursed once per term when it ran)
        Func<V> Or(bool gt) { var l = And(gt); if (!Is("||")) return l; var all = new List<Func<V>> { l }; while (Is("||")) { p++; Nls(); all.Add(And(gt)); } return () => { foreach (var x in all) if (True(x())) return One; return Zero; }; }
        Func<V> And(bool gt) { var l = In(gt); if (!Is("&&")) return l; var all = new List<Func<V>> { l }; while (Is("&&")) { p++; Nls(); all.Add(In(gt)); } return () => { foreach (var x in all) if (!True(x())) return Zero; return One; }; }
        Func<V> In(bool gt)
        {
            var l = Match(gt); int n = 0;
            while (Is("in") && Peek(1).K == K.Id) { Deep(); n++; string an = Peek(1).S; p += 2; var l0 = l; l = () => Arr(an).ContainsKey(S(l0())) ? One : Zero; }
            depth -= n; return l;
        }
        Func<V> Match(bool gt)
        {
            var l = Cmp(gt); int n = 0;
            while (Is("~") || Is("!~"))
            {
                Deep(); n++; bool neg = Peek().S == "!~"; p++; Func<Regex> r;
                if (Peek().K == K.Re) { var rx = MkRx(Peek().S).R; p++; r = () => rx; }   /* QA 21 Dec round 4: $2 ~ /2/ - the regex itself, not ($0 ~ /2/) */
                else { var e = Cmp(gt); r = () => Rx(S(e())).R; }   /* 20 Dec: the one capped cache - $1 ~ $2 over a big file kept every pattern */
                var l0 = l; l = () => r().IsMatch(S(l0())) != neg ? One : Zero;
            }
            depth -= n; return l;
        }
        Func<V> Cmp(bool gt)
        {
            var l = Concat(gt);
            var t = Peek(); if (t.K == K.Op && (t.S == "<" || t.S == "<=" || t.S == "==" || t.S == "!=" || t.S == ">=" || (t.S == ">" && gt)))
            {
                string op = t.S; p++; var r = Concat(gt);
                // POSIX: numbers, strnums (input that looks like a number) and unset variables compare as numbers; if either side
                // is a string (a "constant", or a variable holding one), it's a string comparison ("10" < "9" is true)
                return () =>
                {
                    V a = l(), b = r(); int c;
                    if (Numish(a) && Numish(b)) c = N(a).CompareTo(N(b)); else c = string.CompareOrdinal(S(a), S(b));
                    bool ok = op == "<" ? c < 0 : op == "<=" ? c <= 0 : op == "==" ? c == 0 : op == "!=" ? c != 0 : op == ">=" ? c >= 0 : c > 0;
                    return ok ? One : Zero;
                };
            }
            return l;
        }
        bool StartsValue() { var t = Peek(); return t.K == K.Num || t.K == K.Str || t.K == K.Re || (t.K == K.Id && t.S != "in" && t.S != "getline") || (t.K == K.Op && (t.S == "$" || t.S == "(" || t.S == "!" || t.S == "-" || t.S == "+" || t.S == "++" || t.S == "--")); }
        Func<V> Concat(bool gt)
        {
            var l = Add(); var all = new List<Func<V>> { l };
            while (StartsValue() && !(Peek().K == K.Op && (Peek().S == "-" || Peek().S == "+"))) all.Add(Add());   /* "a" "b" and $1 $2 join; a -1 stays a minus */
            if (all.Count == 1) return l;
            return () => { var sb = new StringBuilder(S(all[0]())); for (int k = 1; k < all.Count; k++) { sb.Append(S(all[k]())); if (sb.Length > 8 * 1024 * 1024) throw new FormatException("a string over 8 M characters - stopped (review 1.1.6: memory budget)"); } return Vs(sb.ToString()); };
        }
        Func<V> Add()
        {
            var l = Mul(); if (!Is("+") && !Is("-")) return l; var ops = new List<string>(); var rs = new List<Func<V>>();
            while (Is("+") || Is("-")) { ops.Add(Peek().S); p++; rs.Add(Mul()); }
            return () => { double v = N(l()); for (int k = 0; k < rs.Count; k++) v = ops[k] == "+" ? v + N(rs[k]()) : v - N(rs[k]()); return Vn(v); };
        }
        static double Div(double a, double b) { if (b == 0) throw new FormatException("division by zero"); return a / b; }
        static double Mod(double a, double b) { if (b == 0) throw new FormatException("division by zero in %"); return a % b; }
        Func<V> Mul()
        {
            var l = Unary(); if (!Is("*") && !Is("/") && !Is("%")) return l; var ops = new List<string>(); var rs = new List<Func<V>>();
            while (Is("*") || Is("/") || Is("%")) { ops.Add(Peek().S); p++; rs.Add(Unary()); }
            return () => { double v = N(l()); for (int k = 0; k < rs.Count; k++) { double b = N(rs[k]()); v = ops[k] == "*" ? v * b : ops[k] == "/" ? Div(v, b) : Mod(v, b); } return Vn(v); };
        }
        Func<V> Unary()
        {
            if (Is("!") || Is("-") || Is("+"))
            {
                string op = Peek().S; p++; Deep(); var e = Unary(); depth--;
                if (op == "!") return () => True(e()) ? Zero : One; if (op == "-") return () => Vn(-N(e())); return () => Vn(N(e()));
            }
            return Pow();
        }
        Func<V> Pow() { var l = Post(); if (Is("^")) { p++; Deep(); var r = Unary(); depth--; var l0 = l; return () => Vn(Math.Pow(N(l0()), N(r()))); } return l; }
        Func<V> Post()
        {
            if (Is("++") || Is("--")) { double d = Peek().S == "++" ? 1 : -1; p++; var lv = TryLValue(); if (lv == null) throw new FormatException("++/-- needs a variable"); return () => { var k = lv.Key(); V v = Vn(N(lv.Get(k)) + d); lv.Set(k, v); return v; }; }
            int save = p; var lv2 = TryLValue();
            if (lv2 != null) { if (Is("++") || Is("--")) { double d = Peek().S == "++" ? 1 : -1; p++; return () => { var k = lv2.Key(); double old = N(lv2.Get(k)); lv2.Set(k, Vn(old + d)); return Vn(old); }; } return Reader(lv2); }
            p = save; return Primary();
        }
        // a variable, an array element or a field - or null (the position is left alone)
        LV TryLValue()
        {
            int save = p; var t = Peek();
            if (t.K == K.Op && t.S == "$")
            {
                p++; Func<V> idx; Deep();
                if (Is("++") || Is("--") || Is("-")) { idx = Unary(); } else { int s2 = p; var lv = TryLValue(); idx = lv != null ? Reader(lv) : null; if (idx == null) { p = s2; idx = Primary(); } }
                depth--; var ix = idx;
                return new LV { Key = () => new LK { I = FieldNo(N(ix())) }, Get = k => Vi(Field(k.I)), Set = (k, v) => SetField(k.I, S(v)) };
            }
            if (t.K == K.Id && !Builtins.Contains(t.S) && !Keywords.Contains(t.S))
            {
                p++; string n = t.S;
                if (Is("[")) { var sub = Subscript(); return new LV { Key = () => new LK { S = sub() }, Get = k => ArrGet(n, k.S), Set = (k, v) => Arr(n)[k.S] = v }; }
                if (Is("(")) { p = save; return null; }
                return new LV { Key = NoKey, Get = k => Var(n), Set = (k, v) => SetVar(n, v) };
            }
            p = save; return null;
        }
        static readonly HashSet<string> Keywords = new HashSet<string> { "BEGIN", "END", "if", "else", "while", "for", "do", "in", "next", "nextfile", "exit", "break", "continue", "delete", "print", "printf", "getline", "function", "return" };
        static readonly HashSet<string> Builtins = new HashSet<string> { "length", "substr", "index", "split", "tolower", "toupper", "sprintf", "int", "sqrt", "log", "exp", "sin", "cos", "atan2", "rand", "srand", "sub", "gsub", "match" };
        Random rnd = new Random(0); double seed;   /* like awk: the same numbers each run until srand() is called */
        Func<V> Primary()
        {
            var t = Peek();
            if (t.K == K.Num) { p++; V v = Vn(Num(t.S)); return () => v; }
            if (t.K == K.Str) { p++; V v = Vs(t.S); return () => v; }
            if (t.K == K.Re) { p++; var r = MkRx(t.S).R; return () => r.IsMatch(Field(0)) ? One : Zero; }
            if (Is("(")) { p++; var e = Expr(true); Expect(")"); return e; }
            if (t.K == K.Id && Builtins.Contains(t.S))
            {
                string fn = t.S; p++;
                if (fn == "length" && !Is("(")) return () => Vn(Field(0).Length);
                Expect("("); var args = new List<Func<V>>(); var lvs = new List<LV>(); var raw = new List<int>(); var isRe = new List<bool>();
                if (!Is(")")) { do { if (Is(",")) p++; raw.Add(p); isRe.Add(Peek().K == K.Re); int s2 = p; var lv = TryLValue(); if (lv != null && (Is(",") || Is(")"))) { lvs.Add(lv); args.Add(Reader(lv)); } else { p = s2; lvs.Add(null); args.Add(Peek().K == K.Re ? RegexArg() : Expr(true)); } } while (Is(",")); }
                Expect(")");
                Func<int, V> A = i => i < args.Count ? args[i]() : VU;
                switch (fn)
                {
                    case "length": { string an = args.Count == 1 && toks[raw[0]].K == K.Id && toks[raw[0] + 1].S == ")" ? toks[raw[0]].S : null; return () => an != null && arrs.ContainsKey(an) ? Vn(Arr(an).Count) : Vn(S(A(0)).Length); }   /* an array is looked for when it runs, not when it's read */
                    case "substr":
                        // QA 21 Dec round 4: a start or length with a fraction is cut to a whole number, as awk does (substr("abcdef", 1.7, 2)
                        // is "ab"); a start below 1 still counts from 1 (substr("abc", 0, 2) is "a")
                        return () =>
                        {
                            string s = S(A(0)); double m = N(A(1)), n = args.Count > 2 ? N(A(2)) : double.PositiveInfinity;
                            if (double.IsNaN(m) || double.IsNaN(n)) return Vs("");
                            m = Math.Max(-1e15, Math.Min(1e15, Math.Truncate(m))); if (!double.IsPositiveInfinity(n)) n = Math.Max(-1e15, Math.Min(1e15, Math.Truncate(n)));
                            double start = Math.Max(1, m), end = Math.Min(s.Length + 1, m + n);
                            return Vs(end <= start ? "" : s.Substring((int)start - 1, (int)(end - start)));
                        };
                    case "index": return () => Vn(S(A(0)).IndexOf(S(A(1)), StringComparison.Ordinal) + 1);
                    case "split":
                        {
                            if (args.Count < 2 || toks[raw[1]].K != K.Id) throw new FormatException("split(s, array[, sep])"); string an = toks[raw[1]].S; bool re = args.Count > 2 && isRe[2];
                            return () => { string s = S(A(0)), sep = args.Count > 2 ? S(A(2)) : VarS("FS"); var a = Arr(an); a.Clear(); var parts = Split(s, sep, re); for (int i = 0; i < parts.Count; i++) a[(i + 1).ToString(CultureInfo.InvariantCulture)] = Vi(parts[i]); return Vn(parts.Count); };
                        }
                    case "tolower": return () => Vs(S(A(0)).ToLowerInvariant());
                    case "toupper": return () => Vs(S(A(0)).ToUpperInvariant());
                    case "sprintf": return () => Vs(Printf(args.Select(z => z()).ToList()));
                    case "int": return () => Vn(Math.Truncate(N(A(0))));
                    case "sqrt": return () => Vn(Math.Sqrt(N(A(0))));
                    case "log": return () => Vn(Math.Log(N(A(0))));
                    case "exp": return () => Vn(Math.Exp(N(A(0))));
                    case "sin": return () => Vn(Math.Sin(N(A(0))));
                    case "cos": return () => Vn(Math.Cos(N(A(0))));
                    case "atan2": return () => Vn(Math.Atan2(N(A(0)), N(A(1))));
                    case "rand": return () => Vn(rnd.NextDouble());
                    case "srand": return () => { double old = seed; seed = args.Count > 0 ? N(A(0)) : Math.Floor((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds); rnd = new Random((int)(long)seed); return Vn(old); };
                    case "match": return () => { string s = S(A(0)); var rx = Rx(S(A(1))); int idx, len; bool ok = Find(rx, s, 0, out idx, out len); SetVar("RSTART", Vn(ok ? idx + 1 : 0)); SetVar("RLENGTH", Vn(ok ? len : -1)); return Vn(ok ? idx + 1 : 0); };
                    case "sub": case "gsub":
                        {
                            if (args.Count < 2) throw new FormatException(fn + "(regex, replacement[, target])");
                            if (args.Count > 2 && lvs[2] == null) throw new FormatException(fn + ": the third argument must be a variable, a field or an array element");
                            var target = args.Count > 2 ? lvs[2] : new LV { Key = NoKey, Get = k => Vs(Field(0)), Set = (k, v) => SetField(0, S(v)) }; bool all = fn == "gsub";
                            return () => { var rx = Rx(S(A(0))); string rep = S(A(1)); var key = target.Key(); string s = S(target.Get(key)); int n; string res = Replace(rx, s, rep, all, out n); if (n > 0) target.Set(key, Vs(res)); return Vn(n); };
                        }
                }
            }
            if (t.K == K.Id && Peek(1).S == "(" && !Keywords.Contains(t.S)) throw new FormatException(t.S + "(): not a function this awk knows");
            throw new FormatException("unexpected '" + (t.K == K.End ? "end of the program" : t.S) + "'");
        }
        Func<V> RegexArg() { V s = Vs(Peek().S); p++; return () => s; }   /* gsub(/re/, ...): the pattern itself, not "does $0 match" */

        /* 19 Dec (T112-1): an awk replacement read left to right - "\\\\&" is a backslash then the match, "\\&" a literal &, & the match */
        static string AwkRep(string rep, string match)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < rep.Length; i++)
            {
                if (rep[i] == '\\' && i + 1 < rep.Length && (rep[i + 1] == '&' || rep[i + 1] == '\\')) { sb.Append(rep[i + 1]); i++; }
                else if (rep[i] == '&') sb.Append(match);
                else sb.Append(rep[i]);
            }
            return sb.ToString();
        }
        // printf / sprintf: %s %d %i %u %f %e %g %x %X %o %c %% with flags (- + space 0 #), width (or *) and precision; the format is used once
        string Printf(List<V> a)
        {
            if (a.Count == 0) return ""; int ai = 1; long built = 0;
            return Regex.Replace(S(a[0]), @"%([-+ 0#]*)(\*|\d+)?(?:\.(\*|\d*))?([sdiufeEgGxXoc%])", m =>   /* hunters11 shell L-7: %u and .* as in the shell's printf */
            {
                char k = m.Groups[4].Value[0]; if (k == '%') return "%";
                string fl = m.Groups[1].Value; int w = 0; if (m.Groups[2].Value == "*") w = (int)N(ai < a.Count ? a[ai++] : VU); else if (m.Groups[2].Success && !int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out w)) w = int.MaxValue;   /* 20 Dec: a huge width is refused below, not read as 0 */
                int pr = -1; if (m.Groups[3].Value == "*") pr = (int)N(ai < a.Count ? a[ai++] : VU); else if (m.Groups[3].Success && m.Groups[3].Value == "") pr = 0; else if (m.Groups[3].Success && !int.TryParse(m.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out pr)) pr = int.MaxValue;
                V v = ai < a.Count ? a[ai++] : VU; string r;
                if (w > 1000000 || w < -1000000 || pr > 1000000) throw new FormatException("printf: a width or precision over 1,000,000 isn't done");   /* review 1.1.6 (security #9) */
                if (w < 0) { fl += "-"; w = -w; }   /* 20 Dec: a negative * width means left-justified, as in C */
                switch (k)
                {
                    case 's': { string sv = S(v); r = pr >= 0 && sv.Length > pr ? sv.Substring(0, pr) : sv; break; }
                    case 'c': { if (v.T == TN || v.T == TSN) r = ((char)(int)N(v)).ToString(); else { string sv = S(v); r = sv.Length > 0 ? sv.Substring(0, 1) : ""; } break; }
                    case 'd': case 'i': case 'u': case 'x': case 'X': case 'o': return Pad(IntFmt(N(v), k, fl, pr), fl, w, pr, ref built);
                    case 'e': case 'E': case 'g': case 'G': r = CFloat(N(v), k, pr); if (N(v) >= 0) r = (fl.Contains("+") ? "+" : fl.Contains(" ") ? " " : "") + r; break;   /* 19 Dec: C's forms - 1.500000e+00, and %g without trailing zeros */
                    default: { double dv = N(v); r = double.IsNaN(dv) ? "nan" : double.IsInfinity(dv) ? (dv > 0 ? "inf" : "-inf") : dv.ToString("F" + (pr >= 0 ? Math.Min(pr, 99) : 6), CultureInfo.InvariantCulture); if (dv >= 0) r = (fl.Contains("+") ? "+" : fl.Contains(" ") ? " " : "") + r; break; }   /* 20 Dec: .NET stops at 99 digits (it threw) */
                }
                if (r.Length < w) r = fl.Contains("-") ? r.PadRight(w) : fl.Contains("0") && k != 's' && k != 'c' ? (r.Length > 0 && (r[0] == '-' || r[0] == '+' || r[0] == ' ') ? r[0] + r.Substring(1).PadLeft(w - 1, '0') : r.PadLeft(w, '0'))   /* 20 Dec: the sign goes first - %+05d is +0042 */ : r.PadLeft(w);
                built += r.Length; if (built > 8 * 1024 * 1024) throw new FormatException("a string over 8 M characters - stopped");   /* 19 Dec (T112-4): the same cap as joining strings */
                return r;
            });   /* 19 Dec (T110-1): escapes were already read in the program's strings - a "\\n" in the data stays as typed */
        }
        // the integer conversions as C: precision is the least number of digits (%.4d 42 is 0042), # adds 0x / 0X / a leading 0,
        // and with a precision the 0 flag is ignored. Returned as {sign and prefix, digits}
        static string[] IntFmt(double d, char k, string fl, int pr)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return new[] { "", double.IsNaN(d) ? "nan" : d > 0 ? "inf" : "-inf" };
            d = Math.Truncate(d); string sign = "", pre = "", digits;
            if (k == 'd' || k == 'i')
            {
                double ad = Math.Abs(d); digits = ad < 9.2e18 ? ((long)ad).ToString(CultureInfo.InvariantCulture) : ad.ToString("F0", CultureInfo.InvariantCulture);   /* hunters17 low: past a long, the digits (as gawk) */
                sign = d < 0 ? "-" : fl.Contains("+") ? "+" : fl.Contains(" ") ? " " : "";
            }
            else
            {
                ulong u = d < 0 ? (d <= -9.2e18 ? 0x8000000000000000UL : unchecked((ulong)(long)d)) : d >= 1.8e19 ? ulong.MaxValue : (ulong)d;
                if (k == 'u') digits = u.ToString(CultureInfo.InvariantCulture);
                else if (k == 'x' || k == 'X') { digits = u.ToString(k == 'x' ? "x" : "X", CultureInfo.InvariantCulture); if (fl.Contains("#") && u != 0) pre = k == 'x' ? "0x" : "0X"; }
                else { var sb = new StringBuilder(); ulong x = u; do { sb.Insert(0, (char)('0' + (int)(x & 7))); x >>= 3; } while (x != 0); digits = sb.ToString(); }
                if (k == 'o' && fl.Contains("#") && !digits.StartsWith("0", StringComparison.Ordinal) && !(pr > digits.Length)) digits = "0" + digits;
            }
            if (pr == 0 && digits == "0") digits = (k == 'o' && fl.Contains("#")) ? "0" : "";
            else if (pr > digits.Length) digits = digits.PadLeft(pr, '0');
            return new[] { sign + pre, digits };
        }
        static string Pad(string[] sd, string fl, int w, int pr, ref long built)
        {
            string r; int len = sd[0].Length + sd[1].Length;
            if (len >= w) r = sd[0] + sd[1];
            else if (fl.Contains("-")) r = (sd[0] + sd[1]).PadRight(w);
            else if (fl.Contains("0") && pr < 0 && sd[1] != "nan" && !sd[1].EndsWith("inf", StringComparison.Ordinal)) r = sd[0] + sd[1].PadLeft(w - sd[0].Length, '0');
            else r = (sd[0] + sd[1]).PadLeft(w);
            built += r.Length; if (built > 8 * 1024 * 1024) throw new FormatException("a string over 8 M characters - stopped");
            return r;
        }
        // C's %e and %g: a two-digit exponent at least; %g picks the shorter form after rounding and drops trailing zeros
        internal static string CFloat(double d, char k, int prec)
        {
            if (double.IsNaN(d)) return "nan"; if (double.IsInfinity(d)) return d > 0 ? "inf" : "-inf";
            int p6 = prec >= 0 ? Math.Min(prec, 99) : 6; string e = k == 'e' || k == 'g' ? "e" : "E";
            if (k == 'e' || k == 'E') return Regex.Replace(d.ToString(e + p6, CultureInfo.InvariantCulture), @"([eE][+-])0*(\d\d)", "$1$2");
            int pg = Math.Max(1, p6); double ad = Math.Abs(d);
            int ex10 = ad == 0 ? 0 : int.Parse(ad.ToString("e" + (pg - 1), CultureInfo.InvariantCulture).Split('e')[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            if (ex10 < -4 || ex10 >= pg) { string v = d.ToString(e + (pg - 1), CultureInfo.InvariantCulture); v = Regex.Replace(v, @"\.?0+([eE])", "$1"); return Regex.Replace(v, @"([eE][+-])0*(\d\d)", "$1$2"); }
            string f = d.ToString("F" + Math.Max(0, pg - 1 - ex10), CultureInfo.InvariantCulture); return f.Contains(".") ? f.TrimEnd('0').TrimEnd('.') : f;
        }
    }

    sealed partial class FullView
    {
        // awk [-F sep] [-v name=value] 'program' [file...]
        int Awk(List<string> a, ShCtx c)
        {
            string fs = null, prog = null; var files = new List<string>(); var pre = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < a.Count; i++)
            {
                string w = a[i];
                if (prog == null && w == "-F" && i + 1 < a.Count) { fs = a[++i]; continue; }
                if (prog == null && w.StartsWith("-F", StringComparison.Ordinal)) { fs = w.Substring(2); continue; }
                if (prog == null && w == "-v" && i + 1 < a.Count) { var m = Regex.Match(a[++i], "^([A-Za-z_][A-Za-z0-9_]*)=(.*)$", RegexOptions.Singleline); if (!m.Success) { Err(c, "awk: -v needs name=value"); return 2; } pre.Add(new KeyValuePair<string, string>(m.Groups[1].Value, Regex.Replace(m.Groups[2].Value, @"\\([nt\\""])", z => z.Groups[1].Value == "n" ? "\n" : z.Groups[1].Value == "t" ? "\t" : z.Groups[1].Value))); continue; }   /* -v reads escapes, as awk does (19 Dec) */
                if (prog == null && w == "--") continue;
                if (prog == null && w.Length > 1 && w[0] == '-') { Err(c, "awk: " + w + ": not an option awk here knows (-F -v)" + (w == "-f" ? " - put the program itself in ' '" : "")); return 2; }
                if (prog == null) prog = w; else files.Add(w);
            }
            if (prog == null) { Err(c, "usage: awk '{print $1}'  ·  awk -F, 'NR>1 {print $2, $5}'  ·  awk '{n[$1]++} END {for (k in n) print k, n[k]}'"); return 2; }
            if (fs == "t" || fs == "\\t") fs = "\t";   /* -F' ' is the default whitespace split (#74) */
            ShellAwk awk;
            try { awk = new ShellAwk(prog, fs, pre); } catch (FormatException e) { Err(c, "awk: " + e.Message); return 2; } catch (ArgumentException e) { Err(c, "awk: a pattern isn't valid - " + e.Message); return 2; }
            var outp = new StringBuilder(); awk.Out = s => { outp.Append(s); if (outp.Length > 65536) { O(c, outp.ToString(), ShFg); outp.Clear(); } }; awk.Cancelled = () => c.Job.Cancel;
            if (files.Count == 0 && !awk.BeginOnly && NoInput(c)) return 1;
            IEnumerable<string> lines = files.Count == 0 ? (awk.BeginOnly ? new List<string>() : SplitLines(c.Stdin)) : null;
            var inputs = new List<KeyValuePair<string, IEnumerable<string>>>();
            if (files.Count == 0) inputs.Add(new KeyValuePair<string, IEnumerable<string>>("", lines));
            else foreach (var f in files) { var ls = StreamLines(f, c); if (ls == null) return 2; inputs.Add(new KeyValuePair<string, IEnumerable<string>>(f, ls)); }
            int ex;
            try { ex = awk.Run(inputs); }
            catch (FormatException e) { O(c, outp.ToString(), ShFg); Err(c, "awk: " + e.Message); return 2; }
            catch (RegexMatchTimeoutException) { O(c, outp.ToString(), ShFg); Err(c, "awk: a pattern took too long - stopped"); return 2; }
            O(c, outp.ToString(), ShFg); return ex;
        }
    }
}
