using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Shared;

public class UtcTimestampTests
{
    [Fact]
    public void UtcDateTime_ConstructsSuccessfully()
    {
        var now = DateTime.UtcNow;
        var timestamp = new UtcTimestamp(now);
        Assert.Equal(now, timestamp.Value);
        Assert.Equal(DateTimeKind.Utc, timestamp.Value.Kind);
    }

    [Fact]
    public void LocalDateTime_ThrowsArgumentException()
    {
        var local = DateTime.Now;
        Assert.Throws<ArgumentException>(() => new UtcTimestamp(local));
    }

    [Fact]
    public void UnspecifiedDateTime_ThrowsArgumentException()
    {
        var unspecified = new DateTime(2026, 1, 1);
        Assert.Equal(DateTimeKind.Unspecified, unspecified.Kind);
        Assert.Throws<ArgumentException>(() => new UtcTimestamp(unspecified));
    }
}
