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
        // search engines people choose on purpose - anything else set as the default is worth a look. "google." is Google under
        // any country domain (google.de, google.co.uk, google.com.br)
        static readonly string[] KnownSearch = { "google.", "bing.com", "duckduckgo.com", "yahoo.", "ecosia.org", "search.brave.com", "startpage.com", "qwant.com", "yandex.", "baidu.com", "naver.com", "seznam.cz", "you.com", "perplexity.ai", "kagi.com" };
        // the host IS a known one or a part of it ("www.bing.com") - never a lookalike that only contains the name
        // ("evilgoogle.com", "google.evil.com"; QA 29 Nov CORE-M4)
        internal static bool KnownSearchHost(string host)
        {
            host = (host ?? "").ToLowerInvariant().TrimEnd('.'); if (host == "") return false;
            foreach (var k in KnownSearch)
                if (k.EndsWith(".", StringComparison.Ordinal) ? Regex.IsMatch(host, @"(^|\.)" + Regex.Escape(k) + @"(com|[a-z]{2}|co\.[a-z]{2}|com\.[a-z]{2})$") : host == k || host.EndsWith("." + k, StringComparison.Ordinal)) return true;
            return false;
        }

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
                int read = 0;   /* hunt 19 T12-3: profiles whose settings were really read - none read is "couldn't read", never "no site" */
                var notify = new List<string>(); var search = new List<string>(); var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   /* by id: one extension in two profiles is one (QA 29 Nov CORE-L3) */
                foreach (var prof in Profiles(root))
                {
                    var prefs = ReadJson(Path.Combine(prof, "Preferences")) as Dictionary<string, object>; if (prefs == null) continue; read++;
                    foreach (var site in Allowed(Get(prefs, "profile", "content_settings", "exceptions", "notifications"))) if (!notify.Contains(site)) notify.Add(site);
                    var url = SearchUrl(prefs, ReadJson(Path.Combine(prof, "Secure Preferences"))); string host = Host(url);
                    if (host != "" && !KnownSearchHost(host) && !search.Contains(host)) search.Add(host);
                    try { string ed = Path.Combine(prof, "Extensions"); if (Directory.Exists(ed)) foreach (var d in Directory.GetDirectories(ed)) if (Path.GetFileName(d).Length == 32) exts.Add(Path.GetFileName(d)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                int ext = exts.Count;
                if (notify.Count > 0)
                    rows.Add(R(notify.Count >= 3 ? 1 : 3, b[0] + ": sites allowed to send notifications", notify.Count + " · " + string.Join(", ", notify.Take(4)) + (notify.Count > 4 ? ", ..." : ""),
                        "Pop-up ads in the corner of the screen usually come from these. In " + b[0] + ": Settings › Privacy › Site settings › Notifications - remove any you don't recognise.", null));
                else if (read == 0) rows.Add(R(3, b[0] + ": notifications", "couldn't read its settings (the browser may be busy, or the profile is elsewhere)", "", null));
                else rows.Add(R(0, b[0] + ": notifications", "no site may send them", "", null));
                if (search.Count > 0) rows.Add(R(1, b[0] + ": search engine", string.Join(", ", search), "Not one of the usual ones - adware often swaps it to show its own ads. Settings › Search engine puts it back.", null));
                var forced = Forced(b[2]);
                if (forced > 0) rows.Add(R(1, b[0] + ": extensions forced by policy", forced + " that you can't remove yourself", "Fine on a work or school PC. At home, an installer put them there - adware does this so they stay. Uninstall the program that came with them, then scan with Windows Security.", "windowsdefender://threat"));
                if (ext > 0) rows.Add(R(ext > 15 ? 1 : 3, b[0] + ": extensions", ext + " installed", ext > 15 ? "That's a lot - each one can read the pages you visit. Remove the ones you don't use." : "", null));
            }
            // Firefox keeps these in its own formats, not read here - said, so its silence isn't taken for a clean bill (QA 29 Nov CORE-ML5)
            try
            {
                if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Mozilla\Firefox\Profiles")))
                    rows.Add(R(3, "Firefox: not checked here", "only Chrome, Edge and Brave are read", "In Firefox: Settings › Privacy & Security › Permissions › Notifications, Settings › Search, and Add-ons and themes - remove what you don't recognise.", null));
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            run.Status = L.T("Looking at recent installs...");
            int noDate, failed; var recent = Recent(14, out noDate, out failed);
            if (recent.Count > 0)
            {
                bool bundle = recent.GroupBy(z => z.Item2.Date).Any(g => g.Count() >= 3);
                rows.Add(R(bundle ? 1 : 3, "Installed or updated in the last two weeks", recent.Count + " · " + string.Join(", ", recent.Take(6).Select(z => z.Item1)) + (recent.Count > 6 ? ", ..." : ""),
                    bundle ? "Several on the same day - free programs often bring others along. Uninstall the ones you didn't choose." : "Anything here you didn't choose? Uninstall it.", "ms-settings:appsfeatures"));
            }
            else if (failed > 0) rows.Add(R(3, "Installed or updated in the last two weeks", "the installed-apps list couldn't be read", "", "ms-settings:appsfeatures"));   /* hunt 19 T12-3 */
            else rows.Add(R(0, "Installed or updated in the last two weeks", "nothing new" + (noDate > 0 ? " that says when (" + noDate + " apps don't record an install date - Settings › Apps sorts by date)" : ""), "", "ms-settings:appsfeatures"));
            rows.Add(R(3, "Uninstall a program", "Settings › Apps › Installed apps", "Sort by install date: something you didn't choose, installed the same day as something you did, is the usual suspect.", "ms-settings:appsfeatures"));
            rows.Add(R(3, "Scan with Windows Security", "a real malware scan - it finds what this can't", "Virus & threat protection › Scan options › Full scan. For one that won't go: Microsoft Defender Offline scan.", "windowsdefender://threat"));
            return rows;
        }

        static IEnumerable<string> Profiles(string root)
        {
            string[] dirs; try { dirs = Directory.GetDirectories(root); } catch (IOException) { yield break; } catch (UnauthorizedAccessException) { yield break; }
            foreach (var d in dirs) { string n = Path.GetFileName(d); if (n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal) || n == "Guest Profile" || n == "System Profile") yield return d;   /* Guest and System too (QA 29 Nov CORE-ML5) */ }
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
        // gaps4: on Windows Chrome and Edge keep the default search engine in Secure Preferences - read from Preferences alone, a hijacked one was never seen
        internal static string SearchUrl(object prefs, object secure) { return (Get(secure, "default_search_provider_data", "template_url_data", "url") ?? Get(prefs, "default_search_provider_data", "template_url_data", "url")) as string; }
        static object Get(object o, params string[] path) { foreach (var k in path) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(k, out o)) return null; } return o; }
        // "https://example.com:443,*": {"setting": 1} - 1 is allowed
        internal static IEnumerable<string> Allowed(object o)
        {
            var d = o as Dictionary<string, object>; if (d == null) yield break;
            foreach (var kv in d)
            {
                var v = kv.Value as Dictionary<string, object>; object st; if (v == null || !v.TryGetValue("setting", out st) || !(st is double) || (double)st != 1) continue;
                string h = Host(kv.Key.Split(',')[0]); h = Regex.Replace(h, @"^[0-9a-f]{8,}\.", ""); if (h != "") yield return h;   /* "446368341363694.webpush.example.com": the made-up first part says nothing */
            }
        }
        internal static string Host(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            var mt = Regex.Match(url, @"^[a-z][a-z0-9+.-]*://(?:\[\*\.\])?([^/:?#{]+)", RegexOptions.IgnoreCase); return mt.Success ? mt.Groups[1].Value.ToLowerInvariant().TrimStart('.') : "";
        }
        // ExtensionInstallForcelist under the browser's policy key, for this user and for the PC
        // - by extension id ("id;update url"), so one forced for both the user and the PC counts once (QA 29 Nov CORE-L4)
        static int Forced(string policy)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                try { using (var k = hive.OpenSubKey(@"Software\Policies\" + policy + @"\ExtensionInstallForcelist")) if (k != null) foreach (var n in k.GetValueNames()) { string v = Convert.ToString(k.GetValue(n), CultureInfo.InvariantCulture) ?? ""; v = v.Split(';')[0].Trim(); ids.Add(v != "" ? v : hive.Name + "\\" + n); } }
                catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } catch (IOException) { }
            // hunt 19 T12-3: the newer policy form - ExtensionSettings with installation_mode force_installed
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                try
                {
                    using (var k = hive.OpenSubKey(@"Software\Policies\" + policy))
                    {
                        var js = k != null ? Convert.ToString(k.GetValue("ExtensionSettings"), CultureInfo.InvariantCulture) : null; if (string.IsNullOrEmpty(js) || js.Length > 200000) continue;
                        var d = Json.Parse(js) as Dictionary<string, object>; if (d == null) continue;
                        foreach (var kv in d) { var e = kv.Value as Dictionary<string, object>; object mode; if (kv.Key != "*" && e != null && e.TryGetValue("installation_mode", out mode) && (mode as string == "force_installed" || mode as string == "normal_installed")) ids.Add(kv.Key); }
                    }
                }
                catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } catch (IOException) { } catch (FormatException) { } catch (ArgumentException) { }
            return ids.Count;
        }
        // programs Windows lists as installed, with the day they were installed (both registry views, this user and the PC)
        static List<Tuple<string, DateTime>> Recent(int days, out int noDate, out int failed)
        {
            noDate = 0; failed = 0;
            var cut = DateTime.Today.AddDays(-days); var l = new List<Tuple<string, DateTime>>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    try
                    {
                        using (var b = RegistryKey.OpenBaseKey(h, view)) using (var k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                            if (k != null)
                                foreach (var n in k.GetSubKeyNames().Take(20000))   /* 19 Dec (T105-2): the filters come after - room for a big uninstall list */
                                    using (var e = k.OpenSubKey(n))
                                    {
                                        if (e == null) continue;
                                        string dn = Convert.ToString(e.GetValue("DisplayName"), CultureInfo.InvariantCulture), d = Convert.ToString(e.GetValue("InstallDate"), CultureInfo.InvariantCulture);
                                        var sc = e.GetValue("SystemComponent"); if (string.IsNullOrWhiteSpace(dn) || (sc is int && (int)sc == 1)) continue;   /* Windows' own parts are hidden from Installed apps too */
                                        DateTime dt; if (!DateTime.TryParseExact(d ?? "", "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) { noDate++; continue; }
                                        if (dt < cut || dt > DateTime.Today.AddDays(1)) continue;
                                        if (seen.Add(dn.Trim())) l.Add(Tuple.Create(dn.Trim(), dt));
                                    }
                    }
                    catch (System.Security.SecurityException) { failed++; } catch (UnauthorizedAccessException) { failed++; } catch (IOException) { failed++; } catch (FormatException) { } catch (InvalidCastException) { }
            return l.OrderByDescending(z => z.Item2).ToList();
        }
    }
}
