// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 22 Dec (Adeeb: "I click somewhere I don't wait for it to be finished ... saving that view until another run is completed"):
    // the pages of My Internet, My PC, My Apps and My Security draw their last kept view the moment they open (PageKeepMore.cs).
    // KeptShow is asked when a page opens and when a new kept answer lands (KeptTick). A read that can take over 2 seconds isn't
    // started by opening the page, however old the view: the soft run makes it again, or Check again does (SoftPages.cs).
    sealed partial class FullView
    {
        readonly Dictionary<string, DateTime> keptTaken = new Dictionary<string, DateTime>(StringComparer.Ordinal);   /* page -> the kept answer this window shows or wrote */
        T KeptNew<T>(string id, DateTime shown, out DateTime at) where T : class
        {
            at = DateTime.MinValue; var r = ToolMemory.Latest(PageKeep.Prefix + id, ToolMemory.View); if (r == null || r.At <= shown) return null;
            lock (keptTaken) { DateTime had; if (keptTaken.TryGetValue(id, out had) && r.At <= had) return null; keptTaken[id] = r.At; }
            at = r.At; return PageKeep.Unrow<T>(r);
        }
        // a page's own fresh read, kept - at most every so many minutes where a page reads again by itself (each one is a write to disk)
        void KeepOwn(string id, object o, double minutes, int since = -1)   /* since: the epoch its read began in (ToolMemory.Epoch) */
        {
            if (since < 0) since = ToolMemory.Epoch;
            if (o == null || SelfTest.Running || PageKeep.Testing || (Cfg.Paused || !Cfg.History) && PageKeep.FromHistory.Contains(id)) return;   /* recording paused or off: what is made of it isn't kept either */
            lock (keptTaken) { DateTime had; if (minutes > 0 && keptTaken.TryGetValue(id, out had) && Clock.Age(had).TotalMinutes < minutes) return; keptTaken[id] = DateTime.Now; }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var rows = PageKeep.Rows(o);
                    lock (keptTaken) { ToolMemory.Put(PageKeep.Prefix + id, null, rows, since); var r = ToolMemory.Latest(PageKeep.Prefix + id, ToolMemory.View); if (r != null) keptTaken[id] = r.At; }   /* under one lock: the page never takes its own row for a newer one */
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("keep " + id + ": " + e.GetType().Name + " " + e.Message); }
            });
        }
        // the kept view onto the page; the canvas to draw, or null when there is nothing newer than what it shows
        Control KeptShow(string page)
        {
            DateTime at; if (PageKeep.Testing || !ToolMemory.Ready) return null;
            switch (page)
            {
                case "doctor": { var r = PageKeep.ToDoctor(KeptNew<PageKeep.Doc>("doctor", docRes == null ? DateTime.MinValue : docRes.At, out at)); if (r == null) return null; DocUse(r, at); return doctorCanvas; }
                case "health": { if (healthRunning) return null; var k = KeptNew<PageKeep.HealthRows>("health", healthAt, out at); if (k == null || k.Rows.Count == 0) return null; HealthUse(k.Rows, at); return healthCanvas; }
                case "secview": case "privacy": { var k = KeptNew<PageKeep.SecDay>("secday", msAt, out at); if (k == null) return null; SecDayUse(k, at); return page == "secview" ? secviewCanvas : privacyCanvas; }
                case "world": { var k = KeptNew<PageKeep.Flaws>("flaws", thrFlaws == null ? DateTime.MinValue : thrFlawsAt, out at); if (k == null) return null; FlawsUse(k, at); return worldCanvas; }
                case "outages": { var k = KeptNew<PageKeep.Compared>("compare", outConnsAt, out at); if (k == null || k.List.Count == 0) return null; outConns = k.List; outConnsAt = at; return outCanvas; }
                case "gpu": { if (GpuNow.Last != null) return null; var s = PageKeep.ToGpu(KeptNew<PageKeep.Gpu>("gpu", DateTime.MinValue, out at), at); if (s == null) return null; gpuKept = s; return gpuCanvas; }
                case "dest": { if (dest != null || destRunning || pinResults != null) return null; var d = PageKeep.ToDest(KeptNew<PageKeep.Dest>("dest", DateTime.MinValue, out at), at); if (d == null || !Cfg.Pins.Contains(d.Input)) return null; dest = destKept = d; return destCanvas; }
                case "passport": { var k = KeptNew<PageKeep.Passes>("passport", DateTime.MinValue, out at); if (k != null) passKept = k.List; return PassFromKept() ? passportCanvas : null; }
                case "mynet":
                    {
                        Control c = null; var b = PageKeep.ToBytes(KeptNew<PageKeep.Bytes>("bytes", dbaKept == null ? DateTime.MinValue : dbaKept.At, out at), at); if (b != null && (dbaKept == null || b.At > dbaKept.At)) { dbaKept = b; c = mynetCanvas; }
                        if (MyNet.Current.State == MyNet.State.Idle) { var v = PageKeep.ToNet(KeptNew<PageKeep.NetView>("mynet", DateTime.MinValue, out at), at); if (v != null) { MyNet.UseKept(v); c = mynetCanvas; } }
                        return c;
                    }
            }
            return null;
        }
        // My apps: each app's last use, internet and CPU, as the soft run worked them out
        void KeptUseRead()
        {
            DateTime at; var k = KeptNew<PageKeep.Uses>("appuse", appsUse == null ? DateTime.MinValue : appsUseAt, out at); if (k == null) return;
            var d = new Dictionary<string, AppUse>(StringComparer.Ordinal); foreach (var r in k.List) if (r.Use != null && r.Key != "") d[r.Key] = r.Use;
            if (d.Count > 0) { appsUse = d; appsUseAt = at; appsInstalled = 0; appsSince = k.Since; }
        }
        List<AppPassport.P> passKept = new List<AppPassport.P>();
        bool PassFromKept()
        {
            if (passApp == null) return false;
            var p = PageKeep.PassOf(passKept, passApp); if (p == null || pass != null && AppPassport.Same(pass.App, passApp) && pass.At >= p.At) return false;   /* 22 Dec: the newer of the two */ p.App = passApp; pass = p; return true;
        }
        // after "Delete all saved history now": nothing worked out from it stays on a page
        void KeptForget()
        {
            PageKeep.ForgetHistory(); docRes = null; docDiff = null; docDiffKey = ""; outConns = null; outConnsAt = DateTime.MinValue; pass = null; passKept = new List<AppPassport.P>(); appsUse = null; appsSum = null; appsSumOf = -1; sumDay = null; gpuHists.Clear(); gpuKept = null; aiHist = null; dbaKept = null; AppBytes.Forget(); dbaVer = AppBytes.Version; MyNet.Clear(); if (dest != null && dest == destKept) dest = null; destKept = null;
            msChanges = new List<Ledger.E>(); msSess = new List<SecWatch.Sess>(); msAt = DateTime.MinValue; msVer = -1;
        }

        // the self-test (PageKeep.Testing on: nothing is really read): each page draws a made-up kept view - no "Reading...", and
        // the read that follows (or a Stop) never blanks it
        internal string KeptMoreCheck(Doctor.Result doc, List<string[]> rows, PageKeep.SecDay day, PageKeep.SecPic pic, DateTime at)
        {
            var bad = new List<string>();
            Action<string, DB> paint = (page, c) => { try { c.Dock = DockStyle.None; c.Size = new System.Drawing.Size(1100, 900); using (var b = new System.Drawing.Bitmap(1100, 900)) c.DrawToBitmap(b, new System.Drawing.Rectangle(0, 0, 1100, 900)); c.Dock = DockStyle.Fill; } catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(page + ": the page didn't paint - " + e.GetType().Name + " " + e.Message); } };
            DocUse(doc, at); int d0 = PageKeep.AskedCount("doctor"); DoctorShown(); if (PageKeep.AskedCount("doctor") != d0) bad.Add("doctor: a kept view was read again on opening"); DoctorRead(); if (PageKeep.AskedCount("doctor") != d0 + 1) bad.Add("doctor: Check again read nothing"); if (docRes != doc) bad.Add("doctor: the kept view went");
            paint("doctor", doctorCanvas); if (!keptShown.ContainsKey(doctorCanvas.Name)) bad.Add("doctor: no Check again");
            HealthUse(rows, at); int h0 = PageKeep.AskedCount("health"); StartHealth(); if (PageKeep.AskedCount("health") != h0 + 1) bad.Add("health: Check again read nothing"); if (health != rows || healthAt != at) bad.Add("health: the kept rows went when a run started"); paint("health", healthCanvas);
            SecDayUse(day, at); if (msChanges != day.Changes || msVer < 0 || msSess.Any(s => s.Open)) bad.Add("security: the kept day wasn't shown, or said \"in use now\""); paint("secview", secviewCanvas); paint("privacy", privacyCanvas);
            var was = secVis; try { secVis = SecWith(pic, at); if (secVis.Waiting || secVis.Patch != pic.Patch || secVis.Fix.Count(t => t.Item1 == "") != 1) bad.Add("checkup: the kept Windows fixes weren't put beside the locks"); paint("security", secCanvas); } finally { secVis = was; }
            var r1 = new BreakResult { Verdict = "zq9 fine", Level = 0, Done = true, At = at }; var l1 = new LayerResult { Done = true }; l1.Layers[0].State = 2; l1.Layers[0].Lv = 0; l1.Layers[0].Line = "kept";
            var r2 = new BreakResult(); var l2 = new LayerResult();
            breakRes = r2; layerRes = l2; breakOld = r1; layerOld = l1; breakBusy = true; paint("break", breakCanvas);
            BreakEnd(r2, l2, true); if (breakRes != r1 || layerRes != l1) bad.Add("break: Stop didn't bring the last finished walk back"); r2.Done = true; breakRes = r2; layerRes = l2; breakOld = r1; layerOld = l1; BreakEnd(r2, l2, true); if (layerRes != l1) bad.Add("break: Stop half way through the layers left a half view");
            r2.Verdict = "new"; l2.Done = true; breakRes = r2; layerRes = l2; breakOld = r1; layerOld = l1; BreakEnd(r2, l2, false); if (breakRes != r2 || layerRes != l2) bad.Add("break: a whole new walk isn't shown"); breakBusy = false; breakRes = null; layerRes = null;
            // 22 Dec: data by app - an empty or refused answer keeps its Check again
            var wasB = AppBytes.Current; var wasK = dbaKept;
            try
            {
                foreach (var st in new[] { AppBytes.State.Ready, AppBytes.State.Refused, AppBytes.State.Offline })
                { dbaKept = null; AppBytes.TestSet(new AppBytes.View { State = st, At = DateTime.Now }); mynetCanvas.Acc.Clear(); paint("mynet", mynetCanvas); string want = L.T("Data by app") + " · " + L.T("Check again"); if (!mynetCanvas.Acc.Any(z => z.Item1 == want)) bad.Add("data by app, " + st + ": no Check again"); }
            }
            finally { dbaKept = wasK; AppBytes.TestSet(wasB); }
            return string.Join("; ", bad);
        }
    }
}
