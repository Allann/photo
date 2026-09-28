using Photo.Library.Media;

namespace Photo.Library.Tests;

public sealed class GpsCoordinateTests
{
    [Fact]
    public void Parses_and_formats_an_exif_style_coordinate_without_mutation()
    {
        var coordinate = GpsCoordinate.Parse("27,28,30S");

        Assert.Equal(-27.475m, coordinate.DecimalDegrees);
        Assert.Equal("27,28,30S", coordinate.ToString("X"));
        Assert.Equal("27° 28' 30\" S", coordinate.ToString("D"));
    }

    [Fact]
    public void Rejects_invalid_minutes() => Assert.False(GpsCoordinate.TryParse("27,60,0S", out _));
}
