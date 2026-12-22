// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== Edit games & servers
    // One game at a time: its name, the program that means it's running, and up to 12 servers (name, location, host name or IP,
    // how to measure). Everything is validated here and again when the file is read; nothing typed can become a command.
    sealed class GameEditor : Form
    {
        sealed class Line { public RoundBox Name, Where, Host, Port; public ComboBox How; public Label Result; public PillButton Remove; public Panel Row; public int Gen; }
        readonly Game g; readonly bool isNew;
        readonly RoundBox name, exe; readonly FlowLayoutPanel list; readonly Label err; readonly List<Line> lines = new List<Line>();
        public bool Saved;
        static readonly string[] HowNames = { "Auto (ping, then TCP)", "Ping (ICMP) only", "TCP port" };
        static int Sc(float v) { return (int)(v * Draw.S); }

        public GameEditor(Game game, bool asNew)
        {
            g = game; isNew = asNew;
            Text = asNew ? AdeeboMeter.L.T("Add a game") : AdeeboMeter.L.T("Edit") + " " + game.Name; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            if (SelfTest.Running) Opacity = 0;   /* 21 Dec: a test run in the background put its pop-ups on the screen of the person at the PC */
            StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Card; ForeColor = Theme.Ink; Font = Draw.fBody; KeyPreview = true;
            ClientSize = new Size(Sc(980), Sc(640)); Padding = new Padding(Sc(18)); Draw.FitOnShow(this, true);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Card, WrapContents = true, Padding = new Padding(0, 0, 0, Sc(8)) };
            name = new RoundBox(Sc(300), Draw.fInput, "e.g. My game") { Label = L.T("Game name") }   /* i18n L-6: the label isn't translated by RoundBox, the cue is */; name.Box.Text = game.Name ?? ""; name.Box.MaxLength = 40;
            exe = new RoundBox(Sc(380), Draw.fInput, "optional - e.g. VALORANT-Win64-Shipping") { Label = L.T("Program that means it's running") }; exe.Box.Text = string.Join("; ", game.Exes); exe.Box.MaxLength = 200;
            var pick = new PillButton("Pick from running programs...", PillButton.K.Chip) { Action = true, Margin = new Padding(0, Sc(22), 0, 0) };
            pick.Click += delegate { PickRunning(pick); };
            top.Controls.Add(name); top.Controls.Add(exe); top.Controls.Add(pick);

            var head = new Label { Dock = DockStyle.Top, Height = Sc(26), Text = AdeeboMeter.L.T("SERVERS  ·  name  ·  location  ·  host name or IP  ·  how to measure"), Font = Draw.fTiny, ForeColor = Theme.Muted, BackColor = Theme.Card, TextAlign = ContentAlignment.BottomLeft };
            list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Card };
            err = new Label { Dock = DockStyle.Bottom, Height = Sc(40), ForeColor = Theme.LvText(2), BackColor = Theme.Card, Font = Draw.fSmall, Text = "" };

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, BackColor = Theme.Card, WrapContents = true, Padding = new Padding(0, Sc(8), 0, 0) };
            var add = new PillButton("+ Add server", PillButton.K.Chip) { Action = true }; add.Click += delegate { if (lines.Count < 12) AddLine(new GameServer { Name = "", Where = "", Host = "", Port = 0, Kind = "exact" }); };
            var test = new PillButton("Test these now", PillButton.K.Chip) { Action = true }; test.Click += delegate { TestAll(); };
            var imp = new PillButton("Import...", PillButton.K.Chip) { Action = true }; imp.Click += delegate { Import(); };
            var expo = new PillButton("Export...", PillButton.K.Chip) { Action = true }; expo.Click += delegate { Export(); };
            var reset = new PillButton("Reset to defaults", PillButton.K.Chip) { Action = true, Visible = !g.Custom && !asNew }; reset.Click += delegate { if (AskCard.Show(this, L.T("Put this game back to the servers it came with? Your changes to it are removed."), "AdeeboMeter", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return; Games.Reset(g.Id); Saved = true; Close(); };   /* 19 Dec (T75-3): asked first - it can't be undone */
            var cancel = new PillButton("Cancel", PillButton.K.Chip) { Action = true }; cancel.Click += delegate { Close(); };
            var save = new PillButton("Save", PillButton.K.Primary); save.Click += delegate { Save(); };
            foreach (var b in new Control[] { add, test, imp, expo, reset, cancel, save }) { b.Margin = new Padding(0, 0, Sc(8), 0); bottom.Controls.Add(b); }
            var note = new Label { Dock = DockStyle.Bottom, Height = Sc(36), Font = Draw.fSmall, ForeColor = Theme.Muted, BackColor = Theme.Card, Text = AdeeboMeter.L.T("Auto tries a ping first and times a TCP connection when the server ignores ping. Host names are looked up fresh each time, so they follow a game's IP changes. At most 12 servers per game; ") + GamePing.MaxServers + " are watched at once." };

            Controls.Add(list); Controls.Add(head); Controls.Add(top); Controls.Add(err); Controls.Add(note); Controls.Add(bottom);
            foreach (var s in game.Servers.Take(12)) AddLine(s);
            if (lines.Count == 0) AddLine(new GameServer { Name = "", Where = "", Host = "", Port = 0, Kind = "exact" });
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            Kit.Polish(this);   /* B3 ML-3: the dark title bar and the shared dialog look, like every other pop-up */
        }

        void AddLine(GameServer s)
        {
            var row = new Panel { Width = Sc(930), Height = Sc(44), BackColor = Theme.Card, Margin = new Padding(0, 0, 0, Sc(4)) };
            var l = new Line { Row = row };
            l.Name = new RoundBox(Sc(150), Draw.fBody, "name") { Location = new Point(0, Sc(4)) }; l.Name.Box.Text = s.Name ?? ""; l.Name.Box.MaxLength = 30;
            l.Where = new RoundBox(Sc(150), Draw.fBody, "location") { Location = new Point(Sc(158), Sc(4)) }; l.Where.Box.Text = s.Where ?? ""; l.Where.Box.MaxLength = 40;
            l.Host = new RoundBox(Sc(260), Draw.fMonoS, "host name or IP") { Location = new Point(Sc(316), Sc(4)) }; l.Host.Box.Text = s.Host ?? ""; l.Host.Box.MaxLength = 253;
            l.How = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Draw.fSmall, Width = Sc(160), Location = new Point(Sc(584), Sc(10)), FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Ink };
            l.How.Items.AddRange(HowNames.Select(h => (object)AdeeboMeter.L.T(h)).ToArray()); l.How.SelectedIndex = s.Port > 0 ? 2 : s.Port < 0 ? 1 : 0;
            l.Port = new RoundBox(Sc(70), Draw.fBody, "port") { Location = new Point(Sc(752), Sc(4)), Visible = s.Port > 0 }; l.Port.Box.Text = s.Port > 0 ? s.Port.ToString(CultureInfo.InvariantCulture) : ""; l.Port.Box.MaxLength = 5;
            l.How.SelectedIndexChanged += delegate { l.Port.Visible = l.How.SelectedIndex == 2; if (l.Port.Visible && l.Port.Box.Text == "") l.Port.Box.Text = "443"; };
            l.Result = new Label { Location = new Point(Sc(828), Sc(14)), AutoSize = true, Font = Draw.fSmall, ForeColor = Theme.Muted, BackColor = Theme.Card };
            l.Remove = new PillButton("✕", PillButton.K.Chip) { Action = true, Location = new Point(Sc(884), Sc(6)), AccessibleName = "Remove this server" };
            l.Remove.Click += delegate { lines.Remove(l); list.Controls.Remove(row); row.Dispose(); };
            l.Host.Tag = s.Kind + "|" + s.Host;   /* the kind, and the host it was loaded with (bug-hunt M-6) */
            row.Controls.AddRange(new Control[] { l.Name, l.Where, l.Host, l.How, l.Port, l.Result, l.Remove });
            EventHandler stale = delegate { l.Gen++; l.Result.Text = ""; };   /* 19 Dec (T75-1): a result belongs to what was tested - an edit clears it, and a late answer for the old values is dropped */
            l.Host.Box.TextChanged += stale; l.Port.Box.TextChanged += stale; l.How.SelectedIndexChanged += stale;
            lines.Add(l); list.Controls.Add(row);
        }

        // what the form holds, as servers; null + a message when something isn't valid
        List<GameServer> Read(out string problem)
        {
            problem = null; var r = new List<GameServer>(); int n = 0;
            foreach (var l in lines)
            {
                n++; string host = l.Host.Box.Text.Trim(), nm = l.Name.Box.Text.Trim();
                if (host == "" && nm == "") continue;
                if (!Games.ValidHost(host)) { problem = AdeeboMeter.L.T("Line") + " " + n + ": \"" + (host.Length > 40 ? host.Substring(0, 40) + "..." : host) + "\" " + AdeeboMeter.L.T("isn't a host name or IP - letters, digits, dots and dashes only."); return null; }
                int port = l.How.SelectedIndex == 1 ? -1 : 0;
                if (l.How.SelectedIndex == 2 && (!int.TryParse(l.Port.Box.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535)) { problem = AdeeboMeter.L.T("Line") + " " + n + ": " + AdeeboMeter.L.T("the TCP port must be 1 - 65535."); return null; }
                // bug-hunt M-6: a Valve or estimated server whose address you changed is your own server now ("exact") - kept on reload
                string tag = l.Host.Tag as string ?? ""; int bar = tag.IndexOf('|'); string kind = bar >= 0 ? tag.Substring(0, bar) : tag, was = bar >= 0 ? tag.Substring(bar + 1) : "";
                if ((kind != "valve" && kind != "estimate") || !string.Equals(was, host, StringComparison.OrdinalIgnoreCase)) kind = "exact";
                r.Add(new GameServer { Name = nm == "" ? host : nm, Where = l.Where.Box.Text.Trim(), Host = host, Port = port, Kind = kind });
            }
            if (r.Select(z => z.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != r.Count) { problem = AdeeboMeter.L.T("Two servers have the same name - give each one its own."); return null; }
            return r;
        }
        void Save()
        {
            string problem; var servers = Read(out problem);
            string nm = name.Box.Text.Trim(); if (nm.Length > 40) nm = nm.Substring(0, 40).Trim();   /* review 1.1.6 U4 #13: the same 40 the save keeps, before the same-name check */
            if (problem == null && nm == "") problem = AdeeboMeter.L.T("Give the game a name.");
            var exes = exe.Box.Text.Split(';', ',').Select(ExeName).Where(z => z.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToArray();
            if (problem != null) { err.Text = problem; return; }
            if (!isNew && Games.All.Any(x => x.Id != g.Id && string.Equals(x.Name, nm, StringComparison.OrdinalIgnoreCase))) { err.Text = AdeeboMeter.L.T("You already have a game called ") + nm + " - pick another name, or edit that one."; return; }   /* bug-hunt ML-71: a rename can't take another game's name */
            if (isNew)
            {
                if (Games.All.Any(x => string.Equals(x.Name, nm, StringComparison.OrdinalIgnoreCase))) { err.Text = AdeeboMeter.L.T("You already have a game called ") + nm + " - pick another name, or edit that one."; return; }
                string id = new string(nm.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); if (id.Length == 0) id = "game"; if (id.Length > 30) id = id.Substring(0, 30);
                // two names that reduce to the same id ("CS 2" and "CS-2") get their own: my-cs2, my-cs2-2 ... never one replacing the other
                string baseId = "my-" + id, tryId = baseId; for (int n = 2; Games.All.Any(x => x.Id == tryId); n++) tryId = baseId + "-" + n;
                g.Id = tryId; g.Custom = true;
            }
            g.Name = nm; g.Exes = exes; g.Servers = servers;
            Games.SaveGame(g); Saved = true; Close();
        }
        // what's typed or pasted as the program: "C:\Games\VALORANT.exe" (quotes and all) -> VALORANT; nothing that can throw
        static string ExeName(string z)
        {
            z = (z ?? "").Trim().Trim('"', '\'', ' ');
            int cut = Math.Max(z.LastIndexOf('\\'), z.LastIndexOf('/')); if (cut >= 0) z = z.Substring(cut + 1);
            var bad = Path.GetInvalidFileNameChars(); z = new string(z.Where(c => !bad.Contains(c)).ToArray()).Trim();
            if (z.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) z = z.Substring(0, z.Length - 4);
            return z.Length > 60 ? z.Substring(0, 60) : z;
        }
        // one probe per line, off the window's thread; results shown beside each line
        void TestAll()
        {
            string problem; var servers = Read(out problem); if (problem != null) { err.Text = problem; return; }
            err.Text = "";
            var targets = lines.Where(l => l.Host.Box.Text.Trim() != "").ToList();
            foreach (var l in targets) l.Result.Text = "...";
            for (int i = 0; i < targets.Count && i < servers.Count; i++)
            {
                var l = targets[i]; var s = servers[i]; int g0 = l.Gen;
                Task.Factory.StartNew(() =>
                {
                    string used; double v = GamePing.Probe(s, out used);
                    string t = double.IsNaN(v) ? AdeeboMeter.L.T("no reply") : Math.Round(v) + " ms";
                    try { BeginInvoke((Action)delegate { if (!l.Result.IsDisposed && l.Gen == g0) l.Result.Text = t; }); } catch (InvalidOperationException) { }
                });
            }
        }
        void PickRunning(Control at)
        {
            var menu = Menus.Make();
            try
            {
                // read the name while the process object is still open, then dispose it (one step - reading after Dispose throws)
                var names = WindowedPids().Select(pid => { try { using (var p = Process.GetProcessById(pid)) return p.ProcessName; } catch (ArgumentException) { return ""; } catch (InvalidOperationException) { return ""; } catch (System.ComponentModel.Win32Exception) { return ""; } })   /* hang hunt 13 Dec: one window walk, then only those processes - MainWindowHandle walked every window once per process */
                    .Where(z => z != "" && !string.Equals(z, "AdeeboMeter", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(z => z, StringComparer.OrdinalIgnoreCase).Take(40).ToList();
                foreach (var n in names) { string pn = n; menu.Items.Add(pn, null, delegate
                {   /* bug-hunt L-118: added to the programs already listed (a game can have a launcher and the game itself), not instead of them */
                    var have = exe.Box.Text.Split(';').Select(z => z.Trim()).Where(z => z != "").ToList();
                    if (!have.Any(z => string.Equals(z, pn, StringComparison.OrdinalIgnoreCase))) have.Add(pn);
                    exe.Box.Text = string.Join("; ", have.Take(4));
                }); }
                if (names.Count == 0) menu.Items.Add("(no programs with a window)").Enabled = false;
            }
            catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; }
            menu.Closed += delegate { try { if (!IsDisposed) BeginInvoke((Action)delegate { menu.Dispose(); }); else menu.Dispose(); } catch (InvalidOperationException) { menu.Dispose(); } };
            menu.Show(at, new Point(0, at.Height));
        }
        // the same line format as games.txt, for this one game - a list a friend can import
        void Export()
        {
            string problem; var servers = Read(out problem); if (problem != null) { err.Text = problem; return; }
            using (var d = new SaveFileDialog { FileName = "AdeeboMeter-" + new string((name.Box.Text.Trim() == "" ? "game" : name.Box.Text.Trim()).Where(char.IsLetterOrDigit).ToArray()) + ".txt", Filter = "AdeeboMeter game list|*.txt", OverwritePrompt = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var l = new List<string> { "# AdeeboMeter game list - Gamer Zone > Edit > Import", "game|x|" + name.Box.Text.Trim().Replace("|", " ") + "|" + exe.Box.Text.Replace("|", " ").Replace(",", ";") };
                l.AddRange(servers.Select(s => "server|x|" + s.Name.Replace("|", " ") + "|" + (s.Where ?? "").Replace("|", " ") + "|" + s.Host + "|" + s.Port.ToString(CultureInfo.InvariantCulture) + "|" + s.Kind));
                try { File.WriteAllLines(d.FileName, l); err.Text = ""; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; err.Text = AdeeboMeter.L.T("Couldn't save: ") + e.Message; }
            }
        }
        void Import()
        {
            using (var d = new OpenFileDialog { Filter = "AdeeboMeter game list|*.txt|All files|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(d.FileName).Length > 64 * 1024) { err.Text = AdeeboMeter.L.T("That file is too big for a game list."); return; }
                    var got = new List<GameServer>(); int skipped = 0;
                    foreach (var raw in File.ReadLines(d.FileName).Take(200))
                    {
                        var f = raw.Split('|');
                        if (f[0] == "game" && f.Length >= 4 && name.Box.Text.Trim() == "") { string gn = f[2].Trim(); name.Box.Text = gn.Length > 40 ? gn.Substring(0, 40) : gn; }
                        if (f[0] == "game" && f.Length >= 4 && exe.Box.Text.Trim() == "") exe.Box.Text = string.Join("; ", f[3].Split(';').Select(ExeName).Where(z => z.Length > 0).Take(4));   /* bug-hunt ML-72: the programs come along too */
                        if (f[0] != "server" || f.Length < 7) continue;
                        int port; string host = f[4].Trim();
                        if (!Games.ValidHost(host) || !int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port < -1 || port > 65535) { skipped++; continue; }
                        got.Add(new GameServer { Name = f[2].Trim(), Where = f[3].Trim(), Host = host, Port = port, Kind = f[6].Trim() == "valve" ? "valve" : f[6].Trim() == "estimate" ? "estimate" : "exact" });
                    }
                    if (got.Count == 0) { err.Text = AdeeboMeter.L.T("No valid servers in that file."); return; }
                    // bug-hunt L-117: added after the servers already here (the same address and port once), up to 12 in all - never a silent replace
                    foreach (var l in lines.Where(z => z.Host.Box.Text.Trim() == "" && z.Name.Box.Text.Trim() == "").ToList()) { list.Controls.Remove(l.Row); l.Row.Dispose(); lines.Remove(l); }
                    int added = 0, dup = 0, full = 0;
                    foreach (var s in got)
                    {
                        // 19 Dec (T17-6): the same address AND port is a double (another port on the same host is another server); a name already used too
                        if (lines.Any(z => string.Equals(z.Host.Box.Text.Trim(), s.Host, StringComparison.OrdinalIgnoreCase) && (z.Port.Visible ? z.Port.Box.Text.Trim() : "0") == (s.Port > 0 ? s.Port.ToString(CultureInfo.InvariantCulture) : "0"))
                            || lines.Any(z => string.Equals(z.Name.Box.Text.Trim(), s.Name, StringComparison.OrdinalIgnoreCase))) { dup++; continue; }
                        if (lines.Count >= 12) { full++; continue; }
                        AddLine(s); added++;
                    }
                    err.Text = added + " added" + (dup > 0 ? " · " + dup + " already here" : "") + (full > 0 ? " · " + full + " didn't fit (12 at most)" : "") + (skipped > 0 ? " · " + skipped + " line(s) skipped - not a valid host name, IP or port" : "");
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; err.Text = AdeeboMeter.L.T("Couldn't read it: ") + e.Message; }
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        // the programs with a visible main window (no owner), each once
        static List<int> WindowedPids()
        {
            var l = new HashSet<int>();
            Native.EnumWindows(delegate(IntPtr hw, IntPtr x) { if (Native.IsWindowVisible(hw) && GetWindow(hw, 4) == IntPtr.Zero) { uint pid; GetWindowThreadProcessId(hw, out pid); if (pid != 0) l.Add((int)pid); } return true; }, IntPtr.Zero);   /* 4: GW_OWNER */
            return l.ToList();
        }
    }
}
