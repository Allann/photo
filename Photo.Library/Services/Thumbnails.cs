namespace Photo.Library.Services;

[CamelCase]
public sealed class ThumbRequest
{
    public FileId FileId { get; set; }
    public string? FilePath { get; set; }
    public long? FileType { get; set; }
    public int? Orientation { get; set; }
    public AlbumId? AlbumId { get; set; }
}

/// <summary>
/// Cached thumbnail lookup. A missing or stale thumbnail returns null and schedules background
/// generation; a "thumbnail_ready" event announces when it lands.
/// </summary>
public static class Thumbnails
{
    static T Wrap<T>(string context, Func<T> f)
    {
        try { return f(); }
        catch (Exception e) { throw new PhotoLibraryException($"{context}: {e.Message}"); }
    }

    public static AThumb? Get(FileId fileId, string filePath, long fileType, int orientation, int thumbnailSize,
        bool preferEmbeddedRaw, bool forceRegenerate, int? seekPercent = null)
    {
        var thumb = Wrap("Error while getting thumbnail",
            () => AThumb.GetThumbIfAvailable(fileId, filePath, thumbnailSize, orientation, preferEmbeddedRaw, forceRegenerate));
        if (thumb is not null) return thumb;
        var albumId = Wrap("Error while getting file info for thumbnail", () => AFile.GetFileInfo(fileId))?.AlbumId;
        AThumb.ScheduleBackgroundGenerationForLibrary(fileId, filePath, fileType, orientation, thumbnailSize, preferEmbeddedRaw,
            albumId, forceRegenerate, seekPercent);
        return null;
    }

    public static AThumb? GetById(FileId fileId, int thumbnailSize, bool preferEmbeddedRaw, bool forceRegenerate)
    {
        var file = Wrap("Error while getting file info for thumbnail", () => AFile.GetFileInfo(fileId));
        if (file?.FilePath is not { } filePath) return null;
        int orientation = (int)(file.EOrientation ?? 1);
        var thumb = Wrap("Error while getting thumbnail",
            () => AThumb.GetThumbIfAvailable(fileId, filePath, thumbnailSize, orientation, preferEmbeddedRaw, forceRegenerate));
        if (thumb is not null) return thumb;
        AThumb.ScheduleBackgroundGenerationForLibrary(fileId, filePath, file.FileType ?? 0, orientation, thumbnailSize,
            preferEmbeddedRaw, file.AlbumId, forceRegenerate, null);
        return null;
    }

    /// <summary>Batch lookup; the result is index-aligned with <paramref name="requests"/>.</summary>
    public static List<AThumb?> GetMany(IReadOnlyList<ThumbRequest> requests, int thumbnailSize, bool preferEmbeddedRaw,
        bool forceRegenerate, bool trustCached)
    {
        var ids = requests.Select(r => r.FileId).ToList();
        var fetched = forceRegenerate ? [] : Wrap("Error while fetching thumbnails", () => AThumb.FetchMany(ids));
        var thumbs = new List<AThumb?>(requests.Count);
        foreach (var r in requests)
        {
            var filePath = r.FilePath;
            long fileType = r.FileType ?? 0;
            int orientation = r.Orientation ?? 1;
            var albumId = r.AlbumId;
            if (filePath is null || r.FileType is null || r.Orientation is null || albumId is null)
            {
                if (Wrap("Error while getting file info for thumbnail", () => AFile.GetFileInfo(r.FileId)) is { } file)
                {
                    filePath ??= file.FilePath;
                    if (r.FileType is null) fileType = file.FileType ?? 0;
                    if (r.Orientation is null) orientation = (int)(file.EOrientation ?? 1);
                    albumId ??= file.AlbumId;
                }
            }
            if (filePath is null) { thumbs.Add(null); continue; }
            if (fetched.Remove(r.FileId, out var fetchedThumb)
                && Wrap("Error while getting thumbnail", () => AThumb.ResolveFetchedThumbIfAvailable(fetchedThumb, filePath,
                    thumbnailSize, orientation, preferEmbeddedRaw, forceRegenerate, trustCached)) is { } resolved)
            {
                thumbs.Add(resolved);
                continue;
            }
            AThumb.ScheduleBackgroundGenerationForLibrary(r.FileId, filePath, fileType, orientation, thumbnailSize,
                preferEmbeddedRaw, albumId, forceRegenerate, null);
            thumbs.Add(null);
        }
        return thumbs;
    }
}
