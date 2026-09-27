namespace photo.Domain.Features.Works;

public record VersionId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("VersionId must be a non-empty GUID.", nameof(Id));
}
