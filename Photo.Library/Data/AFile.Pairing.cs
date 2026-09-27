using Photo.Library.Core;

namespace Photo.Library.Data;

public sealed partial class AFile
{
    sealed class Candidate
    {
        public FileId Id;
        public string Name = "";
        public long FileType;
        public string? ContentIdentifier;
        public string? MediaSubtype;
        public FileId? LivePhotoVideoId;
    }

    static string LowerExt(string name) => Utils.AsciiLower(Path.GetExtension(name).TrimStart('.'));

    static string? LowerStem(string name)
    {
        var stem = Utils.FileStem(name);
        return stem is null ? null : Utils.AsciiLower(stem);
    }

    static List<string> VideoMatchStems(string name)
    {
        if (LowerStem(name) is not { } stem) return [];
        var stems = new List<string> { stem };
        if (stem.EndsWith("_hevc", StringComparison.Ordinal) && stem.Length > 5) stems.Add(stem[..^5]);
        return stems;
    }

    static bool IsLivePhotoImage(Candidate c) =>
        c.FileType == 1 && LowerExt(c.Name) is "heic" or "heif" or "hif" or "jpg" or "jpeg";

    static string? ContentIdentifierKey(Candidate c)
    {
        var id = c.ContentIdentifier?.Trim();
        return string.IsNullOrEmpty(id) ? null : Utils.AsciiLower(id);
    }

    static bool HasContentIdentifier(Candidate c) => ContentIdentifierKey(c) is not null;

    static bool IsLivePhotoVideo(Candidate c) =>
        c.FileType == 2 && LowerExt(c.Name) == "mov" && HasContentIdentifier(c);

    static bool HasFilenameVideoCandidate(Candidate c, HashSet<string> videoStems) =>
        IsLivePhotoImage(c) && LowerStem(c.Name) is { } stem && videoStems.Contains(stem);

    public static int PairLivePhotosInFolder(FolderId folderId, HashSet<string> affectedNames, bool refreshMissingIdentifiers)
    {
        if (AFolder.GetById(folderId) is { } folder)
        {
            var album = Album.GetAlbumById(folder.AlbumId);
            if (album.ExcludesPath(folder.Path)) return 0;
            if ((album.FileTypes & 3) != 3) return ClearLivePhotoPairsInFolder(folderId);
        }
        if (affectedNames.Count == 0) return 0;

        // Restrict pairing to the filename stems touched by this sync, including both the
        // normal and _HEVC MOV forms for every affected stem.
        var affectedStems = new HashSet<string>();
        foreach (var name in affectedNames)
        {
            if (LowerStem(name) is not { } stem) continue;
            affectedStems.Add(stem);
            if (stem.EndsWith("_hevc", StringComparison.Ordinal) && stem.Length > 5) affectedStems.Add(stem[..^5]);
        }
        if (affectedStems.Count == 0) return 0;

        var candidateNames = new HashSet<string>();
        foreach (var stem in affectedStems)
        {
            foreach (var ext in new[] { "heic", "heif", "hif", "jpg", "jpeg", "mov" }) candidateNames.Add($"{stem}.{ext}");
            candidateNames.Add($"{stem}_hevc.mov");
        }

        using var conn = Database.Open();
        using (var tx = conn.Tx())
        {
            conn.ExecBatch("""
                CREATE TEMP TABLE IF NOT EXISTS live_photo_candidate_names (
                    name TEXT PRIMARY KEY
                );
                DELETE FROM live_photo_candidate_names;
                """);
            foreach (var name in candidateNames)
                conn.Exec("INSERT OR IGNORE INTO live_photo_candidate_names (name) VALUES (?1)", name);
            tx.Commit();
        }

        var folderPath = conn.QueryRow("SELECT path FROM afolders WHERE id = ?1", r => r.S(0), folderId);

        var candidates = conn.Query($"""
            SELECT a.id, a.name, a.file_type, a.content_identifier,
                    a.media_subtype, a.live_photo_video_id
             FROM afiles a
             JOIN live_photo_candidate_names candidates
               ON a.name = candidates.name COLLATE NOCASE
             WHERE a.folder_id = ?1 AND {AlbumFilterPredicate("a")}
            """, r => new Candidate
        {
            Id = r.Id<FileId>(0),
            Name = r.S(1),
            FileType = r.LN(2) ?? 0,
            ContentIdentifier = r.SN(3),
            MediaSubtype = r.SN(4),
            LivePhotoVideoId = r.IdN<FileId>(5),
        }, folderId);

        var videoStems = new HashSet<string>();
        foreach (var c in candidates)
            if (c.FileType == 2 && LowerExt(c.Name) == "mov")
                foreach (var s in VideoMatchStems(c.Name)) videoStems.Add(s);

        var imageStems = new HashSet<string>();
        foreach (var c in candidates)
            if (IsLivePhotoImage(c) && LowerStem(c.Name) is { } s) imageStems.Add(s);

        var identifierUpdates = new List<(FileId Id, string Identifier)>();
        foreach (var c in candidates.Where(c => c.FileType == 2 && LowerExt(c.Name) == "mov"
                     && VideoMatchStems(c.Name).Any(imageStems.Contains)))
        {
            if (c.ContentIdentifier is null || (refreshMissingIdentifiers && !HasContentIdentifier(c)))
            {
                var path = Path.Combine(folderPath, c.Name);
                string identifier = "";
                try { identifier = Video.GetVideoMetadata(path).ContentIdentifier ?? ""; } catch { }
                identifierUpdates.Add((c.Id, identifier));
                c.ContentIdentifier = identifier;
            }
        }

        var videoIdentifiersByStem = new Dictionary<string, HashSet<string>>();
        foreach (var video in candidates)
        {
            if (!IsLivePhotoVideo(video) || ContentIdentifierKey(video) is not { } identifier) continue;
            foreach (var stem in VideoMatchStems(video.Name))
            {
                if (!videoIdentifiersByStem.TryGetValue(stem, out var set)) videoIdentifiersByStem[stem] = set = [];
                set.Add(identifier);
            }
        }

        foreach (var image in candidates.Where(c => HasFilenameVideoCandidate(c, videoStems)))
        {
            if (LowerStem(image.Name) is not { } stem) continue;
            if (!videoIdentifiersByStem.TryGetValue(stem, out var videoIdentifiers)) continue;
            if (ContentIdentifierKey(image) is { } existing && videoIdentifiers.Contains(existing)) continue;

            var path = Path.Combine(folderPath, image.Name);
            var identifier = AppleSidecar.ScanAppleContentIdentifiers(path)
                .Select(Utils.AsciiLower)
                .FirstOrDefault(videoIdentifiers.Contains) ?? "";
            if (image.ContentIdentifier != identifier)
            {
                identifierUpdates.Add((image.Id, identifier));
                image.ContentIdentifier = identifier;
            }
        }

        // Build filename candidates first. Content Identifier only confirms a candidate pair;
        // it must never select a MOV from another filename.
        var videosByStem = new Dictionary<string, List<int>>();
        for (int i = 0; i < candidates.Count; i++)
        {
            if (!IsLivePhotoVideo(candidates[i])) continue;
            foreach (var stem in VideoMatchStems(candidates[i].Name))
            {
                if (!videosByStem.TryGetValue(stem, out var list)) videosByStem[stem] = list = [];
                list.Add(i);
            }
        }

        // A copied Live Photo keeps its Content Identifier. Consume each MOV once so copied
        // filename pairs remain independent resources.
        var desiredPairs = new Dictionary<FileId, FileId>();
        var usedVideoIds = new HashSet<FileId>();
        foreach (var image in candidates.Where(c => HasFilenameVideoCandidate(c, videoStems) && HasContentIdentifier(c)))
        {
            if (LowerStem(image.Name) is not { } imageStem) continue;
            if (ContentIdentifierKey(image) is not { } imageIdentifier) continue;
            if (!videosByStem.TryGetValue(imageStem, out var indices)) continue;
            var match = indices.Select(i => candidates[i])
                .Where(v => !usedVideoIds.Contains(v.Id) && ContentIdentifierKey(v) == imageIdentifier)
                .OrderBy(v => LowerStem(v.Name) != imageStem)
                .ThenBy(v => v.Id)
                .FirstOrDefault();
            if (match is not null)
            {
                usedVideoIds.Add(match.Id);
                desiredPairs[image.Id] = match.Id;
            }
        }

        var changed = new List<(FileId ImageId, FileId? VideoId)>();
        foreach (var c in candidates.Where(IsLivePhotoImage))
        {
            FileId? desired = desiredPairs.TryGetValue(c.Id, out var v) ? v : null;
            bool isCurrent = desired is { } videoId
                ? c.LivePhotoVideoId == videoId && c.MediaSubtype == "live_photo"
                : c.LivePhotoVideoId is null && c.MediaSubtype != "live_photo";
            if (!isCurrent) changed.Add((c.Id, desired));
        }

        if (changed.Count == 0 && identifierUpdates.Count == 0) return 0;

        using (var tx = conn.Tx())
        {
            foreach (var (fileId, identifier) in identifierUpdates)
                conn.Exec("UPDATE afiles SET content_identifier = ?1 WHERE id = ?2", identifier, fileId);
            foreach (var (imageId, videoId) in changed)
            {
                if (videoId is { } vid)
                    conn.Exec("""
                        UPDATE afiles
                        SET media_subtype = 'live_photo', live_photo_video_id = ?1
                        WHERE id = ?2
                        """, vid, imageId);
                else
                    conn.Exec("""
                        UPDATE afiles
                        SET media_subtype = NULL, live_photo_video_id = NULL
                        WHERE id = ?1
                        """, imageId);
            }
            tx.Commit();
        }
        return changed.Count;
    }

    /// <summary>
    /// Whether a folder has a MOV candidate and any existing Live Photo associations, so a
    /// full album scan can skip pairing for ordinary folders.
    /// </summary>
    public static (bool HasMov, bool HasLivePhotos) LivePhotoFolderState(FolderId folderId)
    {
        using var conn = Database.Open();
        return conn.QueryRow("""
            SELECT
                EXISTS(
                    SELECT 1 FROM afiles
                    WHERE folder_id = ?1
                      AND name LIKE '%.mov' COLLATE NOCASE
                ),
                EXISTS(
                    SELECT 1 FROM afiles
                    WHERE folder_id = ?1
                      AND media_subtype = 'live_photo'
                )
            """, r => (r.B(0), r.B(1)), folderId);
    }

    /// <summary>Removes stale image-to-video associations after a companion MOV disappeared.</summary>
    public static int ClearLivePhotoPairsInFolder(FolderId folderId)
    {
        using var conn = Database.Open();
        return conn.Exec("""
            UPDATE afiles
            SET media_subtype = NULL, live_photo_video_id = NULL
            WHERE folder_id = ?1 AND media_subtype = 'live_photo'
            """, folderId);
    }

    public static List<AFile> LivePhotoComponentFiles(FileId fileId)
    {
        var file = GetFileInfo(fileId);
        if (file?.LivePhotoVideoId is not { } videoId) return [];
        return GetFilesByIds([videoId]);
    }

    public static int PairRawJpegInFolder(FolderId folderId)
    {
        if (AFolder.GetById(folderId) is { } folder)
        {
            var album = Album.GetAlbumById(folder.AlbumId);
            if (album.ExcludesPath(folder.Path)) return 0;
            if ((album.FileTypes & 5) != 5) return ClearRawJpegPairsInFolder(folderId);
        }

        static string? Stem(string name) => Utils.FileStem(name) is { } s ? Utils.AsciiLower(s) : null;
        static string Ext(string name) => Utils.AsciiLower(Path.GetExtension(name).TrimStart('.'));
        static bool IsRaw(string name) => Formats.RawImgs.Contains(Ext(name));

        var files = GetFilesByFolderId(folderId);
        var companions = new Dictionary<string, List<FileId>>();
        var raws = new Dictionary<string, int>();
        foreach (var f in files)
        {
            if (!f.AlbumVisible) continue;
            if (Ext(f.Name) is "jpg" or "jpeg" or "heic" or "heif" or "hif" && f.Id is { } id && Stem(f.Name) is { } s)
            {
                if (!companions.TryGetValue(s, out var list)) companions[s] = list = [];
                list.Add(id);
            }
            if (IsRaw(f.Name) && Stem(f.Name) is { } rs) raws[rs] = raws.GetValueOrDefault(rs) + 1;
        }

        var updates = new List<(FileId Id, FileId? Companion)>();
        foreach (var f in files)
        {
            if (!IsRaw(f.Name)) continue;
            if (f.Id is not { } id || Stem(f.Name) is not { } stem) continue;
            var candidates = companions.GetValueOrDefault(stem) ?? [];
            FileId? desired = f.AlbumVisible && raws.GetValueOrDefault(stem) == 1 && candidates.Count == 1 ? candidates[0] : null;
            FileId? current = f.MediaSubtype == "raw_jpeg_pair" ? f.LivePhotoVideoId : null;
            if (desired != current) updates.Add((id, desired));
        }
        if (updates.Count == 0) return 0;

        using var conn = Database.Open();
        using var tx = conn.Tx();
        foreach (var (id, companion) in updates)
        {
            if (companion is { } c)
                conn.Exec("UPDATE afiles SET media_subtype = 'raw_jpeg_pair', live_photo_video_id = ?1 WHERE id = ?2", c, id);
            else
                conn.Exec("UPDATE afiles SET media_subtype = NULL, live_photo_video_id = NULL WHERE id = ?1 AND media_subtype = 'raw_jpeg_pair'", id);
        }
        tx.Commit();
        return updates.Count;
    }

    public static int ClearRawJpegPairsInFolder(FolderId folderId)
    {
        using var conn = Database.Open();
        return conn.Exec("""
            UPDATE afiles
            SET media_subtype = NULL, live_photo_video_id = NULL
            WHERE folder_id = ?1 AND media_subtype = 'raw_jpeg_pair'
            """, folderId);
    }

    public static int ClearRawJpegPairsInAlbum(AlbumId albumId)
    {
        using var conn = Database.Open();
        return conn.Exec("""
            UPDATE afiles
            SET media_subtype = NULL, live_photo_video_id = NULL
            WHERE media_subtype = 'raw_jpeg_pair'
              AND folder_id IN (SELECT id FROM afolders WHERE album_id = ?1)
            """, albumId);
    }
}
