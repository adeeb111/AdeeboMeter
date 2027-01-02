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
    sealed partial class FullView : Form
    {
        readonly Monitor M;
        readonly DB header, pathPanel, side, footer, destCanvas, healthCanvas;
        readonly LiveCapture live = new LiveCapture(); LiveCapture.View liveView; readonly DB liveCanvas; readonly PillButton liveBtn; readonly Panel livePage; int liveTick;
        readonly DB changesCanvas; readonly Panel changesPage;
        readonly ConnList list; readonly Panel connPage, destPage, healthPage; readonly RoundBox search, destBox; readonly Control connStatus;
        readonly FlowLayoutPanel tabs, chips; readonly PillButton idle, checkBtn, healthBtn;
        readonly System.Windows.Forms.Timer timer;
        Snap snap; int lastVersion = -1;
        System.Threading.Timer watchdog; volatile bool Visible0; Rectangle lastBounds; DateTime lastPong = DateTime.UtcNow, lastWatch = DateTime.UtcNow; volatile bool pinged, frozenLogged; string frozeDoing = ""; volatile int wpMsg, wpDepth, pongGc2;
        // 2 Dec: three ~3 s freezes overnight logged only "while timer on lab" - the tick itself was fast (no slow tick), so the
        // window was busy with something the log couldn't name. The window's own message now goes in the line: a job handed back
        // from a background thread (BeginInvoke), a Windows broadcast (display, settings, power), or none (a child control)
        protected override void WndProc(ref Message m)
        {
            int prev = wpMsg; wpMsg = m.Msg; wpDepth++;
            try { base.WndProc(ref m); } finally { wpDepth--; wpMsg = prev; }
        }
        // 21 Dec (Adeeb: "I sometimes see it if my app is asleep for a long time"): after the PC slept, the app rested in the back or
        // the window just opened, Windows reads it back into memory for a few seconds - that isn't a freeze to announce. And a
        // window you aren't using never puts a card over the program you are using. The log still notes every one from 2 s.
        DateTime settleUntil = DateTime.UtcNow.AddSeconds(30), lastFront = DateTime.UtcNow; bool wasFront;
        internal static bool CardDue(double seconds, bool front, bool settling) { return front && seconds >= (settling ? 10 : 3); }
        static bool AppInFront() { uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); return pid == myPid; }
        static readonly uint myPid = MyPid();
        static uint MyPid() { using (var p = Process.GetCurrentProcess()) return (uint)p.Id; }
        string FreezeWhere()
        {
            int msg = wpMsg, d = wpDepth, gc = GC.CollectionCount(2) - pongGc2;
            string what = d == 0 ? "no window message (a control's own)" : msg >= 0xC000 ? "a job handed back to the window" : msg == 0x001A ? "Windows settings changed" : msg == 0x007E ? "display changed" : msg == 0x0218 ? "power broadcast" : msg == 0x02B1 ? "session lock/unlock" : msg == 0x031A || msg == 0x0320 ? "theme/colour changed" : msg == 0x02E0 ? "DPI changed" : "message 0x" + msg.ToString("X4", CultureInfo.InvariantCulture);
            return what + (gc > 0 ? ", " + gc + " full memory clean-up(s)" : "");
        }
        Panel leftPane; string tab = "overview", lastPage = "overview", curSec;
        readonly FlowLayoutPanel subTabs; readonly Dictionary<string, List<Control>> subBtns = new Dictionary<string, List<Control>>(); readonly Dictionary<string, string> lastIn = new Dictionary<string, string>();
        readonly string dumpcap, wireshark; readonly bool npcap;
        bool refreshing; DateTime lastNames = DateTime.MinValue, lastConns = DateTime.MinValue;
        DestResult dest; volatile bool destRunning;
        List<string[]> health; bool healthRunning; DateTime healthAt;
        double selfCpu; long selfMem; TimeSpan lastCpuT; DateTime lastCpuAt = DateTime.UtcNow;
        // Your connection
        readonly Panel linkPage; readonly DB linkCanvas; LinkSnap linkSnap; bool linkBusy; DateTime lastLink = DateTime.MinValue;
        LiveCapture.SwitchInfo switchInfo; volatile bool switchBusy; string switchErr = ""; DateTime switchStart;
        // What's running
        readonly Panel procPage; readonly DB procList, procInfo, procHead; readonly RoundBox procSearch;
        List<AppStat> procs = new List<AppStat>(); string procSel; string[] procFacts; string procPathSel = ""; List<string> procOther;   /* T55-1 */ DateTime lastProcs = DateTime.MinValue;
        readonly Dictionary<string, string> procWhere = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); bool whereBusy;
        // Settings
        readonly Panel settingsPage, aboutPage; readonly DB settingsCanvas, aboutCanvas; readonly SlideSwitch detailsBtn; readonly PillButton settingsBtn, aboutBtn, backBtn, onlineChip; readonly ViewButton viewBtn; readonly IconButton gearBtn, dotsBtn; readonly SearchPill headSearch; readonly ThemeSwitch themeSw; Panel tipBar;
        // Saved destinations
        readonly FlowLayoutPanel pinBar; readonly PillButton pinBtn; List<DestResult> pinResults; volatile bool pinRunning;
        // hover explanations + clickable painted areas, rebuilt on every paint
        readonly Dictionary<Control, List<KeyValuePair<RectangleF, string>>> hints = new Dictionary<Control, List<KeyValuePair<RectangleF, string>>>();
        readonly Dictionary<Control, List<KeyValuePair<RectangleF, Action>>> acts = new Dictionary<Control, List<KeyValuePair<RectangleF, Action>>>();
        readonly TipWin tip = new TipWin(); string tipKey; readonly System.Windows.Forms.Timer tipTimer = new System.Windows.Forms.Timer { Interval = 350 };
        DateTime changesSeen = DateTime.Now; readonly HashSet<Control> themedScroll = new HashSet<Control>();
        string sniffStatus = ""; bool sniffing; int footTick;
        static float S { get { return Draw.S; } }
        static int Sc(float v) { return (int)(v * Draw.S); }

        static bool jitWindow;
        public FullView(Icon icon, Monitor m)
        {
            Investigate.Metered = CheckupMetered;   /* hunt 19 T1-2: every checkup asks, whoever starts it */
            if (!jitWindow) { jitWindow = true; try { System.Runtime.ProfileOptimization.StartProfile("AdeeboMeter-window.jit"); } catch (Exception) { } }   /* the window's own first-open compile, remembered too (Program.cs) */
            Draw.Use(Draw.ViewScale);   /* the window's zoom (the corner widget keeps the screen's own scale) */
            M = m; snap = m.Latest; Knowledge.Hold = true; FreezeCard.On();
            // 2 Dec (the freeze at every first Home paint on a busy PC): what Home's first paint reads from disk - the service board's
            // log and this PC's certificates - is read on a worker while the window is being built, not on the window's thread
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try { DateTime ca; int n = Sectors.CertsDue(30, out ca).Count + Sectors.DownNow(3).Count; if (n > 0 && IsHandleCreated && !IsDisposed) BeginInvoke((Action)delegate { if (overviewCanvas != null && !overviewCanvas.IsDisposed) overviewCanvas.Invalidate(); }); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; if (!(e is InvalidOperationException || e is ObjectDisposedException)) Program.Log("home warm: " + e.Message); }
            });
            // freeze watchdog: the window answers a ping every second; if it doesn't for 2 s, the log says what it was doing
            watchdog = new System.Threading.Timer(delegate
            {
                if (!IsHandleCreated || IsDisposed || Disposing) return;
                // 21 Nov (Adeeb: "messages keep popping" holding minimize; the card stuck after sleep) - two things look like a
                // freeze and aren't: the PC waking up (this timer itself ran late: the clock jumped by the sleep), and a mouse
                // button held on the window's frame (Windows keeps the window in its own loop until you let go)
                var now = DateTime.UtcNow; bool woke = (now - lastWatch).TotalSeconds > 5; lastWatch = now;
                bool held = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
                bool front = SelfTest.Running || AppInFront();
                if (woke || (front && !wasFront && (now - lastFront).TotalSeconds > 60)) settleUntil = now.AddSeconds(30);   /* Windows is still bringing the app back into memory */
                wasFront = front; if (front) lastFront = now;
                if (woke || held) { lastPong = now; FreezeCard.Hide(); if (woke) BuddyReact.Set("asleep", 20); return; }   /* just woke up: a sleepy face for a moment */
                var since = now - lastPong;
                if (since.TotalSeconds >= 2 && !frozenLogged) { frozenLogged = true; frozeDoing = UiActivity.Doing + " · " + FreezeWhere(); Program.Log("window froze (" + since.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s so far) while " + frozeDoing); }
                if (Visible0 && CardDue(since.TotalSeconds, front, now < settleUntil && !SelfTest.Running)) FreezeCard.Show(lastBounds, (int)since.TotalSeconds, UiActivity.Doing);   /* the card on its own thread: you see it even while this window is stuck */
                if (!pinged) { pinged = true; try { BeginInvoke((Action)delegate { pinged = false; if (frozenLogged) { frozenLogged = false; Program.Log("window answered again after " + (DateTime.UtcNow - lastPong).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s (" + frozeDoing + (GC.CollectionCount(2) > pongGc2 ? " · full memory clean-ups since: " + (GC.CollectionCount(2) - pongGc2) : "") + ")"); } lastPong = DateTime.UtcNow; pongGc2 = GC.CollectionCount(2); FreezeCard.Hide(); Visible0 = Visible && WindowState != FormWindowState.Minimized; if (Visible0) lastBounds = Bounds; }); } catch (Exception) { pinged = false; } }   /* the window may be closing: an exception here would end the whole process (a timer thread) */
            }, null, 1000, 1000);
            Text = WindowTitle(); Icon = icon; BackColor = Theme.Bg; Font = Draw.fBody;
            // Start at the size of the screen it opens on, so it fits even if maximizing is refused.
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            StartPosition = FormStartPosition.Manual; Bounds = wa; MinimumSize = new Size(Math.Min(Sc(980), wa.Width), Math.Min(Sc(640), wa.Height));
            WindowState = FormWindowState.Maximized; KeyPreview = true;
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            dumpcap = Path.Combine(pf, "Wireshark", "dumpcap.exe"); wireshark = Path.Combine(pf, "Wireshark", "Wireshark.exe");
            npcap = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "Npcap", "wpcap.dll")) && File.Exists(dumpcap);

            header = new DB { Name = "header", Dock = DockStyle.Top, Height = Sc(60), BackColor = Theme.Page };
            header.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintHeader(e.Graphics, header.ClientRectangle); }; Wire(header);
            settingsBtn = new PillButton("Settings", PillButton.K.Chip);
            settingsBtn.Click += delegate { tab = tab == "settings" ? lastPage : "settings"; ShowTab(); };
            aboutBtn = new PillButton("About", PillButton.K.Chip);
            aboutBtn.Click += delegate { tab = tab == "about" ? lastPage : "about"; ShowTab(); };
            backBtn = new PillButton(L.T("Back to corner"), PillButton.K.Quiet);   /* 21 Dec: outlined - one blue button in the bar, and that is Ask (it does something; this one only leaves) */
            backBtn.Click += delegate { Close(); };
            viewBtn = new ViewButton(); SyncViewBtn();
            viewBtn.Click += delegate { ViewMenu(); };
            viewBtn.MouseEnter += delegate { SetTipKey("ov.VIEW"); }; viewBtn.MouseLeave += delegate { SetTipKey(null); };
            detailsBtn = new SlideSwitch("Details", Cfg.Details);   /* a sliding on/off switch: the engineer view */
            detailsBtn.Click += delegate { SetDetails(detailsBtn.On); };
            detailsBtn.MouseEnter += delegate { SetTipKey("ov.DETAILS"); }; detailsBtn.MouseLeave += delegate { SetTipKey(null); };
            onlineChip = new PillButton(L.T("Online lookups on"), PillButton.K.Chip) { Visible = false };
            onlineChip.Click += delegate { Online.Stop(); SyncOnlineChip(); };
            onlineChip.MouseEnter += delegate { SetTipKey("ov.ONLINE"); }; onlineChip.MouseLeave += delegate { SetTipKey(null); };
            themeSw = new ThemeSwitch();
            themeSw.MouseEnter += delegate { SetTipKey("theme.toggle"); }; themeSw.MouseLeave += delegate { SetTipKey(null); };
            // the top line (Adeeb, 14 Nov): logo · your view · search · theme · buddy · Settings · ⋯ · Back to corner. Details,
            // the layout, points and About live in the ⋯ menu; the verdict moved down beside the path it explains.
            gearBtn = new IconButton("settings", "Settings"); gearBtn.Click += delegate { tab = tab == "settings" ? lastPage : "settings"; ShowTab(); };
            dotsBtn = new IconButton("more", "More: phone, language, layout, points, About"); dotsBtn.Click += delegate { TopMenu(); };
            headSearch = new SearchPill(); headSearch.Click += delegate { OpenPalette(); };
            askBtn = new PillButton("Ask", PillButton.K.Primary); askBtn.Click += delegate { AskWindow.Show(M); }; header.Controls.Add(askBtn);   /* 21 Dec (Adeeb: "where is the ask button"): beside the search, while Ask is on */
            header.Controls.Add(themeSw); header.Controls.Add(viewBtn); header.Controls.Add(headSearch); header.Controls.Add(gearBtn); header.Controls.Add(dotsBtn); header.Controls.Add(backBtn);
            MakeLangButton();   /* the language button beside VIEW, and Restart when a switch needs one (21 Nov) */
            EventHandler place = delegate { PlaceTop(); };
            header.Resize += place; viewBtn.Resize += place; backBtn.Resize += place;
            pathPanel = new DB { Name = "pathPanel", Dock = DockStyle.Top, Height = Sc(128), BackColor = Theme.Page };
            pathPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                Prep(e.Graphics);
                PaintPlainPath(e.Graphics, pathPanel.ClientRectangle);   /* hunters10 H-2: the strip is 58 px for everyone since 24 Nov, so Details no longer draws the tall strip (it was cut off) */
            };
            Wire(pathPanel);
            pathPanel.Controls.Add(onlineChip);   /* online lookups: at the end of the path line, not crowding the top */
            EventHandler placeChip = delegate { onlineChip.Location = new Point(pathPanel.Width - onlineChip.Width - Sc(20), (pathPanel.Height - onlineChip.Height) / 2); pathPanel.Invalidate(); };   /* QA-002: the chip sets where the verdict ends - drawn again whole, or half of the old line stayed */
            pathPanel.Resize += placeChip; onlineChip.Resize += placeChip; onlineChip.VisibleChanged += placeChip;
            footer = new DB { Name = "footer", Dock = DockStyle.Bottom, Height = Sc(30), BackColor = Theme.Page };
            footer.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintFooter(e.Graphics, footer.ClientRectangle); };

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(Sc(14)), BackColor = Theme.Bg, Tag = "bg" };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Sc(390)));
            bodyGrid = body; body.Resize += delegate { SizeSide(); };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) learnSeen = ""; }; VisibleChanged += delegate { if (!Visible) { learnSeen = ""; StorageHidden(); } };   /* a closed window stops My storage's walk too */
            // the logo's needle sweeps each time the window opens (Motion board, 16 Nov)
            VisibleChanged += delegate { if (Visible && IsHandleCreated) BeginInvoke((Action)delegate { LogoAnim(0); }); };

            var left = leftPane = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Margin = new Padding(0, 0, Sc(14), 0) };
            tabs = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Sc(48), BackColor = Theme.Page, Padding = new Padding(Sc(10), Sc(4), 0, 0), WrapContents = false };
            // six sections, each with its own pages underneath (room to grow without the tab row falling off the edge)
            // the bar (five sections + More, the user's order) is built by BuildNavBar (FullView.Nav) once the pages exist
            subTabs = new TabRow { Dock = DockStyle.Top, Height = Sc(48), BackColor = Theme.Page, Padding = new Padding(Sc(14), Sc(5), AgainRoom(), 0), WrapContents = true, Visible = false }; AgainBuild(subTabs);
            tabLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Track, Tag = "line" };
            // Small screens / high scaling: switch to short tab names instead of letting tabs fall off the edge.
            subTabs.Resize += delegate { FitTabs(); SizeSubTabs(); };   /* 2 Dec: as tall as the rows it uses (SizeSubTabs) */
            ApplyMode();

            // Connections page
            connPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page };
            chips = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Sc(52), BackColor = Theme.Page, Padding = new Padding(Sc(12), Sc(8), 0, 0), WrapContents = false };
            search = new RoundBox(Sc(300), Draw.fBody, L.T("Filter by app, host, IP or port"));
            search.Box.TextChanged += delegate { list.Query = search.Box.Text; list.Rebuild(); };
            chips.Controls.Add(search);
            foreach (var f in new[] { "All", "Teams", "Edge", "Chrome", "Outlook", "OneDrive", "Other" })
            {
                var b = new PillButton(f, PillButton.K.Chip) { Tag = f };
                b.Margin = new Padding(0, Sc(3), Sc(6), 0);
                b.Click += delegate(object s, EventArgs e) { list.Filter = (string)((Control)s).Tag; StyleChips(); list.Rebuild(); };
                chips.Controls.Add(b);
            }
            idle = new PillButton("Bound / listening", PillButton.K.Chip) { Margin = new Padding(Sc(10), Sc(3), 0, 0) };
            idle.Click += delegate { idle.Selected = !idle.Selected; list.ShowIdle = idle.Selected; list.Rebuild(); };
            chips.Controls.Add(idle);
            var liveGo = new PillButton("Live capture", PillButton.K.Chip) { Action = true, Margin = new Padding(Sc(10), Sc(3), 0, 0) }; liveGo.Click += delegate { GoTab("live"); }; chips.Controls.Add(liveGo);
            chips.Resize += delegate
            {
                // shrink the filter box first, then hide app chips from the right (typing in the box still filters by any app).
                // (Visible can't be read back here - it reports false until the window is shown - so hidden chips are tracked in a set.)
                var apps = chips.Controls.Cast<Control>().Where(c => c is PillButton && c != idle && c != liveGo && (string)c.Tag != "All").ToList();
                var hide = new HashSet<Control>();
                Func<int> others = () => chips.Controls.Cast<Control>().Where(c => c != search && !hide.Contains(c)).Sum(c => c.Width + c.Margin.Horizontal);
                int room = chips.ClientSize.Width - chips.Padding.Horizontal - search.Margin.Horizontal - Sc(8);
                for (int i = apps.Count - 1; i >= 0 && room - others() < Sc(140); i--) if ((string)apps[i].Tag != list.Filter) hide.Add(apps[i]);
                foreach (var c in apps) c.Visible = !hide.Contains(c);
                int wanted = Math.Max(Sc(140), Math.Min(Sc(300), room - others()));
                if (search.Width != wanted) search.Width = wanted;
            };
            list = new ConnList { Dock = DockStyle.Fill, CanSniff = npcap };
            list.SniffRequested += Sniff; list.JourneyRequested += OpenJourney; list.AppRequested += c => OpenPassportByName(c.Proc); list.Changed += UpdateConnStatus; list.HoverKey += k => { if (k != null) tipArea = list.RectangleToScreen(Rectangle.Round(list.BadgeAt)); SetTipKey(k != null && !tipClosed.Contains(k) ? k : null); };   /* review 24 Nov (ML-2): the state's ? explains TIME_WAIT and friends again - only the ?, never a plain hover; a card closed with x stays closed here too (L-3) */   /* rows explain themselves on What's running; no card from a plain hover (24 Nov) */
            // the footer line is painted here (a Label still cut it to "26 sho…" on Windows, v8 walk): full width, "…" only at the end
            connStatus = new DB { Name = "connStatus", Dock = DockStyle.Bottom, Height = Sc(32), BackColor = Theme.Page };
            connStatus.Paint += delegate(object s, PaintEventArgs e)
            {
                var r = new Rectangle(Sc(14), 0, Math.Max(1, connStatus.ClientSize.Width - Sc(28)), connStatus.ClientSize.Height);
                e.Graphics.TextRenderingHint = Draw.WindowText; e.Graphics.TextContrast = Draw.Contrast;
                using (var mb = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center }) Draw.Str(e.Graphics, connStatus.Text, Draw.fSmall, mb, r, nf);   /* not TextRenderer: in the phone's picture of the page it landed in the corner */
            };
            connStatus.Click += delegate { if (Program.LastCapture != "") KeepCapture(); };
            // 24 Nov (Connections mockup): who this PC talks to, by app - one bar on top of the list
            connSum = new DB { Name = "connSum", Dock = DockStyle.Top, Height = Sc(96), BackColor = Theme.Page };
            connSum.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintConnSum(e.Graphics); };
            list.Changed += delegate { connSum.Invalidate(); };
            // 26 Dec: the table sits in a card like the bar above it (it was a white slab from edge to edge)
            var listCard = new DB { Name = "connCard", Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(Sc(24), Sc(12), Sc(24), Sc(12)) };
            listCard.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); Kit.Box(e.Graphics, new RectangleF(16 * S, 4 * S, listCard.ClientSize.Width - 32 * S, listCard.ClientSize.Height - 8 * S)); }; listCard.Controls.Add(list);
            connPage.Controls.Add(listCard); connPage.Controls.Add(connStatus); connPage.Controls.Add(connSum); connPage.Controls.Add(chips); connPage.Controls.Add(HeadStrip("shield", "Connections"));   /* filters on top, then the bar that sums what they show (review L-3) */
            StyleChips();

            // Destination page
            destPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            var destBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, Sc(64)), BackColor = Theme.Page, Padding = new Padding(Sc(21), Sc(14), Sc(8), Sc(6)), WrapContents = true };   /* the chips wrap onto a second line instead of running off the side */
            destBox = new RoundBox(Sc(340), Draw.fInput, "host, IP or URL - e.g. cloudflare.com:443");
            destBox.Box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; StartDest(); } };
            checkBtn = new PillButton("Check", PillButton.K.Primary); checkBtn.Size = new Size(Math.Max(Sc(132), checkBtn.Width), Sc(44)); checkBtn.Click += delegate { StartDest(); };   /* 1 Jan 2027 (Adeeb): bigger, it was hard to find among the results */
            destBox.Margin = new Padding(Sc(3), Sc(4), Sc(6), 0);
            pinBtn = new PillButton("Pin", PillButton.K.Chip) { Action = true, Margin = new Padding(Sc(8), Sc(7), 0, 0) };
            pinBtn.Click += delegate { TogglePin(); };
            destBox.Box.TextChanged += delegate { SyncPinBtn(); };
            destBar.Controls.Add(destBox); destBar.Controls.Add(checkBtn); destBar.Controls.Add(pinBtn);
            foreach (var t in new[] { "mtu|Largest packet", "mtr|Watch each step", "ret|The way back", "owners|Who carries it" })
            {
                var p = t.Split('|'); var b = new PillButton(L.T(p[1]), PillButton.K.Chip) { Action = true, Tag = p[0], Margin = new Padding(Sc(8), Sc(7), 0, 0) };
                b.Click += delegate(object s, EventArgs e) { string id = (string)((Control)s).Tag; tab = "toolbox"; ShowTab(); SelectTool(id); };
                b.Visible = false; destMore.Add(b); destBar.Controls.Add(b);   /* 26 Dec: they go deeper into a result, so they come with one */
            }
            pinBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Sc(42), BackColor = Theme.Page, Padding = new Padding(Sc(21), Sc(4), 0, 0), WrapContents = false };
            destCanvas = new DB { Name = "destCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            destCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); if (!TrekOnlyStage(e.Graphics, e.ClipRectangle)) PaintDest(e.Graphics); }; TrekWire();
            Wire(destCanvas);
            // the check or the whole journey: a row of its own above the results, so it stays where it is however far you scroll
            destSwitch = new DB { Name = "destSwitch", Dock = DockStyle.Top, Height = Sc(60), BackColor = Theme.Page, Visible = false }; Wire(destSwitch);
            destSwitch.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintSwitchRow(e.Graphics); };
            destPage.Controls.Add(destCanvas); destPage.Controls.Add(destSwitch); destPage.Controls.Add(pinBar); destPage.Controls.Add(destBar);
            BuildPinBar();

            // Health page
            healthPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            var hb = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Sc(64), BackColor = Theme.Page, Padding = new Padding(Sc(21), Sc(14), 0, 0), WrapContents = false };
            healthBtn = new PillButton(L.T("Run health check"), PillButton.K.Primary); healthBtn.Click += delegate { StartHealth(); };
            foreach (var t in new[] { new[] { "precall", L.T("Pre-call check") }, new[] { "dns", "DNS speed test" }, new[] { "vpn", "VPN map" }, new[] { "see", L.T("What can AdeeboMeter see here?") } })
            {
                var tb = new PillButton(t[1], PillButton.K.Chip) { Action = true, Tag = t[0], Margin = new Padding(Sc(8), Sc(3), 0, 0) };
                tb.Click += delegate(object s, EventArgs e) { RunTool((string)((Control)s).Tag, ((Control)s).Text); };
                hb.Controls.Add(tb);
            }
            // the PC checks (they used to sit in the Toolbox): one click each, the result shows here - mid-size tiles with icons (22 Nov)
            deeperCanvas = new DB { Name = "deeperCanvas", Dock = DockStyle.Top, Height = Sc(180), BackColor = Theme.Page };
            deeperCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintDeeper(e.Graphics); }; Wire(deeperCanvas);
            deeperCanvas.MouseMove += delegate(object s, MouseEventArgs e) { DeeperHover(e.Location); }; deeperCanvas.MouseLeave += delegate { DeeperHover(new Point(-1, -1)); };
            deeperCanvas.Resize += delegate { int h = DeeperHeight(); if (deeperCanvas.Height != h) deeperCanvas.Height = h; deeperCanvas.Invalidate(); };
            var hb2 = deeperCanvas;
            healthCanvas = new DB { Name = "healthCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            healthCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintHealth(e.Graphics); }; Wire(healthCanvas);
            healthPage.Controls.Add(healthCanvas); healthPage.Controls.Add(hb2); healthPage.Controls.Add(hb); healthPage.Controls.Add(HeadStrip("cpu", "Health"));

            // Live capture page
            livePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            var lb = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Sc(64), BackColor = Theme.Page, Padding = new Padding(Sc(21), Sc(14), 0, 0), WrapContents = false };
            liveBtn = new PillButton(L.T("Start live capture"), PillButton.K.Primary); liveBtn.Click += delegate { ToggleLive(); };
            lb.Controls.Add(liveBtn);
            Func<string> liveText = () => Policy.NoCapture ? L.T("Live capture is turned off by your IT team (AdeeboMeter.policy).") : LiveCapture.Available ? L.F("Stops by itself after {0} min.", Cfg.LiveMin) : L.T("Needs Wireshark (tshark) and Npcap - not found on this PC.");
            var liveLbl = new Label { Text = liveText(), AutoSize = true, ForeColor = Theme.Muted, Font = Draw.fSmall, Margin = new Padding(Sc(10), Sc(10), 0, 0) };
            liveLbl.VisibleChanged += delegate { if (liveLbl.Visible) liveLbl.Text = liveText(); };   /* the minutes follow Settings */
            lb.Controls.Add(liveLbl);
            liveBtn.Enabled = LiveCapture.Available && !Policy.NoCapture;
            liveCanvas = new DB { Name = "liveCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            liveCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintLive(e.Graphics); }; Wire(liveCanvas);
            livePage.Controls.Add(liveCanvas); livePage.Controls.Add(lb);

            // What's happened page (id "changes": was What changed until 13 Dec - links into it keep working)
            changesPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            changesCanvas = new DB { Name = "changesCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            changesCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintChanges(e.Graphics); }; Wire(changesCanvas);
            changesCanvas.MouseMove += delegate(object s, MouseEventArgs e) { DayPoint(0, e.Location, false); }; changesCanvas.MouseLeave += delegate { if (!TouchPan.Finger()) DayPoint(0, new Point(-9999, -9999), false); }; changesCanvas.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) DayPoint(0, e.Location, true); };
            changesPage.Controls.Add(changesCanvas);

            // Your connection page
            linkPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            linkCanvas = new DB { Name = "linkCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            linkCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintLink(e.Graphics); }; Wire(linkCanvas);
            linkPage.Controls.Add(linkCanvas);
            BuildWalkBar();

            // What's running page
            procPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            var pbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Sc(64), BackColor = Theme.Page, Padding = new Padding(Sc(21), Sc(14), 0, 0), WrapContents = false };
            procSearch = new RoundBox(Sc(300), Draw.fBody, L.T("Find a process or app"));
            procSearch.Box.TextChanged += delegate { procList.AutoScrollPosition = Point.Empty; procList.Invalidate(); };
            pbar.Controls.Add(procSearch);
            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Page };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            procList = new DB { Name = "procList", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true, Margin = new Padding(0) };
            procList.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintProcList(e.Graphics); }; Wire(procList);
            // 5 Dec (Adeeb: a quick scroll back stacked ghost headers): the column header was pinned inside the scrolling canvas, and
            // Windows copies the canvas's pixels on every scroll step before any repaint lands. Now it's its own strip above the list -
            // nothing pinned scrolls, nothing smears, and a scroll no longer repaints the whole list
            procHead = new DB { Name = "procHead", Dock = DockStyle.Top, Height = Sc(38), BackColor = Theme.Page, Margin = new Padding(0) };
            procHead.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintProcHead(e.Graphics); }; Wire(procHead);
            procList.ClientSizeChanged += delegate { procHead.Invalidate(); };   /* review 5 Dec: the scroll bar coming or going changes only the inner width - the header's columns follow it */   /* the scroll bar coming or going moves the columns */
            var listBox = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Margin = new Padding(0) };
            listBox.Controls.Add(procList); listBox.Controls.Add(procHead);
            procInfo = new DB { Name = "procInfo", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true, Margin = new Padding(0) };
            procInfo.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintProcInfo(e.Graphics); }; Wire(procInfo);
            split.Controls.Add(listBox, 0, 0); split.Controls.Add(procInfo, 1, 0);
            procPage.Controls.Add(split); procPage.Controls.Add(pbar);

            // Settings page
            settingsPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            settingsCanvas = new DB { Name = "settingsCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            settingsCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintSettings(e.Graphics); }; Wire(settingsCanvas);
            settingsPage.Controls.Add(settingsCanvas);
            // search across every setting (Settings > the box at the top)
            var setTop = new Panel { Dock = DockStyle.Top, Height = Sc(56), BackColor = Theme.Page, Padding = new Padding(Sc(252), Sc(12), Sc(24), Sc(8)) };
            settingsSearch = new RoundBox(Sc(420), Draw.fBody, "Search settings - e.g. ping, history, widget") { Dock = DockStyle.Left };
            settingsSearch.Box.AccessibleName = L.T("Search settings");
            settingsSearch.Box.TextChanged += delegate { settingsCanvas.AutoScrollPosition = Point.Empty; settingsCanvas.Invalidate(); };
            setTop.Controls.Add(settingsSearch); settingsPage.Controls.Add(setTop);

            // About page
            aboutPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            aboutCanvas = new DB { Name = "aboutCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            aboutCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintAbout(e.Graphics); }; Wire(aboutCanvas);
            aboutPage.Controls.Add(aboutCanvas);

            left.Controls.Add(BuildOverviewPage()); left.Controls.Add(BuildToolboxPage()); left.Controls.Add(BuildGuidePage()); left.Controls.Add(BuildReplayPage());
            left.Controls.Add(BuildAiPage()); left.Controls.Add(BuildSumPage()); left.Controls.Add(BuildMachinesPage()); foreach (var msp in BuildMySecPages()) left.Controls.Add(msp); foreach (var map in BuildMyAppsPages()) left.Controls.Add(map); foreach (var gp in BuildGpuPages()) left.Controls.Add(gp); left.Controls.Add(BuildTravelPage()); left.Controls.Add(BuildInsidePage()); left.Controls.Add(BuildLearnPage()); left.Controls.Add(BuildSecurityPage()); left.Controls.Add(BuildOutagesPage()); left.Controls.Add(BuildMyNetPage()); left.Controls.Add(BuildBreakPage()); left.Controls.Add(BuildStoragePage()); left.Controls.Add(BuildAppsPage()); left.Controls.Add(BuildGamerPage()); left.Controls.Add(BuildStreamPage()); left.Controls.Add(BuildSportsPage()); left.Controls.Add(BuildTradePage()); left.Controls.Add(BuildOutlookPage()); left.Controls.Add(BuildShellPage()); left.Controls.Add(BuildLabPage());
            left.Controls.Add(connPage); left.Controls.Add(linkPage); left.Controls.Add(procPage); left.Controls.Add(settingsPage); left.Controls.Add(aboutPage); left.Controls.Add(BuildPointsPage()); left.Controls.Add(BuildDoctorPage()); left.Controls.Add(BuildCarePage()); left.Controls.Add(BuildPhonePage()); left.Controls.Add(BuildMinePage()); left.Controls.Add(destPage); left.Controls.Add(healthPage); left.Controls.Add(changesPage); left.Controls.Add(livePage); left.Controls.Add(BuildBackStrip()); left.Controls.Add(tabLine); left.Controls.Add(subTabs); left.Controls.Add(tabs);
            side = new DB { Name = "side", Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = new Padding(0), Tag = "bg" };
            side.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintSide(e.Graphics, side.ClientRectangle); }; Wire(side);
            body.Controls.Add(left, 0, 0); body.Controls.Add(side, 1, 0);
            Controls.Add(body); Controls.Add(footer); headLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Line, Tag = "line" }; Controls.Add(headLine); Controls.Add(pathPanel); Controls.Add(header); Controls.Add(BuildSideNav());   /* the sidebar docks last: full height, left of everything */
            // docking adds the fill first, which would make Tab visit the page before its tabs: put reading order back
            header.TabIndex = 0; pathPanel.TabIndex = 1; body.TabIndex = 2; footer.TabIndex = 3; left.TabIndex = 0; side.TabIndex = 1;
            left.Controls.Add(againBtn);   /* over the tab row's right end (FullView.Again.cs) */
            int ti = 0; foreach (var c in left.Controls.Cast<Control>().Where(c => c.Dock == DockStyle.Top).OrderBy(c => c.Top)) c.TabIndex = ti++;
            foreach (var c in left.Controls.Cast<Control>().Where(c => c.Dock != DockStyle.Top)) c.TabIndex = 100 + ti++;
            pathPanel.Height = PathHeight; ApplyLayout(); ApplyMode();
            if (StartTab != null) { tab = StartTab; StartTab = null; }   /* built again after a zoom: the same page */
            ShowTab(); PutDrafts(); DB.NameFor = PanelName;

            timer = new System.Windows.Forms.Timer { Interval = 500 };
            timer.Tick += delegate { OnTimer(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                // zoom: Ctrl + / Ctrl - / Ctrl 0 (the main keyboard and the number pad)
                if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add)) { e.SuppressKeyPress = true; ZoomBy(1); return; }
                if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract)) { e.SuppressKeyPress = true; ZoomBy(-1); return; }
                if (e.Control && (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0)) { e.SuppressKeyPress = true; ZoomTo(100); return; }
                bool pageKey = e.Control && !e.Alt && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D7;   /* hunters10 H-1: Ctrl+1-7 still switch pages from the shell */
                if (term != null && term.Focused && !pageKey) return;   /* hunters11 ML-8: inside nano / vim / less too - the edit stays open on the shell page */   /* Terminal (and its nano/vim) owns every other key: / ^K Esc are its own there */
                if (e.KeyCode == Keys.Escape)
                {
                    if (tip != null && tip.Visible) { e.SuppressKeyPress = true; tipKey = null; tipWatch = false; tip.Hide(); return; }   /* hunters10 ML-2: Esc closes an open explanation first, not the window */
                    if (langSheet != null && langSheet.Visible) { e.SuppressKeyPress = true; HideLangSheet(); return; }
                    if (topMenu != null && topMenu.Visible) { e.SuppressKeyPress = true; HideTopMenu(); return; }
                    if (buddySheet != null && buddySheet.Visible) { e.SuppressKeyPress = true; HideBuddySheet(); return; }
                    if (pageMenu != null && pageMenu.Visible) { e.SuppressKeyPress = true; HidePageMenu(); return; }
                    if (viewSheet != null && viewSheet.Visible) { e.SuppressKeyPress = true; if (switchingTo == null) HideViewSheet(); return; }   /* the view sheet closes first */
                    if (tbSearch != null && tbSearch.Box.Focused && tbSearch.Box.Text != "") return;   /* its own handler clears it */
                    if (tab == "toolbox" && tbSearch != null && tbSearch.Box.Text != "" && toolboxPage.ContainsFocus) { e.SuppressKeyPress = true; tbSearch.Box.Text = ""; return; }   /* a filter is on: Esc clears it first */
                    // typing in any box: Esc clears that box (and stays) - it never throws away a running check or a result
                    var tb = ActiveTextBox(); if (tb != null && tb.Text != "" && !tb.ReadOnly) { e.SuppressKeyPress = true; tb.Text = ""; return; }
                    // a tool still running: a stray Esc doesn't throw it away (the window's X still closes)
                    if (term != null && term.Focused) return;   /* the shell's own Esc (clear the line, vim's normal mode) - never closes the window */
                    if (tbBusy || sniffing || ShBusy) { e.SuppressKeyPress = true; return; }   /* R2-127: the shell's runs and scripts too */
                    Close();
                }
                else if (tab == "toolbox" && tbCanvas != null && e.Control && (e.KeyCode == Keys.PageDown || e.KeyCode == Keys.PageUp) && SnmpView(tbSel))
                {
                    // Ctrl+PageDown / PageUp: the next / previous SNMP view, from the keyboard
                    e.Handled = true; int k = Array.FindIndex(SnmpTabs, z => z[0] == tbSel); k = (k + (e.KeyCode == Keys.PageDown ? 1 : SnmpTabs.Length - 1)) % SnmpTabs.Length; SelectTool(SnmpTabs[k][0]);
                }
                else if (tab == "toolbox" && tbCanvas != null && e.Control && e.KeyCode == Keys.C && !(ActiveControl is TextBoxBase) && !tbSearch.Box.Focused && !tbBoxes.Any(b => b != null && b.Box.Focused) && (tbRows != null || (tbSel == "mtu" && mtuHops != null) || (tbSel == "mtr" && mtrHops != null)) && !Examples.IsExample(tbRows) && !tbBusy)
                {
                    e.Handled = true; try { Clipboard.SetText(ResultText()); tbCopied = DateTime.Now; tbCanvas.Invalidate(); } catch (Exception ce) { CopyFailed(ce); }   /* Ctrl+C copies the result, like the link */
                }   /* Esc in a filled search box clears it (its own handler), it doesn't close the view */
                else if (e.KeyCode == Keys.K && e.Control) { e.SuppressKeyPress = true; OpenPalette(); }
                else if (e.KeyCode == Keys.Apps || (e.KeyCode == Keys.F10 && e.Shift && !e.Control && !e.Alt)) { e.SuppressKeyPress = true; e.Handled = true; var on = ActiveControl != null && !IsPopup(ActiveControl) ? ActiveControl : (Control)this; PageMenu(on, new Point(Sc(24), Sc(24))); }   /* hunters10 M-3: the Menu key or Shift+F10 opens the page menu */
                else if (e.KeyCode == Keys.Oemtilde && e.Control) { e.SuppressKeyPress = true; OpenNav("shell"); }   /* Ctrl+` : Terminal from anywhere */
                else if (e.KeyCode == Keys.OemQuestion && !e.Shift && !e.Control && !e.Alt && ActiveTextBox() == null) { e.SuppressKeyPress = true; OpenPalette(); }   /* "/" = search anything */
                else if (e.Control && !e.Alt && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D7) { var bar = NavBar(); int k = e.KeyCode - Keys.D1; if (k < bar.Count) { e.SuppressKeyPress = true; OpenNav(bar[k]); } }
                else if (e.KeyCode == Keys.F1)
                {
                    // F1: the explanation for what's under the mouse, or for the tool you're in - no hovering needed
                    // keyboard in the Toolbox (list or a box has focus): the tool you're on; otherwise what's under the mouse
                    bool inTb = tab == "toolbox" && tbCanvas != null && toolboxPage.ContainsFocus;
                    e.Handled = true; string k = inTb ? "tb." + tbSel : tipKey; bool kb = inTb || k == null;
                    if (k == null && tab == "toolbox" && tbCanvas != null) k = "tb." + tbSel;
                    var en = k != null ? TipEntry(k) : null; if (en == null) return;
                    var at = kb && tbCanvas != null ? tbCanvas.PointToScreen(new Point(Sc(20), Sc(20))) : Cursor.Position;
                    tipTimer.Stop(); tip.ShowAt(en, at, this);
                }
            };
            Shown += delegate
            {
                timer.Start(); RefreshConns(true);
                // warm the Toolbox while you look at the home page: its explanations are parsed off the UI thread, and the
                // page itself is built a moment later when the app is idle - so the first click on Toolbox is instant
                if (Program.LowEnd) return;   /* 1.1.8 potato PCs: nothing built ahead - the Toolbox builds on its first click instead */
                Task.Factory.StartNew(() => { try { Knowledge.Guide("terms"); } catch (Exception e) { Program.Log("warm: " + e.Message); } });
                var warm = new System.Windows.Forms.Timer { Interval = 2500 };
                warm.Tick += delegate { warm.Stop(); warm.Dispose(); if (!IsDisposed && tab != "toolbox") EnsureToolbox(); };
                warm.Start();
            };
            tip.Dismissed += delegate { if (tipKey != null) tipClosed.Add(tipKey); tipKey = null; tipWatch = false; tipTimer.Stop(); };   /* review 24 Nov (ML-7): closed stays closed until the page changes */
            tipTimer.Tick += delegate
            {
                tipTimer.Stop();
                if (tipWatch) { if (!tip.Visible) { tipWatch = false; return; } if (tipKey == null || !TipStillWanted()) { tipKey = null; tip.Hide(); tipWatch = false; return; } tipTimer.Interval = 400; tipTimer.Start(); return; }
                ShowTip();
            };
            // Minimising means "get out of my way": same as Esc / Back to corner - the view closes, frees its memory, the widget keeps watching.
            // ...except while a tool or a capture runs: then it just stays minimised (a 60-minute MTR mustn't end because of Win+D)
            Resize += delegate { if (WindowState == FormWindowState.Minimized && Visible && !tbBusy && !sniffing && !ShBusy) BeginInvoke((Action)Close); };   /* 20 Dec: a Terminal command too */
            if (TipDue(Cfg.SetupDone, Cfg.WelcomeStep, Cfg.SeenTip)) BuildTipBar();   /* go all (design 1): one onboarding card at a time - the tip waits until the welcome is done */   /* 23 Nov: first open shows the setup card alone; the tip waits for the next open */
            Deactivate += delegate { SetTipKey(null); };
            FormClosed += delegate
            {
                /* 19 Dec (T78-2): every popup's filter goes with the window - one left behind kept running against a closed window */
                foreach (var popF in new IMessageFilter[] { pageFilter, buddyFilter, topFilter, langFilter }) if (popF != null) Application.RemoveMessageFilter(popF);
                if (histBmp != null) { histBmp.Dispose(); histBmp = null; }
                if (weekBmp != null) { weekBmp.Dispose(); weekBmp = null; }
                // review 5 Dec: minimising closes this window - a Live watch, a break check and the maps go with it (the corner keeps watching)
                if (MyNet.Current.Running) MyNet.Stop(); breakStop = true;
                if (mnMapBmp != null) { mnMapBmp.Dispose(); mnMapBmp = null; } if (destMapBmp != null) { destMapBmp.Dispose(); destMapBmp = null; }
                // WinForms makes a small copy of the window icon for each window; resetting the icon releases it now, not "someday".
                try { ShowIcon = false; Icon = null; } catch { }
                ShQuit();   /* 20 Dec: the Terminal's commands stop and nothing waits on a closed window (FullView.Shell.cs) */
                if (Investigate.Metered != null && ReferenceEquals(Investigate.Metered.Target, this)) { bool cap = false; try { cap = CheckupMetered(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } Investigate.Metered = () => cap || Cfg.CapGB > 0; }   /* the last answer stays, the window doesn't */
                if (DB.Painted != null && ReferenceEquals(DB.Painted.Target, this)) DB.Painted = null;   /* 22 Dec (memory): this kept the closed window, every page of it */
                ReleaseExtras();   /* the picture animation, calculator, journey, lab, replay and switch timers, and cached bitmaps (FullView.Export.cs) */
                Knowledge.Hold = false; if (watchdog != null) watchdog.Dispose(); FreezeCard.Off(); M.ProcsTab = false; timer.Stop(); timer.Dispose(); tipTimer.Stop(); tipTimer.Dispose();
                try { if (tip.IsHandleCreated) tip.Close(); } catch { } tip.Dispose(); LiveOff(true); list.ReleaseAll(); procs = new List<AppStat>(); pinResults = null;
                foreach (var l in subBtns.Values) foreach (var c in l) if (!c.IsDisposed) c.Dispose(); subBtns.Clear(); connSnap = new List<Conn>(); treeRows = null; treeBy = null; svcs = null; startups = null; realPkts = null; realDecode = null; chatPkts = null; learnPkts = null; m365Rows = null; routeTable = null; guideRun = null; replayDay = null; if (tbRun0 != null) tbRun0.Stop = true; mtuHops = null; mtrHops = null; tbRows = null; if (replayBmp != null) { replayBmp.Dispose(); replayBmp = null; } };
            Load += delegate { ApplyTheme(); };
        }

        // the header chip that shows online lookups are on, with the minutes left; one click turns them off
        void SyncOnlineChip()
        {
            bool on = Online.On; string t = on ? "Online · " + Math.Max(1, (int)Math.Ceiling(Online.Left.TotalMinutes)) + " min left" : "";
            if (on != (onlineChip.Tag is bool && (bool)onlineChip.Tag)) { onlineChip.Tag = on; pathPanel.Height = PathHeight; }   /* 25 Dec: with the side bar the strip shows only while online lookups are on */
            onlineChip.Visible = on;
            if (on && onlineChip.Text != t) onlineChip.Text = t;
        }
        // ---- self-test hooks (the sitting test): pretend the PC just slept, read History's "Opened from"
        internal void TestSlept() { lastWatch = DateTime.UtcNow.AddSeconds(-60); lastPong = DateTime.UtcNow.AddSeconds(-60); }
        internal string TestOpenedFrom { get { return replayFrom; } }
        internal void TestShow(string page) { tab = page; ShowTab(); }
        // 2 Dec: the top line's pieces never overlap each other or the logo, and none runs off the right edge ("" = fine)
        internal string TestTopOverlap()
        {
            PlaceTop();
            var l = new List<KeyValuePair<string, Rectangle>> { new KeyValuePair<string, Rectangle>("logo", new Rectangle(0, 0, HeadEnd() - Sc(16), header.Height)) };
            Action<string, Control> add = (n, c) => { if (c != null && c.Visible) l.Add(new KeyValuePair<string, Rectangle>(n, c.Bounds)); };
            add("view", viewBtn); add("restart", restartShown ? restartBtn : null); add("search", headSearch); add("ask", askBtn); add("language", langBtn); add("theme", themeSw); add("menu", dotsBtn); add("back", backBtn);
            for (int i = 0; i < l.Count; i++)
            {
                if (l[i].Value.Right > header.Width) return l[i].Key + " runs off the right edge";
                for (int j = i + 1; j < l.Count; j++) if (l[i].Value.IntersectsWith(l[j].Value)) return l[i].Key + " overlaps " + l[j].Key;
            }
            return "";
        }
        // 2 Dec: the tab row is as tall as the rows its tabs really sit on - no empty band under one row ("" = fine)
        internal string TestTabRow()
        {
            if (!subTabs.Visible || subTabs.Controls.Count == 0) return "";
            subTabs.PerformLayout();
            int bottom = subTabs.Controls.Cast<Control>().Max(c => c.Bottom + c.Margin.Bottom) + subTabs.Padding.Bottom, want = Math.Max(Sc(48), bottom);
            return Math.Abs(subTabs.Height - want) > Sc(4) ? "tab row is " + subTabs.Height + " px, its tabs end at " + bottom + " px" : "";
        }
        // the sitting test's width check (bug-hunt R2-001: AutoScrollMinSize is always 0 wide, so it measured nothing): the right edge
        // of the furthest button, link or hint painted on a canvas, in its client coordinates
        internal float TestWidest(Control c)
        {
            float m = 0; List<KeyValuePair<RectangleF, Action>> a; List<KeyValuePair<RectangleF, string>> h;
            if (acts.TryGetValue(c, out a)) foreach (var kv in a) m = Math.Max(m, kv.Key.Right);
            if (hints.TryGetValue(c, out h)) foreach (var kv in h) m = Math.Max(m, kv.Key.Right);
            return m;
        }
        // every control the window holds, the section tabs kept off-screen too (the self-test's language round trip)
        internal List<Control> TestAllControls() { var all = Descendants(this).ToList(); foreach (var l in subBtns.Values) foreach (var b in l) { all.Add(b); all.AddRange(Descendants(b)); } return all; }
        internal List<DB> TestCanvases() { return Descendants(this).OfType<DB>().Where(c => c.Visible && c.Width > 300 && c.Height > 200 && IsOnScreen(c)).ToList(); }
        bool IsOnScreen(Control c) { for (var p = c; p != null && p != this; p = p.Parent) if (!p.Visible) return false; return true; }
        static System.Collections.Generic.IEnumerable<Control> Descendants(Control r) { foreach (Control c in r.Controls) { yield return c; foreach (var d in Descendants(c)) yield return d; } }
        static void Prep(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast; }

        string bugPage = "overview"; DateTime bugCopied = DateTime.MinValue;   /* the page a bug report names: the last one before About */
        /* 19 Dec (T80-2): a page change or the palette closes every popup - none stays over a page it doesn't belong to */
        void HidePopups() { HideTopMenu(); HideBuddySheet(); HideLangSheet(); HidePageMenu(); if (viewSheet != null && viewSheet.Visible) HideViewSheet(); }
        // 21 Dec (Adeeb: "anything that takes time to open do a soft run"): each page switch is timed from here to the end of the
        // page's first paint; over 150 ms it is logged with the part spent in the switch itself (a read made on opening shows there)
        static string openTab = ""; System.Diagnostics.Stopwatch openSw; long openSync;
        internal readonly Dictionary<string, long> OpenMs = new Dictionary<string, long>(StringComparer.Ordinal);   /* the button sweep's list */
        void OpenPainted(DB c, long ms)
        {
            var sw = openSw; if (sw == null || c.IsDisposed) return; string pg; if (!PanelPage.TryGetValue(c.Name ?? "", out pg) || pg != openTab) return;
            openSw = null; long all = sw.ElapsedMilliseconds; OpenMs[openTab] = all;
            if (all > 150) Program.Log("page open: " + openTab + " " + all + " ms (read " + openSync + " ms)");
        }
        void ShowTab()
        {
            DB.Painted = OpenPainted;   /* the window switching pages now is the one timed */
            var osw = System.Diagnostics.Stopwatch.StartNew(); openSw = null;
            try { ShowTab0(); } finally { openSync = osw.ElapsedMilliseconds; openTab = tab; openSw = osw; }
        }
        void ShowTab0()
        {
            if (tab == "flows") { tab = "shell"; flowWant = true; }   /* My checks is the Terminal's Flow */
            if (OnMachines(tab) && !Cfg.Machines) { tab = "settings"; setSec = "My Machines"; if (settingsSearch != null) settingsSearch.Box.Text = ""; }   /* off: the page has nothing to show, its switch does */
            HidePopups(); if (tab != "overview") homeWrong = false;   /* Home always opens on its answer */
            if (linePages.Count > 0 && pathPanel != null) SayHost.Invalidate();   /* the strip's line depends on whether the new page speaks (25 Nov) */
            if (tab == "toolbox" && animTimer != null && !animTimer.Enabled) animTimer.Start();   /* review 1.1.6 U1 #13: the picture animation stopped itself off the Toolbox */
            UiActivity.Doing = "switching to " + tab; idxListKey = null; if (tab != "replay") replayFrom = ""; if (tab != "about") bugPage = tab;   /* leaving History ends an "Opened from" visit (review 21 Nov) */
            if (tab == "points" || tab == "learn") System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { LabLink.Pickup(); } catch (Exception e) { Program.Log("lab pickup: " + e.Message); } });   /* Network Lab faults watched since (a folder check when nothing changed) */
            SetTipKey(null); tipClosed.Clear();   /* the old page's help card goes with it; closed cards may come back on the next page */
            /* R119: on a busy PC the side bar kept the old page marked until everything else had painted - its new mark is drawn first */
            SyncNav(); if (IsHandleCreated && Visible) { if (sideNav != null && sideNav.Visible) sideNav.Update(); if (navStrip != null && navStrip.Visible) navStrip.Update(); }
            learnSeen = "";    /* AM-CG-254: reading time restarts when you come back - time away isn't reading */
            if (tab != "settings" && wpics.Count > 0) { foreach (var b in wpics.Values) if (b != null) b.Dispose(); wpics.Clear(); }   /* the widget previews (~5 MB) only live while Settings is open */
            if (tab != "stream" && tab != "sumstream" && !OnTrade(tab)) WatchKit.Drop();   /* the 90 days of records only live while their page is open */
            // 28 Nov (perf): the full-width charts (1-2 MB each at 150 %) only live while their page is open - redrawn on return
            if (tab != "changes") { if (histBmp != null) { histBmp.Dispose(); histBmp = null; histKey = ""; } if (weekBmp != null) { weekBmp.Dispose(); weekBmp = null; weekKey = ""; } }
            if (tab != "replay" && replayBmp != null) { replayBmp.Dispose(); replayBmp = null; replayKey = ""; }
            // one layout pass for the whole switch, not one per page shown or hidden
            bool held = HoldPane();
            if (leftPane != null) leftPane.SuspendLayout();
            try { ShowTab2(); FitBars(this); QuietParents(this); } finally { if (leftPane != null) leftPane.ResumeLayout(true); if (held) LetPane(); shownTab = tab; }
            if (tab == "dest") destBox.Box.Focus();   /* after the hold: a window that isn't drawn yet takes no keyboard */
            if (IsHandleCreated && Visible) try { BeginInvoke((Action)PagePaintFirst); } catch (InvalidOperationException) { }
        }
        // R119 (the owner's PC at 100 %: "the panel goes blank white"): the old page went at once and the panel showed its empty ground
        // until the new page's first paint, up to half a second later. The panel's drawing is held while the pages swap, so the old
        // page stays on the screen, and the new page is the first thing painted after it - before the strips and the header.
        // Not held when the keyboard is in the page being left, or for the Terminal and My checks: they take the keyboard as they open
        string shownTab = ""; bool paneHeld;
        bool HoldPane()
        {
            if (paneHeld || leftPane == null || !leftPane.IsHandleCreated || !leftPane.Visible || WindowState == FormWindowState.Minimized || shownTab == tab) return false;
            foreach (var p in new[] { tab, shownTab }) if (p == "" || p == "shell") return false;
            if (leftPane.ContainsFocus && (subTabs == null || !subTabs.ContainsFocus)) return false;
            Native.SendMessage(leftPane.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero); return paneHeld = true;   /* WM_SETREDRAW off */
        }
        void LetPane()
        {
            paneHeld = false; if (leftPane.IsDisposed || !leftPane.IsHandleCreated) return;
            Native.SendMessage(leftPane.Handle, 0x000B, new IntPtr(1), IntPtr.Zero); RedrawWindow(leftPane.Handle, IntPtr.Zero, IntPtr.Zero, 0x0485);   /* invalidate, erase, frame, all children - drawn when Windows asks */
        }
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rc, IntPtr rgn, int flags);
        void PagePaintFirst()
        {
            if (IsDisposed || !Visible || leftPane == null) return; string pg;
            foreach (var c in SweepCanvases(leftPane).ToList()) if (PanelPage.TryGetValue(c.Name ?? "", out pg) && pg == tab) c.Update();
        }
        // QA AM-CG-117-004 (29 Nov): a container with no name of its own was named by Windows after a nearby label (Home's read the
        // live-capture text, Check's the feature search). Containers say nothing - the panels and controls inside carry the names.
        // Pages built later are reached on the switch that builds them.
        static void QuietParents(Control c)
        {
            foreach (Control k in c.Controls)
            {
                if (k is Panel && !(k is DB) && k.AccessibleName == null) { k.AccessibleName = ""; if (k.AccessibleDescription == null) k.AccessibleDescription = ""; }
                if (k.HasChildren) QuietParents(k);
            }
        }
        // Button bars and tab rows wrap onto a second line when they don't fit (a small screen, 175% scaling, French) instead
        // of cutting the last tabs off; each one grows to what it needs and never below its designed height.
        readonly HashSet<FlowLayoutPanel> fitted = new HashSet<FlowLayoutPanel>();
        void FitBars(Control root)
        {
            foreach (Control c in root.Controls)
            {
                var f = c as FlowLayoutPanel;
                if (f != null && f != subTabs && f.Dock == DockStyle.Top && !f.WrapContents && fitted.Add(f))
                {
                    int minH = f.Height; var bar = f; bar.WrapContents = true;
                    bar.Layout += delegate
                    {
                        if (bar.Width <= 0) return;
                        int h = Math.Max(minH, bar.GetPreferredSize(new Size(bar.Width, 0)).Height);
                        if (Math.Abs(bar.Height - h) > 1) bar.Height = h;
                    };
                    bar.PerformLayout();
                }
                if (c.HasChildren && !(c is DB)) FitBars(c);
            }
        }
        void ShowTab2()
        {
            connPage.Visible = tab == "conn"; destPage.Visible = tab == "dest"; healthPage.Visible = tab == "health"; livePage.Visible = tab == "live"; changesPage.Visible = tab == "changes";
            procPage.Visible = tab == "procs"; settingsPage.Visible = tab == "settings"; settingsBtn.Selected = tab == "settings"; gearBtn.Selected = tab == "settings"; dotsBtn.Selected = tab == "about" || tab == "points"; M.ProcsTab = tab == "procs";
            aboutPage.Visible = tab == "about"; aboutBtn.Selected = tab == "about"; pointsPage.Visible = tab == "points"; if (phonePage != null) { phonePage.Visible = tab == "phone"; if (tab == "phone") phoneCanvas.Invalidate(); } if (tab == "points") pointsCanvas.Invalidate();
            linkPage.Visible = tab == "link"; if (tab == "link") RefreshLink(linkSnap == null);   /* Hunt4 (perf: 103 ms on every open): the last read is shown; a new one only when it is over 10 s old - not two netsh runs, a Wi-Fi scan and two event-log reads per visit */
            travelPage.Visible = tab == "travel"; insidePage.Visible = tab == "windows"; learnPage.Visible = tab == "learn";
            if (tab == "health") HealthShown(); if (tab == "dest") KeptShow("dest");
            // Review-1: coming back to What's wrong? opens at the verdict, not halfway down the last result
            bool enterGuide = tab == "guide" && !guidePage.Visible;
            doctorPage.Visible = tab == "doctor"; if (tab == "doctor") DoctorShown();
            carePage.Visible = tab == "care"; if (tab == "care") CareShown(); SumShow(); MachinesShow();
            overviewPage.Visible = tab == "overview"; guidePage.Visible = tab == "guide"; if (enterGuide && guideCanvas != null) guideCanvas.AutoScrollPosition = Point.Empty; replayPage.Visible = tab == "replay"; if (tab == "toolbox") EnsureToolbox(); toolboxPage.Visible = tab == "toolbox"; securityPage.Visible = tab == "security"; if (tab == "security") SecShown(); MySecShow(); MyAppsShow(); FlowsShow(); GpuPagesShow(); outPage.Visible = tab == "outages"; if (tab == "outages") OutagesShown(); else OutagesHidden(); mynetPage.Visible = tab == "mynet"; if (tab == "mynet") MyNetShown(); else MyNetHidden(tab); breakPage.Visible = tab == "break"; storagePage.Visible = tab == "storage"; if (tab == "storage") StorageShown(); else StorageHidden(); appsPage.Visible = tab == "apps"; if (tab == "apps") AppsShown(); else AppsHidden(); gamerPage.Visible = tab == "gamer"; streamPage.Visible = tab == "stream"; sportsPage.Visible = OnSports(tab); aiPage.Visible = tab == "ai"; tradePage.Visible = OnTrade(tab); outlookPage.Visible = tab == "outlook"; shellPage.Visible = tab == "shell"; labPage.Visible = tab == "lab"; if (tab == "lab") LabPageShown();
            if (tab == "replay") ReplayOpen(); if (tab == "break") BreakShown();
            // 28 Nov (perf): a hidden page's live spots and their painters (each holding that paint's data) go - its next paint makes them again
            foreach (var c in liveSpots.Keys.Where(k => !k.Visible).ToList()) liveSpots.Remove(c);
            foreach (var c in spotPainters.Keys.Where(k => !k.Visible).ToList()) spotPainters.Remove(c);
            if (tab != "settings" && tab != "about" && tab != "points") lastPage = tab;
            DropEarlyTip();   /* the welcome turned back on (Settings) or setup reopened: the Esc tip waits again */
            SyncPointsBtn(); WatchUse(tab);
            string sec = SecOf(tab); if (sec != "") lastIn[sec] = tab == "guide" ? "overview" : TabOf(tab);   /* 26 Dec: after one look at a problem, Home opened on that old case every time */
            bool sameSec = sec == curSec; if (!sameSec) { curSec = sec; BuildSubTabs(sec); }
            if (tab == "windows" && treeRows == null) LoadInside();
            if (tab == "changes") { changesSeen = DateTime.Now; Ledger.Seen(); }   /* 20 Dec: History opened - the tray mark and the Home line clear */
            if (tab == "procs") RefreshProcs();
            SetTipKey(null); ThemeScrollbars(leftPane ?? (Control)this);
            if (tab != "live" && live.Running && !liveByShell) { LiveOff(false); liveView = null; }   /* started from the Terminal (capture start): it keeps running until capture stop or its limit */   /* hunt 19 H6-1: the button says Stopping... and waits until it has */
            if (minePage != null) minePage.Visible = tab == "mine";
            PillButton tabWas = null, tabIs = null; foreach (Control c in subTabs.Controls) { var tb = (PillButton)c; bool on = (string)c.Tag == TabOf(tab); if (tb.Selected) tabWas = tb; if (on) tabIs = tb; tb.Selected = on; } ((TabRow)subTabs).Slide(sameSec ? tabWas : null, tabIs); BackShow(); if (tab == "overview") HomeRun(); AgainShow();
        }
        // 25 Dec (Adeeb: "the first tab called summary"): the sections with several pages open on their Summary (FullView.Plain.cs)
        // sections: id, name, then its pages in order (the first is where the section opens the first time)
        // 1.1.5: Home merges Overview, Monitor and Investigate (PLAN 11.11); Network story, Security and Check a destination
        // sit under More by default (FullView.Nav) - the order and what is on the bar are the user's
        static readonly string[][] Secs = {
            // 28 Nov (Adeeb: "I couldn't find the hardware section"): grouped by what people look for - Home, Check, My PC,
            // History, Learn - with the Toolbox and the view pages (Gamer, Streaming, Markets, Sports, Outlook) still their own
            // entries: two ways in. Every page is still here; only where it lives changed.
            new[] { "home", "Home", "overview", "guide" },
            new[] { "check", "My Internet", "sumnet", "mynet", "break", "outages", "dest" },   /* 13 Dec (Adeeb): Network story moved here from History */   /* 5 Dec (Adeeb): Internet traffic, Where's the break?, World outages, Check a destination */   /* 5 Dec (Adeeb, the My Internet blueprint): the section is My Internet - who this PC talks to, the world's outages, then one destination */
            new[] { "pc", "My PC", "sumpc", "care", "storage", "hw", "procs", "link" },   /* 21 Dec (Adeeb: "build all"): GPU and Hardware */
            new[] { "myapps", "My Apps", "sumapps", "apps", "passport", "startup" },   /* 21 Dec (Adeeb): My apps moved here; Passport and Start-up are new */
            new[] { "sec", "My Security", "sumsec", "security", "conn", "privacy", "world" },   /* 21 Dec (Adeeb: "build all"): the old Security page is the Checkup, Connections moved here; Overview, Privacy and World are new */
            new[] { "machines", "My Machines", "machines", "mcompare", "mdetail" },   /* 30 Dec (Adeeb): your own computers in one place - in the bar only once it's switched on (Cfg.NavOff) */
            new[] { "toolbox", "Toolbox", "toolbox" },
            new[] { "shell", "Terminal", "shell" },   /* 28 Nov (Adeeb): the Terminal is its own entry, not inside Check */
            new[] { "lab", "Lab", "lab" },   /* 29 Nov (Adeeb: "make lab outside as Lab"): the Network Lab is its own entry, not inside Learn */
            new[] { "gamer", "Gaming", "sumgamer", "gamer" },
            new[] { "outlook", "Outlook", "outlook" },
            new[] { "stream", "Streaming", "sumstream", "strcheck", "stream", "sports" },   /* 25 Dec (Adeeb: "sports and stream could be one") */
            new[] { "trade", "Trading", "sumtrade", "trline", "trade", "trsave" },
            new[] { "ai", "AI & Agents", "sumai", "ai" },   /* 22 Dec (Adeeb): in its own view and in Everything, agents or not */
            new[] { "time", "History", "sumtime", "changes", "replay", "doctor" },   /* 13 Dec (Adeeb): What's happened first - everything of the last 7 days */
            new[] { "learn", "Learn", "learn", "windows" } };
        void ApplyMode()
        {
            if (tabs == null || navStrip == null) return;
            BuildNavBar();   /* the row's words again (a language switch comes through here) */
        }
        void SetModeTo(string m)
        {
            Cfg.Mode = m; Cfg.Save(); ApplyMode();
            if (overviewCanvas != null) overviewCanvas.Invalidate();
        }
        // 26 Dec (Adeeb: "see where we can simplify"): pages that show more of another page have no tab of their own. They open from that
        // page and lead back to it: page, the page it belongs to
        internal static readonly Dictionary<string, string> Under = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "gpu", "hw" }, { "health", "care" }, { "live", "conn" }, { "secview", "security" }, { "travel", "dest" }, { "trsave", "sumtrade" } };
        internal static string TabOf(string page) { string p; return Under.TryGetValue(page, out p) ? p : page; }
        static string SecOf(string page) { page = TabOf(page); foreach (var sc in Secs) for (int i = 2; i < sc.Length; i++) if (sc[i] == page) return sc[0]; return ""; }
        internal static IEnumerable<KeyValuePair<string, string[]>> PageNames() { return tabNames; }   /* Ask pilot: the pages, as MindBot's app map */
        static readonly Dictionary<string, string[]> tabNames = new Dictionary<string, string[]> {
            { "overview", new[] { "Today", "Today" } }, { "sumnet", new[] { "Summary", "Summary" } }, { "sumpc", new[] { "Summary", "Summary" } }, { "sumapps", new[] { "Summary", "Summary" } }, { "sumsec", new[] { "Summary", "Summary" } }, { "sumtime", new[] { "Summary", "Summary" } }, { "sumgamer", new[] { "Summary", "Summary" } }, { "sumstream", new[] { "Summary", "Summary" } }, { "sumtrade", new[] { "Summary", "Summary" } }, { "sumai", new[] { "Summary", "Summary" } },
            { "conn", new[] { "Connections", "Connections" } }, { "link", new[] { "Your Wi-Fi", "Wi-Fi" } }, { "procs", new[] { "What's running", "Running" } }, { "live", new[] { "Live capture", "Live" } },
            { "guide", new[] { "What's wrong?", "Problem" } }, { "dest", new[] { "Check a destination", "Destination" } }, { "outages", new[] { "World outages", "Outages" } }, { "mynet", new[] { "Internet traffic", "Traffic" } }, { "break", new[] { "Where's the break?", "Break" } }, { "health", new[] { "More checks", "More checks" } }, { "gpu", new[] { "Graphics card", "Graphics card" } }, { "hw", new[] { "Hardware", "Hardware" } },
            { "shell", new[] { "Terminal", "Shell" } }, { "lab", new[] { "Network Lab", "Lab" } }, { "doctor", new[] { "Network Doctor", "Doctor" } }, { "care", new[] { "Health", "Health" } }, { "storage", new[] { "My storage", "Storage" } }, { "apps", new[] { "All apps", "All apps" } }, { "passport", new[] { "Passport", "Passport" } }, { "flows", new[] { "Flow", "Flow" } }, { "startup", new[] { "Start-up", "Start-up" } }, { "toolbox", new[] { "Toolbox", "Toolbox" } }, { "gamer", new[] { "Your games", "Games" } }, { "stream", new[] { "Your streams", "Streams" } }, { "strcheck", new[] { "Stream check", "Check" } }, { "sports", new[] { "Scores", "Scores" } }, { "trade", new[] { "Prices", "Prices" } }, { "trsave", new[] { "Money", "Money" } }, { "trline", new[] { "Your line", "Line" } }, { "outlook", new[] { "Outlook", "Outlook" } }, { "security", new[] { "Checkup", "Checkup" } }, { "secview", new[] { "What changed", "What changed" } }, { "privacy", new[] { "Privacy", "Privacy" } }, { "world", new[] { "World", "World" } },
            { "travel", new[] { "Packet journey", "Packet journey" } },
            { "replay", new[] { "Replay", "Replay" } }, { "changes", new[] { "What's happened", "Happened" } },
            { "ai", new[] { "Agents", "Agents" } }, { "machines", new[] { "Summary", "Summary" } }, { "mcompare", new[] { "Compare", "Compare" } }, { "mdetail", new[] { "Details", "Details" } },
            { "learn", new[] { "Lessons", "Lessons" } }, { "windows", new[] { "Inside Windows", "Windows" } }, { "phone", new[] { "Your phone", "Phone" } } };
        // Streaming & sports: a half the view hides has no tab
        static bool PageOn(string page) { return page == "stream" ? !Cfg.Off("stream") : page == "sports" ? !Cfg.Off("sports") : page != "trsave";   /* Money opens from the Summary and has no tab of its own */ }
        void BuildSubTabs(string sec)
        {
            subTabs.SuspendLayout();
            subTabs.Controls.Clear();   /* the buttons are kept per section (made once), so switching sections creates no new windows */
            List<Control> btns;
            if (!subBtns.TryGetValue(sec, out btns))
            {
                btns = new List<Control>(); subBtns[sec] = btns;
                var def = Secs.FirstOrDefault(x => x[0] == sec);
                if (def != null && def.Length > 3)
                    for (int i = 2; i < def.Length; i++)
                    {
                        var b = new PillButton(tabNames[def[i]][shortTabs ? 1 : 0], PillButton.K.Tab) { Tag = def[i], Margin = new Padding(0, 0, Sc(4), 0) };   /* underlined tabs, as the mockups */
                        b.Click += delegate(object s, EventArgs e) { tab = (string)((Control)s).Tag; ShowTab(); };
                        b.Resize += delegate(object s, EventArgs e) { if (((Control)s).Parent == subTabs) SizeSubTabs(); };   /* a badge or a short name changes its width: the rows may change */
                        btns.Add(b);
                    }
            }
            btns = btns.Where(b => PageOn((string)b.Tag)).ToList(); subTabs.Controls.AddRange(btns.ToArray());
            foreach (var c in btns) { string[] n; if (tabNames.TryGetValue((string)c.Tag, out n)) c.Text = n[shortTabs ? 1 : 0]; }
            OwnTabs();
            var pad = new Padding(subTabs.Padding.Left, subTabs.Padding.Top, AgainRoom(), 0); if (subTabs.Padding != pad) subTabs.Padding = pad;   /* Check again in this language */
            longNeed = 0; subTabs.ResumeLayout(); UpdateBadges(); SizeSubTabs();
            subTabs.Invalidate(true);   /* V01: the strip and every tab repaint after a swap - left alone, the last section's tab edges stayed as square lines */
        }
        bool shortTabs;
        // 2 Dec (Windows test, Bengali: an empty band under My PC's tabs): the tab row is exactly as tall as the rows its tabs use -
        // worked out here from their widths, as the row lays them out (the row's own wrap measure left two rows' height after the
        // names got shorter); one row never below the designed 48 px
        void SizeSubTabs()
        {
            if (subTabs == null || subTabs.ClientSize.Width <= 0 || subTabs.Controls.Count == 0) return;
            var items = subTabs.Controls.Cast<Control>().Select(c => new Size(c.Width + c.Margin.Horizontal, c.Height + c.Margin.Vertical)).ToList();
            int h = Math.Max(Sc(48), FlowHeight(subTabs.ClientSize.Width - subTabs.Padding.Horizontal, items) + subTabs.Padding.Vertical);
            if (Math.Abs(subTabs.Height - h) > 1) subTabs.Height = h;
        }
        // the height a left-to-right wrapping row of these items takes in this width (an item that doesn't fit starts a new row)
        internal static int FlowHeight(int width, IList<Size> items)
        {
            int x = 0, rowH = 0, total = 0;
            foreach (var it in items)
            {
                if (x > 0 && x + it.Width > width) { total += rowH; x = 0; rowH = 0; }
                x += it.Width; rowH = Math.Max(rowH, it.Height);
            }
            return total + rowH;
        }
        void FitTabs()
        {
            if (subTabs.Controls.Count == 0 || fitting) return;
            // 21 Dec: the full names come back only when the row is as wide as they were measured to need. A name set here resizes its tab
            // and the row, which asks again: once is enough (the names flipped twice, and a row that was never shown had no end to it)
            fitting = true;
            try
            {
                int w = subTabs.ClientSize.Width;
                if (shortTabs && w >= longNeed) NameTabs(false);
                if (!shortTabs) { int need = subTabs.Controls.Cast<Control>().Sum(c => c.Width + c.Margin.Horizontal) + subTabs.Padding.Horizontal; if (need > w) { longNeed = need; NameTabs(true); } }
            }
            finally { fitting = false; }
        }
        bool fitting; int longNeed;   /* the width the full names needed when they didn't fit; 0 = not known for these tabs */
        void NameTabs(bool brief)
        {
            shortTabs = brief;
            foreach (Control c in subTabs.Controls) { string[] n; if (tabNames.TryGetValue((string)c.Tag, out n)) c.Text = n[brief ? 1 : 0]; }
        }
        // the self-test: the row made one pixel narrower at a time and wider again; "" = the names never cross the edge, and come back
        internal string TestTabFit()
        {
            int changes = 0; EventHandler count = delegate { changes++; }; var first = subTabs.Controls.Count > 0 ? subTabs.Controls[0] : null; if (first == null) return "no tabs";
            var last = subTabs.Controls[subTabs.Controls.Count - 1]; last.TextChanged += count;
            try
            {
                int full = Width;
                foreach (int step in new[] { -4, 4 })
                {
                    changes = 0; for (int i = 0; i < 150; i++) { Width += step; int need = subTabs.Controls.Cast<Control>().Sum(c => c.Width + c.Margin.Horizontal) + subTabs.Padding.Horizontal; if (!shortTabs && need > subTabs.ClientSize.Width) return "full names in a row too narrow at " + Width; }
                    if (changes > 2) return "the names flipped " + changes + " times";
                }
                Width = full; return "";
            }
            finally { last.TextChanged -= count; }
        }
        void StyleChips()
        {
            foreach (Control c in chips.Controls) { var b = c as PillButton; if (b != null && b != idle) b.Selected = (string)b.Tag == list.Filter; }
        }

        RectangleF verdictRect; string headNumKey = ""; string headKey = "", pathKey = "", sideKey = "", sideShape = "", sideH = "", sideP = "", sideT = "", footKey = "", outIssueKey = "", guideFitKey = "";
        internal static readonly Regex NumRx = new Regex(@"[\d.,]+", RegexOptions.Compiled);   /* live numbers left out of a redraw key */
        string gamerVer = "";
        void OnTimer()
        {
            UiActivity.Doing = "timer on " + tab; var tsw = Stopwatch.StartNew(); var cm = Cost.Start(); try { OnTimer2(); } finally { Cost.Stop("window.tick", cm); if (tsw.ElapsedMilliseconds > 60) Program.Log("slow tick: " + tab + " " + tsw.ElapsedMilliseconds + " ms"); }
        }
        // after a reading lands: the needle rests where the connection is now; every 5 minutes it breathes once
        int logoLv = -9;
        void LogoTick()
        {
            if (header == null || snap == null) return;
            if (snap.Level != logoLv) { logoLv = snap.Level; LogoRedraw(); }
            // 23 Nov (motion review): no 5-minute "breath" - a loop on a window that stays open is decoration; the needle still moves to the new level
        }
        // a health row's history as one short key: its length and a hash over every sample its line plots (QA-100: the first, last,
        // low and high alone missed two samples changing places)
        internal static string HistKey(double[] h)
        {
            if (h.Length == 0) return "";
            ulong k = 14695981039346656037UL; foreach (var z in h) unchecked { k = (k ^ (double.IsNaN(z) ? 1UL : (ulong)BitConverter.DoubleToInt64Bits(z))) * 1099511628211UL; k ^= k >> 32; }
            return h.Length.ToString(CultureInfo.InvariantCulture) + ":" + k.ToString("x", CultureInfo.InvariantCulture);
        }
        int outLanded;
        internal static string PathKey(Snap s, int toolVer, int care)
        {
            string lan = s.PathLabel.Length > 1 ? s.PathLabel[1] : "";
            bool hidden = s.PathMain.Length > 1 && (s.PathMain[1] ?? "").IndexOf("hidden", StringComparison.OrdinalIgnoreCase) >= 0;
            return toolVer + "|" + care + "|" + s.LinkWait + "|" + s.Hint + "|" + string.Join(",", s.Path) + "|" + lan + "|" + hidden + "|" + s.Waiting;
        }
        // memory hunt 13 Dec: a window left open under others kept the whole app on its fast pace (pings every 2-5 s, the process
        // list every 2-4 s); every 2 s it looks whether it's in front or at least partly in sight, and the monitor paces by that
        int viewLook;
        void ViewSightTick()
        {
            if (++viewLook % 4 != 0) return;
            // hunt 19 H3-2: minimised, hidden or on another virtual desktop (cloaked) is out of sight too
            bool seen = Form.ActiveForm == this && WindowState != FormWindowState.Minimized;
            if (!seen && (!Visible || WindowState == FormWindowState.Minimized)) seen = false;
            else if (!seen) try { int cl; seen = !(Native.DwmGetWindowAttribute(Handle, 14, out cl, 4) == 0 && cl != 0) && !CoveredWhole(Handle, RectangleToScreen(ClientRectangle)); } catch (Exception e) { if (e is OutOfMemoryException) throw; seen = true; }
            bool back = seen && !M.ViewActive; M.ViewActive = seen; if (back) M.Nudge();   /* in sight again: fresh numbers now, not after a slow sleep */
        }
        // the windows above this one hold all of it between them (hunt 19 H3-2: two half-screen windows cover it too) - the windows
        // come in z-order, top first: reaching this one ends the walk
        static bool CoveredWhole(IntPtr me, Rectangle mine)
        {
            bool covered = false; var open = new List<Rectangle> { mine };
            Native.EnumWindows(delegate(IntPtr hw, IntPtr l)
            {
                if (hw == me) return false;
                if (!Native.IsWindowVisible(hw) || Native.IsIconic(hw)) return true;
                int ex = Native.GetWindowLong(hw, -20); if ((ex & 0x80) != 0 || ((ex & 0x20) != 0 && (ex & 0x80000) != 0)) return true;   /* tool windows, click-through overlays */
                int cl; if (Native.DwmGetWindowAttribute(hw, 14, out cl, 4) == 0 && cl != 0) return true;   /* cloaked: not really there */
                Native.RECT r; if (!Native.GetWindowRect(hw, out r)) return true;
                open = Uncovered(open, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
                if (open.Count == 0) { covered = true; return false; }
                if (open.Count > 64) return false;   /* in pieces: called seen */
                return true;
            }, IntPtr.Zero);
            return covered;
        }
        // what's left of each rectangle once one window is over it
        string meterKey = "", connKey = "";
        internal static List<Rectangle> Uncovered(List<Rectangle> open, Rectangle w)
        {
            var outp = new List<Rectangle>();
            foreach (var r in open)
            {
                var x = Rectangle.Intersect(r, w); if (x.IsEmpty) { outp.Add(r); continue; }
                if (x.Top > r.Top) outp.Add(Rectangle.FromLTRB(r.Left, r.Top, r.Right, x.Top));
                if (x.Bottom < r.Bottom) outp.Add(Rectangle.FromLTRB(r.Left, x.Bottom, r.Right, r.Bottom));
                if (x.Left > r.Left) outp.Add(Rectangle.FromLTRB(r.Left, x.Top, x.Left, x.Bottom));
                if (x.Right < r.Right) outp.Add(Rectangle.FromLTRB(x.Right, x.Top, r.Right, x.Bottom));
            }
            return outp;
        }
        void OnTimer2()
        {
            ViewSightTick();
            MyNetTick();   /* My Internet: a new sample, or the country lists just arrived */
            StorageTick();   /* My storage: the walk's count, its line only */
            AppsTick();   /* My apps: which apps run, every 3 s, only while it is open */
            if (tab == "conn" && connStatus != null) { string ck = live.Running + "|" + sniffStatus + "|" + Program.LastCapture + "|" + M.dnsCacheLocked; if (ck != connKey) { connKey = ck; UpdateConnStatus(); } }   /* 19 Dec (H6-4): the status line follows capture and sniff state, not only new rows */
            if (Outages.Landed != outLanded) { outLanded = Outages.Landed; if (tab == "outages" && outCanvas != null) outCanvas.Invalidate(); else if (tab == "overview" && overviewCanvas != null) overviewCanvas.Invalidate(); }
            if (M.Version != lastVersion) { lastVersion = M.Version; snap = M.Latest; LogoTick(); string quipNow = Mood.Quip(snap), hk = snap.Level + "|" + NumRx.Replace(snap.Headline ?? "", "#") + "|" + snap.Flow + "|" + DateTime.Now.Hour + "|" + NumRx.Replace(quipNow, "#");   /* the mood line changes on its own (excuses, koans) */
                // redraw hunt 13 Dec: a new number in the verdict (CPU %, ms) redraws the verdict's strip only, a new verdict the path
                // strip; the header (logo and name) follows the level alone (LogoTick) - it was redrawn whole every second of a problem
                string hn = (snap.Headline ?? "") + "|" + quipNow;
                if (hk != headKey) { headKey = hk; headNumKey = hn; SayHost.Invalidate(); if (sideNav != null && sideNav.Visible && meterRect.Width > 0) sideNav.Invalidate(Rectangle.Round(meterRect)); }
                else if (hn != headNumKey) { headNumKey = hn; if (verdictRect.Width > 0) SayHost.Invalidate(Rectangle.Round(RectangleF.Inflate(verdictRect, 2, 2))); else SayHost.Invalidate(); }
                // 19 Dec (H6-3): the side bar's meter shows CPU and memory - redrawn (its rectangle only) when their whole numbers move
                string mk = (double.IsNaN(snap.Cpu) ? "-" : ((int)snap.Cpu).ToString(CultureInfo.InvariantCulture)) + "|" + (double.IsNaN(snap.Mem) ? "-" : ((int)snap.Mem).ToString(CultureInfo.InvariantCulture));
                if (mk != meterKey) { meterKey = mk; if (sideNav != null && sideNav.Visible && meterRect.Width > 0) sideNav.Invalidate(Rectangle.Round(meterRect)); }
                if (tab == "outages" && outCanvas != null) { int ilv; string ik = NumRx.Replace(LiveIssue(out ilv), "#") + ilv; if (ik != outIssueKey) { outIssueKey = ik; outCanvas.Invalidate(); } }   /* review r3: only on Outages, one compiled pattern */
                if (tab == "guide" && guideCanvas != null && guideRun == null && !ckShow) { string fk = FitsNow(); if (fk != guideFitKey) { guideFitKey = fk; guideCanvas.Invalidate(); } }   /* review r3: What's wrong? redraws when the ringed item changes, not on every headline */   /* review r2 (perf): Outages' "This PC" row follows the problem, not its live number - the map page was redrawn every second while the headline counted */   /* 2 Dec UX fix: the sidebar meter and Outages' "This PC" row follow the verdict */
                // the path strip and the side panel repaint only when what they print changed
                // 2 Dec (Home idle CPU): only what the strip prints - its levels, the link's name and "hidden by Windows". The live
                // numbers in PathMain / PathSub (CPU %, router ms) changed every second and redrew the whole strip on every page
                string pk = PathKey(snap, ToolMemory.Version, CareLvCached());
                if (pk != pathKey) { pathKey = pk; pathPanel.Invalidate(); if (sideNav != null && sideNav.Visible) sideNav.Invalidate(); }   /* the side bar carries the dots now */
                // the side panel: each card redraws alone when only its numbers moved; a new shape (rows, collapsed) redraws the panel
                string skH = string.Join("|", snap.Health.Select(h => h[1] + h[2])) + "|" + string.Join("|", snap.HealthHist.Select(HistKey)),
                       skP = Draw.Fmt(snap.Cpu, "0", "%") + snap.MemText + snap.DiskText + Draw.Fmt(snap.Down, "0.0", ""),
                       skT = string.Join(",", snap.TopMem.Take(6).Select(t => t.Name + Draw.MemStr(t.Mem))) + "|" + string.Join(",", snap.TopCpu.Take(6).Select(t => t.Name + t.Cpu.ToString("0.0", CultureInfo.InvariantCulture))),
                       skL = Cfg.SideOpen + "|" + snap.Health.Count + "|" + Math.Min(6, Math.Max(snap.TopMem.Count, snap.TopCpu.Count)) + "|" + side.ClientSize;
                if (skL != sideShape || !Cfg.SideOpen) { if (skL != sideShape || skH + skP + skT != sideKey) { sideShape = skL; sideKey = skH + skP + skT; sideH = skH; sideP = skP; sideT = skT; side.Invalidate(); } }
                else
                {
                    var due = new List<string>();
                    if (skH != sideH) due.Add("side.health"); if (skP != sideP) due.Add("side.pc"); if (skT != sideT) due.Add("side.top");
                    sideH = skH; sideP = skP; sideT = skT; sideKey = skH + skP + skT;
                    if (due.Count > 0 && !RedrawSpots(side, due.ToArray())) side.Invalidate();
                } SumTick(); MachinesTick(); if (tab == "changes") { var ne = M.Events.Recent(1); string ck = (ne.Count > 0 ? ne[0].T.Ticks + ne[0].Text : "") + "|" + DateTime.Now.Minute + "|" + Notes.Version; if (ck != changesKey) { changesKey = ck; changesCanvas.Invalidate(); } } if (tab == "overview") OverviewTick(); NowTick(); }   /* What changed: only when an event arrives (and once a minute for its "x min ago") */
            if (pointsFlashUntil != DateTime.MinValue) { SyncPointsBtn(); if (DateTime.Now > pointsFlashUntil) pointsFlashUntil = DateTime.MinValue; }
            if (LearnPending && !learnTimed && (DateTime.Now - learnAt).TotalSeconds >= 15) { learnTimed = true; learnInfo.Invalidate(); }   /* a topic being read: one repaint when the 15 s mark lands, not one a second */
            bool connsUsed = tab == "travel" || tab == "dest" || tab == "conn" || tab == "lab" || SecOf(tab) == "pc";   /* 28 Nov (perf): only these read the list (My PC's tab strip shows its count) - elsewhere the 10 s refresh (tables, DNS cache, a sort on this thread) was for nobody */
            if (connsUsed && (DateTime.UtcNow - lastConns).TotalSeconds >= (tab == "conn" || tab == "travel" || tab == "procs" && procSel != null ? 2 : 10)) RefreshConns(false);   /* What's running needs the table only for the program picked (release check: the busiest idle page) */   /* the full connection list only refreshes fast where it is shown */
            if (++footTick % 2 == 0 || selfMem == 0) { SelfStats();   /* v8: "0 MB" until the second tick - read at once */ string fk = selfCpu.ToString("0", CultureInfo.InvariantCulture) + "|" + (selfMem >> 22) + "|" + live.Running + (liveView != null ? liveView.TsharkMB.ToString(CultureInfo.InvariantCulture) : ""); if (fk != footKey) { footKey = fk; footer.Invalidate(); } }
            if ((destRunning || pinRunning) && footTick % 2 == 0 && tab == "dest") { string dk = DestKey(dest) + "#" + (pinResults == null ? "" : string.Join(";", pinResults.Select(DestKey))); if (dk != destKey) { destKey = dk; destCanvas.Invalidate(); } }   /* bug-hunt ML-145 + hunters17: once a second at most, and only when a step, a note or a card moved - not the whole page every tick */
            if (tbBusy && tab == "toolbox" && tbCanvas != null) { var rr = tbRun0; string tk = (rr == null ? "" : rr.Status + "|" + rr.Count) + "|" + HopsPrint(mtrHops) + "|" + HopsPrint(mtuHops);   /* 21 Nov: no more "every 2 s anyway" (the page flickered) - MTR's and MTU's hop tables are part of the key instead */ if (tk != tbBusyKey) { tbBusyKey = tk; tbCanvas.Invalidate(); } }   /* a running tool: repaint when its status or its chart moves, not twice a second regardless */
            StreamTick(); SportsTick(); AiTick(); MySecTick(); FlowUiTick(); GpuPagesTick(); TradeTick(); OutlookTick(); CareTick(); GamerHudTick(); KeptTick();
            if (tab == "gamer" && footTick % 2 == 0 && (GamePing.Me.Playing != null || Games.MonitoredCount() > 0)) { int sp; lock (GamePing.Me.Spikes) sp = GamePing.Me.Spikes.Count; var ss = GamePing.Me.Session; string gv = System.Threading.Interlocked.Read(ref GamePing.Ver).ToString(CultureInfo.InvariantCulture); string gk = GamePing.Me.Playing + "|" + sp + "|" + (ss != null && ss.Open ? ss.Rows.Count / 5 : -1) + "|" + DateTime.Now.Minute; if (gk != gamerKey) { gamerKey = gk; gamerVer = gv; gamerCanvas.Invalidate(); } else if (gv != gamerVer) { gamerVer = gv; if (!RedrawSpots(gamerCanvas, "gm.live")) gamerCanvas.Invalidate(); } }   /* a new sample only: just the cards and the map */   /* only when a new sample, a spike or the session moved (and once a minute for the "ago" times) */
            Online.Tick(); if (onlineChip != null) SyncOnlineChip();
            if (tab == "procs" && (DateTime.UtcNow - lastProcs).TotalSeconds >= 2) RefreshProcs();
            if (tab == "shell") ShStatusTick();
            { int bzMore; bool bzOn = Busy.Oldest(out bzMore) != null; if (bzOn || footBusy) footer.Invalidate(); footBusy = bzOn; }   /* the footer's "waiting on" note ticks, then clears */
            if (tab == "link") { RefreshLink(false); if (switchBusy) { int ss = (int)(DateTime.UtcNow - switchStart).TotalSeconds; if (ss != switchSecs) { switchSecs = ss; if (switchBtnRect.IsEmpty) linkCanvas.Invalidate(); else linkCanvas.Invalidate(switchBtnRect); } } else if (linkSnap == null && linkBusy && footTick % 2 == 0) { if (linkAskRect.IsEmpty) linkCanvas.Invalidate(); else linkCanvas.Invalidate(linkAskRect); } }   /* the first read ticks its seconds */
            if (tab == "changes") { changesSeen = DateTime.Now; Ledger.Seen(); }   /* 20 Dec: History opened - the tray mark and the Home line clear */
            if (footTick % 2 == 0) UpdateBadges();   /* hunters17 / 1.1.7 M6: badges once a second, not every 500 ms - they change slower than that */
            if (live.Running && ++liveTick % 2 == 0)
            {
                var map = list.PortToApp();
                double net = M.NetPing.Avg(10); double oneWay = double.IsNaN(net) ? 30 : net / 2;
                liveView = live.Snapshot(delegate(int port) { string a; return map.TryGetValue(port, out a) ? a : null; }, oneWay);
                liveCanvas.Invalidate();
            }
            else if (!live.Running && liveBtn.Text != L.T("Start live capture")) { liveBtn.Text = AdeeboMeter.L.T("Start live capture"); liveCanvas.Invalidate(); }
            if (liveByShell && !live.Running) liveByShell = false;   /* a Terminal capture ended by its limit */
        }

        // bug-hunt H-3: stopping tshark/dumpcap can wait several seconds (process tree, kills, joins) - never on the window's
        // thread. The button is disabled and says what's happening until the background step lands.
        // hang hunt 13 Dec: stopping a capture waits on tshark, dumpcap and the reader (up to ~7 s) - on its own thread, never the
        // window's (leaving the Live page or closing the window froze the window and the corner)
        void LiveOff(bool dispose)
        {
            var lc = live;
            if (!dispose && liveBtn != null) { liveBtn.Enabled = false; liveBtn.Text = AdeeboMeter.L.T("Stopping..."); }
            new System.Threading.Thread(() =>
            {
                try { if (dispose) lc.Dispose(); else lc.Stop(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("live stop: " + e.GetType().Name); }
                if (!dispose) try { if (!IsDisposed) BeginInvoke((Action)delegate { liveBtn.Enabled = true; liveBtn.Text = AdeeboMeter.L.T(live.Running ? "Stop live capture" : "Start live capture"); }); } catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; }
            }) { IsBackground = true, Name = "live stop" }.Start();
        }
        void ToggleLive()
        {
            if (!liveBtn.Enabled) return;
            bool stopping = live.Running; string iface; lock (M.L) iface = M.IfaceId;
            liveByShell = false;   /* the page owns it now: leaving the page stops it again */
            liveBtn.Enabled = false; liveBtn.Text = AdeeboMeter.L.T(stopping ? "Stopping..." : "Starting...");
            new System.Threading.Thread(() =>
            {
                bool started = false;
                try { if (stopping) live.Stop(); else started = live.Start(iface); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("live toggle: " + e.GetType().Name); }
                try
                {
                    if (!IsDisposed) BeginInvoke((Action)delegate
                    {
                        liveBtn.Enabled = true; liveBtn.Text = AdeeboMeter.L.T(live.Running ? L.T("Stop live capture") : L.T("Start live capture"));
                        if (started) liveView = null; liveCanvas.Invalidate();
                    });
                }
                catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; }
            }) { IsBackground = true, Name = "live-toggle" }.Start();
        }

        // Light / dark: recolour every control; the painted parts read the theme on their next paint.
        public void ApplyTheme()
        {
            SetTipKey(null); BackColor = Theme.Bg; Recolor(this); themedScroll.Clear(); foreach (var nb in navBmps.Values) nb.Dispose(); navBmps.Clear();   /* icons are cached per colour; a new theme starts fresh */
            ThemeScrollbars(this);   /* every scrollbar follows the new theme now (night mode included), not on the next page change */
            Kit.DarkTitle(Handle);   /* B3 ML-6: 20, then 19 for Windows 10 1809-1909 */
            Refresh();
        }
        string changesKey = "", tbBusyKey = "", travelKey = "";   /* repaint only on change (What changed, a running tool, the story's connection list) */
        static void Recolor(Control root)
        {
            foreach (Control c in root.Controls)
            {
                string tag = c.Tag as string;
                if (tag == "bg") c.BackColor = Theme.Bg;
                else if (tag == "tip") { c.BackColor = Theme.BlueSoft; c.ForeColor = Theme.Dark ? Theme.Ink : Theme.BlueDark; }
                else if (tag == "line") c.BackColor = Theme.Line;
                else if (c is TextBox) { c.BackColor = Theme.Card; c.ForeColor = Theme.Ink; }
                else if (c is Label) { c.BackColor = c.Parent is RoundBox ? Theme.Card : Theme.Page; c.ForeColor = Theme.Muted; }
                else if (c is CheckBox || c is RadioButton) { c.BackColor = Theme.Page; c.ForeColor = Theme.Ink; }   /* the Toolbox's safety tick must stay readable after a theme switch */
                else if (!(c is ScrollBar)) c.BackColor = c is RoundBox || c is ConnList ? Theme.Card : Theme.Page;
                Recolor(c); c.Invalidate();
            }
        }

        bool footBusy;
        void RefreshConns(bool force)
        {
            if (refreshing || IsDisposed) return;
            refreshing = true; lastConns = DateTime.UtcNow;
            bool names = force || (DateTime.UtcNow - lastNames).TotalSeconds > (tab == "conn" || tab == "travel" || tab == "procs" && procSel != null ? 15 : 60);   /* every 15 s where names are shown, every minute for the rest (Calls, Connections() users) */
            if (names) lastNames = DateTime.UtcNow;
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin("Listing connections"); try { 
                List<Conn> l = null;
                try { if (names && Cfg.IpNames) M.RefreshIpNames(); l = M.Connections(true); list.ReadFailed = false; } catch (Exception e) { list.ReadFailed = true; Program.Log("conns: " + e.Message); }
                try { if (!IsDisposed) BeginInvoke((Action)delegate { refreshing = false; if (l != null && !IsDisposed) { list.Merge(l); connSnap = l; if (tab == "dest" && (dest == null || dest == destKept || dest.Done)) { int hs = 0; foreach (var z in l) hs = unchecked(hs + (z.Key + z.State + z.Host).GetHashCode()); string tvk = l.Count + "|" + hs;   /* bug-hunt ML-139: an order-free sum - no join or sort of every connection */ if (tvk != travelKey) { travelKey = tvk; destCanvas.Invalidate(); } } } }); else refreshing = false; } catch { refreshing = false; }
            } finally { __bz.End(); } });
        }

        void UpdateConnStatus()
        {
            int syn = list.SynSent;
            string s = list.Shown + " shown · " + list.Established + " established" + (syn > 0 ? " · " + syn + Voice.P(" stuck knocking (SYN_SENT) - blocked or dead path?", " in SYN_SENT (blocked or dead path?)") : "");
            if (M.dnsCacheLocked && !live.Running) s += Voice.P("    |    Windows keeps its DNS cache admin-only here, so names show while Live capture runs", "    |    Host names: start Live capture (DNS cache is admin-only)");
            if (sniffStatus != "") s += "    |    " + sniffStatus;
            else if (!npcap) s += Voice.P("    |    Sniff needs Wireshark + Npcap - not on this PC.", "    |    Sniff needs Wireshark and Npcap.");
            bool keep = Program.LastCapture != "" && File.Exists(Program.LastCapture);
            if (keep) s += "    ·    Keep this capture (click)";
            if (connStatus.Text != s) { connStatus.Text = s; connStatus.Invalidate(); } connStatus.Cursor = keep ? Cursors.Hand : Cursors.Default;
        }
        // copies the newest capture to where you choose - the original is still deleted when AdeeboMeter exits
        void KeepCapture()
        {
            string f = Program.LastCapture; if (f == "" || !File.Exists(f)) return;
            using (var d = new SaveFileDialog { Title = L.T("Keep this capture"), Filter = "Wireshark capture (*.pcapng)|*.pcapng", FileName = Path.GetFileName(f), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), OverwritePrompt = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                // hang hunt 13 Dec: a capture can be 200 MB and the place a USB stick or a network folder - copied on a worker
                string to = d.FileName, saving = "Saving the capture..."; sniffStatus = saving; UpdateConnStatus();
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    // 19 Dec (H6-9): copied to a side file and moved in at the end - a quit mid-copy leaves no half capture under your name;
                    // and the finished copy only says so if nothing newer took the status line
                    string st, part = to + ".part"; try { File.Copy(f, part, true); Program.ReplaceFile(part, to); st = "Kept: " + to; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("keep capture: " + e.Message); st = "Couldn't keep it: " + e.Message; try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                    try { if (!IsDisposed) BeginInvoke((Action)delegate { if (sniffStatus == saving) { sniffStatus = st; UpdateConnStatus(); } }); } catch (InvalidOperationException) { }
                }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
            }
        }

        void SelfStats()
        {
            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    var now = DateTime.UtcNow; var t = p.TotalProcessorTime; double el = (now - lastCpuAt).TotalSeconds;
                    if (el > 0.2 && lastCpuT != TimeSpan.Zero) selfCpu = (t - lastCpuT).TotalSeconds / el / Environment.ProcessorCount * 100;
                    lastCpuT = t; lastCpuAt = now; long pb = Native.PrivateBytes(); selfMem = pb >= 0 ? pb : p.PrivateMemorySize64;   /* perf hunt M6: not the whole PC's process list every second */
                }
            }
            catch { }
        }

        public void ShowPage(string page) { tab = page; ShowTab(); }
        // every page the bar can open, for --soak (Live capture stays shut: it would start nothing, and its page is the same each time)
        internal static List<string> SoakPages() { return tabNames.Keys.Where(k => k != "live").ToList(); }
        void DropEarlyTip() { if (tipBar == null || TipDue(Cfg.SetupDone, Cfg.WelcomeStep, Cfg.SeenTip) || Cfg.SeenTip) return; var t = tipBar; tipBar = null; Controls.Remove(t); t.Dispose(); }
        void BuildTipBar()
        {
            tipBar = new Panel { Dock = DockStyle.Top, Height = Sc(46), BackColor = Theme.BlueSoft, Tag = "tip" };
            var msg = new Label { Text = Voice.P("Quick tip, boss: Esc, minimise, the X or Back to corner all take you back to the corner widget - I keep watching. Exit lives in the tray icon (right-click).",
                                                 L.T("Esc, minimise, the X or Back to corner return you to the corner widget, which keeps watching. To quit, right-click the tray icon and choose Exit.")),
                                  AutoSize = false, Dock = DockStyle.Fill, Font = Draw.fBody, ForeColor = Theme.Dark ? Theme.Ink : Theme.BlueDark, BackColor = Theme.BlueSoft, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Sc(20), 0, 0, 0), Tag = "tip" };
            var ok = new PillButton("Got it", PillButton.K.Chip) { Action = true, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            ok.Click += delegate { Cfg.SeenTip = true; Cfg.Save(); var t = tipBar; tipBar = null; Controls.Remove(t); t.Dispose(); };
            tipBar.Controls.Add(msg); tipBar.Controls.Add(ok); ok.BringToFront();
            tipBar.Resize += delegate { ok.Location = new Point(tipBar.Width - ok.Width - Sc(20), (tipBar.Height - ok.Height) / 2); msg.Padding = new Padding(Sc(20), 0, ok.Width + Sc(32), 0); };   /* 2 Dec UX fix: a narrow window wrapped the tip under "Got it" - the text stops before the button (it sits on the right in every language) */
            msg.Padding = new Padding(Sc(20), 0, ok.Width + Sc(32), 0); msg.AutoEllipsis = true;
            Controls.Add(tipBar);
            // review r3: the tip docks right under the header, beside the sidebar - sending the header to the back made it (and the tip)
            // run across the top above the sidebar for the rest of the session
            Controls.SetChildIndex(tipBar, Controls.GetChildIndex(header));
        }
        // the tool-run test (toolbox:<tool>:fillreal): the examples' documentation addresses (192.0.2.x, 198.51.100.x, 203.0.113.x)
        // never answer - this network's router stands in for them, so the tools measure something real
        void RealAddresses()
        {
            string gw; lock (M.L) gw = M.Gateway ?? ""; if (gw == "") return;
            foreach (var b in tbBoxes) if (b != null && !b.Box.UseSystemPasswordChar) { string v = b.Box.Text, nv = System.Text.RegularExpressions.Regex.Replace(v, @"\b(192\.0\.2|198\.51\.100|203\.0\.113)\.\d{1,3}\b", gw); if (nv != v) b.Box.Text = nv; }
        }
        public void Debug(string page, string tipK, string destIn)
        {
            string sub = null; int c = page.IndexOf(':'); if (c > 0) { sub = page.Substring(c + 1); page = page.Substring(0, c); }   /* toolbox:dev or toolbox:snmpif */
            // --view peek:toolbox writes what screen peek would send for that page to peek-test.jpg beside the exe
            if (page == "peek" && sub != null) { var jb = PeekPage(sub); if (jb != null) File.WriteAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "peek-test.jpg"), jb); page = sub; }
            // --view shot:gamer (website pictures) opens the page at 1280 x 860, waits 8 s for its numbers to come in, then writes
            // shot-gamer.png beside the exe (or in the portable folder) at full size. Add --dark for the dark theme.
            if (page == "shot" && sub != null)
            {
                string want = sub; page = sub; sub = null;
                int c2 = page.IndexOf(':'); if (c2 > 0) { sub = page.Substring(c2 + 1); page = page.Substring(0, c2); want = page + "-" + sub.Replace("/", "-"); }   /* shot:ai:hist - a page's own tab */
                if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                var size = new Size(Sc(1280), Sc(860)); if (Size != size) Size = size;
                var wait = new System.Windows.Forms.Timer { Interval = 8000 };
                wait.Tick += (o, e) =>
                {
                    wait.Stop(); wait.Dispose();
                    try { var pb = ShotPage(); string f = Path.Combine(Program.WriteDir, "shot-" + want + ".png"); File.WriteAllBytes(f, pb); Program.Log("shot: wrote " + f); }
                    catch (Exception x) { if (x is OutOfMemoryException) throw; Program.Log("shot: " + x.Message); }
                };
                wait.Start();
            }
            // --view tour[:tool] walks every Toolbox tool for a screen recording (FullView.DemoTour.cs)
            if (page == "tour") { DemoTour(sub); return; }
            // --view lang[:bn] opens the language card (with that tile under the mouse) - for screenshots
            if (page == "lang") { LangMenu(); if (sub != null) { langDebug = sub; langSheet.Invalidate(); } return; }
            if (page == "calc") { OpenNav("calc"); if (sub != null) OpenFromIndex(sub); return; }   /* --view calc, calc:subnet */
            var known = new HashSet<string>(tabNames.Keys) { "ai", "doctor", "overview", "toolbox", "gamer", "stream", "sports", "trade", "replay", "learn", "security", "travel", "dest", "procs", "health", "link", "changes", "outlook", "conn", "windows", "phone", "live", "guide", "settings", "about", "points", "shell", "lab", "secview", "privacy", "world", "passport", "startup" };
            if (!known.Contains(page)) { Program.Log("--view: no page called \"" + page + "\" - opening Home"); Text = "AdeeboMeter - no page \"" + page + "\""; page = "overview"; }   /* R2-196: a typo'd page name says so */
            tab = page; ShowTab();
            if (page == "security" && sub == "run") SecRun(null);
            if (page == "lab" && sub == "walk") WalkOpen();   /* --view lab:walk */
            // --view phone:qr shows a code; phone:ask shows the Allow question as a phone would raise it (screenshots of the page)
            if (page == "phone" && sub == "qr" && PhoneHub.Start != null) PhoneHub.Start();
            if (page == "phone" && sub == "ask") System.Threading.Tasks.Task.Factory.StartNew(() => PhoneHub.Ask("allow", "Test phone", L.T("wants to watch this PC and start checks for up to 30 minutes."), "nectar · moon · drum · blade"));
            if (page == "phone" && sub == "askold") { sub = "ask"; System.Threading.Tasks.Task.Factory.StartNew(() => PhoneHub.Ask("allow", "Test phone", L.T("wants to watch this PC and start checks for up to 30 minutes."), "")); }
            if (page == "settings" && sub != null) { if (sub.StartsWith("q=", StringComparison.Ordinal)) settingsSearch.Box.Text = sub.Substring(2); else { var hit = SetSections.FirstOrDefault(z => z.StartsWith(sub, StringComparison.OrdinalIgnoreCase)); if (hit != null) setSec = hit; } settingsCanvas.Invalidate(); }
            if (page == "guide" && sub != null && Investigate.All.Any(f => f.Id == sub)) StartGuide(sub, false);
            else if (page == "guide" && sub == "full") StartCheckup();   /* 28 Nov: Check my connection = the Full checkup, which isn't in Investigate.All */
            if (sub == "menu") { sub = null; TopMenu(); }   /* --view shot:health:menu */
            if (page == "toolbox" && sub != null && Questions.Any(z => "q-" + z[0] == sub)) { EnsureToolbox(); ShowQuestions(sub.Substring(2)); sub = null; }   /* --view toolbox:q-path */
            if (page == "toolbox" && sub != null) { EnsureToolbox(); bool runIt = sub.EndsWith(":run", StringComparison.Ordinal); if (runIt) sub = sub.Substring(0, sub.Length - 4); bool ex = sub.EndsWith(":ex", StringComparison.Ordinal), real = sub.EndsWith(":fillreal", StringComparison.Ordinal), fill = real || sub.EndsWith(":fill", StringComparison.Ordinal); if (ex) sub = sub.Substring(0, sub.Length - 3); if (fill) sub = sub.Substring(0, sub.Length - (real ? 9 : 5)); if (Sections.Any(z => z[0] == sub)) ShowSection(sub); else { OpenTool(sub); if (ex) ShowExample(); if (fill) FillExample(sub); if (real) RealAddresses(); if (runIt) StartTool(); } }   /* toolbox:pcsecure:run presses Run (the PC check list, screenshots); toolbox:ping:ex opens its Example (screenshots); toolbox:ping:fill puts the example's inputs in the boxes (the tool-run test presses Run) */
            if (page == "trade" && sub != null) { if (sub == "line") GoTab("trline"); else if (sub == "casual") GoTab("trsave"); else if (sub != "overview") MkGo(sub); }   /* trade:fx opens Prices at the currencies (links and screenshots) */
            if (page == "learn" && sub != null) { var ls = sub.Split('/'); GoTopic(ls[0]); LessonSync(); int at; if (ls.Length > 1 && int.TryParse(ls[1], out at)) { lessonStep = at; lessonMsg = 2; LessonShow(); } }   /* --view learn:dns/1: a lesson at its second step */
            if (page == "ai") AiOpenTab(sub);   /* ai:hist opens AI & Agents on History */
            if (page == "sports" && sub != null) { if (sub == "stream") GoTab("strcheck"); }
            if (destIn == "demo-story" && page == "dest")
            {
                // screenshot aid: a typical home route, with made-up router names
                Func<string, double, Tuple<string, double, int>> H = (ip, ms) => Tuple.Create(ip, ms, 0);
                var hops = new List<Tuple<string, double, int>> { H("192.168.0.1", 2), H("10.0.0.1", 4), H("24.156.1.1", 12), Tuple.Create((string)null, 0.0, 100), H("209.148.1.1", 14), H("129.250.2.1", 16), H("129.250.3.1", 88), H("140.82.114.4", 90) };
                var names = new Dictionary<string, string> { { "24.156.1.1", "8080-dgw01.ym.rogers.com" }, { "209.148.1.1", "3020-cgw01.tor.rogers.com" }, { "129.250.2.1", "ae-5.r20.tor01.ca.bb.gin.ntt.net" }, { "129.250.3.1", "ae-1.r24.iad02.us.bb.gin.ntt.net" }, { "140.82.114.4", "lb-140-82-114-4-iad.github.com" } };
                var r = new DestResult { Input = "github.com", Target = "github.com", Level = 0, Verdict = "github.com is happy to see you - 42 ms to first byte. If it feels slow, it isn't the network." };
                for (int i = 0; i < 8; i++) { r.Lv[i] = 0; r.Val[i] = new[] { "17 ms", "Wi-Fi", "90 ms · 0%", "91 ms", "TLS 1.3 · 180 ms", "200 · 42 ms", "1492", "8 hops" }[i]; }
                DestCheck.Story(r, IPAddress.Parse("140.82.114.4"), hops, 7, "192.168.0.50", false, 1492, "", 91, 0, 90, 443, names);
                r.Done = true; dest = r; destCanvas.Invalidate();
            }
            else if (destIn != null && page == "dest") { destBox.Box.Text = destIn; StartDest(); }
            if (page == "guide" && destIn != null) StartGuide(destIn, false);
            if (page == "travel" && destIn == "demo-journey")
            {
                // screenshot aid: a made-up game conversation on the packet journey, explained
                storyApp = "VALORANT-Win64-Shipping"; storyIp = "203.0.113.40"; storyPort = 7086; storyUdp = true; storyTarget = "203.0.113.40:7086";
                jFlow = new Journey.Flow { Remote = storyIp, RemotePort = 7086, LocalPort = 61000, Udp = true, App = storyApp };
                jSess = new Journey.Session(jFlow, Journey.Sample()); jKind = "realtime"; jPlay = 1.62; jPing = new[] { 31.0, 33, 30, 41, 32, 30, 55, 31, 30, 34 };
                jNotes = Journey.Explain(jFlow, jSess.Snapshot(), jKind, true); travelCanvas.Invalidate();
            }
            else if (page == "travel" && destIn != null) CheckSite(destIn);
            if (page == "toolbox" && destIn != null) { var parts = destIn.Split('|'); SelectTool(parts[0]); for (int i = 1; i < parts.Length && i - 1 < tbBoxes.Count; i++) if (tbBoxes[i - 1] != null) tbBoxes[i - 1].Box.Text = parts[i]; StartTool(); }
            if (page == "learn" && destIn != null) { learnSel = destIn.StartsWith("lab:", StringComparison.Ordinal) || destIn.StartsWith("game:", StringComparison.Ordinal) ? destIn : destIn == "home" ? "" : "topic:" + destIn; learnInfo.Invalidate(); learnList.Invalidate(); }
            if (page == "replay" && destIn != null) { double f; if (double.TryParse(destIn, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) ReplayAt(f); }
            if (page == "changes" && destIn == "today") { histDay = DateTime.Today; histData = History.Load(DateTime.Today); changesCanvas.Invalidate(); }
            if (page == "procs")
            {
                var t = new System.Windows.Forms.Timer { Interval = 2500 };
                t.Tick += delegate { t.Stop(); t.Dispose(); List<AppStat> l; lock (M.L) l = M.Apps; var a = l.FirstOrDefault(x => x.Name == "svchost") ?? l.FirstOrDefault(); if (a != null) SelectProc(a); };
                t.Start();
            }
            if (tipK != null) { var t2 = new System.Windows.Forms.Timer { Interval = 1200 }; t2.Tick += delegate { t2.Stop(); t2.Dispose(); Cursor.Position = new Point(Width / 2, Height / 3); tipKey = tipK; ShowTip(); }; t2.Start(); }
        }

        // Self-test: visit every page (incl. Settings), open an explanation and a hover card, then go back.
        // Leak hunt: visit just these pages (and optionally show a hover card) before closing.
        public void TestPages(string[] pages, bool withTip)
        {
            foreach (var t in pages) { tab = t; ShowTab(); Refresh(); Application.DoEvents(); }
            if (withTip) { SetTipKey("path.DNS"); ShowTip(); Application.DoEvents(); SetTipKey(null); }
            tab = "overview"; ShowTab();
        }
        static string P0(long v) { return v.ToString(CultureInfo.InvariantCulture).PadLeft(5); }
        public string Perf()
        {
            var sb = new StringBuilder(); var sw = new Stopwatch();
            var pages = new[] { "overview", "conn", "link", "procs", "live", "guide", "dest", "health", "toolbox", "travel", "replay", "changes", "learn", "windows", "settings", "about", "points" };
            var canvas = new Dictionary<string, Control> { { "overview", overviewCanvas }, { "conn", list }, { "link", linkCanvas }, { "procs", procList }, { "live", liveCanvas }, { "guide", guideCanvas }, { "dest", destCanvas }, { "health", healthCanvas }, { "toolbox", toolboxPage },
                { "travel", travelCanvas }, { "replay", replayCanvas }, { "changes", changesCanvas }, { "learn", learnList }, { "windows", insideList }, { "settings", settingsCanvas }, { "gamer", gamerCanvas }, { "ai", aiCanvas }, { "about", aboutCanvas }, { "points", pointsCanvas } };
            sb.AppendLine("window " + Width + "x" + Height);
            sb.AppendLine("page       first  again  (show+paint)  page-paint  scroll-step  tick   ms");
            var first = new Dictionary<string, long>();
            foreach (var t in pages) { sw.Restart(); tab = t; ShowTab(); Refresh(); Application.DoEvents(); first[t] = sw.ElapsedMilliseconds; for (int i = 0; i < 2; i++) { Thread.Sleep(150); Application.DoEvents(); } }
            // bug-hunt R2-019: the cold first paint is checked, not only recorded - --perf runs in a fresh process, so this is the
            // one place a cold Home (250-570 ms when the JIT warm-up went) can be caught. 1.5 s is far over normal.
            foreach (var kv in first) if (kv.Value > 1500) sb.AppendLine("SLOW FIRST PAINT: " + kv.Key + " " + kv.Value + " ms (over 1500)");
            foreach (var t in pages)
            {
                tab = "about"; ShowTab(); Refresh(); Application.DoEvents();
                sw.Restart(); tab = t; ShowTab(); long show = sw.ElapsedMilliseconds; Refresh(); long again = sw.ElapsedMilliseconds;
                Control c; if (!canvas.TryGetValue(t, out c) || c == null) { sb.AppendLine(t.PadRight(10) + P0(first[t]) + "  (no canvas to time)"); continue; }   /* AM-CG-307: a page without a timing entry is reported, never a crash */
                sw.Restart(); for (int i = 0; i < 5; i++) c.Refresh(); long pp = sw.ElapsedMilliseconds / 5;
                long scr = -1; var sc = c as ScrollableControl;
                if (sc != null && sc.AutoScroll && sc.AutoScrollMinSize.Height > sc.ClientSize.Height + 200)
                { sw.Restart(); for (int i = 1; i <= 5; i++) { sc.AutoScrollPosition = new Point(0, i * 60); sc.Update(); } scr = sw.ElapsedMilliseconds / 5; sc.AutoScrollPosition = Point.Empty; }
                sw.Restart(); for (int i = 0; i < 5; i++) { OnTimer2(); Application.DoEvents(); } long tick = sw.ElapsedMilliseconds / 5;
                Func<long, string> P = v => (v < 0 ? "-" : v.ToString(CultureInfo.InvariantCulture)).PadLeft(5);
                sb.AppendLine(t.PadRight(10) + P(first[t]) + "  " + P(again) + "  (" + P(show) + ")      " + P(pp) + "       " + P(scr) + "     " + P(tick));
            }
            // 23 Nov (Adeeb's PC): the window was closed during the run and this crashed on a disposed canvas - now it says so
            if (IsDisposed || overviewCanvas == null || overviewCanvas.IsDisposed) { sb.AppendLine("STOPPED: the window was closed during the run (Esc or Back to corner?) - the text timing was skipped. Leave the window alone while --perf runs."); return sb.ToString(); }
            // text: GDI+ (what the pages use now) vs GDI (TextRenderer), 300 lines each, on the real screen buffer
            using (var cg = overviewCanvas.CreateGraphics())
            using (var bg = BufferedGraphicsManager.Current.Allocate(cg, new Rectangle(0, 0, 900, 700)))
            {
                var g = bg.Graphics; Prep(g); var col = Theme.Ink;
                using (var br = new SolidBrush(col))
                {
                    sw.Restart(); for (int i = 0; i < 300; i++) Draw.Str(g, "Your router answers in 3 ms · line " + i, Draw.fBody, br, 10, (i % 30) * 20); long gp = sw.ElapsedMilliseconds;
                    sw.Restart(); for (int i = 0; i < 300; i++) TextRenderer.DrawText(g, "Your router answers in 3 ms · line " + i, Draw.fBody, new Point(10, (i % 30) * 20), col, TextFormatFlags.NoPrefix); long gd = sw.ElapsedMilliseconds;
                    sw.Restart(); for (int i = 0; i < 300; i++) Draw.Measure("Your router answers in 3 ms, wrapped at a width · line " + i, Draw.fBody, 300); long gm = sw.ElapsedMilliseconds;
                    sb.AppendLine("text x300: GDI+ " + gp + " ms   GDI " + gd + " ms   measure(new) " + gm + " ms");
                }
            }
            tab = "overview"; ShowTab();
            return sb.ToString();
        }
        public int TestWalk()
        {
            int n = 0;
            foreach (var t in WalkPages) { tab = t; ShowTab(); Refresh(); Application.DoEvents(); n++; }   /* R2-191: every page */
            List<AppStat> l; lock (M.L) l = M.Apps;
            if (l.Count > 0) { tab = "procs"; ShowTab(); SelectProc(l[0]); Thread.Sleep(50); Application.DoEvents(); procInfo.Refresh(); }
            SetTipKey("path.DNS"); ShowTip(); Application.DoEvents(); SetTipKey(null);
            n += TestGuides();
            tab = "overview"; ShowTab();
            return n;
        }
        internal static readonly string[] WalkPages = { "sumnet", "sumpc", "sumapps", "sumsec", "sumtime", "sumgamer", "sumstream", "sumtrade", "sumai", "strcheck", "trsave", "trline", "gpu", "hw", "flows", "mynet", "break", "outages", "care", "storage", "apps", "overview", "conn", "link", "procs", "live", "guide", "dest", "health", "toolbox", "travel", "replay", "changes", "learn", "windows", "settings", "about", "points", "gamer", "stream", "trade", "sports", "phone", "shell", "security", "outlook", "ai", "secview", "privacy", "world", "passport", "startup" };
        public int TestGuides()
        {
            int n = 0; foreach (var w in Investigate.All) { StartGuide(w.Id, true); Application.DoEvents(); n++; }
            ReplayAt(0.5); guideCanvas.Refresh(); replayCanvas.Refresh();
            return n;
        }

        public void StopCaptures() { live.Stop(); if (jSess != null) jSess.Stop(); JTimer(false); }
        TextBox ActiveTextBox()
        {
            Control c = ActiveControl; var cc = c as ContainerControl;
            while (cc != null && cc.ActiveControl != null) { c = cc.ActiveControl; cc = c as ContainerControl; }
            return c as TextBox;
        }
        // ---------- hover explanations and clickable painted areas
        void Begin(Control c)
        {
            List<KeyValuePair<RectangleF, string>> h; if (hints.TryGetValue(c, out h)) h.Clear(); else hints[c] = new List<KeyValuePair<RectangleF, string>>();
            List<KeyValuePair<RectangleF, Action>> a; if (acts.TryGetValue(c, out a)) a.Clear(); else acts[c] = new List<KeyValuePair<RectangleF, Action>>();
            /* QA-001: every button's name goes with its click area - the painter lists them all again. Only the ones Act named were taken
               out before; a page that added its own kept one more of each on every paint */
            { List<Tuple<string, Rectangle, Action>> mine; var db = c as DB; if (!spotOnly && db != null) { db.Acc.Clear(); if (actAcc.TryGetValue(c, out mine)) mine.Clear(); } }
            // and its live spots: a paint that no longer draws one (Streaming showing a record, a card gone) must not leave its painter
            // behind to draw the old card over the new page (perf hunt M1 - more spots paint themselves now)
            Areas.Begin(c, !spotOnly); if (!spotOnly) { List<KeyValuePair<RectangleF, Action>> hl; if (holds.TryGetValue(c, out hl)) hl.Clear(); }   /* 2 Jan 2027: where its buttons are, for hover and press */
            if (!spotOnly) { Dictionary<string, RectangleF> ls; if (liveSpots.TryGetValue(c, out ls)) ls.Clear(); Dictionary<string, KeyValuePair<Color, Action<Graphics>>> lp; if (spotPainters.TryGetValue(c, out lp)) lp.Clear(); }
        }
        // Live spots (21 Nov, "narrow the redraw everywhere"): a painter marks where a live number is drawn; when only that
        // number changed, only that spot is redrawn instead of the whole page. Rects are stored like Act's (client coords at
        // paint time); any scroll repaints the whole page anyway and records them again.
        readonly Dictionary<Control, Dictionary<string, RectangleF>> liveSpots = new Dictionary<Control, Dictionary<string, RectangleF>>();
        Control wireC; List<KeyValuePair<RectangleF, string>> wireL; int wireI = -1; string wireK; RectangleF wireB, wireR;   /* the last item the mouse was over (Wire) */
        void LiveSpot(Control c, string id, RectangleF r)
        {
            if (spotOnly) return;   /* a spot repainting itself: the page's records stay as the last full paint left them */
            var sp = ScrollOf(c); r.Offset(sp.X, sp.Y);
            Dictionary<string, RectangleF> d; if (!liveSpots.TryGetValue(c, out d)) liveSpots[c] = d = new Dictionary<string, RectangleF>(StringComparer.Ordinal);
            d[id] = r;
        }
        // a spot that can paint itself (motion review, 23 Nov): its painter draws it straight onto the canvas over its background,
        // so a live number no longer walks the whole page's drawing - a narrow Invalidate still ran every card's text layout
        readonly Dictionary<Control, Dictionary<string, KeyValuePair<Color, Action<Graphics>>>> spotPainters = new Dictionary<Control, Dictionary<string, KeyValuePair<Color, Action<Graphics>>>>();
        bool spotOnly;   /* true while a spot paints itself: Hint, Act and LiveSpot keep the full paint's records */
        void LiveSpot(Control c, string id, RectangleF r, Color bg, Action<Graphics> paint)
        {
            if (spotOnly) return;
            LiveSpot(c, id, r);
            Dictionary<string, KeyValuePair<Color, Action<Graphics>>> d; if (!spotPainters.TryGetValue(c, out d)) spotPainters[c] = d = new Dictionary<string, KeyValuePair<Color, Action<Graphics>>>(StringComparer.Ordinal);
            d[id] = new KeyValuePair<Color, Action<Graphics>>(bg, paint);
        }
        // a live card that paints itself (perf hunt M1, 29 Nov: Markets' broker card, Streaming's NOW STREAMING card, Gamer's cards
        // and map): r is the card and its shadow, never the gap under it (RedrawSpots adds 3 px, and the next thing starts there).
        // The painter draws the page's ground, then the card; one that came out another height (end) redraws the page instead.
        void LiveCard(DB c, string id, RectangleF r, float end, Func<Graphics, float> paint)
        {
            bool paper = c == tradeCanvas;
            LiveSpot(c, id, r, paper ? Paper.Bg : c.BackColor, gg => { if (paper) SpotGround(gg, c); if (Math.Abs(paint(gg) - end) > 0.5f) c.Invalidate(); });
        }
        // a spot's painter on a newspaper page (Markets): the paper under it first, as the page lays it - its fill, and on cream its
        // dots, from the canvas's own corner
        static void SpotGround(Graphics g, Control c)
        {
            var sp = ScrollOf(c); var st = g.Save(); g.TranslateTransform(-sp.X, -sp.Y);
            Paper.Ground(g, new RectangleF(0, 0, c.ClientSize.Width, c.ClientSize.Height)); g.Restore(st);
        }
        // paint one spot now, double-buffered, straight onto the canvas; false: not possible now (the caller invalidates instead)
        bool PaintSpotNow(Control c, Rectangle area, Color bg, Action<Graphics> paint)
        {
            if (c == null || c.IsDisposed || !c.IsHandleCreated || !c.Visible || spotOnly) return false;
            if (c.Focused && MarkOver(c, area)) return false;   /* the keyboard ring over this spot: the full paint draws it (a click no longer turns every spot into a full redraw) */
            area.Intersect(c.ClientRectangle); if (area.Width <= 0 || area.Height <= 0) return true;   /* scrolled out of sight: nothing to draw */
            try
            {
                using (var cg = c.CreateGraphics())
                using (var buf = BufferedGraphicsManager.Current.Allocate(cg, area))
                {
                    // Clear, not an anti-aliased fill: the fill left a half-pixel dark seam round the spot (24 Nov: a line down the left
                    // of Home's readings and along their top, the same thing the problem tiles once had)
                    var g = buf.Graphics; g.Clear(bg); Prep(g); g.SetClip(area);
                    var sp = ScrollOf(c); g.TranslateTransform(sp.X, sp.Y);
                    spotOnly = true; Areas.Begin(c, false); try { paint(g); } finally { spotOnly = false; Areas.End(); }
                    buf.Render();
                }
                var db = c as DB; if (db != null) { db.Paints++; db.PaintArea += (long)area.Width * area.Height; }   /* the sitting test counts these too */
                return true;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("spot paint " + c.Name + ": " + e.Message); return false; }
        }
        // the keyboard ring (drawn after the page paints, in client coordinates, 2 px out plus its stroke) touches this area
        static bool MarkOver(Control c, Rectangle area)
        {
            var db = c as DB; if (db == null || db.Mark == null) return false;
            RectangleF m; try { m = db.Mark(); } catch (Exception) { return true; }
            if (m.Width <= 0) return false;
            var r = Rectangle.Round(m); r.Inflate(6, 6); return r.IntersectsWith(area);
        }
        // redraw just these spots; false when one isn't known yet (the caller then redraws the page)
        bool RedrawSpots(Control c, params string[] ids)
        {
            Dictionary<string, RectangleF> d; if (c == null || !liveSpots.TryGetValue(c, out d)) return false;
            var rs = new List<KeyValuePair<string, Rectangle>>();
            foreach (var id in ids) { RectangleF r; if (!d.TryGetValue(id, out r)) return false; if (r.Width > 0 && r.Height > 0) rs.Add(new KeyValuePair<string, Rectangle>(id, Rectangle.Inflate(Rectangle.Round(r), 3, 3))); }
            Dictionary<string, KeyValuePair<Color, Action<Graphics>>> pd; spotPainters.TryGetValue(c, out pd);
            foreach (var kv in rs)
            {
                KeyValuePair<Color, Action<Graphics>> p;
                if (pd != null && pd.TryGetValue(kv.Key, out p) && PaintSpotNow(c, kv.Value, p.Key, p.Value)) continue;
                c.Invalidate(kv.Value);
            }
            return true;
        }
        // a painted rectangle on a scrolling canvas, in the canvas's own (client) coordinates
        static RectangleF OnScreen(Control c, RectangleF r) { var sp = ScrollOf(c); r.Offset(sp.X, sp.Y); return r; }
        // what a hop table shows, as one short string: the page redraws when a hop's numbers move, not on a clock
        static string HopsPrint(List<PathTools.Hop> l)
        {
            if (l == null) return ""; int h = 17;
            try { foreach (var x in l.ToArray()) unchecked { h = h * 31 + x.N; h = h * 31 + (x.Ip ?? "").GetHashCode(); h = h * 31 + (int)x.Rtt; h = h * 31 + x.Sent; h = h * 31 + x.Lost; h = h * 31 + x.Mtu; h = h * 31 + (x.Reached ? 1 : 0); } }
            catch (ArgumentException) { return "busy"; }   /* the tool thread was adding a hop just then: try again next tick */
            return l.Count + ":" + h;
        }
        DB connSum;
        void PaintConnSum(Graphics g)
        {
            float x = 24 * S, y = 12 * S, w = connSum.ClientSize.Width - 48 * S, h = connSum.ClientSize.Height - 18 * S;
            var apps = list.ByApp(); int total = apps.Sum(a => a.Value);
            Kit.Box(g, new RectangleF(x, y, w, h), 14 * S); x += 18 * S; w -= 36 * S; y += 12 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub))
            {
                string t = L.T("Apps online now"); var ts = g.MeasureString(t, Draw.fBodyB); Draw.Str(g, t, Draw.fBodyB, ink, x, y);
                Draw.Str(g, total + " " + L.T("connections from") + " " + apps.Count + " " + L.T("apps"), Draw.fSmall, sub, x + ts.Width + 8 * S, y);
                y += ts.Height + 8 * S;
                if (total == 0) return;
                // the five busiest apps by name, the rest as Other; each a segment of the bar and an entry under it
                var top = apps.Take(5).ToList(); int rest = total - top.Sum(a => a.Value);
                var segs = top.Select(a => Tuple.Create(a.Key, a.Value, ConnList.AppColor(a.Key))).ToList(); if (rest > 0) segs.Add(Tuple.Create(L.T("Other"), rest, Theme.Grey));
                float bx = x;
                // the widths are scaled to the card, so a few tiny segments can't push the last one past its edge
                var sws = segs.Select(sg => Math.Max(4 * S, w * sg.Item2 / total - 3 * S)).ToList(); float k = Math.Min(1f, (w - 3 * S * (segs.Count - 1)) / Math.Max(1f, sws.Sum()));
                for (int si = 0; si < segs.Count; si++) { float sw = sws[si] * k; Theme.Fill(g, new RectangleF(bx, y, sw, 8 * S), 4 * S, segs[si].Item3); bx += sw + 3 * S; }
                y += 16 * S; float lx = x;
                for (int si = 0; si < segs.Count; si++)
                {
                    var sg = segs[si]; string lt = sg.Item1, ln = sg.Item2.ToString(CultureInfo.CurrentCulture); var lsz = g.MeasureString(lt, Draw.fSmall); var nsz = g.MeasureString(ln, Draw.fSmall);
                    string more = "+" + (segs.Count - si) + " " + L.T("more"); float mw = si < segs.Count - 1 ? g.MeasureString(more, Draw.fSmall).Width + 8 * S : 0;
                    if (lx + 12 * S + lsz.Width + 4 * S + nsz.Width + mw > x + w) { Draw.Str(g, more, Draw.fSmall, sub, Math.Min(lx, x + w - g.MeasureString(more, Draw.fSmall).Width), y); break; }   /* never past the edge (review 24 Nov L-8) */   /* review L-1: say what didn't fit */
                    using (var cb = new SolidBrush(sg.Item3)) g.FillEllipse(cb, lx, y + 5 * S, 8 * S, 8 * S);
                    Draw.Str(g, lt, Draw.fSmall, sub, lx + 12 * S, y); Draw.Str(g, ln, Draw.fSmall, ink, lx + 12 * S + lsz.Width + 4 * S, y);   /* review L-1: a gap, not "chrome.exe12" */
                    lx += 12 * S + lsz.Width + 4 * S + nsz.Width + 16 * S;
                }
            }
        }
        static Point ScrollOf(Control c) { var sc = c as ScrollableControl; return sc != null && sc.AutoScroll ? sc.AutoScrollPosition : Point.Empty; }
        void Hint(Control c, RectangleF r, string key)
        {
            if (key == null || spotOnly) return; r = MirRect(c, r); var sp = ScrollOf(c); r.Offset(sp.X, sp.Y);   /* 21 Dec: mirrored with its page in Arabic (FullView.Mirror.cs) */
            List<KeyValuePair<RectangleF, string>> h; if (!hints.TryGetValue(c, out h)) hints[c] = h = new List<KeyValuePair<RectangleF, string>>();
            h.Add(new KeyValuePair<RectangleF, string>(r, key));
        }
        // label: the words a screen reader says for it (the visible text) - pages that only call Act get their Acc entries this way
        void Act(Control c, RectangleF r, Action a, string label = null)
        {
            if (spotOnly) return;
            r = MirRect(c, r);   /* 21 Dec: mirrored with its page in Arabic (FullView.Mirror.cs) */
            var sp = ScrollOf(c); r.Offset(sp.X, sp.Y);
            List<KeyValuePair<RectangleF, Action>> l; if (!acts.TryGetValue(c, out l)) acts[c] = l = new List<KeyValuePair<RectangleF, Action>>();
            l.Add(new KeyValuePair<RectangleF, Action>(r, a));
            var db = c as DB; if (string.IsNullOrEmpty(label) || db == null || Kit.BadRect(r)) return;
            var t = Tuple.Create(label.Trim(' ', '›', '▾', '+'), Rectangle.Round(r), a); db.Acc.Add(t);
            List<Tuple<string, Rectangle, Action>> mine; if (!actAcc.TryGetValue(c, out mine)) actAcc[c] = mine = new List<Tuple<string, Rectangle, Action>>(); mine.Add(t);
        }
        // a screen-reader entry from a page painted with its scroll applied: moved to where it is on screen, as Act does (review r2)
        void AccAt(DB c, Tuple<string, Rectangle, Action> t)
        {
            if (spotOnly) return;   /* a live spot repainting itself: the full paint's entries stay, none is added twice */
            var sp = ScrollOf(c); var r = Rectangle.Round(MirRect(c, t.Item2)); r.Offset(sp.X, sp.Y); if (!Kit.BadRect(r)) c.Acc.Add(Tuple.Create(t.Item1.Trim(' ', '›', '▾', '+'), r, t.Item3));
        }
        // a click area with its name for screen readers, for the ones that start or change something: the self-test's button sweep
        // presses what Act names, never these
        void ActNamed(Control c, RectangleF r, Action a, string name)
        {
            Act(c, r, a); var db = c as DB; if (db != null && !string.IsNullOrEmpty(name)) AccAt(db, Tuple.Create(name, Rectangle.Round(r), a));
        }
        readonly Dictionary<Control, List<Tuple<string, Rectangle, Action>>> actAcc = new Dictionary<Control, List<Tuple<string, Rectangle, Action>>>();   /* what Act put in a page's Acc: taken out again by its next full paint (Begin) */
        // self-test: 100 paints of a page leave each named button once (QA-001), on Home's own page too, a live spot adds none; the
        // quick checks and Look deeper's tiles are named (QA-003, QA-009, QA-010)
        internal List<string> AccTest()
        {
            var bad = new List<string>(); Action none = delegate { };
            using (var c = new DB { Width = 300, Height = 200 })
            {
                for (int i = 0; i < 100; i++)
                {
                    Begin(c); Act(c, new RectangleF(0, 0, 50, 20), none, "One"); ActNamed(c, new RectangleF(0, 30, 50, 20), none, "Two"); c.Acc.Add(Tuple.Create("Three", new Rectangle(0, 60, 50, 20), none));
                    spotOnly = true; try { Act(c, new RectangleF(0, 0, 50, 20), none, "One"); ActNamed(c, new RectangleF(0, 30, 50, 20), none, "Two"); } finally { spotOnly = false; }
                }
                if (string.Join(",", c.Acc.Select(a => a.Item1)) != "One,Two,Three") bad.Add("after 100 paints: " + c.Acc.Count + " named buttons, want 3");
                acts.Remove(c); hints.Remove(c); actAcc.Remove(c); Areas.Forget(c);
            }
            string diskWas = homeDisk;
            using (var bmp = new Bitmap(900, 700)) using (var g = Graphics.FromImage(bmp))
            {
                Prep(g); homeDisk = "Z: 93% full"; homeDiskAt = DateTime.UtcNow;
                try { for (int i = 0; i < 20; i++) { Begin(overviewCanvas); PaintHomeDisk(g, 0, 20, 800); PaintHomeAsk(g, 0, 80, 800); PaintMoreToggle(g, 0, 160, 800); } }
                finally { homeDisk = diskWas; }
                if (overviewCanvas.Acc.Count(a => a.Item1 == "Z: 93% full") != 1) bad.Add("the drive line is named " + overviewCanvas.Acc.Count(a => a.Item1 == "Z: 93% full") + " times");
                foreach (var q in new[] { homeWrong ? "What do you see?" : "Something feels wrong?", "Full checkup", Cfg.HomeMore ? "Fewer details" : "More details" }) if (overviewCanvas.Acc.Count(a => a.Item1 == L.T(q)) != 1) bad.Add(q + ": not named once");
                PaintDeeper(g); PaintDeeper(g);
                if (deeperCanvas.Acc.Count != Deeper.Length || Deeper.Any(d => deeperCanvas.Acc.Count(a => a.Item1 == L.T(d[1])) != 1)) bad.Add("Look deeper: " + deeperCanvas.Acc.Count + " named tiles of " + Deeper.Length);
            }
            if (PanelName("deeperCanvas") != Kit.Sent("LOOK DEEPER")) bad.Add("Look deeper's panel is called " + PanelName("deeperCanvas"));
            return bad;
        }
        // keyboard: the painted actions of a page in reading order; Tab walks them, Enter presses
        readonly Dictionary<Control, int> actFocus = new Dictionary<Control, int>();
        List<KeyValuePair<RectangleF, Action>> ActsInOrder(Control c)
        {
            List<KeyValuePair<RectangleF, Action>> l; if (!acts.TryGetValue(c, out l)) return new List<KeyValuePair<RectangleF, Action>>();
            return l.Where(kv => kv.Key.Width > 0 && kv.Key.Height > 0).OrderBy(kv => (int)(kv.Key.Top / (8 * S))).ThenBy(kv => kv.Key.Left).ToList();
        }
        // what a screen reader says for a marked button: its own name (R119 pages: it said "item 3 of 36"), then the explanation there
        string SpokenAt(DB db, RectangleF r, int i, int n)
        {
            List<KeyValuePair<RectangleF, string>> h; string say = "";
            if (hints.TryGetValue(db, out h)) { var c0 = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2); var hit = h.LastOrDefault(kv => kv.Key.Contains(c0)); if (hit.Value != null) { var e = TipEntry(hit.Value); if (e != null) say = e.Friendly ?? ""; } }
            var nm = db.Acc.LastOrDefault(a => a.Item2 == Rectangle.Round(r)); string name = nm != null ? nm.Item1 : "";
            return name == "" && say == "" ? "item " + (i + 1) + " of " + n : name == "" || say == "" || name == say ? (name != "" ? name : say) : name + ". " + say;
        }
        // where a press was, across an area (0..1): the mouse when it is on it, else null - Enter on the marked area has no place, and
        // the mouse left somewhere else on the screen isn't one (R119 pages: Enter on the packet strip jumped to where the mouse lay)
        static double? PressAcross(Control c, RectangleF area)
        {
            var pt = c.PointToClient(Cursor.Position); var sp = ScrollOf(c); float px = pt.X - sp.X, py = pt.Y - sp.Y;
            return area.Width > 0 && area.Contains(px, py) ? (double?)((px - area.X) / area.Width) : null;
        }
        void WireKeys(DB db)
        {
            if (DB.Hop == null) DB.Hop = (c, k) => { var f = c.FindForm() as FullView; return f != null && !f.IsDisposed && f.SpatialMove(c, k); };   /* the window the page is in - never an old, closed one */
            if (db.KeyNav) return;   /* lists with their own arrow keys */
            Func<RectangleF> mark = () => { int i; var l = ActsInOrder(db); return actFocus.TryGetValue(db, out i) && i >= 0 && i < l.Count ? l[i].Key : RectangleF.Empty; };
            db.Mark = mark;
            db.LostFocus += delegate { actFocus.Remove(db); };   /* a mark only after Tab is pressed - never on a click or at start */
            db.TabStep = forward =>
            {
                var l = ActsInOrder(db); int i; if (!actFocus.TryGetValue(db, out i)) i = -1;
                i += forward ? 1 : -1; if (l.Count == 0 || i < 0 || i >= l.Count) { actFocus.Remove(db); db.Invalidate(); return false; }
                actFocus[db] = i; var r = l[i].Key;
                if (db.AutoScroll && (r.Top < 0 || r.Bottom > db.ClientSize.Height)) { var sp = db.AutoScrollPosition; db.AutoScrollPosition = new Point(-sp.X, Math.Max(0, (int)(-sp.Y + r.Top - db.ClientSize.Height / 3))); }
                db.Announce(SpokenAt(db, r, i, l.Count));
                db.Invalidate(); return true;
            };
            db.ArrowStep = key =>
            {
                var l = ActsInOrder(db); if (l.Count == 0) return false; int i; bool had = actFocus.TryGetValue(db, out i) && i >= 0 && i < l.Count;
                int best = -1;
                if (!had)
                {   /* nothing marked yet: the first one on screen */
                    for (int k = 0; k < l.Count; k++) if (l[k].Key.Bottom > 0 && l[k].Key.Top < db.ClientSize.Height) { best = k; break; }
                    if (best < 0) best = 0;
                }
                else
                {
                    var cur = l[i].Key; float cx = cur.X + cur.Width / 2, cy = cur.Y + cur.Height / 2, bestScore = float.MaxValue;
                    for (int k = 0; k < l.Count; k++)
                    {
                        if (k == i) continue; var r = l[k].Key; float x = r.X + r.Width / 2, y = r.Y + r.Height / 2, dx = x - cx, dy = y - cy, along, across;
                        if (key == Keys.Right) { if (r.Left < cur.Right - 2 || dx <= 0) continue; along = dx; across = Math.Abs(dy); }
                        else if (key == Keys.Left) { if (r.Right > cur.Left + 2 || dx >= 0) continue; along = -dx; across = Math.Abs(dy); }
                        else if (key == Keys.Down) { if (r.Top < cur.Bottom - 2) continue; along = dy; across = Math.Abs(dx); }
                        else { if (r.Bottom > cur.Top + 2) continue; along = -dy; across = Math.Abs(dx); }
                        float score = along + across * 2.5f; if (score < bestScore) { bestScore = score; best = k; }
                    }
                    if (best < 0) return false;   /* nothing further that way on the page: DB.Hop moves to the control beside it */
                }
                actFocus[db] = best; var br = l[best].Key;
                if (db.AutoScroll && (br.Top < 0 || br.Bottom > db.ClientSize.Height)) { var sp = db.AutoScrollPosition; db.AutoScrollPosition = new Point(-sp.X, Math.Max(0, (int)(-sp.Y + br.Top - db.ClientSize.Height / 3))); }
                // the tip for the marked one, as if the mouse were there (a tool's card: what it does, you type, takes, sends)
                List<KeyValuePair<RectangleF, string>> hh; string hk = null;
                if (hints.TryGetValue(db, out hh)) { var c0 = new PointF(br.X + br.Width / 2, br.Y + br.Height / 2); var hit = hh.LastOrDefault(kv => kv.Key.Contains(c0)); if (hit.Value != null && TipEntry(hit.Value) != null) hk = hit.Value; }
                tipPoint = db.PointToScreen(new Point((int)br.Left, (int)br.Bottom - (int)(18 * S))); tipKey = null; SetTipKey(hk);
                db.Announce(SpokenAt(db, br, best, l.Count));   /* R119 pages: Tab said something, the arrows nothing */
                db.Invalidate(); return true;
            };
            db.MouseDown += delegate { tipPoint = null; if (actFocus.Remove(db)) db.Invalidate(); };   /* the mouse takes over from the keyboard */
            db.Press = () => { var r = mark(); if (r.Width <= 0) return; var l = ActsInOrder(db); int i; if (actFocus.TryGetValue(db, out i) && i < l.Count) { UiActivity.Doing = "key on " + db.Name + " (" + tab + ")"; string usedKeyTab = tab; Motion.Key(l[i].Value); PageUsed(usedKeyTab); } };
        }
        void Wire(Control c)
        {
            var dbc = c as DB; if (dbc != null) WireKeys(dbc); if (Kit.Touch == null) Kit.Touch = Areas.Tint;
            c.MouseMove += delegate(object s, MouseEventArgs e)
            {
                tipPoint = null;
                List<KeyValuePair<RectangleF, Action>> l; RectangleF over = RectangleF.Empty; if (acts.TryGetValue(c, out l)) for (int i = l.Count - 1; i >= 0; i--) if (l[i].Key.Contains(e.Location)) { over = l[i].Key; break; } bool click = over.Width > 0; Areas.Over(c, over); if (holdIn.Width > 0 && !holdIn.Contains(e.Location)) { holdIn = RectangleF.Empty; Areas.HoldEnd(true); }
                // 24 Nov (Adeeb: "the suggestions are distracting"): hovering an item only shows a small ? at its corner; the card
                // opens when the pointer rests on that ?, and has its own close button
                List<KeyValuePair<RectangleF, string>> h; string key = null; RectangleF badge = RectangleF.Empty;
                int hi = -1; if (hints.TryGetValue(c, out h)) for (int i = h.Count - 1; i >= 0; i--) if (h[i].Key.Contains(e.Location)) { hi = i; break; }
                // redraw hunt 13 Dec: the same item as the last move - its tip isn't looked up again (TipEntry builds an entry each time)
                if (hi >= 0 && c == wireC && h == wireL && hi == wireI && hi < h.Count && h[hi].Key == wireR) { key = wireK; badge = wireB; }   /* 19 Dec (H3-14): the same item, not only the same list slot - the list is refilled on every paint */
                else { if (hi >= 0 && TipEntry(h[hi].Value) != null) { key = h[hi].Value; badge = BadgeRect(h[hi].Key); } wireC = c; wireL = h; wireI = hi; wireK = key; wireB = badge; wireR = hi >= 0 ? h[hi].Key : RectangleF.Empty; }
                SetBadge(c, badge); badgeKey = key;
                bool onBadge = key != null && RectangleF.Inflate(badge, 3 * S, 3 * S).Contains(e.Location);
                if (onBadge) tipArea = c.RectangleToScreen(Rectangle.Round(badge));
                c.Cursor = onBadge ? Cursors.Help : click ? Cursors.Hand : Cursors.Default;
                SetTipKey(onBadge && key != null && !tipClosed.Contains(key) ? key : null);
            };
            c.MouseDown += delegate(object s, MouseEventArgs e)
            {
                Areas.Held = false; if (e.Button != MouseButtons.Left) return; List<KeyValuePair<RectangleF, Action>> l; if (!acts.TryGetValue(c, out l)) return;
                RectangleF r = RectangleF.Empty; for (int i = l.Count - 1; i >= 0; i--) if (l[i].Key.Contains(e.Location)) { r = l[i].Key; break; } if (r.Width <= 0) return; Areas.Press(c, r);
                List<KeyValuePair<RectangleF, Action>> hl; if (TouchPan.Finger() || !holds.TryGetValue(c, out hl)) return; foreach (var kv in hl) if (kv.Key.Contains(e.Location)) { holdIn = kv.Key; Areas.Hold(c, kv.Key, kv.Value); break; }
            };
            c.MouseUp += delegate { Areas.Lift(); if (holdIn.Width > 0) { holdIn = RectangleF.Empty; Areas.HoldEnd(true); } };
            c.MouseLeave += delegate { Areas.Over(c, RectangleF.Empty); if (!tip.Visible) SetTipKey(null); if (!tip.Visible) SetBadge(c, RectangleF.Empty); };
            c.Paint += delegate(object s, PaintEventArgs pe) { if (badgeOn == c && badgeAt.Width > 0) { pe.Graphics.ResetTransform(); DrawBadge(pe.Graphics, badgeAt); } };   /* an open card stays while the pointer moves onto it (the watch below closes it) */
            c.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return; Areas.Lift(); if (Areas.Held) { Areas.Held = false; return; }   /* held: it is done, or you changed your mind */
                // review 24 Nov (ML-9): a click on the ? is for the explanation - it opens the card (a closed one again) and
                // doesn't also press the tile or row underneath
                if (badgeOn == c && badgeKey != null && RectangleF.Inflate(badgeAt, 3 * S, 3 * S).Contains(e.Location)) { tipClosed.Remove(badgeKey); SetTipKey(null); SetTipKey(badgeKey); return; }
                List<KeyValuePair<RectangleF, Action>> l; if (!acts.TryGetValue(c, out l)) return;
                for (int i = l.Count - 1; i >= 0; i--) if (l[i].Key.Contains(e.Location)) { SetTipKey(null); UiActivity.Doing = "click on " + c.Name + " (" + tab + ")"; string usedTab = tab; Clip.Done = false; l[i].Value(); if (Clip.Done) Areas.Done(c, e.Location); PageUsed(usedTab); return; }   /* points: a page counts as used when something on it was really clicked */
                if (TouchPan.Finger()) TapHint(c, e.Location);   /* a tap on a graph's mark: the exact reading the mouse gets by pointing */
            };
            c.MouseWheel += delegate(object s, MouseEventArgs e) { SetTipKey(null); if (ModifierKeys == Keys.Control && e.Delta != 0) ZoomBy(e.Delta > 0 ? 1 : -1); };   /* Ctrl + wheel zooms */
            c.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right || IsPopup(c)) return;
                // hunters10 touch ML-1: a finger can't hover for the ?, so press-and-hold on a spot opens its explanation (the page menu stays on a mouse's right-click)
                if (TouchPan.Finger())
                {
                    if (TapHint(c, e.Location)) return;
                }
                PageMenu(c, e.Location);
            };
        }
        readonly Dictionary<Control, List<KeyValuePair<RectangleF, Action>>> holds = new Dictionary<Control, List<KeyValuePair<RectangleF, Action>>>(); RectangleF holdIn;
        // a button that can also be held: all the way does it without the question a click asks
        void HoldAct(Control c, RectangleF r, Action a) { if (spotOnly) return; r = MirRect(c, r); var sp = ScrollOf(c); r.Offset(sp.X, sp.Y); List<KeyValuePair<RectangleF, Action>> l; if (!holds.TryGetValue(c, out l)) holds[c] = l = new List<KeyValuePair<RectangleF, Action>>(); l.Add(new KeyValuePair<RectangleF, Action>(r, a)); }
        // the explanation (or a graph's reading) of what a finger is on
        bool TapHint(Control c, Point at)
        {
            List<KeyValuePair<RectangleF, string>> h; string hk = null;
            if (hints.TryGetValue(c, out h)) for (int i = h.Count - 1; i >= 0; i--) if (h[i].Key.Contains(at)) { hk = h[i].Value; break; }
            var en = hk != null ? TipEntry(hk) : null;
            if (en != null) { tipTimer.Stop(); tipKey = hk; tip.ShowAt(en, c.PointToScreen(at), this); tipOver = WindowFromPoint(Cursor.Position); tipPoint = null; tipArea = c.RectangleToScreen(Rectangle.Round(h.First(x => x.Value == hk).Key)); tipWatch = true; tipAway = 0; tipTimer.Interval = 400; tipTimer.Start(); return true; }
            return false;
        }
        UndoBar undoBar;
        void OfferUndo(string text, Action undo)
        {
            if (IsDisposed || !IsHandleCreated) return; if (undoBar == null) { undoBar = new UndoBar(); Controls.Add(undoBar); }
            var box = leftPane != null ? RectangleToClient(leftPane.RectangleToScreen(leftPane.ClientRectangle)) : ClientRectangle; undoBar.Say(text, undo, box.X + box.Width / 2, box.Bottom - Sc(18));
        }
        // the small ? that says "there's an explanation here": top-right corner of the hovered item, drawn after the page
        Control badgeOn; RectangleF badgeAt; string badgeKey; readonly HashSet<string> tipClosed = new HashSet<string>();
        RectangleF BadgeRect(RectangleF r) { float d = 18 * S; return new RectangleF(r.Right - d - 6 * S, r.Y + Math.Min(6 * S, Math.Max(0, (r.Height - d) / 2)), d, d); }
        void SetBadge(Control c, RectangleF r)
        {
            if (badgeOn == c && badgeAt == r) return;
            if (badgeOn != null && badgeAt.Width > 0 && !badgeOn.IsDisposed) badgeOn.Invalidate(Rectangle.Round(RectangleF.Inflate(badgeAt, 3, 3)));
            badgeOn = r.Width > 0 ? c : null; badgeAt = r;
            if (badgeOn != null) c.Invalidate(Rectangle.Round(RectangleF.Inflate(r, 3, 3)));
        }
        internal static void DrawBadge(Graphics g, RectangleF r)
        {
            var sm = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Card)) g.FillEllipse(b, r);
            using (var p = new Pen(Theme.Line, 1)) g.DrawEllipse(p, r);
            using (var t = new SolidBrush(Theme.Sub)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Draw.Str(g, "?", Draw.fSmall, t, r, sf);
            g.SmoothingMode = sm;
        }
        Point? tipPoint;   /* set when the keyboard marked something: the tip opens there, not at the mouse */
        void SetTipKey(string key)
        {
            if (key == tipKey) return;
            // 24 Nov (Adeeb: "it opens and closes within a second - looks like a bug"): a card opens only when the pointer rests on
            // the ? for 0.3 s, then stays while the pointer is on that spot or on the card, with a short grace when it slips off
            if (key == null && tip.Visible && tipWatch) return;   /* the watch decides, with its grace */
            tipKey = key; tipTimer.Stop();
            if (key == null) { if (tip.Visible) tip.Hide(); return; }
            tipTimer.Interval = tip.Visible ? 60 : 300; tipTimer.Start();   /* on the ? itself: a short rest is enough */
        }
        void ShowTip()
        {
            if (IsDisposed || tipKey == null || !Visible || WindowState == FormWindowState.Minimized) return;
            var e = TipEntry(tipKey); if (e == null) return;
            var at = tipPoint ?? Cursor.Position; tip.ShowAt(e, at, this); tipOver = tipPoint != null ? WindowFromPoint(Cursor.Position) : WindowFromPoint(at);
            tipWatch = true; tipAway = 0; tipTimer.Interval = 400; tipTimer.Start();   /* keep checking: a theme flip or a page change never fires MouseLeave */
        }
        // V02 (r1 visual pass): the "Day or night" card stayed over What's running and History - the pointer had left
        bool tipWatch; IntPtr tipOver;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        Rectangle tipArea; int tipAway;
        bool TipStillWanted()
        {
            var p = Cursor.Position;
            bool on = tipPoint != null ? WindowFromPoint(p) == tipOver : Rectangle.Inflate(tipArea, (int)(6 * S), (int)(6 * S)).Contains(p) || tip.Bounds.Contains(p);
            if (on) { tipAway = 0; return true; }
            return ++tipAway < 2;   /* ~0.8 s off it before it closes */
        }
        static Explain.Entry TipEntry(string key)
        {
            if (key.StartsWith("proc:", StringComparison.Ordinal)) return ProcEntry(key.Substring(5), null, null);
            if (key.StartsWith("hour:", StringComparison.Ordinal)) return HourEntry(key);
            if (key.StartsWith("say:", StringComparison.Ordinal)) return SayEntry(key.Substring(4));   /* a line cut to "…": its whole text (2 Dec) */
            var te = Explain.Term(key);
            if (te != null && key.StartsWith("tb.", StringComparison.Ordinal)) return ToolTip(key.Substring(3), te);
            return te;
        }
        internal static Explain.Entry SayEntry(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            return new Explain.Entry { Friendly = text, Cat = Explain.Other, Close = -1, Tag = "", What = "", How = "", Why = "", Without = "" };
        }
        static string CardKey(string title)
        {
            switch (title)
            {
                case "DNS": return "step.DNS";
                case "ROUTE": return "step.Route";
                case "TLS": case "TLS CERTIFICATE": return "step.TLS";
                case "HTTP": return "step.HTTP";
                case "PATH MTU": return "step.Path MTU";
                case "TCP": return "step.TCP";
                case "PATH (3 ROUNDS PER HOP)": return "step.Path";
                default: return "card." + title;
            }
        }
        // Process explanation: AdeeboMeter's guide first, then what the exe file says about itself.
        static Explain.Entry ProcEntry(string name, string[] facts, string path)
        {
            var e = Explain.Find(name) ?? Explain.Find(Monitor.RawOf(name));
            if (e != null) return e;
            string desc = facts != null ? facts[0] : "", comp = facts != null ? facts[1] : "", prod = facts != null ? facts[2] : "", where = facts != null ? facts[3] : "";
            return new Explain.Entry
            {
                Friendly = desc != "" ? desc : name, Cat = Explain.Other, Close = -1,
                Tag = comp != "" ? "Made by " + comp + "." : Voice.P("Not in my guide - here's what Windows knows.", "Not in AdeeboMeter's guide."),
                What = desc != "" ? "The file calls itself '" + desc + "'" + (prod != "" && prod != desc ? ", part of " + prod : "") + "." : facts == null ? "Open What's running and click it - I'll read what the file says about itself." : L.T("The file doesn't describe itself."),
                How = facts == null ? "" : Explain.WhereText(path == "" ? "" : where),
                Why = "AdeeboMeter's guide doesn't know this one by heart, so this is what the program file itself says.",
                Without = L.T("If it's an app you opened, closing it is safe. If you don't recognise it and it isn't in Program Files or the Windows folder, ask IT before touching it.")
            };
        }

        DateTime chgBadgeAt = DateTime.MinValue, chgBadgeSeen = DateTime.MinValue; string chgBadgeText = ""; int chgBadgeLv = -1;
        void PageBadge(string t, out string text, out int lv)
        {
            text = ""; lv = -1;
            if (t == "conn") { text = list.Shown > 0 ? list.Shown.ToString(CultureInfo.CurrentCulture) : ""; lv = list.SynSent > 0 ? 1 : -1; }
            else if (t == "procs") { int n; lock (M.L) n = M.Apps.Count; text = n > 0 ? n.ToString(CultureInfo.CurrentCulture) : ""; }
            else if (t == "changes")
            {
                // bug-hunt ML-140: worked out once every 2 seconds (and in one pass), not on every badge refresh
                if ((DateTime.UtcNow - chgBadgeAt).TotalSeconds >= 2 || chgBadgeSeen != changesSeen)
                {
                    chgBadgeAt = DateTime.UtcNow; chgBadgeSeen = changesSeen; int cnt = 0, mx = -1;
                    foreach (var e in M.Events.Recent(300)) if (e.T > changesSeen && e.Kind != "verdict") { cnt++; if ((e.Lv == 1 || e.Lv == 2) && e.Lv > mx) mx = e.Lv; }   /* T45-2: an information event (Lv3) never paints the badge red */
                    chgBadgeText = cnt > 0 ? cnt + " new" : ""; chgBadgeLv = cnt == 0 ? -1 : mx >= 2 ? 2 : mx == 1 ? 1 : 4;
                }
                text = chgBadgeText; lv = chgBadgeLv;
            }
            else if (t == "live") { text = live.Running ? "REC" : ""; lv = 2; }
            else if (t == "link") { var ls = linkSnap; text = ls != null && (ls.Level == 1 || ls.Level == 2) ? "!" : ""; lv = ls != null ? ls.Level : -1; }
            else if (t == "dest") { text = pinRunning || destRunning ? "..." : ""; lv = 4; }
            else if (t == "guide") { text = guideBusy ? "..." : ""; lv = 4; }
        }
        void UpdateBadges()
        {
            string kind; lock (M.L) kind = M.AdapterKind;
            var names = kind == "Wi-Fi" ? new[] { "Your Wi-Fi", "Wi-Fi" } : kind == "Mobile" ? new[] { "Mobile data", "Mobile data" } : new[] { "Your cable", "Cable" };
            if (tabNames["link"][0] != names[0]) tabNames["link"] = names;
            foreach (Control c in subTabs.Controls)
            {
                var b = (PillButton)c; string t = (string)b.Tag, tx; int lv;
                if (t == "link" && b.Text != names[shortTabs ? 1 : 0]) b.Text = names[shortTabs ? 1 : 0];
                PageBadge(t, out tx, out lv); b.SetBadge(tx, lv);
            }
            // a section shows only what needs attention (not counts)
            if (navStrip != null)
                foreach (var b in navStrip.Items)
                {
                    var def = Secs.FirstOrDefault(x => x[0] == b.Id); if (def == null) continue; string bt = ""; int bl = -1;   /* More, Calculators, Reports and your own tabs carry no page badges */
                    for (int i = 2; i < def.Length && bt == ""; i++) { if (def[i] == "conn" || def[i] == "procs") continue; PageBadge(def[i], out bt, out bl); }
                    navStrip.SetBadge(b, bt, bl);
                }
            FitTabs();
        }

        // Dark scrollbars: Windows draws themed scrollbars when a control opts in to the Explorer dark theme.
        void ThemeScrollbars(Control root)
        {
            foreach (Control c in root.Controls)
            {
                var sc = c as ScrollableControl;
                if ((c is ScrollBar || (sc != null && sc.AutoScroll)) && !themedScroll.Contains(c))
                {
                    if (c.IsHandleCreated) { themedScroll.Add(c); try { if (Native.SetWindowTheme(c.Handle, Theme.Dark ? "DarkMode_Explorer" : "Explorer", null) != 0) Program.Log("scrollbar theme not applied"); } catch { } }
                }
                ThemeScrollbars(c);
            }
        }

        // ---------- actions
        DestResult destKept;   /* the kept result shown until something is checked */
        void StartDest()
        {
            if (destRunning) return;
            string input = destBox.Box.Text; destKept = null;
            string rk = (input ?? "").Trim(); if (rk.Length > 0 && rk.Length < 120) { destRecent.Remove(rk); destRecent.Insert(0, rk); if (destRecent.Count > 6) destRecent.RemoveAt(6); }   /* this session only, never saved */
            string ph, perr; int pp; bool pt; if (!DestCheck.Parse(input, out ph, out pp, out pt, out perr)) destBox.Wrong();
            dest = new DestResult(); pinResults = null; realPkts = null; realDecode = null; realErr = ""; destRunning = true; checkBtn.Enabled = false; destCanvas.Invalidate();
            var r = dest;
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin(L.T("Checking the destination")); try { 
                try { DestCheck.Run(input, r, delegate { }, M); }
                catch (Exception e) { r.Verdict = "Check failed: " + e.Message; r.Level = 3; r.Done = true; Program.Log("dest: " + e); }
                finally
                {
                    destRunning = false;
                    try { if (!IsDisposed) BeginInvoke((Action)delegate { checkBtn.Enabled = true; if (r.Done && Cfg.Pins.Contains(r.Input)) KeepOwn("dest", PageKeep.Of(r), 0);   /* 22 Dec: a saved destination's last result opens the page next time - a typed one is never kept */ destCanvas.Invalidate(); }); } catch { }
                }
            } finally { __bz.End(); } }, TaskCreationOptions.LongRunning);
        }

        // 22 Dec: Health opens on its last rows with their time (its own run, or the daily soft run's - PageKeep, "page:health"); Run
        // health check runs it in front of you, the older rows staying until the new ones are in
        void HealthShown()
        {
            if (healthRunning || PageKeep.Testing) return; if (!ToolMemory.Ready) { ToolMemory.Warm(); return; }
            KeptShow("health");
        }
        void HealthUse(List<string[]> rows, DateTime at) { health = rows; healthAt = at; healthBtn.Text = AdeeboMeter.L.T("Check again"); }
        void StartHealth()
        {
            if (healthRunning) return; PageKeep.Asked("health"); if (PageKeep.Testing) return;
            healthRunning = true; healthBtn.Enabled = false; healthCanvas.Invalidate();
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin(L.T("Running the health check")); try { 
                List<string[]> res = null;
                try { res = HealthCheck.Run(M); } catch (Exception e) { Program.Log("health: " + e); }
                try { if (!IsDisposed) BeginInvoke((Action)delegate { if (res != null && res.Count > 0) { HealthUse(res, DateTime.Now); KeepOwn("health", new PageKeep.HealthRows { Rows = res }, 0); } else if (health == null) health = new List<string[]>(); healthRunning = false; healthBtn.Enabled = true; healthCanvas.Invalidate(); }); } catch { }
            } finally { __bz.End(); } }, TaskCreationOptions.LongRunning);
        }

        void Sniff(Conn c)
        {
            if (!npcap || sniffing || c == null) return;
            if (Policy.NoCapture) { sniffStatus = L.T("Capturing packets is turned off by your IT team (AdeeboMeter.policy)."); UpdateConnStatus(); return; }
            if (live.Running && !live.RingActive && live.RingError != "") { sniffStatus = "The rewind buffer stopped (" + live.RingError + ") - capturing from now instead."; UpdateConnStatus(); }
            if (live.RingActive && !string.IsNullOrEmpty(c.RemoteIp) && c.RemotePort > 0)
            {
                IPAddress ip; if (!IPAddress.TryParse(c.RemoteIp, out ip)) return;
                ip = new IPAddress(ip.GetAddressBytes());   /* fe80::1%12 -> fe80::1: capture filters have no zone */
                string l4 = c.Proto.StartsWith("UDP", StringComparison.Ordinal) ? "udp" : "tcp";
                string bpf = "host " + ip + " and port " + c.RemotePort + " and port " + c.LocalPort;
                string df = (ip.AddressFamily == AddressFamily.InterNetworkV6 ? "ipv6.addr==" : "ip.addr==") + ip + " && " + l4 + ".port==" + c.RemotePort + " && " + l4 + ".port==" + c.LocalPort;
                sniffing = true; sniffStatus = Voice.P("Rewinding the tape...", "Collecting..."); UpdateConnStatus();
                Task.Factory.StartNew(() => live.SniffWithHistory(c, bpf, df, delegate(string st) { try { BeginInvoke((Action)delegate { sniffStatus = st; UpdateConnStatus(); }); } catch { } }), TaskCreationOptions.LongRunning)
                    .ContinueWith(t => { try { BeginInvoke((Action)delegate { sniffing = false; }); } catch { } });
                return;
            }
            string filt; IPAddress rip;
            if (!string.IsNullOrEmpty(c.RemoteIp) && IPAddress.TryParse(c.RemoteIp, out rip) && c.RemotePort > 0)
                filt = "host " + new IPAddress(rip.GetAddressBytes()) + " and port " + c.RemotePort + " and port " + c.LocalPort;
            else filt = (c.Proto == "UDP" ? "udp" : "tcp") + " port " + c.LocalPort;
            string iface; lock (M.L) iface = M.IfaceId;
            Guid gid; if (!Guid.TryParse((iface ?? "").Trim('{', '}'), out gid)) { sniffStatus = "No active adapter to capture on."; UpdateConnStatus(); return; }
            string safeApp = new string(c.Proc.Where(char.IsLetterOrDigit).Take(20).ToArray());
            string file = Program.SafeCapturePath("adebometer_" + safeApp + "_" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 4) + ".pcapng");
            var psi = new ProcessStartInfo(dumpcap, "-i \"\\Device\\NPF_{" + gid.ToString().ToUpperInvariant() + "}\" -p -f \"" + filt + "\" -a duration:" + Cfg.SniffSec + " -a filesize:200000 -w \"" + file + "\" -q");   /* 200 MB at most: a big download can't fill the disk */ psi.WorkingDirectory = Path.GetDirectoryName(dumpcap);
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true;
            try
            {
                var p = Process.Start(psi); Job.Add(p);
                // hang hunt 13 Dec: dumpcap ends itself after the time - one wedged by Npcap trouble is killed 15 s after that, so
                // the Sniff buttons never stay dead (its Exited handler then reports what it got)
                var sw = new System.Windows.Forms.Timer { Interval = (Cfg.SniffSec + 15) * 1000 };
                sw.Tick += delegate { sw.Stop(); sw.Dispose(); try { if (!p.HasExited) { Program.Log("dumpcap: still running past its time - stopped"); p.Kill(); } } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } };
                sw.Start();
                sniffing = true; sniffStatus = Voice.P("Listening in for " + Cfg.SniffSec + " s on ", "Capturing " + Cfg.SniffSec + " s: ") + filt;
                UpdateConnStatus();
                var err = new StringBuilder();
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (err) if (err.Length < 65536) err.AppendLine(e.Data);   /* 19 Dec (T7-8): capped */ };
                p.BeginErrorReadLine(); p.EnableRaisingEvents = true;
                p.Exited += delegate
                {
                    try
                    {
                        if (IsDisposed) return;
                        BeginInvoke((Action)delegate
                        {
                            sniffing = false;
                            if (File.Exists(file) && new FileInfo(file).Length > 0)
                            {
                                Program.LastCapture = file;
                                sniffStatus = Voice.P("Got it - opening in Wireshark. (Deleted when AdeeboMeter exits - click Keep this capture to save a copy.)", L.T("Saved; opening in Wireshark. Deleted on exit - click Keep this capture to save a copy."));
                                try { if (File.Exists(wireshark)) { var ws = new ProcessStartInfo(wireshark, "\"" + file + "\""); ws.WorkingDirectory = Path.GetDirectoryName(wireshark); ws.UseShellExecute = false; Process.Start(ws).Dispose(); } } catch (Exception ex) { sniffStatus = "Saved " + file + " (" + ex.Message + ")"; }
                            }
                            else { string e2; lock (err) e2 = err.ToString().Trim(); sniffStatus = "Capture failed: " + Draw.Trunc(e2.Replace(Environment.NewLine, " "), 120); Program.Log("dumpcap: " + e2); }
                            UpdateConnStatus();
                            try { p.Dispose(); } catch (Exception de) { if (de is OutOfMemoryException) throw; }   /* review 1.1.6 U4 #12: the handle goes with the run */
                        });
                    }
                    catch { }
                };
            }
            catch (Exception ex) { sniffing = false; sniffStatus = "Could not start dumpcap: " + ex.Message; UpdateConnStatus(); }
        }
    }
}
