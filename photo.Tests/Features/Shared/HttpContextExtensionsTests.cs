using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using photo.Api.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Shared;

public class HttpContextExtensionsTests
{
    private static DefaultHttpContext ContextWithClaim(string claimType, string value)
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(claimType, value)]));
        return context;
    }

    [Fact]
    public void GetMemberId_SubClaimPresent_ReturnsMemberId()
    {
        var guid = Guid.NewGuid();
        var context = ContextWithClaim("sub", guid.ToString());

        var memberId = context.GetMemberId();

        Assert.Equal(guid, memberId!.Id);
    }

    [Fact]
    public void GetMemberId_FallsBackToNameIdentifierClaim_ReturnsMemberId()
    {
        var guid = Guid.NewGuid();
        var context = ContextWithClaim(ClaimTypes.NameIdentifier, guid.ToString());

        var memberId = context.GetMemberId();

        Assert.Equal(guid, memberId!.Id);
    }

    [Fact]
    public void GetMemberId_NoClaims_ReturnsNull()
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) };

        Assert.Null(context.GetMemberId());
    }

    [Fact]
    public void GetMemberId_ClaimIsNotAGuid_ReturnsNull()
    {
        var context = ContextWithClaim("sub", "not-a-guid");

        Assert.Null(context.GetMemberId());
    }
}
