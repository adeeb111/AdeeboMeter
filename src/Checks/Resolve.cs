// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace AdeeboMeter
{
    // Name lookups with a deadline. Windows' own Dns.GetHostAddresses has none: with a VPN's DNS server out of reach one
    // dead name holds the thread 10-15 s, and a loop over names multiplies it. These wait at most ms; only Strict throws.
    static class Resolve
    {
        // DNS rebinding: an assistant's destination is judged by its address (Mcp.HomeBlocked), then the check looks the name up
        // again - and a name's owner can answer with a home address that time. So while an assistant's request runs, every lookup
        // of a name it gave leaves home addresses out. Kept per request: it follows the check onto its own threads, nobody else's.
        static readonly System.Threading.AsyncLocal<System.Collections.Generic.HashSet<string>> guarded = new System.Threading.AsyncLocal<System.Collections.Generic.HashSet<string>>();
        internal static void GuardStart() { guarded.Value = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase); }
        internal static void GuardEnd() { guarded.Value = null; }
        internal static void GuardAdd(string host) { var g = guarded.Value; if (g != null) lock (g) g.Add(Plain(host)); }
        internal static bool Guarded(string host) { var g = guarded.Value; if (g == null || string.IsNullOrEmpty(host)) return false; lock (g) return g.Contains(Plain(host)); }
        static string Plain(string h) { h = (h ?? "").Trim().TrimEnd('.'); if (h.Any(c => c > 127)) try { h = new System.Globalization.IdnMapping().GetAscii(h); } catch (ArgumentException) { } return h; }
        internal static IPAddress[] Allowed(string host, IPAddress[] a)
        {
            a = Uniq(a); if (a.Length == 0 || !Guarded(host)) return a;
            var ok = a.Where(x => !Mcp.Home(x)).ToArray(); if (ok.Length < a.Length) Program.Log("mcp: a name now points at the home network - that address isn't used");
            return ok;
        }
        // the same for a web request, which looks the name up itself: judged when it connects. A proxy does its own lookup.
        internal static void GuardWeb(HttpWebRequest q)
        {
            Uri u = q.RequestUri, via = null; if (!Guarded(u.DnsSafeHost)) return;
            try { via = q.Proxy != null ? q.Proxy.GetProxy(u) : null; } catch (Exception e) { if (!(e is WebException || e is InvalidOperationException)) throw; }
            if (via == null || via == u) q.ServicePoint.BindIPEndPointDelegate = (sp, remote, retry) => { if (remote != null && Mcp.Home(remote.Address)) throw new WebException(u.Host + " points to a private address - not opened"); return null; };
        }
        internal static Func<string, System.Threading.Tasks.Task<IPAddress[]>> Ask = h => Dns.GetHostAddressesAsync(h);   /* the self-test answers instead of DNS */

        // the addresses of a name - empty when it doesn't resolve or runs out of time; an IP literal comes back at once, no DNS
        public static IPAddress[] Addresses(string host) { return Addresses(host, 5000); }
        public static IPAddress[] Addresses(string host, int ms)
        {
            if (host == null) return new IPAddress[0];
            IPAddress ip; if (IPAddress.TryParse(host.Trim('[', ']'), out ip)) return new[] { ip };
            if (Stuck.DnsFull) return new IPAddress[0];   /* lookups are piling up on a dead DNS server: no more threads for it */
            try { var t = Ask(host); if (!t.Wait(ms)) { Stuck.LetGo(t, true, host); return new IPAddress[0]; } return Allowed(host, t.Result); }
            catch (AggregateException) { return new IPAddress[0]; } catch (SocketException) { return new IPAddress[0]; } catch (ArgumentException) { return new IPAddress[0]; }
        }

        // as Addresses, but a failure throws as Dns.GetHostAddresses did (the real SocketException, or TimedOut at the deadline) -
        // for callers that show the error's text or tell "no such name" from "DNS didn't answer"
        public static IPAddress[] Strict(string host) { return Strict(host, 5000); }
        // 19 Dec (H4-19): what a failed lookup means, in words - "doesn't exist" only when DNS said so, never for a timeout
        public static string Why(SocketException e)
        {
            switch (e.SocketErrorCode)
            {
                case SocketError.HostNotFound: case SocketError.NoData: return "the name doesn't resolve";
                case SocketError.TimedOut: case SocketError.TryAgain: return "DNS didn't answer in time";
                default: return "the name couldn't be looked up (" + e.SocketErrorCode + ")";
            }
        }
        public static IPAddress[] Strict(string host, int ms)
        {
            if (host == null) throw new ArgumentNullException("host");
            IPAddress ip; if (IPAddress.TryParse(host.Trim('[', ']'), out ip)) return new[] { ip };
            if (Stuck.DnsFull) throw new SocketException((int)SocketError.TimedOut);
            var t = Ask(host);
            try { if (!t.Wait(ms)) { Stuck.LetGo(t, true, host); throw new SocketException((int)SocketError.TimedOut); } }
            catch (AggregateException ae)
            {
                var inner = ae.Flatten().InnerException;
                if (inner is SocketException) throw (SocketException)inner;
                if (inner is ArgumentException) throw (ArgumentException)inner;
                throw new SocketException((int)SocketError.NoRecovery);
            }
            var got = Allowed(host, t.Result); if (got.Length == 0 && t.Result.Length > 0) throw new SocketException((int)SocketError.HostNotFound);
            return got;
        }
        /* 19 Dec (T137-1, T139-1): a resolver can repeat an address - every cap after this counts distinct ones */
        public static IPAddress[] Uniq(IPAddress[] a) { return a == null ? new IPAddress[0] : a.Distinct().ToArray(); }

        // the full entry (HostName, aliases, addresses) - null when it fails or runs out of time; an IP gives its reverse name
        public static IPHostEntry Entry(string host) { return Entry(host, 5000); }
        public static IPHostEntry Entry(string host, int ms)
        {
            if (string.IsNullOrEmpty(host)) return null;
            if (Stuck.DnsFull) return null;
            try { var t = Dns.GetHostEntryAsync(host); if (!t.Wait(ms)) { Stuck.LetGo(t, true, host); return null; } return t.Result; }
            catch (AggregateException) { return null; } catch (SocketException) { return null; } catch (ArgumentException) { return null; }
        }
        public static IPHostEntry Entry(IPAddress ip, int ms)
        {
            if (ip == null) return null;
            if (Stuck.DnsFull) return null;
            try { var t = Dns.GetHostEntryAsync(ip); if (!t.Wait(ms)) { Stuck.LetGo(t, true, ip.ToString()); return null; } return t.Result; }
            catch (AggregateException) { return null; } catch (SocketException) { return null; } catch (ArgumentException) { return null; }
        }
    }
}
