namespace photo.Domain.Features.Groups;

public record GroupId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("GroupId must be a non-empty GUID.", nameof(Id));
}
