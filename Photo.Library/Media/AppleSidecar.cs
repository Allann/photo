using System.Text;

namespace Photo.Library.Media;

/// <summary>
/// Apple-specific helpers: Live Photo sidecar discovery, AAE sidecar management, and
/// grouped file-transfer planning.
/// </summary>
public static class AppleSidecar
{
    public sealed record SidecarRenamePlan(string OldPath, string NewPath, string NewName, FileId? FileId);

    public sealed record SidecarTransferPlan(string OldPath, string NewPath, FileId? FileId);

    abstract record TransferSource(string OldPath);
    sealed record LivePhotoSource(string OldPath, FileId? FileId) : TransferSource(OldPath);
    sealed record AaeSource(string OldPath) : TransferSource(OldPath);

    static string NormalizeKey(string path) => Utils.AsciiLower(path);

    static string Lower(string s) => Utils.AsciiLower(s);

    // ------------------------------------------------------------------------------------
    // Rename helpers
    // ------------------------------------------------------------------------------------

    public static List<SidecarRenamePlan> BuildAppleSidecarRenamePlan(FileId fileId, string filePath, string newName)
    {
        var newStem = Utils.FileStem(newName) ?? throw new PhotoLibraryException($"Invalid new file name: {newName}");
        var plans = new List<SidecarRenamePlan>();
        var seen = new HashSet<string>();

        foreach (var component in AFile.LivePhotoComponentFiles(fileId))
        {
            if (component.FilePath is not { } oldPath) continue;
            if (BuildSidecarRenamePlan(oldPath, newStem, component.Id) is { } plan && seen.Add(NormalizeKey(plan.OldPath)))
                plans.Add(plan);
        }

        if (PathUtil.Parent(filePath) is { } parent)
        {
            foreach (var old in AppleAaeSidecarPaths(filePath))
            {
                if (BuildAaeRenamePlan(filePath, parent, old, newName, newStem) is { } plan && seen.Add(NormalizeKey(plan.OldPath)))
                    plans.Add(plan);
            }
        }
        return plans;
    }

    public static bool PreflightRenamePlan(string filePath, string newName, IReadOnlyList<SidecarRenamePlan> plans)
    {
        var target = Path.Combine(PathUtil.Parent(filePath) ?? ".", newName);
        bool caseOnly = !string.Equals(target, filePath, StringComparison.Ordinal)
                        && string.Equals(target, filePath, StringComparison.OrdinalIgnoreCase);
        if (Utils.PathExists(target) && !caseOnly)
        {
            Log.Error($"Target file already exists: {target}");
            return false;
        }
        foreach (var plan in plans)
        {
            if (!Utils.PathExists(plan.OldPath))
            {
                Log.Error($"Sidecar file does not exist: {plan.OldPath}");
                return false;
            }
            if (Utils.PathExists(plan.NewPath))
            {
                Log.Error($"Target sidecar already exists: {plan.NewPath}");
                return false;
            }
        }
        return true;
    }

    public static void RollbackRenamedSidecars(List<(string Old, string New)> renamed)
    {
        for (int i = renamed.Count - 1; i >= 0; i--)
        {
            var (oldPath, newPath) = renamed[i];
            try { File.Move(newPath, oldPath); }
            catch (Exception e) { Log.Error($"Failed to rollback sidecar rename '{newPath}' to '{oldPath}': {e.Message}"); }
        }
    }

    public static Dictionary<FileId, (string Name, string? NamePinyin)> CollectOriginalRenameDbNames(FileId fileId,
        IReadOnlyList<SidecarRenamePlan> plans)
    {
        var originals = new Dictionary<FileId, (string, string?)>();
        try
        {
            if (AFile.GetFileInfo(fileId) is { } f) originals[fileId] = (f.Name, f.NamePinyin);
        }
        catch { }
        foreach (var plan in plans)
        {
            if (plan.FileId is not { } id || originals.ContainsKey(id)) continue;
            try
            {
                if (AFile.GetFileInfo(id) is { } f) originals[id] = (f.Name, f.NamePinyin);
            }
            catch { }
        }
        return originals;
    }

    public static void RollbackRenameChanges(string oldFilePath, string? newFilePath, List<(string, string)> renamedSidecars,
        Dictionary<FileId, (string Name, string? NamePinyin)> originalDbNames)
    {
        if (newFilePath is not null)
        {
            try { File.Move(newFilePath, oldFilePath); }
            catch (Exception e) { Log.Error($"Failed to rollback primary rename '{newFilePath}' to '{oldFilePath}': {e.Message}"); }
        }
        RollbackRenamedSidecars(renamedSidecars);
        try { AFile.BatchUpdateNames(originalDbNames.Select(kv => (kv.Key, kv.Value.Name, kv.Value.NamePinyin)).ToList()); }
        catch (Exception e) { Log.Error($"Failed to rollback file names in DB: {e.Message}"); }
    }

    // ------------------------------------------------------------------------------------
    // AAE sidecars
    // ------------------------------------------------------------------------------------

    /// <summary>Import-local cache; successful copies update an already scanned directory.</summary>
    public sealed class ImportAaeCache
    {
        readonly Dictionary<string, List<string>> _entries = [];

        public List<string> Paths(string path)
        {
            if (PathUtil.Parent(path) is not { } parent) return [];
            if (!_entries.TryGetValue(parent, out var entries))
            {
                entries = [];
                try
                {
                    foreach (var f in Directory.EnumerateFiles(parent))
                        if (string.Equals(Path.GetExtension(f), ".aae", StringComparison.OrdinalIgnoreCase)) entries.Add(f);
                }
                catch { }
                _entries[parent] = entries;
            }
            var stem = $"{Utils.FileStem(path) ?? ""}.aae";
            var full = $"{PathUtil.FileName(path)}.aae";
            var matches = entries.Where(p =>
            {
                var name = PathUtil.FileName(p);
                return string.Equals(name, stem, StringComparison.OrdinalIgnoreCase)
                       || string.Equals(name, full, StringComparison.OrdinalIgnoreCase);
            }).ToList();
            matches.Sort(StringComparer.Ordinal);
            return matches;
        }

        public void Record(IEnumerable<string> paths)
        {
            foreach (var path in paths)
            {
                if (PathUtil.Parent(path) is { } parent && _entries.TryGetValue(parent, out var entries) && !entries.Contains(path))
                    entries.Add(path);
            }
        }
    }

    public static List<string> AppleAaeSidecarPaths(string filePath)
    {
        var parent = PathUtil.Parent(filePath);
        var stem = Utils.FileStem(filePath);
        var fileName = PathUtil.FileName(filePath);
        if (parent is null || stem is null || fileName.Length == 0) return [];
        var directName = Lower($"{stem}.aae");
        var fullName = Lower($"{fileName}.aae");
        var paths = new List<string>();
        var seen = new HashSet<string>();
        try
        {
            foreach (var sidecar in Directory.EnumerateFiles(parent))
            {
                if (!string.Equals(Path.GetExtension(sidecar), ".aae", StringComparison.OrdinalIgnoreCase)) continue;
                var name = Lower(PathUtil.FileName(sidecar));
                if ((name == directName || name == fullName) && seen.Add(NormalizeKey(sidecar))) paths.Add(sidecar);
            }
        }
        catch { return []; }
        return paths;
    }

    public static void DeleteAppleAaeSidecars(string filePath, bool permanently)
    {
        foreach (var sidecar in AppleAaeSidecarPaths(filePath))
        {
            if (permanently) Utils.DeleteFilePermanently(sidecar);
            else Utils.TrashPath(sidecar);
        }
    }

    /// <summary>
    /// Copy Apple edit sidecars alongside an imported file, naming them after the final
    /// destination (which may carry a conflict suffix).
    /// </summary>
    public static List<string> CopyAppleAaePathsForImport(string sourceFilePath, string destinationFilePath, List<string> sidecars)
    {
        var copied = new List<string>();
        var destName = PathUtil.FileName(destinationFilePath);
        var destStem = Utils.FileStem(destinationFilePath);
        var destParent = PathUtil.Parent(destinationFilePath);
        foreach (var sidecar in sidecars)
        {
            if (destName.Length == 0 || destStem is null) throw new PhotoLibraryException($"Invalid import destination: {destinationFilePath}");
            if (BuildAaeTransferTargetName(sourceFilePath, sidecar, destName, destStem) is not { } name) continue;
            if (destParent is null) throw new PhotoLibraryException($"Invalid import destination: {destinationFilePath}");
            var target = Path.Combine(destParent, name);
            if (Utils.PathExists(target))
            {
                foreach (var c in copied) { try { File.Delete(c); } catch { } }
                throw new PhotoLibraryException($"Destination sidecar already exists: {target}");
            }
            try { File.Copy(sidecar, target); }
            catch (Exception e)
            {
                foreach (var c in copied) { try { File.Delete(c); } catch { } }
                throw new PhotoLibraryException($"Failed to copy sidecar '{sidecar}': {e.Message}");
            }
            copied.Add(target);
        }
        return copied;
    }

    // ------------------------------------------------------------------------------------
    // Transfer (move / copy)
    // ------------------------------------------------------------------------------------

    static AFile? FileRecordForPath(string filePath)
    {
        var parent = PathUtil.Parent(filePath) ?? throw new PhotoLibraryException($"Invalid file path: {filePath}");
        if (AFolder.Fetch(parent) is not { Id: { } folderId }) return null;
        return AFile.Fetch(folderId, filePath);
    }

    static List<TransferSource> ResolveTransferSources(FileId? fileId, string filePath)
    {
        var seen = new HashSet<string>();
        List<AFile> components;
        if (fileId is { } id) components = AFile.LivePhotoComponentFiles(id);
        else components = FileRecordForPath(filePath) is { Id: { } fid } ? AFile.LivePhotoComponentFiles(fid) : [];

        var sources = new List<TransferSource>();
        foreach (var c in components)
            if (c.FilePath is { } p && seen.Add(NormalizeKey(p))) sources.Add(new LivePhotoSource(p, c.Id));
        foreach (var sidecar in AppleAaeSidecarPaths(filePath))
            if (seen.Add(NormalizeKey(sidecar))) sources.Add(new AaeSource(sidecar));
        return sources;
    }

    static List<SidecarTransferPlan> BuildTransferPlanFromSources(string filePath, string primaryTarget, List<TransferSource> sources)
    {
        var targetParent = PathUtil.Parent(primaryTarget) ?? throw new PhotoLibraryException($"Invalid target path: {primaryTarget}");
        var targetStem = Utils.FileStem(primaryTarget) ?? throw new PhotoLibraryException($"Invalid target path: {primaryTarget}");
        var targetName = PathUtil.FileName(primaryTarget);
        if (targetName.Length == 0) throw new PhotoLibraryException($"Invalid target path: {primaryTarget}");

        var plans = new List<SidecarTransferPlan>();
        foreach (var source in sources)
        {
            switch (source)
            {
                case LivePhotoSource lp:
                {
                    if (Utils.GetFileExtension(lp.OldPath) is not { } ext) continue;
                    var newPath = Path.Combine(targetParent, $"{targetStem}.{ext}");
                    if (!PathUtil.PathEquals(lp.OldPath, newPath)) plans.Add(new SidecarTransferPlan(lp.OldPath, newPath, lp.FileId));
                    break;
                }
                case AaeSource aae:
                {
                    if (BuildAaeTransferTargetName(filePath, aae.OldPath, targetName, targetStem) is { } newName)
                    {
                        var newPath = Path.Combine(targetParent, newName);
                        if (!PathUtil.PathEquals(aae.OldPath, newPath)) plans.Add(new SidecarTransferPlan(aae.OldPath, newPath, null));
                    }
                    break;
                }
            }
        }
        return plans;
    }

    static string? BuildAaeTransferTargetName(string primaryPath, string oldPath, string targetName, string targetStem)
    {
        var oldSidecarName = PathUtil.FileName(oldPath);
        var oldPrimaryName = PathUtil.FileName(primaryPath);
        var oldPrimaryStem = Utils.FileStem(primaryPath);
        var ext = Utils.GetFileExtension(oldPath);
        if (oldSidecarName.Length == 0 || oldPrimaryName.Length == 0 || oldPrimaryStem is null || ext is null) return null;
        var lower = Lower(oldSidecarName);
        if (lower == Lower($"{oldPrimaryStem}.{ext}")) return $"{targetStem}.{ext}";
        if (lower == Lower($"{oldPrimaryName}.{ext}")) return $"{targetName}.{ext}";
        return null;
    }

    static bool GroupTargetConflicts(string primaryTarget, List<SidecarTransferPlan> plans) =>
        Utils.PathExists(primaryTarget) || plans.Any(p => Utils.PathExists(p.NewPath));

    static string SiblingCandidatePath(string basePath, int index)
    {
        if (index == 0) return basePath;
        var parent = PathUtil.Parent(basePath) ?? "";
        var stem = Utils.FileStem(basePath) ?? "";
        var ext = Utils.GetFileExtension(basePath) ?? "";
        var name = ext.Length == 0 ? $"{stem}({index})" : $"{stem}({index}).{ext}";
        return Path.Combine(parent, name);
    }

    public static (string PrimaryTarget, List<SidecarTransferPlan> Plans) ResolveGroupPrimaryTarget(FileId? fileId, string filePath,
        string newFolderPath, FileConflictPolicy policy)
    {
        var baseTarget = Utils.ResolveFileTransferDestination(filePath, newFolderPath, policy);
        var sources = ResolveTransferSources(fileId, filePath);
        if (policy == FileConflictPolicy.Replace) return (baseTarget, BuildTransferPlanFromSources(filePath, baseTarget, sources));
        for (int i = 0; i < 10_000; i++)
        {
            var target = SiblingCandidatePath(baseTarget, i);
            var plans = BuildTransferPlanFromSources(filePath, target, sources);
            if (!GroupTargetConflicts(target, plans)) return (target, plans);
        }
        throw new PhotoLibraryException($"Failed to resolve unique target path for {filePath}");
    }

    public static void CollectReplacedFileIdsForTargets(FolderId folderId, IEnumerable<string> targets, HashSet<FileId> sourceFileIds,
        List<FileId> replacedFileIds)
    {
        void Push(FileId id)
        {
            if (!sourceFileIds.Contains(id) && !replacedFileIds.Contains(id)) replacedFileIds.Add(id);
        }
        foreach (var target in targets)
        {
            AFile? replaced;
            try { replaced = AFile.Fetch(folderId, target); } catch { continue; }
            if (replaced?.Id is not { } rid) continue;
            Push(rid);
            try
            {
                foreach (var component in AFile.LivePhotoComponentFiles(rid))
                    if (component.Id is { } cid) Push(cid);
            }
            catch { }
        }
    }

    public static void RollbackCopiedTransfers(List<TransferResult> transfers)
    {
        for (int i = transfers.Count - 1; i >= 0; i--)
        {
            try { transfers[i].RollbackCopy(); }
            catch (Exception e) { Log.Error($"Failed to rollback copied sidecar: {e.Message}"); }
        }
    }

    static SidecarRenamePlan? BuildSidecarRenamePlan(string oldPath, string newStem, FileId? fileId)
    {
        var parent = PathUtil.Parent(oldPath);
        var ext = Utils.GetFileExtension(oldPath);
        if (parent is null || ext is null) return null;
        var newName = $"{newStem}.{ext}";
        var newPath = Path.Combine(parent, newName);
        return PathUtil.PathEquals(oldPath, newPath) ? null : new SidecarRenamePlan(oldPath, newPath, newName, fileId);
    }

    static SidecarRenamePlan? BuildAaeRenamePlan(string primaryPath, string parent, string oldPath, string newName, string newStem)
    {
        var oldSidecarName = PathUtil.FileName(oldPath);
        var oldPrimaryName = PathUtil.FileName(primaryPath);
        var oldPrimaryStem = Utils.FileStem(primaryPath);
        var ext = Utils.GetFileExtension(oldPath);
        if (oldSidecarName.Length == 0 || oldPrimaryName.Length == 0 || oldPrimaryStem is null || ext is null) return null;
        var lower = Lower(oldSidecarName);
        string newSidecarName;
        if (lower == Lower($"{oldPrimaryStem}.{ext}")) newSidecarName = $"{newStem}.{ext}";
        else if (lower == Lower($"{oldPrimaryName}.{ext}")) newSidecarName = $"{newName}.{ext}";
        else return null;
        var newPath = Path.Combine(parent, newSidecarName);
        return PathUtil.PathEquals(oldPath, newPath) ? null : new SidecarRenamePlan(oldPath, newPath, newSidecarName, null);
    }

    // ------------------------------------------------------------------------------------
    // Content identifiers (Apple Live Photo pairing)
    // ------------------------------------------------------------------------------------

    /// <summary>Read the XMP area of an image (HEIF XMP can sit beyond the EXIF header).</summary>
    public static List<string> ScanAppleContentIdentifiers(string filePath)
    {
        try
        {
            using var f = File.OpenRead(filePath);
            var buf = new byte[2 * 1024 * 1024];
            int n = f.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
            return AppleContentIdentifiersFromBytes(buf.AsSpan(0, n));
        }
        catch { return []; }
    }

    public static string? AppleContentIdentifierFromBytes(ReadOnlySpan<byte> buf) =>
        AppleContentIdentifiersFromBytes(buf).FirstOrDefault();

    static bool IsTokenChar(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_';

    static IEnumerable<string> Tokens(string text)
    {
        int start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool tokenChar = i < text.Length && IsTokenChar(text[i]);
            if (tokenChar) { if (start < 0) start = i; }
            else if (start >= 0) { yield return text[start..i]; start = -1; }
        }
    }

    public static List<string> AppleContentIdentifiersFromBytes(ReadOnlySpan<byte> buf)
    {
        var text = Encoding.UTF8.GetString(buf);
        var identifiers = new List<string>();
        foreach (var marker in new[] { "com.apple.quicktime.content.identifier", "ContentIdentifier" })
            if (IdentifierAfterMarker(text, marker) is { } id) identifiers.Add(id);

        // Some exported HEIC files keep the identifier in an HEIF metadata item without the XMP
        // property name nearby; callers only accept it when it matches the filename-paired MOV.
        void Add(string identifier)
        {
            if (LooksLikeContentIdentifier(identifier)
                && !identifiers.Any(e => string.Equals(e, identifier, StringComparison.OrdinalIgnoreCase)))
                identifiers.Add(identifier);
        }
        foreach (var token in Tokens(text))
        {
            Add(token);
            // HEIF payloads can prefix the UUID with a byte that decodes as ASCII.
            for (int start = 0; start < Math.Max(token.Length - 35, 0); start++) Add(token.Substring(start, 36));
        }
        return identifiers;
    }

    static string? IdentifierAfterMarker(string text, string marker)
    {
        int idx = text.IndexOf(marker, StringComparison.Ordinal);
        if (idx < 0) return null;
        var area = text[(idx + marker.Length)..];
        // Rust limits by bytes; the value area of interest is ASCII.
        area = TruncateUtf8(area, 256);
        return Tokens(area).FirstOrDefault(LooksLikeContentIdentifier);
    }

    static string TruncateUtf8(string s, int maxBytes)
    {
        int bytes = 0;
        for (int i = 0; i < s.Length; i++)
        {
            int size = char.IsSurrogatePair(s, i) ? 4 : Encoding.UTF8.GetByteCount(s.AsSpan(i, 1));
            if (bytes + size > maxBytes) return s[..i];
            bytes += size;
            if (char.IsSurrogatePair(s, i)) i++;
        }
        return s;
    }

    public static bool LooksLikeContentIdentifier(string value)
    {
        int len = value.Length;
        if (len is < 32 or > 64) return false;
        if (len == 36)
        {
            bool uuid = true;
            for (int i = 0; i < 36 && uuid; i++)
                uuid = i is 8 or 13 or 18 or 23 ? value[i] == '-' : Uri.IsHexDigit(value[i]);
            if (uuid) return true;
        }
        return value.All(ch => Uri.IsHexDigit(ch) || ch is '-' or '_');
    }
}
