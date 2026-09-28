using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Works;

public record SeriesId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("SeriesId must be a non-empty GUID.", nameof(Id));
}

public record SeriesName(string Value)
{
    public const int MaxLength = 100;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"A Series name must be between 1 and {MaxLength} characters.", nameof(Value));
}

public record SeriesDescription(string Value)
{
    public const int MaxLength = 1000;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"A Series description must be between 1 and {MaxLength} characters.", nameof(Value));

    /// <summary>Blank input means "no description".</summary>
    public static SeriesDescription? FromOptional(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : new SeriesDescription(text);
}

/// <summary>A Work's place in a Series.</summary>
public sealed record SeriesEntry(WorkId WorkId, int Position);

/// <summary>
/// A named, ordered selection of a Member's Exhibited Works shown in their Member Gallery (Paid Tier).
/// A Work may be in several Series; removing it from one leaves it Exhibited.
/// </summary>
public sealed class Series
{
    public SeriesId Id { get; private set; } = null!;
    public MemberId OwnerId { get; private set; } = null!;
    public SeriesName Name { get; private set; } = null!;
    public SeriesDescription? Description { get; private set; }

    /// <summary>The Series' place among its owner's Series in the Member Gallery.</summary>
    public int Position { get; private set; }

    public UtcTimestamp CreatedAt { get; private set; } = null!;

    private readonly List<SeriesEntry> _entries = [];
    public IReadOnlyList<SeriesEntry> Entries => _entries.OrderBy(e => e.Position).ToList();

    private Series() { }

    public static Series Create(MemberId owner, SeriesName name, SeriesDescription? description, int position, UtcTimestamp now) =>
        new()
        {
            Id = new SeriesId(Guid.NewGuid()),
            OwnerId = owner,
            Name = name,
            Description = description,
            Position = position,
            CreatedAt = now,
        };

    public bool IsOwnedBy(MemberId member) => OwnerId == member;

    public void Rename(SeriesName name) => Name = name;

    public void Describe(SeriesDescription? description) => Description = description;

    public void MoveTo(int position) => Position = position;

    /// <summary>
    /// Sets which Works the Series holds, in order. Every Work must be one of the owner's Exhibited Works
    /// (<paramref name="exhibitedWorks"/>) and appear at most once.
    /// </summary>
    public void SetWorks(IReadOnlyList<WorkId> ordered, IReadOnlyCollection<Work> exhibitedWorks)
    {
        if (ordered.Distinct().Count() != ordered.Count)
            throw new ArgumentException("A Work can appear in a Series only once.", nameof(ordered));
        var allowed = exhibitedWorks.Where(w => w.IsOwnedBy(OwnerId) && w.Exhibit is not null).Select(w => w.Id).ToHashSet();
        if (ordered.Any(id => !allowed.Contains(id)))
            throw new ArgumentException("Only your Exhibited Works can be in a Series.", nameof(ordered));

        _entries.Clear();
        _entries.AddRange(ordered.Select((id, i) => new SeriesEntry(id, i + 1)));
    }

    /// <summary>Called when the Work stops being Exhibited: it leaves the Series, which keeps its order.</summary>
    public void Remove(WorkId workId)
    {
        if (_entries.RemoveAll(e => e.WorkId == workId) == 0) return;
        var kept = Entries.Select(e => e.WorkId).ToList();
        _entries.Clear();
        _entries.AddRange(kept.Select((id, i) => new SeriesEntry(id, i + 1)));
    }
}
