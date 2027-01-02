// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Settings › Intelligence (Adeeb, 2 Jan 2027, as in PDFBrick): who words Ask's answers - MindBot, a local model, Claude or
// Gemini - with its address, its model, the person's own key and a test. What is sent, and when: src/Ask/AskModel.cs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    partial class FullView
    {
        static readonly string[] SetWhere = { "Ollama", "LM Studio", "Another address" }, SetModel = { "Find models", "Type a name" }, SetKey1 = { "Enter key" }, SetKey2 = { "Change key", "Remove key" }, SetTry = { "Test" };
        string modelNote = "", testNote = ""; int modelBusy;   /* what Find models and Test said last; busy: one of them is asking */

        void IntelRows(Action<string, string, string, Func<string>, string[], Func<int>, Action<int>, Func<bool>, string> add)
        {
            const string sec = "Intelligence"; Func<bool> own = () => Cfg.AskOn && Cfg.AskAi != "mindbot", online = () => Cfg.AskOn && AskModel.IsOnline(Cfg.AskAi);
            add(sec, "Ask (pilot)", TagPc, () => Cfg.AskOn ? L.T("On: Ask is in the tray menu, and a problem typed in the search (Ctrl+K) is asked there, in a small window.") : L.T("Off: no Ask window, nothing extra running. The search (Ctrl+K) finds pages, settings and checks, and answers nothing."), SetOnOff, () => Cfg.AskOn ? 0 : 1, i2 => { Cfg.AskOn = i2 == 0; Cfg.Save(); PlaceTop(); if (!Cfg.AskOn) { var w = AskWindow.Current; if (w != null) w.Close(); } }, null, "ask mindbot chat assistant pilot");
            add(sec, "Ask answers with", TagModel, AnswersHelp, AskModel.Names, () => Math.Max(0, Array.IndexOf(AskModel.Ids, Cfg.AskAi)), i => { modelNote = testNote = ""; if (!AskModel.Choose(AskModel.Ids[i])) testNote = Policy.Locked; }, () => Cfg.AskOn, "intelligence ai model llm claude anthropic gemini google local ollama lm studio mindbot chat ask provider");
            add(sec, "Where the local model runs", TagPc, () => string.Format(L.T("Asked at {0}. Only this PC or an address on your own network."), AskModel.Host(Cfg.AskAiAddr)), SetWhere, () => Cfg.AskAiAddr == AskModel.Ollama ? 0 : Cfg.AskAiAddr == AskModel.LmStudio ? 1 : 2, PickWhere, () => Cfg.AskOn && Cfg.AskAi == "local", "ollama lm studio local address port");
            add(sec, "Your key", TagOnline, () => { var p = AskModel.Now(); return AskModel.HasKey(p.Id) ? string.Format(L.T("Saved for {0}, encrypted for your Windows account. It isn't shown again."), p.Company) : string.Format(L.T("None yet. Make one on {0}; using it is billed to your account there."), KeyPage(p.Id)); }, SetKey1, () => -1, i => EnterKey(), () => online() && !AskModel.HasKey(Cfg.AskAi), "api key claude gemini");
            add(sec, "Saved key", TagOnline, () => string.Format(L.T("Saved for {0}, encrypted for your Windows account. It isn't shown again."), AskModel.Now().Company), SetKey2, () => -1, i => { if (i == 0) EnterKey(); else { AskModel.SetKey(Cfg.AskAi, ""); testNote = modelNote = ""; } }, () => online() && AskModel.HasKey(Cfg.AskAi), "api key claude gemini remove");
            add(sec, "Model", TagModel, () => { var p = AskModel.Now(); return (p.Model == "" ? L.T("None chosen yet.") : string.Format(L.T("Now: {0}."), p.Model)) + (modelNote == "" ? "" : " " + modelNote); }, SetModel, () => -1, i => { if (i == 0) FindModels(); else TypeModel(); }, own, "model name llama qwen gemma opus sonnet haiku flash");
            add(sec, "Show what is sent first", TagPc, () => Cfg.AskAiShow ? L.T("On: when this PC's readings would leave it with your question, Ask shows the exact text and waits for Send.") : L.T("Off: readings that fit your question go along without asking."), SetOnOff, () => Cfg.AskAiShow ? 0 : 1, i => { Cfg.AskAiShow = i == 0; Cfg.Save(); var c = AskModel.Changed; if (c != null) c(); }, () => own() && AskModel.Now().Leaves, "privacy readings send approve");
            add(sec, "Try it", TagModel, () => testNote != "" ? testNote : L.T("Sends one short line, \"Reply with the single word OK.\", and shows what comes back."), SetTry, () => -1, i => TryModel(), own, "test model connection");
        }
        static string ModelTag() { var p = AskModel.Now(); return p.Online ? TagOnline : p.Leaves ? TagLan : TagPc; }   /* where the chosen model is asked */
        static string KeyPage(string id) { return id == "claude" ? "platform.claude.com" : "aistudio.google.com"; }
        string AnswersHelp()
        {
            var p = AskModel.Now(); if (p.Id == "mindbot") return L.T("MindBot: built in, on this PC. It sends nothing and understands English.") + (testNote == "" ? "" : " " + L.T(testNote));
            string t = p.Online ? string.Format(L.T("What you type in Ask goes to {0}, with your own key."), p.Company) : p.Leaves ? string.Format(L.T("What you type in Ask goes to {0} on your network."), AskModel.Host(p.At)) : L.T("A model in Ollama or LM Studio on this PC. What you type stays here.");
            return t + " " + L.T("AdeeboMeter still does the measuring, and answers itself when the model can't.");
        }
        void PickWhere(int i)
        {
            string at = i == 0 ? AskModel.Ollama : i == 1 ? AskModel.LmStudio : Ask(L.T("The local model's address, such as 192.168.1.20:11434"), i == 2 && Cfg.AskAiAddr != AskModel.Ollama && Cfg.AskAiAddr != AskModel.LmStudio ? Cfg.AskAiAddr : "", false, 80); if (at == null) return;
            at = AskModel.CleanAddr(at); if (at == "") { modelNote = L.T("That isn't an address on this PC or your own network, so it wasn't saved."); return; }
            Cfg.AskAiAddr = at; Cfg.Save(); modelNote = testNote = ""; var c = AskModel.Changed; if (c != null) c();
        }
        void EnterKey()
        {
            string id = Cfg.AskAi; string k = Ask(string.Format(L.T("Your {0} key. It is kept encrypted on this PC and sent only to {1}."), AskModel.Of(id).Name, AskModel.Of(id).Company), "", true, 400); if (k == null) return;
            testNote = AskModel.SetKey(id, k) ? "" : L.T("The key couldn't be saved."); modelNote = ""; settingsCanvas.Invalidate();
        }
        void TypeModel()
        {
            string id = Cfg.AskAi, m = Ask(L.T("The model's name, as its maker writes it"), AskModel.ModelOf(id), false, 120); if (m == null) return;
            if (!AskModel.ModelOk(m)) { modelNote = L.T("That isn't a model's name."); return; } AskModel.SetModel(id, m); modelNote = testNote = "";
        }
        // asked on a worker: the page stays alive, and an answer for a choice since changed is dropped
        void Asking<T>(Action<string> say, Func<AskModel.Pick, T> ask, Action<T> then)
        {
            if (System.Threading.Interlocked.Exchange(ref modelBusy, 1) == 1) return; var p = AskModel.Now(); say(L.T("Asking...")); settingsCanvas.Invalidate();
            Task.Factory.StartNew(() =>
            {
                T r = default(T); try { r = ask(p); } finally { System.Threading.Interlocked.Exchange(ref modelBusy, 0); }
                try { BeginInvoke((Action)(() => { if (AskModel.Now().Sig == p.Sig) then(r); else say(""); settingsCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        void FindModels()
        {
            var at = Cursor.Position; string id = Cfg.AskAi, why = "";
            Asking(s => modelNote = s, p => AskModel.Models(p, out why), l =>
            {
                modelNote = l.Count == 0 ? string.Format(L.T("No list: {0}."), why) : ""; if (l.Count == 0) return;
                var m = Menus.Make(); foreach (var n in l.Take(40)) { string n1 = n; var it = new ToolStripMenuItem(n.Replace("&", "&&")); it.Checked = n == AskModel.ModelOf(id); it.Click += delegate { AskModel.SetModel(id, n1); testNote = modelNote = ""; settingsCanvas.Invalidate(); }; m.Items.Add(it); }
                Menus.LetGo(m); m.Show(at);
            });
        }
        void TryModel()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Asking(s => testNote = s, p => AskModel.Send(p, new List<string[]> { new[] { "user", "Reply with the single word OK." } }, null), r => testNote = r.Ok ? string.Format(L.T("It answered in {0} s: {1}"), (sw.ElapsedMilliseconds / 1000.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture), Draw.Trunc(r.Text.Replace('\n', ' '), 80)) : string.Format(L.T("It didn't answer: {0}."), r.Why));
        }
    }
}
