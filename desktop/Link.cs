// AdeeboMeter's window on Linux - the line to the engine: the same local socket MindBot uses. Only questions go out; the window changes nothing there.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // the last answer, read once: what the pages paint from
    sealed class Now
    {
        public Dictionary<string, object> All = new Dictionary<string, object>(); public DateTime At = DateTime.MinValue; public string Trouble = "wait";   /* "" = the engine answers; wait, off, closed (not allowed), old (an engine without a window) */
        public static object Get(object d, string path) { foreach (var k in path.Split('.')) { var m = d as Dictionary<string, object>; object v; if (m == null || !m.TryGetValue(k, out v)) return null; d = v; } return d; }
        public string S(string p) { return Get(All, p) as string ?? ""; }
        public double N(string p) { var v = Get(All, p); return v is double ? (double)v : double.NaN; }
        public int Lv(string p) { double v = N(p); return double.IsNaN(v) ? 3 : Math.Max(0, Math.Min(3, (int)v)); }
        public bool B(string p) { var v = Get(All, p); return v is bool && (bool)v; }
        public List<object> Ls(string p) { return Get(All, p) as List<object> ?? new List<object>(); }
        public double[] Row(string p) { return Ls(p).Select(v => v is double ? (double)v : double.NaN).ToArray(); }
    }
    static class Link
    {
        public static volatile Now Now = new Now(); public static Action Fresh = delegate { }; public static string Dir = "/run/adeebometer", Demo = "";
        static volatile bool on = true, end; static readonly AutoResetEvent wake = new AutoResetEvent(false); static Socket s; static readonly object k = new object();
        public static bool On { set { on = value; if (value) wake.Set(); } } public static bool Seen { get { return on; } }
        public static void Start() { new Thread(Go) { IsBackground = true, Name = "engine" }.Start(); }
        public static void Stop() { end = true; wake.Set(); }
        // once a second while the window can be seen, never while it can't
        static void Go()
        {
            while (!end)
            {
                if (on) { var n = Look(); Now = n; try { Fresh(); } catch (Exception e) { Program.Log(e.ToString()); } }
                else Close(); wake.WaitOne(on ? Now.Trouble == "" ? 1000 : 3000 : Timeout.Infinite);
            }
            Close();
        }
        static Now Look()
        {
            string why, a = Ask("window", out why); var was = Now; if (a == null) return new Now { All = was.All, At = was.At, Trouble = why };
            var d = Json.Parse(a) as Dictionary<string, object>; return d != null && d.ContainsKey("status") ? new Now { All = d, At = DateTime.UtcNow, Trouble = "" } : new Now { Trouble = "old" };
        }
        // one day, minute by minute (yyyy-MM-dd); null: no answer
        public static Dictionary<string, object> Day(string day) { string why, a = Ask("day " + day, out why, "day"); return a == null ? null : Json.Parse(a) as Dictionary<string, object>; }
        // My Machines: the owner's own words (adeebometer machines). They may take a while: other machines are asked. On a line of its own, so the window's goes on
        public static Dictionary<string, object> Machines(Dictionary<string, object> q)
        {
            string line = "machines " + Json.Write(q); if (Demo != "") { string w, a = Ask(line, out w, "machines"); return a == null ? null : Json.Parse(a) as Dictionary<string, object>; }
            try
            {
                using (var c = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { SendTimeout = 5000, ReceiveTimeout = 60000 }) { c.Connect(new UnixDomainSocketEndPoint(Path.Combine(Dir, "door.sock"))); c.Send(Encoding.UTF8.GetBytes(line + "\n")); var b = new MemoryStream(); var buf = new byte[32768]; while (true) { int n = c.Receive(buf); if (n == 0) return null; int e = Array.IndexOf(buf, (byte)10, 0, n); b.Write(buf, 0, e < 0 ? n : e); if (e >= 0) { var d = Json.Parse(Encoding.UTF8.GetString(b.GetBuffer(), 0, (int)b.Length)) as Dictionary<string, object>; return d == null || d.ContainsKey("error") ? null : d; } } }
            }
            catch (SocketException) { return null; }
        }
        // one tool's answer, or null
        public static Dictionary<string, object> Tool(string name, Dictionary<string, object> args)
        {
            string why, a = Ask(Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", 1.0 }, { "method", "tools/call" }, { "params", new Dictionary<string, object> { { "name", name }, { "arguments", args } } } }), out why, name + (args.ContainsKey("when") ? "-" + args["when"] : "")); if (a == null) return null;
            if (Demo != "") return Json.Parse(a) as Dictionary<string, object>; var c = Now.Get(Json.Parse(a), "result.content") as List<object>; if (c == null || c.Count == 0 || Now.Get(Json.Parse(a), "result.isError") is bool && (bool)Now.Get(Json.Parse(a), "result.isError")) return null; return Json.Parse(Now.Get(c[0], "text") as string ?? "") as Dictionary<string, object>;
        }
        static void Close() { lock (k) { if (s != null) s.Dispose(); s = null; } }
        static string Ask(string line, out string why, string demo = "window")
        {
            why = ""; if (Demo != "") { try { return File.ReadAllText(Path.Combine(Demo, demo + ".json")); } catch (IOException) { why = "off"; return null; } }
            lock (k) for (int i = 0; i < 2; i++)
                    try
                    {
                        if (s == null) { s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { SendTimeout = 5000, ReceiveTimeout = 15000 }; s.Connect(new UnixDomainSocketEndPoint(Path.Combine(Dir, "door.sock"))); }
                        s.Send(Encoding.UTF8.GetBytes(line + "\n")); var b = new MemoryStream(); var buf = new byte[32768];
                        while (true) { int n = s.Receive(buf); if (n == 0) break; int e = Array.IndexOf(buf, (byte)10, 0, n); b.Write(buf, 0, e < 0 ? n : e); if (e >= 0) { string a = Encoding.UTF8.GetString(b.GetBuffer(), 0, (int)b.Length); if (a.Contains("\"code\":-32002")) { why = "closed"; Shut(); return null; } if (a.Contains("\"code\":-32001")) { why = "wait"; Shut(); return null; } return a; } }
                        Shut(); why = "off";
                    }
                    catch (SocketException e) { Shut(); why = e.SocketErrorCode == SocketError.AccessDenied ? "closed" : e.SocketErrorCode == SocketError.TimedOut ? "wait" : "off"; if (why == "closed") return null; }
                    catch (Exception e) when (e is ObjectDisposedException || e is ArgumentException || e is IOException) { Shut(); why = "off"; }
            return null;
        }
        static void Shut() { if (s != null) s.Dispose(); s = null; }
    }
}
