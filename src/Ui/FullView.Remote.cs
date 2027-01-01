// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        // ---------- the phone remote's side of the Toolbox
        // The rule for what a phone may start: anything that only reads or measures. Kept on the PC: whatever changes the PC,
        // sends crafted traffic on the network, needs a password or key, works on a local file, or is a hands-on test
        // (screen, keys, sound) that needs someone at the PC.
        // by id: the Toolbox renames its groups for display, so the rule can't lean on group names
        // B1 (review 1.1.6): an allow-list, so a tool added later is never phone-runnable until someone puts it here.
        // Left out on purpose: anything that reads a file on the PC (icmpexplain, chain, certcmds - a path can be \\server\share)
        // or writes one (netsnap's "save"). The deny lists below still apply on top.
        static readonly HashSet<string> RemoteYes = new HashSet<string> {
            "mtu", "mtr", "ret", "owners", "route", "gateway", "v6routers", "rlisten", "discover", "ping6", "overlap", "ip46", "vpn", "proxy", "hosts", "dnsrules",
            "port", "teams", "clock", "ping", "tcpping", "cloud", "dig", "http", "httptime", "doh", "ntp", "mail", "ssh", "stun", "nbname", "allips", "rdpcheck",
            "ldapcheck", "dnscmp", "srvchange", "board", "uptime", "certcal", "mysites", "svcfail", "speedtest", "gamecompare", "join", "dot1x", "certcmp", "tradetape",
            "marketopen", "ispreport", "https", "arp", "hairpin", "roams", "dhcp", "subnet", "stack", "vlsm", "bandwidth", "binhex", "wildcard", "v6split", "bdp",
            "units", "cellular", "wifirate", "linkbudget", "raid", "backup", "ups", "sla", "growth", "datause", "plan", "tdm", "fxconv", "pnl", "possize", "avgcost",
            "compound", "pctback", "tradelat", "comunits", "futures", "perunit", "tickrate", "timeline", "hotel", "inventory", "drivers", "usb", "lag", "winupdate",
            "gpn", "afterstream", "golive", "prematch", "besttime", "tonight", "console", "month", "sixmonths", "rushhour", "wakeup", "capfc", "dltime", "ipv6score",
            "vpnleak", "roast", "therapy", "letter", "bluetooth", "dupip", "winev", "auth", "dc", "gpo", "certs", "fw", "listen", "events", "timesrc", "pressure",
            "disk", "space", "bg", "crash", "leaks", "gpu", "changed", "battery", "pcwhy", "hwmap", "feltslow", "diskspeed", "ramcheck", "gpucheck", "cpuheld", "aiwhy", "netcap",
            "hidden", "laptop",
            /* 19 Dec (T14-4): every tool is decided - these read-only checks and calculators are offered too */
            "dnsrace", "pcsecure", "bsod", "startup", "printer", "mypc", "disklat", "endurance", "usbtree", "edid", "pcie", "handles", "udpmtu", "asexplore",
            "icmpexplain", "jitterbuf", "stream", "manyports", "twamp", "fullspeed", "charger", "woke", "headset" };
        // ...and these stay on the PC: a file path on this PC (dlls, chain, certcmds), environment values that can hold secrets (envvars),
        // a saved snapshot a phone could overwrite (netsnap), a run the PC itself must time (both, measure)
        static readonly HashSet<string> RemoteStaysHere = new HashSet<string> { "camuse", "browserext", /* 1.1.9: which apps used the camera and what is in the browser is nobody else's business */ "dlls", "chain", "certcmds", "envvars", "netsnap", "both", "measure" };
        static readonly HashSet<string> RemoteNoGroups = new HashSet<string> { "snmp", "snmpif", "snmptraffic", "snmpcpu", "snmplldp", "snmpsens", "snmpsnap", "snmpmac", "snmpvlan", "snmppoe", "snmplag", "snmpprn", "snmpups", "snmpwalk", "mibs", "icmpb", "udpsend", "tcpsend", "arpwho", "dhcpopt", "trap", "netflow", "keys", "newkey", "csrmake", "selfsigned", "certmatch", "certlive", "recipients", "encrypt", "decrypt", "certfile", "pfx", "csr", "certconv", "hashf", "b64" };
        static readonly HashSet<string> RemoteNo = new HashSet<string> { "unwanted", "phonevs", "phonedown", "phoneweek", "phconn", "phspeed", "phregions", "phwifisafe", "phvpn", "phstun", "phport", "phsite", "phspam", "phdns", "phfastdns", "phemail", "phstatus", "phwho", "phrdap", "phmac", "sweep", "wol", "syslog", "remote", "tidy", "obs", "friend", "qr", "screentest", "keytest", "soundtest", "dhcpreplay", "rareplay", "eapreplay", "samplelab", "beforeafter", "twopc", "radius", "tacacs", "radiuslab", "httpreq", "shares", "mibs", "snmpwalk", "iperf", "bloat", "dscp" };   /* bug-hunt ML-124: senders (an iperf3 flood, a loaded line, marked packets) stay on the PC - the phone only reads or measures */
        // AM-CG-317/318: boxes a phone may not fill - they change something on the PC (start or stop a watch, delete saved runs)
        // or put heavy load on it (the long disk test writes up to 8 GB). The phone never sees them; the PC always runs them empty.
        static readonly Dictionary<string, int[]> RemoteLocked = new Dictionary<string, int[]> { { "board", new[] { 1 } }, { "gamecompare", new[] { 2 } }, { "diskspeed", new[] { 1 } }, { "inventory", new[] { 0, 1 } } };
        static bool Locked(string id, int i) { int[] l; return RemoteLocked.TryGetValue(id, out l) && l.Contains(i); }
        static readonly HashSet<string> RemoteHeavy = new HashSet<string> { "mypc", "disklat", "dnsrace", "twamp", "speedtest", "bloat", "mtr", "iperf", "diskspeed", "ramcheck", "cpuheld", "checkup", "gamecompare", "hidden", "pcwhy" };
        bool RemoteOk(Tool t)
        {
            if (t == null || !RemoteYes.Contains(t.Id) || PersonOnly.Contains(t.Id) || RemoteNoGroups.Contains(t.Id) || RemoteNo.Contains(t.Id) || LabGate.Contains(t.Id) || SenderGate.Contains(t.Id)) return false;
            if (t.Inputs.Any(SecretInput)) return false;
            return t.Do != null || t.Id == "mtu";
        }
        // the self-test: a tool nobody decided about (in no list) is drift, not a choice
        internal List<string> RemoteUndecided() { return Tools2().Select(t => t.Id).Where(id => !RemoteYes.Contains(id) && !RemoteNo.Contains(id) && !RemoteNoGroups.Contains(id) && !RemoteStaysHere.Contains(id) && !LabGate.Contains(id) && !SenderGate.Contains(id)).ToList(); }
        internal bool RemoteAllowed(string id) { return id == "checkup" || id == "feltslow" || RemoteOk(Tools2().FirstOrDefault(z => z.Id == id)); }

        // the list the phone shows: group, title, and each box's own label, hint and default (AM-CG-290/293/295/300)
        // in parts of at most 24 KB each, so a long (or translated) list never runs past the relay's message size
        internal List<string> RemoteCatalog()
        {
            var parts = new List<string>(); var sb = new StringBuilder(); bool first = true;
            foreach (var t in Tools2().Where(RemoteOk))
            {
                if (sb.Length > 24000) { parts.Add("{\"t\":\"cat\",\"tools\":[" + sb + "]}"); sb.Clear(); first = true; }
                if (!first) sb.Append(','); first = false;
                sb.Append("{\"id\":\"").Append(t.Id).Append("\",\"g\":\"").Append(RJs(L.T(GroupTitle(t.Group)))).Append("\",\"t\":\"").Append(RJs(L.T(t.Title))).Append("\",\"h\":").Append(RemoteHeavy.Contains(t.Id) ? 1 : 0).Append(",\"in\":[");
                for (int i = 0; i < t.Inputs.Length; i++)
                {
                    string inp = t.Inputs[i]; int dash = inp.IndexOf(" - ", StringComparison.Ordinal);
                    string lab = dash > 0 ? inp.Substring(0, dash) : inp, cue = dash > 0 ? inp.Substring(dash + 3) : "";
                    if (Locked(t.Id, i)) continue;
                    if (sb[sb.Length - 1] != '[') sb.Append(',');
                    sb.Append("[\"").Append(RJs(L.T(lab))).Append("\",\"").Append(RJs(L.T(cue))).Append("\",\"").Append(RJs(RemoteDefault(t.Id, i))).Append("\"]");
                }
                sb.Append("]}");
            }
            parts.Add("{\"t\":\"cat\",\"tools\":[" + sb + "],\"last\":1}");
            return parts;
        }
        // 5 Dec (AI assistants): the same checks the phone may run, for an assistant - id, group, title, heavy, and each box
        // (label, hint, the default). The same gate (RemoteOk) decides; locked boxes are left out, as for the phone.
        internal List<object> McpCatalog()
        {
            var list = new List<object>();
            foreach (var t in Tools2().Where(t0 => RemoteOk(t0) && !McpPhoneOnly(t0.Id)))
            {
                var ins = new List<object>();
                for (int i = 0; i < t.Inputs.Length; i++)
                {
                    if (Locked(t.Id, i)) continue;
                    string inp = t.Inputs[i]; int dash = inp.IndexOf(" - ", StringComparison.Ordinal);
                    ins.Add(new Dictionary<string, object> { { "label", dash > 0 ? inp.Substring(0, dash) : inp }, { "hint", dash > 0 ? inp.Substring(dash + 3) : "" }, { "default", RemoteDefault(t.Id, i) }, { "needed", i == 0 && RemoteDefault(t.Id, i) == "" && ToolNeeds(t) } });
                }
                /* 21 Dec (MCP audit): when to use it and what it returns, and what it changes - an assistant picked by title alone */
                string ch = ToolChanges(t.Id) ?? "none", chw = ToolChangesWhen(t.Id);
                list.Add(new Dictionary<string, object> { { "id", t.Id }, { "group", GroupTitle(t.Group) }, { "title", t.Title }, { "what", ToolWhat(t.Id, t.Title, t.Group) }, { "changes", ch + (chw != "" ? " (" + chw + ")" : "") }, { "heavy", RemoteHeavy.Contains(t.Id) }, { "inputs", ins } });
            }
            return list;
        }
        // the Terminal's rule and an assistant's: the first box must be filled unless it says optional or empty
        static bool ToolNeeds(Tool t) { return t.Inputs.Length > 0 && t.Inputs[0] != "" && t.Inputs[0].IndexOf("optional", StringComparison.OrdinalIgnoreCase) < 0 && t.Inputs[0].IndexOf("empty", StringComparison.OrdinalIgnoreCase) < 0; }
        internal static bool McpHeavy(string id) { return RemoteHeavy.Contains(id); }
        // the phone's own flows (it walks the person through them): offered to the phone, never to an assistant's run_check -
        // so list_checks doesn't list them either (21 Dec MCP audit: feltslow was listed, then refused)
        internal static bool McpPhoneOnly(string id) { return id == "checkup" || id == "feltslow"; }
        // self-test (MCP audit 21 Dec): every Toolbox tool offered to the phone and assistants (RemoteYes) is a real tool and reaches
        // an assistant through list_checks / run_check - unless a deny list keeps it on the PC on purpose - and each one in the
        // catalog says what it does in a sentence
        internal List<string> McpReachCheck()
        {
            var bad = new List<string>(); var cat = McpCatalog().Cast<Dictionary<string, object>>().ToList();
            foreach (var id in RemoteYes)
            {
                var t = Tools2().FirstOrDefault(z => z.Id == id); if (t == null) { bad.Add(id + ": in RemoteYes but no such tool"); continue; }
                bool held = McpPhoneOnly(id) || PersonOnly.Contains(id) || RemoteNoGroups.Contains(id) || RemoteNo.Contains(id) || LabGate.Contains(id) || SenderGate.Contains(id) || t.Inputs.Any(SecretInput);
                if (!held && !cat.Any(c => (string)c["id"] == id)) bad.Add(id + ": offered to assistants (RemoteYes) but not in list_checks");
            }
            foreach (var c in cat) { var w = c["what"] as string ?? ""; if (w.Length < 40) bad.Add(c["id"] + ": list_checks says too little: " + w); }
            return bad;
        }
        static string RJs(string s)
        {
            var b = new StringBuilder();
            foreach (char ch in s ?? "") { if (ch == '"' || ch == '\\') b.Append('\\').Append(ch); else if (ch < 0x20) b.Append(' '); else b.Append(ch); }
            return b.ToString();
        }
        static string GroupTitle(string g) { g = g ?? ""; return g.Length > 1   /* L-230 */ ? g.Substring(0, 1) + g.Substring(1).ToLowerInvariant() : g; }
        // the same starting values the desktop fills in
        string RemoteDefault(string id, int i)
        {
            string gw; lock (M.L) gw = M.Gateway;
            switch (id)
            {
                case "ping": return i == 0 ? (gw != "" ? "@gw" : "1.1.1.1") :   /* AM-CG-365: "your router" is looked up when it runs */
                     i == 1 ? "50" : i == 2 ? "200" : "";
                case "mtr": return i == 1 ? "1" : "";
                case "dig": return i == 1 ? "A" : "";
                case "tcpping": return i == 1 ? "20" : "";
                case "httptime": return i == 1 ? "5" : "";
                case "ntp": return i == 0 ? "time.windows.com" : "";
                default: return "";
            }
        }

        // a check started from the phone: runs here off the UI thread (this view is never shown). done(title, rows, hops):
        // hops are the path (MTR, MTU) as number, address, ms, detail, level - drawn on the phone like on the PC
        static readonly System.Threading.SemaphoreSlim remoteGate = new System.Threading.SemaphoreSlim(1, 1);
        internal void RemoteRun(string id, string[] input, Toolkit.Run run, Action<string, List<string[]>, List<string[]>> done)
        {
            var t = Tools2().FirstOrDefault(z => z.Id == id);
            if (!RemoteOk(t)) { done(id, new List<string[]> { NotRun("Not available", "this check runs on the PC only") }, null); return; }
            // the phone sends only the boxes it was shown (locked ones are left out), so map them back by position
            var a = new string[t.Inputs.Length]; int k = 0; for (int i = 0; i < a.Length; i++) a[i] = Locked(id, i) ? "" : k < input.Length ? (input[k++] ?? "").Trim() : "";
            string gwNow; lock (M.L) gwNow = M.Gateway;
            for (int i = 0; i < a.Length; i++) { if (a[i] == "@broker") a[i] = Cfg.TradeHost; else if (a[i] == "@gw") a[i] = gwNow != "" ? gwNow : "1.1.1.1"; }   /* AM-CG-289: "your broker" without the phone knowing its address */
            if (id == "mtr" && a.Length > 1) { int m; a[1] = int.TryParse(a[1], out m) && m >= 1 && m <= 5 ? m.ToString(CultureInfo.InvariantCulture) : "1"; }   /* at most 5 minutes from the phone */
            Task.Factory.StartNew(() =>
            {
                List<string[]> res; List<string[]> hops = null;
                if (!remoteGate.Wait(TimeSpan.FromMinutes(7))) { done(L.T(t.Title), new List<string[]> { NotRun("Didn't start", "another check from the phone or an assistant is still running - try again in a few minutes") }, null); return; }   /* 21 Dec: a timeout everywhere (the longest check, an MTR, is 5 minutes) */
                try
                {
                    List<string[]> mh = null; if (id == "mtu") { res = Toolkit.Guarded(r0 => RemoteMtu(a.Length > 0 ? a[0] : "", r0, out mh), run, 400); hops = mh; }   /* 21 Dec: a timeout everywhere - a stuck check never holds the gate for later ones */
                    else
                    {
                        res = Toolkit.Guarded(r0 => t.Do(a, r0), run, 400) ?? new List<string[]>();
                        if (!run.Stop) RememberTool(t, a, res);   /* T19-1: a phone or assistant run is kept too */
                        if (id == "mtr" && mtrHops != null) { var mrh = mtrHops.ToList(); var ml = HopLvs(mrh); hops = mrh.Select((h, hi) => { double loss = h.Sent > 0 ? 100.0 * h.Lost / h.Sent : 0, avg = h.Sent - h.Lost > 0 ? h.Sum / (h.Sent - h.Lost) : double.NaN; return new[] { h.N.ToString(CultureInfo.InvariantCulture), h.Ip == "" ? "no answer" : h.Ip, double.IsNaN(avg) ? "" : Math.Round(avg).ToString(CultureInfo.InvariantCulture), h.Ip == "" ? "" : Math.Round(loss).ToString(CultureInfo.InvariantCulture) + "% lost", ml[hi].ToString(CultureInfo.InvariantCulture) }; }).ToList(); }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; res = new List<string[]> { NotRun("Didn't finish", e.Message) }; }
                finally { remoteGate.Release(); }
                done(L.T(t.Title), res.Where(o => o != null && !IsSecretRow(o)).ToList(), hops);
            }, TaskCreationOptions.LongRunning);
        }
        // whole: the last hop that answers was measured too - stopped early, a full size so far says nothing about the rest
        internal static string[] MtuSaid(int min, bool whole, bool hole = false)
        {
            if (min < 0) return NotRun("Biggest packet all the way", "not measured");
            if (min < 1500 || hole) return R4(MtuLv(min, hole).ToString(CultureInfo.InvariantCulture), "Biggest packet all the way", min + " bytes - " + PathTools.Kind(min), "Something on the way wraps your packets (a VPN, PPPoE or a tunnel).");
            return whole ? R4("0", "Biggest packet all the way", min + " bytes - full size", "") : NotRun("Biggest packet all the way", min + " bytes as far as it was measured - the last stretch wasn't");
        }
        // MTU per hop without the desktop's two-step screen (AM-CG-292): trace, then the biggest packet at every hop
        List<string[]> RemoteMtu(string target, Toolkit.Run run, out List<string[]> hopsOut)
        {
            hopsOut = null; var rows = new List<string[]>();
            if (target == "") { rows.Add(NotRun("Destination", "type a site or address")); return rows; }
            var dst = Icmp.Resolve4(target); if (dst == null) { rows.Add(NotRun("Destination", "couldn't find " + target)); return rows; }
            run.Status = L.T("Tracing..."); var hops = PathTools.Trace(dst, 30, () => run.Stop); if (hops == null || hops.Count == 0) { rows.Add(NotRun("Path", "no route found")); return rows; }
            int local; lock (M.L) local = M.PrimaryMtu; if (local < 576) local = 1500;
            foreach (var h in hops.Where(z => z.Ip != ""))
            {
                if (run.Stop || DateTime.UtcNow > run.Deadline) break;
                int hi = hops.Where(x => x.N < h.N && x.Mtu > 0).Select(x => x.Mtu).DefaultIfEmpty(Math.Min(9216, local)).Min();
                try { PathTools.MtuAt(dst, h, hi); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("mtu: " + e.Message); }
            }
            int min = hops.Where(z => z.Mtu > 0).Select(z => z.Mtu).DefaultIfEmpty(-1).Min();
            var far = hops.LastOrDefault(z => z.Ip != ""); rows.Add(MtuSaid(min, far != null && far.Mtu > 0, hops.Any(z => z.BlackHole)));
            int prev = Math.Min(9216, local);
            hopsOut = hops.Select(h => { bool drop = h.Mtu > 0 && h.Mtu < prev; if (h.Mtu > 0) prev = h.Mtu; return new[] { h.N.ToString(CultureInfo.InvariantCulture), h.Ip == "" ? "no answer" : h.Ip, "", h.Mtu > 0 ? h.Mtu + " bytes" + (drop ? " - drops here" : "") : h.Ip == "" ? "" : "not measured", h.Ip == "" ? "-1" : MtuLv(h.Mtu, h.BlackHole).ToString(CultureInfo.InvariantCulture) }; }).ToList();
            return rows;
        }
        // nothing was measured: level 3 with the "u" mark, so neither the phone nor an assistant reads it as a problem found (1 Jan 2027)
        internal static string[] NotRun(string name, string why) { return new[] { "3", name, why, "", "u" }; }
        static string[] R4(string a, string b, string c, string d) { return new[] { a, b, c, d }; }

        // the full checkup, the same one the Guide runs, without opening anything on the PC
        internal static void RemoteCheckup(Monitor m, Action<string, List<string[]>, List<string[]>> done)
        {
            Task.Factory.StartNew(() =>
            {
                var r = new GuideRun(); var rows = new List<string[]>();
                try
                {
                    Investigate.Run("full", m, r, () => { });
                    rows.Add(R4(r.Lv < 0 ? "3" : r.Lv.ToString(CultureInfo.InvariantCulture), "Verdict", r.Finding, r.Next.FirstOrDefault() ?? ""));
                    rows.Add(R4("-1", "What was checked", "", ""));
                    lock (r.Observed) foreach (var o in r.Observed.Take(60)) rows.Add(R4(o.Length > 1 ? o[1] : "3", o.Length > 2 ? o[2] : "", o.Length > 3 ? Reach.HideSecrets(o[3]) : "", ""));   /* L-21: these rows carry no "k" marker, so anything named like a secret is hidden here */
                    if (r.Next.Count > 1) { rows.Add(R4("-1", "Next steps", "", "")); foreach (var n in r.Next.Take(6)) rows.Add(R4("3", "Next", n, "")); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; rows.Add(NotRun("Didn't finish", e.Message)); }
                done(r.Title != "" ? r.Title : "Full checkup", rows, null);
            }, TaskCreationOptions.LongRunning);
        }
    }
}
