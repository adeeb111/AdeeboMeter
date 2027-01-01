// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Terminal at work (14 Dec 2026, from Adeeb's day with tech-support files under /mnt/c/...): what got in the way, fixed.
//   - allow <folder>   a folder you choose becomes writable (asked once, kept in Settings) - save results beside the source
//                      instead of only in /data. Never a whole drive, Windows, Program Files or your user folder itself
//   - where            this shell: what it is (AdeeboMeter's own commands, no other programs), where you are on the disk, what
//                      you can write, and how the Windows paths map
//   - peek <pattern> <file>   matches with line numbers and 2 lines around, 50 at most, any file size
//   - redact [file]    the same text with passwords, keys, communities and tokens masked - the file itself is never changed
//   - numbers on|off   the line numbers on the right
//   - a line that starts with a copied prompt (user@host:~$, PS C:\>, A:node#) or holds a placeholder (..., <file>) isn't run:
//     it says why and puts the cleaned line back in the box for you to check
//   - "no such file" says the names in that folder that come close
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        // ---------- folders you allowed: writable like /data, with the same checks (no link out, no name ending in a dot or space)
        internal static List<string> ShAllowed()
        {
            return (Cfg.ShWrite ?? "").Split('|').Where(z => z.Length > 3).Select(z => z.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        internal static bool InWritable(string real)
        {
            if (InData(real)) return true;
            foreach (var root in ShAllowed()) if (Within(root, real)) return true;
            return false;
        }
        // real is root or inside it, by every part of the way: never through a link, a device name or a name Windows would trim
        static bool Within(string root, string real)
        {
            if (string.IsNullOrEmpty(real) || string.IsNullOrEmpty(root)) return false;
            try
            {
                string d = Path.GetFullPath(root).TrimEnd('\\') + "\\", f = Path.GetFullPath(real).TrimEnd('\\') + "\\";
                if (!f.StartsWith(d, StringComparison.OrdinalIgnoreCase)) return false;
                if (LinkAt(d.TrimEnd('\\'))) return false;   /* the allowed folder itself turned into a link since */
                string walk = d.TrimEnd('\\');
                foreach (var part in f.Substring(d.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal)) return false;
                    if (Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\..*)?$", RegexOptions.IgnoreCase)) return false;
                    walk = Path.Combine(walk, part);
                    if (LinkAt(walk)) return false;
                }
                string ff = f.TrimEnd('\\'); if (File.Exists(ff) && LinkId(ff) != null) return false;
                return true;
            }
            catch (ArgumentException) { return false; } catch (NotSupportedException) { return false; } catch (PathTooLongException) { return false; }
        }
        // a folder that may not be allowed as a whole: a drive, Windows, Program Files, ProgramData, the user folder and AppData
        internal static string NotAllowable(string real)
        {
            string f; try { f = Path.GetFullPath(real).TrimEnd('\\'); } catch (Exception e) { if (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) return "not a folder name"; throw; }
            if (f.Length <= 3) return "a whole drive";
            foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            {
                string sp; try { sp = Environment.GetFolderPath(sf); } catch (PlatformNotSupportedException) { continue; }
                if (string.IsNullOrEmpty(sp)) continue; sp = sp.TrimEnd('\\');
                if (string.Equals(f, sp, StringComparison.OrdinalIgnoreCase)) return "a folder Windows or your account needs whole";
                if (sf != Environment.SpecialFolder.UserProfile && f.StartsWith(sp + "\\", StringComparison.OrdinalIgnoreCase)) return "inside " + sp + " - Windows' and the apps' own files";
            }
            if (LinkAt(f)) return "a link to somewhere else";
            return null;
        }
        // the shell's name for a real folder: /data/..., ~/..., /mnt/c/...
        string ShName(string real)
        {
            string r = real.TrimEnd('\\'), dd = Program.DataDir.TrimEnd('\\'), h = Home.TrimEnd('\\');
            if (r.StartsWith(dd, StringComparison.OrdinalIgnoreCase)) return "/data" + r.Substring(dd.Length).Replace('\\', '/');
            if (h != "" && r.StartsWith(h, StringComparison.OrdinalIgnoreCase)) return "~" + r.Substring(h.Length).Replace('\\', '/');
            if (r.Length >= 2 && r[1] == ':') return "/mnt/" + char.ToLowerInvariant(r[0]) + r.Substring(2).Replace('\\', '/');
            return r;
        }
        int AllowCmd(List<string> args, ShCtx c)
        {
            if (args.Count == 0 || args[0] == "-l" || args[0] == "--list")
            {
                OL(c, "You can write in:", ShBlue);
                OL(c, "  /data" + "   (AdeeboMeter's own folder, always)", ShFg);
                foreach (var a in ShAllowed()) OL(c, "  " + ShName(a) + "   (" + a + ")", ShGreen);
                if (ShAllowed().Count == 0) OL(c, "  allow <folder> adds one - say, the ticket folder you're working in, to save results beside the files", ShDim);
                return 0;
            }
            bool remove = args[0] == "-r" || args[0] == "--remove";
            string target = remove ? (args.Count > 1 ? args[1] : null) : args[0];
            if (target == null) { Err(c, "allow -r <folder>: which folder"); return 2; }
            string real = Real(Abs(target));
            if (remove)
            {
                var keep = ShAllowed(); int n = keep.RemoveAll(z => real != null && string.Equals(z, real.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                if (n == 0) { Err(c, "allow: " + target + " wasn't allowed (allow lists them)"); return 1; }
                Cfg.ShWrite = string.Join("|", keep); Ui(delegate { Cfg.Save(); }); OL(c, target + " is read-only again", ShGreen); return 0;
            }
            if (real == null || !Directory.Exists(real)) { Err(c, "allow: " + target + ": not a folder on a disk" + Near(target)); return 1; }
            string why = NotAllowable(real); if (why != null) { Err(c, "allow: " + target + ": not this one - " + why + ". Pick a folder inside it (a ticket or project folder)"); return 1; }
            if (ShAllowed().Any(z => string.Equals(z, real.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) { OL(c, target + " is already writable", ShDim); return 0; }
            if (c.Job.Bg || c.Script) { Err(c, "allow: type it yourself at the prompt - a script can't allow a folder"); return 1; }
            string ans = ShAsk("Let Terminal create, change and delete files in " + real + " and everything inside it? [y/N] ", false);
            if (!(ans ?? "").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { OL(c, "not allowed - nothing changed", ShDim); return 1; }
            var l = ShAllowed(); l.Add(real.TrimEnd('\\')); Cfg.ShWrite = string.Join("|", l.Take(20)); Ui(delegate { Cfg.Save(); });
            OL(c, ShName(real) + " is writable now (allow -r " + ShName(real) + " takes it back)", ShGreen);
            return 0;
        }
        int WhereCmd(ShCtx c)
        {
            OL(c, "Terminal · AdeeboMeter " + Program.Version + " - an emulated Linux shell: every command is AdeeboMeter's own code; no cmd, PowerShell, WSL or other program runs", ShBlue);
            string cwd = Env.Cwd, real = Real(cwd);
            OL(c, "  here      " + cwd + (real != null ? "   =  " + real : "   (one of AdeeboMeter's own folders - pages, tools)") + (real != null ? (InWritable(real) ? "   writable" : "   read-only") : ""), ShFg);
            OL(c, "  write in  /data  (" + Program.DataDir + ")" + string.Concat(ShAllowed().Select(a => "  ·  " + ShName(a))), ShGreen);
            OL(c, "  read      ~ = " + Home + "  ·  /mnt/c = C:\\  ·  /mnt/d = D:\\ ...  - paste a Windows path as it is (C:\\x\\y works)", ShFg);
            OL(c, "  allow <folder> makes a folder writable (say, your ticket folder) · allow lists them · allow -r <folder> takes one back", ShDim);
            OL(c, "  big files: cat, grep, head, tail, wc, peek, sed, awk, cut, uniq, nl and rev read any size line by line; sort and tac stop at 20 MB - give the file to the command (sed x big.log), not through cat |", ShDim);
            return 0;
        }
        // matches with their line numbers and a little around them, 50 at most - grep -n -C 2 -m 50 underneath
        int PeekCmd(List<string> args, ShCtx c)
        {
            if (args.Count < 2) { Err(c, "peek <pattern> <file>  - matches with line numbers and 2 lines around, the first 50 (case doesn't matter)"); return 2; }
            var g = new List<string> { "-n", "-i", "-C", "2", "-m", "50", "--", args[0] }; g.AddRange(args.Skip(1));
            return Grep(g, c);
        }
        // passwords, keys and tokens masked; the original never changed. A file, or what a pipe sends
        /* 22 Dec: the rules are in Masker.cs; what the terminal hides anyway (sign-in headers, --token x, user:password@) goes on top and counts too */
        static int Stars(string s) { int n = 0; for (int i = s.IndexOf("****", StringComparison.Ordinal); i >= 0; i = s.IndexOf("****", i + 4, StringComparison.Ordinal)) n++; return n; }
        internal static string Redact(string text, out int hits)
        {
            string s = Masker.Text(text, out hits); int had = Stars(s), at = 0; var sb = new StringBuilder(s.Length + 16);   /* a line at a time: over a whole log one pattern ran into its 5 s limit */
            while (at < s.Length) { int e = s.IndexOf('\n', at); e = e < 0 ? s.Length : e + 1; sb.Append(ShScrub(s.Substring(at, e - at), false)); at = e; } s = sb.ToString(); hits += Math.Max(0, Stars(s) - had); return s;
        }
        int RedactCmd(List<string> args, ShCtx c)
        {
            string text = args.Count == 0 ? (NoInput(c) ? null : c.Stdin) : ReadAll(args[0], c);
            if (text == null) { if (args.Count == 0) Err(c, "redact <file>  (or: cat file | redact) - shows the text with passwords, keys and communities as ****; the file is never changed. Keep it with  redact f > f.redacted.txt"); return 1; }
            int hits; string r = Redact(text, out hits);
            O(c, r.EndsWith("\n", StringComparison.Ordinal) || r == "" ? r : r + "\n", ShFg);
            Err0(c, "redact: " + hits + " secret" + (hits == 1 ? "" : "s") + " masked - look it over before you share it", ShDim);
            return 0;
        }
        void Err0(ShCtx c, string s, Color col) { if (c.Out.Screen) O(c, s + "\n", col); else Err(c, s); }
        int NumbersCmd(List<string> args, ShCtx c)
        {
            if (args.Count == 0) { OL(c, "line numbers: " + (Cfg.ShNumbers ? "on" : "off") + "  (numbers on | numbers off)", ShFg); return 0; }
            bool on = args[0] == "on"; if (!on && args[0] != "off") { Err(c, "numbers on | numbers off"); return 2; }
            Cfg.ShNumbers = on; Ui(delegate { term.Numbers = on; term.Invalidate(); Cfg.Save(); }); return 0;
        }

        // ---------- a copied prompt or a placeholder: not run, explained, the cleaned line put back
        static readonly Regex PromptRx = new Regex(@"^\s*(?:[\w.-]+@[\w.-]+:[^\s$#]*[$#]\s+|\[[^\]\n]{1,60}\][$#]\s+|\$\s+|PS [A-Za-z]:\\[^>\n]*>\s*|[A-Za-z]:\\[^>\n]*>\s*|\*?[AB]:[\w.@-]*#\s+)", RegexOptions.Compiled);
        // 17 Dec: a whole terminal session pasted (prompts, commands and their output) - only the commands are kept: the text
        // after each prompt, with its "> " continuation lines. null when nothing in it is a prompt (a script), or every line is
        // one (CopiedPrompt cleans those). dropped = the output lines left out.
        internal static List<string> TranscriptCommands(List<string> lines, out int dropped)
        {
            dropped = 0; int prompts = lines.Count(l => PromptRx.IsMatch(l));
            if (prompts == 0 || prompts == lines.Count) return null;
            var keep = new List<string>(); bool inCmd = false;
            foreach (var l in lines)
            {
                var m = PromptRx.Match(l);
                if (m.Success) { string cmd = l.Substring(m.Length).Trim(); if (cmd != "") { keep.Add(cmd); inCmd = true; } else inCmd = false; continue; }
                if (inCmd && l.StartsWith(">", StringComparison.Ordinal)) { keep[keep.Count - 1] += "\n" + l.Substring(1).TrimStart(); continue; }
                inCmd = false; dropped++;
            }
            return keep;
        }
        internal static string CopiedPrompt(string line, out string why)
        {
            why = null; var m = PromptRx.Match(line ?? "");
            if (m.Success && m.Length < line.Length) { why = "it starts with a copied prompt (" + m.Value.Trim() + ")"; return line.Substring(m.Length); }
            var ph = Regex.Match(line ?? "", @"(?:^|\s)(\.\.\.|…|<(?:file|filename|path|folder|dir|host|ip|name|your[\w-]*)>)(?=\s|$)", RegexOptions.IgnoreCase);
            if (ph.Success) { why = "\"" + ph.Groups[1].Value + "\" looks like a placeholder from instructions - put the real name there"; return line; }
            return null;
        }
        // ---------- "no such file": the names in that folder that come close
        string Near(string f)
        {
            try
            {
                string v = Abs(f); int cut = v.LastIndexOf('/'); string dir = cut <= 0 ? "/" : v.Substring(0, cut), name = v.Substring(cut + 1);
                string real = Real(dir); if (real == null || !Directory.Exists(real) || name == "") return "";
                var t = System.Threading.Tasks.Task.Factory.StartNew(() => Directory.EnumerateFileSystemEntries(real).Take(2000).Select(Path.GetFileName).ToList());
                if (!t.Wait(800)) return "";
                string low = name.ToLowerInvariant();
                var close = t.Result.Select(n => new { n, d = n.ToLowerInvariant().Contains(low) || low.Contains(n.ToLowerInvariant()) ? 0 : EditDist(low, n.ToLowerInvariant(), 4) })
                    .Where(z => z.d <= 3).OrderBy(z => z.d).ThenBy(z => z.n.Length).Take(4).Select(z => z.n.IndexOf(' ') >= 0 ? "\"" + z.n + "\"" : z.n).ToList();
                return close.Count > 0 ? " - close: " + string.Join("  ", close) : "";
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return ""; }
        }
        // the colours of plain output: errors red, warnings amber, good words green, addresses cyan, times purple, sizes blue
        static readonly Regex HlRx = new Regex(
            @"(?<bad>\b(?:error|errors|err|fail(?:ed|ure|s)?|denied|refused|unreachable|timed? ?out|down|critical|dropped|drops?|loss|invalid|mismatch|not found)\b)" +
            @"|(?<warn>\b(?:warn(?:ing)?|retry|retrying|degraded|flap(?:ping)?|deprecated)\b)" +
            @"|(?<ok>\b(?:ok|up|success(?:ful)?|established|connected|passed|active|enabled)\b)" +
            @"|(?<ip>\b(?:\d{1,3}\.){3}\d{1,3}(?:/\d{1,2})?\b|\b(?:[0-9a-f]{1,4}:){2,7}[0-9a-f]{1,4}(?:/\d{1,3})?\b|\b(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}\b)" +
            @"|(?<time>\b\d{4}[-/]\d\d[-/]\d\d(?:[T ]\d\d:\d\d(?::\d\d(?:\.\d+)?)?)?\b|\b\d\d:\d\d:\d\d(?:\.\d+)?\b)" +
            @"|(?<num>\b\d+(?:\.\d+)?\s?(?:ms|us|%|[KMGT]i?B|[kMG]bps|bps|dBm|dB|pps)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
        // a bad word that says there is none of it ("0% packet loss", "no errors", "drops: 0") or a speed ("Down 45 Mb/s") isn't red (1 Jan 2027)
        static readonly Regex HlNo = new Regex(@"(?:(?<![\d.,])0(?:[.,]0+)?\s?%?|\b(?:no|none|without|zero|never))\s+(?:packets?\s+|replies\s+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        static readonly Regex HlZero = new Regex(@"^\s*[:=]?\s*(?:0(?:[.,]0+)?\s*%?(?![\d.,])|none\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        static readonly Regex HlSpeed = new Regex(@"^\s*:?\s*[\d.,]+\s?(?:[kMGT]?i?[bB](?:it)?(?:ps|/s)?)\b", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        static bool HlNone(string t, Match m)
        {
            string before = t.Substring(Math.Max(0, m.Index - 24), Math.Min(24, m.Index)), after = t.Substring(m.Index + m.Length, Math.Min(24, t.Length - m.Index - m.Length));
            return HlNo.IsMatch(before) || HlZero.IsMatch(after) || m.Value.Equals("down", StringComparison.OrdinalIgnoreCase) && HlSpeed.IsMatch(after);
        }
        internal List<TermView.Seg> ShHighlight(string t)
        {
            var ms = HlRx.Matches(t); if (ms.Count == 0) return null;
            var o = new List<TermView.Seg>(); int at = 0;
            foreach (Match m in ms)
            {
                if (m.Index > at) o.Add(new TermView.Seg(t.Substring(at, m.Index - at), ShFg));
                Color col = m.Groups["bad"].Success ? (HlNone(t, m) ? ShFg : ShRed) : m.Groups["warn"].Success ? ShAmber : m.Groups["ok"].Success ? ShGreen : m.Groups["ip"].Success ? ShCyan : m.Groups["time"].Success ? ShPurple : ShBlue;
                o.Add(new TermView.Seg(m.Value, col)); at = m.Index + m.Length;
            }
            if (at < t.Length) o.Add(new TermView.Seg(t.Substring(at), ShFg));
            return o;
        }
        // grep on the screen: the matched part stands out
        void GrepOut(ShCtx c, string pre, string x, Regex rx)
        {
            if (!c.Out.Screen || rx == null || x.Length > 4000) { OL(c, pre + x); return; }
            if (pre != "") O(c, pre, ShPurple);
            int at = 0;
            foreach (Match m in rx.Matches(x)) { if (m.Length == 0) continue; if (m.Index > at) O(c, x.Substring(at, m.Index - at), ShFg); O(c, m.Value, ShAmber); at = m.Index + m.Length; }
            O(c, (at < x.Length ? x.Substring(at) : "") + "\n", ShFg);
        }
    }
}
