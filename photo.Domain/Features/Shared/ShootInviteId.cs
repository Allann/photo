namespace photo.Domain.Features.Shared;

public record ShootInviteId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("ShootInviteId must be a non-empty GUID.", nameof(Id));
}
