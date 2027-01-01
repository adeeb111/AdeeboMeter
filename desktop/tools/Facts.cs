// AdeeboMeter's tools on Linux - what "the whole journey" (src/Checks/PacketWalk.cs) reads of this machine: the Wi-Fi it is on, who lent its address,
// its neighbours and its screen. Read from the kernel and from what the network's own service keeps; nothing is changed and nothing is scanned. What can't be read stays empty.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // what linux/Read/Wifi.cs asks the engine's own Sys for
    static class Sys
    {
        public static string Read(string f) { return Nix.Read(f); }
        public static long Num(string f) { long v; return long.TryParse(Nix.Read(f).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v) ? v : -1; }
    }
    static partial class Nix
    {
        // a program of the system's own, asked one thing: its answer, or "" when it isn't here, says no or takes too long
        internal static string Say(string program, params string[] a) { int code; return Say(out code, program, a); }
        internal static string Say(out int code, string program, params string[] a)
        {
            code = -1; var i = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true }; foreach (var x in a) i.ArgumentList.Add(x); i.Environment["LC_ALL"] = "C";
            try { using (var p = Process.Start(i)) { p.StandardInput.Close(); p.ErrorDataReceived += (o, e) => { }; p.BeginErrorReadLine(); var t = p.StandardOutput.ReadToEndAsync(); if (!p.WaitForExit(4000)) { try { p.Kill(); } catch (InvalidOperationException) { } return ""; } code = p.ExitCode; return t.Wait(1000) ? t.Result : ""; } }
            catch (System.ComponentModel.Win32Exception) { return ""; } catch (IOException) { return ""; }
        }

        // ---------- does the engine start with this machine? null = there is no systemd to ask
        public static bool? StartsItself() { int code; string s = Say(out code, "systemctl", "is-enabled", "adeebometer.service").Trim(); return Enabled(s, code); }
        internal static bool? Enabled(string s, int code) { return s.StartsWith("enabled", StringComparison.Ordinal) || s == "static" || s == "alias" || s == "indirect" ? true : s == "disabled" || s.StartsWith("masked", StringComparison.Ordinal) || s == "not-found" || s.StartsWith("linked", StringComparison.Ordinal) ? false : code < 0 || s == "" ? (bool?)null : false; }
        public static string NotEnabled { get { return StartsItself() == false ? "its service isn't switched on. Switch it on: sudo systemctl enable adeebometer" : ""; } }

        // ---------- the screen, as "1920 x 1080 at 60 Hz". Only X tells an ordinary program; under Wayland its answer is about a screen that isn't there
        public static string Screen() { return Environment.GetEnvironmentVariable("DISPLAY") is null or "" || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ? "" : Xrandr(Say("xrandr", "--current")); }
        internal static string Xrandr(string t)
        {
            string found = ""; bool first = false; foreach (var l in t.Split('\n')) { if (l.Length > 0 && l[0] != ' ') { first = l.Contains(" connected primary "); continue; } var m = Regex.Match(l, @"^\s+(\d+)x(\d+)i?\s.*?(\d+(?:\.\d+)?)\*"); if (!m.Success || found != "" && !first) continue; found = m.Groups[1].Value + " x " + m.Groups[2].Value + " at " + Math.Round(double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture) + " Hz"; if (first) break; } return found;
        }

        // ---------- who lent the address, and for how long. networkd and NetworkManager let everyone read it
        static readonly IFormatProvider Inv = CultureInfo.InvariantCulture;
        internal static bool Lent(string networkd, string manager, string ip, out string by, out long seconds)
        {
            by = ""; seconds = -1; Func<string, string, string> key = (t, k) => { foreach (var l in t.Split('\n')) { int i = l.IndexOf('='); if (i > 0 && l.Substring(0, i).Trim() == k) return l.Substring(i + 1).Trim(); } return ""; };
            if (key(networkd, "ADDRESS") == ip) { by = key(networkd, "SERVER_ADDRESS"); if (!long.TryParse(key(networkd, "LIFETIME"), NumberStyles.None, Inv, out seconds)) seconds = -1; }
            else { string m = Regex.Replace(manager, @"(?m)^DHCP4\.OPTION\[\d+\]:", ""); if (key(m, "ip_address") != ip) return false; by = key(m, "dhcp_server_identifier"); if (!long.TryParse(key(m, "dhcp_lease_time"), NumberStyles.None, Inv, out seconds)) seconds = -1; }
            IPAddress a; if (!IPAddress.TryParse(by, out a)) by = ""; if (seconds <= 0 || seconds >= 365L * 86400) seconds = -1; return true;
        }
        static bool Typed(string iface)   /* NetworkManager was told the address by hand */
        {
            string c = Say("nmcli", "-g", "GENERAL.CON-UUID", "device", "show", iface).Trim(); return Regex.IsMatch(c, "^[0-9a-f-]{36}$") && Say("nmcli", "-g", "ipv4.method", "connection", "show", "uuid", c).Trim() == "manual";
        }

        // ---------- the neighbours over IPv6: /proc has only the IPv4 ones
        internal static string Mac(string ipNeigh, string ip) { foreach (var l in ipNeigh.Split('\n')) { var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int i = Array.IndexOf(f, "lladdr"); if (f.Length > 0 && f[0] == ip && i > 0 && i + 1 < f.Length && f[i + 1].Length == 17) return f[i + 1].ToLowerInvariant(); } return ""; }

        // security in the words Windows uses for it, so that the steps read the same
        internal static string Sec(string s) { return s == "open" ? "Open" : s == "open, encrypted" ? "Enhanced Open" : s == "company sign-in" ? "WPA Enterprise" : s.StartsWith("WEP", StringComparison.Ordinal) ? "WEP" : s == "WPA, old" ? "WPA" : s; }
        internal static int Phy(int gen) { return gen == 7 ? 11 : gen == 6 ? 10 : gen == 5 ? 8 : gen == 4 ? 7 : 0; }

        public static void Facts(PacketWalk.Facts f, string iface, IPAddress target)
        {
            try
            {
                string dir = "/sys/class/net/" + iface; f.Wifi = Directory.Exists(dir + "/phy80211"); f.Mobile = Read(dir + "/uevent").Split('\n').Any(l => l.Trim() == "DEVTYPE=wwan"); bool six = f.Ip.Contains(':');
                if (f.Dns.Contains(',')) { f.Dns = f.Dns.Split(',')[0].Trim(); IPAddress d; if (IPAddress.TryParse(f.Dns, out d) && d.AddressFamily == AddressFamily.InterNetwork) { Routes.Best(Routes.Read(), d, out f.DnsWays); bool failed; var e = Arp.Table(out failed).FirstOrDefault(z => z.Ip == f.Dns); f.DnsMac = e == null ? "" : e.Mac; } }
                if (!six && f.Ip != "") { string by; long left; if (Lent(Read("/run/systemd/netif/leases/" + Index(iface).ToString(Inv)), Say("nmcli", "-t", "-f", "DHCP4", "device", "show", iface), f.Ip, out by, out left)) { if (by != "") f.Dhcp = by; f.Lease = left; } else f.ByHand = Typed(iface); }
                if (six || f.Dns.Contains(':')) { string n = Say("ip", "-6", "neigh", "show", "dev", iface); if (six) { f.GwMac = Mac(n, f.Gw.Split('%')[0]); if (target != null) f.DstMac = Mac(n, target.ToString()); } if (f.Dns.Contains(':')) f.DnsMac = Mac(n, f.Dns); }
                if (!f.Wifi) return; var w = Wifi.Look(iface); if (w == null) return; f.Ssid = w.Ssid; f.Bssid = w.Bssid; f.Signal = w.Pct; f.Rssi = w.Dbm; f.Mhz = w.Mhz; if (w.Width > 0) f.Width = w.Width; f.Phy = Phy(w.Gen); if (w.Mhz > 0) f.Channel = Wifi.Channel(w.Mhz).ToString(Inv);
                if (!double.IsNaN(w.Mbps)) f.Rate = (int)Math.Round(w.Mbps); if (!double.IsNaN(w.TxMbps)) f.TxKbps = (int)Math.Round(w.TxMbps * 1000); var mine = Wifi.Mine(iface); if (mine != null) f.Sec = Sec(mine.Lock);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("journey, this machine: " + e.Message); }
        }
    }
}
