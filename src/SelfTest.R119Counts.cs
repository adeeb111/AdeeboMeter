using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec: the token counts and the AI folders - each token counted once, none from before counting began, no half-read size
    // saved as a whole one, and "the same file twice" only when it is. All lines here are made up.
    static partial class SelfTest
    {
        static partial void R119CountsTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            const string At = "2026-12-20T15:00:00.000Z"; var never = DateTime.MinValue;
            Func<string, int, string, string, string> msg = (id, tout, extra, at) => "{\"parentUuid\":null,\"type\":\"assistant\",\"message\":{" + (id == "" ? "" : "\"id\":\"" + id + "\",") + "\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"a } \\\" { b\\\\\"}],\"usage\":{\"input_tokens\":10," + extra + "\"output_tokens\":" + tout.ToString(CultureInfo.InvariantCulture) + "}},\"timestamp\":\"" + at + "\"}";
            Func<Dictionary<DateTime, double[]>, double> sum = d => d.Values.Sum(v => v[0] + v[1] + v[2]);
            Func<string> temp = () => { var d = Path.Combine(Path.GetTempPath(), "am-counts-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(d); return d; };
            Action<string> gone = d => { try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } };
            T("r119 counts: one Claude message counts once - in one read, over two, in two files and after a restart", () =>
            {
                var bad = new List<string>(); string a = msg("msg_bdrk_01A-b_c", 40, "", At);
                double n = sum(AgentTokens.Claude(new[] { a, a })); if (n != 50) bad.Add("one read: " + n);
                var ids = new AgentTokens.Ids(); n = sum(AgentTokens.Claude(new[] { a }, ids, never)); n += sum(AgentTokens.Claude(new[] { a }, ids, never)); if (n != 50) bad.Add("two reads: " + n);
                var back = new AgentTokens.Ids(ids.Rows()); n = sum(AgentTokens.Claude(new[] { a }, back, never)); if (n != 0 || back.Changed) bad.Add("after a restart: " + n + (back.Changed ? ", written again for nothing" : ""));
                ids = new AgentTokens.Ids(); n = sum(AgentTokens.Claude(new[] { msg("msg_S", 1, "", At), msg("msg_S", 25, "", At) }, ids, never)); if (n != 35) bad.Add("a message still being written: " + n);
                n = sum(AgentTokens.Claude(new[] { msg("msg_S", 40, "", At), msg("msg_S", 25, "", At) }, ids, never)); if (n != 15) bad.Add("its last numbers in the next read: " + n);
                n = sum(AgentTokens.Claude(new[] { msg("", 40, "", At), msg("", 40, "", At) })); if (n != 100) bad.Add("no id, two lines: " + n);
                ids = new AgentTokens.Ids(); for (int i = 0; i < 20000; i++) { double x = 1, y = 0, z = 0; ids.New("msg_" + i, ref x, ref y, ref z); }
                if (ids.Count > 16000 || ids.Rows().Count != AgentTokens.Ids.Max) bad.Add("ids kept: " + ids.Count); double p = 1, q = 0, r = 0; ids.New("msg_19999", ref p, ref q, ref r); if (p != 0) bad.Add("the newest id was dropped");
                string dir = temp();
                try
                {
                    string cl = Path.Combine(dir, "claude"), cx = Path.Combine(dir, "codex"); Directory.CreateDirectory(Path.Combine(cl, "p1")); Directory.CreateDirectory(Path.Combine(cl, "p2")); Directory.CreateDirectory(cx);
                    string f1 = Path.Combine(cl, "p1", "a.jsonl"), f2 = Path.Combine(cl, "p2", "b.jsonl"); File.WriteAllText(f1, a + "\n"); File.WriteAllText(f2, a + "\n");
                    double got = 0; var pos = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase); ids = new AgentTokens.Ids(); Func<bool> go = () => false; Action<string, DateTime, double[]> add = (ag, d, t) => got += t.Sum();
                    AgentTokens.ReadIn(cl, cx, pos, ids, never, go, add); if (got != 50) bad.Add("two files: " + got);
                    File.AppendAllText(f1, a + "\n" + msg("msg_new", 90, "", At) + "\n"); AgentTokens.ReadIn(cl, cx, pos, new AgentTokens.Ids(ids.Rows()), never, go, add); if (got != 150) bad.Add("a second run: " + got);
                    got = 0; int asked = 0; AgentTokens.ReadIn(cl, cx, new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase), new AgentTokens.Ids(), never, () => ++asked > 1, add); if (got != 0) bad.Add("history deleted while it read: " + got + " still added");
                    // an old Codex session seen for the first time: what it used before isn't added when it goes on
                    string f3 = Path.Combine(cx, "old.jsonl"); Func<int, string> tot = v => "{\"timestamp\":\"" + At + "\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":" + v + ",\"cached_input_tokens\":0,\"output_tokens\":0}}}}\n";
                    File.WriteAllText(f3, tot(9000)); File.SetCreationTime(f3, DateTime.Now.AddDays(-9)); got = 0; string none = Path.Combine(dir, "none"); AgentTokens.ReadIn(none, cx, pos, ids, never, go, add);
                    File.AppendAllText(f3, tot(9100) + tot(9150)); AgentTokens.ReadIn(none, cx, pos, ids, never, go, add); if (got != 50) bad.Add("an old Codex session going on: " + got);
                }
                finally { gone(dir); }
                end(bad);
            });
            T("r119 counts: usage with lists and objects inside counts; a \"usage\" in what was said or in a tool doesn't", () =>
            {
                var bad = new List<string>();
                double n = sum(AgentTokens.Claude(new[] { msg("msg_N", 40, "\"cache_creation\":{\"ephemeral_5m_input_tokens\":7,\"input_tokens\":900},\"server_tool_use\":{\"web_search_requests\":3},\"iterations\":[{\"input_tokens\":10,\"output_tokens\":40}],\"service_tier\":\"standard\",\"speed\":null,", At) })); if (n != 50) bad.Add("nested: " + n);
                n = sum(AgentTokens.Claude(new[] { msg("msg_N2", 20, "\"cache_creation_input_tokens\":5,\"cache_read_input_tokens\": 15 ,", At) })); if (n != 50) bad.Add("the cache's numbers: " + n);
                string use = "\"usage\":{\"input_tokens\":700,\"output_tokens\":70}";
                foreach (var l in new[] {
                    "{\"timestamp\":\"" + At + "\",\"message\":{\"id\":\"msg_T1\",\"content\":[{\"type\":\"tool_use\",\"id\":\"toolu_1\",\"input\":{" + use + "}}]}}",
                    "{\"timestamp\":\"" + At + "\",\"toolUseResult\":{" + use + "},\"message\":{\"role\":\"user\",\"content\":\"x\"}}",
                    "{\"timestamp\":\"" + At + "\"," + use + "}", "{\"message\":\"text\"," + use + "}", "[{\"message\":{" + use + "}}]",
                    "{\"timestamp\":\"" + At + "\",\"message\":{\"id\":\"msg_T2\",\"content\":\"" + use.Replace("\"", "\\\"") + "\"}}", "{\"message\":{\"id\":\"msg_T3\"," + use })
                { n = sum(AgentTokens.Claude(new[] { l })); if (n != 0) bad.Add(n + " from " + l); }
                n = sum(AgentTokens.Claude(new[] { "{\"message\":{\"content\":[{\"input\":{\"id\":\"msg_other\"," + use + "}}],\"id\":\"msg_T4\",\"usage\":{\"input_tokens\":10,\"output_tokens\":40}},\"timestamp\":\"" + At + "\"}" })); if (n != 50) bad.Add("a tool's usage before the real one: " + n);
                var day = AgentTokens.Claude(new[] { "{\"snapshot\":{\"timestamp\":\"2020-01-01T12:00:00Z\"}," + msg("msg_D", 40, "", At).Substring(1) }).Keys.Single(); if (day != new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc).ToLocalTime().Date) bad.Add("the day comes from the record's own time: " + day);
                end(bad);
            });
            T("r119 counts: nothing from before counting was switched on, or before the history was deleted", () =>
            {
                var bad = new List<string>(); var cut = new DateTime(2026, 12, 20, 16, 0, 0, DateTimeKind.Utc).ToLocalTime(); string late = "2026-12-20T17:00:00Z"; var ids = new AgentTokens.Ids();
                double n = sum(AgentTokens.Claude(new[] { msg("msg_O", 40, "", At) }, ids, cut)); if (n != 0) bad.Add("an old line: " + n);
                n = sum(AgentTokens.Claude(new[] { msg("msg_O", 40, "", late), msg("msg_P", 40, "", late) }, ids, cut)); if (n != 50) bad.Add("its copy later, and a new one: " + n);
                Func<string, int, int, string> cx = (at, i, o) => "{\"timestamp\":\"" + at + "\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":" + i + ",\"cached_input_tokens\":0,\"output_tokens\":" + o + "}}}}";
                double a = 0, b = 0, c = 0; n = sum(AgentTokens.Codex(new[] { cx(At, 1000, 100), cx(late, 1030, 120) }, ref a, ref b, ref c, cut)); if (n != 50 || a != 1030) bad.Add("Codex: " + n + ", total " + a);
                if (AgentTokens.Latest(cut, cut.AddDays(1), never) != cut.AddDays(1)) bad.Add("the later of the two");
                string f = "ai-tokens-on-selftest.txt"; DateTime at1;
                try
                {
                    Store.Delete(f); if (!AgentTokens.Mark(f, out at1) || at1 != never) bad.Add("no mark yet");
                    if (!AgentTokens.MarkOn(f, cut) || !AgentTokens.Mark(f, out at1) || at1 != cut) bad.Add("the mark: " + at1); AgentTokens.MarkOn(f, cut.AddHours(5)); AgentTokens.Mark(f, out at1); if (at1 != cut) bad.Add("a restart moved the mark: " + at1);
                    AgentTokens.MarkOn(f, cut.AddDays(-2)); AgentTokens.Mark(f, out at1); if (at1 != cut.AddDays(-2)) bad.Add("a mark ahead of the clock stays: " + at1);
                    using (new FileStream(Store.PathOf(f), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) if (AgentTokens.Mark(f, out at1)) bad.Add("a mark in use reads as none");
                }
                finally { Store.Delete(f); }
                end(bad);
            });
            T("r119 counts: the same file twice needs the same contents, and one file under two names is one", () =>
            {
                var bad = new List<string>(); string dir = temp(); bool all; Func<bool> go = () => false;
                try
                {
                    var one = new byte[3 << 20]; new Random(7).NextBytes(one); var other = (byte[])one.Clone(); other[other.Length - 1] ^= 1; var small = Encoding.ASCII.GetBytes("small file");
                    Func<string, byte[], AgentLab.Big> F = (name, b) => { string p = Path.Combine(dir, name); File.WriteAllBytes(p, b); return new AgentLab.Big { Bytes = b.Length, Label = "X: " + name, Path = p }; };
                    var a = F("a.bin", one); var b1 = F("b.bin", other); var c = F("c.bin", one); var s1 = F("s1.bin", small); var s2 = F("s2.bin", small);
                    if (AgentLab.Twice(new List<AgentLab.Big> { a, b1 }, go, out all).Count != 0 || !all) bad.Add("two different files of one size");
                    var t = AgentLab.Twice(new List<AgentLab.Big> { a, b1, c, s1, s2 }, go, out all); if (t.Count != 2 || !t[0].EndsWith("X: a.bin and X: c.bin", StringComparison.Ordinal) || !t[1].EndsWith("X: s1.bin and X: s2.bin", StringComparison.Ordinal)) bad.Add("copies: " + string.Join(" | ", t));
                    var h = new AgentLab.Big { Bytes = one.Length, Label = "X: h.bin", Path = Path.Combine(dir, "h.bin") }; if (StorageLink(h.Path, a.Path) && AgentLab.Twice(new List<AgentLab.Big> { a, h }, go, out all).Count != 0) bad.Add("a hard link is called a copy");
                    if (AgentLab.Twice(new List<AgentLab.Big> { a, c }, () => true, out all).Count != 0 || all) bad.Add("stopped before it compared");
                    c.Path += ".gone"; if (AgentLab.Twice(new List<AgentLab.Big> { a, c }, go, out all).Count != 0) bad.Add("a file that can't be read is called a copy");
                }
                finally { gone(dir); }
                end(bad);
            });
            T("r119 counts: an AI folder not read to its end keeps its last full size", () =>
            {
                var bad = new List<string>(); string dir = temp(), keep = Ledger.DirOverride; List<string> twice; Func<bool> go = () => false; var from = DateTime.Today.AddDays(-1);
                try
                {
                    Ledger.DirOverride = Path.Combine(dir, "ledger"); string a = Path.Combine(dir, "a"), b = Path.Combine(dir, "b"), sub = Path.Combine(a, "in"); Directory.CreateDirectory(sub); Directory.CreateDirectory(b);
                    var hundred = new byte[100]; for (int i = 0; i < 4; i++) File.WriteAllBytes(Path.Combine(i < 2 ? a : sub, i + ".bin"), hundred); File.WriteAllBytes(Path.Combine(b, "x.bin"), hundred);
                    var dirs = new List<string[]> { new[] { "Folder A", a }, new[] { "Folder B", b }, new[] { "Not there", Path.Combine(dir, "no") } };
                    Func<string> now = () => string.Join(",", AgentLab.Storage(from, out twice).OrderBy(x => x.Item1, StringComparer.Ordinal).Select(x => x.Item1 + "=" + x.Item3));
                    AgentLab.Measure(dirs, 100, 20, 60, 1 << 20, go); if (now() != "Folder A=400,Folder B=100") bad.Add("whole: " + now());
                    File.WriteAllBytes(Path.Combine(b, "y.bin"), hundred); AgentLab.Measure(dirs, 3, 20, 60, 1 << 20, go); if (now() != "Folder A=400,Folder B=200") bad.Add("A cut short, B whole: " + now());
                    string file = Directory.GetFiles(Ledger.Dir, "aistore-*.csv").Single(), day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); if (File.ReadAllLines(file).Count(l => l == day + ",*part,Folder A") != 1) bad.Add("no *part line: " + string.Join(" | ", File.ReadAllLines(file)));
                    AgentLab.Measure(dirs, 100, 20, 0, 1 << 20, go); if (now() != "Folder A=400,Folder B=200") bad.Add("no time left: " + now());
                    var before = File.ReadAllText(file); int asked = 0; AgentLab.Measure(dirs, 100, 20, 60, 1 << 20, () => ++asked > 2); if (File.ReadAllText(file) != before) bad.Add("paused half way, still written");
                    AgentLab.Measure(dirs, 100, 20, 60, 1 << 20, go); if (File.ReadAllText(file).Contains("*part") || now() != "Folder A=400,Folder B=200") bad.Add("whole again: " + now());
                    var old = AgentLab.Merge(new[] { "2026-12-01,Folder A,400", "2026-12-01,*twice,1 GB in x and y" }, "2026-12-02", new Dictionary<string, long>(), new[] { "Folder A" }, new List<string>(), false); if (string.Join("|", old) != "2026-12-01,Folder A,400|2026-12-01,*twice,1 GB in x and y|2026-12-02,*part,Folder A") bad.Add("the day before: " + string.Join("|", old));
                }
                finally { Ledger.DirOverride = keep; gone(dir); }
                end(bad);
            });
        }
    }
}
