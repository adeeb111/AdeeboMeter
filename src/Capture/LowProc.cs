// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AdeeboMeter
{
    // A helper started at LOW integrity (isolation hunt 13 Dec, Adeeb: "yes run on lower"). tshark reads packets that anyone on
    // the network can shape; Wireshark's dissectors have had memory bugs. At low integrity a dissector taken over can't write
    // to your files, your settings or the registry, and can't touch normal programs - it can only read and print. No admin
    // rights are needed: the token is this app's own, with its integrity lowered (what browsers do for their tabs).
    // If Windows refuses (an old or locked-down PC), the helper starts normally and the log says so - it still works.
    // Streams: Out and Err are always set; In only when asked for (live capture feeds packets in through it).
    sealed class LowProc
    {
        public Process P; public StreamReader Out, Err; public Stream In; public bool Low;
        public static volatile bool Off;   /* the self-test turns it off to compare */
        static volatile bool warned;

        public static LowProc Start(string exe, string args, string dir, bool stdin, Encoding enc)
        {
            if (!Off)
            {
                try { var lp = StartLow(exe, args, dir, stdin, enc); if (lp != null) return lp; }
                catch (Exception e) { if (e is OutOfMemoryException) throw; if (!warned) { warned = true; Program.Log("low integrity: " + e.Message + " - helpers start normally"); } }
            }
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = stdin, WorkingDirectory = dir, StandardOutputEncoding = enc, StandardErrorEncoding = enc };
            var p = Process.Start(psi); Job.Add(p);
            return new LowProc { P = p, Out = p.StandardOutput, Err = p.StandardError, In = stdin ? p.StandardInput.BaseStream : null, Low = false };
        }

        // where a low helper may write its temporary files (the normal Temp folder is closed to it)
        public static string LowTemp
        {
            get
            {
                string low = Path.Combine(Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) ?? "", "LocalLow", "AdeeboMeter", "tmp");
                try { Directory.CreateDirectory(low); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return low;
            }
        }

        // .NET's own lock around starting a program: our pipe ends are inheritable for a moment, and a program .NET started in that
        // moment would inherit them and hold the pipe open until it ended (the reader then waits for it). Holding the same lock
        // means the two never overlap. If a later .NET renamed the field, a private lock - the race comes back, nothing breaks.
        static readonly object startLock = StartLockOf();
        static object StartLockOf()
        {
            try { var f = typeof(Process).GetField("s_CreateProcessLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static); var o = f != null ? f.GetValue(null) : null; if (o != null) return o; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return new object();
        }

        internal static readonly System.Collections.Generic.HashSet<string> EnvKeep = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "SystemRoot", "windir", "SystemDrive", "Path", "PATHEXT", "ComSpec", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "CommonProgramFiles",
            "CommonProgramFiles(x86)", "CommonProgramW6432", "ProgramData", "ALLUSERSPROFILE", "APPDATA", "LOCALAPPDATA", "USERPROFILE", "HOMEDRIVE", "HOMEPATH",
            "USERNAME", "OS", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS" };   /* APPDATA: Wireshark reads its settings there */
        static LowProc StartLow(string exe, string args, string dir, bool stdin, Encoding enc)
        {
            lock (startLock) return StartLow2(exe, args, dir, stdin, enc);
        }
        static LowProc StartLow2(string exe, string args, string dir, bool stdin, Encoding enc)
        {
            IntPtr tok = IntPtr.Zero, dup = IntPtr.Zero, sid = IntPtr.Zero, label = IntPtr.Zero, env = IntPtr.Zero;
            IntPtr inR = IntPtr.Zero, inW = IntPtr.Zero, outR = IntPtr.Zero, outW = IntPtr.Zero, errR = IntPtr.Zero, errW = IntPtr.Zero;
            PI pi = new PI(); bool made = false;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), 0x0001 | 0x0002 | 0x0008 | 0x0080, out tok)) throw Fail("OpenProcessToken");   /* ASSIGN_PRIMARY, DUPLICATE, QUERY, ADJUST_DEFAULT */
                if (!DuplicateTokenEx(tok, 0, IntPtr.Zero, 2, 1, out dup)) throw Fail("DuplicateTokenEx");   /* impersonation level, a primary token */
                if (!ConvertStringSidToSid("S-1-16-4096", out sid)) throw Fail("ConvertStringSidToSid");   /* Low Mandatory Level */
                int size = Marshal.SizeOf(typeof(TML)) + GetLengthSid(sid);
                label = Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(new TML { Sid = sid, Attributes = 0x20 }, label, false);   /* SE_GROUP_INTEGRITY */
                if (!SetTokenInformation(dup, 25, label, size)) throw Fail("SetTokenInformation");   /* TokenIntegrityLevel */

                var sa = new SA { nLength = Marshal.SizeOf(typeof(SA)), bInheritHandle = 1 };
                if (!CreatePipe(out inR, out inW, ref sa, 0) || !CreatePipe(out outR, out outW, ref sa, 0) || !CreatePipe(out errR, out errW, ref sa, 0)) throw Fail("CreatePipe");
                SetHandleInformation(inW, 1, 0); SetHandleInformation(outR, 1, 0); SetHandleInformation(errR, 1, 0);   /* only the child's ends are inherited */

                // the environment: only what Windows and Wireshark need to start (20 Dec) - a low process can still read, so tokens or
                // keys a user keeps in variables don't go along - with Temp pointed where a low process may write
                var sb = new StringBuilder(); string tmp = LowTemp;
                foreach (DictionaryEntry kv in Environment.GetEnvironmentVariables())
                {
                    string k = (string)kv.Key; if (!EnvKeep.Contains(k)) continue;
                    sb.Append(k).Append('=').Append((string)kv.Value).Append('\0');
                }
                sb.Append("TMP=").Append(tmp).Append('\0').Append("TEMP=").Append(tmp).Append('\0').Append('\0');
                env = Marshal.StringToHGlobalUni(sb.ToString());

                var si = new SI { cb = Marshal.SizeOf(typeof(SI)), dwFlags = 0x100, hStdInput = inR, hStdOutput = outW, hStdError = errW };   /* STARTF_USESTDHANDLES */
                var cmd = new StringBuilder("\"" + exe + "\" " + (args ?? ""));
                // suspended: it joins the kill-on-exit job (and becomes a Process) before it runs a single instruction
                if (!CreateProcessAsUser(dup, exe, cmd, IntPtr.Zero, IntPtr.Zero, true, 0x08000000 | 0x00000400 | 0x00000004 | 0x00004000, env, dir, ref si, out pi)) throw Fail("CreateProcessAsUser");   /* NO_WINDOW, UNICODE_ENVIRONMENT, SUSPENDED, BELOW_NORMAL */
                var p = Process.GetProcessById(pi.dwProcessId);
                Job.Add(p);
                ResumeThread(pi.hThread);
                made = true;
                CloseHandle(inR); inR = IntPtr.Zero; CloseHandle(outW); outW = IntPtr.Zero; CloseHandle(errW); errW = IntPtr.Zero;
                var lp = new LowProc { P = p, Low = true };
                lp.Out = new StreamReader(new FileStream(new SafeFileHandle(outR, true), FileAccess.Read, 4096, false), enc); outR = IntPtr.Zero;
                lp.Err = new StreamReader(new FileStream(new SafeFileHandle(errR, true), FileAccess.Read, 4096, false), enc); errR = IntPtr.Zero;
                if (stdin) lp.In = new FileStream(new SafeFileHandle(inW, true), FileAccess.Write, 65536, false);
                else CloseHandle(inW);   /* nothing to read: it sees the end at once */
                inW = IntPtr.Zero;
                return lp;
            }
            finally
            {
                if (!made && pi.hProcess != IntPtr.Zero) { TerminateProcess(pi.hProcess, 1); }
                if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess); if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
                foreach (var h in new[] { inR, inW, outR, outW, errR, errW, tok, dup }) if (h != IntPtr.Zero) CloseHandle(h);
                if (sid != IntPtr.Zero) LocalFree(sid); if (label != IntPtr.Zero) Marshal.FreeHGlobal(label); if (env != IntPtr.Zero) Marshal.FreeHGlobal(env);
            }
        }
        // a running program's integrity level: 4096 low, 8192 medium (normal), 12288 high (admin); -1 when Windows won't say
        public static int IntegrityOf(Process p)
        {
            IntPtr tok = IntPtr.Zero, buf = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(p.Handle, 0x0008, out tok)) return -1;
                int len; GetTokenInformation(tok, 25, IntPtr.Zero, 0, out len); if (len <= 0) return -1;
                buf = Marshal.AllocHGlobal(len); if (!GetTokenInformation(tok, 25, buf, len, out len)) return -1;
                IntPtr sid = Marshal.ReadIntPtr(buf); int n = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                return n > 0 ? Marshal.ReadInt32(GetSidSubAuthority(sid, n - 1)) : -1;
            }
            catch (InvalidOperationException) { return -1; }
            finally { if (tok != IntPtr.Zero) CloseHandle(tok); if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
        }
        static Exception Fail(string what) { return new InvalidOperationException(what + " failed (" + Marshal.GetLastWin32Error() + ")"); }

        [StructLayout(LayoutKind.Sequential)] struct TML { public IntPtr Sid; public uint Attributes; }
        [StructLayout(LayoutKind.Sequential)] struct SA { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SI
        {
            public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }
        [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attrs, int level, int type, out IntPtr dup);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ConvertStringSidToSid(string sid, out IntPtr psid);
        [DllImport("advapi32.dll")] static extern int GetLengthSid(IntPtr sid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int cls, IntPtr info, int len, out int ret);
        [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
        [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthority(IntPtr sid, int i);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr token, int cls, IntPtr info, int len);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessAsUser(IntPtr token, string app, StringBuilder cmd, IntPtr pattrs, IntPtr tattrs, bool inherit, uint flags, IntPtr env, string dir, ref SI si, out PI pi);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CreatePipe(out IntPtr read, out IntPtr write, ref SA sa, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetHandleInformation(IntPtr h, int mask, int flags);
        [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);
    }
}
