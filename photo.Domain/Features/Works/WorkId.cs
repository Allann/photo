namespace photo.Domain.Features.Works;

public record WorkId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("WorkId must be a non-empty GUID.", nameof(Id));
}
