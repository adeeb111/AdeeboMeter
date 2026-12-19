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
        // the addresses of a name - empty when it doesn't resolve or runs out of time; an IP literal comes back at once, no DNS
        public static IPAddress[] Addresses(string host) { return Addresses(host, 5000); }
        public static IPAddress[] Addresses(string host, int ms)
        {
            if (host == null) return new IPAddress[0];
            IPAddress ip; if (IPAddress.TryParse(host.Trim('[', ']'), out ip)) return new[] { ip };
            if (Stuck.DnsFull) return new IPAddress[0];   /* lookups are piling up on a dead DNS server: no more threads for it */
            try { var t = Dns.GetHostAddressesAsync(host); if (!t.Wait(ms)) { Stuck.LetGo(t, true, host); return new IPAddress[0]; } return Uniq(t.Result); }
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
            var t = Dns.GetHostAddressesAsync(host);
            try { if (!t.Wait(ms)) { Stuck.LetGo(t, true, host); throw new SocketException((int)SocketError.TimedOut); } }
            catch (AggregateException ae)
            {
                var inner = ae.Flatten().InnerException;
                if (inner is SocketException) throw (SocketException)inner;
                if (inner is ArgumentException) throw (ArgumentException)inner;
                throw new SocketException((int)SocketError.NoRecovery);
            }
            return Uniq(t.Result);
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
