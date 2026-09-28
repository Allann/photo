namespace Photo.Library.Tests;

public sealed class PhotographerToolsTests
{
    [Fact]
    public void CalculateDepthOfField_returns_immutable_distances_for_a_full_frame_lens()
    {
        var result = PhotographerTools.CalculateDepthOfField(new DepthOfFieldInput(
            SensorSize.FullFrame, new FocalLength(50d), new Aperture(2.8d), new SubjectDistance(3d)));

        Assert.True(result.NearFocusDistanceMetres < 3d);
        Assert.True(result.FarFocusDistanceMetres > 3d);
        Assert.True(result.HyperfocalDistanceMetres > 0d);
    }

    [Fact]
    public void Value_types_reject_non_physical_values()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Aperture(0d));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FocalLength(-1d));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SensorSize(0d, 24d));
    }

    [Fact]
    public void CalculateDepthOfField_returns_infinite_far_focus_at_hyperfocal_distance()
    {
        var result = PhotographerTools.CalculateDepthOfField(new DepthOfFieldInput(
            new SensorSize(36d, 24d, 0.03d), new FocalLength(50d), new Aperture(8d), new SubjectDistance(11d)));

        Assert.True(double.IsPositiveInfinity(result.FarFocusDistanceMetres));
        Assert.Equal(39.5978d, result.HorizontalAngleOfViewDegrees, 3);
    }

    [Fact]
    public void CalculateExposureTriangle_returns_ev100_and_iso_adjusted_ev()
    {
        var result = PhotographerTools.CalculateExposureTriangle(new ExposureTriangleInput(
            new Aperture(2.8d), new ShutterSpeed(1d / 60d), new IsoSensitivity(400d)));

        Assert.Equal(8.88d, result.Ev100, 2);
        Assert.Equal(6.88d, result.EvAtSelectedIso, 2);
    }
}
