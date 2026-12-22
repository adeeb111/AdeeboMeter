// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // Money, commodity and game maths (Adeeb, 14 Nov). Arithmetic only - nothing is sent, nothing is advice: these say what
    // the numbers give, never what to do. Currency uses the Bank of Canada rates the Trading page already keeps.
    static partial class Calc
    {
        // round 6 CN-1: one number as people type it - 1,234.5 and 1.234,5 and 1 234,5 are all the same; a lone comma with one or two
        // digits after it (1,5 · 10,25 · 0,99) is a decimal comma, never a thousands mark (it used to make 1,5 into 15)
        internal static double P(string t)
        {
            // a mark counts only when a digit follows: "50, 45" is 50, not 50.45 (review 24 Nov)
            var m = Regex.Match(t ?? "", @"-?[0-9](?:[0-9]|[.,\u00A0\u202F ](?=[0-9]))*"); if (!m.Success) return double.NaN;
            string x = Regex.Replace(m.Value, @"[\u00A0\u202F ]", ""); int lc = x.LastIndexOf(','), ld = x.LastIndexOf('.');
            if (lc >= 0 && ld >= 0) x = lc > ld ? x.Replace(".", "").Replace(',', '.') : x.Replace(",", "");
            else if (lc >= 0) x = Regex.IsMatch(x, @"^-?[1-9]\d{0,2}(,\d{3})+$") ? x.Replace(",", "") : x.IndexOf(',') == lc ? x.Replace(',', '.') : x.Replace(",", "");
            else if (ld >= 0 && x.IndexOf('.') != ld) x = x.Replace(".", "");   /* 1.000.000 */
            var ex = Regex.Match((t ?? "").Substring(m.Index + m.Length), @"^[eE][+-]?[0-9]+"); if (ex.Success) x += ex.Value;   /* 19 Dec: "1e3" is 1000, not 1 */
            double v; return double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
        }
        // QA 21 Dec round 4 (BUG-82..89): ONE strict reader for every calculator in this file. A box holds one number, and all of it
        // has to read: ".5" is 0.5 (not 5), "1.2.3" is nothing (not 123), "- $5" is minus five, "12abc" is nothing. Unreadable text is
        // answered with a row naming the box - never a silent zero or default; NaN/Infinity and anything over a trillion are refused.
        // A number: 1,234.5 · 1.234,5 · 1.000.000 · 1 000,5 (one box only) · 1,5 (decimal comma) · .5 · 1e3
        const string MNumG = @"\d{1,3}(?:,\d{3})+(?:\.\d+)?(?!\d)|\d{1,3}(?:\.\d{3}){2,}(?:,\d+)?(?!\d)|\d{1,3}\.\d{3},\d+|";
        const string MNumS = @"\d{1,3}(?:[ \u00A0\u202F]\d{3})+(?:[.,]\d+)?(?!\d)|";
        const string MNumP = @"\d+(?:[.,]\d+)?|\.\d+)(?:[eE][+-]?\d+)?(?![.,]?\d)";
        const string MCurPre = @"(?:US\$|CA\$|C\$|AU\$|A\$|\$|€|£|¥)", MCurSuf = @"(?:(?:USD|CAD|EUR|GBP|JPY|AUD|dollars?)\b)";
        const double MMax = 1e12;   /* a trillion: bigger than any account, price or amount these sums are for */
        static readonly Regex MNumRx = new Regex(@"^\s*(?<s1>[+-]?)\s*(?<c1>" + MCurPre + @")?\s*(?<s2>[+-]?)\s*(?<n>(?:" + MNumG + MNumS + MNumP + @")\s*(?<pc>%?)\s*(?<c2>" + MCurSuf + @")?\s*"
            + @"(?:(?<u>years?|yrs?|months?|shares?|contracts?|ticks?|hz|ms|milliseconds?|s|secs?|seconds?|mins?|minutes?|x|times)\b)?\s*(?:(?:(?:a|an|per)\s+|/\s*)(?<per>[a-z][a-z .³]*))?$", RegexOptions.IgnoreCase);
        static readonly Regex MFeeRx = new Regex(@"\G\s*(?:(?:[;,+]|and\b)\s*)?(?<s1>[+-]?)\s*" + MCurPre + @"?\s*(?<s2>[+-]?)\s*(?<n>(?:" + MNumG + MNumP + @")\s*(?:(?<p>%)(?:\s*fx\b)?)?\s*" + MCurSuf + "?", RegexOptions.IgnoreCase);
        // the digits as typed -> a double: the last mark of two kinds is the decimal one; commas in threes are thousands; one comma is decimal
        static double MConv(string n, string s1, string s2)
        {
            if (s1 != "" && s2 != "") return double.NaN;   /* "--5", "-$-5" */
            string x = Regex.Replace(n, @"[ \u00A0\u202F]", ""), ex = ""; var em = Regex.Match(x, @"[eE][+-]?\d+$"); if (em.Success) { ex = em.Value; x = x.Substring(0, em.Index); }
            int lc = x.LastIndexOf(','), ld = x.LastIndexOf('.');
            if (lc >= 0 && ld >= 0) x = lc > ld ? x.Replace(".", "").Replace(',', '.') : x.Replace(",", "");
            else if (lc >= 0) x = Regex.IsMatch(x, @"^[1-9]\d{0,2}(,\d{3})+$") ? x.Replace(",", "") : x.Replace(',', '.');   /* "0,125" is an eighth */
            else if (ld >= 0 && x.IndexOf('.') != ld) x = x.Replace(".", "");   /* 1.000.000 */
            double v; if (!double.TryParse(x + ex, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v)) return double.NaN;
            return s1 == "-" || s2 == "-" ? -v : v;
        }
        // one box -> its number, NaN when empty or when any of it doesn't read
        internal static double MNum(string t)
        {
            t = t ?? ""; if (t.Trim() == "" || t.Length > 200) return double.NaN;
            var m = MNumRx.Match(t); if (!m.Success) return double.NaN;
            return MConv(m.Groups["n"].Value, m.Groups["s1"].Value, m.Groups["s2"].Value);
        }
        // what was typed around the number, in one short key: "%", "$", " months", " /share" ("0.5% per month" is "% /month"); cur = the currency named
        static string MKey(string t, out string cur, out string per)
        {
            var m = MNumRx.Match(t ?? ""); cur = Cur((m.Groups["c1"].Success ? m.Groups["c1"] : m.Groups["c2"]).Value); if (cur.StartsWith("DOLLAR", StringComparison.Ordinal)) cur = "$";
            per = m.Groups["per"].Value.Trim(' ', '.').ToLowerInvariant();
            return m.Groups["pc"].Value + (cur != "" ? "$" : "") + (m.Groups["u"].Success ? " " + m.Groups["u"].Value.ToLowerInvariant() : "") + (per != "" ? " /" + per : "");
        }
        const string KMoney = @"\$?", KPrice = @"\$?(?: /(?:shares?|units?|coins?|tokens?))?", KShares = @"(?: (?:shares?|contracts?))?";
        // sets of (box name, its text, the keys it takes, an example): a unit or period the box doesn't work in is refused by name, never dropped
        // ("0.5% per month" was used as 0.5% a year, "24 months" as 24 years)
        static List<string[]> MOnly(params string[] q)
        {
            for (int i = 0; i + 3 < q.Length; i += 4)
            {
                string cur, per; if (string.IsNullOrWhiteSpace(q[i + 1])) continue;
                if (!Regex.IsMatch(MKey(q[i + 1], out cur, out per), "^(?:" + q[i + 2] + ")$")) return Need(q[i], "\"" + MClip(q[i + 1]) + "\" doesn't fit this box - type " + q[i + 3]);
            }
            return null;
        }
        static string MClip(string t) { t = (t ?? "").Trim(); return t.Length > 24 ? t.Substring(0, 24) + "..." : t; }
        // pairs of (box name, its text): the first box with text that isn't one readable number, or is too big, as a ready answer
        static List<string[]> MUnread(params string[] boxText)
        {
            for (int i = 0; i + 1 < boxText.Length; i += 2)
            {
                string t = boxText[i + 1]; if (string.IsNullOrWhiteSpace(t)) continue;
                double v = MNum(t);
                if (double.IsNaN(v)) return Need(boxText[i], "\"" + MClip(t) + "\" isn't one number - type e.g. 1000, 0.5 or 2%");
                if (Math.Abs(v) > MMax) return Need(boxText[i], "too big - up to a trillion (1,000,000,000,000)");
            }
            return null;
        }
        // every result finite and under 1,000 trillion - or the answer is "too big", never NaN or Infinity (BUG-86)
        static bool MFine(params double[] v) { foreach (var x in v) if (double.IsNaN(x) || double.IsInfinity(x) || Math.Abs(x) > 1e15) return false; return true; }
        // the fees box: one flat fee and any percentages (they add up: 0.5% commission + 0.25% fx = 0.75%); null = read, else why not
        static string MFees(string t, out double flat, out double pct)
        {
            flat = 0; pct = 0; t = t ?? ""; if (t.Trim() == "") return null;
            if (t.Length > 200) return "too long - e.g. 9.99, 0.5% or 9.99 + 0.5%";
            int pos = 0, flats = 0;
            for (int k = 0; k < 20; k++)   /* bounded: each piece eats at least one digit */
            {
                if (t.Substring(pos).Trim() == "") break;
                var m = MFeeRx.Match(t, pos); if (!m.Success || m.Length == 0) return "can't read \"" + MClip(t.Substring(pos)) + "\" - type e.g. 9.99, 0.5% or 9.99 + 0.5%";
                pos += m.Length;
                double v = MConv(m.Groups["n"].Value, m.Groups["s1"].Value, m.Groups["s2"].Value);
                if (double.IsNaN(v)) return "can't read \"" + MClip(m.Value) + "\" - type e.g. 9.99, 0.5% or 9.99 + 0.5%";
                if (v < 0) return "can't be negative - e.g. 9.99 or 0.5%";
                if (v > MMax) return "too big - up to a trillion";
                if (m.Groups["p"].Success) pct += v / 100; else { flat = v; flats++; }
                if (k == 19 && t.Substring(pos).Trim() != "") return "too many fees - one flat fee and/or percentages";
            }
            if (flats > 1) return "one flat fee and/or one percentage - e.g. 9.99, 0.5%, or 9.99 + 0.5%";   /* bug-hunt L-134: a second number isn't ignored */
            return null;
        }
        // a list (prices, share counts) as the lists it can be: ';' or spaces between entries leave one; "50,45" is one number or two entries, and
        // "50,45 40,20" two or four. The caller takes the one that fits the other box, or asks - never one of them unsaid
        static List<List<string>> MLists(string t)
        {
            var r = new List<List<string>>(); t = (t ?? "").Trim().TrimEnd(',', ';').Trim(); if (t == "") { r.Add(new List<string>()); return r; }
            bool semi = t.IndexOf(';') >= 0, sp = Regex.IsMatch(t, @"\s");
            var a = (semi ? t.Split(';') : sp ? Regex.Split(t, @"\s*,\s+|\s+") : new[] { t }).Select(Grouped).ToList(); var b = semi ? a : Regex.Split(t, @"[\s,]+").ToList();
            if (a.All(x => !double.IsNaN(MNum(x)))) r.Add(a);
            if (b.Count != a.Count && b.All(x => Regex.IsMatch(x, @"^[$€£]?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?$") && MNum(x) > 0)) r.Add(b);
            if (r.Count == 0) r.Add(sp || semi ? a : t.Split(',').ToList());
            return r;
        }
        // Every entry has to read - a bad one is named, never dropped, so two lists stay paired entry by entry (BUG-88)
        static List<double> MList(List<string> parts, out string err)
        {
            err = null; var r = new List<double>(); if (parts.Count > 100) { err = "up to 100 entries"; return null; }
            for (int i = 0; i < parts.Count; i++)
            {
                double v = MNum(parts[i]);
                if (double.IsNaN(v)) { err = "entry " + (i + 1) + " (\"" + MClip(parts[i]) + "\") isn't a number - every entry has to read, e.g. 50, 45, 40"; return null; }
                if (Math.Abs(v) > MMax) { err = "entry " + (i + 1) + " is too big - up to a trillion"; return null; }
                r.Add(v);
            }
            return r;
        }
        static string M(double v) { return (v < 0 ? "-$" : "$") + Math.Abs(v).ToString(Math.Abs(v) >= 1000 ? "N0" : "N2", CultureInfo.CurrentCulture); }
        // a price: cents at any size, and more digits under a dollar ($0.004 isn't $0.00)
        static string Mp(double v) { return (v < 0 ? "-$" : "$") + Math.Abs(v).ToString(Math.Abs(v) >= 1 || v == 0 ? "N2" : Small(v, 2), CultureInfo.CurrentCulture); }
        static string Small(double v, int least) { int d = Math.Min(12, Math.Max(least, 3 - (int)Math.Floor(Math.Log10(Math.Abs(v))))); return "0." + new string('0', least) + new string('#', d - least); }   /* v isn't 0 */
        static string Qty(double v) { return v.ToString("#,##0.########", CultureInfo.CurrentCulture); }   /* 0.4 shares, never "0" */
        static string Pc(double v) { return (v > 0 ? "+" : "") + v.ToString("0.##", CultureInfo.CurrentCulture) + "%"; }
        const string Edu = "The numbers only - not advice.";

        // ---------- currency: amount from one currency to another through the Canadian dollar (Bank of Canada, indicative)
        public static List<string[]> FxConv(string amountText, string from, string to, string markupText)
        {
            var bad = MUnread("Amount", amountText, "Markup", markupText); if (bad != null) return bad;   /* QA 21 Dec round 4: one strict reader */
            double amt = MNum(amountText); if (double.IsNaN(amt)) return Need("Amount", "type e.g. 1000");
            if (amt < 0) return Need("Amount", "can't be negative - e.g. 1000");   /* bug-hunt L-131 */
            string ac, aper, ak = MKey(amountText, out ac, out aper); if (!Regex.IsMatch(ak, "^" + KMoney + "$")) return Need("Amount", "\"" + MClip(amountText) + "\" doesn't fit this box - type e.g. 1000");
            bad = MOnly("Markup", markupText, "%?", "e.g. 2.5%"); if (bad != null) return bad;
            from = Cur(from); to = Cur(to);   /* bug-hunt L-132: "US$" and "CA$" as well as USD and CAD */
            string fc = from == "" ? "CAD" : from;
            if (ac != "" && ac != fc && !(ac == "$" && !Regex.IsMatch(fc, "^(?:EUR|GBP|JPY|CNY|CHF|INR)$")) && !((amountText ?? "").Contains("¥") && fc == "CNY")) return Need("Amount", "\"" + MClip(amountText) + "\" isn't in " + fc + " - make the amount and From the same currency");
            Trading.LoadFx(); List<Trading.Rate> rates; lock (Trading.Rates) rates = Trading.Rates.ToList();
            Func<string, double> cad = c => { c = (c ?? "").Trim().ToUpperInvariant(); if (c == "CAD" || c == "") return 1; var r = rates.FirstOrDefault(x => x.Code == c); return r == null ? double.NaN : r.Cad; };
            double a = cad(from), b = cad(to);
            if (double.IsNaN(a) || double.IsNaN(b)) return new List<string[]> { R(1, "Rates", rates.Count == 0 ? "no Bank of Canada rates on this PC yet - open the Trading page once (Settings > Streaming & trading > Day's numbers on)" : "no rate for " + (double.IsNaN(a) ? from : to), "", "i") };
            double mid = amt * a / b, mk = MNum(markupText); if (double.IsNaN(mk)) mk = 2.5;
            if (!MFine(mid, a / b)) return Need("Amount", "too big to work out");
            if (mk < 0 || mk >= 100) return Need("Markup", "0 to under 100% - banks charge about 2-3%");   /* FRESH-056 */
            var day = rates.Count > 0 ? rates.Max(x => x.Day) : DateTime.Today;
            return new List<string[]> {
                R(0, "At the official rate", amt.ToString("N2", CultureInfo.CurrentCulture) + " " + from + " = " + mid.ToString("N2", CultureInfo.CurrentCulture) + " " + to, "Bank of Canada, " + day.ToString(AdeeboMeter.Draw.Loc("d MMM"), CultureInfo.CurrentCulture) + " - indicative, nobody trades at exactly this.", "i"),
                R(1, "What a bank usually gives", (mid * (1 - mk / 100)).ToString("N2", CultureInfo.CurrentCulture) + " " + to + "  (" + mk.ToString("0.##", CultureInfo.CurrentCulture) + "% markup)", "The markup is the real fee - often 2-3% at a bank, under 1% at a currency broker.", "i"),
                R(3, "Rate", "1 " + from + " = " + (a / b).ToString("0.0000", CultureInfo.CurrentCulture) + " " + to, "", "i") };
        }
        static string Cur(string c)
        {
            c = (c ?? "").Trim().ToUpperInvariant().Replace(" ", "");
            return c == "US$" || c == "$US" || c == "USD$" ? "USD" : c == "CA$" || c == "C$" || c == "CAD$" || c == "$CA" ? "CAD" : c == "A$" || c == "AU$" ? "AUD" : c == "€" ? "EUR" : c == "£" ? "GBP" : c == "¥" ? "JPY" : c;
        }
        // ---------- profit, loss and break-even with fees
        public static List<string[]> Pnl(string buyText, string sellText, string sharesText, string feesText)
        {
            var bad = MUnread("Buy price", buyText, "Sell price", sellText, "Shares", sharesText); if (bad != null) return bad;   /* QA 21 Dec round 4 */
            bad = MOnly("Buy price", buyText, KPrice, "e.g. 150", "Sell price", sellText, KPrice, "e.g. 165", "Shares", sharesText, KShares, "e.g. 20"); if (bad != null) return bad;
            double buy = MNum(buyText), sell = MNum(sellText), n = MNum(sharesText); if (double.IsNaN(buy) || double.IsNaN(n) || n <= 0 || buy <= 0) return Need("Buy price and shares", "type e.g. 150 and 20 - both above 0");   /* FRESH-077 */
            double comm, fx; string fe = MFees(feesText, out comm, out fx); if (fe != null) return Need("Fees", fe);   /* BUG-82..85: ".5%", two percentages, "- $5", junk - read whole or refused */
            if (fx >= 1) return Need("Fees", "the percentages add up to 100% or more - they have to be under 100%");   /* FRESH-030 */
            if (!double.IsNaN(sell) && sell <= 0) return Need("Sell price", "above 0 - or leave it empty for the break-even only");   /* bug-hunt L-133 */
            double cost = buy * n * (1 + fx) + comm, be = (buy * n * (1 + fx) + 2 * comm) / (n * (1 - fx));
            if (!MFine(cost, be, buy * n, double.IsNaN(sell) ? 0 : sell * n)) return Need("Buy price and shares", "too big to work out - keep the total under 1,000 trillion");   /* BUG-86 */
            var rows = new List<string[]> { R(3, "You pay", M(cost) + " (" + M(buy * n) + " + fees " + M(cost - buy * n) + ")", "", "i"), R(0, "Break-even sell price", Mp(be) + "  (" + Pc((be / buy - 1) * 100) + " just to cover the fees)", Edu, "i") };
            if (!double.IsNaN(sell)) { double back = sell * n * (1 - fx) - comm, pl = back - cost; rows.Insert(0, R(pl >= 0 ? 0 : 2, pl >= 0 ? "Profit" : "Loss", M(pl) + "  (" + Pc(pl / cost * 100) + ")", "Selling at " + Mp(sell) + " brings " + M(back) + " after fees.", "i")); }
            return rows;
        }
        // ---------- position size from the risk you'll accept
        public static List<string[]> PosSize(string accText, string riskText, string entryText, string stopText)
        {
            var bad = MUnread("Account", accText, "Risk", riskText, "Entry price", entryText, "Stop price", stopText); if (bad != null) return bad;   /* QA 21 Dec round 4 */
            bad = MOnly("Account", accText, KMoney, "e.g. 20000", "Risk", riskText, "%?(?: /trade)?", "a percent, e.g. 1%", "Entry price", entryText, KPrice, "e.g. 50", "Stop price", stopText, KPrice, "e.g. 47"); if (bad != null) return bad;
            double acc = MNum(accText), risk = MNum(riskText), e = MNum(entryText), s = MNum(stopText);
            if (double.IsNaN(acc) || double.IsNaN(e) || double.IsNaN(s) || e == s) return Need("Account, entry and stop", "type e.g. 20000, 1%, 50 and 47");
            if (double.IsNaN(risk)) risk = 1;
            if (acc <= 0) return Need("Account", "more than 0");   /* FRESH-055 */
            if (risk <= 0 || risk > 100) return Need("Risk", "more than 0 and at most 100% of the account");   /* FRESH-031 */
            if (e <= 0 || s < 0) return Need("Entry and stop", "prices above 0");   /* FRESH-078 */
            double cash = acc * risk / 100, per = Math.Abs(e - s);
            if (cash / per > 1e9) return Need("Entry and stop", "further apart - that's over a billion shares");   /* bug-hunt ML-64: no overflow into a negative count */
            /* BUG-87: whole shares in decimal - in double 10 / (1.10 - 1.00) is 99.999..., floored to 99 instead of 100 */
            decimal dper = Math.Abs((decimal)e - (decimal)s); if (dper == 0m) return Need("Entry and stop", "further apart");
            long n = (long)Math.Floor((decimal)acc * (decimal)risk / 100m / dper); double pos = n * e;
            if (!MFine(pos, cash)) return Need("Account, entry and stop", "too big to work out");
            var rows = new List<string[]> { R(0, "Shares", n.ToString("N0", CultureInfo.CurrentCulture) + " - each loses " + Mp(per) + " if the stop is hit", "Risking " + M(cash) + " (" + risk.ToString("0.##", CultureInfo.CurrentCulture) + "% of " + M(acc) + "). " + Edu, "i"),
                R(pos > acc ? 1 : 3, "Position", M(pos) + " = " + (pos / acc * 100).ToString("0", CultureInfo.CurrentCulture) + "% of the account" + (pos > acc ? " - more than you have (borrowed money)" : ""), "A stop isn't guaranteed: a price that jumps (gaps) can skip right past it.", "i") };
            return rows;
        }
        // ---------- average cost of buying in steps
        public static List<string[]> AvgCost(string pricesText, string sharesText)
        {
            if ((pricesText ?? "").Length > 2000 || (sharesText ?? "").Length > 2000) return Need("Prices and shares", "too long - up to 100 entries");
            var pr = MLists(pricesText); var sr = MLists(sharesText); var fit = (from x in pr from y in sr where y.Count == 0 || x.Count == y.Count select Tuple.Create(x, y)).ToList();
            if (fit.Count > 1) return Need("Prices", Said(pricesText) + " could be " + pr[0].Count + " price" + (pr[0].Count == 1 ? "" : "s") + " or " + pr[1].Count + " - type decimals with a dot, and a space after each comma of a list");
            var pp = fit.Count == 1 ? fit[0].Item1 : pr[0]; var np = fit.Count == 1 ? fit[0].Item2 : sr[0]; var notes = new List<string>();
            foreach (var x in pp) { string w = Unsure('p', x, notes); if (w != null) return Need("Prices", w); }
            foreach (var x in np) { string w = Unsure('n', x, notes); if (w != null) return Need("Shares", w); }
            string pe, ne; var p = MList(pp, out pe); if (pe != null) return Need("Prices", pe);   /* BUG-88: a bad entry is named, never dropped - the lists stay paired */
            var n = MList(np, out ne); if (ne != null) return Need("Shares", ne);
            if (p.Count == 0) return Need("Prices", "type the prices you bought at, e.g. 50, 45, 40");
            if (n.Count == 0) n = p.Select(z => 1.0).ToList();
            if (n.Count != p.Count) return Need("Shares", p.Count + (p.Count == 1 ? " price but " : " prices but ") + n.Count + (n.Count == 1 ? " share count" : " share counts") + " - one count for each price");   /* FRESH-032 */
            if (p.Any(z => z <= 0)) return Need("Prices", "above 0");
            if (n.Any(z => z <= 0)) return Need("Shares", "more than 0 each time - a sale isn't a buy");   /* FRESH-079 */
            int k = p.Count;
            double tot = 0, sh = 0; for (int i = 0; i < k; i++) { tot += p[i] * n[i]; sh += n[i]; }
            if (sh <= 0) return Need("Shares", "type how many each time");
            if (!MFine(tot, sh, tot / sh)) return Need("Prices and shares", "too big to work out");   /* BUG-86 */
            var rows = new List<string[]> { R(0, "Average cost", Mp(tot / sh) + " a share", k + (k == 1 ? " buy, " : " buys, ") + Qty(sh) + (Qty(sh) == "1" ? " share, " : " shares, ") + M(tot) + " in all. " + Edu, "i"), R(3, "Lowest and highest", Mp(p.Take(k).Min()) + " - " + Mp(p.Take(k).Max()), "", "i") }; ReadAs(rows, notes); return rows;
        }
        // ---------- compound growth with monthly additions
        /* the rate is what the money really grows in a year: 8% on 10,000 is 10,800 after one year. Each month gets the twelfth root of that */
        public static double[] Compound(double start, double monthly, double ratePct, int years)
        {
            var v = new double[years + 1]; double bal = start, r = Math.Pow(1 + ratePct / 100, 1 / 12.0) - 1; v[0] = bal;
            for (int y = 1; y <= years; y++) { for (int m = 0; m < 12; m++) bal = bal * (1 + r) + monthly; v[y] = bal; }
            return v;
        }
        public static List<string[]> CompoundCalc(string startText, string monthlyText, string rateText, string yearsText)
        {
            var bad = MUnread("Start with", startText, "Add each month", monthlyText, "Rate", rateText, "Years", yearsText); if (bad != null) return bad;   /* BUG-89: "1.2.3" isn't 123 */
            bad = MOnly("Start with", startText, KMoney, "e.g. 5000", "Add each month", monthlyText, KMoney + "(?: /(?:month|mo))?", "the amount for one month, e.g. 300", "Rate", rateText, "%?(?: /(?:year|yr|y|annum))?", "the percent a year, e.g. 6%", "Years", yearsText, "(?: (?:years?|yrs?))?", "whole years, e.g. 20"); if (bad != null) return bad;
            double s = MNum(startText), m = MNum(monthlyText), r = MNum(rateText), y = MNum(yearsText);
            if (double.IsNaN(s)) s = 0; if (double.IsNaN(m)) m = 0; if (double.IsNaN(r) || double.IsNaN(y) || y < 1 || y > 60) return Need("Rate and years", "type e.g. 6% and 20 years");
            if (!Whole(y)) return Need("Years", "whole years, 1 to 60");   /* FRESH-033 */
            if (r <= -100) return Need("Rate", "has to be more than -100% a year");   /* FRESH-080 */
            if (s < 0 || m < 0) return Need("Start and monthly", "can't be negative - e.g. 1000 and 200");   /* bug-hunt L-135 */
            var v = Compound(s, m, r, (int)y); double put = s + m * 12 * (int)y, end = v[v.Length - 1];
            if (double.IsInfinity(end) || double.IsNaN(end) || end > 1e15) return Need("Rate", "at " + r.ToString("0.##", CultureInfo.CurrentCulture) + "% a year the result is too big to show - try a realistic rate (stocks have averaged under 10%)");   /* bug-hunt L-136 */
            var rows = new List<string[]> { R(0, "After " + (int)y + (y == 1 ? " year" : " years"), M(end), "You put in " + M(put) + "; growth " + M(end - put) + ". A steady " + r.ToString("0.##", CultureInfo.CurrentCulture) + "% a year is an assumption - real returns go up and down. " + Edu, "i"),
                R(3, "Doubles about every", r > 0 ? (72 / r).ToString("0.#", CultureInfo.CurrentCulture) + ((72 / r).ToString("0.#", CultureInfo.InvariantCulture) == "1" ? " year" : " years") + " (rule of 72)" : "-", "", "i") };
            if (r > 0 && r <= 100) rows.Add(R(3, "Quoted as compounded monthly?", "a bank's " + r.ToString("0.##", CultureInfo.CurrentCulture) + "% compounded monthly really grows " + ((Math.Pow(1 + r / 1200, 12) - 1) * 100).ToString("0.##", CultureInfo.CurrentCulture) + "% a year - type that number for such an account", "", "i"));
            return rows;
        }
        // ---------- a fall and the rise it takes to get back
        public static List<string[]> PctBack(string pctText)
        {
            var bad = MUnread("Change", pctText); if (bad != null) return bad;
            bad = MOnly("Change", pctText, "%?(?: /.*)?", "e.g. -30%"); if (bad != null) return bad;
            double p = MNum(pctText); if (double.IsNaN(p) || p <= -100) return Need("Change", "type e.g. -30% or +50%");
            if (p < 0) { double up = (1 / (1 + p / 100) - 1) * 100; return new List<string[]> { R(1, "To get back", Pc(up) + " needed after a " + Pc(p) + " fall", "Falls hurt more than rises help: -50% needs +100%.", "i") }; }
            double down = (1 / (1 + p / 100) - 1) * 100; return new List<string[]> { R(3, "To lose it all again", Pc(down) + " undoes a " + Pc(p) + " rise", "", "i"), R(3, "Same-size fall", "a " + Pc(p) + " rise then " + Pc(-p) + " leaves " + Pc(((1 + p / 100) * (1 - p / 100) - 1) * 100), "", "i") };
        }
        // ---------- how far a price moves while your order travels
        public static List<string[]> TradeLat(string pingText, string priceText, string volText)
        {
            var bad = MUnread("Round trip", pingText, "Price", priceText, "Volatility", volText); if (bad != null) return bad;
            bad = MOnly("Price", priceText, KPrice, "e.g. 150", "Volatility", volText, "%?(?: /day)?", "the percent a day, e.g. 2%"); if (bad != null) return bad;
            double ping = Bare(pingText) ? MNum(pingText) : Time(pingText) * 1000, price = MNum(priceText), vol = MNum(volText);   /* a bare number is ms; "1 s" is 1000 ms (FRESH-081) */
            if (double.IsNaN(ping) || ping < 0) return Need("Round trip", "type your broker's ping, e.g. 40 ms");
            if (double.IsNaN(price)) price = 100; if (double.IsNaN(vol)) vol = 2;
            if (price <= 0) return Need("Price", "above 0"); if (vol < 0) return Need("Volatility", "can't be negative - e.g. 2% a day");   /* FRESH-058 */
            double perSec = vol / 100 / Math.Sqrt(23400), move = perSec * Math.Sqrt(ping / 1000) * price; if (!MFine(move, ping * 100)) return Need("Round trip", "too big to work out");   /* FRESH-034: no floor - 0 ms moves nothing   // a typical (one standard deviation) move, 6.5 trading hours */
            return new List<string[]> { R(ping < 200 ? 0 : 1, "Typical move while your order travels", M(move) + " on " + Mp(price) + " (" + (move / price * 100).ToString("0.####", CultureInfo.CurrentCulture) + "%)", (ping < 200 ? "For anyone clicking by hand, " + ping.ToString("0", CultureInfo.CurrentCulture) + " ms is far below what matters - your own reaction takes 200 ms or more." : ping.ToString("N0", CultureInfo.CurrentCulture) + " ms is as long as a person's reaction or longer - in a fast market that's noticeable.") + " Spikes and drops matter more than the average.", "i"),
                R(3, "In that time", "light could cross about " + (ping * 100).ToString("N0", CultureInfo.CurrentCulture) + " km of fibre each way", "", "i") };
        }
        // ---------- commodity units
        static readonly string[][] ComUnits = {   /* name, family, how many base units (litre / gram / MJ) */
            new[] { "barrel", "v", "158.987" }, new[] { "US gallon", "v", "3.78541" }, new[] { "imperial gallon", "v", "4.54609" }, new[] { "mg", "m", "0.001" }, new[] { "litre", "v", "1" }, new[] { "m³", "v", "1000" },
            new[] { "troy oz", "m", "31.1035" }, new[] { "gram", "m", "1" }, new[] { "kg", "m", "1000" }, new[] { "lb", "m", "453.592" }, new[] { "tonne", "m", "1000000" }, new[] { "short ton", "m", "907184.74" }, new[] { "long ton", "m", "1016046.9088" },
            new[] { "bushel", "m", "0" }, new[] { "MMBtu", "e", "1055.06" }, new[] { "GJ", "e", "1000" }, new[] { "therm", "e", "105.506" }, new[] { "kWh", "e", "3.6" } };
        static readonly Dictionary<string, double> BushelKg = new Dictionary<string, double> { { "wheat", 27.2155 }, { "soybeans", 27.2155 }, { "corn", 25.4012 } };
        static string[] UnitOf(string t, out double baseUnits, string crop)
        {
            t = (t ?? "").ToLowerInvariant(); baseUnits = double.NaN;
            if (Regex.IsMatch(t, @"\bfl\.?\s*oz\b|\bfluid\b")) return null;   /* 19 Dec (T85-2): a fluid ounce is a volume - not the troy ounce */
            // bug-hunt ML-66: the everyday names too (a commodity ounce is the troy ounce)
            // BUG-90: long ton 2240 lb, short ton 2000 lb, metric ton = tonne; a bare "ton" is the US short ton
            t = Regex.Replace(t, @"\b(?:(long|short|metric)\s+)?tons?\b|\btonnes\b", z => z.Groups[1].Value == "long" ? "long ton" : z.Groups[1].Value == "metric" || z.Value.StartsWith("tonne", StringComparison.Ordinal) ? "tonne" : "short ton"); t = Regex.Replace(t, @"\b(liters?|litres)\b", "litre");
            // review 1.1.6 P2 #8: kilograms, milligrams and the imperial gallon by name - "kilogram" no longer matches "gram"
            t = Regex.Replace(t, @"\b(kilograms?|kgs?|kilos?)\b", "kg"); t = Regex.Replace(t, @"\b(milligrams?|mgs?)\b", "mg"); t = Regex.Replace(t, @"\b(imperial|imp\.?|uk)\s*(gal|gallons?)\b", "imperial gallon");
            t = Regex.Replace(t, @"\btroy\s+(oz|ounces?)\b", "troy oz");   /* "troy ounce", as "ounce" */
            t = Regex.Replace(t, @"(?<!imperial )\b(gal|gallons?)\b", "us gallon"); t = Regex.Replace(t, @"(?<!troy )\b(oz|ounces?)\b", "troy oz"); t = Regex.Replace(t, @"\bm3\b|\bcubic met(er|re)s?\b", "m³");
            t = Regex.Replace(t, @"\b(bbls?|barrels)\b", "barrel"); t = Regex.Replace(t, @"\b(lbs|pounds?)\b", "lb"); t = Regex.Replace(t, @"\b(grams|g)\b", "gram"); t = Regex.Replace(t, @"\bbushels\b", "bushel");
            foreach (var u in ComUnits.OrderByDescending(z => z[0].Length)) if (Regex.IsMatch(t, @"(?<![a-z])" + Regex.Escape(u[0].ToLowerInvariant()) + @"(?![a-z])")) {   /* T83-5: a whole unit - "millilitre" isn't "litre" */ baseUnits = u[0] == "bushel" ? BushelKg[BushelKg.ContainsKey(crop) ? crop : "wheat"] * 1000 : double.Parse(u[2], CultureInfo.InvariantCulture); return u; }
            return null;
        }
        public static List<string[]> ComConv(string amountText, string unitText, string cropText)
        {
            var bad = MUnread("Amount", amountText); if (bad != null) return bad;
            bad = MOnly("Amount", amountText, "", "the number alone, e.g. 1"); if (bad != null) return bad;
            double amt = MNum(amountText); string crop = (cropText ?? "").Trim().ToLowerInvariant(); if (crop == "") crop = "wheat"; double b; var u = UnitOf(unitText, out b, crop);
            if (double.IsNaN(amt) || u == null) return Need("Amount and unit", "e.g. 1 barrel, 1 troy oz, 100 bushel, 1 MMBtu");
            if (amt < 0) return Need("Amount", "a positive amount - e.g. 1 barrel");   /* 19 Dec (T82-3): like every sibling calculator */
            if (u[0] == "bushel" && !BushelKg.ContainsKey(crop)) return Need("Crop", "wheat, soybeans or corn - a bushel weighs different amounts of each");   /* FRESH-035 */
            var rows = new List<string[]>();
            foreach (var o in ComUnits.Where(z => z[1] == u[1] && z[0] != u[0] && (z[0] != "bushel" || BushelKg.ContainsKey(crop))))   /* bug-hunt ML-67: an unknown crop only drops the bushel line */
            {
                double ob = o[0] == "bushel" ? BushelKg[BushelKg.ContainsKey(crop) ? crop : "wheat"] * 1000 : double.Parse(o[2], CultureInfo.InvariantCulture);
                double v = amt * b / ob; rows.Add(R(3, o[0] + (o[0] == "bushel" ? " of " + crop : ""), v.ToString(v >= 100 ? "N0" : v >= 1 ? "N2" : "0.####", CultureInfo.CurrentCulture), "", "i"));
            }
            rows.Insert(0, R(0, amt.ToString("N2", CultureInfo.CurrentCulture) + " " + u[0] + (u[0] == "bushel" ? " of " + crop : ""), u[1] == "v" ? "volume" : u[1] == "m" ? "weight" : "energy", u[0] == "bushel" ? "A bushel is a volume: by weight wheat and soybeans are 60 lb, corn 56 lb." : u[0] == "troy oz" ? "Gold and silver are priced per troy ounce (31.1 g), not the everyday ounce (28.3 g)." : "", "i"));
            return rows;
        }
        // ---------- futures contracts (CME specifications - check your exchange's)
        public static readonly string[][] Futures = {   /* name, size, unit, tick in dollars, what quote pages show ($ or cents), a price as shown there */
            new[] { "WTI crude oil", "1000", "barrel", "0.01", "$", "75" }, new[] { "Natural gas", "10000", "MMBtu", "0.001", "$", "3.125" }, new[] { "Gold", "100", "troy oz", "0.10", "$", "2000" }, new[] { "Silver", "5000", "troy oz", "0.005", "$", "30" },
            new[] { "Copper", "25000", "lb", "0.0005", "$", "4.25" }, new[] { "Corn", "5000", "bushel", "0.0025", "cents", "450" }, new[] { "Wheat", "5000", "bushel", "0.0025", "cents", "550" }, new[] { "Soybeans", "5000", "bushel", "0.0025", "cents", "1050" } };
        /* a price as people copy it from a quote page: grains are quoted in cents a bushel ("450", and "450'2" is 450 and 2 eighths), the rest in dollars.
           "4.50" for corn can only be dollars (no bushel costs 5 cents), "$450" can't be right, and 30 to 50 could be either, so those two are asked about.
           The answer always says how the price was read. Leaves dollars in `price`; returns the refusal, or null */
        static List<string[]> FuturesPrice(string[] c, string t, out double price, out string said, out string bare)
        {
            price = double.NaN; said = ""; bare = t ?? ""; bool grain = c != null && c[4] == "cents"; double eighths = 0; bool cents = false;
            if (grain)
            {
                var e = Regex.Match(bare, @"^([^'’]*[0-9])(?:\s*['’]\s*|-)([0-9])(?![0-9.,])(.*)$");
                if (e.Success) { if (e.Groups[2].Value[0] > '7') return Need("Price", "\"" + MClip(bare) + "\" - the digit after the mark is eighths of a cent, 0 to 7: 450'2 is 450 and 2/8 cents"); eighths = (e.Groups[2].Value[0] - '0') / 8.0; bare = e.Groups[1].Value + e.Groups[3].Value; cents = true; }
            }
            string cut = Regex.Replace(Regex.Replace(bare, @"^\s*¢\s*", "¢"), @"([0-9])\s*(?:¢|(?:cents?|c)\b)", "$1", RegexOptions.IgnoreCase).Replace("¢", ""); if (cut != Regex.Replace(bare, @"^\s*¢\s*", "¢")) { cents = true; bare = cut; }
            var bad = MUnread("Price", bare); if (bad != null) return bad;
            double v = MNum(bare); if (double.IsNaN(v) || c == null) return null;
            string cur, per; MKey(bare, out cur, out per);
            if (v <= 0) { price = v; return null; }
            if (cents && cur != "") return Need("Price", "\"" + MClip(t) + "\" says both dollars and cents - type " + c[5] + (grain ? " for cents, or $" + (double.Parse(c[5], CultureInfo.InvariantCulture) / 100).ToString("0.00", CultureInfo.InvariantCulture) : ""));
            if (grain && cur != "" && v >= 50) return Need("Price", "\"" + MClip(t) + "\" is more than any bushel costs - quote pages show " + c[0].ToLowerInvariant() + " in cents: type " + MClip(Regex.Replace(bare, @"[^0-9.,]", "")) + " for cents, or the price in dollars");
            if (grain && cur == "" && !cents && v >= 30 && v < 50) return Need("Price", "\"" + MClip(t) + "\" could be cents or dollars a bushel - type " + MClip(bare.Trim()) + " cents or $" + MClip(bare.Trim()));
            bool inCents = cents || grain && cur == "" && v >= 50; if (inCents) { v += eighths; price = v / 100; } else price = v;
            Func<double, string> usd = x => "$" + x.ToString(x >= 1000 ? "#,##0.00##" : "0.00####", CultureInfo.CurrentCulture);
            said = (inCents ? v.ToString("#,##0.####", CultureInfo.CurrentCulture) + " cents = " : "") + usd(price) + " a " + c[2]; return null;
        }
        static string[] FuturesAlias(string t)
        {
            // BUG-91: the full names and the everyday names/symbols, each a whole word ("goldfish" isn't gold), the longest first
            // ("natural gas" before "gas", "wti crude oil" before "oil")
            var al = new List<string[]>();
            foreach (var f in Futures) al.Add(new[] { f[0], f[0] });
            foreach (var a in new[] { "wti|WTI crude oil", "crude oil|WTI crude oil", "crude|WTI crude oil", "oil|WTI crude oil", "cl|WTI crude oil", "natgas|Natural gas", "gas|Natural gas", "ng|Natural gas", "gc|Gold", "si|Silver",
                "hg|Copper", "zc|Corn", "zw|Wheat", "soy|Soybeans", "soybean|Soybeans", "zs|Soybeans" }) { var p = a.Split('|'); al.Add(new[] { p[0], p[1] }); }
            var hit = al.OrderByDescending(a => a[0].Length).FirstOrDefault(a => Regex.IsMatch(t ?? "", @"(?<![A-Za-z0-9])" + Regex.Escape(a[0]).Replace(@"\ ", @"\s+") + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase));
            if (hit == null) return null;
            /* the whole name has to be that contract: "micro gold" is 10 oz, "heating oil" and "soybean oil" are other markets */
            string rest = t; foreach (var a in al.Where(a => a[1] == hit[1]).OrderByDescending(a => a[0].Length)) rest = Regex.Replace(rest, @"(?<![A-Za-z0-9])" + Regex.Escape(a[0]).Replace(@"\ ", @"\s+") + @"(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);
            rest = Regex.Replace(rest, @"\b(?:futures?|contracts?|full|size|standard|cme|nymex|comex|cbot|the|henry|hub|light|sweet|west|texas|intermediate|high|grade|chicago)\b", " ", RegexOptions.IgnoreCase);
            return Regex.IsMatch(rest, "[A-Za-z0-9]") ? null : Futures.First(z => z[0] == hit[1]);
        }
        public static List<string[]> FuturesCalc(string contractText, string priceText, string countText, string moveText)
        {
            // bug-hunt ML-101: the everyday names and symbols too - "crude", "oil", "WTI", "CL", "gas", "NG", "GC"...
            string ct = (contractText ?? "").Trim();
            var c = FuturesAlias(ct); double price; string said, bare;   /* BUG-91: whole words only - "goldfish" isn't gold */
            var bad = FuturesPrice(c, priceText, out price, out said, out bare) ?? MUnread("Contracts", countText, "Move", moveText); if (bad != null) return bad;
            double n = MNum(countText), mv = MNum(moveText); priceText = bare;
            if (c == null && ct != "") return Need("Contract", "\"" + MClip(ct) + "\" isn't one I know - full-size " + string.Join(", ", Futures.Select(z => z[0])));
            if (c == null || double.IsNaN(price)) return Need("Contract and price", "e.g. WTI crude oil at 75 a barrel, or corn at 450 cents a bushel");
            string pcur, pper; MKey(priceText, out pcur, out pper); double pb; var pu = UnitOf(pper, out pb, "wheat");
            if (pper != "" && pper != "unit" && (pu == null || pu[0] != c[2])) return Need("Price", c[0] + " is priced per " + c[2] + " - type that price, e.g. " + c[5]);
            bad = MOnly("Price", priceText, KMoney + "(?: /.*)?", "e.g. " + c[5], "Contracts", countText, "(?: contracts?)?", "e.g. 1", "Move", moveText, "%?(?: /.*)?", "a percent, e.g. 2%"); if (bad != null) return bad;
            if (price <= 0) return Need("Price", "above 0 - e.g. " + c[5] + (c[4] == "cents" ? " cents a " : " a ") + c[2]);   /* bug-hunt L-138 */
            if (string.IsNullOrWhiteSpace(countText)) n = 1; else if (double.IsNaN(n) || n < 1 || !Whole(n)) return Need("Contracts", "a whole number, 1 or more");   /* FRESH-037/083 */
            double size = double.Parse(c[1], CultureInfo.InvariantCulture), tick = double.Parse(c[3], CultureInfo.InvariantCulture);
            if (!MFine(size * price * n, size * price * n * (double.IsNaN(mv) ? 0 : mv) / 100)) return Need("Price and contracts", "too big to work out");   /* BUG-86 */
            var rows = new List<string[]> {
                R(0, "One contract controls", size.ToString("N0", CultureInfo.CurrentCulture) + " " + c[2] + "s = " + M(size * price) + (n > 1 ? "  ·  " + n + " contracts: " + M(size * price * n) : ""), "You put up only a margin (often 5-15%), so gains and losses run on the whole value. " + Edu, "i"),
                R(3, "Price read as", said, c[4] == "cents" ? "Quote pages show " + c[0].ToLowerInvariant() + " in US cents a bushel; 450'2 means 450 and 2/8 cents." : "Quote pages show " + (c[0].StartsWith("WTI", StringComparison.Ordinal) ? c[0] : c[0].ToLowerInvariant()) + " in US dollars a " + c[2] + ".", "i"),
                R(3, "Smallest move (one tick)", c[4] == "cents" ? "1/4 cent a " + c[2] + " = " + M(tick * size * n) : (tick < 0.01 ? "$" + tick.ToString("0.####", CultureInfo.CurrentCulture) : M(tick)) + " a " + c[2] + " = " + M(tick * size * n), "", "i"),
                c[4] == "cents" ? R(3, "A 1 cent move in price", M(size * n / 100), "", "i") : R(3, "A $1 move in price", M(size * n), "", "i") };
            if (!double.IsNaN(mv)) rows.Insert(1, R(1, "A " + Pc(mv) + " move", M(size * price * n * mv / 100), "", "i"));
            return rows;
        }
        // ---------- a price per one unit, in another unit and currency (US$ a barrel -> CA¢ a litre)
        public static List<string[]> PerUnit(string priceText, string fromText, string toText, string curText)
        {
            string both = ((fromText ?? "") + " " + (toText ?? "")).ToLowerInvariant(), crop = both.Contains("corn") ? "corn" : both.Contains("soy") ? "soybeans" : "wheat";   /* FRESH-084 */
            var bad = MUnread("Price", priceText); if (bad != null) return bad;
            double price = MNum(priceText), fb, tb; var f = UnitOf(fromText, out fb, crop); var t = UnitOf(toText, out tb, crop);
            if (double.IsNaN(price) || f == null || t == null) return Need("Price and units", "e.g. 75 US$ a barrel, in litres");
            string pcur, pper; MKey(priceText, out pcur, out pper); double pb; var pu = UnitOf(pper, out pb, crop);
            if (pcur != "" && pcur != "$" && pcur != "USD") return Need("Price", "in US$ - \"" + MClip(priceText) + "\" is " + pcur);
            if (pper != "" && pper != "unit" && (pu == null || pu[0] != f[0])) return Need("Price", "\"" + MClip(priceText) + "\" isn't a " + f[0] + " - make the price and Per the same unit");
            bad = MOnly("Price", priceText, KMoney + "(?: /.*)?", "e.g. 75"); if (bad != null) return bad;
            if (price < 0) return Need("Price", "can't be negative");   /* bug-hunt L-139 */
            if (f[1] != t[1]) return new List<string[]> { R(2, "Units", f[0] + " and " + t[0] + " measure different things", "", "u") };
            double usd = price * tb / fb; string cur = Cur(curText); if (!MFine(usd)) return Need("Price", "too big to work out");
            bool bu = f[0] == "bushel" || t[0] == "bushel";
            var rows = new List<string[]> { R(0, "In US$", usd.ToString(usd == 0 || usd >= 0.001 && usd < 1 ? "0.0000" : usd < 1 ? Small(usd, 4) : "N2", CultureInfo.CurrentCulture) + " a " + t[0] + (bu ? " (a bushel of " + crop + ")" : ""), bu ? "A bushel of " + crop + " weighs " + (crop == "corn" ? "56" : "60") + " lb - write \"bushel of corn\" or \"soybeans\" for the others." : "", "i") };
            if (cur != "" && cur != "USD" && cur != "US$")   /* FRESH-057: any currency the Bank of Canada lists, not only CAD */
            {
                Trading.LoadFx(); Trading.Rate r, o; lock (Trading.Rates) { r = Trading.Rates.FirstOrDefault(z => z.Code == "USD"); o = Trading.Rates.FirstOrDefault(z => z.Code == cur); }
                double per = cur == "CAD" ? 1 : o != null ? o.Cad : double.NaN; string lab = cur == "CAD" ? "In CA$" : "In " + cur;
                if (r != null && !double.IsNaN(per)) { double x = usd * r.Cad / per; rows.Insert(0, R(0, lab, x.ToString(x == 0 || x >= 0.001 && x < 1 ? "0.0000" : x < 1 ? Small(x, 4) : "N2", CultureInfo.CurrentCulture) + " a " + t[0], "at the Bank of Canada's rates (" + r.Day.ToString(AdeeboMeter.Draw.Loc("d MMM"), CultureInfo.CurrentCulture) + "). The raw commodity only - taxes, refining and shipping come on top.", "i")); }
                else rows.Add(R(1, lab, r == null ? "no Bank of Canada rate on this PC yet - open the Trading page once" : "no Bank of Canada rate for " + cur, "", "i"));
            }
            return rows;
        }
        // ---------- how many updates behind you play
        public static List<string[]> TickRate(string tickText, string pingText, string interpText)
        {
            var bad = MUnread("Tick rate", tickText, "Ping", pingText, "Interpolation", interpText); if (bad != null) return bad;
            double tick = MNum(tickText), ping = Bare(pingText) ? MNum(pingText) : Time(pingText) * 1000, lerp = MNum(interpText);   /* bug-hunt L-140: "0.04 s" is 40 ms */ if (double.IsNaN(tick) || tick <= 0 || double.IsNaN(ping)) return Need("Tick rate and ping", "e.g. 64 and 40 ms");
            string lc, lp, lk = MKey(interpText, out lc, out lp); bool lms = Regex.IsMatch(lk, "^ (?:ms|milliseconds?)$"), lsec = Regex.IsMatch(lk, "^ (?:s|secs?|seconds?)$");
            bad = MOnly("Tick rate", tickText, "(?: (?:hz|ticks?))?(?: /(?:s|sec|second))?", "e.g. 64", "Interpolation", lms || lsec ? "" : interpText, "(?: (?:ticks?|x|times))?", "ticks or ms, e.g. 2 or 31 ms"); if (bad != null) return bad;
            if (lms || lsec) lerp = lerp * (lsec ? 1000 : 1) * tick / 1000;   /* "31 ms" is a time, not 31 ticks */
            if (double.IsNaN(lerp)) lerp = 2;
            if (ping < 0) return Need("Ping", "can't be negative"); if (lerp < 0) return Need("Interpolation", "0 or more ticks");   /* FRESH-038/082 */
            double tms = 1000 / tick, late = ping / 2 + lerp * tms; if (!MFine(tms, late, late / tms)) return Need("Tick rate and ping", "too big to work out");
            return new List<string[]> { R(late < 100 ? 0 : late < 160 ? 1 : 2, "You see the game", late.ToString("0", CultureInfo.CurrentCulture) + " ms late = " + (late / tms).ToString("0.#", CultureInfo.CurrentCulture) + ((late / tms).ToString("0.#", CultureInfo.InvariantCulture) == "1" ? " tick behind" : " ticks behind"), "Half your ping (the update travelling to you) + " + lerp.ToString("0.#", CultureInfo.CurrentCulture) + (lerp.ToString("0.#", CultureInfo.InvariantCulture) == "1" ? " tick of" : " ticks of") + " smoothing (interpolation) the game adds on purpose.", "i"),
                R(3, "One tick", tms.ToString("0.#", CultureInfo.CurrentCulture) + " ms at " + tick.ToString("0", CultureInfo.CurrentCulture) + " Hz", "Lag compensation rewinds the server about your ping when you shoot - that's why you can be hit behind a wall.", "i") };
        }
    }
}
