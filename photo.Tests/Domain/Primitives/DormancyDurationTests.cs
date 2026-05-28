using photo.Domain.Primitives;
using Xunit;

namespace photo.Tests.Domain.Primitives;

public class DormancyDurationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(365)]
    public void ValidDuration_ConstructsSuccessfully(int days)
    {
        var duration = new DormancyDuration(days);
        Assert.Equal(days, duration.Days);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-365)]
    public void NegativeDuration_ThrowsArgumentException(int days)
    {
        Assert.Throws<ArgumentException>(() => new DormancyDuration(days));
    }
}
