using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using Xunit;

namespace photo.Tests.Features.Shared;

public class MemberIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new MemberId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new MemberId(Guid.Empty));
        Assert.Contains("MemberId", ex.Message);
    }
}

public class GroupIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new GroupId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new GroupId(Guid.Empty));
        Assert.Contains("GroupId", ex.Message);
    }
}

public class PostIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new PostId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new PostId(Guid.Empty));
        Assert.Contains("PostId", ex.Message);
    }
}

public class TaxonomyNodeIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new TaxonomyNodeId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new TaxonomyNodeId(Guid.Empty));
        Assert.Contains("TaxonomyNodeId", ex.Message);
    }
}

public class CritiqueIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new CritiqueId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new CritiqueId(Guid.Empty));
        Assert.Contains("CritiqueId", ex.Message);
    }
}

public class EventIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new EventId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new EventId(Guid.Empty));
        Assert.Contains("EventId", ex.Message);
    }
}

public class ShootInviteIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new ShootInviteId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new ShootInviteId(Guid.Empty));
        Assert.Contains("ShootInviteId", ex.Message);
    }
}

public class ProposalIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new ProposalId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new ProposalId(Guid.Empty));
        Assert.Contains("ProposalId", ex.Message);
    }
}

public class GroupTaxonomyIdTests
{
    [Fact]
    public void ValidGuid_ConstructsSuccessfully()
    {
        var id = new GroupTaxonomyId(Guid.NewGuid());
        Assert.NotEqual(Guid.Empty, id.Id);
    }

    [Fact]
    public void EmptyGuid_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new GroupTaxonomyId(Guid.Empty));
        Assert.Contains("GroupTaxonomyId", ex.Message);
    }
}
