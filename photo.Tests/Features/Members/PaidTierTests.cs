using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Members;

[Collection(PhotoApiCollection.Name)]
public class PaidTierTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task NewMember_StartsOnFreeTier()
    {
        var member = await factory.MemberAsync();

        var me = await member.Client(factory).GetFromJsonAsync<MemberProfileResponse>("/members/me");

        Assert.Equal("Free", me!.Tier);
        Assert.Null(me.PaidTierSince);
        Assert.Null(me.PaidTierEndedAt);
    }

    [Fact]
    public async Task SiteAdmin_GrantsPaidTier_MemberSeesPaidTier()
    {
        var admin = await factory.SiteAdminAsync();
        var member = await factory.MemberAsync();

        var grant = await admin.Client(factory).PutAsync($"/admin/members/{member.Id}/paid-tier", null);

        Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        var me = await member.Client(factory).GetFromJsonAsync<MemberProfileResponse>("/members/me");
        Assert.Equal("Paid", me!.Tier);
        Assert.NotNull(me.PaidTierSince);
    }

    [Fact]
    public async Task SiteAdmin_RemovesPaidTier_RecordsWhenItEnded()
    {
        var admin = await factory.SiteAdminAsync();
        var member = await factory.MemberAsync();
        var adminClient = admin.Client(factory);
        await adminClient.PutAsync($"/admin/members/{member.Id}/paid-tier", null);

        var before = DateTime.UtcNow.AddSeconds(-5);
        var remove = await adminClient.DeleteAsync($"/admin/members/{member.Id}/paid-tier");

        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        var me = await member.Client(factory).GetFromJsonAsync<MemberProfileResponse>("/members/me");
        Assert.Equal("Free", me!.Tier);
        Assert.NotNull(me.PaidTierEndedAt);
        Assert.True(me.PaidTierEndedAt > before);
    }

    [Fact]
    public async Task Member_CannotGrantPaidTier()
    {
        var member = await factory.MemberAsync();

        var response = await member.Client(factory).PutAsync($"/admin/members/{member.Id}/paid-tier", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GroupAdmin_CannotRemovePaidTier()
    {
        var groupAdmin = await factory.GroupAdminAsync();

        var response = await groupAdmin.Client(factory).DeleteAsync($"/admin/members/{groupAdmin.Id}/paid-tier");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Guest_CannotGrantPaidTier()
    {
        var response = await factory.CreateClient().PutAsync($"/admin/members/{Guid.NewGuid()}/paid-tier", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SiteAdmin_UnknownMember_Returns404()
    {
        var admin = await factory.SiteAdminAsync();

        var response = await admin.Client(factory).PutAsync($"/admin/members/{Guid.NewGuid()}/paid-tier", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
