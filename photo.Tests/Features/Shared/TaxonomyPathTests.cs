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
}
