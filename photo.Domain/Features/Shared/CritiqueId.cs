namespace photo.Domain.Features.Shared;

public record CritiqueId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("CritiqueId must be a non-empty GUID.", nameof(Id));
}
