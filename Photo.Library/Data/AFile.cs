using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

/// <summary>An indexed media file. JSON names are snake_case like the original struct.</summary>
public sealed partial class AFile
{
    public FileId? Id { get; set; }
    public FolderId FolderId { get; set; }

    // file basic info
    public string Name { get; set; } = "";
    /// <summary>Natural sort key (historically a pinyin column).</summary>
    public string? NamePinyin { get; set; }
    public long Size { get; set; }
    /// <summary>0: all, 1: image, 2: video, 3: RAW.</summary>
    public long? FileType { get; set; }
    public string? FormatLabel { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public long? Inode { get; set; }
    public DateTimeOffset? TakenDate { get; set; }

    // image/video
    public long? Width { get; set; }
    public long? Height { get; set; }
    public TimeSpan? Duration { get; set; }

    // extra info
    public bool? IsFavorite { get; set; }
    public int? Rating { get; set; }
    /// <summary>0: unreviewed, 1: pick, 2: reject.</summary>
    public int? CullingFlag { get; set; }
    public int? Rotate { get; set; }
    public string? Comments { get; set; }
    public bool? HasTags { get; set; }
    /// <summary>0: unprocessed, 1: has faces, 2: no faces.</summary>
    public int? HasFaces { get; set; }

    // exif info
    public string? EMake { get; set; }
    public string? EModel { get; set; }
    public string? EDateTime { get; set; }
    public string? ESoftware { get; set; }
    public string? EArtist { get; set; }
    public string? ECopyright { get; set; }
    public string? EDescription { get; set; }
    public string? ELensMake { get; set; }
    public string? ELensModel { get; set; }
    public string? EExposureBias { get; set; }
    public string? EExposureTime { get; set; }
    public string? EFNumber { get; set; }
    public string? EFocalLength { get; set; }
    public string? EIsoSpeed { get; set; }
    public string? EFlash { get; set; }
    public long? EOrientation { get; set; }

    // gps info
    public GeoPoint? GpsLocation { get; set; }
    /// <summary>Metres above sea level; recorded independently of the position.</summary>
    public double? GpsAltitude { get; set; }

    // geo info (from geonames)
    public string? GeoName { get; set; }
    public string? GeoAdmin1 { get; set; }
    public string? GeoAdmin2 { get; set; }
    public string? GeoCc { get; set; }

    // output only
    public string? FilePath { get; set; }
    public AlbumId? AlbumId { get; set; }
    public string? AlbumName { get; set; }
    public bool? HasThumbnail { get; set; }
    public bool? HasCollections { get; set; }
    public bool? HasEmbedding { get; set; }
    public ScanStamp? LastScanTime { get; set; }
    public string? ContentIdentifier { get; set; }
    /// <summary>live_photo, motion_photo, raw_jpeg_pair, ...</summary>
    public string? MediaSubtype { get; set; }
    public FileId? LivePhotoVideoId { get; set; }
    public string? LivePhotoVideoPath { get; set; }
    /// <summary>Output-only: visibility under this album's filters.</summary>
    public bool AlbumVisible { get; set; } = true;
    /// <summary>Byte offset of embedded MP4 (Android Motion Photo).</summary>
    public long? MotionPhotoOffset { get; set; }

    // ------------------------------------------------------------------------------------
    // Shared SQL fragments
    // ------------------------------------------------------------------------------------

    internal static string InaccessibleAlbumFilter(string folderAlias)
    {
        var ids = Utils.InaccessibleAlbumIds();
        return ids.Count == 0 ? "" : $" AND {folderAlias}.album_id NOT IN ({string.Join(",", ids)})";
    }

    /// <summary>
    /// Exclude files whose folder path is the excluded folder itself or one of its children.
    /// The caller passes the alias of the file's joined afolders row.
    /// </summary>
    internal static string SearchExclusionCondition(string folderAlias)
    {
        var sep = PathUtil.SepStr.Replace("'", "''");
        return $"""
            (CASE
                WHEN NOT EXISTS (
                    SELECT 1 FROM afolders
                    WHERE is_excluded_from_search = 1
                )
                THEN 1
                ELSE NOT EXISTS (
                    SELECT 1 FROM afolders xf
                    WHERE xf.is_excluded_from_search = 1
                    AND xf.album_id = {folderAlias}.album_id
                    AND (
                        {folderAlias}.path = xf.path
                        OR instr({folderAlias}.path, xf.path || '{sep}') = 1
                    )
                )
            END)
            """;
    }

    internal static string LivePhotoCompanionExclusionCondition() =>
        $"""
        a.id NOT IN (SELECT primary_file.live_photo_video_id FROM afiles primary_file
            WHERE primary_file.live_photo_video_id IS NOT NULL AND {AlbumScanPredicate("primary_file")})
        """;

    const string CountQuery = """
        SELECT COUNT(*), SUM(a.size)
            FROM afiles a
            LEFT JOIN afolders b ON a.folder_id = b.id
            LEFT JOIN albums c ON b.album_id = c.id
        """;

    static string BaseQuery() => $"""
        SELECT a.id, a.folder_id,
            a.name, a.name_pinyin, a.size, a.file_type, a.format_label, a.created_at, a.modified_at, a.inode,
            a.taken_date,
            a.width, a.height, a.duration,
            a.is_favorite, a.rating, a.culling_flag, a.rotate, a.comments, a.has_tags,
            a.e_make, a.e_model, a.e_date_time, a.e_software, a.e_artist, a.e_copyright, a.e_description, a.e_lens_make, a.e_lens_model, a.e_exposure_bias, a.e_exposure_time, a.e_f_number, a.e_focal_length, a.e_iso_speed, a.e_flash, a.e_orientation,
            a.gps_latitude, a.gps_longitude, a.gps_altitude, a.geo_name, a.geo_admin1, a.geo_admin2, a.geo_cc,
            b.path,
            c.id AS album_id, c.name AS album_name,
            (SELECT 1 FROM athumbs t WHERE t.file_id = a.id LIMIT 1) AS has_thumbnail,
            (SELECT 1 FROM acollections_files cf WHERE cf.file_id = a.id LIMIT 1) AS has_collections,
            CASE WHEN a.embeds IS NOT NULL THEN 1 ELSE 0 END AS has_embedding,
            a.has_faces,
            a.last_scan_time,
            a.content_identifier,
            a.media_subtype,
            a.live_photo_video_id,
            CASE
                WHEN lpv.id IS NOT NULL AND lpf.path IS NOT NULL
                THEN lpf.path || '/' || lpv.name
                ELSE NULL
            END AS live_photo_video_path,
            a.motion_photo_offset,
            {AlbumJoinedFilterPredicate("a", "b", "c")} AS album_visible
        FROM afiles a
        LEFT JOIN afolders b ON a.folder_id = b.id
        LEFT JOIN albums c ON b.album_id = c.id
        LEFT JOIN afiles lpv ON a.live_photo_video_id = lpv.id
        LEFT JOIN afolders lpf ON lpv.folder_id = lpf.id
        """;

    static readonly Lazy<string> BaseQueryCached = new(BaseQuery);

    static AFile FromRow(SqliteDataReader r) => new()
    {
        Id = r.Id<FileId>(0),
        FolderId = r.Id<FolderId>(1),
        Name = r.S(2),
        NamePinyin = r.SN(3),
        Size = r.L(4),
        FileType = r.LN(5),
        FormatLabel = r.SN(6),
        CreatedAt = r.TimeN(7),
        ModifiedAt = r.TimeN(8),
        Inode = r.LN(9),
        TakenDate = r.TimeN(10),
        Width = r.LN(11),
        Height = r.LN(12),
        Duration = r.DurationN(13),
        IsFavorite = r.BN(14),
        Rating = r.IN(15),
        CullingFlag = r.IN(16),
        Rotate = r.IN(17),
        Comments = r.SN(18),
        HasTags = r.BN(19),
        EMake = r.SN(20),
        EModel = r.SN(21),
        EDateTime = r.SN(22),
        ESoftware = r.SN(23),
        EArtist = r.SN(24),
        ECopyright = r.SN(25),
        EDescription = r.SN(26),
        ELensMake = r.SN(27),
        ELensModel = r.SN(28),
        EExposureBias = r.SN(29),
        EExposureTime = r.SN(30),
        EFNumber = r.SN(31),
        EFocalLength = r.SN(32),
        EIsoSpeed = r.SN(33),
        EFlash = r.SN(34),
        EOrientation = r.LN(35),
        GpsLocation = GeoPoint.TryCreate(r.DN(36), r.DN(37)),
        GpsAltitude = r.DN(38),
        GeoName = r.SN(39),
        GeoAdmin1 = r.SN(40),
        GeoAdmin2 = r.SN(41),
        GeoCc = r.SN(42),
        FilePath = Utils.GetFilePath(r.S(43), r.S(2)),
        AlbumId = r.IdN<AlbumId>(44),
        AlbumName = r.SN(45),
        HasThumbnail = r.LN(46) is { } t ? t == 1 : null,
        HasCollections = r.LN(47) is { } c ? c == 1 : null,
        HasEmbedding = r.LN(48) is { } e ? e == 1 : null,
        HasFaces = r.IN(49),
        LastScanTime = r.ScanN(50),
        ContentIdentifier = r.SN(51),
        MediaSubtype = r.SN(52),
        LivePhotoVideoId = r.IdN<FileId>(53),
        LivePhotoVideoPath = r.SN(54),
        MotionPhotoOffset = r.LN(55),
        AlbumVisible = r.B(56),
    };

    static (long Count, long Sum) QueryCountAndSum(string sql, IReadOnlyList<object?> args)
    {
        using var conn = Database.Open();
        return conn.QueryRow(sql, r => (r.L(0), r.LN(1) ?? 0), args.ToArray());
    }

    static List<AFile> QueryFiles(string sql, IReadOnlyList<object?> args)
    {
        using var conn = Database.Open();
        return conn.Query(sql, FromRow, args.ToArray());
    }

    static List<FileId> QueryFileIds(string sql, IReadOnlyList<object?> args)
    {
        using var conn = Database.Open();
        return conn.Query(sql, r => r.Id<FileId>(0), args.ToArray());
    }

    static string AppendCondition(string whereClause, string condition) =>
        string.IsNullOrWhiteSpace(whereClause) ? $" WHERE {condition}" : $"{whereClause} AND {condition}";

    // ------------------------------------------------------------------------------------
    // Album scope predicates (file types, small-image filter, excluded first-level folders)
    // ------------------------------------------------------------------------------------

    internal static string? FileTypeCondition(long mask) => BuildFileTypeCondition(mask);

    static string? BuildFileTypeCondition(long mask)
    {
        if (mask <= 0) return null;
        var conditions = new List<string>();
        if ((mask & 1) == 1) conditions.Add("a.file_type = 1");
        if ((mask & 2) == 2) conditions.Add("a.file_type = 2");
        if ((mask & 4) == 4) conditions.Add("a.file_type = 3");
        return conditions.Count is 0 or 3 ? null : $"({string.Join(" OR ", conditions)})";
    }

    /// <summary>
    /// The scan and all query surfaces share the same exclusion rules. Retained excluded rows
    /// are protected from sweep so restoring a rule restores metadata.
    /// </summary>
    internal static string AlbumScanPredicate(string alias) => AlbumQueryPredicate(alias);

    static string AlbumMediaPredicate(string file, string album) => $"""
        (({album}.file_types & CASE {file}.file_type WHEN 1 THEN 1 WHEN 2 THEN 2 WHEN 3 THEN 4 ELSE 0 END) != 0
            AND ({file}.file_type = 2 OR IFNULL({file}.width, 0) <= 0 OR IFNULL({file}.height, 0) <= 0
                OR {file}.width >= COALESCE({album}.small_image_filter, 0)
                OR {file}.height >= COALESCE({album}.small_image_filter, 0)))
        """;

    static string AlbumFolderExcludedPredicate(string folder, string album) => $"""
        EXISTS (SELECT 1 FROM json_each({album}.excluded_folders) excluded
            WHERE replace({folder}.path, char(92), '/') = rtrim(replace({album}.path, char(92), '/'), '/') || '/' || excluded.value
            OR substr(replace({folder}.path, char(92), '/'), 1,
                length(rtrim(replace({album}.path, char(92), '/'), '/') || '/' || excluded.value || '/'))
                = rtrim(replace({album}.path, char(92), '/'), '/') || '/' || excluded.value || '/')
        """;

    /// <summary>Reuse the base query's existing joins for output visibility.</summary>
    internal static string AlbumJoinedFilterPredicate(string file, string folder, string album) =>
        $"({album}.id IS NOT NULL AND {AlbumMediaPredicate(file, album)} AND NOT ({AlbumFolderExcludedPredicate(folder, album)}))";

    /// <summary>Single-folder queries should not materialize exclusions across the library.</summary>
    internal static string AlbumFilterPredicate(string alias) => $"""
        EXISTS (SELECT 1 FROM afolders scope_folder JOIN albums scope_album
            ON scope_album.id = scope_folder.album_id WHERE scope_folder.id = {alias}.folder_id AND {AlbumJoinedFilterPredicate(alias, "scope_folder", "scope_album")})
        """;

    /// <summary>Materialize excluded folder IDs once per bulk query, not per file.</summary>
    internal static string AlbumQueryPredicate(string alias) => $"""
        (EXISTS (SELECT 1 FROM afolders scope_folder JOIN albums scope_album
            ON scope_album.id = scope_folder.album_id WHERE scope_folder.id = {alias}.folder_id AND {AlbumMediaPredicate(alias, "scope_album")})
            AND {alias}.folder_id NOT IN (
                SELECT excluded_folder.id FROM afolders excluded_folder JOIN albums excluded_album
                ON excluded_album.id = excluded_folder.album_id
                WHERE excluded_album.excluded_folders != '[]' AND {AlbumFolderExcludedPredicate("excluded_folder", "excluded_album")}))
        """;

    public static bool IsAlbumVisible(FileId fileId)
    {
        using var conn = Database.Open();
        return IsAlbumVisibleOn(conn, fileId);
    }

    internal static bool IsAlbumVisibleOn(SqliteConnection conn, FileId fileId) =>
        conn.QueryRow($"""
            SELECT EXISTS (SELECT 1 FROM afiles a
            JOIN afolders b ON b.id=a.folder_id JOIN albums c ON c.id=b.album_id
            WHERE a.id=?1 AND {AlbumJoinedFilterPredicate("a", "b", "c")})
            """, r => r.B(0), fileId);

    static void AppendAlbumFilter(List<string> conditions) => conditions.Add(AlbumQueryPredicate("a"));

    internal static string AlbumFilterSql(string alias) => $" AND {AlbumQueryPredicate(alias)}";

    // ------------------------------------------------------------------------------------
    // Visible counts
    // ------------------------------------------------------------------------------------

    public static LibraryVisibleCounts GetLibraryVisibleCounts()
    {
        using var conn = Database.Open();
        var today = DateTime.Now.ToString("MM-dd");
        var query = $"SELECT COUNT(*), COALESCE(SUM(a.is_favorite=1),0), COALESCE(SUM(strftime('%m-%d',a.taken_date,'unixepoch','localtime')=?1),0), COALESCE(SUM(a.rating>0),0), COALESCE(SUM(a.rating=0),0), COALESCE(SUM(a.rating=1),0), COALESCE(SUM(a.rating=2),0), COALESCE(SUM(a.rating=3),0), COALESCE(SUM(a.rating=4),0), COALESCE(SUM(a.rating=5),0), COALESCE(SUM(a.culling_flag=1),0), COALESCE(SUM(a.culling_flag=2),0), COALESCE(SUM(a.culling_flag=0),0) FROM afiles a JOIN afolders b ON b.id=a.folder_id WHERE {SearchExclusionCondition("b")} AND {LivePhotoCompanionExclusionCondition()}{AlbumFilterSql("a")}{InaccessibleAlbumFilter("b")}";
        return conn.QueryRow(query, r => new LibraryVisibleCounts
        {
            All = r.L(0), Favorite = r.L(1), Today = r.L(2), Rated = r.L(3), Unrated = r.L(4),
            Rating1 = r.L(5), Rating2 = r.L(6), Rating3 = r.L(7), Rating4 = r.L(8), Rating5 = r.L(9),
            Pick = r.L(10), Reject = r.L(11), Unreviewed = r.L(12),
        }, today);
    }

    /// <summary>Visible files per subject (Library › Subjects), with the same visibility rules as <see cref="GetLibraryVisibleCounts"/>.</summary>
    public static Dictionary<string, long> GetSubjectCounts()
    {
        using var conn = Database.Open();
        var query = $"SELECT s.subject, COUNT(*) FROM afile_subjects s JOIN afiles a ON a.id = s.file_id JOIN afolders b ON b.id = a.folder_id WHERE {SearchExclusionCondition("b")} AND {LivePhotoCompanionExclusionCondition()}{AlbumFilterSql("a")}{InaccessibleAlbumFilter("b")} GROUP BY s.subject";
        return conn.Query(query, r => (r.S(0), r.L(1))).ToDictionary(x => x.Item1, x => x.Item2);
    }

    // ------------------------------------------------------------------------------------
    // Insert / update / delete
    // ------------------------------------------------------------------------------------

    int Insert()
    {
        using var conn = Database.Open();
        return conn.Exec("""
            INSERT INTO afiles (
                folder_id,
                name, name_pinyin, size, file_type, format_label, created_at, modified_at, inode,
                taken_date,
                width, height, duration,
                is_favorite, rating, rotate, comments, has_tags,
                e_make, e_model, e_date_time, e_software, e_artist, e_copyright, e_description, e_lens_make, e_lens_model, e_exposure_bias, e_exposure_time, e_f_number, e_focal_length, e_iso_speed, e_flash, e_orientation,
                gps_latitude, gps_longitude, gps_altitude, geo_name, geo_admin1, geo_admin2, geo_cc,
                last_scan_time, content_identifier, media_subtype, motion_photo_offset
            )
            VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14, ?15, ?16, ?17, ?18, ?19, ?20, ?21, ?22, ?23, ?24, ?25, ?26, ?27, ?28, ?29, ?30, ?31, ?32, ?33, ?34, ?35, ?36, ?37, ?38, ?39, ?40, ?41, ?42, ?43, ?44, ?45)
            ON CONFLICT(folder_id, name) DO NOTHING
            """,
            FolderId,
            Name, NamePinyin, Size, FileType, FormatLabel, CreatedAt, ModifiedAt, Inode,
            TakenDate,
            Width, Height, Duration,
            IsFavorite, Rating, Rotate, Comments, HasTags,
            EMake, EModel, EDateTime, ESoftware, EArtist, ECopyright, EDescription, ELensMake, ELensModel,
            EExposureBias, EExposureTime, EFNumber, EFocalLength, EIsoSpeed, EFlash, EOrientation,
            GpsLocation?.Latitude, GpsLocation?.Longitude, GpsAltitude, GeoName, GeoAdmin1, GeoAdmin2, GeoCc,
            LastScanTime ?? ScanStamp.Never, ContentIdentifier, MediaSubtype, MotionPhotoOffset);
    }

    public static int Update(FileId fileId, AFile f)
    {
        using var conn = Database.Open();
        return conn.Exec("""
            UPDATE afiles SET
                name = ?1, name_pinyin = ?2, size = ?3, file_type = ?4, format_label = ?5, created_at = ?6, modified_at = ?7, inode = ?8,
                taken_date = ?9,
                width = ?10, height = ?11, duration = ?12,
                rating = ?13,
                e_make = ?14, e_model = ?15, e_date_time = ?16, e_software = ?17, e_artist = ?18, e_copyright = ?19, e_description = ?20, e_lens_make = ?21, e_lens_model = ?22, e_exposure_bias = ?23, e_exposure_time = ?24, e_f_number = ?25, e_focal_length = ?26, e_iso_speed = ?27, e_flash = ?28, e_orientation = ?29,
                gps_latitude = ?30, gps_longitude = ?31, gps_altitude = ?32, geo_name = ?33, geo_admin1 = ?34, geo_admin2 = ?35, geo_cc = ?36,
                last_scan_time = ?37, content_identifier = ?38, media_subtype = ?39, motion_photo_offset = ?40
            WHERE id = ?41
            """,
            f.Name, f.NamePinyin, f.Size, f.FileType, f.FormatLabel, f.CreatedAt, f.ModifiedAt, f.Inode,
            f.TakenDate,
            f.Width, f.Height, f.Duration,
            f.Rating,
            f.EMake, f.EModel, f.EDateTime, f.ESoftware, f.EArtist, f.ECopyright, f.EDescription, f.ELensMake, f.ELensModel,
            f.EExposureBias, f.EExposureTime, f.EFNumber, f.EFocalLength, f.EIsoSpeed, f.EFlash, f.EOrientation,
            f.GpsLocation?.Latitude, f.GpsLocation?.Longitude, f.GpsAltitude, f.GeoName, f.GeoAdmin1, f.GeoAdmin2, f.GeoCc,
            f.LastScanTime ?? ScanStamp.Never, f.ContentIdentifier, f.MediaSubtype, f.MotionPhotoOffset,
            fileId);
    }

    public static int Delete(FileId id)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        conn.Exec("DELETE FROM athumbs WHERE file_id = ?1", id);
        int result = conn.Exec("DELETE FROM afiles WHERE id = ?1", id);
        tx.Commit();
        return result;
    }

    public static int BatchDelete(IReadOnlyList<FileId> ids)
    {
        if (ids.Count == 0) return 0;
        using var conn = Database.Open();
        using var tx = conn.Tx();
        int deleted = 0;
        foreach (var id in ids)
        {
            conn.Exec("DELETE FROM athumbs WHERE file_id = ?1", id);
            deleted += conn.Exec("DELETE FROM afiles WHERE id = ?1", id);
        }
        tx.Commit();
        return deleted;
    }

    public static int UpdateMovedFileGroup(FileId fileId, IReadOnlyList<FileId> componentFileIds,
        IReadOnlyList<FileId> replacedFileIds, FolderId newFolderId)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        foreach (var replaced in replacedFileIds)
        {
            conn.Exec("DELETE FROM athumbs WHERE file_id = ?1", replaced);
            conn.Exec("DELETE FROM afiles WHERE id = ?1", replaced);
        }
        int updated = conn.Exec("UPDATE afiles SET folder_id = ?1 WHERE id = ?2", newFolderId, fileId);
        foreach (var component in componentFileIds)
            updated += conn.Exec("UPDATE afiles SET folder_id = ?1 WHERE id = ?2", newFolderId, component);
        tx.Commit();
        return updated;
    }

    /// <summary>Fetch a file row by folder id and file name.</summary>
    public static AFile? Fetch(FolderId folderId, string filePath)
    {
        using var conn = Database.Open();
        return FetchWithConn(conn, folderId, filePath);
    }

    public static AFile? FetchWithConn(SqliteConnection conn, FolderId folderId, string filePath) =>
        conn.QueryRowOpt($"{BaseQueryCached.Value} WHERE a.folder_id = ?1 AND a.name = ?2", FromRow,
            folderId, Utils.GetFileName(filePath));

    /// <summary>
    /// Insert a file into db if not exists. Status: 0 - existing, 1 - new, 2 - updated.
    /// </summary>
    public static (AFile File, int Status) AddToDb(FolderId folderId, string filePath, long fileType, ScanStamp lastScanTime) =>
        AddToDbWithRawInfo(folderId, filePath, fileType, lastScanTime, null);

    public static (AFile File, int Status) AddToDbWithRawInfo(FolderId folderId, string filePath, long fileType,
        ScanStamp lastScanTime, RawInfo? rawInfo)
    {
        var existing = Fetch(folderId, filePath);
        if (existing is { } file)
        {
            var info = FileInfoData.Create(filePath);
            bool modified = file.ModifiedAt != info.Modified;
            bool missingThumb = !(file.HasThumbnail ?? false);
            bool needsTiffDimensionRefresh = LibRaw.IsTiffPath(filePath)
                && (file.EOrientation ?? 1) > 4
                && ImageUtil.TryGetImageDimensions(filePath, out var w, out var h)
                && (file.Width != w || file.Height != h);
            // JPEGs indexed before Motion Photo support have no detection marker.
            bool needsMotionPhotoDetection = fileType == 1 && ImageUtil.IsJpegPath(filePath)
                && file.MotionPhotoOffset is null;

            if (needsMotionPhotoDetection && !modified && !missingThumb && !needsTiffDimensionRefresh)
            {
                RefreshMotionPhotoDetection(file, filePath, lastScanTime);
                return (file, 2);
            }

            if (modified || missingThumb || needsTiffDimensionRefresh)
            {
                if (file.Id is not { } fileId)
                    throw new PhotoLibraryException($"Existing DB record is missing file id, skipping '{filePath}'");
                var updated = UpdateFileInfo(fileId, filePath, lastScanTime);
                if (updated is not null)
                {
                    if (modified || missingThumb)
                    {
                        try { AThumb.Delete(fileId); } catch { }
                        if (modified)
                        {
                            try
                            {
                                using var conn = Database.Open();
                                conn.Exec("UPDATE afiles SET embeds = NULL WHERE id = ?1", fileId);
                            }
                            catch { }
                            updated.HasEmbedding = false;
                        }
                    }
                    return (updated, 2);
                }
            }
            else if (file.Id is { } fileId)
            {
                // Not modified and thumb exists, but still update last_scan_time for mark-and-sweep.
                try { UpdateColumn(fileId, "last_scan_time", lastScanTime); } catch { }
                if (string.IsNullOrWhiteSpace(file.Comments) && AiPng.ExtractComment(filePath) is { } comment)
                {
                    try { UpdateColumn(fileId, "comments", comment); } catch { }
                    file.Comments = comment;
                }
            }
            return (file, 0);
        }

        var created = NewWithRawInfo(folderId, filePath, fileType, rawInfo);
        created.LastScanTime = lastScanTime;
        int inserted = created.Insert();
        // A concurrent sync may have inserted the same path after the SELECT above.
        if (inserted == 0) return AddToDb(folderId, filePath, fileType, lastScanTime);

        var fetched = Fetch(folderId, filePath) ?? throw new PhotoLibraryException($"Inserted file missing from DB: {filePath}");
        return (fetched, 1);
    }

    public static AFile? GetFileInfo(FileId fileId)
    {
        using var conn = Database.Open();
        return conn.QueryRowOpt($"{BaseQueryCached.Value} WHERE a.id = ?1", FromRow, fileId);
    }

    public static List<AFile> GetFilesByIds(IReadOnlyList<FileId> fileIds)
    {
        using var conn = Database.Open();
        var valid = fileIds.ToList();
        var files = new List<AFile>(valid.Count);
        var inaccessible = Utils.InaccessibleAlbumIds();
        var inaccessibleSql = inaccessible.Count == 0 ? "" : $" AND b.album_id NOT IN ({string.Join(",", inaccessible)})";
        foreach (var chunk in valid.Chunk(500))
        {
            var sql = $"{BaseQueryCached.Value} WHERE a.id IN ({Sql.Placeholders(chunk.Length)}){inaccessibleSql}";
            files.AddRange(conn.Query(sql, FromRow, chunk.Cast<object?>().ToArray()));
        }
        return files;
    }

    public static AFile? UpdateFileInfo(FileId fileId, string filePath, ScanStamp lastScanTime)
    {
        var old = GetFileInfo(fileId) ?? throw new PhotoLibraryException("File not found");
        var fresh = New(old.FolderId, filePath, old.FileType ?? 0);
        fresh.Id = fileId;
        fresh.IsFavorite = old.IsFavorite;
        fresh.Rating = old.Rating;
        fresh.Rotate = old.Rotate;
        if (!string.IsNullOrWhiteSpace(old.Comments)) fresh.Comments = old.Comments;
        fresh.HasTags = old.HasTags;
        fresh.HasThumbnail = old.HasThumbnail;
        fresh.HasEmbedding = old.HasEmbedding;
        // Live Photo / RAW+JPEG pairing is derived from the scan-time pairing pass, so retain it
        // when this refresh does not identify an embedded Motion Photo.
        if (fresh.MediaSubtype is null && old.MediaSubtype is "live_photo" or "raw_jpeg_pair")
        {
            fresh.MediaSubtype = old.MediaSubtype;
            fresh.LivePhotoVideoId = old.LivePhotoVideoId;
        }
        fresh.LastScanTime = lastScanTime;
        Update(fileId, fresh);
        return GetFileInfo(fileId);
    }

    /// <summary>Backfill Motion Photo metadata without re-extracting all file metadata.</summary>
    static void RefreshMotionPhotoDetection(AFile file, string filePath, ScanStamp lastScanTime)
    {
        var fileId = file.Id ?? throw new PhotoLibraryException("File is missing an id");
        if (MotionPhoto.Detect(filePath) is { } offset)
        {
            file.MediaSubtype = "motion_photo";
            file.MotionPhotoOffset = offset;
        }
        else
        {
            // Preserve sidecar-derived pairings maintained by the pairing pass.
            if (file.MediaSubtype is not ("live_photo" or "raw_jpeg_pair")) file.MediaSubtype = null;
            file.MotionPhotoOffset = 0;
        }
        file.LastScanTime = lastScanTime;
        using var conn = Database.Open();
        conn.Exec("""
            UPDATE afiles
            SET media_subtype = ?1, motion_photo_offset = ?2, last_scan_time = ?3
            WHERE id = ?4
            """, file.MediaSubtype, file.MotionPhotoOffset, file.LastScanTime, fileId);
    }

    public static int UpdateColumn(FileId fileId, string column, object? value)
    {
        using var conn = Database.Open();
        return UpdateColumnWithConn(conn, fileId, column, value);
    }

    public static int UpdateColumnWithConn(SqliteConnection conn, FileId fileId, string column, object? value) =>
        conn.Exec($"UPDATE afiles SET {column} = ?1 WHERE id = ?2", value, fileId);

    public static int BatchUpdateNames(IReadOnlyList<(FileId FileId, string Name, string? NamePinyin)> updates)
    {
        if (updates.Count == 0) return 0;
        using var conn = Database.Open();
        using var tx = conn.Tx();
        int changed = 0;
        foreach (var (fileId, name, pinyin) in updates)
            changed += conn.Exec("UPDATE afiles SET name = ?1, name_pinyin = ?2 WHERE id = ?3", name, pinyin, fileId);
        tx.Commit();
        return changed;
    }

    public static int BatchUpdateMetadata(IReadOnlyList<FileId> fileIds, bool? isFavorite, int? rating,
        int? cullingFlag, int? rotateDelta, string? comment)
    {
        if (fileIds.Count == 0) return 0;
        using var conn = Database.Open();
        using var tx = conn.Tx();
        int updated = 0;
        if (isFavorite is { } fav)
            foreach (var id in fileIds) updated += conn.Exec("UPDATE afiles SET is_favorite = ?1 WHERE id = ?2", fav, id);
        if (rating is { } rv)
        {
            int clamped = Math.Clamp(rv, 0, 5);
            foreach (var id in fileIds) updated += conn.Exec("UPDATE afiles SET rating = ?1 WHERE id = ?2", clamped, id);
        }
        if (cullingFlag is { } cf)
        {
            int clamped = Math.Clamp(cf, 0, 2);
            foreach (var id in fileIds) updated += conn.Exec("UPDATE afiles SET culling_flag = ?1 WHERE id = ?2", clamped, id);
        }
        if (rotateDelta is { } delta)
        {
            foreach (var id in fileIds)
                updated += conn.Exec("""
                    UPDATE afiles
                    SET rotate = ((COALESCE(rotate, 0) + ?1) % 360 + 360) % 360
                    WHERE id = ?2
                    """, delta, id);
        }
        if (comment is not null)
            foreach (var id in fileIds) updated += conn.Exec("UPDATE afiles SET comments = ?1 WHERE id = ?2", comment, id);
        tx.Commit();
        return updated;
    }

    public static void RetainExcludedImage(AlbumId albumId, string path, long width, long height)
    {
        var parent = PathUtil.Parent(path) ?? throw new PhotoLibraryException("Image has no parent folder");
        var name = PathUtil.FileName(path);
        if (string.IsNullOrEmpty(name)) throw new PhotoLibraryException("Image has no filename");
        using var conn = Database.Open();
        conn.Exec("""
            UPDATE afiles SET width=?1, height=?2
            WHERE name=?3 AND folder_id IN (SELECT id FROM afolders WHERE album_id=?4 AND path=?5)
            AND (width IS NOT ?1 OR height IS NOT ?2)
            """, width, height, name, albumId, parent);
    }

    /// <summary>Delete unseen files in an album (database only).</summary>
    public static int DeleteUnseenInAlbum(AlbumId albumId, ScanStamp currentScanTime)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        int result = conn.Exec($"""
            DELETE FROM afiles AS a
            WHERE last_scan_time < ?1
            AND folder_id IN (SELECT id FROM afolders WHERE album_id = ?2)
            AND {AlbumScanPredicate("a")}
            """, currentScanTime, albumId);
        tx.Commit();
        return result;
    }

    /// <summary>Get all files in a folder by folder id (DB only).</summary>
    public static List<AFile> GetFilesByFolderId(FolderId folderId) =>
        QueryFiles($"{BaseQueryCached.Value} WHERE a.folder_id = ?1 ORDER BY a.name ASC", [folderId]);
}

[CamelCase]
public sealed class LibraryVisibleCounts
{
    public long All { get; set; }
    public long Favorite { get; set; }
    public long Today { get; set; }
    public long Rated { get; set; }
    public long Unrated { get; set; }
    public long Rating1 { get; set; }
    public long Rating2 { get; set; }
    public long Rating3 { get; set; }
    public long Rating4 { get; set; }
    public long Rating5 { get; set; }
    public long Pick { get; set; }
    public long Reject { get; set; }
    public long Unreviewed { get; set; }
}
