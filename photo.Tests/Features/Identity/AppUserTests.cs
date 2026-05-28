using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Identity;

public class AppUserTests
{
    private static readonly Alias DisplayName = new("Jane Smith");
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);

    [Fact]
    public void Create_AssignsNonEmptyId()
    {
        var user = AppUser.Create("jane@example.com", DisplayName, Now);

        Assert.NotEqual(Guid.Empty, user.Id.Id);
    }

    [Fact]
    public void Create_StoresEmailAndDisplayName()
    {
        var user = AppUser.Create("jane@example.com", DisplayName, Now);

        Assert.Equal("jane@example.com", user.Email);
        Assert.Equal("Jane Smith", user.DisplayName.Value);
    }

    [Fact]
    public void Create_BlankEmail_Throws()
    {
        Assert.Throws<ArgumentException>(() => AppUser.Create("   ", DisplayName, Now));
    }

    [Fact]
    public void Create_EmptyEmail_Throws()
    {
        Assert.Throws<ArgumentException>(() => AppUser.Create("", DisplayName, Now));
    }
}
