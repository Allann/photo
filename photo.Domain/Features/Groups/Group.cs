using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Groups;

public abstract class Group
{
    public GroupId Id { get; private set; } = null!;
    public GroupName Name { get; private set; } = null!;
    public MemberThreshold MemberThreshold { get; private set; } = null!;
    public UtcTimestamp CreatedAt { get; private set; } = null!;
    public MemberId CreatedBy { get; private set; } = null!;

    public IReadOnlyCollection<GroupTaxonomy> TaxonomyLinks => _taxonomyLinks;
    protected readonly List<GroupTaxonomy> _taxonomyLinks = [];

    protected Group() { }

    protected Group(GroupId id, GroupName name, MemberThreshold threshold, MemberId createdBy, UtcTimestamp createdAt)
    {
        Id = id;
        Name = name;
        MemberThreshold = threshold;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    /// <summary>Only the states that can still change expose a rename; an Archived Group is read-only.</summary>
    protected void SetName(GroupName name) => Name = name;
}
