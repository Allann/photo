using Microsoft.Data.Sqlite;

namespace Photo.Library.Data;

public sealed class TagGroup
{
    public TagGroupId Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsDefault { get; set; }
    public long Count { get; set; }
    /// <summary>The Community tag group: maintained by Community status read-back, never edited by hand.</summary>
    public bool IsProtected { get; set; }
}

/// <summary>Tag groups with a protected Default group and persistent ordering.</summary>
public static class TagGroups
{
    public static List<TagGroup> GetAll()
    {
        var counts = ATag.GetGroupCounts();
        using var conn = Database.Open();
        return conn.Query("SELECT id, name, is_default, kind FROM atag_groups ORDER BY is_default DESC, sort_order, name COLLATE NOCASE, id",
            r => new TagGroup
            {
                Id = r.Id<TagGroupId>(0), Name = r.S(1), IsDefault = r.B(2), Count = counts.GetValueOrDefault(r.Id<TagGroupId>(0)),
                IsProtected = r.SN(3) is not null,
            });
    }

    public static string GetName(TagGroupId id)
    {
        using var conn = Database.Open();
        return conn.QueryRow("SELECT name FROM atag_groups WHERE id = ?", r => r.S(0), id);
    }

    public static TagGroupId Save(TagGroupId? id, string name)
    {
        using var conn = Database.Open();
        return SaveOn(conn, id, name);
    }

    static TagGroupId SaveOn(SqliteConnection conn, TagGroupId? id, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.EnumerateRunes().Count() > 255) throw new PhotoLibraryException("Group name must contain 1–255 characters");
        if (id is { } existing)
        {
            CommunityTags.EnsureEditableGroup(conn, existing);
            if (conn.Exec("UPDATE atag_groups SET name = ?1 WHERE id = ?2", name, existing) == 0)
                throw new PhotoLibraryException("Group no longer exists");
            return existing;
        }
        conn.Exec("INSERT INTO atag_groups(name, sort_order) SELECT ?1, COALESCE(MAX(sort_order), -1) + 1 FROM atag_groups", name);
        return new TagGroupId(conn.LastInsertRowId());
    }

    public static void Reorder(List<TagGroupId> ids)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        var defaultId = new TagGroupId(conn.QueryLong("SELECT id FROM atag_groups WHERE is_default = 1"));
        long count = conn.QueryLong("SELECT COUNT(*) FROM atag_groups");
        if (ids.Count == 0 || ids[0] != defaultId || ids.Distinct().Count() != ids.Count || ids.Count != count)
            throw new PhotoLibraryException("Invalid group order; Default must remain first and all groups must be included once");
        for (int position = 0; position < ids.Count; position++)
        {
            if (conn.Exec("UPDATE atag_groups SET sort_order = ?1 WHERE id = ?2", position, ids[position]) != 1)
                throw new PhotoLibraryException("Group no longer exists");
        }
        tx.Commit();
    }

    public static void Delete(TagGroupId id)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        bool isDefault = conn.QueryRow("SELECT is_default FROM atag_groups WHERE id = ?", r => r.B(0), id);
        if (isDefault) throw new PhotoLibraryException("Cannot delete Default");
        CommunityTags.EnsureEditableGroup(conn, id);
        conn.Exec("UPDATE atags SET group_id = (SELECT id FROM atag_groups WHERE is_default = 1) WHERE group_id = ?", id);
        conn.Exec("DELETE FROM atag_groups WHERE id = ?", id);
        tx.Commit();
    }

    public static void MoveTags(List<TagId> tagIds, TagGroupId groupId)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        if (!conn.QueryRow("SELECT EXISTS(SELECT 1 FROM atag_groups WHERE id = ?)", r => r.B(0), groupId))
            throw new PhotoLibraryException("Group no longer exists");
        CommunityTags.EnsureEditableGroup(conn, groupId);
        foreach (var id in tagIds)
        {
            CommunityTags.EnsureEditableTag(conn, id);
            if (conn.Exec("UPDATE atags SET group_id = ?1 WHERE id = ?2", groupId, id) == 0)
                throw new PhotoLibraryException("Tag no longer exists");
        }
        tx.Commit();
    }
}
