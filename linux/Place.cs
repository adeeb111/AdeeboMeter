// AdeeboMeter for Linux - what the engine (engine/) has to be told about the system it runs on: folders, names and how things are
// done here. Another system brings its own Place, Sys, Service, Read/ (Links, Wifi, Ask, Body, Host) and Tools/ (NetTools, Runner), and nothing else changes.
namespace AdeeboMeter
{
    static class Place
    {
        public const string Version = "2.1.0-linux.1", Name = "Linux";
        public const string DataDir = "/var/lib/adeebometer", RunDir = "/run/adeebometer", Conf = "/etc/adeebometer.conf";
        public const string Start = "sudo systemctl start adeebometer", LetIn = "sudo usermod -aG adeebometer <user>";   /* what the owner types */
    }
}
