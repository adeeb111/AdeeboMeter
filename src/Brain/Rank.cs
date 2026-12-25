// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 22 Dec (the outside truth test): the one order every answer uses. A dead line comes first; then what is wrong now and was measured, the
    // worst first; then what is always true of this PC - a fairly full drive, a slow part, an update waiting, last week's crash. Those are
    // worth knowing, and lead only when nothing is wrong now. "Is my PC healthy" asks about exactly them, so there the level alone decides.
    static class Rank
    {
        // checkups that ask about the PC's state, not about something being slow or broken now
        internal static bool AsksState(string family) { return family == "healthy" || family == "after-update"; }
        static readonly string[] Tools = { "drivers", "pcsecure", "winupdate", "startup", "crash", "bsod", "svcfail", "changed", "battery", "unwanted" };
        // rules that lead with history: true, and not what is wrong now
        internal static readonly string[] HistoryRules = { "bsod-seen", "update-failed", "healthy-security" };
        static readonly Regex Same = new Regex(@"^(Disk speed vs its ceiling|Memory channels|Memory size|Sudden power-offs|Last restart|Restart waiting|Uptime|Pending reboot|Cable link|Network link vs plan|Windows is on)", RegexOptions.CultureInvariant);
        static readonly Regex Room = new Regex(@"^(system drive|drive|Space on|Free space on|Disk) ?([A-Za-z]):?$", RegexOptions.CultureInvariant), Lead = new Regex(@"^\d+\. +(This PC: )?(\d+\. +)?", RegexOptions.CultureInvariant), GbFree = new Regex(@"([0-9]+(?:[.,][0-9]+)?) (GB|MB)", RegexOptions.CultureInvariant);

        internal static bool Weak(string name) { return Lead.Replace(name ?? "", "").StartsWith("Disk speed vs its ceiling", StringComparison.Ordinal); }
        internal static bool Standing(string srcId, string name, string val)
        {
            if (Array.IndexOf(Tools, srcId ?? "") >= 0) return true;
            string n = Lead.Replace(name ?? "", ""); if (Same.IsMatch(n)) return true;
            var r = Room.Match(n); if (!r.Success) return false;
            // the Windows drive with next to nothing left stops programs now; a share alone doesn't, and another drive only stops what's saved there
            return !SysDrive(r.Groups[2].Value) || !NoRoom(val);
        }
        static bool NoRoom(string val)
        {
            var m = GbFree.Match(val ?? ""); double gb; if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out gb)) return false;
            return m.Groups[2].Value == "MB" || gb < 5;
        }
        static bool SysDrive(string letter) { string s = System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\"; return s.Length > 0 && string.Equals(letter, s.Substring(0, 1), StringComparison.OrdinalIgnoreCase); }
        // 0 nothing; 1-2 standing; 3-4 now; 9 nothing online works
        internal static int Of(int lv, bool standing, bool state) { return lv != 1 && lv != 2 ? 0 : standing && !state ? lv : lv + 2; }
    }
}
