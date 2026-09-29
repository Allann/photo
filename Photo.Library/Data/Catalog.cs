using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using ImageMagick;
using Photo.Library.Core;
using Photo.Library.Services;

namespace Photo.Library.Data;

public sealed class ATag
{
    public TagId Id { get; set; }
    public string Name { get; set; } = "";
    public long? Count { get; set; }
    public TagGroupId GroupId { get; set; }
    public string GroupName { get; set; } = "";

    static ATag FromRow(SqliteDataReader r) => new()
    {
        Id = r.Id<TagId>(0), Name = r.S(1), Count = r.LN(2), GroupId = r.Id<TagGroupId>(3), GroupName = r.S(4),
    };

    static string VisibleConditions() =>
        $"{AFile.LivePhotoCompanionExclusionCondition()}{AFile.AlbumFilterSql("a")}{AFile.InaccessibleAlbumFilter("b")} AND {AFile.SearchExclusionCondition("b")}";

    public static ATag Add(string name, TagGroupId? groupId)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0 || trimmed.EnumerateRunes().Count() > 255)
            throw new PhotoLibraryException("Tag name must contain 1–255 characters");
        using var conn = Database.Open();
        using var tx = conn.Tx();
        var gid = groupId ?? new TagGroupId(conn.QueryLong("SELECT id FROM atag_groups WHERE is_default = 1"));
        CommunityTags.EnsureEditableGroup(conn, gid);
        if (conn.QueryRow("SELECT EXISTS(SELECT 1 FROM atags WHERE name = ? COLLATE NOCASE)", r => r.B(0), trimmed))
            throw new PhotoLibraryException("A tag with this name already exists");
        conn.Exec("INSERT INTO atags(name, group_id) VALUES (?1, ?2)", trimmed, gid);
        var id = conn.LastInsertRowId();
        var tag = conn.QueryRow("SELECT t.id, t.name, 0, t.group_id, g.name FROM atags t JOIN atag_groups g ON g.id = t.group_id WHERE t.id = ?", FromRow, id);
        tx.Commit();
        return tag;
    }

    public static List<ATag> GetAll(long sort)
    {
        using var conn = Database.Open();
        // Count-based ordering must match the sidebar badge count; the displayed count itself
        // is populated lazily, so this expression is only used for ordering.
        var countExpr = $"""
            (SELECT COUNT(*) FROM afile_tags ft
              JOIN afiles a ON a.id = ft.file_id
              JOIN afolders b ON b.id = a.folder_id
              WHERE ft.tag_id = atags.id AND {VisibleConditions()})
            """;
        var order = sort switch
        {
            1 => "atags.name DESC",
            2 => $"{countExpr} ASC, atags.name ASC",
            3 => $"{countExpr} DESC, atags.name ASC",
            _ => "atags.name ASC",
        };
        return conn.Query($"SELECT atags.id, atags.name, 0 AS count, atags.group_id, g.name FROM atags JOIN atag_groups g ON g.id = atags.group_id ORDER BY {order}", FromRow);
    }

    /// <summary>Count visible files for every tag in one grouped query.</summary>
    public static Dictionary<TagId, long> GetCounts()
    {
        using var conn = Database.Open();
        return conn.Query($"""
            SELECT ft.tag_id, COUNT(DISTINCT a.id)
             FROM afile_tags ft
             JOIN afiles a ON a.id = ft.file_id
             JOIN afolders b ON b.id = a.folder_id
             WHERE {VisibleConditions()}
             GROUP BY ft.tag_id
            """, r => (r.Id<TagId>(0), r.L(1))).ToDictionary(p => p.Item1, p => p.Item2);
    }

    /// <summary>Count distinct visible files for every tag group.</summary>
    public static Dictionary<TagGroupId, long> GetGroupCounts()
    {
        using var conn = Database.Open();
        return conn.Query($"""
            SELECT t.group_id, COUNT(DISTINCT a.id)
             FROM afile_tags ft
             JOIN atags t ON t.id = ft.tag_id
             JOIN afiles a ON a.id = ft.file_id
             JOIN afolders b ON b.id = a.folder_id
             WHERE {VisibleConditions()}
             GROUP BY t.group_id
            """, r => (r.Id<TagGroupId>(0), r.L(1))).ToDictionary(p => p.Item1, p => p.Item2);
    }

    public static string GetName(TagId tagId, bool includeGroup)
    {
        using var conn = Database.Open();
        return conn.QueryRow("""
            SELECT CASE WHEN ?2 THEN g.name || ' > ' || t.name ELSE t.name END
             FROM atags t LEFT JOIN atag_groups g ON g.id = t.group_id WHERE t.id = ?1
            """, r => r.S(0), tagId, includeGroup);
    }

    public static List<ATag> GetTagsForFile(FileId fileId)
    {
        using var conn = Database.Open();
        return conn.Query("""
            SELECT t.id, t.name, 0 as count, t.group_id, g.name
            FROM atags t
            JOIN atag_groups g ON g.id = t.group_id
            INNER JOIN afile_tags ft ON t.id = ft.tag_id
            WHERE ft.file_id = ?1
            ORDER BY t.name ASC
            """, FromRow, fileId);
    }

    public static List<ATagSelectionCount> GetSelectionCounts(List<FileId> fileIds)
    {
        if (fileIds.Count == 0) return [];
        using var conn = Database.Open();
        using var tx = conn.Tx();
        conn.Exec("CREATE TEMP TABLE IF NOT EXISTS selected_file_ids (id INTEGER PRIMARY KEY)");
        conn.Exec("DELETE FROM selected_file_ids");
        SqlPatterns.PopulateSelectedFileIds(conn, fileIds);
        var counts = conn.Query("""
            SELECT ft.tag_id, COUNT(*)
             FROM afile_tags ft
             INNER JOIN selected_file_ids selected ON selected.id = ft.file_id
             GROUP BY ft.tag_id
            """, r => new ATagSelectionCount { TagId = r.Id<TagId>(0), Count = r.L(1) });
        conn.Exec("DELETE FROM selected_file_ids");
        tx.Commit();
        return counts;
    }

    public static List<ATagFileState> ApplyToFiles(List<FileId> fileIds, List<TagId> addTagIds, List<TagId> removeTagIds)
    {
        if (fileIds.Count == 0) return [];
        using var conn = Database.Open();
        using var tx = conn.Tx();
        foreach (var tagId in addTagIds.Concat(removeTagIds)) CommunityTags.EnsureEditableTag(conn, tagId);
        foreach (var fileId in fileIds)
        {
            foreach (var tagId in addTagIds)
                conn.Exec("INSERT OR IGNORE INTO afile_tags (file_id, tag_id) VALUES (?1, ?2)", fileId, tagId);
            foreach (var tagId in removeTagIds)
                conn.Exec("DELETE FROM afile_tags WHERE file_id = ?1 AND tag_id = ?2", fileId, tagId);
        }
        var states = new List<ATagFileState>(fileIds.Count);
        foreach (var fileId in fileIds)
        {
            conn.Exec("""
                UPDATE afiles
                SET has_tags = EXISTS (
                    SELECT 1 FROM afile_tags WHERE afile_tags.file_id = afiles.id
                )
                WHERE id = ?1
                """, fileId);
            bool hasTags = conn.QueryRow("SELECT COALESCE(has_tags, 0) FROM afiles WHERE id = ?1", r => r.B(0), fileId);
            states.Add(new ATagFileState { FileId = fileId, HasTags = hasTags });
        }
        tx.Commit();
        return states;
    }

    /// <summary>Delete a tag and all of its file associations.</summary>
    public static int Delete(TagId tagId)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        CommunityTags.EnsureEditableTag(conn, tagId);
        var fileIds = conn.Query("SELECT file_id FROM afile_tags WHERE tag_id = ?1", r => r.Id<FileId>(0), tagId);
        int result = conn.Exec("DELETE FROM atags WHERE id = ?1", tagId);
        if (result > 0)
        {
            foreach (var fileId in fileIds)
                conn.Exec("""
                    UPDATE afiles
                     SET has_tags = EXISTS (
                         SELECT 1 FROM afile_tags WHERE afile_tags.file_id = afiles.id
                     )
                     WHERE id = ?1
                    """, fileId);
        }
        tx.Commit();
        return result;
    }

    public static int Rename(TagId tagId, string newName)
    {
        var trimmed = newName.Trim();
        if (trimmed.Length == 0) throw new PhotoLibraryException("Tag name cannot be empty");
        using var conn = Database.Open();
        CommunityTags.EnsureEditableTag(conn, tagId);
        if (conn.QueryLongOpt("SELECT id FROM atags WHERE name = ?1 COLLATE NOCASE AND id != ?2", trimmed, tagId) is not null)
            throw new PhotoLibraryException("A tag with this name already exists");
        return conn.Exec("UPDATE atags SET name = ?1 WHERE id = ?2", trimmed, tagId);
    }
}

public sealed class ATagSelectionCount
{
    public TagId TagId { get; set; }
    public long Count { get; set; }
}

public sealed class ATagFileState
{
    public FileId FileId { get; set; }
    public bool HasTags { get; set; }
}

/// <summary>A person produced by face clustering.</summary>
public sealed class Person
{
    public PersonId Id { get; set; }
    public string? Name { get; set; }
    public long? Count { get; set; }
    /// <summary>Base64 encoded face thumbnail.</summary>
    public string? Thumbnail { get; set; }

    static Person FromRow(SqliteDataReader r) => new()
    {
        Id = r.Id<PersonId>(0),
        Name = r.SN(1),
        Count = r.LN(2),
        Thumbnail = r.Blob(3) is { } data ? Convert.ToBase64String(data) : null,
    };

    public static List<Person> GetAll(long sort)
    {
        var order = sort switch
        {
            1 => "p.name DESC",
            2 => "count ASC, p.name ASC",
            3 => "count DESC, p.name ASC",
            _ => "p.name ASC",
        };
        using var conn = Database.Open();
        return conn.Query($"""
            SELECT p.id, p.name, COUNT(f.id) as count, p.thumbnail
            FROM persons p
            LEFT JOIN faces f ON f.person_id = p.id
            GROUP BY p.id
            ORDER BY {order}
            """, FromRow);
    }

    /// <summary>A person's face thumbnail (base64), generated on the fly when missing.</summary>
    public static string? GetThumbnail(PersonId personId)
    {
        using var conn = Database.Open();
        if (conn.QueryRowOpt("SELECT thumbnail FROM persons WHERE id = ?1", r => r.Blob(0), personId) is { } stored)
            return Convert.ToBase64String(stored);

        FaceId? coverFaceId = conn.QueryRowOpt("SELECT cover_face_id FROM persons WHERE id = ?1", r => r.IdN<FaceId>(0), personId);
        var generated = GenerateThumbnail(conn, personId, coverFaceId);
        if (generated is not null)
        {
            try { conn.Exec("UPDATE persons SET thumbnail = ?1 WHERE id = ?2", generated, personId); } catch { }
        }
        return generated is null ? null : Convert.ToBase64String(generated);
    }

    public static PersonPage GetPage(PersonPageRequest request)
    {
        using var conn = Database.Open();
        long limit = Math.Clamp(request.Limit, 1, 100);
        var search = request.Search.Trim();
        var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
        var visibleFileConditions = $"{AFile.AlbumFilterSql("a")}{AFile.InaccessibleAlbumFilter("b")} AND {AFile.SearchExclusionCondition("b")} AND {AFile.LivePhotoCompanionExclusionCondition()}";
        var visiblePerson = $"EXISTS (SELECT 1 FROM faces f JOIN afiles a ON a.id = f.file_id JOIN afolders b ON b.id = a.folder_id WHERE f.person_id = p.id{visibleFileConditions})";

        long total = conn.QueryLong(
            $"SELECT COUNT(*) FROM persons p WHERE (?1 = '' OR COALESCE(p.name, '') LIKE ?2 ESCAPE '\\' COLLATE NOCASE) AND {visiblePerson}",
            search, pattern);

        long? visibleTotal = null;
        if (request.RefreshSummary is not null)
            visibleTotal = search.Length == 0 ? total : conn.QueryLong($"SELECT COUNT(*) FROM persons p WHERE {visiblePerson}");

        bool? selectedVisible = null;
        if (request.RefreshSummary?.SelectedPersonId is { } selected)
            selectedVisible = conn.QueryLong($"SELECT EXISTS(SELECT 1 FROM persons p WHERE p.id = ?1 AND {visiblePerson})", selected) != 0;

        const string nameAsc = "rtrim(COALESCE(p.name, ''), '0123456789') COLLATE NOCASE ASC, CAST(substr(COALESCE(p.name, ''), length(rtrim(COALESCE(p.name, ''), '0123456789')) + 1) AS INTEGER) ASC, p.name ASC, p.id ASC";
        const string nameDesc = "rtrim(COALESCE(p.name, ''), '0123456789') COLLATE NOCASE DESC, CAST(substr(COALESCE(p.name, ''), length(rtrim(COALESCE(p.name, ''), '0123456789')) + 1) AS INTEGER) DESC, p.name DESC, p.id ASC";
        var order = request.Sort switch
        {
            1 => nameDesc,
            2 => "count ASC, p.name ASC, p.id ASC",
            3 => "count DESC, p.name ASC, p.id ASC",
            _ => nameAsc,
        };
        var persons = conn.Query($"""
            SELECT p.id, p.name, COUNT(DISTINCT a.id) as count, p.thumbnail
             FROM persons p
             JOIN faces f ON f.person_id = p.id
             JOIN afiles a ON a.id = f.file_id
             JOIN afolders b ON b.id = a.folder_id
             WHERE (?1 = '' OR COALESCE(p.name, '') LIKE ?2 ESCAPE '\' COLLATE NOCASE){visibleFileConditions}
             GROUP BY p.id
             ORDER BY {order}
             LIMIT ?3 OFFSET ?4
            """, FromRow, search, pattern, limit + 1, request.Offset);

        bool hasMore = persons.Count > limit;
        if (hasMore) persons.RemoveAt(persons.Count - 1);
        return new PersonPage
        {
            Persons = persons,
            HasMore = hasMore,
            Total = total,
            VisibleTotal = visibleTotal,
            SelectedPersonVisible = selectedVisible,
        };
    }

    sealed record FaceBBox(float X, float Y, float Width, float Height);

    static FaceBBox? ParseBBox(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return new FaceBBox(root.GetProperty("x").GetSingle(), root.GetProperty("y").GetSingle(),
                root.GetProperty("width").GetSingle(), root.GetProperty("height").GetSingle());
        }
        catch { return null; }
    }

    /// <summary>Crop a person's cover face (or largest face) into a small JPEG.</summary>
    static byte[]? GenerateThumbnail(SqliteConnection conn, PersonId personId, FaceId? coverFaceId)
    {
        FaceId? BestFace() => conn.QueryRowOpt(
            "SELECT id FROM faces WHERE person_id = ?1 ORDER BY (json_extract(bbox, '$.width') * json_extract(bbox, '$.height')) DESC LIMIT 1",
            r => r.IdN<FaceId>(0), personId);

        FaceId? faceId;
        if (coverFaceId is { } fid)
        {
            bool valid = false;
            try { valid = conn.QueryRow("SELECT EXISTS(SELECT 1 FROM faces WHERE id = ?1 AND person_id = ?2)", r => r.B(0), fid, personId); }
            catch { }
            faceId = valid ? fid : BestFace();
        }
        else faceId = BestFace();
        if (faceId is null) return null;

        var row = conn.QueryRowOpt("""
            SELECT f.id, faces.bbox, f.width, f.height, f.e_orientation, f.name, fd.path
            FROM faces
            JOIN afiles f ON faces.file_id = f.id
            JOIN afolders fd ON f.folder_id = fd.id
            WHERE faces.id = ?1
            """, r => (FileId: r.Id<FileId>(0), BBox: r.SN(1), W: r.LN(2), H: r.LN(3), Orientation: r.IN(4), Name: r.S(5), Folder: r.S(6)), faceId);
        if (row.BBox is null) return null;
        if (ParseBBox(row.BBox) is not { } bbox) return null;
        int orientation = row.Orientation ?? 1;
        var fullPath = Path.Combine(row.Folder, row.Name);

        MagickImage? img = null;
        try
        {
            img = new MagickImage(fullPath);
            switch (orientation)
            {
                case 3: img.Rotate(180); break;
                case 6: img.Rotate(90); break;
                case 8: img.Rotate(270); break;
            }
        }
        catch
        {
            img?.Dispose();
            img = null;
            try
            {
                if (AThumb.Fetch(row.FileId)?.ThumbData is { } data) img = new MagickImage(data);
            }
            catch { img = null; }
        }
        if (img is null) return null;

        using (img)
        {
            uint imgW = img.Width, imgH = img.Height;
            float refW, refH;
            FaceBBox transformed = bbox;
            if (row.W is { } ow && row.H is { } oh)
            {
                (refW, refH) = orientation is 6 or 8 ? (oh, ow) : (ow, (float)oh);
                transformed = orientation switch
                {
                    6 => new FaceBBox(oh - bbox.Y - bbox.Height, bbox.X, bbox.Height, bbox.Width),
                    8 => new FaceBBox(bbox.Y, ow - bbox.X - bbox.Width, bbox.Height, bbox.Width),
                    3 => new FaceBBox(ow - bbox.X - bbox.Width, oh - bbox.Y - bbox.Height, bbox.Width, bbox.Height),
                    _ => bbox,
                };
            }
            else (refW, refH) = (imgW, imgH);

            float scaleX = imgW / refW, scaleY = imgH / refH;
            const float expansion = 0.2f;
            float faceX = transformed.X * scaleX, faceY = transformed.Y * scaleY;
            float faceW = transformed.Width * scaleX, faceH = transformed.Height * scaleY;
            uint cropX = (uint)Math.Max(faceX - faceW * expansion, 0f);
            uint cropY = (uint)Math.Max(faceY - faceH * expansion, 0f);
            uint cropW = (uint)Math.Min(faceW * (1 + 2 * expansion), cropX < imgW ? imgW - cropX : 0);
            uint cropH = (uint)Math.Min(faceH * (1 + 2 * expansion), cropY < imgH ? imgH - cropY : 0);
            if (cropW == 0 || cropH == 0 || cropX >= imgW || cropY >= imgH) return null;

            img.Crop(new MagickGeometry((int)cropX, (int)cropY, Math.Min(cropW, imgW - cropX), Math.Min(cropH, imgH - cropY)));
            img.ResetPage();
            const uint maxThumb = 200;
            if (img.Width > maxThumb || img.Height > maxThumb)
            {
                img.FilterType = FilterType.Lanczos;
                img.Resize(new MagickGeometry(maxThumb, maxThumb));
            }
            return ImageUtil.EncodeJpeg(img, 75);
        }
    }

    /// <summary>Update thumbnails for all persons (called after clustering).</summary>
    public static void UpdateAllThumbnails()
    {
        using var conn = Database.Open();
        var persons = conn.Query("SELECT id, cover_face_id FROM persons", r => (r.Id<PersonId>(0), r.IdN<FaceId>(1)));
        foreach (var (personId, cover) in persons)
        {
            try
            {
                if (GenerateThumbnail(conn, personId, cover) is { } thumbnail)
                    conn.Exec("UPDATE persons SET thumbnail = ?1 WHERE id = ?2", thumbnail, personId);
            }
            catch { }
        }
    }

    public static int Rename(PersonId personId, string newName)
    {
        using var conn = Database.Open();
        return conn.Exec("UPDATE persons SET name = ?1 WHERE id = ?2", newName, personId);
    }

    /// <summary>Delete a person; its faces keep existing with person_id NULL.</summary>
    public static int Delete(PersonId personId)
    {
        using var conn = Database.Open();
        conn.Exec("UPDATE faces SET person_id = NULL WHERE person_id = ?1", personId);
        return conn.Exec("DELETE FROM persons WHERE id = ?1", personId);
    }

    public static PersonId Create(string? name)
    {
        using var conn = Database.Open();
        conn.Exec("INSERT INTO persons (name, created_at) VALUES (?1, ?2)", name, Time.Now());
        return new PersonId(conn.LastInsertRowId());
    }
}

public sealed class PersonPage
{
    public List<Person> Persons { get; set; } = [];
    public bool HasMore { get; set; }
    public long Total { get; set; }
    public long? VisibleTotal { get; set; }
    public bool? SelectedPersonVisible { get; set; }
}

[CamelCase]
public sealed class PersonPageRequest
{
    public long Sort { get; set; }
    public long Offset { get; set; }
    public long Limit { get; set; }
    public string Search { get; set; } = "";
    public PersonPageRefreshSummary? RefreshSummary { get; set; }
}

[CamelCase]
public sealed class PersonPageRefreshSummary
{
    public PersonId? SelectedPersonId { get; set; }
}

/// <summary>Serializes byte[] as a JSON number array, like serde does for Vec&lt;u8&gt;.</summary>
public sealed class ByteArrayAsNumbersConverter : JsonConverter<byte[]>
{
    public override byte[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        var list = new List<byte>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) list.Add(reader.GetByte());
        return list.ToArray();
    }

    public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var b in value) writer.WriteNumberValue(b);
        writer.WriteEndArray();
    }
}

/// <summary>A detected face.</summary>
public sealed class Face
{
    public FaceId Id { get; set; }
    public FileId FileId { get; set; }
    /// <summary>JSON: {"x","y","width","height","confidence"}.</summary>
    public string Bbox { get; set; } = "";
    /// <summary>512-dimensional float32 embedding as bytes.</summary>
    [JsonConverter(typeof(ByteArrayAsNumbersConverter))]
    public byte[]? Embedding { get; set; }
    public PersonId? PersonId { get; set; }
    public string? PersonName { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public static FaceId AddWithConn(SqliteConnection conn, FileId fileId, string bbox, float[] embedding)
    {
        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(embedding.AsSpan()).ToArray();
        conn.Exec("INSERT INTO faces (file_id, bbox, embedding, created_at) VALUES (?1, ?2, ?3, ?4)",
            fileId, bbox, bytes, Time.Now());
        return new FaceId(conn.LastInsertRowId());
    }

    /// <summary>Delete all faces and persons and reset has_faces.</summary>
    public static void ResetAll()
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        conn.Exec("DELETE FROM faces");
        conn.Exec("DELETE FROM persons");
        conn.Exec("UPDATE afiles SET has_faces = 0");
        tx.Commit();
    }

    public static List<Face> GetForFile(FileId fileId)
    {
        using var conn = Database.Open();
        return conn.Query("""
            SELECT f.id, f.file_id, f.bbox, f.embedding, f.person_id, f.created_at, p.name
             FROM faces f
             LEFT JOIN persons p ON f.person_id = p.id
             WHERE f.file_id = ?1
            """, r => new Face
        {
            Id = r.Id<FaceId>(0), FileId = r.Id<FileId>(1), Bbox = r.S(2), Embedding = r.Blob(3), PersonId = r.IdN<PersonId>(4),
            CreatedAt = r.Time(5), PersonName = r.SN(6),
        }, fileId);
    }

    /// <summary>Slim face rows for clustering: (face_id, file_id, embedding).</summary>
    public static List<(FaceId Id, FileId FileId, byte[]? Embedding)> GetAllForClustering()
    {
        using var conn = Database.Open();
        return conn.Query("SELECT id, file_id, embedding FROM faces", r => (r.Id<FaceId>(0), r.Id<FileId>(1), r.Blob(2)));
    }

    public static void ResetAllAssignments()
    {
        using var conn = Database.Open();
        conn.Exec("UPDATE faces SET person_id = NULL");
        conn.Exec("DELETE FROM persons");
    }

    public static int AssignToPerson(FaceId faceId, PersonId personId)
    {
        using var conn = Database.Open();
        return conn.Exec("UPDATE faces SET person_id = ?1 WHERE id = ?2", personId, faceId);
    }

    /// <summary>Image files not yet processed for faces: (id, path, width, height).</summary>
    public static List<(FileId Id, string Path, long Width, long Height)> GetUnprocessedImageFiles()
    {
        using var conn = Database.Open();
        return conn.Query("""
            SELECT a.id, f.path || '/' || a.name as file_path, a.width, a.height
             FROM afiles a
             JOIN afolders f ON a.folder_id = f.id
             WHERE a.file_type = 1
               AND (a.has_faces IS NULL OR a.has_faces = 0)
               AND a.width IS NOT NULL AND a.height IS NOT NULL
             ORDER BY a.id
            """, r => (r.Id<FileId>(0), r.S(1), r.L(2), r.L(3)));
    }

    public static void MarkScannedWithConn(SqliteConnection conn, FileId fileId, int status) =>
        conn.Exec("UPDATE afiles SET has_faces = ?1 WHERE id = ?2", status, fileId);

    public static (long Processed, long Faces) GetStats()
    {
        using var conn = Database.Open();
        long processed = 0, faces = 0;
        try { processed = conn.QueryLong("SELECT COUNT(*) FROM afiles WHERE has_faces > 0 AND file_type = 1"); } catch { }
        try { faces = conn.QueryLong("SELECT COUNT(*) FROM faces"); } catch { }
        return (processed, faces);
    }

    /// <summary>(total_images, processed_images, unprocessed_images, total_faces).</summary>
    public static (long Total, long Processed, long Unprocessed, long Faces) GetStatsFull()
    {
        using var conn = Database.Open();
        var visible = $"{AFile.AlbumFilterSql("a")}{AFile.InaccessibleAlbumFilter("b")} AND {AFile.SearchExclusionCondition("b")} AND {AFile.LivePhotoCompanionExclusionCondition()}";
        long total = 0, processed = 0, faces = 0;
        try { total = conn.QueryLong($"SELECT COUNT(*) FROM afiles a JOIN afolders b ON b.id = a.folder_id WHERE a.file_type = 1{visible}"); } catch { }
        try { processed = conn.QueryLong($"SELECT COUNT(*) FROM afiles a JOIN afolders b ON b.id = a.folder_id WHERE a.has_faces > 0 AND a.file_type = 1{visible}"); } catch { }
        var trimmed = visible.StartsWith(" AND ") ? visible[5..] : visible;
        try { faces = conn.QueryLong($"SELECT COUNT(*) FROM faces f JOIN afiles a ON a.id = f.file_id JOIN afolders b ON b.id = a.folder_id WHERE {trimmed}"); } catch { }
        return (total, processed, total - processed, faces);
    }
}

public sealed class ACamera
{
    public string Make { get; set; } = "";
    public List<string> Models { get; set; } = [];
    public List<long> Counts { get; set; } = [];

    internal static void SortLabeledCounts(List<string> labels, List<long> counts, long sort)
    {
        var pairs = labels.Zip(counts).ToList();
        Comparison<(string First, long Second)> cmp = sort switch
        {
            1 => (a, b) => string.CompareOrdinal(b.First, a.First),
            2 => (a, b) => a.Second != b.Second ? a.Second.CompareTo(b.Second) : string.CompareOrdinal(a.First, b.First),
            3 => (a, b) => a.Second != b.Second ? b.Second.CompareTo(a.Second) : string.CompareOrdinal(a.First, b.First),
            _ => (a, b) => string.CompareOrdinal(a.First, b.First),
        };
        pairs.Sort(cmp);
        labels.Clear();
        counts.Clear();
        foreach (var (l, c) in pairs) { labels.Add(l); counts.Add(c); }
    }

    internal static void SortGroups<T>(List<T> items, long sort, Func<T, string> key, Func<T, List<long>> counts)
    {
        Comparison<T> cmp = sort switch
        {
            1 => (a, b) => string.CompareOrdinal(key(b), key(a)),
            2 => (a, b) => counts(a).Sum() != counts(b).Sum() ? counts(a).Sum().CompareTo(counts(b).Sum()) : string.CompareOrdinal(key(a), key(b)),
            3 => (a, b) => counts(a).Sum() != counts(b).Sum() ? counts(b).Sum().CompareTo(counts(a).Sum()) : string.CompareOrdinal(key(a), key(b)),
            _ => (a, b) => string.CompareOrdinal(key(a), key(b)),
        };
        items.Sort(cmp);
    }

    static List<ACamera> Group(string makeCol, string modelCol, long sort)
    {
        using var conn = Database.Open();
        var query = $"""
            SELECT UPPER(a.{makeCol}), a.{modelCol}, count(a.id) as count
            FROM afiles a
            JOIN afolders b ON a.folder_id = b.id
            WHERE a.{makeCol} IS NOT NULL AND a.{modelCol} IS NOT NULL
                AND a.id NOT IN (
                    SELECT live_photo_video_id FROM afiles WHERE live_photo_video_id IS NOT NULL
                ){AFile.InaccessibleAlbumFilter("b")}{AFile.AlbumFilterSql("a")} AND {AFile.SearchExclusionCondition("b")}
            GROUP BY UPPER(a.{makeCol}), a.{modelCol}
            ORDER BY UPPER(a.{makeCol}), a.{modelCol}
            """;
        var map = new Dictionary<string, ACamera>();
        foreach (var (make, model, count) in conn.Query(query, r => (r.S(0), r.S(1), r.L(2))))
        {
            if (!map.TryGetValue(make, out var cam)) map[make] = cam = new ACamera { Make = make };
            cam.Models.Add(model);
            cam.Counts.Add(count);
        }
        var cameras = map.Values.ToList();
        foreach (var c in cameras) SortLabeledCounts(c.Models, c.Counts, sort);
        SortGroups(cameras, sort, c => c.Make, c => c.Counts);
        return cameras;
    }

    public static List<ACamera> GetFromDb(long sort) => Group("e_make", "e_model", sort);

    public static List<ACamera> GetLensesFromDb(long sort) => Group("e_lens_make", "e_lens_model", sort);
}

public sealed class ALocation
{
    public string Cc { get; set; } = "";
    public string Admin1 { get; set; } = "";
    public List<string> Names { get; set; } = [];
    public List<long> Counts { get; set; } = [];

    public static List<ALocation> GetFromDb(long sort)
    {
        using var conn = Database.Open();
        var query = $"""
            SELECT COALESCE(a.geo_cc, ''), a.geo_admin1, a.geo_name, count(a.id) as count
            FROM afiles a
            JOIN afolders b ON a.folder_id = b.id
            WHERE COALESCE(a.geo_admin1, '') <> '' AND COALESCE(a.geo_name, '') <> ''
                AND a.id NOT IN (
                    SELECT live_photo_video_id FROM afiles WHERE live_photo_video_id IS NOT NULL
                ){AFile.InaccessibleAlbumFilter("b")}{AFile.AlbumFilterSql("a")} AND {AFile.SearchExclusionCondition("b")}
            GROUP BY a.geo_cc, a.geo_admin1, a.geo_name
            ORDER BY a.geo_cc, a.geo_admin1, a.geo_name
            """;
        var map = new Dictionary<(string, string), ALocation>();
        foreach (var (cc, admin1, name, count) in conn.Query(query, r => (r.S(0), r.S(1), r.S(2), r.L(3))))
        {
            if (!map.TryGetValue((cc, admin1), out var loc)) map[(cc, admin1)] = loc = new ALocation { Cc = cc, Admin1 = admin1 };
            loc.Names.Add(name);
            loc.Counts.Add(count);
        }
        var locations = map.Values.ToList();
        foreach (var l in locations) ACamera.SortLabeledCounts(l.Names, l.Counts, sort);
        ACamera.SortGroups(locations, sort, l => l.Admin1, l => l.Counts);
        return locations;
    }
}

/// <summary>
/// A map thumbnail cluster. file_id identifies a representative image; count contains every
/// matching photo in the cell.
/// </summary>
public sealed class AGpsMapPoint
{
    public GeoPoint Position { get; set; }
    public long Count { get; set; }
    public FileId FileId { get; set; }

    public static List<AGpsMapPoint> GetMapPointsFromDb(QueryParams p)
    {
        var (joins, where, args) = AFile.BuildSearchQueryParts(p);
        var query = $"""
            SELECT AVG(gps_latitude) AS lat, AVG(gps_longitude) AS lon, COUNT(*) AS cnt, MIN(id) AS file_id
             FROM (
                 SELECT a.id, a.gps_latitude, a.gps_longitude
                 FROM afiles a
                 LEFT JOIN afolders b ON a.folder_id = b.id
                 LEFT JOIN albums c ON b.album_id = c.id
                 {joins}{where} AND a.gps_latitude BETWEEN -90 AND 90 AND a.gps_longitude BETWEEN -180 AND 180
                 GROUP BY a.id
             )
             GROUP BY ROUND(gps_latitude, 2), ROUND(gps_longitude, 2)
            """;
        using var conn = Database.Open();
        var points = new List<AGpsMapPoint>();
        foreach (var point in conn.Stream(query, r => r.IsDBNull(0) ? null : new AGpsMapPoint
                 {
                     Position = new GeoPoint(r.D(0), r.D(1)), Count = r.L(2), FileId = r.Id<FileId>(3),
                 }, args.ToArray()))
            if (point is not null) points.Add(point);
        return points;
    }
}
