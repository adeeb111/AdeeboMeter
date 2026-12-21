// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== MindBot's door for AI agents - 20 Dec (Adeeb)
    // "AdeeboMeter.exe --mcp" (Relay) is what an agent starts. It speaks no MCP itself: each line from the agent goes to the
    // running AdeeboMeter over a named pipe and each answer comes back. The pipe's name is made from a secret kept in
    // AdeeboMeter's settings folder (door-secret), the relay sends that secret first, and the pipe's security lets only this
    // Windows user in, never over the network. In the app, each relay is an agent with a number; its lines go to the Ask page
    // ({t:'door', agent, line}), where MindBot's door answers ({t:'door-out', agent, line}) using AppTools through the bridge.
    //
    //   agent --stdio--> --mcp relay --pipe--> Door (agent n) --> AskWindow (hidden if closed) --> MindBot door --> AppTools
    static class Door
    {
        const int MaxLine = 1000000, MaxAgents = 8;
        const string NotRunning = "AdeeboMeter isn't answering: open AdeeboMeter on this PC and turn on Settings > General > AI assistants.";

        // ---------------------------------------------------------------- the secret and the pipe's name
        static string SecretFile { get { return Path.Combine(Program.DataDir, "door-secret"); } }
        internal static string Secret()
        {
            try
            {
                if (File.Exists(SecretFile)) { string s = File.ReadAllText(SecretFile).Trim(); if (s.Length == 64) return s; }
                var b = new byte[32]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
                string made = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
                string tmp = SecretFile + ".tmp" + System.Diagnostics.Process.GetCurrentProcess().Id;
                File.WriteAllText(tmp, made);
                try { File.Move(tmp, SecretFile); }
                catch (IOException) { File.Delete(tmp); string s2 = File.ReadAllText(SecretFile).Trim(); if (s2.Length == 64) return s2; throw; }   /* the other side made it first: theirs */
                return made;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("door: the secret - " + e.Message); return null; }
        }
        internal static string PipeName(string secret)
        {
            byte[] h; using (var sha = SHA256.Create()) h = sha.ComputeHash(Encoding.UTF8.GetBytes("adeebometer-door:" + secret));
            return "AdeeboMeter.door." + BitConverter.ToString(h, 0, 12).Replace("-", "").ToLowerInvariant();
        }
        static bool Same(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0;
        }

        // one line of at most max characters: past that, the rest of the line is read and dropped (over = true); null at the end
        internal static string ReadBounded(TextReader r, int max, out bool over)
        {
            over = false; var sb = new StringBuilder(); int c; bool any = false;
            while ((c = r.Read()) >= 0)
            {
                any = true; if (c == '\n') break;
                if (sb.Length < max) sb.Append((char)c); else over = true;
            }
            if (!any) return null;
            if (sb.Length > 0 && sb[sb.Length - 1] == '\r') sb.Length--;
            return over ? "" : sb.ToString();
        }
        static object IdOf(string line)
        {
            try { var m = Json.ParseWhole(line) as Dictionary<string, object>; object id; return m != null && m.TryGetValue("id", out id) && (id is string || id is double) ? id : null; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
        }
        static string Refuse(object id, string why) { return Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "error", new Dictionary<string, object> { { "code", -32000.0 }, { "message", why } } } }); }

        // ---------------------------------------------------------------- AdeeboMeter.exe --tool <name> [name=value ...]
        // one question to the running AdeeboMeter from a command line or an agent's terminal, through the same door and the
        // same Settings > AI assistants level as --mcp; the answer (the tool's text, JSON for most) on standard output (20 Dec, Adeeb)
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        public static int Cli(string[] a)
        {
            Stream outS = null;
            try { if (!Console.IsOutputRedirected) AttachConsole(-1); outS = Console.OpenStandardOutput(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var w = new StreamWriter(outS ?? Stream.Null, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            if (a.Length == 0 || a[0] == "help" || a[0] == "--help")
            {
                w.WriteLine("AdeeboMeter.exe --tool <name> [name=value ...]   asks the running AdeeboMeter; the answer is JSON");
                foreach (var t in AppTools.Tools) w.WriteLine("  " + t[0] + (t[3] == "3" ? "   (changes something - asks first)" : ""));
                w.WriteLine("example:  AdeeboMeter.exe --tool events_since after=0 severity=major   AdeeboMeter.exe --tool shell command=\"history | tail\"");
                return 0;
            }
            string tool = a[0].Replace('-', '_').ToLowerInvariant();
            if (!AppTools.Tools.Any(t => t[0] == tool)) { w.WriteLine("unknown tool: " + a[0] + " - AdeeboMeter.exe --tool help lists them"); return 2; }
            var args = new Dictionary<string, object>();
            foreach (var kv in a.Skip(1))
            {
                int eq = kv.IndexOf('='); if (eq <= 0) { w.WriteLine("give name=value, not: " + kv); return 2; }
                string n = kv.Substring(0, eq).Trim(), v = kv.Substring(eq + 1); double d;
                if (n == "inputs") args[n] = v.Split('|').Cast<object>().ToList();
                else if (v == "true" || v == "false") args[n] = v == "true";
                else if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && n != "target" && n != "date" && n != "before" && n != "command") args[n] = d;
                else args[n] = v;
            }
            var lines = new[] {
                Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", 1.0 }, { "method", "initialize" }, { "params", new Dictionary<string, object> { { "protocolVersion", "2025-06-18" }, { "capabilities", new Dictionary<string, object>() }, { "clientInfo", new Dictionary<string, object> { { "name", "adeebometer-cli" }, { "version", Program.Version } } } } } }),
                Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "method", "notifications/initialized" } }),
                Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", 2.0 }, { "method", "tools/call" }, { "params", new Dictionary<string, object> { { "name", tool }, { "arguments", args } } } }) };
            string answer = null; bool isErr = true; var got = new ManualResetEventSlim(false);
            Action<string> take = l =>
            {
                var m = Json.ParseWhole(l) as Dictionary<string, object>; object id; if (m == null || !m.TryGetValue("id", out id) || !(id is double) || (double)id != 2) return;
                object r, er; if (m.TryGetValue("error", out er)) { var e = er as Dictionary<string, object>; object msg; answer = e != null && e.TryGetValue("message", out msg) ? msg as string : "refused"; }
                else if (m.TryGetValue("result", out r)) { var res = r as Dictionary<string, object>; object c, ie; var parts = res != null && res.TryGetValue("content", out c) ? c as List<object> : null; answer = parts == null ? "" : string.Join("\n", parts.OfType<Dictionary<string, object>>().Select(p => { object t; return p.TryGetValue("text", out t) ? t as string : ""; })); isErr = res != null && res.TryGetValue("isError", out ie) && ie is bool && (bool)ie; }
                got.Set();
            };
            Run(new StringReader(string.Join("\n", lines) + "\n"), take, () => got.Wait(16 * 60000));
            w.WriteLine(answer ?? NotRunning); return answer != null && !isErr ? 0 : 1;
        }

        // ---------------------------------------------------------------- the relay: AdeeboMeter.exe --mcp
        public static int Relay()
        {
            Program.Log("door: an agent started the relay");
            var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            object outLock = new object();
            Run(input, l => { lock (outLock) { try { output.WriteLine(l); } catch (IOException) { } } }, null);
            Program.Log("door: the agent left");
            return 0;
        }
        // the lines of input up the pipe, every answer to say; atEnd (the CLI) waits for its answer before the pipe closes
        static void Run(TextReader input, Action<string> say, Action atEnd)
        {
            NamedPipeClientStream pipe = null; StreamWriter up = null;
            Func<string> connect = () =>
            {
                string secret = Secret(); if (secret == null) return "AdeeboMeter couldn't use its settings folder.";
                var p = new NamedPipeClientStream(".", PipeName(secret), PipeDirection.InOut, PipeOptions.Asynchronous);
                try { p.Connect(2000); }
                catch (TimeoutException) { p.Dispose(); return NotRunning; }
                catch (IOException e) { p.Dispose(); return NotRunning + " (" + e.Message + ")"; }
                catch (UnauthorizedAccessException) { p.Dispose(); return "AdeeboMeter is running for another Windows user - it only answers its own user."; }
                if (Environment.OSVersion.Platform == PlatformID.Win32NT && !Native.PipeServerIsMe(p.SafePipeHandle))   /* never a squatter's answers */
                { p.Dispose(); return "Refused: what answered on AdeeboMeter's pipe isn't AdeeboMeter running as you. Restart this PC, then try again."; }
                var w = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                try { w.WriteLine(secret); } catch (IOException) { p.Dispose(); return NotRunning; }
                var conn = p;
                new Thread(() =>
                {
                    try { var rd = new StreamReader(conn, new UTF8Encoding(false)); string l; bool over; while ((l = ReadBounded(rd, 8000000, out over)) != null) if (!over && l.Trim() != "") say(l); }
                    catch (IOException) { } catch (ObjectDisposedException) { }
                }) { IsBackground = true, Name = "door-down" }.Start();
                pipe = p; up = w; return null;
            };
            try
            {
                string why = connect();
                if (why != null) Program.Log("door: " + why);
                string line; bool tooBig;
                while ((line = ReadBounded(input, MaxLine, out tooBig)) != null)
                {
                    if (tooBig) { say(Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", null }, { "error", new Dictionary<string, object> { { "code", -32600.0 }, { "message", "message too large" } } } })); continue; }
                    if (line.Trim() == "") continue;
                    if (pipe == null || !pipe.IsConnected) { if (pipe != null) { try { pipe.Dispose(); } catch (IOException) { } pipe = null; } why = connect(); }
                    if (pipe != null) { try { up.WriteLine(line); continue; } catch (IOException) { try { pipe.Dispose(); } catch (IOException) { } pipe = null; why = NotRunning; } catch (ObjectDisposedException) { pipe = null; why = NotRunning; } }
                    object id = IdOf(line); if (id != null) say(Refuse(id, why ?? NotRunning));
                }
                if (atEnd != null && pipe != null) atEnd();
            }
            catch (IOException e) { Program.Log("door relay: " + e.Message); }
            if (pipe != null) try { pipe.Dispose(); } catch (IOException) { }
        }

        // ---------------------------------------------------------------- the running app: the pipe and the agents
        sealed class Agent { public int N; public NamedPipeServerStream P; public readonly BlockingCollection<string> Out = new BlockingCollection<string>(200); }
        static readonly ConcurrentDictionary<int, Agent> agents = new ConcurrentDictionary<int, Agent>();
        static int next; static Thread host; static volatile bool hostOn; static volatile int hostGen; static volatile NamedPipeServerStream current;
        static SynchronizationContext ui; static Monitor mon;
        // called every second from the app's tick (the UI thread): the level in Settings opens and closes the pipe
        public static void Sync(Monitor m)
        {
            if (ui == null) ui = SynchronizationContext.Current; mon = m;
            AppTools.Sync();
            bool want = Cfg.McpLevel > 0 && !Report.Active;
            if (want && !hostOn)
            {
                string secret = Secret(); if (secret == null) return;
                hostOn = true; int gen = ++hostGen; string name = PipeName(secret);
                host = new Thread(() => Host(name, secret, gen)) { IsBackground = true, Name = "door-host", Priority = ThreadPriority.BelowNormal }; host.Start();
                Program.Log("door: on - agents on this PC can ask");
            }
            else if (!want && hostOn)
            {
                hostOn = false; var c = current; if (c != null) try { c.Dispose(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                foreach (var a in agents.Values) Drop(a);
                Program.Log("door: off");
            }
        }
        static void Host(string name, string secret, int gen)
        {
            while (hostOn && gen == hostGen)
            {
                NamedPipeServerStream p = null;
                try
                {
                    p = MakePipe(name); current = p;
                    var ar = p.BeginWaitForConnection(null, null);
                    while (hostOn && gen == hostGen && !ar.AsyncWaitHandle.WaitOne(1000)) { }
                    if (!hostOn || gen != hostGen) { p.Dispose(); p = null; break; }
                    p.EndWaitForConnection(ar);
                    var conn = p; p = null; current = null;
                    new Thread(() => Serve(conn, secret)) { IsBackground = true, Name = "door-agent", Priority = ThreadPriority.BelowNormal }.Start();
                }
                catch (Exception e)
                {
                    if (e is OutOfMemoryException) throw;
                    if (hostOn) { Program.Log("door host: " + e.Message); Thread.Sleep(1000); }
                }
                finally { if (p != null) try { p.Dispose(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } }
            }
        }
        // one relay: the secret first (10 s), then each line to the Ask page; its answers go out on their own thread, in order
        static void Serve(NamedPipeServerStream p, string secret)
        {
            Agent a = null;
            try
            {
                var rd = new StreamReader(p, new UTF8Encoding(false)); bool over;
                string first = null; var got = new ManualResetEventSlim(false);
                ThreadPool.QueueUserWorkItem(_ => { try { first = ReadBounded(rd, 200, out over); } catch (IOException) { } catch (ObjectDisposedException) { } finally { try { got.Set(); } catch (ObjectDisposedException) { } } });
                if (!got.Wait(10000) || !Same(first, secret)) { Program.Log("door: a connection without the secret was turned away"); return; }
                if (agents.Count >= MaxAgents) { Program.Log("door: too many agents"); return; }
                a = new Agent { N = Interlocked.Increment(ref next), P = p }; agents[a.N] = a;
                var ag = a;
                new Thread(() =>
                {
                    var w = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                    try { foreach (var l in ag.Out.GetConsumingEnumerable()) w.WriteLine(l); }
                    catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
                }) { IsBackground = true, Name = "door-up" }.Start();
                Program.Log("door: agent " + a.N + " came in");
                string line;
                while (hostOn && (line = ReadBounded(rd, MaxLine, out over)) != null)
                {
                    if (over) { Out(a.N, Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", null }, { "error", new Dictionary<string, object> { { "code", -32600.0 }, { "message", "message too large" } } } })); continue; }
                    if (line.Trim() == "") continue;
                    In(a.N, line);
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; if (!(e is IOException || e is ObjectDisposedException)) Program.Log("door agent: " + e.Message); }
            finally
            {
                if (a != null) { Drop(a); Program.Log("door: agent " + a.N + " left"); }
                else try { p.Dispose(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            }
        }
        static void Drop(Agent a)
        {
            Agent x; agents.TryRemove(a.N, out x);
            FullView.AgentForget("agent:" + a.N.ToString(System.Globalization.CultureInfo.InvariantCulture));   /* its shell folder and variables go with it */
            try { a.Out.CompleteAdding(); } catch (ObjectDisposedException) { }
            try { a.P.Dispose(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
        // a line from agent n, to the Ask page on the window thread (opened hidden when it isn't open)
        static void In(int n, string line)
        {
            var c = ui; var m = mon;
            if (c == null || m == null) { object id = IdOf(line); if (id != null) Out(n, Refuse(id, "AdeeboMeter is still starting - try again in a moment.")); return; }
            c.Post(_ =>
            {
                try { AskWindow.DoorIn(m, n, line); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("door: " + e.Message); object id = IdOf(line); if (id != null) Out(n, Refuse(id, "AdeeboMeter's Ask couldn't take it: " + e.Message)); }
            }, null);
        }
        // the page's answer for agent n (a gone agent's answer is dropped)
        public static void Out(int n, string line)
        {
            Agent a; if (line == null || !agents.TryGetValue(n, out a)) return;
            try { if (!a.Out.TryAdd(line, 1000)) Program.Log("door: agent " + n + " isn't reading - an answer was dropped"); }
            catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
        }
        // a line the page can't take (it couldn't start): the agent is told, never left waiting
        public static void Fail(int n, string line, string why) { object id = IdOf(line); if (id != null) Out(n, Refuse(id, why)); }

        // only this Windows user may connect, never from another PC (the NETWORK group is turned away)
        internal static PipeSecurity PipeRules()
        {
            var sec = new PipeSecurity(); SecurityIdentifier me; using (var w = WindowsIdentity.GetCurrent()) me = w.User;
            sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            /* CreateNewInstance: the next listener is made while an agent is connected */
            sec.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance, AccessControlType.Allow));
            return sec;
        }
        static NamedPipeServerStream MakePipe(string name)
        {
            try { return new NamedPipeServerStream(name, PipeDirection.InOut, MaxAgents + 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, PipeRules()); }
            catch (Exception e) { if (!(e is NotImplementedException || e is PlatformNotSupportedException)) throw; return new NamedPipeServerStream(name, PipeDirection.InOut, MaxAgents + 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous); }   /* Mono (the self-test on Linux) has no pipe security */
        }
    }
}
