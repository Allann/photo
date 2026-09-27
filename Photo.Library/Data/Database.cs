using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

/// <summary>Connection management and schema creation for the current library database.</summary>
public static class Database
{
    /// <summary>Message returned when the current library is flagged corrupt.</summary>
    public const string DbCorruptedMsg = "Database is corrupted. Please switch to another library.";

    static readonly object CorruptLock = new();
    static string? _corruptedDbPath;

    static bool IsPathCorrupted(string path)
    {
        lock (CorruptLock) return _corruptedDbPath == path;
    }

    public static bool IsDatabaseCorrupted()
    {
        try { return IsPathCorrupted(Storage.GetCurrentDbPath()); }
        catch (Exception e)
        {
            Log.Error($"is_database_corrupted: failed to resolve current db path: {e.Message}");
            return false;
        }
    }

    static void MarkCorrupted(string path) { lock (CorruptLock) _corruptedDbPath = path; }

    static void ClearCorrupted(string path)
    {
        lock (CorruptLock) if (_corruptedDbPath == path) _corruptedDbPath = null;
    }

    /// <summary>Check existing data pages before migrations; never modify or rebuild the database.</summary>
    static bool? DatabaseIsCorrupt(string path, out string? error)
    {
        error = null;
        try
        {
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            }.ToString());
            conn.Open();
            var result = conn.QueryRow("PRAGMA quick_check(1)", r => r.S(0));
            return result != "ok";
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 11 /* CORRUPT */ or 26 /* NOTADB */)
        {
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            return null;
        }
    }

    static bool IsCorruptionError(string err)
    {
        err = err.ToLowerInvariant();
        return err.Contains("database disk image is malformed") || err.Contains("file is not a database");
    }

    static string ConnectionString(string path) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Private,
        Pooling = true,
        DefaultTimeout = 10,
    }.ToString();

    public static void ClearConnPool() => SqliteConnection.ClearAllPools();

    /// <summary>Open a (pooled) connection to the current library database.</summary>
    public static SqliteConnection Open()
    {
        string currentPath;
        try { currentPath = Storage.GetCurrentDbPath(); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to get the database file path: {e.Message}"); }
        if (IsPathCorrupted(currentPath)) throw new PhotoLibraryException(DbCorruptedMsg);
        return OpenPath(currentPath);
    }

    public static SqliteConnection OpenPath(string path)
    {
        var conn = new SqliteConnection(ConnectionString(path));
        try
        {
            conn.Open();
            conn.ExecBatch("PRAGMA foreign_keys = ON; PRAGMA synchronous = NORMAL;");
        }
        catch (Exception e)
        {
            conn.Dispose();
            throw new PhotoLibraryException($"Failed to open database connection: {e.Message}");
        }
        return conn;
    }

    /// <summary>Create all tables if not exists, then run migrations.</summary>
    public static void CreateDb()
    {
        var path = Storage.GetCurrentDbPath();
        ClearCorrupted(path);
        if (File.Exists(path))
        {
            // An inconclusive pre-check must not abort: a read-only quick_check can fail on a
            // healthy WAL database that needs recovery after an unclean shutdown.
            switch (DatabaseIsCorrupt(path, out var err))
            {
                case true:
                    Log.Error($"create_db: corruption detected for '{path}'");
                    MarkCorrupted(path);
                    throw new PhotoLibraryException(DbCorruptedMsg);
                case null:
                    Log.Error($"create_db: integrity pre-check skipped ({err}); falling back to migration open");
                    break;
            }
        }
        try
        {
            CreateDbInternal();
        }
        catch (Exception e) when (IsCorruptionError(e.Message))
        {
            Log.Error($"create_db: database corruption detected for '{path}': {e.Message}");
            MarkCorrupted(path);
            throw new PhotoLibraryException(DbCorruptedMsg);
        }
    }

    static void TryExec(SqliteConnection conn, string sql)
    {
        try { conn.Exec(sql); } catch { /* not yet migratable */ }
    }

    // Checks first rather than letting ALTER fail, so the debugger isn't flooded with first-chance SqliteExceptions.
    static void AddColumnIfMissing(SqliteConnection conn, string table, string column, string definition)
    {
        if (Migration.TableHasColumn(conn, table, column)) return;
        try { conn.Exec($"ALTER TABLE {table} ADD COLUMN {column} {definition}"); }
        catch { /* not yet migratable */ }
    }

    static void CreateDbInternal()
    {
        using var conn = Open();
        conn.QueryRow("PRAGMA journal_mode = WAL", r => r.S(0));

        conn.ExecBatch("""
            CREATE TABLE IF NOT EXISTS albums (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                path TEXT NOT NULL,
                created_at INTEGER,
                modified_at INTEGER,
                display_order_id INTEGER,
                cover_file_id INTEGER,
                description TEXT,
                indexed INTEGER DEFAULT 0,
                total INTEGER DEFAULT 0,
                skipped_count INTEGER NOT NULL DEFAULT 0,
                skipped_size INTEGER NOT NULL DEFAULT 0,
                failed_count INTEGER NOT NULL DEFAULT 0,
                failed_size INTEGER NOT NULL DEFAULT 0,
                merged_count INTEGER NOT NULL DEFAULT 0,
                merged_size INTEGER NOT NULL DEFAULT 0,
                last_scan_time INTEGER DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS idx_albums_name ON albums(name);
            CREATE INDEX IF NOT EXISTS idx_albums_path ON albums(path);

            CREATE TABLE IF NOT EXISTS afolders (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                album_id INTEGER NOT NULL,
                name TEXT NOT NULL,
                path TEXT NOT NULL,
                created_at INTEGER,
                modified_at INTEGER,
                is_favorite INTEGER,
                is_excluded_from_search INTEGER DEFAULT 0,
                has_subfolders INTEGER,
                inode INTEGER,
                FOREIGN KEY (album_id) REFERENCES albums(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_afolders_album_id ON afolders(album_id);
            CREATE INDEX IF NOT EXISTS idx_afolders_name ON afolders(name);
            CREATE INDEX IF NOT EXISTS idx_afolders_path ON afolders(path);
            CREATE INDEX IF NOT EXISTS idx_afolders_is_favorite ON afolders(is_favorite);

            CREATE TABLE IF NOT EXISTS afiles (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                folder_id INTEGER NOT NULL,
                name TEXT NOT NULL,
                name_pinyin TEXT,
                size INTEGER NOT NULL,
                file_type INTEGER,
                format_label TEXT,
                created_at INTEGER,
                modified_at INTEGER,
                inode INTEGER,
                taken_date INTEGER,
                width INTEGER,
                height INTEGER,
                duration INTEGER,
                is_favorite INTEGER,
                rating INTEGER NOT NULL DEFAULT 0,
                culling_flag INTEGER NOT NULL DEFAULT 0,
                rotate INTEGER,
                comments TEXT,
                has_tags INTEGER,
                has_faces INTEGER DEFAULT 0,
                e_make TEXT,
                e_model TEXT,
                e_date_time TEXT,
                e_software TEXT,
                e_artist TEXT,
                e_copyright TEXT,
                e_description TEXT,
                e_lens_make TEXT,
                e_lens_model TEXT,
                e_exposure_bias TEXT,
                e_exposure_time TEXT,
                e_f_number TEXT,
                e_focal_length TEXT,
                e_iso_speed TEXT,
                e_flash TEXT,
                e_orientation INTEGER,
                gps_latitude REAL,
                gps_longitude REAL,
                gps_altitude REAL,
                geo_name TEXT,
                geo_admin1 TEXT,
                geo_admin2 TEXT,
                geo_cc TEXT,
                embeds BLOB,
                last_scan_time INTEGER DEFAULT 0,
                content_identifier TEXT,
                media_subtype TEXT,
                live_photo_video_id INTEGER,
                motion_photo_offset INTEGER,
                FOREIGN KEY (folder_id) REFERENCES afolders(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_afiles_folder_id ON afiles(folder_id);
            CREATE INDEX IF NOT EXISTS idx_afiles_name ON afiles(name);
            CREATE INDEX IF NOT EXISTS idx_afiles_name_pinyin ON afiles(name_pinyin);
            CREATE INDEX IF NOT EXISTS idx_afiles_file_type ON afiles(file_type);
            CREATE INDEX IF NOT EXISTS idx_afiles_taken_date ON afiles(taken_date);
            CREATE INDEX IF NOT EXISTS idx_afiles_gps_coordinates
                ON afiles(gps_latitude, gps_longitude)
                WHERE gps_latitude IS NOT NULL AND gps_longitude IS NOT NULL;
            CREATE INDEX IF NOT EXISTS idx_afiles_is_favorite ON afiles(is_favorite);
            CREATE INDEX IF NOT EXISTS idx_afiles_has_tags ON afiles(has_tags);
            """);

        // Older databases may be missing these columns.
        AddColumnIfMissing(conn, "afiles", "has_faces", "INTEGER DEFAULT 0");
        AddColumnIfMissing(conn, "afiles", "rating", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(conn, "afiles", "culling_flag", "INTEGER NOT NULL DEFAULT 0");
        // Image-embedding preprocessing revision and the subject classification it was tagged with.
        AddColumnIfMissing(conn, "afiles", "embeds_ver", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(conn, "afiles", "subjects_ver", "INTEGER NOT NULL DEFAULT 0");
        // Face detection for subjects (NULL = not run yet): face count and relative size of the largest face.
        AddColumnIfMissing(conn, "afiles", "subject_faces", "INTEGER");
        AddColumnIfMissing(conn, "afiles", "subject_face_scale", "REAL");

        conn.ExecBatch("""
            CREATE INDEX IF NOT EXISTS idx_afiles_rating ON afiles(rating);
            CREATE INDEX IF NOT EXISTS idx_afiles_culling_flag ON afiles(culling_flag);
            CREATE INDEX IF NOT EXISTS idx_afiles_has_faces ON afiles(has_faces);
            CREATE INDEX IF NOT EXISTS idx_afiles_make_model ON afiles(e_make, e_model);
            CREATE INDEX IF NOT EXISTS idx_afiles_lens_make_model ON afiles(e_lens_make, e_lens_model);
            CREATE INDEX IF NOT EXISTS idx_afiles_geo_name ON afiles(geo_name);
            CREATE INDEX IF NOT EXISTS idx_afiles_geo_admin1 ON afiles(geo_admin1);
            CREATE INDEX IF NOT EXISTS idx_afiles_geo_admin2 ON afiles(geo_admin2);
            CREATE INDEX IF NOT EXISTS idx_afiles_geo_cc ON afiles(geo_cc);

            CREATE TABLE IF NOT EXISTS athumbs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                file_id INTEGER NOT NULL UNIQUE,
                error_code INTEGER NOT NULL,
                thumb_data BLOB,
                thumb_key TEXT,
                thumb_mtime INTEGER,
                thumb_size INTEGER,
                updated_at INTEGER,
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_athumbs_file_id ON athumbs(file_id);
            """);
        TryExec(conn, "CREATE INDEX IF NOT EXISTS idx_athumbs_thumb_key ON athumbs(thumb_key)");

        conn.ExecBatch("""
            CREATE TABLE IF NOT EXISTS atags (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL UNIQUE
            );
            CREATE INDEX IF NOT EXISTS idx_atags_name ON atags(name);

            CREATE TABLE IF NOT EXISTS afile_tags (
                file_id INTEGER NOT NULL,
                tag_id INTEGER NOT NULL,
                PRIMARY KEY (file_id, tag_id),
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE,
                FOREIGN KEY (tag_id) REFERENCES atags(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_afile_tags_file_id ON afile_tags(file_id);
            CREATE INDEX IF NOT EXISTS idx_afile_tags_tag_id ON afile_tags(tag_id);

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
            CREATE INDEX IF NOT EXISTS idx_acollections_files_collection_added ON acollections_files(collection_id, added_at DESC, file_id);

            CREATE TABLE IF NOT EXISTS persons (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT,
                cover_face_id INTEGER,
                thumbnail BLOB,
                created_at INTEGER
            );
            """);
        AddColumnIfMissing(conn, "persons", "thumbnail", "BLOB");

        conn.ExecBatch("""
            CREATE INDEX IF NOT EXISTS idx_persons_name ON persons(name);

            CREATE TABLE IF NOT EXISTS faces (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                file_id INTEGER NOT NULL,
                bbox TEXT,
                embedding BLOB,
                person_id INTEGER,
                created_at INTEGER,
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE,
                FOREIGN KEY (person_id) REFERENCES persons(id) ON DELETE SET NULL
            );
            CREATE INDEX IF NOT EXISTS idx_faces_file_id ON faces(file_id);
            CREATE INDEX IF NOT EXISTS idx_faces_person_id ON faces(person_id);

            CREATE TABLE IF NOT EXISTS afile_subjects (
                file_id INTEGER NOT NULL,
                subject TEXT NOT NULL,
                score REAL NOT NULL,
                PRIMARY KEY (file_id, subject),
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE
            ) WITHOUT ROWID;
            CREATE INDEX IF NOT EXISTS idx_afile_subjects_subject ON afile_subjects(subject);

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
            """);

        // Run schema migrations after base tables are ensured.
        Migration.CheckAndMigrate(conn);
        conn.ExecBatch("""
            CREATE INDEX IF NOT EXISTS idx_afiles_content_identifier ON afiles(content_identifier);
            CREATE INDEX IF NOT EXISTS idx_afiles_live_photo_video_id ON afiles(live_photo_video_id);
            """);
    }
}
