// AdeeboMeter's engine - the local door: a Unix socket on this device, never a network port. One JSON message a line (Core/McpCore.cs).
//
//   MindBot --stdin/stdout--> adeebometer mcp --door.sock (root, the engine's user, group adeebometer)--> the running engine
//
// Every caller has a thread of its own, so one that is slow, stuck or silent never holds up another.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static class Door
    {
        internal const int MaxCallers = 8, PerUser = 6, Spare = 2, MaxLine = 1 << 16, IdleSec = 60, WriteMs = 5000, AnswerMs = 15000;
        internal const int Busy = -32001, NotAllowed = -32002;   /* the door's own no: said once, without a number, and the caller is let go */
        public static string Path { get { return System.IO.Path.Combine(Cfg.RunDir, "door.sock"); } }
        static readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);

        // ---------- open, and stay open
        sealed class Caller { public Socket S; public uint User; public bool Own; public DateTime Last = Clock.Mono; public bool Asking; public volatile bool Out; }
        static readonly object k = new object(); static readonly List<Caller> callers = new List<Caller>(); static Socket listener; static string mine = "", minePath = ""; static volatile bool stop; static Thread keeper; static readonly ManualResetEvent stopping = new ManualResetEvent(false); static Func<string, Dictionary<string, object>, Tuple<bool, string>> ask;
        public static void Open(Engine m) { Open((t, a) => Mcp.Answer(m, t, a)); }
        internal static void Open(Func<string, Dictionary<string, object>, Tuple<bool, string>> answer) { ask = answer; stop = false; stopping.Reset(); string why = Try(); if (why != "") Program.Log(why); keeper = new Thread(() => Keep(why)) { IsBackground = true, Name = "door" }; keeper.Start(); }
        // "" = open. The socket is made under another name, closed to others, listening, and only then gets its real one: nobody
        // meets a half-made door, and giving the name fails when something is there already, so nothing is ever overwritten
        static string Try()
        {
            string path = Path, tmp = System.IO.Path.Combine(Cfg.RunDir, "." + Environment.ProcessId), id; Socket s = null;
            try
            {
                Directory.CreateDirectory(Cfg.RunDir); string there = Sys.What(path, out id);
                if (there == "other") return "door: " + path + " is there and isn't a socket - it's left alone, so MindBot can't ask. Move it away; tried again every minute.";
                if (there == "socket")
                {
                    int e; using (var c = Reach(path, 1000, out e)) if (c != null || e != 111) return "door: " + path + (c != null || e == 11 ? " is another running engine's door" : " can't be checked (error " + e + ")") + " - it's left alone; tried again every minute.";
                    string now; if (Sys.What(path, out now) == "socket" && now == id) Sys.unlink(Sys.Z(path));   /* nobody behind it: left by an engine that was killed */
                }
                if (Sys.What(tmp, out id) == "socket") Sys.unlink(Sys.Z(tmp));
                s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified); s.Bind(new UnixDomainSocketEndPoint(tmp)); var z = Sys.Z(tmp); Sys.chmod(z, 0x180);   /* 0600, until the group is set */
                long g = Sys.GroupId(Cfg.Group); if (g < 0) Program.Log("door: there is no group \"" + Cfg.Group + "\" - only root and this engine's user can ask"); else if (Sys.chown(z, uint.MaxValue, (uint)g) != 0) Program.Log("door: the group " + Cfg.Group + " couldn't be set (error " + Marshal.GetLastWin32Error() + ") - its members can't ask"); else Sys.chmod(z, 0x1B0);   /* 0660 */
                s.Listen(16); Sys.What(tmp, out id); if (Sys.link(z, Sys.Z(path)) != 0) { int e = Marshal.GetLastWin32Error(); s.Dispose(); Sys.unlink(z); return "door: " + path + " couldn't be made (error " + e + "); tried again every minute."; }
                Sys.unlink(z); lock (k) { listener = s; mine = id; minePath = path; } return "";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SocketException || e is ArgumentException) { if (s != null) { s.Dispose(); if (Sys.What(tmp, out id) == "socket") Sys.unlink(Sys.Z(tmp)); } return "door: " + path + ": " + e.Message + " - tried again every minute."; }
        }
        static void Keep(string said)
        {
            var next = Clock.Mono.AddMinutes(1);
            while (!stop)
            {
                try
                {
                    Socket s; lock (k) s = listener;
                    if (Clock.Mono >= next)
                    {
                        next = Clock.Mono.AddMinutes(1); string id; if (s != null && (Sys.What(minePath, out id) != "socket" || id != mine)) { Program.Log("door: the socket was taken away - making it again"); Shut(); s = null; }
                        if (s == null) { string why = Try(); if (why != said) Program.Log(why == "" ? "door: open again" : why); said = why; continue; }
                    }
                    if (s == null) { stopping.WaitOne(1000); continue; }
                    if (s.Poll(1000000, SelectMode.SelectRead)) Let(s.Accept());
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; if (stop) return; Program.Log("door: " + e.Message); stopping.WaitOne(1000); }   /* no more files to open, a caller gone already: the others go on */
            }
        }
        static void Shut() { Socket s; string id; lock (k) { s = listener; listener = null; } if (s == null) return; if (Sys.What(minePath, out id) == "socket" && id == mine) Sys.unlink(Sys.Z(minePath)); s.Dispose(); }
        public static void Close()
        {
            stop = true; stopping.Set(); if (keeper != null) keeper.Join(1500); Shut(); List<Caller> l; lock (k) l = callers.ToList(); foreach (var c in l) Drop(c);
            var till = Clock.Mono.AddMilliseconds(500); while (Clock.Mono < till) { lock (k) if (callers.Count == 0) return; Thread.Sleep(10); }
        }
        static void Drop(Caller c) { c.Out = true; try { c.S.Shutdown(SocketShutdown.Both); } catch (SocketException) { } catch (ObjectDisposedException) { } }   /* its own thread wakes and closes it */

        // ---------- who may come in
        static bool May(Socket s, out uint uid)
        {
            int pid; uint gid; uint[] groups; if (!Sys.Peer((int)s.SafeHandle.DangerousGetHandle(), out pid, out uid, out gid, out groups)) return false; if (uid == 0 || uid == Sys.Uid) return true;
            long g = Sys.GroupId(Cfg.Group); return g >= 0 && (gid == g || groups.Any(x => x == g));
        }
        static void Let(Socket s)
        {
            bool taken = false;
            try
            {
                uint uid; bool may = May(s, out uid); s.Blocking = false; if (!may) { No(s, NotAllowed, "Not allowed: only root and members of the group " + Cfg.Group + " may ask."); return; }
                bool own = uid == 0 || uid == Sys.Uid; var c = new Caller { S = s, User = uid, Own = own }; Caller drop = null;   /* no user can take every place, and root always finds one */
                lock (k)
                {
                    bool much = !own && callers.Count(x => !x.Out && x.User == uid) >= PerUser; if (much || callers.Count(x => !x.Out) >= (own ? MaxCallers + Spare : MaxCallers)) { drop = callers.Where(x => !x.Out && !x.Asking && (!much || x.User == uid) && (Clock.Mono - x.Last).TotalSeconds > IdleSec).OrderBy(x => x.Last).FirstOrDefault(); if (drop == null) { c = null; } else drop.Out = true; }
                    if (c != null) callers.Add(c);
                }
                if (c == null) { No(s, Busy, "Busy: too many callers are connected already. Try again in a minute."); return; }
                if (drop != null) Drop(drop); try { new Thread(() => Serve(c), 512 * 1024) { IsBackground = true, Name = "caller" }.Start(); taken = true; } finally { if (!taken) lock (k) callers.Remove(c); }
            }
            finally { if (!taken) s.Dispose(); }
        }
        static string Error(int code, string text) { return Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", null }, { "error", new Dictionary<string, object> { { "code", (double)code }, { "message", text } } } }); }
        static void No(Socket s, int code, string text) { try { s.Send(Encoding.UTF8.GetBytes(Error(code, text) + "\n")); } catch (SocketException) { } }

        // ---------- one caller: a line in, a line out
        static void Serve(Caller c)
        {
            try
            {
                var lines = new Lines(c.S);
                while (!c.Out && !stop)
                {
                    byte[] b; int got = lines.Next(30000, out b); if (got == 0) continue;   /* nothing yet: it may be silent as long as nobody waits for its place */
                    if (got == -2) { Send(c.S, Error(-32600, "Invalid request: a message can be 64 KB at most"), WriteMs); return; }
                    if (got < 0) return; if (Blank(b)) continue; lock (k) c.Asking = true; string answer;
                    try { string said = Text(b); answer = said == "window" ? ask("__window", null).Item2 : said != null && said.StartsWith("machines ", StringComparison.Ordinal) ? ask("__machines", Json.ParseWhole(said.Substring(9)) as Dictionary<string, object> ?? new Dictionary<string, object>()).Item2 : said != null && said.StartsWith("day ", StringComparison.Ordinal) ? ask("__day", new Dictionary<string, object> { { "day", said.Substring(4).Trim() } }).Item2 : Mcp.Handle(said, ask); }   /* the desktop window asks with one plain word */ catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("door: " + e); answer = Error(-32603, "AdeeboMeter couldn't answer that"); }
                    bool ok = answer == null || Send(c.S, answer, WriteMs); lock (k) { c.Asking = false; c.Last = Clock.Mono; } if (!ok) return;
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; if (!(e is SocketException || e is ObjectDisposedException)) Program.Log("door, a caller: " + e.Message); }
            finally { lock (k) callers.Remove(c); c.S.Dispose(); }
        }
        internal static bool Blank(byte[] b) { foreach (var x in b) if (x != ' ' && x != '\t' && x != '\r') return false; return true; }
        internal static string Text(byte[] b) { try { return utf8.GetString(b); } catch (ArgumentException) { return null; } }   /* bytes that are no text: Handle says "Parse error" */

        // whole lines from a socket, however they are cut up on the way
        sealed class Lines
        {
            readonly Socket s; readonly int max; byte[] buf = new byte[4096]; int n, looked; bool end;
            internal Lines(Socket s, int max = MaxLine) { this.s = s; this.max = max; }
            // 1 a line, 0 nothing in that time, -1 the other side is gone, -2 longer than allowed
            internal int Next(int ms, out byte[] line)
            {
                line = null; var t = Stopwatch.StartNew();
                while (true)
                {
                    int i = Array.IndexOf(buf, (byte)'\n', looked, n - looked); if (i > max) return -2;
                    if (i >= 0) { line = buf.AsSpan(0, i).ToArray(); n -= i + 1; Buffer.BlockCopy(buf, i + 1, buf, 0, n); looked = 0; if (n == 0 && buf.Length > 65536) buf = new byte[4096]; return 1; }
                    looked = n; if (n > max) return -2; if (end) { if (n == 0) return -1; line = buf.AsSpan(0, n).ToArray(); n = looked = 0; return 1; }   /* the last line, without its line end */
                    long left = ms - t.ElapsedMilliseconds; if (left <= 0) return 0; if (!s.Poll((int)Math.Min(left, 30000) * 1000, SelectMode.SelectRead)) continue;
                    if (n == buf.Length) Array.Resize(ref buf, Math.Min(buf.Length * 2, max + 4096)); int got;
                    try { got = s.Receive(buf, n, buf.Length - n, SocketFlags.None); } catch (SocketException e) { if (e.SocketErrorCode == SocketError.WouldBlock) continue; return -1; }
                    if (got == 0) end = true; n += got;
                }
            }
        }
        // all of it within that time, or not at all: a caller that doesn't read is let go
        static bool Send(Socket s, string line, int ms)
        {
            var b = Encoding.UTF8.GetBytes(line + "\n"); int at = 0; var t = Stopwatch.StartNew();
            while (at < b.Length)
            {
                try { at += s.Send(b, at, b.Length - at, SocketFlags.None); continue; } catch (SocketException e) { if (e.SocketErrorCode != SocketError.WouldBlock) return false; }
                long left = ms - t.ElapsedMilliseconds; if (left <= 0 || !s.Poll((int)left * 1000, SelectMode.SelectWrite)) return false;
            }
            return true;
        }

        // ---------- the other side: a caller of our own
        // error: the system's number (111 nobody listens, 2 no such file, 13 not allowed, 11 too busy to let anyone in)
        static Socket Reach(string path, int ms, out int error)
        {
            var t = Stopwatch.StartNew(); while (true)
            {
                var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { Blocking = false };
                try { s.Connect(new UnixDomainSocketEndPoint(path)); error = 0; return s; }
                catch (SocketException e) { s.Dispose(); error = e.SocketErrorCode == SocketError.ConnectionRefused ? 111 : e.SocketErrorCode == SocketError.WouldBlock ? 11 : e.SocketErrorCode == SocketError.AccessDenied ? 13 : e.NativeErrorCode; }
                catch (ArgumentException) { s.Dispose(); error = 36; return null; }
                if (error != 11 || t.ElapsedMilliseconds > ms) return null; Thread.Sleep(50);
            }
        }
        sealed class Line : IDisposable
        {
            Socket s; Lines l; public string Why = "";
            // the answer to one message, or null (Why says why). Asking twice is safe: a question only reads - a tool that measures is asked once
            public string Ask(string line)
            {
                var t = Stopwatch.StartNew(); int wait = Mcp.Wait(line, AnswerMs);
                for (int i = 0; i < 2; i++)
                {
                    if (s == null) { int e; s = Reach(Door.Path, 2000, out e); if (s == null) { Why = Closed(e); if (e == 13) return null; Thread.Sleep(i == 0 ? 300 : 0); continue; } l = new Lines(s, 8 << 20); }
                    byte[] b; bool sent = Send(s, line, WriteMs); int got = l.Next(sent ? (int)Math.Max(1, wait - t.ElapsedMilliseconds) : 200, out b);   /* not sent: the door may have said why before it closed */
                    if (got == 1) { string a = Text(b) ?? "", no = Refused(a); if (no == "") return a; Why = no; Dispose(); return null; }
                    Dispose(); Why = got == 0 && sent ? "AdeeboMeter took longer than " + wait / 1000 + " seconds to answer. Try again." : "AdeeboMeter's engine closed the connection. Try again."; if (sent && (got == 0 || wait != AnswerMs)) return null;
                }
                return null;
            }
            public void Tell(string line) { if (s != null && !Send(s, line, WriteMs)) Dispose(); }
            public void Dispose() { if (s != null) s.Dispose(); s = null; }
        }
        static string Closed(int error) { return error == 13 ? "This user may not ask AdeeboMeter. Let it in: " + Place.LetIn + ", then sign in again." : "AdeeboMeter's engine isn't running on this device, so nothing is known right now. Start it: " + Place.Start; }
        static string Refused(string answer)
        {
            var a = Json.Parse(answer) as Dictionary<string, object>; object o, c, m; if (a == null || a.TryGetValue("id", out o) && o != null || !a.TryGetValue("error", out o)) return ""; var e = o as Dictionary<string, object>;
            return e != null && e.TryGetValue("code", out c) && c is double && ((double)c == Busy || (double)c == NotAllowed) && e.TryGetValue("message", out m) ? m as string ?? "" : "";
        }
        // one question from the command line: what the door said, and whether it's an answer
        public static Tuple<bool, string> Ask(string tool, Dictionary<string, object> args)
        {
            string q = Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", 1.0 }, { "method", "tools/call" }, { "params", new Dictionary<string, object> { { "name", tool }, { "arguments", args ?? new Dictionary<string, object>() } } } });
            using (var l = new Line())
            {
                string a = l.Ask(q); if (a == null) return Tuple.Create(false, l.Why); var d = Json.Parse(a) as Dictionary<string, object>; object o;
                if (d != null && d.TryGetValue("result", out o) && o is Dictionary<string, object>) { var r = (Dictionary<string, object>)o; object t, bad; var c = r.TryGetValue("content", out t) ? t as List<object> : null; var first = c != null && c.Count > 0 ? c[0] as Dictionary<string, object> : null; if (first != null && first.TryGetValue("text", out t) && t is string) return Tuple.Create(!(r.TryGetValue("isError", out bad) && bad is bool && (bool)bad), (string)t); }
                if (d != null && d.TryGetValue("error", out o) && o is Dictionary<string, object> && ((Dictionary<string, object>)o).TryGetValue("message", out o) && o is string) return Tuple.Create(false, (string)o); return Tuple.Create(false, "AdeeboMeter's answer couldn't be read.");
            }
        }

        // the owner's own words from the command line and the window: no assistant can say them (Bridge lets only JSON through)
        public static Dictionary<string, object> Machines(Dictionary<string, object> q, out string why) { using (var l = new Line()) { string a = l.Ask("machines " + Json.Write(q)); why = l.Why; var d = a == null ? null : Json.Parse(a) as Dictionary<string, object>; if (d != null && d.ContainsKey("error")) { why = "The engine that runs is older than this program. Restart it."; return null; } return d; } }

        // ---------- "adeebometer mcp": stdin and stdout for an assistant, the socket behind it. Nothing but answers on stdout
        public static int Bridge()
        {
            using (var i = Console.OpenStandardInput()) using (var o = Console.OpenStandardOutput()) using (var l = new Line())
            {
                var line = new MemoryStream(); var buf = new byte[65536]; bool skip = false;
                while (true)
                {
                    int n; try { n = i.Read(buf, 0, buf.Length); } catch (IOException) { n = 0; } int from = 0;
                    try
                    {
                        for (int j = 0; j < n; j++)
                        {
                            if (buf[j] != '\n') continue; if (!skip) line.Write(buf, from, j - from); from = j + 1; if (skip || line.Length > MaxLine) Tell(o, Error(-32600, "Invalid request: a message can be 64 KB at most")); else One(line.ToArray(), l, o); line = new MemoryStream(); skip = false;
                        }
                        if (n == 0) { if (skip) Tell(o, Error(-32600, "Invalid request: a message can be 64 KB at most")); else One(line.ToArray(), l, o); return 0; }
                        if (!skip) { line.Write(buf, from, n - from); if (line.Length > MaxLine) { skip = true; line = new MemoryStream(); } }
                    }
                    catch (IOException) { return 0; }   /* the assistant is gone */
                }
            }
        }
        static void One(byte[] b, Line l, Stream o)
        {
            if (Blank(b)) return; string s = Text(b); if (s != null) s = s.TrimEnd('\r');
            string here = Mcp.Handle(s, (t, a) => Tuple.Create(false, "")); if (s == null) { Tell(o, here); return; }
            if (here == null) { l.Tell(s); return; }   /* a notification: nobody waits for an answer */
            if (s.TrimStart().Length == 0 || s.TrimStart()[0] != '{' && s.TrimStart()[0] != '[') { Tell(o, here); return; }   /* the window's own plain words are no question of an assistant */
            string desk = Mcp.AtDesk(s, here, l.Ask); if (desk != null) { Tell(o, desk); return; }   /* the two questions the desktop answers */
            string answer = l.Ask(s); if (answer == null) { string why = l.Why; answer = Mcp.Handle(s, (t, a) => Tuple.Create(false, why)); }   /* the engine isn't there: who we are and what can be asked is still said */
            Tell(o, answer);
        }
        static void Tell(Stream o, string s) { var b = Encoding.UTF8.GetBytes(s + "\n"); o.Write(b, 0, b.Length); o.Flush(); }
    }
}
