// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb agreed: hardware events): once a day with the soft run, what is plugged in and how it runs - USB devices
    // (cameras, headsets, keyboards, drives; not the hubs and controllers), the screens (resolution and refresh rate) and the
    // drivers that matter for the network, sound, Bluetooth and the graphics card. What changed since yesterday is a change in
    // History ("Driver updated: Intel Wi-Fi 23.10 -> 23.20"), so a game or a call that got worse can be put beside it. WMI, no
    // admin; the first look says nothing (it only learns what is there). hw-now.txt in the data folder; the changes go to History.
    static class HwEvents
    {
        internal static bool Testing;
        // kind|key|value: usb|name|class, screen|adapter|1920x1080@144, driver|device|version
        public static List<string[]> Read()
        {
            var l = new List<string[]>();
            try
            {
                var usbClass = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "HIDClass", "Keyboard", "Mouse", "Image", "Camera", "AudioEndpoint", "MEDIA", "DiskDrive", "WPD", "Printer", "Bluetooth", "Net", "Ports", "Biometric", "SmartCardReader" };
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT Name, PNPClass, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'", o =>
                {
                    string n = HwSpecs.S(o["Name"]).Trim(), c = HwSpecs.S(o["PNPClass"]).Trim(); if (n == "" || !usbClass.Contains(c)) return;
                    if (n.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Composite", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Controller", StringComparison.OrdinalIgnoreCase) >= 0 || n.StartsWith("USB Input Device", StringComparison.OrdinalIgnoreCase) || n.StartsWith("HID-compliant", StringComparison.OrdinalIgnoreCase)) return;
                    if (seen.Count < 100 && seen.Add(n)) l.Add(new[] { "usb", n, c });
                });
                HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT Name, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController", o =>
                {
                    string n = HwSpecs.S(o["Name"]).Trim(); double w = HwSpecs.D(o["CurrentHorizontalResolution"]), h = HwSpecs.D(o["CurrentVerticalResolution"]), hz = HwSpecs.D(o["CurrentRefreshRate"]);
                    if (n != "" && w > 0) l.Add(new[] { "screen", n, w.ToString("0", CultureInfo.InvariantCulture) + "x" + h.ToString("0", CultureInfo.InvariantCulture) + (hz > 1 ? "@" + hz.ToString("0", CultureInfo.InvariantCulture) : "") });
                });
                var drv = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT DeviceName, DriverVersion, DeviceClass FROM Win32_PnPSignedDriver WHERE DeviceClass = 'NET' OR DeviceClass = 'DISPLAY' OR DeviceClass = 'MEDIA' OR DeviceClass = 'BLUETOOTH'", o =>
                {
                    string n = HwSpecs.S(o["DeviceName"]).Trim(), v = HwSpecs.S(o["DriverVersion"]).Trim(); if (n == "" || v == "") return;
                    if (n.IndexOf("WAN Miniport", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0) return;
                    if (drv.Count < 60 && drv.Add(n)) l.Add(new[] { "driver", n, v });
                });
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hardware events: " + e.Message); }
            return l;
        }
        public static List<string> Daily() { var now = Read(); var was = Store.Read("hw-now.txt", 1000); var said = Compare(now, was); if (now.Count > 0 && !Testing) Store.Write("hw-now.txt", Kept(now, was)); return said; }
        // what is remembered for tomorrow: today's rows, and for a part Windows didn't answer today (no rows of it) the ones from
        // before - forgetting them made every mouse and screen "new" the next day
        internal static List<string[]> Kept(List<string[]> now, List<string[]> was) { return now.Concat(was.Where(r => r.Length >= 3 && !now.Any(n => n[0] == r[0]))).ToList(); }
        // what changed: new and gone USB devices, a screen's mode, a driver's version. Nothing read = nothing said
        internal static List<string> Compare(List<string[]> now, List<string[]> was)
        {
            var said = new List<string>(); if (now.Count == 0 || was.Count == 0) return said;
            foreach (var kind in new[] { "usb", "screen", "driver" })
            {
                var a = now.Where(r => r.Length >= 3 && r[0] == kind).GroupBy(r => r[1], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[2], StringComparer.OrdinalIgnoreCase);
                var b = was.Where(r => r.Length >= 3 && r[0] == kind).GroupBy(r => r[1], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[2], StringComparer.OrdinalIgnoreCase);
                if (a.Count == 0) continue;   /* that part wasn't read today: no "everything was removed" */
                foreach (var kv in a)
                {
                    string old;
                    if (!b.TryGetValue(kv.Key, out old)) { if (kind == "usb") said.Add(Say("New USB device: " + kv.Key)); else if (kind == "screen") said.Add(Say("Screen: " + kv.Key + " " + kv.Value)); else said.Add(Say("New driver: " + kv.Key + " " + kv.Value)); }
                    else if (old != kv.Value && kind != "usb") said.Add(Say(kind == "screen" ? "Screen changed: " + kv.Key + " " + old + " -> " + kv.Value : "Driver updated: " + kv.Key + " " + old + " -> " + kv.Value));
                }
                foreach (var kv in b) if (!a.ContainsKey(kv.Key)) said.Add(Say((kind == "usb" ? "USB device gone: " : kind == "screen" ? "Screen gone: " : "Driver gone: ") + kv.Key));
            }
            return said;
        }
        static string Say(string text) { if (!Testing) try { Notes.Log("change", 0, text, "", "changes"); } catch (Exception e) { if (e is OutOfMemoryException) throw; } return text; }
        public static List<string[]> Now() { return Store.Read("hw-now.txt", 1000); }
    }
}
