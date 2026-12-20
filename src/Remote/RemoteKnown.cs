// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AdeeboMeter
{
    // Remembered phones: "Remember this PC" on the phone, Yes on the PC. Each phone gets its own 32-byte key P, kept here
    // protected by Windows for this user (DPAPI) and on the phone behind Face ID / fingerprint. With it, the phone can
    // reconnect without a new code: the PC waits in a room only P can name (a new one every 25 minutes), and the
    // handshake is the usual one keyed by P instead of the QR secret - fresh one-time keys each session.
    // Forget on either side ends it. Forgotten on the PC: P is deleted here and the PC never waits in its rooms again, so the
    // phone (which still has its copy of P) finds no PC and its tries go nowhere until it's forgotten there too (bug-hunt
    // L-257 - the phone's copy can't be revoked from here; it just has nothing left to open). Forgotten on the phone: no P,
    // so it can't even name the room.
    static class RemotePhones
    {
        public sealed class P { public string Id = "", Name = ""; public byte[] Key; public DateTime Added, Last; }
        public const int Max = 3, SlotSeconds = 1500;
        // 13 Dec (Adeeb: "yes expire"): a phone that hasn't connected for 30 days is forgotten - its key is deleted here
        public const int ExpireDays = 30;
        internal static bool Expired(P p, DateTime now) { return (now - (p.Last > p.Added ? p.Last : p.Added)).TotalDays > ExpireDays; }
        static readonly byte[] Entropy = Encoding.ASCII.GetBytes("adeebometer remembered phone v1");
        static readonly object k = new object();

        public static volatile int Unreadable;
        // 20 Dec: read, migrated and expired in one hold of the lock - a phone used between the read and the expiry save lost its date
        public static List<P> All() { lock (k) return AllLocked(); }
        static List<P> AllLocked()
        {
            var l = new List<P>(); int bad = 0; var raw = new List<string[]>(); bool migrated = false;
            lock (k)
            {
                foreach (var r in Store.Read("phones.txt"))
                {
                    if (r.Length < 4) { bad++; raw.Add(r); continue; }
                    try
                    {
                        var key = ProtectedData.Unprotect(Convert.FromBase64String(r[2]), Entropy, DataProtectionScope.CurrentUser);
                        DateTime a, last = DateTime.MinValue; DateTime.TryParse(r[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out a);
                        if (r.Length > 4) DateTime.TryParse(r[4], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out last);
                        // 19 Dec PC review: 1.1.8 never wrote Last, so a phone paired 30+ days before the upgrade would be forgotten on
                        // the first read though it was used yesterday. A row without the field gets Last = now and is saved once below -
                        // the next read has the field, so the 30 days start from the upgrade, once.
                        if (key.Length == 32 && NeedsLast(r)) { if (migrateAt == DateTime.MinValue) migrateAt = DateTime.UtcNow; last = migrateAt; migrated = true; }   /* one date for the run: a save that failed doesn't restart the clock on every read */
                        if (key.Length == 32) l.Add(new P { Id = r[0], Name = r[1], Key = key, Added = a, Last = last });
                        else { bad++; raw.Add(r); Program.Log("phones: a key of the wrong length"); }   /* 19 Dec (T50-2): counted, never dropped silently */
                    }
                    catch (Exception e) { if (!(e is CryptographicException || e is FormatException)) throw; Program.Log("phones: a key couldn't be opened"); bad++; raw.Add(r); }
                }
                unreadRows = raw;   /* T50-2: kept as they are and written back on every save - a profile hiccup today can still open them tomorrow */
                if (migrated) { Save(l); Program.Log("phones: remembered phones from before 1.1.9 given a last-used date"); }   /* 19 Dec PC review: once - the saved rows now carry Last */
            }
            Unreadable = bad;   /* bug-hunt L-239: the phone page says so - a phone isn't forgotten without a word */
            var old = l.Where(p => Expired(p, DateTime.UtcNow)).ToList();
            if (old.Count > 0)
            {
                lock (k) { l.RemoveAll(p => old.Contains(p)); Save(l); }
                foreach (var p in old) { Program.Log("phones: " + p.Name + " forgotten - not connected for " + ExpireDays + " days"); Notes.Log("phone", 1, "A remembered phone was forgotten", p.Name + ": not linked for " + ExpireDays + " days. Make a new code to link it again.", "phone"); }
            }
            return l;
        }
        static List<string[]> unreadRows = new List<string[]>();
        static DateTime migrateAt = DateTime.MinValue;
        internal static bool NeedsLast(string[] r) { return r != null && r.Length == 4; }   /* 19 Dec PC review: a 1.1.8 row (id, name, key, added) */
        static void Save(List<P> l)
        {
            countC = -1;
            Store.Write("phones.txt", unreadRows.Concat(l.Select(p => new[] { p.Id, p.Name, Convert.ToBase64String(ProtectedData.Protect(p.Key, Entropy, DataProtectionScope.CurrentUser)), p.Added.ToString("o", CultureInfo.InvariantCulture), p.Last.ToString("o", CultureInfo.InvariantCulture) })).ToList());
        }
        public static void Rename(string id, string name)
        {
            lock (k) { var l = All(); var p = l.FirstOrDefault(z => z.Id == id); if (p == null || string.IsNullOrEmpty(name) || p.Name == name) return; p.Name = name; Save(l); }
        }
        public static P Add(string name)
        {
            lock (k)
            {
                var l = All(); if (l.Count >= Max) l.RemoveAt(0);   /* the oldest goes when a fourth is added */
                var p = new P { Id = RemoteCrypto.B64u(RemoteCrypto.Random(9)), Name = string.IsNullOrEmpty(name) ? "Phone" : name, Key = RemoteCrypto.Random(32), Added = DateTime.UtcNow };
                l.Add(p); Save(l); return p;
            }
        }
        // AM-CG-375: when a fourth is asked for, the question says which one it replaces
        public static string Replacing()
        {
            var l = All(); if (l.Count < Max) return "";
            var o = l[0]; return "\n\n" + L.T("This PC already remembers") + " " + Max.ToString(CultureInfo.InvariantCulture) + " " + L.T("phones. Saying yes forgets the oldest:") + " " + o.Name + " (" + o.Added.ToLocalTime().ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + ").";
        }
        // a remembered phone connected: its 30 days start again
        public static void Used(string id) { lock (k) { var l = All(); var p = l.FirstOrDefault(z => z.Id == id); if (p == null) return; p.Last = DateTime.UtcNow; Save(l); } }
        public static bool Remove(string id) { lock (k) { var l = All(); int n = l.RemoveAll(p => p.Id == id); if (n > 0) Save(l); return n > 0; } }
        public static void Clear() { lock (k) { unreadRows = new List<string[]>(); Store.Write("phones.txt", Enumerable.Empty<string[]>()); } }   /* forget all: the unreadable ones too */
        public static int Count { get { return All().Count; } }
        /* review 1.1.6 U3 #9: for paint - read (and DPAPI-opened) at most once a minute, and again after a change */
        static int countC = -1; static DateTime countAt;
        public static int CountCached { get { if (countC < 0 || (DateTime.UtcNow - countAt).TotalSeconds > 60) { countC = All().Count; countAt = DateTime.UtcNow; } return countC; } }

        // the room for this phone, this 25-minute slot, attempt k (a used or timed-out room can't be reused)
        // bug-hunt ML-14: the phone corrects its clock against the internet's before picking a room, so the PC does too -
        // a PC clock minutes off would otherwise wait in a room the phone never looks in. Checked once an hour, off the UI thread.
        public static long Slot { get { CheckClock(); return (long)Math.Floor(((DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds + clockOff) / SlotSeconds); } }
        static double clockOff; static DateTime clockAt = DateTime.MinValue; static volatile bool clockBusy;
        static void CheckClock()
        {
            if (clockBusy || Policy.NoRemote || (DateTime.UtcNow - clockAt).TotalMinutes < 60) return;
            clockBusy = true; clockAt = DateTime.UtcNow;
            new System.Threading.Thread(() =>
            {
                try
                {
                    double t0 = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                    string j = HttpSmall.Get("https://adeebometer-live.orkoadeeb.workers.dev/ping?pc" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture), 4) ?? "";
                    double t1 = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                    var m = System.Text.RegularExpressions.Regex.Match(j, @"""now""\s*:\s*(\d{12,14})");
                    if (m.Success && t1 - t0 < 5000) { double off = (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - (t0 + t1) / 2) / 1000; clockOff = Math.Abs(off) > 20 && Math.Abs(off) <= 900 ? off : 0; }   /* hunters17: the relay's time isn't signed, so it may move this PC's slot by 15 min at most - enough for a clock that drifted, too little to steer the rooms */
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; clockAt = DateTime.UtcNow.AddMinutes(-50); }   /* offline: try again in 10 minutes */
                finally { clockBusy = false; }
            }) { IsBackground = true, Name = "phone-clock" }.Start();
        }
        public static string Room(byte[] key, long slot, int attempt)
        {
            return RemoteCrypto.B64u(RemoteCrypto.Hmac(key, Encoding.ASCII.GetBytes("room|" + slot.ToString(CultureInfo.InvariantCulture) + "|" + attempt.ToString(CultureInfo.InvariantCulture)))).Substring(0, 22);
        }
    }
}
