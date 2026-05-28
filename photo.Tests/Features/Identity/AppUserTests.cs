using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Identity;

public class AppUserTests
{
    private static readonly MemberId SomeId = new(Guid.NewGuid());
    private static readonly Alias DisplayName = new("Jane Smith");
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);

    [Fact]
    public void Register_AssignsSuppliedId()
    {
        var user = AppUser.Register(SomeId, "jane@example.com", DisplayName, Now);

        Assert.Equal(SomeId, user.Id);
    }

    [Fact]
    public void Register_StoresEmailAndDisplayName()
    {
        var user = AppUser.Register(SomeId, "jane@example.com", DisplayName, Now);

        Assert.Equal("jane@example.com", user.Email);
        Assert.Equal("Jane Smith", user.DisplayName.Value);
    }

    [Fact]
    public void Register_ReturnsActiveMember()
    {
        var user = AppUser.Register(SomeId, "jane@example.com", DisplayName, Now);

        Assert.IsType<ActiveMember>(user);
    }

    [Fact]
    public void Register_BlankEmail_Throws()
    {
        Assert.Throws<ArgumentException>(() => AppUser.Register(SomeId, "   ", DisplayName, Now));
    }

    [Fact]
    public void Register_EmptyEmail_Throws()
    {
        Assert.Throws<ArgumentException>(() => AppUser.Register(SomeId, "", DisplayName, Now));
    }

    [Fact]
    public void UpdateProfile_ChangesDisplayNameAndSoftware()
    {
        var user = AppUser.Register(SomeId, "jane@example.com", DisplayName, Now);
        var newAlias = new Alias("JanePhoto");

        user.UpdateProfile(newAlias, "Lightroom");

        Assert.Equal("JanePhoto", user.DisplayName.Value);
        Assert.Equal("Lightroom", user.EditingSoftwarePreference);
    }

    [Fact]
    public void RequestDeletion_ReturnsMemberPendingDeletion_WithSameIdentity()
    {
        var user = AppUser.Register(SomeId, "jane@example.com", DisplayName, Now);

        var pending = user.RequestDeletion();

        Assert.IsType<MemberPendingDeletion>(pending);
        Assert.Equal(SomeId, pending.Id);
        Assert.Equal("jane@example.com", pending.Email);
    }
}
