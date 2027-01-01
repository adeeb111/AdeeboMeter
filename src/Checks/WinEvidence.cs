// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // Windows' own evidence, read locally without admin: address conflicts, the network profile and firewall, adapter
    // settings that cause drops, DHCP trouble, and why network sign-in (802.1X) failed.
    static class WinEvidence
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string First(string s) { s = (s ?? "").Replace("\r", ""); int n = s.IndexOf('\n'); return Draw.Trunc(n > 0 ? s.Substring(0, n) : s, 160); }

        public static List<string[]> All(Monitor m)
        {
            var rows = new List<string[]>(); string err;
            // address conflicts
            var conf = EvLog.Recent("System", "EventID=4199", 24 * 7, 5, out err);   /* T84-3: 5 read at most - "5 or more" is said */
            rows.Add(conf.Count > 0 ? R(2, "Address conflict", (conf.Capped ? "5 or more" : conf.Count.ToString(CultureInfo.InvariantCulture)) + " in the last 7 days, last " + conf[0].T.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture), "Another device used your IP address, so the connection drops for both. Usually one device has an address typed in by hand: set it back to automatic.", "w")
                                    : R(err == "" ? 0 : 3, "Address conflict", err == "" ? "none in the last 7 days" : err, "", err == "" ? "w" : "u"));
            // network profile + firewall
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList\Profiles"))
                {
                    var profs = new List<Tuple<string, int, DateTime>>();
                    if (k != null) foreach (var s in k.GetSubKeyNames()) using (var p = k.OpenSubKey(s))
                            {
                                if (p == null) continue; var b = p.GetValue("DateLastConnected") as byte[]; DateTime t = DateTime.MinValue;
                                if (b != null && b.Length >= 16) try { t = new DateTime(BitConverter.ToUInt16(b, 0), BitConverter.ToUInt16(b, 2), BitConverter.ToUInt16(b, 6), BitConverter.ToUInt16(b, 8), BitConverter.ToUInt16(b, 10), BitConverter.ToUInt16(b, 12)); } catch { }
                                profs.Add(Tuple.Create(Convert.ToString(p.GetValue("ProfileName", "?"), CultureInfo.InvariantCulture), Convert.ToInt32(p.GetValue("Category", 0), CultureInfo.InvariantCulture), t));
                            }
                    foreach (var p in profs.OrderByDescending(x => x.Item3).Take(3))
                        rows.Add(R(3, "Network \"" + Draw.Trunc(p.Item1, 30) + "\"", (p.Item2 == 1 ? "Private" : p.Item2 == 2 ? "Domain (company)" : "Public") + (p.Item3 > DateTime.MinValue ? " · last used " + p.Item3.ToString(AdeeboMeter.Draw.Loc("d MMM"), CultureInfo.CurrentCulture) : ""),
                            p.Item2 == 0 ? "Public hides your PC and blocks printers / shares on that network - right for cafés, wrong for home. Windows Settings › Network & internet › your network › Private." : "", "w"));
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; string cat = Picks.ConnectedCategory(); rows.Add(cat == "" ? R(3, "Network profile", "couldn't read: " + e.Message, "", "u") : R(3, "This network", cat == "Domain" ? "Domain (company)" : cat, cat == "Public" ? "Public hides your PC and blocks printers / shares on that network - right for cafés, wrong for home. Windows Settings › Network & internet › your network › Private." : "", "w")); }
            object mps = null; try { mps = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\MpsSvc", "Start", null); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            bool mpsOff = mps is int && (int)mps == 4;   /* 19 Dec (T153-1): the firewall service turned off - the per-network switches don't matter */
            if (mpsOff) { string o2 = Security.OtherFirewallOn(); rows.Add(R(string.IsNullOrEmpty(o2) ? (o2 == null ? 3 : 1) : 3, "Firewall", "the Windows Firewall service is turned off" + (string.IsNullOrEmpty(o2) ? "" : " · " + o2 + " is on instead"), string.IsNullOrEmpty(o2) ? "Unless another firewall is on, other devices on the network can reach this PC." : "", "w")); }
            string fwOther = null; bool fwAsked = false;   /* T141-1: an off profile with another firewall on isn't a problem */
            if (!mpsOff) foreach (var fp in new[] { new[] { "DomainProfile", "Company" }, new[] { "StandardProfile", "Private" }, new[] { "PublicProfile", "Public" } })
                try
                {
                    object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\WindowsFirewall\" + fp[0], "EnableFirewall", null) ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + fp[0], "EnableFirewall", null);
                    if (v != null) { bool on = Convert.ToInt32(v, CultureInfo.InvariantCulture) == 1; if (!on && !fwAsked) { fwAsked = true; fwOther = Security.OtherFirewallOn(); }
                        if (!on && !string.IsNullOrEmpty(fwOther)) { rows.Add(R(3, "Firewall (" + fp[1] + " networks)", "Windows Firewall off · " + fwOther + " is on instead", "Another firewall is in charge - fine if it's on.", "w")); continue; }
                        rows.Add(R(on ? 0 : fwAsked && fwOther == null ? 3 : 1, "Firewall (" + fp[1] + " networks)", on ? "on" : "OFF", on ? "" : "Windows Firewall is off for these networks - turn it back on unless IT manages another firewall.", "w")); }
                }
                catch (Exception e) { Program.Log("fw: " + e.Message); }
            // the active adapter: power saving, speed / duplex, driver age
            NetworkInterface nic; lock (m.L) nic = m.Primary;
            if (nic != null)
            {
                try
                {
                    using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}"))
                        if (cls != null) foreach (var s in cls.GetSubKeyNames()) using (var a = SafeOpen(cls, s))
                                {
                                    if (a == null || !string.Equals(Convert.ToString(a.GetValue("NetCfgInstanceId", ""), CultureInfo.InvariantCulture), nic.Id, StringComparison.OrdinalIgnoreCase)) continue;
                                    int pnp = Convert.ToInt32(a.GetValue("PnPCapabilities", 0), CultureInfo.InvariantCulture);
                                    bool saver = (pnp & 0x18) == 0;
                                    rows.Add(R(saver ? 3 : 0, "Adapter power saving", saver ? "Windows may switch the adapter off to save power - how Windows comes" : "off", saver ? "Only worth changing if the connection drops after the PC was idle. Device Manager > the adapter > Power Management > untick 'Allow the computer to turn off this device'." : "", "w"));
                                    string sd = Convert.ToString(a.GetValue("*SpeedDuplex", ""), CultureInfo.InvariantCulture);
                                    if (sd != "" && nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet) rows.Add(R(sd == "0" ? 0 : 1, "Speed and duplex", sd == "0" ? "automatic" : "fixed by hand (setting " + sd + ")", sd == "0" ? "" : "A fixed speed / duplex that doesn't match the switch causes errors and slow transfers. Usually it should be automatic.", "w"));
                                }
                }
                catch (Exception e) { Program.Log("adapter reg: " + e.Message); }
                rows.Add(R(3, "Link speed", nic.Speed > 0 ? (nic.Speed / 1e6).ToString("0", CultureInfo.CurrentCulture) + " Mb/s" + (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet && nic.Speed == 100000000 ? " - a gigabit port running at 100 often means a bad cable" : "") : "-", "", "w"));
                try { var d = DriverInfo.Of(nic.Id); if (d != null && d.Length > 1) rows.Add(R(3, "Adapter driver", string.Join(" · ", d.Where(x => !string.IsNullOrEmpty(x))), "", "w")); } catch (Exception e) { Program.Log("driver: " + e.Message); }
                // DHCP
                try
                {
                    foreach (var u in nic.GetIPProperties().UnicastAddresses.Where(x => x.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork))
                    {
                        string ip = u.Address.ToString();
                        if (ip.StartsWith("169.254.", StringComparison.Ordinal)) rows.Add(R(2, "Address", ip + " - made up by Windows", "The router didn't give this PC an address. Check the Wi-Fi password or the cable, then restart the router.", "w"));
                        else if (u.PrefixOrigin == PrefixOrigin.Dhcp && (u.DhcpLeaseLifetime >= uint.MaxValue - 1 || u.DhcpLeaseLifetime >= 0xFFFFFFFFL || u.DhcpLeaseLifetime > 365L * 86400 * 10)) rows.Add(R(0, "DHCP lease", ip + " · never runs out (an infinite lease)", "", "w"));   /* bug-hunt L-214: not "1193046 h left" */
                        else if (u.PrefixOrigin == PrefixOrigin.Dhcp) { var left = TimeSpan.FromSeconds(u.DhcpLeaseLifetime); bool leftKnown = false;
                            // 1.1.6 test: .NET's lifetime said 162 h while the DHCP tool said 47 h - the registry's end time is the real one
                            try { using (var lk = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + nic.Id)) { var v = lk == null ? null : lk.GetValue("LeaseTerminatesTime"); long t = 0; if (v != null && (v is int ? (t = (uint)(int)v) >= 0 : long.TryParse(v.ToString(), out t)) && t > 0 && t < 0xFFFFFFFFL) { var end = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime(); if (end > DateTime.Now) { left = end - DateTime.Now; leftKnown = true; } } } } catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } catch (System.IO.IOException) { } if (!leftKnown) rows.Add(R(3, "DHCP lease", ip + " · a " + (left.TotalHours >= 1 ? left.TotalHours.ToString("0", CultureInfo.CurrentCulture) + " h" : left.TotalMinutes.ToString("0", CultureInfo.CurrentCulture) + " min") + " lease - how much is left couldn't be read", "", "w"));   /* 19 Dec (T85-3): the lease's length isn't the time left */
                            else rows.Add(R(left.TotalSeconds * 8 < u.DhcpLeaseLifetime || u.DhcpLeaseLifetime <= 0 && left.TotalMinutes < 10 ? 1 : 0, "DHCP lease",   /* 1 Jan 2027: under an eighth of the lease left is past the time Windows renews it - a short guest lease isn't */ ip + " · " + (left.TotalHours >= 1 ? left.TotalHours.ToString("0", CultureInfo.CurrentCulture) + " h" : left.TotalMinutes.ToString("0", CultureInfo.CurrentCulture) + " min") + " left", "", "w")); }
                    }
                }
                catch (Exception e) { Program.Log("lease: " + e.Message); }
            }
            var dh = EvLog.Recent("Microsoft-Windows-Dhcp-Client/Admin", "Level=1 or Level=2 or Level=3", 24 * 7, 5, out err);   /* tool-run 22 Nov: "found a match in the cache" (information) was counted as trouble */
            if (dh.Count > 0) rows.Add(R(1, "DHCP trouble", (dh.Capped ? "5 or more" : dh.Count.ToString(CultureInfo.InvariantCulture)) + " events in 7 days - last: " + First(dh[0].Text), "", "w"));
            else if (err != "") rows.Add(R(3, "DHCP trouble", "the DHCP log couldn't be read", "", "u"));   /* T12-15: unreadable is said, not silence */
            return rows;
        }
        static RegistryKey SafeOpen(RegistryKey k, string s) { try { return k.OpenSubKey(s); } catch { return null; } }

        // ---------- why network sign-in (802.1X / Wi-Fi) failed - failure events only (12012 and 15505 are the successes;
        // Wired AutoConfig's 15502 is "the profile was applied", written at every ordinary connect)
        internal const string WiredFailed = "EventID=15514";
        public static List<string[]> Auth()
        {
            var rows = new List<string[]>(); string e1, e2;
            var wl = EvLog.Recent("Microsoft-Windows-WLAN-AutoConfig/Operational", "EventID=8002 or EventID=12013 or EventID=11006", 24 * 7, 50, out e1);
            var wd = EvLog.Recent("Microsoft-Windows-Wired-AutoConfig/Operational", WiredFailed, 24 * 7, 50, out e2);
            /* T96-7: how many there were, and from when - the list shows the newest ten */
            /* 19 Dec PC review: an 8002 is any failed Wi-Fi connect - a network out of range or a connect the user cancelled isn't a sign-in that failed */
            var wlF = wl.Where(x => !NotSignIn(x.Id, x.Text, EvLog.Field(x.Xml, "ReasonCode"))).ToList();
            var allF = wlF.Concat(wd).OrderByDescending(x => x.T).ToList();
            if (allF.Count > 0) rows.Add(R(2, "Failed sign-ins, 7 days", (wl.Capped || wd.Capped ? "at least " + allF.Count : allF.Count.ToString(CultureInfo.InvariantCulture)) + " (" + wlF.Count + " Wi-Fi, " + wd.Count + " wired) · first " + allF[allF.Count - 1].T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM HH:mm"), CultureInfo.CurrentCulture) + (allF.Count > 10 ? " · the newest 10 below" : ""), "", "w"));
            foreach (var e in allF.Take(10))
            {
                string reason = Reason(e.Text);
                rows.Add(R(2, e.T.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture), Draw.Trunc(reason != "" ? reason : First(e.Text), 140), Hint(e.Text), "w"));
            }
            var radio = wl.Where(x => x.Id == 8002 && !wlF.Contains(x) && !Away(x.Text, EvLog.Field(x.Xml, "ReasonCode"))).OrderByDescending(x => x.T).ToList();
            if (radio.Count > 0) rows.Add(R(radio.Count >= 3 ? 1 : 3, "Wi-Fi connects that failed, 7 days", radio.Count + " before any sign-in was tried · last " + radio[0].T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM HH:mm"), CultureInfo.CurrentCulture) + ": " + Draw.Trunc(Reason(radio[0].Text), 100), radio.Count >= 3 ? "The radio link didn't come up: a weak signal, or the Wi-Fi driver. Not a wrong password." : "", "w"));
            if (allF.Count == 0) rows.Add(R(e1 != "" && e2 != "" ? 3 : e1 != "" || e2 != "" ? 3 : 0, "Network sign-in",   /* 19 Dec (T12-15): half the evidence unread is not a green all-clear */ e1 != "" && e2 != "" ? e1 : "no failed sign-ins in the last 7 days (" + (e1 != "" ? "wired 802.1X - the Wi-Fi log couldn't be read" : e2 != "" ? "Wi-Fi - the wired 802.1X log couldn't be read" : "Wi-Fi or wired 802.1X") + ")", "", e1 != "" || e2 != "" ? "u" : "w"));
            return rows;
        }
        // the failed connects that aren't a sign-in and that weren't the network being away or the user stopping it: the driver, the radio
        internal static bool Away(string text, string code)
        {
            switch (code) { case "163842": case "163851": case "229396": case "229377": case "294929": case "163841": case "163844": case "163846": return true; }
            string r = Reason(text).ToLowerInvariant(); return r == "" || Regex.IsMatch(r, @"not available|not visible|out of range|not in range|no longer available|cancel|by the user|was disconnected by|no connectable");
        }
        // a Wi-Fi connect that failed for a reason that isn't the sign-in: the network out of range or gone, the user cancelled, the driver
        internal static bool NotSignIn(int id, string text) { return NotSignIn(id, text, ""); }
        // code: Windows' own number for the reason (wlanapi's WLAN_REASON_CODE), the same in every language - the text is in the
        // display language, so on a French PC a network out of range read as a failed sign-in
        internal static bool NotSignIn(int id, string text, string code)
        {
            if (id != 8002) return false;
            switch (code)
            {
                case "163842": case "163851": case "229396": return true;   /* not visible, not available, no access point in sight */
                case "229377": case "294929": return true;                  /* cancelled */
                /* 1 Jan 2027 (read from Windows' own WlanReasonCodeToString): security failed, timed out or didn't start */
                case "229380": case "229381": case "229382": case "229383": case "229385": return false;
                case "163853": case "163854": return false;                 /* the password may be wrong, or nobody typed what it asked for */
            }
            int n; if (int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out n)) { if ((n >> 16) == 4 || (n >> 16) == 5) return false; /* the key exchange and 802.1X */ if ((n >> 16) >= 1 && (n >> 16) <= 3) return true; /* settings, the radio, the driver */ }
            string r = Reason(text); r = (r != "" ? r : text ?? "").ToLowerInvariant();   /* the reason alone when it has one - the rest names the SSID and the security type */
            if (Regex.IsMatch(r, @"eap|802\.1x|authenticat|credential|certificate|password|key exchange|4-way|rejected|denied")) return false;   /* sign-in words win */
            return Regex.IsMatch(r, @"not available|not visible|out of range|not in range|no longer available|cancel|by the user|was disconnected by|driver|associat|radio|adapter|no connectable|internal failure");
        }
        static string Reason(string t)
        {
            var m = Regex.Match(t ?? "", @"(Failure Reason|Reason Code|Reason|Error)\s*:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[2].Value.Trim() : "";
        }
        internal static string Hint(string t)
        {
            t = EngPack.Why(t);
            if (t.Contains("certificate") && t.Contains("expired")) return "Your certificate (or the server's) has expired - IT needs to renew it.";
            if (t.Contains("certificate") || t.Contains("trust")) return "The PC doesn't trust the sign-in server's certificate, or has no valid certificate of its own - IT setting.";
            if (t.Contains("credential") || t.Contains("password") || t.Contains("logon")) return "Wrong or expired user name / password for the network.";
            if (t.Contains("timeout") || t.Contains("timed out") || t.Contains("no response")) return "The sign-in server (RADIUS) didn't answer - the network side, not your PC.";
            return "";
        }
    }
}
