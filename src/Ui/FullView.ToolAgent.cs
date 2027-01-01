// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // What an agent needs to know about each Toolbox tool and Terminal command before it runs one (21 Dec, the agent audit), kept
    // beside the tools so the headless engine (AppDoor's shell, Ask's planner) reads one registry:
    //   ToolChanges   - what running it changes: none, new_file (writes a file), setting (AdeeboMeter's own list or watch),
    //                   system (Windows: a key in your certificate store) or network (changes something on another device or
    //                   server: wakes a PC, writes a log line, an HTTP method that may change, a command over SSH)
    //   ChangesWhen   - for a tool that changes only with some inputs, which
    //   PersonOnly    - tools that need a person at the PC (look at the screen, press keys, listen) - never an agent's ability
    //   ToolWhat      - when to use it and what it returns, made from its own words, the question it sits under and its example rows
    //   InputChoices  - an input's choices, read from its hint ("A, AAAA, MX or TXT", "files (default), server or client")
    //   ShCmdNeeds    - the app's own Terminal commands that change something, with their needs
    // A tool in no list fails the self-test (ChangesUndecided), like a tool nobody decided for the phone (RemoteUndecided).
    sealed partial class FullView
    {
        static readonly Dictionary<string, string> ChangesOf = new Dictionary<string, string>
        {
            { "newkey", "system" },
            { "selfsigned", "system" },
            { "csrmake", "system" },
            { "encrypt", "new_file" },
            { "decrypt", "new_file" },
            { "certconv", "new_file" },
            { "friend", "new_file" },
            { "netsnap", "new_file" },
            { "ispreport", "new_file" },
            { "srvchange", "new_file" },
            { "diskspeed", "new_file" },
            { "gamecompare", "new_file" },
            { "board", "setting" },
            { "inventory", "setting" },
            { "recipients", "setting" },
            { "wol", "network" },
            { "syslog", "network" },
            { "trap", "network" },
            { "httpreq", "network" },
            { "remote", "network" }
        };
        static readonly HashSet<string> ChangesNone = new HashSet<string>
        {
            "mtu", "udpmtu", "mtr", "ret", "asexplore", "owners", "route", "gateway", "v6routers", "rlisten", "discover", "ping6", "overlap", "ip46",
            "vpn", "proxy", "hosts", "dnsrules", "port", "teams", "clock", "iperf", "bloat", "ping", "dscp", "tcpping", "twamp", "cloud", "dig",
            "http", "httptime", "doh", "ntp", "mail", "ssh", "snmp", "snmpif", "snmptraffic", "snmpcpu", "snmplldp", "snmpsens", "snmpsnap",
            "snmpmac", "snmpvlan", "snmppoe", "snmplag", "snmpprn", "snmpups", "snmpwalk", "mibs", "icmpb", "udpsend", "tcpsend", "arpwho",
            "dhcpopt", "netflow", "stun", "nbname", "phonevs", "phonedown", "phoneweek", "phconn", "phspeed", "phregions", "phwifisafe", "phvpn",
            "phstun", "phport", "phsite", "phspam", "phdns", "phfastdns", "phemail", "phstatus", "phwho", "phrdap", "phmac", "manyports", "allips",
            "rdpcheck", "ldapcheck", "dnscmp", "beforeafter", "twopc", "uptime", "certcal", "mysites", "shares", "svcfail", "speedtest", "join",
            "dot1x", "dhcpreplay", "rareplay", "eapreplay", "icmpexplain", "certcmp", "radiuslab", "smtppath", "samplelab", "tradetape",
            "marketopen", "tidy", "unwanted", "keys", "certmatch", "certlive", "certfile", "chain", "https", "pfx", "csr", "hashf", "b64",
            "certcmds", "radius", "tacacs", "arp", "hairpin", "sweep", "roams", "dhcp", "subnet", "stack", "vlsm", "bandwidth", "binhex", "wildcard",
            "v6split", "bdp", "units", "cellular", "wifirate", "linkbudget", "raid", "backup", "ups", "sla", "growth", "stream", "datause", "plan",
            "tdm", "jitterbuf", "fxconv", "pnl", "possize", "avgcost", "compound", "pctback", "tradelat", "comunits", "futures", "perunit",
            "tickrate", "timeline", "hotel", "dnsrace", "drivers", "mypc", "pcsecure", "usb", "lag", "winupdate", "gpn", "afterstream", "obs",
            "golive", "prematch", "besttime", "tonight", "console", "month", "sixmonths", "rushhour", "wakeup", "capfc", "dltime", "ipv6score",
            "vpnleak", "qr", "roast", "therapy", "letter", "bluetooth", "fullspeed", "charger", "woke", "headset", "camuse", "browserext", "dupip",
            "winev", "auth", "dc", "gpo", "certs", "fw", "listen", "events", "timesrc", "pressure", "disk", "space", "bg", "crash", "leaks", "gpu",
            "changed", "battery", "startup", "bsod", "printer", "pcwhy", "hwmap", "feltslow", "ramcheck", "gpucheck", "cpuheld", "aiwhy", "netcap", "hidden",
            "laptop", "screentest", "keytest", "soundtest", "dlls", "handles", "envvars", "usbtree", "pcie", "endurance", "disklat", "edid"
        };
        static readonly Dictionary<string, string> ChangesWhen = new Dictionary<string, string>
        {
            { "netsnap", "only when Action is save (keeps a new snapshot)" }, { "board", "only with Keep watching (starts a watch; off stops it)" },
            { "inventory", "only with a label or a watch (-name stops it)" }, { "diskspeed", "only the long test (writes up to 8 GB, deleted after)" },
            { "gamecompare", "naming a run keeps it; clear deletes the game's runs" }, { "recipients", "only when you give their key (adds a recipient)" },
            { "csrmake", "makes a new key in your certificate store when the key's name is new" }, { "httpreq", "only POST, PUT, PATCH or DELETE" },
            { "ispreport", "writes the report and its CSV" }, { "srvchange", "keeps the server's state for the next compare" }
        };
        static readonly HashSet<string> PersonOnly = new HashSet<string> { "keytest", "screentest", "soundtest" };   /* a person looks, presses or listens */
        internal static string ToolChanges(string id) { string v; return ChangesOf.TryGetValue(id, out v) ? v : ChangesNone.Contains(id) ? "none" : null; }
        internal static string ToolChangesWhen(string id) { string v; return ChangesWhen.TryGetValue(id, out v) ? v : ""; }
        internal static bool ToolPersonOnly(string id) { return PersonOnly.Contains(id); }
        internal List<string> ChangesUndecided() { return Tools2().Select(t => t.Id).Where(id => ToolChanges(id) == null).ToList(); }

        // when to use a tool and what it gives back, from its own words (knowledge: tb.<id>), the question it is listed under and
        // the fields of its example rows (knowledge/examples.txt) - never just its title
        internal static string ToolWhat(string id, string title, string group)
        {
            var te = Explain.Term("tb." + id); string what = te != null && !string.IsNullOrEmpty(te.What) ? te.What : te != null && !string.IsNullOrEmpty(te.Tag) ? te.Tag : title;
            what = what.Trim(); if (what != "" && !what.EndsWith(".", StringComparison.Ordinal)) what += ".";
            string q = (group ?? "").Trim(); if (q != "") q = " Use it for: " + q.Substring(0, 1) + q.Substring(1).ToLowerInvariant().TrimEnd('?', ' ') + ".";
            var ex = Examples.Get(id); var fields = ex == null ? new List<string>() : ex.Rows.Where(r => r.Length > 1 && r[0] != "-1" && r[1] != "").Select(r => r[1]).Distinct().Take(8).ToList();
            string back = fields.Count > 0 ? " Returns rows (level, name, value, advice): " + string.Join(", ", fields) + "." : " Returns rows: level (0 fine, 1 worth a look, 2 problem, 3 information or not known), name, value, advice.";
            return what + q + back;
        }
        // an input's choices from its hint: "Type - A, AAAA, MX or TXT" -> A, AAAA, MX, TXT; "files (default), server or client" ->
        // files, server, client. Only a hint that is a plain list of short words is read; an example ("e.g. ...") never is.
        internal static List<string> InputChoices(string inp)
        {
            var none = new List<string>(); int dash = (inp ?? "").IndexOf(" - ", StringComparison.Ordinal); if (dash < 0) return none;
            string h = inp.Substring(dash + 3).Trim(); if (h.StartsWith("e.g.", StringComparison.OrdinalIgnoreCase) || h.Contains("e.g.")) return none;
            h = Regex.Replace(h, @"\s*\([^)]*\)", ""); int colon = h.IndexOf(':'); if (colon >= 0) return none;
            var parts = Regex.Split(h, @",\s*|\s+or\s+").Select(p => p.Trim()).Where(p => p != "").ToList();
            if (parts.Count < 2 || parts.Count > 20 || parts.Any(p => p.Length > 24 || p.Split(' ').Length > 3)) return none;
            return parts;
        }
        // the app's own Terminal commands an agent may call that change something or need a person: "act" asks the person first
        internal static readonly Dictionary<string, string> ShCmdNeeds = new Dictionary<string, string>
        {
            { "capture start", "act" }, { "capture stop", "act" }, { "capture summary", "look" }, { "capture", "look" },
            { "replay", "look" }, { "worldoutages", "look" }, { "am catalog", "look" }, { "am capabilities", "look" }
        };
    }
}
