// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask's window and the model chosen to word its answers (AskModel.cs): the menu that switches it, the strip that shows what
// would be sent, and the chat so far. That is kept here, never in the page, and holds only what this model was sent or said:
// another choice, "forget" or a new window starts it empty.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class AskWindow
    {
        readonly List<string[]> talk = new List<string[]>(); string talkWith = ""; int talkLife;
        TextBox stripFull; bool stripLong; Action LayStrip;
        internal int TalkNow { get { return talk.Count; } }
        internal string FullNow { get { return showing == null ? null : showing.Full; } }
        internal void AnswerForTest(bool yes) { Answer(yes); }
        internal Action<Dictionary<string, object>> ReplyForTest;

        static Dictionary<string, object> BrainState()
        {
            var p = AskModel.Now(); return new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name }, { "model", p.Model }, { "leaves", p.Leaves }, { "ready", AskModel.NotReady(p) == "" }, { "foot", AskModel.Foot(p) } };
        }
        static void BrainChanged()
        {
            var w = Current; if (w == null || w.IsDisposed || !w.IsHandleCreated) return;
            try { w.BeginInvoke((Action)(() => w.Post(new Dictionary<string, object> { { "t", "brain" }, { "brain", BrainState() } }))); } catch (InvalidOperationException) { }
        }
        static AskWindow() { AskModel.Changed = BrainChanged; }

        // the page asks for the menu; only the person's own click on AdeeboMeter's menu changes the choice
        void ModelMenu(Dictionary<string, object> a)
        {
            if (Bench) return; var m = Menus.Make(); var now = AskModel.Now();
            string[] sub = { L.T("Built in, on this PC"), "Ollama, LM Studio", L.T("Online, your own key"), L.T("Online, your own key") };
            for (int i = 0; i < AskModel.Ids.Length; i++)
            {
                string id = AskModel.Ids[i]; var pick = AskModel.Of(id); string line = id == "local" && pick.Model != "" ? pick.Model : sub[i]; if (AskModel.NotReady(pick) != "") line = AskModel.IsOnline(id) ? L.T("Needs your own key first") : L.T("Needs a model first");
                var it = Menus.Add(m, L.T(AskModel.Names[i]), line, delegate
                {
                    AskModel.Choose(id); var open2 = OpenPage; if (AskModel.NotReady(AskModel.Now()) != "" && open2 != null) open2("settings:intelligence");   /* its key or its model is still missing: where that is set */
                });
                it.Checked = now.Id == id; if (AskModel.IsOnline(id) && Policy.NoOnline) { it.Enabled = false; ((Menus.Row)it).Line = L.T(Policy.Locked); }
            }
            m.Items.Add(new ToolStripSeparator()); m.Items.Add(L.T("Settings") + " › " + L.T("Intelligence"), null, delegate { var o = OpenPage; if (o != null) o("settings:intelligence"); });
            Menus.LetGo(m); object x, y; double dx = a.TryGetValue("x", out x) && x is double ? (double)x : 0, dy = a.TryGetValue("y", out y) && y is double ? (double)y : 0;
            m.Show(this, new Point((int)Math.Max(0, Math.Min(ClientSize.Width, dx)), (int)Math.Max(0, Math.Min(ClientSize.Height, dy))), ToolStripDropDownDirection.BelowLeft);
        }

        void StripFor(string full)
        {
            float sc = Native.ScaleOf(Handle, Draw.S); stripLong = full != null; stripFull.Visible = stripLong; stripFull.Text = (full ?? "").Replace("\r", "").Replace("\n", "\r\n"); stripFull.Select(0, 0);
            strip.Height = stripLong ? (int)Math.Max(190 * sc, Math.Min(360 * sc, ClientSize.Height * 0.6f)) : (int)(104 * sc); stripText.MaximumSize = new Size(0, 0); strip.PerformLayout(); LayStrip();
        }

        static string Cut(string s, int n) { s = (s ?? "").Trim(); return s.Length <= n ? s : Draw.Trunc(s, n); }
        void Told(object id, string why) { ModelReply(id, new Dictionary<string, object> { { "why", why } }); }
        void ModelReply(object id, Dictionary<string, object> d) { var t = ReplyForTest; if (t != null) t(d); Reply(id, true, d); }
        internal void ForgetForTest() { talk.Clear(); talkLife++; }
        internal void ModelAsk(object id, Dictionary<string, object> a)
        {
            var p = AskModel.Now(); string q = Cut(S(a, "q"), 2000), facts = Cut(S(a, "facts"), 6000), offer = Cut(Program.Plain(S(a, "offer")), 120);
            if (p.Id == "mindbot" || q == "") { ModelReply(id, new Dictionary<string, object> { { "off", true } }); return; }
            string no = AskModel.NotReady(p); if (no != "") { Told(id, no); return; }
            if (talkWith != p.Sig) { talk.Clear(); talkWith = p.Sig; talkLife++; }
            string turn = AskModel.Turn(q, facts, offer);
            if (facts == "" || !p.Leaves || !Cfg.AskAiShow) { SendModel(id, p, turn); return; }
            if (waitingOk.Count >= 5) { Told(id, "too many things are waiting for an answer already"); return; }
            string before = talk.Count == 0 ? "" : "\n\n(" + string.Format(CultureInfo.InvariantCulture, "Earlier in this chat, already sent or received: {0} messages.", talk.Count) + ")";
            waitingOk.Enqueue(new Waiting { Id = id, Call = "model", Args = a, Head = string.Format(L.T("Send this to {0}?"), p.Online ? p.Company : AskModel.Host(p.At)),
                Line = string.Format(L.T("Readings from this PC go with your question, to {0}. This is exactly what is sent."), p.Who), Full = turn + before + "\n\n--- AdeeboMeter's fixed instructions ---\n" + AskModel.Rules, Yes = () => SendModel(id, p, turn), No = () => Told(id, "you chose Not now") });
            asking++; if (showing == null) NextApproval();
        }
        void SendModel(object id, AskModel.Pick p, string turn)
        {
            if (talkWith != p.Sig) { Told(id, "you chose another model"); return; }
            var send = talk.ToList(); send.Add(new[] { "user", turn }); int life = talkLife; HttpWebRequest held = null; var gate = new object(); bool stop = false;
            var job = new AskJob(id, "model", new Dictionary<string, object> { { "who", p.Who } }) { Quiet = true };
            job.Halt = () => { HttpWebRequest h; lock (gate) { stop = true; h = held; } if (h != null) h.Abort(); };
            jobs.Add(job); if (showing == null) stripTick.Start();
            Task.Factory.StartNew(() =>
            {
                AskModel.Said r; try { r = AskModel.Send(p, send, h => { bool now; lock (gate) { held = h; now = stop; } if (now) h.Abort(); }); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ask model: " + e.GetType().Name); r = new AskModel.Said { Why = "something went wrong here" }; } finally { job.Ended.Set(); }
                try
                {
                    if (!IsDisposed) BeginInvoke((Action)(() =>
                    {
                        if (!jobs.Remove(job)) return;   /* stopped: the page knows */
                        if (showing == null) NextApproval();
                        if (!r.Ok) { Program.Log("ask: no answer from " + p.Id + " - " + r.Why); Told(id, r.Why); return; }
                        if (life == talkLife) { talk.Add(new[] { "user", turn }); talk.Add(new[] { "assistant", r.Text }); while (talk.Count > 12 || talk.Count > 2 && talk.Sum(t => t[1].Length) > 24000) talk.RemoveRange(0, 2); }
                        ModelReply(id, new Dictionary<string, object> { { "text", r.Text }, { "who", p.Who }, { "where", p.Online ? "online, with your key" : p.Leaves ? "on your network" : "on this PC" } });
                    }));
                }
                catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
    }
}
