namespace photo.Domain.Features.Taxonomy;

public record ProposalId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("ProposalId must be a non-empty GUID.", nameof(Id));
}
