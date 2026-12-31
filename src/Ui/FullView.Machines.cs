// AdeeboMeter - My Machines on Windows: the page (drawn by src/Look/MachinesView.cs, the same as on Linux) and its rows in Settings.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        Panel machinesPage; DB machinesCanvas; readonly MachinesView machines = new MachinesView(); int machinesVer = -1; string mateCode = "", mateAddr = "", mateSaid = ""; DateTime mateCodeAt = DateTime.MinValue, machinesAsked = DateTime.MinValue; bool mateBusy;
        Panel BuildMachinesPage()
        {
            machinesPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false }; machinesCanvas = new DB { Name = "machinesCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            machines.Open = p => GoTab(p == 1 ? "mcompare" : p == 2 ? "mdetail" : "machines"); machines.Repaint = delegate { machinesCanvas.Invalidate(); }; machines.Check = delegate { if (MyMachine.On) MateDo(() => { Mate.Fresh(() => MyMachine.Report(M)); return ""; }); };
            machinesCanvas.Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics; Prep(g); g.TranslateTransform(0, machinesCanvas.AutoScrollPosition.Y); Begin(machinesCanvas); float x = 24 * S, y = 18 * S, w = machinesCanvas.ClientSize.Width - 48 * S; MachinesTake(); machines.Act = (r, n, go) => ActNamed(machinesCanvas, r, go, n); y = machines.Paint(g, x, y, w); Need(machinesCanvas, y);
            };
            Wire(machinesCanvas); machinesPage.Controls.Add(machinesCanvas); return machinesPage;
        }
        internal string PageNow { get { return tab + "|" + (tab == "settings" ? setSec : ""); } }   /* self-test */
        string machinesShown = ""; static bool OnMachines(string page) { return page == "machines" || page == "mcompare" || page == "mdetail"; }
        void MachinesTake() { if (MyMachine.On) { DateTime at; machines.All = Mate.Last(out at); machines.At = at; } else machines.All = null; machines.Settings = MyMachine.On ? null : (Action)delegate { OpenSettingsAt("My Machines"); }; machines.Me = Mate.Id; machines.Trouble = MyMachine.On ? Mate.Trouble : "My Machines is off. Switch it on in Settings."; machines.Busy = mateBusy || Mate.Busy; }
        void MachinesShow()
        {
            if (machinesPage == null) return; bool on = OnMachines(tab); machinesPage.Visible = on; if (on && machinesShown != tab) { machinesShown = tab; machinesCanvas.AutoScrollPosition = Point.Empty; } machines.Page = tab == "mcompare" ? 1 : tab == "mdetail" ? 2 : 0; if (!on || !MyMachine.On) return;
            if (Clock.Since(machinesAsked).TotalMinutes >= 5) { machinesAsked = DateTime.UtcNow; MateDo(() => { Mate.View(); return ""; }); } machinesCanvas.Invalidate();   /* the collector is asked while the page is open, at most every five minutes; Refresh asks at once */
        }
        void MachinesTick() { if (machinesVer == Mate.Ver) return; machinesVer = Mate.Ver; setCache = null; if (OnMachines(tab)) machinesCanvas.Invalidate(); if (tab == "settings") settingsCanvas.Invalidate(); if (sideNav != null) sideNav.Invalidate(); if (navStrip != null) navStrip.Invalidate(); }
        // one question to the machine that collects, off the window's thread. work: "" or what went wrong
        void MateDo(Func<string> work, Action done = null)
        {
            if (mateBusy) return; mateBusy = true; mateSaid = ""; System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string bad = ""; try { bad = work(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my machines: " + e); bad = "That didn't work: " + e.Message; }
                try { BeginInvoke((Action)delegate { mateBusy = false; mateSaid = bad; setCache = null; if (done != null) done(); if (OnMachines(tab)) machinesCanvas.Invalidate(); if (tab == "settings") settingsCanvas.Invalidate(); }); } catch (InvalidOperationException) { mateBusy = false; }
            });
            setCache = null; if (OnMachines(tab)) machinesCanvas.Invalidate(); if (tab == "settings") settingsCanvas.Invalidate();
        }

        // ---------- Settings
        static readonly string[] SetEvery = { "Once a day", "Every 12 hours", "Every 6 hours", "Every hour" }, SetCode = { "Show a code" }, SetPair = { "Type the code" }, SetDrop = { "Always on", "Remove" }, SetUnpair = { "Always on", "Unpair" };
        void SetMachines(bool on) { if (on && !Mate.Joined && !PairForm()) return; Cfg.Machines = on; Cfg.Save(); mateCode = ""; machinesAsked = DateTime.MinValue; setCache = null; BuildNavBar(); Invalidate(true); if (on) MateDo(() => { Mate.Fresh(() => MyMachine.Report(M)); return ""; }); }
        void MachineRows(Action<string, string, string, Func<string>, string[], Func<int>, Action<int>, Func<bool>, string> add)
        {
            const string sec = "My Machines"; Func<bool> on = () => MyMachine.On; Func<string, string> or = t => mateBusy ? AdeeboMeter.L.T("Asking...") : mateSaid != "" ? AdeeboMeter.L.T(mateSaid) : t;
            add(sec, "My Machines", TagLan, () => MyMachine.On ? Mate.Trouble != "" ? AdeeboMeter.L.T(Mate.Trouble) : AdeeboMeter.L.F("On: this PC sends its report to {0} by itself. It never waits for others.", Mate.HubName) : AdeeboMeter.L.T("Off. See your other computers in one place, read only and only on your home network. One Linux PC or Raspberry Pi of yours collects."), SetOnOff, () => MyMachine.On ? 0 : 1, i => SetMachines(i == 0), null, "machines fleet computers pi raspberry linux other pcs home");
            add(sec, "How often to collect", TagLan, () => or(AdeeboMeter.L.T("For all your machines. One that was off sends when it's back.")), SetEvery, () => Array.IndexOf(Mate.Hours, Mate.Every), i => MateDo(() => Mate.SetEvery(Mate.Hours[i]) ? "" : Mate.Trouble), on, "often hours day machines");
            add(sec, "Add a machine", TagLan, () => mateCode != "" && Clock.Since(mateCodeAt).TotalMinutes < 5 ? mateCode + "     " + mateAddr + "\n" + AdeeboMeter.L.T("Type this in Settings on the other machine. It works once, for five minutes.") : or(AdeeboMeter.L.T("Makes a code to type on the other machine.")), SetCode, () => -1, i => MateDo(() => { string at, c = Mate.NewCode(out at); mateCode = c; mateAddr = at; mateCodeAt = DateTime.UtcNow; return c == "" ? Mate.Trouble : ""; }), on, "add pair code machine");
            if (!MyMachine.On) return; DateTime when; foreach (var o in Report1.L(Mate.Last(out when), "machines"))
            {
                string id = Report1.S(o, "id"), name = Report1.S(o, "name"), sys = Report1.S(o, "system"); if (id == "") continue; bool me = id == Mate.Id, always = Report1.Get(o, "always") as bool? == true;
                add(sec, me ? AdeeboMeter.L.F("{0} (this PC)", name) : name, TagLan, () => sys + (always ? ". " + AdeeboMeter.L.T("Always on: silent is a trouble, not just away.") : ""), me ? SetUnpair : SetDrop, () => always ? 0 : -1, i => { if (i == 0) { MateDo(() => Mate.SetAlways(id, !always) ? "" : Mate.Trouble); return; } if (me && !Sure(AdeeboMeter.L.T("Unpair this PC? Its reports are deleted on the machine that collects."))) return; if (!me && !Sure(AdeeboMeter.L.F("Remove {0}? Its reports are deleted on the machine that collects.", name))) return; MateDo(() => { if (Mate.Remove(id)) return ""; if (!me) return Mate.Trouble; Mate.Leave(); return ""; }, () => { if (me) { Cfg.Machines = false; Cfg.Save(); BuildNavBar(); } }); }, on, "remove machine " + name.ToLowerInvariant());
            }
        }
        bool Sure(string q) { return MessageBox.Show(this, q, "AdeeboMeter", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes; }
        // the code from the machine that collects. true: paired
        bool PairForm()
        {
            using (var f = new Form { Text = L.T("My Machines"), FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, BackColor = Theme.Card, Font = Draw.fBody, KeyPreview = true, RightToLeft = L.IsRtl ? RightToLeft.Yes : RightToLeft.No, RightToLeftLayout = L.IsRtl })
            {
                int cw = Sc(420); bool busy = false, ok1 = false; Func<string, Font, Color, Label> lab = (t, fo, c) => new Label { Text = t, Font = fo, ForeColor = c, AutoSize = true, MaximumSize = new Size(cw, 0), BackColor = Theme.Card };
                var title = lab(L.T("Pair this PC"), Draw.fTitle, Theme.Ink); var hint = lab(L.T("On your Raspberry Pi or Linux PC that is always on: switch My Machines on there, then make a code.") + "\n\nadeebometer machines on\nadeebometer machines add", Draw.fSmall, Theme.Sub);
                var code = new RoundBox(cw, Draw.fInput, "K7QF-2M8P-9DXR") { Label = L.T("Code") }; var addr = new RoundBox(cw, Draw.fInput, "192.168.1.40") { Label = L.T("Address, only if it isn't found by itself") }; code.Box.AccessibleName = L.T("Code"); addr.Box.AccessibleName = L.T("Address, only if it isn't found by itself");
                var said = lab(" ", Draw.fSmall, Theme.Sub); said.MinimumSize = new Size(cw, Draw.fSmall.Height * 2 + 4); var ok = new PillButton(L.T("Pair"), PillButton.K.Primary); var no = new PillButton(L.T("Cancel"), PillButton.K.Quiet);
                Action go = delegate
                {
                    if (busy) return; busy = true; ok.Enabled = false; said.ForeColor = Theme.Sub; said.Text = L.T("Pairing..."); string c = code.Box.Text, a = addr.Box.Text; System.Threading.ThreadPool.QueueUserWorkItem(delegate
                    {
                        string bad; try { bad = MyMachine.Pair(c, a, M); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pair: " + e); bad = "That didn't work: " + e.Message; }
                        try { f.BeginInvoke((Action)delegate { if (f.IsDisposed) return; busy = false; ok.Enabled = true; if (bad == "") { ok1 = true; f.DialogResult = DialogResult.OK; return; } said.ForeColor = Theme.LvText(1); said.Text = L.T(bad); }); } catch (InvalidOperationException) { }
                    });
                };
                ok.Click += delegate { go(); }; no.Click += delegate { f.DialogResult = DialogResult.Cancel; }; f.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; f.DialogResult = DialogResult.Cancel; } else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; go(); } };
                f.Controls.AddRange(new Control[] { title, hint, code, addr, said, ok, no }); title.Location = new Point(Sc(20), Sc(18)); hint.Location = new Point(Sc(20), title.Bottom + Sc(6)); code.Location = new Point(Sc(20), hint.Bottom + Sc(14)); addr.Location = new Point(Sc(20), code.Bottom + Sc(12)); said.Location = new Point(Sc(20), addr.Bottom + Sc(10)); ok.Location = new Point(Sc(20) + cw - ok.Width, said.Bottom + Sc(8)); no.Location = new Point(ok.Left - no.Width - Sc(10), ok.Top + (ok.Height - no.Height) / 2); f.ClientSize = new Size(cw + Sc(40), ok.Bottom + Sc(18));
                Draw.FitOnShow(f, true); f.Shown += delegate { code.Box.Focus(); }; Kit.Polish(f); f.ShowDialog(this); return ok1;
            }
        }
    }
}
