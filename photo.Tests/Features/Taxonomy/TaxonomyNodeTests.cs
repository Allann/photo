using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using Xunit;

namespace photo.Tests.Features.Taxonomy;

public class TaxonomyNodeTests
{
    private static readonly MemberId Creator = new(Guid.NewGuid());
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);

    [Fact]
    public void CreateRoot_AssignsNonEmptyId()
    {
        var node = TaxonomyNode.CreateRoot("Australia", new Slug("aus"), new TaxonomyPath("/aus"), Creator, Now);

        Assert.NotEqual(Guid.Empty, node.Id.Id);
    }

    [Fact]
    public void CreateRoot_HasNoParent()
    {
        var node = TaxonomyNode.CreateRoot("Australia", new Slug("aus"), new TaxonomyPath("/aus"), Creator, Now);

        Assert.Null(node.ParentId);
    }

    [Fact]
    public void CreateRoot_StoresNameSlugAndPath()
    {
        var node = TaxonomyNode.CreateRoot("Australia", new Slug("aus"), new TaxonomyPath("/aus"), Creator, Now);

        Assert.Equal("Australia", node.Name);
        Assert.Equal("aus", node.Slug.Value);
        Assert.Equal("/aus", node.Path.Value);
    }

    [Fact]
    public void CreateRoot_BlankName_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            TaxonomyNode.CreateRoot("   ", new Slug("aus"), new TaxonomyPath("/aus"), Creator, Now));
    }

    [Fact]
    public void CreateChild_SetsParentId()
    {
        var parentId = new TaxonomyNodeId(Guid.NewGuid());
        var node = TaxonomyNode.CreateChild("Queensland", new Slug("qld"), new TaxonomyPath("/aus/qld"), parentId, Creator, Now);

        Assert.Equal(parentId, node.ParentId);
    }

    [Fact]
    public void CreateChild_StoresNameSlugAndPath()
    {
        var parentId = new TaxonomyNodeId(Guid.NewGuid());
        var node = TaxonomyNode.CreateChild("Queensland", new Slug("qld"), new TaxonomyPath("/aus/qld"), parentId, Creator, Now);

        Assert.Equal("Queensland", node.Name);
        Assert.Equal("qld", node.Slug.Value);
        Assert.Equal("/aus/qld", node.Path.Value);
    }

    [Fact]
    public void CreateChild_BlankName_Throws()
    {
        var parentId = new TaxonomyNodeId(Guid.NewGuid());
        Assert.Throws<ArgumentException>(() =>
            TaxonomyNode.CreateChild("", new Slug("qld"), new TaxonomyPath("/aus/qld"), parentId, Creator, Now));
    }

    [Fact]
    public void Reparent_UpdatesParentIdAndPath()
    {
        var originalParent = new TaxonomyNodeId(Guid.NewGuid());
        var node = TaxonomyNode.CreateChild("SE Qld", new Slug("se-qld"), new TaxonomyPath("/aus/qld/se-qld"), originalParent, Creator, Now);

        var newParent = new TaxonomyNodeId(Guid.NewGuid());
        var newPath = new TaxonomyPath("/aus/nsw/se-qld");
        node.Reparent(newParent, newPath);

        Assert.Equal(newParent, node.ParentId);
        Assert.Equal(newPath.Value, node.Path.Value);
    }

    [Fact]
    public void Reparent_UpdatesDescendantPaths()
    {
        var originalParent = new TaxonomyNodeId(Guid.NewGuid());
        var node = TaxonomyNode.CreateChild("SE Qld", new Slug("se-qld"), new TaxonomyPath("/aus/qld/se-qld"), originalParent, Creator, Now);
        var descendant = TaxonomyNode.CreateChild("Ipswich", new Slug("ipswich"), new TaxonomyPath("/aus/qld/se-qld/ipswich"), node.Id, Creator, Now);

        var oldPath = node.Path;
        var newPath = new TaxonomyPath("/aus/nsw/se-qld");
        node.Reparent(new TaxonomyNodeId(Guid.NewGuid()), newPath, [descendant]);

        Assert.Equal("/aus/nsw/se-qld/ipswich", descendant.Path.Value);
    }

    [Fact]
    public void Reparent_DoesNotChangeDescendantParentId()
    {
        var originalParent = new TaxonomyNodeId(Guid.NewGuid());
        var node = TaxonomyNode.CreateChild("SE Qld", new Slug("se-qld"), new TaxonomyPath("/aus/qld/se-qld"), originalParent, Creator, Now);
        var descendant = TaxonomyNode.CreateChild("Ipswich", new Slug("ipswich"), new TaxonomyPath("/aus/qld/se-qld/ipswich"), node.Id, Creator, Now);

        node.Reparent(new TaxonomyNodeId(Guid.NewGuid()), new TaxonomyPath("/aus/nsw/se-qld"), [descendant]);

        Assert.Equal(node.Id, descendant.ParentId);
    }

    [Fact]
    public void Reparent_DoesNotChangeNameOrSlug()
    {
        var parentId = new TaxonomyNodeId(Guid.NewGuid());
        var node = TaxonomyNode.CreateChild("SE Qld", new Slug("se-qld"), new TaxonomyPath("/aus/qld/se-qld"), parentId, Creator, Now);

        node.Reparent(new TaxonomyNodeId(Guid.NewGuid()), new TaxonomyPath("/aus/nsw/se-qld"));

        Assert.Equal("SE Qld", node.Name);
        Assert.Equal("se-qld", node.Slug.Value);
    }
}
