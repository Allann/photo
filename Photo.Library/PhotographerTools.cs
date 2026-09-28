namespace Photo.Library;

/// <summary>Pure calculations suitable for photography UI tools.</summary>
public static class PhotographerTools
{
    public static DepthOfField CalculateDepthOfField(DepthOfFieldInput input)
    {
        var sensor = input.Sensor;
        var focalLength = input.FocalLength.Millimetres;
        var aperture = input.Aperture.FNumber;
        var subject = input.SubjectDistance.Metres;
        var circleOfConfusion = sensor.CircleOfConfusionMillimetres
            ?? Math.Sqrt((sensor.WidthMillimetres * sensor.WidthMillimetres) + (sensor.HeightMillimetres * sensor.HeightMillimetres)) / 1500d;
        var focalLengthMetres = focalLength / 1000d;
        var hyperfocal = ((focalLength * focalLength) / (aperture * circleOfConfusion) + focalLength) / 1000d;
        var near = (hyperfocal * subject) / (hyperfocal + subject - focalLengthMetres);
        var farDenominator = hyperfocal - (subject - focalLengthMetres);
        var far = farDenominator <= 0d ? double.PositiveInfinity : hyperfocal * subject / farDenominator;

        return new DepthOfField(circleOfConfusion, hyperfocal, near, far, subject - near,
            double.IsPositiveInfinity(far) ? double.PositiveInfinity : far - subject,
            AngleOfView(sensor.WidthMillimetres, input.FocalLength),
            AngleOfView(sensor.HeightMillimetres, input.FocalLength));
    }

    public static double AngleOfView(double sensorDimensionMillimetres, FocalLength focalLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sensorDimensionMillimetres, 0d);
        return 2d * Math.Atan(sensorDimensionMillimetres / (2d * focalLength.Millimetres)) * 180d / Math.PI;
    }

    /// <summary>Calculates exposure values from an aperture, exposure time, and ISO sensitivity.</summary>
    public static ExposureTriangle CalculateExposureTriangle(ExposureTriangleInput input)
    {
        var ev100 = Math.Log2((input.Aperture.FNumber * input.Aperture.FNumber) / input.ShutterSpeed.Seconds);
        return new ExposureTriangle(ev100, ev100 - Math.Log2(input.IsoSensitivity.Value / 100d));
    }
}

public readonly record struct DepthOfFieldInput(SensorSize Sensor, FocalLength FocalLength, Aperture Aperture, SubjectDistance SubjectDistance);

public readonly record struct DepthOfField(double CircleOfConfusionMillimetres, double HyperfocalDistanceMetres,
    double NearFocusDistanceMetres, double FarFocusDistanceMetres, double NearDepthOfFieldMetres,
    double FarDepthOfFieldMetres, double HorizontalAngleOfViewDegrees, double VerticalAngleOfViewDegrees);

public readonly record struct ExposureTriangleInput(Aperture Aperture, ShutterSpeed ShutterSpeed, IsoSensitivity IsoSensitivity);

/// <summary>Exposure value at ISO 100 and at the selected ISO.</summary>
public readonly record struct ExposureTriangle(double Ev100, double EvAtSelectedIso);
