// AdeeboMeter - My Machines: your own computers seen in one place. Read only, on the home network only, off until it's switched on.
//
//   this machine --goes out, once a day--> the one that collects (a Pi or a Linux PC, engine/Hub.cs) <--asks, while the page is open-- the page
//
// This file is what both sides share: who may speak (a key of its own for each machine, never a password for all), the protected line, how
// often, and one report's form. A machine that only sends never listens. Nothing here can start, change or stop anything on a machine.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // the line between two machines. Neither says anything until the other has shown it knows the key, so a stranger on the same Wi-Fi (a cafe with
    // the same addresses) learns nothing, not even which machine asks. Each talk has its own keys: a recorded one can't be played again
    static class FarLine
    {
        public const string Hello = "AdeeboMeter 1 "; public const int MaxLine = 400000, KeyLen = 32, Rounds = 60000;
        const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";   /* no I, L, O, U: nobody mixes them up with 1 and 0 */
        public static byte[] Random(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
        public static string Hex(byte[] b) { return string.Concat(b.Select(x => x.ToString("x2", CultureInfo.InvariantCulture))); }
        public static byte[] UnHex(string s) { if (s == null || s.Length % 2 != 0) return null; var b = new byte[s.Length / 2]; for (int i = 0; i < b.Length; i++) if (!byte.TryParse(s.Substring(2 * i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out b[i])) return null; return b; }
        // a code to type: twelve letters are 60 bits. It works once, for five minutes; heard on the way it can't be worked out afterwards either
        public static string NewCode() { var s = new string(Random(12).Select(b => Letters[b & 31]).ToArray()); return s.Substring(0, 4) + "-" + s.Substring(4, 4) + "-" + s.Substring(8, 4); }
        public static string CleanCode(string s) { s = new string((s ?? "").ToUpperInvariant().Select(c => c == 'O' ? '0' : c == 'I' || c == 'L' ? '1' : c).Where(c => Letters.IndexOf(c) >= 0).ToArray()); return s.Length == 12 ? s : ""; }
        public static byte[] CodeKey(string code) { using (var k = new Rfc2898DeriveBytes(Encoding.ASCII.GetBytes(CleanCode(code)), Encoding.ASCII.GetBytes("AdeeboMeter My Machines"), Rounds, HashAlgorithmName.SHA256)) return k.GetBytes(KeyLen); }
        static byte[] Mac(byte[] key, byte[] a) { using (var h = new HMACSHA256(key)) return h.ComputeHash(a); }
        public static string Proof(byte[] key, string who, string mine, string yours) { return Hex(Mac(key, Encoding.ASCII.GetBytes(who + "|" + mine + "|" + yours))); }
        public static bool Same(string a, string b) { if (a == null || b == null || a.Length != b.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }   /* as long for a wrong one as for a right one */
        public static string Seal(byte[] key, string way, string a, string b, string text)
        {
            byte[] ek = Mac(key, Encoding.ASCII.GetBytes("hide|" + way + "|" + a + "|" + b)), mk = Mac(key, Encoding.ASCII.GetBytes("mark|" + way + "|" + a + "|" + b)), iv = Random(16), body;
            using (var aes = Aes.Create()) { aes.Key = ek; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; using (var t = aes.CreateEncryptor()) { var p = Encoding.UTF8.GetBytes(text); body = t.TransformFinalBlock(p, 0, p.Length); } }
            var all = iv.Concat(body).ToArray(); return Convert.ToBase64String(all.Concat(Mac(mk, all)).ToArray());
        }
        // null: changed on the way, or not from who it should be
        public static string Open(byte[] key, string way, string a, string b, string line)
        {
            byte[] all; try { all = Convert.FromBase64String(line ?? ""); } catch (FormatException) { return null; } if (all.Length < 64 || all.Length % 16 != 0) return null;
            byte[] ek = Mac(key, Encoding.ASCII.GetBytes("hide|" + way + "|" + a + "|" + b)), mk = Mac(key, Encoding.ASCII.GetBytes("mark|" + way + "|" + a + "|" + b)), body = all.Take(all.Length - 32).ToArray(); if (!Same(Hex(Mac(mk, body)), Hex(all.Skip(all.Length - 32).ToArray()))) return null;
            try { using (var aes = Aes.Create()) { aes.Key = ek; aes.IV = body.Take(16).ToArray(); aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; using (var t = aes.CreateDecryptor()) return Encoding.UTF8.GetString(t.TransformFinalBlock(body, 16, body.Length - 16)); } } catch (CryptographicException) { return null; }
        }
        // whole lines with one time limit for all of the talk, so a slow or silent other side never holds anything
        public sealed class Wire
        {
            readonly Socket s; readonly Stopwatch t = Stopwatch.StartNew(); readonly int ms; readonly byte[] buf = new byte[8192]; readonly List<byte> have = new List<byte>(); public Wire(Socket s, int ms) { this.s = s; this.ms = ms; s.Blocking = false; }
            int Left { get { return (int)Math.Max(0, ms - t.ElapsedMilliseconds); } }
            public bool Send(string line)
            {
                var b = Encoding.ASCII.GetBytes(line + "\n"); int at = 0; while (at < b.Length) { if (Left == 0 || !s.Poll(Math.Min(Left, 1000) * 1000, SelectMode.SelectWrite)) { if (Left == 0) return false; continue; } SocketError e; int n = s.Send(b, at, b.Length - at, SocketFlags.None, out e); if (e != SocketError.Success && e != SocketError.WouldBlock) return false; at += n; } return true;
            }
            public string Next(int max)
            {
                while (true)
                {
                    int i = have.IndexOf(10); if (i > max) return null; if (i >= 0) { string l = Encoding.ASCII.GetString(have.GetRange(0, i).ToArray()).TrimEnd('\r'); have.RemoveRange(0, i + 1); return l; }
                    if (have.Count > max || Left == 0) return null; if (!s.Poll(Math.Min(Left, 1000) * 1000, SelectMode.SelectRead)) continue; SocketError e; int n = s.Receive(buf, 0, buf.Length, SocketFlags.None, out e); if (e == SocketError.WouldBlock) continue; if (e != SocketError.Success || n == 0) return null; have.AddRange(buf.Take(n));
                }
            }
        }
    }

    // the home network: a private address in the same block as one of this machine's own. Everything else is outside, also when it says it isn't
    static class HomeNet
    {
        internal static Func<List<IPAddress[]>> Own = Look;   /* address, mask */
        internal static bool Loop;   /* the self-test: this machine alone is a home network */
        public static bool Private(IPAddress a) { if (a == null || a.AddressFamily != AddressFamily.InterNetwork) return false; var b = a.GetAddressBytes(); return Loop && b[0] == 127 || b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168; }
        static readonly string[] Not = { "docker", "br-", "veth", "virbr", "tun", "tap", "wg", "zt", "tailscale", "vmnet", "vEthernet", "VirtualBox", "VMware", "Hyper-V", "TAP-" };   /* a network inside the machine, or a VPN: not the home's */
        static List<IPAddress[]> Look()
        {
            var r = new List<IPAddress[]>(); try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel || n.NetworkInterfaceType == NetworkInterfaceType.Ppp || Not.Any(z => (n.Name ?? "").StartsWith(z, StringComparison.OrdinalIgnoreCase) || z.Length > 5 && (n.Description ?? "").IndexOf(z, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    try { foreach (var a in n.GetIPProperties().UnicastAddresses) if (Private(a.Address) && a.IPv4Mask != null) r.Add(new[] { a.Address, a.IPv4Mask }); } catch (NetworkInformationException) { }
                }
            }
            catch (NetworkInformationException) { } return r;
        }
        internal static bool InBlock(IPAddress a, IPAddress own, IPAddress mask) { byte[] x = a.GetAddressBytes(), y = own.GetAddressBytes(), m = mask.GetAddressBytes(); if (x.Length != 4 || y.Length != 4 || m.Length != 4 || m[0] == 0) return false; for (int i = 0; i < 4; i++) if ((x[i] & m[i]) != (y[i] & m[i])) return false; return true; }
        public static bool Here(IPAddress a) { if (a != null && a.IsIPv4MappedToIPv6) a = a.MapToIPv4(); return Private(a) && Own().Any(o => InBlock(a, o[0], o[1])); }
        public static List<IPAddress> Shouts() { return Own().Select(o => { byte[] a = o[0].GetAddressBytes(), m = o[1].GetAddressBytes(); return new IPAddress(new[] { (byte)(a[0] | ~m[0]), (byte)(a[1] | ~m[1]), (byte)(a[2] | ~m[2]), (byte)(a[3] | ~m[3]) }); }).Distinct().ToList(); }
    }

    // this machine as one of them: it is paired once with a code, then goes out by itself when it is time. It never listens
    static class Mate
    {
        public const int Port = 47315; public static readonly int[] Hours = { 24, 12, 6, 1 }; static readonly CultureInfo C = CultureInfo.InvariantCulture;
        const string File1 = "machine.txt", Seen = "machines-seen.txt";
        internal static Func<byte[], string> Hide = b => Convert.ToBase64String(b); internal static Func<string, byte[]> Show = Convert.FromBase64String;   /* Windows hides the key with the user's own (DPAPI); on Linux the file is the engine's alone */
        internal static int PortNow = Port;
        static readonly object k = new object(); static bool read; static string id = "", hubId = "", hubName = "", hub = ""; static byte[] key; static int every = 24; static DateTime sent = DateTime.MinValue, tried = DateTime.MinValue, saidAt = DateTime.MinValue; static int busy;
        public static volatile string Trouble = ""; public static volatile int Ver;   /* Ver: something the page shows changed */
        static Dictionary<string, object> last; static bool lastRead; static DateTime lastAt = DateTime.MinValue;
        static void Load()
        {
            if (read) return; read = true; try { foreach (var r in Store.Read(File1)) { if (r.Length < 2) continue; string v = r[1]; int n; switch (r[0]) { case "id": id = v; break; case "hub": hubId = v; break; case "name": hubName = v; break; case "at": hub = v; break; case "every": if (int.TryParse(v, NumberStyles.None, C, out n) && Hours.Contains(n)) every = n; break; case "sent": sent = Report1.Time(v); break; case "key": key = Show(v); break; } } }
            catch (Exception e) { if (!(e is FormatException || e is CryptographicException)) throw; Program.Log("my machines: the key can't be read (" + e.GetType().Name + ") - pair this machine again"); key = null; }
            if (key != null && key.Length != FarLine.KeyLen) key = null;
        }
        static void Save() { Store.Write(File1, new[] { new[] { "id", id }, new[] { "hub", hubId }, new[] { "name", hubName }, new[] { "at", hub }, new[] { "every", every.ToString(C) }, new[] { "sent", sent == DateTime.MinValue ? "-" : Report1.At(sent) }, new[] { "key", key == null ? "-" : Hide(key) } }.Where(r => r[1] != "" && r[1] != "-")); }
        public static bool Joined { get { lock (k) { Load(); return key != null && id != ""; } } }
        public static string HubName { get { lock (k) { Load(); return hubName; } } }
        public static string Id { get { lock (k) { Load(); return id; } } }
        public static int Every { get { lock (k) { Load(); return every; } } }
        public static DateTime Sent { get { lock (k) { Load(); return sent; } } }
        public static bool Busy { get { return Volatile.Read(ref busy) != 0; } }
        internal static void ResetForTest() { lock (k) { read = false; id = hubId = hubName = hub = ""; key = null; every = 24; sent = tried = DateTime.MinValue; last = null; lastRead = false; lastAt = DateTime.MinValue; Trouble = ""; } }
        // the other side threw this machine out, or its owner leaves: nothing of it stays
        public static void Leave() { lock (k) { Load(); id = hubId = hubName = hub = ""; key = null; sent = tried = DateTime.MinValue; last = null; lastAt = DateTime.MinValue; Trouble = ""; Store.Delete(File1); Store.Delete(Seen); } Ver++; }

        // ten minutes early counts: the same time each day never slides later and later
        internal static bool Due(DateTime was, int hours, DateTime now) { return was == DateTime.MinValue || was > now.AddMinutes(5) || (now - was).TotalMinutes >= hours * 60 - 10; }
        // once a minute: is it time? A machine that was off, or not at home, sends when it's back. Nobody there: again in a quarter of an hour
        public static void Tick(Func<Dictionary<string, object>> report)
        {
            var now = DateTime.UtcNow; lock (k) { Load(); if (key == null || !Due(sent, every, now) || tried <= now && (now - tried).TotalMinutes < 15) return; tried = now; } if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            new Thread(() => { try { if (Send(report)) View(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines: " + e.Message); } finally { Volatile.Write(ref busy, 0); Ver++; } }) { IsBackground = true, Name = "my machines", Priority = ThreadPriority.BelowNormal }.Start();
        }
        public static bool Send(Func<Dictionary<string, object>> report)
        {
            var a = Ask(Report1.Map("op", "report", "report", report())); if (a == null) return false; lock (k) { sent = DateTime.UtcNow; double e = Report1.N(a, "every"); if (Hours.Contains((int)e)) every = (int)e; Save(); } return true;
        }
        // the page: the newest there is. This machine's own report goes along, so its own line is never a day old
        public static bool Fresh(Func<Dictionary<string, object>> report) { Send(report); return View(); }
        public static bool View() { var a = Ask(Report1.Map("op", "view")); if (a == null) return false; lock (k) { last = a; lastAt = DateTime.UtcNow; } Store.Write(Seen, new[] { new[] { "at", Report1.At(DateTime.UtcNow) } }.Concat(Cut(Json.Write(a)).Select(x => new[] { "v", x }))); Ver++; return true; }
        static IEnumerable<string> Cut(string s) { s = Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); for (int i = 0; i < s.Length; i += 4000) yield return s.Substring(i, Math.Min(4000, s.Length - i)); }
        // what was shown last, also while the collector can't be reached (away from home): with its time beside it
        public static Dictionary<string, object> Last(out DateTime at)
        {
            lock (k)
            {
                if (last == null && !lastRead && Joined) { lastRead = true; var l = Store.Read(Seen); var t = l.FirstOrDefault(r => r.Length > 1 && r[0] == "at"); if (t != null) try { last = Json.ParseWhole(Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(l.Where(r => r.Length > 1 && r[0] == "v").Select(r => r[1]))))) as Dictionary<string, object>; lastAt = Report1.Time(t[1]); } catch (FormatException) { } }
                at = lastAt; return last;
            }
        }

        // ---------- one question: goes out, is answered, is over
        static Dictionary<string, object> Ask(Dictionary<string, object> q)
        {
            byte[] key0; string at, hid; lock (k) { Load(); key0 = key; at = hub; hid = hubId; } if (key0 == null) { Trouble = "This machine isn't paired yet."; return null; } string why = "";
            IPAddress ip; if (IPAddress.TryParse(at, out ip) && HomeNet.Here(ip)) { var a = Talk(ip, key0, q, out why); if (a != null) return Took(a, at); }
            foreach (var x in Find()) { if (x.ToString() == at) continue; string w; var a = Talk(x, key0, q, out w); if (a != null) return Took(a, x.ToString()); if (w == Gone) continue; if (why == "" || why == Silent) why = w; }   /* the router gave it another address */
            Trouble = why == Gone ? Gone : why != "" && why != Silent ? why : HomeNet.Own().Count == 0 ? "This machine isn't on a home network now." : "The machine that collects can't be reached. Is it on, and on the same home network?"; return null;
        }
        static Dictionary<string, object> Took(Dictionary<string, object> a, string at) { lock (k) if (hub != at) { hub = at; Save(); } Trouble = ""; return a; }
        internal const string Silent = "It can't be reached.";
        public const string Gone = "The machine that collects doesn't know this one any more. Pair it again.";
        internal static Dictionary<string, object> Talk(IPAddress ip, byte[] key0, Dictionary<string, object> q, out string why)
        {
            why = "It can't be reached."; try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { Blocking = false, NoDelay = true })
                {
                    try { s.Connect(new IPEndPoint(ip, PortNow)); } catch (SocketException e) { if (e.SocketErrorCode != SocketError.WouldBlock && e.SocketErrorCode != SocketError.InProgress) return null; } if (!s.Poll(3000000, SelectMode.SelectWrite) || !s.Connected) return null;
                    var w = new FarLine.Wire(s, 15000); string cn = FarLine.Hex(FarLine.Random(16)); if (!w.Send(FarLine.Hello + cn)) return null; string sn = w.Next(80); if (sn == null || sn.Length != 32 || FarLine.UnHex(sn) == null) return null;
                    if (!w.Send(FarLine.Proof(key0, "machine", cn, sn))) return null; string p = w.Next(80); if (p == "no") { why = Gone; return null; } if (!FarLine.Same(p, FarLine.Proof(key0, "home", cn, sn))) return null;   /* it shows that it knows the key too, before anything is told */
                    if (!w.Send(FarLine.Seal(key0, "in", cn, sn, Json.Write(q)))) return null; string l = w.Next(FarLine.MaxLine * 4), t = l == null ? null : FarLine.Open(key0, "out", cn, sn, l); if (t == null) return null; var a = Json.ParseWhole(t) as Dictionary<string, object>; if (a == null) return null; if (Report1.S(a, "no") != "") { why = Report1.S(a, "no"); return null; } why = ""; return a;
                }
            }
            catch (SocketException) { return null; } catch (ObjectDisposedException) { return null; }
        }
        // who collects here? One small question to the home network; only the one that is asked for pairs, so a wrong answer costs nothing
        public static List<IPAddress> Find()
        {
            var r = new List<IPAddress>(); try
            {
                using (var u = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true })
                {
                    u.Bind(new IPEndPoint(IPAddress.Any, 0)); var q = Encoding.ASCII.GetBytes(FarLine.Hello + "who collects?"); foreach (var a in HomeNet.Shouts()) try { u.SendTo(q, new IPEndPoint(a, PortNow)); } catch (SocketException) { }
                    var t = Stopwatch.StartNew(); var b = new byte[256]; while (t.ElapsedMilliseconds < 1500 && r.Count < 8) { if (!u.Poll((int)Math.Max(1, 1500 - t.ElapsedMilliseconds) * 1000, SelectMode.SelectRead)) break; EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n; try { n = u.ReceiveFrom(b, ref from); } catch (SocketException) { continue; } var ip = ((IPEndPoint)from).Address; if (Encoding.ASCII.GetString(b, 0, n) == FarLine.Hello + "me" && HomeNet.Here(ip) && !r.Contains(ip)) r.Add(ip); }
                }
            }
            catch (SocketException) { } return r;
        }
        // the code from the other machine, and its address when it can't be found by itself. "" = paired
        public static string Join(string code, string address, Dictionary<string, object> me)
        {
            string c = FarLine.CleanCode(code); if (c == "") return "A code has twelve letters and numbers, like K7QF-2M8P-9DXR."; IPAddress ip = null; address = (address ?? "").Trim(); if (address != "" && !IPAddress.TryParse(address, out ip)) return "That isn't an address like 192.168.1.40."; if (ip != null && !HomeNet.Here(ip)) return "That address isn't on this machine's home network.";
            var l = ip != null ? new List<IPAddress> { ip } : Find(); if (l.Count == 0) return "No machine that collects was found on this network. Type its address too: it stands beside the code."; var ck = FarLine.CodeKey(c); string why = "";
            foreach (var x in l) { string w; var a = Talk(x, ck, Report1.Map("op", "join", "name", Report1.S(me, "name"), "system", Report1.S(me, "system")), out w); if (a == null) { why = w; continue; } var nk = FarLine.UnHex(Report1.S(a, "key")); if (nk == null || nk.Length != FarLine.KeyLen || Report1.S(a, "id") == "") continue; lock (k) { Load(); id = Report1.S(a, "id"); hubId = Report1.S(a, "hub"); hubName = Report1.Word(Report1.S(a, "name"), 40); hub = x.ToString(); key = nk; double e = Report1.N(a, "every"); every = Hours.Contains((int)e) ? (int)e : 24; sent = tried = DateTime.MinValue; Trouble = ""; Save(); } Ver++; return ""; }
            return why == Gone ? "That code isn't right, or its five minutes are over. Make a new one." : why == "" || why == "It can't be reached." ? "The machine that collects can't be reached there. Is My Machines on, and is it on the same network?" : why;
        }
        // from this machine's Settings: a code for another one, how often, one that leaves
        public static string NewCode(out string address) { address = ""; var a = Ask(Report1.Map("op", "code")); if (a == null) return ""; address = Report1.Word(Report1.S(a, "address"), 40); return Report1.Word(Report1.S(a, "code"), 20); }
        public static bool SetEvery(int hours) { if (Ask(Report1.Map("op", "every", "hours", (double)hours)) == null) return false; lock (k) { every = hours; Save(); } Ver++; return true; }
        public static bool SetAlways(string who, bool on) { bool ok = Ask(Report1.Map("op", "always", "id", who, "on", on)) != null; if (ok) View(); return ok; }
        public static bool Remove(string who) { bool ok = Ask(Report1.Map("op", "remove", "id", who)) != null; if (ok) if (who == Id) Leave(); else View(); return ok; }
    }
}
