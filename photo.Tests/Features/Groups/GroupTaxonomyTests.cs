using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using Xunit;

namespace photo.Tests.Features.Groups;

public class GroupTaxonomyTests
{
    private static readonly GroupId GroupId = new(Guid.NewGuid());
    private static readonly TaxonomyNodeId NodeId = new(Guid.NewGuid());
    private static readonly MemberId Creator = new(Guid.NewGuid());
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);

    [Fact]
    public void Create_AssignsNonEmptyId()
    {
        var link = GroupTaxonomy.Create(GroupId, NodeId, Creator, Now);

        Assert.NotEqual(Guid.Empty, link.Id.Id);
    }

    [Fact]
    public void Create_StoresGroupIdAndNodeId()
    {
        var link = GroupTaxonomy.Create(GroupId, NodeId, Creator, Now);

        Assert.Equal(GroupId, link.GroupId);
        Assert.Equal(NodeId, link.TaxonomyNodeId);
    }

    [Fact]
    public void Create_StoresCreatorAndTimestamp()
    {
        var link = GroupTaxonomy.Create(GroupId, NodeId, Creator, Now);

        Assert.Equal(Creator, link.CreatedBy);
        Assert.Equal(Now.Value, link.CreatedAt.Value);
    }
}
