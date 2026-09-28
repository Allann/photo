using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Events;

public record EventLocation(string Value)
{
    public const int MaxLength = 200;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"An Event's location must be between 1 and {MaxLength} characters.", nameof(Value));
}

public record EventDescription(string Value)
{
    public const int MaxLength = 2000;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"An Event's description must be between 1 and {MaxLength} characters.", nameof(Value));
}

/// <summary>Who cancelled an Event, and when. A cancelled Event leaves the Group's calendar.</summary>
public sealed record EventCancellation(MemberId CancelledBy, UtcTimestamp CancelledAt);

/// <summary>
/// A formal Group activity created by a Group Admin, with a location, date/time, description and RSVPs.
/// Distinct from a Shoot Invite, which any Member can make.
/// </summary>
public sealed class Event
{
    public EventId Id { get; private set; } = null!;
    public GroupId GroupId { get; private set; } = null!;
    public EventLocation Location { get; private set; } = null!;
    public UtcTimestamp StartsAt { get; private set; } = null!;
    public EventDescription Description { get; private set; } = null!;
    public MemberId CreatedBy { get; private set; } = null!;
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    /// <summary>Null unless the Event was cancelled.</summary>
    public EventCancellation? Cancellation { get; private set; }

    public bool IsCancelled => Cancellation is not null;

    private Event() { }

    /// <summary>Only Active Groups hold new Events, and an Event cannot start in the past. Permission is checked by the caller.</summary>
    public static Event Schedule(Group group, EventLocation location, UtcTimestamp startsAt, EventDescription description,
        MemberId groupAdmin, UtcTimestamp now)
    {
        if (group is not ActiveGroup) throw new EventRejectedException("Only Active Groups can hold new Events.");
        if (startsAt.Value <= now.Value) throw new EventRejectedException("An Event must start in the future.");

        return new Event
        {
            Id = new EventId(Guid.NewGuid()),
            GroupId = group.Id,
            Location = location,
            StartsAt = startsAt,
            Description = description,
            CreatedBy = groupAdmin,
            CreatedAt = now,
        };
    }

    public void Edit(EventLocation? location, UtcTimestamp? startsAt, EventDescription? description, UtcTimestamp now)
    {
        if (IsCancelled) throw new EventRejectedException("A cancelled Event cannot be edited.");
        if (startsAt is not null && startsAt.Value <= now.Value) throw new EventRejectedException("An Event must start in the future.");

        Location = location ?? Location;
        StartsAt = startsAt ?? StartsAt;
        Description = description ?? Description;
    }

    public void Cancel(MemberId by, UtcTimestamp now)
    {
        if (IsCancelled) throw new EventRejectedException("The Event is already cancelled.");
        Cancellation = new EventCancellation(by, now);
    }

    /// <summary>RSVPs are taken until the Event starts, and never for a cancelled one.</summary>
    public bool TakesRsvps(UtcTimestamp now) => !IsCancelled && now.Value < StartsAt.Value;
}

/// <summary>A Member's answer to an Event: attending or not attending.</summary>
public sealed record RsvpAnswer
{
    public static readonly RsvpAnswer Attending = new("attending");
    public static readonly RsvpAnswer NotAttending = new("not_attending");

    public string Code { get; }

    private RsvpAnswer(string code) => Code = code;

    public static RsvpAnswer FromCode(string code) => code switch
    {
        "attending" => Attending,
        "not_attending" => NotAttending,
        _ => throw new ArgumentException("Answer 'attending' or 'not_attending'.", nameof(code)),
    };

    public override string ToString() => Code;
}

/// <summary>A Member's RSVP to an Event, used by the Group Admin for headcount. Replaced when the Member answers again.</summary>
public sealed class EventRsvp
{
    public EventId EventId { get; private set; } = null!;
    public MemberId MemberId { get; private set; } = null!;
    public RsvpAnswer Answer { get; private set; } = null!;
    public UtcTimestamp RespondedAt { get; private set; } = null!;

    private EventRsvp() { }

    public static EventRsvp Respond(Event @event, MemberId member, RsvpAnswer answer, UtcTimestamp now) =>
        @event.TakesRsvps(now)
            ? new EventRsvp { EventId = @event.Id, MemberId = member, Answer = answer, RespondedAt = now }
            : throw new EventRejectedException("This Event is not taking RSVPs.");

    public void Change(RsvpAnswer answer, UtcTimestamp now)
    {
        Answer = answer;
        RespondedAt = now;
    }
}

public sealed class EventRejectedException(string message) : Exception(message);
