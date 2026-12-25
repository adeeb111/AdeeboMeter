// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // Whose network is this? Someone at work or in a hotel can't restart the router, so where Windows shows that the network is a
    // company's, the advice is to tell whoever runs it. Only on evidence: Windows marked this network "domain" (it found the
    // company's own server on it), or a joined PC sits on its company's address suffix. Windows' "public" label isn't used -
    // it's the default for a home network too. Nothing is sent.
    static class Whose
    {
        internal const string Tell = "Tell whoever runs this network.";
        static readonly object k = new object(); static string key = ""; static bool last; static DateTime at = DateTime.MinValue;

        public static bool Others(Monitor m)
        {
            string ssid, id; bool vpn; lock (m.L) { ssid = m.Ssid; id = m.IfaceId; vpn = m.VpnUp; }
            string now = ssid + "|" + id + "|" + vpn;
            lock (k) if (key == now && (Clock.Mono - at).TotalSeconds < 60) return last;
            string domain = "", suffix = "";
            try
            {
                domain = IPGlobalProperties.GetIPGlobalProperties().DomainName ?? "";
                if (domain != "") foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) if (n.Id == id) suffix = n.GetIPProperties().DnsSuffix ?? "";
            }
            catch (NetworkInformationException) { }
            bool yes = Judge(ssid != "" ? Picks.ProfileCategory(ssid) : "", domain, suffix, vpn);
            lock (k) { key = now; last = yes; at = Clock.Mono; }
            return yes;
        }
        // the rule alone, for the self-test: with a VPN up the suffix may be the tunnel's, so it says nothing about where the PC sits
        internal static bool Judge(string category, string domain, string suffix, bool vpn)
        {
            if (category == "Domain") return true;
            return !vpn && domain != "" && suffix != "" && (suffix.Equals(domain, StringComparison.OrdinalIgnoreCase) || suffix.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
        }

        // an investigation's steps on someone else's network: no "restart the router", no "call your provider", no changing DNS
        static readonly Regex NotYours = new Regex(@"restart (the|your) (router|modem)|restart it if|call your provider|set DNS to|the router's lights|power-cycle", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static void Advice(GuideRun r)
        {
            r.Finding = r.Finding.Replace("Restart the router, or check what else on the network is busy.", Tell).Replace("Restart the modem; if it stays, it's your provider.", Tell);
            var keep = new List<string>(); bool told = r.Finding.Contains(Tell);
            foreach (var n in r.Next)
            {
                if (n == "Update the Wi-Fi driver, then restart the router.") { keep.Add("Update the Wi-Fi driver, or ask your IT team to."); continue; }
                if (!NotYours.IsMatch(n)) { keep.Add(n); continue; }
                if (!told) { keep.Add(Tell); told = true; }
            }
            r.Next.Clear(); r.Next.AddRange(keep);
        }
    }
}
