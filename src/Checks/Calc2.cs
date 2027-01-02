// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // Calculators, 1.1.5 (PLAN 11.12): our own arithmetic from public formulas (3GPP TS 38.306 for NR, IEEE 802.11
    // subcarrier counts, Friis free-space loss, the usual RAID / SLA / bit-rate maths). Nothing is sent, nothing is read
    // from the PC. Every answer says what it means in one line; the formula sits in the advice for Details.
    static partial class Calc
    {
        /* First, Nums and Num1 - the strict number readers - live in Calc.cs beside Parse2 */
        static List<string[]> Need(string box, string what) { return new List<string[]> { R(2, box, what, "", "u") }; }
        static string Said(string t) { t = (t ?? "").Trim(); return "\"" + (t.Length > 40 ? t.Substring(0, 40) + "..." : t) + "\""; }
        // every calculator's boxes come through here: any script's digits as 0-9 (the parsers are invariant), and a pasted page is refused before a pattern reads it
        internal const int BoxMax = 2000;
        /* a number with one mark and three digits after it means two things: "5.000" is 5000 in Berlin and 5 in Boston, "1,500" is 1500 or one and a half.
           One rule for every calculator, box by box: n a number (the dot is asked about; the comma is thousands, and the answer says so), p a price - three decimals
           are normal there (3.125), so it is taken as typed and the answer says so, only .000 is asked about - % a percentage (no thousands: a dot is a decimal, a comma is asked about),
           s an uptime (as %, and "99,999" can only be 99.999 - said - unless it is a time), h hours a day (up to 24, so always decimals; minutes are asked about),
           l a box of two numbers, x not a number (or, for lists, read by the calculator itself) */
        internal static readonly Dictionary<string, string> Boxes = new Dictionary<string, string> {
            { "stack", "-:x|MTU:n|Data size:n" }, { "wildcard", "-:x" }, { "v6split", "-:x|-:x" },
            { "binhex number", "-:x" }, { "vlsm", "-:x|-:x" }, { "units", "Value:n" },
            { "bdp", "Link speed:n|Round trip:n|Window:n" }, { "bandwidth", "Size:n|Speed:n|Time:n" }, { "cellular", "-:x|Bandwidth:n|-:x|Subcarrier spacing:n" },
            { "wifirate", "-:x|Channel width:n|Streams:n" }, { "linkbudget", "Transmit power:n|Antenna gains:l|Distance and frequency:n|Receiver sensitivity:n" }, { "raid", "-:x|Disks:n|Disk size:n" },
            { "backup", "Data:n|Link:n|Daily change:n" }, { "ups", "Battery:n|Load:n|Efficiency:%" }, { "sla", "Uptime:s" },
            { "growth", "Storage now:n|Growth:n|Capacity:n" }, { "stream", "-:x|-:x|Your upload:n" }, { "datause", "Video:h|Calls:h|Games:h" },
            { "plan", "Plan download:n|Plan upload:n|-:x" }, { "tdm", "-:x|Timeslots:n" }, { "jitterbuf", "Delay variation:l|Packet time:n|-:x" },
            { "fxconv", "Amount:n|-:x|-:x|Markup:%" }, { "pnl", "Buy price:p|Sell price:p|Shares:n|Fees:n" }, { "possize", "Account:n|Risk:%|Entry price:p|Stop price:p" },
            { "avgcost", "-:x|-:x" }, { "compound compoundcalc", "Start with:n|Add each month:n|Rate:%|Years:n" }, { "pctback", "Change:%" },
            { "tradelat", "Round trip:n|Price:p|Volatility:%" }, { "comunits comconv", "Amount:n|-:x|-:x" }, { "futures futurescalc", "-:x|Price:p|Contracts:n|Move:%" },
            { "perunit", "Price:p|-:x|-:x|-:x" }, { "tickrate", "Tick rate:n|Ping:n|Interpolation:n" } };
        /* every calculator by its name, as the Toolbox runs it: for Ask, which fills the boxes from a sentence, and for the self-test */
        internal static readonly Dictionary<string, Func<string[], List<string[]>>> Sums = new Dictionary<string, Func<string[], List<string[]>>> {
            { "stack", a => Calc.Stack(a[0], a[1], a[2]) }, { "vlsm", a => Calc.Vlsm(a[0], a[1]) }, { "bandwidth", a => Calc.Bandwidth(a[0], a[1], a[2]) }, { "binhex", a => Calc.Number(a[0]) }, { "wildcard", a => Calc.Wildcard(a[0]) }, { "v6split", a => Calc.V6Split(a[0], a[1]) },
            { "bdp", a => Calc.Bdp(a[0], a[1], a[2]) }, { "units", a => Calc.Units(a[0]) }, { "cellular", a => Calc.Cellular(a[0], a[1], a[2], a[3]) }, { "wifirate", a => Calc.WifiRate(a[0], a[1], a[2]) }, { "linkbudget", a => Calc.LinkBudget(a[0], a[1], a[2], a[3]) }, { "raid", a => Calc.Raid(a[0], a[1], a[2]) },
            { "backup", a => Calc.Backup(a[0], a[1], a[2]) }, { "ups", a => Calc.Ups(a[0], a[1], a[2]) }, { "sla", a => Calc.Sla(a[0]) }, { "growth", a => Calc.Growth(a[0], a[1], a[2]) }, { "stream", a => Calc.Stream(a[0], a[1], a[2]) }, { "datause", a => Calc.DataUse(a[0], a[1], a[2]) }, { "plan", a => Calc.Plan(a[0], a[1], a[2]) },
            { "tdm", a => Calc.Tdm(a[0], a[1]) }, { "jitterbuf", a => Calc.JitterBuf(a[0], a[1], a[2]) }, { "pnl", a => Calc.Pnl(a[0], a[1], a[2], a[3]) }, { "possize", a => Calc.PosSize(a[0], a[1], a[2], a[3]) }, { "avgcost", a => Calc.AvgCost(a[0], a[1]) }, { "compound", a => Calc.CompoundCalc(a[0], a[1], a[2], a[3]) },
            { "pctback", a => Calc.PctBack(a[0]) }, { "tradelat", a => Calc.TradeLat(a[0], a[1], a[2]) }, { "comunits", a => Calc.ComConv(a[0], a[1], a[2]) }, { "futures", a => Calc.FuturesCalc(a[0], a[1], a[2], a[3]) }, { "perunit", a => Calc.PerUnit(a[0], a[1], a[2], a[3]) }, { "tickrate", a => Calc.TickRate(a[0], a[1], a[2]) } };
        static readonly Regex Three = new Regex(@"(^|[^0-9.,A-Za-z])([1-9][0-9]{0,2})([.,])([0-9]{3})(?![0-9]|[.,][0-9]|[eE][+-]?[0-9])(\s*%|\s*(?:ghz|km|mi)(?![a-z]))?", RegexOptions.IgnoreCase);
        static string Unsure(char kind, string t, List<string> notes)   /* null: nothing in doubt */
        {
            if (kind == 'x') return null;
            if (kind == 's' && Regex.IsMatch(t, @"^\s*[0-9.,]+\s*%?\s*$")) { var c = Regex.Match(t, "([1-9][0-9]?),([0-9]{3})(?![0-9.,])"); if (c.Success) notes.Add("\"" + c.Value + "\" as " + (c.Groups[1].Value + "." + c.Groups[2].Value).TrimEnd('0').TrimEnd('.')); return null; }
            if (Regex.IsMatch(t, @"^\s*[.,][0-9]")) return "\"" + MClip(t.Trim()) + "\" isn't a number I can read - type e.g. 0.5 or 20";
            var pow = Regex.Match(t, "[0-9][0-9.,]*[eE][+-]?[0-9]+"); if (pow.Success) return "\"" + MClip(pow.Value) + "\" - type the number in full, e.g. 1000";
            foreach (Match m in Three.Matches(t))
            {
                if (Regex.IsMatch(t.Substring(0, m.Index), "[0-9]$") && m.Groups[1].Value.Trim() == "" && m.Groups[1].Length > 0) continue;   /* the tail of "1 234,500" */
                string a = m.Groups[2].Value, b = m.Groups[4].Value, unit = m.Groups[5].Value.Trim().ToLowerInvariant(), typed = a + m.Groups[3].Value + b; bool dot = m.Groups[3].Value == ".", pct = unit == "%" || kind == '%';
                string dec = (a + "." + b).TrimEnd('0').TrimEnd('.');
                if (unit == "ghz" || dot && pct || kind == 'h' && !Regex.IsMatch(t.Substring(m.Index + m.Length), @"^\s*m", RegexOptions.IgnoreCase)) continue;
                if (dot && kind == 'p' && b != "000") { notes.Add("\"" + typed + "\" as " + dec + ", not " + a + b); continue; }
                if (!dot && !pct && unit == "" && kind != 'h') { notes.Add("\"" + typed + "\" as " + a + b + ", not " + dec); continue; }
                string u = pct ? "%" : ""; return "\"" + typed + (unit == "%" ? "%" : "") + "\" could be " + a + b + u + " or " + dec + u + " - type " + a + b + u + " or " + (!pct && dec.EndsWith(b, StringComparison.Ordinal) ? dec + "0" : dec) + u;   /* four decimals can't be thousands */
            }
            return null;
        }
        static void ReadAs(List<string[]> rows, List<string> notes) { if (notes.Count > 0 && rows != null && !(rows.Count == 1 && rows[0][0] == "2")) rows.Add(R(3, "Read as", string.Join(" · ", notes.Distinct()), "", "i")); }
        // groupings only thousands can have: India and Bangladesh's 1,00,000 and Switzerland's 1'000
        static string Grouped(string t) { return Regex.Replace(t, @"(^|[^0-9.,'’])([1-9][0-9]?(?:,[0-9]{2})+,[0-9]{3}|[1-9][0-9]{0,2}(?:['’][0-9]{3})+)(?![0-9]|[,'’][0-9])", m => m.Groups[1].Value + Regex.Replace(m.Groups[2].Value, "[,'’]", "")); }
        // the writings with one meaning, whoever types them: 1.234,56 and 1.234.567 (Germany), 1 234,5 and 1 500 (France - said in the answer), 0,125, .5 and "20."
        static string Tidy(char kind, string t, List<string> notes)
        {
            t = Regex.Replace(Grouped(t), "([0-9])[\u00A0\u202F\u2009_](?=[0-9]{3}(?![0-9]))", "$1");
            t = Regex.Replace(t, @"(^|[^0-9.,])([1-9][0-9]{0,2}(?:\.[0-9]{3})+),([0-9]+)(?![0-9.,])", m => m.Groups[1].Value + m.Groups[2].Value.Replace(".", "") + "." + m.Groups[3].Value + (m.Groups[3].Length == 3 ? "0" : ""));
            t = Regex.Replace(t, @"(^|[^0-9.,])([1-9][0-9]{0,2}(?:\.[0-9]{3}){2})(?![0-9.,])", m => m.Groups[1].Value + m.Groups[2].Value.Replace(".", ""));
            if (kind != 'l')   /* in a box of two numbers a space or a comma may part them */
            {
                t = Regex.Replace(t, @"(^|[^0-9.,])([1-9][0-9]{0,2}(?: [0-9]{3})+)(?![0-9])", m => { string j = m.Groups[2].Value.Replace(" ", ""); notes.Add("\"" + m.Groups[2].Value + "\" as " + j); return m.Groups[1].Value + j; });
                t = Regex.Replace(t, @"(^|[^0-9.,])0,([0-9]+)(?![0-9.,])", "${1}0.$2");
                t = Regex.Replace(t, @"(^|[^0-9.,])([1-9][0-9]{0,2}(?:,[0-9]{3}){2,})(?![0-9,])", m => m.Groups[1].Value + m.Groups[2].Value.Replace(",", ""));   /* 1,234,567 */
            }
            t = Regex.Replace(t, @"^\s*,([0-9]+)(?![0-9.,])", "0.$1");
            return Regex.Replace(Regex.Replace(t, @"(^|[\s+\-])\.([0-9]+)(?![0-9.,])", "${1}0.$2"), @"([0-9])\.(?=\s|%|$)", "$1");
        }
        internal static List<string[]> Door(string name, string[] a, Func<string[], List<string[]>> f)
        {
            var b = new string[a.Length];
            for (int i = 0; i < a.Length; i++) { if ((a[i] ?? "").Length > BoxMax) return Need("Box " + (i + 1), "too long - up to " + BoxMax + " characters"); b[i] = Digits09(a[i]); }
            string spec; string[] box = Boxes.TryGetValue(name, out spec) || (name = Boxes.Keys.FirstOrDefault(k => (" " + k + " ").Contains(" " + name.ToLowerInvariant() + " "))) != null && Boxes.TryGetValue(name, out spec) ? spec.Split('|') : new string[0]; var notes = new List<string>();
            for (int i = 0; i < b.Length && i < box.Length; i++)
            {
                int c = box[i].LastIndexOf(':'); char kind = box[i][c + 1]; if (kind == 'x') continue;
                b[i] = Tidy(kind, b[i], notes); string why = Unsure(kind, b[i], notes); if (why != null) return Need(box[i].Substring(0, c), why);
            }
            var rows = f(b); ReadAs(rows, notes); return rows;
        }
        internal static string Digits09(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == '\u066B') c[i] = '.'; else if (c[i] == '\u066C') c[i] = ',';   /* Arabic decimal and thousands marks */
                else if (c[i] > 127 && char.GetUnicodeCategory(c[i]) == UnicodeCategory.DecimalDigitNumber) c[i] = (char)('0' + (int)char.GetNumericValue(c[i]));
            }
            return new string(c);
        }
        static bool Finite(params double[] xs) { return xs.All(x => !double.IsNaN(x) && !double.IsInfinity(x)); }   /* never NaN or Infinity in a row */
        // QA 21 Dec BUG-94: the smallest k with 2^k >= n, in exact whole numbers (2,147,483,649 needs 2^32, not 2^31)
        static int Log2Up(string text, double n)
        {
            var m = AnyNum.Match(text ?? ""); string d = m.Success && Regex.IsMatch(m.Value, @"^([0-9]+|[0-9]{1,3}(,[0-9]{3})+)$") ? m.Value.Replace(",", "") : ""; decimal dn;
            if (d.Length > 0 && d.Length <= 28 && decimal.TryParse(d, NumberStyles.None, CultureInfo.InvariantCulture, out dn)) { int k = 0; decimal p2 = 1; while (p2 < dn && k < 93) { p2 *= 2; k++; } if (p2 >= dn) return k; }
            int j = 0; double q2 = 1; while (q2 < n && j < 1100) { q2 *= 2; j++; } return j;
        }
        static string Pct(double v) { string s = F(v, v < 1 ? "0.###" : "0.##"); if (v < 100 && s == "100") s = F(v, "0.#####"); return s + "%"; }   /* round 6: 99.999% never reads as 100% */

        // ---------- wildcard mask: mask <-> prefix <-> wildcard, and what an ACL line with it matches
        public static List<string[]> Wildcard(string text)
        {
            string t = (text ?? "").Trim(); if (t == "") return Need("Mask", "type a mask (255.255.252.0), a prefix (/22) or a wildcard (0.0.3.255)");
            uint mask; int prefix; bool zero = false;
            if (Regex.IsMatch(t, @"^/?\d{1,2}$")) { prefix = int.Parse(t.TrimStart('/'), CultureInfo.InvariantCulture); if (prefix > 32) return Need("Mask", "a prefix is 0 to 32"); mask = prefix == 0 ? 0u : 0xFFFFFFFFu << (32 - prefix); }
            else
            {
                IPAddress ip = V4(t); if (ip == null)   /* four plain numbers: IPAddress.TryParse takes 0.0.255 (as 0.0.0.255) and octal */ return Need("Mask", "type it like 255.255.252.0, /22 or 0.0.3.255");
                var b = ip.GetAddressBytes(); uint v = (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); zero = v == 0;
                bool isWild = (b[0] & 0x80) == 0 && v != 0; if (isWild) v = ~v;   /* 0.0.3.255 is a wildcard; flip it into a mask */
                uint inv = ~v; if ((inv & (inv + 1)) != 0) return new List<string[]> { R(1, "Not contiguous", t + " has gaps - fine in a Cisco ACL wildcard (it matches odd patterns), but it isn't a subnet mask", "Each 0 bit in a wildcard must match; each 1 bit is 'don't care'.", "i") };
                mask = v; prefix = 0; for (uint m2 = mask; m2 != 0; m2 <<= 1) prefix++;
            }
            uint wild = ~mask, ex = 0x0A000000u & mask; long hosts = prefix >= 31 ? (prefix == 31 ? 2 : 1) : (1L << (32 - prefix)) - 2;   /* FRESH-002: the example block on its own boundary */
            var rows = new List<string[]> {
                R(0, "Mask", Dotted(mask), "", "i"), R(0, "Prefix", "/" + prefix, "", "i"), R(0, "Wildcard", Dotted(wild), "What an ACL or OSPF network line wants: the mask turned inside out.", "i"),
                R(3, "Addresses", I(1L << (32 - prefix)) + " in the block · " + I(hosts) + " usable" + (prefix == 31 ? " (point-to-point, RFC 3021)" : ""), "", "i"),
                R(3, "In an ACL", "permit ip " + Dotted(ex) + " " + Dotted(wild) + " any  - matches " + Dotted(ex) + "/" + prefix, "Swap " + Dotted(ex) + " for your block's first address.", "i") };
            if (!zero && Regex.IsMatch(t, @"^255\.255\.255\.255$")) rows.Insert(0, R(1, "Read as", "the /32 mask - one address. As an ACL wildcard, 255.255.255.255 means every address (/0): type /0 for that", "", "i"));   /* bug-hunt ML-105 */
            if (zero) rows.Insert(0, R(1, "Read as", "the /0 mask - every address. As an ACL wildcard, 0.0.0.0 means one exact address (/32): type /32 for that", "", "i"));   /* FRESH-001 */
            return rows;
        }
        static string Dotted(uint v) { return (v >> 24) + "." + ((v >> 16) & 255) + "." + ((v >> 8) & 255) + "." + (v & 255); }

        // ---------- IPv6 prefix split: a /48 into /56s, how many, the first and last ones, /64s in each
        public static List<string[]> V6Split(string prefixText, string intoText)
        {
            // FRESH-004: ::ffff:192.0.2.0/120 too
            var m = Regex.Match((prefixText ?? "").Trim(), @"^([0-9a-fA-F:.]+)/(\d{1,3})$"); IPAddress ip;
            if (!m.Success || !IPAddress.TryParse(m.Groups[1].Value, out ip) || ip.AddressFamily != AddressFamily.InterNetworkV6) return Need("Prefix", "type it like 2001:db8:abcd::/48");
            int p = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); if (p > 128) return Need("Prefix", "a prefix is 0 to 128");
            string it = (intoText ?? "").Trim(); int q;
            if (it.StartsWith("/", StringComparison.Ordinal)) { if (!int.TryParse(it.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out q)) return Need("Split into", "type /56, /64 or a count like 256"); }
            else if (it != "" && (double.IsNaN(First(it)) || First(it) < 2)) return Need("Split into", "type /56, /64 or a count like 256");   /* FRESH-003: only a blank picks the default */
            else { double n = First(it); if (double.IsNaN(n)) { q = p <= 56 ? 64 : Math.Min(128, p + 8); } else { if (!Whole(n)) return Need("Split into", "a whole count, e.g. 256 - or a prefix, /56"); q = p + Log2Up(it, n); } }
            if (q <= p || q > 128) return Need("Split into", "has to be longer than /" + p + " and at most /128");
            int extra = q - p; var b = ip.GetAddressBytes(); var typedB = ip.GetAddressBytes(); ClearFrom(b, p);
            var rows = new List<string[]>();
            rows.Add(R(0, "Pieces", (extra >= 63 ? "2^" + extra : I(1L << extra)) + " × /" + q, "", "i"));
            if (!b.SequenceEqual(typedB)) rows.Add(R(1, "Moved", "what you typed isn't the start of a /" + p + " - the pieces start at its first address", "", "i"));   /* hunters11 lab L-6 */
            if (q <= 64) rows.Add(R(3, "Each one holds", (64 - q >= 63 ? "2^" + (64 - q) : I(1L << (64 - q))) + " LAN-sized /64" + (q == 64 ? "" : "s"), "A /64 is one LAN (SLAAC needs exactly /64).", "i"));
            else rows.Add(R(1, "Smaller than /64", "SLAAC and most LANs need a /64; /" + q + " fits point-to-point links (/127) or loopbacks (/128)", "", "i"));
            int show = (int)Math.Min(4, 1L << Math.Min(extra, 20));
            for (int i = 0; i < show; i++) rows.Add(R(3, i == 0 ? "First" : "Next", new IPAddress(Nth(b, q, i)) + "/" + q, "", "i"));
            if (extra > 2) { var last = (byte[])b.Clone(); for (int bit = p; bit < q; bit++) last[bit / 8] |= (byte)(0x80 >> (bit % 8)); rows.Add(R(3, "Last", new IPAddress(last) + "/" + q, "", "i")); }
            return rows;
        }
        static void ClearFrom(byte[] b, int p) { for (int bit = p; bit < b.Length * 8; bit++) b[bit / 8] &= (byte)~(0x80 >> (bit % 8)); }
        static byte[] Nth(byte[] baseB, int q, long n)
        {
            var b = (byte[])baseB.Clone(); for (int k = 0; k < 62 && n != 0; k++, n >>= 1) if ((n & 1) != 0) { int bit = q - 1 - k; b[bit / 8] |= (byte)(0x80 >> (bit % 8)); }
            return b;
        }

        // ---------- BDP: how much is in flight on a link, and the TCP window it takes to fill it
        public static List<string[]> Bdp(string speedText, string rttText, string winText)
        {
            double bps = Speed(speedText), rtt = Time(rttText); if (!double.IsNaN(rtt) && Regex.IsMatch(rttText ?? "", @"^\s*[0-9.,]+\s*$")) rtt /= 1000;   /* a bare RTT is milliseconds */
            if (double.IsNaN(bps) || bps <= 0) return Need("Link speed", "type e.g. 1 Gbps or 500 Mbps");
            if (double.IsNaN(rtt) || rtt <= 0) return Need("Round trip", "type e.g. 80 ms");
            double bdp = bps * rtt / 8; var rows = new List<string[]>();
            rows.Add(R(0, "In flight", ByteSize(bdp) + " - the window TCP needs to fill " + Bits(bps) + " at " + Dur(rtt), "BDP = speed × round trip ÷ 8.", "i"));
            int scale = 0; while (65535.0 * (1 << scale) < bdp && scale < 14) scale++;
            if (bdp > 65535.0 * (1 << 14)) rows.Add(R(1, "Window scaling", "even the largest shift (14, ×16384) caps one window at about 1.07 GB - less than the " + ByteSize(bdp) + " in flight, so one stream can't fill this link; use several", "", "i"));   /* FRESH-005 */
            else rows.Add(R(3, "Window scaling", scale == 0 ? "not needed - fits in 64 KB" : "shift " + scale + " (×" + (1 << scale) + ") - Windows and Linux do this on their own", "", "i"));
            double win = Size(winText);
            if (!string.IsNullOrWhiteSpace(winText) && (double.IsNaN(win) || win <= 0)) rows.Add(R(1, "Window", "\"" + winText.Trim() + "\" isn't a size - type e.g. 64 KB or 4 MB", "", "i"));   /* bug-hunt L-130: said, not ignored */
            if (!double.IsNaN(win) && win > 0)
            {
                double max = win * 8 / rtt;
                rows.Add(R(max < bps ? 1 : 0, "With a " + ByteSize(win) + " window", "at most " + Bits(Math.Min(max, bps)) + (max < bps ? " - the window, not the link, is the limit" : " - enough to fill the link"), "Throughput ≤ window ÷ round trip.", "i"));   /* FRESH-006 */
            }
            rows.Add(R(3, "One stream, no scaling", "a window of 65,535 bytes: at most " + Bits(65535 * 8 / rtt), "Why old apps and some VPNs crawl on long links.", "i"));
            return rows;
        }

        // ---------- LTE and 5G NR peak throughput (NR: TS 38.306 4.1.2, FR1; LTE: resource blocks × 12 × 14 symbols, ~25% overhead)
        static readonly Dictionary<int, int[]> NrPrb = new Dictionary<int, int[]> {   /* TS 38.101-1 table 5.3.2-1: bandwidth (MHz) -> max PRB for 15 / 30 / 60 kHz */
            { 5, new[] { 25, 11, 0 } }, { 10, new[] { 52, 24, 11 } }, { 15, new[] { 79, 38, 18 } }, { 20, new[] { 106, 51, 24 } }, { 25, new[] { 133, 65, 31 } }, { 30, new[] { 160, 78, 38 } }, { 35, new[] { 188, 92, 44 } },
            { 40, new[] { 216, 106, 51 } }, { 45, new[] { 242, 119, 58 } }, { 50, new[] { 270, 133, 65 } }, { 60, new[] { 0, 162, 79 } }, { 70, new[] { 0, 189, 93 } }, { 80, new[] { 0, 217, 107 } }, { 90, new[] { 0, 245, 121 } }, { 100, new[] { 0, 273, 135 } } };
        // how much of the raw bits the largest block TS 36.213 allows carries, one layer on 100 resource blocks (raw = 100 × 12 × 14 a millisecond × bits):
        // QPSK 15,840 of 33,600; 16QAM 30,576 of 67,200; 64QAM 75,376 of 100,800; 256QAM 97,896 of 134,400
        static double LteShare(int qm) { return qm == 2 ? 15840.0 / 33600 : qm == 4 ? 30576.0 / 67200 : qm == 8 ? 0.7284 : 0.75; }
        public static List<string[]> Cellular(string techText, string bwText, string mimoText, string scsText)
        {
            string tech = (techText ?? "").Trim().ToLowerInvariant(); bool nr = tech.Contains("nr") || tech.Contains("5g");
            if (!nr && !tech.Contains("lte") && !tech.Contains("4g")) return Need("Technology", "type LTE or NR (5G)");
            double bw = First(bwText); if (double.IsNaN(bw) || bw <= 0) return Need("Bandwidth", "type e.g. 20 MHz");
            if (!Regex.IsMatch(bwText.Trim(), @"^(?:(?:lte|nr)\s+)?[0-9][0-9.,]*\s*(?:mhz)?\s*(?:wide|channel|carrier|bandwidth)?$", RegexOptions.IgnoreCase)) return Need("Bandwidth", Said(bwText) + " isn't one width in MHz - type one carrier, e.g. 20 MHz, and add the results up");   /* "3x20 MHz" was a 3 MHz carrier, "100 kHz" 100 MHz */
            string mm = (mimoText ?? "").ToLowerInvariant(); var lm = Regex.Match(mm, @"(?<![0-9])(\d{1,3})\s*[x×]\s*(\d{1,3})(?![0-9])"); var lb = Regex.Match(mm, @"^\s*(\d{1,3})\s*(layers?)?\s*$|(?<![0-9])(\d{1,3})\s*layers?");   /* bug-hunt L-128: a bare "4" (or "4 layers") is the layer count; QA 21 Dec BUG-48: "16x16" is 16, not the 6x1 inside it */
            int layers = lm.Success ? Math.Min(int.Parse(lm.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(lm.Groups[2].Value, CultureInfo.InvariantCulture)) : lb.Success ? int.Parse(lb.Groups[1].Success ? lb.Groups[1].Value : lb.Groups[3].Value, CultureInfo.InvariantCulture) : 2;
            string rest = lm.Success ? mm.Remove(lm.Index, lm.Length) : lb.Success ? mm.Remove(lb.Index, lb.Length) : mm;   /* the modulation is read without the MIMO numbers ("16x16" isn't 16QAM) */
            var qa = Regex.Match(rest, @"(?<![0-9])(\d{1,4})\s*-?\s*qam|(?<![0-9])(16|64|256|1024)(?![0-9])"); int qm;
            if (qa.Success) { string qs = qa.Groups[1].Success ? qa.Groups[1].Value : qa.Groups[2].Value; qm = qs == "4" ? 2 : qs == "16" ? 4 : qs == "64" ? 6 : qs == "256" ? 8 : qs == "1024" ? 10 : -1; if (qm < 0) return Need("Modulation", "QPSK, 16QAM, 64QAM, 256QAM or 1024QAM"); }
            else qm = rest.Contains("qpsk") ? 2 : 8;
            if (layers < 1 || layers > 8) return Need("MIMO", layers + " layers isn't supported - LTE and NR take 1 to 8 layers (1x1, 2x2, 4x4 or 8x8)");
            var rows = new List<string[]>(); double mbps;
            if (nr)
            {
                double scs = string.IsNullOrWhiteSpace(scsText) ? 30 : First(scsText);   /* blank is 30; "1..2" is refused, not 30 */ if (scs != 15 && scs != 30 && scs != 60) return Need("Subcarrier spacing", "FR1 uses 15, 30 or 60 kHz");   /* FRESH-007 */
                int col = scs == 15 ? 0 : scs == 30 ? 1 : 2; int mu = col;
                // FRESH-009: 20.9 MHz isn't 20
                int[] prbs; if (!Whole(bw) || !NrPrb.TryGetValue((int)bw, out prbs) || prbs[col] == 0) return Need("Bandwidth", "NR FR1 at " + F(15 * Math.Pow(2, col), "0") + " kHz takes " + string.Join(", ", NrPrb.Where(k => k.Value[col] > 0).Select(k => k.Key)) + " MHz");
                double ts = 1e-3 / (14 * Math.Pow(2, mu));
                mbps = 1e-6 * layers * qm * 1.0 * (948.0 / 1024) * prbs[col] * 12 / ts * (1 - 0.14);
                rows.Add(R(0, "Peak (downlink)", F(mbps, "0") + " Mbps", "TS 38.306: layers × bits per symbol × 948/1024 × PRB × 12 ÷ symbol time × (1 − 14% overhead), one carrier.", "i"));
                rows.Add(R(3, "Carrier", F(bw, "0") + " MHz · " + prbs[col] + " resource blocks at " + F(15 * Math.Pow(2, mu), "0") + " kHz · " + layers + (layers == 1 ? " layer · " : " layers · ") + (1 << qm) + "QAM", "", "i"));
                rows.Add(R(3, "Uplink (rough)", "about " + F(mbps / layers * Math.Min(layers, 2) * 0.2, "0") + " Mbps - phones send on 1-2 layers, and TDD bands give most slots to the downlink", "", "i"));
            }
            else
            {
                if (bw > 20) return Need("Bandwidth", "an LTE carrier is at most 20 MHz - add carriers with aggregation");
                if (bw != 1.4 && bw != 3 && bw != 5 && bw != 10 && bw != 15 && bw != 20) return Need("Bandwidth", "an LTE carrier is 1.4, 3, 5, 10, 15 or 20 MHz");   /* FRESH-008 */
                double rb = bw == 1.4 ? 6 : bw * 5;
                mbps = rb * 12 * 14000 * qm * layers * LteShare(qm) / 1e6;   /* the largest block TS 36.213 allows: 97,896 bits a millisecond a layer for 256QAM on 100 blocks (391.6 Mbps with 4), 75,376 for 64QAM */
                rows.Add(R(0, "Peak (downlink)", F(mbps, "0") + " Mbps", "Resource blocks × 12 subcarriers × 14 symbols a millisecond × bits per symbol × layers, less what control, reference signals and coding take (" + F((1 - LteShare(qm)) * 100, "0") + "% here).", "i"));
                rows.Add(R(3, "Carrier", F(bw, "0.#") + " MHz · " + F(rb, "0") + " resource blocks · " + layers + (layers == 1 ? " layer · " : " layers · ") + (1 << qm) + "QAM", "", "i"));
            }
            rows.Add(R(3, "What you'll see", "about " + F(mbps * 0.3, "0") + "-" + F(mbps * 0.6, "0") + " Mbps on a good day - the cell is shared and the signal is rarely perfect", "", "i"));
            return rows;
        }

        // ---------- Wi-Fi PHY rate by generation, channel width and streams (top MCS, short guard interval)
        /* the weakest signal 802.11 asks a receiver to hold the top speed at: each doubling of the width needs 3 dB more */
        static int WifiTopDbm(int gen, bool noMcs9, int w)
        {
            int at20 = gen == 7 ? -46 : gen == 6 ? -52 : gen == 5 ? (noMcs9 ? -59 : -57) : -64;
            return at20 + (w == 20 ? 0 : w == 40 ? 3 : w == 80 ? 6 : w == 160 ? 9 : 12);
        }
        public static List<string[]> WifiRate(string genText, string widthText, string ssText)
        {
            /* QA 21 Dec BUG-49: only real generations - "6.9" isn't Wi-Fi 6. Wi-Fi 6, wifi6e, 802.11ax, 11n and ax all read */
            string g0 = Regex.Replace((genText ?? "").ToLowerInvariant(), @"ieee|wi\s*-?\s*fi|802\s*\.?\s*11|[\s\-]", ""); if (Regex.IsMatch(g0, @"^11[a-z]")) g0 = g0.Substring(2);
            int gen = g0 == "4" || g0 == "n" ? 4 : g0 == "5" || g0 == "ac" ? 5 : g0 == "6" || g0 == "6e" || g0 == "ax" ? 6 : g0 == "7" || g0 == "be" ? 7 : -1;
            if (gen < 0) return Need("Generation", "type 4 (n), 5 (ac), 6 (ax), 6E or 7 (be)");
            /* QA 21 Dec BUG-96: 80+80 is two 80 MHz pieces - counted as 160 and said so; any other sum is refused, never read as its first number */
            bool w8080 = Regex.IsMatch(widthText ?? "", @"^\s*80\s*\+\s*80\s*(mhz)?\s*$", RegexOptions.IgnoreCase);
            if (w8080 && (gen == 4 || gen == 7)) return Need("Channel width", "80+80 is Wi-Fi 5 and 6 only - type 160 for Wi-Fi 7");
            if (!w8080 && Nums(widthText).Length > 1) return Need("Channel width", "one width - 20, 40, 80, 160 or 320 MHz (80+80 counts as 160)");
            double wf = w8080 ? 160 : First(widthText), sf = First(ssText);   /* FRESH-010/011: 80.9 MHz or 2.9 streams aren't settings */
            int w = string.IsNullOrWhiteSpace(widthText) ? (gen >= 5 ? 80 : 40) : !double.IsNaN(wf) && Whole(wf) ? (int)wf : -1;
            int ss = string.IsNullOrWhiteSpace(ssText) ? 2 : !double.IsNaN(sf) && Whole(sf) ? (int)sf : -1;
            int maxW = gen == 4 ? 40 : gen == 7 ? 320 : 160, maxSs = gen == 4 ? 4 : gen == 7 ? 16 : 8;
            if (w != 20 && w != 40 && w != 80 && w != 160 && w != 320 || w > maxW) return Need("Channel width", "Wi-Fi " + gen + " takes 20" + (maxW >= 40 ? ", 40" : "") + (maxW >= 80 ? ", 80" : "") + (maxW >= 160 ? ", 160" : "") + (maxW >= 320 ? ", 320" : "") + " MHz");
            if (ss < 1 || ss > maxSs) return Need("Streams", "1 to " + maxSs + " (laptops and phones have 2)");
            int sc; double bits, sym;
            if (gen >= 6) { sc = w == 20 ? 234 : w == 40 ? 468 : w == 80 ? 980 : w == 160 ? 1960 : 3920; bits = gen == 7 ? 12 * 5.0 / 6 : 10 * 5.0 / 6; sym = 13.6e-6; }
            else { sc = w == 20 ? 52 : w == 40 ? 108 : w == 80 ? 234 : 468; bits = gen == 5 ? 8 * 5.0 / 6 : 6 * 5.0 / 6; sym = 3.6e-6; }
            /* 802.11ac has no MCS 9 where its bits don't divide evenly: 20 MHz unless 3 or 6 streams, 80 MHz with 6, 160 MHz with 3 - the top there is MCS 8 */
            bool noMcs9 = gen == 5 && (w == 20 && ss % 3 != 0 || w == 80 && ss == 6 || w == 160 && ss == 3); if (noMcs9) bits = 8 * 3.0 / 4;
            double phy = sc * bits * ss / sym / 1e6;
            var wrows = new List<string[]> {
                R(0, "Link rate", F(phy, "0") + " Mbps", "Data subcarriers × bits per subcarrier (top MCS) × streams ÷ symbol time.", "i"),
                R(3, "Real downloads", "about " + F(phy * 0.55, "0") + "-" + F(phy * 0.7, "0") + " Mbps close to the router - airtime, ACKs and sharing take the rest", "", "i"),
                R(3, "Top MCS", (gen == 7 ? "4096-QAM 5/6" : gen == 6 ? "1024-QAM 5/6" : gen == 5 ? (noMcs9 ? "256-QAM 3/4" : "256-QAM 5/6") : "64-QAM 5/6") + " - needs a strong signal (about " + WifiTopDbm(gen, noMcs9, w) + " dBm or better); further away it steps down", "", "i"),
                R(3, "Wider isn't free", w >= 80 ? (w == 80 ? "an " : "a ") + w + " MHz channel is easier to clash with neighbours - 40 MHz is often faster in flats" : w == 40 ? "fine on 5 and 6 GHz; on 2.4 GHz a 40 MHz channel covers most of the band - use 20 MHz there" : "20 MHz clashes with the fewest neighbours", "", "i") };
            if (w8080) wrows.Insert(1, R(3, "Channel width", "80+80 MHz - two separate 80 MHz pieces, counted as 160 MHz", "", "i"));
            return wrows;
        }

        // ---------- link budget: free-space loss (Friis), received power, margin, and the Fresnel zone to keep clear
        public static List<string[]> LinkBudget(string txText, string gainText, string distText, string sensText)
        {
            /* QA 21 Dec BUG-95: one number and its unit - dBm (or none), dBW, µW, mW, W, kW; any other unit is refused ("1 kW" was read as 1 dBm) */
            var tm = Regex.Match((txText ?? "").Trim(), @"^(-?[0-9][0-9.,]*)\s*([A-Za-zµμ]*)$"); double tx = tm.Success ? NumTok(tm.Groups[1].Value) : double.NaN;
            if (double.IsNaN(tx)) return Need("Transmit power", "type e.g. 20 dBm, 100 mW or 1 W");
            string tu = tm.Groups[2].Value;
            if (tu == "MW" || tu == "Mw") return Need("Transmit power", "MW is megawatts - type mW for milliwatts");   /* hunters11 lab L-4 */
            string tl = tu.ToLowerInvariant();
            if (tl == "dbw") tx += 30;
            else if (tl == "w" || tl == "mw" || tl == "kw" || tl == "uw" || tl == "µw" || tl == "μw")   /* bug-hunt ML-61: "100mW" and "1W" with no space */
            {
                if (tx <= 0) return Need("Transmit power", "has to be more than 0 W");   /* FRESH-013 */
                tx = 10 * Math.Log10(tx * (tl == "kw" ? 1e6 : tl == "w" ? 1000 : tl == "mw" ? 1 : 1e-3));   /* FRESH-012: 100 mw is milliwatts */
            }
            else if (tl != "" && tl != "dbm") return Need("Transmit power", "\"" + tu + "\" isn't a power unit - use dBm, dBW, mW, W or kW");
            if (!string.IsNullOrWhiteSpace(gainText) && Nums(gainText).Length == 0) return Need("Antenna gains", "type e.g. 14 dBi, or 14 and 23");
            var tg = Regex.Match(gainText ?? "", @"^\s*(-?[0-9]+),([0-9]+)\s*(?:dbi?)?\s*$", RegexOptions.IgnoreCase); if (tg.Success) return Need("Antenna gains", Said(gainText) + " could be one gain or two - type " + tg.Groups[1].Value + "." + tg.Groups[2].Value + ", or " + tg.Groups[1].Value + " and " + tg.Groups[2].Value);
            var gains = Nums(gainText); if (gains.Length > 2) return Need("Antenna gains", "one number for both ends, or two (sender, receiver) - e.g. 14 dBi 14 dBi");   /* bug-hunt L-125 */
            double gt = gains.Length > 0 ? gains[0] : 0, gr = gains.Length > 1 ? gains[1] : gt;
            string dt = (distText ?? "").ToLowerInvariant(); var dm = Regex.Match(dt, @"(-?[0-9.,]+)\s*(km|m|mi)\b"); var fm = Regex.Match(dt, @"(-?[0-9.,]+)\s*(ghz|mhz)");   /* FRESH-014: keep the minus, so -1 km is refused */
            if (!dm.Success || !fm.Success) return Need("Distance and frequency", "type e.g. 2 km at 5.8 GHz");
            if (Regex.IsMatch(dt.Remove(dm.Index, dm.Length).Replace(fm.Value, " "), "[0-9]")) return Need("Distance and frequency", Said(distText) + " has a number I can't place - type one distance and one frequency, e.g. 2 km at 5.8 GHz");   /* "12 500 m" was 500 m, "1e3 m" 3 m */
            if (dm.Groups[2].Value != "m" && Regex.IsMatch(dm.Groups[1].Value, @"^-?[1-9][0-9]{0,2}(,[0-9]{3})+$")) return Need("Distance and frequency", Said(dm.Value) + " could be " + dm.Groups[1].Value.Replace(",", "") + " or " + dm.Groups[1].Value.Replace(',', '.') + " - type it without the comma");
            double d0, f0; if (!double.TryParse(Commas(dm.Groups[1].Value, dm.Groups[2].Value == "m"), NumberStyles.Float, CultureInfo.InvariantCulture, out d0) || !double.TryParse(Commas(fm.Groups[1].Value, fm.Groups[2].Value == "mhz"), NumberStyles.Float, CultureInfo.InvariantCulture, out f0)) return Need("Distance and frequency", "type e.g. 2 km at 5.8 GHz");   /* review 1.1.6 P2 #6 */
            double d = d0 * (dm.Groups[2].Value == "km" ? 1 : dm.Groups[2].Value == "mi" ? 1.609 : 0.001);
            double fmhz = f0 * (fm.Groups[2].Value == "ghz" ? 1000 : 1);
            if (d <= 0 || fmhz <= 0) return Need("Distance and frequency", "both have to be more than 0");
            double fspl = 20 * Math.Log10(d) + 20 * Math.Log10(fmhz) + 32.44, rx = tx + gt + gr - fspl;
            var rows = new List<string[]> { R(0, "Received", F(rx, "0.#") + " dBm", "Transmit + gains − free-space loss. Real links lose another 5-20 dB to walls, rain, trees and cables.", "i"),
                R(3, "Free-space loss", F(fspl, "0.#") + " dB over " + F(d, "0.###") + " km at " + F(fmhz, "0") + " MHz", "FSPL = 20·log10(km) + 20·log10(MHz) + 32.44", "i"),
                R(3, "Antenna gains", F(gt, "0.#") + " + " + F(gr, "0.#") + " dBi" + (gains.Length == 1 ? " - one value given, used at both ends" : gains.Length == 0 ? " - none given" : ""), "", "i") };   /* FRESH-071 */
            double sens = First(sensText); if (!string.IsNullOrWhiteSpace(sensText) && double.IsNaN(sens)) return Need("Receiver sensitivity", "type e.g. -80 dBm");
            if (!double.IsNaN(sens)) { double mg = rx - sens; rows.Add(R(mg < 10 ? (mg < 0 ? 2 : 1) : 0, "Margin", F(mg, "0.#") + " dB" + (mg < 0 ? " - won't link" : mg < 10 ? " - thin; fades will drop it" : mg < 20 ? " - OK" : " - comfortable"), "Aim for 15-20 dB on outdoor links.", "i")); }
            double fres = 8.657 * Math.Sqrt(d / (fmhz / 1000));
            rows.Add(R(3, "Keep clear", F(fres, "0.#") + " m around the line at the middle (first Fresnel zone) - 60% of it at least", "", "i"));
            return rows;
        }

        // "1,500 m" and "5,800 MHz" group thousands; "2,5 km" and "5,180 GHz" are decimal commas
        static string Commas(string s, bool smallUnit) { return smallUnit && Regex.IsMatch(s, @"^-?[0-9]{1,3}(,[0-9]{3})+(\.[0-9]+)?$") ? s.Replace(",", "") : s.Replace(',', '.'); }

        // ---------- RAID usable space and how many disks it survives
        public static List<string[]> Raid(string levelText, string disksText, string sizeText)
        {
            string lv = Regex.Replace((levelText ?? "").ToLowerInvariant(), @"raid|[\s_-]", "");   /* L-129: RAID-10 too */ int n = (int)First(disksText); double size = Bare(sizeText) ? First(sizeText) * 1e12 : Size(sizeText);   /* a bare number is TB; "4 xb" isn't (FRESH-015) */
            if (n < 1 || double.IsNaN(First(disksText))) return Need("Disks", "type how many, e.g. 6");
            if (!Regex.IsMatch((disksText ?? "").Trim(), @"^\d+(\s*(disks?|drives?))?$", RegexOptions.IgnoreCase)) return Need("Disks", "a whole number of disks, e.g. 6 - \"" + (disksText ?? "").Trim() + "\" isn't one");   /* AM-CG-303: 3.9 disks isn't 3 */
            if (double.IsNaN(size) || size <= 0) return Need("Disk size", "type e.g. 4 TB");
            int min, data, survive; string note;
            switch (lv)
            {
                case "0": min = 2; data = n; survive = 0; note = "striped - fast, but one disk dies and everything goes"; break;
                case "1": min = 2; data = 1; survive = n - 1; note = "mirrored - every disk holds a full copy"; break;
                case "5": min = 3; data = n - 1; survive = 1; note = "one disk of parity - a rebuild on big disks takes a day and stresses the rest"; break;
                case "6": min = 4; data = n - 2; survive = 2; note = "two disks of parity - the safe choice for big disks"; break;
                case "10": case "1+0": min = 4; data = n / 2; survive = 1; note = "mirrors, striped - survives one per mirror pair, fast rebuilds"; break;
                default: return Need("RAID level", "type 0, 1, 5, 6 or 10");
            }
            if (n < min) return Need("Disks", "RAID " + lv + " needs at least " + min);
            if ((lv == "10" || lv == "1+0") && n % 2 != 0) return Need("Disks", "RAID 10 needs an even number");
            double usable = data * size;
            return new List<string[]> {
                R(0, "Usable", ByteSize(usable) + "  (" + F(usable / Math.Pow(2, 40), "0.##") + " TiB as Windows shows it)", "", "i"),
                R(survive == 0 ? 2 : survive == 1 ? 1 : 0, "Survives", survive == 0 ? "no disk failures" : survive + " failed disk" + (survive == 1 ? "" : "s") + (lv == "10" || lv == "1+0" ? " (more if they're in different pairs)" : ""), "", "i"),
                R(3, "Efficiency", Pct(100.0 * data / n) + " of " + I(n) + " × " + ByteSize(size) + " - " + note, "", "i"),
                R(3, "Still not a backup", "RAID keeps you running when a disk dies; it copies a deleted file or ransomware just as fast", "", "i") };
        }

        // ---------- backup and restore time: a full copy and the daily change over a link
        public static List<string[]> Backup(string dataText, string linkText, string changeText)
        {
            double bytes = Size(dataText), bps = Speed(linkText); if (double.IsNaN(bytes) || bytes <= 0) return Need("Data", "type e.g. 2 TB"); if (double.IsNaN(bps) || bps <= 0) return Need("Link", "type e.g. 1 Gbps");
            double eff = 0.7, full = bytes * 8 / (bps * eff);
            var rows = new List<string[]> { R(0, "Full copy", Dur(full) + " at about 70% of " + Bits(bps), "Disks, encryption, small files and the far end rarely let a copy run at the full link speed.", "i"),
                R(3, "At the full link speed", Dur(bytes * 8 / bps), "", "i") };
            double ch = First(changeText); if (!string.IsNullOrWhiteSpace(changeText) && double.IsNaN(ch)) return Need("Daily change", "type e.g. 3% or 60 GB");
            if (ch < 0) return Need("Daily change", "can't be negative - type e.g. 3% or 60 GB");
            if (!double.IsNaN(ch) && ch > 0)
            {
                changeText = Regex.Replace(changeText, @"\s*(?:\b(?:a|per|each|every)\s+(?:day|night)|/\s*(?:day|night)|\bdaily|\bnightly)\s*$", "", RegexOptions.IgnoreCase);
                if (Bare(changeText)) return Need("Daily change", "say which: " + changeText.Trim() + "% or " + changeText.Trim() + " GB");   /* bug-hunt ML-63: a bare number could be either */
                if (changeText.Contains("%") && !Regex.IsMatch(changeText.Trim(), @"^(?:(?:about|around)\s+|~\s*)?\+?[0-9][0-9.,]*\s*%\s*(?:changes?|changed|new|of (?:the |my )?data)?$", RegexOptions.IgnoreCase)) return Need("Daily change", Said(changeText) + " - type one share or one size, e.g. 3% or 60 GB");   /* "60 GB, 5%" was 60% */
                double daily = changeText.Contains("%") ? bytes * ch / 100 : Size(changeText);
                if (double.IsNaN(daily)) return Need("Daily change", "type e.g. 3% or 60 GB");   /* FRESH-016 */
                double t = daily * 8 / (bps * eff);
                rows.Add(R(t > 8 * 3600 ? 1 : 0, "Each night", ByteSize(daily) + " changes · " + Dur(t) + (t > 8 * 3600 ? " - longer than a night; it won't finish before morning" : ""), "", "i"));
            }
            rows.Add(R(3, "Restore", "plan on the full-copy time or longer - restores are usually slower than backups", "", "i"));
            return rows;
        }

        // ---------- UPS runtime from battery energy and load
        // minutes a UPS still lasts, one limit for the calculator and the SNMP reading: under 5 is too short to close things down, under 10 is tight
        internal static int UpsLv(double minutes) { return double.IsNaN(minutes) || minutes < 0 ? 3 : minutes < 5 ? 2 : minutes < 10 ? 1 : 0; }
        public static List<string[]> Ups(string battText, string loadText, string effText)
        {
            string b = (battText ?? "").ToLowerInvariant(); double wh;
            // FRESH-017/072: kWh, and a minus is kept
            var whm = Regex.Match(b, @"(-?[0-9.,]+)\s*(k?)wh"); var ahm = Regex.Match(b, @"(-?[0-9.,]+)\s*ah"); var vm = Regex.Match(b, @"(-?[0-9.,]+)\s*v\b");
            /* QA 21 Dec BUG-43: a count before ("2x", "2 x", "2×") or after ("x2", "× 2") multiplies Wh as well as V × Ah; "2 x 12 V" is a count of 2, not ×12 */
            var xa = Regex.Match(b, @"(?<![0-9.,])(\d{1,3})\s*[x×*]"); var xb = Regex.Match(b, @"(?:(?<![a-z])x|[×*])(?<![0-9.,]\s*.)\s*(\d{1,3})(?![0-9.,])(?!\s*(?:v\b|ah|k?wh))");   /* "12 V x 9 Ah" is not nine batteries */
            int mult = (xa.Success ? int.Parse(xa.Groups[1].Value, CultureInfo.InvariantCulture) : 1) * (xb.Success ? int.Parse(xb.Groups[1].Value, CultureInfo.InvariantCulture) : 1);
            /* review 1.1.6 P2 #6 / QA 21 Dec BUG-44/45: the strict parser - "1..2 Wh" and "1.2.3 kWh" are refused, a minus is refused by name */
            if (whm.Success) { double e = Num1(whm.Groups[1].Value); if (e < 0) return Need("Battery", "can't be negative - type e.g. 216 Wh"); wh = e * (whm.Groups[2].Value == "k" ? 1000 : 1) * mult; }
            else if (ahm.Success && vm.Success) { double ah = Num1(ahm.Groups[1].Value), vv = Num1(vm.Groups[1].Value); if (ah < 0 || vv < 0) return Need("Battery", "volts and amp-hours can't be negative - type e.g. 2 x 12 V 9 Ah"); wh = ah * vv * mult; }
            else return Need("Battery", "type the energy (216 Wh) or volts and amp-hours (2 x 12 V 9 Ah) - a VA rating alone doesn't say how long it lasts");
            if (!Finite(wh)) return Need("Battery", "\"" + (battText ?? "").Trim() + "\" has a number I can't read - type e.g. 216 Wh or 2 x 12 V 9 Ah");
            if (wh <= 0) return Need("Battery", "has to be more than 0 Wh");
            /* every number has to have been used: "1 200 Wh" was 200 Wh, "12 V 9 Ah + 12 V 7 Ah" only the first */
            var parts = Regex.Matches(b, @"-?[0-9.,]+\s*(k?wh|ah|k?va|v\b)").Cast<Match>().Select(x => x.Groups[1].Value).ToList(); string left = Regex.Replace(b, @"-?[0-9.,]+\s*(k?wh|ah|k?va|v\b)", " ");
            int counts = Regex.Matches(left, @"[0-9]{1,3}\s*[x×*]|[x×*]\s*[0-9]{1,3}").Count; left = Regex.Replace(left, @"[0-9]{1,3}\s*[x×*]|[x×*]\s*[0-9]{1,3}", " ");
            if (Regex.IsMatch(left, "[0-9]") || counts > (xa.Success ? 1 : 0) + (xb.Success ? 1 : 0) || parts.Count(x => x.EndsWith("wh", StringComparison.Ordinal)) > 1 || (!whm.Success && (parts.Count(x => x == "ah") > 1 || parts.Count(x => x == "v") > 1)))
                return Need("Battery", Said(battText) + " has a number I can't place - type e.g. 216 Wh or 2 x 12 V 9 Ah");
            string lt = Regex.Replace((loadText ?? "").Trim(), @"\s*(k?w|watts?)\s*$", "", RegexOptions.IgnoreCase); double load = Num1(lt); if (Regex.IsMatch(loadText ?? "", @"(?<![a-z])kw\b", RegexOptions.IgnoreCase)) load *= 1000;   /* FRESH-073; bug-hunt ML-100: "1.5kW" with no space too */
            if (load < 0) return Need("Load", "can't be negative - type the watts, e.g. 300 W");
            if (!Finite(load) || load <= 0) return Need("Load", "type the watts, e.g. 300 W");
            /* QA 21 Dec BUG-46: with % it's a percent; without, up to 1 is a fraction (0.85, 1, 1.0, 1,0 = 100%) and above 1 a percent - and the result says which */
            string et = (effText ?? "").Trim(); double eff = 0.85; string effHow = "";
            if (et != "")
            {
                bool pc = et.Contains("%"); double e = Num1(et.Replace("%", "")); if (!Finite(e)) return Need("Efficiency", "type a percent (85%) or a fraction (0.85)");
                eff = pc || e > 1 ? e / 100 : e; effHow = pc ? "" : " (" + et + " read as a " + (e > 1 ? "percent" : "fraction") + ")";
            }
            if (eff <= 0 || eff > 1) return Need("Efficiency", "0 to 100% (or a fraction, 0 to 1) - most inverters are 80-90%");   /* FRESH-018 */
            double hours = wh * eff / load, real = hours * (load > wh ? 0.6 : 0.8);
            if (!Finite(hours, real)) return Need("Battery", "those numbers don't make a runtime - check them");
            return new List<string[]> {
                R(UpsLv(real * 60), "Runtime", "about " + Dur(real * 3600) + " at " + F(load, "0") + " W", "Energy × inverter efficiency ÷ load, less ~20% (more at heavy loads) for battery chemistry and age.", "i"),
                R(3, "On paper", Dur(hours * 3600) + " from " + F(wh, "0") + " Wh at " + Pct(eff * 100) + " efficiency" + effHow, "", "i"),
                R(3, "Rule of thumb", "batteries lose a lot of runtime after 3-5 years - test it once a year", "", "i") };
        }

        // ---------- SLA: uptime % <-> downtime per year / month / week / day
        public static List<string[]> Sla(string text)
        {
            string t = Regex.Replace((text ?? "").Trim().ToLowerInvariant(), @"\s*(per\s*cent|percent|pct)\b", "%"); double up;   /* bug-hunt L-127: "99.9 percent" */
            t = Regex.Replace(t, @"^([0-9]{1,2}),([0-9]{3})(\s*%)?$", "$1.$2$3");   /* "99,999%" - an uptime has no thousands */ double n = First(t);
            if (double.IsNaN(n)) { var nm = Regex.Match(t, @"(?<![0-9.,\-])[0-9]{1,3}\.[0-9]{3}(?=\s*(?:%|$))"); if (nm.Success) n = double.Parse(nm.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture); }   /* 21 Dec: 99.999% is five nines - a percentage has no thousands, so its dot is never in doubt */
            if (double.IsNaN(n)) return Need("Uptime", "type e.g. 99.9% - or a downtime, e.g. 4 h a year");
            const double Year = 365.25 * 86400;
            if (!t.Contains("%") && !Regex.IsMatch(t, "[a-z]") && n > 100) return Need("Uptime", "a percentage is 0 to 100 - for a downtime add its unit, e.g. 2 h a year");   /* hunters11 lab L-3 */
            if (t.Contains("%") || (n >= 0 && n <= 100 && !Regex.IsMatch(t, "[a-z]"))) up = n / 100;   /* bug-hunt ML-62: a bare number is a percentage (a downtime needs its unit: 4 h); QA 21 Dec BUG-41: a bare 0 is 0%, as "0%" is */
            else
            {
                /* QA 21 Dec BUG-42: the period is the word after "a", "per" or "/" - not any "day" in the text ("1 day a year"); the long unit words read too (Time) */
                var pm = Regex.Match(t, @"\s*(?:\ba\b|\bper\b|/)\s*(year|yr|quarter|month|week|day)s?\b.*$"); string pw = pm.Success ? pm.Groups[1].Value : "year";
                double secs = Time((pm.Success ? t.Substring(0, pm.Index) : t).Trim()); if (double.IsNaN(secs)) return Need("Uptime", "type e.g. 99.9% or 4 h a year");
                double per = pw == "quarter" ? Year / 4 : pw == "month" ? Year / 12 : pw == "week" ? 7 * 86400 : pw == "day" ? 86400 : Year;
                up = 1 - secs / per;
            }
            if (!Finite(up) || up < 0 || up > 1) return Need("Uptime", "has to be between 0 and 100% - a downtime can't be longer than its period");   /* 0% is allowed: always down */
            double down = 1 - up; Func<double, string> D = s2 => down == 0 ? "none" : Dur(s2);   /* FRESH-020: 100% is a target with no downtime */
            return new List<string[]> {
                R(0, "Uptime", Pct(up * 100) + "  (" + (down == 0 ? "no downtime at all - nothing real promises this" : up == 0 ? "down all the time - no uptime at all" : F(-Math.Log10(down), "0.#") + " nines") + ")", "", "i"),
                R(3, "Down a year", D(down * Year), "", "i"), R(3, "Down a month", D(down * Year / 12), "", "i"),
                R(3, "Down a week", D(down * 7 * 86400), "", "i"), R(3, "Down a day", D(down * 86400), "", "i"),
                R(3, "Two in a row", "two " + Pct(up * 100) + " parts in series give " + Pct(up * up * 100) + " - each link in the chain counts", "", "i") };
        }

        // ---------- storage growth: when does it fill?
        public static List<string[]> Growth(string nowText, string growText, string capText)
        {
            double now = Bare(nowText) ? First(nowText) * 1e12 : Size(nowText);   /* a bare number is TB; "10 elephants" isn't (FRESH-054) */
            if (double.IsNaN(now) || now <= 0) return Need("Storage now", "type e.g. 10 TB");
            string g = (growText ?? "").ToLowerInvariant(); double gv = First(g); if (double.IsNaN(gv) || gv < 0) return Need("Growth", "type e.g. 3% a month or 2 TB a year");   /* FRESH-021: 0 is flat */
            /* QA 21 Dec BUG-99: the period is the word after "a", "per", "/", "every" or "each" - hour, day, week, month, quarter or year; any other is refused (none = a month) */
            bool pct = g.Contains("%"); var gp = Regex.Match(g, @"\s*(?:(?:\ba\b|\bper\b|/|\bevery\b|\beach\b)\s*([a-z]+)|\b(hourly|daily|weekly|monthly|quarterly|yearly|annually|annual)\b)"); string gw = !gp.Success ? "month" : gp.Groups[1].Success ? gp.Groups[1].Value : gp.Groups[2].Value;
            gw = gw == "daily" ? "day" : gw == "annum" || gw.StartsWith("annual", StringComparison.Ordinal) ? "year" : gp.Groups[2].Success ? gw.Substring(0, gw.Length - 2) : gw;   /* "10% yearly" was 10% a month */ if (gw.Length > 2 && gw.EndsWith("s", StringComparison.Ordinal)) gw = gw.Substring(0, gw.Length - 1);
            double perMonth = gw == "hour" || gw == "hr" || gw == "h" ? 30.4 * 24 : gw == "day" || gw == "d" ? 30.4 : gw == "week" || gw == "wk" || gw == "w" ? 52.0 / 12 : gw == "month" || gw == "mo" ? 1 : gw == "quarter" ? 1.0 / 3 : gw == "year" || gw == "yr" || gw == "y" ? 1.0 / 12 : -1;
            if (perMonth < 0) return Need("Growth", "per hour, day, week, month or year - e.g. 3% a month or 2 TB a year");
            string grest = !gp.Success ? g : pct ? g.Remove(gp.Index, gp.Length) : g.Substring(gp.Index + gp.Length);
            if (pct) grest = new Regex("%").Replace(new Regex(@"-?[0-9][0-9.,]*").Replace(grest, " ", 1), " ", 1);
            if ((pct || gp.Success) && Regex.IsMatch(Regex.Replace(grest, @"\b(?:growth|growing|grows|more|about|around|on|average|by|up|now)\b", " "), "[a-z0-9%]")) return Need("Growth", Said(growText) + " - type one amount and one period, e.g. 3% a month or 2 TB a year");   /* "3% every 2 weeks" was 3% a month */
            string g0 = (growText ?? "").Trim(), gAmt = gp.Success ? (growText ?? "").Substring(0, Math.Min(gp.Index, (growText ?? "").Length)).Trim() : g0;   /* the typed case: TB is bytes, Tb bits */
            Func<double, double> after = mo => pct ? now * Math.Pow(1 + gv / 100, mo * perMonth) : now + Size(gAmt) * mo * perMonth;
            if (!pct && double.IsNaN(after(1))) return Need("Growth", "type e.g. 3% a month or 2 TB a year");
            Func<double, string> big = x => Finite(x) && x < 1e30 ? ByteSize(x) : "over 10^30 bytes - more than all the storage there is";
            var rows = new List<string[]> { R(3, "In 12 months", big(after(12)), "", "i"), R(3, "In 3 years", big(after(36)), "", "i") };
            double cap = Bare(capText) ? First(capText) * 1e12 : Size(capText); if (!string.IsNullOrWhiteSpace(capText) && double.IsNaN(cap)) return Need("Capacity", "type e.g. 40 TB");
            if (!double.IsNaN(cap) && cap > 0)
            {
                if (cap <= now) rows.Insert(0, R(2, "Full", "already at or past " + ByteSize(cap), "", "i"));
                else
                {
                    /* QA 21 Dec BUG-100: full in exactly 100 years (month 1200) says 100 years; only past it is "over 100 years" */
                    int mo = 0; while (after(mo) < cap && mo <= 1200) mo++;
                    int warn = 0; while (after(warn) < cap * 0.8 && warn <= 1200) warn++;
                    Func<int, string> when = k => k <= 1 ? "a month or less" : k < 24 ? k + " months" : F(k / 12.0, "0.#") + " years";
                    rows.Insert(0, R(mo <= 6 ? 2 : mo <= 18 ? 1 : 0, "Full in", mo > 1200 ? (gv == 0 ? "never - it isn't growing" : "over 100 years") : when(mo) + (warn == 0 ? " · already 80% full or more" : " · 80% in " + when(warn)), (warn == 0 ? "Past the usual 80% mark: order more now" : "Order more at 80%") + " - buying, shipping and migrating takes months.", "i"));
                }
            }
            return rows;
        }

        // ---------- streaming: the bitrate for a resolution and frame rate, the upload it needs, the data it uses
        // YouTube's minimum for live streams in Mbps (support.google.com/youtube/answer/2853702, read 1 Jan 2027): height -> H.264 at 30 and 60 fps, AV1 or HEVC at 30 and 60
        static readonly Dictionary<int, double[]> LiveMin = new Dictionary<int, double[]> { { 2160, new[] { 11, 14, 8, 10.0 } }, { 1440, new[] { 7, 8, 5, 6.0 } }, { 1080, new[] { 5, 6, 4, 4.0 } }, { 720, new[] { 3, 3, 2, 2.0 } }, { 480, new[] { 0.4, 0.4, 0.3, 0.3 } } };
        internal static double LiveFloor(int h, int fps, string cname)
        {
            double[] v; if (cname == "VP9" || fps < 24 || fps > 60 || !LiveMin.TryGetValue(h, out v)) return double.NaN;
            return v[(cname == "H.264" ? 0 : 2) + (fps > 30 ? 1 : 0)] * 1e6;
        }
        internal static double StreamVideo(int h, int fps, double codec, string cname)
        {
            double v = h * 16.0 / 9 * h * fps * 0.055 * Math.Pow(1080.0 / h, 0.25) * codec, f = LiveFloor(h, fps, cname); return double.IsNaN(f) ? v : Math.Max(v, f);
        }
        // the biggest smaller stream this upload carries with half of it spare - or none (1 Jan 2027: "drop to 720p" was said where 720p didn't fit either)
        internal static string Fits(double up, int h, int fps, double codec, string cname)
        {
            foreach (int f in new[] { fps, 30 }.Where(x => x <= fps).Distinct()) foreach (int x in new[] { 2160, 1440, 1080, 720, 480, 360 }) if ((x < h || x == h && f < fps) && up >= (StreamVideo(x, f, codec, cname) + 160e3) * 1.5) return x + "p" + f + " would fit";
            return "no usual size fits either - use a faster line";
        }
        public static List<string[]> Stream(string resText, string codecText, string upText)
        {
            string r = (resText ?? "").ToLowerInvariant(); var m = Regex.Match(r, @"(\d{3,4})\s*p\s*(\d{2,3})?"); int h, fps;
            if (Regex.IsMatch(r, "(?<![0-9])(?:8k|4320)")) h = 4320; else if (Regex.IsMatch(r, "(?<![0-9])(?:4k|2160)")) h = 2160;   /* hunters11 lab L-5: 8K */ else if (Regex.IsMatch(r, "(?<![0-9])(?:1440|2k)")) h = 1440;   /* "12k60" isn't 2K */ else if (m.Success && !Regex.IsMatch(r, "[0-9]k")) h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); else return Need("Resolution", "type e.g. 1080p60, 720p30 or 4k60");
            // FRESH-022: 5fps is read, then refused
            var fm = Regex.Match(r, @"p\s*(\d{1,3})|(\d{1,3})\s*fps|[248]k\s*(\d{1,3})"); fps = fm.Success ? int.Parse(fm.Groups.Cast<Group>().Skip(1).First(gg => gg.Success).Value, CultureInfo.InvariantCulture) : 30;
            if (h < 240 || h > 4320) return Need("Resolution", "type e.g. 1080p60");
            if (fps < 10 || fps > 240) return Need("Frame rate", "10 to 240 fps - e.g. 1080p60");
            double w = h * 16.0 / 9; string c = (codecText ?? "").ToLowerInvariant();
            double codec = c.Contains("av1") ? 0.55 : c.Contains("hevc") || c.Contains("265") || c.Contains("vp9") ? 0.65 : 1.0; string cname = codec == 0.55 ? "AV1" : c.Contains("vp9") ? "VP9" : codec == 0.65 ? "HEVC" : "H.264";
            bool odd = c.Trim() != "" && cname == "H.264" && !c.Contains("264") && !c.Contains("avc");   /* FRESH-023: an unknown codec is said, not hidden */
            double bpp = 0.055 * Math.Pow(1080.0 / h, 0.25);   /* bits per pixel for good live quality in H.264; big frames need a little less per pixel */
            double video = StreamVideo(h, fps, codec, cname), audio = 160e3, total = video + audio; double floor = LiveFloor(h, fps, cname);
            var rows = new List<string[]> {
                R(0, "Bitrate", Bits(total) + " (" + cname + ", video " + Bits(video) + " + audio 160 kbps)", "Pixels × frames × about " + F(bpp, "0.###") + " bits each for H.264, less for HEVC and AV1. Fast games want more; talking heads need less." + (double.IsNaN(floor) ? "" : " Never under YouTube's own minimum for a live stream of this size (" + Bits(floor) + ")."), "i"),
                R(3, "Upload you need", "at least " + Bits(total * 1.5) + " - 50% headroom so the stream doesn't drop when someone else uploads", "", "i"),
                R(3, "Data", ByteSize(total / 8 * 3600) + " an hour · " + ByteSize(total / 8 * 3600 * 4) + " for a 4-hour stream or recording", "", "i") };
            if (odd) rows.Insert(1, R(1, "Codec", "\"" + (codecText ?? "").Trim() + "\" isn't one I know - shown as H.264 (AV1, HEVC and VP9 need less)", "", "i"));
            double up = Speed(upText);
            if (!string.IsNullOrWhiteSpace(upText) && double.IsNaN(up)) rows.Insert(1, R(1, "Your upload", "\"" + upText.Trim() + "\" isn't a speed - type e.g. 20 Mbps", "", "i"));   /* bug-hunt L-130 */
            if (up == 0) rows.Insert(1, R(2, "Your upload", "none - the stream can't start", "Run the speed test for your real upload.", "i"));   /* FRESH-074 */
            if (!double.IsNaN(up) && up > 0) rows.Insert(1, R(up < total * 1.5 ? (up < total ? 2 : 1) : 0, "Your upload", Bits(up) + (up < total ? " - too slow; " + Fits(up, h, fps, codec, cname) : up < total * 1.5 ? " - just about; no headroom" : " - plenty"), "Run the speed test for your real upload.", "i"));
            return rows;
        }

        // ---------- monthly data use: hours a day of video, calls, games
        public static List<string[]> DataUse(string videoText, string callText, string gameText)
        {
            string v = (videoText ?? "").ToLowerInvariant(); double vh = Hours(v), ch = Hours(callText), gh = Hours(gameText);
            if (double.IsNaN(vh) && double.IsNaN(ch) && double.IsNaN(gh)) return Need("Hours", "type hours a day, e.g. 3 h HD");
            foreach (var bx in new[] { Tuple.Create(videoText, vh, "Video"), Tuple.Create(callText, ch, "Calls"), Tuple.Create(gameText, gh, "Games") })   /* bug-hunt L-130: a box that isn't hours says so */
                if (!string.IsNullOrWhiteSpace(bx.Item1) && double.IsNaN(bx.Item2)) return Need(bx.Item3, "\"" + bx.Item1.Trim() + "\" isn't hours a day - e.g. 3 h or 30 min");
            foreach (var x in new[] { vh, ch, gh }) if (x < 0 || x > 24) return Need("Hours", "0 to 24 hours a day - e.g. 3 h HD or 30 min");   /* FRESH-025 */
            string vName = "HD (720p)", vLeft = v; double vRate = 3; bool vFound = false;   /* GB an hour (the big streaming services' own figures) */
            foreach (var q in VideoRes)
            {
                string cut = Regex.Replace(vLeft, @"(?<![a-z0-9])(?:" + string.Join("|", q.Skip(2).Select(Regex.Escape)) + @")(?![a-z])", " "); if (cut == vLeft) continue;
                double qr = double.Parse(q[1], CultureInfo.InvariantCulture); vLeft = cut;   /* taken out, so "ultra hd" isn't "hd" as well */
                if (!vFound) { vFound = true; vName = q[0]; vRate = qr; } else if (qr != vRate) return Need("Video", Said(videoText) + " has two qualities - type one at a time, e.g. 3 h HD, and add the results up");
            }
            if (!vFound && Regex.IsMatch(v, @"(?<![0-9])[0-9]{3,4}\s*p(?![a-z])|(?<![0-9])[0-9]+\s*k(?![a-z])")) return Need("Video", "pick a quality: SD (480p), HD (720p), 1080p, 1440p or 4K (2160p)");
            double[] gb = { double.IsNaN(vh) ? 0 : vh * vRate * 30.4, double.IsNaN(ch) ? 0 : ch * 1.0 * 30.4, double.IsNaN(gh) ? 0 : gh * 0.1 * 30.4 };
            double total = gb.Sum(); if (!Finite(total)) return Need("Hours", "0 to 24 hours a day - e.g. 3 h HD or 30 min");
            return new List<string[]> {
                R(0, "A month", F(total, "0") + " GB", "Video at " + vName + " " + F(vRate, "0") + " GB an hour, video calls ~1 GB, online games ~0.1 GB (not counting game downloads and updates, often 50-150 GB each).", "i"),
                R(3, "Video", F(gb[0], "0") + " GB", "", "i"), R(3, "Calls", F(gb[1], "0") + " GB", "", "i"), R(3, "Games", F(gb[2], "0") + " GB", "", "i"),
                R(total > 1000 ? 1 : 3, "Plan", total > 1000 ? "over 1 TB - check your plan's cap" : "fits most capped plans above " + F(Math.Ceiling(total / 100) * 100, "0") + " GB", "", "i") };
        }

        // QA 21 Dec BUG-47: one table of video qualities - name, GB an hour, then every way it is written (2160p = 4K = UHD).
        // The first row that matches wins, so "ultra hd" and "full hd" are found before plain "hd"
        static readonly string[][] VideoRes = {
            new[] { "4K (2160p)", "7", "2160p", "4k", "uhd", "ultra hd" }, new[] { "1440p", "5", "1440p", "2k", "qhd" },
            new[] { "1080p", "3", "1080p", "fhd", "full hd" }, new[] { "HD (720p)", "3", "720p", "hd" }, new[] { "SD (480p)", "1", "480p", "sd" } };

        // hours a day from "2 h", "30 min", "4K 2 h" or a bare "3" - the 4 of 4K or the 1080 of 1080p is not a time (FRESH-024/075)
        static double Hours(string t)
        {
            t = (t ?? "").ToLowerInvariant(); var ms = Regex.Matches(t, @"(?<![0-9.,])(-?[0-9]+(?:[.,][0-9]+)?)\s*(hours?|hrs?|h|minutes?|mins?|m)(?![a-z])");
            /* T90-3: "3h30m" and "1 h 30 min" are summed - every part counts, not only the first */
            if (ms.Count > 0) { double sum = 0; foreach (Match m in ms) { double x; if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return double.NaN; sum += m.Groups[2].Value.StartsWith("m", StringComparison.Ordinal) ? x / 60 : x; } return sum; }
            return First(Regex.Replace(t, @"\b[0-9]+\s*k\b|\b[0-9]{3,4}\s*p[0-9]*\b", " "));
        }

        // ---------- is my plan fast enough for everyone at once?
        static readonly Dictionary<string, double[]> Uses = new Dictionary<string, double[]> {   /* Mbps down, up - what each thing needs to run smoothly */
            { "4k", new[] { 25.0, 0.2 } }, { "hd", new[] { 5.0, 0.1 } }, { "sd", new[] { 3.0, 0.1 } }, { "call", new[] { 4.0, 4.0 } }, { "game", new[] { 3.0, 1.0 } },
            { "stream", new[] { 1.0, 8.0 } }, { "work", new[] { 5.0, 2.0 } }, { "download", new[] { 50.0, 1.0 } }, { "browse", new[] { 2.0, 0.5 } } };
        // 19 Dec PC review: what one item is - "hd streams", "video calls", "4k tvs" name the use with more than one word; the most
        // specific word wins (a call over video, hd over stream), "video" alone is hd. "" when no word is known
        static readonly string[] ItemOrder = { "call", "4k", "sd", "hd", "stream", "game", "download", "work", "browse", "video" };
        internal static string PlanItem(string item)
        {
            var got = new HashSet<string>(StringComparer.Ordinal);
            foreach (var w0 in Regex.Split((item ?? "").ToLowerInvariant(), @"[^a-z0-9]+"))
            {
                string w = w0.TrimEnd('s'); if (w.EndsWith("ing", StringComparison.Ordinal) && w.Length > 5) w = w.Substring(0, w.Length - 3);   /* streams, streaming, meetings, browsing */
                if (w == "4" || w == "uhd") w = "4k"; if (w == "movie" || w == "netflix" || w == "tv" || w == "youtube") w = "video"; if (w == "gamer" || w == "gam") w = "game"; if (w == "zoom" || w == "team" || w == "meet" || w == "skype") w = "call"; if (w == "brows") w = "browse";
                got.Add(w);
            }
            foreach (var k in ItemOrder) if (got.Contains(k)) return k == "video" ? "hd" : k;
            return "";
        }
        public static List<string[]> Plan(string downText, string upText, string whoText)
        {
            double down = Speed(downText), up = Speed(upText);
            if (double.IsNaN(down) || down <= 0) return Need("Plan download", "type e.g. 300 Mbps");
            /* 19 Dec (T49-3): each item split on commas / "and"; a count is optional ("4k, call" = one of each) - nothing typed is dropped unseen */
            var parts = new List<Tuple<int, string>>();
            foreach (var item in Regex.Split((whoText ?? "").ToLowerInvariant(), @"[,;+]|\band\b|\s+(?=[0-9]+(?:\s*x\s*|\s+)[a-z0-9])"))   /* 21 Dec: a new count starts a new item too - "4 4k 2 gaming 3 zoom" is three ("4k" is a name: no space after its 4) */
            {
                var mm = Regex.Match(item.Trim(), @"^(?:(\d{1,3})\s*(?:x\s*)?\s+|(\d{1,3})\s*x\s*)?([a-z0-9]+(?:\s+[a-z0-9]+)*)$");
                if (!mm.Success || Regex.IsMatch(mm.Groups[3].Value, @"^[0-9]+\s"))   /* "1000 call": a count over 999 is named, not taken as one */ { if (item.Trim() != "") parts.Add(Tuple.Create(0, item.Trim())); continue; }
                string cnt = mm.Groups[1].Success ? mm.Groups[1].Value : mm.Groups[2].Success ? mm.Groups[2].Value : "1";
                parts.Add(Tuple.Create(int.Parse(cnt, CultureInfo.InvariantCulture), mm.Groups[3].Value));
            }
            if (parts.Count == 0) return Need("Busy at once", "type e.g. 2 4k, 1 call, 1 game (also: hd, sd, stream, work, download, browse)");
            double needD = 0, needU = 0; var unknown = new List<string>(); var what = new List<string>();
            foreach (var p in parts)
            {
                int n = p.Item1; string k = PlanItem(p.Item2); double[] u; if (n <= 0) { unknown.Add(p.Item2); continue; }
                if (!Uses.TryGetValue(k, out u)) { unknown.Add(p.Item2); continue; }
                needD += n * u[0]; needU += n * u[1]; what.Add(n + " " + k);
            }
            if (what.Count == 0) return Need("Busy at once", Said(string.Join(", ", unknown)) + " isn't something I can count - use up to 999 of: 4k, hd, sd, call, game, stream, work, download, browse");
            double dM = down / 1e6, uM = double.IsNaN(up) ? double.NaN : up / 1e6;
            int ok = unknown.Count > 0 ? 1 : 0;   /* FRESH-076: with something left out, green would be a guess */
            var rows = new List<string[]> {
                R(dM >= needD * 1.3 ? ok : dM >= needD ? 1 : 2, "Download", Bits(needD * 1e6) + " needed of your " + Bits(down) + (dM >= needD * 1.3 ? " - plenty" : dM >= needD ? " - tight; Wi-Fi usually gets less than the plan" : " - not enough at once"), "Plans are the most you'll get on a cable; Wi-Fi often delivers half to two thirds.", "i") };
            if (!double.IsNaN(uM)) rows.Add(R(uM >= needU * 1.3 ? ok : uM >= needU ? 1 : 2, "Upload", Bits(needU * 1e6) + " needed of your " + Bits(up) + (uM >= needU ? "" : " - calls and streams will break up first"), "", "i"));
            else rows.Add(R(3, "Upload", Bits(needU * 1e6) + " needed - type your plan's upload to check it", "", "i"));
            rows.Add(R(unknown.Count > 0 ? 1 : 3, "Counted", string.Join(", ", what) + (unknown.Count > 0 ? "  ·  not known, so not counted: " + string.Join(", ", unknown) : ""), unknown.Count > 0 ? "Known: " + string.Join(", ", Uses.Keys) + "." : "", "i"));
            return rows;
        }

        // ---------- one value in every unit: bits and bytes (decimal and binary), rates, time
        public static List<string[]> Units(string text)
        {
            string t = (text ?? "").Trim(); if (t == "") return Need("Value", "type e.g. 100 Mbps, 12 MB/s, 1 GiB or 90 min");
            var rows = new List<string[]>(); string u; double v = Parse2(t, out u); if (double.IsNaN(v)) return Need("Value", "type a number and a unit, e.g. 100 Mbps");
            if (u.Contains("/") || u.ToLowerInvariant().EndsWith("ps", StringComparison.Ordinal))
            {
                double bps = Speed(t); if (double.IsNaN(bps)) return Need("Value", "type e.g. 100 Mbps or 12 MB/s");
                rows.Add(R(0, "Bits", Bits(bps), "", "i")); rows.Add(R(0, "Bytes", ByteRate(bps), "", "i"));
                rows.Add(R(3, "Binary", F(bps / 8 / 1048576, "0.##") + " MiB/s - what some download managers show", "", "i"));
                rows.Add(R(3, "An hour", ByteSize(bps / 8 * 3600) + " · a day " + ByteSize(bps / 8 * 86400), "", "i"));
            }
            else if (!double.IsNaN(Size(t)) || Regex.IsMatch(u, @"^(Kb|Mb|Gb|Tb|kbit|Mbit|Gbit|bit|bits)$", RegexOptions.IgnoreCase))
            {
                double bytes = Size(t); if (double.IsNaN(bytes)) { double mult = u.StartsWith("T", StringComparison.OrdinalIgnoreCase) ? 1e12 : u.StartsWith("G", StringComparison.OrdinalIgnoreCase) ? 1e9 : u.StartsWith("M", StringComparison.OrdinalIgnoreCase) ? 1e6 : u.StartsWith("K", StringComparison.OrdinalIgnoreCase) ? 1e3 : 1; bytes = v * mult / 8; }
                rows.Add(R(0, "Decimal", ByteSize(bytes) + " (what drive makers and networks use)", "", "i"));
                rows.Add(R(0, "Binary", BinSize(bytes) + " (what Windows shows, though it writes GB)", "", "i"));
                rows.Add(R(3, "Bits", Bits(bytes * 8).Replace("ps", "") + " · " + (bytes * 8 < 9.2e18 ? (Whole(bytes * 8) ? I((long)Math.Round(bytes * 8)) : F(bytes * 8, "0.##")) : (bytes * 8).ToString("0.###e0", CultureInfo.InvariantCulture)) + " bits", "", "i"));
            }
            else
            {
                double s = Time(t); if (double.IsNaN(s)) return Need("Value", "use a size (GB, GiB, Mb), a speed (Mbps, MB/s) or a time (ms, s, min, h)");
                rows.Add(R(0, "Time", Dur(s), "", "i")); rows.Add(R(3, "In seconds", F(s, "0.######") + " s", "", "i")); rows.Add(R(3, "In ms", F(s * 1000, "0.###") + " ms", "", "i"));
            }
            return rows;
        }
        static string BinSize(double b) { return b >= 1099511627776 ? F(b / 1099511627776, "0.##") + " TiB" : b >= 1073741824 ? F(b / 1073741824, "0.##") + " GiB" : b >= 1048576 ? F(b / 1048576, "0.##") + " MiB" : b >= 1024 ? F(b / 1024, "0.##") + " KiB" : F(b, "0") + " bytes"; }

        // ---------- E1 / T1 timeslots
        public static List<string[]> Tdm(string lineText, string slotsText)
        {
            string l = (lineText ?? "").ToLowerInvariant(); bool e1 = l.Contains("e1"), t1 = l.Contains("t1") || l.Contains("ds1");
            if (!e1 && !t1) return Need("Line", "type E1 or T1");
            int max = e1 ? 31 : 24; double n = First(slotsText); int ts = string.IsNullOrWhiteSpace(slotsText) ? (e1 ? 30 : 24) : double.IsNaN(n) ? -1 : Whole(n) ? (int)n : -1;   /* FRESH-027: 2.9 slots isn't 2 */
            if (ts < 1 || ts > max) return Need("Timeslots", "1 to " + max + " on " + (e1 ? "an E1" : "a T1"));
            var rows = new List<string[]> {
                R(0, "Bandwidth", I(ts * 64) + " kbps for " + ts + " timeslot" + (ts == 1 ? "" : "s"), "Each timeslot (DS0) is 8 bits × 8000 frames a second = 64 kbps.", "i"),
                R(3, "The line", e1 ? "2,048 kbps: 32 × 64k - slot 0 is framing, slot 16 usually signalling, 30 for voice" : "1,544 kbps: 24 × 64k + 8k framing bit", "", "i") };
            if (t1) rows.Add(R(3, "Robbed-bit", I(ts * 56) + " kbps if the line steals a bit for signalling (56k per slot)", "", "i"));
            rows.Add(R(3, "Calls", ts + " uncompressed G.711 call" + (ts == 1 ? "" : "s") + (e1 && ts == 31 ? " (if slot 16 isn't signalling)" : ""), "", "i"));
            return rows;
        }

        // ---------- jitter buffer from packet delay variation
        public static List<string[]> JitterBuf(string pdvText, string ptimeText, string codecText)
        {
            var pd = Nums(pdvText); if (pd.Length == 0) return Need("Delay variation", "type e.g. 30 ms, or the measured range 20-70 ms");
            var tj = Regex.Match(pdvText ?? "", @"^\s*([0-9]{1,3}),([0-9]{2})(?![0-9])\s*[a-zµμ]*\s*$", RegexOptions.IgnoreCase);
            if (tj.Success && int.Parse(tj.Groups[2].Value, CultureInfo.InvariantCulture) > int.Parse(tj.Groups[1].Value, CultureInfo.InvariantCulture) && tj.Groups[1].Length > 1) return Need("Delay variation", Said(pdvText) + " could be one number or a range - type " + tj.Groups[1].Value + "." + tj.Groups[2].Value + " ms, or " + tj.Groups[1].Value + "-" + tj.Groups[2].Value + " ms");
            var ts3 = Regex.Match(pdvText ?? "", @"^\s*([1-9][0-9]{0,2}) ([0-9]{3}(?:[.,][0-9]+)?)\s*[a-zµμ]*\s*$", RegexOptions.IgnoreCase);
            if (ts3.Success) return Need("Delay variation", Said(pdvText) + " could be one number or a range - type " + ts3.Groups[1].Value + ts3.Groups[2].Value.Replace(',', '.') + " ms, or " + ts3.Groups[1].Value + "-" + ts3.Groups[2].Value.Replace(',', '.') + " ms");
            if (pd.Length > 2) return Need("Delay variation", "one number, or a range of two - e.g. 30 ms, or 20-70 ms");   /* bug-hunt L-126 */
            if (pd.Any(x => x < 0)) return Need("Delay variation", "can't be negative - e.g. 30 ms, or 20-70 ms");   /* FRESH-028 */
            /* the unit counts: ms (or none), s or µs - one for both ends, or one each ("0.02 s - 70 ms") */
            var ju = Regex.Matches((pdvText ?? "").ToLowerInvariant(), "[a-zµμ]+").Cast<Match>().Select(x => x.Value).Where(x => !Regex.IsMatch(x, "^(?:to|and|or|of|from|between|about|around|up|avg|average|jitter|variation)$")).ToList();
            Func<string, double> jms = x => Regex.IsMatch(x, "^(?:ms|msecs?|millis|milliseconds?)$") ? 1 : Regex.IsMatch(x, "^(?:s|secs?|seconds?)$") ? 1000 : Regex.IsMatch(x, "^(?:us|µs|μs|microseconds?)$") ? 0.001 : double.NaN;
            if (ju.Count > pd.Length || ju.Any(x => double.IsNaN(jms(x)))) return Need("Delay variation", Said(pdvText) + " - type it in ms, e.g. 30 ms, or 20-70 ms");
            for (int i = 0; i < pd.Length && ju.Count > 0; i++) { double k = jms(ju[Math.Min(i, ju.Count - 1)]); if (k != 1) pd[i] = Math.Round(pd[i] * k, 6); }
            double pdv = pd.Length >= 2 ? Math.Abs(pd[1] - pd[0]) : pd[0];
            /* QA 21 Dec BUG-50: a unit on the packet time counts ("0.02 s" is 20 ms); a plain number stays ms - and the result says which */
            string ptt = (ptimeText ?? "").Trim(); double pt; string ptHow;
            if (ptt == "") { pt = 20; ptHow = "assumed"; } else if (Bare(ptt)) { pt = Num1(ptt); ptHow = "a plain number is ms"; } else { pt = Time(ptt) * 1000; ptHow = "from " + ptt; }
            if (!Finite(pt) || pt <= 0) return Need("Packet time", "more than 0 - usually 20 ms (a plain number is ms; 0.02 s works too)");   /* FRESH-051 */
            pt = Math.Round(pt, 6);
            double buf = Math.Ceiling(pdv * 1.5 / pt) * pt; if (buf < pt) buf = pt;
            string c = (codecText ?? "").ToLowerInvariant(); double cd = c.Contains("729") ? 5 : c.Contains("opus") ? 6.5 : 1;   /* the codec's look-ahead, ms - the frame itself is the packet time, counted once */
            bool known = c.Trim() == "" || c.Contains("729") || c.Contains("opus") || c.Contains("711") || c.Contains("pcm");   /* FRESH-052 */
            double net = pd.Length >= 2 ? Math.Min(pd[0], pd[1]) : 40;
            double m2e = cd + pt + net + buf; if (!Finite(buf, m2e)) return Need("Delay variation", "type e.g. 30 ms, or the measured range 20-70 ms");
            return new List<string[]> {
                R(0, "Buffer", F(buf, "0.##") + " ms (" + F(buf / pt, "0") + (F(buf / pt, "0") == "1" ? " packet of " : " packets of ") + F(pt, "0.##") + " ms)", "About 1.5 × the delay variation, rounded up to whole packets - big enough that late packets still play.", "i"),
                R(m2e > 400 ? 2 : m2e > 150 ? 1 : 0, "Mouth to ear", "about " + F(m2e, "0") + " ms" + (m2e > 400 ? " - people will talk over each other" : m2e > 150 ? " - noticeable; ITU G.114 says keep under 150 ms" : " - fine"), "Codec + packet time + network delay" + (pd.Length < 2 ? " (40 ms assumed)" : "") + " + buffer." + (known ? "" : " The delay of " + (codecText ?? "").Trim() + " isn't in my table - 1 ms assumed; most compressed codecs add 20-40 ms."), "i"),
                R(3, "Packet time", F(pt, "0.##") + " ms (" + ptHow + ")", "", "i"),
                R(3, "Too small", "packets that arrive later than the buffer are dropped - choppy audio even with 0% network loss", "", "i") };
        }
    }
}
