// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 22 Dec 2026 (1.1.9, the last review): what the Terminal's redact hides. It left aws_secret_access_key = ..., a bare sk-ant-...
    // key, "pwd: ...", "mot de passe: ..." and all but the first word of a passphrase. Three ways in, each line on its own:
    //   1. a key whose shape is known (AKIA..., sk-..., ghp_..., a JWT), wherever it stands
    //   2. a name that means a secret and then : or = - the whole value, to the next name=, a separator or the end of the line
    //   3. such a name and a space (router settings, "password hunter2") - only when what follows looks like a secret, so
    //      "password reset", "token expired" and "community forum" stay readable
    // It can't know every secret: redact says so ("look it over").
    static class Masker
    {
        const RegexOptions O = RegexOptions.CultureInvariant, I = O | RegexOptions.IgnoreCase, C = RegexOptions.Compiled;   /* C: the ones every line meets; made only when redact is first used */
        const string Hide = "****";
        static readonly Regex Pem = new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY(?: BLOCK)?-----[\s\S]*?(?:-----END [A-Z ]*PRIVATE KEY(?: BLOCK)?-----|\z)", O);
        static readonly Regex Known = new Regex(@"(?<![A-Za-z0-9_-])(?:" +
            @"sk-(?:ant|proj|svcacct|admin|or)-[A-Za-z0-9_-]{8,}|sk-[A-Za-z0-9]{20,}|(?:sk|rk|pk)_(?:live|test)_[A-Za-z0-9]{8,}|whsec_[A-Za-z0-9+/=]{16,}|" +
            @"(?:AKIA|ASIA|AROA|AIDA|AGPA|ANPA|ANVA|ABIA|ACCA)[A-Z0-9]{12,}|gh[pousr]_[A-Za-z0-9]{16,}|github_pat_[A-Za-z0-9_]{16,}|gl(?:pat|dt|rt|cbt|ptt)-[A-Za-z0-9_-]{16,}|" +
            @"xox[abeoprs]-[A-Za-z0-9-]{8,}|xapp-[A-Za-z0-9-]{8,}|AIza[A-Za-z0-9_-]{20,}|ya29\.[A-Za-z0-9_-]{16,}|GOCSPX-[A-Za-z0-9_-]{16,}|SG\.[A-Za-z0-9_-]{16,}\.[A-Za-z0-9_-]{16,}|" +
            @"npm_[A-Za-z0-9]{24,}|pypi-[A-Za-z0-9_-]{24,}|hf_[A-Za-z0-9]{20,}|gsk_[A-Za-z0-9]{20,}|xai-[A-Za-z0-9]{20,}|do[opr]_v1_[a-f0-9]{32,}|shp(?:at|ca|pa|ss)_[A-Za-z0-9]{16,}|" +
            @"AGE-SECRET-KEY-1[A-Z0-9]{20,}|[0-9]{8,10}:AA[A-Za-z0-9_-]{30,}|eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{4,}\.?[A-Za-z0-9_-]*)", O | C);
        // the word for password in the app's languages
        const string Words = @"mots? de passe|mdp|phrase secr[eè]te|contrase[nñ]as?|clave(?: secreta| de acceso| del wi-?fi)?|frase de contrase[nñ]a|كلم(?:ة|ات) (?:المرور|السر|مرور[^\s:=]*)|الرقم السري|পাসও(?:\u09DF|\u09AF\u09BC)ার্ড|পাসকোড|গোপন কোড|密码|密碼|口令|通行码";
        const string Latin = @"passwords?|passwds?|passphrases?|passcodes?|passwort|pwd|psk|secrets?|token|api[-_ ]?keys?|access[-_ ]?keys?|auth[-_ ]?keys?|private[-_ ]?key|secret[-_ ]?key|account[-_ ]?key|encryption[-_ ]?key|signing[-_ ]?key|pre-?shared[-_ ]?key|authentication-key|md5-key|hmac-key|key-string|enable-secret|network key|wi-?fi key|recovery (?:key|code)";
        // name : value / name=value; the name may be part of a longer one (aws_secret_access_key, DB_PASSWORD, "clientSecret")
        static readonly Regex Named = new Regex(@"(?<n>(?<![A-Za-z0-9_.-])[A-Za-z0-9_.-]*?(?:" + Latin + @")(?:[-_]?(?:[0-9]{1,2}|hash|value|base64|old|new|prod|dev|test|live))?|(?<![A-Za-z0-9_])(?:pass|community|snmp-community)|" + Words + @")(?<q>[""']?)(?<d>(?:[ \t]*\([^()\r\n]{1,24}\))?[ \t]*(?:=>|:=|[:=：])[ \t]*)(?<v>""(?:[^""\\\r\n]|\\.)*""?|'(?:[^'\\\r\n]|\\.)*'?|[^\r\n]+)", I | C);
        static readonly Regex Next = new Regex(@"[ \t]*[,;|&][ \t]*(?=[""']?[\w.-]+[""']?[ \t]*[:=])|[ \t]+(?=[\w.-]+[:=](?!=))|[ \t]*[,;]?[ \t]*[})\]][,;)}\]]*[ \t]*$|[ \t]+(?:#|//)[ \t]|[ \t]*[,;]?[ \t]*$|\|", O);
        static readonly Regex Plain = new Regex(@"^(?:|\*+|x{3,}|•+|\.{2,}|-+|yes|no|on|off|true|false|null|none|nil|undefined|required|optional|enabled|disabled|(?:is |was )?(?:not )?(?:set|required|needed|changed|found|shown|kept|saved|stored|empty|expired|valid|given|used)|empty|unknown|n/?a|missing|incorrect|wrong|invalid|protected|hidden|masked|redacted|failed|ok|fine|never|always|bearer|basic|str|string|bytes|bool|boolean|int|text|password|secret|token|" +
            @"<[^>]*>|\$\{[^}]*\}?|\$(?:env:)?(?-i:[A-Z_][A-Z0-9_]*)|\$(?:env:)?\w*(?:pass|pwd|pw|secret|token|key|cred|psk)[A-Za-z_]*|\$\(.*|%\w+%|\{\{?[^}]*\}\}?|\[[^\]]*\]|\([^)]*\)|(?:str|string|Optional\[.*|SecretStr)(?:[ ,)=].*)?|(?:getpass|input|prompt|read|process\.env|os\.environ|os\.getenv|env)\b.*|at least .*|minimum .*|[0-9]{1,3}(?:[ -].*)?|[0-9]+:[0-9]+)[.,;!?]?$", I);
        // name value, no sign between. Always: only settings are written so. Maybe: judged by what follows
        const string Kind = @"(?:(?:ascii-text|ascii|hexadecimal|hex|plain-text|clear|md5|sha\d*|encrypted|[0-9]{1,2})[ \t]+)?";
        const string Val = @"(?<v>""[^""\r\n]*""|'[^'\r\n]*'|[^\s""']\S*)";
        static readonly Regex Always = new Regex(@"(?<p>(?<![\w-])(?:pre-?shared-key|psk|authentication-key|auth-key|md5-key|hmac-key|key-string|enable[- ]secret|snmp-community|snmp(?:-server)? community|(?:tacacs|radius)-server(?:[ \t]+host[ \t]+\S+)?(?:[ \t]+\S+)*?[ \t]+key|message-digest-key[ \t]+\d+[ \t]+md5)[ \t]+" + Kind + ")" + Val, I | C);
        static readonly Regex Maybe = new Regex(@"(?<p>(?<w>(?<![\w-])(?:password|passwd|passphrase|passcode|pass|pwd|secret|token|community|private-key|api[-_]?key|access[-_]?key|secret[-_]?key)|" + Words + @")(?<t>[ \t]+(?:is[ \t]+|was[ \t]+|est[ \t]+|es[ \t]+)?" + Kind + "))" + Val, I | C);
        static readonly Regex Hash = new Regex(@"(?<p>\b(?:hash2?|encrypted|cipher)[ \t]+)(?<v>""[^""\r\n]{6,}""|\S{12,})", I | C);
        static readonly Regex LongKey = new Regex(@"(?<p>(?<![\w.-])key[ \t]*[:=][ \t]*[""']?)(?<v>(?=[A-Za-z+/_=-]*[0-9])(?=[0-9+/_=-]*[A-Za-z])[A-Za-z0-9+/_=-]{20,})", I);
        // a word that follows "password", "token" or "community" in a sentence
        static readonly HashSet<string> Prose = new HashSet<string>(("is are was were be been has have had can could will would must should may might do does did for from to of on in at by with without and or not no if when while then than that this these those it its the a an your my our his her their " +
            "reset resets resetting change changed changes changing expired expires expiry expiration required requires needed prompt prompts manager managers policy policies protected protection field fields box boxes file files length strength rule rules hint hints history " +
            "attempt attempts wrong incorrect invalid missing empty set unset saved stored kept sent shown hidden accepted rejected refused failed failure failures error errors ok works working worked stopped only again here there below above first last next old new " +
            "login logins sign sign-in signin screen page dialog window list lists name names type types count limit limits usage used use uses using bucket ring refresh refreshed renewed issued revoked service services standards forum forums support members member " +
            "center centre guidelines edition team teams garden health college santa sauce agent agents service characters character letters digits days day hours minutes times authentication authorization auth-only access store vault safe generator checker spray spraying " +
            "guessing cracking leak leaks leaked breach breaches recovery lock locked mode test tests passed est es sont de du des la le les pour et ou oublié oublie erroné requis incorrecta olvidada para y o del").Split(' '), StringComparer.OrdinalIgnoreCase);
        static readonly Regex Article = new Regex(@"\b(?:a|an|the|your|my|our|his|her|their|this|that|and|or|to|for|of|with|if|when|is|are|was|forgot|enter|type|every|each|any|one)\b", I);
        static readonly Regex Tail = new Regex(@"^[ \t]*(?:(?:ro|rw|r|rwa|hash2?|encrypted|level|privilege|role|secret|sha\d*|md5|[0-9]{1,5}|\{|;)[ \t]*(?:\S+)?)?[ \t]*[;{]?[ \t]*$", I);

        internal static string Text(string text, out int hits)
        {
            int n = 0; string s = text ?? "";
            s = Pem.Replace(s, m => { n++; return "-----PRIVATE KEY REDACTED-----"; });
            // the rest reads one line at a time, and only a line with a word that can name a secret (a 1.5 MB log took 25 s)
            var sb = new System.Text.StringBuilder(s.Length + 64); int at = 0;
            while (at < s.Length) { int e = s.IndexOf('\n', at); e = e < 0 ? s.Length : e + 1; string line = s.Substring(at, e - at); at = e; if (Long(line)) line = Shapes(line, ref n); sb.Append(Hint.IsMatch(line) ? Line(line, ref n) : line); }
            hits = n; return sb.ToString();
        }
        // no key of a known shape is shorter than 12 characters in one piece
        static bool Long(string s) { int run = 0; foreach (char c in s) { if (c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.' || c == ':') { if (++run >= 12) return true; } else run = 0; } return false; }
        static string Shapes(string s, ref int hits) { int n = 0; s = Known.Replace(s, m => { n++; return Hide; }); hits += n; return s; }
        static readonly Regex Hint = new Regex(@"pass|pwd|psk|secret|token|key|code|phrase|community|mdp|clave|contrase|hash|encrypted|cipher|md5|[^\x00-\x7F]", I | C);
        static string Line(string s, ref int hits)
        {
            int n = hits;
            s = Named.Replace(s, m =>
            {
                string v = m.Groups["v"].Value, name = m.Groups["n"].Value.ToLowerInvariant(), keep = m.Groups["n"].Value + m.Groups["q"].Value + m.Groups["d"].Value;
                bool quoted = v[0] == '"' || v[0] == '\'';
                if (quoted) return Plain.IsMatch(v.Trim('"', '\'').Trim()) ? m.Value : One(ref n, keep + v[0] + Hide + (v.Length > 1 && v[v.Length - 1] == v[0] ? v.Substring(v.Length - 1) : ""));
                var e = Next.Match(v); string val = e.Success ? v.Substring(0, e.Index) : v, rest = v.Substring(val.Length);
                if (Plain.IsMatch(val.Trim()) || val.StartsWith(Hide, StringComparison.Ordinal)) return m.Value;
                if (name.EndsWith("pwd", StringComparison.Ordinal) && Regex.IsMatch(val, @"^(?:/|~|[A-Za-z]:[\\/])")) return m.Value;   /* PWD=/home/me: the shell's folder */
                if ((name == "pass" || name == "community" || name == "clave") && val.Trim().IndexOf(' ') >= 0 && !(name == "pass" && Phrase(val.Trim()))) return m.Value;   /* "Community: ask the forum" */
                var au = Regex.Match(val, @"^(?:bearer|basic)[ \t]+", I); return One(ref n, keep + au.Value + Hide + rest);
            });
            s = Always.Replace(s, m => { string v = m.Groups["v"].Value; return v.StartsWith(Hide, StringComparison.Ordinal) || Word(v) ? m.Value : One(ref n, m.Groups["p"].Value + Hide); });
            string all = s;
            s = Maybe.Replace(s, m =>
            {
                string v = m.Groups["v"].Value, bare = v.TrimEnd('.', ',', ';', ':', '!', '?', ')'), w = m.Groups["w"].Value.ToLowerInvariant();
                if (v.StartsWith(Hide, StringComparison.Ordinal) || bare == "") return m.Value;
                if (v[0] == '"' || v[0] == '\'') return One(ref n, m.Groups["p"].Value + Hide);
                if (Word(v) || Plain.IsMatch(bare) || Regex.IsMatch(bare, @"^(?:[<\[({][A-Za-z _.-]*[>\]})]?$|\$[({]|\{\{|[|=>&-])")   /* <password>, ${VAR}, [hidden] - never $1$..., $6$... or (9x!: those are the secret itself */) return m.Value;
                int ls = m.Index == 0 ? 0 : all.LastIndexOf('\n', m.Index - 1) + 1, le = all.IndexOf('\n', m.Index + m.Length); if (le < 0) le = all.Length;
                string before = all.Substring(ls, m.Index - ls), after = all.Substring(m.Index + m.Length, le - m.Index - m.Length).TrimEnd('\r');
                bool looks = Regex.IsMatch(bare, @"[0-9]") && Regex.IsMatch(bare, @"[^0-9.:/-]") || Regex.IsMatch(bare, @"[!@#$%^&*+=~\\]") || Regex.IsMatch(bare, @"^[0-9]{4,}$") || Regex.IsMatch(bare, @"[a-z][A-Z]");
                bool said = before.Trim() == "" && w.StartsWith("passphrase", StringComparison.Ordinal);   /* passphrase correct horse battery staple */
                if (said && after.Trim() != "") { looks = true; }
                if (!looks && !(Tail.IsMatch(after) && !Article.IsMatch(before) && before.Trim().Split(' ').Length <= 8 && Regex.IsMatch(m.Groups["t"].Value, @"^\s+(?:\S+\s+)?$"))) return m.Value;
                return One(ref n, m.Groups["p"].Value + (said ? "\u0001" : Hide));
            });
            s = Regex.Replace(s, "\u0001[^\r\n]*", Hide);
            s = Hash.Replace(s, m => { string v = m.Groups["v"].Value; return v.Contains(Hide) || !Regex.IsMatch(v, "[0-9$]") || Regex.IsMatch(v, @"^(?:TLS|SSL|ECDHE|DHE|AES|CHACHA20|aes\d|chacha20|DES)[-_\d]", O) ? m.Value : One(ref n, m.Groups["p"].Value + Hide); });
            s = LongKey.Replace(s, m => One(ref n, m.Groups["p"].Value + Hide));
            hits = n; return s;
        }
        // "pass: correct horse battery staple": plain words only, none of them from a sentence
        static bool Phrase(string v) { if (!Regex.IsMatch(v, @"^[a-z]+(?: [a-z]+){2,}$", O)) return false; foreach (var w in v.Split(' ')) if (Prose.Contains(w) || Article.IsMatch(w)) return false; return true; }
        static string One(ref int n, string t) { n++; return t; }
        static bool Word(string v) { return Prose.Contains(v.TrimEnd('.', ',', ';', ':', '!', '?', ')')); }
    }
}
