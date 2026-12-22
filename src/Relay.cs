// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== sending a report (Adeeb, 14 Nov: "no GitHub login")
    // A bug report, feedback or a Hall of Fame card goes to AdeeboMeter's relay (tools/relay/worker.js, a Cloudflare
    // Worker) which files it - nobody needs an account. Only ever when the person presses Send, after seeing exactly what
    // goes; never when online lookups are turned off by IT. Without the internet it waits in "outbox" and goes the next
    // time AdeeboMeter starts online (at most 3 kept, each at most 7 days).
    static class Relay
    {
        public const string Url = "https://adeebometer-relay.orkoadeeb.workers.dev/send";   /* tools/relay/worker.js on Cloudflare */
        public static bool Ready { get { return !Policy.NoOnline; } }   /* bug-hunt L-294: Url is a constant - only the policy decides */
        public sealed class Result { public bool Ok, Queued, Thrown, Known; public int Number, Code; public string Why = ""; }   /* Code: the HTTP status when the relay refused */

        // one JSON object, built by hand (no library): kind bug / feedback / hof
        public static string Json(string kind, string title, string body, Dictionary<string, string> card)
        {
            var sb = new StringBuilder("{");
            Action<string, string> put = (k, v) => { if (sb.Length > 1) sb.Append(','); sb.Append('"').Append(k).Append("\":\"").Append(Esc(v)).Append('"'); };
            put("kind", kind); put("from", "app"); put("version", Program.Version);
            put("title", title ?? ""); put("body", body ?? "");
            put("rid", Guid.NewGuid().ToString("N").Substring(0, 24));   /* hunters15 R-ML1: kept in the outbox copy, so a resend is recognised, not filed twice */
            if (card != null) { sb.Append(",\"card\":{"); bool first = true; foreach (var kv in card) { if (!first) sb.Append(','); first = false; sb.Append('"').Append(Esc(kv.Key)).Append("\":\"").Append(Esc(kv.Value)).Append('"'); } sb.Append('}'); }
            return sb.Append('}').ToString();
        }
        static string Esc(string s)
        {
            /* the report keeps its lines and tabs; other control characters (and \r) are dropped, as before - then the one JSON writer */
            string clean = new string((s ?? "").Where(c => c == '\n' || c == '\t' || c >= 0x20).ToArray());
            string w = global::AdeeboMeter.Json.Write(clean); return w.Substring(1, w.Length - 2).Replace("\\u000a", "\\n").Replace("\\u0009", "\\t");
        }   /* 19 Dec (T13-8): the one JSON writer - controls, <>&, line separators and every surrogate escaped, never a lone half left raw */
        // what the outbox keeps: a bug report's or feedback's own words (title, body) cleaned of names, paths and addresses;
        // everything else as it was. Review: scrubbing the whole JSON broke Hall of Fame cards (a name equal to the PC name,
        // "J.Smith" taken for a host) and could break the JSON itself (a path running into an escaped quote). A card is never touched.
        internal static string ForDisk(string json)
        {
            var d = AdeeboMeter.Json.Parse(json ?? "") as Dictionary<string, object>;
            if (d == null) return BugReport.Scrub(json);   /* never one of ours - cleaned whole, as before */
            object kv; string kind = d.TryGetValue("kind", out kv) ? kv as string : null;
            if (kind != "bug" && kind != "feedback") return json;
            var sb = new StringBuilder("{");
            foreach (var p in d)
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append('"').Append(Esc(p.Key)).Append("\":");
                var sv = p.Value as string; var dv = p.Value as Dictionary<string, object>;
                if (sv != null) sb.Append('"').Append(Esc(p.Key == "title" || p.Key == "body" ? BugReport.Scrub(sv) : sv)).Append('"');
                else if (dv != null) { sb.Append('{'); bool first = true; foreach (var c in dv) { if (!first) sb.Append(','); first = false; sb.Append('"').Append(Esc(c.Key)).Append("\":\"").Append(Esc(Convert.ToString(c.Value, CultureInfo.InvariantCulture))).Append('"'); } sb.Append('}'); }
                else if (p.Value is bool) sb.Append((bool)p.Value ? "true" : "false");
                else if (p.Value is double) sb.Append(((double)p.Value).ToString("R", CultureInfo.InvariantCulture));
                else sb.Append("null");
            }
            return sb.Append('}').ToString();
        }
        // send now (on a worker thread); offline or the relay unreachable: kept in the outbox and sent later
        public static void Send(string json, Action<Result> done)
        {
            new Thread(() =>
            {
                Result r;
                try { r = Post(json); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; r = new Result { Why = e.Message, Thrown = true }; }
                if (!r.Ok && (r.Why == "offline" || Retryable(r) || r.Thrown)) {   /* 19 Dec (H7-9): an unexpected failure is kept to send later too, never dropped */ r.Queued = Keep(ForDisk(json)); if (!r.Queued) r.Why = "couldn't keep it to send later"; }   /* cleaned before it touches the disk */
                if (done != null) done(r);
            }) { IsBackground = true, Name = "relay" }.Start();
        }
        static Result Post(string json)
        {
            if (!Ready) return new Result { Why = Policy.NoOnline ? "turned off by your IT team" : "not set up yet" };
            if (Encoding.UTF8.GetByteCount(json) > 11000) return new Result { Why = "too long" };   /* bytes, as the relay counts them */
            try
            {
                var q = (HttpWebRequest)WebRequest.Create(Url); q.Method = "POST"; q.ContentType = "application/json"; q.Timeout = 15000; q.ReadWriteTimeout = 15000;
                q.UserAgent = "AdeeboMeter/" + Program.Version; q.Proxy = HttpSmall.Proxy();
                var b = Encoding.UTF8.GetBytes(json); q.ContentLength = b.Length;
                using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length);
                string body; using (var rs = (HttpWebResponse)q.GetResponse()) using (var rd = new StreamReader(rs.GetResponseStream())) body = Head(rd);
                return Answer(body, 0);
            }
            catch (WebException e)
            {
                var hr = e.Response as HttpWebResponse;
                if (hr == null) return new Result { Why = "offline" };   /* no answer at all: try again later */
                string body = ""; try { using (var rd = new StreamReader(hr.GetResponseStream())) body = Head(rd); } catch (IOException) { }
                return Answer(body, (int)hr.StatusCode);
            }
        }
        // security recheck SECN-3: the relay's answer is a few dozen characters - read 16 KB at most, so a broken or hostile relay can't fill memory
        static string Head(StreamReader rd) { var cb = new char[16384]; int n = Toolkit.ReadSome(rd, cb, 20000); return new string(cb, 0, n); }
        // gaps4: the relay always answers {"ok":...}. A page without it came from something in between (a hotel sign-in page, a proxy) -
        // that is "offline", so the report waits; it used to be put aside as refused by the server
        internal static Result Answer(string body, int code)
        {
            var r = Parse(body); r.Code = code; if (!r.Known) { r.Why = "offline"; return r; }
            if (!r.Ok && r.Why == "" && code != 0) r.Why = "the relay said " + code; return r;
        }
        // {"ok":true,"number":42} or {"ok":false,"why":"..."}
        internal static Result Parse(string body)
        {
            var r = new Result(); body = body ?? "";
            // bug-hunt L-292: the "ok" field itself, read as JSON - never the words "ok":true anywhere in the text
            object okv; var d = AdeeboMeter.Json.Parse(body) as Dictionary<string, object>; r.Known = d != null && d.TryGetValue("ok", out okv) && okv is bool; r.Ok = r.Known && (bool)d["ok"];
            // QA 29 Nov (attack L-2): "number" and "why" are read from the same parsed object - never a match anywhere in the text
            object nv, wv;
            if (d != null && d.TryGetValue("number", out nv) && nv is double && (double)nv >= 0 && (double)nv <= 999999999 && (double)nv == Math.Floor((double)nv)) r.Number = (int)(double)nv;
            if (d != null && d.TryGetValue("why", out wv) && wv is string) r.Why = ((string)wv).Length > 200 ? ((string)wv).Substring(0, 200) : (string)wv;
            return r;
        }

        // ---------- the outbox: reports written while offline
        static string Box { get { return Path.Combine(Program.DataDir, "outbox"); } }
        public static int Waiting { get { try { return Directory.Exists(Box) ? new DirectoryInfo(Box).GetFiles("*.json").Length : 0; } catch (IOException) { return 0; } catch (UnauthorizedAccessException) { return 0; } } }
        public static string WaitingText() { try { return Directory.Exists(Box) ? string.Join("\n\n---\n\n", new DirectoryInfo(Box).GetFiles("*.json").OrderBy(f => f.Name).Select(f => SafeFile.ReadText(f.FullName, 2 << 20)).ToArray()) : ""; } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; } }
        public static bool DropWaiting() { try { if (Directory.Exists(Box)) foreach (var f in new DirectoryInfo(Box).GetFiles("*.json")) f.Delete(); return true; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        static bool Keep(string json)
        {
            try
            {
                Directory.CreateDirectory(Box);
                var old = new DirectoryInfo(Box).GetFiles("*.json").OrderBy(f => f.LastWriteTimeUtc).ToList();
                /* 19 Dec (T60-2): the same report pressed twice is kept once, and a full outbox refuses the new one (the caller says so)
                   instead of silently deleting a report the user was told would go */
                foreach (var f in old) { try { if (File.ReadAllText(f.FullName) == json) return true; } catch (IOException) { } }
                if (old.Count >= 3) return false;
                SafeFile.WriteText(Path.Combine(Box, DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".json"), json);   /* 19 Dec (H7-8): two in the same millisecond both kept */   /* bug-hunt L-293: never a half-written report */
                return true;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return false; }
        }
        // at start (once online): send what waited; a week-old report is dropped
        // a 5xx or 429 from the relay is a busy moment, not a refusal: the report waits in the outbox instead of being dropped
        // 20 Dec: by the status code - the relay always gives its own reason, so the old "the relay said 503" text never matched
        static bool Retryable(Result r) { return r.Code >= 500 || r.Code == 429; }
        public static void Flush()
        {
            if (!Ready) return;
            new Thread(() =>
            {
                try
                {
                    if (!Directory.Exists(Box)) return;
                    foreach (var f in new DirectoryInfo(Box).GetFiles("*.json").OrderBy(x => x.Name))
                    {
                        if ((DateTime.UtcNow - f.LastWriteTimeUtc).TotalDays > 7) { f.Delete(); continue; }
                        if (f.Length > 2 << 20) { f.Delete(); Program.Log("outbox: dropped an oversized file"); continue; }   /* hunters17: a report is never 2 MB - an out-of-memory here would end the app */
                        var r = Post(File.ReadAllText(f.FullName));
                        if (r.Why == "offline" || Retryable(r)) return;   /* still no internet, or the relay busy for a moment (bug-hunt M-24): next time */
                        if (r.Ok) { f.Delete(); Program.Log("outbox: sent #" + r.Number); continue; }
                        // hunt-5: refused for good - kept in outbox\not-sent (with the reason) and said once, not deleted in silence:
                        // a Hall of Fame card's claim lives only in this file
                        string keep = Path.Combine(Box, "not-sent"); Directory.CreateDirectory(keep);
                        string to = Path.Combine(keep, f.Name); if (File.Exists(to)) File.Delete(to); f.MoveTo(to);
                        File.WriteAllText(Path.ChangeExtension(to, ".why.txt"), r.Why ?? "");
                        Program.Log("outbox: not sent (" + r.Why + ") - kept in " + keep);
                        Alerts.Raise("outbox", "report", 1, "A report you sent wasn't accepted", "The server said: " + r.Why + ". The report is kept in outbox\\not-sent in AdeeboMeter's data folder.", "", "", 60 * 24);
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("outbox: " + e.Message); }
            }) { IsBackground = true, Name = "outbox" }.Start();
        }
    }
}
