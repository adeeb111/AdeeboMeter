using System.Collections.Generic;

namespace AdeeboMeter
{
    // 16 Dec (Adeeb checked it himself: a proxy gave a sure green with DNS down, a silent destination gave "no real loss",
    // a layer that couldn't be checked counted as fine): the one rule every verdict and summary uses. A level is
    // 0 fine, 1 to look at, 2 a problem, 3 unknown (not measured, skipped, couldn't tell). Only 0 is fine: unknown is
    // never counted, shown or summed up as fine.
    static class Levels
    {
        public const int Fine = 0, Look = 1, Bad = 2, Unknown = 3;
        public static bool IsFine(int lv) { return lv == Fine; }
        // the worst of several: a problem, then something to look at, then unknown; fine only when every one is fine.
        // Nothing at all is unknown. Below 0 (waiting) counts as unknown.
        public static int Combine(IEnumerable<int> lvs)
        {
            bool any = false, look = false, unk = false;
            foreach (int v in lvs)
            {
                any = true;
                if (v == Bad) return Bad;
                if (v == Look) look = true; else if (v != Fine) unk = true;
            }
            return !any ? Unknown : look ? Look : unk ? Unknown : Fine;
        }
    }
}
