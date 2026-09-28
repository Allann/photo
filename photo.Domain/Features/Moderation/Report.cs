using photo.Domain.Features.Critiques;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Moderation;

public record ReportId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("ReportId must be a non-empty GUID.", nameof(Id));
}

public record ReportReason(string Value)
{
    public const int MaxLength = 1000;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"Say why you are reporting this, in at most {MaxLength} characters.", nameof(Value));
}

/// <summary>How a Group Admin or the Site Admin dealt with a Report.</summary>
public sealed record ReportResolution(MemberId ResolvedBy, UtcTimestamp ResolvedAt, string? Note);

/// <summary>
/// A Member's report that a Post or Critique is inappropriate, for the Group's Group Admins and the Site Admin.
/// Each kind of target is its own type, so a Report always names exactly one thing.
/// </summary>
public abstract class Report
{
    public ReportId Id { get; private set; } = null!;
    public GroupId GroupId { get; private set; } = null!;
    public MemberId ReporterId { get; private set; } = null!;
    public ReportReason Reason { get; private set; } = null!;
    public UtcTimestamp ReportedAt { get; private set; } = null!;

    /// <summary>Null while the Report is open.</summary>
    public ReportResolution? Resolution { get; private set; }

    public bool IsOpen => Resolution is null;

    protected Report() { }

    protected Report(GroupId groupId, MemberId reporter, ReportReason reason, UtcTimestamp now)
    {
        Id = new ReportId(Guid.NewGuid());
        GroupId = groupId;
        ReporterId = reporter;
        Reason = reason;
        ReportedAt = now;
    }

    public void Resolve(MemberId by, string? note, UtcTimestamp now)
    {
        if (Resolution is not null) throw new InvalidOperationException("This Report has already been resolved.");
        Resolution = new ReportResolution(by, now, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
    }
}

public sealed class PostReport : Report
{
    public PostId PostId { get; private set; } = null!;

    private PostReport() { }

    private PostReport(Post post, MemberId reporter, ReportReason reason, UtcTimestamp now)
        : base(post.GroupId, reporter, reason, now) => PostId = post.Id;

    public static PostReport File(Post post, MemberId reporter, ReportReason reason, UtcTimestamp now) =>
        new(post, reporter, reason, now);
}

public sealed class CritiqueReport : Report
{
    public CritiqueId CritiqueId { get; private set; } = null!;
    public PostId PostId { get; private set; } = null!;

    private CritiqueReport() { }

    private CritiqueReport(Critique critique, Post post, MemberId reporter, ReportReason reason, UtcTimestamp now)
        : base(post.GroupId, reporter, reason, now)
    {
        CritiqueId = critique.Id;
        PostId = post.Id;
    }

    public static CritiqueReport File(Critique critique, Post post, MemberId reporter, ReportReason reason, UtcTimestamp now) =>
        critique.PostId == post.Id
            ? new CritiqueReport(critique, post, reporter, reason, now)
            : throw new ArgumentException("The Critique is not on that Post.", nameof(post));
}
