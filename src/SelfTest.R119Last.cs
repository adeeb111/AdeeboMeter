using System;
using System.Collections.Generic;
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
            T("Drives: the page says when they are checked, as it is set", () =>
            {
                string off = FullView.StorageWhen(false, -1), week = FullView.StorageWhen(true, -2), day = FullView.StorageWhen(true, -1);
                if (off == week || week == day || off == day || week.IndexOf("week", StringComparison.Ordinal) < 0 || day.IndexOf("day", StringComparison.Ordinal) < 0) throw new Exception(off + " / " + week + " / " + day);
            });
            T("New words are in all five languages, and free space isn't free of charge", () =>
            {
                var bad = new List<string>();
                foreach (var code in new[] { "fr", "es", "ar", "bn", "zh" })
                {
                    var d = new Dictionary<string, string>(StringComparer.Ordinal); foreach (var ln in Knowledge.RawText("lang-" + code).Split('\n')) { int tab = ln.IndexOf('\t'); if (tab > 0) d[ln.Substring(0, tab)] = ln.Substring(tab + 1).TrimEnd('\r'); }
                    foreach (var key in new[] { "{0} free", "not in use", "Asking Windows about this PC", "{0} of {1} checks to fix", FullView.StorageWhen(false, -1) }) if (!d.ContainsKey(key)) bad.Add(code + ": " + key);
                    if (d.ContainsKey("free")) bad.Add(code + ": the lone word \"free\" is back");
                }
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });
        }
    }
}
