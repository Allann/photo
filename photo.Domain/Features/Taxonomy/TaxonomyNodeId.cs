namespace photo.Domain.Features.Taxonomy;

public record TaxonomyNodeId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("TaxonomyNodeId must be a non-empty GUID.", nameof(Id));
}
