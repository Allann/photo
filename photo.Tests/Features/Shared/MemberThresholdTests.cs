using photo.Domain.Features.Groups;
using Xunit;

namespace photo.Tests.Features.Shared;

public class MemberThresholdTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(100)]
    public void ValidThreshold_ConstructsSuccessfully(int value)
    {
        var threshold = new MemberThreshold(value);
        Assert.Equal(value, threshold.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-100)]
    public void NonPositiveThreshold_ThrowsArgumentException(int value)
    {
        Assert.Throws<ArgumentException>(() => new MemberThreshold(value));
    }
}
