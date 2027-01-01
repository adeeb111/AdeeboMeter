// am - every tool of the Toolbox as a command, for a terminal: am, am <tool>, am dig example.com
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    static class Am
    {
        static readonly HashSet<string> files = new HashSet<string> { "certfile", "chain", "pfx", "csr", "certconv", "hashf", "certmatch", "certlive", "certcmp", "encrypt", "decrypt" };   /* a file here is a file of this folder */ static bool colour; internal static string In(string c, string s) { return colour ? "\x1b[" + c + "m" + s + "\x1b[0m" : s; }
        public static int Go(string[] a)
        {
            colour = !Console.IsOutputRedirected && Environment.GetEnvironmentVariable("NO_COLOR") == null; if (a.Length > 0 && a[0] == "journey") return Trek.Cli(a.Skip(1).ToList()); if (a.Length > 0 && a[0] == "allchecks") return Checks.Cli(a.Skip(1).ToList()); string none; var all = FullView.Listed(out none).ToDictionary(t => t[0]); if (a.Length == 0 || a[0] == "help" || a[0] == "--help") { List(all); return 0; }
            string[] me; if (!all.TryGetValue(a[0], out me))
            {
                var near = all.Values.Where(t => t[0].Contains(a[0], StringComparison.OrdinalIgnoreCase) || t[1].Contains(a[0], StringComparison.OrdinalIgnoreCase)).Take(12).ToList(); if (near.Count == 0) { Console.Error.WriteLine("am: no tool \"" + a[0] + "\". All of them: am"); return 2; } foreach (var t in near) Console.WriteLine("  " + In("34", t[0].PadRight(14)) + t[1]); return 2;
            }
            var asks = me[2] == "" ? new string[0] : me[2].Split('|'); var given = a.Skip(1).ToList(); if (given.Count > asks.Length) { Console.Error.WriteLine("am " + me[0] + ": too many words. It takes: " + (asks.Length == 0 ? "nothing" : string.Join(" | ", asks))); return 2; }
            if (asks.Length > 0 && given.Count == 0) { Console.WriteLine(In("1", me[1])); for (int i = 0; i < asks.Length; i++) Console.WriteLine("  " + (i + 1).ToString(CultureInfo.InvariantCulture) + "  " + asks[i]); if (!Ask(asks, me[3], given)) return 2; }
            else for (int i = 0; i < given.Count; i++) if (i < me[3].Length && me[3][i] == '1') { Console.Error.WriteLine("am " + me[0] + ": a password on the command line can be read by others. Start it without words: it asks."); return 2; }
            while (given.Count < asks.Length) given.Add(""); string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return ToolsProgram.Do(me[0], given.Select(g => g.StartsWith("~/", StringComparison.Ordinal) ? home + g.Substring(1) : g).Select((g, i) => files.Contains(me[0]) && i < asks.Length && g != "" && g[0] != '/' && File.Exists(g) ? Path.GetFullPath(g) : g).ToArray(), Row, Status);
        }
        static bool Ask(string[] asks, string secret, List<string> into)
        {
            if (Console.IsInputRedirected) { Console.Error.WriteLine("give the words after the tool's name"); return false; } for (int i = 0; i < asks.Length; i++) { Console.Write("  " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": "); if (i < secret.Length && secret[i] == '1') { var b = new StringBuilder(); while (true) { var k = Console.ReadKey(true); if (k.Key == ConsoleKey.Enter) break; if (k.Key == ConsoleKey.Backspace) { if (b.Length > 0) b.Length--; } else if (!char.IsControl(k.KeyChar)) b.Append(k.KeyChar); } Console.WriteLine(); into.Add(b.ToString()); } else { string l = Console.ReadLine(); if (l == null) return false; into.Add(l.Trim()); } } return true;
        }
        static void List(Dictionary<string, string[]> all)
        {
            int w; try { w = Console.IsOutputRedirected ? 80 : Math.Max(40, Console.WindowWidth); } catch (IOException) { w = 80; } const int cell = 42; int cols = Math.Max(1, w / cell), at = 0; Action end = () => { if (at > 0) Console.WriteLine(); at = 0; };
            foreach (var raw in FullView.ListText().Split('\n')) { string l = raw.Trim(); if (l == "" || l[0] == '#') continue; if (l[0] == '=') { end(); Console.WriteLine("\n" + In("1", l.Substring(1).Split('|')[1].Trim())); continue; } if (l[0] == '+') continue; foreach (var id in l.Split(' ')) { string[] t; if (!all.TryGetValue(id, out t)) continue; string n = t[1].Length > cell - 16 ? t[1].Substring(0, cell - 17) + "…" : t[1]; Console.Write(In("34", id.PadRight(14)) + n.PadRight(cell - 14)); if (++at == cols) end(); } } end();
            Console.WriteLine("\n  am <tool>            what it needs\n  am dig example.com   run it\n  am journey <site> [step or layer] [--bits]   one packet to a site and back, step by step; 14 or L2 shows those in full, --bits the frame bit by bit\n  am allchecks [start|stop]                    what every check last said, worst first; start runs them all once\n  adeebometer          ping, trace, speed_test, wifi_nearby and how the network is");
        }
        public static bool Bad;   /* something red was found: a script learns it from the exit code (1) */
        static string said = ""; internal static void Wipe() { if (said != "") Console.Error.Write("\r\x1b[K"); said = ""; }
        internal static void Status(string s) { if (Console.IsErrorRedirected || !colour) return; Wipe(); if (s != "") { said = s.Length > 70 ? s.Substring(0, 70) : s; Console.Error.Write(In("2", said)); } }
        static void Row(int lv, string n, string v, string adv)
        {
            if (lv == 2) Bad = true; Wipe(); if (lv < 0) { Console.WriteLine("\n" + In("1", Clean(n)) + (v == "" ? "" : "  " + In("2", Clean(v)))); return; } if (lv == 5 || lv == 8) { Console.WriteLine("  " + Clean(n == "" ? v : n)); return; } var l = Clean(v).Split('\n'); Console.WriteLine("  " + In(lv == 0 ? "32" : lv == 1 ? "33" : lv == 2 ? "31" : "2", lv == 0 ? "✓" : lv == 1 ? "!" : lv == 2 ? "✗" : "·") + " " + Clean(n).PadRight(24) + " " + l[0]); foreach (var m in l.Skip(1)) Console.WriteLine(new string(' ', 29) + m); if (adv != "") Console.WriteLine(new string(' ', 29) + In("2", Clean(adv)));
        }
        internal static string Clean(string s) { return new string((s ?? "").Where(c => c == '\n' || !char.IsControl(c)).ToArray()); }   /* what a server sent can't steer the terminal */
    }
}
