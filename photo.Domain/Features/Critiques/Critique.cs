using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Critiques;

/// <summary>
/// Structured feedback on a Post with a Critique Request: one 0–10 score per current Critique Criterion,
/// plus optional free text. One Critique per Member per Post (enforced by the caller and a unique index).
/// </summary>
public sealed class Critique
{
    public CritiqueId Id { get; private set; } = null!;
    public PostId PostId { get; private set; } = null!;
    public MemberId CriticId { get; private set; } = null!;
    public CritiqueText? Text { get; private set; }
    public UtcTimestamp SubmittedAt { get; private set; } = null!;

    private readonly List<CriterionScore> _scores = [];
    public IReadOnlyList<CriterionScore> Scores => _scores;

    private Critique() { }

    /// <summary>
    /// Scores must cover every current criterion exactly once. Throws <see cref="CritiqueRejectedException"/>
    /// when the Post does not accept this Critique, and <see cref="ArgumentException"/> for invalid scores.
    /// </summary>
    public static Critique Submit(
        Post post,
        Group group,
        MemberId critic,
        IReadOnlyCollection<CritiqueCriterion> criteria,
        IReadOnlyCollection<CriterionScore> scores,
        CritiqueText? text,
        UtcTimestamp now)
    {
        if (!post.CritiqueRequested)
            throw new CritiqueRejectedException("This Post has not requested Critique.");
        if (post.AuthorId == critic)
            throw new CritiqueRejectedException("You cannot Critique your own Post.");
        if (group is ArchivedGroup)
            throw new CritiqueRejectedException("Posts in an Archived Group cannot be Critiqued.");

        var expected = criteria.Select(c => c.Code).ToHashSet();
        var given = scores.Select(s => s.CriterionCode).ToList();
        if (given.Count != given.Distinct().Count())
            throw new ArgumentException("Each criterion can be scored only once.", nameof(scores));
        if (!expected.SetEquals(given))
            throw new ArgumentException($"Score every criterion exactly once: {string.Join(", ", expected.Order())}.", nameof(scores));

        var critique = new Critique
        {
            Id = new CritiqueId(Guid.NewGuid()),
            PostId = post.Id,
            CriticId = critic,
            Text = text,
            SubmittedAt = now,
        };
        critique._scores.AddRange(scores);
        return critique;
    }
}

public sealed class CritiqueRejectedException(string message) : Exception(message);
