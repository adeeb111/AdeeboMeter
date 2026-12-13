// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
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
            try { var t = Dns.GetHostAddressesAsync(host); if (!t.Wait(ms)) return new IPAddress[0]; return t.Result ?? new IPAddress[0]; }
            catch (AggregateException) { return new IPAddress[0]; } catch (SocketException) { return new IPAddress[0]; } catch (ArgumentException) { return new IPAddress[0]; }
        }

        // as Addresses, but a failure throws as Dns.GetHostAddresses did (the real SocketException, or TimedOut at the deadline) -
        // for callers that show the error's text or tell "no such name" from "DNS didn't answer"
        public static IPAddress[] Strict(string host) { return Strict(host, 5000); }
        public static IPAddress[] Strict(string host, int ms)
        {
            if (host == null) throw new ArgumentNullException("host");
            IPAddress ip; if (IPAddress.TryParse(host.Trim('[', ']'), out ip)) return new[] { ip };
            var t = Dns.GetHostAddressesAsync(host);
            try { if (!t.Wait(ms)) throw new SocketException((int)SocketError.TimedOut); }
            catch (AggregateException ae)
            {
                var inner = ae.Flatten().InnerException;
                if (inner is SocketException) throw (SocketException)inner;
                if (inner is ArgumentException) throw (ArgumentException)inner;
                throw new SocketException((int)SocketError.NoRecovery);
            }
            return t.Result ?? new IPAddress[0];
        }

        // the full entry (HostName, aliases, addresses) - null when it fails or runs out of time; an IP gives its reverse name
        public static IPHostEntry Entry(string host) { return Entry(host, 5000); }
        public static IPHostEntry Entry(string host, int ms)
        {
            if (string.IsNullOrEmpty(host)) return null;
            try { var t = Dns.GetHostEntryAsync(host); if (!t.Wait(ms)) return null; return t.Result; }
            catch (AggregateException) { return null; } catch (SocketException) { return null; } catch (ArgumentException) { return null; }
        }
        public static IPHostEntry Entry(IPAddress ip, int ms)
        {
            if (ip == null) return null;
            try { var t = Dns.GetHostEntryAsync(ip); if (!t.Wait(ms)) return null; return t.Result; }
            catch (AggregateException) { return null; } catch (SocketException) { return null; } catch (ArgumentException) { return null; }
        }
    }
}
