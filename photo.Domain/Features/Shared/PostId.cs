namespace photo.Domain.Features.Shared;

public record PostId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("PostId must be a non-empty GUID.", nameof(Id));
}
