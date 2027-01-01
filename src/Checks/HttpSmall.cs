// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.IO;
using System.Net;
using System.Text;

namespace AdeeboMeter
{
    // One small, careful GET for the day's numbers, the weather and sports: the timeouts are set before the request goes out
    // (R2-11: setting one after is refused), the size is capped while reading - never after reading it all (AM-CG-127/165) -
    // and the whole answer has a total deadline.
    static class HttpSmall
    {
        // SEC-06 (security hunt): redirects are followed by hand, and only on the same site and never from https down to http -
        // so no request (and no key header) ever goes to a host that wasn't asked for, instead of refusing the data afterwards
        public static HttpWebResponse SameSite(Uri u, Func<Uri, HttpWebRequest> make) { return SameSite(u, make, DateTime.MaxValue); }
        public static HttpWebResponse SameSite(Uri u, DateTime deadline, Func<Uri, HttpWebRequest> make) { return SameSite(u, make, deadline); }
        /* 19 Dec (T62-4): the same port too (a key header never goes to another service on the host), except http -> https on their usual ports;
           (T63-5): one deadline for every hop - each request waits only what's left of it */
        public static HttpWebResponse SameSite(Uri u, Func<Uri, HttpWebRequest> make, DateTime deadline)
        {
            string host = u.Host; bool secure = u.Scheme == "https"; int port = u.Port; bool defPort = u.IsDefaultPort;
            for (int hop = 0; hop <= 3; hop++)
            {
                var q = make(u); q.AllowAutoRedirect = false; HttpWebResponse r;
                if (deadline != DateTime.MaxValue) { int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds; if (left <= 0) throw new InvalidDataException("answer too slow"); q.Timeout = Math.Min(q.Timeout, left); q.ReadWriteTimeout = Math.Min(q.ReadWriteTimeout, left); }
                try { r = (HttpWebResponse)q.GetResponse(); }
                catch (WebException we) { var er = we.Response as HttpWebResponse; if (er == null || (int)er.StatusCode < 300 || (int)er.StatusCode >= 400) throw; r = er; }
                int code = (int)r.StatusCode; string loc = r.Headers["Location"];
                if (code < 300 || code >= 400 || loc == null) return r;
                r.Close(); Uri next;
                if (!Uri.TryCreate(u, loc, out next) || !string.Equals(next.Host, host, StringComparison.OrdinalIgnoreCase) || (secure && next.Scheme != "https") || (next.Scheme != "https" && next.Scheme != "http") || !(next.Port == port || (!secure && next.Scheme == "https" && defPort && next.IsDefaultPort)))
                    throw new InvalidDataException("the site redirected somewhere else (" + (next != null ? next.Host : "?") + ") - not followed");   /* bug-hunt L-39, before the request now */
                u = next;
            }
            throw new InvalidDataException("too many redirects");
        }
        // a compressed answer this Windows can't unpack (a filter or proxy re-encoding it) gets one more try, uncompressed (24 Nov)
        public static string Get(string url, int maxKb, string header, string value)
        {
            try { return Get1(url, maxKb, header, value, false); }
            catch (InvalidDataException e) { if (e.Message.IndexOf("decod", StringComparison.OrdinalIgnoreCase) < 0 && e.Message.IndexOf("magic number", StringComparison.OrdinalIgnoreCase) < 0) throw; return Get1(url, maxKb, header, value, true); }
        }
        static string Get1(string url, int maxKb, string header, string value, bool plain)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            using (var r = SameSite(new Uri(url), deadline, x => { var q = (HttpWebRequest)WebRequest.Create(x); q.Timeout = 10000; q.ReadWriteTimeout = 10000; q.UserAgent = "AdeeboMeter/" + Program.Version; q.Proxy = Proxy(); if (plain) q.Headers[HttpRequestHeader.AcceptEncoding] = "identity"; else q.AutomaticDecompression = DecompressionMethods.GZip;   /* gzip only: .NET Framework reads "deflate" as raw deflate, so a server sending zlib-wrapped deflate failed with "Found invalid data while decoding" (the weather search, 24 Nov) */ if (header != null) q.Headers[header] = value; return q; }))
            using (var s = r.GetResponseStream())
            {
                // 19 Dec (H10-16): read into a buffer that grows with the answer - a big cap no longer costs its whole size up front
                long cap = (long)maxKb * 1024; var ms = new MemoryStream(); var chunk = new byte[65536]; int n;
                while ((n = s.Read(chunk, 0, chunk.Length)) > 0)
                {
                    if (ms.Length + n > cap) throw new InvalidDataException("answer too large");
                    ms.Write(chunk, 0, n); if (DateTime.UtcNow > deadline) throw new InvalidDataException("answer too slow");
                }
                return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            }
        }
        public static string Get(string url, int maxKb) { return Get(url, maxKb, null, null); }
        // Windows' proxy, signed in as you: a company proxy that asks who you are (407) gets your Windows sign-in, as Edge does
        // a proxy is set for ordinary web addresses (About says what that means)
        // asked on a worker at most once a minute (a proxy script can take seconds) - pages read the last answer
        static volatile bool proxyV; static DateTime proxyAt = DateTime.MinValue; static int proxyBusy;
        public static bool ProxyInUse()
        {
            if ((DateTime.UtcNow - proxyAt).TotalSeconds > 60 && System.Threading.Interlocked.Exchange(ref proxyBusy, 1) == 0)
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { var p = WebRequest.GetSystemWebProxy(); var u = new Uri("https://www.microsoft.com/"); proxyV = p != null && !p.IsBypassed(u) && p.GetProxy(u) != u; }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; proxyV = false; }
                    finally { proxyAt = DateTime.UtcNow; System.Threading.Interlocked.Exchange(ref proxyBusy, 0); }
                });
            return proxyV;
        }
        public static IWebProxy Proxy() { var p = WebRequest.GetSystemWebProxy(); if (p != null) p.Credentials = CredentialCache.DefaultCredentials; return p; }
        // why a request failed, in words (the weather place search said only "couldn't reach")
        public static string Why(Exception e)
        {
            var we = e as WebException; var hr = we != null ? we.Response as HttpWebResponse : null;
            if (hr != null) return (int)hr.StatusCode == 407 ? "a proxy asked for a sign-in (407)" : "it answered " + (int)hr.StatusCode;
            if (we != null) switch (we.Status)
                {
                    case WebExceptionStatus.NameResolutionFailure: return "its name didn't resolve - DNS, or blocked on this network";
                    case WebExceptionStatus.ProxyNameResolutionFailure: return "the proxy's name didn't resolve";
                    case WebExceptionStatus.Timeout: return "no answer in 10 s";
                    case WebExceptionStatus.TrustFailure: case WebExceptionStatus.SecureChannelFailure: return "the secure connection failed - this PC's clock may be wrong, the site's certificate may be bad, or something on this PC or network opens HTTPS";
                    case WebExceptionStatus.ConnectFailure: return "the connection was refused or blocked";
                    default: return we.Status.ToString();
                }
            if (e is InvalidDataException) return e.Message;   /* our own reasons ("redirected somewhere else", "answer too large") - not just the type (24 Nov: the weather search said only "InvalidDataException") */
            return e.GetType().Name;
        }
    }
}
