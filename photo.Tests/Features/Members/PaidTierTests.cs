using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Api.Features.Members;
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
    public async Task FreeMember_RequestsPaidTier_SiteAdminFindsAndGrantsIt_ClosingTheRequest()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var member = await factory.MemberAsync();
        var client = member.Client(factory);

        var first = await client.PostAsync("/members/me/paid-tier-request", null);
        var again = await client.PostAsync("/members/me/paid-tier-request", null);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var requestedAt = (await first.Content.ReadFromJsonAsync<MemberProfileResponse>())!.PaidTierRequestedAt;
        Assert.NotNull(requestedAt);
        // Asking again keeps the first request's time (Postgres stores microseconds, so compare to the millisecond).
        Assert.Equal(requestedAt.Value, (await again.Content.ReadFromJsonAsync<MemberProfileResponse>())!.PaidTierRequestedAt!.Value,
            TimeSpan.FromMilliseconds(1));

        var open = await siteAdmin.GetFromJsonAsync<List<AdminMemberResponse>>("/admin/members?requested=true");
        Assert.Contains(open!, m => m.Id == member.Id && m.PaidTierRequestedAt != null);

        await siteAdmin.PutAsync($"/admin/members/{member.Id}/paid-tier", null);

        var me = await client.GetFromJsonAsync<MemberProfileResponse>("/members/me");
        Assert.Equal(("Paid", (DateTime?)null), (me!.Tier, me.PaidTierRequestedAt));
        Assert.DoesNotContain((await siteAdmin.GetFromJsonAsync<List<AdminMemberResponse>>("/admin/members?requested=true"))!,
            m => m.Id == member.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/members/me/paid-tier-request", null)).StatusCode);
    }

    [Fact]
    public async Task SiteAdmin_SearchesMembersByAliasOrEmail()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var member = await factory.MemberAsync();

        var byAlias = await siteAdmin.GetFromJsonAsync<List<AdminMemberResponse>>($"/admin/members?search={member.Alias.ToUpperInvariant()}");
        var nobody = await siteAdmin.GetFromJsonAsync<List<AdminMemberResponse>>("/admin/members?search=%25no-such-member%25");

        var found = Assert.Single(byAlias!, m => m.Id == member.Id);
        Assert.Equal("Free", found.Tier);
        Assert.Empty(nobody!);
    }

    [Fact]
    public async Task Member_CannotSearchMembers()
    {
        var member = (await factory.MemberAsync()).Client(factory);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/admin/members")).StatusCode);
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
