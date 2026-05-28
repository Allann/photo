namespace photo.Domain.Features.Shared;

public record EventId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("EventId must be a non-empty GUID.", nameof(Id));
}
