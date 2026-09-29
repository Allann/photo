using System.Globalization;

namespace Photo.Desktop.Community;

/// <summary>What Community told Desktop before the Share dialog opens.</summary>
public sealed record ShareOptions(IReadOnlyList<WorkSummary> Works, IReadOnlyList<GroupSummary> Groups, int? ExhibitLimit);

/// <summary>One chosen file in the Share dialog. <see cref="VersionOf"/> null means "new Work".</summary>
public sealed class ShareFile(FileId fileId, string name, Guid? sharedAs)
{
    public FileId FileId { get; } = fileId;
    public string Name { get; } = name;

    /// <summary>The Work this file is already the source of a Version of, if any: the default target.</summary>
    public Guid? SharedAs { get; } = sharedAs;

    public Guid? VersionOf { get; set; } = sharedAs;
}

/// <summary>A Group ticked for Posting, with its own flags.</summary>
public sealed class PostChoice(GroupSummary group)
{
    public GroupSummary Group { get; } = group;
    public bool Selected { get; set; }
    public bool OwnerApproved { get; set; }
    public bool CritiqueRequested { get; set; }
}

/// <summary>
/// The Share dialog's model (issue #33): per file, new Work or new Version (defaulting to a new Version of the Work the
/// file was already Shared as); one Shooting Context for the new Works and one Version Note for the new Versions;
/// Exhibit with a live counter that blocks going over the Free Tier limit; and Posts to any of the Member's Groups.
/// Sharing without Exhibiting or Posting is fine.
/// </summary>
public sealed class SharePlan
{
    public IReadOnlyList<ShareFile> Files { get; }
    public IReadOnlyList<WorkSummary> Works { get; }
    public IReadOnlyList<PostChoice> Groups { get; }
    public int? ExhibitLimit { get; }
    public string? ShootingContext { get; set; }
    public string? VersionNote { get; set; }
    public bool Exhibit { get; set; }

    readonly IReadOnlyDictionary<Guid, WorkSummary> _works;
    readonly Func<Guid, string?> _localName;

    /// <param name="shares">The files' current share records, for the default target.</param>
    /// <param name="localName">A local file name Shared as the Work, to label it in the "Version of" choice.</param>
    public SharePlan(IReadOnlyList<(FileId Id, string Name)> files, IReadOnlyDictionary<FileId, CommunityShare> shares,
        ShareOptions options, Func<Guid, string?> localName)
    {
        _works = options.Works.ToDictionary(w => w.Id);
        _localName = localName;
        Works = options.Works;
        Groups = options.Groups.Select(g => new PostChoice(g)).ToList();
        ExhibitLimit = options.ExhibitLimit;
        // A Work deleted on the web cannot take a Version: such files default to a new Work.
        Files = files.Select(f => new ShareFile(f.Id, f.Name,
            shares.GetValueOrDefault(f.Id)?.WorkId is { } work && _works.ContainsKey(work) ? work : null)).ToList();
    }

    public bool AnyNewWork => Files.Any(f => f.VersionOf is null);
    public bool AnyNewVersion => Files.Any(f => f.VersionOf is not null);

    /// <summary>Works Exhibited in Community now.</summary>
    public int ExhibitedNow => Works.Count(w => w.Exhibited);

    /// <summary>Works this Share would add to the gallery: each new Work, and each chosen Work not yet Exhibited.</summary>
    public int NewlyExhibited =>
        !Exhibit ? 0 : Files.Count(f => f.VersionOf is null)
            + Files.Select(f => f.VersionOf).OfType<Guid>().Distinct().Count(w => !_works.TryGetValue(w, out var s) || !s.Exhibited);

    public int ExhibitedAfter => ExhibitedNow + NewlyExhibited;

    /// <summary>Only the Free Tier has a limit; going over it is blocked, not trimmed.</summary>
    public bool OverLimit => ExhibitLimit is { } limit && ExhibitedAfter > limit;

    public bool CanShare => Files.Count > 0 && !OverLimit;

    /// <summary>"New Work", or "New Version of …" for each Work, labelled for the Member.</summary>
    public string Label(WorkSummary work)
    {
        var name = _localName(work.Id) ?? Snippet(work.ShootingContext)
            ?? work.CreatedAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture);
        return $"{name} (v{work.Versions})";
    }

    static string? Snippet(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim() is var t && t.Length > 40 ? t[..40].TrimEnd() + "…" : text.Trim();

    /// <summary>The Share as the queue takes it: one request per file with every choice applied to the right target.</summary>
    public IReadOnlyList<ShareRequest> Requests()
    {
        if (!CanShare) throw new InvalidOperationException("Nothing can be shared as chosen.");
        var posts = Groups.Where(g => g.Selected)
            .Select(g => new GroupPost(g.Group.Id, g.OwnerApproved, g.CritiqueRequested)).ToList();
        return Files.Select(f => new ShareRequest(f.FileId,
            f.VersionOf is { } work ? new ShareTarget.NewVersion(work, VersionNote) : new ShareTarget.NewWork(ShootingContext),
            Exhibit, posts)).ToList();
    }
}
