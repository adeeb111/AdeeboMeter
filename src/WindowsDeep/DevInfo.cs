// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace AdeeboMeter
{
    // ================================================================== devices as Windows' Plug and Play keeps them
    // Read-only, no admin: the Configuration Manager (cfgmgr32) lists every device Windows knows - plugged in now or seen
    // before - with its problem code, driver version and date, and when it last arrived and was last removed.
    // Nothing is changed: no driver is installed, rolled back or disabled here.
    static class DevInfo
    {
        [StructLayout(LayoutKind.Sequential)] struct Key { public Guid F; public int Pid; public Key(string g, int p) { F = new Guid(g); Pid = p; } }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int len, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, int len, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out int inst, string id, int flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out int status, out int problem, int inst, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(int inst, ref Key key, out int type, [Out] byte[] buf, ref int size, int flags);

        static readonly Key Name = new Key("b725f130-47ef-101a-a5f1-02608c9ebac0", 10), Desc = new Key("a45c254e-df1c-4efd-8020-67d146a850e0", 2), Class = new Key("a45c254e-df1c-4efd-8020-67d146a850e0", 9),
            Arrived = new Key("83da6326-97a6-4088-9453-a1923f573b29", 102), Removed = new Key("83da6326-97a6-4088-9453-a1923f573b29", 103),
            DrvDate = new Key("a8b865dd-2e3d-4094-ad97-e593a70c75d6", 2), DrvVer = new Key("a8b865dd-2e3d-4094-ad97-e593a70c75d6", 3), DrvProv = new Key("a8b865dd-2e3d-4094-ad97-e593a70c75d6", 9);

        static readonly char[] Nul = { '\0' };
        public sealed class Dev
        {
            public string Id = "", Name = "", Class = "", DriverVer = "", Provider = ""; public bool Present, StateUnknown; public int Problem;   /* StateUnknown: Windows didn't say whether it's plugged in (19 Dec, T17-5) */ public DateTime DriverDate = DateTime.MinValue, Arrived = DateTime.MinValue, Removed = DateTime.MinValue;
            public string Enumerator { get { int i = Id.IndexOf('\\'); return i > 0 ? Id.Substring(0, i) : Id; } }
        }

        // enumerator "" = every device; "USB", "USBSTOR", "BTHENUM", "PCI" ... = those only. err says why the list is empty.
        public static List<Dev> List(string enumerator, bool presentOnly, out string err) { return List(enumerator, presentOnly, out err, Want.All, null); }
        // what to read for each device: every property read is two calls into Plug and Play, and a PC that has seen many USB
        // devices lists thousands - read only what the caller shows (2 Dec: PC Care's drivers check took over 90 s under load)
        [Flags] public enum Want { Driver = 1, Times = 2, All = 3 }
        // stop: asked between devices - a check that ran out of time ends here instead of reading on in the background
        public static List<Dev> List(string enumerator, bool presentOnly, out string err, Want want, Func<bool> stop)
        {
            var res = new List<Dev>(); err = "";
            try
            {
                int flags = (enumerator != "" ? 0x1 : 0) | (presentOnly ? 0x100 : 0), len; string filter = enumerator != "" ? enumerator : null;
                // PC-050: a device plugged in between "how big?" and "give me the list" makes the list too small (CR_BUFFER_SMALL) - ask again
                char[] buf = null; int rc = 0;
                for (int tries = 0; tries < 4; tries++)
                {
                    rc = CM_Get_Device_ID_List_SizeW(out len, filter, flags); if (rc != 0 || len <= 0) { err = rc == 0 ? "" : "Windows wouldn't list the devices (" + rc + ")."; return res; }
                    buf = new char[len + 1024]; rc = CM_Get_Device_ID_ListW(filter, buf, buf.Length, flags); if (rc != 0x1A) break;
                }
                if (rc != 0) { err = "Windows wouldn't list the devices (" + rc + ")."; return res; }
                var ids = new string(buf).Split(Nul, StringSplitOptions.RemoveEmptyEntries);
                if (ids.Length > 3000) err = "cut";   /* 19 Dec (T17-5): callers say only part of the list was read - never "no problem" about devices past the cut */
                foreach (var id in ids.Take(3000))
                {
                    if (stop != null && stop()) { err = "stopped"; break; }
                    int inst; if (CM_Locate_DevNodeW(out inst, id, 1 /*phantom: devices not plugged in too*/) != 0) continue;
                    var d = new Dev { Id = id };
                    int st, pr; int s2 = CM_Get_DevNode_Status(out st, out pr, inst, 0);
                    if (s2 == 0 && (st & 0x400) != 0) d.Problem = pr;   /* DN_HAS_PROBLEM */
                    d.Present = s2 == 0 && d.Problem != 45; d.StateUnknown = s2 != 0 && s2 != 0x0D;   /* 0x0D CR_NO_SUCH_DEVNODE: really not here; any other failure is "don't know" */   /* bug-hunt M-19: code 45 = remembered but not plugged in right now */
                    d.Name = Str(inst, Name); if (d.Name == "") d.Name = Str(inst, Desc);
                    if ((want & Want.Driver) != 0) { d.Class = Str(inst, Class); d.DriverVer = Str(inst, DrvVer); d.Provider = Str(inst, DrvProv); d.DriverDate = Time(inst, DrvDate, true); }
                    if ((want & Want.Times) != 0) { d.Arrived = Time(inst, Arrived); d.Removed = Time(inst, Removed); }
                    res.Add(d);
                }
            }
            catch (Exception e) { if (!(e is DllNotFoundException || e is EntryPointNotFoundException)) throw; err = "Device details aren't available on this version of Windows."; }
            return res;
        }
        // is a paired Bluetooth device connected right now (Windows' own answer); null: Windows doesn't say
        internal static bool? Connected(string id)
        {
            try { int inst, t; if (CM_Locate_DevNodeW(out inst, id, 1) != 0) return null; var b = Raw(inst, new Key("83DA6326-97A6-4088-9453-A1923F573B29", 15), out t); return b == null || t != 0x11 || b.Length < 1 ? (bool?)null : b[0] != 0; }
            catch (Exception e) { if (!(e is DllNotFoundException || e is EntryPointNotFoundException)) throw; return null; }
        }
        static byte[] Raw(int inst, Key k, out int type)
        {
            var key = k; int size = 0; type = 0;
            int rc = CM_Get_DevNode_PropertyW(inst, ref key, out type, null, ref size, 0);
            if (size <= 0 || size > 65536) return null;
            var b = new byte[size]; key = k;
            return CM_Get_DevNode_PropertyW(inst, ref key, out type, b, ref size, 0) == 0 ? b : null;
        }
        static string Str(int inst, Key k) { int t; var b = Raw(inst, k, out t); if (b == null || t != 0x12) return ""; return Program.Plain(System.Text.Encoding.Unicode.GetString(b).TrimEnd('\0')); }
        static DateTime Time(int inst, Key k) { return Time(inst, k, false); }
        // dateOnly: a driver's date is a calendar date written as midnight UTC - kept in UTC, so it never shows a day early west of Greenwich
        static DateTime Time(int inst, Key k, bool dateOnly)
        {
            int t; var b = Raw(inst, k, out t); if (b == null || t != 0x10 || b.Length < 8) return DateTime.MinValue;
            long ft = BitConverter.ToInt64(b, 0); if (ft <= 0) return DateTime.MinValue;
            try { var u = DateTime.FromFileTimeUtc(ft); return dateOnly ? DateTime.SpecifyKind(u.Date, DateTimeKind.Unspecified) : u.ToLocalTime(); } catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
        }

        // the Windows problem code in plain words: what it means, and the one thing to try
        public static string[] Problem(int code)
        {
            switch (code)
            {
                case 0: return new[] { "working", "" };
                case 1: return new[] { "not set up properly", "Unplug it, wait 10 seconds, plug it into another port." };
                case 3: return new[] { "the driver may be damaged, or Windows is short of memory", "Restart the PC; if it stays, update or reinstall the driver in Device Manager." };
                case 10: return new[] { "can't start", "Unplug and replug it; if it stays, update the driver (or roll it back if this started after an update)." };
                case 12: return new[] { "not enough free resources for it", "Unplug other devices on the same hub or port and try again." };
                case 14: return new[] { "needs a restart to work", "Restart the PC." };
                case 18: return new[] { "its driver needs reinstalling", "Device Manager › the device › Uninstall, then unplug and replug it." };
                case 19: return new[] { "its settings in Windows are damaged", "Uninstall it in Device Manager, then unplug and replug it." };
                case 21: return new[] { "Windows is removing it", "Wait a moment, or restart the PC." };
                case 22: return new[] { "switched off in Device Manager", "Device Manager › the device › Enable device." };
                case 24: return new[] { "not there, not working, or missing drivers", "Check the cable and port; then update the driver." };
                case 28: return new[] { "has no driver", "Windows Update › Optional updates often has it; otherwise the maker's website." };
                case 29: return new[] { "switched off in the PC's firmware (BIOS / UEFI)", "Turn it on in the BIOS / UEFI settings." };
                case 31: return new[] { "not working - Windows couldn't load its driver", "Update or reinstall the driver." };
                case 32: return new[] { "its driver is switched off", "Reinstall the driver." };
                case 37: return new[] { "its driver failed to start", "Update the driver, or roll it back if this started after an update." };
                case 39: return new[] { "its driver is missing or damaged", "Reinstall the driver." };
                case 41: return new[] { "the driver loaded but can't find the hardware", "Unplug and replug it; try another port or cable." };
                case 43: return new[] { "Windows stopped it because it reported problems", "The classic USB failure: try another port and cable (a hub without power often causes it); then update the driver." };
                case 45: return new[] { "not plugged in right now", "Plug it in - Windows remembers it from before." };
                case 47: return new[] { "safely removed - waiting to be unplugged", "Unplug it and plug it back in." };
                case 48: return new[] { "its driver is blocked as incompatible", "Get a newer driver from the maker." };
                case 52: return new[] { "its driver isn't signed, so Windows won't load it", "Get a signed driver from the maker." };
                default: return new[] { "Windows reports problem code " + code.ToString(CultureInfo.InvariantCulture), "Look it up in Device Manager › the device › Properties." };
            }
        }
        public static string When(DateTime t) { if (t == DateTime.MinValue) return "-"; var c = CultureInfo.CurrentCulture; return t.Date == DateTime.Today ? "today " + t.ToString(AdeeboMeter.Draw.Loc("HH:mm"), c) : t.Date == DateTime.Today.AddDays(-1) ? "yesterday " + t.ToString(AdeeboMeter.Draw.Loc("HH:mm"), c) : t.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy HH:mm"), c); }
        // Windows' own in-box drivers all carry the same made-up date (21 June 2006) - it says nothing about age
        public static bool Inbox(DateTime t) { return t.Year == 2006 && t.Month == 6 && (t.Day == 20 || t.Day == 21); }
        public static string Age(DateTime t) { if (t == DateTime.MinValue) return ""; if (t > DateTime.Now) return "dated in the future"; double y = (DateTime.Now - t).TotalDays / 365.25; string ys = y.ToString("0.#", CultureInfo.CurrentCulture); int d = (int)(DateTime.Now - t).TotalDays; return y >= 1 ? ys + (ys == "1" ? " year old" : " years old") : d + (d == 1 ? " day old" : " days old"); }
    }
}
