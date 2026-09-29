using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

/// <summary>
/// The protected Community tag group (CONTEXT.md: Community Tags): <c>Exhibited</c>, <c>Critiqued</c>, and one tag
/// per Group a shared file's Version is Posted in. Maintained only by Community status read-back; they cannot be
/// renamed, moved, deleted or applied by hand, and like every tag they are never written into image files. They are
/// ordinary tags otherwise, so search and smart albums can filter by them.
/// </summary>
/// <remarks>
/// Each tag is found by a stable key (<c>exhibited</c>, <c>critiqued</c>, <c>group:&lt;id&gt;</c>), so a Group rename
/// renames its tag. Tag names are unique across the library: when a Member already has a tag with the wanted name,
/// the Community tag is named "<c>name (Community)</c>" instead.
/// </remarks>
public static class CommunityTags
{
    public const string GroupKind = "community";
    public const string GroupName = "Community";
    public const string ExhibitedKey = "exhibited";
    public const string CritiquedKey = "critiqued";
    public const string Exhibited = "Exhibited";
    public const string Critiqued = "Critiqued";

    public static string GroupKey(Guid groupId) => $"group:{groupId}";

    internal static void Migrate21(SqliteConnection conn)
    {
        if (!Migration.TableHasColumn(conn, "atag_groups", "kind"))
            conn.Exec("ALTER TABLE atag_groups ADD COLUMN kind TEXT");
        conn.ExecBatch("""
            CREATE TABLE IF NOT EXISTS community_tags (
                key TEXT PRIMARY KEY,
                tag_id INTEGER NOT NULL UNIQUE REFERENCES atags(id) ON DELETE CASCADE
            );
            """);
    }

    /// <summary>The Community Tags (key → name) a file should carry for its Work and Version.</summary>
    public static Dictionary<string, string> For(bool exhibited, HostedVersion version)
    {
        var tags = new Dictionary<string, string>();
        if (exhibited) tags[ExhibitedKey] = Exhibited;
        if (version.Critiques > 0) tags[CritiquedKey] = Critiqued;
        foreach (var group in version.Groups) tags[GroupKey(group.GroupId)] = group.Name;
        return tags;
    }

    /// <summary>True for the Community tag group, which only status read-back may change.</summary>
    public static bool IsProtectedGroup(SqliteConnection conn, TagGroupId groupId) =>
        conn.QueryRowOpt("SELECT kind FROM atag_groups WHERE id = ?1", r => r.SN(0), groupId) is not null;

    /// <summary>True for a tag in the Community tag group.</summary>
    public static bool IsProtectedTag(SqliteConnection conn, TagId tagId) =>
        conn.QueryLong("SELECT EXISTS(SELECT 1 FROM atags t JOIN atag_groups g ON g.id = t.group_id WHERE t.id = ?1 AND g.kind IS NOT NULL)", tagId) != 0;

    internal static void EnsureEditableTag(SqliteConnection conn, TagId tagId)
    {
        if (IsProtectedTag(conn, tagId)) throw new PhotoLibraryException("Community tags are maintained by Community and cannot be edited");
    }

    internal static void EnsureEditableGroup(SqliteConnection conn, TagGroupId groupId)
    {
        if (IsProtectedGroup(conn, groupId)) throw new PhotoLibraryException("The Community tag group is maintained by Community and cannot be edited");
    }

    /// <summary>Gives the file exactly these Community Tags (key → name), creating or renaming tags as needed.</summary>
    internal static void Set(SqliteConnection conn, FileId fileId, IReadOnlyDictionary<string, string> wanted)
    {
        var wantedIds = wanted.Select(t => EnsureTag(conn, t.Key, t.Value)).ToHashSet();
        var current = conn.Query("SELECT ft.tag_id FROM afile_tags ft JOIN community_tags ct ON ct.tag_id = ft.tag_id WHERE ft.file_id = ?1",
            r => r.Id<TagId>(0), fileId);
        foreach (var stale in current.Where(id => !wantedIds.Contains(id)))
            conn.Exec("DELETE FROM afile_tags WHERE file_id = ?1 AND tag_id = ?2", fileId, stale);
        foreach (var id in wantedIds)
            conn.Exec("INSERT OR IGNORE INTO afile_tags (file_id, tag_id) VALUES (?1, ?2)", fileId, id);
        UpdateHasTags(conn, fileId);
    }

    /// <summary>Takes every Community Tag off the file; its own tags stay.</summary>
    internal static void Clear(SqliteConnection conn, FileId fileId)
    {
        if (conn.Exec("DELETE FROM afile_tags WHERE file_id = ?1 AND tag_id IN (SELECT tag_id FROM community_tags)", fileId) > 0)
            UpdateHasTags(conn, fileId);
    }

    /// <summary>Deletes Community Tags no file carries any more (a Group left, the last Critiqued file removed).</summary>
    internal static void Prune(SqliteConnection conn) =>
        conn.Exec("DELETE FROM atags WHERE id IN (SELECT tag_id FROM community_tags) AND id NOT IN (SELECT tag_id FROM afile_tags)");

    static TagId EnsureTag(SqliteConnection conn, string key, string name)
    {
        var groupId = EnsureGroup(conn);
        if (conn.QueryLongOpt("SELECT tag_id FROM community_tags WHERE key = ?1", key) is { } existing)
        {
            var tagId = new TagId(existing);
            var currentName = conn.QueryRow("SELECT name FROM atags WHERE id = ?1", r => r.S(0), tagId);
            if (!IsNameFor(currentName, name)) conn.Exec("UPDATE atags SET name = ?1 WHERE id = ?2", AvailableName(conn, name, tagId), tagId);
            return tagId;
        }
        conn.Exec("INSERT INTO atags (name, group_id) VALUES (?1, ?2)", AvailableName(conn, name, null), groupId);
        var created = new TagId(conn.LastInsertRowId());
        conn.Exec("INSERT INTO community_tags (key, tag_id) VALUES (?1, ?2)", key, created);
        return created;
    }

    /// <summary>"Coastal Light", or "Coastal Light (Community)" when that was taken, both stand for the Group's name.</summary>
    static bool IsNameFor(string current, string name) =>
        current == name || current.StartsWith($"{name} ({GroupName}", StringComparison.Ordinal);

    static string AvailableName(SqliteConnection conn, string name, TagId? self)
    {
        foreach (var candidate in Candidates(name))
        {
            if (conn.QueryLongOpt("SELECT id FROM atags WHERE name = ?1 COLLATE NOCASE AND (?2 IS NULL OR id != ?2)", candidate, self) is null)
                return candidate;
        }
        throw new UnreachableException();
    }

    static IEnumerable<string> Candidates(string name)
    {
        yield return name;
        yield return $"{name} ({GroupName})";
        for (var n = 2; ; n++) yield return $"{name} ({GroupName} {n})";
    }

    static TagGroupId EnsureGroup(SqliteConnection conn)
    {
        if (conn.QueryLongOpt("SELECT id FROM atag_groups WHERE kind = ?1", GroupKind) is { } id) return new TagGroupId(id);
        conn.Exec("INSERT INTO atag_groups (name, sort_order, kind) SELECT ?1, COALESCE(MAX(sort_order), -1) + 1, ?2 FROM atag_groups",
            AvailableGroupName(conn), GroupKind);
        return new TagGroupId(conn.LastInsertRowId());
    }

    static string AvailableGroupName(SqliteConnection conn) =>
        conn.QueryLongOpt("SELECT id FROM atag_groups WHERE name = ?1 COLLATE NOCASE", GroupName) is null ? GroupName : $"{GroupName} (Talovyn)";

    static void UpdateHasTags(SqliteConnection conn, FileId fileId) =>
        conn.Exec("UPDATE afiles SET has_tags = EXISTS (SELECT 1 FROM afile_tags WHERE afile_tags.file_id = afiles.id) WHERE id = ?1", fileId);
}
