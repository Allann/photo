namespace Photo.Library;

/// <summary>Lens aperture expressed as an f-number.</summary>
public readonly record struct Aperture
{
    public Aperture(double fNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fNumber, 0d);
        FNumber = fNumber;
    }

    public double FNumber { get; }
    public override string ToString() => $"f/{FNumber:0.###}";
}

/// <summary>Focal length in millimetres.</summary>
public readonly record struct FocalLength
{
    public FocalLength(double millimetres)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(millimetres, 0d);
        Millimetres = millimetres;
    }

    public double Millimetres { get; }
}

/// <summary>Distance from the focal plane to the subject, in metres.</summary>
public readonly record struct SubjectDistance
{
    public SubjectDistance(double metres)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(metres, 0d);
        Metres = metres;
    }

    public double Metres { get; }
}

/// <summary>Exposure time in seconds.</summary>
public readonly record struct ShutterSpeed
{
    public ShutterSpeed(double seconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(seconds, 0d);
        Seconds = seconds;
    }

    public double Seconds { get; }
}

/// <summary>ISO sensitivity using the ISO arithmetic scale.</summary>
public readonly record struct IsoSensitivity
{
    public IsoSensitivity(double value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, 0d);
        Value = value;
    }

    public double Value { get; }
}

/// <summary>Physical sensor dimensions, with an optional preferred circle of confusion.</summary>
public readonly record struct SensorSize
{
    public SensorSize(double widthMillimetres, double heightMillimetres, double? circleOfConfusionMillimetres = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(widthMillimetres, 0d);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(heightMillimetres, 0d);
        if (circleOfConfusionMillimetres is <= 0d)
            throw new ArgumentOutOfRangeException(nameof(circleOfConfusionMillimetres));

        WidthMillimetres = widthMillimetres;
        HeightMillimetres = heightMillimetres;
        CircleOfConfusionMillimetres = circleOfConfusionMillimetres;
    }

    public double WidthMillimetres { get; }
    public double HeightMillimetres { get; }
    public double? CircleOfConfusionMillimetres { get; }
    public static SensorSize FullFrame { get; } = new(36d, 24d, 0.03d);
}
