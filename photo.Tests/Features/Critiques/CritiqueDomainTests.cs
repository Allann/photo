using photo.Domain.Features.Critiques;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using Xunit;

namespace photo.Tests.Features.Critiques;

public class CritiqueDomainTests
{
    private static readonly MemberId Author = new(Guid.NewGuid());
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);
    private static readonly CritiqueCriterion[] Criteria =
        [CritiqueCriterion.Create("exposure", "Exposure", CriterionType.Technical, 1)];

    private static (Post Post, ActiveGroup Group) RequestedPost()
    {
        var group = ActiveGroup.Create(new GroupName("Critique Circle"), Author, Now);
        var work = Work.Share(Author, new IngestResult(new BlobId("m.jpg"), new BlobId("t.jpg"), ExifSummary.Empty), null, Now);
        return (Post.Create(work, work.CurrentVersion.Id, group, Author, true, true, Now, []), group);
    }

    [Fact]
    public void Submit_InArchivedGroup_IsRejected()
    {
        var (post, group) = RequestedPost();
        var archived = group.MarkDormant(new DateOnly(2026, 1, 1)).Archive(Author, Now);

        Assert.Throws<CritiqueRejectedException>(() => Critique.Submit(post, archived, new MemberId(Guid.NewGuid()), Criteria,
            [new CriterionScore("exposure", new CritiqueScore(5))], null, Now));
    }

    [Fact]
    public void Submit_WithDuplicateCriterion_IsRejected()
    {
        var (post, group) = RequestedPost();

        Assert.Throws<ArgumentException>(() => Critique.Submit(post, group, new MemberId(Guid.NewGuid()), Criteria,
            [new CriterionScore("exposure", new CritiqueScore(5)), new CriterionScore("exposure", new CritiqueScore(6))], null, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Has Spaces")]
    [InlineData("UPPER")]
    public void Criterion_WithInvalidCode_IsRejected(string code) =>
        Assert.Throws<ArgumentException>(() => CritiqueCriterion.Create(code, "Label", CriterionType.Technical, 1));

    [Fact]
    public void CriterionType_RejectsUnknownCode() =>
        Assert.Throws<ArgumentException>(() => CriterionType.FromCode("aesthetic"));
}
