using System;
using System.Diagnostics;
using System.IO;

namespace AdeeboMeter
{
    // 22 Dec: what is different when the Microsoft Store installed this copy (Program.Packaged). Everything here asks Windows' own
    // package calls (WinCall) and falls back to what the installed copy does.
    static class StoreCopy
    {
        // the assistants' command: the alias in store\Package.appxmanifest - the same name as the installed copy's link (Mcp.LinkIn)
        internal const string AliasExe = "adeebometer-agent.exe";
        const int StartupTaskKind = 1020;   /* Windows.ApplicationModel.Activation.ActivationKind.StartupTask */

        static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }

        // ---------- where the files really are: Windows keeps a Store copy's new AppData files in the package's own LocalCache and
        // shows them to the app at the usual path - File Explorer sees only the real place
        static string LocalCache() { string f = Family(); return f == "" ? "" : Path.Combine(Local, "Packages", f, "LocalCache"); }
        // the package's own name, the same in every version; "" when this copy isn't from the Store
        internal static string Family()
        {
            int n = 0; if (Native.GetCurrentPackageFamilyName(ref n, null) != 122 || n <= 0 || n > 300) return "";   /* 122: the name's length is in n */
            var b = new char[n]; return Native.GetCurrentPackageFamilyName(ref n, b) != 0 ? "" : new string(b, 0, Math.Max(0, n - 1));   /* n counts the closing NUL */
        }
        internal static string RealFolder(string dir) { return Program.Packaged ? RealFolder(dir, Local, LocalCache()) : dir; }
        // the private folder when it is there; otherwise the usual one (files an installed copy made are changed in place)
        internal static string RealFolder(string dir, string local, string cacheDir)
        {
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(local) || string.IsNullOrEmpty(cacheDir)) return dir;
            string root = local.TrimEnd('\\') + "\\"; if (!dir.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return dir;
            string real = Path.Combine(cacheDir, "Local", dir.Substring(root.Length));
            return Directory.Exists(real) ? real : dir;
        }

        // ---------- the assistants' command: a Store copy's own folder is named by its version, the alias isn't. The alias can be
        // switched off in Windows' Settings: then the exe's own path, and AgentNote says to copy the setup again after an update
        internal static string Agent(string exe) { return Agent(exe, Path.Combine(Local, @"Microsoft\WindowsApps")); }
        internal static string Agent(string exe, string aliases) { string a = Path.Combine(aliases, AliasExe); return File.Exists(a) ? a : exe; }
        internal const string AliasOff = "This command stops working when the Store updates AdeeboMeter: copy the setup again then, or turn on AdeeboMeter's app execution alias in Windows' Settings first.";
        internal static bool AgentMoves { get { return Program.Packaged && Agent("") == ""; } }

        // ---------- started by Windows at sign-in (the package's startup task), not by you. Windows answers this once per start
        internal static bool SignInStart()
        {
            if (!Program.Packaged) return false;
            try
            {
                return IsSignIn(StartKind());
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("store copy: how it was started isn't known - " + (e.InnerException ?? e).Message); return false; }
        }
        // AppInstance.GetActivatedEventArgs().Kind; -1: Windows has nothing to say about this start
        internal static int StartKind()
        {
            WinCall.IAppInstance f = null; WinCall.IActivated a = null; int kind; bool owed = WinCall.Begin();
            try { f = WinCall.Factory<WinCall.IAppInstance>("Windows.ApplicationModel.AppInstance"); WinCall.Ok(f.GetActivatedEventArgs(out a)); if (a == null) return -1; WinCall.Ok(a.Kind(out kind)); return kind; }
            finally { WinCall.Free(a); WinCall.Free(f); WinCall.End(owed); }
        }
        internal static bool IsSignIn(object kind) { return kind != null && Convert.ToInt32(kind, System.Globalization.CultureInfo.InvariantCulture) == StartupTaskKind; }
        // a second start by the startup task: true = end now, without a word; false = go on. Nothing running (the lock is a dead
        // copy's on its way out): wait for the lock as a start by hand does
        internal static bool EndQuietly(bool signIn, Func<int> running, Func<bool> takeLock, ref bool created)
        {
            if (created || !signIn) return false;
            if (running() == 0) created = takeLock();
            return !created;
        }
        internal static int Running() { var o = Single.Others(); int n = o.Count; foreach (Process p in o) p.Dispose(); return n; }
    }
}
