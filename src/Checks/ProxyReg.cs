// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// The proxy Windows really uses for browsers, read once for every page (19 Dec, T150-2..5).
// With the ProxySettingsPerUser policy at 0 the whole PC shares one setting (HKLM), not yours (HKCU).
using System;
using System.Globalization;
using Microsoft.Win32;

namespace AdeeboMeter
{
    static class ProxyReg
    {
        public sealed class P { public bool On, AutoDetect, PerMachine, Read; public string Server = "", Pac = ""; }
        const string Path = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
        public static P Get()
        {
            var r = new P();
#if LINUX
            r.Server = Environment.GetEnvironmentVariable("https_proxy") ?? Environment.GetEnvironmentVariable("HTTPS_PROXY") ?? ""; r.Server = r.Server.Substring(r.Server.LastIndexOf('@') + 1); /* never its password */ r.On = r.Read = r.Server != ""; return r;   /* a desktop's own proxy setting isn't read: unknown, not "none" */
#endif
            try
            {
                using (var pol = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\CurrentVersion\Internet Settings"))
                    if (pol != null) { var v = pol.GetValue("ProxySettingsPerUser"); r.PerMachine = v is int && (int)v == 0; }
                using (var k = (r.PerMachine ? Registry.LocalMachine : Registry.CurrentUser).OpenSubKey(Path))
                {
                    r.Read = true;
                    if (k == null) return r;
                    r.On = Convert.ToInt32(k.GetValue("ProxyEnable", 0), CultureInfo.InvariantCulture) == 1;
                    r.Server = Convert.ToString(k.GetValue("ProxyServer", ""), CultureInfo.InvariantCulture) ?? "";
                    r.Pac = Convert.ToString(k.GetValue("AutoConfigURL", ""), CultureInfo.InvariantCulture) ?? "";
                    using (var c = k.OpenSubKey("Connections"))
                    {
                        var b = c == null ? null : c.GetValue("DefaultConnectionSettings") as byte[];
                        r.AutoDetect = b != null && b.Length > 8 && (b[8] & 0x08) != 0;
                    }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; r.Read = false; }
            return r;
        }
    }
}
