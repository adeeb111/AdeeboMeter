// Network Lab (1.1.6): the Learn › Labs card that opens it without an event, and the one place every "Show my path"
// button goes through. The lab itself is docs/lab.html in its own Edge window (src/Labs/LabLink.cs).
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        string labNote, labNoteOk = "";   /* labNoteOk: the last note that says something went well - drawn green */
           /* what went wrong opening the lab (no Edge, the data folder not writable) - shown on the page, never a pop-up */

        // json: a measured path (LabLink.PathJson), or null for the lab as it was left
        // json null: the lab's start page, with its ready-made drawings (See my LAN, Path, Wi-Fi, Phone vs PC, VPN split) made
        // off the UI thread from what the app already knows; view: open straight into one of them
        void OpenLab(string json, bool breakIt) { OpenLab(json, breakIt, null, false); }
        volatile bool alabBusy;
        void OpenLab(string json, bool breakIt, string view, bool ask) { OpenLab(json, breakIt, view, ask, null, null); }
        void OpenLab(string json, bool breakIt, string view, bool ask, string arg) { OpenLab(json, breakIt, view, ask, arg, null); }
        // arg: a diagram's id or an example's (view "file" / "ex"); openJson: a lab file you picked (view "open")
        void OpenLab(string json, bool breakIt, string view, bool ask, string arg, string openJson)
        {
            if (alabBusy) { Toast(L.T("Already opening the lab - one moment.")); return; } alabBusy = true;   /* T97-4: a second press says so */   /* finding 3: one open at a time, and never on the window's thread (it reads files, asks WMI and waits for Edge) */
            if (json != null)
            {
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    string n1; try { n1 = LabLink.Open(json, breakIt); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("lab open: " + e.Message); n1 = L.T("Couldn't open the Network Lab:") + " " + e.Message; } finally { alabBusy = false; }
                    try { BeginInvoke((Action)(() => LabDone(n1))); } catch (InvalidOperationException) { }
                }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
                return;
            }
            if (ask) Toast(L.T("Asking the devices on your network who they are (about 8 s)..."));
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                string note;
                try
                {
                    string views = LabViews.All(M);
                    if (ask && view == "lan") { try { var lan = LabViews.Lan(M, true); if (lan != null) views = AddView(views, "lan", lan); } catch (Exception le) { if (le is OutOfMemoryException) throw; Program.Log("lab lan ask: " + le.Message); } }   /* R2-027: the other views stay */
                    if (openJson != null) views = AddView(views, "open", openJson);
                    note = LabLink.Open(null, breakIt, views, view, arg);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("lab views: " + e.Message); note = LabLink.Open(null, breakIt); }
                finally { alabBusy = false; }
                try { BeginInvoke((Action)(() => LabDone(note))); } catch (InvalidOperationException) { }
            }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
        }
        // 1.1.8 "My internet" (plan L): trace one or two places, place every hop on the world map, open the lab's world view.
        // Slow: a trace (~10-30 s) and, with online lookups on, ~10-30 small lookups - all off the UI thread.
        volatile bool worldBusy;
        public static string WorldTarget(string s)
        {
            s = (s ?? "").Trim(); if (s == "") return "1.1.1.1";
            System.Net.IPAddress a; if (System.Net.IPAddress.TryParse(s, out a)) return a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork || a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && Online.Shareable(s) ? s : null;   /* IPv4, or a public IPv6 address */
            return System.Text.RegularExpressions.Regex.IsMatch(s, @"^[A-Za-z0-9]([A-Za-z0-9-]{0,62}\.)*[A-Za-z0-9-]{1,63}\.?$") && s.Length <= 253 ? s : null;
        }
        // keep: 0 = a target you typed (always traced, not saved), 1 = the Lab page's tile (the drawing saved for this network
        // when there is one - no trace, no lookups), 2 = Redraw (everything fresh, saved for this network)
        void OpenWorld(string t1, string t2, bool goOnline, Action<string> say) { OpenWorld(t1, t2, goOnline, say, 0); }
        void OpenWorld(string t1, string t2, bool goOnline, Action<string> say, int keep)
        {
            if (worldBusy) { if (say != null) say(L.T("Already drawing the map - one moment.")); return; }
            worldBusy = true; if (goOnline && !Online.On) Online.Start();
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                string note = null, all = null, dropped = null; bool opened = false; var names = new System.Collections.Generic.List<string>();
                try
                {
                    var traces = new System.Collections.Generic.List<WorldPath.Trace>(); Func<bool> stop = () => IsDisposed;
                    var ips = new System.Collections.Generic.List<System.Net.IPAddress>();
                    foreach (var t in new[] { t1, t2 })
                    {
                        if (string.IsNullOrEmpty(t)) continue; System.Net.IPAddress ip, ip6 = null;
                        if (!System.Net.IPAddress.TryParse(t, out ip))
                        {
                            try { var all6 = Resolve.Addresses(t); ip = all6.FirstOrDefault(x => x.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork); ip6 = all6.FirstOrDefault(x => x.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && Online.Shareable(x.ToString())); }
                            catch (System.Net.Sockets.SocketException) { ip = null; }
                        }
                        if (ip == null && ip6 == null) { note = dropped = t + ": " + L.T("that name doesn't resolve to an address"); continue; }
                        names.Add(t); ips.Add(ip ?? ip6);
                        // IPv4 vs IPv6 (1.1.8): one name and no second place - when the place has an IPv6 address and this PC reaches it,
                        // the same place over IPv6 becomes the second path, side by side on the map
                        if (ip != null && ip6 != null && string.IsNullOrEmpty(t2) && Icmp.Echo6(ip6, 32, 128, 1500).Status == Icmp.Ok) { names.Add(t + " (IPv6)"); ips.Add(ip6); }
                    }
                    if (names.Count == 0) { if (say != null) say(note ?? L.T("Nothing to trace.")); return; } if (dropped != null && say != null) say(dropped);
                    string netKey = Brain.NetKey;
                    if (keep == 1) { string saved = WorldChain.Saved(M, netKey); if (saved != null) { note = LabLink.Open(null, false, AddView(LabViews.All(M), "world", saved), "world", null); return; } }
                    // Adeeb, 1 Dec: My internet opened far slower than the other views - the window waited for the trace and every
                    // lookup. Now the map opens at once (the same cost as any other view) and the page reloads itself into the path
                    // when the full view is written below.
                    all = LabViews.All(M);
                    note = LabLink.Open(null, false, AddView(all, "world", WorldPath.Waiting(names, null)), "world", null); opened = true;
                    for (int i = 0; i < names.Count && !stop(); i++)
                    {
                        if (say != null) say(L.T("Tracing the path to") + " " + names[i] + "...");
                        var hops = PathTools.Trace(ips[i], 30, stop); LabViews.Remember(names[i], hops, stop()); traces.Add(new WorldPath.Trace { Target = names[i], Hops = hops });
                    }
                    if (say != null) say(Online.On ? L.T("Placing the hops and looking up the networks...") : L.T("Placing the hops (online lookups are off - names and exchanges need them)..."));
                    string world = WorldPath.Build(M, traces, Online.On, stop, keep == 2);
                    if (keep > 0 && !stop() && traces.Any(t => t.Hops != null && t.Hops.Count > 0) && Brain.NetKey == netKey) WorldChain.Save(netKey, world);   /* 19 Dec (T73-3): the network changed during the trace - this drawing isn't kept under the old one */
                    string path = LabViews.Path(M); if (path != null) all = AddView(all, "path", path);   /* this trace is now the Path view too (a later key wins in the page) */
                    LabLink.PagePath(AddView(all, "world", world));   /* the open window picks this up itself - no second window */
                }
                catch (Exception e)
                {
                    if (e is OutOfMemoryException) throw; Program.Log("lab world: " + e.Message); note = L.T("Couldn't draw the map:") + " " + e.Message;
                    if (opened && all != null) try { LabLink.PagePath(AddView(all, "world", WorldPath.Waiting(names, note))); } catch (FormatException) { }   /* the waiting page stops waiting and says why */
                }
                finally { worldBusy = false; }
                if (dropped != null && note != dropped) note = string.IsNullOrEmpty(note) ? dropped : note + " · " + dropped;   /* T97-2: one place drawn, the other's failure still said */
                try { BeginInvoke((Action)(() => LabDone(note))); } catch (InvalidOperationException) { }
            }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
        }
        // finding 24: one more view into the views object - checked, not string surgery on an assumed "}"
        static string AddView(string views, string key, string json)
        {
            string v = (views ?? "").TrimEnd();
            if (!v.StartsWith("{", StringComparison.Ordinal) || !v.EndsWith("}", StringComparison.Ordinal)) throw new FormatException("the lab's views aren't a JSON object");
            string inner = v.Substring(1, v.Length - 2).Trim();
            return "{" + inner + (inner.Length > 0 ? "," : "") + "\"" + key + "\":" + json + "}";
        }
        void LabDone(string note)
        {
            labNote = note;
            if (labNote != null) Toast(labNote, 1);
            if (learnInfo != null) learnInfo.Invalidate();
            if (labCanvas != null) labCanvas.Invalidate();
        }
        // one button style for the lab's links: the app's own button, or a plain link when small
        RectangleF LabPill(Graphics g, Control c, string text, float x, float y, bool primary, Action go)
        {
            var sz = g.MeasureString(L.T(text), Draw.fBodyB); var r = new RectangleF(x, y, sz.Width + 28 * S, 34 * S);
            using (var b = new SolidBrush(Kit.Btn(g, r, primary))) Draw.Str(g, L.T(text), Draw.fBodyB, b, x + 14 * S, y + (34 * S - sz.Height) / 2);
            Act(c, r, go); return r;
        }
        float PaintNetLab(Graphics g, float x, float y, float w)
        {
            y = Title2(g, "Network Lab", x, y, w);
            y = Lead2(g, "Draw your network the way an engineer would - your PC, Wi-Fi, router, the provider's boxes, the internet and the server - then break one thing and watch the packet stop where it fails. It opens in its own window; nothing is sent.", x, y, w);
            y += 10 * S;
            var a = LabPill(g, learnInfo, "Open the Network Lab  ›", x, y, true, delegate { OpenNav("lab"); });
            LabPill(g, learnInfo, "Break it", a.Right + 10 * S, y, false, delegate { OpenLab(null, true); });
            y = a.Bottom + 16 * S;
            y = Lead2(g, "Your own path: in Packet journey, Gamer, Trading, Streaming or the Service board, press \"Show my path\" - the stops AdeeboMeter measured are drawn white, the provider's equipment it can't see is grey and dashed.", x, y, w);
            int done = LabLink.Faults.Count(f => Points.Me.Has("nlab." + f[0]));
            if (Cfg.Points) y = Lead2(g, "Break it: " + done + " of " + LabLink.Faults.Length + " faults watched to the end · +" + Points.Value("nlab.dns") + " points each, the first time.", x, y + 4 * S, w);
            if (labNote != null) using (var mb = new SolidBrush(Theme.LvText(labNote == labNoteOk ? 0 : 1))) { Draw.Str(g, labNote, Draw.fSmall, mb, x, y + 4 * S); y += 22 * S; }
            return y;
        }
    }
}
