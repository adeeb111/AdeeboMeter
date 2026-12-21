using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AdeeboMeter
{
    /* AppDoor (MindBot's appdoor/native, appdoor.dll beside the exe): the door for REMOTE agents, controllers on other PCs.
       Agents on this PC keep MindBot's door (Door.cs, --mcp) with the shell, its prompts and resources. AppDoor gets the shell
       catalog's commands that only look or send test traffic, never the shell itself, and nothing that changes the PC. Off until
       the person turns Remote agents on in Settings > General, and then only for controllers added there. */
    static class RemoteDoor
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string path);
        const string AppId = "adeebometer";
        static AppDoorSdk.Door door; static readonly object k = new object();
        static Dictionary<string, Dictionary<string, object>> tools = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        static string why = "";

        static string DllPath { get { return Path.Combine(Program.Dir ?? "", "appdoor.dll"); } }
        static string SettingsFile { get { return Path.Combine(Program.DataDir, "appdoor-settings.json"); } }
        /* the program loads DLLs from System32 only (Program.Main): appdoor.dll is loaded by its whole path first, so the binding finds it */
        static bool Load() { return File.Exists(DllPath) && LoadLibraryW(DllPath) != IntPtr.Zero; }

        /* AdeeboMeter.exe --mcp --remote: the program a remote controller's connection starts; AppDoor's helper marks it remote
           before its first message, so it can never pass for an agent on this PC */
        internal static int Helper()
        {
            if (!Load()) { Console.Error.WriteLine("AdeeboMeter: remote agents need appdoor.dll beside AdeeboMeter.exe."); return 1; }
            return AppDoorSdk.Door.Helper(AppId, "AdeeboMeter");
        }

        /* in the running app, once the shell's catalog can be read: off thread, never in the way of the window */
        internal static void Open()
        {
            lock (k) if (door != null) return;
            if (!Load()) { why = "appdoor.dll isn't beside AdeeboMeter.exe"; return; }
            try
            {
                bool first = !File.Exists(SettingsFile);
                var d = AppDoorSdk.Door.OpenOn(Abilities(), SettingsFile, Work, delegate(string q) { return AppDoorSdk.Said.CantAsk; });
                /* the first time: off, and when it is turned on, looks and test traffic only, no personal data */
                if (first) d.Set("{\"on\":false,\"max_level\":\"P1\",\"personal\":false,\"remote\":{\"on\":false,\"max_level\":\"P1\",\"personal\":false}}");
                lock (k) door = d;
                Program.Log("appdoor: open, " + tools.Count + " abilities from the shell's catalog; remote agents " + (On ? "on" : "off"));
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; why = e.Message; Program.Log("appdoor: not open - " + e.Message); }
        }
        internal static void Close() { lock (k) { if (door != null) door.Dispose(); door = null; } }

        /* the shell's catalog as AppDoor abilities: what only looks is P0, what sends test traffic P1; acts and the shell are left out */
        static string Abilities()
        {
            var caps = new List<object>(); var map = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (var t in AppTools.HostCatalog().OfType<Dictionary<string, object>>())
            {
                string needs = Convert.ToString(t["needs"], CultureInfo.InvariantCulture), name = Convert.ToString(t["name"], CultureInfo.InvariantCulture);
                if (needs != "look" && needs != "traffic") continue;
                string id = new string(name.ToLowerInvariant().Select(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' ? c : '_').ToArray()).Trim('_');
                if (id.Length < 2 || id.Length > 64 || id[0] < 'a' || id[0] > 'z' || id.StartsWith("appdoor", StringComparison.Ordinal) || map.ContainsKey(id)) continue;
                bool traffic = needs == "traffic"; object ts; double s = t.TryGetValue("time_s", out ts) && ts is double ? (double)ts : 10;
                var props = new Dictionary<string, object>(); var req = new List<object>();
                foreach (var i in ((t["inputs"] as List<object>) ?? new List<object>()).OfType<Dictionary<string, object>>())
                {
                    string n = Convert.ToString(i["name"], CultureInfo.InvariantCulture), ty = Convert.ToString(i["type"], CultureInfo.InvariantCulture);
                    if (n == "" || n.StartsWith("_", StringComparison.Ordinal)) continue;
                    var p = new Dictionary<string, object> { { "type", ty == "number" ? "number" : "string" } };
                    object ch; if (i.TryGetValue("choices", out ch) && ch is List<object>) p["enum"] = ch;
                    object w; if (i.TryGetValue("what", out w) && w is string) p["description"] = w;
                    props[n] = p; object r; if (i.TryGetValue("required", out r) && r is bool && (bool)r) req.Add(n);
                }
                var inputs = new Dictionary<string, object> { { "type", "object" }, { "additionalProperties", false }, { "properties", props } };
                if (req.Count > 0) inputs["required"] = req;
                string what = Convert.ToString(t["what"], CultureInfo.InvariantCulture); if (what.Length < 4) what = name + " in AdeeboMeter";
                caps.Add(new Dictionary<string, object> {
                    { "id", id }, { "capability_version", "1.0.0" }, { "group", Convert.ToString(t["group"], CultureInfo.InvariantCulture) == "" ? "AdeeboMeter" : t["group"] },
                    { "what", what }, { "level", traffic ? "P1" : "P0" }, { "data_class", "general" }, { "reviewed_for_agents", true }, { "default_visibility", "featured" },
                    { "execution", new Dictionary<string, object> { { "access", traffic ? "observe" : "read" }, { "lifecycle", "on_demand" }, { "interface", "headless" }, { "isolation", "embedded" },
                        { "connectivity", traffic ? "internet" : "offline" }, { "approval", "none" }, { "recovery", "retry_safe" } } },
                    { "cost", traffic || s > 30 ? "heavy" : "light" }, { "timeout_ms", (double)Math.Max(5000, Math.Min(300000, (int)(s * 2000) + 5000)) },
                    { "cancellable", true }, { "idempotent", !traffic }, { "inputs", inputs },
                    { "output", new Dictionary<string, object> { { "summary", what } } },
                    { "side_effects", new List<object> { traffic ? "sends test traffic" : "none" } } });
                map[id] = t;
            }
            tools = map;
            return Json.Write(new Dictionary<string, object> { { "schema_version", "1.0.0" }, { "app_id", AppId }, { "app_version", Program.Version }, { "capabilities", caps } });
        }

        /* one call: its shell line, classed again by the shell (never an act), on the shell's one test-traffic allowance */
        static string Work(AppDoorSdk.Door.Call c)
        {
            string tool = c.Tool; int hash = tool.IndexOf('#'); if (hash >= 0) tool = tool.Substring(0, hash);
            Dictionary<string, object> t; if (!tools.TryGetValue(tool, out t)) throw new InvalidOperationException("AdeeboMeter has no such tool.");
            var args = (Json.ParseWhole(string.IsNullOrEmpty(c.ArgsJson) ? "{}" : c.ArgsJson) as Dictionary<string, object>) ?? new Dictionary<string, object>();
            string line = Convert.ToString(t["name"], CultureInfo.InvariantCulture);
            foreach (var i in ((t["inputs"] as List<object>) ?? new List<object>()).OfType<Dictionary<string, object>>())
            {
                string n = Convert.ToString(i["name"], CultureInfo.InvariantCulture); object v; if (!args.TryGetValue(n, out v) || v == null) continue;
                string q = AppTools.ShQ(Convert.ToString(v, CultureInfo.InvariantCulture)); if (q == null) throw new ArgumentException(n + " can't be used.");
                object pos; line += i.TryGetValue("positional", out pos) && pos is bool && (bool)pos ? " " + q : " --" + n + " " + q;
            }
            if (c.Preview) return "Would run in AdeeboMeter's shell: " + line;
            string w; int need = AppTools.ShellNeeds("remote", line, out w);
            if (need < 0 || (need & FullView.NeedAct) != 0) throw new InvalidOperationException("Not for remote agents: this line changes something.");
            bool traffic = (need & FullView.NeedTraffic) != 0;
            if (traffic)
            {
                if (AppTools.TrafficUsed() >= AppTools.TrafficPerHour) throw new InvalidOperationException("Not run: test traffic is limited to " + AppTools.TrafficPerHour + " runs an hour, and this hour's are used.");
                AppTools.TrafficNote();
            }
            var o = Json.ParseWhole(AppTools.ShellExec("remote", line, (int)Math.Max(5, Math.Min(300, Convert.ToDouble(t["time_s"], CultureInfo.InvariantCulture) * 2 + 5)), false, traffic, null)) as Dictionary<string, object>;
            object ex, outp; double e = o != null && o.TryGetValue("exit", out ex) && ex is double ? (double)ex : 1;
            string text = o != null && o.TryGetValue("out", out outp) ? Convert.ToString(outp, CultureInfo.InvariantCulture) : "";
            if (e >= 3) throw new InvalidOperationException(text.Trim() == "" ? "It failed." : text.Trim());
            return text.TrimEnd();
        }

        // ---------- Settings > General (only the app's own screen changes these; an agent never can)
        static Dictionary<string, object> Remote()
        {
            AppDoorSdk.Door d; lock (k) d = door; if (d == null) return null;
            var s = Json.ParseWhole(d.Settings) as Dictionary<string, object>; object r;
            return s != null && s.TryGetValue("remote", out r) ? r as Dictionary<string, object> : null;
        }
        internal static bool Ready { get { lock (k) return door != null; } }
        internal static bool On { get { var r = Remote(); object v; return r != null && r.TryGetValue("on", out v) && v is bool && (bool)v; } }
        internal static bool Personal { get { var r = Remote(); object v; return r != null && r.TryGetValue("personal", out v) && v is bool && (bool)v; } }
        internal static List<string> Controllers
        {
            get
            {
                var r = Remote(); object v; var l = new List<string>();
                if (r != null && r.TryGetValue("controllers", out v) && v is List<object>) foreach (var c in ((List<object>)v).OfType<Dictionary<string, object>>()) l.Add(Convert.ToString(c["name"], CultureInfo.InvariantCulture));
                return l;
            }
        }
        static string Set(string json) { AppDoorSdk.Door d; lock (k) d = door; if (d == null) return L.T("Remote agents aren't available: ") + why; try { d.Set(json); return null; } catch (ArgumentException e) { return e.Message; } }
        /* the door's own switch and the remote one go together: no agent comes in through AppDoor while Remote agents is off */
        internal static string SetOn(bool on) { string b = on ? "true" : "false"; return Set("{\"on\":" + b + ",\"remote\":{\"on\":" + b + "}}"); }
        internal static string SetPersonal(bool on) { string b = on ? "true" : "false"; return Set("{\"personal\":" + b + ",\"remote\":{\"personal\":" + b + "}}"); }
        internal static string Help()
        {
            if (!Ready) return L.T("Not available: ") + why;
            var c = Controllers; string t = On ? L.T("On: the controllers below, on other PCs, can read and measure - never change anything, never the shell.") : L.T("Off: no agent on another PC can reach AdeeboMeter. Agents on this PC are set above.");
            return t + " " + (c.Count == 0 ? L.T("No controller is added.") : L.T("Controllers: ") + string.Join(", ", c) + ".");
        }

        /* Add: a controller's name and its public key (64 letters and digits, from the controller). Remove: one by name. */
        internal static string AddController(IWin32Window owner)
        {
            using (var f = new Form { Text = L.T("Add a remote controller"), FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new System.Drawing.Size(460, 150), ShowInTaskbar = false })
            {
                var ln = new Label { Text = L.T("Name"), Left = 12, Top = 14, Width = 90 }; var tn = new TextBox { Left = 110, Top = 10, Width = 336, MaxLength = 40 };
                var lk = new Label { Text = L.T("Public key"), Left = 12, Top = 50, Width = 90 }; var tk = new TextBox { Left = 110, Top = 46, Width = 336, MaxLength = 128 };
                var ok = new Button { Text = L.T("Add"), Left = 270, Top = 104, Width = 84, DialogResult = DialogResult.OK }; var no = new Button { Text = L.T("Cancel"), Left = 362, Top = 104, Width = 84, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { ln, tn, lk, tk, ok, no }); f.AcceptButton = ok; f.CancelButton = no;
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                return Set(Json.Write(new Dictionary<string, object> { { "remote", new Dictionary<string, object> { { "add", new Dictionary<string, object> { { "name", tn.Text.Trim() }, { "key", tk.Text.Trim() } } } } } })) ?? L.T("Added.");
            }
        }
        internal static string RemoveController(IWin32Window owner)
        {
            var names = Controllers; if (names.Count == 0) return L.T("No controller is added.");
            using (var f = new Form { Text = L.T("Remove a remote controller"), FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new System.Drawing.Size(360, 100), ShowInTaskbar = false })
            {
                var cb = new ComboBox { Left = 12, Top = 12, Width = 336, DropDownStyle = ComboBoxStyle.DropDownList }; cb.Items.AddRange(names.Cast<object>().ToArray()); cb.SelectedIndex = 0;
                var ok = new Button { Text = L.T("Remove"), Left = 172, Top = 58, Width = 84, DialogResult = DialogResult.OK }; var no = new Button { Text = L.T("Cancel"), Left = 264, Top = 58, Width = 84, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { cb, ok, no }); f.AcceptButton = ok; f.CancelButton = no;
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                return Set(Json.Write(new Dictionary<string, object> { { "remote", new Dictionary<string, object> { { "remove", (string)cb.SelectedItem } } } })) ?? L.T("Removed.");
            }
        }
    }
}
