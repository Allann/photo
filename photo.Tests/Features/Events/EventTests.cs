using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Events;
using photo.Api.Features.Groups;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Events;

[Collection(PhotoApiCollection.Name)]
public class EventTests(PhotoApiFactory factory)
{
    private static readonly DateTime NextWeek = DateTime.UtcNow.Date.AddDays(7).AddHours(6);

    private async Task<(GroupResponse Group, HttpClient Admin)> GroupWithAdminAsync()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        return (group, (await factory.AppointedGroupAdminAsync(group.Id)).Client(factory));
    }

    private static async Task<EventResponse> CreateAsync(HttpClient admin, Guid groupId, DateTime startsAt, string location = "Toorbul foreshore")
    {
        var response = await admin.PostAsJsonAsync($"/groups/{groupId}/events",
            new CreateEventRequest(location, startsAt, "Dawn shorebird walk. Bring a long lens."));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EventResponse>())!;
    }

    private async Task<HttpClient> MemberOfAsync(Guid groupId)
    {
        var member = (await factory.MemberAsync()).Client(factory);
        await member.JoinAsync(groupId);
        return member;
    }

    [Fact]
    public async Task GroupAdmin_CreatesAnEvent_InTheCalendar()
    {
        var (group, admin) = await GroupWithAdminAsync();

        var created = await CreateAsync(admin, group.Id, NextWeek);

        var upcoming = await factory.CreateClient().GetFromJsonAsync<List<EventResponse>>($"/groups/{group.Id}/events");
        var listed = upcoming!.Single();
        Assert.Equal((created.Id, "Toorbul foreshore", NextWeek), (listed.Id, listed.Location, listed.StartsAt));
    }

    [Fact]
    public async Task Members_CannotCreateEvents()
    {
        var (group, _) = await GroupWithAdminAsync();
        var member = await MemberOfAsync(group.Id);

        var response = await member.PostAsJsonAsync($"/groups/{group.Id}/events", new CreateEventRequest("Park", NextWeek, "Meet up"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GroupAdminOfAnotherGroup_CannotCreateOrEdit()
    {
        var (group, admin) = await GroupWithAdminAsync();
        var (_, otherAdmin) = await GroupWithAdminAsync();
        var created = await CreateAsync(admin, group.Id, NextWeek);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await otherAdmin.PostAsJsonAsync($"/groups/{group.Id}/events", new CreateEventRequest("Park", NextWeek, "Meet up"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await otherAdmin.PatchAsJsonAsync($"/groups/{group.Id}/events/{created.Id}", new UpdateEventRequest("Elsewhere", null, null))).StatusCode);
    }

    [Fact]
    public async Task EventsInThePast_AreRejected()
    {
        var (group, admin) = await GroupWithAdminAsync();

        var response = await admin.PostAsJsonAsync($"/groups/{group.Id}/events",
            new CreateEventRequest("Park", DateTime.UtcNow.AddHours(-1), "Too late"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task GroupAdmin_EditsAnEvent()
    {
        var (group, admin) = await GroupWithAdminAsync();
        var created = await CreateAsync(admin, group.Id, NextWeek);

        var response = await admin.PatchAsJsonAsync($"/groups/{group.Id}/events/{created.Id}",
            new UpdateEventRequest("Bribie Island bridge", NextWeek.AddDays(1), null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edited = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.Equal(("Bribie Island bridge", NextWeek.AddDays(1), created.Description), (edited!.Location, edited.StartsAt, edited.Description));
    }

    [Fact]
    public async Task CancelledEvents_LeaveTheCalendar()
    {
        var (group, admin) = await GroupWithAdminAsync();
        var created = await CreateAsync(admin, group.Id, NextWeek);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/groups/{group.Id}/events/{created.Id}")).StatusCode);

        Assert.Empty((await factory.CreateClient().GetFromJsonAsync<List<EventResponse>>($"/groups/{group.Id}/events"))!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/groups/{group.Id}/events/{created.Id}")).StatusCode);
        var member = await MemberOfAsync(group.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await member.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("attending"))).StatusCode);
    }

    [Fact]
    public async Task Upcoming_IsInDateOrder()
    {
        var (group, admin) = await GroupWithAdminAsync();
        var later = await CreateAsync(admin, group.Id, NextWeek.AddDays(3), "Later");
        var sooner = await CreateAsync(admin, group.Id, NextWeek, "Sooner");

        var upcoming = await factory.CreateClient().GetFromJsonAsync<List<EventResponse>>($"/groups/{group.Id}/events");

        Assert.Equal([sooner.Id, later.Id], upcoming!.Select(e => e.Id));
    }

    [Fact]
    public async Task Members_Rsvp_AndCanChangeTheirAnswer()
    {
        var (group, admin) = await GroupWithAdminAsync();
        var created = await CreateAsync(admin, group.Id, NextWeek);
        var member = await MemberOfAsync(group.Id);

        var first = await (await member.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("attending")))
            .Content.ReadFromJsonAsync<EventResponse>();
        var changed = await (await member.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("not_attending")))
            .Content.ReadFromJsonAsync<EventResponse>();

        Assert.Equal(("attending", 1), (first!.MyRsvp, first.AttendingCount));
        Assert.Equal(("not_attending", 0), (changed!.MyRsvp, changed.AttendingCount));
    }

    [Fact]
    public async Task NonMembers_CannotRsvp_AndAnswersAreValidated()
    {
        var (group, admin) = await GroupWithAdminAsync();
        var created = await CreateAsync(admin, group.Id, NextWeek);
        var outsider = (await factory.MemberAsync()).Client(factory);
        var member = await MemberOfAsync(group.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("attending"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await member.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("maybe"))).StatusCode);
    }

    [Fact]
    public async Task GroupAdmin_SeesTheRsvpList_WithHeadcount_MembersDoNot()
    {
        var (group, admin) = await GroupWithAdminAsync();
        var created = await CreateAsync(admin, group.Id, NextWeek);
        var coming1 = await MemberOfAsync(group.Id);
        var coming2 = await MemberOfAsync(group.Id);
        var notComing = await MemberOfAsync(group.Id);
        await coming1.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("attending"));
        await coming2.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("attending"));
        await notComing.PostAsJsonAsync($"/events/{created.Id}/rsvp", new RsvpRequest("not_attending"));

        var list = await admin.GetFromJsonAsync<RsvpListResponse>($"/events/{created.Id}/rsvps");

        Assert.Equal(2, list!.Headcount);
        Assert.Equal(3, list.Rsvps.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await coming1.GetAsync($"/events/{created.Id}/rsvps")).StatusCode);
    }
}
