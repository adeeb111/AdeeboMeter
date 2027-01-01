// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // Terminal, the deeper half (Adeeb, 29 Nov: "lacking a lot of pipe sorting, searching and Linux features ... networking/system
    // commands, deeper commands"). What a Linux user reaches for, written here - never another program:
    // - text: tac paste column fold comm diff split strings expr bc numfmt xxd od jq
    // - the shell: [[ ]], alias / unalias, tool <id> (a Toolbox tool by name), cal, file
    // - network: ping (Linux's own output), mtr, dig +short / @server, whois, nc -zv, telnet, openssl s_client, iwconfig, iw,
    //   nmcli, ethtool, resolvectl, lsof -i; /etc/hosts and /etc/resolv.conf as files
    // - the system: pgrep, lsusb, lspci, dmesg, journalctl, systemctl / service, sensors, vmstat, iostat, last, hostnamectl,
    //   timedatectl, crontab -l
    // All of it reads only: nothing here stops a program, changes a service or scans another machine. Where Windows has no honest
    // twin of a Linux figure, the command says so instead of printing a made-up one.
    sealed partial class FullView
    {
        int MoreCmd(string cmd, List<string> a, ShCtx c)
        {
            switch (cmd)
            {
                case "tac": { var l = InLines(Files(a), c); if (l == null) return 1; for (int i = l.Count - 1; i >= 0; i--) OL(c, l[i]); return 0; }
                case "paste": return Paste(a, c);
                case "column": return Column(a, c);
                case "fold": return Fold(a, c);
                case "comm": return Comm(a, c);
                case "diff": return Diff(a, c);
                case "split": return SplitCmd(a, c);
                case "strings": return Strings(a, c);
                case "expr": return Expr(a, c);
                case "bc": return Bc(a, c);
                case "numfmt": return Numfmt(a, c);
                case "xxd": case "hexdump": return Xxd(a, c, cmd == "hexdump");
                case "od": return Od(a, c);
                case "jq": return Jq(a, c);
                case "[[": return DblTest(a, c);
                case "alias": return Alias(a, c);
                case "unalias": { if (a.Contains("-a")) { lock (shAliases) shAliases.Clear(); return 0; } int ex = 0; foreach (var n in a) lock (shAliases) if (!shAliases.Remove(n)) { Err(c, "unalias: " + n + ": not found"); ex = 1; } return ex; }
                case "am": return AmCmd(a, c);
                case "capture": return CaptureCmd(a, c);
                case "replay": return ReplayCmd(a, c);
                case "worldoutages": return WorldOutCmd(a, c);
                case "tool": { if (a.Count == 0) { Err(c, "usage: tool <id> [inputs...]   - a Toolbox tool by its name (tools lists them)"); return 2; } var t = shTools.FirstOrDefault(x => string.Equals(x.Id, a[0], StringComparison.OrdinalIgnoreCase)); if (t == null) { Err(c, "tool: " + a[0] + ": no such tool - tools lists them"); return 127; } return RunTool(t, a.Skip(1).ToList(), c); }
                case "cal": return Cal(a, c);
                case "file": return FileType(a, c);
                // ping host N [ms] (no flags, a count after the host) is the Toolbox's sustained ping, as before - scripts use it; flags or a host alone: Linux's ping
                case "ping": if (a.Count >= 2 && a.All(z => !z.StartsWith("-", StringComparison.Ordinal)) && Regex.IsMatch(a[1], @"^\d+$")) return ToolAs("ping", a, c, null); return Ping(a, c);
                case "mtr": { var pos = Files(a); var h = pos.FirstOrDefault(z => !Regex.IsMatch(z, @"^\d+$")); if (h == null) { Err(c, "usage: mtr <host> [minutes]"); return 2; } var mins = pos.FirstOrDefault(z => Regex.IsMatch(z, @"^\d+$") && a.IndexOf(z) > 0 && a[a.IndexOf(z) - 1] != "-c"); return ToolAs("mtr", mins != null ? new List<string> { h, mins } : new List<string> { h }, c, null); }   /* -c N (Linux's count) is dropped; a plain number after the host is minutes, as the tool takes */
                case "dig": return Dig(a, c);
                case "whois": return Whois(a, c);
                case "nc": case "netcat": case "ncat": return Nc(a, c);
                case "telnet": return Telnet(a, c);
                case "openssl": return OpenSsl(a, c);
                case "iwconfig": return IwConfig(c);
                case "iw": return Iw(a, c);
                case "nmcli": return Nmcli(a, c);
                case "ethtool": return Ethtool(a, c);
                case "resolvectl": case "systemd-resolve": return Resolvectl(c);
                case "lsof": if (a.Any(z => z.StartsWith("-i", StringComparison.Ordinal))) { if (c.Out.Screen) OL(c, "lsof -i: network connections and the program behind each (the same as ss -tuanp)", ShDim); return Ss(new List<string> { "-tuanp" }, c, false); } Err(c, "lsof: only lsof -i here - Windows doesn't show another program's open files without admin"); return 1;
                case "tcpdump": Err(c, "tcpdump: live capture is AdeeboMeter's Live capture page (Wireshark's tshark does the decoding) - type  open live"); return 1;
                case "nmap": Err(c, "nmap: AdeeboMeter doesn't port-scan other machines. One port: nc -zv host port. Devices on your own network: the sweep tool (it asks first)."); return 1;
                case "pgrep": return Pgrep(a, c);
                case "pkill": case "killall": Err(c, cmd + ": the Terminal never stops Windows programs - Task Manager (Ctrl+Shift+Esc) does"); return 1;
                case "lsusb": return LsDev("USB", c);
                case "lspci": return LsDev("PCI", c);
                case "dmesg": return Journal(new List<string> { "-k" }.Concat(a).ToList(), c, true);
                case "journalctl": return Journal(a, c, false);
                case "systemctl": return Systemctl(a, c);
                case "service": { if (a.Contains("--status-all")) return ServiceAll(c); if (a.Count >= 2 && a[1] == "status") return Systemctl(new List<string> { "status", a[0] }, c); Err(c, "service: --status-all, or service <name> status - starting and stopping services needs admin and isn't done here"); return 1; }
                case "sensors": return Sensors(c);
                case "vmstat": return Vmstat(a, c);
                case "iostat": return Iostat(c);
                case "last": return Last(c);
                case "hostnamectl": return Hostnamectl(c);
                case "timedatectl": return Timedatectl(c);
                case "crontab": OL(c, "no crontab for " + Environment.UserName); if (c.Out.Screen) OL(c, "Windows keeps scheduled jobs in Task Scheduler (taskschd.msc); the Security checkup's 'Scheduled tasks' line names the odd ones.", ShDim); return 1;
            }
            return int.MinValue;
        }

        // ================================================================== sort's helpers (FullView.Shell.cs)
        // 10K < 2M < 1G (powers of 1024, as GNU sort -h); a plain number stays itself
        internal static double HumanNum(string s)
        {
            var m = Regex.Match(s ?? "", @"^\s*(-?\d+(?:\.\d+)?)\s*([KMGTPE]?)", RegexOptions.IgnoreCase); if (!m.Success) return double.MinValue;
            double v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); int p = "KMGTPE".IndexOf(char.ToUpperInvariant(m.Groups[2].Value.Length > 0 ? m.Groups[2].Value[0] : ' ')) + 1;
            return v * Math.Pow(1024, p);
        }
        // v1.2 < v1.10: runs of digits compare as numbers
        internal static int VersionCmp(string a, string b) { return VersionCmp(VersionParts(a), VersionParts(b)); }
        static List<string> VersionParts(string s) { return Regex.Matches(s ?? "", @"\d+|\D+").Cast<Match>().Select(m => m.Value).ToList(); }
        static int VersionCmp(List<string> pa, List<string> pb)
        {
            for (int i = 0; i < Math.Min(pa.Count, pb.Count); i++)
            {
                bool da = char.IsDigit(pa[i][0]), db = char.IsDigit(pb[i][0]); int r;
                if (da && db) { string x = pa[i].TrimStart('0'), y = pb[i].TrimStart('0'); r = x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y); }
                else r = string.CompareOrdinal(pa[i], pb[i]);
                if (r != 0) return r;
            }
            return pa.Count.CompareTo(pb.Count);
        }

        // ================================================================== text
        static string OptVal(List<string> a, string opt, string def)
        {
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] == opt && i + 1 < a.Count) { string v = a[i + 1]; a.RemoveRange(i, 2); return v; }
                if (a[i].StartsWith(opt, StringComparison.Ordinal) && a[i].Length > opt.Length && !opt.StartsWith("--", StringComparison.Ordinal)) { string v = a[i].Substring(opt.Length); a.RemoveAt(i); return v; }
                if (opt.StartsWith("--", StringComparison.Ordinal) && a[i].StartsWith(opt + "=", StringComparison.Ordinal)) { string v = a[i].Substring(opt.Length + 1); a.RemoveAt(i); return v; }
            }
            return def;
        }
        /* 19 Dec (T107-3): read left to right - "\\n" is a backslash then n, never a backslash then a newline */
        static string Unesc(string s) { return ShUnesc(s, false); }
        /* the shell's one escape reader (paste, column, tr): \t \n \r \f \v \\ read left to right; \0 is a NUL, or nothing when keepNul is false */
        internal static string ShUnesc(string s, bool keepNul)
        {
            var sb = new StringBuilder(); s = s ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[++i];
                    switch (c) { case 't': sb.Append('\t'); break; case 'n': sb.Append('\n'); break; case 'r': sb.Append('\r'); break; case 'f': sb.Append('\f'); break; case 'v': sb.Append('\v'); break; case '\\': sb.Append('\\'); break; case '0': if (keepNul) sb.Append('\0'); break; default: sb.Append('\\').Append(c); break; }
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
        int Paste(List<string> a, ShCtx c)
        {
            a = new List<string>(a); bool serial = false; string d = null;
            for (int i = 0; i < a.Count; i++) { var m = Regex.Match(a[i], @"^-(s*)(d(.*))?(s*)$"); if (!m.Success || a[i] == "-") continue; if (m.Groups[1].Value != "" || m.Groups[4].Value != "") serial = true; if (m.Groups[2].Success) { d = m.Groups[3].Value; if (d == "" && i + 1 < a.Count) { d = a[i + 1]; a.RemoveAt(i + 1); } } a.RemoveAt(i--); }
            if (a.Remove("--serial")) serial = true; d = Unesc(OptVal(a, "--delimiters", d ?? "\t")); if (d == "") d = "\t";
            var files = Files(a); if (files.Count == 0) files.Add("-");
            var cols = new List<List<string>>(); foreach (var f in files) { var t = f == "-" ? (NoInput(c) ? null : c.Stdin) : ReadAll(f, c); if (t == null) return 1; cols.Add(SplitLines(t).ToList()); }
            { int dash = files.Count(z => z == "-"); if (dash > 1 && !serial) { int nth = 0; for (int k = 0; k < files.Count; k++) if (files[k] == "-") { int at = nth++; cols[k] = cols[k].Where((z, i) => i % dash == at).ToList(); } } }   /* paste - - -: the lines are dealt out in turn, three to a row (each column repeated them all) */
            if (serial) { foreach (var col in cols) { var sb = new StringBuilder(); for (int i = 0; i < col.Count; i++) { if (i > 0) sb.Append(d[(i - 1) % d.Length]); sb.Append(col[i]); } OL(c, sb.ToString()); } return 0; }
            int rows = cols.Max(z => z.Count);
            for (int r = 0; r < rows; r++) { var sb = new StringBuilder(); for (int k = 0; k < cols.Count; k++) { if (k > 0) sb.Append(d[(k - 1) % d.Length]); if (r < cols[k].Count) sb.Append(cols[k][r]); } OL(c, sb.ToString()); }
            return 0;
        }
        int Column(List<string> a, ShCtx c)
        {
            a = new List<string>(a); string sep = OptVal(a, "-s", null), osep = OptVal(a, "-o", "  "); bool table = a.Remove("-t");
            var l = InLines(Files(a), c); if (l == null) return 1;
            if (!table) { foreach (var x in l) OL(c, x); return 0; }
            var rows = l.Where(z => z.Trim() != "").Select(z => sep != null ? z.Split(new[] { Unesc(sep) }, StringSplitOptions.None) : Regex.Split(z.Trim(), @"\s+")).ToList();
            int n = rows.Count == 0 ? 0 : rows.Max(z => z.Length); var w = new int[n];
            foreach (var r in rows) for (int k = 0; k < r.Length; k++) w[k] = Math.Max(w[k], r[k].Length);
            foreach (var r in rows) OL(c, string.Join(osep, r.Select((v, k) => k == r.Length - 1 ? v : v.PadRight(w[k]))).TrimEnd());
            return 0;
        }
        int Fold(List<string> a, ShCtx c)
        {
            a = new List<string>(a); int w; if (!int.TryParse(OptVal(a, "-w", OptVal(a, "--width", "80")), out w) || w < 1) { Err(c, "fold: -w needs a width"); return 2; } bool spaces = a.Remove("-s");
            var l = InLines(Files(a), c); if (l == null) return 1;
            foreach (var x in l)
            {
                string s = x; if (s.Length == 0) { OL(c, ""); continue; }
                while (s.Length > w) { int cut = w; if (spaces) { int sp = s.LastIndexOf(' ', w - 1); if (sp > 0) cut = sp + 1; } OL(c, s.Substring(0, cut)); s = s.Substring(cut); }
                OL(c, s);
            }
            return 0;
        }
        int Comm(List<string> a, ShCtx c)
        {
            string fl = string.Concat(a.Where(z => Regex.IsMatch(z, @"^-[123]+$")).Select(z => z.Substring(1))); var files = a.Where(z => !Regex.IsMatch(z, @"^-[123]+$")).ToList();   /* -12 is flags here, not a number */
            if (files.Count != 2) { Err(c, "usage: comm [-123] file1 file2   (both sorted)"); return 2; }
            var x = InLines(new List<string> { files[0] }, c); var y = InLines(new List<string> { files[1] }, c); if (x == null || y == null) return 1;
            bool s1 = fl.Contains('1'), s2 = fl.Contains('2'), s3 = fl.Contains('3'); int i = 0, j = 0;
            Action<int, string> put = (col, v) => { if ((col == 1 && s1) || (col == 2 && s2) || (col == 3 && s3)) return; int tabs = (col >= 2 && !s1 ? 1 : 0) + (col == 3 && !s2 ? 1 : 0); OL(c, new string('\t', tabs) + v); };
            while (i < x.Count || j < y.Count)
            {
                int r = i >= x.Count ? 1 : j >= y.Count ? -1 : string.CompareOrdinal(x[i], y[j]);
                if (r < 0) put(1, x[i++]); else if (r > 0) put(2, y[j++]); else { put(3, x[i]); i++; j++; }
            }
            return 0;
        }
        // diff: the classic hunks (2c2 < ---) or -u unified with 3 lines of context; -q says only whether, -i / -w loosen the compare
        int Diff(List<string> a, ShCtx c)
        {
            a = new List<string>(a); int cx = 3; { int ui = a.FindIndex(z => Regex.IsMatch(z, @"^(-U|--unified=)\d*$")); if (ui >= 0) { string v = Regex.Match(a[ui], @"\d+$").Value; if (v == "" && ui + 1 < a.Count) { v = a[ui + 1]; a.RemoveAt(ui + 1); } if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out cx)) { Err(c, "diff: -U needs a number of lines"); return 2; } a[ui] = "-u"; } }
            bool uni = a.Remove("-u") | a.Remove("--unified"), brief = a.Remove("-q") | a.Remove("--brief"), ic = a.Remove("-i"), ws = a.Remove("-w") | a.Remove("-b"); a.Remove("-a"); a.Remove("--text");
            { var odd = a.TakeWhile(z => z != "--").FirstOrDefault(z => z.Length > 1 && z[0] == '-'); if (odd != null) { Err(c, "diff: " + odd + ": not an option diff here knows (-u -U N -q -i -w -b)"); return 2; } }
            var files = Files(a); if (files.Count != 2) { Err(c, "usage: diff [-u -q -i -w] file1 file2   (- is the pipe)"); return 2; }
            var x = InLines(new List<string> { files[0] }, c); var y = InLines(new List<string> { files[1] }, c); if (x == null || y == null) return 2;
            Func<string, string> norm = s => { if (ws) s = Regex.Replace(s, @"\s+", " ").Trim(); return ic ? s.ToLowerInvariant() : s; };
            var nx = x.Select(norm).ToArray(); var ny = y.Select(norm).ToArray();
            // the lines that are the same at both ends need no table: two long files with a few changes compare (they were refused)
            int p0 = 0, z0 = 0; while (p0 < nx.Length && p0 < ny.Length && nx[p0] == ny[p0]) p0++; while (z0 < nx.Length - p0 && z0 < ny.Length - p0 && nx[nx.Length - 1 - z0] == ny[ny.Length - 1 - z0]) z0++;
            int n = nx.Length - p0 - z0, m = ny.Length - p0 - z0;
            // QA 29 Nov: 4 bytes a cell - 6 M cells is 24 MB, inside the app's budget (25 M was 100 MB)
            if ((long)n * m > 6000000) { Err(c, "diff: those files are too different to compare here (" + n + " × " + m + " lines) - narrow them first (grep, head)"); return 2; }
            var L = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) L[i, j] = nx[p0 + i] == ny[p0 + j] ? L[i + 1, j + 1] + 1 : Math.Max(L[i + 1, j], L[i, j + 1]);
            var ops = new List<KeyValuePair<char, int[]>>(); for (int i = 0; i < p0; i++) ops.Add(new KeyValuePair<char, int[]>('=', new[] { i, i }));
            {
                int i = 0, j = 0;
                while (i < n || j < m)
                {
                    if (i < n && j < m && nx[p0 + i] == ny[p0 + j]) { ops.Add(new KeyValuePair<char, int[]>('=', new[] { p0 + i, p0 + j })); i++; j++; continue; }
                    int i0 = i, j0 = j; while ((i < n || j < m) && !(i < n && j < m && nx[p0 + i] == ny[p0 + j])) { if (i < n && (j >= m || L[i + 1, j] >= L[i, j + 1])) i++; else j++; }
                    for (int k = i0; k < i; k++) ops.Add(new KeyValuePair<char, int[]>('-', new[] { p0 + k, p0 + j0 })); for (int k = j0; k < j; k++) ops.Add(new KeyValuePair<char, int[]>('+', new[] { p0 + i, p0 + k }));   /* what went, then what came, as diff prints it */
                }
            }
            for (int i = z0; i > 0; i--) ops.Add(new KeyValuePair<char, int[]>('=', new[] { nx.Length - i, ny.Length - i }));
            if (ops.All(o => o.Key == '=')) return 0;
            if (brief) { OL(c, "Files " + files[0] + " and " + files[1] + " differ"); return 1; }
            if (uni)
            {
                OL(c, "--- " + files[0], ShRed); OL(c, "+++ " + files[1], ShGreen);
                int k = 0;
                while (k < ops.Count)
                {
                    while (k < ops.Count && ops[k].Key == '=') k++; if (k >= ops.Count) break;
                    int s = Math.Max(0, k - cx), e = k;
                    while (true) { while (e < ops.Count && ops[e].Key != '=') e++; int run = 0; while (e + run < ops.Count && ops[e + run].Key == '=') run++; if (e + run >= ops.Count || run > 2 * cx) { e = Math.Min(ops.Count, e + Math.Min(run, cx)); break; } e += run; }
                    var part = ops.GetRange(s, e - s); int xs = ops[s].Value[0], ys = ops[s].Value[1], xc = part.Count(o => o.Key != '+'), yc = part.Count(o => o.Key != '-');
                    Func<int, int, string> at = (from, cnt) => cnt == 1 ? (from + 1).ToString(CultureInfo.InvariantCulture) : (cnt == 0 ? from : from + 1) + "," + cnt;   /* one line is just its number; none starts at the line before */
                    OL(c, "@@ -" + at(xs, xc) + " +" + at(ys, yc) + " @@", ShCyan);
                    for (int q = s; q < e; q++) { var o = ops[q]; if (o.Key == '=') OL(c, " " + x[o.Value[0]]); else if (o.Key == '-') OL(c, "-" + x[o.Value[0]], ShRed); else OL(c, "+" + y[o.Value[1]], ShGreen); }
                    k = e;
                }
                return 1;
            }
            for (int k = 0; k < ops.Count;)
            {
                if (ops[k].Key == '=') { k++; continue; }
                int s = k; while (k < ops.Count && ops[k].Key != '=') k++;
                var run = ops.GetRange(s, k - s); var del = run.Where(o => o.Key == '-').Select(o => o.Value[0]).ToList(); var add = run.Where(o => o.Key == '+').Select(o => o.Value[1]).ToList();
                Func<List<int>, int, string> rng = (l, before) => l.Count == 0 ? before.ToString(CultureInfo.InvariantCulture) : l.Count == 1 ? (l[0] + 1).ToString(CultureInfo.InvariantCulture) : (l[0] + 1) + "," + (l[l.Count - 1] + 1);
                int xb = ops[s].Value[0], yb = ops[s].Value[1];
                string head = del.Count > 0 && add.Count > 0 ? rng(del, xb) + "c" + rng(add, yb) : del.Count > 0 ? rng(del, xb) + "d" + yb : xb + "a" + rng(add, yb);
                OL(c, head, ShCyan); foreach (var d in del) OL(c, "< " + x[d], ShRed); if (del.Count > 0 && add.Count > 0) OL(c, "---"); foreach (var ad in add) OL(c, "> " + y[ad], ShGreen);
            }
            return 1;
        }
        int SplitCmd(List<string> a, ShCtx c)
        {
            a = new List<string>(a); int lines; if (!int.TryParse(OptVal(a, "-l", "1000"), out lines) || lines < 1) { Err(c, "split: -l needs a number of lines"); return 2; }
            { var odd = a.TakeWhile(z => z != "--").FirstOrDefault(z => z.Length > 1 && z[0] == '-'); if (odd != null) { Err(c, "split: " + odd + ": this split knows -l N (lines a piece)"); return 2; } }
            var files = Files(a); string src = files.Count > 0 ? files[0] : "-", prefix = files.Count > 1 ? files[1] : "x";
            var l = InLines(new List<string> { src }, c); if (l == null) return 1;
            int parts = (l.Count + lines - 1) / lines; if (parts > 676) { Err(c, "split: that's over 676 pieces - use a bigger -l"); return 1; }
            for (int p = 0; p < parts; p++)
            {
                string name = prefix + (char)('a' + p / 26) + (char)('a' + p % 26); string r = Real(Abs(name)); if (r == null) { Err(c, "split: " + name + ": can't write there"); return 1; }
                if (!Writable(r, name, "split", c)) return 1;
                File.WriteAllText(r, string.Join("\n", l.GetRange(p * lines, Math.Min(lines, l.Count - p * lines))) + "\n");
            }
            if (c.Out.Screen) OL(c, parts + " piece" + (parts == 1 ? "" : "s") + ": " + prefix + "aa" + (parts > 1 ? " ... " + prefix + (char)('a' + (parts - 1) / 26) + (char)('a' + (parts - 1) % 26) : ""), ShDim);
            return 0;
        }
        byte[] InBytes(List<string> files, ShCtx c)
        {
            if (files.Count == 0 || files[0] == "-") return NoInput(c) ? null : Encoding.UTF8.GetBytes(c.Stdin ?? "");
            string r = Real(Abs(files[0])); if (r == null || !File.Exists(r)) { Err(c, files[0] + ": no such file"); return null; }
            if (new FileInfo(r).Length > ShReadCap) { Err(c, files[0] + ": over 20 MB"); return null; }
            try { return File.ReadAllBytes(r); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Err(c, files[0] + ": " + e.Message); return null; }
        }
        int Strings(List<string> a, ShCtx c)
        {
            a = new List<string>(a); int min; if (!int.TryParse(OptVal(a, "-n", "4"), out min) || min < 1) min = 4;
            var b = InBytes(Files(a), c); if (b == null) return 1; var sb = new StringBuilder();
            foreach (var x in b) { if (x >= 32 && x < 127 || x == 9) sb.Append((char)x); else { if (sb.Length >= min) OL(c, sb.ToString()); sb.Clear(); } }
            if (sb.Length >= min) OL(c, sb.ToString()); return 0;
        }
        // expr: numbers + - * / %, comparisons, & |, length / substr / index, and STRING : REGEX
        int Expr(List<string> a, ShCtx c)
        {
            int i = 0, depth = 0; Func<string> orE = null, andE = null, cmpE = null, addE = null, mulE = null, prim = null;   /* QA 29 Nov: ( at most 200 deep */
            Func<string, bool> truthy = s => s != "" && s != "0";
            Func<string, long> num = s => { long v; if (!long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v)) throw new FormatException("non-integer argument: " + s); return v; };
            orE = () => { string v = andE(); while (i < a.Count && a[i] == "|") { i++; string r = andE(); v = truthy(v) ? v : truthy(r) ? r : "0"; } return v; };
            andE = () => { string v = cmpE(); while (i < a.Count && a[i] == "&") { i++; string r = cmpE(); v = truthy(v) && truthy(r) ? v : "0"; } return v; };
            cmpE = () =>
            {
                string v = addE();
                while (i < a.Count && new[] { "=", "==", "!=", "<", "<=", ">", ">=" }.Contains(a[i]))
                {
                    string op = a[i++], r = addE(); long x, y; int cmp = long.TryParse(v, out x) && long.TryParse(r, out y) ? x.CompareTo(y) : string.CompareOrdinal(v, r);
                    bool b = op == "=" || op == "==" ? cmp == 0 : op == "!=" ? cmp != 0 : op == "<" ? cmp < 0 : op == "<=" ? cmp <= 0 : op == ">" ? cmp > 0 : cmp >= 0; v = b ? "1" : "0";
                }
                return v;
            };
            addE = () => { string v = mulE(); while (i < a.Count && (a[i] == "+" || a[i] == "-")) { string op = a[i++]; long r = num(mulE()); v = checked(op == "+" ? num(v) + r : num(v) - r).ToString(CultureInfo.InvariantCulture); } return v; };
            mulE = () =>
            {
                string v = prim();
                while (i < a.Count && (a[i] == "*" || a[i] == "/" || a[i] == "%" || a[i] == ":"))
                {
                    string op = a[i++]; string rs = prim();
                    if (op == ":") { var m = Regex.Match(v, "^(?:" + BreToNet(rs.StartsWith("^", StringComparison.Ordinal) ? rs.Substring(1) : rs) + ")", RegexOptions.None, TimeSpan.FromSeconds(2)); v = !m.Success ? (Regex.IsMatch(rs, @"\\\(") ? "" : "0") : m.Groups.Count > 1 ? m.Groups[1].Value : m.Length.ToString(CultureInfo.InvariantCulture); continue; }
                    long r = num(rs); if ((op == "/" || op == "%") && r == 0) throw new FormatException("division by zero");
                    v = checked(op == "*" ? num(v) * r : op == "/" ? num(v) / r : num(v) % r).ToString(CultureInfo.InvariantCulture);
                }
                return v;
            };
            prim = () =>
            {
                if (i >= a.Count) throw new FormatException("missing argument");
                string t = a[i++];
                if (t == "(") { if (++depth > 200) throw new FormatException("( nested more than 200 deep"); string v = orE(); depth--; if (i >= a.Count || a[i] != ")") throw new FormatException("a ( isn't closed"); i++; return v; }
                if (t == "length" && i < a.Count) return a[i++].Length.ToString(CultureInfo.InvariantCulture);
                if (t == "substr" && i + 2 < a.Count) { string s = a[i++]; int p = (int)num(a[i++]), l = (int)num(a[i++]); return p < 1 || p > s.Length ? "" : s.Substring(p - 1, Math.Max(0, Math.Min(l, s.Length - p + 1))); }
                if (t == "index" && i + 1 < a.Count) { string s = a[i++], chars = a[i++]; int k = s.IndexOfAny(chars.ToCharArray()); return (k + 1).ToString(CultureInfo.InvariantCulture); }
                return t;
            };
            try { string v = orE(); if (i < a.Count) throw new FormatException("syntax error near '" + a[i] + "'"); OL(c, v); return truthy(v) ? 0 : 1; }
            catch (ArgumentException) { Err(c, "expr: not a pattern"); return 2; } catch (FormatException e) { Err(c, "expr: " + e.Message); return 2; } catch (OverflowException) { Err(c, "expr: number too big"); return 2; }
            catch (RegexMatchTimeoutException) { Err(c, "expr: the pattern took too long - stopped"); return 2; }
        }
        // bc: + - * / % ^, ( ), variables, scale=N (digits after the point - 0 by default, as bc), -l gives scale 20 and s c a l e sqrt
        int Bc(List<string> a, ShCtx c)
        {
            bool math = a.Contains("-l") || a.Contains("--mathlib"); var files = Files(a);
            string text = files.Count > 0 ? ReadAll(files[0], c) : (NoInput(c) ? null : c.Stdin); if (text == null) return 1;
            var vars = new Dictionary<string, decimal>(StringComparer.Ordinal); int scale = math ? 20 : 0; vars["scale"] = scale; int ex = 0;
            foreach (var raw in text.Split('\n', ';'))
            {
                string line = Regex.Replace(raw, @"/\*.*?\*/|#.*$", "").Trim(); if (line == "" || line == "quit") continue;
                try
                {
                    var sm = Regex.Match(line, @"^scale\s*=\s*(\d+)$"); if (sm.Success) { scale = Math.Min(28, int.Parse(sm.Groups[1].Value, CultureInfo.InvariantCulture)); vars["scale"] = scale; continue; }
                    var am = Regex.Match(line, @"^([a-z][a-z0-9_]*)\s*=(?!=)\s*(.+)$");
                    if (am.Success && (am.Groups[1].Value == "obase" || am.Groups[1].Value == "ibase")) { if (am.Groups[2].Value.Trim() == "10") continue; throw new FormatException(am.Groups[1].Value + ": this bc works in base 10 only (printf '%x' 255 shows hexadecimal, $((16#ff)) or $((0xff)) reads it)"); }   /* it was taken for a variable and the answer stayed decimal */
                    if (am.Success && am.Groups[1].Value == "scale") { decimal sv = BcEval(am.Groups[2].Value, vars, scale, math); if (sv < 0) throw new FormatException("scale can't be below 0"); scale = (int)Math.Min(28, sv); vars["scale"] = scale; continue; }
                    if (am.Success) { vars[am.Groups[1].Value] = BcEval(am.Groups[2].Value, vars, scale, math); continue; }
                    decimal v = BcEval(line, vars, scale, math); vars["last"] = v;
                    OL(c, BcFmt(v));
                }
                catch (Exception e) { if (!(e is FormatException || e is OverflowException || e is DivideByZeroException)) throw; Err(c, "bc: " + (e is DivideByZeroException ? "divide by zero" : e.Message)); ex = 1; }
            }
            return ex;
        }
        // bc cuts, it doesn't round: 2/3 with scale=2 is .66
        static int BcScale(decimal v) { return (decimal.GetBits(v)[3] >> 16) & 0xFF; }   /* 21 Dec: a number keeps its digits, as bc's do: 1.50+1 is 2.50, .5+.25 is .75 (with scale 0 they came out 2 and 0) */
        static decimal BcTrunc(decimal v, int scale)
        {
            if (BcScale(v) <= scale) return v; decimal r = decimal.Round(v, scale);
            return Math.Abs(r) > Math.Abs(v) ? r - Math.Sign(v) * new decimal(1, 0, 0, false, (byte)scale) : r;
        }
        static decimal BcPad(decimal v, int scale) { return BcScale(v) >= scale ? v : v + new decimal(0, 0, 0, false, (byte)Math.Min(28, scale)); }
        static decimal BcSqrt(decimal v, int scale)
        {
            if (v == 0) return 0; decimal x = (decimal)Math.Sqrt((double)v); if (x == 0) return 0; for (int k = 0; k < 4; k++) x = (x + v / x) / 2;
            decimal t = BcTrunc(x, scale), up = t + new decimal(1, 0, 0, false, (byte)scale); return BcPad(up <= 7e13m && up * up <= v ? up : t, scale);   /* sqrt(4) is 2, never 1.999 */
        }
        static string BcFmt(decimal v)
        {
            if (v == 0) return "0"; string s = v.ToString(CultureInfo.InvariantCulture);
            if (s.StartsWith("0.", StringComparison.Ordinal)) s = s.Substring(1); else if (s.StartsWith("-0.", StringComparison.Ordinal)) s = "-" + s.Substring(2);
            return s;
        }
        static decimal BcEval(string s, Dictionary<string, decimal> vars, int scale, bool math)
        {
            int i = 0, depth = 0; Func<decimal> add = null, mul = null, pow = null, un = null, at = null;
            Action deeper = () => { if (++depth > 200) throw new FormatException("( - or ^ nested more than 200 deep"); };   /* QA 29 Nov: a StackOverflowException can't be caught, it ends the app */
            Action ws = () => { while (i < s.Length && s[i] == ' ') i++; };
            Func<decimal, decimal> sc = v => BcTrunc(v, scale); Func<decimal, decimal, decimal> div = (x, y) => BcPad(BcTrunc(x / y, scale), scale);
            add = () => { decimal v = mul(); ws(); while (i < s.Length && (s[i] == '+' || s[i] == '-')) { char o = s[i++]; decimal r = mul(); v = o == '+' ? v + r : v - r; ws(); } return v; };
            mul = () => { decimal v = pow(); ws(); while (i < s.Length && (s[i] == '*' || s[i] == '/' || s[i] == '%')) { char o = s[i++]; decimal r = pow(); if ((o == '/' || o == '%') && r == 0) throw new DivideByZeroException(); v = o == '*' ? BcTrunc(v * r, Math.Min(BcScale(v) + BcScale(r), Math.Max(scale, Math.Max(BcScale(v), BcScale(r))))) : o == '/' ? div(v, r) : BcPad(v - div(v, r) * r, Math.Max(scale + BcScale(r), BcScale(v))); ws(); } return v; };
            pow = () => { decimal v = un(); ws(); if (i < s.Length && s[i] == '^') { i++; deeper(); decimal e = pow(); depth--; if (e != decimal.Truncate(e)) throw new FormatException("the power must be a whole number"); decimal r = 1; int n = (int)Math.Abs(e); if (n > 1000) throw new OverflowException(); for (int k = 0; k < n; k++) r *= v; return e < 0 ? div(1, r) : BcTrunc(r, Math.Min(BcScale(v) * n, Math.Max(scale, BcScale(v)))); } return v; };
            un = () => { ws(); if (i < s.Length && (s[i] == '-' || s[i] == '+')) { bool neg = s[i++] == '-'; deeper(); decimal u = un(); depth--; return neg ? -u : u; } return at(); };
            at = () =>
            {
                ws(); if (i >= s.Length) throw new FormatException("an expression is missing");
                if (s[i] == '(') { i++; deeper(); decimal v = add(); depth--; ws(); if (i >= s.Length || s[i] != ')') throw new FormatException("a ( isn't closed"); i++; return v; }
                if (char.IsDigit(s[i]) || s[i] == '.') { int st = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; return decimal.Parse(s.Substring(st, i - st), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture); }
                if (char.IsLetter(s[i]))
                {
                    int st = i; while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++; string name = s.Substring(st, i - st); ws();
                    if (i < s.Length && s[i] == '(')
                    {
                        i++; deeper(); decimal arg = add(); depth--; ws(); if (i >= s.Length || s[i] != ')') throw new FormatException("a ( isn't closed"); i++; double d = (double)arg;
                        switch (name)
                        {
                            case "sqrt": if (arg < 0) throw new FormatException("square root of a negative number"); return BcSqrt(arg, Math.Max(scale, BcScale(arg)));
                            case "length": return arg.ToString(CultureInfo.InvariantCulture).Replace("-", "").Replace(".", "").TrimStart('0').Length;
                            case "s": if (math) return sc((decimal)Math.Sin(d)); break; case "c": if (math) return sc((decimal)Math.Cos(d)); break; case "a": if (math) return sc((decimal)Math.Atan(d)); break;
                            case "l": if (math) { if (arg <= 0) throw new FormatException("log of a number that isn't positive"); return sc((decimal)Math.Log(d)); } break; case "e": if (math) return sc((decimal)Math.Exp(d)); break;
                        }
                        throw new FormatException(name + "(): not a bc function" + (math ? "" : " (s c a l e need bc -l)"));
                    }
                    decimal v; return vars.TryGetValue(name, out v) ? v : 0;
                }
                throw new FormatException("can't read '" + s.Substring(i) + "'");
            };
            decimal res = add(); ws(); if (i < s.Length) throw new FormatException("can't read '" + s.Substring(i) + "'"); return res;
        }
        int Numfmt(List<string> a, ShCtx c)
        {
            a = new List<string>(a); string to = OptVal(a, "--to", null), from = OptVal(a, "--from", null), suffix = OptVal(a, "--suffix", "");
            var vals = Files(a); if (vals.Count == 0) { var l = InLines(vals, c); if (l == null) return 1; vals = l.Where(z => z.Trim() != "").ToList(); }
            int ex = 0;
            foreach (var v0 in vals)
            {
                string v = v0.Trim(); double d;
                var m = Regex.Match(v, @"^(-?\d+(?:\.\d+)?)([KMGTPE]?)(i?)$", RegexOptions.IgnoreCase);
                if (!m.Success) { Err(c, "numfmt: invalid number: " + v); ex = 2; continue; }
                d = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); int p = "KMGTPE".IndexOf(m.Groups[2].Value.ToUpperInvariant() == "" ? " " : m.Groups[2].Value.ToUpperInvariant()) + 1;
                if (p > 0) { if (from == null) { Err(c, "numfmt: " + v + ": a suffix needs --from=si, iec or auto"); ex = 2; continue; } d *= Math.Pow(from == "si" ? 1000 : 1024, p); }
                if (to == null) { OL(c, d.ToString("0.##", CultureInfo.InvariantCulture) + suffix); continue; }
                double b = to == "si" ? 1000 : 1024; int k = 0; while (Math.Abs(d) >= b && k < 6) { d /= b; k++; }
                string unit = k == 0 ? "" : "KMGTPE"[k - 1].ToString() + (to == "iec-i" ? "i" : "");
                OL(c, (k == 0 ? d.ToString("0", CultureInfo.InvariantCulture) : Math.Abs(d) < 10 ? (Math.Ceiling(d * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) : Math.Ceiling(d).ToString("0", CultureInfo.InvariantCulture)) + unit + suffix);
            }
            return ex;
        }
        int Xxd(List<string> a, ShCtx c, bool hexdump)
        {
            a = new List<string>(a); bool plain = a.Remove("-p") | a.Remove("-ps"); int cols, len; if (!int.TryParse(OptVal(a, "-c", plain ? "30" : "16"), out cols) || cols < 1) cols = 16; cols = Math.Min(cols, 256);   /* hunters17 low: as GNU xxd (256 at most) - -c 2000000000 built a 4 GB row and i += cols overflowed */ if (!int.TryParse(OptVal(a, "-l", "-1"), out len)) len = -1;
            var b = InBytes(Files(a), c); if (b == null) return 1; if (len >= 0 && len < b.Length) Array.Resize(ref b, len);
            // QA 29 Nov: each row is copied out of the array - Skip(i) walked from the start every row on .NET Framework (quadratic)
            Func<int, int, byte[]> rowAt = (i, n) => { var r = new byte[Math.Min(n, b.Length - i)]; Array.Copy(b, i, r, 0, r.Length); return r; };
            if (plain) { for (int i = 0; i < b.Length; i += cols) { if (c.Job.Cancel) return 130; OL(c, string.Concat(rowAt(i, cols).Select(x => x.ToString("x2", CultureInfo.InvariantCulture)))); } return 0; }
            for (int i = 0; i < b.Length; i += cols)
            {
                if (c.Job.Cancel) return 130;
                var row = rowAt(i, cols); var hex = new StringBuilder();
                for (int k = 0; k < cols; k++) { hex.Append(k < row.Length ? row[k].ToString("x2", CultureInfo.InvariantCulture) : "  "); if (hexdump || k % 2 == 1) hex.Append(' '); }
                string asc = new string(row.Select(x => x >= 32 && x < 127 ? (char)x : '.').ToArray());
                OL(c, (hexdump ? i.ToString("x8", CultureInfo.InvariantCulture) + "  " : i.ToString("x8", CultureInfo.InvariantCulture) + ": ") + hex + (hexdump ? " |" + asc + "|" : " " + asc));
            }
            return 0;
        }
        int Od(List<string> a, ShCtx c)
        {
            a = new List<string>(a); string t = OptVal(a, "-t", null), addr = OptVal(a, "-A", "o"); bool chars = a.Remove("-c") || t == "c", hex1 = t == "x1", hex2 = a.Remove("-x") || t == "x2", dec = a.Remove("-d") || t == "d2" || t == "u2";
            var b = InBytes(Files(a), c); if (b == null) return 1;
            Func<int, string> ad = n => addr == "n" ? "" : (addr == "x" ? Convert.ToString(n, 16).PadLeft(7, '0') : addr == "d" ? n.ToString(CultureInfo.InvariantCulture).PadLeft(7, '0') : Convert.ToString(n, 8).PadLeft(7, '0'));
            for (int i = 0; i < b.Length; i += 16)
            {
                if (c.Job.Cancel) return 130;
                var row = new byte[Math.Min(16, b.Length - i)]; Array.Copy(b, i, row, 0, row.Length); var sb = new StringBuilder(ad(i));   /* QA 29 Nov: not Skip(i) - quadratic on .NET Framework */
                if (chars) foreach (var x in row) sb.Append(x == 10 ? "  \\n" : x == 13 ? "  \\r" : x == 9 ? "  \\t" : x == 0 ? "  \\0" : x >= 32 && x < 127 ? "   " + (char)x : " " + Convert.ToString(x, 8).PadLeft(3, '0'));
                else if (hex1) foreach (var x in row) sb.Append(" " + x.ToString("x2", CultureInfo.InvariantCulture));
                else for (int k = 0; k < row.Length; k += 2) { int w = row[k] | (k + 1 < row.Length ? row[k + 1] << 8 : 0); sb.Append(" " + (hex2 ? w.ToString("x4", CultureInfo.InvariantCulture) : dec ? w.ToString(CultureInfo.InvariantCulture).PadLeft(5) : Convert.ToString(w, 8).PadLeft(6, '0'))); }
                OL(c, sb.ToString());
            }
            if (addr != "n") OL(c, ad(b.Length));
            return 0;
        }

        // ================================================================== jq - a small, honest jq: paths (.a.b[0] .[] .["k"]), pipes,
        // keys length type values, select(expr), map(f), has("k"), -r raw strings, -c compact
        int Jq(List<string> a, ShCtx c)
        {
            a = new List<string>(a); bool raw = a.Remove("-r") | a.Remove("--raw-output"), compact = a.Remove("-c") | a.Remove("--compact-output");
            var files = Files(a); if (files.Count == 0) { Err(c, "usage: jq [-r -c] '<filter>' [file]   e.g.  curl ... | jq '.items[0].name'"); return 2; }
            string filter = files[0]; string text = files.Count > 1 ? ReadAll(files[1], c) : (NoInput(c) ? null : c.Stdin); if (text == null) return 1;
            object doc = AdeeboMeter.Json.Parse(text.Trim()); if (doc == null && text.Trim() != "null") { Err(c, "jq: the input isn't JSON"); return 2; }
            try
            {
                foreach (var v in JqRun(filter.Trim(), new List<object> { doc }))
                    OL(c, raw && v is string ? (string)v : JqWrite(v, compact ? -1 : 0));
                return 0;
            }
            catch (FormatException e) { Err(c, "jq: " + e.Message); return 3; }
        }
        [ThreadStatic] static int jqDepth;   /* QA 29 Nov: map(map(...)) and select( ) at most 64 deep, as Json.Parse - a StackOverflowException ends the app */
        static List<object> JqRun(string f, List<object> input)
        {
            if (jqDepth >= 64) throw new FormatException("filters nested more than 64 deep");
            jqDepth++;
            try
            {
                var stages = JqSplit(f, '|'); var cur = input;
                foreach (var st in stages) { var nx = new List<object>(); foreach (var v in cur) nx.AddRange(JqOne(st.Trim(), v)); cur = nx; }
                return cur;
            }
            finally { jqDepth--; }
        }
        static List<string> JqSplit(string f, char sep)
        {
            var l = new List<string>(); int depth = 0, from = 0; bool q = false;
            for (int i = 0; i < f.Length; i++) { char ch = f[i]; if (ch == '"' && (i == 0 || f[i - 1] != '\\')) q = !q; if (q) continue; if (ch == '(' || ch == '[' || ch == '{') depth++; else if (ch == ')' || ch == ']' || ch == '}') depth--; else if (ch == sep && depth == 0) { l.Add(f.Substring(from, i - from)); from = i + 1; } }
            l.Add(f.Substring(from)); return l;
        }
        static List<object> JqOne(string f, object v)
        {
            var res = new List<object>(); if (f == "" || f == ".") { res.Add(v); return res; }
            var d = v as Dictionary<string, object>; var l = v as List<object>;
            switch (f)
            {
                case "keys": if (d != null) res.Add(d.Keys.OrderBy(k => k, StringComparer.Ordinal).Cast<object>().ToList()); else if (l != null) res.Add(Enumerable.Range(0, l.Count).Select(k => (object)(double)k).ToList()); else throw new FormatException("keys of a " + JqType(v)); return res;
                case "length": res.Add(d != null ? (double)d.Count : l != null ? (double)l.Count : v is string ? (double)((string)v).Length : v == null ? 0.0 : v is double ? Math.Abs((double)v) : 0.0); return res;
                case "type": res.Add(JqType(v)); return res;
                case "values": case ".[]": if (d != null) res.AddRange(d.Values); else if (l != null) res.AddRange(l); else throw new FormatException("can't iterate over a " + JqType(v)); return res;
                case "not": res.Add(!JqTrue(v)); return res;
                case "tostring": res.Add(v is string ? v : JqWrite(v, -1)); return res;
            }
            var fm = Regex.Match(f, @"^(select|map|has)\((.*)\)$", RegexOptions.Singleline);
            if (fm.Success)
            {
                string arg = fm.Groups[2].Value.Trim();
                if (fm.Groups[1].Value == "select") { if (JqCond(arg, v)) res.Add(v); return res; }
                if (fm.Groups[1].Value == "has") { string k = arg.Trim('"'); res.Add(d != null ? d.ContainsKey(k) : l != null && Regex.IsMatch(k, @"^\d+$") && int.Parse(k, CultureInfo.InvariantCulture) < l.Count); return res; }
                var items = d != null ? d.Values.ToList() : l; if (items == null) throw new FormatException("map over a " + JqType(v));
                res.Add(items.SelectMany(x => JqRun(arg, new List<object> { x })).ToList()); return res;
            }
            if (f.StartsWith("\"", StringComparison.Ordinal) && f.EndsWith("\"", StringComparison.Ordinal) && f.Length >= 2) { res.Add(Regex.Unescape(f.Substring(1, f.Length - 2))); return res; }
            double num; if (double.TryParse(f, NumberStyles.Float, CultureInfo.InvariantCulture, out num)) { res.Add(num); return res; }
            if (!f.StartsWith(".", StringComparison.Ordinal)) throw new FormatException("this jq knows paths (.a.b[0] .[]), | , keys, length, type, values, select(), map(), has() - not '" + f + "'");
            // a path: .a .a.b .[0] .a[1] .["k"] .[] .a[]  (a trailing ? makes a missing step quiet)
            var cur = new List<object> { v }; int i = 1;
            while (i <= f.Length)
            {
                if (i >= f.Length) break;
                var next = new List<object>(); char ch = f[i];
                if (ch == '.') { i++; continue; }
                if (ch == '[')
                {
                    int e = f.IndexOf(']', i); if (e < 0) throw new FormatException("a [ isn't closed"); string inside = f.Substring(i + 1, e - i - 1).Trim(); i = e + 1;
                    foreach (var x in cur)
                    {
                        var xd = x as Dictionary<string, object>; var xl = x as List<object>;
                        if (inside == "") { if (xd != null) next.AddRange(xd.Values); else if (xl != null) next.AddRange(xl); else throw new FormatException("can't iterate over a " + JqType(x)); continue; }
                        if (inside.StartsWith("\"", StringComparison.Ordinal)) { object o; next.Add(xd != null && xd.TryGetValue(inside.Trim('"'), out o) ? o : null); continue; }
                        int n; if (!int.TryParse(inside, out n)) throw new FormatException("[" + inside + "]: a number or a \"key\"");
                        if (xl == null) { if (x == null) { next.Add(null); continue; } throw new FormatException("can't index a " + JqType(x) + " with a number"); }
                        if (n < 0) n += xl.Count; next.Add(n >= 0 && n < xl.Count ? xl[n] : null);
                    }
                }
                else
                {
                    int st = i; while (i < f.Length && (char.IsLetterOrDigit(f[i]) || f[i] == '_' || f[i] == '-' || f[i] == '$')) i++; string key = f.Substring(st, i - st); if (key == "") throw new FormatException("can't read '" + f + "'");
                    bool opt = i < f.Length && f[i] == '?'; if (opt) i++;
                    foreach (var x in cur) { var xd = x as Dictionary<string, object>; object o; if (xd != null) next.Add(xd.TryGetValue(key, out o) ? o : null); else if (x == null) next.Add(null); else if (!opt) throw new FormatException("can't index a " + JqType(x) + " with \"" + key + "\""); }
                }
                cur = next;
            }
            return cur;
        }
        static bool JqCond(string e, object v)
        {
            foreach (var op in new[] { "==", "!=", ">=", "<=", ">", "<" })
            {
                var parts = JqSplitOp(e, op); if (parts == null) continue;
                var l = JqRun(parts[0].Trim(), new List<object> { v }).FirstOrDefault(); var r = JqRun(parts[1].Trim(), new List<object> { v }).FirstOrDefault();
                int cmp = l is double && r is double ? ((double)l).CompareTo((double)r) : string.CompareOrdinal(JqWrite(l, -1), JqWrite(r, -1));
                return op == "==" ? cmp == 0 : op == "!=" ? cmp != 0 : op == ">=" ? cmp >= 0 : op == "<=" ? cmp <= 0 : op == ">" ? cmp > 0 : cmp < 0;
            }
            return JqTrue(JqRun(e, new List<object> { v }).FirstOrDefault());
        }
        static string[] JqSplitOp(string e, string op) { bool q = false; for (int i = 0; i + op.Length <= e.Length; i++) { if (e[i] == '"') q = !q; if (!q && string.CompareOrdinal(e, i, op, 0, op.Length) == 0 && !(op.Length == 1 && i + 1 < e.Length && e[i + 1] == '=')) return new[] { e.Substring(0, i), e.Substring(i + op.Length) }; } return null; }
        static bool JqTrue(object v) { return v != null && !(v is bool && !(bool)v); }
        static string JqType(object v) { return v == null ? "null" : v is bool ? "boolean" : v is double ? "number" : v is string ? "string" : v is List<object> ? "array" : "object"; }
        // 19 Dec (T13-4): every control character escaped, as JSON requires - a raw \b or U+0001 made strict parsers refuse the output
        internal static string JqStr(string s)
        {
            var sb = new StringBuilder(s.Length + 2); sb.Append('"');
            foreach (char c in s)
            {
                if (c == '\\') sb.Append("\\\\"); else if (c == '"') sb.Append("\\\"");
                else if (c == '\n') sb.Append("\\n"); else if (c == '\r') sb.Append("\\r"); else if (c == '\t') sb.Append("\\t");
                else if (c == '\b') sb.Append("\\b"); else if (c == '\f') sb.Append("\\f");
                else if (c < 0x20 || c == '\u2028' || c == '\u2029') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
        static string JqWrite(object v, int ind)
        {
            if (v == null) return "null"; if (v is bool) return (bool)v ? "true" : "false";
            if (v is double) { double d = (double)v; return d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture); }
            var s = v as string; if (s != null) return JqStr(s);
            string pad = ind < 0 ? "" : new string(' ', (ind + 1) * 2), end = ind < 0 ? "" : new string(' ', ind * 2), nl = ind < 0 ? "" : "\n", sep = ind < 0 ? ":" : ": ";
            var l = v as List<object>; if (l != null) return l.Count == 0 ? "[]" : "[" + nl + string.Join("," + nl, l.Select(x => pad + JqWrite(x, ind < 0 ? -1 : ind + 1))) + nl + end + "]";
            var d0 = v as Dictionary<string, object>; if (d0 != null) return d0.Count == 0 ? "{}" : "{" + nl + string.Join("," + nl, d0.Select(kv => pad + JqWrite(kv.Key, -1) + sep + JqWrite(kv.Value, ind < 0 ? -1 : ind + 1))) + nl + end + "}";
            return "null";
        }

        // ================================================================== the shell: [[ ]], alias
        [ThreadStatic] static HashSet<string> aliasBusy;
        static readonly Dictionary<string, string> shAliases = new Dictionary<string, string>(StringComparer.Ordinal);   /* this session only */
        int Alias(List<string> a, ShCtx c)
        {
            if (a.Count == 0) { List<KeyValuePair<string, string>> all; lock (shAliases) all = shAliases.OrderBy(k => k.Key, StringComparer.Ordinal).ToList(); foreach (var kv in all) OL(c, "alias " + kv.Key + "='" + kv.Value.Replace("'", "'\\''") + "'"); return 0; }
            int ex = 0;
            foreach (var w in a)
            {
                int eq = w.IndexOf('=');
                if (eq <= 0) { string v; lock (shAliases) if (shAliases.TryGetValue(w, out v)) OL(c, "alias " + w + "='" + v + "'"); else { Err(c, "alias: " + w + ": not found"); ex = 1; } continue; }
                string name = w.Substring(0, eq); if (!Regex.IsMatch(name, @"^[A-Za-z0-9_.:-]+$")) { Err(c, "alias: " + name + ": not a valid name"); ex = 1; continue; }
                lock (shAliases) shAliases[name] = w.Substring(eq + 1);
            }
            return ex;
        }
        // an alias: its text with the arguments after it, run in this shell (an alias can cd); never itself again inside
        int RunAlias(string name, List<string> args, ShCtx c, out bool ran)
        {
            ran = false; string text; lock (shAliases) if (!shAliases.TryGetValue(name, out text)) return 0;
            if (aliasBusy == null) aliasBusy = new HashSet<string>(); if (aliasBusy.Contains(name)) return 0;
            if (aliasBusy.Count >= 40) { ran = true; Err(c, name + ": aliases nested 40 deep - stopped (a1 runs a2 runs a3 ...)"); return 1; }   /* QA 29 Nov: a long chain can't overflow the stack */
            ran = true; aliasBusy.Add(name);
            try { return ShRunText(text + (args.Count > 0 ? " " + string.Join(" ", args.Select(ShQuote)) : ""), c); }
            finally { aliasBusy.Remove(name); }
        }
        // [[ ]]: && || ! ( ), == != (a pattern on the right unless it was quoted), =~ (a regex; BASH_REMATCH gets the groups),
        // < > on strings, and everything test knows (-f -d -z -n -eq ...)
        int DblTest(List<string> a, ShCtx c)
        {
            if (a.Count == 0 || a[a.Count - 1] != "]]") { Err(c, "[[: missing ]]"); return 2; }
            var t = a.Take(a.Count - 1).ToList(); int i = 0, depth = 0;   /* QA 29 Nov: ( and ! at most 200 deep (a StackOverflowException ends the app) */
            Action deeper = () => { if (++depth > 200) throw new FormatException("( or ! nested more than 200 deep"); };
            Func<string, string> plain = s => s.StartsWith("\u0015", StringComparison.Ordinal) ? s.Substring(1) : s;
            Func<bool> orE = null, andE = null, notE = null, prim = null;
            orE = () => { bool v = andE(); while (i < t.Count && t[i] == "||") { i++; bool r = andE(); v = v || r; } return v; };
            andE = () => { bool v = notE(); while (i < t.Count && t[i] == "&&") { i++; bool r = notE(); v = v && r; } return v; };
            notE = () => { if (i < t.Count && t[i] == "!") { i++; deeper(); bool nv = !notE(); depth--; return nv; } return prim(); };
            prim = () =>
            {
                if (i >= t.Count) throw new FormatException("an argument is missing");
                if (t[i] == "(") { i++; deeper(); bool v = orE(); depth--; if (i >= t.Count || t[i] != ")") throw new FormatException("a ( isn't closed"); i++; return v; }
                if (i + 2 < t.Count + 0 + 1 && i + 1 < t.Count && new[] { "==", "=", "!=", "=~", "<", ">" }.Contains(t[i + 1]) && i + 2 < t.Count)
                {
                    string l = plain(t[i]), op = t[i + 1], rRaw = t[i + 2], r = plain(rRaw); bool quoted = rRaw.StartsWith("\u0015", StringComparison.Ordinal); i += 3;
                    if (op == "=~")
                    {
                        Match m; try { m = Regex.Match(l, r, RegexOptions.None, TimeSpan.FromSeconds(2)); } catch (ArgumentException e) { throw new FormatException("=~ " + r + ": not a regex (" + e.Message.Split('-').Last().Trim() + ")"); }
                        lock (Env.Vars) Env.Arrs["BASH_REMATCH"] = m.Success ? m.Groups.Cast<Group>().Select(g => g.Value).ToList() : new List<string>();
                        return m.Success;
                    }
                    if (op == "<") return string.CompareOrdinal(l, r) < 0; if (op == ">") return string.CompareOrdinal(l, r) > 0;
                    bool eq = quoted ? l == r : Regex.IsMatch(l, "^" + GlobRx(r) + "$", RegexOptions.Singleline, TimeSpan.FromSeconds(2));   /* QA 29 Nov: a timeout, as =~ has */
                    return op == "!=" ? !eq : eq;
                }
                // everything else: test's own primaries (unary -f -z ..., binary -eq -lt -nt ...)
                int j = i; var piece = new List<string>(); while (j < t.Count && t[j] != "&&" && t[j] != "||" && t[j] != ")") piece.Add(plain(t[j++]));
                i = j; if (piece.Count == 1) return piece[0] != "";
                return Test(piece);
            };
            try { bool v = orE(); if (i < t.Count) throw new FormatException("unexpected '" + plain(t[i]) + "'"); return v ? 0 : 1; }
            catch (FormatException e) { Err(c, "[[: " + e.Message); return 2; }
            catch (RegexMatchTimeoutException) { Err(c, "[[: the pattern took too long - stopped"); return 2; }
        }
        // am <question> [name=value ...]: what AdeeboMeter remembers - the same answers an AI assistant gets (Memory.cs), as one
        // JSON line, so "am events_since after=0 | jq" works (20 Dec, Adeeb: "that needs to be wired in cli as well")
        int AmCmd(List<string> a, ShCtx c)
        {
            bool json = a.Contains("--json"); if (json) { a = a.Where(z => z != "--json").ToList(); if (a.Count == 0 || a[0] == "help") a = new List<string> { "catalog" }; }   /* every answer is JSON already; am help --json is the catalogue */
            if (a.Count == 0 || a[0] == "help" || a[0] == "-h" || a[0] == "--help")
            {
                OL(c, "am <question> [name=value ...]   what AdeeboMeter remembers (kept a year), as JSON (--json is accepted and changes nothing)");
                foreach (var t in Mcp.Look.Concat(Memory.Tools)) { string[] u; OL(c, "  " + t.PadRight(21) + (AgentCard.Use.TryGetValue(t, out u) ? u[0] : "")); }
                OL(c, "  catalog   every question with its inputs and what it needs, as JSON");
                OL(c, "start with:  am capabilities   (what can be asked, and whether it may be)   ·   am what_happened   (a past time in one call)");
                OL(c, "examples:  am events_since after=0 severity=major   am incidents days=30   am incidents id=4812 seconds=true");
                OL(c, "           am compare metric=internet a=today b=week   am differences hours=48   am daily_summary days=7");
                OL(c, "           am networks   am parts   am sessions kind=game   am app_compare app=chrome   am storage_growth   am sites   am readiness mode=evidence   am agents   am agent_history   am ai_cost   am can_i_start work=tests workers=16   am activity   am snapshot   am verify id=s1   am ai_lab   am correlate id=4812   am anomalies   am coverage hours=24   am mark_timeline text=\"restarted router\"   am isp_passport months=6   am app_history app=chrome days=7   am note_incident id=4812 text=\"router rebooted\"   am security_events hours=48   am privacy_log days=7   am world_snapshot   am away_summary   am app_passport app=teams");
                OL(c, "one question in full:  man incidents   ·   a long list:  limit=20, then skip=<next_skip>   ·   $? is 0 answered, 1 not allowed, 2 wrong question, 3 no answer now");
                return 0;
            }
            if (a[0] == "catalog") { OL(c, AdeeboMeter.Json.Write(Memory.Catalog())); return 0; }   /* every question with its inputs and needs, as JSON - for a planner */
            string tool = a[0].Replace('-', '_').ToLowerInvariant();
            bool look = Mcp.Look.Contains(tool);
            if (!look && !Memory.Tools.Contains(tool))
            {
                string here = tool == "whats_wrong" || tool == "where_is_the_break" ? "whatswrong --json" : tool == "diagnose" ? "diagnose <family> --json" : tool == "check_destination" ? "whatswrong site <site> --json" : tool == "packet_journey" ? "journey <site> [step] --json" : tool == "all_checks" ? "allchecks [start|stop] --json" : tool == "run_check" ? "<check> <inputs> --json (tools lists them)" : tool == "pc_report" ? "checkup healthy --json" : tool == "flush_dns" || tool.EndsWith("pin_destination", StringComparison.Ordinal) ? "the window: it changes something" : "";
                Err(c, "am: " + a[0] + (here != "" ? ": here that is " + here : ": not a question" + Mcp.NearTool(tool) + " - am help lists them")); return 2;
            }
            var args = new Dictionary<string, object>();
            foreach (var kv in a.Skip(1).Where(z => z != "--json")) { int eq = kv.IndexOf('='); if (eq <= 0) { Err(c, "am: '" + kv + "' - give name=value, for example: am " + AgentInput.Example(tool)); return 2; } args[kv.Substring(0, eq).Trim()] = kv.Substring(eq + 1); }
            var moved = new List<string>(); string wrong = Memory.BadText(args); if (wrong == "") wrong = AgentInput.Read(tool, args, moved); if (wrong != "") { Err(c, "am: " + wrong.Replace("For example: ", "For example: am ")); return 2; }   /* 22 Dec: the same reading of the inputs as an assistant's */
            var r = look ? Mcp.AskLook(tool, args, M) : Memory.Answer(tool, args, "you", M);
            if (!r.Item1) { Err(c, "am: " + r.Item2); return AgentInput.Exit(false, r.Item2); }
            OL(c, AgentInput.Finish(tool, args, moved, r.Item2)); return 0;
        }
        // 21 Dec (the agent audit): the features that had no command. One implementation each - the page's own.
        // capture start|stop|summary: the Live capture page's capture (Wireshark's tshark, this PC's own traffic, stops by itself
        // after its minutes). Started here it keeps running when you change page; capture stop or its limit ends it.
        volatile bool liveByShell;
        int CaptureCmd(List<string> a, ShCtx c)
        {
            string sub = a.Count == 0 ? "" : a[0].ToLowerInvariant();
            if (sub == "" || sub == "status")
            {
                OL(c, live.Running ? "capture: running " + (int)live.Elapsed.TotalMinutes + " min of " + Cfg.LiveMin + (liveByShell ? " (started here)" : " (the Live capture page)") : "capture: not running" + (LiveCapture.Available ? "" : " - needs Wireshark (tshark) and Npcap"));
                OL(c, "usage: capture start | stop | summary   (summary is JSON: protocols, top conversations, apps, calls, expert notes)", ShDim);
                return 0;
            }
            if (sub == "start")
            {
                if (Policy.NoCapture) { Err(c, "capture: your IT team turned capture off"); return 1; }
                if (!LiveCapture.Available) { Err(c, "capture: needs Wireshark (tshark) and Npcap - the Live capture page says how to get them"); return 1; }
                if (live.Running) { OL(c, "capture: already running"); return 0; }
                string iface; lock (M.L) iface = M.IfaceId;
                bool ok = false; try { ok = live.Start(iface); } catch (Exception e) { if (e is OutOfMemoryException) throw; Err(c, "capture: " + e.Message); return 1; }
                if (!ok) { Err(c, "capture: didn't start" + (live.Error != "" ? " - " + live.Error : "")); return 1; }
                liveByShell = true; OL(c, "capture: started - it stops by itself after " + Cfg.LiveMin + " minutes; capture summary reads it, capture stop ends it"); return 0;
            }
            if (sub == "stop") { bool was = live.Running; liveByShell = false; try { live.Stop(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Err(c, "capture: " + e.Message); return 1; } OL(c, was ? "capture: stopped" : "capture: wasn't running"); return 0; }
            if (sub == "summary")
            {
                if (!live.Running) { Err(c, "capture: not running - capture start first"); return 1; }
                var v = liveView ?? live.Snapshot(delegate(int port) { return null; });
                var d = new Dictionary<string, object> { { "state", v.State }, { "packets", (double)v.Pkts }, { "bytes", (double)v.Bytes }, { "packets_per_s", Math.Round(v.Pps, 1) },
                    { "protocols", v.Phs.Take(20).Select(r => (object)new Dictionary<string, object> { { "depth", r[0] }, { "protocol", r[1] }, { "pct", r[2] }, { "bytes", r[3] } }).ToList() },
                    { "top", v.Top.Take(15).Select(x => (object)new Dictionary<string, object> { { "app_host", x.Host }, { "remote", x.Remote }, { "remote_port", (double)x.RemotePort }, { "protocol", x.Proto }, { "bytes", (double)x.Bytes }, { "packets", (double)x.Pkts }, { "retransmits", (double)x.Retx } }).ToList() },
                    { "by_app", v.ByApp.Take(15).Select(r => (object)new Dictionary<string, object> { { "app", r[0] }, { "bytes", r[1] }, { "mbps", r.Length > 2 ? r[2] : "" }, { "share_pct", r.Length > 3 ? r[3] : "" } }).ToList() },
                    { "calls", v.Calls.Take(10).Select(r => (object)string.Join(" | ", r)).ToList() },
                    { "expert", v.Expert.Take(15).Select(r => (object)new Dictionary<string, object> { { "level", r[0] }, { "text", r[1] }, { "count", r.Length > 2 ? r[2] : "" } }).ToList() },
                    { "dropped", (double)live.Dropped } };
                OL(c, AdeeboMeter.Json.Write(d)); return 0;
            }
            Err(c, "usage: capture start | stop | summary"); return 2;
        }
        // replay [incident]: an incident's recording - the seconds the flight recorder kept (as History's replay shows them);
        // no id lists the incidents of the last 30 days that have one. The same answers as am incidents id=<id> seconds=true.
        int ReplayCmd(List<string> a, ShCtx c)
        {
            long id; var args = new Dictionary<string, object>(); bool json = a.Contains("--json"); a = a.Where(z => z != "--json").ToList();
            if (json && a.Count == 0) { args["days"] = "30"; var rj = Memory.Answer("incidents", args, "you", M); if (!rj.Item1) { Err(c, "replay: " + rj.Item2); return 1; } OL(c, AgentInput.Unmeasured(rj.Item2)); return 0; }
            if (a.Count == 0) { args["days"] = "30"; var r0 = Memory.Answer("incidents", args, "you", M); if (!r0.Item1) { Err(c, "replay: " + r0.Item2); return 1; } if (c.Out.Screen) { foreach (var z in ReplayList(AdeeboMeter.Json.ParseWhole(r0.Item2) as Dictionary<string, object>)) OL(c, z); OL(c, "replay <id> opens one · replay --json for a program", ShDim); } else OL(c, AgentInput.Unmeasured(r0.Item2)); return 0; }   /* 22 Dec: into a pipe or a file only the JSON */
            if (!long.TryParse(a[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id) || id <= 0) { Err(c, "replay: give an incident's id (replay alone lists them)"); return 2; }
            args["id"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture); args["seconds"] = "true";
            foreach (var kv in a.Skip(1).Where(z => z != "--json")) { int eq = kv.IndexOf('='); if (eq > 0 && kv.Substring(0, eq) == "page") args["page"] = kv.Substring(eq + 1); }
            var r = Memory.Answer("incidents", args, "you", M); if (!r.Item1) { Err(c, "replay: " + r.Item2); return 1; }
            if (c.Out.Screen && !json) { foreach (var z in ReplayOne(AdeeboMeter.Json.ParseWhole(r.Item2) as Dictionary<string, object>, args.ContainsKey("page"))) OL(c, z); return 0; }
            OL(c, r.Item2); return 0;
        }
        // 22 Dec: at the prompt a person reads lines, not JSON; into a pipe, a file or with --json it is the JSON as before
        static string RpWhen(object o) { DateTime t; return DateTime.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture) : "?"; }
        static string RpLong(Dictionary<string, object> i)
        {
            DateTime f, t; if (!DateTime.TryParse(RpS(i, "start"), CultureInfo.InvariantCulture, DateTimeStyles.None, out f) || !DateTime.TryParse(RpS(i, "last_event"), CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return "";
            int m = (int)Math.Round((t - f).TotalMinutes); return RpS(i, "open") == "True" ? "still going" : m < 1 ? "under a minute" : m < 120 ? m + " min" : (m / 60) + " h " + (m % 60) + " min";
        }
        static string RpS(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        internal static List<string> ReplayList(Dictionary<string, object> d)
        {
            var r = new List<string>(); object o; var l = d != null && d.TryGetValue("incidents", out o) ? o as List<object> : null;
            string nk = RpS(d, "not_known"); if (l == null || l.Count == 0) { r.Add(nk == "" ? "No problems recorded in the last 30 days." : "Not known: " + nk + "."); return r; }   /* 22 Dec: days with no list are never "no problems" */
            r.Add(l.Count == 1 ? "1 problem in the last 30 days:" : l.Count + " problems in the last 30 days, the newest first:");
            foreach (var i in l.OfType<Dictionary<string, object>>()) r.Add("  " + RpS(i, "id").PadLeft(4) + "  " + RpWhen(RpS(i, "start")).PadRight(17) + RpLong(i).PadRight(16) + (RpS(i, "major") == "True" ? "major  " : "minor  ") + RpS(i, "title"));
            if (nk != "") r.Add("  And " + nk + ".");
            return r;
        }
        internal static List<string> ReplayOne(Dictionary<string, object> d, bool page)
        {
            var r = new List<string>(); if (d == null) { r.Add("This one can't be read."); return r; } object o;
            r.Add(RpS(d, "title")); string ln = RpLong(d); r.Add("  " + RpWhen(RpS(d, "start")) + (ln == "" ? "" : ", " + ln) + (RpS(d, "major") == "True" ? ", major" : ", minor"));
            if (d.TryGetValue("timeline", out o) && o is List<object>) foreach (var z in (List<object>)o) r.Add("  " + z);
            if (RpS(d, "fix_tried") != "") r.Add("  Tried: " + RpS(d, "fix_tried") + (RpS(d, "after_the_fix") == "" ? "" : " - " + RpS(d, "after_the_fix")));
            if (d.TryGetValue("notes", out o) && o is List<object>) foreach (var z in (List<object>)o) r.Add("  Note: " + z);
            string csv = RpS(d, "seconds_csv"); if (csv == "") { if (RpS(d, "seconds") != "") r.Add("  " + RpS(d, "seconds")); return r; }
            var rows = csv.Split('\n').Select(z => z.Split(',')).ToList(); var head = rows[0].ToList(); rows.RemoveAt(0); Func<string[], string, string> at = (z, n) => { int i = head.IndexOf(n); return i >= 0 && i < z.Length ? z[i] : ""; };
            Func<string, List<double>> nums = n => rows.Select(z => { double v; return double.TryParse(at(z, n), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }).Where(v => !double.IsNaN(v)).ToList();
            double pg, pgs; double.TryParse(RpS(d, "page"), NumberStyles.Float, CultureInfo.InvariantCulture, out pg); double.TryParse(RpS(d, "pages"), NumberStyles.Float, CultureInfo.InvariantCulture, out pgs);
            var cols = new[] { new[] { "router_ms", "router", " ms" }, new[] { "internet_ms", "internet", " ms" }, new[] { "wifi_signal_pct", "Wi-Fi", "%" }, new[] { "down_mbps", "down", " Mb/s" }, new[] { "up_mbps", "up", " Mb/s" }, new[] { "cpu_pct", "CPU", "%" }, new[] { "memory_pct", "memory", "%" }, new[] { "disk_ms", "disk", " ms" } };
            if (page)
            {
                r.Add("  " + "time".PadRight(20) + string.Concat(cols.Select(k => k[1].PadLeft(9)))); foreach (var z in rows) r.Add("  " + at(z, "time").Replace('T', ' ').PadRight(20) + string.Concat(cols.Select(k => (at(z, k[0]) == "" ? "-" : at(z, k[0])).PadLeft(9))));
            }
            else
            {
                r.Add("  Recorded: " + RpS(d, "rows_total") + " readings. The first " + rows.Count + ":");
                foreach (var k in cols) { var v = nums(k[0]); if (v.Count > 0) r.Add("    " + k[1].PadRight(10) + "usually " + v.OrderBy(z => z).ElementAt(v.Count / 2).ToString("0.#", CultureInfo.InvariantCulture) + k[2] + ", highest " + v.Max().ToString("0.#", CultureInfo.InvariantCulture) + k[2]); }
                int lost = nums("internet_lost").Count(z => z > 0); if (lost > 0) r.Add("    no answer from the internet in " + lost + " of them");
            }
            string id = RpS(d, "id"); r.Add(page ? "  Page " + ((int)pg + 1) + " of " + (int)pgs + (pg + 1 < pgs ? " · replay " + id + " page=" + ((int)pg + 1) + " for the next" : "") : "  replay " + id + " page=0 shows them line by line · replay " + id + " --json for a program");
            return r;
        }
        // worldoutages [refresh]: internet outages around the world (the Outages page): countries, networks and services, and
        // whether this PC's provider or country is among them. Reads the kept list; refresh asks the Live service once.
        // null when it isn't known: no provider or country to look for, or a country left out of the list
        internal static object Listed(string mine, bool found, bool leftOut) { return found ? (object)true : string.IsNullOrEmpty(mine) || leftOut ? null : (object)false; }
        int WorldOutCmd(List<string> a, ShCtx c)
        {
            if (!WorldOutages.Allowed) { Err(c, "worldoutages: off - the Outages map is turned off in Settings" + (Policy.NoOnline ? " (your IT team turned online lookups off)" : "")); return 1; }
            string asn = WorldOutages.MyAsn(M), cc = WorldOutages.MyCountry(M);
            if (a.Count > 0 && a[0] == "refresh" || WorldOutages.Last() == null) { string why = WorldOutages.Refresh(asn, cc); if (why != "") { Err(c, "worldoutages: " + why); if (WorldOutages.Last() == null) return 1; } }
            var s = WorldOutages.Last(); if (s == null) { Err(c, "worldoutages: no list yet"); return 1; }
            Func<WorldOutages.Ev, object> ev = e => new Dictionary<string, object> { { "code", e.Code }, { "name", e.Name }, { "start", e.Start.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) }, { "minutes", (double)e.Min }, { "score", (double)e.Score } };
            var mine = WorldOutages.Mine(s.Nets, asn); var home = WorldOutages.Mine(s.Countries, cc);
            var d = new Dictionary<string, object> { { "fetched", s.Fetched.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) }, { "my_provider_listed", Listed(asn, mine != null, false) }, { "my_country_listed", Listed(cc, home != null, WorldOutages.Mine(s.Odd, cc) != null) },
                { "countries", s.Countries.Take(40).Select(ev).ToList() }, { "countries_left_out", s.Odd.Take(100).Select(e => (object)e.Name).ToList() }, { "networks", s.Nets.Take(40).Select(ev).ToList() },
                { "services", s.Services.Take(40).Select(x => (object)new Dictionary<string, object> { { "service", x.Name }, { "state", x.Ind }, { "what", x.Desc } }).ToList() },
                { "note", "From AdeeboMeter's Live service (public outage reports); a listed place is having trouble now; countries_left_out all began in the same minute, a fault of the source, so nothing is known about them - not a verdict on this PC's line (whatswrong is)." } };
            OL(c, AdeeboMeter.Json.Write(d)); return 0;
        }
        int Cal(List<string> a, ShCtx c)
        {
            var now = DateTime.Today; int m = now.Month, y = now.Year, v;
            var bad = a.FirstOrDefault(z => !int.TryParse(z, out v)); if (bad != null) { Err(c, "cal: " + bad + ": not a month or a year - usage: cal [month] [year]"); return 1; }   /* QA 29 Nov: never dropped without a word */
            var nums = a.Select(z => int.Parse(z, CultureInfo.InvariantCulture)).ToList();
            if (nums.Count > 2) { Err(c, "cal: at most a month and a year (cal 3 2026)"); return 2; }   /* hunters17 shell L7 */
            if (nums.Count == 1) { if (nums[0] >= 1 && nums[0] <= 12) m = nums[0]; else y = nums[0]; } else if (nums.Count >= 2) { m = nums[0]; y = nums[1]; }
            if (m < 1 || m > 12 || y < 1 || y > 9999) { Err(c, "cal: usage: cal [month] [year]"); return 1; }
            var ci = CultureInfo.CurrentCulture; var first = new DateTime(y, m, 1); int fdow = (int)ci.DateTimeFormat.FirstDayOfWeek;
            string title = first.ToString("MMMM yyyy", ci); OL(c, title.PadLeft((20 + title.Length) / 2), ShBlue);
            OL(c, string.Join(" ", Enumerable.Range(0, 7).Select(k => ci.DateTimeFormat.GetShortestDayName((DayOfWeek)((k + fdow) % 7)).PadLeft(2).Substring(0, 2))), ShDim);
            int off = ((int)first.DayOfWeek - fdow + 7) % 7; var sb = new StringBuilder(new string(' ', off * 3));
            for (int d = 1; d <= DateTime.DaysInMonth(y, m); d++)
            {
                sb.Append(d.ToString(CultureInfo.InvariantCulture).PadLeft(2)); off++;
                if (off % 7 == 0) { OL(c, sb.ToString()); sb.Clear(); } else sb.Append(' ');
            }
            if (sb.Length > 0) OL(c, sb.ToString().TrimEnd());
            return 0;
        }
        // file: what a file is, from its first bytes (as file(1) does with its magic numbers)
        int FileType(List<string> a, ShCtx c)
        {
            var files = Files(a); if (files.Count == 0) { Err(c, "usage: file <name>..."); return 1; } int ex = 0;
            foreach (var f in files)
            {
                string r = Real(Abs(f)); string what;
                if (r != null && Directory.Exists(r)) what = "directory";
                else if (r == null || !File.Exists(r)) { OL(c, f + ": cannot open (No such file or directory)"); ex = 1; continue; }
                else
                {
                    byte[] h = new byte[600]; int n; try { using (var s = new FileStream(r, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) n = s.Read(h, 0, h.Length); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; OL(c, f + ": cannot open (" + e.Message + ")"); ex = 1; continue; }
                    what = Magic(h, n, new FileInfo(r).Length);
                }
                OL(c, f + ": " + what);
            }
            return ex;
        }
        static string Magic(byte[] h, int n, long size)
        {
            if (size == 0) return "empty";
            Func<string, bool> at0 = s => n >= s.Length && Enumerable.Range(0, s.Length).All(k => h[k] == (byte)s[k]);
            Func<int, int, int> be = (o, len) => { int v = 0; for (int k = 0; k < len; k++) v = (v << 8) | h[o + k]; return v; };
            if (at0("MZ")) { int pe = n > 0x40 ? BitConverter.ToInt32(h, 0x3C) : -1; if (pe > 0 && pe + 6 < n && h[pe] == 'P' && h[pe + 1] == 'E') { int mach = BitConverter.ToUInt16(h, pe + 4); return "PE32" + (mach == 0x8664 || mach == 0xAA64 ? "+" : "") + " executable (Windows), " + (mach == 0x8664 ? "x86-64" : mach == 0xAA64 ? "Aarch64" : mach == 0x14c ? "Intel 80386" : "machine 0x" + mach.ToString("x", CultureInfo.InvariantCulture)); } return "MS-DOS executable"; }
            if (at0("\u007fELF")) return n > 4 ? "ELF " + (h[4] == 2 ? "64" : "32") + "-bit executable (Linux)" : "ELF executable (Linux)";   /* hunters17 shell L6: never a byte past the file's end */
            if (at0("%PDF")) return "PDF document" + (n > 8 ? ", version " + Encoding.ASCII.GetString(h, 5, 3) : "");
            if (at0("\u0089PNG")) return n >= 24 ? "PNG image data, " + be(16, 4) + " x " + be(20, 4) : "PNG image data";
            if (n >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return "JPEG image data";
            if (at0("GIF8")) return n >= 10 ? "GIF image data, " + BitConverter.ToUInt16(h, 6) + " x " + BitConverter.ToUInt16(h, 8) : "GIF image data";
            if (at0("BM") && n > 26) return "PC bitmap, " + BitConverter.ToInt32(h, 18) + " x " + Math.Abs(BitConverter.ToInt32(h, 22));
            if (at0("PK\u0003\u0004")) { string body = Encoding.ASCII.GetString(h, 0, n); return body.Contains("word/") ? "Microsoft Word 2007+" : body.Contains("xl/") ? "Microsoft Excel 2007+" : body.Contains("ppt/") ? "Microsoft PowerPoint 2007+" : "Zip archive data"; }
            if (n >= 2 && h[0] == 0x1F && h[1] == 0x8B) return "gzip compressed data";
            if (at0("7z\u00bc\u00af")) return "7-zip archive data"; if (at0("Rar!")) return "RAR archive data";
            if (at0("SQLite format 3")) return "SQLite 3.x database";
            if (at0("ID3") || (n >= 2 && h[0] == 0xFF && (h[1] & 0xE0) == 0xE0)) return "Audio file (MPEG layer III)";
            if (at0("RIFF") && n >= 12) { string k = Encoding.ASCII.GetString(h, 8, 4); return k == "WAVE" ? "RIFF (little-endian) data, WAVE audio" : k == "AVI " ? "RIFF (little-endian) data, AVI" : k == "WEBP" ? "RIFF (little-endian) data, Web/P image" : "RIFF (little-endian) data"; }
            if (n >= 12 && Encoding.ASCII.GetString(h, 4, 4) == "ftyp") return "ISO Media, MP4 / QuickTime";
            if (at0("\u00d4\u00c3\u00b2\u00a1") || at0("\u00a1\u00b2\u00c3\u00d4")) return "pcap capture file"; if (n >= 4 && h[0] == 0x0A && h[1] == 0x0D && h[2] == 0x0D && h[3] == 0x0A) return "pcapng capture file";
            if (n >= 3 && h[0] == 0xEF && h[1] == 0xBB && h[2] == 0xBF) return "UTF-8 Unicode (with BOM) text" + Crlf(h, n);
            if (n >= 2 && ((h[0] == 0xFF && h[1] == 0xFE) || (h[0] == 0xFE && h[1] == 0xFF))) return "Unicode text, UTF-16, " + (h[0] == 0xFF ? "little" : "big") + "-endian text";
            if (h.Take(n).Any(b => b == 0)) return "data";
            string txt = Encoding.UTF8.GetString(h, 0, n).TrimStart();
            string kind = txt.StartsWith("<?xml", StringComparison.Ordinal) ? "XML document" : Regex.IsMatch(txt, "^<(!doctype html|html)", RegexOptions.IgnoreCase) ? "HTML document" : txt.StartsWith("#!", StringComparison.Ordinal) ? "script, " + txt.Split('\n')[0].Trim() + "," : (txt.StartsWith("{", StringComparison.Ordinal) || txt.StartsWith("[", StringComparison.Ordinal)) && AdeeboMeter.Json.Parse(txt) != null ? "JSON data" : "";
            bool ascii = h.Take(n).All(b => b < 128);
            return (kind != "" ? kind + ", " : "") + (ascii ? "ASCII text" : "UTF-8 Unicode text") + Crlf(h, n);
        }
        static string Crlf(byte[] h, int n) { for (int k = 1; k < n; k++) if (h[k] == 10 && h[k - 1] == 13) return ", with CRLF line terminators"; return ""; }

        // ================================================================== network
        // ping: Linux's own lines and summary. Until Ctrl+C on the screen (as Linux); 4 in a pipe or a script that didn't say -c
        int Ping(List<string> a, ShCtx c)
        {
            a = new List<string>(a); int count, ttl, size; double interval, wait;
            string cs = OptVal(a, "-c", null); if (cs != null && (!int.TryParse(cs, out count) || count < 1)) { Err(c, "ping: -c needs a count"); return 2; } else count = cs == null ? (c.Out.Screen && !c.Script ? int.MaxValue : 4) : int.Parse(cs, CultureInfo.InvariantCulture);
            if (!double.TryParse(OptVal(a, "-i", "1"), NumberStyles.Float, CultureInfo.InvariantCulture, out interval) || interval < 0.2) { Err(c, "ping: -i is seconds, at least 0.2"); return 2; }
            if (!double.TryParse(OptVal(a, "-W", "2"), NumberStyles.Float, CultureInfo.InvariantCulture, out wait) || wait <= 0) wait = 2; wait = Math.Min(wait, 600);   /* QA 29 Nov: wait * 1000 stays a whole number of ms */
            if (!int.TryParse(OptVal(a, "-t", "64"), out ttl) || ttl < 1 || ttl > 255) ttl = 64; if (!int.TryParse(OptVal(a, "-s", "56"), out size) || size < 0 || size > 65000) size = 56;
            bool quiet = a.Remove("-q"), v6 = a.Remove("-6"); a.Remove("-4"); a.Remove("-n");
            var host = a.LastOrDefault(z => !z.StartsWith("-", StringComparison.Ordinal)); if (host == null) { Err(c, "usage: ping [-c count] [-i secs] [-W secs] [-s size] [-t ttl] [-q] [-4|-6] host"); return 2; }
            IPAddress ip; if (!IPAddress.TryParse(host, out ip)) { try { var all = Resolve.Addresses(host); ip = all.FirstOrDefault(x => x.AddressFamily == (v6 ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork)) ?? all.FirstOrDefault(); } catch (SocketException) { ip = null; } }   /* one lookup, not two */
            if (ip == null) { Err(c, "ping: " + host + ": Name or service not known"); return 2; }
            OL(c, "PING " + host + " (" + ip + ") " + size + "(" + (size + 28) + ") bytes of data.");
            var times = new List<double>(); int sent = 0; var sw = Stopwatch.StartNew(); var buf = new byte[size]; for (int k = 0; k < size; k++) buf[k] = (byte)(k & 0xff);
            using (var p = new Ping())
            {
                for (int seq = 1; seq <= count && !c.Job.Cancel; seq++)
                {
                    sent++; var t0 = Stopwatch.StartNew(); PingReply r = null;
                    try { r = p.Send(ip, (int)(wait * 1000), buf, new PingOptions(ttl, false)); } catch (PingException) { } catch (InvalidOperationException) { }
                    double ms = t0.Elapsed.TotalMilliseconds;
                    if (r != null && r.Status == IPStatus.Success) { double t = r.RoundtripTime > 0 ? r.RoundtripTime : Math.Round(ms, 1); times.Add(t); if (!quiet) OL(c, (size + 8) + " bytes from " + r.Address + ": icmp_seq=" + seq + " ttl=" + (r.Options != null ? r.Options.Ttl : ttl) + " time=" + t.ToString(t < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " ms"); }
                    else if (!quiet) OL(c, r != null && r.Status == IPStatus.TtlExpired ? "From " + r.Address + " icmp_seq=" + seq + " Time to live exceeded" : "no answer for icmp_seq=" + seq + (r != null && r.Status != IPStatus.TimedOut ? " (" + r.Status + ")" : ""), ShAmber);
                    if (seq < count) { double left = interval * 1000 - t0.Elapsed.TotalMilliseconds; while (left > 0 && !c.Job.Cancel) { Thread.Sleep((int)Math.Min(100, left)); left -= 100; } }
                }
            }
            OL(c, ""); OL(c, "--- " + host + " ping statistics ---");
            int got = times.Count; OL(c, sent + " packets transmitted, " + got + " received, " + (sent == 0 ? "0" : (100.0 * (sent - got) / sent).ToString("0.####", CultureInfo.InvariantCulture)) + "% packet loss, time " + (long)sw.Elapsed.TotalMilliseconds + "ms");
            if (got > 0) { double avg = times.Average(), md = Math.Sqrt(times.Average(t => (t - avg) * (t - avg))); OL(c, "rtt min/avg/max/mdev = " + string.Join("/", new[] { times.Min(), avg, times.Max(), md }.Select(z => z.ToString("0.000", CultureInfo.InvariantCulture))) + " ms"); }
            return got > 0 ? 0 : 1;
        }
        static readonly string[] DnsTypes = { "A", "AAAA", "MX", "TXT", "NS", "CNAME", "SOA", "SRV", "CAA", "PTR", "HTTPS", "SVCB", "DS", "DNSKEY", "TLSA", "SSHFP", "TRACE", "ANY" };
        int Dig(List<string> a, ShCtx c)
        {
            string server = "", type = "", name = null; bool shortOut = false; bool rev = false;
            foreach (var w in a)
            {
                if (w.StartsWith("@", StringComparison.Ordinal)) server = w.Substring(1);
                else if (w == "+short") shortOut = true;
                else if (w.StartsWith("+", StringComparison.Ordinal)) continue;   /* +noall +answer +trace...: the tool shows the answer anyway */
                else if (w == "-x") rev = true;
                else if (DnsTypes.Contains(w.ToUpperInvariant()) && name != null || (DnsTypes.Contains(w.ToUpperInvariant()) && w == w.ToUpperInvariant())) type = w.ToUpperInvariant();
                else if (w == "-t") continue;
                else if (!w.StartsWith("-", StringComparison.Ordinal)) { if (name != null && type == "" && DnsTypes.Contains(name.ToUpperInvariant())) type = name.ToUpperInvariant(); else if (name != null) { Err(c, "dig: one name at a time - '" + name + "' and '" + w + "'"); return 2; } name = w; }   /* hunters17 shell L8: a third word never replaces the name silently */   /* QA 29 Nov: dig mx example.com - a type word first, then the name */
            }
            if (name == null) { Err(c, "usage: dig [@server] name [type] [+short]   e.g.  dig cloudflare.com MX   ·   dig -x 1.1.1.1"); return 2; }
            if (rev) type = "PTR";
            if (shortOut && server == "" && (type == "" || type == "A" || type == "AAAA"))
            {
                try { foreach (var ip in Resolve.Addresses(name).Where(x => type == "AAAA" ? x.AddressFamily == AddressFamily.InterNetworkV6 : x.AddressFamily == AddressFamily.InterNetwork)) OL(c, ip.ToString()); return 0; }
                catch (SocketException) { return 0; }   /* +short prints nothing when there's no answer, as dig does */
            }
            return ToolAs("dig", new List<string> { name, type == "" ? "A" : type, server }, c, null);
        }
        // whois: IANA first, then the registry it names (RFC 3912, plain TCP 43)
        int Whois(List<string> a, ShCtx c)
        {
            var q = Files(a).FirstOrDefault(); if (q == null) { Err(c, "usage: whois <domain or IP>"); return 2; }
            if (Policy.NoOnline) { Err(c, "whois: online lookups are turned off by your IT team"); return 1; }
            string server = "whois.iana.org", text = null;
            for (int hop = 0; hop < 3 && server != null; hop++)
            {
                if (c.Job.Cancel) return 130;
                try { text = WhoisAsk(server, q); } catch (Exception e) { if (!(e is SocketException || e is IOException || e is TimeoutException)) throw; Err(c, "whois: " + server + ": " + e.Message); return 1; }
                var m = Regex.Match(text, @"^\s*(?:refer|whois|ReferralServer):\s*(?:whois://)?([A-Za-z0-9.-]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                string next = m.Success ? m.Groups[1].Value.Trim() : null; if (next == null || string.Equals(next, server, StringComparison.OrdinalIgnoreCase)) break;
                // 19 Dec (H7-16): a referral goes only to a public whois server - never this PC, the LAN or a bare name
                var nips = next.IndexOf('.') > 0 ? Resolve.Addresses(next, 3000) : new IPAddress[0];
                if (nips.Length == 0 || !nips.All(x => Online.Shareable(x.ToString()))) { Err(c, "whois: not following the referral to " + next + " (not a public server)"); break; }
                server = next;
            }
            if (c.Out.Screen) OL(c, "[" + server + "]", ShDim);
            foreach (var l in SplitLines(text ?? "").Take(400)) OL(c, l);
            return 0;
        }
        static string WhoisAsk(string server, string q)
        {
            using (var tc = new TcpClient())
            {
                var ar = tc.BeginConnect(server, 43, null, null); if (!ar.AsyncWaitHandle.WaitOne(8000)) throw new TimeoutException("no answer in 8 s"); tc.EndConnect(ar);
                tc.ReceiveTimeout = 8000; tc.SendTimeout = 8000;
                using (var s = tc.GetStream()) { var b = Encoding.ASCII.GetBytes(q + "\r\n"); s.Write(b, 0, b.Length); var ms = new MemoryStream(); var buf = new byte[8192]; int n; var sw = Stopwatch.StartNew(); while ((n = s.Read(buf, 0, buf.Length)) > 0 && ms.Length < 512 * 1024) { ms.Write(buf, 0, n); if (sw.ElapsedMilliseconds > 20000) throw new TimeoutException("the answer took more than 20 s"); } return Encoding.UTF8.GetString(ms.ToArray()); }
            }
        }
        // is the port open: a TCP handshake, nothing sent (nc -z); at most 20 ports - it isn't a scanner
        static string Knock(string host, int port, int ms) { try { using (var tc = new TcpClient()) { var ar = tc.BeginConnect(host, port, null, null); if (!ar.AsyncWaitHandle.WaitOne(ms)) return "Connection timed out"; tc.EndConnect(ar); return null; } } catch (SocketException e) { return e.SocketErrorCode == SocketError.ConnectionRefused ? "Connection refused" : e.SocketErrorCode == SocketError.HostNotFound ? "Name or service not known" : e.Message; } }
        int Nc(List<string> a, ShCtx c)
        {
            a = new List<string>(a); double w; if (!double.TryParse(OptVal(a, "-w", "3"), NumberStyles.Float, CultureInfo.InvariantCulture, out w) || w <= 0) w = 3;
            var fl = Flags(a); var pos = Files(a);
            if (fl.Contains('u')) { Err(c, "nc: -u (UDP) can't tell open from silent - the port tool and dig check UDP services properly"); return 1; }
            if (!fl.Contains('z')) { Err(c, "nc: only -z here (is the port open?) - the Terminal doesn't open raw connections to type into. e.g.  nc -zv example.com 443"); return 1; }
            if (pos.Count < 2) { Err(c, "usage: nc -zv host port[-port]"); return 2; }
            string host = pos[0]; var ports = new List<int>();
            foreach (var spec in pos.Skip(1)) { var m = Regex.Match(spec, @"^(\d{1,6})(?:-(\d{1,6}))?$"); if (!m.Success) { Err(c, "nc: " + spec + ": a port or a range like 20-25"); return 2; } int p0 = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), p1 = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : p0; if (p1 < p0) { Err(c, "nc: " + spec + ": a range runs low to high (" + p1 + "-" + p0 + ")"); return 2; } if (p0 < 1 || p1 > 65535) { Err(c, "nc: " + spec + ": ports are 1-65535"); return 2; }   /* QA 29 Nov: never an empty list or an overflow */ for (int p = p0; p <= p1 && ports.Count <= 20; p++) ports.Add(p); }
            if (ports.Count > 20 || ports.Any(p => p < 1 || p > 65535)) { Err(c, "nc: at most 20 ports (1-65535) - AdeeboMeter isn't a port scanner"); return 2; }
            int ok = 0;
            foreach (var p in ports)
            {
                if (c.Job.Cancel) return 130; string e = Knock(host, p, (int)(w * 1000));
                if (e == null) { ok++; OL(c, "Connection to " + host + " " + p + " port [tcp/" + PortName(p) + "] succeeded!", ShGreen); } else if (fl.Contains('v') || ports.Count == 1) OL(c, "nc: connect to " + host + " port " + p + " (tcp) failed: " + e, ShRed);
            }
            return ok > 0 ? 0 : 1;
        }
        static string PortName(int p) { switch (p) { case 21: return "ftp"; case 22: return "ssh"; case 23: return "telnet"; case 25: return "smtp"; case 53: return "domain"; case 80: return "http"; case 110: return "pop3"; case 143: return "imap"; case 443: return "https"; case 445: return "microsoft-ds"; case 465: return "submissions"; case 587: return "submission"; case 993: return "imaps"; case 995: return "pop3s"; case 3389: return "ms-wbt-server"; default: return "*"; } }
        int Telnet(List<string> a, ShCtx c)
        {
            var pos = Files(a); if (pos.Count == 0) { Err(c, "usage: telnet host [port]"); return 2; }
            int port = 23; if (pos.Count > 1 && (!int.TryParse(pos[1], out port) || port < 1 || port > 65535)) {   /* hunters17 shell L9: 1-65535 */ Err(c, "telnet: " + pos[1] + ": not a port"); return 2; }
            IPAddress[] ips; try { ips = Resolve.Strict(pos[0]); if (ips.Length == 0) throw new SocketException(11004); } catch (SocketException se) { Err(c, "telnet: could not resolve " + pos[0] + ": " + (se.SocketErrorCode == SocketError.TimedOut ? "Temporary failure in name resolution" : "Name or service not known")); return 1; }
            OL(c, "Trying " + (ips.FirstOrDefault() != null ? ips.First().ToString() : pos[0]) + "...");
            string e = Knock(pos[0], port, 5000);
            if (e != null) { Err(c, "telnet: Unable to connect to remote host: " + e); return 1; }
            OL(c, "Connected to " + pos[0] + ".", ShGreen); OL(c, "Connection closed - the port answers. (The Terminal checks it; it doesn't open a session to type into.)", ShDim);
            return 0;
        }
        // openssl s_client -connect host:port [-servername name]: the handshake, the chain and whether Windows trusts it
        int OpenSsl(List<string> a, ShCtx c)
        {
            if (a.Count == 0 || a[0] == "version") { OL(c, "AdeeboMeter TLS (Windows SChannel) - s_client -connect host:port is what's here"); return 0; }
            if (a[0] != "s_client") { Err(c, "openssl: " + a[0] + ": only s_client and version here. Certificates in depth: the cert tools (tools cert)"); return 1; }
            a = new List<string>(a.Skip(1)); string target = OptVal(a, "-connect", null), sni = OptVal(a, "-servername", null); bool chainAll = a.Contains("-showcerts");
            if (target == null) { Err(c, "usage: openssl s_client -connect host:443 [-servername name] [-showcerts]"); return 2; }
            int colon = target.LastIndexOf(':'); string host = colon > 0 ? target.Substring(0, colon).Trim('[', ']') : target; int port; if (colon < 0 || !int.TryParse(target.Substring(colon + 1), out port)) port = 443;
            X509Chain chainSeen = null; SslPolicyErrors errs = SslPolicyErrors.None; X509Certificate2 leaf = null;
            try
            {
                using (var tc = new TcpClient())
                {
                    var ar = tc.BeginConnect(host, port, null, null); if (!ar.AsyncWaitHandle.WaitOne(8000)) { Err(c, "connect: timed out"); return 1; } tc.EndConnect(ar);
                    OL(c, "CONNECTED(" + host + ":" + port + ")");
                    using (var ssl = new SslStream(tc.GetStream(), false, (s0, cert, ch, e) => { errs = e; if (cert != null) leaf = new X509Certificate2(cert); if (ch != null) { chainSeen = new X509Chain(); chainSeen.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck; if (leaf != null) chainSeen.Build(leaf); } return true; }))
                    {
                        ssl.ReadTimeout = 8000; Protocols.Tls(ssl, sni ?? host, tc, 10000);   /* 10 s in all, not 8 s a byte */
                        if (chainSeen != null)
                        {
                            OL(c, "---"); OL(c, "Certificate chain");
                            for (int k = 0; k < chainSeen.ChainElements.Count; k++) { var el = chainSeen.ChainElements[k].Certificate; OL(c, " " + k + " s:" + el.Subject); OL(c, "   i:" + el.Issuer, ShDim); if (!chainAll && k == 1) break; }
                        }
                        if (leaf != null)
                        {
                            OL(c, "---"); OL(c, "subject=" + leaf.Subject); OL(c, "issuer=" + leaf.Issuer);
                            OL(c, "notBefore=" + leaf.NotBefore.ToUniversalTime().ToString("MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture) + " GMT"); OL(c, "notAfter=" + leaf.NotAfter.ToUniversalTime().ToString("MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture) + " GMT", Limits.CertLv(leaf.NotBefore, leaf.NotAfter, DateTime.Now) == 2 ? ShRed : Limits.CertLv(leaf.NotBefore, leaf.NotAfter, DateTime.Now) == 1 ? ShAmber : ShFg);
                            var san = leaf.Extensions.Cast<X509Extension>().FirstOrDefault(x => x.Oid != null && x.Oid.Value == "2.5.29.17"); if (san != null) OL(c, "subjectAltName=" + san.Format(false));
                        }
                        OL(c, "---"); OL(c, "Protocol  : " + (ssl.SslProtocol.ToString().Replace("Tls", "TLSv1.").Replace("TLSv1.1.", "TLSv1.").Replace("TLSv1.12", "TLSv1.2").Replace("TLSv1.13", "TLSv1.3").Replace("TLSv1.11", "TLSv1.1")));
                        OL(c, "Cipher    : " + ssl.CipherAlgorithm + " " + ssl.CipherStrength + "-bit, " + ssl.HashAlgorithm + (ssl.KeyExchangeAlgorithm.ToString() != "None" ? ", key exchange " + ssl.KeyExchangeAlgorithm : ""));
                    }
                }
            }
            catch (Exception e) { if (!(e is SocketException || e is IOException || e is TimeoutException || e is System.Security.Authentication.AuthenticationException)) throw; Err(c, "handshake failed: " + e.Message); return 1; }
            bool ok = errs == SslPolicyErrors.None;
            OL(c, "Verify return code: " + (ok ? "0 (ok)" : (errs & SslPolicyErrors.RemoteCertificateNameMismatch) != 0 ? "62 (hostname mismatch)" : (errs & SslPolicyErrors.RemoteCertificateChainErrors) != 0 ? "20 (unable to get a trusted chain - Windows doesn't trust it)" : "1 (" + errs + ")"), ok ? ShGreen : ShRed);
            return ok ? 0 : 1;
        }
        static NetworkInterface[] Nics() { try { return AdeeboMeter.Nics.All().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToArray(); } catch (NetworkInformationException) { return new NetworkInterface[0]; } }
        int IwConfig(ShCtx c)
        {
            WlanApi.Now now; WlanApi.Current(out now);
            var wifi = Nics().Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211).ToList();
            if (wifi.Count == 0) { OL(c, "no wireless extensions."); return 1; }
            foreach (var n in wifi)
            {
                bool conn = now != null && now.Ssid != "" && n.OperationalStatus == OperationalStatus.Up;
                OL(c, (n.Name.Length >= 10 ? n.Name + "  " : n.Name.PadRight(10)) + "IEEE 802.11  ESSID:" + (conn ? "\"" + now.Ssid + "\"" : "off/any"), ShCyan);
                OL(c, "          Mode:Managed  Access Point: " + (conn && now.Bssid != "" ? now.Bssid.ToUpperInvariant() : "Not-Associated") + (conn && now.Channel != "" ? "   Channel:" + now.Channel : ""));
                if (conn) { OL(c, "          Bit Rate=" + (now.Rate > 0 ? now.Rate + " Mb/s" : "?")); if (now.Signal >= 0) OL(c, "          Link Quality=" + now.Signal + "/100  Signal level=" + (now.Signal / 2 - 100) + " dBm (from Windows' " + now.Signal + "%)"); }
            }
            return 0;
        }
        int Iw(List<string> a, ShCtx c)
        {
            if (a.Count == 0 || a[0] != "dev") { Err(c, "usage: iw dev  ·  iw dev <name> link  ·  iw dev <name> scan"); return 2; }
            WlanApi.Now now; WlanApi.Current(out now);
            if (a.Count >= 3 && a[2] == "scan") { string err; var l = WlanApi.List(false, out err); if (l == null || l.Count == 0) { Err(c, "iw: no networks in sight" + (err != "" ? " (" + err + ")" : "")); return 1; } foreach (var b in l.OrderByDescending(z => z.Rssi)) { OL(c, "BSS " + b.Bssid.ToLowerInvariant(), ShCyan); OL(c, "\tfreq: " + b.FreqMHz); OL(c, "\tsignal: " + b.Rssi + ".00 dBm"); OL(c, "\tSSID: " + b.Ssid); OL(c, "\tchannel " + b.Channel + " (" + b.Width + " MHz)" + (b.Sec != "" ? "  · " + b.Sec : "")); } return 0; }
            if (a.Count >= 3 && a[2] == "link") { if (now == null || now.Ssid == "") { OL(c, "Not connected."); return 1; } OL(c, "Connected to " + now.Bssid.ToLowerInvariant() + " (on " + a[1] + ")"); OL(c, "\tSSID: " + now.Ssid); if (now.Signal >= 0) OL(c, "\tsignal: " + (now.Signal / 2 - 100) + " dBm"); if (now.Rate > 0) OL(c, "\trx bitrate: " + now.Rate + ".0 MBit/s"); return 0; }
            int i = 0;
            foreach (var n in Nics().Where(z => z.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
            {
                OL(c, "phy#" + i++); OL(c, "\tInterface " + n.Name, ShCyan); OL(c, "\t\taddr " + Mac(n));
                if (now != null && now.Ssid != "" && n.OperationalStatus == OperationalStatus.Up) { OL(c, "\t\tssid " + now.Ssid); OL(c, "\t\ttype managed"); if (now.Channel != "") OL(c, "\t\tchannel " + now.Channel); }
            }
            return i > 0 ? 0 : 1;
        }
        static string Mac(NetworkInterface n) { var b = n.GetPhysicalAddress().GetAddressBytes(); return b.Length == 0 ? "00:00:00:00:00:00" : string.Join(":", b.Select(x => x.ToString("x2", CultureInfo.InvariantCulture))); }
        int Nmcli(List<string> a, ShCtx c)
        {
            string sub = string.Join(" ", a.Where(z => !z.StartsWith("-", StringComparison.Ordinal)));
            if (sub.StartsWith("dev wifi", StringComparison.Ordinal) || sub.StartsWith("device wifi", StringComparison.Ordinal) || sub == "d wifi")
            {
                string err; var l = WlanApi.List(false, out err); WlanApi.Now now; WlanApi.Current(out now);
                if (l == null || l.Count == 0) { Err(c, "nmcli: no networks in sight" + (err != "" ? " (" + err + ")" : "")); return 1; }
                OL(c, "IN-USE  BSSID              SSID                             CHAN  SIGNAL  SECURITY", ShDim);
                foreach (var b in l.OrderByDescending(z => z.Rssi)) { bool on = now != null && string.Equals(now.Bssid, b.Bssid, StringComparison.OrdinalIgnoreCase); int pct = Math.Max(0, Math.Min(100, 2 * (b.Rssi + 100))); OL(c, (on ? "*" : " ").PadRight(8) + b.Bssid.ToUpperInvariant().PadRight(19) + (b.Ssid == "" ? "--" : b.Ssid).PadRight(33) + b.Channel.ToString(CultureInfo.InvariantCulture).PadRight(6) + pct.ToString(CultureInfo.InvariantCulture).PadRight(8) + (b.Sec == "" ? "--" : b.Sec), on ? ShGreen : ShFg); }
                return 0;
            }
            if (sub == "" || sub.StartsWith("dev", StringComparison.Ordinal) || sub.StartsWith("device", StringComparison.Ordinal) || sub == "d")
            {
                WlanApi.Now now; WlanApi.Current(out now);
                int dw = Math.Max(8, Nics().Select(z => z.Name.Length).DefaultIfEmpty(6).Max() + 2);
                OL(c, "DEVICE".PadRight(dw) + "TYPE".PadRight(10) + "STATE".PadRight(15) + "CONNECTION", ShDim);
                foreach (var n in Nics()) { bool up = n.OperationalStatus == OperationalStatus.Up; string type = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "wifi" : n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "ethernet" : n.NetworkInterfaceType.ToString().ToLowerInvariant(); string conn = !up ? "--" : type == "wifi" && now != null && now.Ssid != "" ? now.Ssid : n.Name; OL(c, n.Name.PadRight(dw) + type.PadRight(10) + (up ? "connected" : "disconnected").PadRight(15) + conn, up ? ShGreen : ShDim); }
                return 0;
            }
            Err(c, "nmcli: dev, dev wifi - changing connections isn't done from here (Settings > Network & internet)"); return 1;
        }
        int Ethtool(List<string> a, ShCtx c)
        {
            var name = Files(a).FirstOrDefault(); var n = Nics().FirstOrDefault(z => string.Equals(z.Name, name, StringComparison.OrdinalIgnoreCase)) ?? (name == null ? null : Nics().FirstOrDefault(z => z.Description.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0));
            if (n == null) { Err(c, "usage: ethtool <adapter>   (ip link lists them: " + string.Join(", ", Nics().Select(z => z.Name).Take(5)) + ")"); return 1; }
            bool up = n.OperationalStatus == OperationalStatus.Up;
            OL(c, "Settings for " + n.Name + ":", ShCyan);
            OL(c, "\tSpeed: " + (up && n.Speed > 0 ? (n.Speed >= 1000000000 && n.Speed % 1000000000 == 0 ? n.Speed / 1000000 + "Mb/s" : n.Speed / 1000000 + "Mb/s") : "Unknown!"));
            OL(c, "\tPort: " + (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wireless" : n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "Twisted Pair" : n.NetworkInterfaceType.ToString()));
            OL(c, "\tMAC address: " + Mac(n)); OL(c, "\tDriver: " + n.Description);
            try { var p = n.GetIPProperties().GetIPv4Properties(); if (p != null) OL(c, "\tMTU: " + p.Mtu); } catch (NetworkInformationException) { }
            OL(c, "\tLink detected: " + (up ? "yes" : "no"), up ? ShGreen : ShRed);
            OL(c, "\t(duplex and auto-negotiation aren't something Windows tells an app)", ShDim);
            return 0;
        }
        int Resolvectl(ShCtx c)
        {
            OL(c, "Global", ShCyan); OL(c, "       Protocols: " + (DohOn() ? "+DNSOverHTTPS" : "DNSOverHTTPS not set for the whole PC (one adapter can still have it)")); int k = 0;
            foreach (var n in Nics().Where(z => z.OperationalStatus == OperationalStatus.Up))
            {
                IPInterfaceProperties p; try { p = n.GetIPProperties(); } catch (NetworkInformationException) { continue; }
                var dns = p.DnsAddresses.Select(x => x.ToString()).ToList(); if (dns.Count == 0) continue;
                OL(c, ""); OL(c, "Link " + (++k) + " (" + n.Name + ")", ShCyan); OL(c, "Current DNS Server: " + dns[0]); OL(c, "       DNS Servers: " + string.Join(" ", dns)); if (p.DnsSuffix != "") OL(c, "        DNS Domain: " + p.DnsSuffix);
            }
            return 0;
        }
        static bool DohOn() { try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters")) return k != null && Convert.ToInt32(k.GetValue("EnableAutoDoh", 0), CultureInfo.InvariantCulture) == 2; } catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException || e is FormatException || e is InvalidCastException)) throw; return false; } }
        // /etc as files: the real hosts file (read only), resolv.conf made from Windows' DNS settings, hostname, os-release
        string EtcFile(string name)
        {
            switch (name)
            {
                case "hosts": try { return File.ReadAllText(Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts")); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return null; }
                case "resolv.conf":
                    {
                        var sb = new StringBuilder("# made by AdeeboMeter from Windows' DNS settings (resolvectl shows them per adapter)\n"); var seen = new HashSet<string>(); var suffix = new List<string>();
                        foreach (var n in Nics().Where(z => z.OperationalStatus == OperationalStatus.Up)) { try { var p = n.GetIPProperties(); foreach (var d in p.DnsAddresses) if (seen.Add(d.ToString())) sb.Append("nameserver ").Append(d).Append('\n'); if (p.DnsSuffix != "" && !suffix.Contains(p.DnsSuffix)) suffix.Add(p.DnsSuffix); } catch (NetworkInformationException) { } }
                        if (suffix.Count > 0) sb.Append("search ").Append(string.Join(" ", suffix)).Append('\n');
                        return sb.ToString();
                    }
                case "hostname": return Environment.MachineName.ToLowerInvariant() + "\n";
                case "os-release": { string dv = WinReg("DisplayVersion"); return "NAME=\"Windows\"\nVERSION=\"" + dv + "\"\nID=windows\nPRETTY_NAME=\"" + WinName() + (dv != "" ? " " + dv : "") + "\"\nVERSION_ID=\"" + WinVer() + "\"\n"; }
                case "timezone": return TimeZoneInfo.Local.Id + "\n";
            }
            return null;
        }
        // Windows 11 still writes "Windows 10" in ProductName - the build says which (22000 and up is 11); .NET's own version is 6.2 without a manifest
        static string WinName() { string pn = WinReg("ProductName"); int b; return int.TryParse(WinReg("CurrentBuild"), out b) && b >= 22000 ? pn.Replace("Windows 10", "Windows 11") : pn; }
        internal static string WinFull() { string dv = WinReg("DisplayVersion"); return (WinName() + " " + dv).Trim(); }
        internal static string WinVer() { string maj = WinRegNum("CurrentMajorVersionNumber"), min = WinRegNum("CurrentMinorVersionNumber"); return (maj != "" ? maj + "." + min : "6.3") + "." + WinReg("CurrentBuild"); }
        static string WinRegNum(string v) { try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) { var o = k == null ? null : k.GetValue(v); return o == null ? "" : Convert.ToString(o, CultureInfo.InvariantCulture); } } catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; return ""; } }
        static string WinReg(string v) { try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) return k == null ? "" : Convert.ToString(k.GetValue(v, ""), CultureInfo.InvariantCulture); } catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; return ""; } }

        // ================================================================== the system
        // date: -u (UTC), -d / --date (a given date), -R, -I, +FORMAT with the strftime letters people use
        int ShDate(List<string> a, ShCtx c)
        {
            a = new List<string>(a); bool utc = a.Remove("-u") | a.Remove("--utc") | a.Remove("--universal"); string zone; lock (Env.Vars) Env.Vars.TryGetValue("TZ", out zone); zone = (zone ?? "").Trim();
            if (!utc && Regex.IsMatch(zone, @"^(Etc/)?(UTC|GMT|Z)0?$", RegexOptions.IgnoreCase)) utc = true; else if (!utc && zone != "") Err(c, "date: TZ=" + zone + " isn't known here (only UTC) - this PC's own time is shown");
            string given = OptVal(a, "-d", OptVal(a, "--date", null));
            DateTimeOffset t = utc ? DateTimeOffset.UtcNow : DateTimeOffset.Now;
            if (given != null) { DateTimeOffset g; long ep; if (given.StartsWith("@", StringComparison.Ordinal) && long.TryParse(given.Substring(1), out ep)) { if (ep < -62135596800L || ep > 253402300799L) { Err(c, "date: '" + given + "' is outside years 1-9999"); return 1; } t = DateTimeOffset.FromUnixTimeSeconds(ep); }   /* 20 Dec: it threw */ else if (given == "yesterday") t = t.AddDays(-1); else if (given == "tomorrow") t = t.AddDays(1); else if (DateTimeOffset.TryParse(given, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out g) && AgentInput.RealDay(given, g.DateTime)) t = g; else { Err(c, "date: invalid date '" + given + "'"); return 1; } if (utc) t = t.ToUniversalTime(); else t = t.ToLocalTime(); }
            string fmt = a.FirstOrDefault(z => z.StartsWith("+", StringComparison.Ordinal));
            if (a.Contains("-R")) fmt = "+%a, %d %b %Y %H:%M:%S %z"; else if (a.Contains("-I") || a.Contains("--iso-8601")) fmt = "+%F";
            OL(c, fmt == null ? t.ToString("ddd MMM d HH:mm:ss ", CultureInfo.InvariantCulture) + (utc ? "UTC" : Zone(t)) + t.ToString(" yyyy", CultureInfo.InvariantCulture) : Strftime(fmt.Substring(1), t, utc));
            return 0;
        }
        static string Zone(DateTimeOffset t) { var tz = TimeZoneInfo.Local; string n = tz.IsDaylightSavingTime(t) ? tz.DaylightName : tz.StandardName; var ab = string.Concat(n.Split(' ').Where(w => w.Length > 0 && char.IsUpper(w[0])).Select(w => w[0])); return ab.Length >= 2 && ab.Length <= 5 ? ab : "UTC" + t.ToString("zzz", CultureInfo.InvariantCulture); }
        static string Strftime(string f, DateTimeOffset t, bool utc)
        {
            var sb = new StringBuilder(); var ci = CultureInfo.InvariantCulture;
            for (int i = 0; i < f.Length; i++)
            {
                if (f[i] != '%' || i + 1 >= f.Length) { sb.Append(f[i]); continue; }
                char k = f[++i];
                switch (k)
                {
                    case 'Y': sb.Append(t.ToString("yyyy", ci)); break; case 'y': sb.Append(t.ToString("yy", ci)); break; case 'm': sb.Append(t.ToString("MM", ci)); break; case 'd': sb.Append(t.ToString("dd", ci)); break;
                    case 'e': sb.Append(t.Day.ToString(ci).PadLeft(2)); break; case 'H': sb.Append(t.ToString("HH", ci)); break; case 'I': sb.Append(t.ToString("hh", ci)); break; case 'M': sb.Append(t.ToString("mm", ci)); break;
                    case 'S': sb.Append(t.ToString("ss", ci)); break; case 'p': sb.Append(t.Hour < 12 ? "AM" : "PM"); break; case 'a': sb.Append(t.ToString("ddd", ci)); break; case 'A': sb.Append(t.ToString("dddd", ci)); break;
                    case 'b': case 'h': sb.Append(t.ToString("MMM", ci)); break; case 'B': sb.Append(t.ToString("MMMM", ci)); break; case 'j': sb.Append(t.DayOfYear.ToString("000", ci)); break;
                    case 'u': sb.Append(((int)t.DayOfWeek == 0 ? 7 : (int)t.DayOfWeek).ToString(ci)); break; case 'w': sb.Append(((int)t.DayOfWeek).ToString(ci)); break; case 's': sb.Append(t.ToUnixTimeSeconds().ToString(ci)); break;
                    case 'N': sb.Append((t.Ticks % TimeSpan.TicksPerSecond * 100).ToString("000000000", ci)); break; case 'z': sb.Append(t.ToString("zzz", ci).Replace(":", "")); break; case 'Z': sb.Append(utc ? "UTC" : Zone(t)); break;
                    case 'F': sb.Append(t.ToString("yyyy-MM-dd", ci)); break; case 'T': sb.Append(t.ToString("HH:mm:ss", ci)); break; case 'D': sb.Append(t.ToString("MM/dd/yy", ci)); break; case 'R': sb.Append(t.ToString("HH:mm", ci)); break;
                    case 'c': sb.Append(t.ToString("ddd MMM d HH:mm:ss yyyy", ci)); break; case 'V': case 'G': { var th = t.DateTime.AddDays(3 - ((int)t.DayOfWeek + 6) % 7); sb.Append(k == 'G' ? th.Year.ToString("0000", ci) : ((th.DayOfYear - 1) / 7 + 1).ToString("00", ci)); break; }   /* the ISO week is its Thursday's: 31 Dec 2024 is week 1 of 2025 (it said 53) */
                    case 'k': sb.Append(t.Hour.ToString(ci).PadLeft(2)); break; case 'l': sb.Append((t.Hour % 12 == 0 ? 12 : t.Hour % 12).ToString(ci).PadLeft(2)); break; case 'C': sb.Append((t.Year / 100).ToString("00", ci)); break;
                    case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case '%': sb.Append('%'); break; default: sb.Append('%').Append(k); break;
                }
            }
            return sb.ToString();
        }
        static List<string> HostIps() { var l = new List<string>(); foreach (var n in Nics().Where(z => z.OperationalStatus == OperationalStatus.Up)) { try { foreach (var u in n.GetIPProperties().UnicastAddresses) if (!IPAddress.IsLoopback(u.Address) && !u.Address.IsIPv6LinkLocal) l.Add(u.Address.ToString()); } catch (NetworkInformationException) { } } return l; }
        int Pgrep(List<string> a, ShCtx c)
        {
            var fl = Flags(a); var pat = Files(a).FirstOrDefault(); if (pat == null) { Err(c, "usage: pgrep [-l -i -x -c] pattern"); return 2; }
            Regex rx; try { rx = new Regex(fl.Contains('x') ? "^(?:" + pat + ")$" : pat, (fl.Contains('i') ? RegexOptions.IgnoreCase : RegexOptions.None), TimeSpan.FromSeconds(1)); } catch (ArgumentException) { Err(c, "pgrep: " + pat + ": not a pattern"); return 2; }
            var hits = new List<KeyValuePair<int, string>>();
            foreach (var p in Process.GetProcesses()) using (p) try { if (rx.IsMatch(p.ProcessName)) hits.Add(new KeyValuePair<int, string>(p.Id, p.ProcessName)); } catch (InvalidOperationException) { }
            if (fl.Contains('c')) OL(c, hits.Count.ToString(CultureInfo.InvariantCulture)); else foreach (var h in hits.OrderBy(z => z.Key)) OL(c, h.Key + (fl.Contains('l') ? " " + h.Value : ""));
            return hits.Count > 0 ? 0 : 1;
        }
        static List<Dictionary<string, string>> Wmi(string query, params string[] props)
        {
            var l = new List<Dictionary<string, string>>();
            try
            {
                using (var s = Native.Searcher(query)) using (var res = s.Get())
                    foreach (System.Management.ManagementObject o in res) using (o) { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var p in props) { object v; try { v = o[p]; } catch (System.Management.ManagementException) { v = null; } d[p] = v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); } l.Add(d); }
            }
            catch (Exception e) { if (!(e is System.Management.ManagementException || e is UnauthorizedAccessException || e is COMException)) throw; Program.Log("shell wmi: " + e.Message); return null; }
            return l;
        }
        int LsDev(string bus, ShCtx c)
        {
            var l = Wmi("SELECT Name, PNPDeviceID, PNPClass, Manufacturer FROM Win32_PnPEntity", "Name", "PNPDeviceID", "PNPClass", "Manufacturer");
            if (l == null) { Err(c, "ls" + bus.ToLowerInvariant() + ": Windows' device list couldn't be read here"); return 1; }
            var seen = new HashSet<string>(); int k = 0;
            foreach (var d in l.Where(z => z["PNPDeviceID"].StartsWith(bus + "\\", StringComparison.OrdinalIgnoreCase)).OrderBy(z => z["PNPDeviceID"], StringComparer.OrdinalIgnoreCase))
            {
                string id = d["PNPDeviceID"].ToUpperInvariant();
                var m = bus == "USB" ? Regex.Match(id, @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})") : Regex.Match(id, @"VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})");
                if (!m.Success) continue; string key = m.Value + d["Name"]; if (!seen.Add(key)) continue;
                string vp = m.Groups[1].Value.ToLowerInvariant() + ":" + m.Groups[2].Value.ToLowerInvariant();
                if (bus == "USB") OL(c, "Bus 001 Device " + (++k).ToString("000", CultureInfo.InvariantCulture) + ": ID " + vp + " " + d["Name"]);
                else OL(c, vp + " " + (d["PNPClass"] != "" ? d["PNPClass"] + ": " : "") + d["Name"]);
            }
            if (bus == "USB" && c.Out.Screen) OL(c, "(the bus and device numbers are counted here - Windows doesn't number USB like Linux)", ShDim);
            return 0;
        }
        // journalctl / dmesg: Windows' System (and Application) logs, oldest first like journalctl; -n -p -r -b -k --since, -u <source>
        int Journal(List<string> a, ShCtx c, bool dmesg)
        {
            a = new List<string>(a); int n; if (!int.TryParse(OptVal(a, "-n", OptVal(a, "--lines", dmesg ? "60" : "100")), out n) || n < 1) n = 100;
            string pr = OptVal(a, "-p", OptVal(a, "--priority", OptVal(a, "-l", OptVal(a, "--level", null)))), unit = OptVal(a, "-u", OptVal(a, "--unit", null)), since = OptVal(a, "--since", OptVal(a, "-S", null));
            bool rev = a.Remove("-r") | a.Remove("--reverse"), boot = a.Remove("-b") | a.Remove("--boot"), kern = a.Remove("-k") | a.Remove("--dmesg");
            double hours = 24 * 7;
            if (boot) hours = Native.UpMs() / 3600000.0 + 0.05;
            if (since != null) { var sm = Regex.Match(since, @"^(\d+)\s*(h|hour|hours|d|day|days|m|min|minutes)?(\s+ago)?$"); if (since == "today") hours = (DateTime.Now - DateTime.Today).TotalHours; else if (since == "yesterday") hours = (DateTime.Now - DateTime.Today.AddDays(-1)).TotalHours; else if (sm.Success) { double v = double.Parse(sm.Groups[1].Value, CultureInfo.InvariantCulture); string u = sm.Groups[2].Value; hours = u.StartsWith("d", StringComparison.Ordinal) ? v * 24 : u.StartsWith("m", StringComparison.Ordinal) ? v / 60 : v; } else { Err(c, "journalctl: --since today, yesterday, 2h, 3d or 30m"); return 2; } }
            int maxLevel = 5; if (pr != null) { var pm = Regex.Match(pr.ToLowerInvariant(), @"^(emerg|alert|crit|err|error|warning|warn|notice|info|debug|[0-7])"); if (!pm.Success) { Err(c, "journalctl: -p err, warning, info (or 0-7)"); return 2; } string p = pm.Value; int lv = p.Length == 1 ? int.Parse(p, CultureInfo.InvariantCulture) : p.StartsWith("em", StringComparison.Ordinal) || p == "alert" || p == "crit" ? 2 : p.StartsWith("err", StringComparison.Ordinal) ? 3 : p.StartsWith("warn", StringComparison.Ordinal) ? 4 : 6; maxLevel = lv <= 2 ? 1 : lv == 3 ? 2 : lv == 4 ? 3 : 5; }
            string cond = maxLevel < 5 ? "(Level>=1 and Level<=" + maxLevel + ")" : "";
            var all = new List<KeyValuePair<string, EvLog.Ev>>(); string err, readErr = "";
            foreach (var log in kern ? new[] { "System" } : new[] { "System", "Application" }) { var l = EvLog.Recent(log, cond, hours, Math.Min(2000, n * 4 + 50), out err); if (l == null || !string.IsNullOrEmpty(err)) readErr = string.IsNullOrEmpty(err) ? log : log + ": " + err; if (l != null) all.AddRange(l.Select(e => new KeyValuePair<string, EvLog.Ev>(log, e))); }
            Func<EvLog.Ev, string> src = e => { var m = Regex.Match(e.Xml ?? "", "Provider Name=['\"]([^'\"]+)"); return m.Success ? m.Groups[1].Value.Replace("Microsoft-Windows-", "") : "Windows"; };
            var rows = all.Where(z => unit == null || src(z.Value).IndexOf(unit, StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(z => z.Value.T).Take(n).ToList(); if (!rev) rows.Reverse();
            if (rows.Count == 0 && readErr != "") { Err(c, (dmesg ? "dmesg" : "journalctl") + ": couldn't read the log (" + readErr + ")"); return 1; }
            if (rows.Count == 0) { OL(c, "-- No entries --"); return 0; }
            if (readErr != "") Err(c, (dmesg ? "dmesg" : "journalctl") + ": a part of the log couldn't be read (" + readErr + ")");
            string host = Environment.MachineName.ToLowerInvariant();
            foreach (var r in rows)
            {
                var e = r.Value; string msg = (e.Text ?? "").Split('\n')[0].Trim(); if (msg.Length > 300) msg = msg.Substring(0, 299) + "…";
                var col = e.Level == 1 || e.Level == 2 ? ShRed : e.Level == 3 ? ShAmber : ShFg;
                if (dmesg) OL(c, "[" + e.T.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "] " + src(e) + ": " + msg, col);
                else OL(c, e.T.ToLocalTime().ToString("MMM dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + host + " " + src(e) + "[" + e.Id + "]: " + msg, col);
            }
            return 0;
        }
        int Systemctl(List<string> a, ShCtx c)
        {
            var words = a.Where(z => !z.StartsWith("-", StringComparison.Ordinal)).ToList(); string verb = words.Count > 0 ? words[0] : "list-units";
            if (new[] { "start", "stop", "restart", "reload", "enable", "disable", "mask", "kill" }.Contains(verb)) { Err(c, "systemctl " + verb + ": changing a Windows service needs admin and isn't done from AdeeboMeter - services.msc does it"); return 1; }
            var svc = Wmi("SELECT Name, DisplayName, State, StartMode, ProcessId, PathName, Description FROM Win32_Service", "Name", "DisplayName", "State", "StartMode", "ProcessId", "PathName", "Description");
            if (svc == null) { Err(c, "systemctl: Windows' service list couldn't be read here"); return 1; }
            Func<Dictionary<string, string>, string> act = s => s["State"] == "Running" ? "active" : s["State"] == "Stopped" ? "inactive" : s["State"].ToLowerInvariant();
            if (verb == "list-units" || verb == "list-unit-files" || verb == "--type=service")
            {
                bool running = a.Any(z => z == "--state=running"), all = a.Contains("--all") || a.Contains("-a") || verb == "list-unit-files";
                var l = svc.Where(s => all || s["State"] == "Running").Where(s => !running || s["State"] == "Running").OrderBy(s => s["Name"], StringComparer.OrdinalIgnoreCase).ToList();
                OL(c, "UNIT".PadRight(44) + "LOAD    ACTIVE    SUB       DESCRIPTION", ShDim);
                foreach (var s in l) OL(c, (s["Name"] + ".service").PadRight(44) + "loaded  " + act(s).PadRight(10) + s["State"].ToLowerInvariant().Replace("running", "running").PadRight(10) + s["DisplayName"], s["State"] == "Running" ? ShFg : ShDim);
                OL(c, ""); OL(c, l.Count + " loaded units listed." + (all ? "" : " Pass --all to see the stopped ones too."), ShDim); return 0;
            }
            if (verb == "status" || verb == "is-active" || verb == "is-enabled" || verb == "show")
            {
                if (words.Count < 2) { if (verb == "status") { OL(c, "● " + Environment.MachineName.ToLowerInvariant()); OL(c, "    State: running"); OL(c, "    Units: " + svc.Count(s => s["State"] == "Running") + " running of " + svc.Count + " services"); return 0; } Err(c, "systemctl " + verb + ": which service?"); return 2; }
                string want = Regex.Replace(words[1], @"\.service$", "");
                var s0 = svc.FirstOrDefault(s => string.Equals(s["Name"], want, StringComparison.OrdinalIgnoreCase)) ?? svc.FirstOrDefault(s => s["DisplayName"].IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                if (s0 == null) { Err(c, "Unit " + want + ".service could not be found."); return 4; }
                if (verb == "is-active") { OL(c, act(s0)); return act(s0) == "active" ? 0 : 3; }
                if (verb == "is-enabled") { string en = s0["StartMode"] == "Auto" ? "enabled" : s0["StartMode"] == "Disabled" ? "disabled" : "manual"; OL(c, en); return en == "enabled" ? 0 : 1; }
                bool up = s0["State"] == "Running";
                O(c, "● ", up ? ShGreen : ShDim); OL(c, s0["Name"] + ".service - " + s0["DisplayName"]);
                OL(c, "     Loaded: loaded (start: " + s0["StartMode"] + ")"); O(c, "     Active: ", ShFg); OL(c, act(s0) + " (" + s0["State"].ToLowerInvariant() + ")", up ? ShGreen : ShFg);
                if (up && s0["ProcessId"] != "0") OL(c, "   Main PID: " + s0["ProcessId"]);
                if (s0["PathName"] != "") OL(c, "       Path: " + s0["PathName"], ShDim);
                if (s0["Description"] != "") OL(c, "     " + Draw.Trunc(s0["Description"], 200), ShDim);
                return up ? 0 : 3;
            }
            Err(c, "systemctl: list-units [--all], status <name>, is-active <name>, is-enabled <name>"); return 1;
        }
        int ServiceAll(ShCtx c)
        {
            var svc = Wmi("SELECT Name, State FROM Win32_Service", "Name", "State"); if (svc == null) { Err(c, "service: Windows' service list couldn't be read here"); return 1; }
            foreach (var s in svc.OrderBy(z => z["Name"], StringComparer.OrdinalIgnoreCase)) OL(c, " [ " + (s["State"] == "Running" ? "+" : "-") + " ]  " + s["Name"], s["State"] == "Running" ? ShFg : ShDim);
            return 0;
        }
        int Sensors(ShCtx c)
        {
            var tz = Wmi("SELECT Name, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation", "Name", "Temperature"); bool any = false;
            if (tz != null && tz.Count > 0)
            {
                OL(c, "acpitz-acpi-0", ShCyan); OL(c, "Adapter: ACPI interface (Windows' thermal zones)", ShDim);
                int k = 0; foreach (var z in tz) { double kel; if (!double.TryParse(z["Temperature"], NumberStyles.Float, CultureInfo.InvariantCulture, out kel) || kel <= 0) continue; double cel = kel - 273.15; any = true; OL(c, ("temp" + (++k) + ":").PadRight(14) + "+" + cel.ToString("0.0", CultureInfo.InvariantCulture) + "°C" + (cel > 90 ? "  (hot)" : ""), cel > 90 ? ShRed : ShFg); }
            }
            var ps = System.Windows.Forms.SystemInformation.PowerStatus;
            if (ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery && ps.BatteryLifePercent <= 1) { OL(c, ""); OL(c, "BAT0", ShCyan); OL(c, "charge:".PadRight(14) + (int)(ps.BatteryLifePercent * 100) + "%  (" + (ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online ? "plugged in" : "on battery") + ")"); any = true; }
            if (!any) { OL(c, "No sensors found!"); if (c.Out.Screen) OL(c, "Windows lets an app read the board's temperature sensors only on some PCs (or with admin).", ShDim); return 1; }
            return 0;
        }
        [StructLayout(LayoutKind.Sequential)] struct FT { public uint Lo, Hi; public ulong V { get { return ((ulong)Hi << 32) | Lo; } } }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FT idle, out FT kernel, out FT user);
        [StructLayout(LayoutKind.Sequential)] sealed class MemStat { public uint Len = (uint)Marshal.SizeOf(typeof(MemStat)); public uint Load; public ulong Total, Avail, PageTotal, PageAvail, VirtTotal, VirtAvail, ExtAvail; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemStat m);
        // CPU over one second from GetSystemTimes - us (user), sy (kernel minus idle), id
        static int[] CpuSplit(ShCtx c)
        {
            FT i0, k0, u0, i1, k1, u1; if (!GetSystemTimes(out i0, out k0, out u0)) return null;
            for (int t = 0; t < 10 && !c.Job.Cancel; t++) Thread.Sleep(100);
            if (!GetSystemTimes(out i1, out k1, out u1)) return null;
            double idle = i1.V - i0.V, ker = k1.V - k0.V, usr = u1.V - u0.V, tot = ker + usr; if (tot <= 0) return new[] { 0, 0, 100 };
            int us = (int)Math.Round(100 * usr / tot), sy = (int)Math.Round(100 * (ker - idle) / tot); return new[] { us, Math.Max(0, sy), Math.Max(0, 100 - us - Math.Max(0, sy)) };
        }
        int Vmstat(List<string> a, ShCtx c)
        {
            var nums = a.Where(z => Regex.IsMatch(z, @"^\d+$")).Select(z => int.Parse(z, CultureInfo.InvariantCulture)).ToList(); int every = nums.Count > 0 ? Math.Max(1, nums[0]) : 1, times = nums.Count > 1 ? nums[1] : nums.Count == 1 ? int.MaxValue : 1;
            if (!c.Out.Screen && times == int.MaxValue) times = 5;
            OL(c, "procs ----------memory---------- ---swap-- -----io---- -system-- ------cpu-----", ShDim); OL(c, " r  b   swpd    free   buff  cache   si   so    bi    bo   in   cs us sy id wa st", ShDim);
            for (int k = 0; k < times && !c.Job.Cancel; k++)
            {
                if (k > 0) for (int t = 0; t < every * 10 - 10 && !c.Job.Cancel; t++) Thread.Sleep(100);
                var m = new MemStat(); GlobalMemoryStatusEx(m); var cpu = CpuSplit(c) ?? new[] { 0, 0, 0 };
                long swpd = (long)((m.PageTotal - m.PageAvail) - (m.Total - m.Avail)) / 1024; if (swpd < 0) swpd = 0;
                OL(c, string.Format(CultureInfo.InvariantCulture, " -  - {0,6} {1,7}      -      -    -    -     -     -    -    - {2,2} {3,2} {4,2}  -  -", swpd, (long)(m.Avail / 1024), cpu[0], cpu[1], cpu[2]));
            }
            if (c.Out.Screen) OL(c, "free and swpd in kB; '-' where Windows has no twin of the Linux figure (run queue, io, interrupts)", ShDim);
            return 0;
        }
        int Iostat(ShCtx c)
        {
            var cpu = CpuSplit(c) ?? new[] { 0, 0, 0 };
            OL(c, "avg-cpu:  %user   %system   %idle", ShDim); OL(c, string.Format(CultureInfo.InvariantCulture, "          {0,5:0.00}   {1,7:0.00}  {2,6:0.00}", cpu[0], cpu[1], cpu[2])); OL(c, "");
            var d = Wmi("SELECT Name, DiskReadBytesPersec, DiskWriteBytesPersec, DiskTransfersPersec, PercentIdleTime FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk", "Name", "DiskReadBytesPersec", "DiskWriteBytesPersec", "DiskTransfersPersec", "PercentIdleTime");   /* 21 Dec: %util = 100 - idle, as every other page */
            if (d == null || d.Count == 0) { OL(c, "(Windows' disk counters couldn't be read here)", ShDim); return 1; }
            OL(c, "Device            tps    kB_read/s    kB_wrtn/s   %util", ShDim);
            foreach (var x in d.Where(z => z["Name"] != "_Total"))
            {
                Func<string, double> num = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; };
                OL(c, string.Format(CultureInfo.InvariantCulture, "{0,-14}{1,7:0.00} {2,12:0.00} {3,12:0.00}  {4,6:0.0}", "disk" + x["Name"].Split(' ')[0], num(x["DiskTransfersPersec"]), num(x["DiskReadBytesPersec"]) / 1024, num(x["DiskWriteBytesPersec"]) / 1024, Math.Max(0, Math.Min(100, 100 - num(x["PercentIdleTime"])))));
            }
            return 0;
        }
        // last: the boots and shutdowns the System log remembers (who logged on is in the Security log, which needs admin)
        // how boot k ended (boots: newest first). Event 6008, "the last shutdown was unexpected", is written when the PC starts again, beside that start's
        // 6005: it belongs to the boot before, and says nothing about when the power went - so a crash has no length (-1) here (1 Jan 2027)
        internal static Tuple<string, TimeSpan> LastEnd(List<EvLog.Ev> ev, List<EvLog.Ev> boots, int k)
        {
            var b = boots[k]; bool crash = k > 0 && ev.Any(e => e.Id == 6008 && boots.OrderBy(z => Math.Abs((z.T - e.T).TotalSeconds)).First() == boots[k - 1]);
            var end = ev.Where(e => (e.Id == 6006 || e.Id == 1074) && e.T > b.T && (k == 0 || e.T < boots[k - 1].T)).OrderBy(e => e.T).FirstOrDefault();
            if (crash) return Tuple.Create("crash", TimeSpan.FromSeconds(-1));
            if (end == null) return k == 0 ? Tuple.Create("still running", DateTime.UtcNow - b.T) : Tuple.Create("end not logged", TimeSpan.FromSeconds(-1));
            return Tuple.Create(end.T.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture), end.T - b.T);
        }
        int Last(ShCtx c)
        {
            string err; var ev = EvLog.Recent("System", "EventID=6005 or EventID=6006 or EventID=6008 or EventID=1074", 24 * 60, 80, out err) ?? new List<EvLog.Ev>();
            var boots = ev.Where(e => e.Id == 6005).OrderByDescending(e => e.T).ToList();
            if (boots.Count == 0) { OL(c, "wtmp: no boots recorded" + (err != "" ? " (" + err + ")" : "")); return 1; }
            for (int k = 0; k < boots.Count; k++)
            {
                var b = boots[k]; var end = LastEnd(ev, boots, k); string upTo = end.Item1; TimeSpan dur = end.Item2;
                OL(c, "reboot   system boot  " + b.T.ToLocalTime().ToString("ddd MMM dd HH:mm", CultureInfo.InvariantCulture) + " - " + upTo.PadRight(14) + (dur < TimeSpan.Zero ? "" : "(" + (dur.Days > 0 ? dur.Days + "+" : "") + dur.ToString(@"hh\:mm", CultureInfo.InvariantCulture) + ")"), k == 0 ? ShGreen : ShFg);
            }
            if (c.Out.Screen) OL(c, "(sign-ins are in the Security log, which needs admin - these are the boots)", ShDim);
            return 0;
        }
        int Hostnamectl(ShCtx c)
        {
            var cs = Wmi("SELECT Manufacturer, Model, PCSystemType FROM Win32_ComputerSystem", "Manufacturer", "Model", "PCSystemType"); var bios = Wmi("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS", "SMBIOSBIOSVersion", "ReleaseDate");
            string pn = WinReg("ProductName"), dv = WinReg("DisplayVersion"), build = WinReg("CurrentBuild"), ubr = WinReg("UBR");
            bool laptop = cs != null && cs.Count > 0 && cs[0]["PCSystemType"] == "2";
            Action<string, string> row = (k, v) => { if (v != "") { O(c, k.PadLeft(17) + ": ", ShDim); OL(c, v); } };
            row("Static hostname", Environment.MachineName.ToLowerInvariant()); bool csRead = cs != null && cs.Count > 0;   /* T138-2: unread WMI leaves the chassis out rather than calling it a desktop */
            row("Icon name", !csRead ? "" : laptop ? "computer-laptop" : "computer-desktop"); row("Chassis", !csRead ? "" : laptop ? "laptop" : "desktop");
            row("Operating System", WinName() + (dv != "" ? " " + dv : "")); row("Kernel", "Windows NT " + WinVer() + (ubr != "" ? "." + ubr : ""));
            row("Architecture", Environment.Is64BitOperatingSystem ? "x86-64" : "x86");
            if (cs != null && cs.Count > 0) { row("Hardware Vendor", cs[0]["Manufacturer"]); row("Hardware Model", cs[0]["Model"]); }
            if (bios != null && bios.Count > 0) row("Firmware Version", bios[0]["SMBIOSBIOSVersion"]);
            return 0;
        }
        int Timedatectl(ShCtx c)
        {
            var now = DateTimeOffset.Now; var tz = TimeZoneInfo.Local; bool dst = tz.IsDaylightSavingTime(now);
            Action<string, string> row = (k, v) => { O(c, k.PadLeft(25) + ": ", ShDim); OL(c, v); };
            row("Local time", now.ToString("ddd yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + (dst ? tz.DaylightName : tz.StandardName));
            row("Universal time", now.UtcDateTime.ToString("ddd yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC");
            row("Time zone", tz.Id + " (UTC" + (now.Offset < TimeSpan.Zero ? "-" : "+") + now.Offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture) + ")");
            row("NTP service", "Windows Time (w32time)"); row("System clock synchronized", "unknown here - the ntp tool compares your clock with a time server");
            return 0;
        }
    }
}
