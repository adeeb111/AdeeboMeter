// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My storage (12 Dec 2026, Adeeb's design: tools/design/1.1.8-ask-window-and-my-storage.md): what fills a drive, and where
// space could come back. The rules:
//   - one walk of a drive, only when My storage is opened and the last walk of that drive is older than a day, or when Scan
//     is pressed. Never in the background: leaving the page stops it, and a stopped walk is not kept
//   - what it can't read (other users, Windows' own folders on a locked PC) is counted as "can't see", never guessed
//   - files that live only in the cloud (OneDrive "online only") take no space here, so they are not counted as if they did
//   - links and junctions are not followed: nothing is counted twice through them, and the walk never leaves the drive
//   - hard links (Windows keeps one file under several names: WinSxS and System32) are counted once, by the file's own id;
//     only under the Windows folder, where they are, because asking costs one open of each file
//   - it deletes nothing. The page opens folders and points to Windows' own tools
// What a walk keeps is small and bounded: folders three levels down (the biggest 14 under each), bytes by kind of file, the 60
// oldest big files, apps' data folders two levels into AppData, the install folders the uninstall list names. A few hundred
// KB at most, written as text beside the other data and read back the next time.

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
        }
        public sealed class OldFile { public string Path = ""; public long Bytes; public DateTime Modified; }
        public sealed class DataDir { public string Path = "", Name = ""; public int Level; public long Bytes, Cache, Logs; }
        public sealed class Scan
        {
            public string Drive = ""; public DateTime At; public double Secs; public long Total, Free, Counted, Files, Folders, CloudOnly, Shared, Sparse;   /* Sparse: bytes sparse or compressed files claim beyond what they take on the disk */   /* Shared: bytes of extra names of a hard-linked file, not counted again */
            public bool Partial; public Node Root = new Node();
            public long[] TypeBytes = new long[Kinds.Length], TypeFiles = new long[Kinds.Length];
            public long[] AgeBytes = new long[Ages.Length];   /* your files (not Windows or Program Files) by when they last changed */
            public List<OldFile> Old = new List<OldFile>();
            public List<string> Blocked = new List<string>(); public int BlockedCount;
            public List<DataDir> Data = new List<DataDir>();
            public Dictionary<string, long> Installs = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);   /* install folder -> bytes, for the apps list */
            public Dictionary<string, long> Places = new Dictionary<string, long>(StringComparer.Ordinal);   /* "downloads", "desktop"... -> bytes */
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
        public sealed class Progress { public long Files, Bytes; public volatile string Now = ""; public volatile bool Stop; }
        const int KeepDepth = 3, KeepKids = 14, KeepOld = 60, OldPool = 400;
        internal static long BigOld = 100L << 20; internal static TimeSpan OldAge = TimeSpan.FromDays(180);
        internal static int MaxDepth = 400;
        internal static string[] LinkRootsFor;   /* the self-test's own folder; null = the Windows folder */   /* deeper than any real tree: past it a folder is "can't see", never a stack overflow */
        const int CloudOnlyAttr = 0x400000;   /* FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: OneDrive "online only" */

        sealed class Walker
        {
            public Scan S; public Progress P; public DateTime Deadline, Now;
            public HashSet<string> NoOld;   /* where an old big file is Windows' or an app's own, not yours (Windows, Program Files) */
            public Dictionary<string, int> DataRoots;   /* AppData\Local, Roaming, LocalLow (2 levels kept), ProgramData (1) */
            public HashSet<string> Installs;   /* the uninstall list's install folders */
            public Dictionary<string, string> Places;   /* folder -> place name */
            public List<OldFile> Pool = new List<OldFile>();
            public int Tick;
            public HashSet<string> LinkRoots;   /* where hard links are looked for: the Windows folder */
            public HashSet<ulong> Seen;   /* the ids of hard-linked files already counted */
        }

        // walks the drive (or any folder - the self-test walks a folder of its own); never throws for a folder it can't read
        public static Scan Run(string root, Progress p, IEnumerable<string> installs, TimeSpan limit)
        {
            var s = new Scan { Drive = root, At = DateTime.Now };
            var started = DateTime.UtcNow;
            try { var di = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(root))); if (di.IsReady) { s.Total = di.TotalSize; s.Free = di.TotalFreeSpace; } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var w = new Walker { S = s, P = p ?? new Progress(), Deadline = DateTime.UtcNow + limit, Now = DateTime.UtcNow };
            w.NoOld = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                try { string f = Environment.GetFolderPath(sf); if (!string.IsNullOrEmpty(f)) w.NoOld.Add(Norm(f)); } catch (PlatformNotSupportedException) { }
            w.DataRoots = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                   pdata = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (local != "") { w.DataRoots[Norm(local)] = 2; w.DataRoots[Norm(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(local) ?? local, "LocalLow"))] = 2; }
            if (roam != "") w.DataRoots[Norm(roam)] = 2;
            if (pdata != "") w.DataRoots[Norm(pdata)] = 1;
            w.Installs = new HashSet<string>((installs ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)).Select(Norm), StringComparer.OrdinalIgnoreCase);
            w.Places = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            w.LinkRoots = new HashSet<string>((LinkRootsFor ?? new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows) }).Where(x => !string.IsNullOrEmpty(x)).Select(Norm), StringComparer.OrdinalIgnoreCase);
            w.Seen = new HashSet<ulong>();
            if (prof != "") foreach (var pl in new[] { "Downloads", "Desktop", "Documents", "Pictures", "Videos", "Music", "OneDrive" }) w.Places[Norm(System.IO.Path.Combine(prof, pl))] = pl.ToLowerInvariant();
            if (local != "") w.Places[Norm(System.IO.Path.Combine(local, "Temp"))] = "temp";

            var rootDir = new DirectoryInfo(root);
            s.Root = new Node { Name = rootDir.FullName, Path = rootDir.FullName };
            long cache = 0;
            long logs = 0;
            s.Root.Bytes = Walk(w, rootDir, 0, s.Root, false, ref cache, false, ref logs, null, 0, false, -1);
            w.Seen = null;
            s.Root.Files = s.Files;
            s.Counted = s.Root.Bytes;
            s.Old = w.Pool.OrderBy(o => o.Modified).Take(KeepOld).ToList();
            s.Secs = (DateTime.UtcNow - started).TotalSeconds;
            if (s.Total == 0) { s.Total = s.Counted; s.Free = 0; }
            return s;
        }
        internal static string Norm(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            try { p = System.IO.Path.GetFullPath(p); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return p.Length > 3 ? p.TrimEnd('\\', '/') : p;
        }

        // the bytes under a folder; node: kept when depth <= KeepDepth. data: the AppData record this folder counts toward
        static long Walk(Walker w, DirectoryInfo dir, int depth, Node node, bool inCache, ref long cacheOut, bool inLogs, ref long logsOut, DataDir data, int dataLevel, bool links, int force)
        {
            var s = w.S; long total = 0, cacheHere = 0, logsHere = 0;
            if (w.P.Stop || DateTime.UtcNow > w.Deadline) { s.Partial = true; return 0; }
            if (depth > MaxDepth) { Blocked(s, Norm(dir.FullName), node); return 0; }
            s.Folders++; string full = Norm(dir.FullName); w.P.Now = full;
            string place; bool isPlace = w.Places.TryGetValue(full, out place);
            bool isInstall = w.Installs.Contains(full), noOld = w.NoOld.Contains(full);
            bool yours = !noOld && !w.NoOld.Any(n => full.StartsWith(n + "\\", StringComparison.OrdinalIgnoreCase));   /* not Windows' or Program Files': the ages count only these */
            links = links || w.LinkRoots.Contains(full);
            int rootLevels; bool dataRoot = w.DataRoots.TryGetValue(full, out rootLevels);
            IEnumerable<FileSystemInfo> items;
            try { items = dir.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Blocked(s, full, node); return 0; }
            var subs = new List<DirectoryInfo>();
            try
            {
                foreach (var it in items)
                {
                    if (w.P.Stop) { s.Partial = true; break; }
                    try
                    {
                        var a = it.Attributes;
                        // accuracy hunt 13 Dec: only a real link is skipped (junction, symbolic link, app alias). OneDrive's files and folders,
                        // CompactOS and deduplicated files are reparse points too - skipping them all counted a OneDrive folder full of
                        // local files as nothing
                        if ((a & FileAttributes.ReparsePoint) != 0 && IsLink(it.FullName)) continue;   /* never followed, never counted twice */
                        var di = it as DirectoryInfo;
                        if (di != null) { subs.Add(di); continue; }
                        var fi = (FileInfo)it; long len = fi.Length;
                        if (((int)a & CloudOnlyAttr) != 0 || (a & FileAttributes.Offline) != 0) { s.CloudOnly += len; continue; }   /* online only: no space here */
                        // sparse or compressed (a WSL or Docker disk, NTFS or CompactOS compression): what it really takes on the disk -
                        // a 256 GB sparse disk holding 20 GB counted as 256
                        if ((a & (FileAttributes.SparseFile | FileAttributes.Compressed | FileAttributes.ReparsePoint)) != 0 && len > 0) { long d = OnDisk(fi.FullName); if (d >= 0 && d < len) { s.Sparse += len - d; len = d; } }
                        if (links && len > 0) { ulong id; if (LinkedId(fi.FullName, out id) && !w.Seen.Add(id)) { s.Shared += len; continue; } }   /* another name of a file already counted */
                        total += len; s.Files++; w.P.Files++; w.P.Bytes += len;
                        int k = force >= 0 ? force : KindOf(fi.Name); s.TypeBytes[k] += len; s.TypeFiles[k]++;
                        if (inCache) cacheHere += len;
                        if (inLogs) logsHere += len;
                        if (yours) s.AgeBytes[AgeOf(fi.LastWriteTimeUtc, w.Now)] += len;
                        if (len >= BigOld && yours && (a & FileAttributes.System) == 0)
                        {
                            DateTime m = fi.LastWriteTime;
                            if (w.Now - fi.LastWriteTimeUtc >= OldAge) KeepOldFile(w, new OldFile { Path = fi.FullName, Bytes = len, Modified = m });
                        }
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* a file gone or locked mid-walk: skipped */
                    if (++w.Tick % 4000 == 0) { Thread.Sleep(1); if (DateTime.UtcNow > w.Deadline) { s.Partial = true; break; } }   /* give way: the walk is the heaviest thing the app does; the time limit holds inside a huge folder too */
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Blocked(s, full, node); return total; }
            long filesHere = total;
            foreach (var sd in subs)
            {
                if (w.P.Stop || DateTime.UtcNow > w.Deadline) { s.Partial = true; break; }
                string sfull = Norm(sd.FullName);
                Node child = depth + 1 <= KeepDepth && node != null ? new Node { Name = sd.Name, Path = sfull } : null;
                DataDir rec = data; int lvl = dataLevel;
                if (s.Data.Count >= 4000) { }   /* enough: the rest count toward their parent record only */
                else if (dataRoot) { rec = new DataDir { Path = sfull, Name = sd.Name, Level = 1 }; lvl = rootLevels; s.Data.Add(rec); }
                else if (data != null && dataLevel == 2 && data.Level == 1 && Norm(System.IO.Path.GetDirectoryName(sfull) ?? "") .Equals(data.Path, StringComparison.OrdinalIgnoreCase))
                { rec = new DataDir { Path = sfull, Name = data.Name + "\\" + sd.Name, Level = 2 }; s.Data.Add(rec); }
                bool cacheBelow = inCache || sd.Name.IndexOf("cache", StringComparison.OrdinalIgnoreCase) >= 0;
                bool logsBelow = inLogs || (!cacheBelow && LogFolder(sd.Name));
                int fk = force >= 0 ? force : FolderKind(sd.Name);
                long c = 0, lg = 0;
                long b = Walk(w, sd, depth + 1, child, cacheBelow, ref c, logsBelow, ref lg, rec, lvl, links, fk);
                total += b; cacheHere += c; logsHere += lg;
                if (rec != null && rec != data) { rec.Bytes = b; rec.Cache = c; rec.Logs = lg; }
                if (child != null) { child.Bytes = b; node.Kids.Add(child); }
            }
            if (node != null)
            {
                if (filesHere > 0 && depth < KeepDepth) node.Kids.Add(new Node { Name = "", Path = full, Bytes = filesHere });   /* "files here": the folder's own files, beside its folders */
                Prune(node);
            }
            if (isInstall) s.Installs[full] = total;
            if (isPlace) s.Places[place] = total;
            cacheOut += cacheHere; logsOut += logsHere;
            return total;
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
            if (w.Pool.Count > OldPool) { w.Pool.Sort((a, b) => b.Bytes.CompareTo(a.Bytes)); w.Pool.RemoveRange(OldPool / 2, w.Pool.Count - OldPool / 2); }   /* keeps the biggest */
        }
        // the biggest kids stay; the rest fold into one "everything else" (its name "*")
        internal static void Prune(Node n)
        {
            n.Kids.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
            if (n.Kids.Count <= KeepKids) return;
            var rest = n.Kids.Skip(KeepKids - 1).ToList(); n.Kids = n.Kids.Take(KeepKids - 1).ToList();
            n.Kids.Add(new Node { Name = "*", Path = n.Path, Bytes = rest.Sum(r => r.Bytes), Files = rest.Count });
        }

        // ---------- kept between visits: one small text file a drive, beside the other data
        public static string FileFor(string drive)
        {
            string letter = new string((drive ?? "").Where(char.IsLetterOrDigit).Take(8).ToArray()); if (letter == "") letter = "root";
            return System.IO.Path.Combine(Program.DataDir, "storage-" + letter + ".txt");
        }
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        static string L64(long v) { return v.ToString(CultureInfo.InvariantCulture); }
        public static string Save(Scan s)
        {
            var b = new StringBuilder("storage\t2\n");
            b.Append("drive\t").Append(Clean(s.Drive)).Append('\n');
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
            foreach (var d in s.Data) b.Append("data\t").Append(d.Level).Append('\t').Append(L64(d.Bytes)).Append('\t').Append(L64(d.Cache)).Append('\t').Append(Clean(d.Name)).Append('\t').Append(Clean(d.Path)).Append('\t').Append(L64(d.Logs)).Append('\n');
            foreach (var kv in s.Installs) b.Append("install\t").Append(L64(kv.Value)).Append('\t').Append(Clean(kv.Key)).Append('\n');
            foreach (var kv in s.Places) b.Append("place\t").Append(L64(kv.Value)).Append('\t').Append(Clean(kv.Key)).Append('\n');
            return b.ToString();
        }
        // null when the text isn't a kept walk (or is damaged): the page then simply walks again
        public static Scan Load(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.StartsWith("storage\t2\n", StringComparison.Ordinal)) return null;   /* a walk kept by 1.1.9's first builds (no ages, games or logs): walked again */
            var s = new Scan(); var stack = new List<Node>(); bool root = false;
            try
            {
                foreach (var line in text.Split('\n'))
                {
                    var f = line.Split('\t'); if (f.Length < 2) continue;
                    Func<int, long> n = i => long.Parse(f[i], CultureInfo.InvariantCulture);
                    switch (f[0])
                    {
                        case "drive": s.Drive = f[1]; break;
                        case "at": s.At = new DateTime(n(1), DateTimeKind.Utc).ToLocalTime(); if (f.Length > 2) s.Secs = double.Parse(f[2], CultureInfo.InvariantCulture); break;
                        case "sizes": s.Total = n(1); s.Free = n(2); s.Counted = n(3); s.Files = n(4); s.Folders = n(5); s.CloudOnly = n(6); s.Partial = f[7] == "1"; if (f.Length > 8) s.Shared = n(8); if (f.Length > 9) s.Sparse = n(9); break;
                        case "node":
                            {
                                int d = int.Parse(f[1], CultureInfo.InvariantCulture); if (d < 0 || d > KeepDepth || d > stack.Count) return null;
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
                        case "data": if (s.Data.Count < 4000) s.Data.Add(new DataDir { Level = (int)n(1), Bytes = n(2), Cache = n(3), Name = f[4], Path = f[5], Logs = f.Length > 6 ? n(6) : 0 }); break;
                        case "install": if (s.Installs.Count < 2000) s.Installs[f[2]] = n(1); break;
                        case "place": s.Places[f[2]] = n(1); break;
                    }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
            return root ? s : null;
        }
        // the kept walk of a drive, or null
        public static Scan Kept(string drive)
        {
            try { string p = FileFor(drive); if (!File.Exists(p)) return null; var s = Load(File.ReadAllText(p, Encoding.UTF8)); return s != null && s.Drive == drive ? s : null; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("storage: " + e.Message); return null; }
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
            public string Name = "", Publisher = "", Install = "", Version = "", Exe = "", IconFile = "";   /* IconFile: DisplayIcon's file (exe, ico or dll) for the row's picture */   /* Exe: the program the uninstall list names (DisplayIcon), "" when it names none */
            public DateTime Installed;   /* MinValue when the list doesn't say */
            public long RegKb;          /* the uninstall list's own estimate (KB), shown only as "about" */
            public long Measured = -1;  /* the install folder, counted by the walk: exact */
            public long Data = -1, Cache = -1, Logs = -1;   /* AppData folders that look like this app's: about; -1 = can't see. Cache and Logs are inside Data */
            public List<string> DataPaths = new List<string>();
            public long Known { get { return Math.Max(0, Measured >= 0 ? Measured : RegKb * 1024) + Math.Max(0, Data); } }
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
                                            string loc = ((k.GetValue("InstallLocation") as string) ?? "").Trim().Trim('"');
                                            if (loc != "" && loc.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0 && System.IO.Path.IsPathRooted(loc)) a.Install = Norm(loc);
                                            object es = k.GetValue("EstimatedSize"); if (es is int) a.RegKb = Math.Max(0, (int)es);
                                            a.Version = ((k.GetValue("DisplayVersion") as string) ?? "").Trim();
                                            a.Exe = ExeOf(k.GetValue("DisplayIcon") as string); a.IconFile = IconOf(k.GetValue("DisplayIcon") as string);
                                            DateTime idt; string id = (k.GetValue("InstallDate") as string ?? "").Trim();
                                            if (id.Length == 8 && DateTime.TryParseExact(id, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out idt)) a.Installed = idt;
                                            if (seen.Add(a.Name + "|" + a.Publisher)) list.Add(a);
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
            foreach (var a in apps)
            {
                long m; a.Measured = a.Install != "" && OwnFolder(a.Install) && s != null && s.Installs.TryGetValue(a.Install, out m) ? m : -1;
                var dd = s != null ? DataOf(a, s.Data) : new List<DataDir>();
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
            if (b >= 1L << 40) return (b / (double)(1L << 40)).ToString("0.0", CultureInfo.CurrentCulture) + " TB";
            if (b >= 10L << 30) return (b / (double)(1L << 30)).ToString("0", CultureInfo.CurrentCulture) + " GB";
            return CareFix.Size(b);
        }
        // "3 years", "8 months": how long since a file changed
        public static string Age(DateTime when, DateTime now)
        {
            double d = (now - when).TotalDays;
            if (d >= 730) return string.Format(L.T("{0} years"), ((int)(d / 365)).ToString(CultureInfo.CurrentCulture));
            if (d >= 365) return L.T("a year");
            if (d >= 60) return string.Format(L.T("{0} months"), ((int)(d / 30)).ToString(CultureInfo.CurrentCulture));
            return string.Format(L.T("{0} days"), ((int)d).ToString(CultureInfo.CurrentCulture));
        }
        // fixed drives that are ready, the system drive first
        public static List<DriveInfo> Drives()
        {
            var outp = new List<DriveInfo>();
            try
            {
                string sys = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "";
                foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady) outp.Add(d); } catch (IOException) { }
                outp = outp.OrderBy(d => string.Equals(d.Name, sys, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(d => d.Name).Take(8).ToList();
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return outp;
        }
    }
}
