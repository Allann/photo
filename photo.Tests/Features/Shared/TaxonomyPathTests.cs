using photo.Domain.Features.Taxonomy;
using Xunit;

namespace photo.Tests.Features.Shared;

public class TaxonomyPathTests
{
    [Theory]
    [InlineData("/landscapes")]
    [InlineData("/landscapes/seascapes")]
    [InlineData("/portraits/headshots")]
    [InlineData("/black-and-white")]
    [InlineData("/genres/sub-genre")]
    public void ValidPath_ConstructsSuccessfully(string value)
    {
        var path = new TaxonomyPath(value);
        Assert.Equal(value, path.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("landscapes")]
    [InlineData("/Landscapes")]
    [InlineData("/")]
    [InlineData("//path")]
    [InlineData("/path/")]
    [InlineData("/path with spaces")]
    public void InvalidPath_ThrowsArgumentException(string value)
    {
        Assert.Throws<ArgumentException>(() => new TaxonomyPath(value));
    }

    [Fact]
    public void WithAncestorRenamed_ReplacesOldPrefixWithNew()
    {
        var descendant = new TaxonomyPath("/aus/qld/se-qld/ipswich");

        var renamed = descendant.WithAncestorRenamed(
            new TaxonomyPath("/aus/qld/se-qld"),
            new TaxonomyPath("/aus/nsw/se-qld"));

        Assert.Equal("/aus/nsw/se-qld/ipswich", renamed.Value);
    }

    [Fact]
    public void WithAncestorRenamed_PathNotUnderOldAncestor_Throws()
    {
        var unrelated = new TaxonomyPath("/aus/nsw/sydney");

        Assert.Throws<ArgumentException>(() => unrelated.WithAncestorRenamed(
            new TaxonomyPath("/aus/qld/se-qld"),
            new TaxonomyPath("/aus/nsw/se-qld")));
    }
}
