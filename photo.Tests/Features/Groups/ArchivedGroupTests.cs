using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Groups;

public class ArchivedGroupTests
{
    private static readonly MemberId Creator = new(Guid.NewGuid());
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);
    private static readonly MemberId Admin = new(Guid.NewGuid());
    private static readonly UtcTimestamp ArchivedAt = new(DateTime.UtcNow.AddDays(91));

    private static ArchivedGroup MakeArchived() =>
        ActiveGroup.Create(new GroupName("Sunshine Coast Photographers"), Creator, Now)
                   .MarkDormant(new DateOnly(2026, 1, 1))
                   .Archive(Admin, ArchivedAt);

    [Fact]
    public void ArchivedGroup_RecordsWhoArchivedIt()
    {
        var archived = MakeArchived();

        Assert.Equal(Admin, archived.ArchivedBy);
    }

    [Fact]
    public void ArchivedGroup_RecordsWhenItWasArchived()
    {
        var archived = MakeArchived();

        Assert.Equal(ArchivedAt.Value, archived.ArchivedAt.Value);
    }

    [Fact]
    public void ArchivedGroup_IsTerminal_NoTransitionMethodsExist()
    {
        // This is a compile-time guarantee: ArchivedGroup has no Reactivate() or MarkDormant()
        // The test confirms the type has no such methods at runtime inspection too
        var archived = MakeArchived();
        var methods = typeof(ArchivedGroup).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        var transitionNames = methods.Select(m => m.Name);

        Assert.DoesNotContain("Reactivate", transitionNames);
        Assert.DoesNotContain("MarkDormant", transitionNames);
        Assert.DoesNotContain("Archive", transitionNames);
    }
}
