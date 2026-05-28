using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Shared;

public class BlobIdTests
{
    [Fact]
    public void ValidValue_ConstructsSuccessfully()
    {
        var blobId = new BlobId("images/2026/05/photo.jpg");
        Assert.Equal("images/2026/05/photo.jpg", blobId.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyOrWhitespace_ThrowsArgumentException(string value)
    {
        Assert.Throws<ArgumentException>(() => new BlobId(value));
    }
}
