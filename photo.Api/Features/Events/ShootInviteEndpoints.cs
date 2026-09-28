using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Events;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Events;

public sealed record MakeShootInviteRequest(string Where, DateOnly On, string? Note);

public sealed record ShootInviteAnswerRequest(bool Coming);

/// <summary>
/// A Shoot Invite: where and on which day, who is hosting, and who is coming. Deliberately shaped unlike an
/// Event (no time, no RSVP, no headcount for an admin); <see cref="AmComing"/> is the caller's own answer.
/// </summary>
public sealed record ShootInviteResponse(
    Guid InviteId,
    Guid GroupId,
    string Where,
    DateOnly On,
    string? Note,
    Guid HostId,
    string HostAlias,
    IReadOnlyList<string> Coming,
    bool? AmComing);

/// <summary>Informal Shoot Invites: any Member of the Group makes one and answers "coming?". Never part of the Events calendar.</summary>
public static class ShootInviteEndpoints
{
    public static IEndpointRouteBuilder MapShootInviteEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/groups/{id:guid}/shoot-invites", ListOpen);
        app.MapPost("/groups/{id:guid}/shoot-invites", Make).RequireAuthorization();
        app.MapPost("/shoot-invites/{id:guid}/response", Answer).RequireAuthorization();
        return app;
    }

    /// <summary>Shoot Invites for today or later, soonest first.</summary>
    private static async Task<IResult> ListOpen(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(id);
        if (!await db.Groups.AnyAsync(g => g.Id == gid, ct)) return Results.NotFound();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var invites = await db.ShootInvites.Where(i => i.GroupId == gid && i.On >= today)
            .OrderBy(i => i.On).ThenBy(i => i.CreatedAt).ToListAsync(ct);
        return Results.Ok(await ResponsesAsync(db, invites, context, ct));
    }

    private static async Task<IResult> Make(Guid id, MakeShootInviteRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var gid = new GroupId(id);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == gid, ct);
        if (group is null) return Results.NotFound();
        if (!await db.GroupMemberships.AnyAsync(m => m.GroupId == gid && m.MemberId == memberId, ct)) return Results.Forbid();

        ShootInvite invite;
        try
        {
            invite = ShootInvite.Make(group, memberId, new ShootSpot(request.Where), request.On,
                ShootNote.FromOptional(request.Note), new UtcTimestamp(DateTime.UtcNow));
        }
        catch (ShootInviteRejectedException ex) { return Results.UnprocessableEntity(ex.Message); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        db.ShootInvites.Add(invite);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/shoot-invites/{invite.Id.Id}", (await ResponsesAsync(db, [invite], context, ct)).Single());
    }

    /// <summary>"Coming" or "not coming"; answering again changes the answer.</summary>
    private static async Task<IResult> Answer(Guid id, ShootInviteAnswerRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var iid = new ShootInviteId(id);
        var invite = await db.ShootInvites.FirstOrDefaultAsync(i => i.Id == iid, ct);
        if (invite is null) return Results.NotFound();
        if (!await db.GroupMemberships.AnyAsync(m => m.GroupId == invite.GroupId && m.MemberId == memberId, ct)) return Results.Forbid();

        var now = new UtcTimestamp(DateTime.UtcNow);
        var existing = await db.ShootInviteAnswers.FirstOrDefaultAsync(a => a.InviteId == iid && a.MemberId == memberId, ct);
        try
        {
            if (existing is null) db.ShootInviteAnswers.Add(ShootInviteAnswer.Give(invite, memberId, request.Coming, now));
            else if (invite.IsOpen(now)) existing.Change(request.Coming, now);
            else return Results.Conflict("This Shoot Invite has passed.");
        }
        catch (ShootInviteRejectedException ex) { return Results.Conflict(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.Ok((await ResponsesAsync(db, [invite], context, ct)).Single());
    }

    private static async Task<List<ShootInviteResponse>> ResponsesAsync(
        PhotoDbContext db, IReadOnlyList<ShootInvite> invites, HttpContext context, CancellationToken ct)
    {
        var ids = invites.Select(i => i.Id).ToList();
        var answers = await db.ShootInviteAnswers.Where(a => ids.Contains(a.InviteId)).ToListAsync(ct);
        var people = invites.Select(i => i.HostId).Concat(answers.Select(a => a.MemberId)).Distinct().ToList();
        var aliases = await db.Users.Where(u => people.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName.Value, ct);
        var me = context.GetMemberId();

        return invites.Select(i => new ShootInviteResponse(
                i.Id.Id,
                i.GroupId.Id,
                i.Where.Value,
                i.On,
                i.Note?.Value,
                i.HostId.Id,
                aliases.GetValueOrDefault(i.HostId, "Unknown member"),
                answers.Where(a => a.InviteId == i.Id && a.Coming)
                    .Select(a => aliases.GetValueOrDefault(a.MemberId, "Unknown member")).Order().ToList(),
                answers.FirstOrDefault(a => a.InviteId == i.Id && a.MemberId == me)?.Coming))
            .ToList();
    }
}
