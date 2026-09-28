using System.Globalization;

namespace Photo.Library.Media;

public enum GpsDirection
{
    North,
    South,
    East,
    West
}

/// <summary>
/// An immutable GPS coordinate in degrees, minutes, and seconds.
/// It preserves the optional cardinal direction needed by EXIF and XMP.
/// </summary>
public readonly record struct GpsCoordinate
{
    public GpsCoordinate(decimal degrees, decimal minutes, decimal seconds, GpsDirection? direction = null)
    {
        if (minutes is < 0 or >= 60) throw new ArgumentOutOfRangeException(nameof(minutes));
        if (seconds is < 0 or >= 60) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (direction is not null && degrees < 0) throw new ArgumentOutOfRangeException(nameof(degrees));
        Degrees = degrees;
        Minutes = minutes;
        Seconds = seconds;
        Direction = direction;
    }

    public decimal Degrees { get; }
    public decimal Minutes { get; }
    public decimal Seconds { get; }
    public GpsDirection? Direction { get; }

    public decimal DecimalDegrees =>
        (Degrees + Minutes / 60m + Seconds / 3600m) * (Direction is GpsDirection.South or GpsDirection.West ? -1m : 1m);

    public static GpsCoordinate FromDecimal(decimal value, GpsDirection? direction = null)
    {
        var magnitude = Math.Abs(value);
        var degrees = decimal.Truncate(magnitude);
        var minutesValue = (magnitude - degrees) * 60m;
        var minutes = decimal.Truncate(minutesValue);
        var seconds = (minutesValue - minutes) * 60m;

        return new GpsCoordinate(direction is null ? value < 0 ? -degrees : degrees : degrees, minutes, seconds, direction);
    }

    public static bool TryParse(string? value, out GpsCoordinate coordinate)
    {
        coordinate = default;
        if (string.IsNullOrWhiteSpace(value)) return false;

        var text = value.Trim();
        var direction = ParseDirection(text[^1]);
        if (direction is not null) text = text[..^1].Trim();

        var parts = text.Split([',', '°', '\'', '"', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 3 || !TryDecimal(parts[0], out var degrees)) return false;
        var minutes = 0m;
        var seconds = 0m;
        if (parts.Length > 1 && !TryDecimal(parts[1], out minutes)) return false;
        if (parts.Length > 2 && !TryDecimal(parts[2], out seconds)) return false;

        try
        {
            coordinate = new GpsCoordinate(degrees, minutes, seconds, direction);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public static GpsCoordinate Parse(string value) =>
        TryParse(value, out var coordinate) ? coordinate : throw new FormatException("Invalid GPS coordinate.");

    public override string ToString() => ToString("X");

    public string ToString(string? format)
    {
        var style = string.IsNullOrWhiteSpace(format) ? 'X' : char.ToUpperInvariant(format[0]);
        if (style == 'N') return DecimalDegrees.ToString("0.0######", CultureInfo.InvariantCulture);
        if (style is not ('X' or 'D')) throw new FormatException("GPS format must be X, D, or N.");

        var separator = style == 'X' ? "," : "° ";
        var suffix = Direction switch
        {
            GpsDirection.North => "N",
            GpsDirection.South => "S",
            GpsDirection.East => "E",
            GpsDirection.West => "W",
            _ => ""
        };
        var rendered = $"{Math.Abs(Degrees):0}{separator}{Minutes:0}{(style == 'X' ? "," : "' ")}{Seconds:0.######}{(style == 'D' ? "\"" : "")}";
        return suffix.Length == 0 ? rendered : $"{rendered}{(style == 'D' ? " " : "")}{suffix}";
    }

    private static GpsDirection? ParseDirection(char value) => char.ToUpperInvariant(value) switch
    {
        'N' => GpsDirection.North,
        'S' => GpsDirection.South,
        'E' => GpsDirection.East,
        'W' => GpsDirection.West,
        _ => null
    };

    private static bool TryDecimal(string value, out decimal result) =>
        decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result) ||
        decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out result);
}
