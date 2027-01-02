// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // Ask and the Toolbox (2 Jan 2027, from the trial of the chat on a PC: 159 checks, and Ask found a third of them):
    //   AskCalled, AskAbout  what the Toolbox says of each tool, as data for MindBot: what it is called in all its words, and why it
    //             helps. MindBot finds the tool by these, so a new tool is found the day it is made, with no example sentence written for it
    //   AskSum    a calculator asked in one sentence: its own form (CalcSpec) says which numbers, units and choices it takes, the
    //             sentence fills them in, and the calculator works it out. A number it can't place, or a box that stays empty, and
    //             nothing is worked out: then the tool is only offered
    sealed partial class FullView
    {
        internal static string AskCalled(string id)
        {
            var l = new List<string>(); var t = Explain.Term("tb." + id); if (t != null) { l.Add(t.Friendly); l.Add(t.Tag); }
            l.AddRange(Synonyms.Where(s => Array.IndexOf(s.Value.Split(' '), id) >= 0).Select(s => s.Key));
            /* a calculator is known by what it takes as well: dBm, a RAID level, Canadian dollars */
            var sp = SpecOf(id); if (sp != null) foreach (var f in sp.F) { l.Add(f.Label); l.AddRange(f.Units); l.AddRange(f.Opts); l.AddRange(f.Names); if (f.Show != "") l.Add(f.Show); }
            return string.Join(". ", l.Where(x => !string.IsNullOrEmpty(x)).Distinct());
        }
        internal static string AskAbout(string id)
        {
            var l = new List<string>(); var t = Explain.Term("tb." + id); if (t != null) l.Add(t.Why);
            return string.Join(". ", l.Where(x => !string.IsNullOrEmpty(x)).Distinct());
        }
        /* a number of a sentence: where it stands, its value as typed, its unit in the calculators' own writing ("" when it has none) */
        sealed class Said { public int At, End; public string Num = "", Unit = "", Raw = "", After = ""; public bool Used; }
        static readonly string[] Counted = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };
        /* units written out, as the calculators write them; the rest are read as they stand */
        static readonly string[][] Spelled = {
            new[] { "(?:tera|giga|mega|kilo)?bits? (?:per|a|an|/) ?second", "bps" }, new[] { "(?:tera|giga|mega|kilo)?bytes? (?:per|a|an|/) ?second", "B/s" }, new[] { "terabytes?", "TB" }, new[] { "gigabytes?|gigs?", "GB" }, new[] { "megabytes?", "MB" }, new[] { "gigabit", "Gbps" }, new[] { "megabits?", "Mbps" },
            new[] { "percent|per cent", "%" }, new[] { "hours?|hrs?", "h" }, new[] { "minutes?|mins?", "min" }, new[] { "seconds?|secs?", "s" }, new[] { "milliseconds?", "ms" }, new[] { "watts?", "W" }, new[] { "volts?", "V" }, new[] { "kilomet(?:er|re)s?", "km" }, new[] { "miles?", "mi" }, new[] { "dollars?|bucks", "$" } };
        static string UnitAs(string u)
        {
            string l = u.ToLowerInvariant().Trim(); foreach (var s in Spelled) if (Regex.IsMatch(l, "^(?:" + s[0] + ")$")) { string p = s[1] == "bps" || s[1] == "B/s" ? l.StartsWith("tera", StringComparison.Ordinal) ? "T" : l.StartsWith("giga", StringComparison.Ordinal) ? "G" : l.StartsWith("mega", StringComparison.Ordinal) ? "M" : l.StartsWith("kilo", StringComparison.Ordinal) ? "K" : "" : ""; return p + s[1]; }
            return u.Trim();
        }
        static List<Said> SaidIn(string q)
        {
            var l = new List<Said>(); string words = string.Join("|", Counted.Skip(1)), spelled = string.Join("|", Spelled.Select(s => s[0]));
            foreach (Match m in Regex.Matches(q, @"(?<![\w./:-])(?:(?<d>\$|€|£)\s?)?(?<n>\d+(?:,\d{3})*(?:\.\d+)?|(?:" + words + @")(?![\w-]))(?:\s?(?<u>%|(?:" + spelled + @")(?![\w/])|(?:[KMGT]i?[Bb](?:ps|it|/s)?|[A-Za-z]{1,3}Hz|dBi|dBm|k?Wh?|mW|Ah|V|ms|km|mi|m|h|s|min)(?![\w/])))?(?<r>[A-Za-z]\w*)?(?![.:/]?\d|[.:/]\d)", RegexOptions.IgnoreCase))
            {
                if (m.Groups["r"].Success && m.Groups["u"].Success) continue; string n = m.Groups["n"].Value; int w = Array.IndexOf(Counted, n.ToLowerInvariant());
                var s = new Said { At = m.Index, End = m.Index + m.Length, Raw = m.Value.Trim(), Num = w >= 0 ? w.ToString(CultureInfo.InvariantCulture) : n.Replace(",", ""), Unit = m.Groups["d"].Success ? "$" : UnitAs(m.Groups["u"].Value) }; if (m.Groups["r"].Success) s.Unit = m.Groups["r"].Value;
                var p = Regex.Match(q.Substring(s.End), @"^\s*(?:an?|per|each|every)\s+(hour|day|week|month|quarter|year)\b", RegexOptions.IgnoreCase); if (p.Success) s.After = " a " + p.Groups[1].Value.ToLowerInvariant(); l.Add(s);
            }
            return l;
        }
        static bool Same(string a, string b) { return a != "" && string.Equals(a.Replace(" ", ""), b.Replace(" ", ""), StringComparison.OrdinalIgnoreCase); }
        static string[] WordsOf(string label) { return Regex.Matches(Regex.Replace(label, @"\([^)]*\)", " ").ToLowerInvariant(), "[a-z][a-z-]{2,}").Cast<Match>().Select(m => m.Value.TrimEnd('s')).Where(w => w != "the" && w != "you" && w != "your" && w != "each" && w != "time" && w != "and" && w != "per").ToArray(); }
        /* the number that stands by one of these words, "RAID 5", "50 shares", "four 8 TB disks": the nearest with no unit, and with no other number of its own kind between them */
        static Said By(string q, List<Said> all, string[] ws)
        {
            Said best = null; int d = 99; string low = q.ToLowerInvariant(); foreach (var w in ws) foreach (Match m in Regex.Matches(low, @"\b" + Regex.Escape(w) + @"(?:s|es)?\b")) foreach (var s in all.Where(x => !x.Used && x.Unit == ""))
            { bool before = s.End <= m.Index; int a = before ? s.End : m.Index + m.Length, b = before ? m.Index : s.At; if (b < a) continue; string gap = low.Substring(a, b - a); int n = Regex.Matches(gap, @"\S+").Count; if (n > 2 || Regex.IsMatch(gap, "[,;.!?]") || n >= d) continue; d = n; best = s; }
            return best;
        }
        static string Money(string code)
        {
            string cc = code == "EUR" ? "DE" : code.Substring(0, 2); try { return new RegionInfo(cc).CurrencyEnglishName; } catch (ArgumentException) { return code; }
        }
        /* where a choice stands in the sentence, -1 when it is not in it: as it is written, or with its unit or by its label ("80 MHz" for 80 of the channel width, "Wi-Fi 6" for the generation) */
        static int Chosen(string q, string opt, CF f, List<Said> all, out Said by)
        {
            by = null; string o = Regex.Escape(opt).Replace(@"\ ", @"\s?"); bool num = Regex.IsMatch(opt, @"^\d+(?:\.\d+)?$");
            if (!num)
            {
                var s1 = all.FirstOrDefault(x => !x.Used && Same(x.Raw, opt)); if (s1 != null) { by = s1; return s1.At; } var m = Regex.Match(q, @"(?<![\w.])" + o + @"s?(?![\w])", opt.Length <= 3 ? RegexOptions.None : RegexOptions.IgnoreCase); if (m.Success) return m.Index;
                if (opt.Length == 3 && Array.IndexOf(Currencies, opt) >= 0) { foreach (var w in Money(opt).Split(' ').Reverse().Where(x => !Regex.IsMatch(x, "^(?:Dollar|Yuan|Franc|Peso|Pound|Rupee)$") || Currencies.Count(c => Money(c).Contains(x)) == 1)) { m = Regex.Match(q, @"\b" + Regex.Escape(w) + @"s?\b", w.Length <= 3 ? RegexOptions.None : RegexOptions.IgnoreCase); if (m.Success) return m.Index; } }
                return -1;
            }
            string unit = Regex.Match(f.Label, @"\(([A-Za-z]{2,5})\)").Groups[1].Value; by = all.FirstOrDefault(x => !x.Used && x.Num == opt && (unit != "" && Same(x.Unit, unit) || x.Unit == "" && By(q, new List<Said> { x }, WordsOf(f.Label)) != null)); return by == null ? -1 : by.At;
        }
        /* the sentence in this calculator's boxes; null when a number stays over or nothing was filled in. took: what stood for it; taken: what nobody said and was taken as usual */
        static string[] SumBoxes(string id, string q, List<string> took, List<string> taken)
        {
            var sp = SpecOf(id); if (sp == null) return null; var all = SaidIn(q); var f0 = sp.F; var box = new string[4]; var filled = new HashSet<CF>();
            Action<CF, Said, string> put = (f, s, text) => { if (s != null) { s.Used = true; took.Add(s.Raw); } f.Text = text; filled.Add(f); };
            /* a number with its unit tells the box by itself */
            foreach (var f in f0.Where(x => x.Kind == 'n' && (x.Units.Length > 0 || x.Show != "")))
            {
                var s = all.FirstOrDefault(x => !x.Used && (f.Units.Any(u => Same(u.Split(' ')[0], x.Unit) && (x.After != "" || u.IndexOf(' ') < 0)) || f.Show != "" && Same(f.Show.Split(' ')[0], x.Unit))); if (s == null) { if (!filled.Any(x => x.Map == f.Map && x.Show == f.Show && f.Show != "") || f.Glue.Trim() != "and") continue; f.Text = filled.First(x => x.Map == f.Map && x.Show == f.Show).Text; filled.Add(f); continue; }
                int u1 = Array.FindIndex(f.Units, u => Same(u, s.Unit + s.After)), u0 = u1 >= 0 ? u1 : Array.FindIndex(f.Units, u => Same(u, s.Unit)); if (u0 < 0 && f.Units.Length > 0) { f.Units = new[] { s.Unit + s.After }; u0 = 0; } f.Unit = Math.Max(0, u0); put(f, s, s.Num);
            }
            /* a speed or a size said with no number is one of it: "over gigabit" */
            foreach (var f in f0.Where(x => x.Kind == 'n' && !filled.Contains(x) && x.Units.Length > 0)) { var m = Regex.Match(q, @"(?<!\d\s?)\b(?:over |on |an? )(gigabit|terabyte|gigabyte)\b", RegexOptions.IgnoreCase); int u = m.Success ? Array.FindIndex(f.Units, x => Same(x, UnitAs(m.Groups[1].Value))) : -1; if (u >= 0) { f.Unit = u; put(f, null, "1"); took.Add(m.Value); } }
            /* the choices, in the order they are said where two boxes take the same ones ("dollars in Canadian") */
            var gone = new HashSet<string>();
            foreach (var f in f0.Where(x => x.Kind == 'c'))
            {
                int best = -1, at = int.MaxValue; Said by = null; for (int k = 0; k < f.Opts.Length; k++) { Said s; if (gone.Contains(f.Opts[k])) continue; int a = Chosen(q, f.Opts[k], f, all, out s); if (a < 0) continue; if (Regex.IsMatch(q.Substring(0, a), @"\b(?:an?|one|\d+)\s+(?:\w+\s+)?$", RegexOptions.IgnoreCase) && f0.Count(x => x.Opts.Contains(f.Opts[k])) == 1) a -= 1000; if (a < at || a == at && f.Opts[k].Length > f.Opts[best].Length) { best = k; at = a; by = s; } }
                if (best >= 0) { f.Sel = best; gone.Add(f.Opts[best]); if (by != null) by.Used = true; took.Add(by != null ? by.Raw : f.Opts[best]); filled.Add(f); } else if (f.Label.IndexOf("optional", StringComparison.OrdinalIgnoreCase) < 0) taken.Add(f.Label + " " + f.Opts[f.Sel]);
            }
            /* counted things: "two 4K streams and three video calls" */
            foreach (var f in f0.Where(x => x.Kind == 'k')) { bool any = false; for (int k = 0; k < f.Tokens.Length; k++) { f.Counts[k] = 0; var s = all.FirstOrDefault(x => !x.Used && x.Unit == "" && Regex.IsMatch(q.Substring(x.End), @"^\s+(?:\w+\s+)?" + Regex.Escape(f.Tokens[k]) + @"s?\b", RegexOptions.IgnoreCase)); if (s == null) continue; int n; if (!int.TryParse(s.Num, out n)) continue; f.Counts[k] = n; s.Used = true; took.Add(s.Raw + " " + f.Tokens[k]); any = true; foreach (var x in all.Where(x => Same(x.Raw, f.Tokens[k]))) x.Used = true; } if (any) filled.Add(f); }
            /* a number that stands by the word of its box */
            foreach (var f in f0.Where(x => (x.Kind == 's' || x.Kind == 'n') && !filled.Contains(x))) { var s = By(q, all, WordsOf(f.Label)); int n; if (s == null) continue; if (f.Kind == 's') { if (!int.TryParse(s.Num, out n) || n < f.Min || n > f.Max) continue; f.Step = n; } put(f, s, s.Num); }
            /* lists: what was paid each time stands after "at", how many before it */
            foreach (var f in f0.Where(x => x.Kind == 'l')) { bool price = WordsOf(f.Label).Contains("price"); var its = all.Where(x => !x.Used && x.Unit == "" && (f0.Count(y => y.Kind == 'l') < 2 || Regex.IsMatch(q.Substring(0, x.At), @"\b(?:at|for)\s+$", RegexOptions.IgnoreCase) == price)).ToList(); if (its.Count == 0) continue; f.Items = its.Select(x => x.Num).ToList(); foreach (var x in its) { x.Used = true; took.Add(x.Raw); } filled.Add(f); }
            /* prices stand after "at", in the order they were paid and got */
            foreach (var f in f0.Where(x => x.Kind == 'n' && !filled.Contains(x) && WordsOf(x.Label).Contains("price"))) { var s = all.FirstOrDefault(x => !x.Used && (x.Unit == "" || x.Unit == "$") && Regex.IsMatch(q.Substring(0, x.At), @"\b(?:at|for)\s+$", RegexOptions.IgnoreCase)); if (s != null) put(f, s, s.Num); }
            /* one number and one box left over belong together */
            { var left = all.Where(x => !x.Used && (x.Unit == "" || x.Unit == "$")).ToList(); var need = f0.Where(x => x.Kind == 'n' && !filled.Contains(x) && x.Units.Length == 0 && x.Label.IndexOf("optional", StringComparison.OrdinalIgnoreCase) < 0).ToList(); if (left.Count == 1 && need.Count > 0) put(need[0], left[0], left[0].Num); }
            foreach (var f in f0.Where(x => x.Kind == 't'))
            {
                string cue = (f.Text + " " + string.Join(" ", f.Presets)); var net = Regex.Match(q, @"(?<![\w.:])(?:\d{1,3}(?:\.\d{1,3}){3}(?:/\d{1,2})?|[0-9a-fA-F]{0,4}(?::[0-9a-fA-F]{0,4}){2,7}(?:/\d{1,3})?|/\d{1,3}|0x[0-9a-fA-F]+)(?![\w.:])"); var s = all.FirstOrDefault(x => !x.Used && (x.Unit == "" ? Regex.IsMatch(cue, @"(?:^|\s)\d+(?:\s|$)") && !cue.Contains("%") : Regex.IsMatch(cue, @"\d\s?" + Regex.Escape(x.Unit) + @"(?![\w])", RegexOptions.IgnoreCase)));
                if (s != null) { bool fall = f.Text.StartsWith("-", StringComparison.Ordinal) && Regex.IsMatch(q, @"\b(?:falls?|fell|fallen|drop\w*|lost|loses?|losing|down|crash\w*|declin\w*)\b", RegexOptions.IgnoreCase); put(f, s, (fall ? "-" : "") + s.Num + (s.Unit == "" ? "" : s.Unit == "%" ? "%" : " " + s.Unit) + s.After); }
                else if (net.Success && Regex.IsMatch(cue, @"[./:]")) { f.Text = net.Value; filled.Add(f); took.Add(net.Value); foreach (var x in all.Where(x => x.At >= net.Index && x.At < net.Index + net.Length)) x.Used = true; } else f.Text = "";
            }
            /* what the box itself takes in another writing, as its hint says: "or 216 Wh" in the place of volts and amp hours */
            string[] hints; if (SumHints.TryGetValue(id, out hints)) foreach (var s in all.Where(x => !x.Used && x.Unit != "").ToList()) for (int i = 0; i < hints.Length; i++) if (Regex.IsMatch(hints[i], @"\d\s?" + Regex.Escape(s.Unit) + @"(?![\w])", RegexOptions.IgnoreCase) && !f0.Any(f => f.Map == i && filled.Contains(f))) { box[i] = s.Num + " " + s.Unit; s.Used = true; took.Add(s.Raw); foreach (var f in f0.Where(f => f.Map == i)) { filled.Add(f); f.Kind = '-'; } break; }
            /* the first box is what the sum is about: what it is may not be guessed ("one ES contract" is no oil) */
            if (all.Count == 0) foreach (var f in f0.Where(x => x.Kind == 'n' && x.Map == 0 && x.Text == "1")) filled.Add(f);   /* "in a tonne": one of it */
            if (filled.Count == 0 || all.Any(x => !x.Used) || f0.Any(x => x.Map == 0) && !f0.Any(x => x.Map == 0 && filled.Contains(x) && x.Kind != 's' || box[0] != null)) return null;
            foreach (var f in f0) if (!filled.Contains(f)) { if (f.Kind == 'n') f.Text = f.Text == "1" && all.Count == 0 ? "1" : ""; else if (f.Kind == 'l') f.Items.Clear(); else if (f.Kind == 'k') f.Counts = f.Counts.Select(x => 0).ToArray(); else if (f.Kind == 's' && f.Map >= 0) { if (f.Min == 1) f.Step = 1; taken.Add(f.Label + " " + f.Step); } }
            var made = Compose(sp); for (int i = 0; i < 4; i++) made[i] = box[i] ?? made[i]; return made;
        }
        static readonly Dictionary<string, string[]> SumHints = new Dictionary<string, string[]> { { "ups", new[] { "2 x 12 V 9 Ah, or 216 Wh", "300 W" } } };
        /* worked out: what came of it, line by line; null when this sentence can't be (then the tool is offered, with the boxes that were filled in). A currency's rate is looked up online: that waits for Run */
        internal static List<string> AskSum(string id, string q, List<string> took, List<string> taken, out string[] a)
        {
            Func<string[], List<string[]>> f; a = SumBoxes(id, q, took, taken); if (a == null || a.All(string.IsNullOrEmpty) || !Calc.Sums.TryGetValue(id, out f)) return null;
            List<string[]> rows; try { rows = Calc.Door(id, a, f); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ask sum " + id + ": " + e.Message); return null; }
            if (rows == null || rows.Count == 0 || rows.Any(r => r.Length > 4 && r[0] == "2" && r[4] == "u") || rows[0].Length < 3) return null;
            /* what was asked for by name first, then the tool's own order */
            var said = new HashSet<string>(WordsOf(q)); return rows.Where(r => r.Length > 2 && r[0] != "-1" && r[1] != "" && r[2] != "").OrderBy(r => WordsOf(r[1]).Any(said.Contains) ? 0 : 1).Take(3).Select(r => r[1].Trim() + ": " + r[2].Trim()).ToList();
        }
    }
}
