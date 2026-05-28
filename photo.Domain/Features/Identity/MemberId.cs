namespace photo.Domain.Features.Identity;

public record MemberId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("MemberId must be a non-empty GUID.", nameof(Id));
}
