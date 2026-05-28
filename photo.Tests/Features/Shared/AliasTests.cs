using photo.Domain.Features.Identity;
using Xunit;

namespace photo.Tests.Features.Shared;

public class AliasTests
{
    [Fact]
    public void ValidValue_ConstructsSuccessfully()
    {
        var alias = new Alias("photographer");
        Assert.Equal("photographer", alias.Value);
    }

    [Fact]
    public void ValueWithSurroundingWhitespace_IsTrimmed()
    {
        var alias = new Alias("  photographer  ");
        Assert.Equal("photographer", alias.Value);
    }

    [Fact]
    public void ValueAtMaxLength_ConstructsSuccessfully()
    {
        var alias = new Alias(new string('a', 50));
        Assert.Equal(50, alias.Value.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyOrWhitespace_ThrowsArgumentException(string value)
    {
        Assert.Throws<ArgumentException>(() => new Alias(value));
    }

    [Fact]
    public void ValueExceedingMaxLength_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new Alias(new string('a', 51)));
    }
}
