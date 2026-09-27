using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using Xunit;

namespace photo.Tests.Features.Works;

public class ExhibitTests
{
    private static readonly UtcTimestamp Now = new(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));

    private static Work NewWork() =>
        Work.Share(new MemberId(Guid.NewGuid()),
            new IngestResult(new BlobId("m.jpg"), new BlobId("t.jpg"), ExifSummary.Empty), null, Now);

    [Theory]
    [InlineData(0, true)]
    [InlineData(9, true)]
    [InlineData(10, false)]
    public void FreeTier_AllowsUpToTenExhibitedWorks(int alreadyExhibited, bool allowed) =>
        Assert.Equal(allowed, ExhibitLimit.AllowsAnother(new FreeTier(null), alreadyExhibited));

    [Fact]
    public void PaidTier_HasNoExhibitLimit()
    {
        Assert.Null(ExhibitLimit.For(new PaidTier(Now)));
        Assert.True(ExhibitLimit.AllowsAnother(new PaidTier(Now), 500));
    }

    [Fact]
    public void NewWork_IsNotExhibited() => Assert.Null(NewWork().Exhibit);

    [Fact]
    public void ExhibitAt_Twice_KeepsOriginalPlace()
    {
        var work = NewWork();
        work.ExhibitAt(3, Now);

        work.ExhibitAt(7, new UtcTimestamp(Now.Value.AddDays(1)));

        Assert.Equal(new Exhibit(3, Now), work.Exhibit);
    }

    [Fact]
    public void MoveInGallery_NotExhibited_Throws() =>
        Assert.Throws<InvalidOperationException>(() => NewWork().MoveInGallery(1));

    [Fact]
    public void Unexhibit_ClearsGalleryPlace()
    {
        var work = NewWork();
        work.ExhibitAt(1, Now);

        work.Unexhibit();

        Assert.Null(work.Exhibit);
    }
}
