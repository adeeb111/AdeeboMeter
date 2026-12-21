// Ask: offline voice (20 Dec 2026, as VeraXfer's Ask has it). MindBot's speech engine (mindbot/speech, Vosk) is WebAssembly,
// which V8's lite mode turns off: with voice on in Ask's Settings (Cfg.AskVoice, as the page last said), Ask's browser
// starts without lite mode; off, it stays lean. The English pack is the one file voice fetches: a fixed address, size and
// SHA-256 here, not taken from the page, fetched only when voice is on and Mic is pressed, kept in DataDir\ask-voice and
// served read only on its own name. The page checks it again before it keeps it. The microphone is allowed for Ask's own
// page only, and only with voice on (WebView2Host's permission handler); every other permission is refused.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    sealed partial class AskWindow
    {
        /* MindBot's ENGLISH pack (src/sdk/speech.ts) */
        const string VoiceUrl = "https://ccoreilly.github.io/vosk-browser/models/vosk-model-small-en-us-0.15.tar.gz";
        const long VoiceBytes = 41184862;
        const string VoiceSha = "f0b24bb92a48ca575b6a96500d6b543f0f079c573dfe85bbe16001fc0404e1d8";
        const string VoiceFile = "english.tar.gz";
        internal static string VoiceFolder { get { return Path.Combine(Program.DataDir, "ask-voice"); } }
        static readonly object voiceLock = new object();

        /* the view about to start: with voice on, WebAssembly and the pack's folder */
        void VoiceView(WebView2Host v)
        {
            bool on = Cfg.AskVoice;
            if (on) try { Directory.CreateDirectory(VoiceFolder); } catch (Exception x) { if (!(x is IOException || x is UnauthorizedAccessException)) throw; }
            v.Voice = on; v.VoiceFolder = VoiceFolder;
        }

        /* what the page says that isn't a call: voice on or off, an error in the page, a line to or from another app */
        bool PageSaid(string t, Dictionary<string, object> m)
        {
            if (t == "voice") { object on; VoiceSwitch(m.TryGetValue("on", out on) && on is bool && (bool)on); return true; }
            if (t == "mic") { object on; micOn = m.TryGetValue("on", out on) && on is bool && (bool)on; micAt = DateTime.UtcNow; return true; }   /* the microphone is listening: Ask doesn't rest (Rest) */
            if (t == "error") { Program.Log("ask page: " + new string(S(m, "text").Where(c => !char.IsControl(c)).Take(300).ToArray())); return true; }
            if (t == "appLine") { AppLine(S(m, "id"), S(m, "line")); return true; }
            if (t == "appClose") { AppClose(S(m, "id")); return true; }
            return false;
        }

        /* voice was turned on or off in Ask's Settings: remembered, and the browser starts again the way voice needs (once;
           never while a check runs, a yes is asked or an agent waits - the next start picks it up) */
        void VoiceSwitch(bool on)
        {
            if (Cfg.AskVoice != on) { Cfg.AskVoice = on; Cfg.Save(); Program.Log("ask: voice " + (on ? "on" : "off")); }
            if (view == null || view.Voice == on || Bench || working > 0 || showing != null || doorQueue.Count > 0 || doorWaiting > 0) return;
            uint pid = view.BrowserPid;
            CloseView(); pageReady = false;
            Program.Log(on ? "ask: voice on - Ask's browser starts again with WebAssembly" : "ask: voice off - Ask's browser starts again lean");
            Task.Factory.StartNew(() =>
            {
                /* the runtime keeps the arguments of a browser still running: the new one starts once the old one is gone */
                if (pid != 0)
                    try { using (var p = Process.GetProcessById((int)pid)) p.WaitForExit(8000); }
                    catch (Exception x) { if (!(x is ArgumentException || x is InvalidOperationException || x is System.ComponentModel.Win32Exception)) throw; }
                try { if (!IsDisposed) BeginInvoke((Action)(() => { if (IsDisposed || kept == null || view != null || resting) return; waking = true; StartView(kept); })); }
                catch (InvalidOperationException) { }
            });
        }

        /* the page asks for the voice pack (the first Mic press): fetched once, kept only if it is MindBot's, then read by the
           page from the voice address */
        void VoicePack(object id)
        {
            if (view == null || !view.Voice) { Reply(id, false, "Turn on Voice in Ask's Settings first."); return; }
            Off(id, () =>
            {
                lock (voiceLock)
                {
                    string path = Path.Combine(VoiceFolder, VoiceFile);
                    if (!VoiceHave(path)) VoiceGet(path);
                    if (!VoiceHave(path)) throw new InvalidDataException("That is not the voice pack.");
                    return new Dictionary<string, object> { { "url", WebView2Host.VoiceOrigin + VoiceFile } };
                }
            });
        }

        static bool VoiceHave(string path)
        {
            var fi = new FileInfo(path);
            if (!fi.Exists || fi.Length != VoiceBytes || (fi.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            using (var f = File.OpenRead(path)) using (var h = System.Security.Cryptography.SHA256.Create()) return Hex(h.ComputeHash(f)) == VoiceSha;
        }
        static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

        static void VoiceGet(string path)
        {
            Directory.CreateDirectory(VoiceFolder);
            string part = path + ".part";
            Program.Log("ask: getting the voice pack (" + (VoiceBytes / 1048576) + " MB, once)");
            var deadline = DateTime.UtcNow.AddMinutes(30);
            try
            {
                using (var r = HttpSmall.SameSite(new Uri(VoiceUrl), deadline, u => { var q = (HttpWebRequest)WebRequest.Create(u); q.Timeout = 30000; q.ReadWriteTimeout = 30000; q.UserAgent = "AdeeboMeter/" + Program.Version; q.Proxy = HttpSmall.Proxy(); return q; }))
                {
                    if ((int)r.StatusCode != 200) throw new InvalidDataException("The voice pack could not be fetched (" + (int)r.StatusCode + ").");
                    using (var s = r.GetResponseStream()) using (var f = File.Create(part)) using (var h = System.Security.Cryptography.SHA256.Create())
                    {
                        var buf = new byte[81920]; long n = 0; int k;
                        while ((k = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            n += k; if (n > VoiceBytes) throw new InvalidDataException("That is not the voice pack.");
                            if (DateTime.UtcNow > deadline) throw new InvalidDataException("The voice pack took too long. Press Mic to try again.");
                            f.Write(buf, 0, k); h.TransformBlock(buf, 0, k, null, 0);
                        }
                        h.TransformFinalBlock(buf, 0, 0);
                        if (n != VoiceBytes) throw new InvalidDataException("The voice pack did not arrive whole. Press Mic to try again.");
                        if (Hex(h.Hash) != VoiceSha) throw new InvalidDataException("That is not the voice pack.");
                    }
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(part, path);
                Program.Log("ask: the voice pack is here");
            }
            catch (WebException e) { DropPart(part); throw new InvalidDataException("The voice pack could not be fetched: " + HttpSmall.Why(e)); }
            catch (Exception) { DropPart(part); throw; }
        }
        static void DropPart(string part) { try { if (File.Exists(part)) File.Delete(part); } catch (Exception x) { if (!(x is IOException || x is UnauthorizedAccessException)) throw; } }
    }
}
