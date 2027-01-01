// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My storage (12 Dec 2026, Adeeb's design: tools/design/1.1.8-ask-window-and-my-storage.md): what fills a drive, and where
// space could come back. The rules:
//   - 14 Dec (Adeeb): one slow walk a drive a week while the PC is idle (DriveCheck.cs), or Scan now. A walk can stop and go
//     on later: what it has finished is kept in storage-<drive>.partial, so even 10 million files get done in a few nights
//   - the walk never opens a file's contents and never goes inside a folder that is only in the cloud (the cloud app would
//     fetch its list from the internet); online-only files are counted as cloud, never downloaded
//   - what it can't read (other users, Windows' own folders on a locked PC) is counted as "can't see", never guessed
//   - files that live only in the cloud (OneDrive "online only") take no space here, so they are not counted as if they did
//   - links and junctions are not followed: nothing is counted twice through them, and the walk never leaves the drive
//   - hard links (Windows keeps one file under several names: WinSxS and System32) are counted once, by the file's own id;
//     only under the Windows folder, where they are, because asking costs one open of each file
//   - it deletes nothing. The page opens folders and points to Windows' own tools
// What a walk keeps is small and bounded: folders three levels down (the biggest 14 under each), bytes by kind of file, the 60
// oldest big files, apps' data folders two levels into AppData, the install folders the uninstall list names. A few hundred
// KB at most, written as text beside the other data and read back the next time.
// 21 Dec (Adeeb: "they will hit it everywhere"): what the walk holds while it walks is bounded too, whatever the drive - it never
// keeps a list of a folder's entries. Files are counted as Windows lists them; folders are listed one at a time; a folder's
// kept folders are folded down to the biggest 16 every time they pass 32 (the rest are summed into "N smaller folders"); the
// finished-folder names a stopped walk saves are 30,000 at most over all open folders, the data records 8,000, the hard-link
// ids 150,000. So it holds at most ~7,000 folder rows + 30,000 names + 8,000 records + 150,000 ids + one open list a level:
// about 16 MB on any drive - 10 million files or 10 thousand. MemLean / MemStop are a safety net on that count

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static class Storage
    {
        // ---------- what a walk found
        public sealed class Node
        {
            public string Name = "", Path = ""; public long Bytes, Files; public bool Blocked;
            public List<Node> Kids = new List<Node>();
            internal bool Folded;   /* summed into its parent's "N smaller folders" mid-walk */
        }
        public sealed class OldFile { public string Path = ""; public long Bytes; public DateTime Modified; }
        public sealed class DataDir { public string Path = "", Name = ""; public int Level; public long Bytes, Cache, Logs, Newest; }   /* Newest: the latest change of a file inside (UTC ticks), 0 = not known */
        public sealed class Cloud { public string Name = "", Path = ""; public long Local, Remote; public int Unlisted; }
        public sealed class Pile { public int Kind; public string Name = "", Top = ""; public long Bytes, TopBytes; public int Count; }
        public sealed class Scan
        {
            public string Volume = "";   /* hunt 19 H2-21: the volume's serial - another disk on the same letter isn't this scan */
            public string Drive = ""; public DateTime At; public double Secs; public long Total, Free, Counted, Files, Folders, CloudOnly, Shared, Sparse;   /* Sparse: bytes sparse or compressed files claim beyond what they take on the disk */   /* Shared: bytes of extra names of a hard-linked file, not counted again */
            public bool Partial; public Node Root = new Node();
            public long[] TypeBytes = new long[Kinds.Length], TypeFiles = new long[Kinds.Length];
            public long[] AgeBytes = new long[Ages.Length];   /* your files (not Windows or Program Files) by when they last changed */
            public List<OldFile> Old = new List<OldFile>();
            public List<string> Blocked = new List<string>(); public int BlockedCount;
            public List<DataDir> Data = new List<DataDir>();
            public Dictionary<string, long> Installs = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);   /* install folder -> bytes, for the apps list */
            public Dictionary<string, long> Places = new Dictionary<string, long>(StringComparer.Ordinal);   /* "downloads", "desktop"... -> bytes */
            public List<Cloud> Clouds = new List<Cloud>();   /* OneDrive, Dropbox... folders: what's here and what's only in the cloud */
            public List<Pile> Piles = new List<Pile>();      /* code and game folders (node_modules, steamapps...): how many, how big */
            public List<OldFile> Vms = new List<OldFile>();  /* virtual disks over 1 GB, biggest first */
            public List<Cloud> SavedClouds = new List<Cloud>();   /* while reading a file back */
            public int CloudFolders;                         /* folders only in the cloud: not gone into, not listed */
            public bool Lean;                                /* memory ran short mid-walk: fewer folders kept (the totals are still right) */
            public long Used { get { return Math.Max(0, Total - Free); } }
        }

        // ---------- kinds of file (the donut)
        // 14 Dec (Adeeb): the last three are by what a file is for - a game's files are Games whatever their type, wherever a
        // launcher keeps its library; a virtual disk is a Virtual machine; a repository, packages or source is Code
        public static readonly string[] Kinds = { "Videos", "Pictures", "Music", "Documents", "Archives", "Disk images and installers", "Programs", "Logs and data", "Games", "Virtual machines", "Code", "Other" };
        internal const int KGames = 8, KVm = 9, KCode = 10;
        public static readonly string[] Ages = { "Today", "This week", "This month", "This year", "Older" };
        static readonly int[] AgeDays = { 1, 7, 30, 365 };
        public static int AgeOf(DateTime changedUtc, DateTime nowUtc) { double d = (nowUtc - changedUtc).TotalDays; for (int i = 0; i < AgeDays.Length; i++) if (d < AgeDays[i]) return i; return AgeDays.Length; }
        static readonly HashSet<string> GameFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steamapps", "Epic Games", "Riot Games", "XboxGames", "GOG Games", "GOG Galaxy", "Origin Games", "EA Games", "Ubisoft Game Launcher", "Battle.net" };
        static readonly HashSet<string> CodeFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", "node_modules", ".venv", "venv", "__pycache__", "site-packages", ".gradle", ".m2", ".cargo", ".rustup", ".nuget" };
        static readonly HashSet<string> LogFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "logs", "log", "crashdumps", "crash reports", "crashpad", "diagnostics" };
        // the kind a whole folder's files count as, or -1 (their own types)
        public static int FolderKind(string name) { return GameFolders.Contains(name) ? KGames : CodeFolders.Contains(name) ? KCode : -1; }
        internal static bool LogFolder(string name) { return LogFolders.Contains(name); }
        static readonly Dictionary<string, int> ExtKind = BuildKinds();
        static Dictionary<string, int> BuildKinds()
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string[] lists = {
                "mp4 mkv avi mov wmv webm m4v flv mpg mpeg m2ts mts 3gp vob",
                "jpg jpeg png gif bmp heic heif webp tif tiff raw cr2 cr3 nef arw dng psd svg ico",
                "mp3 wav flac aac m4a ogg wma opus aiff mid",
                "pdf doc docx xls xlsx xlsm ppt pptx txt rtf odt ods odp csv md epub one msg pst ost vsdx pages key numbers",
                "zip rar 7z tar gz tgz bz2 xz cab zst",
                "iso img msi msix msixbundle appx appxbundle dmg wim esd",
                "exe dll sys ocx pak jar node so lib a pdb",
                "log etl db sqlite sqlite3 ldb ldf mdf dat edb evtx json xml",
                "",
                "vhd vhdx avhdx vmdk qcow2 ova ovf vdi vmem vmsn nvram",
                "cs py js ts tsx jsx java kt go rs c cpp cc h hpp swift rb php lua ps1 psm1 sh sln csproj vcxproj ipynb" };
            for (int i = 0; i < lists.Length; i++) foreach (var e in lists[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) if (!d.ContainsKey(e)) d[e] = i;
            return d;
        }
        public static int KindOf(string fileName)
        {
            string e = System.IO.Path.GetExtension(fileName ?? ""); int k;
            return e.Length > 1 && ExtKind.TryGetValue(e.Substring(1), out k) ? k : Kinds.Length - 1;
        }

        // ---------- the walk
        public sealed class Progress
        {
            public volatile bool LetGo; public DateTime StopAt;   /* hunt 19 H2-8 */
            long files, bytes;   /* 19 Dec (H2-34): one walker writes, the window reads - whole 64-bit values both ways, never half of one */
            public long Files { get { return System.Threading.Interlocked.Read(ref files); } set { System.Threading.Interlocked.Exchange(ref files, value); } }
            public long Bytes { get { return System.Threading.Interlocked.Read(ref bytes); } set { System.Threading.Interlocked.Exchange(ref bytes, value); } }
            public volatile string Now = ""; public volatile bool Stop;
            public Func<int> Hold;           /* asked every few hundred entries: more than 0 = wait that many ms, then ask again */
            public volatile float Duty;      /* sleep at least this many times as long as the batch took: 1.5 = the walk works 40% of the time, on any PC */
            /* 19 Dec PC test: these were the whole app's working set (85 / 95 MB) - with the window open and a few pages drawn the app
               alone is there, so My storage stopped at once and started again each time the page opened ("stopped at 114 MB" x6,
               a 131 MB peak). Now it's what the walk itself adds to the app's .NET memory - the same room the old numbers gave it
               over a widget-only app (~40 MB) */
            /* 21 Dec: these are now what the walk itself holds (its own count, see the top) - the app's whole .NET memory also grew
               with the window and other pages over a walk of hours, so C: and D: stopped "too big" (19 Dec) holding ~25 MB. Bounded
               by construction near 16 MB, so MemStop is a safety net that a real drive never reaches. AppMax: the whole app's private
               memory - past it the walk stops and keeps its place (LowMem), and goes on later */
            public long MemLean = 24L << 20, MemStop = 40L << 20, AppMax = 99L << 20;
            public volatile bool TooBig;     /* stopped by MemStop */
            public volatile bool LowMem;     /* stopped by AppMax: the app, not the drive - goes on from its saved point */
            public long PeakHeld, PeakApp;   /* the most the walk held (its own count) and the app's most private memory, for the log */
        }
        const int KeepDepth = 3, KeepKids = 14, KeepOld = 60, OldPool = 400;
        const int FoldAt = 32, FoldTo = 16, DoneMax = 30000, SeenMax = 150000;   /* 21 Dec: the bounds above */
        // one entry of a folder's list. ListFor: the self-test's made-up tree (folder, folders? -> its files or folders); null = the disk
        internal struct Entry { public string Name; public FileAttributes Attr; public long Length, WriteUtc; }
        internal static Func<string, bool, IEnumerable<Entry>> ListFor;
        // a folder's files or its folders, as Windows lists them - one at a time, never all held. Throws when the folder can't be opened
        static IEnumerable<Entry> List(string path, bool folders)
        {
            var f = ListFor; if (f != null) return f(path, folders);
            var d = new DirectoryInfo(path);
            if (folders) return d.EnumerateDirectories("*", SearchOption.TopDirectoryOnly).Select(x => new Entry { Name = x.Name, Attr = x.Attributes });
            return d.EnumerateFiles("*", SearchOption.TopDirectoryOnly).Select(x => new Entry { Name = x.Name, Attr = x.Attributes, Length = x.Length, WriteUtc = x.LastWriteTimeUtc.Ticks });
        }
        static string Join(string folder, string name) { return folder.EndsWith("\\", StringComparison.Ordinal) ? folder + name : folder + "\\" + name; }
        // the folder a stopped walk was in first, then the rest as Windows lists them (that one left out)
        static IEnumerable<Entry> Folders(string path, string first)
        {
            if (first != null) yield return new Entry { Name = first, Attr = FileAttributes.Directory };
            foreach (var e in List(path, true)) if (first == null || !string.Equals(e.Name, first, StringComparison.OrdinalIgnoreCase)) yield return e;
        }
        internal static long BigOld = 100L << 20; internal static TimeSpan OldAge = TimeSpan.FromDays(180);
        internal static int MaxDepth = 400;
        internal static string[] DataRootsFor;   /* 19 Dec PC review: the self-test's own AppData-like folders (2 levels kept); null = this user's */
        internal static TimeSpan SaveEvery = TimeSpan.FromMinutes(2);   /* how often a walk saves where it is (the self-test: at once) */
        internal static string[] LinkRootsFor;   /* the self-test's own folder; null = the Windows folder */   /* deeper than any real tree: past it a folder is "can't see", never a stack overflow */
        // 19 Dec (H2-23): a cache folder by its name - "GPUCache", "Code Cache", "caches", Temp, Service Worker - never "Cachet"
        internal static readonly System.Text.RegularExpressions.Regex CacheName = new System.Text.RegularExpressions.Regex(@"cache(?![a-rt-z])|^(temp|tmp)$|^service worker$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        const int CloudOnlyAttr = 0x400000;   /* FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: OneDrive "online only" */
        const int RecallOnOpen = 0x40000;     /* FILE_ATTRIBUTE_RECALL_ON_OPEN: a folder (or file) whose list lives in the cloud - opening it fetches it */
        // the folders a cloud app syncs, right under the user's folder
        static bool CloudName(string n)
        {
            return n.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) || n.Equals("Dropbox", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Dropbox (", StringComparison.OrdinalIgnoreCase)
                || n.Equals("Google Drive", StringComparison.OrdinalIgnoreCase) || n.Equals("iCloudDrive", StringComparison.OrdinalIgnoreCase) || n.Equals("iCloud Drive", StringComparison.OrdinalIgnoreCase)
                || n.Equals("Box", StringComparison.OrdinalIgnoreCase) || n.Equals("MEGA", StringComparison.OrdinalIgnoreCase) || n.Equals("Nextcloud", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Proton Drive", StringComparison.OrdinalIgnoreCase);
        }
        // 14 Dec - the one check every feature that reads a file on its own goes through: true when the file or folder lives only
        // in the cloud (OneDrive, Dropbox... "online only"), where reading it would download it. A file the user picked
        // themselves may still be opened; anything the app finds by itself is skipped. Attributes only - nothing is fetched
        public static bool OnlineOnly(string path)
        {
            try { var a = (int)File.GetAttributes(path); return (a & (CloudOnlyAttr | RecallOnOpen | (int)FileAttributes.Offline)) != 0; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return false; }
        }
        // one folder level being walked: what's done inside it, so a stopped walk can go on from here
        sealed class Frame { public string Path = ""; public long FB, FC, FL, FN; public bool Links, NoCk; public List<Done> Done = new List<Done>(); public DataDir Rec; public Node Node; }   /* 19 Dec PC review: FN - the newest change its data record had seen (its own files and its finished folders), Rec that record */
        sealed class Done { public string Name = ""; public long B, C, L; public Node N; }

        sealed class Walker
        {
            public Scan S; public Progress P; public DateTime Deadline, Now;
            public HashSet<string> NoOld;   /* where an old big file is Windows' or an app's own, not yours (Windows, Program Files) */
            public Dictionary<string, int> DataRoots;   /* AppData\Local, Roaming, LocalLow (2 levels kept), ProgramData (1) */
            public HashSet<string> Installs;   /* the uninstall list's install folders */
            public Dictionary<string, string> Places;   /* folder -> place name */
            public bool InTemp; public long TempOld;   /* hunt 19 H2-20: the temp files PC Care would clear (a week old) */
            public List<OldFile> Pool = new List<OldFile>();
            public int Tick;
            public HashSet<string> LinkRoots;   /* where hard links are looked for: the Windows folder */
            public HashSet<ulong> Seen;   /* the ids of hard-linked files already counted */
            public List<Frame> Stack = new List<Frame>(), Restore; public int RestoreAt;   /* the folders being walked; the saved ones being gone back into */
            public bool Gone; public string PartialFile; public DateTime NextSave; public int Breath; public bool Lean; public long MemBase = GC.GetTotalMemory(false);   /* what the app held when the walk began */
            public int Dones;   /* finished-folder names held over all open folders (DoneMax) */
            public System.Diagnostics.Stopwatch Work = System.Diagnostics.Stopwatch.StartNew();   /* time since the last sleep */
            public Dictionary<string, Cloud> CloudAt; public Cloud CurCloud;
        }

        // walks the drive (or any folder - the self-test walks a folder of its own); never throws for a folder it can't read
        public static Scan Run(string root, Progress p, IEnumerable<string> installs, TimeSpan limit) { return Run(root, p, installs, limit, null); }
        // partialFile: where a stopped walk keeps what it finished, and where it goes on from (null: start fresh, keep nothing).
        // limit 0: no time limit
        public static Scan Run(string root, Progress p, IEnumerable<string> installs, TimeSpan limit, string partialFile)
        {
            var s = new Scan { Drive = root, At = DateTime.Now, Volume = VolumeOf(root) };
            var started = DateTime.UtcNow;
            try { var di = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(root))); if (di.IsReady) { s.Total = di.TotalSize; s.Free = di.AvailableFreeSpace; } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var w = new Walker { S = s, P = p ?? new Progress(), Deadline = limit > TimeSpan.Zero ? DateTime.UtcNow + limit : DateTime.MaxValue, Now = DateTime.UtcNow, PartialFile = partialFile, NextSave = DateTime.UtcNow + SaveEvery };
            w.NoOld = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                try { string f = Environment.GetFolderPath(sf); if (!string.IsNullOrEmpty(f)) w.NoOld.Add(Norm(f)); } catch (PlatformNotSupportedException) { }
            // hunt 19 H2-3: on every drive, Windows' and the system's own places and other people's folders are never "your" files -
            // an old Windows on D:, the Recycle Bin (already deleted), Recovery, ProgramData, other users' profiles
            try
            {
                string driveRoot = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(root)) ?? "";
                if (driveRoot != "")
                {
                    foreach (var n in new[] { "Windows", "Windows.old", "Program Files", "Program Files (x86)", "ProgramData", "$Recycle.Bin", "Recovery", "System Volume Information", "$Windows.~BT", "$Windows.~WS", "$WinREAgent", "$SysReset", "Config.Msi", "MSOCache", "PerfLogs", "Intel", "AMD", "NVIDIA" })
                        w.NoOld.Add(Norm(System.IO.Path.Combine(driveRoot, n)));
                    string users = System.IO.Path.Combine(driveRoot, "Users"), me = Environment.UserName ?? "";
                    string myProfile = ""; try { myProfile = System.IO.Path.GetFileName((Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? "").TrimEnd('\\')) ?? ""; } catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* 19 Dec PC review: work PCs name the folder john.smith.CORP or user.000 - not the user name */
                    if (Directory.Exists(users)) foreach (var u in Directory.EnumerateDirectories(users)) { string un = System.IO.Path.GetFileName(u); if (!string.Equals(un, me, StringComparison.OrdinalIgnoreCase) && !string.Equals(un, myProfile, StringComparison.OrdinalIgnoreCase)) w.NoOld.Add(Norm(u)); }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            w.DataRoots = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                   pdata = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (local != "") { w.DataRoots[Norm(local)] = 2; w.DataRoots[Norm(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(local) ?? local, "LocalLow"))] = 2; }
            if (roam != "") w.DataRoots[Norm(roam)] = 2;
            if (pdata != "") w.DataRoots[Norm(pdata)] = 1;
            if (DataRootsFor != null) { w.DataRoots.Clear(); foreach (var dr in DataRootsFor) w.DataRoots[Norm(dr)] = 2; }
            w.Installs = new HashSet<string>((installs ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)).Select(Norm), StringComparer.OrdinalIgnoreCase);
            w.Places = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            w.LinkRoots = new HashSet<string>((LinkRootsFor ?? new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows) }).Where(x => !string.IsNullOrEmpty(x)).Select(Norm), StringComparer.OrdinalIgnoreCase);
            w.Seen = new HashSet<ulong>();
            foreach (var kv in KnownPlaces()) w.Places[Norm(kv.Value)] = kv.Key;   /* hunt 19 H2-10: where Windows says they are (moved to OneDrive or D:), not assumed under the profile */

            w.CloudAt = new Dictionary<string, Cloud>(StringComparer.OrdinalIgnoreCase);
            if (prof != "" && Norm(prof).StartsWith(Norm(root).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                try { foreach (var cd in new DirectoryInfo(prof).EnumerateDirectories()) if (CloudName(cd.Name)) { var c = new Cloud { Name = cd.Name, Path = Norm(cd.FullName) }; s.Clouds.Add(c); w.CloudAt[c.Path] = c; } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (partialFile != null) Resume(w, partialFile);   /* a walk stopped earlier: its finished folders are not walked again */

            string rootFull = System.IO.Path.GetFullPath(root);
            s.Root = new Node { Name = rootFull, Path = rootFull };
            long cache = 0;
            long logs = 0;
            s.Root.Bytes = Walk(w, rootFull, 0, s.Root, false, ref cache, false, ref logs, null, 0, false, -1); Lost(w);
            Measure(w, true);
            w.Seen = null;
            s.Root.Files = s.Files;
            s.Counted = s.Root.Bytes;
            if (s.Places.ContainsKey("temp")) s.Places["tempold"] = w.TempOld;
            s.Old = w.Pool.OrderBy(o => o.Modified).Take(KeepOld).ToList();
            s.Lean = w.Lean;
            if (s.Partial && partialFile != null && !w.P.TooBig) { }   /* stopped: the last saved point stays for next time */
            else if (partialFile != null) try { File.Delete(partialFile); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            s.Secs = (DateTime.UtcNow - started).TotalSeconds; s.At = DateTime.Now;   /* 19 Dec (H2-33): when the walk finished - "scanned at" and the 24 h are from what it shows */
            if (s.Total == 0) { s.Total = s.Counted; s.Free = 0; }
            return s;
        }
        // hunt 19 H2-10: the user's folders where Windows keeps them (Known Folders - a Downloads moved to D: or into OneDrive)
        internal static Dictionary<string, string> KnownPlaces()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            Action<string, string> add = (name, path) => { if (!string.IsNullOrEmpty(path)) d[name] = path; };
            string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            add("downloads", Remote.DownloadsDir());
            add("desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            add("documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            add("pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            add("videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            add("music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
            string od = Environment.GetEnvironmentVariable("OneDrive"); add("onedrive", !string.IsNullOrEmpty(od) ? od : prof != "" ? System.IO.Path.Combine(prof, "OneDrive") : "");
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); if (local != "") add("temp", System.IO.Path.Combine(local, "Temp"));
            return d;
        }
        // hunt 19 H2-12: an 8.3 short name (PROGRA~1) as the full name, so it meets the walk's paths
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint GetLongPathNameW(string s, StringBuilder l, uint n);
        internal static string LongName(string p)
        {
            if (p == null || p.IndexOf('~') < 0) return p;
            try { var sb = new StringBuilder(1024); uint n = GetLongPathNameW(p, sb, 1024); return n > 0 && n < 1024 ? sb.ToString() : p; }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) return p; throw; }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetVolumeInformationW(string root, StringBuilder name, int nameLen, out uint serial, out uint maxComp, out uint flags, StringBuilder fs, int fsLen);
        internal static string VolumeOf(string root)
        {
            try { uint ser, mc, fl; return GetVolumeInformationW(root, null, 0, out ser, out mc, out fl, null, 0) ? ser.ToString("X8", CultureInfo.InvariantCulture) : ""; }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) return ""; throw; }
        }
        internal static string Norm(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            try { p = System.IO.Path.GetFullPath(p); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return p.Length > 3 ? p.TrimEnd('\\', '/') : p;
        }

        // 22 Dec: a drive unplugged in the middle of a walk: what is left of it can't be read, and half a drive was kept as a whole one
        // ("shrank by 14 GB"). Asked only when a folder can't be read; the walk stops there and goes on when the drive is back
        internal static Func<bool> GoneFor;   /* the self-test's made-up drive */
        static bool Lost(Walker w)
        {
            if (w.Gone || w.S.Folders < 2) return w.Gone; bool gone = GoneFor != null ? GoneFor() : ListFor == null && !Directory.Exists(w.S.Drive);
            if (gone) { w.Gone = true; w.S.Partial = true; w.P.Stop = true; Program.Log("storage: " + w.S.Drive + " went away during the walk - not kept"); } return gone;
        }

        // the bytes under a folder; node: kept when depth <= KeepDepth. data: the AppData record this folder counts toward.
        // A folder the saved walk was inside is gone back into: its own files and its finished folders are taken from the save
        static long Walk(Walker w, string full, int depth, Node node, bool inCache, ref long cacheOut, bool inLogs, ref long logsOut, DataDir data, int dataLevel, bool links, int force)
        {
            var s = w.S; long total = 0, cacheHere = 0, logsHere = 0;
            if (w.P.Stop || DateTime.UtcNow > w.Deadline) { s.Partial = true; return 0; }
            full = Norm(full);
            if (depth > MaxDepth) { Blocked(s, full, node); return 0; }
            Frame old = null;
            if (w.Restore != null)
            {
                if (w.RestoreAt < w.Restore.Count && string.Equals(w.Restore[w.RestoreAt].Path, full, StringComparison.OrdinalIgnoreCase)) old = w.Restore[w.RestoreAt++];
                else w.Restore = null;   /* off the saved path (a folder gone since): walked fresh from here on */
            }
            if (old == null) s.Folders++;
            w.P.Now = full;
            string place; bool isPlace = w.Places.TryGetValue(full, out place);
            bool isInstall = w.Installs.Contains(full), noOld = w.NoOld.Contains(full);
            bool yours = !noOld && !w.NoOld.Any(n => full.StartsWith(n + "\\", StringComparison.OrdinalIgnoreCase));   /* not Windows' or Program Files': the ages count only these */
            links = links || w.LinkRoots.Contains(full);
            int rootLevels; bool dataRoot = w.DataRoots.TryGetValue(full, out rootLevels);
            Cloud prevCloud = w.CurCloud, cl; if (w.CloudAt.TryGetValue(full, out cl)) w.CurCloud = cl;
            bool wasTemp = w.InTemp; if (isPlace && place == "temp") w.InTemp = true;
            var fr = new Frame { Path = full, Links = links, Rec = data, Node = node }; w.Stack.Add(fr);
            IEnumerator<Entry> dirs = null;
            try
            {
                // its files: counted as Windows lists them, none kept (21 Dec: the folders come after, one at a time)
                IEnumerable<Entry> items;
                try { items = List(full, false); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; if (Lost(w)) return 0; if (old == null) Blocked(s, full, node); return 0; }
                try
                {
                    foreach (var it in items)
                    {
                        if (w.P.Stop) { s.Partial = true; break; }
                        if (old == null)   /* else its own files were counted before the walk stopped */
                            try
                            {
                                var a = it.Attr; string ff = Join(full, it.Name);
                                // accuracy hunt 13 Dec: only a real link is skipped (junction, symbolic link, app alias). OneDrive's files,
                                // CompactOS and deduplicated files are reparse points too - skipping them all counted a OneDrive folder full of
                                // local files as nothing
                                if ((a & FileAttributes.ReparsePoint) != 0 && IsLink(ff)) continue;   /* never followed, never counted twice */
                                long len = it.Length;
                                if (((int)a & (CloudOnlyAttr | RecallOnOpen)) != 0 || (a & FileAttributes.Offline) != 0) { s.CloudOnly += len; if (w.CurCloud != null) w.CurCloud.Remote += len; continue; }   /* online only: no space here, never opened */
                                // sparse or compressed (a WSL or Docker disk, NTFS or CompactOS compression): what it really takes on the disk -
                                // a 256 GB sparse disk holding 20 GB counted as 256
                                if ((a & (FileAttributes.SparseFile | FileAttributes.Compressed | FileAttributes.ReparsePoint)) != 0 && len > 0) { long d = OnDisk(ff); if (d >= 0 && d < len) { s.Sparse += len - d; len = d; } }
                                if (links && len >= 65536 && w.Seen.Count < SeenMax) { ulong id;   /* 19 Dec (H3-15): only files worth counting twice are opened - the many small ones cost an open each and weigh nothing */ if (LinkedId(ff, out id) && !w.Seen.Add(id)) { s.Shared += len; continue; } }   /* another name of a file already counted. 21 Dec: 150,000 ids at most */
                                total += len; s.Files++; w.P.Files++; w.P.Bytes += len;
                                if (w.CurCloud != null) w.CurCloud.Local += len;
                                int own = KindOf(it.Name), k = force >= 0 ? force : own; s.TypeBytes[k] += len; s.TypeFiles[k]++;
                                if (own == KVm && len >= 1L << 30) KeepVm(s, ff, len);
                                if (inCache) cacheHere += len;
                                var wt = new DateTime(it.WriteUtc, DateTimeKind.Utc);
                                if (w.InTemp && (w.Now - wt).TotalDays >= 7) w.TempOld += len;
                                if (inLogs) logsHere += len;
                                if (data != null && it.WriteUtc > data.Newest) data.Newest = it.WriteUtc;
                                if (yours) s.AgeBytes[AgeOf(wt, w.Now)] += len;
                                if (len >= BigOld && yours && (a & FileAttributes.System) == 0 && w.Now - wt >= OldAge) KeepOldFile(w, new OldFile { Path = ff, Bytes = len, Modified = wt.ToLocalTime() });
                            }
                            catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* a file gone or locked mid-walk: skipped */
                        if (++w.Tick % 256 == 0) { Breathe(w); if (DateTime.UtcNow > w.Deadline) { s.Partial = true; break; } }   /* give way: pauses and pace from DriveCheck; the time limit holds inside a huge folder too */
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; if (Lost(w)) return 0; if (old == null) { s.BlockedCount++; if (s.Blocked.Count < 20) s.Blocked.Add(full); } }   /* hunt 19 H2-6: a list that broke part-way - what it gave is kept and its folders are still walked; it's counted as partly unseen */
                if (old != null) { total = old.FB; cacheHere = old.FC; logsHere = old.FL; if (data != null && old.FN > data.Newest) data.Newest = old.FN; }   /* 19 Dec PC review: the skipped own files and finished folders keep their last change - an app folder in use is never "left by a removed app" after a resume */
                long filesHere = total; fr.FB = total; fr.FC = cacheHere; fr.FL = logsHere;
                Dictionary<string, Done> doneAt = null; string first = null;
                if (old != null)
                {
                    doneAt = new Dictionary<string, Done>(StringComparer.OrdinalIgnoreCase); foreach (var dn in old.Done) if (!doneAt.ContainsKey(dn.Name)) { doneAt[dn.Name] = dn; AddDone(w, fr, dn); }   /* 22 Dec (Adeeb's C:): all of them at once - the folder it stopped in is walked first, and a save made there forgot the ones beside it: stopped twice, they were read again and the kinds counted 382 GB of 331 */
                    if (w.Restore != null && w.RestoreAt < w.Restore.Count)   /* the folder it stopped in first */
                    {
                        string next = w.Restore[w.RestoreAt].Path, nname = DriveCheck.Leaf(next);
                        if (string.Equals(Norm(Join(full, nname)), next, StringComparison.OrdinalIgnoreCase) && (ListFor != null || Directory.Exists(next))) first = nname; else w.Restore = null;
                    }
                }
                bool kept = node != null && depth + 1 <= KeepDepth;   /* its folders get rows of their own */
                long foldB = 0, foldN = 0;   /* folders summed into "N smaller folders" as it went */
                bool broke = false;
                try { dirs = Folders(full, first).GetEnumerator(); } catch (Exception e) { if (e is OutOfMemoryException) throw; broke = true; }
                while (dirs != null)
                {
                    Entry sd;
                    try { if (!dirs.MoveNext()) break; sd = dirs.Current; }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; broke = true; Lost(w); break; }
                    if (++w.Tick % 256 == 0) Breathe(w);
                    if (w.P.Stop || DateTime.UtcNow > w.Deadline) { s.Partial = true; break; }
                    string sfull = Join(full, sd.Name);
                    try
                    {
                        if ((sd.Attr & FileAttributes.ReparsePoint) != 0 && IsLink(sfull)) continue;   /* never followed */
                        // 14 Dec: a folder whose list is only in the cloud is never gone into - listing it makes the cloud app fetch it
                        if (((int)sd.Attr & RecallOnOpen) != 0) { if (old == null) { s.CloudFolders++; if (w.CurCloud != null) w.CurCloud.Unlisted++; } continue; }
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; continue; }
                    Done was;
                    if (doneAt != null && doneAt.TryGetValue(sd.Name, out was))
                    {
                        total += was.B; cacheHere += was.C; logsHere += was.L;
                        if (kept && was.N != null) { node.Kids.Add(was.N); if (node.Kids.Count > FoldAt) Fold(w, node, fr, ref foldB, ref foldN); }
                        else if (kept) { foldB += was.B; foldN++; }   /* summed before it stopped */
                        continue;   /* already in fr.Done */
                    }
                    sfull = Norm(sfull);
                    Node child = kept && !w.Lean ? new Node { Name = sd.Name, Path = sfull } : null;
                    DataDir rec = data; int lvl = dataLevel;
                    if ((s.Data.Count >= 4000 && !(dataRoot && s.Data.Count < 8000)) || w.Lean) { }   /* enough: the rest count toward their parent record only - 19 Dec (H2-25): an app folder at the top of Roaming or ProgramData still gets its own record when Local filled the first 4,000 */
                    else if (dataRoot) { rec = new DataDir { Path = sfull, Name = sd.Name, Level = 1 }; lvl = rootLevels; s.Data.Add(rec); }
                    else if (data != null && dataLevel == 2 && data.Level == 1 && string.Equals(full, data.Path, StringComparison.OrdinalIgnoreCase))
                    { rec = new DataDir { Path = sfull, Name = data.Name + "\\" + sd.Name, Level = 2 }; s.Data.Add(rec); }
                    bool cacheBelow = inCache || CacheName.IsMatch(sd.Name);
                    bool logsBelow = inLogs || (!cacheBelow && LogFolder(sd.Name));
                    int fk = force >= 0 ? force : FolderKind(sd.Name);
                    long c = 0, lg = 0;
                    long b = Walk(w, sfull, depth + 1, child, cacheBelow, ref c, logsBelow, ref lg, rec, lvl, links, fk);
                    total += b; cacheHere += c; logsHere += lg;
                    if (rec != null && rec != data) { rec.Bytes = b; rec.Cache = c; rec.Logs = lg; if (data != null && rec.Newest > data.Newest) data.Newest = rec.Newest; }
                    if (child != null) { child.Bytes = b; node.Kids.Add(child); if (node.Kids.Count > FoldAt) Fold(w, node, fr, ref foldB, ref foldN); }
                    else if (kept) { foldB += b; foldN++; }   /* no row of its own (memory ran short): in "N smaller folders", so the rows still add up */
                    if (w.P.Stop || DateTime.UtcNow > w.Deadline) { s.Partial = true; continue; }   /* that folder is only part-counted: not saved as done. 19 Dec PC review: and the walk is partial - a Stop in the last folder of every level set nothing, and the saved progress was deleted */
                    if (force < 0 && fk >= 0) AddPile(s, fk, sd.Name, sfull, b);
                    AddDone(w, fr, new Done { Name = sd.Name, B = b, C = c, L = lg, N = child != null && !child.Folded ? child : null });
                    SaveSoon(w);
                }
                if (broke && old == null) { s.BlockedCount++; if (s.Blocked.Count < 20) s.Blocked.Add(full); }
                if (node != null)
                {
                    if (filesHere > 0 && depth < KeepDepth) node.Kids.Add(new Node { Name = "", Path = full, Bytes = filesHere });   /* "files here": the folder's own files, beside its folders */
                    if (foldN > 0) node.Kids.Add(new Node { Name = "*", Path = full, Bytes = foldB, Files = foldN });
                    Prune(node);
                }
                if (isInstall) s.Installs[full] = total;
                if (isPlace) s.Places[place] = total;
                cacheOut += cacheHere; logsOut += logsHere;
                return total;
            }
            finally { if (dirs != null) dirs.Dispose(); w.Dones -= fr.Done.Count; w.Stack.RemoveAt(w.Stack.Count - 1); w.CurCloud = prevCloud; w.InTemp = wasTemp; }
        }
        // a finished folder, kept so a stopped walk can skip it next time - 30,000 over all open folders at most: past that the
        // folder adding it isn't saved mid-way (it's walked again if the walk stops inside it)
        static void AddDone(Walker w, Frame fr, Done d)
        {
            if (fr.NoCk) return;
            if (w.Dones >= DoneMax || fr.Done.Count >= 20000) { fr.NoCk = true; w.Dones -= fr.Done.Count; fr.Done.Clear(); fr.Done.TrimExcess(); return; }
            fr.Done.Add(d); w.Dones++;
        }
        // 21 Dec: a folder's rows down to its biggest 16 folders while it is walked - the rest are summed, never held
        static void Fold(Walker w, Node node, Frame fr, ref long foldB, ref long foldN)
        {
            node.Kids.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
            for (int i = FoldTo; i < node.Kids.Count; i++) { var k = node.Kids[i]; foldB += k.Bytes; foldN++; k.Folded = true; }
            node.Kids.RemoveRange(FoldTo, node.Kids.Count - FoldTo);
            foreach (var d in fr.Done) if (d.N != null && d.N.Folded) d.N = null;   /* a stopped walk sums it again from its bytes */
        }
        // every few hundred entries: wait while DriveCheck says so (the PC is busy or in use), sleep the pace, watch memory
        static void Breathe(Walker w)
        {
            var p = w.P; long worked = w.Work.ElapsedMilliseconds;   /* before any waiting */
            if (p.Hold != null)
                while (!p.Stop)
                {
                    int h; try { h = p.Hold(); } catch (Exception e) { if (e is OutOfMemoryException) throw; h = 0; }
                    if (h <= 0) break; Thread.Sleep(Math.Min(h, 5000));
                }
            int nap = (int)Math.Min(2000, worked * p.Duty);
            if (nap > 0) Thread.Sleep(nap);
            w.Work.Restart();
            if (++w.Breath % 64 == 0) Measure(w, false);
        }
        // what the walk holds, by its own count (bytes a row, a name, a record, an id - generous), and the app's private memory.
        // 21 Dec: the app's .NET memory as a whole is not the walk's - it grows with the window and other pages over hours
        internal const int RowBytes = 400, NameBytes = 160, RecBytes = 420, IdBytes = 32, OldBytes = 320, FrameBytes = 1200;
        static int Rows(Node n) { int c = 1; foreach (var k in n.Kids) c += Rows(k); return c; }
        static long Held(Walker w)
        {
            long rows = 0; foreach (var f in w.Stack) if (f.Node != null) rows += Rows(f.Node);   /* the open folders' rows: each not yet in its parent's */
            if (w.Stack.Count == 0) rows = Rows(w.S.Root);
            foreach (var f in w.Restore ?? new List<Frame>()) foreach (var d in f.Done) if (d.N != null) rows += Rows(d.N);
            return rows * RowBytes + (long)w.Dones * NameBytes + (long)w.S.Data.Count * RecBytes + (long)(w.Seen != null ? w.Seen.Count : 0) * IdBytes + (long)w.Pool.Count * OldBytes + (long)w.Stack.Count * FrameBytes;
        }
        static void Measure(Walker w, bool last)
        {
            var p = w.P; long held = Held(w); if (held > p.PeakHeld) p.PeakHeld = held;
            long app = Math.Max(0, Native.PrivateBytes());   /* 22 Dec (memory): Process.PrivateMemorySize64 read every process and thread of the PC, garbage each time */
            if (app > p.PeakApp) p.PeakApp = app;
            if (last) return;
            if (held > p.MemLean && !w.Lean) { w.Lean = true; Program.Log("storage: lean at " + (held >> 20) + " MB held"); }
            if (held > p.MemStop) { p.TooBig = true; p.Stop = true; Program.Log("storage: stopped at " + (held >> 20) + " MB held (app " + (app >> 20) + " MB)"); return; }
            if (app > p.AppMax)
            {
                GC.Collect(); app = Math.Max(0, Native.PrivateBytes());
                if (app > p.AppMax) { p.LowMem = true; p.Stop = true; Program.Log("storage: paused - the app is at " + (app >> 20) + " MB (the walk holds " + (held >> 20) + " MB); it goes on later"); }
            }
        }
        static void KeepVm(Scan s, string path, long len)
        {
            s.Vms.Add(new OldFile { Path = path, Bytes = len });
            if (s.Vms.Count > 20) { s.Vms.Sort((a, b) => b.Bytes.CompareTo(a.Bytes)); s.Vms.RemoveRange(10, s.Vms.Count - 10); }
        }
        // the outermost code or game folder of its kind: counted, with the biggest one
        static void AddPile(Scan s, int kind, string name, string path, long bytes)
        {
            var p = s.Piles.FirstOrDefault(x => x.Kind == kind && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (p == null) { if (s.Piles.Count >= 40) return; p = new Pile { Kind = kind, Name = name }; s.Piles.Add(p); }
            p.Count++; p.Bytes += bytes; if (bytes > p.TopBytes) { p.TopBytes = bytes; p.Top = path; }
        }
        // ---------- hard links: a file's id when it has more than one name (the volume serial and the file index together)
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct BHFI { public uint Attr; public long Created, Accessed, Written; public uint Serial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(IntPtr h, out BHFI info);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        // ---------- reparse points and sizes on the disk
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]   /* FILETIMEs are two DWORDs: 8-byte alignment shifted every field after Attr */
        struct FINDDATA { public uint Attr; public long Created, Accessed, Written; public uint SizeHigh, SizeLow, Reserved0, Reserved1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileW(string name, out FINDDATA d);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetCompressedFileSizeW(string name, out uint high);
        static string Long(string path) { return path.Length >= 260 && !path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\" + path : path; }
        // a reparse point that points somewhere else: a symbolic link, a junction or mount point, an app alias (WindowsApps);
        // any other tag (OneDrive and cloud placeholders, dedup, compression) is a real file or folder here and is counted;
        // an entry Windows won't describe is treated as a link (the old, safe answer)
        internal static bool IsLink(string path)
        {
            FINDDATA d; IntPtr h = FindFirstFileW(Long(path), out d);
            if (h == IntPtr.Zero || h == new IntPtr(-1)) return true;
            FindClose(h);
            uint tag = d.Reserved0;   /* dwReserved0: the reparse tag when the reparse attribute is set */
            return tag == 0xA000000C || tag == 0xA0000003 || tag == 0x8000001B || tag == 0x8000000A;   /* SYMLINK, MOUNT_POINT, APPEXECLINK, DFS (a share's link) */
        }
        // the bytes a file takes on the disk (sparse and compressed files take less than their length); -1 when Windows doesn't say
        internal static long OnDisk(string path)
        {
            uint hi; uint lo = GetCompressedFileSizeW(Long(path), out hi);
            if (lo == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0) return -1;
            return ((long)hi << 32) | lo;
        }
        static bool LinkedId(string path, out ulong id)
        {
            id = 0;
            /* attributes only (the contents are never read), shared with everyone, never following a link */
            IntPtr h = CreateFileW(path.Length >= 260 && !path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\" + path : path, 0x80, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
            if (h == IntPtr.Zero || h == new IntPtr(-1)) return false;
            try
            {
                BHFI i; if (!GetFileInformationByHandle(h, out i) || i.Links < 2) return false;
                id = ((ulong)i.Serial << 48) ^ ((ulong)i.IndexHigh << 32) ^ i.IndexLow; return true;
            }
            finally { CloseHandle(h); }
        }
        // a walk that couldn't read the drive at all (gone, locked, no access): not kept, so the next visit tries again
        public static bool Unreadable(Scan s) { return s == null || (s.Files == 0 && s.Root != null && s.Root.Blocked); }
        static void Blocked(Scan s, string path, Node node)
        {
            s.BlockedCount++; if (s.Blocked.Count < 20) s.Blocked.Add(path);
            if (node != null) node.Blocked = true;
        }
        static void KeepOldFile(Walker w, OldFile o)
        {
            w.Pool.Add(o);
            if (w.Pool.Count > OldPool) { w.Pool.Sort((a, b) => a.Modified.CompareTo(b.Modified)); w.Pool.RemoveRange(OldPool / 2, w.Pool.Count - OldPool / 2); }   /* hunt 19 H2-15: keeps the oldest (the list is "oldest first"), not the biggest */
        }
        // the biggest kids stay; the rest fold into one "everything else" (its name "*")
        internal static void Prune(Node n)
        {
            n.Kids.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
            var star = n.Kids.FirstOrDefault(k => k.Name == "*");   /* 21 Dec: folders already summed while it was walked */
            if (n.Kids.Count <= KeepKids) { if (star != null) { n.Kids.Remove(star); n.Kids.Add(star); } return; }
            /* 19 Dec (H2-37): "Files in this folder" (Name "") is never folded into "N smaller folders" - it stays its own row */
            var here = n.Kids.FirstOrDefault(k => k.Name == ""); var folders = n.Kids.Where(k => k.Name != "" && k.Name != "*").ToList();
            int keep = KeepKids - 1 - (here != null ? 1 : 0);
            var rest = folders.Skip(keep).ToList(); n.Kids = folders.Take(keep).ToList();
            if (here != null) { n.Kids.Add(here); n.Kids.Sort((a, b) => b.Bytes.CompareTo(a.Bytes)); }
            n.Kids.Add(new Node { Name = "*", Path = n.Path, Bytes = rest.Sum(r => r.Bytes) + (star != null ? star.Bytes : 0), Files = rest.Count + (star != null ? star.Files : 0) });   /* the folded ones stay last */
        }

        // ---------- a walk that stops goes on later: every 2 minutes (and never inside the Windows folder, whose hard links
        // can't be saved) what is finished is written to the partial file; Resume reads it back before the walk starts
        static void SaveSoon(Walker w)
        {
            if (w.PartialFile == null || w.Gone || DateTime.UtcNow < w.NextSave) return;
            foreach (var f in w.Stack) if (f.Links || f.NoCk) return;
            w.NextSave = DateTime.UtcNow + SaveEvery;
            try { SafeFile.WriteText(w.PartialFile, SavePartial(w)); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("storage partial: " + e.Message); }
        }
        static string SavePartial(Walker w)
        {
            var s = w.S; var b = new StringBuilder("partial\t1\n");
            var open = new HashSet<string>(w.Stack.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);   /* folders still being walked: their records are made again */
            b.Append("drive\t").Append(Clean(s.Drive)).Append('\n');
            b.Append("volume\t").Append(Clean(s.Volume)).Append('\n');
            b.Append("at\t").Append(L64(s.At.ToUniversalTime().Ticks)).Append('\n');
            b.Append("prog\t").Append(L64(w.P.Files)).Append('\t').Append(L64(w.P.Bytes)).Append('\n');
            b.Append("tempold\t").Append(L64(w.TempOld)).Append('\n');   /* 19 Dec PC review: the week-old temp files counted so far - a resumed walk said far fewer */
            b.Append("sizes\t").Append(L64(s.Files)).Append('\t').Append(L64(s.Folders)).Append('\t').Append(L64(s.CloudOnly)).Append('\t').Append(L64(s.Shared)).Append('\t').Append(L64(s.Sparse)).Append('\t').Append(s.CloudFolders).Append('\t').Append(s.BlockedCount).Append('\n');
            for (int i = 0; i < Kinds.Length; i++) b.Append("kind\t").Append(i).Append('\t').Append(L64(s.TypeBytes[i])).Append('\t').Append(L64(s.TypeFiles[i])).Append('\n');
            for (int i = 0; i < Ages.Length; i++) b.Append("age\t").Append(i).Append('\t').Append(L64(s.AgeBytes[i])).Append('\n');
            foreach (var o in w.Pool) b.Append("old\t").Append(L64(o.Bytes)).Append('\t').Append(L64(o.Modified.ToUniversalTime().Ticks)).Append('\t').Append(Clean(o.Path)).Append('\n');
            foreach (var x in s.Blocked) b.Append("bpath\t").Append(Clean(x)).Append('\n');
            foreach (var d in s.Data) if (!open.Contains(d.Path)) b.Append("data\t").Append(d.Level).Append('\t').Append(L64(d.Bytes)).Append('\t').Append(L64(d.Cache)).Append('\t').Append(Clean(d.Name)).Append('\t').Append(Clean(d.Path)).Append('\t').Append(L64(d.Logs)).Append('\t').Append(L64(d.Newest)).Append('\n');
            foreach (var kv in s.Installs) b.Append("install\t").Append(L64(kv.Value)).Append('\t').Append(Clean(kv.Key)).Append('\n');
            foreach (var kv in s.Places) b.Append("place\t").Append(L64(kv.Value)).Append('\t').Append(Clean(kv.Key)).Append('\n');
            SaveExtras(b, s);
            foreach (var f in w.Stack)
            {
                b.Append("frame\t").Append(L64(f.FB)).Append('\t').Append(L64(f.FC)).Append('\t').Append(L64(f.FL)).Append('\t').Append(Clean(f.Path)).Append('\t').Append(L64(f.Rec != null ? f.Rec.Newest : 0)).Append('\n');   /* 19 Dec PC review: the newest change last, so an older save still reads */
                foreach (var d in f.Done)
                {
                    b.Append("done\t").Append(L64(d.B)).Append('\t').Append(L64(d.C)).Append('\t').Append(L64(d.L)).Append('\t').Append(Clean(d.Name)).Append('\n');
                    if (d.N != null) { Action<Node, int> node = null; node = (n, dd) => { b.Append("dn\t").Append(dd).Append('\t').Append(L64(n.Bytes)).Append('\t').Append(L64(n.Files)).Append('\t').Append(n.Blocked ? "1" : "0").Append('\t').Append(Clean(n.Name)).Append('\t').Append(Clean(n.Path)).Append('\n'); foreach (var k in n.Kids) node(k, dd + 1); }; node(d.N, 0); }
                }
            }
            return b.ToString();
        }
        // a partial walk of the same drive, under two weeks old: its numbers and where it was. Anything wrong: start fresh
        static void Resume(Walker w, string file)
        {
            try
            {
                if (!File.Exists(file)) return;
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(14)) { File.Delete(file); return; }
                var t = File.ReadAllText(file, Encoding.UTF8); if (!t.StartsWith("partial\t1\n", StringComparison.Ordinal)) return;
                var s = new Scan { Drive = w.S.Drive, Total = w.S.Total, Free = w.S.Free, Clouds = w.S.Clouds };
                var pool = new List<OldFile>(); var frames = new List<Frame>(); Done lastDone = null; var stack = new List<Node>(); long pf = 0, pb = 0, tempOld = 0; DateTime at = w.S.At;
                foreach (var line in t.Split('\n'))
                {
                    var f = line.Split('\t'); if (f.Length < 2) continue;
                    Func<int, long> n = i => long.Parse(f[i], CultureInfo.InvariantCulture);
                    switch (f[0])
                    {
                        case "drive": if (f[1] != w.S.Drive) return; break;
                        case "volume": if (f[1] != "" && w.S.Volume != "" && f[1] != w.S.Volume) return; break;
                        case "at": at = new DateTime(n(1), DateTimeKind.Utc).ToLocalTime(); break;
                        case "prog": pf = n(1); pb = n(2); break;
                        case "tempold": tempOld = n(1); break;
                        case "sizes": s.Files = n(1); s.Folders = n(2); s.CloudOnly = n(3); s.Shared = n(4); s.Sparse = n(5); s.CloudFolders = (int)n(6); s.BlockedCount = (int)n(7); break;
                        case "kind": { int i = (int)n(1); if (i >= 0 && i < Kinds.Length) { s.TypeBytes[i] = n(2); s.TypeFiles[i] = n(3); } break; }
                        case "age": { int i = (int)n(1); if (i >= 0 && i < Ages.Length) s.AgeBytes[i] = n(2); break; }
                        case "old": pool.Add(new OldFile { Bytes = n(1), Modified = new DateTime(n(2), DateTimeKind.Utc).ToLocalTime(), Path = f[3] }); break;
                        case "bpath": if (s.Blocked.Count < 20) s.Blocked.Add(f[1]); break;
                        case "data": if (s.Data.Count < 8000) s.Data.Add(new DataDir { Level = (int)n(1), Bytes = n(2), Cache = n(3), Name = f[4], Path = f[5], Logs = f.Length > 6 ? n(6) : 0, Newest = f.Length > 7 ? n(7) : 0 }); break;
                        case "install": s.Installs[f[2]] = n(1); break;
                        case "place": s.Places[f[2]] = n(1); break;
                        case "frame": frames.Add(new Frame { FB = n(1), FC = n(2), FL = n(3), Path = f[4], FN = f.Length > 5 ? n(5) : 0 }); lastDone = null; break;
                        case "done": if (frames.Count == 0) return; lastDone = new Done { B = n(1), C = n(2), L = n(3), Name = f[4] }; frames[frames.Count - 1].Done.Add(lastDone); stack.Clear(); break;
                        case "dn":
                            {
                                if (lastDone == null) return; int d = (int)n(1); var nd = new Node { Bytes = n(2), Files = n(3), Blocked = f[4] == "1", Name = f[5], Path = f[6] };
                                if (d == 0) { lastDone.N = nd; stack.Clear(); stack.Add(nd); }
                                else { if (d > stack.Count) return; stack[d - 1].Kids.Add(nd); if (stack.Count > d) stack.RemoveRange(d, stack.Count - d); stack.Add(nd); }
                                break;
                            }
                        default: LoadExtra(s, f); break;
                    }
                }
                if (frames.Count == 0) return;
                var ws = w.S; ws.At = at; ws.Files = s.Files; ws.Folders = s.Folders; ws.CloudOnly = s.CloudOnly; ws.Shared = s.Shared; ws.Sparse = s.Sparse; ws.CloudFolders = s.CloudFolders; ws.BlockedCount = s.BlockedCount;
                ws.TypeBytes = s.TypeBytes; ws.TypeFiles = s.TypeFiles; ws.AgeBytes = s.AgeBytes; ws.Blocked = s.Blocked; ws.Data = s.Data; ws.Installs = s.Installs; ws.Places = s.Places; ws.Piles = s.Piles; ws.Vms = s.Vms;
                foreach (var c in s.SavedClouds) { var mine = ws.Clouds.FirstOrDefault(x => string.Equals(x.Path, c.Path, StringComparison.OrdinalIgnoreCase)); if (mine != null) { mine.Local = c.Local; mine.Remote = c.Remote; mine.Unlisted = c.Unlisted; } }
                w.Pool = pool; w.Restore = frames; w.RestoreAt = 0; w.P.Files = pf; w.P.Bytes = pb; w.TempOld = tempOld;
                Program.Log("storage: going on from " + frames[frames.Count - 1].Path);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("storage partial: " + e.Message); }
        }
        // what 1.1.9's weekly check added to a kept walk: cloud folders, code and game piles, virtual disks
        static void SaveExtras(StringBuilder b, Scan s)
        {
            b.Append("cfold\t").Append(s.CloudFolders).Append('\t').Append(s.Lean ? "1" : "0").Append('\n');
            foreach (var c in s.Clouds) b.Append("cloud\t").Append(L64(c.Local)).Append('\t').Append(L64(c.Remote)).Append('\t').Append(c.Unlisted).Append('\t').Append(Clean(c.Name)).Append('\t').Append(Clean(c.Path)).Append('\n');
            foreach (var p in s.Piles) b.Append("pile\t").Append(p.Kind).Append('\t').Append(p.Count).Append('\t').Append(L64(p.Bytes)).Append('\t').Append(L64(p.TopBytes)).Append('\t').Append(Clean(p.Name)).Append('\t').Append(Clean(p.Top)).Append('\n');
            foreach (var v in s.Vms.OrderByDescending(x => x.Bytes).Take(10)) b.Append("vm\t").Append(L64(v.Bytes)).Append('\t').Append(Clean(v.Path)).Append('\n');
        }
        static void LoadExtra(Scan s, string[] f)
        {
            Func<int, long> n = i => long.Parse(f[i], CultureInfo.InvariantCulture);
            switch (f[0])
            {
                case "cfold": s.CloudFolders = (int)n(1); s.Lean = f.Length > 2 && f[2] == "1"; break;
                case "cloud": if (f.Length > 5 && s.SavedClouds.Count < 20) s.SavedClouds.Add(new Cloud { Local = n(1), Remote = n(2), Unlisted = (int)n(3), Name = f[4], Path = f[5] }); break;
                case "pile": if (f.Length > 6 && s.Piles.Count < 40) s.Piles.Add(new Pile { Kind = (int)n(1), Count = (int)n(2), Bytes = n(3), TopBytes = n(4), Name = f[5], Top = f[6] }); break;
                case "vm": if (f.Length > 2 && s.Vms.Count < 10) s.Vms.Add(new OldFile { Bytes = n(1), Path = f[2] }); break;
            }
        }

        // ---------- kept between visits: one small text file a drive, beside the other data
        public static string FileFor(string drive) { return FileFor(drive, ".txt"); }
        public static string PartialFor(string drive) { return FileFor(drive, ".partial"); }
        public static string HistoryFor(string drive) { return FileFor(drive, "-history.txt"); }
        internal static string FileFor(string drive, string ext)
        {
            string letter = new string((drive ?? "").Where(char.IsLetterOrDigit).Take(8).ToArray()); if (letter == "") letter = "root";
            return System.IO.Path.Combine(Program.DataDir, "storage-" + letter + ext);
        }
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        static string L64(long v) { return v.ToString(CultureInfo.InvariantCulture); }
        public static string Save(Scan s)
        {
            var b = new StringBuilder("storage\t3\n");   /* 3: data folders carry their last change (14 Dec); a 2 is read but checked again soon */
            b.Append("drive\t").Append(Clean(s.Drive)).Append('\n');
            b.Append("volume\t").Append(Clean(s.Volume)).Append('\n');
            b.Append("at\t").Append(L64(s.At.ToUniversalTime().Ticks)).Append('\t').Append(s.Secs.ToString("0.0", CultureInfo.InvariantCulture)).Append('\n');
            b.Append("sizes\t").Append(L64(s.Total)).Append('\t').Append(L64(s.Free)).Append('\t').Append(L64(s.Counted)).Append('\t').Append(L64(s.Files)).Append('\t').Append(L64(s.Folders)).Append('\t').Append(L64(s.CloudOnly)).Append('\t').Append(s.Partial ? "1" : "0").Append('\t').Append(L64(s.Shared)).Append('\t').Append(L64(s.Sparse)).Append('\n');
            Action<Node, int> node = null;
            node = (n, d) => { b.Append("node\t").Append(d).Append('\t').Append(L64(n.Bytes)).Append('\t').Append(L64(n.Files)).Append('\t').Append(n.Blocked ? "1" : "0").Append('\t').Append(Clean(n.Name)).Append('\t').Append(Clean(n.Path)).Append('\n'); foreach (var k in n.Kids) node(k, d + 1); };
            node(s.Root, 0);
            for (int i = 0; i < Kinds.Length; i++) b.Append("kind\t").Append(i).Append('\t').Append(L64(s.TypeBytes[i])).Append('\t').Append(L64(s.TypeFiles[i])).Append('\n');
            for (int i = 0; i < Ages.Length; i++) b.Append("age\t").Append(i).Append('\t').Append(L64(s.AgeBytes[i])).Append('\n');
            foreach (var o in s.Old) b.Append("old\t").Append(L64(o.Bytes)).Append('\t').Append(L64(o.Modified.ToUniversalTime().Ticks)).Append('\t').Append(Clean(o.Path)).Append('\n');
            b.Append("blocked\t").Append(s.BlockedCount).Append('\n');
            foreach (var x in s.Blocked) b.Append("bpath\t").Append(Clean(x)).Append('\n');
            foreach (var d in s.Data) b.Append("data\t").Append(d.Level).Append('\t').Append(L64(d.Bytes)).Append('\t').Append(L64(d.Cache)).Append('\t').Append(Clean(d.Name)).Append('\t').Append(Clean(d.Path)).Append('\t').Append(L64(d.Logs)).Append('\t').Append(L64(d.Newest)).Append('\n');
            foreach (var kv in s.Installs) b.Append("install\t").Append(L64(kv.Value)).Append('\t').Append(Clean(kv.Key)).Append('\n');
            foreach (var kv in s.Places) b.Append("place\t").Append(L64(kv.Value)).Append('\t').Append(Clean(kv.Key)).Append('\n');
            SaveExtras(b, s);
            return b.ToString();
        }
        // null when the text isn't a kept walk (or is damaged): the page then simply walks again
        public static Scan Load(string text)
        {
            if (string.IsNullOrEmpty(text) || !(text.StartsWith("storage\t3\n", StringComparison.Ordinal) || text.StartsWith("storage\t2\n", StringComparison.Ordinal))) return null;   /* a walk kept by 1.1.9's first builds (no ages, games or logs): walked again */
            var s = new Scan(); var stack = new List<Node>(); bool root = false; int nodes = 0;
            try
            {
                foreach (var line in text.Split('\n'))
                {
                    var f = line.Split('\t'); if (f.Length < 2) continue;
                    Func<int, long> n = i => { long v = long.Parse(f[i], CultureInfo.InvariantCulture); if (v < 0) throw new FormatException("negative"); return v; };   /* 19 Dec (H2-28): a damaged kept walk is walked again, never drawn */
                    switch (f[0])
                    {
                        case "drive": s.Drive = f[1]; break;
                        case "volume": s.Volume = f[1]; break;
                        case "at": s.At = new DateTime(n(1), DateTimeKind.Utc).ToLocalTime(); if (f.Length > 2) { s.Secs = double.Parse(f[2], CultureInfo.InvariantCulture); if (double.IsNaN(s.Secs) || double.IsInfinity(s.Secs) || s.Secs < 0) s.Secs = 0; } break;
                        case "sizes": s.Total = n(1); s.Free = n(2); s.Counted = n(3); s.Files = n(4); s.Folders = n(5); s.CloudOnly = n(6); s.Partial = f[7] == "1"; if (f.Length > 8) s.Shared = n(8); if (f.Length > 9) s.Sparse = n(9); break;
                        case "node":
                            {
                                int d = int.Parse(f[1], CultureInfo.InvariantCulture); if (d < 0 || d > KeepDepth || d > stack.Count || ++nodes > 500000) return null;
                                var nd = new Node { Bytes = n(2), Files = n(3), Blocked = f[4] == "1", Name = f[5], Path = f[6] };
                                if (d == 0) { if (root) return null; s.Root = nd; root = true; stack.Clear(); stack.Add(nd); }
                                else { stack[d - 1].Kids.Add(nd); if (stack.Count > d) stack.RemoveRange(d, stack.Count - d); stack.Add(nd); }
                                break;
                            }
                        case "age": { int i = int.Parse(f[1], CultureInfo.InvariantCulture); if (i >= 0 && i < Ages.Length) s.AgeBytes[i] = n(2); break; }
                        case "kind": { int i = int.Parse(f[1], CultureInfo.InvariantCulture); if (i >= 0 && i < Kinds.Length) { s.TypeBytes[i] = n(2); s.TypeFiles[i] = n(3); } break; }
                        case "old": if (s.Old.Count < KeepOld) s.Old.Add(new OldFile { Bytes = n(1), Modified = new DateTime(n(2), DateTimeKind.Utc).ToLocalTime(), Path = f[3] }); break;
                        case "blocked": s.BlockedCount = (int)n(1); break;
                        case "bpath": if (s.Blocked.Count < 20) s.Blocked.Add(f[1]); break;
                        case "data": if (s.Data.Count < 8000) s.Data.Add(new DataDir { Level = (int)n(1), Bytes = n(2), Cache = n(3), Name = f[4], Path = f[5], Logs = f.Length > 6 ? n(6) : 0, Newest = f.Length > 7 ? n(7) : 0 }); break;
                        case "install": if (s.Installs.Count < 2000) s.Installs[f[2]] = n(1); break;
                        case "place": s.Places[f[2]] = n(1); break;
                        default: LoadExtra(s, f); break;
                    }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
            if (root) { s.Clouds = s.SavedClouds; s.SavedClouds = new List<Cloud>(); }
            return root ? s : null;
        }
        // the kept walk of a drive, or null
        public static Scan Kept(string drive)
        {
            try
            {
                string p = FileFor(drive); if (!File.Exists(p) || new FileInfo(p).Length > (64L << 20)) return null; var s = Load(File.ReadAllText(p, Encoding.UTF8));   /* 19 Dec (H2-28): a kept walk is never this big - a replaced file isn't read whole */ if (s == null || s.Drive != drive) return null;
                if (s.Volume != "") { string now = VolumeOf(drive); if (now != "" && now != s.Volume) return null; }   /* hunt 19 H2-21: a different disk on this letter */
                return s;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("storage: " + e.Message); return null; }
        }
        // 19 Dec PC review (H2-29 "90 days unopened"): My storage showing a drive's kept walk marks it and its history opened (their
        // last-access time, set by hand - Windows may not keep it), so Program.TidyTmp's 90 days count from the last look
        public static void Opened(string drive)
        {
            foreach (var p in new[] { FileFor(drive), HistoryFor(drive) })
                try { if (File.Exists(p)) File.SetLastAccessTimeUtc(p, DateTime.UtcNow); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
        public static void Keep(Scan s)
        {
            try { SafeFile.WriteText(FileFor(s.Drive), Save(s)); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("storage: " + e.Message); }
        }
        // once a day: a kept walk younger than that is shown as it is
        public static bool Stale(Scan s, DateTime now) { return s == null || now - s.At >= TimeSpan.FromDays(1) || s.At > now.AddMinutes(5); }

        // ---------- apps: the uninstall list, matched to what the walk counted
        public sealed class App
        {
            public string Name = "", Publisher = "", Install = "", Version = "", Waiting = "", Exe = "", IconFile = "";   /* Waiting: a newer version already downloaded, used after a restart of the app */   /* IconFile: DisplayIcon's file (exe, ico or dll) for the row's picture */   /* Exe: the program the uninstall list names (DisplayIcon), "" when it names none */
            public DateTime Installed;   /* MinValue when the list doesn't say */
            public long RegKb;          /* the uninstall list's own estimate (KB), shown only as "about" */
            public long Measured = -1;  /* the install folder, counted by the walk: exact */
            public long Data = -1, Cache = -1, Logs = -1;   /* AppData folders that look like this app's: about; -1 = can't see. Cache and Logs are inside Data */
            public List<string> DataPaths = new List<string>();
            public long Known { get { return Math.Max(0, Measured >= 0 ? Measured : RegKb * 1024) + Math.Max(0, Data); } }
        }
        // Chrome, Edge and Brave put an update beside the running program (new_chrome.exe) until the browser is restarted; the
        // uninstall list already names the new one
        internal static string InUse(string icon, string listed, out string waiting)
        {
            waiting = ""; string exe = ExeOf(icon); if (string.IsNullOrEmpty(exe)) return listed;
            try
            {
                string dir = System.IO.Path.GetDirectoryName(exe); if (dir == null || !File.Exists(System.IO.Path.Combine(dir, "new_" + System.IO.Path.GetFileName(exe)))) return listed;
                string v = (System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "").Trim(); if (v == "" || v == listed) return listed; waiting = listed; return v;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw; return listed; }
        }
        public static List<App> InstalledApps()
        {
            var list = new List<App>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var keys = new List<Microsoft.Win32.RegistryKey>();
                foreach (var hive in new[] { Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryHive.CurrentUser })
                    foreach (var view in new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 })
                    {
                        if (hive == Microsoft.Win32.RegistryHive.CurrentUser && view == Microsoft.Win32.RegistryView.Registry32) continue;
                        try
                        {
                            using (var bk = Microsoft.Win32.RegistryKey.OpenBaseKey(hive, view))
                            using (var un = bk.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                            {
                                if (un == null) continue;
                                foreach (var sub in un.GetSubKeyNames().Take(3000))
                                    try
                                    {
                                        using (var k = un.OpenSubKey(sub))
                                        {
                                            if (k == null) continue;
                                            string name = k.GetValue("DisplayName") as string;
                                            if (string.IsNullOrWhiteSpace(name)) continue;
                                            object sc = k.GetValue("SystemComponent"); if (sc is int && (int)sc == 1) continue;
                                            if (k.GetValue("ParentKeyName") != null) continue;   /* an update of another entry */
                                            string rt = k.GetValue("ReleaseType") as string; if (rt != null && rt.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                            var a = new App { Name = name.Trim(), Publisher = ((k.GetValue("Publisher") as string) ?? "").Trim() };
                                            string loc = Environment.ExpandEnvironmentVariables(((k.GetValue("InstallLocation") as string) ?? "").Trim().Trim('"')).Trim();   /* hunt 19 H2-12: "%ProgramFiles%\\App" too */
                                            if (loc != "" && loc.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0 && System.IO.Path.IsPathRooted(loc)) a.Install = Norm(LongName(loc));
                                            object es = k.GetValue("EstimatedSize"); if (es is int) { long kb = (uint)(int)es; a.RegKb = kb > 1024L * 1024 * 1024 ? 0 : kb; }   /* 19 Dec (H2-39): a DWORD - unsigned; over 1 TB for one app means it was written in bytes, so it is ignored */
                                            string newer; a.Version = InUse(k.GetValue("DisplayIcon") as string, ((k.GetValue("DisplayVersion") as string) ?? "").Trim(), out newer); a.Waiting = newer;
                                            a.Exe = ExeOf(k.GetValue("DisplayIcon") as string); a.IconFile = IconOf(k.GetValue("DisplayIcon") as string);
                                            DateTime idt; string id = (k.GetValue("InstallDate") as string ?? "").Trim();
                                            if (id.Length == 8 && DateTime.TryParseExact(id, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out idt)) a.Installed = idt;
                                            if (seen.Add(a.Name + "|" + a.Publisher + "|" + (a.Install ?? ""))) list.Add(a);   /* hunt 19 H2-13: a second install somewhere else is its own row */
                                        }
                                    }
                                    catch (Exception e) { if (e is OutOfMemoryException) throw; }
                            }
                        }
                        catch (Exception e) { if (e is OutOfMemoryException) throw; }
                    }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("storage apps: " + e.Message); }
            return list;
        }
        // the program in an uninstall entry's DisplayIcon ("C:\\...\\app.exe,0"): an .exe only - an .ico or an installer's own
        // copy isn't the app
        internal static string ExeOf(string icon)
        {
            string p = (icon ?? "").Trim(); int comma = p.LastIndexOf(','); if (comma > 0 && p.IndexOf(".exe", comma, StringComparison.OrdinalIgnoreCase) < 0) p = p.Substring(0, comma);
            p = p.Trim().Trim('"');
            bool rooted = p.Length > 3 && ((char.IsLetter(p[0]) && p[1] == ':' && p[2] == '\\') || p.StartsWith(@"\\", StringComparison.Ordinal));
            if (!p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !rooted || p.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0) return "";
            string n = p.Substring(p.LastIndexOfAny(new[] { '\\', '/' }) + 1);   /* Windows' separator, also where the self-test runs on another system */
            if (n.StartsWith("unins", StringComparison.OrdinalIgnoreCase) || n.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("install", StringComparison.OrdinalIgnoreCase) >= 0 || n.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase)) return "";
            return p;
        }
        // the file in DisplayIcon without its icon number ("C:\\...\\app.exe,0" -> the exe), "" when it isn't a plain local path
        internal static string IconOf(string icon)
        {
            string p = (icon ?? "").Trim(); int comma = p.LastIndexOf(','); if (comma > 0 && p.Substring(comma + 1).Trim().TrimStart('-').All(char.IsDigit)) p = p.Substring(0, comma);
            p = p.Trim().Trim('"');
            bool rooted = p.Length > 3 && char.IsLetter(p[0]) && p[1] == ':' && p[2] == '\\';   /* a network path could hang the page */
            string e = p.Length > 4 ? p.Substring(p.Length - 4).ToLowerInvariant() : "";
            return rooted && (e == ".exe" || e == ".ico" || e == ".dll") && p.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0 ? p : "";
        }
        // an install folder that is a whole drive, Windows or Program Files itself is no app's own folder
        internal static bool OwnFolder(string p)
        {
            if (string.IsNullOrEmpty(p) || p.Length <= 3) return false;
            // hunt 19 H2-11: nothing inside Windows, the Users folder itself, and the shared folders (Common Files) are an app's own
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows), prof0 = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (win != "" && p.StartsWith(Norm(win) + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            string users = prof0 != "" ? System.IO.Path.GetDirectoryName(Norm(prof0)) ?? "" : ""; if (users != "" && string.Equals(Norm(users), p, StringComparison.OrdinalIgnoreCase)) return false;
            string leaf = p.Substring(p.LastIndexOf('\\') + 1); if (leaf.Equals("Common Files", StringComparison.OrdinalIgnoreCase) || leaf.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData })
                try { string f = Environment.GetFolderPath(sf); if (f != "" && string.Equals(Norm(f), p, StringComparison.OrdinalIgnoreCase)) return false; } catch (PlatformNotSupportedException) { }
            return true;
        }

        static readonly HashSet<string> NoiseWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "inc", "llc", "ltd", "limited", "corp", "corporation", "co", "gmbh", "the", "for", "and", "x64", "x86", "64", "32", "bit", "version", "update", "edition", "app", "software", "technologies", "systems", "company", "sa", "ag", "bv", "srl", "pty" };
        static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "microsoft", "packages", "temp", "programs", "windows", "common", "cache", "local", "roaming", "data", "crashdumps", "d3dscache", "connecteddevicesplatform", "comms", "publishers", "virtualstore", "package cache", "regid", "ssh", "intel", "nvidia", "amd" };
        internal static List<string> Words(string s)
        {
            var outp = new List<string>(); var cur = new StringBuilder();
            foreach (char c in (s ?? "") + " ")
            {
                if (char.IsLetterOrDigit(c)) { cur.Append(char.ToLowerInvariant(c)); continue; }
                if (cur.Length > 0) { string w = cur.ToString(); cur.Clear(); if (w.Length >= 2 && !NoiseWords.Contains(w) && !w.All(char.IsDigit)) outp.Add(w); }
            }
            return outp;
        }
        static string Squash(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray()); }

        // which AppData folders look like an app's own: "Google\Chrome" for Google Chrome, "Spotify" for Spotify. A vendor's
        // folder holding several apps ("Google") is never given to one of them whole; nothing that only might match is used
        internal static List<DataDir> DataOf(App a, IEnumerable<DataDir> all)
        {
            var name = Words(a.Name); var pub = Words(a.Publisher);
            var outp = new List<DataDir>(); if (name.Count == 0) return outp;
            string first = name[0], squashed = Squash(string.Join("", name));
            bool vendorFirst = pub.Count > 0 && pub[0] == first && name.Count > 1;   /* "Google Chrome" by Google: "Google" is the vendor */
            foreach (var d in all)
            {
                var parts = d.Name.Split('\\'); string top = parts[0], topS = Squash(top);
                if (topS.Length < 3 || (d.Level == 1 && Generic.Contains(top))) continue;   /* "Microsoft" is nobody's whole folder; "Microsoft\Teams" can be */
                if (d.Level == 2 && parts.Length == 2)
                {
                    string sub = Squash(parts[1]); if (sub.Length < 3 || Generic.Contains(parts[1])) continue;
                    bool vendor = name.Contains(topS) || pub.Contains(topS);
                    bool prod = name.Skip(vendorFirst ? 1 : 0).Any(x => x == sub) || squashed == topS + sub;
                    if (vendor && prod) outp.Add(d);
                }
                else if (d.Level == 1)
                {
                    if (vendorFirst) continue;
                    if (topS == squashed || (name.Count == 1 && topS == first) || (name.Count > 1 && topS == Squash(name[0] + name[1]))) outp.Add(d);
                }
            }
            /* a matched folder inside another matched one is counted once (the outer one) */
            return outp.Where(d => !outp.Any(o => o != d && d.Path.StartsWith(o.Path + "\\", StringComparison.OrdinalIgnoreCase))).ToList();
        }
        // the apps with what the walk saw of them, biggest first
        public static List<App> Fill(List<App> apps, Scan s)
        {
            // hunt 19 H2-11: an install folder another app's is the same as, or inside, is a suite's or a shared one - nobody's exact size
            var installs = apps.Where(a => !string.IsNullOrEmpty(a.Install)).Select(a => a.Install).ToList();
            Func<string, bool> shared = p => installs.Count(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase)) > 1 || installs.Any(x => x.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase));
            // H2-14: a data folder two apps match goes to the one whose name says the most ("Microsoft Teams" over "Teams")
            var claims = new Dictionary<App, List<DataDir>>(); var owner = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps)
            {
                var dd = s != null ? DataOf(a, s.Data) : new List<DataDir>(); claims[a] = dd;
                foreach (var d in dd) { App o; if (!owner.TryGetValue(d.Path, out o) || Words(a.Name).Count > Words(o.Name).Count) owner[d.Path] = a; }
            }
            foreach (var a in apps)
            {
                long m; a.Measured = a.Install != "" && OwnFolder(a.Install) && !shared(a.Install) && s != null && s.Installs.TryGetValue(a.Install, out m) ? m : -1;
                var dd = claims[a].Where(d => owner[d.Path] == a).ToList();
                if (dd.Count > 0 && dd.All(d => d.Bytes == 0 && d.Newest == 0)) dd.Clear();   /* H2-14: an unreadable or empty folder is "can't see", not "about 0" */
                if (dd.Count > 0) { a.Data = dd.Sum(d => d.Bytes); a.Cache = dd.Sum(d => d.Cache); a.Logs = dd.Sum(d => d.Logs); a.DataPaths = dd.Select(d => d.Path).ToList(); }
                else { a.Data = -1; a.Cache = -1; a.Logs = -1; a.DataPaths = new List<string>(); }
            }
            return apps.OrderByDescending(a => a.Known).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // ---------- the treemap: squarified (Bruls, Huizing, van Wijk) - rectangles as close to square as the sizes allow
        public struct Box { public float X, Y, W, H; public int Index; }
        public static List<Box> Squarify(IList<long> sizes, float x, float y, float w, float h)
        {
            var outp = new List<Box>();
            var idx = Enumerable.Range(0, sizes.Count).Where(i => sizes[i] > 0).OrderByDescending(i => sizes[i]).ToList();
            double total = idx.Sum(i => (double)sizes[i]); if (total <= 0 || w <= 0 || h <= 0) return outp;
            double scale = w * h / total; var row = new List<int>(); int pos = 0;
            float rx = x, ry = y, rw = w, rh = h;
            Func<List<int>, double, double> worst = (r, side) =>
            {
                if (r.Count == 0) return double.MaxValue;
                double sum = r.Sum(i => sizes[i] * scale), mx = r.Max(i => sizes[i] * scale), mn = r.Min(i => sizes[i] * scale);
                return Math.Max(side * side * mx / (sum * sum), sum * sum / (side * side * mn));
            };
            while (pos < idx.Count)
            {
                if (rw < 0.5f || rh < 0.5f) break;   /* 20 Dec: the space is used up (a very skewed tree) - dividing by ~0 drew boxes of infinite size */
                double side = Math.Min(rw, rh);
                var withNext = new List<int>(row) { idx[pos] };
                if (row.Count == 0 || worst(withNext, side) <= worst(row, side)) { row = withNext; pos++; if (pos < idx.Count) continue; }
                /* lay the row along the short side */
                double sum = row.Sum(i => sizes[i] * scale);
                if (rw >= rh)
                {
                    float colW = (float)(sum / rh); float cy = ry;
                    foreach (var i in row) { float ih = (float)(sizes[i] * scale / colW); outp.Add(new Box { X = rx, Y = cy, W = colW, H = ih, Index = i }); cy += ih; }
                    rx += colW; rw -= colW;
                }
                else
                {
                    float rowH = (float)(sum / rw); float cx = rx;
                    foreach (var i in row) { float iw = (float)(sizes[i] * scale / rowH); outp.Add(new Box { X = cx, Y = ry, W = iw, H = rowH, Index = i }); cx += iw; }
                    ry += rowH; rh -= rowH;
                }
                row = new List<int>();
            }
            return outp;
        }

        // ---------- words
        public static string Size(long b)
        {
            if (b < 0) return "?";
            /* 19 Dec (H2-36): the unit is chosen after rounding - 1023.7 GB is "1.0 TB", never "1024 GB" */
            double gb = b / (double)(1L << 30);
            if (b >= 1L << 40 || Math.Round(gb) >= 1024) return (b / (double)(1L << 40)).ToString("0.0", CultureInfo.CurrentCulture) + " TB";
            if (Math.Round(gb, 1) >= 10) return gb.ToString("0", CultureInfo.CurrentCulture) + " GB";
            return CareFix.Size(b);
        }
        // "3 years", "8 months": how long since a file changed
        public static string Age(DateTime when, DateTime now)
        {
            double d = Math.Max(0, (now - when).TotalDays);   /* H2-36: a date ahead of now (the clock moved) is "0 days", never negative */
            if (d >= 730) return string.Format(L.T("{0} years"), ((int)(d / 365)).ToString(CultureInfo.CurrentCulture));
            if (d >= 365) return L.T("a year");
            if (d >= 60) return string.Format(L.T("{0} months"), ((int)(d / 30)).ToString(CultureInfo.CurrentCulture));
            return string.Format(L.T("{0} days"), ((int)d).ToString(CultureInfo.CurrentCulture));
        }
        // 14 Dec: a drive letter that is a cloud app's window on its files (Google Drive's G:, pCloud, Box...): Windows calls it a
        // fixed disk, but walking it would list the whole cloud over the internet. Known by its label, or a file system a real
        // disk doesn't use. Never walked; shown as "in the cloud"
        public static bool CloudDrive(DriveInfo d)
        {
            string label = "", fs = "";
            try { label = d.VolumeLabel ?? ""; fs = d.DriveFormat ?? ""; } catch (Exception e) { if (e is OutOfMemoryException) throw; return false; }
            return CloudLike(label, fs) && !DiskVolume(DosName(d.Name));
        }
        internal static bool CloudLike(string label, string fs) { return CloudLabel(label) || CloudFs(fs); }
        // 1 Jan 2027: what Windows itself says is behind the letter. A partition of a disk is \Device\HarddiskVolume5; a cloud app's drive never is, whatever
        // file system it claims. So a disk somebody called "OneDrive backup", or one with a Linux file system, is checked like any other
        internal static bool DiskVolume(string dosName) { return (dosName ?? "").StartsWith(@"\Device\HarddiskVolume", StringComparison.OrdinalIgnoreCase); }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint QueryDosDevice(string name, StringBuilder target, int max);
        static string DosName(string drive)
        {
            try { var b = new StringBuilder(260); return QueryDosDevice((drive ?? "").TrimEnd('\\'), b, b.Capacity) == 0 ? "" : b.ToString(); }
            catch (DllNotFoundException) { return ""; } catch (EntryPointNotFoundException) { return ""; }
        }
        // 21 Dec: the ordinary words only as the whole label - a real disk named "Sync backup" or "Box of photos" was never checked
        internal static bool CloudLabel(string label)
        {
            label = (label ?? "").Trim();
            foreach (var c in new[] { "Box", "Box Drive", "MEGA", "MEGAdrive", "Sync", "Sync.com" }) if (label.Equals(c, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var c in new[] { "Google Drive", "pCloud", "Dropbox", "OneDrive", "iCloud", "Nextcloud", "Proton Drive", "Tresorit" })
                if (label.StartsWith(c, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        static bool CloudFs(string fs)
        {
            return fs != "" && !(fs.Equals("NTFS", StringComparison.OrdinalIgnoreCase) || fs.Equals("ReFS", StringComparison.OrdinalIgnoreCase) || fs.StartsWith("FAT", StringComparison.OrdinalIgnoreCase) || fs.Equals("exFAT", StringComparison.OrdinalIgnoreCase));
        }
        public static string DriveLabel(DriveInfo d) { try { return d.VolumeLabel ?? ""; } catch (Exception e) { if (e is OutOfMemoryException) throw; return ""; } }
        // fixed drives that are ready, the system drive first
        // hunt 19 H2-19: removable drives (a USB disk, an SD card) can be checked by hand - the weekly check stays on fixed ones
        public static List<DriveInfo> Drives(bool removable = false)
        {
            var outp = new List<DriveInfo>();
            try
            {
                string sys = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "";
                foreach (var d in DriveInfo.GetDrives()) try { if ((d.DriveType == DriveType.Fixed || (removable && d.DriveType == DriveType.Removable && d.TotalSize >= 1L << 30)) && d.IsReady) outp.Add(d); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                outp = outp.OrderBy(d => string.Equals(d.Name, sys, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(d => d.Name).Take(16).ToList();
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return outp;
        }
    }
}
