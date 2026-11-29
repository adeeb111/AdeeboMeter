// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // Adware and unwanted programs (PC Care, Adeeb 29 Nov: "people install something, it installs something else, and I see lots
    // of ads"). The usual signs, read only - it isn't an antivirus and says so; each line opens where you deal with it:
    // - the security checkup's own checks that adware trips: antivirus, proxy, hosts file, root certificates, startup, tasks
    // - browsers (Chrome, Edge, Brave): sites allowed to send notifications (the corner pop-up ads), the search engine,
    //   extensions forced by policy (adware's way to stay), how many extensions there are
    // - programs installed in the last two weeks (the bundled extras land here) and a way to uninstall them
    static class Unwanted
    {
        static string[] R(int lv, string name, string val, string adv, string fix) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, "w", fix == null ? "" : "fix:" + fix }; }
        static readonly string[][] Browsers = {
            new[] { "Chrome", @"Google\Chrome\User Data", @"Google\Chrome" }, new[] { "Edge", @"Microsoft\Edge\User Data", @"Microsoft\Edge" },
            new[] { "Brave", @"BraveSoftware\Brave-Browser\User Data", @"BraveSoftware\Brave" } };
        // search engines people choose on purpose - anything else set as the default is worth a look
        static readonly string[] KnownSearch = { "google.", "bing.com", "duckduckgo.com", "yahoo.", "ecosia.org", "search.brave.com", "startpage.com", "qwant.com", "yandex.", "baidu.com", "naver.com", "seznam.cz", "you.com", "perplexity.ai", "kagi.com" };

        public static List<string[]> Check(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>();
            rows.Add(R(3, "How this works", "looks for the usual signs of adware and unwanted programs - it isn't an antivirus", "It reads only. Each line opens where you deal with it; for a real scan, Windows Security is the last line.", null));
            foreach (var id in new[] { "av", "proxy", "hosts", "roots", "startup", "tasks" })
            {
                if (run.Stop) return rows;
                var c = Security.All.FirstOrDefault(z => z.Id == id); if (c == null) continue;
                run.Status = string.Format(L.T("Checking {0}..."), c.Title.ToLowerInvariant());
                rows.AddRange(Security.RunOne(c, m, null));
            }
            run.Status = L.T("Looking at your browsers...");
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var b in Browsers)
            {
                if (run.Stop) return rows;
                string root = Path.Combine(la, b[1]); if (!Directory.Exists(root)) continue;
                var notify = new List<string>(); var search = new List<string>(); int ext = 0;
                foreach (var prof in Profiles(root))
                {
                    var prefs = ReadJson(Path.Combine(prof, "Preferences")) as Dictionary<string, object>; if (prefs == null) continue;
                    foreach (var site in Allowed(Get(prefs, "profile", "content_settings", "exceptions", "notifications"))) if (!notify.Contains(site)) notify.Add(site);
                    var url = Get(prefs, "default_search_provider_data", "template_url_data", "url") as string; string host = Host(url);
                    if (host != "" && !KnownSearch.Any(k => host.Contains(k)) && !search.Contains(host)) search.Add(host);
                    try { string ed = Path.Combine(prof, "Extensions"); if (Directory.Exists(ed)) ext += Directory.GetDirectories(ed).Count(d => Path.GetFileName(d).Length == 32); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                if (notify.Count > 0)
                    rows.Add(R(notify.Count >= 3 ? 1 : 3, b[0] + ": sites allowed to send notifications", notify.Count + " · " + string.Join(", ", notify.Take(4)) + (notify.Count > 4 ? ", ..." : ""),
                        "Pop-up ads in the corner of the screen usually come from these. In " + b[0] + ": Settings › Privacy › Site settings › Notifications - remove any you don't recognise.", null));
                else rows.Add(R(0, b[0] + ": notifications", "no site may send them", "", null));
                if (search.Count > 0) rows.Add(R(1, b[0] + ": search engine", string.Join(", ", search), "Not one of the usual ones - adware often swaps it to show its own ads. Settings › Search engine puts it back.", null));
                var forced = Forced(b[2]);
                if (forced > 0) rows.Add(R(1, b[0] + ": extensions forced by policy", forced + " that you can't remove yourself", "Fine on a work or school PC. At home, an installer put them there - adware does this so they stay. Uninstall the program that came with them, then scan with Windows Security.", "windowsdefender://threat"));
                if (ext > 0) rows.Add(R(ext > 15 ? 1 : 3, b[0] + ": extensions", ext + " installed", ext > 15 ? "That's a lot - each one can read the pages you visit. Remove the ones you don't use." : "", null));
            }
            run.Status = L.T("Looking at recent installs...");
            var recent = Recent(14);
            if (recent.Count > 0)
            {
                bool bundle = recent.GroupBy(z => z.Item2.Date).Any(g => g.Count() >= 3);
                rows.Add(R(bundle ? 1 : 3, "Installed in the last two weeks", recent.Count + " · " + string.Join(", ", recent.Take(6).Select(z => z.Item1)) + (recent.Count > 6 ? ", ..." : ""),
                    bundle ? "Several on the same day - free programs often bring others along. Uninstall the ones you didn't choose." : "Anything here you didn't choose? Uninstall it.", "ms-settings:appsfeatures"));
            }
            else rows.Add(R(0, "Installed in the last two weeks", "nothing new", "", "ms-settings:appsfeatures"));
            rows.Add(R(3, "Uninstall a program", "Settings › Apps › Installed apps", "Sort by install date: something you didn't choose, installed the same day as something you did, is the usual suspect.", "ms-settings:appsfeatures"));
            rows.Add(R(3, "Scan with Windows Security", "a real malware scan - it finds what this can't", "Virus & threat protection › Scan options › Full scan. For one that won't go: Microsoft Defender Offline scan.", "windowsdefender://threat"));
            return rows;
        }

        static IEnumerable<string> Profiles(string root)
        {
            string[] dirs; try { dirs = Directory.GetDirectories(root); } catch (IOException) { yield break; } catch (UnauthorizedAccessException) { yield break; }
            foreach (var d in dirs) { string n = Path.GetFileName(d); if (n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal)) yield return d; }
        }
        // the browser keeps the file open: read it shared, and never a huge one
        static object ReadJson(string f)
        {
            try
            {
                var fi = new FileInfo(f); if (!fi.Exists || fi.Length > 40L << 20) return null;
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s)) return Json.Parse(r.ReadToEnd());
            }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
        static object Get(object o, params string[] path) { foreach (var k in path) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(k, out o)) return null; } return o; }
        // "https://example.com:443,*": {"setting": 1} - 1 is allowed
        internal static IEnumerable<string> Allowed(object o)
        {
            var d = o as Dictionary<string, object>; if (d == null) yield break;
            foreach (var kv in d)
            {
                var v = kv.Value as Dictionary<string, object>; object st; if (v == null || !v.TryGetValue("setting", out st) || !(st is double) || (double)st != 1) continue;
                string h = Host(kv.Key.Split(',')[0]); h = Regex.Replace(h, @"^[0-9a-f]{8,}\.", ""); if (h != "") yield return h;   // "446368341363694.webpush.example.com": the made-up first part says nothing
            }
        }
        internal static string Host(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            var mt = Regex.Match(url, @"^[a-z][a-z0-9+.-]*://(?:\[\*\.\])?([^/:?#{]+)", RegexOptions.IgnoreCase); return mt.Success ? mt.Groups[1].Value.ToLowerInvariant().TrimStart('.') : "";
        }
        // ExtensionInstallForcelist under the browser's policy key, for this user and for the PC
        static int Forced(string policy)
        {
            int n = 0;
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                try { using (var k = hive.OpenSubKey(@"Software\Policies\" + policy + @"\ExtensionInstallForcelist")) if (k != null) n += k.GetValueNames().Length; }
                catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } catch (IOException) { }
            return n;
        }
        // programs Windows lists as installed, with the day they were installed (both registry views, this user and the PC)
        static List<Tuple<string, DateTime>> Recent(int days)
        {
            var cut = DateTime.Today.AddDays(-days); var l = new List<Tuple<string, DateTime>>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    try
                    {
                        using (var b = RegistryKey.OpenBaseKey(h, view)) using (var k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                            if (k != null)
                                foreach (var n in k.GetSubKeyNames().Take(3000))
                                    using (var e = k.OpenSubKey(n))
                                    {
                                        if (e == null) continue;
                                        string dn = Convert.ToString(e.GetValue("DisplayName"), CultureInfo.InvariantCulture), d = Convert.ToString(e.GetValue("InstallDate"), CultureInfo.InvariantCulture);
                                        var sc = e.GetValue("SystemComponent"); if (string.IsNullOrWhiteSpace(dn) || (sc is int && (int)sc == 1)) continue;   // Windows' own parts are hidden from Installed apps too
                                        DateTime dt; if (!DateTime.TryParseExact(d ?? "", "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) || dt < cut) continue;
                                        if (seen.Add(dn.Trim())) l.Add(Tuple.Create(dn.Trim(), dt));
                                    }
                    }
                    catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } catch (IOException) { } catch (FormatException) { } catch (InvalidCastException) { }
            return l.OrderByDescending(z => z.Item2).ToList();
        }
    }
}
