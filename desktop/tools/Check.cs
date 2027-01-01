// AdeeboMeter's tools on Linux - "adeebometer-tools selftest": the parts that need no network. What Linux tells is given as text, as it really looks.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    static class Check
    {
        static int failed; static void T(string name, Func<string> f) { string bad; try { bad = f(); } catch (Exception e) { if (e is OutOfMemoryException) throw; bad = e.ToString(); } if (bad != "") failed++; Console.WriteLine((bad == "" ? "PASS " : "FAIL ") + name + (bad == "" ? "" : ": " + bad)); }
        static string Flat(DestResult r) { string err; return Json.Write(PacketTell.Json(r, "L2", out err)) + Json.Write(PacketTell.Json(r, "", out err)) + string.Join("\n", PacketTell.Lines(r, "L7", true, out err).Select(x => x.Key)); }
        public static int Run()
        {
            T("the journey, carried to the window and kept between two commands, is the same journey", () =>
            {
                var d = FullView.WalkSample(); d.Net.Ways.Add(new Routes.R { Dest = 0xC0000200, Mask = 0xFFFFFF00, Prefix = 24, Gateway = "10.0.0.1", Metric = 600 }); string was = Flat(d), text = Json.Write(Whole.Put(d)); var back = Whole.Take(Json.Parse(text) as Dictionary<string, object>); if (back == null) return "it can't be read back"; string now = Flat(back); if (now != was) { int i = 0; while (i < now.Length && i < was.Length && now[i] == was[i]) i++; return "other than before at: " + was.Substring(Math.Max(0, i - 60), Math.Min(140, was.Length - Math.Max(0, i - 60))); }
                if (text.Contains("secret")) return "a cookie is kept"; return PacketWalk.Of(back).Count < 20 ? "only " + PacketWalk.Of(back).Count + " steps" : "";
            });
            T("the journey never says Windows here, and every step stands", () =>
            {
                var d = FullView.WalkSample(); string err; var all = PacketTell.Steps(d); foreach (var which in new[] { "", "L1", "L2", "L3", "L4", "L6", "L7" }) { var j = Trek.Tell(d, which, out err); if (j == null) return which + ": " + err; if (Json.Write(j).Contains("Windows")) { string s = Json.Write(j); int i = s.IndexOf("Windows", StringComparison.Ordinal); return s.Substring(Math.Max(0, i - 60), 100); } }
                if (Trek.Lines(d, "all", false, out err).Count < all.Count) return "lines are missing"; if (Trek.Tell(d, "99", out err) != null || !err.StartsWith("No step \"99\": this journey has steps 1 to ", StringComparison.Ordinal)) return err; d.Certs = null; d.Lv[4] = 2; d.Val[4] = "the name doesn't match"; d.TlsProto = ""; return Json.Write(Trek.Tell(d, "L6", out err)).Contains("Windows") ? "a refused certificate says Windows" : "";
            });
            T("what an assistant may ask", () =>
            {
                string no; if (Trek.Answer("packet_journey", new Dictionary<string, object>(), out no) != null || !no.StartsWith("Not a destination AdeeboMeter can check: ", StringComparison.Ordinal)) return no; if (Trek.Answer("all_checks", new Dictionary<string, object> { { "action", "wipe" } }, out no) != null || no == "") return "any action is taken"; return Trek.Answer("other", new Dictionary<string, object>(), out no) != null ? "any tool is answered" : "";
            });
            T("the address's lease", () =>
            {
                string by; long s; const string nd = "# This is private data. Do not parse.\nADDRESS=192.0.2.50\nNETMASK=255.255.255.0\nROUTER=192.0.2.1\nSERVER_ADDRESS=192.0.2.1\nLIFETIME=86400\n", nm = "DHCP4.OPTION[1]:dhcp_lease_time = 7200\nDHCP4.OPTION[2]:dhcp_server_identifier = 192.0.2.2\nDHCP4.OPTION[3]:ip_address = 192.0.2.50\n";
                if (!Nix.Lent(nd, "", "192.0.2.50", out by, out s) || by != "192.0.2.1" || s != 86400) return "networkd: " + by + " " + s; if (!Nix.Lent("", nm, "192.0.2.50", out by, out s) || by != "192.0.2.2" || s != 7200) return "NetworkManager: " + by + " " + s; return Nix.Lent(nd, nm, "192.0.2.51", out by, out s) ? "another address's lease is taken" : "";
            });
            T("the screen, a neighbour, starting by itself", () =>
            {
                const string x = "Screen 0: minimum 320 x 200, current 4480 x 1440, maximum 16384 x 16384\nHDMI-1 connected 1920x1080+2560+0 (normal) 527mm x 296mm\n   1920x1080     60.00*+  50.00\n   1280x720      60.00\nDP-1 connected primary 2560x1440+0+0 (normal)\n   2560x1440     59.95 + 143.97*\nDP-2 disconnected (normal)\n"; if (Nix.Xrandr(x) != "2560 x 1440 at 144 Hz") return Nix.Xrandr(x); if (Nix.Xrandr(x.Replace("primary ", "")) != "1920 x 1080 at 60 Hz" || Nix.Xrandr("") != "") return "the first screen: " + Nix.Xrandr(x.Replace("primary ", ""));
                if (Nix.Mac("fe80::1 lladdr 02:00:00:00:00:0A router REACHABLE\nfe80::2 FAILED\n", "fe80::1") != "02:00:00:00:00:0a" || Nix.Mac("fe80::2 FAILED\n", "fe80::2") != "") return "the neighbour"; return Nix.Enabled("enabled", 0) != true || Nix.Enabled("disabled", 1) != false || Nix.Enabled("masked", 1) != false || Nix.Enabled("", -1) != null ? "starting" : "";
            });
            T("every check at once", () =>
            {
                var now = new DateTime(2027, 1, 1, 12, 0, 0); Func<double, string, string, object> k = (lv, says, at) => new Dictionary<string, object> { { "level", lv }, { "says", says }, { "at", at } }; var d = Checks.Tell(new Dictionary<string, object> { { "done", 2.0 }, { "of", 10.0 }, { "now", "clock" }, { "checks", new Dictionary<string, object> { { "clock", k(0, "right", "2027-01-01 11:00") }, { "disk", k(2, "full", "2027-01-01 11:00") }, { "log", k(1, "old", "2026-12-01 11:00") } } } }, now, true); var l = ((List<object>)d["checks"]).Cast<Dictionary<string, object>>().ToList();
                if ((string)l[0]["id"] != "disk" || (string)l[1]["id"] != "clock" || l.Count != Checks.All.Length) return "the order: " + l[0]["id"] + ", " + l[1]["id"]; if ((double)l.First(z => (string)z["id"] == "log")["level"] != 3) return "an answer a month old still counts"; if (!(bool)d["running"] || (double)d["done"] != 2 || (string)d["checking_now"] != "clock") return "the run"; if (d.Count != 6) return "other fields than on Windows";
                return Checks.Battery(new List<string[]> { new[] { "Health", "55% of what it held when new" } }).Item1 != 1 || Checks.Battery(new List<string[]>()).Item1 != 3 ? "the battery" : "";
            });
            T("Wi-Fi's words", () => Nix.Sec("open") != "Open" || Nix.Sec("company sign-in").IndexOf("Enterprise", StringComparison.Ordinal) < 0 || Nix.Sec("WPA3") != "WPA3" || Nix.Phy(6) != 10 || Nix.Phy(0) != 0 ? "other than the steps expect" : "");
            Console.WriteLine(failed == 0 ? "the tools: all fine" : "the tools: " + failed + " failed"); return failed == 0 ? 0 : 1;
        }
    }
}
