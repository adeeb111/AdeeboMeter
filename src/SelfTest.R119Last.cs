using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec: the last fixes before 1.1.9 - the top row at any width, what redact covers and leaves, replay in lines, two words for
    // "free", when the drives are checked.
    static partial class SelfTest
    {
        /* line | pieces that must be gone (split by |) | a piece that must stay */
        static readonly string[][] LastSecret =
        {
            new[] { "username admin privilege 15 secret 5 $1$mERr$hx5rVt7rPNoS4wqbXKX7m0", "hx5rVt7r|$1$", "username admin" },
            new[] { "username bob secret 9 $9$Zq1w2e3r4t$abcDEF", "Zq1w2e|abcDEF", "username bob" },
            new[] { "password $6$rounds$abcDEF012", "abcDEF012|$6$", "password" },
            new[] { "password: $ecret123", "ecret123", "password:" },
            new[] { "password (9x!kd", "9x!kd", "password" },
            new[] { "pass: correct horse battery staple", "correct|staple", "pass" },
            new[] { "aws_secret_access_key = wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "wJalrXUtnFEMI", "aws_secret_access_key" },
            new[] { "aws_access_key_id = AKIA" + "IOSFODNN7EXAMPLE", "AKIA" + "IOSFODNN7EXAMPLE", "aws_access_key_id" },
            new[] { "key=AKIA" + "IOSFODNN7EXAMPLE", "AKIA" + "IOSFODNN7EXAMPLE", "key=" },
            new[] { "sk-ant-" + "api03-0123456789abcdefghijABCDEFGHIJ0123456789", "0123456789abcdef", "" },
            new[] { "the key is sk-proj-" + "abcDEF0123456789abcDEF0123 for now", "abcDEF0123", "for now" },
            new[] { "export GH=ghp_" + "0123456789abcdefghijABCDEFGHIJ012345", "ghp_" + "0123", "export GH=" },
            new[] { "slack xoxb-" + "123456789012-abcdefGHIJKL", "abcdefGHIJKL", "slack" },
            new[] { "maps AIza" + "SyA0123456789abcdefghijklmnopqrstuv", "AIza" + "SyA0", "maps" },
            new[] { "pwd: hunter2", "hunter2", "pwd:" },
            new[] { "mot de passe: soleil123", "soleil123", "mot de passe:" },
            new[] { "Mot de passe : soleil bleu du matin", "soleil|bleu|matin", "Mot de passe" },
            new[] { "contrase\u00f1a: mariposa azul", "mariposa|azul", "contrase" },
            new[] { "\u0643\u0644\u0645\u0629 \u0627\u0644\u0645\u0631\u0648\u0631: qamar77", "qamar77", "" },
            new[] { "\u09aa\u09be\u09b8\u0993\u09df\u09be\u09b0\u09cd\u09a1: chand55", "chand55", "" },
            new[] { "\u6211\u7684\u5bc6\u7801\uff1ayueliang88", "yueliang88", "\u6211\u7684" },
            new[] { "Wi-Fi password: correct horse battery staple", "correct|horse|battery|staple", "Wi-Fi password:" },
            new[] { "passphrase correct horse battery staple", "correct|horse|battery|staple", "passphrase" },
            new[] { "passphrase = \"correct horse battery\"", "correct|horse|battery", "passphrase" },
            new[] { "password=correct horse battery host=db1", "correct|horse|battery", "host=db1" },
            new[] { "{\"user\":\"bob\",\"password\":\"s3cr3t\",\"port\":22}", "s3cr3t", "\"port\":22" },
            new[] { "DB_PASSWORD='let me in'", "let me|me in", "DB_PASSWORD=" },
            new[] { "clientSecret: Zx9~abc", "Zx9", "clientSecret" },
            new[] { "PSK \"MyHomeKey99\"", "MyHomeKey99", "PSK" },
            new[] { "passwd hunter2", "hunter2", "passwd" },
            new[] { "my password is Tr0ub4dor&3 and it works", "Tr0ub4dor", "and it works" },
            new[] { "snmp-server community s3cr3tcomm RO", "s3cr3tcomm", "RO" },
            new[] { "username admin password 7 0822455D0A16", "0822455D0A16", "username admin" },
            new[] { "username bob password cisco", "cisco", "username bob" },
            new[] { "enable secret 5 $1$mERr$hx5rVt7rPNoS4wqbXKX7m0", "hx5rVt7r", "enable secret" },
            new[] { "https://x.example/cb?token=abc123def&user=bob", "abc123def", "user=bob" },
            new[] { "mysql://root:hunter2@db.local/x", "hunter2", "db.local/x" },
            new[] { "Authorization: Bearer eyJ" + "hbGciOiJIUzI1NiJ9.eyJ" + "zdWIiOiIxIn0.abcDEFghiJKL", "eyJ", "Authorization" },
            new[] { "AccountKey=Zm9vYmFyYmF6cXV4;EndpointSuffix=core.windows.net", "Zm9vYmFy", "EndpointSuffix=core.windows.net" },
            new[] { "password: hunter2\nhostname r1", "hunter2", "hostname r1" },
            new[] { "tacacs-server key 7 060506324F41", "060506324F41", "tacacs-server" },
            new[] { "radius-server host 10.0.0.5 key cisco123", "cisco123", "10.0.0.5" },
            new[] { " ip ospf message-digest-key 1 md5 7 13061E010803", "13061E010803", "ospf" },
            new[] { "configure system security user admin password \"$2y$10$abcdefghijkl\" hash2", "abcdefghijkl", "user admin" },
            new[] { "authentication-key \"xyz\"", "xyz", "authentication-key" },
            new[] { "snmp community public", "public", "snmp" },
            new[] { "GITHUB_TOKEN=abc", "abc", "GITHUB_TOKEN=" },
            new[] { "MY_SECRET=zebra9", "zebra9", "MY_SECRET=" },
            new[] { "DB_PWD=zebra", "zebra", "DB_PWD=" },
            new[] { "api_key=zebra", "zebra", "api_key=" },
            new[] { "export NPM_AUTH_TOKEN=zebra99", "zebra99", "NPM_AUTH_TOKEN=" },
            new[] { "private_key=zebra99", "zebra99", "private_key=" },
            new[] { "credentials=zebra99", "zebra99", "credentials=" },
            new[] { "authorization=zebra99", "zebra99", "authorization=" },
            new[] { "APIKEY=zebra99", "zebra99", "APIKEY=" },
            new[] { "token='zeb ra'", "zeb |ra'", "token=" },
            new[] { "curl -u bob:zebra99 https://x.example", "zebra99", "https://x.example" }
        };
        static readonly string[] LastPlain =
        {
            "password: $DB_PASSWORD", "password=${SECRET}", "password $password", "password: <your password>", "token [hidden]",
            "Password:\nhostname r1",
            "password: required",
            "Password: not set",
            "password reset",
            "The password is required to sign in",
            "Change your password in Settings",
            "Your password expires in 12 days",
            "password manager installed: yes",
            "token expired",
            "the token expired yesterday at 10:42",
            "max_tokens=4096",
            "token_type: bearer",
            "community forum",
            "Community: ask the forum for help",
            "community 65000:100",
            "a secret santa for the team",
            "PWD=/home/bob",
            "pwd",
            "pass 12, fail 0",
            "Pass: 12",
            "key features of this router",
            "The key: press Enter to go on",
            "key=value",
            "hash algorithms compared",
            "cipher TLS_AES_256_GCM_SHA384",
            "encrypted communication on port 443",
            "ssh-key authentication is on",
            "API keys are kept encrypted",
            "password_policy: strict",
            "secrets: none",
            "password = getpass()",
            "password: ${DB_PASSWORD}",
            "Le mot de passe est requis",
            "mot de passe oubli\u00e9",
            "Wrong password for user bob",
            "interface GigabitEthernet0/1",
            "ping 1.1.1.1 time=12 ms",
            "task-anticipation is a word",
            "sha256: 9f86d081884c7d65",
            "\u5bc6\u7801\u9519\u8bef",
            "The passphrase must be long"
        };
        sealed class LastCut : Exception { }
        static string LastSet(string word) { return "autostart=1\r\ntheme=dark\r\npreset=balanced\r\ngw=2\r\nnet=15\r\nwifi=30\r\napps=5\r\nalerts=1\r\nquiet=1\r\nwatch=1\r\nfade=1\r\nfollow=" + word + "\r\nsetupuses=\r\n"; }
        static void LastUpd(Action<string> run)
        {
            string r = Path.Combine(Path.GetTempPath(), "am-upd-" + Guid.NewGuid().ToString("N").Substring(0, 8)), v8 = Path.Combine(r, "1.1.8");
            try
            {
                Directory.CreateDirectory(v8); File.WriteAllText(Path.Combine(v8, SetupFiles.Exe), "old program"); File.WriteAllText(Path.Combine(r, "download.bin"), "the new program"); File.WriteAllText(Path.Combine(v8, SetupFiles.Policy), "history_days = 30\r\n");
                File.WriteAllText(Path.Combine(v8, SetupFiles.Settings), LastSet("first")); File.SetLastWriteTimeUtc(Path.Combine(v8, SetupFiles.Settings), DateTime.UtcNow.AddDays(-1)); run(r);
            }
            finally { try { Directory.Delete(r, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static partial void R119LastTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("Top row: what doesn't fit goes into More, never off the edge", () =>
            {
                var sets = new[] { new[] { 70, 96, 84, 110, 72, 90, 88, 76, 64 }, new[] { 120, 170, 150, 190, 130, 160, 140, 150, 110 }, new[] { 60, 0, 80, 0, 90, 70, 66 } };
                foreach (var w in sets) for (int room = 1; room <= 1600; room += 13) for (int open = -1; open < w.Length; open++)
                {
                    if (open >= 0 && w[open] == 0) continue;
                    var on = NavStrip.Fit(w, 6, room, open); int last = w.Length - 1, sum = 0, n = 0;
                    for (int i = 0; i < w.Length; i++) if (on[i]) { sum += w[i]; n++; }
                    sum += 6 * Math.Max(0, n - 1); string at = "room " + room + ", open " + open;
                    if (!on[last]) throw new Exception("More is gone at " + at);
                    if (open >= 0 && !on[open]) throw new Exception("the open section is gone at " + at);
                    int must = w[last] + (open >= 0 && open != last ? 6 + w[open] : 0);
                    if (sum > Math.Max(room, must)) throw new Exception(sum + " px drawn at " + at);
                    int all = w.Where(z => z > 0).Sum() + 6 * (w.Count(z => z > 0) - 1); if (all <= room && n != w.Count(z => z > 0)) throw new Exception("a section folded with room left at " + at);
                }
            });
            T("Redact: secrets go, in every way they are written", () =>
            {
                var bad = new List<string>();
                foreach (var z in LastSecret) { int hits; string got = FullView.Redact(z[0], out hits); if (hits < 1 || z[1].Split('|').Any(p => got.IndexOf(p, StringComparison.Ordinal) >= 0)) bad.Add("still there: " + got); else if (z[2] != "" && got.IndexOf(z[2], StringComparison.Ordinal) < 0) bad.Add("took too much: " + got); }
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
            T("Redact: ordinary lines stay as they are", () =>
            {
                var bad = new List<string>(); foreach (var z in LastPlain) { int hits; string got = FullView.Redact(z, out hits); if (hits != 0 || got != z) bad.Add(z + " -> " + got); }
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
            T("Replay: lines for a person, no JSON", () =>
            {
                var i = new Dictionary<string, object> { { "id", 7.0 }, { "title", "Internet down" }, { "start", "2026-12-20 10:00:00" }, { "last_event", "2026-12-20 10:06:00" }, { "major", true }, { "open", false } };
                var l = FullView.ReplayList(new Dictionary<string, object> { { "incidents", new List<object> { i } } }); string s = string.Join("\n", l);
                if (s.IndexOf('{') >= 0 || s.IndexOf("Internet down", StringComparison.Ordinal) < 0 || s.IndexOf("6 min", StringComparison.Ordinal) < 0) throw new Exception(s);
                i["seconds_csv"] = "time,router_ms,internet_ms\n2026-12-20T10:00:00,2,20\n2026-12-20T10:00:01,3,400"; i["rows_total"] = 2.0; i["page"] = 0.0; i["pages"] = 1.0;
                foreach (bool page in new[] { false, true }) { s = string.Join("\n", FullView.ReplayOne(i, page)); if (s.IndexOf('{') >= 0 || s.IndexOf("400", StringComparison.Ordinal) < 0) throw new Exception(s); }
                /* 22 Dec: days whose list is missing are "not known", here too */ foreach (bool one in new[] { false, true }) { s = string.Join("\n", FullView.ReplayList(new Dictionary<string, object> { { "incidents", one ? new List<object> { i } : new List<object>() }, { "not_known", "what happened isn't known for 3 days" } })); if (s.IndexOf("isn't known for 3 days", StringComparison.Ordinal) < 0 || s.IndexOf("No problems", StringComparison.Ordinal) >= 0) throw new Exception(s); }
                if (FullView.ReplayList(null).Count != 1 || FullView.ReplayOne(null, false).Count != 1) throw new Exception("nothing recorded isn't said in one line");
            });
            T("The busiest program: judged over 10 seconds like the headline's number, new programs counted, no short burst wins", () =>
            {
                var bad = new List<string>(); Func<string, double, AppStat> a = (n, c) => new AppStat { Name = n, Cpu = c, Count = 1, Pid = 9 };
                Func<double, AppStat[], KeyValuePair<double, List<AppStat>>> rd = (s, l) => new KeyValuePair<double, List<AppStat>>(s, l.ToList());
                var burst = new List<KeyValuePair<double, List<AppStat>>> { rd(3, new[] { a("AdeeboMeter", 55), a("7z", 35) }), rd(4, new[] { a("AdeeboMeter", 4), a("7z", 90) }), rd(4, new[] { a("AdeeboMeter", 4), a("7z", 92) }), rd(4, new[] { a("AdeeboMeter", 99), a("7z", 0) }) };
                var p = Culprit.Of(Culprit.Over(burst, 10), 95); if (p.Name != "7z") bad.Add("a 3 s burst named " + p.Name);
                double c7 = Culprit.Over(burst, 10).First(x => x.Name == "7z").Cpu; if (Math.Abs(c7 - (35 * 3 + 90 * 4 + 92 * 4) / 11.0) > 0.01) bad.Add("7z over 10 s: " + c7);
                var own = new List<KeyValuePair<double, List<AppStat>>> { rd(4, new[] { a("AdeeboMeter", 60), a("7z", 5) }), rd(4, new[] { a("AdeeboMeter", 60), a("7z", 5) }), rd(4, new[] { a("AdeeboMeter", 60), a("7z", 5) }) };
                if (Culprit.Of(Culprit.Over(own, 10), 80).Name != "AdeeboMeter") bad.Add("AdeeboMeter is let off when it really is the busiest");
                var gone = new List<KeyValuePair<double, List<AppStat>>> { rd(4, new[] { a("cl", 30) }), rd(8, new[] { a("7z", 90), a("cl", 5) }) };
                if (Culprit.Over(gone, 10).Any(x => x.Name == "7z")) bad.Add("a program that ended is named");
                if (Culprit.Over(new List<KeyValuePair<double, List<AppStat>>>(), 10).Count != 0) bad.Add("no reading yet");
                var one = Culprit.Over(new List<KeyValuePair<double, List<AppStat>>> { rd(15, new[] { a("cl", 30) }) }, 10); if (one.Count != 1 || one[0].Cpu != 30) bad.Add("one long reading");
                if (Math.Abs(Culprit.Share(TimeSpan.FromSeconds(8), null, true, 4, 4) - 50) > 0.01) bad.Add("a program that just started counts as nothing");
                if (!double.IsNaN(Culprit.Share(TimeSpan.FromSeconds(800), null, false, 4, 4))) bad.Add("an old program's whole life counted as now");
                if (Math.Abs(Culprit.Share(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), false, 4, 4) - 50) > 0.01) bad.Add("the usual share");
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
            T("r119 last: a renumbered recording whose new name is taken reaches its incident, and one left halfway is put back", () => R119TimeIn(d =>
            {
                    string dir = Path.GetDirectoryName(Recorder.PathOf(1)); if (!dir.StartsWith(d, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("not the test's own folder: " + dir); Directory.CreateDirectory(dir);
                    var bad = new List<string>(); int n; var ci = System.Globalization.CultureInfo.InvariantCulture;
                    Action<string, DateTime, string> put = (f, t, tag) => { using (var s = File.Create(f)) using (var z = new System.IO.Compression.GZipStream(s, System.IO.Compression.CompressionMode.Compress)) using (var w = new StreamWriter(z)) { w.WriteLine("time,x"); for (int i = 0; i < 600; i += 60) w.WriteLine(t.AddSeconds(i).ToString("yyyy-MM-ddTHH:mm:ss", ci) + "," + tag); } };
                    Func<long, string> tagOf = id => { var l = Recorder.Read(id, 0, 50, out n); return l == null ? "nothing" : l[1].Split(',')[1]; };
                    var a = new DateTime(2026, 12, 21, 18, 32, 0); var b = a.AddMinutes(13); var c = a.AddMinutes(25);
                    put(Recorder.PathOf(220), a.AddMinutes(-3), "A"); put(Recorder.PathOf(222), b.AddMinutes(-3), "B"); put(Recorder.PathOf(224), c, "C");   /* 224 belongs to no incident */
                    Recorder.Renumber(new List<Tuple<long, long, DateTime>> { Tuple.Create(220L, 222L, a), Tuple.Create(222L, 224L, b) });
                    if (tagOf(222) != "A" || tagOf(224) != "B" || tagOf(220) != "nothing") bad.Add("after the move: 222 " + tagOf(222) + ", 224 " + tagOf(224) + ", 220 " + tagOf(220));
                    if (Directory.GetFiles(dir).Length != 3 || !File.Exists(Path.Combine(dir, "224-other.csv.gz"))) bad.Add("files: " + string.Join(" ", Directory.GetFiles(dir).Select(Path.GetFileName)));
                    // what the first 1.1.9 test build left: B under a half name, C in B's place
                    foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
                    put(Recorder.PathOf(222), a.AddMinutes(-3), "A"); put(Recorder.PathOf(222) + ".moving", b.AddMinutes(-3), "B"); put(Recorder.PathOf(224), c, "C"); put(Recorder.PathOf(9) + ".moving", a.AddDays(-9), "D");
                    var incs = new List<KeyValuePair<long, DateTime>> { new KeyValuePair<long, DateTime>(222, a), new KeyValuePair<long, DateTime>(224, b) };
                    if (Recorder.Mend(incs) != 2 || tagOf(222) != "A" || tagOf(224) != "B") bad.Add("put back: 222 " + tagOf(222) + ", 224 " + tagOf(224));
                    if (Directory.GetFiles(dir).Length != 4 || Directory.GetFiles(dir, "*.moving").Length != 0) bad.Add("left: " + string.Join(" ", Directory.GetFiles(dir).Select(Path.GetFileName)));
                    if (Recorder.Mend(incs) != 0) bad.Add("a second look moved something");
                    if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            }));
            T("One rule in every place: a full drive's name and number, and one dropout counted once", () =>
            {
                var bad = new List<string>(); var sit = new Situation.Result(); sit.Found.Add(new Situation.Finding { K = Situation.Kind.Space, P = Situation.Part.Pc, Lv = 2, Ms = 0.6 });
                var s = new Snap { Level = 2, Cpu = 30, Mem = 50, Disk = 5, DiskWin = 5, Sit = sit }; s.Path = new[] { 2, 0, 0, 0, 0 }; double v; string kind = FullView.ProblemKind(s, out v);
                if (kind != "pc.space") bad.Add("a full drive is hidden as " + kind);
                bool a, b, c; string now = FullView.PcReading(2, sit.Worst(Situation.Part.Pc), s, out a, out b, out c); if (now.IndexOf("GB", StringComparison.Ordinal) < 0) bad.Add("a full drive shows " + now);
                now = FullView.PcReading(0, null, s, out a, out b, out c); if (now.IndexOf("30", StringComparison.Ordinal) < 0) bad.Add("a calm PC shows " + now);
                var t = DateTime.Now.AddHours(-5); Func<double, string, Ledger.E> e = (m, k) => new Ledger.E { T = t.AddMinutes(m), Kind = k, Lv = 2 };
                int n = Away.Build(t, t.AddHours(4), new List<Mins.M1>(), new List<Ledger.E> { e(10, "wifi"), e(10.5, "gw"), e(11, "inet"), e(90, "inet") }).Drops; if (n != 2) bad.Add("two dropouts counted as " + n);
                if (Limits.Drive(80e9, 1000e9) != FullView.LowLevel(1000000000000, 80000000000)) bad.Add("My storage judges a drive its own way");
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
            T("Drives: the page says when they are checked, as it is set", () =>
            {
                string off = FullView.StorageWhen(false), week = FullView.StorageWhen(true);
                if (off == week || week.IndexOf("week", StringComparison.Ordinal) < 0) throw new Exception(off + " / " + week);
            });
            T("New words are in all five languages, and free space isn't free of charge", () =>
            {
                var bad = new List<string>();
                foreach (var code in new[] { "fr", "es", "ar", "bn", "zh" })
                {
                    var d = new Dictionary<string, string>(StringComparer.Ordinal); foreach (var ln in Knowledge.RawText("lang-" + code).Split('\n')) { int tab = ln.IndexOf('\t'); if (tab > 0) d[ln.Substring(0, tab)] = ln.Substring(tab + 1).TrimEnd('\r'); }
                    foreach (var key in new[] { "{0} free", "not in use", "Asking Windows about this PC", "{0} of {1} checks to fix", FullView.StorageWhen(false) }) if (!d.ContainsKey(key)) bad.Add(code + ": " + key);
                    if (d.ContainsKey("free")) bad.Add(code + ": the lone word \"free\" is back");
                }
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
            // ---------------------------------------------------------------- the update, on made-up folders: cut after every step, then again from the start
            T("Update: cut off after any step, then run again - newest settings, policy and a program are always there", () =>
            {
                foreach (string step in new[] { "", "folder", "part", "exe", "settings", "policy", "point" }) LastUpd(r =>
                {
                    string v8 = Path.Combine(r, "1.1.8"), v9 = Path.Combine(r, "1.1.9"), s8 = Path.Combine(v8, SetupFiles.Settings), s9 = Path.Combine(v9, SetupFiles.Settings); string points = Path.Combine(v8, SetupFiles.Exe);
                    Action<string> alive = z => { if (!File.Exists(points)) throw new Exception(step + ": nothing to start after " + z); if (File.ReadAllText(points) != (points.Contains("1.1.8") ? "old program" : "the new program")) throw new Exception(step + ": half a program after " + z); };
                    Action<string> run = cut => { try { SetupFiles.Update(r, "1.1.9", Path.Combine(r, "download.bin"), Path.GetDirectoryName(points), null, null, true, x => points = x, z => { alive(z); if (z == cut) throw new LastCut(); }); } catch (LastCut) { } alive("the cut"); };
                    if (step != "") { run(step); if (points.Contains("1.1.8")) { File.WriteAllText(s8, LastSet("newer")); File.SetLastWriteTimeUtc(s8, DateTime.UtcNow.AddMinutes(5)); } }   /* back in 1.1.8, a setting is changed */
                    bool changed = step != "" && step != "point"; run(null);
                    string got = File.ReadAllText(s9); if (!got.Contains("follow=" + (changed ? "newer" : "first")) || !got.StartsWith("autostart=1", StringComparison.Ordinal)) throw new Exception(step + ": stale settings");
                    if ((step == "settings" || step == "policy") && Directory.GetFiles(v9, SetupFiles.Settings + ".before-update*").Length != 1) throw new Exception(step + ": the replaced settings weren't kept");
                    if (!File.Exists(Path.Combine(v9, SetupFiles.Policy)) || !points.Contains("1.1.9") || !File.Exists(s8) || Directory.GetFiles(v9, "*.part").Length > 0) throw new Exception(step + ": policy, program or the old folder");
                });
            });
            T("Update: empty, cut-off and junk settings are never taken for settings", () => LastUpd(r =>
            {
                string v8 = Path.Combine(r, "1.1.8"), s8 = Path.Combine(v8, SetupFiles.Settings), s9 = Path.Combine(r, "1.1.9", SetupFiles.Settings); Directory.CreateDirectory(Path.GetDirectoryName(s9)); string whole = LastSet("first");
                foreach (var bad in new[] { "", "autostart=1\r\n", whole.Substring(0, whole.Length / 2 + 3).TrimEnd('\r', '\n'), "\0\0\0\0", "a=b\r\nc=d\r\n" })
                {
                    File.WriteAllText(s9, bad); File.SetLastWriteTimeUtc(s9, DateTime.UtcNow.AddHours(1));
                    SetupFiles.Update(r, "1.1.9", Path.Combine(r, "download.bin"), v8, null, null, false, x => { }, null);
                    string got = File.ReadAllText(s9); if (!got.Contains("follow=first") || !got.StartsWith("autostart=0", StringComparison.Ordinal)) throw new Exception("taken for settings: " + bad.Length + " characters");
                }
                File.WriteAllText(s8, ""); File.WriteAllText(s8 + ".bak", LastSet("backup")); File.Delete(s9);   /* the one in use is empty: its backup */
                SetupFiles.Update(r, "1.1.9", Path.Combine(r, "download.bin"), v8, null, null, true, x => { }, null); if (!File.ReadAllText(s9).Contains("follow=backup")) throw new Exception("the backup wasn't used");
            }));
            T("r119 last: one lucky page in an outage is no working internet", () =>
            {
                int n = 0; if (Investigate.WebHolds(() => { n++; return n == 1 ? "" : "no answer"; }, 1)) throw new Exception("one page counted as working"); if (n != 2) throw new Exception("asked " + n + " times");
                if (!Investigate.WebHolds(() => "", 1)) throw new Exception("a web that holds isn't believed");
            });
            T("Update: settings another program holds are said before anything is stopped, and no history goes by a default", () => LastUpd(r =>
            {
                string v8 = Path.Combine(r, "1.1.8"), s8 = Path.Combine(v8, SetupFiles.Settings); bool threw = false; File.WriteAllText(s8, LastSet("first"));
                using (new FileStream(s8, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    try { SetupFiles.Newest(r, null); } catch (IOException) { threw = true; }
                    if (!threw) throw new Exception("held settings read as none"); if (SetupFiles.Free(s8, 300)) throw new Exception("held settings are called free");
                }
                if (!SetupFiles.Free(s8, 300)) throw new Exception("free settings are called held");
                bool was = Cfg.Unread; var clock = ClockGuard.ForTest; try { ClockGuard.ForTest = true; Cfg.Unread = true; if (ClockGuard.MayDelete || ClockGuard.Cut(DateTime.Today) != DateTime.MinValue) throw new Exception("history goes by a default"); Cfg.Unread = false; if (!ClockGuard.MayDelete) throw new Exception("nothing goes any more"); } finally { Cfg.Unread = was; ClockGuard.ForTest = clock; }
            }));
            T("Update: a program file that vanishes is never pointed at, and the reason is said", () => LastUpd(r =>
            {
                bool pointed = false; Exception got = null;
                try { SetupFiles.Update(r, "1.1.9", Path.Combine(r, "download.bin"), Path.Combine(r, "1.1.8"), null, null, true, x => pointed = true, z => { if (z == "settings") File.Delete(Path.Combine(r, "1.1.9", SetupFiles.Exe)); }); } catch (IOException e) { got = e; }
                if (pointed || got == null || SetupFiles.Why(got) == got.Message || SetupFiles.Why(new IOException("x", unchecked((int)0x80070070))) == "x" || !File.Exists(Path.Combine(r, "1.1.8", SetupFiles.Exe))) throw new Exception("pointed " + pointed);
            }));
            T("Older versions: cut off after any step, then again - settings and recordings kept, an assistant's path goes on", () =>
            {
                foreach (bool door in new[] { false, true }) foreach (string step in new[] { "", "recordings", "backup", "mark", "link", "emptied", "gone" }) LastUpd(r =>
                {
                    string v8 = Path.Combine(r, "1.1.8"), v9 = Path.Combine(r, "1.1.9"), at = (door ? "door " : "") + step; Directory.CreateDirectory(Path.Combine(v8, "mtr")); File.WriteAllText(Path.Combine(v8, "mtr", "a.csv"), "1"); Directory.CreateDirectory(Path.Combine(r, "agent")); Directory.CreateDirectory(Path.Combine(r, "my notes"));
                    SetupFiles.Update(r, "1.1.9", Path.Combine(r, "download.bin"), v8, null, null, true, x => { }, null);
                    if (SetupFiles.Tidy(r, "1.1.9", d => true, door, null) != 1 || !File.Exists(Path.Combine(v8, SetupFiles.Settings))) throw new Exception("removed while Windows still starts it");
                    try { SetupFiles.Tidy(r, "1.1.9", d => false, door, z => { if (z == step) throw new LastCut(); }); } catch (LastCut) { }
                    if (SetupFiles.Tidy(r, "1.1.9", d => false, door, null) != 0) throw new Exception(at + ": left over");
                    string old = Path.Combine(v8, SetupFiles.Exe); if (door ? !File.Exists(old) || File.ReadAllText(old) != "the new program" || !File.Exists(Path.Combine(v8, SetupFiles.Door)) || File.Exists(Path.Combine(v8, SetupFiles.Settings)) : Directory.Exists(v8)) throw new Exception(at + ": the old folder");
                    if (!File.Exists(Path.Combine(v9, "mtr", "a.csv")) || !File.ReadAllText(Path.Combine(v9, SetupFiles.Settings + ".from-1.1.8")).Contains("follow=first") || !Directory.Exists(Path.Combine(r, "my notes")) || File.ReadAllText(Path.Combine(v9, SetupFiles.Exe)) != "the new program") throw new Exception(at + ": something was lost");
                });
            });
        }
    }
}
