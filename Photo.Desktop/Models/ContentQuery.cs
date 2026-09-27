namespace Photo.Desktop.Models;

public enum QuerySource { Query, Smart, Collection, Search }

/// <summary>
/// The file set shown in the content grid. Wraps the four backends the original Content.vue
/// switched between: a browse query, a smart-album rule query, a collection, or an in-memory
/// search result. All methods block; call them off the UI thread.
/// </summary>
public sealed class ContentQuery
{
    public QuerySource Source { get; init; } = QuerySource.Query;
    public QueryParams Params { get; init; } = new();
    public SmartQueryParams? Smart { get; init; }
    /// <summary>Set for <see cref="QuerySource.Collection"/> queries only.</summary>
    public CollectionId? CollectionId { get; init; }

    CollectionId Collection => CollectionId ?? throw new InvalidOperationException("A collection query needs a collection id.");
    /// <summary>Search results in display order (Source = Search).</summary>
    public IReadOnlyList<AFile> SearchFiles { get; init; } = [];

    public long GroupBy => Source == QuerySource.Smart ? Smart?.GroupBy ?? 0 : Params.GroupBy;

    public bool SupportsTimeline => Source is QuerySource.Query or QuerySource.Smart;

    public (long Count, long Size) CountAndSum() => Source switch
    {
        QuerySource.Search => (SearchFiles.Count, SearchFiles.Sum(f => f.Size)),
        QuerySource.Collection => AFile.GetCollectionCountAndSum(Collection, Params),
        QuerySource.Smart => AFile.GetSmartQueryCountAndSum(Smart!),
        _ => AFile.GetQueryCountAndSum(Params),
    };

    public List<ATimeLine> TimeLine() => Source switch
    {
        QuerySource.Smart => AFile.GetSmartQueryTimeLine(Smart!),
        QuerySource.Query => AFile.GetQueryTimeLine(Params),
        _ => [],
    };

    public List<AFile> Files(long offset, long limit) => Source switch
    {
        QuerySource.Search => SearchFiles.Skip((int)offset).Take((int)limit).ToList(),
        QuerySource.Collection => AFile.GetCollectionFiles(Collection, Params, offset, limit),
        QuerySource.Smart => AFile.GetSmartQueryFiles(Smart!, offset, limit),
        _ => AFile.GetQueryFiles(Params, offset, limit),
    };

    public GroupedQueryResult GroupedRows(long offset, long limit) => Source switch
    {
        QuerySource.Collection => AFile.GetCollectionGroupedQueryRows(Collection, Params, offset, limit),
        QuerySource.Smart => AFile.GetSmartGroupedQueryRows(Smart!, offset, limit),
        _ => AFile.GetGroupedQueryRows(Params, offset, limit),
    };

    public List<FileId> FileIds() => Source switch
    {
        QuerySource.Search => SearchFiles.Select(f => f.Id).OfType<FileId>().ToList(),
        QuerySource.Collection => AFile.GetCollectionQueryFileIds(Collection, Params),
        QuerySource.Smart => AFile.GetSmartQueryFileIds(Smart!),
        _ => AFile.GetQueryFileIds(Params),
    };

    public List<FileId> GroupFileIds(string groupId) => Source switch
    {
        QuerySource.Collection => AFile.GetCollectionGroupFileIds(Collection, Params, groupId),
        QuerySource.Smart => AFile.GetSmartGroupFileIds(Smart!, groupId),
        _ => AFile.GetGroupFileIds(Params, groupId),
    };

    /// <summary>Index of a file in the current (ungrouped) ordering, or -1.</summary>
    public long FilePosition(FileId fileId)
    {
        switch (Source)
        {
            case QuerySource.Search:
                for (int i = 0; i < SearchFiles.Count; i++) if (SearchFiles[i].Id == fileId) return i;
                return -1;
            case QuerySource.Collection:
                return AFile.GetCollectionQueryFileIds(Collection, Params).IndexOf(fileId);
            case QuerySource.Smart:
                return AFile.GetSmartQueryFilePosition(Smart!, fileId) ?? -1;
            default:
                return AFile.GetQueryFilePosition(Params, fileId) ?? -1;
        }
    }
}
