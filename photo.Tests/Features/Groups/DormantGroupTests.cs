using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Groups;

public class DormantGroupTests
{
    private static readonly MemberId Creator = new(Guid.NewGuid());
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);
    private static readonly DateOnly DormantDate = new(2026, 1, 1);

    private static DormantGroup MakeDormant() =>
        ActiveGroup.Create(new GroupName("Gold Coast Photographers"), Creator, Now)
                   .MarkDormant(DormantDate);

    [Fact]
    public void Reactivate_ReturnsActiveGroup()
    {
        var dormant = MakeDormant();

        var active = dormant.Reactivate();

        Assert.IsType<ActiveGroup>(active);
    }

    [Fact]
    public void Reactivate_PreservesGroupIdentity()
    {
        var dormant = MakeDormant();
        var originalId = dormant.Id;

        var active = dormant.Reactivate();

        Assert.Equal(originalId, active.Id);
    }

    [Fact]
    public void Archive_ReturnsArchivedGroup()
    {
        var dormant = MakeDormant();
        var admin = new MemberId(Guid.NewGuid());

        var archived = dormant.Archive(admin, new UtcTimestamp(DateTime.UtcNow));

        Assert.IsType<ArchivedGroup>(archived);
    }

    [Fact]
    public void Archive_PreservesGroupIdentity()
    {
        var dormant = MakeDormant();
        var originalId = dormant.Id;

        var archived = dormant.Archive(new MemberId(Guid.NewGuid()), new UtcTimestamp(DateTime.UtcNow));

        Assert.Equal(originalId, archived.Id);
    }

    [Fact]
    public void Archive_CarriesDormantSinceToArchivedGroup()
    {
        var dormant = MakeDormant();

        var archived = dormant.Archive(new MemberId(Guid.NewGuid()), new UtcTimestamp(DateTime.UtcNow));

        Assert.Equal(DormantDate, archived.DormantSince);
    }
}
