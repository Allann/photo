using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using photo.Api.Features.Events;
using photo.Api.Features.Groups;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Events;

[Collection(PhotoApiCollection.Name)]
public class ShootInviteTests(PhotoApiFactory factory)
{
    private static readonly DateOnly Saturday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);

    private async Task<(GroupResponse Group, TestMember Host, HttpClient HostClient)> GroupWithMemberAsync()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var host = await factory.MemberAsync();
        var client = host.Client(factory);
        await client.JoinAsync(group.Id);
        return (group, host, client);
    }

    private static async Task<ShootInviteResponse> MakeAsync(HttpClient client, Guid groupId, DateOnly on, string where = "Mt Coot-tha lookout")
    {
        var response = await client.PostAsJsonAsync($"/groups/{groupId}/shoot-invites", new MakeShootInviteRequest(where, on, "Sunset, then blue hour"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ShootInviteResponse>())!;
    }

    [Fact]
    public async Task AnyGroupMember_MakesAShootInvite()
    {
        var (group, host, client) = await GroupWithMemberAsync();

        var invite = await MakeAsync(client, group.Id, Saturday);

        Assert.Equal(("Mt Coot-tha lookout", Saturday, host.Id, host.Alias), (invite.Where, invite.On, invite.HostId, invite.HostAlias));
        var listed = await factory.CreateClient().GetFromJsonAsync<List<ShootInviteResponse>>($"/groups/{group.Id}/shoot-invites");
        Assert.Equal([invite.InviteId], listed!.Select(i => i.InviteId));
    }

    [Fact]
    public async Task NonMembers_CannotMakeOrAnswer()
    {
        var (group, _, client) = await GroupWithMemberAsync();
        var invite = await MakeAsync(client, group.Id, Saturday);
        var outsider = (await factory.MemberAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await outsider.PostAsJsonAsync($"/groups/{group.Id}/shoot-invites", new MakeShootInviteRequest("Park", Saturday, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await outsider.PostAsJsonAsync($"/shoot-invites/{invite.InviteId}/response", new ShootInviteAnswerRequest(true))).StatusCode);
    }

    [Fact]
    public async Task Members_AnswerComing_AndCanChangeTheirMind()
    {
        var (group, _, client) = await GroupWithMemberAsync();
        var invite = await MakeAsync(client, group.Id, Saturday);
        var friend = await factory.MemberAsync();
        var friendClient = friend.Client(factory);
        await friendClient.JoinAsync(group.Id);

        var coming = await (await friendClient.PostAsJsonAsync($"/shoot-invites/{invite.InviteId}/response", new ShootInviteAnswerRequest(true)))
            .Content.ReadFromJsonAsync<ShootInviteResponse>();
        var notComing = await (await friendClient.PostAsJsonAsync($"/shoot-invites/{invite.InviteId}/response", new ShootInviteAnswerRequest(false)))
            .Content.ReadFromJsonAsync<ShootInviteResponse>();

        Assert.True(coming!.AmComing);
        Assert.Equal([friend.Alias], coming.Coming);
        Assert.Equal(false, notComing!.AmComing);
        Assert.Empty(notComing.Coming);
    }

    [Fact]
    public async Task List_ShowsOpenInvitesSoonestFirst_NotPastOnes()
    {
        var (group, _, client) = await GroupWithMemberAsync();
        var later = await MakeAsync(client, group.Id, Saturday.AddDays(7), "Later");
        var sooner = await MakeAsync(client, group.Id, Saturday, "Sooner");
        var pastAttempt = await client.PostAsJsonAsync($"/groups/{group.Id}/shoot-invites",
            new MakeShootInviteRequest("Yesterday", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), null));

        var listed = await client.GetFromJsonAsync<List<ShootInviteResponse>>($"/groups/{group.Id}/shoot-invites");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, pastAttempt.StatusCode);
        Assert.Equal([sooner.InviteId, later.InviteId], listed!.Select(i => i.InviteId));
    }

    [Fact]
    public async Task ShootInvites_AreNeverEvents()
    {
        var (group, _, client) = await GroupWithMemberAsync();
        await MakeAsync(client, group.Id, Saturday);

        var events = await factory.CreateClient().GetFromJsonAsync<List<EventResponse>>($"/groups/{group.Id}/events");
        var raw = await factory.CreateClient().GetStringAsync($"/groups/{group.Id}/shoot-invites");

        Assert.Empty(events!);
        var fields = JsonDocument.Parse(raw).RootElement[0].EnumerateObject().Select(p => p.Name).ToList();
        Assert.Contains("where", fields);
        Assert.Contains("coming", fields);
        Assert.DoesNotContain("location", fields);
        Assert.DoesNotContain("startsAt", fields);
        Assert.DoesNotContain("myRsvp", fields);
    }

    [Fact]
    public async Task InvalidInvites_AreRejected()
    {
        var (group, _, client) = await GroupWithMemberAsync();

        var response = await client.PostAsJsonAsync($"/groups/{group.Id}/shoot-invites", new MakeShootInviteRequest("  ", Saturday, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
