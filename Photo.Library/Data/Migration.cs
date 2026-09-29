using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

/// <summary>Versioned schema migrations tracked with PRAGMA user_version.</summary>
public static class Migration
{
    sealed record Step(int Version, string Description, string Sql);

    static readonly Step[] Steps =
    [
        // v0.1.0 - initial release schema
        new(1, "Create deduplication tables", """
            CREATE TABLE IF NOT EXISTS file_hashes (
                file_id INTEGER PRIMARY KEY,
                hash TEXT NOT NULL,
                file_size INTEGER NOT NULL,
                mtime INTEGER NOT NULL,
                computed_at INTEGER NOT NULL,
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_file_hashes_hash_size ON file_hashes(hash, file_size);
            CREATE INDEX IF NOT EXISTS idx_file_hashes_mtime ON file_hashes(mtime);

            CREATE TABLE IF NOT EXISTS duplicate_groups (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                hash TEXT NOT NULL,
                file_size INTEGER NOT NULL,
                file_count INTEGER NOT NULL,
                total_size INTEGER NOT NULL,
                reviewed INTEGER NOT NULL DEFAULT 0,
                updated_at INTEGER NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS uidx_duplicate_groups_hash_size ON duplicate_groups(hash, file_size);

            CREATE TABLE IF NOT EXISTS duplicate_group_items (
                group_id INTEGER NOT NULL,
                file_id INTEGER NOT NULL,
                is_keep INTEGER NOT NULL DEFAULT 0,
                is_selected INTEGER NOT NULL DEFAULT 0,
                score REAL NOT NULL DEFAULT 0,
                PRIMARY KEY (group_id, file_id),
                FOREIGN KEY (group_id) REFERENCES duplicate_groups(id) ON DELETE CASCADE,
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_dup_items_group ON duplicate_group_items(group_id);
            CREATE INDEX IF NOT EXISTS idx_dup_items_file ON duplicate_group_items(file_id);
            """),
        // v0.1.x - RAW / format_label support
        new(2, "Add afiles.format_label column", ""),
        // v0.2.2 - thumbnail cache
        new(3, "Add thumbnail cache metadata columns", ""),
        // v0.2.2 - incremental scan foundation
        new(4, "Add last_scan_time for file and album sync", ""),
        // v0.2.4 - folder exclusion, inode, search exclusion
        new(5, "Post v0.2.2 schema updates", ""),
        // Post v0.2.4 - collections, unique folder names, Live Photo, case-insensitive index, folder scan state
        new(9, "Post v0.2.4 schema updates", ""),
        new(10, "Create visual similarity review tables", """
            CREATE TABLE IF NOT EXISTS similarity_scans (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                scope_key TEXT NOT NULL UNIQUE,
                source_version INTEGER NOT NULL,
                status TEXT NOT NULL,
                file_count INTEGER NOT NULL DEFAULT 0,
                group_count INTEGER NOT NULL DEFAULT 0,
                created_at INTEGER NOT NULL,
                completed_at INTEGER
            );
            CREATE TABLE IF NOT EXISTS similarity_groups (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                scan_id INTEGER NOT NULL,
                representative_file_id INTEGER NOT NULL,
                file_count INTEGER NOT NULL,
                latest_taken_date INTEGER NOT NULL DEFAULT 0,
                min_score REAL NOT NULL DEFAULT 0,
                max_score REAL NOT NULL DEFAULT 0,
                FOREIGN KEY (scan_id) REFERENCES similarity_scans(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_similarity_groups_scan ON similarity_groups(scan_id);
            CREATE TABLE IF NOT EXISTS similarity_group_items (
                group_id INTEGER NOT NULL,
                file_id INTEGER NOT NULL,
                score REAL NOT NULL,
                is_keep INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (group_id, file_id),
                FOREIGN KEY (group_id) REFERENCES similarity_groups(id) ON DELETE CASCADE,
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_similarity_items_group ON similarity_group_items(group_id);
            CREATE INDEX IF NOT EXISTS idx_similarity_items_file ON similarity_group_items(file_id);
            """),
        new(11, "Add file culling status", ""),
        new(12, "Cache direct subfolder state on folders", ""),
        new(13, "Persist folder filesystem identity", ""),
        new(14, "Store scan totals", ""),
        new(15, "Persist visual similarity keep state", ""),
        new(16, "Add motion photo offset", ""),
        new(17, "Add tag groups and persistent ordering", ""),
        new(18, "Album scan scope and pixel filters", ""),
        // Queue a one-time EXIF re-read of every already indexed folder (see AFile.RefreshOutdatedMetadata).
        new(19, "Refresh EXIF metadata after extraction fixes", """
            INSERT INTO folder_scan_state (folder_id, scanner, version, updated_at)
            SELECT id, 'exif_metadata', 0, CAST(strftime('%s', 'now') AS INTEGER) * 1000 FROM afolders
            WHERE true
            ON CONFLICT(folder_id, scanner) DO UPDATE SET version = 0, updated_at = excluded.updated_at;
            """),
        new(20, "Community sharing: share records and the protected Community Collection", ""),
        new(21, "Community: Share dialog choices, status read-back, Community Tags and Series", ""),
    ];

    static void MigrateUniqueAlbumFiles(SqliteConnection conn)
    {
        using var tx = conn.Tx();
        try
        {
            conn.ExecBatch("""
                CREATE TEMP TABLE duplicate_afile_map (
                    old_id INTEGER PRIMARY KEY,
                    new_id INTEGER NOT NULL
                );

                INSERT INTO duplicate_afile_map (old_id, new_id)
                SELECT a.id, duplicates.new_id
                FROM afiles a
                JOIN (
                    SELECT folder_id, name, MAX(id) AS new_id
                    FROM afiles
                    GROUP BY folder_id, name
                    HAVING COUNT(*) > 1
                ) duplicates
                  ON duplicates.folder_id = a.folder_id
                 AND duplicates.name = a.name
                WHERE a.id <> duplicates.new_id;

                UPDATE albums
                SET cover_file_id = (
                    SELECT new_id
                    FROM duplicate_afile_map
                    WHERE old_id = albums.cover_file_id
                )
                WHERE cover_file_id IN (SELECT old_id FROM duplicate_afile_map);

                UPDATE persons
                SET cover_face_id = NULL
                WHERE cover_face_id IN (
                    SELECT faces.id
                    FROM faces
                    JOIN duplicate_afile_map ON duplicate_afile_map.old_id = faces.file_id
                );

                DELETE FROM afiles
                WHERE id IN (SELECT old_id FROM duplicate_afile_map);

                DROP INDEX IF EXISTS idx_afiles_folder_id_name;
                DROP INDEX IF EXISTS uidx_afiles_folder_id_name;
                CREATE UNIQUE INDEX uidx_afiles_folder_id_name
                    ON afiles(folder_id, name);

                DROP TABLE duplicate_afile_map;
                """);
        }
        catch (Exception e) { throw new PhotoLibraryException($"Migration 9 (deduplicate album files) failed: {e.Message}"); }
        tx.Commit();
    }

    public static bool TableHasColumn(SqliteConnection conn, string table, string column) =>
        conn.Query($"PRAGMA table_info({table})", r => r.S(1))
            .Any(name => string.Equals(name, column, StringComparison.OrdinalIgnoreCase));

    static void AddColumnIfMissing(SqliteConnection conn, int version, string table, string column, string definition)
    {
        if (TableHasColumn(conn, table, column)) return;
        try { conn.Exec($"ALTER TABLE {table} ADD COLUMN {column} {definition}"); }
        catch (Exception e) { throw new PhotoLibraryException($"Migration {version} failed adding {column}: {e.Message}"); }
    }

    static void Run(SqliteConnection conn, int version, string sql)
    {
        try { conn.ExecBatch(sql); }
        catch (Exception e) { throw new PhotoLibraryException($"Migration {version} failed: {e.Message}"); }
    }

    public static void CheckAndMigrate(SqliteConnection conn)
    {
        int current = (int)conn.QueryLong("PRAGMA user_version;");
        Log.Info($"Current DB version: {current}");
        int newVersion = current;

        foreach (var m in Steps)
        {
            if (m.Version <= current) continue;
            Log.Info($"Applying migration {m.Version}: {m.Description}");

            switch (m.Version)
            {
                case 2:
                    AddColumnIfMissing(conn, 2, "afiles", "format_label", "TEXT");
                    break;
                case 3:
                    AddColumnIfMissing(conn, 3, "athumbs", "thumb_key", "TEXT");
                    AddColumnIfMissing(conn, 3, "athumbs", "thumb_mtime", "INTEGER");
                    AddColumnIfMissing(conn, 3, "athumbs", "thumb_size", "INTEGER");
                    AddColumnIfMissing(conn, 3, "athumbs", "updated_at", "INTEGER");
                    Run(conn, 3, "CREATE INDEX IF NOT EXISTS idx_athumbs_thumb_key ON athumbs(thumb_key)");
                    break;
                case 4:
                    AddColumnIfMissing(conn, 4, "afiles", "last_scan_time", "INTEGER DEFAULT 0");
                    AddColumnIfMissing(conn, 4, "albums", "last_scan_time", "INTEGER DEFAULT 0");
                    Run(conn, 4, "CREATE INDEX IF NOT EXISTS idx_afiles_last_scan_time ON afiles(last_scan_time)");
                    break;
                case 5:
                    AddColumnIfMissing(conn, 5, "afolders", "is_excluded_from_search", "INTEGER DEFAULT 0");
                    AddColumnIfMissing(conn, 5, "afiles", "inode", "INTEGER");
                    Run(conn, 5, "CREATE INDEX IF NOT EXISTS idx_afolders_is_excluded_from_search ON afolders(is_excluded_from_search)");
                    break;
                case 9:
                    Run(conn, 9, """
                        CREATE TABLE IF NOT EXISTS acollections (
                            id INTEGER PRIMARY KEY AUTOINCREMENT,
                            name TEXT NOT NULL,
                            sort_order INTEGER NOT NULL DEFAULT 0,
                            created_at INTEGER NOT NULL,
                            updated_at INTEGER NOT NULL
                        );
                        CREATE INDEX IF NOT EXISTS idx_acollections_sort ON acollections(sort_order, id);

                        CREATE TABLE IF NOT EXISTS acollections_files (
                            collection_id INTEGER NOT NULL,
                            file_id INTEGER NOT NULL,
                            added_at INTEGER NOT NULL,
                            PRIMARY KEY (collection_id, file_id),
                            FOREIGN KEY (collection_id) REFERENCES acollections(id) ON DELETE CASCADE,
                            FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE
                        );
                        CREATE INDEX IF NOT EXISTS idx_acollections_files_file ON acollections_files(file_id);
                        CREATE INDEX IF NOT EXISTS idx_acollections_files_collection_added
                            ON acollections_files(collection_id, added_at DESC, file_id);
                        """);
                    MigrateUniqueAlbumFiles(conn);
                    AddColumnIfMissing(conn, 9, "afiles", "content_identifier", "TEXT");
                    AddColumnIfMissing(conn, 9, "afiles", "media_subtype", "TEXT");
                    AddColumnIfMissing(conn, 9, "afiles", "live_photo_video_id", "INTEGER");
                    Run(conn, 9, """
                        CREATE INDEX IF NOT EXISTS idx_afiles_content_identifier ON afiles(content_identifier);
                        CREATE INDEX IF NOT EXISTS idx_afiles_live_photo_video_id ON afiles(live_photo_video_id);
                        CREATE INDEX IF NOT EXISTS idx_afiles_folder_name_nocase
                            ON afiles(folder_id, name COLLATE NOCASE);
                        CREATE TABLE IF NOT EXISTS folder_scan_state (
                            folder_id INTEGER NOT NULL,
                            scanner TEXT NOT NULL,
                            version INTEGER NOT NULL DEFAULT 0,
                            updated_at INTEGER NOT NULL,
                            PRIMARY KEY (folder_id, scanner),
                            FOREIGN KEY (folder_id) REFERENCES afolders(id) ON DELETE CASCADE
                        );
                        CREATE INDEX IF NOT EXISTS idx_folder_scan_state_scanner_version
                            ON folder_scan_state(scanner, version);
                        """);
                    break;
                case 11:
                    AddColumnIfMissing(conn, 11, "afiles", "culling_flag", "INTEGER NOT NULL DEFAULT 0");
                    Run(conn, 11, "CREATE INDEX IF NOT EXISTS idx_afiles_culling_flag ON afiles(culling_flag)");
                    break;
                case 12:
                    AddColumnIfMissing(conn, 12, "afolders", "has_subfolders", "INTEGER");
                    break;
                case 13:
                    AddColumnIfMissing(conn, 13, "afolders", "inode", "INTEGER");
                    Run(conn, 13, "CREATE INDEX IF NOT EXISTS idx_afolders_album_inode ON afolders(album_id, inode)");
                    break;
                case 14:
                    foreach (var column in new[] { "skipped_count", "skipped_size", "failed_count", "failed_size", "merged_count", "merged_size" })
                        AddColumnIfMissing(conn, 14, "albums", column, "INTEGER NOT NULL DEFAULT 0");
                    break;
                case 15:
                    if (!TableHasColumn(conn, "similarity_group_items", "is_keep"))
                    {
                        AddColumnIfMissing(conn, 15, "similarity_group_items", "is_keep", "INTEGER NOT NULL DEFAULT 0");
                        Run(conn, 15, """
                            UPDATE similarity_group_items
                            SET is_keep = 1
                            WHERE EXISTS (
                                SELECT 1
                                FROM similarity_groups g
                                WHERE g.id = similarity_group_items.group_id
                                  AND g.representative_file_id = similarity_group_items.file_id
                            );
                            """);
                    }
                    break;
                case 16:
                    AddColumnIfMissing(conn, 16, "afiles", "motion_photo_offset", "INTEGER");
                    break;
                case 17:
                    MigrateTagGroups(conn);
                    break;
                case 18:
                    using (var tx = conn.Tx())
                    {
                        foreach (var (column, definition) in new[]
                        {
                            ("file_types", "INTEGER NOT NULL DEFAULT 7"),
                            ("small_image_filter", "INTEGER NOT NULL DEFAULT 0"),
                            ("excluded_folders", "TEXT NOT NULL DEFAULT '[]'"),
                        })
                        {
                            if (!TableHasColumn(conn, "albums", column))
                                conn.Exec($"ALTER TABLE albums ADD COLUMN {column} {definition}");
                        }
                        tx.Commit();
                    }
                    break;
                case 20:
                    AddColumnIfMissing(conn, 20, "acollections", "kind", "TEXT");
                    Run(conn, 20, CommunityShares.SchemaSql);
                    break;
                case 21:
                    try { CommunityShares.Migrate21(conn); }
                    catch (Exception e) { throw new PhotoLibraryException($"Migration 21 failed: {e.Message}"); }
                    break;
                default:
                    if (!string.IsNullOrWhiteSpace(m.Sql)) Run(conn, m.Version, m.Sql);
                    break;
            }
            newVersion = m.Version;
        }

        if (newVersion > current)
        {
            try { conn.ExecBatch($"PRAGMA user_version = {newVersion};"); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to update user_version: {e.Message}"); }
            Log.Info($"Database successfully migrated to version {newVersion}");
        }
        else
        {
            Log.Info("Database is up to date.");
        }
    }

    /// <summary>Idempotent and atomic, including when a previous migration run was interrupted.</summary>
    public static void MigrateTagGroups(SqliteConnection conn)
    {
        using var tx = conn.Tx();
        conn.ExecBatch("""
            CREATE TABLE IF NOT EXISTS atag_groups (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL COLLATE NOCASE UNIQUE,
                sort_order INTEGER NOT NULL DEFAULT 0,
                is_default INTEGER NOT NULL DEFAULT 0 CHECK(is_default IN (0, 1))
            );
            CREATE UNIQUE INDEX IF NOT EXISTS idx_atag_groups_default
                ON atag_groups(is_default) WHERE is_default = 1;
            INSERT INTO atag_groups(name, is_default)
                SELECT 'Default', 1 WHERE NOT EXISTS (SELECT 1 FROM atag_groups WHERE is_default = 1);
            """);
        if (!TableHasColumn(conn, "atags", "group_id"))
            conn.ExecBatch("ALTER TABLE atags ADD COLUMN group_id INTEGER REFERENCES atag_groups(id);");
        conn.ExecBatch("""
            UPDATE atags SET group_id = (SELECT id FROM atag_groups WHERE is_default = 1)
                WHERE group_id IS NULL;
            CREATE INDEX IF NOT EXISTS idx_atags_group_id ON atags(group_id);
            CREATE TRIGGER IF NOT EXISTS protect_default_tag_group_delete BEFORE DELETE ON atag_groups
            WHEN OLD.is_default = 1 BEGIN SELECT RAISE(ABORT, 'Cannot delete Default'); END;
            CREATE TRIGGER IF NOT EXISTS protect_default_tag_group_update BEFORE UPDATE ON atag_groups
            WHEN NEW.is_default != OLD.is_default OR (OLD.is_default = 1 AND NEW.name != OLD.name)
            BEGIN SELECT RAISE(ABORT, 'Cannot rename or replace Default'); END;
            CREATE TRIGGER IF NOT EXISTS assign_default_tag_group AFTER INSERT ON atags
            WHEN NEW.group_id IS NULL BEGIN UPDATE atags
            SET group_id = (SELECT id FROM atag_groups WHERE is_default = 1) WHERE id = NEW.id; END;
            CREATE TRIGGER IF NOT EXISTS require_tag_group BEFORE UPDATE OF group_id ON atags
            WHEN NEW.group_id IS NULL BEGIN SELECT RAISE(ABORT, 'Tag group is required'); END;
            """);
        tx.Commit();
    }
}
