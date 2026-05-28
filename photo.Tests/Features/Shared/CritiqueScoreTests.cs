using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Shared;

public class CritiqueScoreTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(10)]
    public void ValidScore_ConstructsSuccessfully(int value)
    {
        var score = new CritiqueScore(value);
        Assert.Equal(value, score.Value);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    [InlineData(100)]
    public void OutOfRangeScore_ThrowsArgumentException(int value)
    {
        Assert.Throws<ArgumentException>(() => new CritiqueScore(value));
    }
}
