using System;
using System.IO;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec: the Microsoft Store copy (StoreCopy.cs) - with stand-in folders, no package needed
    static partial class SelfTest
    {
        static partial void R119StoreTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<Action<string>> inTemp = act =>
            {
                string r = Path.Combine(Path.GetTempPath(), "am-store-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(r);
                try { act(r); } finally { try { Directory.Delete(r, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            };
            T("Store copy: Open folder opens the package's own folder", () => inTemp(r =>
            {
                string local = Path.Combine(r, "Local"), cache = Path.Combine(r, @"pkg\LocalCache"), data = Path.Combine(local, "AdeeboMeter"), real = Path.Combine(cache, @"Local\AdeeboMeter");
                Directory.CreateDirectory(data);
                if (StoreCopy.RealFolder(data, local, cache) != data) throw new Exception("no private folder: the usual one should open");
                Directory.CreateDirectory(Path.Combine(real, "captures"));
                if (StoreCopy.RealFolder(data, local, cache) != real) throw new Exception("the private folder isn't opened: " + StoreCopy.RealFolder(data, local, cache));
                if (StoreCopy.RealFolder(Path.Combine(data, "captures"), local, cache) != Path.Combine(real, "captures")) throw new Exception("a folder inside it");
                if (StoreCopy.RealFolder(data, local, "") != data) throw new Exception("Windows gave no folder: the usual one should open");
                string other = local + "Low"; if (StoreCopy.RealFolder(other, local, cache) != other) throw new Exception("a folder outside AppData Local moved");
                if (!Program.Packaged && StoreCopy.RealFolder(Program.DataDir) != Program.DataDir) throw new Exception("the installed copy's folder changed");
            }));
            T("Store copy: the assistants' command has no version in it", () => inTemp(r =>
            {
                string exe = @"C:\Program Files\WindowsApps\AdeebKhan.AdeeboMeter_1.1.9.0_x64__x\AdeeboMeter.exe";
                if (StoreCopy.Agent(exe, r) != exe) throw new Exception("alias switched off: the exe's own path is the one that works");
                string a = Path.Combine(r, StoreCopy.AliasExe); File.WriteAllText(a, "");
                if (StoreCopy.Agent(exe, r) != a) throw new Exception("the alias isn't used");
                if (!Program.Packaged && StoreCopy.AgentMoves) throw new Exception("the installed copy got the Store's note");
            }));
            T("Store copy: a second start at sign-in ends without a word", () =>
            {
                if (Type.GetType("Mono.Runtime") == null) { IntPtr fa = IntPtr.Zero; bool owed = WinCall.Begin(); try { fa = WinCall.Factory("Windows.ApplicationModel.AppInstance", "9d11e77f-9ea6-47af-a6ec-46784c5ba254"); if (fa == IntPtr.Zero) throw new Exception("Windows' start answer isn't there"); } finally { WinCall.Free(ref fa); WinCall.End(owed); } }
                if (!Program.Packaged && StoreCopy.Family() != "") throw new Exception("a package name without a package");
                if (!StoreCopy.IsSignIn(1020) || StoreCopy.IsSignIn(0) || StoreCopy.IsSignIn(3) || StoreCopy.IsSignIn(null)) throw new Exception("which start is Windows' own");
                bool c = false; int took = 0; Func<bool> take = () => { took++; return true; };
                if (!StoreCopy.EndQuietly(true, () => 1, take, ref c) || c || took != 0) throw new Exception("a copy runs: the sign-in start should end");
                if (StoreCopy.EndQuietly(false, () => 1, take, ref c) || c || took != 0) throw new Exception("a start by hand should still open the window");
                if (StoreCopy.EndQuietly(true, () => 0, take, ref c) || !c) throw new Exception("nothing runs any more: this one should start");
                c = false; if (!StoreCopy.EndQuietly(true, () => 0, () => false, ref c)) throw new Exception("the lock never came free: end, don't ask");
                c = true; if (StoreCopy.EndQuietly(true, () => 1, take, ref c)) throw new Exception("the first copy must not end");
            });
        }
    }
}
