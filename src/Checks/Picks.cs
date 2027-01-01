// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // 1.1.5 picks: what changed when it broke · is this hotel / cafe Wi-Fi OK · DNS race · devices on this network ·
    // drivers and USB history · the internet weather sentence. Each runs only when asked; the inventory is kept from
    // the ARP table AdeeboMeter already reads every ten minutes.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1861", Justification = "result rows and small lists, built once per run")]
    static class Picks
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string Hm(DateTime t) { return t.ToString(t.Date == DateTime.Today ? "HH:mm" : "ddd d MMM HH:mm", CultureInfo.CurrentCulture); }

        // ================================================================== what changed when it broke
        // Everything AdeeboMeter and Windows wrote down around the moment: network events, sleep and wake, updates,
        // drivers and installs. The closest change before the break is the first suspect.
        public sealed class Change { public DateTime T; public int Lv; public string What = "", Kind = ""; public bool DayOnly; /* only the day is known, T is its midnight */ }
        public static List<string[]> Timeline(Monitor m, string when)
        {
            var rows = new List<string[]>(); DateTime at; string w = (when ?? "").Trim();
            var outs = Outages.Last(m, 7);
            if (w == "" || w.Equals("last outage", StringComparison.OrdinalIgnoreCase))
            {
                var o = outs.FirstOrDefault(); if (o == null) { rows.Add(R(3, "When", "no outage in the last 7 days - type when it broke, e.g. 18:40 or yesterday 18:40", "", "u")); return rows; }
                at = o.From; rows.Add(R(3, "The break", "the last outage: " + Outages.Text(o), "", "i"));
            }
            else if (!ParseWhen(w, out at)) { rows.Add(R(2, "When", "type a time like 18:40, yesterday 18:40 or 2026-11-10 09:15", "", "u")); return rows; }
            else rows.Add(R(3, "The break", Hm(at), "", "i"));
            var ch = Gather(m, at.AddHours(-48), at.AddHours(2));
            var before = ch.Where(c => c.T <= at.AddMinutes(1)).OrderByDescending(c => c.T).ToList();
            var suspect = Suspect(before, at); var sameDay = ch.Where(c => c.DayOnly && c.T.Date == at.Date).ToList();
            if (suspect != null) rows.Insert(1, R(1, "First suspect", suspect.What + " - " + (suspect.DayOnly ? (at.Date - suspect.T.Date).TotalDays < 1.5 ? "the day before it broke" : (int)(at.Date - suspect.T.Date).TotalDays + " days before it broke" : Ago(at - suspect.T) + " before it broke"), suspect.Kind == "update" || suspect.Kind == "driver" ? "If it broke right after this, undo it: Settings › Windows Update › Update history (uninstall), or Device Manager › driver › Roll back." : suspect.Kind == "wake" ? "Right after waking, Wi-Fi and VPNs reconnect - a break then is usually the reconnect, not a fault." : "", "i"));
            else if (GatherGaps != null && GatherGaps.Count > 0) rows.Insert(1, R(3, "First suspect", "nothing found in what could be read - not read: " + string.Join(", ", GatherGaps), "", "u"));
            else if (sameDay.Count > 0) rows.Insert(1, R(3, "First suspect", "nothing with a known time - but " + string.Join(", ", sameDay.Take(3).Select(c => c.What.Replace("Installed or updated (that day): ", ""))) + (sameDay.Count > 3 ? " and " + (sameDay.Count - 3) + " more" : "") + " installed or updated that day", "Windows keeps only the day, so this may have been before or after it broke.", "i"));
            else rows.Insert(1, R(0, "First suspect", "nothing changed on this PC in the 48 hours before - the cause is probably outside it (the router or the provider)", "", "i"));
            int n = 0;
            foreach (var c in ch.OrderBy(c => c.T))
            {
                if (++n > 80) { rows.Add(R(3, "...", "and " + (ch.Count - 80) + " more changes", "", "i")); break; }
                bool after = c.T > at.AddMinutes(1);
                rows.Add(R(c.Lv, (c.DayOnly ? c.T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture) : Hm(c.T)) + (after ? "  (after)" : ""), c.What, "", c.Kind == "update" || c.Kind == "driver" || c.Kind == "install" ? "w" : "i"));
            }
            if (ch.Count == 0) rows.Add(R(3, "Nothing recorded", "no events around that time" + (Cfg.History ? "" : " - turn on History in Settings so AdeeboMeter keeps its events past two hours"), "", "i"));
            return rows;
        }
        // the newest change before the break that can cause one. An install from the break's own day isn't one: its hour isn't kept
        internal static Change Suspect(IEnumerable<Change> before, DateTime at)
        {
            return before.Where(c => !(c.DayOnly && c.T.Date == at.Date)).OrderByDescending(c => c.T).FirstOrDefault(c => c.Kind == "update" || c.Kind == "driver" || c.Kind == "install" || c.Kind == "wake" || c.Kind == "net" || c.Kind == "wifi" || c.Kind == "vpn");
        }
        static string Ago(TimeSpan d) { return d.TotalMinutes < 90 ? Math.Max(0, (int)d.TotalMinutes) + " min" : d.TotalHours < 48 ? ((int)d.TotalHours) + " h" : ((int)d.TotalDays) + " days"; }
        public static bool ParseWhen(string w, out DateTime at)
        {
            at = DateTime.MinValue; string s = w.Trim().ToLowerInvariant(); DateTime day = DateTime.Today;
            if (s.StartsWith("yesterday", StringComparison.Ordinal)) { day = day.AddDays(-1); s = s.Substring(9).Trim(); }
            else if (s.StartsWith("today", StringComparison.Ordinal)) s = s.Substring(5).Trim();
            var m = Regex.Match(s, @"^([0-9]{1,2})(?:[:h.]([0-9]{2}))?$"); TimeSpan ts;   /* "18:40", "18h40", or a bare hour "9" */
            if (m.Success) { int h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), mi = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0; if (h > 23 || mi > 59) return false; at = day.AddHours(h).AddMinutes(mi); if (at > DateTime.Now.AddMinutes(5) && day == DateTime.Today) at = at.AddDays(-1); return true; }
            DateTime full; if (DateTime.TryParse(w, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out full) || DateTime.TryParse(w, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out full)) { if (!AgentInput.RealDay(w, full)) return false; at = full; return at <= DateTime.Now.AddMinutes(5); }
            // a time of day only ("18:40:30") - never "9" read as nine days, and never in the future
            if (TimeSpan.TryParse(s, CultureInfo.InvariantCulture, out ts) && ts.Days == 0 && ts >= TimeSpan.Zero) { at = day + ts; if (at > DateTime.Now.AddMinutes(5) && day == DateTime.Today) at = at.AddDays(-1); return at <= DateTime.Now.AddMinutes(5); }
            return false;
        }
        [ThreadStatic] static List<string> GatherGaps;
        static List<Change> Gather(Monitor m, DateTime from, DateTime to)
        {
            var l = new List<Change>(); var gaps = new List<string>();   /* 19 Dec (T28-3): what couldn't be looked at - "nothing changed" is said only over what was read */
            if (!Cfg.History && from < DateTime.Now.AddHours(-2)) gaps.Add("AdeeboMeter's own timeline (History is off)");
            // AdeeboMeter's own timeline (history files when History is on, plus the last two hours in memory)
            var evs = new List<Timeline.Ev>();
            if (Cfg.History) for (var d = from.Date; d <= to.Date; d = d.AddDays(1)) evs.AddRange(History.EventsOf(d));
            if (m != null) foreach (var e in m.Events.Recent(300)) if (!evs.Any(x => x.T == e.T && x.Text == e.Text)) evs.Add(e);
            foreach (var e in evs.Where(e => e.T >= from && e.T <= to && e.Kind != "app"))
                l.Add(new Change { T = e.T, Lv = e.Lv == 2 ? 2 : e.Lv == 1 ? 1 : 3, What = e.Text, Kind = e.Kind == "inet" ? "inet" : e.Kind == "wifi" || e.Kind == "roam" ? "wifi" : e.Kind == "vpn" ? "vpn" : e.Kind == "net" || e.Kind == "lan" || e.Kind == "dns" ? "net" : e.Kind });
            double hours = Math.Max(1, (DateTime.Now - from).TotalHours + 1); string err;
            // Windows: updates, drivers, sleep and wake
            /* 19 Dec (T170-1): chosen by who logged it and its number, never by Windows' words (they're in the display language) */
            foreach (var e in EvLog.Recent("System", "Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and EventID=19", hours, 40, out err).Where(x => x.T >= from && x.T <= to))
            { string t = EvLog.Field(e.Xml, "updateTitle"); l.Add(new Change { T = e.T, Lv = 3, What = "Windows Update installed " + (t != "" ? t : "an update"), Kind = "update" }); }
            if (err != "") gaps.Add("Windows updates");
            foreach (var e in EvLog.Recent("System", "EventID=20001", hours, 30, out err).Where(x => x.T >= from && x.T <= to))
                l.Add(new Change { T = e.T, Lv = 3, What = "Driver installed: " + Draw.Trunc(Regex.Replace(e.Text, @"\s+", " "), 120), Kind = "driver" });
            if (err != "") gaps.Add("driver installs");
            foreach (var e in EvLog.Recent("System", "(Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=42 or EventID=107)) or (Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1)", hours, 60, out err).Where(x => x.T >= from && x.T <= to))
                l.Add(new Change { T = e.T, Lv = 3, What = e.Id == 42 ? "The PC went to sleep" : "The PC woke up", Kind = e.Id == 42 ? "sleep" : "wake" });
            if (err != "") gaps.Add("sleep and wake");
            // programs installed (the day only - Windows doesn't keep the time)
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (var path in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                    try
                    {
                        using (var k2 = root.OpenSubKey(path)) if (k2 != null) foreach (var s in k2.GetSubKeyNames().Take(5000))   /* 19 Dec (T101-3): room for a big uninstall list - the date filter comes after */
                                    using (var a = k2.OpenSubKey(s))
                                    {
                                        if (a == null) continue; string d = Convert.ToString(a.GetValue("InstallDate", ""), CultureInfo.InvariantCulture), n = Program.Plain(Convert.ToString(a.GetValue("DisplayName", ""), CultureInfo.InvariantCulture)); DateTime t;
                                        if (n != "" && DateTime.TryParseExact(d, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t >= from.Date && t <= to && !l.Any(x => x.What.EndsWith(n, StringComparison.Ordinal)))
                                            l.Add(new Change { T = t, Lv = 3, What = "Installed or updated (that day): " + n, Kind = "install", DayOnly = true });
                                    }
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("timeline installs: " + e.Message); if (!gaps.Contains("installed programs")) gaps.Add("installed programs"); }
            GatherGaps = gaps;
            return l;
        }

        // ================================================================== is this Wi-Fi OK to use? (hotel, cafe, airport)
        public static List<string[]> Hotel(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string kind, ssid, gw, dns; bool vpn; int way; NetworkInterface nic;
            lock (m.L) { kind = m.AdapterKind; ssid = m.Ssid; gw = m.Gateway; dns = m.DnsServer; vpn = m.VpnUp; nic = m.Primary; } way = m.VpnWay;
            if (nic == null || gw == "") { rows.Add(R(2, "Connection", "not connected to a network", "", "u")); return rows; }
            int bad = 0, warn = 0, unk = 0, sign = 0; bool portal = false;   /* sign: real signs only - an open lock, a twin, rewritten DNS, opened HTTPS. The word VPN needs one (22 Dec) */   /* hunt 19 T18-1: legs that couldn't be checked are counted - "fine" needs them */
            Action<int, string, string, string> add = (lv, a, b, c) => { if (lv == 2) { bad++; sign++; } else if (lv == 1) warn++; else if (lv == 3 && b.StartsWith("couldn't", StringComparison.Ordinal)) unk++; rows.Add(R(lv, a, b, c, "i")); };
            // 1. the lock on the Wi-Fi itself
            if (kind == "Wi-Fi")
            {
                var prof = WlanApi.Profiles(); var mine = prof == null ? null : prof.FirstOrDefault(p => p.Item1 == ssid);
                string werr; var bss = WlanApi.List(false, out werr); string mb; lock (m.L) mb = m.Bssid;
                var me = bss.FirstOrDefault(b => string.Equals(b.Bssid, (mb ?? "").Replace('-', ':'), StringComparison.OrdinalIgnoreCase));
                string sec = me != null ? me.Sec : mine != null && mine.Item2 ? "Open" : ""; if (sec == "") { string pid; lock (m.L) pid = nic.Id; WlanApi.Now cur; if (WlanApi.Current(out cur, pid) == 0 && cur != null) sec = cur.Sec; }   /* not in the scan list: the connection itself knows its lock */
                if (sec == "Open" || sec == "WEP") add(2, "Wi-Fi lock", (ssid != "" ? "\"" + ssid + "\" " : "This network ") + (sec == "Open" ? "has no password - anyone nearby can see which sites you visit (not what's inside HTTPS) and can pretend to be it" : "uses WEP, broken for 20 years"), "Use a VPN on it, or your phone's hotspot.");
                else if (sec == "Enhanced Open") add(1, "Wi-Fi lock", "no password, but each device's traffic is encrypted (Enhanced Open) - better than open, still anyone can join", "");
                else if (sec != "") add(0, "Wi-Fi lock", sec + " - a password protects the air", "Everyone who has the password (all the guests) is still on the same network as you.");
                else add(3, "Wi-Fi lock", LinkInfo.Blocked(werr) || (bss.Count == 0 && werr != "") ? "couldn't read it (location access is off for desktop apps)" : "couldn't read it - this access point wasn't in Windows' scan list (a hidden network, or the scan missed it)", "");
                var twins = bss.Where(b => b.Ssid == ssid && b.Ssid != "").Select(b => b.Sec).Where(s => s != "").Distinct().ToList();
                if (twins.Count > 1 && twins.Any(WlanApi.Weak) && twins.Any(s => !WlanApi.Weak(s))) add(2, "Look-alike network", "\"" + ssid + "\" is on the air both with and without a password - make sure you joined the protected one", "");
            }
            else add(3, "Connection", kind == "LAN" ? "a cable - no Wi-Fi to check" : kind, "");
            // 2. a sign-in page in the way (captive portal): Windows' own test address
            run.Status = L.T("Checking for a sign-in page...");
            if (Policy.NoOnline) add(3, "Sign-in page", "not checked - your IT team switched online lookups off", "");   /* 19 Dec (T37-2): the IT switch covers this look too */
            else try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt"); req.Timeout = 5000; req.ReadWriteTimeout = 5000; req.AllowAutoRedirect = false; req.Proxy = null; req.UserAgent = "AdeeboMeter";   /* R2-11: set before the request goes out */
                using (var resp = (HttpWebResponse)req.GetResponse()) using (var sr = new System.IO.StreamReader(resp.GetResponseStream()))
                {
                    var cb = new char[200]; int got = Toolkit.ReadSome(sr, cb, 6000); string body = new string(cb, 0, got);   /* 200 characters at most: a portal that streams forever can't fill memory */
                    portal = (int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400 || body.Trim() != "Microsoft Connect Test"; if ((int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400) add(1, "Sign-in page", "the network sends you to a sign-in page first (" + Draw.Trunc(resp.Headers["Location"] ?? "", 60) + ") - open a browser and accept it; until then apps can't get out", "");
                    else if (body.Trim() == "Microsoft Connect Test") add(0, "Sign-in page", "none in the way - you're through to the internet", "");
                    else add(1, "Sign-in page", "something answered in the internet's place - a sign-in page or a filter", "");
                }
            }
            catch (WebException e) { var hr = e.Response as HttpWebResponse; int code = hr != null ? (int)hr.StatusCode : 0, signKind = BreakCheck.SignInFrom(e); portal = code >= 300 && code < 400 || signKind != BreakCheck.SignNone; if (code >= 300 && code < 400) add(1, "Sign-in page", "the network sends you to a sign-in page first - open a browser and accept it", ""); else if (signKind != BreakCheck.SignNone) add(1, "Sign-in page", "something answered in the internet's place - a sign-in page or a filter", ""); else add(1, "Sign-in page", "couldn't reach the internet's test address (" + Draw.Trunc(e.Message, 60) + ")", ""); }
            // 3. DNS that lies: a name that can't exist must not get an answer
            run.Status = L.T("Checking DNS honesty...");
            IPAddress dsrv; if (IPAddress.TryParse((dns ?? "").Split(',')[0].Trim(), out dsrv))
            {
                string fake = "adeebometer-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".com";   /* 22 Dec: under example.com an honest server answers "empty", not "no such name" */
                var msg = Toolkit.Query(dsrv, fake, 1, true);
                if (msg == null) add(1, "DNS", "the network's DNS server didn't answer", "");
                else if (msg.Rcode == 3) add(0, "DNS", "honest - a name that doesn't exist gets \"no such name\"", "");
                else if (msg.Rcode != 0) add(3, "DNS", "couldn't check - the DNS server answered with an error (code " + msg.Rcode + "), not \"no such name\"", "");   /* hunt 19 T118-2: SERVFAIL or REFUSED is not honesty */
                else if (msg.Rrs.All(r => r.Section != 1)) add(3, "DNS", "an empty answer instead of \"no such name\" - some filters and routers do that; it isn't a sign of anything bad by itself", "");
                else if (portal) add(3, "DNS", "it answers for names that don't exist - a sign-in page does that until you accept it, so check again after", "");   /* 1 Jan 2027 */
                else add(2, "DNS", "it answers for names that don't exist - this network rewrites DNS (ads, filters, or worse)", "Use your VPN, or set a DNS-over-HTTPS server in Windows' network settings.");
            }
            else add(3, "DNS", "couldn't check - no IPv4 DNS server to ask on this network", "");
            // 4. who else can reach you: the network profile and the neighbours already in the ARP table
            string cat = kind == "Wi-Fi" && ssid != "" ? ProfileCategory(ssid) : ""; if (cat == "") cat = ConnectedCategory();   /* 22 Dec: a cable has no Wi-Fi name to look up */
            if (cat == "Private") add(1, "Windows treats it as", "a Private (home) network - other devices here can find this PC and its shared folders", "Right at home. In a hotel or cafe: Settings › Network › this network › set it to Public.");
            else if (cat == "Public") add(0, "Windows treats it as", "a Public network - this PC stays hidden from other guests", "");
            else add(3, "Windows treats it as", cat == "Domain" ? "a work (domain) network - its sharing rules come from your IT team" : "couldn't read the network's profile", "");
            try { bool arpBad; var arpT = Arp.Table(out arpBad); arpT = Arp.OnNet(arpT, gw); int nb = arpT.Count(e => e.Dynamic && e.Ip != gw); if (arpBad) add(3, "Other devices seen", "couldn't read the neighbour table", "");   /* 19 Dec (T125-2): unread isn't "none - kept apart" */ else if (nb > 0) add(nb > 5 ? 1 : 3, "Other devices seen", nb + (Arp.LastCapped ? "+" : "") + " other device" + (nb == 1 ? "" : "s") + " on this network " + (nb == 1 ? "has" : "have") + " talked to this PC" + (nb > 5 ? " - guests aren't kept apart here" : ""), ""); else add(0, "Other devices seen", "none - guests may be kept apart (client isolation)", ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            // 5. someone reading HTTPS on the way
            run.Status = L.T("Checking for HTTPS inspection...");
            try
            {
                System.Security.Cryptography.X509Certificates.X509Certificate seen = null; var also = new List<System.Security.Cryptography.X509Certificates.X509Certificate2>(); string tlsSay = "", tlsKind = ""; var errs = System.Net.Security.SslPolicyErrors.None;
                using (var tc = new TcpClient())
                    if (tc.ConnectAsync("www.microsoft.com", 443).Wait(5000))
                        using (var ssl = new System.Net.Security.SslStream(tc.GetStream(), false, (s, c, ch2, e2) => { seen = c == null ? null : new System.Security.Cryptography.X509Certificates.X509Certificate(c.GetRawCertData()); /* a copy: .NET empties the one it hands over when the callback ends */ errs = e2; var fd = TlsWhy.Of(c, ch2, e2, "www.microsoft.com"); tlsSay = fd.Say; tlsKind = fd.Kind; if (ch2 != null) foreach (var x in ch2.ChainPolicy.ExtraStore) also.Add(new System.Security.Cryptography.X509Certificates.X509Certificate2(x.RawData)); return e2 == System.Net.Security.SslPolicyErrors.None; }))
                        {
                            tc.ReceiveTimeout = 8000; tc.SendTimeout = 8000;   /* a middlebox that accepts and then stalls: 8 s, not forever */
                            // carry-over (round-2 ML41): the handshake runs aside and Stop closes the socket under it - Stop works mid-check
                            var hs = System.Threading.Tasks.Task.Factory.StartNew(() => { try { ssl.AuthenticateAsClient("www.microsoft.com"); } catch (System.Security.Authentication.AuthenticationException) { } catch (System.IO.IOException) { } catch (ObjectDisposedException) { } });
                            var until = DateTime.UtcNow.AddSeconds(9); while (!hs.Wait(200) && !run.Stop && DateTime.UtcNow < until) { }
                            if (!hs.IsCompleted) { tc.Close(); hs.Wait(2000); }
                        }
                string ours = ""; if (seen == null) add(3, "HTTPS", "couldn't check - no answer from microsoft.com", "");
                else if (errs != System.Net.Security.SslPolicyErrors.None && (ours = portal ? TlsWhy.SignInFirst : TlsWhy.OursNow(tlsKind)) != "") { var o = HttpsOurs(ours); add(int.Parse(o[0], CultureInfo.InvariantCulture), "HTTPS", o[1], o[2]); }
                else if (errs != System.Net.Security.SslPolicyErrors.None) add(2, "HTTPS", "the certificate this network shows for microsoft.com isn't trusted" + (tlsSay != "" ? " (" + tlsSay + ")" : "") + " - something on the way may be answering as the site", "Don't sign in to anything here; use your phone's hotspot.");
                else { string by; bool sure; using (var sc = new System.Security.Cryptography.X509Certificates.X509Certificate2(seen)) by = Inspection.InspectedBy(sc, also, out sure); if (by == "" && !sure) add(3, "HTTPS", "couldn't tell if something on the way opens it - the certificate's chain doesn't reach a root this PC knows", ""); else if (by != "") add(1, "HTTPS", "something with a root certificate on this PC opens your HTTPS (certificate from " + Draw.Trunc(by, 40) + ")", "That root had to be put on this PC, so the network alone can't do this: an antivirus web shield, a debugging tool or your company's filter. If this network asked you to install a certificate, remove it and use your phone instead."); else add(0, "HTTPS", "not opened on the way - certificates come straight from the sites", ""); }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; add(3, "HTTPS", "couldn't check (" + Draw.Trunc(e.GetBaseException().Message, 60) + ")", ""); }
            if (vpn && way == 0) add(1, "VPN", "on, but only some of your traffic goes through it - the rest uses this network as it is", "Company VPNs are often set up this way. Websites you open may not be covered."); else if (vpn && way < 0) add(3, "VPN", "on - couldn't tell if all your traffic goes through it", "If it carries everything, the notes above matter much less."); else if (vpn) add(0, "VPN", "on - everything above matters much less: your traffic is wrapped until it reaches the VPN", "");
            else if (sign > 0) add(1, "VPN", "off - turn it on before you sign in to anything", "");
            rows.Insert(0, R(bad > 0 ? (vpn && way == 1 ? 1 : 2) : warn > 0 ? 1 : unk > 0 ? 3 : 0, "Verdict", bad > 0 ? (vpn && way == 1 ? "Risky network, but your VPN covers it" : "Don't trust this network - use a VPN or your phone's hotspot") : portal ? "Sign in to this network first, then check again" : warn > 0 ? "Usable - mind the notes below" : unk > 0 ? "Nothing risky seen - but " + unk + (unk == 1 ? " check couldn't run" : " checks couldn't run") : "Looks fine to use", "Checks the Wi-Fi lock, sign-in pages, DNS honesty, who else can reach you and HTTPS inspection. Three requests go out: Windows' own internet test, one DNS question for a made-up name (to catch a lying DNS) and one HTTPS connection to microsoft.com.", "i"));
            return rows;
        }
        // an untrusted certificate that this PC's clock or a sign-in page explains: {level, what, what to do}
        internal static string[] HttpsOurs(string ours)
        {
            return ours == TlsWhy.SignInFirst ? new[] { "3", "a sign-in page answered instead of microsoft.com - accept it in a browser, then check again", "Until then, don't sign in to anything else here." }
                : ours == TlsWhy.PcClock ? new[] { "1", "this PC's clock is wrong, so every certificate looks out of date", "Set the clock (Windows Settings › Time & language › Date & time › Sync now), then check again." }
                : new[] { "3", "couldn't tell - the certificate's dates don't fit this PC's clock, and the clock couldn't be compared", "Check this PC's date first. If it's right, don't sign in to anything here." };
        }
        // Windows' own label for the network (NetworkList profiles: 0 Public, 1 Private, 2 Domain) - read only
        /* the label of what this PC is connected to now, whatever its name - "" when Windows gives none, or two that differ */
        internal static string ConnectedCategory()
        {
            object o = null;
            try
            {
                var t = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), false); if (t == null) return ""; o = Activator.CreateInstance(t);
                var call = System.Reflection.BindingFlags.InvokeMethod; var ci = CultureInfo.InvariantCulture; var nets = t.InvokeMember("GetNetworks", call, null, o, new object[] { 1 }, ci) as System.Collections.IEnumerable; if (nets == null) return "";
                var l = new List<int>(); foreach (var n in nets) { l.Add(Convert.ToInt32(n.GetType().InvokeMember("GetCategory", call, null, n, null, ci), ci)); System.Runtime.InteropServices.Marshal.ReleaseComObject(n); }
                l = l.Distinct().ToList(); return l.Count != 1 ? "" : l[0] == 0 ? "Public" : l[0] == 1 ? "Private" : l[0] == 2 ? "Domain" : "";
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("connected network's profile: " + e.GetBaseException().Message); return ""; }
            finally { if (o != null && System.Runtime.InteropServices.Marshal.IsComObject(o)) System.Runtime.InteropServices.Marshal.ReleaseComObject(o); }
        }
        static volatile bool profShut;   /* 22 Dec: some PCs keep this list for admins - asked once, not refused again every minute */
        internal static string ProfileCategory(string name)
        {
            if (profShut) return "";
            try
            {
                // bug-hunt L-95: two profiles can share a name ("Home", "Home 2" renamed back) - the one connected most recently is this one
                int best = -1; long bestWhen = -1;
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList\Profiles"))
                    if (k != null) foreach (var s in k.GetSubKeyNames()) using (var p = k.OpenSubKey(s))
                            {
                                if (p == null || !string.Equals(Convert.ToString(p.GetValue("ProfileName", ""), CultureInfo.InvariantCulture), name, StringComparison.Ordinal)) continue;
                                var b = p.GetValue("DateLastConnected") as byte[]; long when = 0;   /* a SYSTEMTIME: year, month, weekday, day, hour, minute, second */
                                if (b != null && b.Length >= 14) foreach (int at in new[] { 0, 2, 6, 8, 10, 12 }) when = when * 100 + ((b[at] | b[at + 1] << 8) % (at == 0 ? 10000 : 100));   /* review 1.1.6 P3 #7: was *10000 per field, overflowed */
                                if (when > bestWhen) { bestWhen = when; best = Convert.ToInt32(p.GetValue("Category", -1), CultureInfo.InvariantCulture); }
                            }
                if (bestWhen >= 0) return best == 0 ? "Public" : best == 1 ? "Private" : best == 2 ? "Domain" : "";
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; if (e is System.Security.SecurityException || e is UnauthorizedAccessException) profShut = true; Program.Log("network profile: " + e.Message); }
            return "";
        }

        /* 22 Dec: two runs a minute apart differ by more than 5 ms - only a gap a person could notice counts. 0 fine, 3 quick but it missed some, 1 slower */
        internal static int RaceVerdict(double mine, double mineAnswered, double best, bool won, int missed)
        {
            Func<double, bool> near = v => !double.IsNaN(v) && (v - best < 15 || v < best * 1.25);
            return missed == 0 && (won || near(mine)) ? 0 : missed > 0 && missed <= 3 && near(mineAnswered) ? 3 : 1;
        }
        // ================================================================== DNS race: which server answers fastest, here
        public static List<string[]> DnsRace(Monitor m, string extra, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string dns, gw; lock (m.L) { dns = m.DnsServer; gw = m.Gateway; }
            var servers = new List<Tuple<string, IPAddress>>();
            foreach (var d in (dns ?? "").Split(',').Select(x => x.Trim()).Where(x => x != "").Take(3)) { IPAddress a; if (IPAddress.TryParse(d, out a) && !servers.Any(s => s.Item2.Equals(a))) servers.Add(Tuple.Create("Yours (" + d + ")", a)); }
            IPAddress ga; if (IPAddress.TryParse(gw ?? "", out ga) && !servers.Any(s => s.Item2.Equals(ga))) servers.Add(Tuple.Create("Your router (" + gw + ")", ga));
            foreach (var p in new[] { new[] { "Cloudflare", "1.1.1.1" }, new[] { "Google", "8.8.8.8" }, new[] { "Quad9", "9.9.9.9" } }) { var a = IPAddress.Parse(p[1]); if (!servers.Any(s => s.Item2.Equals(a))) servers.Add(Tuple.Create(p[0] + " (" + p[1] + ")", a)); }
            foreach (var x in (extra ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(3)) { IPAddress a; if (!IPAddress.TryParse(x, out a)) { rows.Add(R(1, "Extra server", "\"" + x + "\" isn't an IP address - left out, the others race", "", "u")); continue; } if (!servers.Any(s => s.Item2.Equals(a))) servers.Add(Tuple.Create(x, a)); }
            string[] names = { "www.google.com", "www.microsoft.com", "www.wikipedia.org", "outlook.office.com", "www.amazon.com", "www.youtube.com" };
            var res = new List<Tuple<string, double, double, int>>();   /* name, typical cached, typical fresh, failures */
            foreach (var s in servers)
            {
                if (run.Stop) break; run.Status = string.Format(L.T("Asking {0}..."), s.Item1);
                var cached = new List<double>(); var fresh = new List<double>(); var first = new List<double>(); int fail = 0;   /* carry-over (round-2 ML51): new = the made-up names only - a popular name's first ask is usually cached already */
                for (int round = 0; round < 3; round++) foreach (var n in names)
                    {
                        if (run.Stop || (fail >= 3 && cached.Count + first.Count == 0)) break;   /* blocked here: three silences and it's out of the race, not another minute of waiting */
                        var q = Toolkit.Query(s.Item2, n, 1, true); if (q == null || q.Rcode != 0 || !q.Rrs.Any(rr => rr.Section == 1)) fail++; else (round == 0 ? first : cached).Add(q.Ms);   /* 19 Dec (T120-1): a refusal or a failure is not a fast answer */
                    }
                if (cached.Count == 0) cached.AddRange(first);
                if (cached.Count + fresh.Count == 0) { res.Add(Tuple.Create(s.Item1, double.NaN, double.NaN, fail)); continue; }
                // a name nobody asked before: how fast it goes out and finds the answer itself
                for (int i = 0; i < 3 && !run.Stop; i++) { var q = Toolkit.Query(s.Item2, "r" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".example.com", 1, true); if (q == null || (q.Rcode != 0 && q.Rcode != 3)) fail++; else fresh.Add(q.Ms); }
                res.Add(Tuple.Create(s.Item1, cached.Count > 0 ? Journey.Median(cached) : double.NaN, fresh.Count > 0 ? Journey.Median(fresh) : double.NaN, fail));
            }
            // bug-hunt ML-93: a server that only answered first asks (nothing cached yet) still answered
            /* 19 Dec (T15-9): every failed ask costs 50 ms, and not finding a new name at all costs what a slow find would (300) - failing never ranks better */
            Func<Tuple<string, double, double, int>, double> score = r => (double.IsNaN(r.Item2) ? r.Item3 : r.Item2) + (double.IsNaN(r.Item3) ? 300 : r.Item3 * 0.3) + 50.0 * r.Item4;
            if (run.Stop) { rows.Add(R(3, "DNS race", "stopped before every server was asked - no winner", "", "u")); return rows; }
            var ok = res.Where(r => !double.IsNaN(r.Item2) || !double.IsNaN(r.Item3)).OrderBy(score).ToList();
            if (ok.Count == 0) { rows.Add(R(2, "DNS race", "no server answered - DNS is blocked or the network is down", "", "m")); return rows; }
            var mine = res.FirstOrDefault(r => r.Item1.StartsWith("Yours", StringComparison.Ordinal)); var best = ok[0];
            int race = mine == null ? 3 : RaceVerdict(score(mine), score(mine) - 50.0 * mine.Item4, score(best), mine == best, mine.Item4); bool mineBest = race == 0;
            rows.Add(R(race, "Winner", best.Item1 + " - " + (double.IsNaN(best.Item2) ? "-" : best.Item2.ToString("0", CultureInfo.CurrentCulture)) + " ms for a name it knows, " + (double.IsNaN(best.Item3) ? "-" : best.Item3.ToString("0", CultureInfo.CurrentCulture)) + " ms for a new one", mine == null ? "Your own DNS server isn't known here, so it wasn't in the race - compare these with what your router uses." : mineBest ? "Yours is as fast, or close enough that nobody would notice - nothing to change." : race == 3 ? "Yours is just as quick, but it missed " + mine.Item4 + (mine.Item4 == 1 ? " question" : " questions") + " this time. Run it again before you change anything." : "Yours is slower here. Speed isn't everything: your provider's DNS may steer you to closer servers, and a company PC must keep its own DNS.", "m"));
            foreach (var r in res) rows.Add(R(r.Item4 > 3 ? 1 : 3, r.Item1, double.IsNaN(r.Item2) && double.IsNaN(r.Item3) ? "no answer" : (double.IsNaN(r.Item2) ? "-" : r.Item2.ToString("0", CultureInfo.CurrentCulture)) + " ms known · " + (double.IsNaN(r.Item3) ? "-" : r.Item3.ToString("0", CultureInfo.CurrentCulture)) + " ms new" + (r.Item4 > 0 ? " · " + r.Item4 + " unanswered" : ""), "", "m"));
            rows.Add(R(3, "How", "each server was asked for 6 popular names three times and for 3 made-up names. Known = the 2nd and 3rd asks (its cached answer); new = the made-up names, which no server can have cached (it had to go and find out). Typical (middle) times shown.", "", "i"));
            return rows;
        }

        // ================================================================== devices on this network, kept over time
        // From the ARP table AdeeboMeter already reads every ten minutes: first and last seen, the address it had, a label
        // you can give it. Nothing is scanned for it.
        sealed class Inv { public string Net = "", Mac = "", Ip = "", Label = "", FirstRaw = "", LastRaw = ""; public DateTime First, Last; public bool Watch; }
        /* 19 Dec (T51-5): rows this build can't read, and watches whose row was among them, are written back as they were - a pass over the ARP table never erases them */
        static List<string[]> invSpare = new List<string[]>(), watchSpare = new List<string[]>();
        static List<Inv> inv; static readonly object ik = new object();
        public static void ForgetInventory() { lock (ik) { inv = new List<Inv>(); Store.Delete("inventory.txt"); } }
        static void LoadInv()
        {
            if (inv != null) return; inv = new List<Inv>(); invSpare = new List<string[]>(); watchSpare = new List<string[]>();
            foreach (var r in Store.Read("inventory.txt")) { if (r.Length < 6) { if (r.Length > 0) invSpare.Add(r); continue; } DateTime f, l; bool fo = DateTime.TryParse(r[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out f), lo = DateTime.TryParse(r[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out l); inv.Add(new Inv { Net = r[0], Mac = r[1], First = f, Last = lo ? l : (r[5] != "" ? DateTime.Now : l), FirstRaw = fo ? "" : r[2], LastRaw = lo ? "" : r[3], Ip = r[4], Label = r[5] }); }
            var have = new HashSet<string>(inv.Select(i => i.Net + "|" + i.Mac)); foreach (var w in Store.Read("watched-devices.txt").Where(w => w.Length > 1 && !have.Contains(w[0] + "|" + w[1]))) watchSpare.Add(w);
            var ws = WatchSet; for (int n = 0; n < inv.Count; n++) inv[n].Watch = ws.Contains(inv[n].Net + "|" + inv[n].Mac);   /* 20 Dec: the file read once, not once per device under the lock */
            foreach (var w in inv.Where(x => x.Watch)) DevWatch.Set(w.Mac, w.Ip, w.Label, true);
        }
        static void SaveInv() { Store.Write("inventory.txt", inv.Select(i => new[] { i.Net, i.Mac, i.FirstRaw != "" ? i.FirstRaw : i.First.ToString("o", CultureInfo.InvariantCulture), i.LastRaw != "" && i.Label == "" ? i.LastRaw : i.Last.ToString("o", CultureInfo.InvariantCulture), i.Ip, i.Label }).Concat(invSpare)); Store.Write("watched-devices.txt", inv.Where(i => i.Watch).Select(i => new[] { i.Net, i.Mac }).Concat(watchSpare)); }
        static HashSet<string> WatchSet { get { return new HashSet<string>(Store.Read("watched-devices.txt").Where(r => r.Length > 1).Select(r => r[0] + "|" + r[1])); } }
        public static void LoadWatched() { lock (ik) LoadInv(); }
        // review 1.1.6 P3 #16: the list follows History - devices you didn't name or watch roll off with the history days, at most
        // 40 networks are kept, and turning History off forgets every one of them
        public static void TidyInventory(bool historyOff)
        {
            lock (ik)
            {
                LoadInv(); int days = Policy.MaxHistoryDays > 0 ? Math.Min(Cfg.HistoryDays, Policy.MaxHistoryDays) : Cfg.HistoryDays; var cut = ClockGuard.Cut(DateTime.Now.AddDays(-Math.Max(1, days)));
                int before = inv.Count;
                inv.RemoveAll(x => !x.Watch && x.Label == "" && (historyOff || x.Last < cut));
                var nets = inv.GroupBy(x => x.Net).OrderByDescending(gp => gp.Max(x => x.Last)).Select(gp => gp.Key).ToList();
                if (nets.Count > 40) { var keep = new HashSet<string>(nets.Take(40)); inv.RemoveAll(x => !keep.Contains(x.Net) && !x.Watch); }
                if (inv.Count != before) SaveInv();
            }
        }
        public static void SeeDevices(string net, List<Arp.Entry> table, string gw)
        {
            if (net == "" || net == "offline") return;
            lock (ik)
            {
                LoadInv(); var now = DateTime.Now;
                foreach (var e in table.Where(x => x.Dynamic && x.Mac != ""))
                {
                    var i = inv.FirstOrDefault(x => x.Net == net && x.Mac == e.Mac);
                    if (i == null)
                    {
                        // bug-hunt L-96: a full network list makes room - the device not seen for longest goes (never a watched one)
                        if (inv.Count(x => x.Net == net) >= 500) { var old = inv.Where(x => x.Net == net && !x.Watch).OrderBy(x => x.Last).FirstOrDefault(); if (old == null) continue; inv.Remove(old); }
                        inv.Add(i = new Inv { Net = net, Mac = e.Mac, First = now });
                    }
                    i.Last = now; i.Ip = e.Ip;
                }
                SaveInv();
            }
            TidyInventory(!Cfg.History);
        }
        // ---------- Network Lab's See my LAN: the same list, as data. identify = ask the devices and ping them now (about 8 s);
        // otherwise names and times come from the last time Devices on this network ran (lastAt), and nothing is sent.
        public sealed class LanDev { public string Ip = "", Mac = "", Name = "", Maker = "", Kind = "", Model = "", Label = "", Via = ""; public bool Here, Watch, Router, Random; public double Ms = double.NaN; public DateTime First, Last; }
        static Dictionary<string, DevId.Info> lastIds = new Dictionary<string, DevId.Info>(); static Dictionary<string, string> lastDns = new Dictionary<string, string>();
        static Dictionary<string, double> lastPing = new Dictionary<string, double>(); static DateTime lastAt = DateTime.MinValue;
        public static DateTime LanAskedAt { get { lock (ik) return lastAt; } }
        public static List<LanDev> LanDevices(Monitor m, bool identify, Func<bool> stop)
        {
            var res = new List<LanDev>(); string net = Brain.NetKey, gw; lock (m.L) gw = m.Gateway;
            if (net == "" || net == "offline") return res;
            if (identify) { var run = new Toolkit.Run(); Inventory(m, "", "", run); }   /* fills the cache (and the kept list) the usual way */
            List<Arp.Entry> now; bool arpRead = true; try { now = Arp.OnNet(Arp.Table(), gw); } catch (Exception e) { if (e is OutOfMemoryException) throw; now = new List<Arp.Entry>(); arpRead = false; }
            if (!identify && arpRead) SeeDevices(net, now, gw);   /* 19 Dec (T127-2): an unread table marks nobody as gone */
            var here = new HashSet<string>(now.Where(e => e.Dynamic).Select(e => e.Mac));
            lock (ik)
            {
                foreach (var d in inv.Where(x => x.Net == net).OrderByDescending(x => x.Ip == gw).ThenByDescending(x => x.Watch).ThenByDescending(x => here.Contains(x.Mac)).ThenByDescending(x => x.Last))
                {
                    DevId.Info id; lastIds.TryGetValue(d.Ip, out id); string rd; lastDns.TryGetValue(d.Ip, out rd); double ms;
                    var o = new LanDev { Ip = d.Ip, Mac = d.Mac, Label = d.Label, Here = here.Contains(d.Mac), Watch = d.Watch, Router = d.Ip == gw, First = d.First, Last = d.Last, Random = Arp.Randomised(d.Mac) };
                    o.Maker = Toolkit.Vendor(d.Mac).Trim('(', ')'); if (o.Maker.StartsWith("random", StringComparison.Ordinal)) o.Maker = "";
                    if (id != null) { if (id.Maker != "") o.Maker = id.Maker; o.Kind = id.Kind; o.Model = id.Model; o.Via = id.Via; }
                    o.Name = d.Label != "" ? d.Label : id != null && id.Name != "" ? id.Name : o.Router ? "Your router" : !string.IsNullOrEmpty(rd) ? rd : o.Maker != "" ? o.Maker + " device" : o.Random ? "Private address" : "Unknown device";
                    if (o.Here && lastPing.TryGetValue(d.Ip, out ms)) o.Ms = ms;
                    res.Add(o);
                }
            }
            return res;
        }

        // Devices on this network: kept over time (ARP), named the way devices name themselves (DevId), pinged once when you
        // look, and the ones you watch pinged every minute (DevWatch). No alerts - a device going quiet is shown, never announced.
        public static List<string[]> Inventory(Monitor m, string label) { return Inventory(m, label, "", new Toolkit.Run()); }
        public static List<string[]> Inventory(Monitor m, string label, string watch, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string net = Brain.NetKey, gw; lock (m.L) gw = m.Gateway;
            if (net == "" || net == "offline") { rows.Add(R(2, "Network", "not connected", "", "u")); return rows; }
            List<Arp.Entry> now; try { now = Arp.OnNet(Arp.Table(), gw); } catch (Exception e) { if (e is OutOfMemoryException) throw; now = null; rows.Add(R(3, "Neighbour table", "couldn't read it just now - the list below is the kept one", "", "u")); }
            if (now != null) SeeDevices(net, now, gw); else now = new List<Arp.Entry>();
            string l = (label ?? "").Trim(), wt = (watch ?? "").Trim();
            lock (ik)
            {
                if (l != "")
                {
                    var mm = Regex.Match(l, @"^([0-9a-fA-F]{2}([:-][0-9a-fA-F]{2}){5}|\d+\.\d+\.\d+\.\d+|[0-9a-fA-F]{0,4}(?::[0-9a-fA-F]{0,4}){2,7})\s*=\s*(.{0,40})$");   /* bug-hunt L-197: an IPv6 address too */
                    if (!mm.Success) { rows.Add(R(2, "Label", "type it as  aa:bb:cc:dd:ee:ff = Living room TV  or  192.168.1.20 = Printer  or  fe80::1 = Router  (empty after = removes the label)", "", "u")); return rows; }
                    string key = mm.Groups[1].Value.ToLowerInvariant().Replace('-', ':'); var it = inv.FirstOrDefault(x => x.Net == net && (string.Equals(x.Mac.Replace('-', ':'), key, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Ip, key, StringComparison.OrdinalIgnoreCase)));
                    if (it == null) { rows.Add(R(2, "Label", key + " isn't in the list for this network", "", "u")); return rows; }
                    it.Label = Program.Plain(mm.Groups[3].Value.Trim()); SaveInv(); if (it.Watch) DevWatch.Set(it.Mac, it.Ip, it.Label, true);
                    rows.Add(R(0, "Label", it.Label == "" ? "removed from " + key : key + " is now \"" + it.Label + "\"", "", "i"));
                }
                if (wt != "")
                {
                    bool off = wt.StartsWith("-", StringComparison.Ordinal); string key = wt.TrimStart('-', ' ').Trim();
                    var it = inv.FirstOrDefault(x => x.Net == net && (string.Equals(x.Mac.Replace('-', ':'), key.Replace('-', ':'), StringComparison.OrdinalIgnoreCase) || x.Ip == key || (x.Label != "" && string.Equals(x.Label, key, StringComparison.OrdinalIgnoreCase))));
                    if (it == null) { rows.Add(R(2, "Watch", "\"" + key + "\" isn't in the list for this network - type its address or its label", "", "u")); return rows; }
                    if (!off && !it.Watch && DevWatch.Count >= 16) { rows.Add(R(2, "Watch", "16 devices are watched already - stop one first (-name)", "", "u")); return rows; }
                    it.Watch = !off; SaveInv(); DevWatch.Set(it.Mac, it.Ip, it.Label, !off);
                    rows.Add(R(0, "Watch", (off ? "stopped watching " : "watching ") + (it.Label != "" ? it.Label : it.Ip) + (off ? "" : " - a ping a minute while AdeeboMeter runs, kept for 24 hours"), "", "i"));
                }
            }
            // who they are (asked the way devices ask each other) and how quick they answer right now - in parallel, about 3 s
            var here = new HashSet<string>(now.Where(e => e.Dynamic).Select(e => e.Mac));
            var hereIps = now.Where(e => e.Dynamic).Select(e => e.Ip).Distinct().ToList();
            run.Status = L.T("Asking the devices who they are...");
            // bug-hunt L-98: the tasks fill their own variables; only what finished within the 8 s is used, so a late answer can't change the list mid-draw
            Dictionary<string, DevId.Info> idsT = null; Dictionary<string, string> dnsT = null; var pingT = new Dictionary<string, double>(); var pl = new object();
            var tid = System.Threading.Tasks.Task.Factory.StartNew(() => { try { idsT = DevId.Identify(() => run.Stop); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("devid: " + e.Message); } });
            var tdn = System.Threading.Tasks.Task.Factory.StartNew(() => { if (Cfg.IpNames) dnsT = DevId.Names(hereIps); });
            var tpg = System.Threading.Tasks.Task.Factory.StartNew(() => System.Threading.Tasks.Parallel.ForEach(hereIps.Take(64), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 16 }, ip => { double v = Monitor.PingMs(ip); lock (pl) pingT[ip] = v; }));
            System.Threading.Tasks.Task.WaitAll(new[] { tid, tdn, tpg }, 8000);
            var ids = tid.IsCompleted && idsT != null ? idsT : new Dictionary<string, DevId.Info>(); var dns = tdn.IsCompleted && dnsT != null ? dnsT : new Dictionary<string, string>();
            Dictionary<string, double> ping; lock (pl) ping = new Dictionary<string, double>(pingT);   /* a copy - a late ping can't change it mid-draw */
            /* 19 Dec (T67-3): a part that didn't finish in 8 s keeps the last complete answer instead of wiping it - and is said */
            bool idsDone = tid.IsCompleted, dnsDone = tdn.IsCompleted, pingDone = tpg.IsCompleted;
            lock (ik) { if (idsDone) lastIds = ids; if (dnsDone) lastDns = dns; if (pingDone) lastPing = ping; if (idsDone && dnsDone && pingDone) lastAt = DateTime.Now; }   /* Network Lab's See my LAN draws from these without asking again */
            if (!idsDone || !dnsDone || !pingDone) rows.Add(R(3, "Still answering", string.Join(", ", new[] { !idsDone ? "who the devices are" : null, !dnsDone ? "their names" : null, !pingDone ? "some pings" : null }.Where(z => z != null).ToArray()) + " didn't finish in 8 s - run it again for the rest", "", "i"));
            if (hereIps.Count > 64) rows.Add(R(3, "Pinged", "the first 64 of " + hereIps.Count + " devices here now", "A ping each for the rest would flood a big network - the others show as seen, without a time.", "i"));   /* bug-hunt L-97 */
            lock (ik)
            {
                var mine = inv.Where(x => x.Net == net).OrderByDescending(x => x.Watch).ThenByDescending(x => here.Contains(x.Mac)).ThenByDescending(x => x.Last).ToList();
                var vm = new HashSet<string>(StringComparer.Ordinal); mine.RemoveAll(x => x.Label == "" && (x.Mac ?? "").Replace("-", ":").StartsWith("00:15:5D", StringComparison.OrdinalIgnoreCase) && (!here.Contains(x.Mac) || !vm.Add(x.Ip)));   /* 26 Dec: WSL and Hyper-V take a new hardware address at each start - one virtual PC was ten devices */
                int nHere = mine.Count(x => here.Contains(x.Mac)), nKnown = mine.Count(x => ids.ContainsKey(x.Ip) || dns.ContainsKey(x.Ip) || x.Label != "");
                rows.Insert(0, R(3, Brain.NetLabel, mine.Count + " devices seen here" + (mine.Count > 200 ? " (the first 200 shown)" : "") + " · " + nHere + " here now · " + nKnown + " told us who they are" + (DevWatch.Count > 0 ? " · watching " + DevWatch.Count : ""),
                    "Names come from the devices themselves (Bonjour, UPnP) and your router; nothing is logged in to or changed. Phones and laptops often hide behind a random address. Watch one: type its address or label in the Watch box.", "i"));
                foreach (var d in mine.Take(200))
                {
                    string maker = Toolkit.Vendor(d.Mac).Trim('(', ')'); bool now2 = here.Contains(d.Mac); DevId.Info id; ids.TryGetValue(d.Ip, out id); string rd; dns.TryGetValue(d.Ip, out rd);
                    if (id != null && id.Maker != "") maker = id.Maker;
                    string name = d.Label != "" ? d.Label : id != null && id.Name != "" ? id.Name : d.Ip == gw ? "Your router" : !string.IsNullOrEmpty(rd) ? rd : maker != "" && !maker.StartsWith("random", StringComparison.Ordinal) ? maker + " device" : Arp.Randomised(d.Mac) ? "Private address" : "Unknown device";   /* the tool run, 22 Nov: "10.0.0.180: 10.0.0.180" */
                    double ms = double.NaN; bool pinged = now2 && ping.TryGetValue(d.Ip, out ms);
                    var w = d.Watch ? DevWatch.Get(d.Mac) : null;
                    string what = string.Join(" · ", new[] { id != null ? id.Kind : "", id != null ? id.Model : "", maker != name && maker != "" ? maker : "" }.Where(z => z != "").Distinct());
                    string val = d.Ip + "  ·  " + (what != "" ? what + "  ·  " : "") + (now2 ? "here now" + (pinged ? (double.IsNaN(ms) ? " (doesn't answer ping)" : ", " + Math.Round(ms).ToString(CultureInfo.InvariantCulture) + " ms") : "") : "last seen " + DevInfo.When(d.Last)) + "  ·  first seen " + DevInfo.When(d.First);
                    string adv = (w != null ? "★ Watched: " + DevWatch.Summary(w) + ". " : "") + (id != null && id.Via != "" ? "Told us via " + id.Via + ". " : "") + d.Mac;
                    int lv = w != null && w.Here && w.Ms.Values(1).Length > 0 && double.IsNaN(w.Ms.Last) ? 1 : now2 ? 0 : 3;
                    rows.Add(R(lv, (d.Watch ? "★ " : "") + name, val, adv, "i"));
                }
            }
            return rows;
        }

        // ================================================================== drivers and USB history
        public static List<string[]> Drivers() { return Drivers(null); }
        // run: told to stop (PC Care's time limit), the device lists end at the next device (the check's thread is freed, not left
        // reading for minutes); each list reads only what is shown (the devices: drivers; USB history: names and times)
        public static List<string[]> Drivers(Toolkit.Run run)
        {
            var rows = new List<string[]>(); string err; Func<bool> stop = () => run != null && run.Stop;   /* only a real stop (PC Care's 90 s / 30 s limit, Stop in the Toolbox): a part of the list is no answer */
            var all = DevInfo.List("", true, out err, DevInfo.Want.Driver, stop);
            if (err == "stopped") { rows.Add(R(3, "Devices", "didn't finish in time - Windows was slow to list the devices", "", "u")); return rows; }   /* a part of the list never reads as "no problems" */
            if (all.Count == 0) { rows.Add(R(2, "Devices", err != "" && err != "cut" ? err : "Windows listed no devices", "", "u")); return rows; }
            if (err == "cut") rows.Add(R(3, "Devices", "only the first 3,000 Windows listed were read - a device past them isn't checked", "", "u"));   /* T17-5 */
            var probs = all.Where(d => d.Problem != 0 && d.Problem != 45 && d.Problem != 47 && d.Problem != 22).ToList();   /* 47 = safely removed and still in its port; review: 22 = turned off on purpose (Disable device) - information, not a problem */
            var off = all.Where(d => d.Problem == 22).ToList();
            rows.Add(R(probs.Count > 0 ? 2 : 0, "Devices with a problem", probs.Count == 0 ? "none - every device Windows sees is working" : probs.Count + " - listed first below", "", "w"));
            foreach (var d in probs.Take(20)) { var p = DevInfo.Problem(d.Problem); rows.Add(R(2, Draw.Trunc(d.Name != "" ? d.Name : d.Id, 50), p[0] + " (code " + d.Problem + ")", p[1], "w")); }
            if (probs.Count > 20) rows.Add(R(2, "More with a problem", "+" + (probs.Count - 20) + " - Device Manager lists every one (yellow mark)", "", "w"));   /* 19 Dec (T54-3): every cut is said */
            if (off.Count > 0) rows.Add(R(3, "Turned off", off.Count + (off.Count > 10 ? " - the first 10 below" : ""), "", "w"));
            foreach (var d in off.Take(10)) rows.Add(R(3, Draw.Trunc(d.Name != "" ? d.Name : d.Id, 50), "turned off (code 22)", "Turned off in Device Manager - right-click it > Enable device if you need it.", "w"));
            foreach (var cls in new[] { new[] { "Net", "Network adapters" }, new[] { "Bluetooth", "Bluetooth" }, new[] { "USB", "USB controllers and hubs" } })
            {
                var l = all.Where(d => string.Equals(d.Class, cls[0], StringComparison.OrdinalIgnoreCase) && d.DriverVer != "" && d.Name.IndexOf("WAN Miniport", StringComparison.OrdinalIgnoreCase) < 0 && d.Name.IndexOf("Kernel Debug", StringComparison.OrdinalIgnoreCase) < 0)
                           .GroupBy(d => d.Name + "|" + d.DriverVer + "|" + d.DriverDate.Ticks + "|" + d.Provider).Select(gr => gr.First()).OrderBy(d => d.Name).ToList();   /* 19 Dec (T53-2): twins with different drivers are both listed - only true duplicates fold */
                if (l.Count == 0) continue;
                rows.Add(R(3, cls[1].ToUpperInvariant(), l.Count > 15 ? "the first 15 of " + l.Count : "", "", "w")); l = l.Take(15).ToList();
                foreach (var d in l)
                {
                    double years = d.DriverDate == DateTime.MinValue || DevInfo.Inbox(d.DriverDate) ? 0 : (DateTime.Now - d.DriverDate).TotalDays / 365.25; bool old = cls[0] == "Net" && !Regex.IsMatch(d.Id ?? "", @"^(ROOT|SWD)\\", RegexOptions.IgnoreCase) /* a VPN's or a virtual machine's adapter: no maker's site has a newer one */ && years >= 3 && d.Provider.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0;
                    rows.Add(R(old ? 1 : 3, Draw.Trunc(d.Name, 50), d.DriverVer + (DevInfo.Inbox(d.DriverDate) ? " · Windows' own driver (updated with Windows)" : d.DriverDate != DateTime.MinValue ? " · " + d.DriverDate.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + " (" + DevInfo.Age(d.DriverDate) + ")" : "") + (d.Provider != "" ? " · " + d.Provider : ""), old ? "An old network driver is a common cause of drops and slow Wi-Fi - the maker's site (or the PC maker's support page) usually has a newer one." : "", "w"));
                }
            }
            // USB history: every USB device Windows has seen, by when it last came or went
            if (stop()) { rows.Add(R(3, "USB HISTORY", "not read - the check ran out of time", "", "u")); return rows; }
            var usb = DevInfo.List("USB", false, out err, DevInfo.Want.Times, stop).Concat(DevInfo.List("USBSTOR", false, out err, DevInfo.Want.Times, stop)).Where(d => d.Name != "" && d.Name.IndexOf("Root Hub", StringComparison.OrdinalIgnoreCase) < 0 && d.Name.IndexOf("Composite Device", StringComparison.OrdinalIgnoreCase) < 0 && d.Name.IndexOf("Host Controller", StringComparison.OrdinalIgnoreCase) < 0)
                         .OrderByDescending(d => d.Arrived > d.Removed ? d.Arrived : d.Removed).Take(26).ToList(); bool usbMore = usb.Count > 25; usb = usb.Take(25).ToList();
            if (usb.Count > 0)
            {
                rows.Add(R(3, "USB HISTORY", stop() ? "the part read before the check ran out of time - more may be missing" : "the devices Windows has seen, most recent first" + (usbMore ? " (the 25 most recent)" : ""), "", "w"));   /* 19 Dec (H4-15): a cut-short list says so */
                foreach (var d in usb) rows.Add(R(d.Problem != 0 && d.Problem != 45 && d.Problem != 22 ? 2 : 3, Draw.Trunc(d.Name, 50), (d.Present ? "plugged in" : d.StateUnknown ? "plugged in or not: Windows didn't say" : "not plugged in") + " · arrived " + DevInfo.When(d.Arrived) + (d.Removed != DateTime.MinValue ? " · removed " + DevInfo.When(d.Removed) : ""), "", "w"));
            }
            return rows;
        }

        // ================================================================== the internet weather: one sentence for the Overview
        internal static DateTime WatchedFrom = DateTime.Now;   /* when this copy first looked (set at first use, a few seconds after the start) */
        // 21 Dec (Ines): it only knows what it watched - Windows' own Wi-Fi log had three drops from before it was opened
        internal static string NoDrops() { return WatchedFrom.Date == DateTime.Today ? L.F("no drops seen since {0}", WatchedFrom.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)) : L.T("no drops today"); }
        public static string Weather(Monitor m)
        {
            double net = m.NetPing.Avg(10); var v = m.NetPing.Values(30).Where(x => !double.IsNaN(x)).ToList(); double jit = v.Count > 2 ? v.Zip(v.Skip(1), (a, b) => Math.Abs(a - b)).Average() : double.NaN;
            var recent = Outages.Last(m, 2).ToList(); var today = recent.Where(o => o.From.Date == DateTime.Today || o.To.Date == DateTime.Today).ToList();   /* 22 Dec: one that ended today counts, as on Outages */ var now = recent.FirstOrDefault(o => o.Ongoing);   /* bug-hunt ML-55: an outage that began before midnight is still an outage */
            /* 28 Nov: Home's line, in the app's language - each piece a whole phrase with {0} where the number goes */
            Func<string, string, string> f1 = (t, a) => L.T(t).Replace("{0} ms", L.Iso(a + " ms")).Replace("{0}", L.Iso(a));   /* 22 Dec: "19 ms" and "5:42 AM" stay one piece each in Arabic */
            if (now != null) return f1("Stormy: the internet has been out since {0}.", now.From.ToString(now.From.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture));
            if (double.IsNaN(net) || m.OfflineNow || m.NoWayNow || m.Sit != null && m.Sit.Top != null && Situation.IsDead(m.Sit.Top.K)) return "";   /* 22 Dec (outside test): not connected - "3 ms to the internet" was the last good answer */
            if (v.Count <= 2 && today.Count == 0) return "";   /* 26 Dec: "Calm, no drops" stood under "Checking your connection..." - one or two answers say nothing yet */
            string last = today.Count == 0 ? "" : today[0].From.ToString(AdeeboMeter.Draw.Loc(today[0].From.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm"), CultureInfo.CurrentCulture);
            string drops = today.Count == 0 ? NoDrops() : today.Count == 1 ? f1("1 drop today (last at {0})", last) : L.T("{0} drops today (last at {1})").Replace("{0}", today.Count.ToString(CultureInfo.CurrentCulture)).Replace("{1}", L.Iso(last));
            string word = today.Count >= 3 || net > 150 || jit > 40 ? "Stormy" : today.Count > 0 || net > 60 || jit > 15 ? "Choppy" : "Calm";
            return L.T(word) + ": " + f1("{0} ms to the internet", net.ToString("0", CultureInfo.CurrentCulture)) + (double.IsNaN(jit) ? "" : ", " + f1("wobbling {0} ms", jit.ToString("0", CultureInfo.CurrentCulture))) + ", " + drops + ".";
        }
    }
}
