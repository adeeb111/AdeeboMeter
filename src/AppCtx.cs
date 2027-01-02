// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== the app: widget, tray, hover
    sealed class AppCtx : ApplicationContext
    {
        readonly Monitor M = new Monitor();
        readonly LayeredForm widget = new LayeredForm(), detailWin = new LayeredForm();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer ui = new System.Windows.Forms.Timer();
        public static volatile Snap Rewind; public static DateTime RewindUntil;   /* History's minute, shown on the widget while you drag */
        readonly Control marshal = new Control();
        readonly Icon appIcon;
        FullView full;
        readonly Dictionary<string, RectangleF> hits = new Dictionary<string, RectangleF>();
        bool covered, hovered, revealed, widgetOn = true, autoStart = Setup.RunningInstalled;   /* a downloaded or portable copy never starts with Windows unless you ask */ volatile bool quitting; bool openFirst; string crashNote, balloonTool; HotKey slowKey; Rectangle foldedAt; DateTime insideAt;
        DateTime dwellStart = DateTime.MinValue; double dwell;
        // move mode (Adeeb, 24 Nov): the widget stays click-through until you rest on it 1.5 s, or pick
        // Corner widget > Move widget. Then a dashed outline shows; drag moves it, a click opens the full window. It locks
        // again when the mouse leaves or after 8 s untouched.
        bool moveOn, moveSpent, moveByTray, dragging, ghost, hoverMoveOn; IntPtr pressFg; Point? dragFrom; Point dragOrigin, lastCur;
        DateTime hoverSince = DateTime.MinValue, moveTouched;
        DateTime lastCover = DateTime.MinValue;
        string hoverKey = ""; bool presenting; int uiTick, drawnVersion = -1; string drawnKey = "", lastChip = "", lastSpeed = "", lastOther = ""; int lastLevel = -1; DateTime speedAt = DateTime.MinValue, otherAt = DateTime.MinValue;   /* the strip's two clocks (2 s / 5 s) */
        ToolStripMenuItem miWidget, miBig;
        string settingsPath;   /* not readonly: moves to AppData if the folder is lost mid-run (T5-5) */
        EventWaitHandle openEvt, ackEvt, quitEvt;
        HotKey hotkey; UserPreferenceChangedEventHandler prefHandler;
        readonly bool forcedByArgs = Program.ForceTheme >= 0;
        static byte FADE { get { return (byte)Cfg.Fade; } }      /* 30 % by default (Settings) */
        static int DWELL_MS { get { return Cfg.DwellMs; } }     /* rest the mouse this long on the folded chip to open it */

        public AppCtx()
        {
            var cs0 = Cost.Start();   /* 19 Dec (perf): start-up steps are counted by name - the first cpu line comes after a minute */
            float sc; using (var g = Graphics.FromHwnd(IntPtr.Zero)) sc = g.DpiX / 96f;
            Draw.Init(sc); Draw.Base = sc; Draw.ViewBase = sc;
            Program.Log("screen scale " + sc.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + (Native.PerMonitor ? ", follows each screen" : ", fixed at start (older Windows)"));
            appIcon = Theme.MakeIcon(32);
            marshal.CreateControl(); var h = marshal.Handle;
            settingsPath = Path.Combine(Program.WriteDir, "AdeeboMeter.settings");
            try { string old = Path.Combine(Program.WriteDir, OldName + ".settings"); if (!File.Exists(settingsPath) && File.Exists(old)) File.Copy(old, settingsPath); } catch (Exception e) { Program.Log("settings migrate: " + e.Message); }
            Cfg.ApplyPreset("balanced");
            LoadSettings(); if (!settingsHeld) ApplyAutoStart();   /* 19 Dec PC review: settings unread - the choice isn't known, so the Run key is left alone */
            Draw.UseLanguageFonts();
            if (!Cfg.SidebarTried) Cfg.Layout = "sidebar";   /* 1.1.5: the sidebar is the default look; whoever chose a layout keeps theirs (Classic is in ⋯ and Settings) */
            Cfg.Save = SaveSettings; Cfg.SetTheme = SetTheme; Cfg.GetTheme = () => Program.ForceTheme;
            Cfg.SetAutoStart = delegate(bool on) { if (Program.Packaged) { StoreStartup.Open(); return; } autoStart = on; ApplyAutoStart(); if (on) StartApproved(); SaveSettings(); }; Cfg.GetAutoStart = () => Program.Packaged ? StoreStartup.On : AutoStartNow();
            if (settingsHeld) heldBase = SettingsText();   /* 19 Dec PC review: what this run started from - a later save keeps only what differs, over the real file */
            Theme.Apply(Program.WantDark());
            Program.CleanCaptures(); FileCrypt.SweepParts(); DriveCheck.Wire(M); SoftRun.Wire(M);
            Microsoft.Win32.SystemEvents.SessionEnding += OnSessionEnding;
            Cost.Stop("start.setup", cs0); cs0 = Cost.Start();
            M.Start(); GamePing.Me.Start(M);   /* Gaming sends nothing until a game is clicked */

            // 23 Nov polish: seven items with the verdict on top, in AdeeboMeter's colours (Menus.cs). Theme, Serious mode and
            // Start with Windows live in Settings - set once, not daily; the widget's choices sit under Corner widget ›.
            Cost.Stop("start.monitor", cs0); cs0 = Cost.Start();
            var menu = Menus.Make(); menu.RightToLeft = L.IsRtl ? RightToLeft.Yes : RightToLeft.No;
            var miFull = new ToolStripMenuItem(L.T("Open AdeeboMeter")); miFull.Font = Draw.fBodyB; miFull.Click += delegate { OpenFull(); };
            var miSettings = new ToolStripMenuItem(L.T("Settings...")); miSettings.Click += delegate { OpenFull(); if (full != null) full.ShowPage("settings"); };
            miWidget = new ToolStripMenuItem(L.T("Hide widget (keep tray icon)")); miWidget.Click += delegate { widgetOn = !widgetOn; SaveSettings(); drawnKey = ""; };
            miBig = new ToolStripMenuItem(L.T("Bigger widget")); miBig.Click += delegate { Cfg.BigWidget = !Cfg.BigWidget; SaveSettings(); drawnKey = ""; };
            var miMove = new ToolStripMenuItem(L.T("Move widget")); miMove.Click += delegate { TrayMove(); };
            var miReset = new ToolStripMenuItem(L.T("Reset widget position")); miReset.Click += delegate { ResetPos(); };
            var miHold = new ToolStripMenuItem(L.T("Hold this")); miHold.Click += delegate { if (Corner.Holding) Corner.Release(); else { var ls = M.Latest; Corner.Hold(ls != null && ls.Call); } drawnKey = ""; };
            var miBack = new ToolStripMenuItem(L.T("Back to my widget")); miBack.Click += delegate { Corner.Back(); drawnKey = ""; };
            var miScreen = new ToolStripMenuItem(L.T("Widget on screen"));
            miScreen.DropDownOpening += delegate
            {
                miScreen.DropDownItems.Clear(); int n = 0; var onScr = WidgetScreen();   /* widget L-7: null with no screen at all */
                foreach (var sc2 in Screen.AllScreens)
                {
                    n++; string dn = sc2.DeviceName;
                    var it = new ToolStripMenuItem((sc2.Primary ? L.T("Main screen") : L.T("Screen ") + n) + "  (" + sc2.Bounds.Width + " x " + sc2.Bounds.Height + ")") { Checked = onScr != null && onScr.DeviceName == dn };
                    it.Click += delegate { Cfg.WidgetScreen = Screen.AllScreens.Any(z => z.DeviceName == dn && z.Primary) ? "" : dn; SaveSettings(); drawnKey = ""; lastCover = DateTime.MinValue; };
                    miScreen.DropDownItems.Add(it);
                }
            };
            miScreen.DropDownItems.Add("...");   /* a placeholder on purpose (hunters17 CORE-L5): without a child item WinForms shows no submenu arrow and never raises DropDownOpening, which fills the real list */
            var miStyle = new ToolStripMenuItem(L.T("Widget style"));   /* the same eight as Settings > Widget, with pictures there */
            foreach (var st in new[] { new[] { "speed", "Speed only" }, new[] { "speedstatus", "Speed + status" }, new[] { "speedapps", "Speed + apps" }, null, new[] { "everyday", "Everyday" }, new[] { "gamer", "Gamer" }, new[] { "calls", "Calls" }, new[] { "engineer", "Engineer" }, new[] { "auto", "Auto" }, null, new[] { "markets", "Markets" }, new[] { "sports", "Sports" }, new[] { "data", "Data use" }, new[] { "weather", "Weather" }, new[] { "mine", "My widget" } })
            {
                if (st == null) { miStyle.DropDownItems.Add(new ToolStripSeparator()); continue; }
                string id = st[0]; var it = new ToolStripMenuItem(L.T(st[1])) { Tag = id }; it.Click += delegate { Cfg.WidgetStyle = id; SaveSettings(); drawnKey = ""; };
                miStyle.DropDownItems.Add(it);
            }
            miStyle.DropDownOpening += delegate { foreach (ToolStripItem it in miStyle.DropDownItems) { var mi = it as ToolStripMenuItem; if (mi != null) mi.Checked = (string)mi.Tag == Cfg.WidgetStyle; } };
            // "Check now" is the full checkup everywhere (review 24 Nov: it named three different actions); Ctrl+Alt+S stays the
            // "it feels slow right now" recorder
            var miSlow = new ToolStripMenuItem(L.T("Check now")); miSlow.Click += delegate { OpenFull(); if (full != null && !full.IsDisposed) full.StartCheckup(); };
            var miIsp = new ToolStripMenuItem(L.T("Report for my provider...")); miIsp.Click += delegate { OpenFull(); if (full != null && !full.IsDisposed) full.ShowTool("ispreport", false); };
            var miPhone = new ToolStripMenuItem(L.T("Your phone...")); miPhone.Click += delegate { OpenRemote(); };
            /* 21 Dec (My Security): pause recording for an hour, or resume - the same switch as Settings > History & data */
            var miPause = new ToolStripMenuItem(L.T("Pause recording for 1 hour")); miPause.Click += delegate { Cfg.PausedUntil = Cfg.Paused ? DateTime.MinValue : DateTime.Now.AddHours(1); Cfg.Save(); };
            menu.Opening += delegate { miPause.Text = Cfg.Paused ? string.Format(L.T("Resume recording (paused until {0})"), Cfg.PausedUntil.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)) : L.T("Pause recording for 1 hour"); miPause.Visible = Cfg.History; };
            PhoneHub.Start = delegate { try { marshal.BeginInvoke((Action)OpenRemote); } catch (InvalidOperationException) { } };
            PhoneHub.Show = kind => { try { marshal.BeginInvoke((Action)ShowPhonePage); } catch (InvalidOperationException) { } };
            try { slowKey = new HotKey(Keys.S, FeltSlow); if (!slowKey.Ok) Program.Log("Ctrl+Alt+S is taken by another app"); } catch (Exception e) { Program.Log("slow hotkey: " + e.Message); }   /* taken = just the menu item */
            var miRemove = new ToolStripMenuItem(L.T("Uninstall AdeeboMeter..."));
            miRemove.Click += delegate { try { using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--uninstall") { UseShellExecute = false })) { } } catch (Exception e) { Program.Log("uninstall: " + e.Message); } };
            var miExit = new ToolStripMenuItem(L.T("Exit AdeeboMeter")) { Tag = "exit" }; miExit.Click += delegate { Quit(); };
            var miState = Menus.Add(menu, "AdeeboMeter " + Program.Version, "", null); miState.Enabled = false;
            var miCorner = new ToolStripMenuItem(L.T("Corner widget"));
            miCorner.DropDownItems.Add(miStyle); miCorner.DropDownItems.Add(miScreen); miCorner.DropDownItems.Add(miBig); miCorner.DropDownItems.Add(new ToolStripSeparator()); miCorner.DropDownItems.Add(miMove); miCorner.DropDownItems.Add(miReset); miCorner.DropDownItems.Add(miHold); miCorner.DropDownItems.Add(miBack); miCorner.DropDownItems.Add(new ToolStripSeparator()); miCorner.DropDownItems.Add(miWidget);
            foreach (var sub in new[] { miCorner, miStyle, miScreen }) Menus.Style(sub.DropDown);
            menu.Items.Add(new ToolStripSeparator());
            var miAsk = new ToolStripMenuItem("Ask (pilot)"); miAsk.Click += delegate { if (!Cfg.AskOn) { Cfg.AskOn = true; Cfg.Save(); if (full != null && !full.IsDisposed) full.AskSwitched(); } AskWindow.Show(M); };   /* pilot branch only: a name, so no translation */
            AskWindow.OpenPage = pg => { if (quitting) return; OpenFull(); if (full == null || full.IsDisposed) return; if (pg == "settings:ai") full.ShowSetting("ai assistant"); else if (pg.StartsWith("settings:", StringComparison.Ordinal)) full.ShowSetting(pg.Substring(9)); else full.ShowPage(pg); };   /* Ask's "Open ..." chips */
            menu.Opening += delegate { miAsk.Text = Cfg.AskOn ? "Ask (pilot)" : L.T("Turn on Ask (pilot)"); };   /* off from the start: one click turns it on and opens it */
            menu.Items.Add(miFull); menu.Items.Add(miAsk); menu.Items.Add(miSlow); menu.Items.Add(miIsp); menu.Items.Add(miPhone); menu.Items.Add(miPause); menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miCorner); menu.Items.Add(miSettings); menu.Items.Add(new ToolStripSeparator()); if (Setup.RunningInstalled) menu.Items.Add(miRemove); menu.Items.Add(miExit);
            menu.Opened += delegate { LayeredForm.HoldTop = true; }; menu.Closed += delegate { LayeredForm.HoldTop = false; };
            menu.Opening += delegate { var ls = M.Latest; miState.Text = "AdeeboMeter " + Program.Version + (NewVersion.Latest != "" ? "  ·  " + string.Format(L.T("{0} is out"), NewVersion.Latest) : ""); ((Menus.Row)miState).Line = ls == null ? "" : (ls.Level == 1 || ls.Level == 2 ? "● " : "") + ls.Headline;
                bool past = ls != null && ls.Path.Length > 2 && (ls.Path[0] == 0 || ls.Path[0] == 3) && ls.Path.Skip(2).Any(p => p == 1 || p == 2); miIsp.Visible = past;
                miHold.Text = Corner.Holding ? L.T("Stop holding") : L.T("Hold this"); miBack.Visible = Corner.TakenOver || Corner.Holding; miWidget.Text = widgetOn ? L.T("Hide widget (keep tray icon)") : L.T("Show widget"); miBig.Checked = Cfg.BigWidget; };

            trayPx = Math.Max(16, (int)(16 * sc)); tray.Icon = Theme.MakeIcon(trayPx);
            tray.Text = "AdeeboMeter"; tray.ContextMenuStrip = menu; trayMenu = menu; menuBold = miFull; menuLang = L.Code; menuBack = MenuBack(menu.Items); menu.Opening += delegate { if (L.Code == menuLang && MenuNew(menu.Items, menuBack)) menuBack = MenuBack(menu.Items); };   /* 19 Dec (H3-8): the language map is built again only when the menu has a text it hasn't seen */   /* items added since are covered too */
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenFull(); };
            tray.MouseMove += delegate { Warm.Go(); };   /* a click may come next */
            tray.Visible = true;
            // Alerts: only when there's something to do; never at night (Settings) or while you present / play full screen.
            // Alerts: a balloon only when there's something to do; held back at night (Settings), when muted from the phone or while
            // you present / play full screen - and then kept in What changed > Worth a look with the reason (Notes)
            Alerts.HeldWhy = delegate
            {
                int hr = DateTime.Now.Hour;
                if (Cfg.Quiet && (hr >= 22 || hr < 7)) return L.T("Held: quiet hours");
                if (DateTime.UtcNow < Remote.MuteUntil) return L.T("Held: muted from your phone");
                if (!Native.CanNotify()) return L.T("Held: you were presenting or in full screen");
                return "";
            };
            Alerts.Show = delegate(string title, string text)
            {
                try { marshal.BeginInvoke((Action)delegate { if (quitting) return; BalloonIs(null, null); balloonPage = "changes"; tray.ShowBalloonTip(8000, title, text, ToolTipIcon.Info); }); } catch (InvalidOperationException) { }
            };
            // round 6 ML-1: a click acts on the balloon that was clicked - each balloon sets its own action, and one that closes
            // unclicked takes its action with it (a crash note no longer hijacks the next alert's click)
            tray.BalloonTipClosed += delegate { BalloonIs(null, null); };
            tray.BalloonTipClicked += delegate
            {
                // a crash note: the report box, with the note in it - the person reads it and presses Send
                if (crashNote != null) { string n = crashNote; crashNote = null; OpenFull(); if (full != null && !full.IsDisposed) full.ReportDialog("bug", "It closed unexpectedly. I was doing: \n\n---\nCrash note (no user names or folders):\n" + n); return; }
                if (balloonPage != null) { string pg = balloonPage; balloonPage = null; OpenFull(); if (full != null && !full.IsDisposed) full.ShowPage(pg); return; }   /* a notification: where it is kept (Worth a look) */
                if (balloonTool != null) { string t = balloonTool; balloonTool = null; OpenFull(); if (full != null && !full.IsDisposed) full.ShowTool(t, true); return; }
                OpenFull();
            };
            Cost.Stop("start.tray", cs0); cs0 = Cost.Start();
            Relay.Flush();   /* reports written while offline go now */
            ToolMemory.Warm();   /* 2 Dec: the kept answers Home, PC Care and the sections show, read once off the window thread (small) */
            // review 2 Dec: the tidy and the first outage list (7 days of History and the Wi-Fi log) wait 45 s on a light PC, on one
            // low-priority thread - they no longer compete with Windows' own start-up
            new System.Threading.Thread(() =>
            {
                try { if (Program.LowEnd) System.Threading.Thread.Sleep(45000); var ct = Cost.Start(); History.Tidy(); Cost.Stop("start.history-tidy", ct); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tidy: " + e.Message); }
                try { var ct = Cost.Start(); Outages.All(M, 7); Cost.Stop("start.outages", ct); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("outages warm: " + e.Message); }
            }) { IsBackground = true, Name = "start-up tidy" }.StartLow(System.Threading.ThreadPriority.BelowNormal);   /* review: the first list (History + Wi-Fi log) is built here, not on the window's first paint */
            Task.Factory.StartNew(() => { var ct = Cost.Start(); Remote.Sweep(); OverTime.SweepFriend(); Cost.Stop("start.sweep", ct); });
            // A crash last time left a note next to the exe: offer to report it (the report box, with the note; you see it before sending).
            try
            {
                if (File.Exists(Crash.FilePath))
                {
                    string note; using (var cr = new StreamReader(Crash.FilePath)) { var cb = new char[6000]; int cn = cr.ReadBlock(cb, 0, cb.Length); note = new string(cb, 0, cn); }   /* L-48: only what's shown is read */ File.Delete(Crash.FilePath + ".seen"); File.Move(Crash.FilePath, Crash.FilePath + ".seen");
                    var once = new System.Windows.Forms.Timer { Interval = 4000 };
                    once.Tick += delegate { once.Stop(); once.Dispose(); Notes.Add("pc", 2, L.T("AdeeboMeter closed unexpectedly last time"), L.T("Click here to report it - you'll see exactly what is sent before anything goes. No account needed."), "", "", ""); if (!Cfg.Alerts || Alerts.HeldWhy() != "") return;   /* 19 Dec (T8-6): Alerts off and quiet hours hold this balloon too - the note above stays */ BalloonIs(note.Length > 6000 ? note.Substring(0, 6000) : note, null); tray.ShowBalloonTip(15000, L.T("AdeeboMeter closed unexpectedly last time"), L.T("Click here to report it - you'll see exactly what is sent before anything goes. No account needed."), ToolTipIcon.Warning); };
                    once.Start();
                }
            }
            catch (Exception e) { Program.Log("crash note: " + e.Message); }

            widget.Show(); detailWin.Show(); widget.Vanish(); detailWin.Vanish();
            // hunters13 widget input: another button, the wheel or a sideways scroll ends move mode and is passed on to the app under
            // the widget (ML-4, L-7) - except mid-drag, where another button cancels the drag, as in Windows (L-1)
            widget.MouseDown += (s2, e2) =>
            {
                if (!moveOn) return;
                if (e2.Button != MouseButtons.Left)
                {
                    bool mid = dragFrom != null; if (mid) CancelDrag(); Lock("button-" + e2.Button); widget.Capture = false;
                    Trace(mid ? "drag cancelled by " + e2.Button : "replay " + e2.Button);
                    if (!mid) { var b = e2.Button; if (b == MouseButtons.Right) UpLater(Native.PassOn(0x0204, 0x0002, 0), 0x02, 0x0205, 0); else if (b == MouseButtons.Middle) UpLater(Native.PassOn(0x0207, 0x0010, 0), 0x04, 0x0208, 0); else if (b == MouseButtons.XButton1) UpLater(Native.PassOn(0x020B, 0x0020, 1), 0x05, 0x020C, 1); else if (b == MouseButtons.XButton2) UpLater(Native.PassOn(0x020B, 0x0040, 2), 0x06, 0x020C, 2); }
                    return;
                }
                if (dragFrom != null && touchDrag) { Trace("mouse press ignored (touch drag)"); return; }   /* widget ML-1: a mouse press can't take over a finger's drag either */
                Native.GetAsyncKeyState(0x01);   /* this press's "pressed since" is read here - a new one later means a new press (L-3) */
                pressFg = Native.GetForegroundWindow();   /* W-ML2: Alt+Tab between press and release means it wasn't a click */
                dragFrom = Cursor.Position; dragOrigin = widget.Placed.Location; dragging = false; dragGame = Corner.UseGamePos; moveTouched = Clock.Mono; touchDrag = false;
            };
            // hunters14 CORE-L1: the wheel mid-drag drops the widget where it is, then locks and scrolls the app underneath (it was swallowed)
            widget.MouseWheel += (s2, e2) => { if (!moveOn) return; if (dragFrom != null) WidgetDrop(false); Lock("wheel"); Trace("replay wheel " + e2.Delta); Native.PassOn(0x020A, 0, e2.Delta); };
            widget.HWheel += d => { if (!moveOn) return; if (dragFrom != null) WidgetDrop(false); Lock("hwheel"); Trace("replay hwheel " + d); Native.PassOn(0x020E, 0, d); };
            // a finger on the unlocked widget drags it (the tray's Move widget unlocks it for touch)
            widget.TouchGrab = p => { if (!moveOn || (dragFrom != null && !touchDrag)) return false;   /* B2 ML-1: a finger can't take over a mouse drag */ dragFrom = p; dragOrigin = widget.Placed.Location; dragging = false; dragGame = Corner.UseGamePos; moveTouched = Clock.Mono; touchDrag = true; Trace("touch grab"); return true; };
            widget.TouchDrag = p => { if (dragFrom == null || !touchDrag) return; int dx = p.X - dragFrom.Value.X, dy = p.Y - dragFrom.Value.Y; moveTouched = Clock.Mono; if (!dragging && Math.Abs(dx) + Math.Abs(dy) > 4 * Draw.Base) { dragging = true; if (detailWin.Placed.Width > 1) detailWin.Vanish(); } if (dragging) widget.MoveTo(dragOrigin.X + dx, dragOrigin.Y + dy); };
            widget.TouchUp = p => { if (!touchDrag) return; touchDrag = false; if (dragging) { dragFrom = null; SaveDrop(true); Lock("touch-drop"); } else { dragFrom = null; Lock("click"); Trace("open full (tap)"); OpenFull(); } };   /* hunters14 CORE-ML2: a tap on the unlocked widget opens AdeeboMeter, like a click */
            widget.MouseMove += (s2, e2) => WidgetDrag(); ResetWidget = ResetPos;
            widget.MouseUp += (s2, e2) => { if (!touchDrag) WidgetDrop(true); };   /* ML-1: the finger's drag is the finger's to drop */
            widget.MouseCaptureChanged += (s2, e2) => { if (dragFrom != null && !touchDrag && Control.MouseButtons != MouseButtons.Left) WidgetDrop(false); };

            // Ctrl+Alt+A opens / closes the engineer view from anywhere
            try { hotkey = new HotKey(ToggleFull); if (!hotkey.Ok) Program.Log("Ctrl+Alt+A is taken by another app"); } catch (Exception e) { Program.Log("hotkey: " + e.Message); }
            miFull.ShortcutKeyDisplayString = hotkey != null && hotkey.Ok ? "Ctrl+Alt+A" : L.T("(Ctrl+Alt+A taken)");

            // Light / dark follows Windows and switches live
            prefHandler = delegate(object ps, UserPreferenceChangedEventArgs pe)
            {
                // the Windows region changed: .NET reads it again, so the dates on screen follow it without a restart (QA AM-CG-117-006)
                if (pe.Category == UserPreferenceCategory.Locale) System.Globalization.CultureInfo.CurrentCulture.ClearCachedData();
                // Windows may raise this on its own thread: the theme switch always happens on the UI thread
                if (marshal.InvokeRequired) { try { marshal.BeginInvoke((Action)delegate { bool d2 = Program.WantDark(); if (d2 != Theme.Dark || Theme.ContrastChanged()) { Theme.Apply(d2); drawnKey = ""; if (full != null && !full.IsDisposed) full.ApplyTheme(); } }); } catch (InvalidOperationException) { } return; }
                bool d = Program.WantDark();
                if (d != Theme.Dark || Theme.ContrastChanged()) { Theme.Apply(d); drawnKey = ""; if (full != null && !full.IsDisposed) full.ApplyTheme(); }
            };
            SystemEvents.UserPreferenceChanged += prefHandler;
            SystemEvents.TimeChanged += OnTimeChanged;   /* 19 Dec (T5-10): a new time zone (travel, Windows' automatic zone) is read at once, not at the next start */
            ui.Interval = 50; ui.Tick += delegate { var cm = Cost.Start(); OnUi(); Cost.Stop(full != null ? "window-open.corner-tick" : "widget.tick", cm); }; ui.Start();
            // after sleep, unlock or a screen change: draw again from scratch (place, layer and size can all have changed)
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnScreens; Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower; Microsoft.Win32.SystemEvents.SessionSwitch += OnSession;

            // Second launch -> open the engineer view here. The ack is sent from the UI thread, so a hung UI is detected as hung.
            try
            {
                openEvt = new EventWaitHandle(false, EventResetMode.AutoReset, Single.OpenName);
                ackEvt = new EventWaitHandle(false, EventResetMode.ManualReset, Single.AckName);
                quitEvt = new EventWaitHandle(false, EventResetMode.AutoReset, Single.QuitName);   /* an update or removal asks us to leave */
                var t = new Thread(() =>
                {
                    var both = new WaitHandle[] { openEvt, quitEvt };
                    while (!quitting)
                    {
                        try
                        {
                            int w = WaitHandle.WaitAny(both, 30000);   /* woken by either event; the timeout only re-checks quitting (a background thread ends with the app anyway) */
                            if (quitting) break;
                            if (w == 0) marshal.BeginInvoke((Action)delegate { ackEvt.Set(); OpenFull(); OpenHandedFile(); });
                            else if (w == 1) { Program.Log("asked to quit (update or removal)"); marshal.BeginInvoke((Action)Quit); }
                        }
                        catch { }
                    }
                });
                t.IsBackground = true; t.Start();
            }
            catch (Exception e) { Program.Log("single: " + e.Message); }

            Cost.Stop("start.rest", cs0);
            Setup.TidySoon();
            Warm.Soon(() => !(M.Latest.Cpu < 50));   /* 21 Dec: the big window's first opening */
            if (Program.AskOpen) { var a = new System.Windows.Forms.Timer { Interval = 1500 }; a.Tick += delegate { a.Stop(); a.Dispose(); AskWindow.Show(M); }; a.Start(); }
            else if (Program.SoakMin > 0) { var go = new System.Windows.Forms.Timer { Interval = 3000 }; go.Tick += delegate { go.Stop(); go.Dispose(); StartSoak(); }; go.Start(); }
            else if (openFirst && !Program.Restarted && Program.StartView == null && Program.StartFile == null)
            {
                var hello = new System.Windows.Forms.Timer { Interval = 1500 };
                hello.Tick += delegate { hello.Stop(); hello.Dispose(); OpenFull(); };
                hello.Start();
            }
            else if (Program.Restarted && Program.StartView == null)
            {
                var again = new System.Windows.Forms.Timer { Interval = 800 };
                again.Tick += delegate { again.Stop(); again.Dispose(); OpenFull(); };
                again.Start();
            }
            else if (Program.StartView != null)
            {
                var once = new System.Windows.Forms.Timer { Interval = Program.StartViewMs };
                once.Tick += delegate { once.Stop(); once.Dispose(); OpenFull(); if (full != null) full.Debug(Program.StartView, Program.StartTip, Program.StartDest); };
                once.Start();
            }
            else if (Program.StartFile != null)
            {
                var once = new System.Windows.Forms.Timer { Interval = 1200 };
                once.Tick += delegate { once.Stop(); once.Dispose(); OpenFull(); if (full != null && !full.IsDisposed) full.OpenLocked(Program.StartFile); };
                once.Start();
            }

            // Safety net: AdeeboMeter must never listen on a port. If it ever does, it leaves.
            // hunt 19 H10-6: checked 5 s after start, then every 10 minutes while it runs (it was once, at start)
            listenCheck = new System.Threading.Timer(_ =>
            {
                if (quitting) return;
                try { if (Tables.OwnListener()) { Program.Log("Self-check failed: found a listening socket - exiting"); try { marshal.BeginInvoke((Action)Quit); } catch { } } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("listen check: " + e.Message); }
            }, null, 5000, 600000);
        }

        System.Threading.Timer listenCheck;
        // ---------- settings (written atomically: temp file + replace)
        void LoadSettings()
        {
            // 2 Dec (Windows test): a file is good only when it reads as settings (SafeFile.Judge) - junk with an '=' in it no longer
            // passes. A damaged one is moved aside as AdeeboMeter.settings.damaged and said in the log (bug-hunt ML-134); a good .bak is
            // written straight back as AdeeboMeter.settings, so a quit with nothing changed can't leave only the .bak behind
            /* 21 Dec (Tomas): a portable copy on a stick that can't be written to keeps its data elsewhere - it starts with the settings on the stick */
            if (Program.Portable && Program.WriteDir != Program.Dir && !File.Exists(settingsPath)) try { string on = Path.Combine(Program.Dir, "AdeeboMeter.settings"); if (File.Exists(on)) { File.Copy(on, settingsPath); File.SetAttributes(settingsPath, FileAttributes.Normal); } } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("settings from the stick: " + e.Message); }
            bool keepBak; int state; string text = SafeFile.Load(settingsPath, SettingLine, out keepBak, out state); setKeepBak = keepBak;
            for (int tries = 0; tries < 3 && state == SafeFile.Locked; tries++) { System.Threading.Thread.Sleep(250); text = SafeFile.Load(settingsPath, SettingLine, out keepBak, out state); setKeepBak = keepBak; }   /* 19 Dec (T56-1): a scanner's lock is usually gone in a moment - 19 Dec PC review: 0.75 s at most before the window, not 2 s; SaveSettings looks again later */
            settingsHeld = state == SafeFile.Locked && text == null; Cfg.Unread = state == SafeFile.Locked;   /* 22 Dec: the backup copy can be older than your settings - how long to keep things isn't taken from it either */   /* still held, no good backup: the real settings are on disk - never a first start, never saved over */
            if (state == SafeFile.Locked) Program.Log("settings unreadable (another program holds the file) - " + (text != null ? "reading the backup copy" : "running on defaults this time, without saving over your settings"));
            bool first = text == null && !settingsHeld; int keys = 0;   /* keys: lines other than the installer's own "autostart" */
            if (text != null)   /* 20 Dec: held with no backup is not a first start, and there is nothing to read - it crashed here */
                foreach (var line in text.Split('\n').Select(x => x.TrimEnd('\r')))
                {
                    int eq = line.IndexOf('='); if (eq <= 0 || !SafeFile.Clean(line)) continue;   /* a damaged line is skipped */
                    var kv = new[] { line.Substring(0, eq), line.Substring(eq + 1) };
                    if (kv[0] != "autostart") keys++;
                    if (kv[0] == "autostart") autoStart = kv[1] == "1";
                    else if (kv[0] == "widget") widgetOn = kv[1] == "1";
                    else if (kv[0] == "serious") Voice.Serious = kv[1] == "1";
                    else if (kv[0] == "theme" && !forcedByArgs) { int pi = Array.IndexOf(Theme.Palettes, kv[1]); Program.ForceTheme = pi >= 0 ? pi + 2 : kv[1] == "dark" ? 1 : kv[1] == "light" ? 0 : -1; }
                    else if (!Cfg.Known.Contains(kv[0]) && System.Text.RegularExpressions.Regex.IsMatch(kv[0], "^[a-z][a-z0-9_.]{0,39}$")) Cfg.Newer[kv[0]] = kv[1];   /* 19 Dec (T5-12): a newer version's setting is kept, not dropped on save */
                    else Cfg.Read(kv[0], kv[1]);
                }
            if (!Cfg.Hist30) { if (Cfg.HistoryDays == 3) Cfg.HistoryDays = 30; Cfg.Hist30 = true; }   /* 20 Dec (Adeeb): 30 days of minutes by default - the old default of 3 moves up once; a day count someone chose stays */
            if (!first && keys == 0 && !settingsHeld) first = true;   /* 19 Dec PC review: unread is not empty - a held file is never a first start (no welcome, no Run key change) */   /* only what the installer wrote (autostart): a first start, not an upgrade - and the one-time nav moves below are for saved bars only (2 Dec: they ran on the default bar and Toolbox jumped) */
            // 22 Nov: Sports became its own page - once, it joins a saved bar right after Streaming
            Func<string, string> sportsNav = nav0 => { var l = nav0.Split(',').ToList(); if (l.Remove("toolbox")) l.Insert(Math.Min(1, l.Count), "toolbox"); int si = l.IndexOf("stream"); if (si >= 0 && !l.Contains("sports") && l.Count(z => z.Trim() != "") < Cfg.NavMax) l.Insert(si + 1, "sports"); else if (si >= 0 && !l.Contains("sports")) Program.Log("nav: Sports not added - the bar is full (it's in More)");   /* R2-042: a full bar keeps every tab you chose */ return Cfg.NavClean(string.Join(",", l)); };
            if (!first && !Cfg.NavSports) { Cfg.Nav = sportsNav(Cfg.Nav); Views.MigrateNav(sportsNav); }   /* review 1.1.6 P1 #16: kept views too   // and Toolbox right after Home (Adeeb, 22 Nov) - once; Settings › Navigation can move it again */
            Cfg.NavSports = true;
            // 28 Nov: once, Check and My PC join a saved bar right after Home (in kept views too) - nothing else moves
            Func<string, string> groupsNav = nav0 => { var l = Cfg.NavClean(nav0).Split(',').ToList(); int at = Math.Min(1, l.Count); foreach (var gId in new[] { "pc", "check" }) if (!l.Contains(gId)) l.Insert(at, gId); return Cfg.NavClean(string.Join(",", l)); };
            if (!first && !Cfg.NavGroups) { Cfg.Nav = groupsNav(Cfg.Nav); Views.MigrateNav(groupsNav); }
            Cfg.NavGroups = true;
            // 28 Nov (Adeeb: "terminal should be outside, not inside Check"): once, the Terminal joins a saved bar right after the Toolbox
            Func<string, string> shellNav = nav0 => { var l = Cfg.NavClean(nav0).Split(',').ToList(); if (!l.Contains("shell")) { int ti = l.IndexOf("toolbox"); l.Insert(ti >= 0 ? ti + 1 : l.Count, "shell"); } return Cfg.NavClean(string.Join(",", l)); };
            if (!first && !Cfg.NavShell) { Cfg.Nav = shellNav(Cfg.Nav); Views.MigrateNav(shellNav); }
            Cfg.NavShell = true;
            // 29 Nov (Adeeb: "make lab outside as Lab"): once, the Lab joins a saved bar right after the Terminal (or the Toolbox)
            Func<string, string> labNav = nav0 => { var l = Cfg.NavClean(nav0).Split(',').ToList(); if (!l.Contains("lab")) { int ti = Math.Max(l.IndexOf("shell"), l.IndexOf("toolbox")); l.Insert(ti >= 0 ? ti + 1 : l.Count, "lab"); } return Cfg.NavClean(string.Join(",", l)); };
            if (!first && !Cfg.NavLab) { Cfg.Nav = labNav(Cfg.Nav); Views.MigrateNav(labNav); }
            Cfg.NavLab = true;
            // 21 Dec (Adeeb: My Security, its own section): once, it joins a saved bar right after My PC
            Func<string, string> secNav = nav0 => { var l = Cfg.NavClean(nav0).Split(',').ToList(); if (!l.Contains("sec") && l.Count < Cfg.NavMax) { int pi = l.IndexOf("pc"); l.Insert(pi >= 0 ? pi + 1 : l.Count, "sec"); } return Cfg.NavClean(string.Join(",", l)); };
            if (!first && !Cfg.NavSec) { Cfg.Nav = secNav(Cfg.Nav); Views.MigrateNav(secNav); }
            Cfg.NavSec = true;
            // 21 Dec (Adeeb: My Apps, its own section): once, right after My PC
            Func<string, string> appsNav = nav0 => { var l = Cfg.NavClean(nav0).Split(',').ToList(); if (!l.Contains("myapps") && l.Count < Cfg.NavMax) { int pi = l.IndexOf("pc"); l.Insert(pi >= 0 ? pi + 1 : l.Count, "myapps"); } return Cfg.NavClean(string.Join(",", l)); };
            if (!first && !Cfg.NavApps) { Cfg.Nav = appsNav(Cfg.Nav); Views.MigrateNav(appsNav); }
            Cfg.NavApps = true;
            if (!first && !Cfg.NavLast) { Cfg.Nav = Cfg.NavOrder(Cfg.Nav); Views.MigrateNav(Cfg.NavOrder); }   /* 25 Dec: the app's own sections first, once */
            Cfg.NavLast = true;
            if (first) { var ev = Views.Default("everyday"); Cfg.Nav = ev.Nav; Cfg.HiddenSecs = ev.Hidden; }   /* 25 Dec: the short side bar from the first look, before the question is answered */
            else if (!Cfg.NavSimple) Views.MigrateShort();
            Cfg.NavSimple = true;
            if (!Cfg.AiView) Views.MigrateAi(); Cfg.AiView = true;   /* a first start too: AI & Agents shows in its own view and in Everything */
            // review 1.1.6 P1 #1: a file that says setupdone=0 is a fresh install whose questions are still open - not an upgrade
            bool pendingSetup = !first && !Cfg.SetupDone && !settingsHeld;   /* 19 Dec PC review: held = set up already, as far as we know */
            if (Cfg.WelcomeStep < 0) Cfg.WelcomeStep = 4;   /* 25 Dec: one question, then Home - the four cards live in Learn; Settings shows them on Home if wanted */
            // review 1.1.6 D1 #9 (and Adeeb: "it should open on that language"): a first start speaks the Windows display language
            // when AdeeboMeter has it; the language button at the top switches back in one click
            if (first) { string ui = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; if (L.Languages.Any(z => z[0] == ui)) Cfg.Lang = ui; }
            if (!first && !pendingSetup && Cfg.Mode == "") Cfg.Mode = "pro";   /* upgrading: keep every tab it already had */
            // a named preset means its timings: an upgrade picks up what the preset is now. Your own mix ("custom") is kept; a named preset sets the game timings too.
            if (Cfg.PresetSaved && Cfg.Preset != "custom") { if (Cfg.MatchesPreset(Cfg.Preset)) Cfg.ApplyPreset(Cfg.Preset); else Cfg.Preset = "custom"; }   /* hunt 19 T8-1: intervals that differ from the preset are kept, never overwritten at the next start */
            if (first && Program.LowEnd) { Cfg.ApplyPreset("penny"); Program.Log("a light PC (" + Environment.ProcessorCount + " cores, " + Program.RamGB.ToString("0.#", CultureInfo.InvariantCulture) + " GB): starting on Penny"); }   /* 1.1.8: potato PCs start light; setup or Settings changes it */   /* Gaming rows switch to "custom" when changed, so a named preset means all its timings */
            Policy.Load(); Policy.Apply();
            L.Use(Cfg.Lang);   /* an IT team's AdeeboMeter.policy wins over the user's settings (it can only switch things off) */
            if (first) { Cfg.SetupDone = false; ApplyAutoStart(); SaveSettings(); }
            else if (!pendingSetup) { Views.EnsureStarted(); }
            if (first) openFirst = true;   /* review 1.1.6 D1 #15: the first start shows the window once, so the setup questions are seen   // 1.1.5 views: an upgrade keeps exactly what it had, as "My setup"   // a fresh install gets the 3-question setup on Home; an upgrade never does */
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { GameHistory.TidyNow(); });   /* old game days go even when nothing writes new ones */
            Usage.Warm(); System.Threading.ThreadPool.QueueUserWorkItem(delegate { Baseline.Warm(); });   /* review (perf): data use and "normal" are read off the UI thread, before the widget paints them */
        }
        // a line that reads as a setting: a key this version knows (Cfg.Known holds every saved key, autostart/widget/serious/theme too)
        internal static bool SettingLine(string l) { int eq = l.IndexOf('='); return eq > 0 && Cfg.Known.Contains(l.Substring(0, eq)); }
        bool settingsHeld; string heldBase, heldDisk;   /* heldDisk: the real file as this run left it, once it could be read */
        // 19 Dec PC review (T56-1 follow-up): held at start used to mean nothing was saved for the whole run. Now each save looks
        // at the file again; once it reads, the file on disk is the base and only what this run changed goes over it.
        void SaveSettings()
        {
            try
            {
                Views.Remember();   /* the view in use keeps what was just changed */
                string text = SettingsText();
                if (settingsHeld)
                {
                    bool kb = true; int st = 0; string disk = heldDisk ?? SafeFile.Load(settingsPath, SettingLine, out kb, out st);
                    if (st == SafeFile.Locked && disk == null) { Program.Log("settings: not saved yet - the file is still held by another program; tried again at the next change"); return; }
                    if (heldBase == null) { Program.Log("settings: not saved - the file couldn't be read at start"); return; }   /* before the start is done: what's a change isn't known yet */
                    /* 21 Dec: merged for the whole run - this run's memory still holds the defaults, so a second save written whole
                       wiped every real setting. Each save is compared with the one before it, so a setting put back to its start
                       value (20 Dec) is saved too */
                    string mine = text; text = MergeHeld(disk ?? "", heldBase, mine); if (heldDisk == null) setKeepBak = kb;
                    heldDisk = text; heldBase = mine;
                }
                /* review r3 (perf): the text is made here (fast); the write - flushed to disk with the last good copy kept as .bak - happens on a
                   worker a moment later, so a click never waits on the disk or a virus scanner. Clicks in a row are one write; quitting writes at once */
                lock (setLock) { setPending = text; if (setBusy) return; setBusy = true; }
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { System.Threading.Thread.Sleep(300); FlushSettings(); });
            }
            catch (Exception e) { Program.Log("settings: " + e.Message); }
        }
        // the file's own lines stay; a key whose value differs from what this run started with is this run's change and wins.
        // "pin" comes once per saved destination (at most 5): the ones added or removed in this run, the file's others stay
        internal static string MergeHeld(string disk, string startedWith, string now)
        {
            Func<string, Dictionary<string, string>> map = t => { var d = new Dictionary<string, string>(); foreach (var l in (t ?? "").Split('\n')) { string x = l.TrimEnd('\r'); int eq = x.IndexOf('='); if (eq > 0 && !x.StartsWith("pin=", StringComparison.Ordinal)) d[x.Substring(0, eq)] = x.Substring(eq + 1); } return d; };
            Func<string, List<string>> pins = t => (t ?? "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("pin=", StringComparison.Ordinal)).ToList();
            var pinsWas = pins(startedWith); var pinsNow = pins(now); var pinsOut = pins(disk).Where(l => !pinsWas.Contains(l) || pinsNow.Contains(l)).Concat(pinsNow.Where(l => !pinsWas.Contains(l))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var b = map(startedWith); var changed = new Dictionary<string, string>();
            foreach (var kv in map(now)) { string v; if (!b.TryGetValue(kv.Key, out v) || v != kv.Value) changed[kv.Key] = kv.Value; }
            var outL = new List<string>(); var done = new HashSet<string>();
            foreach (var l in (disk ?? "").Split('\n'))
            {
                string x = l.TrimEnd('\r'); if (x.Length == 0 || x.StartsWith("pin=", StringComparison.Ordinal)) continue; int eq = x.IndexOf('=');
                string k = eq > 0 ? x.Substring(0, eq) : null, v;
                if (k != null && changed.TryGetValue(k, out v)) { if (done.Add(k)) outL.Add(k + "=" + v); } else outL.Add(x);
            }
            foreach (var kv in changed) if (!done.Contains(kv.Key)) outL.Add(kv.Key + "=" + kv.Value);
            outL.AddRange(pinsOut.Skip(Math.Max(0, pinsOut.Count - 5)));
            return string.Join("\r\n", outL) + "\r\n";
        }
        string SettingsText()
        {
            return string.Join("\r\n", new[] { "autostart=" + ((Program.Packaged ? StoreStartup.On : autoStart) ? 1 : 0),   /* 19 Dec (T8-10): a Store copy writes Windows' own switch, so an export says what this PC does */ "widget=" + (widgetOn ? 1 : 0), "serious=" + (Voice.Serious ? 1 : 0), "theme=" + (Program.ForceTheme >= 2 && Program.ForceTheme < Theme.Palettes.Length + 2 ? Theme.Palettes[Program.ForceTheme - 2] : Program.ForceTheme == 1 ? "dark" : Program.ForceTheme == 0 ? "light" : "auto") }.Concat(Cfg.Lines()).Concat(Cfg.Newer.Take(200).Select(kv => kv.Key + "=" + kv.Value.Replace('\r', ' ').Replace('\n', ' ')))) + "\r\n";   /* a newer version's settings go back as they were */
        }
        readonly object setLock = new object(), setWrite = new object(); string setPending; bool setBusy, setKeepBak = true;
        void FlushSettings()
        {
            while (true)
                lock (setWrite)   /* taking the text and writing it are one step: an older text can never land after a newer one */
                {
                    string t; lock (setLock) { t = setPending; setPending = null; if (t == null) { setBusy = false; return; } }
                    try { SafeFile.WriteKeep(settingsPath, t, setKeepBak); setKeepBak = true; }
                    catch (Exception e)
                    {
                        if (e is OutOfMemoryException) throw;
                        Program.Log("settings: " + e.Message);
                        if (Program.WriteDirLost())   /* T5-5: the folder went away mid-run - write to AppData instead of losing it */
                        {
                            settingsPath = Path.Combine(Program.WriteDir, "AdeeboMeter.settings");
                            try { SafeFile.WriteKeep(settingsPath, t, false); continue; } catch (Exception e2) { if (e2 is OutOfMemoryException) throw; Program.Log("settings: " + e2.Message); }
                        }
                        /* 21 Dec: not written (a scanner or a sync tool holds the file, the disk is full): kept for the next change or the quit, not dropped */
                        lock (setLock) { if (setPending == null) { setPending = t; setBusy = false; return; } }
                    }
                }
        }
        // Quit, Restart, logoff: a change not yet written is written now - and a write the worker already started is waited for
        // (2 Dec sweep: a quit in that moment ended the process under it and the change was lost). 5 s at most.
        void FlushSettingsNow(string why)
        {
            if (!System.Threading.Monitor.TryEnter(setWrite, 5000)) { Program.Log(why + ": settings still being written after 5 s"); return; }
            try
            {
                string t; lock (setLock) { t = setPending; setPending = null; }
                if (t != null) { SafeFile.WriteKeep(settingsPath, t, setKeepBak); setKeepBak = true; }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log(why + ": settings " + e.Message); }
            finally { System.Threading.Monitor.Exit(setWrite); }
        }
        // who keeps "start with Windows" when it points at another copy: null = this copy takes it; otherwise why it stays.
        // The newest copy that exists keeps it; on equal versions the installed copy keeps it (a download of the same version
        // never takes over). Pure, so the self-test checks it.
        internal static string StartKeeper(string curExe, bool curExists, string curVer, string myVer, bool curInstalled)
        {
            if (string.IsNullOrEmpty(curExe) || !curExists) return null;
            Version c, m;
            if (!Version.TryParse(myVer ?? "", out m)) return "this copy's version is unknown";
            if (!Version.TryParse(curVer ?? "", out c)) return null;   /* a copy with no readable version is not kept over a known one */
            if (c > m) return "a newer copy (" + curVer + ") starts with Windows";
            if (c == m && curInstalled) return "the installed copy (same version) starts with Windows";
            return null;
        }
        internal static string ExeVersion(string exe)
        {
            try { return string.IsNullOrEmpty(exe) || !File.Exists(exe) ? null : System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
        }
        // 19 Dec PC review: Settings shows what Windows will do - on only when the Run key starts THIS copy. The saved choice can say
        // "on" while a newer copy keeps the entry (ApplyAutoStart leaves it), and turning it off here then changed nothing.
        // AutoStartOwner says why, for Settings to show ("" = this copy or nobody). Read at most every 2 s (Settings paints it).
        internal static string AutoStartOwner = "";
        bool autoNow; DateTime autoNowAt = DateTime.MinValue;
        bool AutoStartNow()
        {
            if ((DateTime.UtcNow - autoNowAt).TotalSeconds < 2) return autoNow;
            autoNowAt = DateTime.UtcNow; string cur = null;
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false)) if (k != null) cur = k.GetValue("AdeeboMeter") as string; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; autoNow = autoStart; return autoNow; }   /* can't read it: the saved choice */
            autoNow = RunKeyIsMe(cur, Application.ExecutablePath);
            string curExe = cur == null ? null : cur.Trim().Trim('"');
            AutoStartOwner = autoNow || string.IsNullOrEmpty(curExe) ? "" : (StartKeeper(curExe, File.Exists(curExe), ExeVersion(curExe), Program.FileVersion, Setup.Under(curExe, Setup.Base)) ?? "");
            /* listed, but switched off in Task Manager: Windows won't start it, so Settings doesn't say it will */
            if (autoNow && HwSpecs.Disabled(Registry.CurrentUser, "Run", "AdeeboMeter")) { autoNow = false; AutoStartOwner = TaskManagerOff; }
            return autoNow;
        }
        internal const string TaskManagerOff = "off in Task Manager";
        // "Start with Windows" turned on here, by hand: Task Manager's own off switch for it goes too. Never done at start-up -
        // whoever switched it off there meant it
        void StartApproved()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false)) if (k == null || !RunKeyIsMe(k.GetValue("AdeeboMeter") as string, Application.ExecutablePath)) return; }   /* another copy's entry: its switch is its own */
            catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; return; }
            if (!HwSpecs.Disabled(Registry.CurrentUser, "Run", "AdeeboMeter")) return; autoNowAt = DateTime.MinValue;
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true)) if (k != null) k.DeleteValue("AdeeboMeter", false); }
            catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)) throw; Program.Log("autostart: " + e.Message); }
        }
        internal static bool RunKeyIsMe(string cur, string exe) { return !string.IsNullOrEmpty(cur) && !string.IsNullOrEmpty(exe) && string.Equals(cur.Trim().Trim('"'), exe, StringComparison.OrdinalIgnoreCase); }
        const string OldName = "Ade" + "boMeter";
        void ApplyAutoStart()
        {
            if (Program.Packaged) return;   /* a Store copy starts through its package's startup entry (StoreStartup), never the Run key */
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))   /* 22 Dec: a new Windows account may not have it yet - "Start with Windows" was on and did nothing */
                {
                    if (k == null) return;
                    if (k.GetValue(OldName) != null) k.DeleteValue(OldName);   /* the app used to be called AdeboMeter - don't start the old copy */
                    // a copy only ever changes its own entry: a downloaded copy never takes over (or removes) the installed copy's
                    var cur = k.GetValue("AdeeboMeter") as string; string me = "\"" + Application.ExecutablePath + "\"";
                    // 16 Dec (work PC: 1.1 at every login, then 1.1.5, then 1.1.8): the entry belongs to the NEWEST copy that still
                    // exists - an older copy (installed or not) never keeps it from a newer one, and never takes it from one
                    string curExe = cur == null ? null : cur.Trim().Trim('"');
                    string keep = cur == null || cur == me ? null : StartKeeper(curExe, File.Exists(curExe ?? ""), ExeVersion(curExe), Program.FileVersion, Setup.Under(curExe ?? "", Setup.Base));
                    autoNowAt = DateTime.MinValue;   /* 19 Dec PC review: Settings reads the key again */
                    if (autoStart) { if (keep != null) Program.Log("autostart: " + keep + " - left as it is"); else if (cur != me) { if (cur != null) Program.Log("autostart: moved from " + curExe + " (" + (ExeVersion(curExe) ?? "?") + ") to this copy (" + Program.FileVersion + ")"); k.SetValue("AdeeboMeter", me); } }
                    else if (cur != null && string.Equals(cur.Trim().Trim('"'), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) k.DeleteValue("AdeeboMeter");
                }
            }
            catch (Exception e) { Program.Log("autostart: " + e.Message); }
        }

        // ---------- phone remote: one session, shown on the "Your phone" page, and the checks it may start
        // (Adeeb, 16 Nov: one place for the phone - the old small window and its Yes/No boxes are gone; the page asks instead)
        FullView remoteRunner; DateTime runnerAt; int runnerBusy;
        // 5 Dec (AI assistants): the assistant's Toolbox checks run in the same never-shown view as the phone's, through the same
        // gate (RemoteOk) - so a game in front isn't interrupted, and RunnerTick lets the view go 3 minutes after the last run
        bool mcpWired;
        void WireMcp()
        {
            Func<FullView> runner = () => { runnerAt = DateTime.UtcNow; if (remoteRunner == null || remoteRunner.IsDisposed) { remoteRunner = new FullView(appIcon, M); var h = remoteRunner.Handle; } return remoteRunner; };
            Mcp.CheckList = () => OnUi(() => { var sw = System.Diagnostics.Stopwatch.StartNew(); bool made = remoteRunner == null || remoteRunner.IsDisposed; var v = runner(); long a = sw.ElapsedMilliseconds; var l = v.McpCatalog(); Program.Log("mcp: catalog - hidden view " + (made ? "made in " + a + " ms" : "reused") + ", catalog " + (sw.ElapsedMilliseconds - a) + " ms"); return l; }, 15000);
            Mcp.CheckAllowed = id => OnUi(() => runner().RemoteAllowed(id) && !FullView.McpPhoneOnly(id), 15000);   /* the phone's own flows */
            Mcp.CheckRun = (id, a, run, done) =>
            {
                if (!OnUi(() => runner().RemoteAllowed(id), 15000)) { done(id, new List<string[]> { FullView.NotRun("Not available", "this check isn't offered to assistants") }); return; }
                System.Threading.Interlocked.Increment(ref runnerBusy); int once = 0;
                Action<string, List<string[]>, List<string[]>> fin = (t, res, hops) => { if (System.Threading.Interlocked.Exchange(ref once, 1) == 0) System.Threading.Interlocked.Decrement(ref runnerBusy); done(t, res); };
                try { marshal.BeginInvoke((Action)delegate { runner().RemoteRun(id, a, run, fin); }); } catch (InvalidOperationException) { fin(id, new List<string[]> { (string[])NotStarted.Clone() }, null); }
            };
        }
        static readonly string[] NotStarted = { "3", "Didn't start", "the PC is closing", "", "u" };
        void OpenRemote()
        {
            if (quitting) return;
            var now = Remote.Now;
            if (now == null || now.St == Remote.State.Ended)
            {
                StopStandby();
                var r = Remote.Start(M); Wire(r);
            }
            ShowPhonePage();
        }
        void ShowPhonePage() { if (quitting) return; OpenFull(); if (full != null && !full.IsDisposed) full.ShowPage("phone"); }
        static string SizeText(long size) { return size >= 1048576 ? (size / 1048576.0).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + " MB" : Math.Max(1, size / 1024) + " KB"; }
        T OnUi<T>(Func<T> f, int ms)
        {
            T v = default(T); var done = new ManualResetEventSlim(false);
            try { marshal.BeginInvoke((Action)delegate { try { v = f(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("remote ui: " + e.Message); } finally { done.Set(); } }); }
            catch (InvalidOperationException) { return v; }
            return done.Wait(ms) ? v : default(T);
        }
        void Wire(Remote r)
        {
                r.Ask = phone => PhoneHub.Ask("allow", phone, L.T("wants to watch this PC and start checks for up to 30 minutes."), r.Words);
                r.Changed = () => { try { marshal.BeginInvoke((Action)delegate { if (r.St != Remote.State.Waiting && r.St != Remote.State.Connecting && !string.IsNullOrEmpty(r.Link)) try { if (Clipboard.ContainsText() && Clipboard.GetText() == r.Link) Clipboard.Clear(); } catch (System.Runtime.InteropServices.ExternalException) { }   /* review 1.1.6: a copied pairing link doesn't outlive its code */ if (r.Known != null) KnownChanged(r); if (r.St == Remote.State.Ended && PhoneHub.Pending != null && (Remote.Now == null || Remote.Now == r)) PhoneHub.Answer(false); PhoneHub.Fire(); drawnKey = ""; if (r.St == Remote.State.Ended && remoteRunner != null && System.Threading.Volatile.Read(ref runnerBusy) == 0 && (Remote.Now == null || Remote.Now == r || Remote.Now.St == Remote.State.Ended)) { remoteRunner.Dispose(); remoteRunner = null; } }); } catch (InvalidOperationException) { } };
                r.FeltSlow = () => FeltSlow();
                // a file from the phone: asked on the page first, No by default
                r.AskFile = (phone, name, size) => PhoneHub.Ask("file", phone, L.T("wants to send a file:") + " " + name + " (" + SizeText(size) + "). " + L.T("It will be saved in Downloads\\AdeeboMeter."));
                r.GotText = s => { PhoneHub.Add(new PhoneHub.Got { Text = s ?? "" }); if (PhoneHub.AutoClip) try { marshal.BeginInvoke((Action)delegate { try { Clipboard.SetText(s); } catch (System.Runtime.InteropServices.ExternalException) { } }); } catch (InvalidOperationException) { } };
                r.FileSaved = p => PhoneHub.Add(new PhoneHub.Got { File = p ?? "" });
                r.SendState = msg => { PhoneHub.Xfer = msg ?? ""; PhoneHub.Fire(); };
                // checks run in a view that's never shown, so a game in front isn't interrupted; it also decides what's allowed
                Func<FullView> runner = () => { runnerAt = DateTime.UtcNow; if (remoteRunner == null || remoteRunner.IsDisposed) { remoteRunner = new FullView(appIcon, M); var h = remoteRunner.Handle; } return remoteRunner; };
                // bug-hunt L-50: asked of the window thread without blocking on it - a busy or closing window answers "nothing" after 10 s
                r.Peek = page => OnUi(() => runner().PeekPage(page), 10000);
                r.CanRun = id => OnUi(() => runner().RemoteAllowed(id), 10000);
                r.Catalog = () => OnUi(() => runner().RemoteCatalog(), 10000);
                r.RunTool = (id, a, run, done) =>
                {
                    if (id == "checkup") { FullView.RemoteCheckup(M, done); return; }
                    /* a run in progress keeps the hidden window (RunnerTick) until it reports back */
                    System.Threading.Interlocked.Increment(ref runnerBusy); int once = 0;
                    Action<string, List<string[]>, List<string[]>> fin = (i2, res, hops) => { if (System.Threading.Interlocked.Exchange(ref once, 1) == 0) System.Threading.Interlocked.Decrement(ref runnerBusy); done(i2, res, hops); };
                    try { marshal.BeginInvoke((Action)delegate { runner().RemoteRun(id, a, run, fin); }); } catch (InvalidOperationException) { fin(id, new List<string[]> { (string[])NotStarted.Clone() }, null); }
                };
            r.AskRemember = phone => PhoneHub.Ask("remember", phone, L.T("asks to be remembered. With Face ID or a fingerprint it can then reconnect to this PC without a new code - from anywhere, while AdeeboMeter runs here. The key is kept for your Windows account only; remove it any time on this page.") + RemotePhones.Replacing());
        }

        // ---------- remembered phones: one waiting session per phone while no code session is open (RemoteKnown.cs)
        readonly Dictionary<string, Remote> standby = new Dictionary<string, Remote>(); DateTime standbyAt = DateTime.MinValue;
        // bug-hunt L-234 (by design): one waiting room per remembered phone (3 at most) - each phone can only find its own room,
        // and a sleeping room costs nothing at the relay (hibernation); the switch on the phone page turns them all off
        void StandbyTick()
        {
            if (quitting || Remote.Relay == "" || (DateTime.UtcNow - standbyAt).TotalSeconds < 15) return;
            standbyAt = DateTime.UtcNow;
            if (!Cfg.PhoneStandby || Policy.NoRemote) { if (standby.Count > 0) StopStandby(); if (Policy.NoRemote && Remote.Now != null && Remote.Now.St != Remote.State.Ended) Remote.Now.End("turned off by your IT team"); return; }   /* review 1.1.6: phone_remote = off (or online_lookups = off) ends it all   // bug-hunt ML-111: your switch on the Phone page */
            var now = Remote.Now; if (now != null && now.St != Remote.State.Ended && now.Known == null) { StopStandby(); return; }   /* a code session is open */
            List<RemotePhones.P> phones; try { phones = RemotePhones.All(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("phones: " + e.Message); return; }
            // hunt 19 H7-1: a forgotten phone's room and session end before anything else - the early return below kept a phone that
            // reconnected right after Remove for up to 30 minutes
            foreach (var id in standby.Keys.Where(k => phones.All(p => p.Id != k)).ToList()) { standby[id].End("forgotten"); standby.Remove(id); }
            if (now != null && now.Known != null && now.St != Remote.State.Ended && phones.All(p => p.Id != now.Known.Id)) { now.End("forgotten"); PhoneHub.Fire(); return; }
            if (now != null && now.Known != null && now.St == Remote.State.Paired) return;                                       /* a remembered phone is connected */
            if (phones.Count == 0) return;   /* round 6 TA6-1: no remembered phone, no waiting room - and no hourly clock check either */
            long slot = RemotePhones.Slot;
            foreach (var p in phones)
            {
                Remote s; standby.TryGetValue(p.Id, out s);
                if (s != null && s.St != Remote.State.Ended && s.Slot == slot) continue;
                int next = s != null && s.Slot == slot ? s.Attempt + 1 : 0;      /* a room that closed (used, or timed out) can't be reused */
                if (s != null && s.St != Remote.State.Ended) s.End("a new room");
                if (next > 11) continue;                                      /* wait for the next slot (bug-hunt ML-112: 12 tries a slot, one every 15 s at most - 3 minutes of room changes, not 75 s) */
                var r = Remote.Standby(M, p, slot, next); Wire(r); standby[p.Id] = r;
            }
        }
        void StopStandby() { foreach (var s in standby.Values) if (s.St != Remote.State.Ended && s.St != Remote.State.Paired) s.End("a code session started"); standby.Clear(); }
        // a remembered phone got in: it becomes the session and the others stop waiting
        void KnownChanged(Remote r)
        {
            if (r.St != Remote.State.Paired || Remote.Now == r) return;
            {   /* hunt 19 H7-1: a phone removed a moment ago doesn't get in through its room that was still open */
                bool still = false; try { still = r.Known != null && RemotePhones.All().Any(p => p.Id == r.Known.Id); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                if (!still) { r.End("forgotten"); return; }
            }
            // bug-hunt ML-113: one live session at a time - a code session that's open (linking or linked) keeps the place
            var cur = Remote.Now; if (cur != null && cur.Known == null && cur.St != Remote.State.Ended) { r.End("another phone is linked with a code"); return; }
            Remote.Now = r;
            foreach (var s in standby.Values) if (s != r && s.St != Remote.State.Ended) s.End("another phone connected");
            PhoneHub.Fire();   /* the link button turns green with the phone's name; Your phone has End */
            Notes.Add("phone", 0, r.PhoneName, L.T("connected (remembered phone). The link button at the top shows it; Your phone > End now stops it."), "phone", "", "");
            /* 20 Dec: no balloon - a remembered phone connecting is a line in What's happened, nothing pops up */
        }
        // a locked file double-clicked while AdeeboMeter already ran: the new copy left its path here and asked us to open
        void OpenHandedFile()
        {
            string f = Path.Combine(Program.DataDir, "open-file.txt"), path = null;
            try { if (File.Exists(f)) { if (Clock.Age(File.GetLastWriteTime(f)).TotalMinutes < 2) path = File.ReadAllText(f).Trim(); File.Delete(f); } }   /* 19 Dec (T1-12): an old note left behind never opens a file later */ catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            if (path != null && path.EndsWith(".adeebo", StringComparison.OrdinalIgnoreCase) && File.Exists(path) && full != null && !full.IsDisposed) full.OpenLocked(path);
        }
        void OpenFull(float viewBase = 0)
        {
            if (quitting) return;
            if (full == null || full.IsDisposed)
            {
                // a new window opens on the screen under the pointer, drawn at that screen's scale; a rebuild keeps the old window's
                // screen (QA 28 Nov: the pointer's screen made a window on another screen rebuild itself every second)
                Draw.ViewBase = viewBase > 0 ? viewBase : Native.ScaleAt(Cursor.Position, Draw.Base);
                Warm.Skip(); full = new FullView(appIcon, M);
                full.FormClosed += delegate
                {
                    full = null; M.ViewOpen = false; drawnKey = "";
                    memTrims = 0; memTrimMb = 0; memAt = DateTime.UtcNow.AddMinutes(-3.5);   /* 26 Dec: tries made with the window open held the corner's own clean-up back for up to 4 hours - looked at again in 90 s, when everything of the window is let go */
                    // closing the view frees its memory - 28 Nov (perf): after WinForms has disposed it. FormClosed comes first, so a
                    // collect here still found every page alive and freed nothing; the trim only paged it out
                    try { marshal.BeginInvoke((Action)delegate { if (full == null) Native.DropReaders();  System.Threading.Interlocked.Exchange(ref freedAt, 0); FreeMemory(); }); }
                    catch (InvalidOperationException) { }
                };
            }
            M.ViewOpen = true; M.ViewActive = true; M.Nudge();   /* opened: in front, fast pace until the window says otherwise */
            full.Show();
            FullView.ReopenAsked = delegate
            {
                // a new zoom: the window is built again at the new size, on the same page
                if (full == null || full.IsDisposed) return;
                var old = full; full = null; float vb = Native.ScaleOf(old.Handle, Draw.ViewBase);
                FullView.StartDrafts = old.Drafts(); old.Close(); OpenFull(vb);   /* QA AM-CG-117-001: typed text comes along */
            }; if (full.WindowState == FormWindowState.Minimized) full.WindowState = FormWindowState.Maximized;
            full.Activate();
        }

        void SetTheme(int choice)
        {
            Program.ForceTheme = choice; SaveSettings();
            bool d = Program.WantDark();
            Theme.Apply(d); drawnKey = ""; if (full != null && !full.IsDisposed) full.ApplyTheme();   /* always: Neon and Midnight are both dark but not the same */
        }

        void ToggleFull()
        {
            if (full != null && !full.IsDisposed && full.Visible && Form.ActiveForm == full) full.Close();
            else OpenFull();
        }

        DateTime lastTop, lastCard; string lastHead = ""; volatile bool locked; int trayPx = 16; bool trayMarked;   /* trayMarked: the small mark of something major not yet seen (20 Dec) */
        /* 20 Dec (Adeeb: "when the PC was full the widget got big, again and again"): a problem opens the card once, after it has
           held 20 s, for at most a minute; then it's the folded chip (its colour still says it) and no card opens by itself for
           15 minutes, however often the level comes and goes. A silent observer. */
        DateTime issueSince = DateTime.MinValue, autoOpenAt = DateTime.MinValue; bool autoOpen;
        const int IssueHoldS = 20, AutoOpenS = 60, QuietMin = 15;
        bool AutoOpen(Snap s)
        {
            if (s.Level == 0) { issueSince = DateTime.MinValue; autoOpen = false; return false; }
            var now = Clock.Mono; if (issueSince == DateTime.MinValue) issueSince = now;
            if (!autoOpen && (now - issueSince).TotalSeconds >= IssueHoldS && (autoOpenAt == DateTime.MinValue || (now - autoOpenAt).TotalMinutes >= QuietMin)) { autoOpen = true; autoOpenAt = now; }
            if (autoOpen && (now - autoOpenAt).TotalSeconds > AutoOpenS) autoOpen = false;
            return autoOpen;
        }   /* locked: the lock screen is up */
        // 19 Dec PC review: a draw that keeps placing nothing (no screen to draw on) is tried 3 times, then not again until the
        // state, the screens or the power change - it used to redraw every tick forever (the ~0% CPU rule)
        int failedDraws;
        internal static string KeyAfterDraw(bool empty, string state, ref int fails) { if (!empty) { fails = 0; return state; } fails++; return fails <= 3 ? "" : state; }
        void OnScreens(object s, EventArgs e) { drawnKey = ""; failedDraws = 0; lastCover = DateTime.MinValue; }
        void OnPower(object s, Microsoft.Win32.PowerModeChangedEventArgs e) { if (e.Mode == Microsoft.Win32.PowerModes.Suspend) { M.Events.Add(1, "power", "PC going to sleep"); OnSleep(); } else if (e.Mode == Microsoft.Win32.PowerModes.Resume) M.Events.Add(1, "power", "PC woke up");   /* 1.1.8: a gap while asleep is never an outage (Outages.CauseOf) */ if (e.Mode == Microsoft.Win32.PowerModes.Resume) { M.Resumed(); drawnKey = ""; failedDraws = 0; lastCover = DateTime.MinValue; dwellStart = DateTime.MinValue; hoverSince = DateTime.MinValue; Lock(); moveSteps = 0; arrivedByMouse = false; if (wasHovered) { Corner.Looked(); sinceLine = ""; wasHovered = false; } } }   /* L-8: a rest before sleep doesn't count after it; hunters13 lifecycle L-6: nor an unlock or a catch-up line */
        void OnSession(object s, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock || e.Reason == Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect || e.Reason == Microsoft.Win32.SessionSwitchReason.RemoteDisconnect) locked = true;   /* 19 Dec (T5-6): an RDP session left running is a locked one too */   /* the lock screen: the widget rests */
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock || e.Reason == Microsoft.Win32.SessionSwitchReason.ConsoleConnect || e.Reason == Microsoft.Win32.SessionSwitchReason.RemoteConnect) locked = false;
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock || e.Reason == Microsoft.Win32.SessionSwitchReason.ConsoleConnect || e.Reason == Microsoft.Win32.SessionSwitchReason.RemoteConnect) { drawnKey = ""; lastCover = DateTime.MinValue; } }
        // logoff or shutdown: no live capture left on disk (a Quit may never come)
        // SystemEvents raise this on their own thread: the view (its timers, its captures) is only touched on the UI thread -
        // synchronously, so it's done before Windows logs off
        // 19 Dec (T5-7): before sleep, what isn't written yet is written (a battery that dies asleep loses nothing) and a capture stops -
        // it never runs on by itself after waking
        static void OnTimeChanged(object s, EventArgs e) { try { TimeZoneInfo.ClearCachedData(); System.Globalization.CultureInfo.CurrentCulture.ClearCachedData(); } catch (Exception ex) { if (ex is OutOfMemoryException) throw; Program.Log("time change: " + ex.Message); } }
        void OnSleep()
        {
            Action stop = delegate { try { if (full != null && !full.IsDisposed) full.StopCaptures(); } catch (Exception ex) { Program.Log("sleep: " + ex.Message); } };
            try { if (marshal.InvokeRequired) marshal.BeginInvoke(stop); else stop(); } catch (InvalidOperationException) { }
            FlushSettingsNow("sleep");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { Usage.Save(); ToolMemory.Save(); } catch (Exception ex) { if (ex is OutOfMemoryException) throw; Program.Log("sleep: " + ex.Message); } });
        }
        void OnSessionEnding(object s, Microsoft.Win32.SessionEndingEventArgs e)
        {
            Action stop = delegate { try { if (full != null && !full.IsDisposed) full.StopCaptures(); } catch (Exception ex) { Program.Log("session end: " + ex.Message); } };
            // bug-hunt ML-38: at most 3 s for the UI thread - a blocked one doesn't stop the cleanup below
            try { if (marshal.InvokeRequired) { var ar = marshal.BeginInvoke(stop); if (!ar.AsyncWaitHandle.WaitOne(3000)) Program.Log("session end: the window didn't answer - cleaning up without it"); } else stop(); } catch (InvalidOperationException ex) { Program.Log("session end: " + ex.Message); }
            Program.CleanCaptures();
            FlushSettingsNow("session end");   /* a settings change not yet written */
            try { Usage.Save(); ToolMemory.Save(); } catch (Exception ex) { if (ex is OutOfMemoryException) throw; Program.Log("session end: usage " + ex.Message); }   /* Windows ends us after this: keep the last minutes of data used */
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        System.Windows.Forms.Timer quitWait; int quitTries;
        // --soak <minutes> (isolation hunt 13 Dec, "leaks over days"): every page in turn, 2 s each, the window closed and opened
        // again every 5 minutes, a reading each minute; at the end AdeeboMeter-soak.txt says what grew between the first and the
        // last third, and the exit code is 1 when handles, GDI or USER objects kept growing
        void StartSoak()
        {
            var pages = FullView.SoakPages(); var end = DateTime.UtcNow.AddMinutes(Program.SoakMin); int tick = 0;
            var rows = new List<long[]>(); var lines = new List<string> { "AdeeboMeter soak - " + Program.SoakMin + " min, " + pages.Count + " pages, started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) };
            var t = new System.Windows.Forms.Timer { Interval = 2000 };
            t.Tick += delegate
            {
                try
                {
                    tick++;
                    if (tick % 30 == 0) { GC.Collect(); GC.WaitForPendingFinalizers(); var r = LeakWatch.ReadNow(); if (r != null) { rows.Add(r); lines.Add(DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "  " + LeakWatch.Text(r)); } }
                    if (DateTime.UtcNow >= end)
                    {
                        t.Stop(); t.Dispose(); if (full != null && !full.IsDisposed) full.Close();
                        int code = LeakWatch.Verdict(rows, lines);
                        try { File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AdeeboMeter-soak.txt"), lines); } catch (IOException) { }
                        Program.Log("soak: done - " + lines[lines.Count - 1]); Environment.ExitCode = code; Quit(); return;
                    }
                    if (tick % 150 == 0 && full != null && !full.IsDisposed) { full.Close(); return; }   /* every 5 minutes: closed, opened next tick */
                    if (full == null || full.IsDisposed) OpenFull();
                    if (full != null && !full.IsDisposed && pages.Count > 0) full.ShowPage(pages[tick % pages.Count]);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("soak: " + e.Message); }
            };
            t.Start();
        }
        // 20 Dec: something major not seen yet - a small mark on the tray icon (nothing pops up); opening History clears it
        void TrayMark()
        {
            bool mark = Cfg.Alerts && Ledger.Pending != "";
            if (mark == trayMarked) return;
            trayMarked = mark; var oldIcon = tray.Icon; tray.Icon = Theme.MakeIcon(trayPx, mark); if (oldIcon != null) oldIcon.Dispose();
        }
        void Quit()
        {
            // a dialog is open over the view (Ctrl+K, Save, Export - a form or a Windows file dialog): close it and come back once
            // it has returned, so nothing runs on a disposed view after ShowDialog
            if (!quitting && full != null && !full.IsDisposed && full.IsHandleCreated && !IsWindowEnabled(full.Handle) && quitTries < 30)
            {
                quitTries++;
                foreach (var f in Application.OpenForms.Cast<Form>().Where(f => f != full && f.Modal).ToList()) try { f.Close(); } catch (InvalidOperationException) { }
                var pop = GetLastActivePopup(full.Handle); if (pop != IntPtr.Zero && pop != full.Handle) PostMessage(pop, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
                if (quitWait == null) { quitWait = new System.Windows.Forms.Timer { Interval = 100 }; quitWait.Tick += delegate { quitWait.Stop(); Quit(); }; }
                quitWait.Start(); return;
            }
            // a dialog that refused to close in 3 s: quitting now would dispose the view under it - give up this quit instead
            if (!quitting && full != null && !full.IsDisposed && full.IsHandleCreated && !IsWindowEnabled(full.Handle)) { quitTries = 0; Program.Log("quit: a dialog is still open - quit abandoned"); try { System.IO.File.WriteAllText(System.IO.Path.Combine(Program.DataDir, "quit-busy.txt"), DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture)); } catch (Exception e) { if (e is OutOfMemoryException) throw; } try { full.Activate(); } catch (InvalidOperationException) { } return; }   /* round 6 H6-L12: the copy waiting to take over is told why */
            if (quitWait != null) { quitWait.Stop(); quitWait.Dispose(); quitWait = null; }
            Microsoft.Win32.SystemEvents.SessionEnding -= OnSessionEnding;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnScreens; Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower; Microsoft.Win32.SystemEvents.SessionSwitch -= OnSession;   /* static events: always let go */
            if (quitting) return;
            quitting = true; ui.Stop(); GamePing.Me.Stop(); M.Stop(); Usage.Save(); try { Ledger.Flush(); AppTrack.Flush(); AppNet.Flush(); Agents.Flush(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* an open incident is written as it stands */ FlushSettingsNow("quit");   /* a settings change made a moment ago is written now */ try { ToolMemory.Save(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("quit: tool memory " + e.Message); }   /* the last answers kept */
            PhoneHub.Answer(false); var rn = Remote.Now; if (rn != null && rn.St != Remote.State.Ended) rn.End("AdeeboMeter closed"); StopStandby();
            try { SystemEvents.UserPreferenceChanged -= prefHandler; } catch { }
            try { SystemEvents.TimeChanged -= OnTimeChanged; } catch { }
            if (hotkey != null) hotkey.Dispose(); if (slowKey != null) slowKey.Dispose();
            tray.Visible = false; tray.Dispose();
            // a dialog open over the view (Save, Export, Ctrl+K) goes first, so nothing runs on a disposed view when it returns
            if (full != null && !full.IsDisposed) { foreach (var f in Application.OpenForms.Cast<Form>().Where(f => f != full && f.Modal).ToList()) try { f.Close(); } catch (InvalidOperationException) { } var fv = full; fv.Close(); fv.Dispose(); }   /* AM-CG-101: closing clears 'full' (FormClosed) - dispose the one we held */
            widget.Dispose(); detailWin.Dispose();
            Program.CleanCaptures();
            ExitThread();
        }

        // ---------- 50 ms: hover, dwell, cover check - and draw only when something changed
        // the chosen screen's work area - the main screen when none is chosen or it was unplugged
        // null when Windows has no screen at all right now (a disconnected Remote Desktop session, every display off)
        static Screen WidgetScreen() { var w = Cfg.WidgetScreen; var all = Screen.AllScreens; return (w == "" ? null : all.FirstOrDefault(x => x.DeviceName == w)) ?? Screen.PrimaryScreen ?? all.FirstOrDefault(); }
        // where the card is: what's actually on screen (a bigger widget, a taller card), else the corner it opens into
        Rectangle Zone()
        {
            var scr = WidgetScreen(); if (scr == null) return Rectangle.Empty;
            var wa = scr.WorkingArea;   /* hunters12 L-8: the widget's own scale, not whatever the full view painted last */
            int w = (int)((Cfg.BigWidget ? 343 : 264) * Draw.Base), h = (int)(300 * Draw.Base);
            var z = new Rectangle(WidgetPos.At(wa, w, h, Draw.Base), new Size(w, h));   /* the corner it's anchored to, opening away from it */
            var p = widget != null ? widget.Placed : Rectangle.Empty;
            // hunters17 widget L-3 (kept on purpose): the folded chip opens into this whole block, so a window anywhere in it does
            // cover the card - judging the chip alone would open the card over that window, then fold it again (flapping)
            return p.Width > 1 && p.Height > 1 ? Rectangle.Union(z, p) : z;
        }

        string balloonPage;
        void BalloonIs(string crash, string tool) { crashNote = crash; balloonTool = tool; balloonPage = null; }
        // a takeover arrives with one short fade (150 ms, three steps) - nothing else on the widget animates
        string lastEff, sinceLine = ""; bool wasHovered; DateTime fadeAt = DateTime.MinValue, presentAt = DateTime.MinValue, stillSince = DateTime.MinValue; Point stillAt;   /* where the mouse last moved, and when (the corner poll rests with it) */
        bool Fading { get { return (Clock.Mono - fadeAt).TotalMilliseconds < 160 && Motion.Level > 0; } }   /* Settings > Motion counts here too */
        int FadeStep { get { return Fading ? (int)((Clock.Mono - fadeAt).TotalMilliseconds / 50) : 9; } }
        float FadeK { get { return Fading ? (float)Math.Min(1, 0.25 + (Clock.Mono - fadeAt).TotalMilliseconds / 160 * 0.75) : 1f; } }
        // the data a tile preset shows changed (quotes, scores, the forecast, the minute for the clock and the data counters)
        static string TileVer()
        {
            if (!Corner.IsTile(Corner.Effective)) return "";
            return MarketData.Ver + "." + System.Threading.Interlocked.Read(ref Sports.Ver) + "." + Weather.Fetched.Ticks + "." + DateTime.Now.ToString("HHmm", CultureInfo.InvariantCulture);
        }

        // ---------- move mode (hunters12 widget-input fixes, 24 Nov)
        Point restAt; bool arrivedByMouse, dragGame, touchDrag, lastTouch; int moveSteps; DateTime ctrlSince = DateTime.MinValue, trayUnlockAt = DateTime.MinValue, onItAt = DateTime.MinValue;
        // --widget-trace (the test script): what move mode does, with the widget's place, to a file next to the log
        static readonly object traceLock = new object();
        public static void Trace(string m)
        {
            if (!Program.WidgetTrace) return;
            try { lock (traceLock) { string tp = Path.Combine(Program.WriteDir, "widget-trace.txt"); if (File.Exists(tp) && new FileInfo(tp).Length > 256 * 1024) { string old = tp + ".1"; if (File.Exists(old)) File.Delete(old); File.Move(tp, old); } File.AppendAllText(tp, DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + m + Environment.NewLine); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // tray > Move widget (M-4: a re-shown widget stays shown)
        void TrayMove()
        {
            // hunters17 widget L-7: the full view open on the widget's screen hides and locks the widget on the next tick, so Move
            // widget did nothing - the view steps aside (minimised) and the widget shows its move outline at once
            var ws = WidgetScreen();
            if (full != null && !full.IsDisposed && full.Visible && full.WindowState != FormWindowState.Minimized && ws != null && Screen.FromControl(full).DeviceName == ws.DeviceName) full.WindowState = FormWindowState.Minimized;
            bool was = widgetOn; widgetOn = true; if (!was) SaveSettings(); moveByTray = true; trayUnlockAt = Clock.Mono; Unlock("tray");
        }
        // hunters14 LAB-ML3: under --widget-trace only, the test script asks for tray > Move widget by dropping a file named
        // "move-widget.now" next to the trace - the same code path as the menu item (a script can't click a tray menu reliably)
        DateTime traceAsk = DateTime.MinValue;
        void TraceAsks()
        {
            if (!Program.WidgetTrace || (Clock.Mono - traceAsk).TotalMilliseconds < 400) return; traceAsk = Clock.Mono;
            try { string f = Path.Combine(Program.WriteDir, "move-widget.now"); if (File.Exists(f)) { File.Delete(f); Trace("tray move (asked by the test)"); TrayMove(); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        void Unlock() { Unlock("other"); }
        void Unlock(string why)
        {
            if (moveOn) { moveTouched = Clock.Mono; return; }
            Trace("unlock " + why);
            moveOn = true; ghost = false; moveTouched = Clock.Mono; lastCur = Cursor.Position; onItAt = Clock.Mono;
            widget.SetClickThrough(false); drawnKey = ""; if (ui.Interval != 50) ui.Interval = 50;
        }
        void Lock() { Lock("other"); }
        void Lock(string why)
        {
            if (moveOn) Trace("lock " + why);
            if (dragging) SaveDrop();   /* L-4: the full view opening, a presentation or the lock screen mid-drag keeps the drag */
            dragFrom = null; dragging = false; touchDrag = false; moveByTray = false; hoverSince = DateTime.MinValue; ctrlSince = DateTime.MinValue;
            if (!moveOn) return;
            moveOn = false; widget.SetClickThrough(true); drawnKey = "";
        }
        // back to the default: the bottom-right corner of the main screen - and the gaming spot back to "same as usual" (M-5)
        public void ResetPos() { Lock(); Cfg.WPos = ""; Cfg.WidgetScreen = ""; Cfg.WPosGame = ""; SaveSettings(); drawnKey = ""; lastCover = DateTime.MinValue; }
        public static Action ResetWidget;   /* Settings > Widget position > Reset */
        // each tick near the widget. Unlocking:
        //  - resting: the mouse came onto it by moving (a finger tap teleports the cursor - M-2) and has then stayed still for
        //    2.5 s (moving across the card to read it restarts the wait - M-1);
        //  - the tray: Move widget, unlocked for 15 s to reach it (also the way in for touch).
        //  (No keyboard: the keyboard is never watched - hunters14 CORE-L3; test3's Defender flag is why.)
        // Locking: the mouse leaves the widget itself (with a short grace), 8 s without moving on it, or another button / the
        // wheel (they were meant for the app underneath - L-6).
        void MoveMode(Point cur, bool inside)
        {
            bool onIt = widget.Placed.Width > 1 && widget.Placed.Contains(cur);
            var nearR = widget.Placed; nearR.Inflate((int)(120 * Draw.Base), (int)(120 * Draw.Base));
            bool near = widget.Placed.Width > 1 && nearR.Contains(cur);
            // hunters13 input M-1: "came by mouse" is judged by the input itself - Windows hides the pointer while a finger or pen is
            // used - and by at least two small steps seen on the way in, not one (a second tap a few pixels from the first is one step)
            bool tch = Native.CursorFromTouch(); if (tch != lastTouch) { lastTouch = tch; Trace("touch cursor " + tch); }
            if (!near || tch) { arrivedByMouse = false; moveSteps = 0; }
            else if (cur != lastCur && nearR.Contains(lastCur) && Math.Abs(cur.X - lastCur.X) + Math.Abs(cur.Y - lastCur.Y) < 200 * Draw.Base) { if (++moveSteps >= 2) arrivedByMouse = true; }
            bool moved = cur != lastCur; lastCur = cur;
            if (onIt) onItAt = Clock.Mono;
            if (moveOn)
            {
                if (moved && onIt) moveTouched = Clock.Mono;
                if (onIt) moveByTray = false;
                if (dragFrom == null && (Native.GetAsyncKeyState(0x1B) & 0x8000) != 0) { Lock("esc"); moveSpent = onIt; return; }   /* ML-3: Esc leaves move mode */
                bool buttons = (Control.MouseButtons & (MouseButtons.Right | MouseButtons.Middle)) != 0;
                bool tray = moveByTray && (Clock.Mono - trayUnlockAt).TotalSeconds < 15;
                bool gone = !tray && (Clock.Mono - onItAt).TotalMilliseconds > 350, idle = (Clock.Mono - moveTouched).TotalSeconds > 8 && !tray;
                if (dragFrom == null && (gone || idle || buttons)) { Lock(gone ? "gone" : idle ? "idle" : "buttons"); moveSpent = onIt; }   /* locked while resting on it: not again until you leave */
                else { hovered = true; return; }
            }
            if (!onIt) { hoverSince = DateTime.MinValue; moveSpent = false; }
            var ghostR = widget.Placed; ghostR.Inflate((int)(24 * Draw.Base), (int)(24 * Draw.Base));
            bool g = Cfg.WHideNear && !covered && widget.Placed.Width > 1 && ghostR.Contains(cur);   /* ML-2: a covered corner still opens by resting on it */
            // test3 (24 Nov, Adeeb): no "hold Ctrl" - telling Ctrl alone from Ctrl+C meant watching every key, which is what a
            // keylogger does, and Defender's heuristics took the build for one. Rest on it, or tray › Move widget.
            if (g != ghost) { ghost = g; drawnKey = ""; }
            if (ghost) { hovered = false; revealed = false; dwell = 0; dwellStart = DateTime.MinValue; hoverSince = DateTime.MinValue; return; }
            // resting: no button held (a paused drag in the app underneath isn't a rest on the widget - ML-2), and "still" is Windows'
            // own double-click box, 4 px each way, so a slight tremor or a drifting trackpoint still counts (L-5)
            if (onIt && hovered && !moveSpent && arrivedByMouse && Control.MouseButtons == MouseButtons.None)
            {
                if (hoverSince == DateTime.MinValue || !Still(cur, restAt, Draw.Base)) { hoverSince = DateTime.UtcNow; restAt = cur; }   /* moving: the wait starts again */
                else if ((DateTime.UtcNow - hoverSince).TotalMilliseconds >= 2500) { Unlock("rest"); hovered = true; }   /* 24 Nov: 2.5 s of rest (was 1.5) - moving is never an accident */
            }
            else hoverSince = DateTime.MinValue;
        }
        void WidgetDrag()
        {
            if (dragFrom == null || !moveOn) return;
            if (touchDrag) return;
            // hunters14 CORE-ML1: a re-press may have been made in another app - it ends a drag in progress, but never counts as a click.
            // hunters17 widget L-1: no more GetAsyncKeyState "pressed since last call" bit - any other caller in the process (the
            // view's freeze watchdog) consumed it, so a missed re-press let another app's drag move the widget. The 50 ms move-mode
            // tick sees the button come up instead (a release and a new press inside 50 ms is out of human reach).
            if (Control.MouseButtons != MouseButtons.Left) { WidgetDrop(false); return; }
            if ((Native.GetAsyncKeyState(0x1B) & 0x8000) != 0) { CancelDrag(); Trace("drag cancelled by Esc"); Lock("esc"); return; }   /* ML-6: Esc puts it back - and ends move mode (hunters13 ML-3) */
            var c = Cursor.Position; int dx = c.X - dragFrom.Value.X, dy = c.Y - dragFrom.Value.Y; moveTouched = Clock.Mono;
            if (!dragging && Math.Abs(dx) + Math.Abs(dy) > 4 * Draw.Base) { dragging = true; Trace("drag start"); if (detailWin.Placed.Width > 1) detailWin.Vanish(); }
            if (dragging) widget.MoveTo(dragOrigin.X + dx, dragOrigin.Y + dy);
        }
        void CancelDrag() { if (dragging) widget.MoveTo(dragOrigin.X, dragOrigin.Y); dragFrom = null; dragging = false; touchDrag = false; drawnKey = ""; }
        // test5: the app underneath got the right button's down but never its up (the real up still reached the widget), so a
        // context menu that opens on release never opened. The press is passed on at once; the release follows when that one
        // button comes back up - only that button is read, every 15 ms for 10 s, then every 250 ms for at most 10 minutes.
        // to: the window that got the press - the release goes to it, never to whatever is under the cursor now (B2 L-2;
        // widget L-2: a hold past 10 s still gets its release, so the app underneath doesn't think the button is held)
        static void UpLater(IntPtr to, int vk, int upMsg, int data)
        {
            if (to == IntPtr.Zero) return;   /* the press went nowhere: no release to follow it */
            var t = new System.Windows.Forms.Timer { Interval = 15 }; var sw = Stopwatch.StartNew();
            t.Tick += (o, e) =>
            {
                bool held = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
                if (held && sw.ElapsedMilliseconds < 600000) { if (t.Interval == 15 && sw.ElapsedMilliseconds >= 10000) t.Interval = 250; return; }
                t.Stop(); t.Dispose(); if (held) { Trace("replay up given up (still held after 10 minutes)"); return; }
                Native.PassOnTo(to, upMsg, 0, data); Trace("replay up " + upMsg.ToString("X", System.Globalization.CultureInfo.InvariantCulture));
            };
            t.Start();
        }
        string hoverLine = ""; int hoverTipN;
        static readonly string[] HoverTips = { "Rest here a little longer to move it", "With a dashed outline, drag it to move it", "Right-click the tray icon for everything else" };
        // the left button was pressed again since the drag began (released and pressed between two ticks - hunters13 L-3)
        // still enough to count as resting: inside Windows' double-click box around where the rest began
        public static bool Still(Point cur, Point at, float scale) { return Math.Abs(cur.X - at.X) <= 4 * scale && Math.Abs(cur.Y - at.Y) <= 4 * scale; }
        // fromUp: the left button came up on the widget itself - only that is a click. A drop found another way (the button seen up
        // at a tick, a re-press, capture lost, the wheel) ends the drag but never opens the full window (hunters14 CORE-ML1)
        void WidgetDrop(bool fromUp)
        {
            if (dragFrom == null) return;
            bool moved = dragging; dragFrom = null; dragging = false; touchDrag = false; moveTouched = Clock.Mono;   /* B2 L-3 */
            // a click, no drag: the full window - only when the button came up over the widget, with no Alt+Tab in between (W-ML2)
            if (!moved) { if (fromUp && widget.Placed.Contains(Cursor.Position) && Native.GetForegroundWindow() == pressFg) { Lock("click"); Trace("open full"); OpenFull(); } else { Lock("click-elsewhere"); Trace("press released elsewhere - not a click"); } return; }
            SaveDrop(true);
        }
        // the drop's place: into the slot the drag started in (a game starting or ending mid-drag doesn't move it - L-3)
        void SaveDrop() { SaveDrop(dragging); }
        void SaveDrop(bool moved)
        {
            if (!moved) return;
            dragging = false;
            var r = widget.Placed; var scr = Screen.FromRectangle(r);
            Cfg.WidgetScreen = scr.Primary ? "" : scr.DeviceName;
            string pos = WidgetPos.From(r, scr.WorkingArea, Draw.Base);
            if (dragGame) Cfg.WPosGame = pos == "" ? "br|0|0" : pos;   /* dragged while gaming: the gaming corner */
            else Cfg.WPos = pos;
            Trace("drag saved " + (pos == "" ? "default" : pos) + " at " + r.X + " " + r.Y);
            SaveSettings(); drawnKey = ""; lastCover = DateTime.MinValue;
        }
        // the dashed outline: this widget can move now
        void Outline(Bitmap bmp)
        {
            using (var g = Graphics.FromImage(bmp))
            using (var pen = new Pen(Theme.Blue, Math.Max(1.5f, 1.5f * Draw.S)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float i = pen.Width; var r = new RectangleF(i, i, bmp.Width - 2 * i, bmp.Height - 2 * i);
                using (var p = Theme.Round(r, Math.Min(r.Height / 2f, 14 * Draw.S))) g.DrawPath(pen, p);
            }
        }
        // hunters17 + 1.1.7 M8: the full collection runs on a worker thread, at most once a minute - it paused the corner widget
        // when it ran on the window's thread (every 5 minutes over budget, and on every window close)
        static int freeing; static long freedAt;
        static bool FreeMemory()   /* false: one has just run, or runs now */
        {
            Draw.ClearMeasured();
            long now = Clock.Mono.Ticks / TimeSpan.TicksPerMillisecond, at = System.Threading.Interlocked.Read(ref freedAt); if (at != 0 && now - at < 60000) return false;   /* review: Environment.TickCount went negative after 25 days up - trims stopped */
            if (System.Threading.Interlocked.CompareExchange(ref freeing, 1, 0) != 0) return false;
            // hang hunt 13 Dec: with a window on screen only a plain collection - compacting the large-object heap pauses every thread
            // (the window too), and emptying the working set made the next paint page it all back in (the 6-8 s "window froze
            // while drawing" lines in the log came with these clean-ups); the deep clean waits until only the corner shows
            bool deep = true;
            try { foreach (Form f in Application.OpenForms) if (f is FullView && f.Visible && f.WindowState != FormWindowState.Minimized) { deep = false; break; } } catch (InvalidOperationException) { }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (deep) System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(); if (deep) { GC.WaitForPendingFinalizers(); GC.Collect(); try { Native.TrimHeaps(); } catch (EntryPointNotFoundException) { } }
                    if (deep) try { Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1)); } catch { }
                    if (deep) Program.Log("memory after a clean-up: " + LeakWatch.Parts());
                }
                finally { System.Threading.Interlocked.Exchange(ref freedAt, Clock.Mono.Ticks / TimeSpan.TicksPerMillisecond); System.Threading.Interlocked.Exchange(ref freeing, 0); }
            });
            return true;
        }
        // the phone's hidden window goes after 3 quiet minutes (28 Nov, Adeeb: lighter) - it was kept for the whole session,
        // hours for a remembered phone; the next request builds it again
        // 21 Dec (Flow): the flows that start by themselves - a time, an event, the PC idle. Looked at every 30 s; each runs in the
        // open window (its steps on the page) or the never-shown one, only steps that change nothing (FlowBlocked), never two at once
        DateTime flowTickAt = DateTime.MinValue, flowEvAt = DateTime.Now; bool flowFirst = true, flowBounced; string flowNet; bool flowVpn; HashSet<string> flowOpen; readonly Dictionary<string, int> flowSpikes = new Dictionary<string, int>(); readonly List<DateTime> flowDrops = new List<DateTime>();
        long flowEvId = -1; int flowLedgerVer = -1;   /* the newest History line seen (-1: take the newest as the start) and Ledger.Version then */
        bool flowGpuMem, flowGpuHot; DateTime gpuKeepAt = DateTime.UtcNow; volatile bool gpuKeeping;
        // once a minute: the graphics card's line in its 7-day history (and History told when it is nearly full or hot) - on its own thread
        void GpuKeepTick()
        {
            if (quitting || gpuKeeping || (DateTime.UtcNow - gpuKeepAt).TotalSeconds < 60) return; gpuKeepAt = DateTime.UtcNow; gpuKeeping = true;
            System.Threading.Tasks.Task.Factory.StartNew(() => { try { GpuNow.Keep(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu keep: " + e.Message); } finally { gpuKeeping = false; } }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
        }
        volatile bool flowGpuReading; double flowGpuPct = double.NaN; DateTime flowGpuAt = DateTime.MinValue;
        DateTime flowOnlineAt = DateTime.MinValue; bool flowWasOnline;   /* QA r3 BUG-23: when the line last came back (seen at a look) */
        void FlowTick()
        {
            if (quitting || (DateTime.UtcNow - flowTickAt).TotalSeconds < 30) return; flowTickAt = DateTime.UtcNow;
            try
            {
                if (Flows.Starter == null) Flows.Starter = (name, who) => { bool inFlow = FullView.InFlowThread; /* 21 Dec review: started by a running flow - as unattended as it */ string r = OnUi(() => FlowRunAuto(name, who == "you" ? (inFlow ? "started by another flow" : "am flow_run in the Terminal") : "asked by " + who, who == "you" ? "" : who, who != "you" || inFlow) ?? "", 15000); return r == null ? "AdeeboMeter is busy - try again in a moment." : r == "" ? null : r; };
                var flows = Flows.List(); var now = DateTime.Now;
                // 21 Dec review: no flow on, or recording paused: nothing more is read - and what changed starts again from the next look
                if (Cfg.Paused || !flows.Any(f => f.M.On)) { flowFirst = false; flowEvId = -1; flowOpen = null; flowNet = null; flowVpn = true; flowGpuMem = flowGpuHot = true; flowSpikes.Clear(); flowDrops.Clear(); flowBounced = false; flowWasOnline = false; return; }
                var g = new Flows.Sig { FirstLook = flowFirst, IdleSec = DriveCheck.IdleSeconds(), Busy = AppTrack.Busy() };
                // what changed since the last look: History's new lines by id, from its in-memory week (21 Dec review: the month's file was
                // read every 30 s; times are whole seconds, so a line in the same second as the look was missed, and an update logged
                // with its install time never counted)
                int lver = Ledger.Version;
                if (flowEvId < 0 || lver != flowLedgerVer)
                {
                    flowLedgerVer = lver; var rec = Ledger.Recent(7);
                    if (flowEvId >= 0) g.Events = rec.Where(e => e.Id > flowEvId).ToList();
                    else if (flowFirst) { var from = flowEvAt.AddTicks(-(flowEvAt.Ticks % TimeSpan.TicksPerSecond)); g.Events = rec.Where(e => e.T >= from).ToList(); }   /* the first look: since AdeeboMeter started */
                    foreach (var e in rec) if (e.Id > flowEvId) flowEvId = e.Id;
                    if (flowEvId < 0) flowEvId = 0;
                }
                var openNow = AppTrack.OpenNow(); var open = new HashSet<string>(openNow.Select(o => o[0] + "|" + o[1]), StringComparer.OrdinalIgnoreCase);
                // new lag spikes in a game or a call since the last look
                foreach (var o in openNow.Where(z => z[1] == "game" || z[1] == "call")) { int sp, was; int.TryParse(o[2], out sp); string key = o[0] + "|" + o[1]; if (flowSpikes.TryGetValue(key, out was) && sp > was) g.Spikes.Add(new[] { o[0], o[1], (sp - was).ToString(System.Globalization.CultureInfo.InvariantCulture) }); flowSpikes[key] = sp; }
                foreach (var key in flowSpikes.Keys.Where(z => !open.Contains(z)).ToList()) flowSpikes.Remove(key);
                // bouncing: 3 drops (internet, Wi-Fi, router) within 15 minutes - once, until it has been calm 15 minutes
                foreach (var e in g.Events.Where(z => z.Lv == 2 && (z.Kind == "inet" || z.Kind == "wifi" || z.Kind == "gw"))) { var t0 = e.T; if (!flowDrops.Any(t => Math.Abs((t - t0).TotalSeconds) < 60)) flowDrops.Add(t0); }   /* 21 Dec review: one dropout logs the router and the internet together - lines within a minute are one drop */
                flowDrops.RemoveAll(t => (now - t).TotalMinutes > 15); if (flowDrops.Count >= 3 && !flowBounced) { g.Bounce = true; flowBounced = true; } if (flowDrops.Count == 0) flowBounced = false;
                g.Online = (Brain.NetKey ?? "") != "offline";
                if (g.Online && !flowWasOnline) flowOnlineAt = now; flowWasOnline = g.Online; g.OnlineSince = g.Online ? flowOnlineAt : DateTime.MinValue;   /* the first look counts from now: since when is not known */
                if (flowOpen != null) foreach (var o in open.Where(z => !flowOpen.Contains(z))) { int bar = o.LastIndexOf('|'); g.Started.Add(new[] { o.Substring(0, bar), o.Substring(bar + 1) }); }
                flowOpen = open;
                string net = Brain.NetKey ?? ""; g.NetChanged = flowNet != null && net != flowNet && net != "" && net != "offline"; flowNet = net;
                bool vpn; lock (M.L) vpn = M.VpnUp; g.VpnUp = vpn && !flowVpn && !flowFirst; flowVpn = vpn;
                try { var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))); if (d.IsReady && d.TotalSize > 0) g.DiskFreePct = 100.0 * d.AvailableFreeSpace / d.TotalSize; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                // 21 Dec (the GPU view): graphics memory nearly full / held back by heat - when it starts, not every look while it lasts
                /* 21 Dec review: with "Graphics card history" off nothing kept the reading fresh, so these flows never ran - a cheap
                   memory read (no engine sampling) off the window's thread, only while such a flow is on */
                /* QA r3 BUG-28: heat comes only from a full read (the memory read has no temperature) - with a gpuhot flow on, a full
                   read once a minute (GpuNow.Get, off this thread); gpumem alone keeps the cheap memory read */
                bool wantHot = flows.Any(f => f.M.On && f.T.Kind == "gpuhot"), wantMem = flows.Any(f => f.M.On && f.T.Kind == "gpumem"); var gl = GpuNow.Last;
                if ((wantHot || wantMem) && !flowGpuReading && (now - flowGpuAt).TotalSeconds >= 55 && (gl == null || (wantHot ? !gl.Full || (now - gl.At).TotalSeconds > 55 : (now - gl.At).TotalSeconds > 90)))
                { flowGpuReading = true; flowGpuAt = now; bool full = wantHot; System.Threading.Tasks.Task.Factory.StartNew(() => { try { if (full) GpuNow.Get(50); else { var mm = GpuNow.MemNow(60); flowGpuPct = mm[1] > 0 ? 100 * mm[0] / mm[1] : double.NaN; } } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("flow gpu: " + e.Message); } finally { flowGpuReading = false; } }); }
                var gs = GpuNow.Last; bool gs0 = gs != null && gs.Real && (now - gs.At).TotalSeconds < 150;
                bool gm = gs0 ? !gs.Integrated && gs.MemPct() >= Limits.GpuMemFull : !double.IsNaN(flowGpuPct) && flowGpuPct >= Limits.GpuMemFull, gh = gs != null && gs.Real && (now - gs.At).TotalSeconds < 150 && gs.Hot();
                g.GpuMemFull = gm && !flowGpuMem; g.GpuHot = gh && !flowGpuHot; flowGpuMem = gm; flowGpuHot = gh;
                flowFirst = false;
                foreach (var d in Flows.Due(flows, now, g)) { string why = FlowRunAuto(d[0], d[1], "", true); if (why != null) Program.Log("flow " + d[0] + ": " + why); }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("flows: " + e.Message); }
        }
        string FlowRunAuto(string name, string why, string by, bool unattended)
        {
            FullView fv = full != null && !full.IsDisposed ? full : null;
            if (fv == null) { runnerAt = DateTime.UtcNow; if (remoteRunner == null || remoteRunner.IsDisposed) { remoteRunner = new FullView(appIcon, M); var h = remoteRunner.Handle; } fv = remoteRunner; }
            System.Threading.Interlocked.Increment(ref runnerBusy);
            string w = fv.FlowStart(name, why, by, unattended, () => { System.Threading.Interlocked.Decrement(ref runnerBusy); runnerAt = DateTime.UtcNow; });
            if (w != null) System.Threading.Interlocked.Decrement(ref runnerBusy);
            return w;
        }
        void RunnerTick()
        {
            if (remoteRunner == null || System.Threading.Volatile.Read(ref runnerBusy) > 0 || (DateTime.UtcNow - runnerAt).TotalMinutes < 3) return;
            if (!remoteRunner.IsDisposed) remoteRunner.Dispose();
            remoteRunner = null; Program.Log("phone: hidden window released after 3 quiet minutes");
            try { marshal.BeginInvoke((Action)delegate { FreeMemory(); }); } catch (InvalidOperationException) { }
        }
        // the 99 MB budget (perf hunt M4, 29 Nov): with only the corner showing nothing big should be held, so a corner over it gets
        // the trim a closed view gets, looked at every 5 minutes - quietly, never a message. The open view is left alone (a capture,
        // a shell pipeline or a report may need the room while it's being used); closing it trims anyway.
        internal static bool DailyTrim(double hours, bool open, double idleSec) { return hours >= 24 && idleSec >= 300 && (!open || idleSec >= 1800); }
        DateTime memAt, memTrimAt, dayTrimAt; long memLogged, memTrimMb; int memTrims;
        // 26 Dec: with only the corner showing the clean-up starts at 72 MB (the target is 64): a copy at 96 was under the budget, so never cleaned
        internal static int TrimFrom(bool open) { return open ? 99 : 72; }
        void MemoryTick()
        {
            PcEvents.Tick();   /* restarts, shutdowns, updates, drives filling up - into the 7-day history */
            LeakWatch.Tick();   /* once an hour: handles, GDI, USER, threads and memory to the log, and whether they keep climbing */
            // 26 Dec: what a background run used goes back when it ends, with only the corner showing - not at the budget's edge
            if (SoftRun.Ended && !SoftRun.Running && !(full != null && !full.IsDisposed && full.Visible && full.WindowState != FormWindowState.Minimized) && FreeMemory()) SoftRun.Ended = false;
            if ((DateTime.UtcNow - memAt).TotalMinutes < 5) return; memAt = DateTime.UtcNow;
            History.TidyDataSoon();   /* review: old lab drawings and reports are tidied every 6 h even with History off */
            // 22 Dec (Adeeb: "protected from overtime garbage"): all of this was skipped while the window was open, so one left open for
            // days was never tidied. Now an open window is cleaned up too, when nobody has touched the PC for a minute (a collection
            // could be felt while someone scrolls); and once a day everything is packed together, under the budget or not
            bool open = full != null && !full.IsDisposed && full.Visible && full.WindowState != FormWindowState.Minimized; double idle = DriveCheck.IdleSeconds();
            if (dayTrimAt == DateTime.MinValue) dayTrimAt = Clock.Mono; if (DailyTrim((Clock.Mono - dayTrimAt).TotalHours, open, idle)) { dayTrimAt = Clock.Mono; FreeMemory(); return; }
            if (open && idle < 60) return;
            long mb = Native.PrivateBytes() >> 20; if (mb < TrimFrom(open)) { if (mb < TrimFrom(open) - 6) { memTrimMb = 0; memTrims = 0; } return; }   /* one reading just under the line does not start the waits over */
            // review (perf): a trim that freed nothing waits 30 minutes. review r2: still over after trims - each wait doubles (5, 10, 20... up
            // to 4 h): every trim is a blocking full GC, and the working set it empties comes back from the disk
            if (memTrimMb > 0 && mb >= memTrimMb && (DateTime.UtcNow - memTrimAt).TotalMinutes < 30) return;
            if (memTrims > 0 && (DateTime.UtcNow - memTrimAt).TotalMinutes < Math.Min(240, 5 << Math.Min(memTrims, 6))) return;
            memTrimMb = mb; memTrimAt = DateTime.UtcNow; memTrims++;
            if (mb >= 99 && mb > memLogged + 10) { memLogged = mb; Program.Log("memory: " + mb + " MB with the view " + (open ? "open" : "closed") + " - over the 99 MB budget, trimmed"); }
            FreeMemory();
        }
        // a screen's scale changed (Settings > Display, a dock or monitor plugged in or out) or the window went to a screen with
        // another scale: draw again at the new one, sharp - before 28 Nov Windows stretched the old picture until a restart.
        // Once a second, and never while a mouse button is held (a window dragged across screens is rebuilt once, where it's dropped).
        DateTime dpiAt;
        void DpiTick()
        {
            if (!Native.PerMonitor || (DateTime.UtcNow - dpiAt).TotalSeconds < 1 || Control.MouseButtons != MouseButtons.None) return;
            dpiAt = DateTime.UtcNow;
            var ws = WidgetScreen();
            if (ws != null)
            {
                var c = ws.Bounds; float wb = Native.ScaleAt(new Point(c.X + c.Width / 2, c.Y + c.Height / 2), Draw.Base);
                if (Math.Abs(wb - Draw.Base) > 0.01f) { Program.Log("screen scale: corner " + Draw.Base.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " -> " + wb.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)); Draw.Base = wb; drawnKey = ""; }
            }
            if (full != null && !full.IsDisposed && full.IsHandleCreated && full.WindowState != FormWindowState.Minimized)
            {
                float fb = Native.ScaleOf(full.Handle, Draw.ViewBase);
                if (Math.Abs(fb - Draw.ViewBase) > 0.01f && FullView.ReopenAsked != null)
                {
                    Program.Log("screen scale: window " + Draw.ViewBase.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " -> " + fb.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                    FullView.StartTab = full.CurrentTab; FullView.ReopenAsked();   /* the zoom's rebuild: same page, drawn at the new size */
                }
            }
        }
        // widget ML-3 / L-10: a language picked in the full view reaches the corner too - the widget draws its new words in
        // fonts that have them (Barlow and Segoe UI have no Bengali or Chinese: boxes until a restart), and the tray menu's
        // captions follow. The menu's words are turned back to English through the language they were made in.
        ContextMenuStrip trayMenu; ToolStripMenuItem menuBold; string menuLang, menuText = Cfg.TextFont; Dictionary<string, string> menuBack;
        void LanguageTick()
        {
            if ((L.Code == menuLang && Cfg.TextFont == menuText) || trayMenu == null) return;
            menuText = Cfg.TextFont;   /* review 5 Dec: Settings > Text reaches the tray menu too */
            Draw.UseLanguageFonts(); drawnKey = "";
            if (L.Code != menuLang)
            {
                menuLang = L.Code;
                var back = menuBack;
                trayMenu.RightToLeft = L.IsRtl ? RightToLeft.Yes : RightToLeft.No;
                RelabelItems(trayMenu.Items, back); menuBack = MenuBack(trayMenu.Items);
            }
            // review 5 Dec: the menu's fonts at the screen's own scale (Draw.S here can be the window's zoom), submenus too
            float keep = Draw.S; Draw.Use(Draw.Base);
            try { trayMenu.Font = Draw.fBody; if (menuBold != null) menuBold.Font = Draw.fBodyB; MenuFonts(trayMenu.Items); }
            finally { Draw.Use(keep); }
        }
        // memory hunt 13 Dec: the way back to English for the menu's own texts only - the whole reversed language (0.3-0.5 MB in
        // Bengali) was kept for the app's life to relabel a dozen items
        static readonly HashSet<string> menuSeen = new HashSet<string>(StringComparer.Ordinal);   /* texts already looked up, found or not */
        static bool MenuNew(ToolStripItemCollection items, Dictionary<string, string> have)
        {
            if (have == null) return true;
            foreach (ToolStripItem it in items)
            {
                if (!string.IsNullOrEmpty(it.Text) && !menuSeen.Contains(it.Text)) return true;
                var mi = it as ToolStripMenuItem; if (mi != null && mi.HasDropDownItems && MenuNew(mi.DropDownItems, have)) return true;
            }
            return false;
        }
        static Dictionary<string, string> MenuBack(ToolStripItemCollection items)
        {
            var all = L.Reverse(); var keep = new Dictionary<string, string>(StringComparer.Ordinal); MenuBackAdd(items, all, keep); return keep;
        }
        static void MenuBackAdd(ToolStripItemCollection items, Dictionary<string, string> all, Dictionary<string, string> keep)
        {
            foreach (ToolStripItem it in items)
            {
                string en; if (it.Text != null && all != null && all.TryGetValue(it.Text, out en)) keep[it.Text] = en;
                if (it.Text != null && menuSeen.Count < 2000) menuSeen.Add(it.Text);
                var mi = it as ToolStripMenuItem; if (mi == null) continue;
                if (mi.ShortcutKeyDisplayString != null && all != null && all.TryGetValue(mi.ShortcutKeyDisplayString, out en)) keep[mi.ShortcutKeyDisplayString] = en;
                if (mi.HasDropDownItems) MenuBackAdd(mi.DropDownItems, all, keep);
            }
        }
        static void MenuFonts(ToolStripItemCollection items)
        {
            foreach (ToolStripItem it in items) { var mi = it as ToolStripMenuItem; if (mi == null || !mi.HasDropDownItems) continue; mi.DropDown.Font = Draw.fBody; MenuFonts(mi.DropDownItems); }
        }
        static void RelabelItems(ToolStripItemCollection items, Dictionary<string, string> back)
        {
            foreach (ToolStripItem it in items)
            {
                string en; if (!string.IsNullOrEmpty(it.Text)) it.Text = L.T(back.TryGetValue(it.Text, out en) ? en : it.Text);
                var mi = it as ToolStripMenuItem; if (mi == null) continue;
                if (!string.IsNullOrEmpty(mi.ShortcutKeyDisplayString) && back.TryGetValue(mi.ShortcutKeyDisplayString, out en)) mi.ShortcutKeyDisplayString = L.T(en);
                else if (!string.IsNullOrEmpty(mi.ShortcutKeyDisplayString)) mi.ShortcutKeyDisplayString = L.T(mi.ShortcutKeyDisplayString);
                RelabelItems(mi.DropDownItems, back);
            }
        }
        void OnUi()
        {
            StandbyTick(); TraceAsks(); GpuKeepTick(); FlowTick(); RunnerTick(); MemoryTick(); DpiTick(); LanguageTick(); if (!mcpWired) { mcpWired = true; WireMcp(); } Mcp.Sync(M);
            // B2 ML-3: Esc with the button held but the mouse still - no move event comes, so the tick looks for it
            // widget L-1: a finger held still counts too - its lift after Esc then does nothing (TouchUp sees touchDrag cleared)
            if (dragFrom != null && (Native.GetAsyncKeyState(0x1B) & 0x8000) != 0) { CancelDrag(); Trace("drag cancelled by Esc (still)"); Lock("esc"); }
            try
            {
                uiTick++;
                TrayMark();
                if ((uiTick & 4095) == 16) { NewVersion.Tick(); PcSecure.Tick(); Trackers.Tick(); }   /* about once an hour; the request itself once a week */
                if ((uiTick & 15) == 0) { Weather.Tick(); Sectors.WatchTick(); DriveCheck.Tick(); SoftRun.Tick(); MyMachine.Tick(M);   /* looks once a minute; walks only when the PC is idle */
                     try { Sports.ReminderTick(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("kickoff: " + e.Message); } }   /* looks once a minute at most; asks Open-Meteo only when the forecast runs short (Weather.cs) */
                var wscr = WidgetScreen();   /* bug-hunt L-49: asked once per tick - a screen unplugged between two calls can't null the second */
                if (wscr == null) { Lock(); hovered = false; M.HoverOpen = false; hoverKey = ""; if (widget.Placed.Width > 1) { widget.Vanish(); detailWin.Vanish(); drawnKey = ""; } ui.Interval = 1000; return; }   /* no screen: nothing to draw on, nothing to log */
                // the view hides the widget only when it's open on the widget's own screen (on two screens it may be elsewhere or buried)
                bool viewUp = full != null && !full.IsDisposed && full.Visible && full.WindowState != FormWindowState.Minimized && Screen.FromControl(full).DeviceName == wscr.DeviceName && Form.ActiveForm == full;
                if ((Clock.Mono - lastTop).TotalSeconds > 30) { lastTop = Clock.Mono; widget.ClaimTop(); }   /* every 30 s: claim the top layer back - no redraw */
                // 24 Nov: the ladder ticks even while the widget is hidden (a game closing while the full view is open still gets its recap)
                { var cs = M.Latest; if (cs != null) Corner.Tick(cs); }
                if ((Clock.Mono - presentAt).TotalMilliseconds >= 450) { presentAt = Clock.Mono; presenting = Native.Presenting() && !(Cfg.GameWidget && GameFinder.PlayingInFront()); }   /* 24 Nov: a game you added, in front (borderless): the widget stays over it. hunters12 ML-7: twice a second by the clock, not every 8th tick */
                // hunters12 ML-8: the feeds keep your corner's numbers fresh while the full view is open too
                try { Corner.Feeds(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("feeds: " + e.Message); }
                if (!widgetOn || viewUp || presenting || locked) { if (wasHovered) { Corner.Looked(); sinceLine = ""; wasHovered = false; } /* hunters12 data ML2: a hover cut short by the view still counts as a look */ Lock(); hovered = false; revealed = false; dwell = 0; dwellStart = DateTime.MinValue; M.HoverOpen = false; hoverKey = ""; if (widget.Placed.Width > 1) { widget.Vanish(); detailWin.Vanish(); drawnKey = ""; } ui.Interval = !widgetOn || locked ? 2000 : 500; return; }   /* hidden or locked: nothing to draw, a slow tick only */
                // 24 Nov: the ladder (a game, a match, the weather, the day plan) and the feeds for what may show
                { if (Corner.Effective != lastEff) { if (lastEff != null) fadeAt = Clock.Mono; lastEff = Corner.Effective; drawnKey = ""; } }
                // Poll fast only when the mouse is near the corner; otherwise 4 times a second is plenty.
                var near = Zone(); near.Inflate((int)(120 * Draw.Base), (int)(120 * Draw.Base));
                var curNow = Cursor.Position; if (curNow != stillAt) { stillAt = curNow; stillSince = Clock.Mono; }
                // redraw hunt 13 Dec: a mouse resting near the corner (the clock, the tray) kept 10 polls a second for as long as it lay
                // there; still for 1.5 s and nothing hovered, it polls at the far rate until it moves again
                bool nearC = near.Contains(curNow) && (Clock.Mono - stillSince).TotalMilliseconds < 1500;
                int want = hovered || dwell > 0 || dwellStart != DateTime.MinValue ? 50 : nearC ? 100 : Cfg.Preset == "penny" ? 1000 : 500;   /* the mouse far away: twice a second, once on Penny. Review (perf): near the corner 10 a second until the hover delay starts, then 20 */
                if (moveOn || Fading) want = 50;
                if (ui.Interval != want) ui.Interval = want;
                if (dragFrom != null && !touchDrag && (Control.MouseButtons != MouseButtons.Left)) { if (dragging) WidgetDrop(false); else dragFrom = null; }   /* ML-3: the button came up somewhere else (Alt+Tab, UAC) - the drag ends here; a new press is a new click (L-3) */
                if (dragging) { if ((Native.GetAsyncKeyState(0x1B) & 0x8000) != 0) { CancelDrag(); Trace("drag cancelled by Esc"); Lock("esc"); } return; }   /* the window follows the mouse by itself; drawn again on the drop */
                if (dragFrom != null) return;   /* pressed, not moved yet: not drawn again, so the press point and the window agree (hunters13 L-2) */
                if ((Clock.Mono - lastCover).TotalMilliseconds >= ((want == 50 || nearC) && !hovered ? 800 : hovered ? 1500 : 2000))   /* Hunt4: the open card looks every 1.5 s, so a window Alt+Tabbed over it folds it inside 2 s (2 s + a tick was over) */   /* AM-CG-214; bug-hunt ML-146: the window walk every 0.8 s near the corner, not 0.4   // AM-CG-192: re-judged when folded again, not by the open card's size */
                {
                    lastCover = Clock.Mono;
                    bool c = WindowOver(Zone());
                    if (c != covered && (!hovered || c)) { covered = c; revealed = false; dwellStart = DateTime.MinValue; drawnKey = ""; }   /* hunters17 widget ML-1: while the card is open too (every 2 s) - a window that arrives over it (Alt+Tab, nothing moved) folds it; uncovering waits for the mouse to leave, as before */
                }
                var cur = Cursor.Position; var zone = widget.Placed;
                if (hovered)
                {
                    if (foldedAt.Width > 1) zone = Rectangle.Union(zone, foldedAt);
                    if (detailWin.Placed.Width > 1) zone = Rectangle.Union(zone, detailWin.Placed);   /* and the corridor to it (the union spans the gap) */
                }
                bool inside = zone.Contains(cur);
                if (inside) insideAt = Clock.Mono; else if (hovered && (Clock.Mono - insideAt).TotalMilliseconds < 350) inside = true;   /* grace: no fold on a passing wobble */
                if (covered)
                {
                    if (inside)
                    {
                        if (!revealed)
                        {
                            if (dwellStart == DateTime.MinValue) dwellStart = DateTime.UtcNow;
                            dwell = (DateTime.UtcNow - dwellStart).TotalMilliseconds / DWELL_MS;
                            if (dwell >= 1) { revealed = true; dwell = 0; }
                        }
                    }
                    else { revealed = false; dwellStart = DateTime.MinValue; dwell = 0; }
                    hovered = revealed;
                }
                else
                {
                    // 24 Nov (Adeeb: "it pops open too easily"): the open card brightens only after the same short rest as the
                    // folded chip - a mouse passing over the corner leaves it faded
                    // calm ML-2: the short rest fills the same progress line as the covered chip, so the wait shows it's coming
                    dwell = 0;
                    if (!inside) { hovered = false; dwellStart = DateTime.MinValue; }
                    else if (!hovered) { if (dwellStart == DateTime.MinValue) dwellStart = DateTime.UtcNow; double t = (DateTime.UtcNow - dwellStart).TotalMilliseconds; if (t >= DWELL_MS) { hovered = true; dwellStart = DateTime.MinValue; } else dwell = t / DWELL_MS; }
                }
                MoveMode(cur, inside);
                // the hint line on the card, by the settings: unlocked - what a drag and a click do; resting on it - that it will unlock
                // 24 Nov (Adeeb: "tips keep changing every 2 seconds - a different tip every time, not every second"): one line per
                // hover, picked when the hover starts and kept until you leave - what changed since you looked, else why this card is
                // showing, else the next of a few short tips (a different one each hover). The dashed outline shows when it can move.
                // 28 Nov (Adeeb, W-CALM-M1): one line, in this order - unlocked: how to move it; else why this card is showing;
                // else what changed since you looked; tips only when nothing else applies. Picked when the hover starts (or the
                // widget unlocks under the mouse) and kept until you leave.
                string moveLine = Cfg.WHideNear ? L.T("Drag to move · Esc or leaving it locks it · fades again when you leave") : L.T("Drag to move · Esc or leaving it locks it · a click opens AdeeboMeter");
                if (hovered && (!wasHovered || moveOn != hoverMoveOn))
                {
                    hoverMoveOn = moveOn;
                    sinceLine = Corner.Since(M.Latest ?? new Snap());   /* widget L-8: fresh on every re-pick, like the why line */
                    string why = Corner.WhyLine();
                    hoverLine = moveOn ? moveLine : why != "" ? why : sinceLine != "" ? sinceLine : Cfg.WHint ? L.T(HoverTips[hoverTipN++ % HoverTips.Length]) : "";
                }
                else if (!hovered && wasHovered) { Corner.Looked(); sinceLine = ""; hoverLine = ""; }
                wasHovered = hovered;
                var lines = new List<string>();
                if (hovered) { if (hoverLine != "") lines.Add(hoverLine); }
                else if (moveOn) lines.Add(moveLine);   /* moved from the tray, the mouse elsewhere (the move line shows even with tips off: it's how to use it) */
                string wh = string.Join("\n", lines);
                if (wh != Draw.WidgetHint) { Draw.WidgetHint = wh; drawnKey = ""; }
                M.HoverOpen = hovered; if (hovered) Warm.Go();   /* a click may come next */
                string key = "";
                if (hovered && !moveOn) foreach (var kv in hits) { var r = kv.Value; if (new RectangleF(widget.Placed.X + r.X, widget.Placed.Y + r.Y, r.Width, r.Height).Contains(cur)) { key = kv.Key; break; } }
                hoverKey = key;
                var rw = Rewind; if (rw != null && Clock.Mono > RewindUntil) { Rewind = null; rw = null; }
                Snap s = rw ?? M.Latest; bool compact = !hovered && (covered || Draw.SpeedStyle || (!AutoOpen(s) && !s.Call));   /* a speed widget stays a strip until you hover it */
                string state = compact + "|" + hovered + "|" + key + "|" + Cfg.BuddyFace + "|" + Cfg.Fade + "|"   /* 19 Dec (H6-7): the face style and the fade show at once */ + Corner.Effective + "|" + FadeStep + "|" + TileVer() + "|" + covered + "|" + ((int)(dwell * 20)) + "|" + Voice.Serious + "|" + Cfg.BigWidget + "|" + Mood.Name + "|" + Cfg.WidgetStyle + "|" + Cfg.WDir + "|" + moveOn + "|" + ghost + "|" + Cfg.WPos + "|" + Cfg.WidgetScreen + "|" + Cfg.WUnits + "|" + Cfg.WGraph + "|" + Theme.Palette + "|" + Theme.Dark + "|" + (Cfg.Buddy ? Draw.BuddyMood(s) : "") + "|" + (rw != null ? rw.Chip : "") + "|" + Moments.FaceFor(s);   /* a moment's face shows and goes */
                bool fresh = M.Version != drawnVersion;
                // The folded chip redraws only when its words or colour change; the open card once a second while you look at it,
                // and unhovered only when its level or headline changes (or every 10 s for the numbers)
                bool cardDue = !compact && (hovered || s.Level != lastLevel || s.Headline != lastHead || (Clock.Mono - lastCard).TotalSeconds >= 10);
                // the folded strip: speeds at most every 2 s, everything else at most every 5 s, a new level at once (Adeeb, 21 Nov)
                bool chipDue = compact && (s.Level != lastLevel || (Draw.ChipSpeedKey(s) != lastSpeed && (Clock.Mono - speedAt).TotalSeconds >= 2) || (Draw.ChipOtherKey(s) != lastOther && (Clock.Mono - otherAt).TotalSeconds >= 5));
                if (state != drawnKey || (fresh && (cardDue || chipDue)))
                {
                    Draw.CardHovered = hovered; Render(s, compact); if (compact) foldedAt = widget.Placed; drawnKey = KeyAfterDraw(widget.Placed.IsEmpty, state, ref failedDraws); drawnVersion = M.Version;   /* 19 Dec (H6-2): a failed draw (sleep, a screen change) is tried again next tick - 19 Dec PC review: 3 times, then it waits for a change */ if (!compact) { lastCard = Clock.Mono; lastHead = s.Headline; }
                }
            }
            catch (Exception e) { Program.Log("ui: " + e.Message); }
        }

        void Render(Snap s, bool compact)
        {
            float keep = Draw.S; Draw.Use(Draw.Base);   /* the corner widget is drawn at the screen's own scale - the window's zoom isn't for it */
            var cm = Cost.Start(); try { RenderAt(s, compact); } finally { Draw.Use(keep); Cost.Stop("widget.draw", cm); }
        }
        string traceKey = ""; bool cardUp; Bitmap cardPic;
        // the card under your mouse opens out of its corner (0.18 s): one picture, shown further each frame, never drawn again for it. Not while it
        // is being moved or a game is played; anything new to show ends it at once
        bool CardOpens(Bitmap bmp, bool compact, byte alpha, Rectangle whole, bool up)
        {
            Motion.Stop(null, "wcard"); bool was = cardUp; cardUp = !compact && hovered; if (was || !cardUp || !Motion.On || moveOn || alpha == 0 || GamePing.Me.Playing != null || SelfTest.Running) return false;
            cardPic = (Bitmap)bmp.Clone(); double gone = 16; int last = Environment.TickCount, h = bmp.Height;
            Action show = delegate { int k = Math.Max(1, (int)(h * (0.3f + 0.7f * Motion.Out(gone / Motion.Menu)))), y = up ? h - k : 0; using (var part = cardPic.Clone(new Rectangle(0, y, cardPic.Width, k), cardPic.PixelFormat)) widget.PresentPart(part, alpha, whole, whole.Y + y); };
            show(); Motion.Run(null, "wcard", delegate
            {
                if (!hovered || !cardUp || widget.Placed != whole) return false; int n = Environment.TickCount; gone += Math.Min(40, Math.Max(1, unchecked(n - last))); last = n; if (gone < Motion.Menu) { show(); return true; }
                widget.Present(cardPic, alpha, whole.X, whole.Y); return false;
            }, delegate { if (cardPic != null) { cardPic.Dispose(); cardPic = null; } });
            return true;
        }
        void RenderAt(Snap s, bool compact)
        {
            var ws0 = WidgetScreen(); if (ws0 == null) return;   /* L-49 */
            var wa = ws0.WorkingArea;
            using (var bmp = compact ? Draw.Chip(s, dwell) : Draw.Card(s, hits))
            {
                if (compact) hits.Clear();
                if (moveOn) Outline(bmp);
                var at = WidgetPos.At(wa, bmp.Width, bmp.Height, Draw.S);   /* AM-CG-201: inside the work area */
                byte a0 = ghost ? (byte)0 : hovered ? (byte)255 : FADE; if (!CardOpens(bmp, compact, a0, new Rectangle(at.X, at.Y, bmp.Width, bmp.Height), WidgetPos.Bottom)) widget.Present(bmp, (byte)(a0 * FadeK), at.X, at.Y);
                if (Program.WidgetTrace) { string tk = widget.Placed + "|" + compact + "|" + hovered + "|" + moveOn + "|" + covered + "|" + Corner.Effective; if (tk != traceKey) { traceKey = tk; var p = widget.Placed; Trace("rect " + p.X + " " + p.Y + " " + p.Width + " " + p.Height + " folded=" + compact + " open=" + hovered + " unlocked=" + moveOn + " covered=" + covered + " style=" + Corner.Effective + " alpha=" + a0 + " clickthrough=" + !widget.TakesClicks); } }
            }
            lastChip = Draw.ChipKey(s); lastLevel = s.Level;
            string sk = Draw.ChipSpeedKey(s), ok = Draw.ChipOtherKey(s);
            if (sk != lastSpeed) { lastSpeed = sk; speedAt = Clock.Mono; }
            if (ok != lastOther) { lastOther = ok; otherAt = Clock.Mono; }
            Detail d = null;
            if (!moveOn && !compact && hovered && hoverKey != "") s.Details.TryGetValue(hoverKey, out d);
            if (d != null)
                using (var db = Draw.DetailCard(d))
                {
                    // the side facing the screen: left of a widget on the right, right of one on the left; level with its outer edge
                    bool right = WidgetPos.Right, bottom = WidgetPos.Bottom; var p = widget.Placed; int gap = (int)(8 * Draw.S);
                    int x = right ? p.X - db.Width - gap : p.Right + gap, y = bottom ? p.Bottom - db.Height : p.Y;
                    detailWin.Present(db, 255, Math.Max(wa.Left, Math.Min(x, wa.Right - db.Width)), Math.Max(wa.Top, Math.Min(y, wa.Bottom - db.Height)));   /* on this screen, never past its edges */
                }
            else if (detailWin.Placed.Width > 1) detailWin.Vanish();
            string tip = "AdeeboMeter - " + (trayMarked ? L.T("Major") + ": " + Ledger.Pending : s.Chip.ToLowerInvariant());
            if (tip.Length > 63) tip = ClipTip(tip);   /* Windows keeps 63 characters: compare what it holds, or it is rewritten every second */
            if (tray.Text != tip) tray.Text = tip;
        }

        /* Windows keeps 63 characters of the tip: never end it on half a surrogate pair */
        internal static string ClipTip(string tip)
        {
            if (tip.Length <= 63) return tip;
            int n = char.IsHighSurrogate(tip[62]) ? 62 : 63;
            return tip.Substring(0, n);
        }

        // Any normal window over the widget's corner? (Desktop icons are ignored by design.)
        bool WindowOver(Rectangle zone)
        {
            bool found = false;
            IntPtr me1 = widget.Handle, me2 = detailWin.Handle;
            var clsBuf = new char[64];
            Native.EnumWindows(delegate(IntPtr hw, IntPtr l)
            {
                if (hw == me1 || hw == me2 || !Native.IsWindowVisible(hw) || Native.IsIconic(hw)) return true;
                int ex = Native.GetWindowLong(hw, -20);
                if ((ex & 0x80) != 0) return true;                          /* tool windows: tooltips, menus, toasts */
                if ((ex & 0x20) != 0 && (ex & 0x80000) != 0) return true;   /* click-through overlays like us */
                // review (perf): the cheap rectangle first - the outer window rect holds the DWM frame, so a window whose outer
                // rect misses the corner can't cover it; only the few that touch it pay for the DWM and class-name calls
                Native.RECT wr; bool per = Native.PerMonitor;
                if (per && Native.GetWindowRect(hw, out wr) && !Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom).IntersectsWith(zone)) return true;
                int cloaked; if (Native.DwmGetWindowAttribute(hw, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                int cn = Native.GetClassName(hw, clsBuf, clsBuf.Length); string cls = cn > 0 ? new string(clsBuf, 0, cn) : "";
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "NotifyIconOverflowWindow" || cls == "TopLevelWindowForOverflowXamlIsland" || cls == "XamlExplorerHostIslandWindow") return true;
                Native.RECT r;
                if (Native.DwmGetWindowAttribute(hw, 9, out r, Marshal.SizeOf(typeof(Native.RECT))) != 0) Native.GetWindowRect(hw, out r);
                var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                if (rect.Width < 8 || rect.Height < 8 || !rect.IntersectsWith(zone)) return true;
                found = true; return false;
            }, IntPtr.Zero);
            return found;
        }
        // "It feels slow right now": freeze the last 2 minutes, judge them, say who it was in a note (click = the whole picture)
        void FeltSlow()
        {
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    var c = PcRecord.FeltSlow();
                    marshal.BeginInvoke((Action)delegate
                    {
                        if (quitting) return;
                        // the view already open, or Windows won't show a note (notifications off, Focus assist): the answer opens right away
                        bool open = full != null && !full.IsDisposed && full.Visible && full.WindowState != FormWindowState.Minimized;
                        if (open || !Native.CanNotify()) { OpenFull(); if (full != null && !full.IsDisposed) full.ShowTool("feltslow", true); return; }
                        { string ft = c.Who == "pc" ? L.T("It's this PC") : c.Who == "internet" ? L.T("It's the internet") : c.Who == "both" ? L.T("This PC and the internet") : c.Who == "app" ? L.T("Not the PC, not the internet") : c.Who == "notpc" ? L.T("Not this PC") : "AdeeboMeter"; Notes.Add("pc", 1, ft, c.Text, "tool:feltslow", "", ""); BalloonIs(null, "feltslow"); tray.ShowBalloonTip(10000, ft, Draw.Trunc(c.Text, 230), ToolTipIcon.Info); }   /* i18n ML-5 */
                    });
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("felt slow: " + e.Message); }
            });
        }
    }

    // Where the corner widget sits (24 Nov): one corner plus a distance in from it, in 96-DPI pixels, so it keeps its place
    // at any scaling and a bigger card or chip grows away from that corner. "" is the default, bottom right.
    static class WidgetPos
    {
        static readonly string[] Corners = { "br", "bl", "tr", "tl" };
        public static string Clean(string v) { return Clean(v, false); }
        public static string Clean(string v, bool keepDefault)   /* keepDefault: the gaming corner can be bottom right on purpose ("" there = same as usual) */
        {
            var p = (v ?? "").Split('|'); int dx, dy;
            if (p.Length != 3 || Array.IndexOf(Corners, p[0]) < 0 || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out dx) || !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out dy)) return "";
            dx = Math.Min(dx, 20000); dy = Math.Min(dy, 20000);
            return p[0] == "br" && dx == 0 && dy == 0 && !keepDefault ? "" : p[0] + "|" + dx + "|" + dy;
        }
        // the saved place - the default when its screen is gone
        static void Get(out string c, out int dx, out int dy)
        {
            c = "br"; dx = dy = 0; var v = AdeeboMeter.Corner.UseGamePos ? Cfg.WPosGame : Cfg.WPos; if (v == "") return;
            var w = Cfg.WidgetScreen; if (w != "" && !Screen.AllScreens.Any(x => x.DeviceName == w)) return;
            var p = v.Split('|'); if (p.Length != 3) return;
            c = p[0]; int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out dx); int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out dy);
        }
        public static bool Right { get { string c; int a, b; Get(out c, out a, out b); return c[1] == 'r'; } }
        public static bool Bottom { get { string c; int a, b; Get(out c, out a, out b); return c[0] == 'b'; } }
        public static Point At(Rectangle wa, int w, int h, float s)
        {
            string c; int dx, dy; Get(out c, out dx, out dy);
            int m = (int)(10 * s), ox = (int)(dx * s), oy = (int)(dy * s);
            int x = c[1] == 'r' ? wa.Right - m - ox - w : wa.Left + m + ox, y = c[0] == 'b' ? wa.Bottom - m - oy - h : wa.Top + m + oy;
            return new Point(Math.Max(wa.Left, Math.Min(x, wa.Right - w)), Math.Max(wa.Top, Math.Min(y, wa.Bottom - h)));
        }
        // after a drag: the nearest corner, and within 24 px of an edge it snaps to it
        public static string From(Rectangle r, Rectangle wa, float s)
        {
            int m = (int)(10 * s), cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            bool right = cx >= wa.X + wa.Width / 2, bottom = cy >= wa.Y + wa.Height / 2;
            int dx = (int)Math.Round((right ? wa.Right - m - r.Right : r.Left - wa.Left - m) / s), dy = (int)Math.Round((bottom ? wa.Bottom - m - r.Bottom : r.Top - wa.Top - m) / s);
            if (dx < 24) dx = 0; if (dy < 24) dy = 0;
            return Clean((bottom ? "b" : "t") + (right ? "r" : "l") + "|" + dx + "|" + dy);
        }
        // hunters12 L-1: picking the corner it's already in keeps the distance; another corner puts it right in that corner
        public static string Pick(int corner)
        {
            var p = (Cfg.WPos == "" ? "br|0|0" : Cfg.WPos).Split('|');
            if (corner >= 0 && corner < Corners.Length && p.Length == 3 && p[0] == Corners[corner]) return Clean(Cfg.WPos);
            return corner <= 0 ? "" : Corners[corner] + "|0|0";
        }
        // the normal position's corner, whatever a game is doing (Settings shows and edits the same one - M-6)
        public static int NormalCornerIndex { get { var v = Cfg.WPos; if (v == "") return 0; var p = v.Split('|'); return Math.Max(0, Array.IndexOf(Corners, p[0])); } }
        // 0 = same as usual, then the four corners; picking the corner it's already in keeps the distance (hunters13 lifecycle L-2)
        public static string PickGame(int i) { if (i <= 0) return ""; var p = Cfg.WPosGame.Split('|'); if (p.Length == 3 && p[0] == Corners[i - 1]) return Clean(Cfg.WPosGame, true); return Corners[i - 1] + "|0|0"; }
        public static int GameIndex { get { var v = Cfg.WPosGame; if (v == "") return 0; var p = v.Split('|'); int i = Array.IndexOf(Corners, p[0]); return i < 0 ? 0 : i + 1; } }
    }

    // The Store copy's "Start with Windows": its package declares a startup entry (Package.appxmanifest, TaskId AdeeboMeter).
    // Windows keeps the on / off switch; we only read it (HKCU, read-only) and hand the user to Settings > Apps > Startup.
    static class StoreStartup
    {
        public static bool On
        {
            get
            {
                try
                {
                    string pfn = StoreCopy.Family(); if (pfn == "") return false;
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\" + pfn + @"\AdeeboMeter"))
                    {
                        object v = k == null ? null : k.GetValue("State");
                        if (!(v is int)) return true;   /* never touched yet: the manifest's own default, on */
                        return (int)v == 2 || (int)v == 4;   /* 2 enabled, 4 enabled by policy; 0 / 1 / 3 off */
                    }
                }
                catch (Exception e) { if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is System.IO.IOException || e is EntryPointNotFoundException)) throw; return false; }
            }
        }
        public static void Open()
        {
            try { using (Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })) { } }
            catch (Exception e) { if (!(e is System.ComponentModel.Win32Exception || e is InvalidOperationException)) throw; Program.Log("startup apps: " + e.Message); }
        }

    }
}
