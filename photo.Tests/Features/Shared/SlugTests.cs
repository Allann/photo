using photo.Domain.Features.Taxonomy;
using Xunit;

namespace photo.Tests.Features.Shared;

public class SlugTests
{
    [Theory]
    [InlineData("landscapes")]
    [InlineData("my-genre")]
    [InlineData("black-and-white")]
    [InlineData("a1b2c3")]
    public void ValidSlug_ConstructsSuccessfully(string value)
    {
        var slug = new Slug(value);
        Assert.Equal(value, slug.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Landscapes")]
    [InlineData("-leading")]
    [InlineData("trailing-")]
    [InlineData("double--hyphen")]
    [InlineData("has space")]
    [InlineData("has/slash")]
    public void InvalidSlug_ThrowsArgumentException(string value)
    {
        Assert.Throws<ArgumentException>(() => new Slug(value));
    }
}
