using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Photo.Library.Core;

namespace Photo.Library.Data;

public sealed class ATimeLine
{
    public int? Year { get; set; }
    public int? Month { get; set; }
    public int? Date { get; set; }
    /// <summary>Row index in the sorted file list.</summary>
    public long Position { get; set; }
}

/// <summary>A restriction on when a file was taken (or created/modified, per the calendar sort).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Between), "between")]
[JsonDerivedType(typeof(OnThisDay), "onThisDay")]
public abstract record DateFilter
{
    /// <summary>The half-open range [Start, End).</summary>
    public sealed record Between : DateFilter
    {
        public DateTimeOffset Start { get; }
        public DateTimeOffset End { get; }

        public Between(DateTimeOffset start, DateTimeOffset end)
        {
            if (end <= start) throw new ArgumentException("End must be after start.", nameof(end));
            (Start, End) = (start, end);
        }
    }

    /// <summary>Taken on today's month and day, in any year.</summary>
    public sealed record OnThisDay : DateFilter;
}

[CamelCase]
public sealed class QueryParams
{
    public string SearchFileName { get; set; } = "";
    public long SearchFileType { get; set; }
    public long SortType { get; set; }
    public long SortOrder { get; set; }
    public long RandomSeed { get; set; }
    public string SearchAllSubfolders { get; set; } = "";
    public string SearchFolder { get; set; } = "";
    public DateFilter? Date { get; set; }
    /// <summary>0=taken asc ... 5=modified desc (sort / 2 selects the column).</summary>
    public long CalendarSort { get; set; }
    /// <summary>0=name asc, 1=name desc, 2=date asc, 3=date desc.</summary>
    public long FolderSort { get; set; }
    /// <summary>0=name asc, 1=name desc, 2=count asc, 3=count desc.</summary>
    public long CategorySort { get; set; }
    public string Make { get; set; } = "";
    public string Model { get; set; } = "";
    public string LensMake { get; set; } = "";
    public string LensModel { get; set; } = "";
    public string LocationAdmin1 { get; set; } = "";
    public string LocationName { get; set; } = "";
    public bool IsFavorite { get; set; }
    public long Rating { get; set; }
    public long CullingFlag { get; set; } = -1;
    public TagId? TagId { get; set; }
    public TagGroupId? TagGroupId { get; set; }
    public PersonId? PersonId { get; set; }
    /// <summary>A subject id from <see cref="Photo.Library.Services.SubjectTaxonomy"/>; empty for no subject filter.</summary>
    public string Subject { get; set; } = "";
    public GeoBounds? GpsBounds { get; set; }
    public long GroupBy { get; set; }
}

[CamelCase]
public sealed class SmartRule
{
    public string Id { get; set; } = "";
    public string Field { get; set; } = "";
    public string Operator { get; set; } = "";
    public JsonNode? Value { get; set; }
}

[CamelCase]
public sealed class SmartQueryParams
{
    public int Version { get; set; } = 1;
    public string Match { get; set; } = "all";
    public List<SmartRule> Rules { get; set; } = [];
    public long SortType { get; set; }
    public long SortOrder { get; set; }
    public long RandomSeed { get; set; }
    public long CalendarSort { get; set; }
    public long FolderSort { get; set; }
    public long CategorySort { get; set; }
    public long GroupBy { get; set; }
    public GeoBounds? GpsBounds { get; set; }
}

[CamelCase]
public sealed class GroupedQueryResult
{
    public List<GroupedQueryRow> Rows { get; set; } = [];
    public List<GroupedQueryGroup> Groups { get; set; } = [];
    public long TotalItemCount { get; set; }
    public long TotalRowCount { get; set; }
    public long TotalSize { get; set; }
}

[CamelCase]
public sealed class GroupedQueryGroup
{
    public string GroupId { get; set; } = "";
    public string Label { get; set; } = "";
    public long Count { get; set; }
    public long Size { get; set; }
    public long RowIndex { get; set; }
}

/// <summary>Internally tagged union: {"type":"group",...} or {"type":"item",...}.</summary>
[CamelCase]
public sealed class GroupedQueryRow
{
    public string Type { get; set; } = "group";
    public string RowId { get; set; } = "";
    public string GroupId { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Label { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? Count { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? Size { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? FileIndex { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AFile? File { get; set; }
}

[CamelCase]
public sealed class ImageSearchParams
{
    public string SearchText { get; set; } = "";
    public FileId? FileId { get; set; }
    public float Threshold { get; set; }
    /// <summary>File type bitmask (0=all, 1=image, 2=video, 4=raw).</summary>
    public long FileType { get; set; }
}

public sealed partial class AFile
{
    sealed record QueryGroup(string Id, string Label, long Count, long Size);

    const long GroupByFolderPath = 1;
    const long GroupByDateDay = 2;
    const long GroupByDateMonth = 3;
    const long GroupByRating = 4;
    const long GroupByLocation = 5;
    const long GroupByCamera = 6;
    const long GroupByLens = 7;
    const long GroupByDateYear = 8;
    const long GroupByFileType = 9;
    const long GroupByCulling = 10;

    // ------------------------------------------------------------------------------------
    // Standard search queries
    // ------------------------------------------------------------------------------------

    /// <summary>Builds (joins, where, params) for a browse/search query.</summary>
    internal static (string Joins, string Where, List<object?> Params) BuildSearchQueryParts(QueryParams p)
    {
        var joins = new List<string>();
        var conditions = new List<string> { LivePhotoCompanionExclusionCondition() };
        var args = new List<object?>();

        var inaccessible = Utils.InaccessibleAlbumIds();
        if (inaccessible.Count > 0) conditions.Add($"b.album_id NOT IN ({string.Join(",", inaccessible)})");

        if (p.SearchFileName.Length > 0)
        {
            conditions.Add("(a.name LIKE ? COLLATE NOCASE OR a.comments LIKE ? COLLATE NOCASE)");
            var pattern = $"%{p.SearchFileName}%";
            args.Add(pattern);
            args.Add(pattern);
        }

        if (BuildFileTypeCondition(p.SearchFileType) is { } ft) conditions.Add(ft);

        AppendAlbumFilter(conditions);

        if (p.SearchAllSubfolders.Length > 0)
        {
            conditions.Add("(b.path = ? OR b.path LIKE ? ESCAPE '\\')");
            args.Add(p.SearchAllSubfolders);
            args.Add(SqlPatterns.SubtreeLikePattern(p.SearchAllSubfolders));
        }

        if (p.SearchFolder.Length > 0)
        {
            conditions.Add("(b.path = ?)");
            args.Add(p.SearchFolder);
        }

        if (p.Date is DateFilter.Between range)
        {
            var dateCol = (p.CalendarSort / 2) switch { 1 => "a.created_at", 2 => "a.modified_at", _ => "a.taken_date" };
            conditions.Add($"{dateCol} >= ? AND {dateCol} < ?");
            args.Add(range.Start);
            args.Add(range.End);
        }
        else if (p.Date is DateFilter.OnThisDay)
        {
            // "On This Day": photos taken on the same month and day as today.
            conditions.Add("strftime('%m-%d', a.taken_date, 'unixepoch', 'localtime') = ?");
            args.Add(DateTime.Now.ToString("MM-dd"));
        }

        if (p.Make.Length > 0)
        {
            conditions.Add("UPPER(a.e_make) = UPPER(?)");
            args.Add(p.Make);
            if (p.Model.Length > 0) { conditions.Add("a.e_model = ?"); args.Add(p.Model); }
        }

        if (p.LensMake.Length > 0)
        {
            conditions.Add("UPPER(a.e_lens_make) = UPPER(?)");
            args.Add(p.LensMake);
            if (p.LensModel.Length > 0) { conditions.Add("a.e_lens_model = ?"); args.Add(p.LensModel); }
        }

        if (p.LocationAdmin1.Length > 0)
        {
            conditions.Add("a.geo_admin1 = ?");
            args.Add(p.LocationAdmin1);
            if (p.LocationName.Length > 0) { conditions.Add("a.geo_name = ?"); args.Add(p.LocationName); }
        }

        AppendGpsBounds(conditions, args, p.GpsBounds);

        if (p.IsFavorite) conditions.Add("a.is_favorite = 1");

        if (p.Rating == -2) conditions.Add("a.rating > 0");
        else if (p.Rating == 0) conditions.Add("(a.rating = 0 OR a.rating IS NULL)");
        else if (p.Rating > 0) { conditions.Add("a.rating = ?"); args.Add(p.Rating); }

        if (p.CullingFlag is >= 0 and <= 2)
        {
            conditions.Add("COALESCE(a.culling_flag, 0) = ?");
            args.Add(p.CullingFlag);
        }

        if (p.TagGroupId is not null)
        {
            conditions.Add("EXISTS (SELECT 1 FROM afile_tags ft JOIN atags t ON t.id = ft.tag_id WHERE ft.file_id = a.id AND t.group_id = ?)");
            args.Add(p.TagGroupId);
        }
        if (p.TagId is not null)
        {
            joins.Add("INNER JOIN afile_tags at ON a.id = at.file_id");
            conditions.Add("at.tag_id = ?");
            args.Add(p.TagId);
        }

        if (p.PersonId is not null)
        {
            joins.Add("INNER JOIN faces f ON a.id = f.file_id");
            conditions.Add("f.person_id = ?");
            args.Add(p.PersonId);
        }

        if (p.Subject.Length > 0)
        {
            conditions.Add("EXISTS (SELECT 1 FROM afile_subjects fs WHERE fs.file_id = a.id AND fs.subject = ?)");
            args.Add(p.Subject);
        }

        conditions.Add(SearchExclusionCondition("b"));

        var joinsClause = joins.Count > 0 ? " " + string.Join(" ", joins) : "";
        var whereClause = conditions.Count > 0 ? " WHERE " + string.Join(" AND ", conditions) : "";
        return (joinsClause, whereClause, args);
    }

    static void AppendGpsBounds(List<string> conditions, List<object?> args, GeoBounds? bounds)
    {
        if (bounds is not { } b) return;
        conditions.Add("a.gps_latitude BETWEEN ? AND ?");
        args.Add(b.MinLatitude);
        args.Add(b.MaxLatitude);
        conditions.Add(b.CrossesAntimeridian
            ? "(a.gps_longitude >= ? OR a.gps_longitude <= ?)"
            : "a.gps_longitude BETWEEN ? AND ?");
        args.Add(b.MinLongitude);
        args.Add(b.MaxLongitude);
    }

    public static (long Count, long Sum) GetQueryCountAndSum(QueryParams p)
    {
        var (joins, where, args) = BuildSearchQueryParts(p);
        var sql = p.PersonId is not null
            // Subquery with GROUP BY handles duplicate rows when joining faces.
            ? $"""
              SELECT COUNT(*), SUM(size) FROM (SELECT a.id, a.size FROM afiles a
              LEFT JOIN afolders b ON a.folder_id = b.id
              LEFT JOIN albums c ON b.album_id = c.id
              {joins}{where} GROUP BY a.id)
              """
            : CountQuery + joins + where;
        return QueryCountAndSum(sql, args);
    }

    public static List<AFile> GetQueryFiles(QueryParams p, long offset, long limit)
    {
        var (joins, where, args) = BuildSearchQueryParts(p);
        var query = BaseQueryCached.Value + joins + where;
        if (p.PersonId is not null) query += " GROUP BY a.id";
        query += $" ORDER BY {BuildOrderClause(p)}";
        // A non-positive limit returns the complete result set.
        query += " LIMIT ? OFFSET ?";
        args.Add(limit > 0 ? limit : -1);
        args.Add(offset);
        return QueryFiles(query, args);
    }

    static (string GroupIdExpr, string SortExpr)? GroupKeyAndSortExpr(long groupBy, long calendarSort)
    {
        var dateCol = (calendarSort / 2) switch { 1 => "a.created_at", 2 => "a.modified_at", _ => "a.taken_date" };
        switch (groupBy)
        {
            case GroupByFolderPath:
                return ("COALESCE(b.path, 'unknown-folder')", "COALESCE(b.modified_at, b.created_at, 0)");
            case GroupByDateDay:
            {
                var bucket = $"strftime('%s', date({dateCol}, 'unixepoch', 'localtime'), 'utc')";
                return ($"CASE WHEN {dateCol} IS NULL THEN 'unknown-date' ELSE CAST({bucket} AS TEXT) END", "0");
            }
            case GroupByDateMonth:
            {
                var bucket = $"strftime('%s', date({dateCol}, 'unixepoch', 'localtime', 'start of month'), 'utc')";
                return ($"CASE WHEN {dateCol} IS NULL THEN 'unknown-month' ELSE CAST({bucket} AS TEXT) END", "0");
            }
            case GroupByDateYear:
            {
                var bucket = $"strftime('%s', date({dateCol}, 'unixepoch', 'localtime', 'start of year'), 'utc')";
                return ($"CASE WHEN {dateCol} IS NULL THEN 'unknown-year' ELSE CAST({bucket} AS TEXT) END", "0");
            }
            case GroupByRating:
                return ("CAST(COALESCE(a.rating, 0) AS TEXT)", "0");
            case GroupByLocation:
                return ("CASE WHEN COALESCE(a.geo_name, a.geo_admin1, a.geo_cc, '') = '' THEN 'unknown-location' ELSE COALESCE(a.geo_name, a.geo_admin1, a.geo_cc) END",
                    "COALESCE(a.geo_cc, '')");
            case GroupByCamera:
                return ("CASE WHEN TRIM(COALESCE(a.e_make, '') || ' ' || COALESCE(a.e_model, '')) = '' THEN 'unknown-camera' ELSE TRIM(COALESCE(a.e_make, '') || ' ' || COALESCE(a.e_model, '')) END",
                    "COALESCE(a.e_model, '')");
            case GroupByLens:
                return ("CASE WHEN COALESCE(a.e_lens_model, '') = '' THEN 'unknown-lens' ELSE a.e_lens_model END",
                    "COALESCE(a.e_lens_model, '')");
            case GroupByFileType:
                return ("CASE a.file_type WHEN 1 THEN 'image' WHEN 3 THEN 'raw' WHEN 2 THEN 'video' ELSE 'other' END", "0");
            case GroupByCulling:
                return ("CAST(COALESCE(a.culling_flag, 0) AS TEXT)", "0");
            default:
                return null;
        }
    }

    static string GroupOrderClauseValues(long groupBy, long folderSort, long calendarSort, long categorySort)
    {
        switch (groupBy)
        {
            case GroupByDateDay or GroupByDateMonth or GroupByDateYear:
                return $"CAST(group_id AS INTEGER) {(calendarSort % 2 == 1 ? "DESC" : "ASC")}, label COLLATE NOCASE ASC";
            case GroupByFolderPath:
                return folderSort switch
                {
                    1 => "label COLLATE NOCASE DESC",
                    2 => "MAX(group_sort) ASC, label COLLATE NOCASE ASC",
                    3 => "MAX(group_sort) DESC, label COLLATE NOCASE ASC",
                    _ => "label COLLATE NOCASE ASC",
                };
            case GroupByRating:
                return "CAST(group_id AS INTEGER) DESC";
            case GroupByFileType:
                return "CASE group_id WHEN 'image' THEN 0 WHEN 'raw' THEN 1 WHEN 'video' THEN 2 ELSE 3 END";
            case GroupByCulling:
                return "CASE group_id WHEN '1' THEN 0 WHEN '2' THEN 1 ELSE 2 END";
            case GroupByLocation or GroupByCamera or GroupByLens:
                return categorySort switch
                {
                    1 => "CASE WHEN group_id LIKE 'unknown-%' THEN 1 ELSE 0 END, MAX(group_sort) COLLATE NOCASE DESC, label COLLATE NOCASE DESC",
                    2 => "CASE WHEN group_id LIKE 'unknown-%' THEN 1 ELSE 0 END, COUNT(*) ASC, label COLLATE NOCASE ASC",
                    3 => "CASE WHEN group_id LIKE 'unknown-%' THEN 1 ELSE 0 END, COUNT(*) DESC, label COLLATE NOCASE ASC",
                    _ => "CASE WHEN group_id LIKE 'unknown-%' THEN 1 ELSE 0 END, MAX(group_sort) COLLATE NOCASE ASC, label COLLATE NOCASE ASC",
                };
            default:
                return "group_id ASC, label COLLATE NOCASE ASC";
        }
    }

    static string GroupOrderClause(QueryParams p) =>
        GroupOrderClauseValues(p.GroupBy, p.FolderSort, p.CalendarSort, p.CategorySort);

    static string SmartGroupOrderClause(SmartQueryParams p) =>
        GroupOrderClauseValues(p.GroupBy, p.FolderSort, p.CalendarSort, p.CategorySort);

    static List<QueryGroup> RunGroupQuery(string groupIdExpr, string sortExpr, string extraJoin, string joins,
        string where, string orderClause, IReadOnlyList<object?> args)
    {
        var sql = $"""
            SELECT group_id, group_id AS label, COUNT(*), COALESCE(SUM(size), 0)
             FROM (
                SELECT DISTINCT a.id, a.size, {groupIdExpr} AS group_id, {sortExpr} AS group_sort
                FROM afiles a
                LEFT JOIN afolders b ON a.folder_id = b.id
                LEFT JOIN albums c ON b.album_id = c.id
                {extraJoin}{joins}{where}
             )
             GROUP BY group_id
             ORDER BY {orderClause}
            """;
        using var conn = Database.Open();
        return conn.Query(sql, r => new QueryGroup(r.S(0), r.S(1), r.L(2), r.L(3)), args.ToArray());
    }

    static List<QueryGroup> QueryGroups(QueryParams p)
    {
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, sortExpr)) return [];
        var (joins, where, args) = BuildSearchQueryParts(p);
        return RunGroupQuery(groupIdExpr, sortExpr, "", joins, where, GroupOrderClause(p), args);
    }

    static List<AFile> GetQueryFilesInGroup(QueryParams p, string groupId, long offset, long limit)
    {
        if (limit <= 0) return [];
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, _)) return [];
        var (joins, where, args) = BuildSearchQueryParts(p);
        var query = BaseQueryCached.Value + joins + where;
        query += where.Length == 0 ? $" WHERE {groupIdExpr} = ?" : $" AND {groupIdExpr} = ?";
        args.Add(groupId);
        query += " GROUP BY a.id";
        query += $" ORDER BY {BuildOrderClause(p)}";
        query += " LIMIT ? OFFSET ?";
        args.Add(limit);
        args.Add(offset);
        return QueryFiles(query, args);
    }

    static GroupedQueryResult BuildGroupedQueryResult(List<QueryGroup> groups, long offset, long limit,
        Func<QueryGroup, long, long, List<AFile>> getFilesInGroup)
    {
        long totalItemCount = groups.Sum(g => g.Count);
        long totalSize = groups.Sum(g => g.Size);
        long totalRowCount = totalItemCount + groups.Count;
        var groupedGroups = new List<GroupedQueryGroup>(groups.Count);
        long groupRowCursor = 0;
        foreach (var g in groups)
        {
            groupedGroups.Add(new GroupedQueryGroup
            {
                GroupId = g.Id, Label = g.Label, Count = g.Count, Size = g.Size, RowIndex = groupRowCursor,
            });
            groupRowCursor += g.Count + 1;
        }

        long start = Math.Max(offset, 0);
        long end = limit <= 0 ? start : Math.Min(start + limit, totalRowCount);
        var rows = new List<GroupedQueryRow>();
        long rowCursor = 0, fileIndexCursor = 0;

        foreach (var g in groups)
        {
            long headerRow = rowCursor;
            long fileRowsStart = headerRow + 1;
            long fileRowsEnd = fileRowsStart + g.Count;

            if (headerRow >= start && headerRow < end)
            {
                rows.Add(new GroupedQueryRow
                {
                    Type = "group", RowId = $"group-row-{g.Id}", GroupId = g.Id, Label = g.Label, Count = g.Count, Size = g.Size,
                });
            }

            long overlapStart = Math.Max(start, fileRowsStart);
            long overlapEnd = Math.Min(end, fileRowsEnd);
            if (overlapStart < overlapEnd)
            {
                long groupFileOffset = overlapStart - fileRowsStart;
                long groupFileLimit = overlapEnd - overlapStart;
                var files = getFilesInGroup(g, groupFileOffset, groupFileLimit);
                for (int i = 0; i < files.Count; i++)
                {
                    long fileIndex = fileIndexCursor + groupFileOffset + i;
                    long rowKey = files[i].Id?.Value ?? fileIndex;
                    rows.Add(new GroupedQueryRow
                    {
                        Type = "item", RowId = $"item-row-{rowKey}", GroupId = g.Id, FileIndex = fileIndex, File = files[i],
                    });
                }
            }

            rowCursor = fileRowsEnd;
            fileIndexCursor += g.Count;
            if (rowCursor >= end) break;
        }

        return new GroupedQueryResult
        {
            Rows = rows,
            Groups = groupedGroups,
            TotalItemCount = totalItemCount,
            TotalRowCount = totalRowCount,
            TotalSize = totalSize,
        };
    }

    public static GroupedQueryResult GetGroupedQueryRows(QueryParams p, long offset, long limit) =>
        BuildGroupedQueryResult(QueryGroups(p), offset, limit,
            (g, o, l) => GetQueryFilesInGroup(p, g.Id, o, l));

    public static List<FileId> GetGroupFileIds(QueryParams p, string groupId)
    {
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, _)) return [];
        var (joins, where, args) = BuildSearchQueryParts(p);
        var query = $"""
            SELECT a.id
             FROM afiles a
             LEFT JOIN afolders b ON a.folder_id = b.id
             LEFT JOIN albums c ON b.album_id = c.id
             {joins}{where}
            """;
        query += where.Length == 0 ? $" WHERE {groupIdExpr} = ?" : $" AND {groupIdExpr} = ?";
        args.Add(groupId);
        query += " GROUP BY a.id";
        query += $" ORDER BY {BuildOrderClause(p)}";
        return QueryFileIds(query, args);
    }

    /// <summary>Resolve a file's index in the flattened grouped result.</summary>
    public static long? GetGroupedFilePosition(QueryParams p, FileId fileId)
    {

        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, _)) return null;
        var (joins, where, args) = BuildSearchQueryParts(p);
        var query = $"""
            SELECT {groupIdExpr}
             FROM afiles a
             LEFT JOIN afolders b ON a.folder_id = b.id
             LEFT JOIN albums c ON b.album_id = c.id
             {joins}{where}
            """;
        query += where.Length == 0 ? " WHERE a.id = ?" : " AND a.id = ?";
        args.Add(fileId);

        string? groupId;
        using (var conn = Database.Open())
            groupId = conn.QueryRowOpt(query, r => r.S(0), args.ToArray());
        if (groupId is null) return null;

        var groups = QueryGroups(p);
        int groupIndex = groups.FindIndex(g => g.Id == groupId);
        if (groupIndex < 0) return null;
        long preceding = groups.Take(groupIndex).Sum(g => g.Count);
        var ids = GetGroupFileIds(p, groupId);
        int index = ids.IndexOf(fileId);
        return index < 0 ? null : preceding + index;
    }

    public static List<FileId> GetQueryFileIds(QueryParams p)
    {
        var (joins, where, args) = BuildSearchQueryParts(p);
        var query = $"""
            SELECT a.id
             FROM afiles a
             LEFT JOIN afolders b ON a.folder_id = b.id
             LEFT JOIN albums c ON b.album_id = c.id
             {joins}{where}
            """;
        if (p.PersonId is not null) query += " GROUP BY a.id";
        query += $" ORDER BY {BuildOrderClause(p)}";
        return QueryFileIds(query, args);
    }

    static string BuildOrderClauseValues(long sortType, long sortOrder, long randomSeed)
    {
        var dir = sortOrder == 1 ? "DESC" : "ASC";
        switch (sortType)
        {
            case 0: return $"a.taken_date {dir}, a.id {dir}";
            case 1: return $"a.created_at {dir}, a.id {dir}";
            case 2: return $"a.modified_at {dir}, a.id {dir}";
            case 3: return $"a.name_pinyin {dir}, a.id {dir}";
            case 4: return $"a.size {dir}, a.id {dir}";
            case 5: return $"a.width {dir}, a.height {dir}, a.id {dir}";
            case 6: return $"a.duration {dir}, a.id {dir}";
            case 7:
            {
                // A seed makes random order stable across one virtualized result set.
                // SQLite has no XOR; (x | y) - (x & y) is XOR for non-negative values.
                const string idHash = "((a.id * 1103515245 + 12345) & 2147483647)";
                long seed = ((randomSeed % 2_147_483_647) + 2_147_483_647) % 2_147_483_647;
                return $"((({idHash} | {seed}) - ({idHash} & {seed}))), a.id";
            }
            case 9: return "a.id ASC"; // internal: stable append order during scanning
            default: return $"a.taken_date {dir}, a.id {dir}";
        }
    }

    static string BuildOrderClause(QueryParams p) => BuildOrderClauseValues(p.SortType, p.SortOrder, p.RandomSeed);

    public static long? GetQueryFilePosition(QueryParams p, FileId fileId)
    {

        var (joins, where, args) = BuildSearchQueryParts(p);
        var query = $"""
            WITH ranked_files AS (
                SELECT
                    a.id,
                    ROW_NUMBER() OVER (ORDER BY {BuildOrderClause(p)}) - 1 AS position
                FROM afiles a
                LEFT JOIN afolders b ON a.folder_id = b.id
                LEFT JOIN albums c ON b.album_id = c.id
                {joins}
                {where}
                {(p.PersonId is not null ? " GROUP BY a.id" : "")}
            )
            SELECT position FROM ranked_files WHERE id = ?
            """;
        args.Add(fileId);
        using var conn = Database.Open();
        return conn.QueryRowOpt(query, r => (long?)r.L(0), args.ToArray());
    }

    static (string Field, string Year, string Month, string Date) TimelineExprs(long sortType)
    {
        var col = sortType switch { 1 => "a.created_at", 2 => "a.modified_at", _ => "a.taken_date" };
        return (col,
            $"CAST(strftime('%Y', {col}, 'unixepoch', 'localtime') AS INTEGER)",
            $"CAST(strftime('%m', {col}, 'unixepoch', 'localtime') AS INTEGER)",
            $"CAST(strftime('%d', {col}, 'unixepoch', 'localtime') AS INTEGER)");
    }

    static List<ATimeLine> RunTimeline(string query, IReadOnlyList<object?> args)
    {
        using var conn = Database.Open();
        return conn.Query(query, r => new ATimeLine { Year = r.IN(0), Month = r.IN(1), Date = r.IN(2), Position = r.L(3) },
            args.ToArray());
    }

    /// <summary>Timeline markers for the scrollbar (time-based sorts only).</summary>
    public static List<ATimeLine> GetQueryTimeLine(QueryParams p)
    {
        if (p.SortType > 2) return [];
        var (joins, where, args) = BuildSearchQueryParts(p);
        var (field, year, month, date) = TimelineExprs(p.SortType);
        var order = p.SortOrder == 0 ? "ASC" : "DESC";
        var query = $"""
            WITH ranked_files AS (
                SELECT
                    ROW_NUMBER() OVER (ORDER BY {field} {order}) - 1 AS position,
                    {year} AS year,
                    {month} AS month,
                    {date} AS date
                FROM afiles a
                LEFT JOIN afolders b ON a.folder_id = b.id
                {joins}
                {where}
            )
            SELECT year, month, date, MIN(position) as position
            FROM ranked_files
            WHERE year IS NOT NULL
            GROUP BY year, month, date
            ORDER BY position ASC
            """;
        return RunTimeline(query, args);
    }

    public static List<(string Date, long Count)> GetTakenDates(long sort)
    {
        var dateCol = (sort / 2) switch { 1 => "a.created_at", 2 => "a.modified_at", _ => "a.taken_date" };
        var order = sort % 2 == 0 ? "ASC" : "DESC";
        var dateExpr = $"strftime('%Y-%m-%d', {dateCol}, 'unixepoch', 'localtime')";
        var query = $"""
            SELECT {dateExpr} AS group_date, COUNT(1)
            FROM afiles a
            JOIN afolders b ON a.folder_id = b.id
            WHERE {dateCol} IS NOT NULL AND {dateCol} >= 86400 AND {LivePhotoCompanionExclusionCondition()}{InaccessibleAlbumFilter("b")}{AlbumFilterSql("a")} AND {SearchExclusionCondition("b")}
            GROUP BY {dateExpr}
            ORDER BY group_date {order}
            """;
        using var conn = Database.Open();
        return conn.Query(query, r => (r.S(0), r.L(1)));
    }

    // ------------------------------------------------------------------------------------
    // Collection-scoped queries
    // ------------------------------------------------------------------------------------

    public static (long Count, long Sum) GetCollectionCountAndSum(CollectionId collectionId, QueryParams p)
    {
        var (joins, where, args) = BuildSearchQueryParts(p);
        where = AppendCondition(where, "cf.collection_id = ?");
        const string collectionJoin = " INNER JOIN acollections_files cf ON a.id = cf.file_id";
        var sql = p.PersonId is not null
            ? $"""
              SELECT COUNT(*), SUM(size) FROM (SELECT a.id, a.size FROM afiles a
              LEFT JOIN afolders b ON a.folder_id = b.id
              LEFT JOIN albums c ON b.album_id = c.id
              {collectionJoin}{joins}{where} GROUP BY a.id)
              """
            : CountQuery + collectionJoin + joins + where;
        args.Add(collectionId);
        return QueryCountAndSum(sql, args);
    }

    public static List<AFile> GetCollectionFiles(CollectionId collectionId, QueryParams p, long offset, long limit)
    {
        var (joins, where, args) = BuildSearchQueryParts(p);
        where = AppendCondition(where, "cf.collection_id = ?");
        var query = BaseQueryCached.Value + " INNER JOIN acollections_files cf ON a.id = cf.file_id" + joins + where;
        if (p.PersonId is not null) query += " GROUP BY a.id";
        query += $" ORDER BY {BuildOrderClause(p)} LIMIT ? OFFSET ?";
        args.Add(collectionId);
        args.Add(limit);
        args.Add(offset);
        return QueryFiles(query, args);
    }

    static List<QueryGroup> QueryCollectionGroups(CollectionId collectionId, QueryParams p)
    {
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, sortExpr)) return [];
        var (joins, where, args) = BuildSearchQueryParts(p);
        where = AppendCondition(where, "cf.collection_id = ?");
        args.Add(collectionId);
        return RunGroupQuery(groupIdExpr, sortExpr, "INNER JOIN acollections_files cf ON a.id = cf.file_id\n",
            joins, where, GroupOrderClause(p), args);
    }

    static List<AFile> GetCollectionFilesInGroup(CollectionId collectionId, QueryParams p, string groupId, long offset, long limit)
    {
        if (limit <= 0) return [];
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, _)) return [];
        var (joins, where, args) = BuildSearchQueryParts(p);
        where = AppendCondition(where, "cf.collection_id = ?");
        var query = BaseQueryCached.Value + " INNER JOIN acollections_files cf ON a.id = cf.file_id" + joins + where
            + $" AND {groupIdExpr} = ? GROUP BY a.id ORDER BY {BuildOrderClause(p)} LIMIT ? OFFSET ?";
        args.Add(collectionId);
        args.Add(groupId);
        args.Add(limit);
        args.Add(offset);
        return QueryFiles(query, args);
    }

    public static GroupedQueryResult GetCollectionGroupedQueryRows(CollectionId collectionId, QueryParams p, long offset, long limit) =>
        BuildGroupedQueryResult(QueryCollectionGroups(collectionId, p), offset, limit,
            (g, o, l) => GetCollectionFilesInGroup(collectionId, p, g.Id, o, l));

    public static List<FileId> GetCollectionGroupFileIds(CollectionId collectionId, QueryParams p, string groupId)
    {
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, _)) return [];
        var (joins, where, args) = BuildSearchQueryParts(p);
        where = AppendCondition(where, "cf.collection_id = ?");
        var query = $"""
            SELECT a.id
             FROM afiles a
             LEFT JOIN afolders b ON a.folder_id = b.id
             LEFT JOIN albums c ON b.album_id = c.id
             INNER JOIN acollections_files cf ON a.id = cf.file_id
             {joins}{where} AND {groupIdExpr} = ?
             GROUP BY a.id
             ORDER BY {BuildOrderClause(p)}
            """;
        args.Add(collectionId);
        args.Add(groupId);
        return QueryFileIds(query, args);
    }

    public static List<FileId> GetCollectionQueryFileIds(CollectionId collectionId, QueryParams p)
    {
        var (joins, where, args) = BuildSearchQueryParts(p);
        where = AppendCondition(where, "cf.collection_id = ?");
        var query = $"""
            SELECT a.id
             FROM afiles a
             LEFT JOIN afolders b ON a.folder_id = b.id
             LEFT JOIN albums c ON b.album_id = c.id
             INNER JOIN acollections_files cf ON a.id = cf.file_id
             {joins}{where}
             GROUP BY a.id
             ORDER BY {BuildOrderClause(p)}
            """;
        args.Add(collectionId);
        return QueryFileIds(query, args);
    }

    // ------------------------------------------------------------------------------------
    // Smart album rules
    // ------------------------------------------------------------------------------------

    static string? SmartRuleString(JsonNode? value)
    {
        if (value is JsonValue v && v.TryGetValue<string>(out var s))
        {
            var t = s.Trim();
            return t.Length == 0 ? null : t;
        }
        return null;
    }

    static long? SmartRuleI64(JsonNode? value)
    {
        if (value is not JsonValue v) return null;
        if (v.GetValueKind() == System.Text.Json.JsonValueKind.Number)
        {
            if (v.TryGetValue<long>(out var l)) return l;
            // serde's as_i64 rejects non-integral numbers.
            if (v.TryGetValue<double>(out var d) && d == Math.Floor(d) && d is >= long.MinValue and <= long.MaxValue
                && !v.ToJsonString().Contains('.') && !v.ToJsonString().Contains('e') && !v.ToJsonString().Contains('E'))
                return (long)d;
            return null;
        }
        if (v.TryGetValue<string>(out var s) && long.TryParse(s.Trim(), System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return null;
    }

    static bool? SmartRuleBool(JsonNode? value)
    {
        if (value is not JsonValue v) return null;
        if (v.GetValueKind() is System.Text.Json.JsonValueKind.True) return true;
        if (v.GetValueKind() is System.Text.Json.JsonValueKind.False) return false;
        if (!v.TryGetValue<string>(out var s)) return null;
        return Utils.AsciiLower(s.Trim()) switch
        {
            "true" or "yes" or "1" => true,
            "false" or "no" or "0" => false,
            _ => null,
        };
    }

    static List<JsonNode?> SmartRuleArray(JsonNode? value) =>
        value is JsonArray arr ? arr.ToList() : [value];

    static List<string> SmartRuleStringArray(JsonNode? value) =>
        SmartRuleArray(value).Select(SmartRuleString).Where(s => s is not null).Cast<string>().ToList();

    static JsonNode? Get(JsonNode? value, string key) => value is JsonObject o && o.TryGetPropertyValue(key, out var n) ? n : null;

    static string BuildSmartExtensionCondition(JsonNode? value, List<object?> args)
    {
        var values = SmartRuleStringArray(value);
        if (values.Count == 0) throw new PhotoLibraryException("Extension value required");
        var parts = new List<string>();
        foreach (var raw in values)
        {
            var ext = Utils.AsciiLower(raw.Trim().TrimStart('.'));
            if (ext.Length == 0) continue;
            parts.Add("LOWER(a.name) LIKE ?");
            args.Add($"%.{ext}");
        }
        if (parts.Count == 0) throw new PhotoLibraryException("Extension value required");
        return $"({string.Join(" OR ", parts)})";
    }

    static string BuildSmartNameCondition(string op, JsonNode? value, List<object?> args)
    {
        var name = SmartRuleString(value) ?? throw new PhotoLibraryException("Name value required");
        switch (op)
        {
            case "contains" or "has":
                args.Add($"%{name}%");
                return "a.name LIKE ? COLLATE NOCASE";
            case "not_contains" or "not_has":
                args.Add($"%{name}%");
                return "a.name NOT LIKE ? COLLATE NOCASE";
            default:
                throw new PhotoLibraryException($"Unsupported name operator: {op}");
        }
    }

    static string SmartRuleDateColumn(string field) => field switch
    {
        "date_taken" => "a.taken_date",
        "date_created" => "a.created_at",
        "date_modified" => "a.modified_at",
        _ => throw new PhotoLibraryException($"Unsupported date field: {field}"),
    };

    static DateTimeOffset SmartRuleRelativeDateCutoff(JsonNode? value)
    {
        long amount = SmartRuleI64(Get(value, "amount")) is { } a && a > 0 ? a
            : throw new PhotoLibraryException("Relative date amount required");
        var unit = Get(value, "unit") is JsonValue uv && uv.TryGetValue<string>(out var u) ? u : "day";
        long days = unit switch
        {
            "day" or "days" => amount,
            "month" or "months" => amount * 30,
            "year" or "years" => amount * 365,
            _ => throw new PhotoLibraryException($"Unsupported relative date unit: {unit}"),
        };
        return Time.Now() - TimeSpan.FromDays(days);
    }

    static (DateTimeOffset Start, DateTimeOffset End) SmartRuleDatePeriodRange(JsonNode? value)
    {
        var period = value is JsonValue v && v.TryGetValue<string>(out var s) ? s
            : throw new PhotoLibraryException("Date period value required");
        var today = DateTime.Today;
        DateTime startDate = period switch
        {
            "this_week" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            "this_month" => new DateTime(today.Year, today.Month, 1),
            "this_year" => new DateTime(today.Year, 1, 1),
            _ => throw new PhotoLibraryException($"Unsupported date period: {period}"),
        };
        var endDate = today.AddDays(1);
        return (new DateTimeOffset(startDate), new DateTimeOffset(endDate));
    }

    static string BuildSmartOrientationCondition(JsonNode? value)
    {
        var orientation = SmartRuleString(value) ?? throw new PhotoLibraryException("Orientation value required");
        return orientation switch
        {
            "landscape" => "(a.width > a.height)",
            "portrait" => "(a.height > a.width)",
            "square" => "(a.width = a.height)",
            _ => throw new PhotoLibraryException($"Unsupported orientation value: {orientation}"),
        };
    }

    static string NumericRule(List<object?> args, string column, string op, JsonNode? value)
    {
        long Require(long? v) => v ?? throw new PhotoLibraryException("Numeric value required");
        switch (op)
        {
            case "eq" or "is": args.Add(Require(SmartRuleI64(value))); return $"{column} = ?";
            case "neq" or "is_not": args.Add(Require(SmartRuleI64(value))); return $"{column} != ?";
            case "gt": args.Add(Require(SmartRuleI64(value))); return $"{column} > ?";
            case "gte": args.Add(Require(SmartRuleI64(value))); return $"{column} >= ?";
            case "lt": args.Add(Require(SmartRuleI64(value))); return $"{column} < ?";
            case "lte": args.Add(Require(SmartRuleI64(value))); return $"{column} <= ?";
            case "between":
            {
                var start = SmartRuleI64(Get(value, "min") ?? Get(value, "start"))
                    ?? throw new PhotoLibraryException("Range start value required");
                var end = SmartRuleI64(Get(value, "max") ?? Get(value, "end"))
                    ?? throw new PhotoLibraryException("Range end value required");
                args.Add(start);
                args.Add(end);
                return $"{column} BETWEEN ? AND ?";
            }
            case "empty": return $"({column} IS NULL OR {column} = 0)";
            case "not_empty": return $"({column} IS NOT NULL AND {column} > 0)";
            default: throw new PhotoLibraryException($"Unsupported numeric operator: {op}");
        }
    }

    internal static string BuildSmartRuleCondition(SmartRule rule, List<object?> args)
    {
        var field = rule.Field;
        var op = rule.Operator;
        var value = rule.Value;

        switch (field)
        {
            case "name":
                return BuildSmartNameCondition(op, value, args);
            case "file_type":
            {
                long mask = SmartRuleI64(value) ?? throw new PhotoLibraryException("File type value required");
                var condition = BuildFileTypeCondition(mask) ?? "1 = 1";
                return op is "is_not" or "neq" or "not_in" ? $"NOT {condition}" : condition;
            }
            case "media_subtype":
            {
                var subtype = SmartRuleString(value) ?? throw new PhotoLibraryException("Media subtype value required");
                // "motion_photo" is the unified dynamic-photo bucket (Live Photos and Motion Photos);
                // "live_photo" maps to the same condition for previously saved rules.
                var (positive, negative) = subtype switch
                {
                    "live_photo" or "motion_photo" => (
                        "a.media_subtype IN ('live_photo', 'motion_photo')",
                        "(a.media_subtype IS NULL OR a.media_subtype NOT IN ('live_photo', 'motion_photo'))"),
                    "raw_jpeg_pair" => (
                        "a.media_subtype = 'raw_jpeg_pair'",
                        "(a.media_subtype IS NULL OR a.media_subtype != 'raw_jpeg_pair')"),
                    _ => throw new PhotoLibraryException($"Unsupported media subtype: {subtype}"),
                };
                if (op is "is_not" or "neq" or "not_in") return negative;
                if (op is "is" or "eq" or "in") return positive;
                throw new PhotoLibraryException($"Unsupported media subtype operator: {op}");
            }
            case "extension":
            {
                var condition = BuildSmartExtensionCondition(value, args);
                return op is "is_not" or "not_in" or "neq" ? $"NOT {condition}" : condition;
            }
            case "favorite":
            {
                bool desired = SmartRuleBool(value) ?? true;
                bool v = op is "is" or "eq" ? desired : !desired;
                return v ? "a.is_favorite = 1" : "(a.is_favorite = 0 OR a.is_favorite IS NULL)";
            }
            case "rating":
                return NumericRule(args, "a.rating", op, value);
            case "culling":
                return NumericRule(args, "COALESCE(a.culling_flag, 0)", op, value);
            case "date_taken" or "date_created" or "date_modified":
            {
                var col = SmartRuleDateColumn(field);
                switch (op)
                {
                    case "is" or "eq":
                    {
                        var (s, e) = SmartRuleDatePeriodRange(value);
                        args.Add(s);
                        args.Add(e);
                        return $"{col} >= ? AND {col} < ?";
                    }
                    case "before" or "lt":
                        args.Add(SmartRuleI64(Get(value, "value")) ?? throw new PhotoLibraryException("Date value required"));
                        return $"{col} < ?";
                    case "after" or "gt":
                        args.Add(SmartRuleI64(Get(value, "value")) ?? throw new PhotoLibraryException("Date value required"));
                        return $"{col} > ?";
                    case "between":
                    {
                        var s = SmartRuleI64(Get(value, "start")) ?? throw new PhotoLibraryException("Date start value required");
                        var e = SmartRuleI64(Get(value, "end")) ?? throw new PhotoLibraryException("Date end value required");
                        args.Add(s);
                        args.Add(e);
                        return $"{col} >= ? AND {col} < ?";
                    }
                    case "in_last":
                        args.Add(SmartRuleRelativeDateCutoff(value));
                        return $"{col} >= ?";
                    case "older_than":
                        args.Add(SmartRuleRelativeDateCutoff(value));
                        return $"{col} < ?";
                    default:
                        throw new PhotoLibraryException($"Unsupported date operator: {op}");
                }
            }
            case "size": return NumericRule(args, "a.size", op, value);
            case "width": return NumericRule(args, "a.width", op, value);
            case "height": return NumericRule(args, "a.height", op, value);
            case "duration": return NumericRule(args, "a.duration", op, value);
            case "has_gps":
            {
                bool desired = SmartRuleBool(value) ?? true;
                bool v = op is "is" or "eq" ? desired : !desired;
                return v
                    ? "(a.gps_latitude IS NOT NULL AND a.gps_longitude IS NOT NULL)"
                    : "(a.gps_latitude IS NULL OR a.gps_longitude IS NULL)";
            }
            case "orientation":
                if (op != "is" && op != "eq") throw new PhotoLibraryException($"Unsupported orientation operator: {op}");
                return BuildSmartOrientationCondition(value);
            case "tag":
            {
                if (op == "empty") return "NOT EXISTS (SELECT 1 FROM afile_tags at2 WHERE at2.file_id = a.id)";
                if (op == "not_empty") return "EXISTS (SELECT 1 FROM afile_tags at2 WHERE at2.file_id = a.id)";
                long id = SmartRuleI64(value) ?? throw new PhotoLibraryException("Tag id required");
                if (op is "has" or "is" or "eq")
                {
                    args.Add(id);
                    return "EXISTS (SELECT 1 FROM afile_tags at2 WHERE at2.file_id = a.id AND at2.tag_id = ?)";
                }
                if (op is "not_has" or "is_not" or "neq")
                {
                    args.Add(id);
                    return "NOT EXISTS (SELECT 1 FROM afile_tags at2 WHERE at2.file_id = a.id AND at2.tag_id = ?)";
                }
                throw new PhotoLibraryException($"Unsupported tag operator: {op}");
            }
            case "person":
            {
                if (op == "empty") return "NOT EXISTS (SELECT 1 FROM faces f2 WHERE f2.file_id = a.id AND f2.person_id IS NOT NULL)";
                if (op == "not_empty") return "EXISTS (SELECT 1 FROM faces f2 WHERE f2.file_id = a.id AND f2.person_id IS NOT NULL)";
                long id = SmartRuleI64(value) ?? throw new PhotoLibraryException("Person id required");
                if (op is "has" or "is" or "eq")
                {
                    args.Add(id);
                    return "EXISTS (SELECT 1 FROM faces f2 WHERE f2.file_id = a.id AND f2.person_id = ?)";
                }
                if (op is "not_has" or "is_not" or "neq")
                {
                    args.Add(id);
                    return "NOT EXISTS (SELECT 1 FROM faces f2 WHERE f2.file_id = a.id AND f2.person_id = ?)";
                }
                throw new PhotoLibraryException($"Unsupported person operator: {op}");
            }
            case "album":
            {
                long id = SmartRuleI64(value) ?? throw new PhotoLibraryException("Album id required");
                args.Add(id);
                if (op is "is" or "eq") return "b.album_id = ?";
                if (op is "is_not" or "neq") return "b.album_id != ?";
                throw new PhotoLibraryException($"Unsupported album operator: {op}");
            }
            case "collection":
            {
                long id = SmartRuleI64(value) ?? throw new PhotoLibraryException("Collection id required");
                args.Add(id);
                const string condition = "EXISTS (SELECT 1 FROM acollections_files cf WHERE cf.file_id = a.id AND cf.collection_id = ?)";
                if (op is "is" or "eq") return condition;
                if (op is "is_not" or "neq") return $"NOT ({condition})";
                throw new PhotoLibraryException($"Unsupported collection operator: {op}");
            }
            case "camera" or "lens" or "location":
            {
                var id = SmartRuleString(value) ?? throw new PhotoLibraryException($"{field} id required");
                var parts = id.Split("||");
                string? Part(int i) => i < parts.Length && parts[i].Length > 0 ? parts[i] : null;
                var conditions = new List<string>();
                switch (field)
                {
                    case "camera":
                        if (Part(0) is { } make) { conditions.Add("UPPER(a.e_make) = UPPER(?)"); args.Add(make); }
                        if (Part(1) is { } model) { conditions.Add("a.e_model = ?"); args.Add(model); }
                        break;
                    case "lens":
                        if (Part(0) is { } lmake) { conditions.Add("UPPER(a.e_lens_make) = UPPER(?)"); args.Add(lmake); }
                        if (Part(1) is { } lmodel) { conditions.Add("a.e_lens_model = ?"); args.Add(lmodel); }
                        break;
                    case "location":
                        if (Part(0) is { } cc) { conditions.Add("a.geo_cc = ?"); args.Add(cc); }
                        if (Part(1) is { } admin1) { conditions.Add("a.geo_admin1 = ?"); args.Add(admin1); }
                        if (Part(2) is { } name) { conditions.Add("a.geo_name = ?"); args.Add(name); }
                        break;
                }
                if (conditions.Count == 0) throw new PhotoLibraryException($"{field} id required");
                var condition = $"({string.Join(" AND ", conditions)})";
                return op is "not_has" or "is_not" or "neq" ? $"NOT {condition}" : condition;
            }
            default:
                throw new PhotoLibraryException($"Unsupported smart rule field: {field}");
        }
    }

    static (string Joins, string Where, List<object?> Params, bool NeedsGroup) BuildSmartQueryParts(SmartQueryParams p)
    {
        if (p.Rules.Count == 0) throw new PhotoLibraryException("Smart query requires at least one rule");
        var conditions = new List<string>();
        var args = new List<object?>();
        foreach (var rule in p.Rules) conditions.Add(BuildSmartRuleCondition(rule, args));

        AppendAlbumFilter(conditions);
        var inaccessible = Utils.InaccessibleAlbumIds();
        if (inaccessible.Count > 0) conditions.Add($"b.album_id NOT IN ({string.Join(",", inaccessible)})");
        conditions.Add(SearchExclusionCondition("b"));
        conditions.Add(LivePhotoCompanionExclusionCondition());
        AppendGpsBounds(conditions, args, p.GpsBounds);

        var joiner = p.Match == "any" ? " OR " : " AND ";
        int ruleCount = p.Rules.Count;
        var grouped = new List<string> { $"({string.Join(joiner, conditions.Take(ruleCount))})" };
        grouped.AddRange(conditions.Skip(ruleCount));
        var where = $" WHERE {string.Join(" AND ", grouped)}";
        return ("", where, args, false);
    }

    static string SmartOrder(SmartQueryParams p) => BuildOrderClauseValues(p.SortType, p.SortOrder, p.RandomSeed);

    public static (long Count, long Sum) GetSmartQueryCountAndSum(SmartQueryParams p)
    {
        var (joins, where, args, needsGroup) = BuildSmartQueryParts(p);
        var sql = needsGroup
            ? $"""
              SELECT COUNT(*), SUM(size) FROM (SELECT a.id, a.size FROM afiles a
              LEFT JOIN afolders b ON a.folder_id = b.id
              LEFT JOIN albums c ON b.album_id = c.id
              {joins}{where} GROUP BY a.id)
              """
            : CountQuery + joins + where;
        return QueryCountAndSum(sql, args);
    }

    public static List<AFile> GetSmartQueryFiles(SmartQueryParams p, long offset, long limit)
    {
        var (joins, where, args, needsGroup) = BuildSmartQueryParts(p);
        var query = BaseQueryCached.Value + joins + where;
        if (needsGroup) query += " GROUP BY a.id";
        query += $" ORDER BY {SmartOrder(p)} LIMIT ? OFFSET ?";
        args.Add(limit);
        args.Add(offset);
        return QueryFiles(query, args);
    }

    static List<QueryGroup> QuerySmartGroups(SmartQueryParams p)
    {
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, sortExpr)) return [];
        var (joins, where, args, _) = BuildSmartQueryParts(p);
        return RunGroupQuery(groupIdExpr, sortExpr, "", joins, where, SmartGroupOrderClause(p), args);
    }

    static List<AFile> GetSmartQueryFilesInGroup(SmartQueryParams p, string groupId, long offset, long limit)
    {
        if (limit <= 0) return [];
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, _)) return [];
        var (joins, where, args, _) = BuildSmartQueryParts(p);
        var query = BaseQueryCached.Value + joins + where;
        query += where.Length == 0 ? $" WHERE {groupIdExpr} = ?" : $" AND {groupIdExpr} = ?";
        args.Add(groupId);
        query += $" GROUP BY a.id ORDER BY {SmartOrder(p)} LIMIT ? OFFSET ?";
        args.Add(limit);
        args.Add(offset);
        return QueryFiles(query, args);
    }

    public static GroupedQueryResult GetSmartGroupedQueryRows(SmartQueryParams p, long offset, long limit) =>
        BuildGroupedQueryResult(QuerySmartGroups(p), offset, limit,
            (g, o, l) => GetSmartQueryFilesInGroup(p, g.Id, o, l));

    public static List<FileId> GetSmartGroupFileIds(SmartQueryParams p, string groupId)
    {
        if (GroupKeyAndSortExpr(p.GroupBy, p.CalendarSort) is not var (groupIdExpr, _)) return [];
        var (joins, where, args, _) = BuildSmartQueryParts(p);
        var query = $"""
            SELECT a.id
             FROM afiles a
             LEFT JOIN afolders b ON a.folder_id = b.id
             LEFT JOIN albums c ON b.album_id = c.id
             {joins}{where}
            """;
        query += where.Length == 0 ? $" WHERE {groupIdExpr} = ?" : $" AND {groupIdExpr} = ?";
        args.Add(groupId);
        query += $" GROUP BY a.id ORDER BY {SmartOrder(p)}";
        return QueryFileIds(query, args);
    }

    public static List<FileId> GetSmartQueryFileIds(SmartQueryParams p)
    {
        var (joins, where, args, needsGroup) = BuildSmartQueryParts(p);
        var query = $"""
            SELECT a.id
             FROM afiles a
             LEFT JOIN afolders b ON a.folder_id = b.id
             LEFT JOIN albums c ON b.album_id = c.id
             {joins}{where}
            """;
        if (needsGroup) query += " GROUP BY a.id";
        query += $" ORDER BY {SmartOrder(p)}";
        return QueryFileIds(query, args);
    }

    public static long? GetSmartQueryFilePosition(SmartQueryParams p, FileId fileId)
    {

        var (joins, where, args, needsGroup) = BuildSmartQueryParts(p);
        var query = $"""
            WITH ranked_files AS (
                SELECT
                    a.id,
                    ROW_NUMBER() OVER (ORDER BY {SmartOrder(p)}) - 1 AS position
                FROM afiles a
                LEFT JOIN afolders b ON a.folder_id = b.id
                LEFT JOIN albums c ON b.album_id = c.id
                {joins}
                {where}
                {(needsGroup ? " GROUP BY a.id" : "")}
            )
            SELECT position FROM ranked_files WHERE id = ?
            """;
        args.Add(fileId);
        using var conn = Database.Open();
        return conn.QueryRowOpt(query, r => (long?)r.L(0), args.ToArray());
    }

    public static List<ATimeLine> GetSmartQueryTimeLine(SmartQueryParams p)
    {
        if (p.SortType > 2) return [];
        var (joins, where, args, needsGroup) = BuildSmartQueryParts(p);
        var (field, year, month, date) = TimelineExprs(p.SortType);
        var order = p.SortOrder == 0 ? "ASC" : "DESC";
        var query = $"""
            WITH ranked_files AS (
                SELECT
                    ROW_NUMBER() OVER (ORDER BY {field} {order}) - 1 AS position,
                    {year} AS year,
                    {month} AS month,
                    {date} AS date
                FROM afiles a
                LEFT JOIN afolders b ON a.folder_id = b.id
                {joins}
                {where}
                {(needsGroup ? " GROUP BY a.id" : "")}
            )
            SELECT year, month, date, MIN(position) as position
            FROM ranked_files
            WHERE year IS NOT NULL
            GROUP BY year, month, date
            ORDER BY position ASC
            """;
        return RunTimeline(query, args);
    }
}
