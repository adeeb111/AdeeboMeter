// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace AdeeboMeter
{
    // the outage log's Windows side: is this the window's thread, and did the person turn Wi-Fi off (Windows' own log)
    static partial class Outages
    {
        static bool OnWindow { get { return System.Windows.Forms.Application.MessageLoop; } }
        // Windows' own Wi-Fi log: "disconnected by the user" (WLAN-AutoConfig 8003) in the 4 minutes around an outage's start - read
        // where a normal account may; nothing when it may not. One small query per outage, remembered (the log doesn't change).
        static readonly Dictionary<string, DateTime> wlanSeen = new Dictionary<string, DateTime>(StringComparer.Ordinal);   /* when it was asked; DateTime.MaxValue = yes, for good */
        static bool UserTurnedWifiOff(DateTime from)
        {
            // hunt 19 H1-20: a "yes" is kept; a "no" is asked again after 5 minutes while the outage is less than a day old (the log
            // may not have been written yet, or a read failed)
            string key = Key(from); lock (wlanSeen) { DateTime at; if (wlanSeen.TryGetValue(key, out at) && (at == DateTime.MaxValue || (DateTime.UtcNow - at).TotalMinutes < 5 || (DateTime.Now - from).TotalHours > 24)) return at == DateTime.MaxValue; }
            bool hit = false; try { hit = WlanUserOff(from.AddSeconds(-180), from.AddSeconds(60)); } catch (TypeLoadException) { }   /* no Windows event log here (Mono) */
            lock (wlanSeen) { if (wlanSeen.Count > 500) wlanSeen.Clear(); wlanSeen[key] = hit ? DateTime.MaxValue : DateTime.UtcNow; }
            return hit;
        }
        static bool WlanUserOff(DateTime a, DateTime b)
        {
            try
            {
                string q = "*[System[(EventID=8003) and TimeCreated[@SystemTime>='" + a.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z", CultureInfo.InvariantCulture) + "' and @SystemTime<='" + b.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z", CultureInfo.InvariantCulture) + "']]]";
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("Microsoft-Windows-WLAN-AutoConfig/Operational", System.Diagnostics.Eventing.Reader.PathType.LogName, q)))
                    for (int n = 0; n < 10; n++)
                        using (var e = r.ReadEvent(TimeSpan.FromSeconds(10)))
                        {
                            if (e == null) break; string d = "";
                            try { d = e.FormatDescription() ?? ""; } catch (Exception fe) { if (fe is OutOfMemoryException) throw; }
                            if (ByUser(d) || ByUser(Reason(e))) return true;
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* no log, no right to read it, not Windows: nothing known */
            return false;
        }
        // the event's own "Reason" field (EventData), read by name - the description can be missing or in another layout
        static string Reason(System.Diagnostics.Eventing.Reader.EventRecord e)
        {
            try
            {
                var er = e as System.Diagnostics.Eventing.Reader.EventLogRecord; if (er == null) return "";
                var v = er.GetPropertyValues(new System.Diagnostics.Eventing.Reader.EventLogPropertySelector(new[] { "Event/EventData/Data[@Name='Reason']" }));
                return v != null && v.Count > 0 && v[0] != null ? Convert.ToString(v[0], CultureInfo.InvariantCulture) : "";
            }
            catch (Exception x) { if (x is OutOfMemoryException) throw; return ""; }
        }
        // "disconnected by the user" in Windows' own words: English, and the languages AdeeboMeter speaks (Windows writes the
        // reason in its display language). The reason code itself isn't documented for this, so the words are matched.
        static readonly string[] byUser = { "by the user", "par l'utilisateur", "par l\u2019utilisateur", "por el usuario", "vom benutzer", "dall'utente", "pelo usu\u00e1rio", "\u88ab\u7528\u6237", "\u7528\u6237\u65ad\u5f00", "\u4f7f\u7528\u8005\u4e2d\u65b7", "\u88ab\u4f7f\u7528\u8005", "\u09ac\u09cd\u09af\u09ac\u09b9\u09be\u09b0\u0995\u09be\u09b0\u09c0 \u09a6\u09cd\u09ac\u09be\u09b0\u09be", "\u0628\u0648\u0627\u0633\u0637\u0629 \u0627\u0644\u0645\u0633\u062a\u062e\u062f\u0645" };   /* review r2: the whole "by the user" phrase - the word "user" alone matched other reasons ("the user didn't respond") */
        internal static bool ByUser(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var w in byUser) if (text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
