// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== Health check (runs once when asked)
    static class HealthCheck
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        internal static int Beside(int mine, IEnumerable<int> channels) { return channels.Count(c => c != mine && c > 0 && c <= 14 && Math.Abs(c - mine) < 5); }
        static double UptimeDays() { try { return GetTickCount64() / 86400000.0; } catch (EntryPointNotFoundException) { return (uint)Environment.TickCount / 86400000.0; } }
        public static List<string[]> Run(Monitor m)
        {
            var rows = new List<string[]>(); /* level, name, value, advice */
            Action<int, string, string, string> add = delegate(int l, string n, string v, string a) { rows.Add(new[] { l.ToString(CultureInfo.CurrentCulture), n, v, a }); };
            try
            {
                double days = Native.GetTickCount64() / 86400000.0;
                add(days > 7 ? 1 : 0, "Uptime", days < 1 ? (days * 24).ToString("0", CultureInfo.CurrentCulture) + " hours" : days.ToString("0", CultureInfo.CurrentCulture) + " days",
                    days > 7 ? Voice.P(days.ToString("0", CultureInfo.CurrentCulture) + " days without a nap. A restart clears leaked memory and finishes pending updates.", "Consider a restart: it clears leaked memory and finishes updates.") : days < 1 ? Voice.P("Fresh enough.", "Recently restarted.") : "No restart needed yet.");
            }
            catch { }
            // hunt 19 T3-3: a key Windows wouldn't let it read is "couldn't read", not "no"
            int k1 = KeyState(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"), k2 = KeyState(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            bool pending = k1 == 1 || k2 == 1;
            if (!pending && (k1 < 0 || k2 < 0)) add(3, "Pending reboot", "couldn't read", "Windows didn't let AdeeboMeter read it.");
            else
            add(pending ? 1 : 0, "Pending reboot", pending ? "yes" : "no", pending ? Voice.P("Windows is waiting for a restart. Some network fixes only land after it.", "A restart is pending; some fixes apply only after it.") : "Nothing waiting.");
            DriveInfo[] drives = null; try { drives = DriveInfo.GetDrives(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (drives == null) add(3, "Disks", "Windows didn't list the drives", "");
            else foreach (var d in drives)   /* 17 Dec (T3-3): one unreadable drive used to end the loop - and hide every drive after it */
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady || Storage.CloudDrive(d)) continue;   /* 22 Dec: Google Drive's G: shows this disk's space again, not a disk */
                {
                    double free = d.AvailableFreeSpace * 100.0 / Math.Max(1, d.TotalSize);
                    bool sysDrive = string.Equals(d.Name.TrimEnd('\\'), (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);   /* review r2: only the Windows drive is judged (as the Disk tool does) - a full data or backup drive is information */
                    int slv = Limits.Drive(d.AvailableFreeSpace, d.TotalSize), room = slv; bool gone = PcHealth.OtherFull(d); if (!sysDrive && slv > 0) slv = gone ? 1 : 3;
                    add(slv, "Disk " + d.Name.TrimEnd('\\'), (d.AvailableFreeSpace / 1073741824.0).ToString(d.AvailableFreeSpace < 1L << 30 ? "0.00" : d.AvailableFreeSpace < 10L << 30 ? "0.0" : "0", CultureInfo.CurrentCulture) + " GB free of " + (d.TotalSize / 1073741824.0).ToString("0", CultureInfo.CurrentCulture) + " GB",
                        room == 2 ? Voice.Red("Nearly full - Windows gets grumpy below 10%. Empty Downloads or old captures.", "Nearly full; free some space.")
                        : room == 1 ? Voice.P("Getting tight (" + free.ToString("0", CultureInfo.CurrentCulture) + "% free). Worth a clean-up before it bites.", "Below 10% free; plan a clean-up.") : "Plenty of room.");
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; string dn = "?"; try { dn = d.Name.TrimEnd('\\'); } catch (Exception) { } add(3, "Disk " + dn, "couldn't be read (" + Draw.Trunc(e.Message, 60) + ")", ""); }
            NetworkInterface ni; string kind, ch, dns, vpnName; bool vpn; int sig, vmtu, pmtu;
            lock (m.L) { ni = m.Primary; kind = m.AdapterKind; ch = m.WifiChannel; sig = m.WifiSignal; vpn = m.VpnUp; vmtu = m.VpnMtu; pmtu = m.PrimaryMtu; dns = m.DnsServer; vpnName = m.VpnName; }
            if (ni != null)
            {
                try
                {
                    var st = ni.GetIPStatistics();
                    long errs = st.IncomingPacketsWithErrors + st.OutgoingPacketsWithErrors, disc = st.IncomingPacketsDiscarded + st.OutgoingPacketsDiscarded;
                    // bug-hunt L-283: the counts run since Windows started - judged per day of uptime (over 100 a day), not as a total
                    double days = Math.Max(1.0 / 24, UptimeDays()); bool many = errs / days > 100, storm = disc / days > 10000;   /* 17 Dec (T3-3): a discard storm isn't "clean" */
                    /* 19 Dec (T86-3): errors starting today drown in a month of clean uptime - the change since the last check counts too */
                    string nicId = ni.Id; DateTime nowU = DateTime.UtcNow; long recent = -1; double recentH = 0;
                    lock (errSnapK) { if (errSnapNic == nicId && errSnapAt != DateTime.MinValue && errs >= errSnapN) { recentH = (nowU - errSnapAt).TotalHours; if (recentH >= 0.05 && recentH <= 24) recent = errs - errSnapN; } if (errSnapNic != nicId || recentH > 1 || errSnapAt == DateTime.MinValue) { errSnapNic = nicId; errSnapN = errs; errSnapAt = nowU; } }
                    bool fresh = recent >= 0 && recent / Math.Max(0.05, recentH) > 100;
                    many = many || storm || fresh;
                    add(many ? 1 : 0, "Adapter errors", Draw.Trunc(ni.Name, 16) + ": " + errs + " errors · " + disc + " discards since Windows started (" + (days < 1 ? Math.Round(days * 24) + " h" : Math.Round(days, 1) + " days") + ")" + (fresh ? " · " + recent + " new in the last " + (recentH < 1 ? Math.Round(recentH * 60) + " min" : Math.Round(recentH, 1) + " h") : ""),
                        many ? Voice.P("The adapter itself is coughing. Try another cable or port, or update the driver.", "Adapter errors: try another cable or port, or update the driver.") : "The adapter is clean.");
                }
                catch { }
            }
            if (kind == "Wi-Fi")
            {
                string outp = ""; try { outp = Job.Run(Job.Netsh, "wlan show networks mode=bssid", 5000); } catch { }
                if (outp.IndexOf("BSSID", StringComparison.OrdinalIgnoreCase) < 0)
                    add(3, "Wi-Fi neighbourhood", "not available", "Windows only shares the Wi-Fi scan with apps that have location permission. Skipped.");
                else
                {
                    // channels from Windows' own Wi-Fi API (any language); the English netsh labels only as a fallback
                    string werr; var bss = WlanApi.List(false, out werr); int chN; int.TryParse(ch, NumberStyles.Integer, CultureInfo.InvariantCulture, out chN);
                    var chans = bss.Count > 0 ? bss.Select(b => b.Channel).ToList() : Regex.Matches(outp, @"^\s*Channel\s*:\s*(\d+)", RegexOptions.Multiline).Cast<Match>().Select(x => int.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
                    if (chans.Count == 0 || chN <= 0) { add(3, "Wi-Fi", "signal " + (sig >= 0 ? sig + "%" : "?") + " · channel neighbours couldn't be read", ""); goto doneWifi; }
                    int same = Math.Max(0, chans.Count(x => x == chN) - 1);
                    int beside = bss.Count > 0 && chN <= 14 && bss.Any(b => b.Channel == chN && b.FreqMHz < 2500) ? Beside(chN, bss.Where(b => b.FreqMHz < 2500).Select(b => b.Channel)) : 0;   /* 2.4 GHz: channels closer than 5 apart share the air */
                    int lv = (sig >= 0 && sig < 40) || same >= 5 ? 1 : sig < 0 ? 3 : 0;   /* hunt 19 T3-3: a signal Windows hides isn't calm */
                    add(lv, "Wi-Fi", "signal " + (sig >= 0 ? sig + "%" : "?") + " · ch " + ch + " · " + same + " other AP" + (same == 1 ? "" : "s") + " on it" + (beside > 0 ? ", " + beside + " more overlap it" : ""),
                        lv == 1 ? Voice.P("Crowded or weak. Move closer, or switch band (5 GHz near the router, 2.4 GHz far away).", "Crowded or weak channel; move closer or change band.") : lv == 3 ? "Windows doesn't share the signal strength, so it can't be judged." : beside >= 3 ? "Few share your exact channel, but " + beside + " on the channels beside it use the same air. 5 GHz is usually calmer." : Voice.P("Your channel is calm.", "Channel is clear."));
                    doneWifi:;
                }
            }
            string proxy = DestCheck.ProxyInfo();
            add(proxy.StartsWith("none", StringComparison.Ordinal) ? 0 : 3, "Proxy", proxy, proxy.StartsWith("none", StringComparison.Ordinal) ? "Browsers go direct." : "Browsers go through this. If a site passes AdeeboMeter's check but fails in the browser, the proxy is the suspect.");
            add(0, "VPN", vpn ? Draw.Trunc(vpnName, 30) + (vmtu > 0 ? " · MTU " + vmtu : "") : "not connected", vpn ? "Traffic can go through the VPN (MTU " + (vmtu > 0 ? vmtu.ToString(CultureInfo.CurrentCulture) : "?") + " vs " + pmtu + " on the adapter)." : "Direct to the internet.");
            add(dns == "" ? 2 : 0, "DNS server", dns == "" ? "none" : dns,   /* hunt 19 T3-3: no DNS server means no names at all */ "The server your PC asks for names" + (vpn ? " (via VPN)." : "."));
            var top = m.TopApps(false, 2, true);
            double com = m.Commit.Avg(5);
            add(double.IsNaN(com) ? 3 : com > 90 ? 2 : com > 80 ? 1 : 0, "Memory",   /* hunt 19 T3-3: not measured yet is not "room to spare" */ Draw.Fmt(com, "0", "% committed") + (top.Count > 0 ? " · " + top[0].Name + " " + Draw.MemStr(top[0].Mem) : ""),
                double.IsNaN(com) ? "Not measured yet." : com > 80 ? Voice.ByLevel(com > 90 ? 2 : 1, (top.Count > 0 ? top[0].Name : "Something") + " is hoarding memory. Close what you forgot about.", "Memory is high; close unused apps.") : "Room to spare.");
            Native.SYSTEM_POWER_STATUS ps;
            if (Native.GetSystemPowerStatus(out ps))
            {
                bool batt = ps.ACLineStatus == 0, saver = ps.SystemStatusFlag == 1, unk = ps.ACLineStatus != 0 && ps.ACLineStatus != 1;   /* 19 Dec (T47-5): 255 = Windows doesn't know - never "plugged in" */
                add(saver ? 1 : unk ? 3 : 0, "Power", (batt ? "on battery" + (ps.BatteryLifePercent <= 100 ? " " + ps.BatteryLifePercent + "%" : "") : unk ? "power source not reported" : "plugged in")   /* 255 = Windows doesn't know */ + (saver ? " · battery saver ON" : ""),
                    saver ? Voice.P("Battery saver is slowing things down on purpose. Plug in if it feels sluggish.", "Battery saver is on and throttles performance.") : "Not throttled.");
            }
            return rows;
        }
        static readonly object errSnapK = new object(); static string errSnapNic = ""; static long errSnapN; static DateTime errSnapAt = DateTime.MinValue;
        static bool KeyExists(string path) { return KeyState(path) == 1; }
        static int KeyState(string path) { try { using (var k = Registry.LocalMachine.OpenSubKey(path)) return k != null ? 1 : 0; } catch (Exception e) { if (e is OutOfMemoryException) throw; return -1; } }   /* 1 there, 0 not there, -1 couldn't read */
    }
}
