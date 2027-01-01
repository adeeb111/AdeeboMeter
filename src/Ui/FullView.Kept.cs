// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AdeeboMeter
{
    // 1.1.9 (Adeeb, 21 Dec: "we should give user readymade view when they open with last run time"): one line under a page's
    // header that says when what you see was read - "Read 2 h ago" - and one button, Check again, that reads it again in front of
    // you. The same words and place on every page that opens on a kept answer (PageKeep.cs, SoftRun.cs). Drawn with Txt and
    // MkPill, so a page painted mirrored (Arabic) mirrors it with the rest.
    sealed partial class FullView
    {
        // "Read 2 h ago", "Read just now", "Read 2 h ago · reading again...", "Read 3 d ago · may be out of date"
        internal static string KeptText(DateTime at, bool busy, DateTime now)
        {
            if (at == DateTime.MinValue) return busy ? L.T("Reading...") : "";
            var age = now - at; string ago = age.TotalMinutes < 2 && age.TotalMinutes > -5 ? L.T("just now") : Checkups.Ago(at);
            if (busy) return string.Format(L.T("Read {0} · reading again..."), ago);
            return string.Format(L.T("Read {0}"), ago) + (age.TotalHours > PageKeep.ReadyHours || age.TotalMinutes < -5 ? " · " + L.T("may be out of date") : "");
        }
        // the line and its button; returns the y under them. refresh runs on the window's thread and starts its read off it
        float KeptLine(Graphics g, DB c, float x, float y, float w, DateTime at, bool busy, Action refresh, string what = "")
        {
            string t = at == DateTime.MinValue ? "" : KeptText(at, busy, DateTime.Now);   /* a first read: the button says "Reading..." already */
            if (t != "" && what != "") t = what + " · " + t; string lb = busy ? L.T("Reading...") : L.T("Check again");   /* Adeeb, 21 Dec: "Check again is still good but it needs to be visible" - a real button, at the top */
            bool row = Again(c, lb, busy ? (Action)null : refresh); float pw = row ? 0 : g.MeasureString(lb, Draw.fBody).Width + 28 * S;   /* 1 Jan 2027: the button is in the tab row; only the read time stays here */
            bool flip = L.IsRtl && g != mirG;   /* a page not painted mirrored, in Arabic: the line turns round itself, like Kit.Header above it */
            var pr = row ? RectangleF.Empty : busy ? MkBtn(g, lb, flip ? x : x + w - pw, y, false) : AgainBtn(g, lb, flip ? x : x + w - pw, y);
            if (!busy && !row) Act(c, pr, delegate { refresh(); if (!c.IsDisposed) c.Invalidate(); }, lb);
            if (t != "") using (var mb = new SolidBrush(at != DateTime.MinValue && !busy && Clock.Age(at).TotalHours > PageKeep.ReadyHours ? Theme.LvText(1) : Theme.Muted))
                using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (flip ? StringFormatFlags.DirectionRightToLeft : 0) })
                    Txt(g, t, Draw.fSmall, mb, new RectangleF(flip && !row ? x + pw + 12 * S : x, row ? y : y + 8 * S, Math.Max(10 * S, row ? w : w - pw - 12 * S), 20 * S), nowrap);
            keptShown[c.Name ?? ""] = refresh;
            return row ? t == "" ? y : y + 28 * S : y + 42 * S;
        }
        // Check again, filled (Adeeb, 21 Dec: "Check again button needs to be visible") - the same on every page with a kept answer
        RectangleF AgainBtn(Graphics g, string text, float x, float y) { return MkBtn(g, text, x, y, true); }
        // a button on a canvas: an action, never a choice (those are MkPill)
        RectangleF MkBtn(Graphics g, string text, float x, float y, bool main)
        {
            var sz = g.MeasureString(text, Draw.fBody); var r = new RectangleF(x, y, sz.Width + 28 * S, 32 * S);
            using (var b = new SolidBrush(Kit.Btn(g, r, main))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Txt(g, text, Draw.fBody, b, r, cf);
            return r;
        }
        // the self-test: which pages drew the line, and the button's action
        internal readonly Dictionary<string, Action> keptShown = new Dictionary<string, Action>(StringComparer.Ordinal);

        // the self-test (PageKeep.Testing on: nothing is really read): My apps, Hardware and Your Wi-Fi open on a kept answer
        // without a read, say its time, draw Check again - and it starts a fresh read
        internal string KeptPagesCheck(PageKeep.Apps ka, PageKeep.Hw kh, LinkInfo.Air air)
        {
            var bad = new List<string>(); bool soft = Cfg.SoftHour != -2;
            Func<string, int> n = PageKeep.AskedCount;
            Action<DB> paint = c => { c.Size = new Size(1100, 900); using (var b = new Bitmap(1100, 900)) c.DrawToBitmap(b, new Rectangle(0, 0, 1100, 900)); };
            Action<string, DB, Func<bool>, DateTime> check = (page, c, busy, at) =>
            {
                try { paint(c); } catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(page + ": the page didn't paint - " + e.GetType().Name + " " + e.Message); return; }
                if (at == DateTime.MinValue) bad.Add(page + ": no read time from the kept answer");
                else if (KeptText(at, false, DateTime.Now) == "") bad.Add(page + ": the read time isn't said");
                Action rf; if (!keptShown.TryGetValue(c.Name, out rf)) { bad.Add(page + ": no Check again button"); return; }
                int before = n(page); var t0 = DateTime.UtcNow; while (busy() && (DateTime.UtcNow - t0).TotalSeconds < 5) System.Threading.Thread.Sleep(50);
                rf(); if (n(page) != before + 1) bad.Add(page + ": Check again didn't start a fresh read");
            };
            // My apps
            int a0 = n("apps"); AppsUse(ka, new Dictionary<string, DriveCheck.History>(StringComparer.OrdinalIgnoreCase), new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            if (appsList == null || appsList.Count != ka.List.Count || appsAt != ka.At || stItems == null) bad.Add("apps: the kept list wasn't shown");
            if (soft) { AppsOpen(false); if (n("apps") != a0) bad.Add("apps: opened on a fresh kept list and still read it again"); }
            check("apps", appsCanvas, () => myAppsLoading, appsAt);
            // Hardware
            int h0 = n("hw"); HwUse(kh);
            if (hwSpecs != kh.Specs || hwAt != kh.At) bad.Add("hw: the kept specs weren't shown");
            if (soft) { HwFactsLoad(false); if (n("hw") != h0) bad.Add("hw: opened on fresh kept facts and still read them again"); }
            check("hw", hwCanvas, () => hwFactsBusy, hwAt);
            // Your Wi-Fi: the live part reads every 10 s; the air (networks around, driver, drops) only on Check again
            int w0 = n("wifi"); linkAir = air; linkSnap = new LinkSnap { Wifi = true, Adapter = "Test adapter", Verdict = "test", At = air.At };
            RefreshLink(true); if (n("wifi") != w0) bad.Add("wifi: a live reading read the kept networks again");
            check("wifi", linkCanvas, () => linkBusy, linkAir == null ? DateTime.MinValue : linkAir.At);
            return string.Join("; ", bad);
        }
    }
}
