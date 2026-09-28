using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Events;

public record ShootSpot(string Value)
{
    public const int MaxLength = 200;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"Say where to shoot, in at most {MaxLength} characters.", nameof(Value));
}

public record ShootNote(string Value)
{
    public const int MaxLength = 500;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"A Shoot Invite note must be between 1 and {MaxLength} characters.", nameof(Value));

    public static ShootNote? FromOptional(string? text) => string.IsNullOrWhiteSpace(text) ? null : new ShootNote(text);
}

/// <summary>
/// An informal, Member-made invitation to shoot at a place on a day. Any Member of the Group can make one;
/// it is not an Event, never appears in the calendar, and takes a simple "coming?" answer instead of an RSVP.
/// </summary>
public sealed class ShootInvite
{
    public ShootInviteId Id { get; private set; } = null!;
    public GroupId GroupId { get; private set; } = null!;
    public MemberId HostId { get; private set; } = null!;
    public ShootSpot Where { get; private set; } = null!;
    public DateOnly On { get; private set; }
    public ShootNote? Note { get; private set; }
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    private ShootInvite() { }

    /// <summary>Group membership is checked by the caller.</summary>
    public static ShootInvite Make(Group group, MemberId host, ShootSpot where, DateOnly on, ShootNote? note, UtcTimestamp now)
    {
        if (group is ArchivedGroup) throw new ShootInviteRejectedException("An Archived Group is read-only.");
        if (on < DateOnly.FromDateTime(now.Value)) throw new ShootInviteRejectedException("A Shoot Invite cannot be for a day that has passed.");

        return new ShootInvite
        {
            Id = new ShootInviteId(Guid.NewGuid()),
            GroupId = group.Id,
            HostId = host,
            Where = where,
            On = on,
            Note = note,
            CreatedAt = now,
        };
    }

    /// <summary>Open until the end of the day it is for.</summary>
    public bool IsOpen(UtcTimestamp now) => On >= DateOnly.FromDateTime(now.Value);
}

/// <summary>A Member's "coming?" answer to a Shoot Invite. Answering again changes it.</summary>
public sealed class ShootInviteAnswer
{
    public ShootInviteId InviteId { get; private set; } = null!;
    public MemberId MemberId { get; private set; } = null!;
    public bool Coming { get; private set; }
    public UtcTimestamp AnsweredAt { get; private set; } = null!;

    private ShootInviteAnswer() { }

    public static ShootInviteAnswer Give(ShootInvite invite, MemberId member, bool coming, UtcTimestamp now) =>
        invite.IsOpen(now)
            ? new ShootInviteAnswer { InviteId = invite.Id, MemberId = member, Coming = coming, AnsweredAt = now }
            : throw new ShootInviteRejectedException("This Shoot Invite has passed.");

    public void Change(bool coming, UtcTimestamp now)
    {
        Coming = coming;
        AnsweredAt = now;
    }
}

public sealed class ShootInviteRejectedException(string message) : Exception(message);
