// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== Admin preset (for IT teams)
    // A plain text file, AdeeboMeter.policy, next to AdeeboMeter.exe or in %ProgramData%\AdeeboMeter\. It can only switch
    // things OFF or narrow them - never turn anything on or give AdeeboMeter more reach - so a file nobody vetted can't make the
    // app do more than it would by default. Read once at start; the Settings rows it locks say "Set by your IT team".
    //
    //   # AdeeboMeter.policy - one setting per line
    //   internet_check = off        the background ping to 1.1.1.1 / 8.8.8.8 (and its TCP fallback)
    //   online_lookups = off        everything that asks a server outside on its own: who-owns-the-network lookups (RIPEstat,
    //                               PeeringDB), weather, sports scores, market prices, the new-version check, the security
    //                               lists, the country lists, the outage map, bug reports and the phone link (19 Dec, H10-13)
    //   speed_test     = off        the speed test (all servers)
    //   traffic_lab    = off        Toolbox › Traffic Lab (building and sending test packets)
    //   live_capture   = off        Live capture and Find my match server (Wireshark's tshark)
    //   gamer_zone     = off        game pings in the background (the tab says it's off)
    //   phone_remote   = off        the phone link: pairing, remembered phones and their waiting room (online_lookups = off covers it too)
    //   history_days   = 3          keep at most this many days of history (1-180)
    //   mode           = simple     always Simple mode
    //
    // Both files are read and combined - the strictest wins - so an empty file next to the exe can't cancel IT's file in
    // %ProgramData%. The policy only changes what runs; the user's own saved settings are kept and come back if it goes.
    static class Policy
    {
        public static bool NoInternetCheck, NoOnline, NoSpeed, NoLab, NoCapture, NoGamer, NoPhone;
        public static bool NoRemote { get { return NoPhone || NoOnline; } }   /* review 1.1.6: the phone link reaches a server outside, so online_lookups = off ends it too */
        public static int MaxHistoryDays;   /* 0 = no limit */
        public static string Mode = "", File = "";
        public static bool Any { get { return File != ""; } }
        public const string Locked = "Set by your IT team (AdeeboMeter.policy).";

        public static void Load()
        {
            foreach (var dir in new[] { Program.Dir, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AdeeboMeter") })
            {
                try
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    string f = Path.Combine(dir, "AdeeboMeter.policy"); if (!System.IO.File.Exists(f)) continue;
                    // a big file (a long comment header) is read up to 2,000 lines - never ignored whole: IT would think things are off
                    // ... and at most the first 64 KB: a line count alone doesn't stop one 300 MB line filling memory
                    var info = new FileInfo(f); if (info.Length > 65536) Program.Log(   /* bug-hunt L-295: logged when it's really cut - past the 64 KB that's read */ "policy: " + f + " is " + info.Length + " bytes - reading its first 64 KB, up to 2,000 lines");
                    string head; using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var sr = new StreamReader(fs)) { var buf = new char[65536]; int n = sr.ReadBlock(buf, 0, buf.Length); head = new string(buf, 0, n); }
                    Parse(head.Split('\n').Take(2000).Select(l => l.TrimEnd('\r')).ToList()); File = File == "" ? f : File + "; " + f; Program.Log("policy: " + f);
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)) throw; Program.Log("policy: " + e.Message); }
            }
        }
        public static void Parse(IEnumerable<string> lines)
        {
            foreach (var raw in lines.Take(2000))
            {
                string line = raw; int hash = line.IndexOf('#'); if (hash >= 0) line = line.Substring(0, hash);
                int eq = line.IndexOf('='); if (eq <= 0) eq = line.IndexOf(':');   /* "key: off" too */
                if (eq <= 0) { if (line.Trim() != "") Program.Log("policy: ignored a line with no '=': " + line.Trim()); continue; }
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim().Trim('"', '\'').Trim().ToLowerInvariant();
                bool off = v == "off" || v == "no" || v == "n" || v == "false" || v == "0" || v == "disable" || v == "disabled";
                bool on = v == "on" || v == "yes" || v == "y" || v == "true" || v == "1" || v == "enable" || v == "enabled";
                if (k != "history_days" && k != "mode" && !off && !on) Program.Log("policy: \"" + k + " = " + v + "\" changes nothing - use off to switch it off");
                switch (k)
                {
                    case "internet_check": NoInternetCheck |= off; break;
                    case "online_lookups": NoOnline |= off; break;
                    case "speed_test": NoSpeed |= off; break;
                    case "traffic_lab": NoLab |= off; break;
                    case "live_capture": NoCapture |= off; break;
                    case "gamer_zone": NoGamer |= off; break;
                    case "phone_remote": NoPhone |= off; break;
                    case "history_days": int d; if (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out d) && d >= 1) { d = Math.Min(d, 180); MaxHistoryDays = MaxHistoryDays == 0 ? d : Math.Min(MaxHistoryDays, d); } else Program.Log("policy: history_days = " + v + " isn't a number of days (1-180) - ignored"); break;
                    case "mode": if (v == "simple") Mode = v; else Program.Log("policy: mode can only be simple"); break;   /* only ever narrows: "pro" isn't a policy */
                    default: Program.Log("policy: unknown setting \"" + k + "\" - ignored"); break;
                }
            }
        }
        // after the user's settings are read: the policy wins
        // The user's own values that the policy is covering, so saving settings writes theirs back, not the policy's.
        static readonly Dictionary<string, string> mine = new Dictionary<string, string>();
        public static void Apply()
        {
            lock (mine)
            {
                if (NoInternetCheck && Cfg.NetSec != 0) { mine["net"] = Cfg.NetSec.ToString(CultureInfo.InvariantCulture); Cfg.NetSec = 0; }
                if (MaxHistoryDays > 0 && Cfg.HistoryDays > MaxHistoryDays) { mine["histdays"] = Cfg.HistoryDays.ToString(CultureInfo.InvariantCulture); Cfg.HistoryDays = MaxHistoryDays; }
                if (Mode != "" && Cfg.Mode != Mode) { mine["mode"] = Cfg.Mode; Cfg.Mode = Mode; }
                if (NoGamer && Cfg.GameIds != "") { mine["gmon"] = Cfg.GameIds; Cfg.GameIds = ""; }
            }
        }
        // what to save for a key: the user's own value while the policy covers it
        public static string Keep(string key, string current)
        {
            lock (mine) { string v; return mine.TryGetValue(key, out v) ? v : current; }
        }
        public static void Reset() { NoInternetCheck = NoOnline = NoSpeed = NoLab = NoCapture = NoGamer = NoPhone = false; MaxHistoryDays = 0; Mode = ""; File = ""; lock (mine) mine.Clear(); }
    }
}
