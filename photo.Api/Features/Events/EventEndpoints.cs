using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Groups;
using photo.Api.Features.Shared;
using photo.Domain.Features.Events;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;
using EventId = photo.Domain.Features.Shared.EventId;

namespace photo.Api.Features.Events;

public sealed record CreateEventRequest(string Location, DateTime StartsAt, string Description);

/// <summary>Null leaves a field unchanged.</summary>
public sealed record UpdateEventRequest(string? Location, DateTime? StartsAt, string? Description);

/// <summary>"attending" or "not_attending".</summary>
public sealed record RsvpRequest(string Answer);

/// <summary>An Event in a Group's calendar. <see cref="MyRsvp"/> is the caller's answer, if any.</summary>
public sealed record EventResponse(
    Guid Id,
    Guid GroupId,
    string Location,
    DateTime StartsAt,
    string Description,
    bool Cancelled,
    int AttendingCount,
    string? MyRsvp);

public sealed record RsvpEntryResponse(Guid MemberId, string Alias, string Answer, DateTime RespondedAt);

/// <summary>The Group Admin's view of an Event's RSVPs, with the headcount of those attending.</summary>
public sealed record RsvpListResponse(Guid EventId, int Headcount, IReadOnlyList<RsvpEntryResponse> Rsvps);

/// <summary>
/// Formal Events: created, edited and cancelled by the Group's Group Admins (or the Site Admin), with RSVPs from
/// its Members. Shoot Invites are a separate, informal model with their own endpoints.
/// </summary>
public static class EventEndpoints
{
    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/groups/{id:guid}/events", Upcoming);
        app.MapPost("/groups/{id:guid}/events", Create).RequireAuthorization();
        app.MapMethods("/groups/{id:guid}/events/{eventId:guid}", ["PATCH"], Update).RequireAuthorization();
        app.MapDelete("/groups/{id:guid}/events/{eventId:guid}", Cancel).RequireAuthorization();
        app.MapPost("/events/{id:guid}/rsvp", Rsvp).RequireAuthorization();
        app.MapGet("/events/{id:guid}/rsvps", Rsvps).RequireAuthorization();
        return app;
    }

    /// <summary>The Group's calendar: Events not yet started and not cancelled, soonest first.</summary>
    private static async Task<IResult> Upcoming(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(id);
        if (!await db.Groups.AnyAsync(g => g.Id == gid, ct)) return Results.NotFound();

        var now = new UtcTimestamp(DateTime.UtcNow);
        var events = (await db.Events.Where(e => e.GroupId == gid && e.Cancellation == null).ToListAsync(ct))
            .Where(e => e.StartsAt.Value > now.Value)
            .OrderBy(e => e.StartsAt.Value)
            .ToList();

        return Results.Ok(await ResponsesAsync(db, events, context, ct));
    }

    private static async Task<IResult> Create(Guid id, CreateEventRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(id);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == gid, ct);
        if (group is null) return Results.NotFound();
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, gid, ct)) return Results.Forbid();

        Event created;
        try
        {
            created = Event.Schedule(group, new EventLocation(request.Location), new UtcTimestamp(ToUtc(request.StartsAt)),
                new EventDescription(request.Description), context.GetMemberId()!, new UtcTimestamp(DateTime.UtcNow));
        }
        catch (EventRejectedException ex) { return Results.UnprocessableEntity(ex.Message); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        db.Events.Add(created);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/groups/{id}/events/{created.Id.Id}", (await ResponsesAsync(db, [created], context, ct)).Single());
    }

    private static async Task<IResult> Update(
        Guid id, Guid eventId, UpdateEventRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (found, gate) = await LoadForAdminAsync(id, eventId, context, db, ct);
        if (gate is not null) return gate;

        try
        {
            found!.Edit(
                request.Location is null ? null : new EventLocation(request.Location),
                request.StartsAt is { } startsAt ? new UtcTimestamp(ToUtc(startsAt)) : null,
                request.Description is null ? null : new EventDescription(request.Description),
                new UtcTimestamp(DateTime.UtcNow));
        }
        catch (EventRejectedException ex) { return Results.UnprocessableEntity(ex.Message); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.Ok((await ResponsesAsync(db, [found], context, ct)).Single());
    }

    /// <summary>Cancelling keeps the Event and its RSVPs on record but takes it off the calendar.</summary>
    private static async Task<IResult> Cancel(Guid id, Guid eventId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (found, gate) = await LoadForAdminAsync(id, eventId, context, db, ct);
        if (gate is not null) return gate;

        try { found!.Cancel(context.GetMemberId()!, new UtcTimestamp(DateTime.UtcNow)); }
        catch (EventRejectedException ex) { return Results.Conflict(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Members of the Event's Group RSVP; answering again replaces the earlier answer.</summary>
    private static async Task<IResult> Rsvp(Guid id, RsvpRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var eid = new EventId(id);
        var found = await db.Events.FirstOrDefaultAsync(e => e.Id == eid, ct);
        if (found is null) return Results.NotFound();
        if (!await db.GroupMemberships.AnyAsync(m => m.GroupId == found.GroupId && m.MemberId == memberId, ct))
            return Results.Forbid();

        RsvpAnswer answer;
        try { answer = RsvpAnswer.FromCode(request.Answer); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        var now = new UtcTimestamp(DateTime.UtcNow);
        var existing = await db.EventRsvps.FirstOrDefaultAsync(r => r.EventId == eid && r.MemberId == memberId, ct);
        try
        {
            if (existing is null) db.EventRsvps.Add(EventRsvp.Respond(found, memberId, answer, now));
            else if (found.TakesRsvps(now)) existing.Change(answer, now);
            else return Results.Conflict("This Event is not taking RSVPs.");
        }
        catch (EventRejectedException ex) { return Results.Conflict(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.Ok((await ResponsesAsync(db, [found], context, ct)).Single());
    }

    /// <summary>The full RSVP list with headcount, for the Group's Group Admins and the Site Admin.</summary>
    private static async Task<IResult> Rsvps(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var eid = new EventId(id);
        var found = await db.Events.FirstOrDefaultAsync(e => e.Id == eid, ct);
        if (found is null) return Results.NotFound();
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, found.GroupId, ct)) return Results.Forbid();

        var rows = await (from r in db.EventRsvps
                          join u in db.Users on r.MemberId equals u.Id
                          where r.EventId == eid
                          select new { r, Alias = u.DisplayName.Value }).ToListAsync(ct);

        var entries = rows
            .OrderBy(x => x.r.Answer.Code)
            .ThenBy(x => x.Alias)
            .Select(x => new RsvpEntryResponse(x.r.MemberId.Id, x.Alias, x.r.Answer.Code, x.r.RespondedAt.Value))
            .ToList();
        return Results.Ok(new RsvpListResponse(id, entries.Count(e => e.Answer == RsvpAnswer.Attending.Code), entries));
    }

    private static async Task<(Event? Event, IResult? Gate)> LoadForAdminAsync(
        Guid groupId, Guid eventId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(groupId);
        var eid = new EventId(eventId);
        var found = await db.Events.FirstOrDefaultAsync(e => e.Id == eid && e.GroupId == gid, ct);
        if (found is null) return (null, Results.NotFound());
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, gid, ct)) return (null, Results.Forbid());
        return (found, null);
    }

    private static async Task<List<EventResponse>> ResponsesAsync(
        PhotoDbContext db, IReadOnlyList<Event> events, HttpContext context, CancellationToken ct)
    {
        var ids = events.Select(e => e.Id).ToList();
        var rsvps = await db.EventRsvps.Where(r => ids.Contains(r.EventId)).ToListAsync(ct);
        var me = context.GetMemberId();

        return events.Select(e => new EventResponse(
                e.Id.Id,
                e.GroupId.Id,
                e.Location.Value,
                e.StartsAt.Value,
                e.Description.Value,
                e.IsCancelled,
                rsvps.Count(r => r.EventId == e.Id && r.Answer == RsvpAnswer.Attending),
                rsvps.FirstOrDefault(r => r.EventId == e.Id && r.MemberId == me)?.Answer.Code))
            .ToList();
    }

    private static DateTime ToUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value.ToUniversalTime(), DateTimeKind.Utc);
}
