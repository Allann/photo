using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Photo.Library.Data;

namespace Photo.Library.Core;

/// <summary>Supported formats (t_common).</summary>
public static class Formats
{
    public static readonly HashSet<string> NormalImgs =
        ["jpg", "jpeg", "jfif", "png", "gif", "bmp", "tif", "tiff", "webp", "avif", "heic", "heif", "hif", "jxl"];

    /// <summary>Image formats decoded through the FFmpeg sidecar in the original (ImageMagick here).</summary>
    public static readonly HashSet<string> FfmpegBackedImgs =
        ["psd", "exr", "hdr", "rgbe", "tga", "dds", "qoi", "jp2", "j2k", "j2c", "jpc", "jpf", "jpx", "dpx"];

    public static readonly HashSet<string> RawImgs =
    [
        "cr2", "cr3", "crw", "nef", "nrw", "arw", "srf", "sr2", "raf", "rw2", "orf", "pef", "dng", "srw", "rwl",
        "mrw", "3fr", "mos", "iiq", "dcr", "kdc", "erf", "mef", "raw", "mdc",
    ];

    public static readonly HashSet<string> Videos =
    [
        "mpg", "mpeg", "mp4", "mkv", "avi", "mov", "webm", "flv", "wmv", "3gp", "m4v", "hevc", "asf",
        "mts", "m2ts", "mod", "tod", "ts",
    ];

    // AI models
    public const string AiTextModel = "text_model.onnx";
    public const string AiVisionModel = "vision_model.onnx";
    public const string AiTokenizer = "tokenizer.json";

    // Face recognition
    public const string DetectionModel = "det_500m.onnx";
    public const string EmbeddingModel = "w600k_mbf.onnx";
    public const float MinConfidence = 0.65f;
    public const float MinBlurScore = 200.0f;
    public const int KNeighbors = 80;
    public const int MinSamples = 1;
}

/// <summary>File metadata (t_utils::FileInfo).</summary>
public sealed class FileInfoData
{
    public string FilePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public string? FileType { get; set; }
    public DateTimeOffset? Created { get; set; }
    public DateTimeOffset? Modified { get; set; }
    public long FileSize { get; set; }
    public long Inode { get; set; }

    public static FileInfoData Create(string filePath)
    {
        FileSystemInfo info;
        if (Directory.Exists(filePath)) info = new DirectoryInfo(filePath);
        else if (File.Exists(filePath)) info = new FileInfo(filePath);
        else throw new PhotoLibraryException(Utils.NotFoundMessage(filePath));
        bool isDir = info is DirectoryInfo;
        return new FileInfoData
        {
            FilePath = filePath,
            FileName = Utils.GetFileName(filePath),
            FileType = isDir ? "dir" : null,
            Created = Utils.ToTimestamp(info.CreationTimeUtc),
            Modified = Utils.ToTimestamp(info.LastWriteTimeUtc),
            FileSize = info is FileInfo fi ? fi.Length : 0,
            Inode = (long)(Utils.Inode(filePath) ?? 0),
        };
    }
}

public sealed class PackageInfo
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string? CommitHash { get; set; }
    public string Description { get; set; } = "";
    public List<string> Authors { get; set; } = [];
    public string? Repository { get; set; }
    public string? License { get; set; }
    public string? Homepage { get; set; }

    public static PackageInfo Create(string commitHash) => new()
    {
        Name = "Talovyn Desktop",
        Version = AppInfo.Version,
        CommitHash = string.IsNullOrEmpty(commitHash) ? null : commitHash,
        Description = "Talovyn's offline-first personal photo library.",
        Authors = ["julyx10"],
        Repository = null,
        License = "GPL-3.0-or-later",
        Homepage = null,
    };
}

public static class AppInfo
{
    public static string Version =>
        typeof(AppInfo).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";
    public const string Name = "Talovyn Desktop";
}

/// <summary>A folder tree node for the sidebar.</summary>
public sealed class FileNode
{
    public long? Id { get; set; }
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public bool IsDir { get; set; }
    public bool IsExpanded { get; set; }
    public bool HasSubfolders { get; set; }
    public List<FileNode>? Children { get; set; }

    static FileNode New(string path, bool isDir, DateTimeOffset? created, DateTimeOffset? modified) => new()
    {
        Name = Utils.GetFileName(path), Path = path, CreatedAt = created, ModifiedAt = modified, IsDir = isDir,
    };

    public static FileNode BuildNodes(string path, bool isRecursive, long sort)
    {
        if (!System.IO.Path.Exists(path)) throw new PhotoLibraryException($"Path does not exist: {path}");
        if (!Directory.Exists(path)) throw new PhotoLibraryException($"Path is not a directory: {path}");
        var dir = new DirectoryInfo(path);
        var root = New(path, true, Utils.ToTimestamp(dir.CreationTimeUtc), Utils.ToTimestamp(dir.LastWriteTimeUtc));
        var album = Album.GetAllAlbums()
            .Where(a => PathUtil.StartsWith(path, a.Path))
            .MaxBy(a => PathUtil.Components(a.Path).Count);
        root.Children = RecurseNodes(path, isRecursive, sort, album);
        root.HasSubfolders = root.Children.Count > 0;
        return root;
    }

    static List<FileNode> RecurseNodes(string path, bool isRecursive, long sort, Album? album)
    {
        var nodes = new List<FileNode>();
        foreach (var dir in new DirectoryInfo(path).EnumerateDirectories())
        {
            if (Utils.IsHidden(dir) || album?.ExcludesPath(dir.FullName) == true) continue;
            var node = New(dir.FullName, true, Utils.ToTimestamp(dir.CreationTimeUtc), Utils.ToTimestamp(dir.LastWriteTimeUtc));
            if (isRecursive)
            {
                node.Children = RecurseNodes(dir.FullName, true, sort, album);
                node.HasSubfolders = node.Children.Count > 0;
            }
            nodes.Add(node);
        }
        if (!isRecursive) HydrateSubfolderStates(nodes);

        Comparison<FileNode> cmp = sort switch
        {
            1 => (a, b) => string.CompareOrdinal(Utils.NaturalSortKey(b.Name.ToLowerInvariant()), Utils.NaturalSortKey(a.Name.ToLowerInvariant())),
            2 => (a, b) => (a.ModifiedAt ?? a.CreatedAt ?? DateTimeOffset.UnixEpoch).CompareTo(b.ModifiedAt ?? b.CreatedAt ?? DateTimeOffset.UnixEpoch),
            3 => (a, b) => (b.ModifiedAt ?? b.CreatedAt ?? DateTimeOffset.UnixEpoch).CompareTo(a.ModifiedAt ?? a.CreatedAt ?? DateTimeOffset.UnixEpoch),
            _ => (a, b) => string.CompareOrdinal(Utils.NaturalSortKey(a.Name.ToLowerInvariant()), Utils.NaturalSortKey(b.Name.ToLowerInvariant())),
        };
        Utils.StableSort(nodes, cmp);
        return nodes;
    }

    /// <summary>
    /// Resolve direct-child state from the cache in one query; a shallow directory read is
    /// only needed when a folder changed since it was indexed.
    /// </summary>
    static void HydrateSubfolderStates(List<FileNode> nodes)
    {
        Dictionary<string, FolderSubfolderState> cached;
        try { cached = FolderSubfolderState.GetMany(nodes.Select(n => n.Path).ToList()); }
        catch (Exception e)
        {
            Log.Error($"Failed to read folder subfolder-state cache: {e.Message}");
            cached = [];
        }
        foreach (var node in nodes)
        {
            if (node.ModifiedAt is { } mtime && cached.TryGetValue(node.Path, out var state) && state.ModifiedAt == mtime)
            {
                node.HasSubfolders = state.HasSubfolders;
                continue;
            }
            // An unreadable directory is not known to be a leaf; keep its expand control.
            try { node.HasSubfolders = Utils.DetectVisibleSubfolder(node.Path); }
            catch { node.HasSubfolders = true; }
        }
    }
}

public enum FileConflictPolicy { KeepBoth, Replace }

/// <summary>Result of a staged move/copy with an optional backup of the replaced destination.</summary>
public sealed class TransferResult(string destination, string? backup)
{
    public string Path { get; } = destination;
    readonly string? _backup = backup;

    public string Finalize()
    {
        if (_backup is not null)
        {
            try
            {
                if (Directory.Exists(_backup)) Directory.Delete(_backup, true);
                else File.Delete(_backup);
            }
            catch (Exception e)
            {
                Log.Error($"Transfer completed but backup cleanup failed for '{_backup}': {e.Message}");
            }
        }
        return Path;
    }

    public void RollbackMove(string source)
    {
        try { Utils.RenamePath(Path, source); }
        catch
        {
            if (Directory.Exists(Path))
            {
                try { Utils.CopyFolderTo(Path, source); }
                catch (Exception e) { throw new PhotoLibraryException($"Failed to restore source folder '{source}' from '{Path}': {e.Message}"); }
                try { Directory.Delete(Path, true); }
                catch (Exception e) { throw new PhotoLibraryException($"Failed to clean rollback source folder: {e.Message}"); }
            }
            else
            {
                try { Utils.CopyFileToPath(Path, source); }
                catch (Exception e) { throw new PhotoLibraryException($"Failed to restore source file '{source}' from '{Path}': {e.Message}"); }
                try { File.Delete(Path); }
                catch (Exception e) { throw new PhotoLibraryException($"Failed to clean rollback source file: {e.Message}"); }
            }
        }
        RestoreBackup();
    }

    public void RollbackCopy()
    {
        try
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, true);
            else File.Delete(Path);
        }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to remove copied destination: {e.Message}"); }
        RestoreBackup();
    }

    void RestoreBackup()
    {
        if (_backup is null) return;
        try { Utils.RenamePath(_backup, Path); }
        catch (Exception e)
        {
            throw new PhotoLibraryException($"Failed to restore previous destination '{Path}' from '{_backup}': {e.Message}");
        }
    }
}

[CamelCase]
public sealed class ImportOrganizeProgress
{
    public string Phase { get; set; } = "";
    public long Processed { get; set; }
    public long Total { get; set; }
    public long TotalSize { get; set; }
    public long Imported { get; set; }
    public long Skipped { get; set; }
    public long Failed { get; set; }
    public bool Cancelled { get; set; }
}

[CamelCase]
public sealed class ImportOrganizeResult
{
    public List<string> CompletedPaths { get; set; } = [];
    public long Total { get; set; }
    public long Imported { get; set; }
    public long Skipped { get; set; }
    public long Failed { get; set; }
    public bool Cancelled { get; set; }
}

public sealed class IndexRecoveryInfo
{
    public long AlbumId { get; set; }
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Time { get; set; } = "";
}

/// <summary>General utility functions (t_utils).</summary>
public static partial class Utils
{
    internal static string NotFoundMessage(string path) =>
        OperatingSystem.IsWindows()
            ? "The system cannot find the file specified. (os error 2)"
            : "No such file or directory (os error 2)";

    public static string AsciiLower(string s)
    {
        var chars = s.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (chars[i] is >= 'A' and <= 'Z') chars[i] = (char)(chars[i] + 32);
        return new string(chars);
    }

    public static string AsciiUpper(string s)
    {
        var chars = s.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (chars[i] is >= 'a' and <= 'z') chars[i] = (char)(chars[i] - 32);
        return new string(chars);
    }

    /// <summary>Rust Path::file_stem: name without the last extension (a leading dot is not an extension).</summary>
    public static string? FileStem(string name)
    {
        var fileName = PathUtil.FileName(name);
        if (fileName.Length == 0) return null;
        if (fileName == "..") return fileName;
        int dot = fileName.LastIndexOf('.');
        return dot <= 0 ? fileName : fileName[..dot];
    }

    /// <summary>Rust Path::extension (without dot), or null.</summary>
    public static string? GetFileExtension(string filePath)
    {
        var fileName = PathUtil.FileName(filePath);
        if (fileName == "..") return null;
        int dot = fileName.LastIndexOf('.');
        return dot <= 0 ? null : fileName[(dot + 1)..];
    }

    public static void StableSort<T>(List<T> list, Comparison<T> cmp)
    {
        var indexed = list.Select((item, i) => (item, i)).ToList();
        indexed.Sort((a, b) => { int c = cmp(a.item, b.item); return c != 0 ? c : a.i.CompareTo(b.i); });
        for (int i = 0; i < list.Count; i++) list[i] = indexed[i].item;
    }

    public static bool PathExists(string path)
    {
        try { return File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null; }
        catch { return false; }
    }

    public static bool DirectoryAccessible(string path)
    {
        if (!Directory.Exists(path)) return false;
        try
        {
            using var e = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
            e.MoveNext();
            return true;
        }
        catch { return false; }
    }

    public static void TrashPath(string path)
    {
        if (!PathExists(path)) throw new PhotoLibraryException($"Path does not exist: {path}");
        Trash.MoveToTrash(path);
        if (PathExists(path))
            throw new PhotoLibraryException($"Failed to move path to Trash. The path still exists on disk: {path}");
    }

    public static void DeleteFilePermanently(string path)
    {
        if (!PathExists(path))
            throw new PhotoLibraryException($"Failed to read metadata before permanent delete: {path} ({NotFoundMessage(path)})");
        if (Directory.Exists(path))
            throw new PhotoLibraryException($"Permanent delete only supports files, not directories: {path}");
        try { File.Delete(path); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to permanently delete file: {path} ({e.Message})"); }
        if (PathExists(path))
            throw new PhotoLibraryException($"Failed to permanently delete file. The path still exists on disk: {path}");
    }

    public static void DeleteFolderPermanently(string path)
    {
        if (!PathExists(path))
            throw new PhotoLibraryException($"Failed to read metadata before permanent delete: {path} ({NotFoundMessage(path)})");
        if (!Directory.Exists(path))
            throw new PhotoLibraryException($"Permanent folder delete only supports directories, not files: {path}");
        try { Directory.Delete(path, true); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to permanently delete folder: {path} ({e.Message})"); }
        if (PathExists(path))
            throw new PhotoLibraryException($"Failed to permanently delete folder. The path still exists on disk: {path}");
    }

    // ------------------------------------------------------------------------------------
    // Hidden entries
    // ------------------------------------------------------------------------------------

    public static bool IsHidden(FileSystemInfo entry)
    {
        if (entry.Name.StartsWith('.')) return true;
        if (!OperatingSystem.IsWindows()) return false;
        try { return (entry.Attributes & FileAttributes.Hidden) != 0; } catch { return false; }
    }

    /// <summary>Whether a directory contains a visible direct subdirectory.</summary>
    public static bool DetectVisibleSubfolder(string path)
    {
        foreach (var dir in new DirectoryInfo(path).EnumerateDirectories())
            if (!IsHidden(dir)) return true;
        return false;
    }

    /// <summary>One item of <see cref="WalkEntries"/>: an entry with its depth, or a read error.</summary>
    public readonly record struct WalkEntry(FileSystemInfo? Info, int Depth, Exception? Error)
    {
        public bool IsDir => Info is DirectoryInfo;
        public bool IsFile => Info is FileInfo;
    }

    /// <summary>
    /// Depth-first pre-order traversal equivalent to WalkDir with
    /// <c>filter_entry(is_visible_or_root &amp;&amp; keep)</c>: hidden entries below the root and entries
    /// rejected by <paramref name="keep"/> are pruned with their whole subtree. Directory read
    /// failures are reported as error items. Entries within a directory are name-ordered.
    /// </summary>
    public static IEnumerable<WalkEntry> WalkEntries(string root, Func<FileSystemInfo, bool>? keep = null,
        int minDepth = 0, int maxDepth = int.MaxValue)
    {
        var rootInfo = new DirectoryInfo(root);
        if (!rootInfo.Exists)
        {
            yield return new WalkEntry(null, 0, new DirectoryNotFoundException(NotFoundMessage(root)));
            yield break;
        }
        if (keep is not null && !keep(rootInfo)) yield break;
        if (minDepth == 0) yield return new WalkEntry(rootInfo, 0, null);
        if (maxDepth < 1) yield break;

        var stack = new Stack<(IEnumerator<FileSystemInfo> Children, int Depth)>();
        FileSystemInfo[]? rootChildren = null;
        Exception? rootError = null;
        try { rootChildren = ReadSortedChildren(rootInfo); } catch (Exception e) { rootError = e; }
        if (rootError is not null)
        {
            yield return new WalkEntry(null, 1, rootError);
            yield break;
        }
        stack.Push((((IEnumerable<FileSystemInfo>)rootChildren!).GetEnumerator(), 1));

        while (stack.Count > 0)
        {
            var (children, depth) = stack.Peek();
            if (!children.MoveNext())
            {
                stack.Pop();
                continue;
            }
            var entry = children.Current;
            if (IsHidden(entry) || (keep is not null && !keep(entry))) continue;
            if (depth >= minDepth) yield return new WalkEntry(entry, depth, null);
            if (entry is DirectoryInfo dir && depth < maxDepth && (dir.Attributes & FileAttributes.ReparsePoint) == 0)
            {
                FileSystemInfo[]? sub = null;
                Exception? error = null;
                try { sub = ReadSortedChildren(dir); } catch (Exception e) { error = e; }
                if (error is not null) yield return new WalkEntry(null, depth + 1, error);
                else stack.Push((((IEnumerable<FileSystemInfo>)sub!).GetEnumerator(), depth + 1));
            }
        }
    }

    static FileSystemInfo[] ReadSortedChildren(DirectoryInfo dir)
    {
        var entries = dir.GetFileSystemInfos();
        Array.Sort(entries, (a, b) => string.CompareOrdinal(a.Name, b.Name));
        return entries;
    }

    /// <summary>WalkDir traversal that silently drops read errors (filter_map(Result::ok)).</summary>
    public static IEnumerable<FileSystemInfo> Walk(string root, Func<FileSystemInfo, bool>? keep = null,
        int minDepth = 0, int maxDepth = int.MaxValue)
    {
        foreach (var e in WalkEntries(root, keep, minDepth, maxDepth))
            if (e.Info is not null) yield return e.Info;
    }

    // ------------------------------------------------------------------------------------
    // File identity (inode / NTFS file index)
    // ------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public long CreationTime, LastAccessTime, LastWriteTime;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(IntPtr handle, out ByHandleFileInformation info);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("libc", EntryPoint = "stat", SetLastError = true)]
    static extern int UnixStat(string path, byte[] buf);

    [DllImport("libc", EntryPoint = "stat$INODE64", SetLastError = true)]
    static extern int MacStatInode64(string path, byte[] buf);

    [DllImport("libc", EntryPoint = "__xstat", SetLastError = true)]
    static extern int LinuxXStat(int version, string path, byte[] buf);

    static int _unixStatMode; // 0 unknown, 1 stat, 2 stat$INODE64, 3 __xstat, -1 unavailable

    /// <summary>A stable filesystem identifier for rename detection.</summary>
    public static ulong? Inode(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var handle = CreateFileW(path, 0, 0x7, IntPtr.Zero, 3, 0x0200_0000, IntPtr.Zero);
                if (handle == new IntPtr(-1)) return null;
                try
                {
                    return GetFileInformationByHandle(handle, out var info)
                        ? ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow
                        : null;
                }
                finally { CloseHandle(handle); }
            }
            // st_ino is a 64-bit field at offset 8 on Linux (x64/arm64 glibc) and macOS (64-bit inode ABI).
            var buf = new byte[512];
            int rc = -1;
            switch (_unixStatMode)
            {
                case -1: return null;
                case 1: rc = UnixStat(path, buf); break;
                case 2: rc = MacStatInode64(path, buf); break;
                case 3: rc = LinuxXStat(RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 1 : 0, path, buf); break;
                default:
                    foreach (var mode in OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64
                                 ? new[] { 2, 1 } : new[] { 1, 3 })
                    {
                        try
                        {
                            rc = mode switch
                            {
                                1 => UnixStat(path, buf),
                                2 => MacStatInode64(path, buf),
                                _ => LinuxXStat(RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 1 : 0, path, buf),
                            };
                            _unixStatMode = mode;
                            break;
                        }
                        catch (EntryPointNotFoundException) { }
                    }
                    if (_unixStatMode == 0) { _unixStatMode = -1; return null; }
                    break;
            }
            return rc == 0 ? BitConverter.ToUInt64(buf, 8) : null;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------------------------
    // External apps
    // ------------------------------------------------------------------------------------

    static string NormalizeExternalAppName(string name)
    {
        var trimmed = name.Trim();
        var lower = trimmed.ToLowerInvariant();
        foreach (var suffix in new[] { ".appimage", ".desktop", ".bundle", ".app", ".exe", ".lnk", ".cmd", ".bat" })
            if (lower.EndsWith(suffix, StringComparison.Ordinal)) return trimmed[..^suffix.Length];
        return trimmed;
    }

    static string FallbackExternalAppName(string appPath)
    {
        var clean = appPath.Trim().TrimEnd('/', '\\');
        var name = PathUtil.FileName(clean);
        return NormalizeExternalAppName(string.IsNullOrEmpty(name) ? clean : name);
    }

    static string? ResolveExternalAppDisplayName(string appPath)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var target = appPath;
                if (target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    target = Platform.ResolveShortcut(target) ?? target;
                if (!File.Exists(target)) return null;
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(target);
                if (!string.IsNullOrWhiteSpace(info.FileDescription)) return info.FileDescription;
                if (!string.IsNullOrWhiteSpace(info.ProductName)) return info.ProductName;
                return null;
            }
            if (OperatingSystem.IsMacOS())
            {
                var output = Platform.RunCapture("mdls", ["-name", "kMDItemDisplayName", "-raw", appPath]);
                return string.IsNullOrWhiteSpace(output) || output == "(null)" ? null : output.Trim();
            }
            if (appPath.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var line in File.ReadLines(appPath))
                    if (line.StartsWith("Name=") && line[5..].Trim() is { Length: > 0 } n) return n;
            }
        }
        catch { }
        return null;
    }

    public static string GetExternalAppDisplayName(string appPath)
    {
        if (string.IsNullOrWhiteSpace(appPath)) throw new PhotoLibraryException("Missing app path");
        var resolved = ResolveExternalAppDisplayName(appPath);
        return !string.IsNullOrWhiteSpace(resolved) ? NormalizeExternalAppName(resolved) : FallbackExternalAppName(appPath);
    }

    // ------------------------------------------------------------------------------------
    // Folder / file operations
    // ------------------------------------------------------------------------------------

    /// <summary>Create a new folder; returns its path when created.</summary>
    public static string? CreateNewFolder(string folderPath)
    {
        if (PathExists(folderPath))
        {
            Log.Error($"Folder already exists: {folderPath}");
            return null;
        }
        try
        {
            Directory.CreateDirectory(folderPath);
            Log.Info($"Folder created successfully: {folderPath}");
            return folderPath;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to create folder '{folderPath}': {e.Message}");
            return null;
        }
    }

    /// <summary>Rename a folder; returns the new path when renamed.</summary>
    public static string? RenameFolder(string folderPath, string newFolderName)
    {
        if (!PathExists(folderPath))
        {
            Log.Error($"Folder does not exist: {folderPath}");
            return null;
        }
        var parent = Path.GetDirectoryName(folderPath.TrimEnd('/', '\\')) ?? "";
        var newPath = Path.Combine(parent, newFolderName);
        // Allow a case-only rename on case-insensitive filesystems.
        if (PathExists(newPath) && !string.Equals(Path.GetFullPath(newPath), Path.GetFullPath(folderPath), StringComparison.OrdinalIgnoreCase))
        {
            Log.Error($"A file or folder with the name '{newFolderName}' already exists at: {newPath}");
            return null;
        }
        if (PathExists(newPath) && string.Equals(newPath, folderPath, StringComparison.Ordinal))
        {
            Log.Error($"A file or folder with the name '{newFolderName}' already exists at: {newPath}");
            return null;
        }
        try
        {
            RenamePath(folderPath, newPath);
            Log.Info($"Folder renamed successfully: {newPath}");
            return newPath;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to rename folder '{folderPath}': {e.Message}");
            return null;
        }
    }

    /// <summary>Move a file or directory (std::fs::rename).</summary>
    public static void RenamePath(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    /// <summary>Returns a path that does not exist by appending (1), (2), ...</summary>
    public static string GetUniquePath(string path)
    {
        if (!PathExists(path)) return path;
        var parent = Path.GetDirectoryName(path) ?? "";
        var fileName = Path.GetFileName(path);
        var stem = FileStem(fileName) ?? fileName;
        var ext = stem.Length < fileName.Length ? fileName[(stem.Length + 1)..] : "";
        for (int i = 1; ; i++)
        {
            var name = ext.Length == 0 ? $"{stem}({i})" : $"{stem}({i}).{ext}";
            var candidate = Path.Combine(parent, name);
            if (!PathExists(candidate)) return candidate;
        }
    }

    public static FileConflictPolicy ParsePolicy(string? value) =>
        value == "replace" ? FileConflictPolicy.Replace : FileConflictPolicy.KeepBoth;

    static string TransferTempPath(string destination, string label) =>
        Path.Combine(Path.GetDirectoryName(destination) ?? "", $".lap-{label}-{Guid.NewGuid()}");

    static string ResolveTransferDestination(string source, string destFolder, FileConflictPolicy policy)
    {
        var name = PathUtil.FileName(source);
        if (string.IsNullOrEmpty(name)) throw new PhotoLibraryException($"Invalid source path: {source}");
        var destination = Path.Combine(destFolder, name);
        return PathExists(destination) && policy == FileConflictPolicy.KeepBoth ? GetUniquePath(destination) : destination;
    }

    public static string ResolveFileTransferDestination(string filePath, string destFolder, FileConflictPolicy policy) =>
        ResolveTransferDestination(filePath, destFolder, policy);

    static bool PathsReferToSameItem(string left, string right)
    {
        try
        {
            if (PathExists(left) && PathExists(right))
            {
                var l = Path.GetFullPath(left);
                var r = Path.GetFullPath(right);
                if (string.Equals(l, r, StringComparison.Ordinal)) return true;
                var li = Inode(left);
                return li is not null && li == Inode(right)
                    && string.Equals(Path.GetPathRoot(l), Path.GetPathRoot(r), StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { }
        return PathUtil.PathEquals(left, right);
    }

    static string? ReplacePathWithStaged(string staged, string destination)
    {
        if (!PathExists(destination))
        {
            RenamePath(staged, destination);
            return null;
        }
        var backup = TransferTempPath(destination, "backup");
        RenamePath(destination, backup);
        try { RenamePath(staged, destination); }
        catch
        {
            try { RenamePath(backup, destination); } catch { }
            throw;
        }
        return backup;
    }

    public static TransferResult MoveFolderWithPolicy(string folderPath, string destFolder, FileConflictPolicy policy)
    {
        if (!PathExists(folderPath)) throw new PhotoLibraryException($"Folder does not exist: {folderPath}");
        if (PathUtil.StartsWith(destFolder, folderPath)
            || (PathUtil.Parent(folderPath) is { } parent && PathUtil.PathEquals(parent, destFolder)))
            throw new PhotoLibraryException($"Invalid folder move destination: {destFolder}");

        var destination = ResolveTransferDestination(folderPath, destFolder, policy);
        if (PathsReferToSameItem(folderPath, destination))
            throw new PhotoLibraryException("Source and destination are the same folder");

        if (policy != FileConflictPolicy.Replace || !PathExists(destination))
        {
            try
            {
                RenamePath(folderPath, destination);
                Log.Info($"Folder moved to: {destination}");
                return new TransferResult(destination, null);
            }
            catch { /* cross-device: fall back to copy + delete */ }
        }

        var staged = TransferTempPath(destination, "move");
        try { CopyFolderTo(folderPath, staged); }
        catch (Exception e)
        {
            try { Directory.Delete(staged, true); } catch { }
            throw new PhotoLibraryException($"Failed to stage folder move: {e.Message}");
        }

        string? backup;
        try { backup = ReplacePathWithStaged(staged, destination); }
        catch (Exception e)
        {
            try { Directory.Delete(staged, true); } catch { }
            throw new PhotoLibraryException($"Failed to finalize folder move: {e.Message}");
        }

        try { Directory.Delete(folderPath, true); }
        catch (Exception removeError)
        {
            string? rollbackError = null;
            try { new TransferResult(destination, backup).RollbackMove(folderPath); }
            catch (Exception e) { rollbackError = e.Message; }
            throw new PhotoLibraryException(rollbackError is null
                ? $"Folder source cleanup failed; move was rolled back: {removeError.Message}"
                : $"Folder source cleanup failed: {removeError.Message}; rollback also failed: {rollbackError}");
        }

        Log.Info($"Folder moved to: {destination}");
        return new TransferResult(destination, backup);
    }

    internal static void CopyFolderTo(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var entry in new DirectoryInfo(src).EnumerateFileSystemInfos())
        {
            var target = Path.Combine(dst, entry.Name);
            if (entry is DirectoryInfo) CopyFolderTo(entry.FullName, target);
            else File.Copy(entry.FullName, target, overwrite: true);
        }
    }

    public static TransferResult CopyFolderWithPolicy(string folderPath, string destFolder, FileConflictPolicy policy)
    {
        if (!Directory.Exists(folderPath))
            throw new PhotoLibraryException($"Source folder does not exist or is not a directory: {folderPath}");
        if (PathUtil.StartsWith(destFolder, folderPath))
            throw new PhotoLibraryException($"Invalid folder copy destination: {destFolder}");

        var destination = ResolveTransferDestination(folderPath, destFolder, policy);
        if (policy == FileConflictPolicy.Replace && PathsReferToSameItem(folderPath, destination))
            throw new PhotoLibraryException("Cannot replace a folder with itself");
        var staged = TransferTempPath(destination, "copy");
        try { CopyFolderTo(folderPath, staged); }
        catch (Exception e)
        {
            try { Directory.Delete(staged, true); } catch { }
            throw new PhotoLibraryException($"Failed to copy folder: {e.Message}");
        }
        string? backup;
        try { backup = ReplacePathWithStaged(staged, destination); }
        catch (Exception e)
        {
            try { Directory.Delete(staged, true); } catch { }
            throw new PhotoLibraryException($"Failed to finalize folder copy: {e.Message}");
        }
        Log.Info($"Folder copied successfully to: {destination}");
        return new TransferResult(destination, backup);
    }

    internal static void CopyFileToPath(string source, string destination)
    {
        try { File.Copy(source, destination, overwrite: true); }
        catch
        {
            try { File.Delete(destination); } catch { }
            throw;
        }
    }

    public static TransferResult MoveFileToPathWithPolicy(string filePath, string destination, FileConflictPolicy policy)
    {
        if (PathsReferToSameItem(filePath, destination))
            throw new PhotoLibraryException("Source and destination are the same file");
        if (policy != FileConflictPolicy.Replace && PathExists(destination))
            throw new PhotoLibraryException($"Destination file already exists: {destination}");

        if (policy != FileConflictPolicy.Replace || !PathExists(destination))
        {
            try
            {
                File.Move(filePath, destination);
                Log.Info($"File moved successfully: {destination}");
                return new TransferResult(destination, null);
            }
            catch { }
        }

        var staged = TransferTempPath(destination, "move");
        try { CopyFileToPath(filePath, staged); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to stage file move: {e.Message}"); }
        string? backup;
        try { backup = ReplacePathWithStaged(staged, destination); }
        catch (Exception e)
        {
            try { File.Delete(staged); } catch { }
            throw new PhotoLibraryException($"Failed to finalize file move: {e.Message}");
        }
        try { File.Delete(filePath); }
        catch (Exception removeError)
        {
            string? rollbackError = null;
            try { new TransferResult(destination, backup).RollbackMove(filePath); }
            catch (Exception e) { rollbackError = e.Message; }
            throw new PhotoLibraryException(rollbackError is null
                ? $"File source cleanup failed; move was rolled back: {removeError.Message}"
                : $"File source cleanup failed: {removeError.Message}; rollback also failed: {rollbackError}");
        }
        Log.Info($"File moved successfully: {destination}");
        return new TransferResult(destination, backup);
    }

    public static TransferResult CopyFileToPathWithPolicy(string filePath, string destination, FileConflictPolicy policy)
    {
        if (policy == FileConflictPolicy.Replace && PathsReferToSameItem(filePath, destination))
            throw new PhotoLibraryException("Cannot replace a file with itself");
        if (policy != FileConflictPolicy.Replace && PathExists(destination))
            throw new PhotoLibraryException($"Destination file already exists: {destination}");
        var staged = TransferTempPath(destination, "copy");
        try { CopyFileToPath(filePath, staged); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to copy file: {e.Message}"); }
        string? backup;
        try { backup = ReplacePathWithStaged(staged, destination); }
        catch (Exception e)
        {
            try { File.Delete(staged); } catch { }
            throw new PhotoLibraryException($"Failed to finalize file copy: {e.Message}");
        }
        Log.Info($"File copied successfully: {destination}");
        return new TransferResult(destination, backup);
    }

    /// <summary>Import a file preserving its name, appending (1), (2), ... on conflicts.</summary>
    public static string? ImportFile(string sourcePath, string destFolder)
    {
        var name = PathUtil.FileName(sourcePath);
        if (string.IsNullOrEmpty(name)) return null;
        var destination = GetUniquePath(Path.Combine(destFolder, name));
        try
        {
            File.Copy(sourcePath, destination);
            Log.Info($"File imported successfully: {destination}");
            return destination;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to import file: {e.Message}");
            return null;
        }
    }

    /// <summary>Compare in fixed-size chunks; unreadable files are never treated as duplicates.</summary>
    static bool ImportFilesEqual(string left, string right, Func<bool> cancelled)
    {
        try
        {
            using var a = File.OpenRead(left);
            using var b = File.OpenRead(right);
            if (a.Length != b.Length) return false;
            var bufA = new byte[65536];
            var bufB = new byte[65536];
            long remaining = a.Length;
            while (remaining > 0)
            {
                if (cancelled()) return false;
                int len = (int)Math.Min(remaining, bufA.Length);
                a.ReadExactly(bufA, 0, len);
                b.ReadExactly(bufB, 0, len);
                if (!bufA.AsSpan(0, len).SequenceEqual(bufB.AsSpan(0, len))) return false;
                remaining -= len;
            }
            return true;
        }
        catch { return false; }
    }

    static string Canonicalize(string path)
    {
        var full = Path.GetFullPath(path);
        if (!PathExists(full)) throw new FileNotFoundException(NotFoundMessage(path));
        try
        {
            if (Directory.Exists(full) && new DirectoryInfo(full).ResolveLinkTarget(true) is { } target) full = target.FullName;
        }
        catch { }
        return Path.TrimEndingDirectorySeparator(full);
    }

    /// <summary>
    /// Copy supported media from a source folder into a folder inside an album and create
    /// the corresponding records. layout is day, month, year, or none.
    /// </summary>
    public static ImportOrganizeResult ImportAndOrganize(AlbumId albumId, string sourcePath, string destinationPath, string layout,
        HashSet<string> completedPaths, Action<ImportOrganizeProgress> report, Func<bool> isCancelled)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var aaeCache = new AppleSidecar.ImportAaeCache();
        var album = Album.GetAlbumById(albumId);
        string source, albumRoot, destinationFolder;
        try { source = Canonicalize(sourcePath); }
        catch (Exception e) { throw new PhotoLibraryException($"Cannot access source folder: {e.Message}"); }
        if (!Directory.Exists(source)) throw new PhotoLibraryException("The import source must be a folder");
        try { albumRoot = Canonicalize(album.Path); }
        catch (Exception e) { throw new PhotoLibraryException($"Cannot access album folder: {e.Message}"); }
        try { destinationFolder = Canonicalize(destinationPath); }
        catch (Exception e) { throw new PhotoLibraryException($"Cannot access destination folder: {e.Message}"); }
        if (!PathUtil.StartsWith(destinationFolder, albumRoot))
            throw new PhotoLibraryException("The destination folder must be inside the album");
        if (PathUtil.PathEquals(source, destinationFolder) || PathUtil.StartsWith(destinationFolder, source)
            || PathUtil.StartsWith(source, destinationFolder))
            throw new PhotoLibraryException("The import source and destination folders cannot contain one another");
        var destinationComponents = PathUtil.StripPrefix(destinationFolder, albumRoot)
            ?? throw new PhotoLibraryException("The destination folder must be inside the album");

        ImportOrganizeProgress P(string phase, long processed, long total, long totalSize, long imported, long skipped, long failed, bool cancelled) =>
            new() { Phase = phase, Processed = processed, Total = total, TotalSize = totalSize, Imported = imported, Skipped = skipped, Failed = failed, Cancelled = cancelled };

        report(P("preparing", 0, 0, 0, 0, 0, 0, false));
        var lastProgress = System.Diagnostics.Stopwatch.StartNew();
        var files = new List<(string Path, long FileType, string RelativeFolder, RawInfo? Raw)>();
        long failed = 0, totalSize = 0;

        foreach (var entry in Walk(source))
        {
            if (lastProgress.ElapsedMilliseconds >= 100)
            {
                report(P("preparing", files.Count + failed, files.Count + failed, totalSize, 0, 0, failed, false));
                lastProgress.Restart();
            }
            if (isCancelled())
            {
                report(P("preparing", files.Count + failed, files.Count + failed, totalSize, 0, 0, failed, true));
                return new ImportOrganizeResult { CompletedPaths = completedPaths.ToList(), Total = files.Count + failed, Failed = failed, Cancelled = true };
            }
            if (entry is not FileInfo fi) continue;
            var path = fi.FullName;
            if (GetFileType(path) is not { } fileType) continue;
            if (completedPaths.Contains(path)) continue;
            totalSize += fi.Length;
            RawInfo? raw = null;
            if (fileType == 3 && layout != "none")
            {
                try { raw = LibRaw.GetRawInfo(path); } catch { }
            }
            string relative;
            try
            {
                if (layout == "none") relative = "";
                else
                {
                    var date = AFile.CaptureTimestampWithRawInfo(path, fileType, raw).ToLocalTime();
                    relative = layout switch
                    {
                        "day" => date.ToString("yyyy'/'yyyy-MM-dd", CultureInfo.InvariantCulture),
                        "month" => date.ToString("yyyy'/'yyyy-MM", CultureInfo.InvariantCulture),
                        "year" => date.ToString("yyyy", CultureInfo.InvariantCulture),
                        _ => throw new PhotoLibraryException("Invalid import folder layout"),
                    };
                }
            }
            catch
            {
                failed++;
                continue;
            }
            files.Add((path, fileType, relative, raw));
        }
        Log.Error($"Import preparation: {started.Elapsed}, files: {files.Count + failed}");

        long total = files.Count + failed;
        long processed = failed, imported = 0, skipped = 0;
        var folderIds = new Dictionary<string, FolderId>();
        var candidates = new Dictionary<string, Dictionary<long, List<string>>>();
        report(P("importing", processed, total, totalSize, imported, skipped, failed, false));

        foreach (var (path, fileType, relative, raw) in files)
        {
            if (isCancelled())
            {
                report(P("importing", processed, total, totalSize, imported, skipped, failed, true));
                return new ImportOrganizeResult { CompletedPaths = completedPaths.ToList(), Total = total, Imported = imported, Skipped = skipped, Failed = failed, Cancelled = true };
            }

            var targetFolder = relative.Length == 0 ? destinationFolder : Path.Combine(destinationFolder, relative.Replace('/', Path.DirectorySeparatorChar));
            bool? duplicate = null;
            try
            {
                if (!candidates.ContainsKey(targetFolder))
                {
                    var bySize = new Dictionary<long, List<string>>();
                    if (Directory.Exists(targetFolder))
                    {
                        foreach (var f in new DirectoryInfo(targetFolder).EnumerateFiles())
                        {
                            if (GetFileType(f.FullName) is null) continue;
                            if (!bySize.TryGetValue(f.Length, out var list)) bySize[f.Length] = list = [];
                            list.Add(f.FullName);
                        }
                    }
                    candidates[targetFolder] = bySize;
                }
                long size = new FileInfo(path).Length;
                if (!folderIds.TryGetValue(targetFolder, out var folderId))
                {
                    try { Directory.CreateDirectory(targetFolder); }
                    catch (Exception e) { throw new PhotoLibraryException($"Cannot create destination folder: {e.Message}"); }
                    var folder = AFolder.AddToDb(albumId, albumRoot);
                    foreach (var component in destinationComponents.Concat(relative.Split('/', StringSplitOptions.RemoveEmptyEntries)))
                        folder = AFolder.AddToDb(albumId, Path.Combine(folder.Path, component));
                    folderId = folder.Id ?? throw new PhotoLibraryException("Imported folder is missing its database id");
                    folderIds[targetFolder] = folderId;
                }

                if (candidates[targetFolder].TryGetValue(size, out var matches))
                {
                    foreach (var candidate in matches)
                    {
                        if (isCancelled()) throw new PhotoLibraryException("Import cancelled");
                        bool same = ImportFilesEqual(path, candidate, isCancelled);
                        if (same)
                        {
                            var left = aaeCache.Paths(path);
                            var right = aaeCache.Paths(candidate);
                            same = left.Count == right.Count && left.Zip(right).All(p => ImportFilesEqual(p.First, p.Second, isCancelled));
                        }
                        if (same)
                        {
                            if (AFile.Fetch(folderId, candidate) is null)
                            {
                                var candidateType = GetFileType(candidate) ?? throw new PhotoLibraryException($"Unsupported import candidate: {candidate}");
                                AFile.AddToDb(folderId, candidate, candidateType, ScanStamp.Now());
                            }
                            duplicate = true;
                            break;
                        }
                    }
                }

                if (duplicate is null)
                {
                    if (isCancelled()) throw new PhotoLibraryException("Import cancelled");
                    var destination = ImportFile(path, targetFolder) ?? throw new PhotoLibraryException($"Failed to copy file: {path}");
                    List<string> copiedSidecars;
                    try { copiedSidecars = AppleSidecar.CopyAppleAaePathsForImport(path, destination, aaeCache.Paths(path)); }
                    catch
                    {
                        try { File.Delete(destination); } catch { }
                        throw;
                    }
                    try { AFile.AddToDbWithRawInfo(folderId, destination, fileType, ScanStamp.Now(), raw); }
                    catch
                    {
                        try { File.Delete(destination); } catch { }
                        foreach (var s in copiedSidecars) { try { File.Delete(s); } catch { } }
                        throw;
                    }
                    aaeCache.Record(copiedSidecars);
                    if (!candidates[targetFolder].TryGetValue(size, out var list)) candidates[targetFolder][size] = list = [];
                    list.Add(destination);
                    duplicate = false;
                }
            }
            catch
            {
                if (isCancelled())
                {
                    report(P("importing", processed, total, totalSize, imported, skipped, failed, true));
                    return new ImportOrganizeResult { CompletedPaths = completedPaths.ToList(), Total = total, Imported = imported, Skipped = skipped, Failed = failed, Cancelled = true };
                }
                duplicate = null;
            }

            if (duplicate is { } dup)
            {
                if (dup) skipped++; else imported++;
                completedPaths.Add(path);
            }
            else failed++;
            processed++;
            report(P("importing", processed, total, totalSize, imported, skipped, failed, false));
        }

        Log.Error($"Import processing: {started.Elapsed}, imported: {imported}, skipped: {skipped}, failed: {failed}");
        return new ImportOrganizeResult { CompletedPaths = completedPaths.ToList(), Total = total, Imported = imported, Skipped = skipped, Failed = failed };
    }

    public static string? ImageMimeToExt(string contentType)
    {
        var mime = contentType.Split(';')[0].Trim();
        return mime switch
        {
            "image/jpeg" => "jpg",
            "image/png" => "png",
            "image/gif" => "gif",
            "image/webp" => "webp",
            "image/avif" => "avif",
            "image/bmp" => "bmp",
            _ => null,
        };
    }

    static bool ValidateImageBytes(string ext, byte[] b) => ext switch
    {
        "jpg" => b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
        "png" => b.Length >= 8 && b.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
        "gif" => b.Length >= 4 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F',
        "webp" => b.Length >= 12 && b.AsSpan(0, 4).SequenceEqual("RIFF"u8) && b.AsSpan(8, 4).SequenceEqual("WEBP"u8),
        "bmp" => b.Length >= 2 && b[0] == 'B' && b[1] == 'M',
        "avif" => b.Length >= 12 && b.AsSpan(4, 4).SequenceEqual("ftyp"u8)
                  && (b.AsSpan(8, 4).SequenceEqual("avif"u8) || b.AsSpan(8, 4).SequenceEqual("avis"u8)),
        _ => false,
    };

    static string? WriteNew(string destination, byte[] bytes, string what)
    {
        try
        {
            File.WriteAllBytes(destination, bytes);
            Log.Info($"{what}: {destination}");
            return destination;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write file: {e.Message}");
            return null;
        }
    }

    /// <summary>Save bytes preserving the original name (with a numeric suffix on conflicts).</summary>
    public static string? SaveBytesWithName(byte[] bytes, string name, string destFolder)
    {
        var fileName = PathUtil.FileName(name);
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        return WriteNew(GetUniquePath(Path.Combine(destFolder, fileName)), bytes, "File saved with name");
    }

    /// <summary>Save downloaded bytes, validating MIME type and magic bytes first.</summary>
    public static string? SaveDownloadedBytesWithName(byte[] bytes, string contentType, string name, string destFolder)
    {
        if (ImageMimeToExt(contentType) is not { } ext) return null;
        if (!ValidateImageBytes(ext, bytes))
        {
            Log.Error($"Downloaded bytes do not match expected format for .{ext}");
            return null;
        }
        var fileName = PathUtil.FileName(name);
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var fileExt = GetFileExtension(fileName);
        if (fileExt is { } fe && fe.Trim().Length > 0 && GetFileType(fileName) is not null) { }
        else if (fileExt is not null)
        {
            var stem = FileStem(fileName);
            fileName = $"{(string.IsNullOrWhiteSpace(stem) ? "image" : stem)}.{ext}";
        }
        else fileName = $"{fileName}.{ext}";
        return WriteNew(GetUniquePath(Path.Combine(destFolder, fileName)), bytes, "File saved from URL");
    }

    /// <summary>Save downloaded bytes with an auto-generated name.</summary>
    public static string? SaveBytesToFolder(byte[] bytes, string contentType, string destFolder)
    {
        if (ImageMimeToExt(contentType) is not { } ext) return null;
        if (!ValidateImageBytes(ext, bytes))
        {
            Log.Error($"Downloaded bytes do not match expected format for .{ext}");
            return null;
        }
        var name = $"IMG_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}";
        return WriteNew(GetUniquePath(Path.Combine(destFolder, name)), bytes, "File saved from URL");
    }

    /// <summary>Rename a file; returns the new path when renamed.</summary>
    public static string? RenameFile(string filePath, string newFileName)
    {
        if (!PathExists(filePath))
        {
            Log.Error($"File does not exist: {filePath}");
            return null;
        }
        var newPath = Path.Combine(Path.GetDirectoryName(filePath) ?? ".", newFileName);
        bool caseOnly = !string.Equals(newPath, filePath, StringComparison.Ordinal)
                        && string.Equals(newPath, filePath, StringComparison.OrdinalIgnoreCase);
        if (PathExists(newPath) && !caseOnly)
        {
            Log.Error($"Target file already exists: {newPath}");
            return null;
        }
        try
        {
            File.Move(filePath, newPath);
            Log.Info($"File renamed successfully: {newPath}");
            return newPath;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to rename file '{filePath}': {e.Message}");
            return null;
        }
    }

    /// <summary>Reveal a file or folder in Explorer/Finder/the file manager.</summary>
    public static void RevealPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new PhotoLibraryException("Missing path");
        bool isDir = Directory.Exists(path);
        if (OperatingSystem.IsMacOS())
            Platform.Spawn("open", isDir ? [path] : ["-R", path]);
        else if (OperatingSystem.IsWindows())
            Platform.Spawn("explorer", isDir ? [path] : [$"/select,{path}"], rawArguments: isDir ? null : $"/select,\"{path}\"");
        else
        {
            var target = isDir ? path : PathUtil.Parent(path) ?? throw new PhotoLibraryException("Failed to resolve parent directory");
            Platform.OpenWithDefault(target);
        }
    }

    // ------------------------------------------------------------------------------------
    // File types and labels
    // ------------------------------------------------------------------------------------

    /// <summary>File type by extension (1: image, 2: video, 3: raw image).</summary>
    public static long? GetFileType(string filePath)
    {
        var ext = GetFileExtension(filePath);
        if (ext is null) return null;
        var lower = AsciiLower(ext);
        if (Formats.NormalImgs.Contains(lower) || Formats.FfmpegBackedImgs.Contains(lower)) return 1;
        if (Formats.Videos.Contains(lower)) return 2;
        if (Formats.RawImgs.Contains(lower)) return 3;
        return null;
    }

    static string NormalizeFormatLabel(string label) => AsciiUpper(label) switch
    {
        "JPEG" or "JPE" or "JFIF" => "JPG",
        "TIF" => "TIFF",
        "MPG" => "MPEG",
        "M4V" => "MP4",
        var other => other,
    };

    public static string? DetectLabelFromHeader(ReadOnlySpan<byte> h, long fileType)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return "JPG";
        if (h.StartsWith(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A })) return "PNG";
        if (h.StartsWith("GIF87a"u8) || h.StartsWith("GIF89a"u8)) return "GIF";
        if (h.StartsWith("BM"u8)) return "BMP";
        if (h.Length >= 12 && h[..4].SequenceEqual("RIFF"u8))
        {
            if (h.Slice(8, 4).SequenceEqual("WEBP"u8)) return "WEBP";
            if (h.Slice(8, 3).SequenceEqual("AVI"u8)) return "AVI";
        }
        if (h.Length >= 4 && (h[..4].SequenceEqual("II*\0"u8) || h[..4].SequenceEqual("MM\0*"u8)))
            return fileType == 3 ? "RAW" : "TIFF";
        if (h.StartsWith(new byte[] { 0xFF, 0x0A })) return "JXL";
        if (h.Length >= 12 && h[..4].SequenceEqual(new byte[] { 0, 0, 0, 0x0C }) && h.Slice(4, 4).SequenceEqual("JXL "u8)
            && h.Slice(8, 4).SequenceEqual(new byte[] { 0x0D, 0x0A, 0x87, 0x0A }))
            return "JXL";
        if (h.StartsWith(new byte[] { 0x1A, 0x45, 0xDF, 0xA3 })) return "MKV";
        if (h.StartsWith("FLV"u8)) return "FLV";
        if (h.StartsWith(new byte[] { 0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C }))
            return "ASF";
        if (h.Length >= 12 && h.Slice(4, 4).SequenceEqual("ftyp"u8))
        {
            var brand = AsciiLower(Encoding.Latin1.GetString(h.Slice(8, 4)));
            if (brand.StartsWith("3gp")) return "3GP";
            if (brand is "qt  " or "qt") return "MOV";
            if (brand is "heic" or "heix" or "hevc" or "hevx" or "mif1" or "msf1" or "heif") return "HEIC";
            if (brand is "avif" or "avis") return "AVIF";
            return "MP4";
        }
        return null;
    }

    public static string? DetectFileFormatLabel(string filePath, long fileType)
    {
        if (fileType == 3) return "RAW";
        byte[] header;
        try
        {
            using var f = File.OpenRead(filePath);
            header = new byte[512];
            int n = f.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            Array.Resize(ref header, n);
        }
        catch { return null; }
        if (DetectLabelFromHeader(header, fileType) is { } label) return NormalizeFormatLabel(label);
        return GetFileExtension(filePath) is { } ext ? NormalizeFormatLabel(ext) : null;
    }

    /// <summary>Name of the last path component (or "" when none).</summary>
    public static string GetFileName(string path) => PathUtil.FileName(path);

    /// <summary>Join a folder path and a file name.</summary>
    public static string GetFilePath(string path, string name) => Path.Combine(path, name);

    /// <summary>
    /// Convert CJK characters to pinyin and zero-pad every digit group to 10 digits so
    /// "Page_2" sorts before "Page_10".
    /// </summary>
    public static string NaturalSortKey(string s)
    {
        var pinyin = new StringBuilder(s.Length + 16);
        foreach (var c in s)
        {
            if (TinyPinyin.PinyinHelper.IsChinese(c)) pinyin.Append(TinyPinyin.PinyinHelper.GetPinyin(c).ToLowerInvariant());
            else pinyin.Append(c);
        }
        var result = new StringBuilder(pinyin.Length + 32);
        var digits = new StringBuilder();
        foreach (var c in pinyin.ToString())
        {
            if (c is >= '0' and <= '9') digits.Append(c);
            else
            {
                if (digits.Length > 0) { result.Append(digits.ToString().PadLeft(10, '0')); digits.Clear(); }
                result.Append(c);
            }
        }
        if (digits.Length > 0) result.Append(digits.ToString().PadLeft(10, '0'));
        return result.ToString();
    }

    /// <summary>A filesystem time truncated to the whole second a timestamp column stores; null for "unset".</summary>
    public static DateTimeOffset? ToTimestamp(DateTime utc)
    {
        if (utc == DateTime.MinValue || utc.Year <= 1601) return null;
        return DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds());
    }

    public static DateTimeOffset? GetModifiedTimestamp(string path)
    {
        try
        {
            if (File.Exists(path)) return ToTimestamp(File.GetLastWriteTimeUtc(path));
            if (Directory.Exists(path)) return ToTimestamp(Directory.GetLastWriteTimeUtc(path));
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Convert an EXIF (YYYY:MM:DD HH:MM:SS, local time) or ISO 8601 date to a point in time.
    /// EXIF times without an offset are read in this machine's current time zone.
    /// </summary>
    public static DateTimeOffset? MetaDateToTimestamp(string date)
    {
        // RFC 3339 / ISO 8601 with an offset, as used by video metadata.
        string[] offsetFormats = ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFFFK", "yyyy-MM-dd HH:mm:ssK"];
        if (date.Contains('T') || date.EndsWith('Z') || System.Text.RegularExpressions.Regex.IsMatch(date, @"[+-]\d\d:?\d\d$"))
        {
            if (DateTimeOffset.TryParseExact(date, offsetFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto)
                && (date.EndsWith('Z') || date.EndsWith('z') || System.Text.RegularExpressions.Regex.IsMatch(date, @"[+-]\d\d:\d\d$")))
                return DateTimeOffset.FromUnixTimeSeconds(dto.ToUnixTimeSeconds());
            // QuickTime commonly stores a numeric UTC offset without a colon (+0100).
            var m = System.Text.RegularExpressions.Regex.Match(date, @"^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})([+-])(\d{2})(\d{2})$");
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            {
                var offset = new TimeSpan(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value), 0);
                if (m.Groups[2].Value == "-") offset = -offset;
                return new DateTimeOffset(local, offset).ToUniversalTime();
            }
        }

        var parts = date.Split(' ');
        if (parts.Length < 2) return null;
        var dateFields = parts[0].Split(':');
        var timeFields = parts[1].Split(':');
        if (dateFields.Length != 3 || timeFields.Length != 3) return null;
        if (!int.TryParse(dateFields[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int year)
            || !uint.TryParse(dateFields[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint month)
            || !uint.TryParse(dateFields[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint day)
            || !uint.TryParse(timeFields[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint hour)
            || !uint.TryParse(timeFields[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint minute)
            || !uint.TryParse(timeFields[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint second))
            return null;
        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, (int)month)
            || hour > 23 || minute > 59 || second > 59)
            return null;
        var dt = new DateTime(year, (int)month, (int)day, (int)hour, (int)minute, (int)second, DateTimeKind.Unspecified);
        // Treat EXIF time as local time; ambiguous/invalid local times are rejected like chrono's single().
        var tz = TimeZoneInfo.Local;
        if (tz.IsInvalidTime(dt) || tz.IsAmbiguousTime(dt)) return null;
        return new DateTimeOffset(dt, tz.GetUtcOffset(dt)).ToUniversalTime();
    }

    // ------------------------------------------------------------------------------------
    // Album accessibility
    // ------------------------------------------------------------------------------------

    static readonly object InaccessibleLock = new();
    static HashSet<AlbumId> _inaccessibleAlbumIds = [];

    public static List<AlbumId> InaccessibleAlbumIds()
    {
        lock (InaccessibleLock) return _inaccessibleAlbumIds.ToList();
    }

    public static void RefreshAlbumAccessibility(Album album)
    {
        album.IsAccessible = DirectoryAccessible(album.Path);
        if (album.Id is not { } id) return;
        lock (InaccessibleLock)
        {
            if (album.IsAccessible) _inaccessibleAlbumIds.Remove(id);
            else _inaccessibleAlbumIds.Add(id);
        }
    }

    public static void ApplyAlbumAccessibility(Album album)
    {
        lock (InaccessibleLock) album.IsAccessible = album.Id is not { } id || !_inaccessibleAlbumIds.Contains(id);
    }

    public static void RefreshAllAlbumAccessibility(List<Album> albums)
    {
        var inaccessible = new HashSet<AlbumId>();
        foreach (var album in albums)
        {
            album.IsAccessible = DirectoryAccessible(album.Path);
            if (!album.IsAccessible && album.Id is { } id) inaccessible.Add(id);
        }
        lock (InaccessibleLock) _inaccessibleAlbumIds = inaccessible;
    }

    public static void ClearAlbumAccessibility()
    {
        lock (InaccessibleLock) _inaccessibleAlbumIds.Clear();
    }

    // ------------------------------------------------------------------------------------
    // Index recovery trace (identifies a file that crashed a previous indexing run)
    // ------------------------------------------------------------------------------------

    static string GetIndexTracePath()
    {
        var dir = AppConfig.GetAppDataDir();
        try { Directory.CreateDirectory(dir); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to create AppData directory for index recovery: {e.Message}"); }
        var config = AppConfig.Load();
        var prefix = string.IsNullOrEmpty(config.CurrentLibraryId) ? "default" : config.CurrentLibraryId;
        return Path.Combine(dir, $"index-recovery-{prefix}.json");
    }

    internal static void WriteIndexTrace(AlbumId albumId, string filePath)
    {
        try
        {
            var payload = new IndexRecoveryInfo
            {
                AlbumId = albumId.Value,
                FileName = GetFileName(filePath),
                FilePath = filePath,
                Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            };
            File.WriteAllText(GetIndexTracePath(), Json.Serialize(payload));
        }
        catch { }
    }

    public static IndexRecoveryInfo? ReadIndexTrace()
    {
        try { return Json.Deserialize<IndexRecoveryInfo>(File.ReadAllText(GetIndexTracePath())); }
        catch { return null; }
    }

    public static void ClearIndexTrace()
    {
        try { File.Delete(GetIndexTracePath()); } catch { }
    }
}
