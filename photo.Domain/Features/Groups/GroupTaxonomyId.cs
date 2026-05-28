namespace photo.Domain.Features.Groups;

public record GroupTaxonomyId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("GroupTaxonomyId must be a non-empty GUID.", nameof(Id));
}
