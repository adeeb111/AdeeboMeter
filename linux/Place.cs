// AdeeboMeter for Linux - what the engine (engine/) has to be told about the system it runs on: folders, names and how things are
// done here. Another system brings its own Place, Sys, Service, Read/ (Links, Wifi, Ask, Body, Host) and Tools/ (NetTools, Runner), and nothing else changes.
namespace AdeeboMeter
{
    static class Place
    {
        public const string Version = "2.1.0-linux.2", Name = "Linux";
        public const string DataDir = "/var/lib/adeebometer", RunDir = "/run/adeebometer", Conf = "/etc/adeebometer.conf";
        public const string Start = "sudo systemctl start adeebometer", Enable = "sudo systemctl enable adeebometer", LetIn = "sudo usermod -aG adeebometer <user>";   /* what the owner types */
        // the desktop's own tools: they can say more than this engine, and only run as the one who asks
        public static string Tools { get { string e = System.Environment.GetEnvironmentVariable("AB_TOOLS"); return string.IsNullOrEmpty(e) ? "/usr/local/lib/adeebometer/adeebometer-tools" : e; } }
        // does the engine come back after a restart? systemd keeps that as a link in one of these folders. null = no systemd here
        public static bool? StartsItself() { return StartsItself(Cfg.Root); }
        internal static bool? StartsItself(string root)
        {
            if (!System.IO.Directory.Exists(root + "/etc/systemd/system")) return null;
            try { foreach (var d in System.IO.Directory.GetDirectories(root + "/etc/systemd/system", "*.wants")) if (new System.IO.FileInfo(d + "/adeebometer.service").LinkTarget != null) return true; return false; }
            catch (System.Exception e) when (e is System.IO.IOException || e is System.UnauthorizedAccessException) { return null; }
        }
    }
}
