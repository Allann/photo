using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;

namespace photo.Domain.Features.Groups;

public class GroupTaxonomy
{
    public GroupTaxonomyId Id { get; private set; } = null!;
    public GroupId GroupId { get; private set; } = null!;
    public TaxonomyNodeId TaxonomyNodeId { get; private set; } = null!;
    public UtcTimestamp CreatedAt { get; private set; } = null!;
    public MemberId CreatedBy { get; private set; } = null!;

    public Group Group { get; private set; } = null!;
    public TaxonomyNode TaxonomyNode { get; private set; } = null!;

    private GroupTaxonomy() { }

    public static GroupTaxonomy Create(GroupId groupId, TaxonomyNodeId taxonomyNodeId, MemberId createdBy, UtcTimestamp createdAt)
    {
        return new GroupTaxonomy
        {
            Id = new GroupTaxonomyId(Guid.NewGuid()),
            GroupId = groupId,
            TaxonomyNodeId = taxonomyNodeId,
            CreatedBy = createdBy,
            CreatedAt = createdAt,
        };
    }
}
