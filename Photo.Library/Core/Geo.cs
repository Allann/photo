using System.Text.Json.Serialization;

namespace Photo.Library.Core;

/// <summary>
/// A WGS84 position in decimal degrees. Construction rejects non-finite and out-of-range
/// values, so any <see cref="GeoPoint"/> is safe to project, cluster or reverse-geocode.
/// </summary>
public readonly record struct GeoPoint
{
    public double Latitude { get; }
    public double Longitude { get; }

    [JsonConstructor]
    public GeoPoint(double latitude, double longitude)
    {
        if (!IsLatitude(latitude)) throw new ArgumentOutOfRangeException(nameof(latitude), latitude, "Latitude must be finite and within [-90, 90].");
        if (!IsLongitude(longitude)) throw new ArgumentOutOfRangeException(nameof(longitude), longitude, "Longitude must be finite and within [-180, 180].");
        Latitude = latitude;
        Longitude = longitude;
    }

    /// <summary>A point when both halves are present and valid; null otherwise (missing or corrupt metadata).</summary>
    public static GeoPoint? TryCreate(double? latitude, double? longitude) =>
        latitude is { } lat && longitude is { } lon && IsLatitude(lat) && IsLongitude(lon) ? new GeoPoint(lat, lon) : null;

    /// <summary>0,0 is what many writers emit for "no fix", so the UI treats it as unknown.</summary>
    [JsonIgnore]
    public bool IsNullIsland => Latitude == 0 && Longitude == 0;

    public static bool IsLatitude(double value) => double.IsFinite(value) && value is >= -90 and <= 90;
    public static bool IsLongitude(double value) => double.IsFinite(value) && value is >= -180 and <= 180;

    public void Deconstruct(out double latitude, out double longitude) => (latitude, longitude) = (Latitude, Longitude);

    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Latitude:0.######}, {Longitude:0.######}");
}

/// <summary>
/// A latitude/longitude box. <see cref="MinLongitude"/> greater than <see cref="MaxLongitude"/>
/// means the box crosses the antimeridian (e.g. 170 to -170), which a map viewport can do.
/// </summary>
public readonly record struct GeoBounds
{
    public double MinLatitude { get; }
    public double MinLongitude { get; }
    public double MaxLatitude { get; }
    public double MaxLongitude { get; }

    [JsonConstructor]
    public GeoBounds(double minLatitude, double minLongitude, double maxLatitude, double maxLongitude)
    {
        if (!GeoPoint.IsLatitude(minLatitude)) throw new ArgumentOutOfRangeException(nameof(minLatitude), minLatitude, "Latitude must be finite and within [-90, 90].");
        if (!GeoPoint.IsLatitude(maxLatitude)) throw new ArgumentOutOfRangeException(nameof(maxLatitude), maxLatitude, "Latitude must be finite and within [-90, 90].");
        if (!GeoPoint.IsLongitude(minLongitude)) throw new ArgumentOutOfRangeException(nameof(minLongitude), minLongitude, "Longitude must be finite and within [-180, 180].");
        if (!GeoPoint.IsLongitude(maxLongitude)) throw new ArgumentOutOfRangeException(nameof(maxLongitude), maxLongitude, "Longitude must be finite and within [-180, 180].");
        if (minLatitude > maxLatitude) throw new ArgumentException("Minimum latitude must not exceed maximum latitude.", nameof(minLatitude));
        (MinLatitude, MinLongitude, MaxLatitude, MaxLongitude) = (minLatitude, minLongitude, maxLatitude, maxLongitude);
    }

    /// <summary>Bounds of a viewport, clamping to the valid range and wrapping longitudes past ±180.</summary>
    public static GeoBounds FromViewport(double minLatitude, double minLongitude, double maxLatitude, double maxLongitude)
    {
        static double Wrap(double lon) => lon is >= -180 and <= 180 ? lon : ((lon + 180) % 360 + 360) % 360 - 180;
        double minLat = Math.Clamp(minLatitude, -90, 90), maxLat = Math.Clamp(maxLatitude, -90, 90);
        // A viewport spanning the whole world must not wrap into a sliver.
        if (maxLongitude - minLongitude >= 360) return new GeoBounds(minLat, -180, maxLat, 180);
        return new GeoBounds(minLat, Wrap(minLongitude), maxLat, Wrap(maxLongitude));
    }

    /// <summary>Smallest box holding every point, or null when there are none.</summary>
    public static GeoBounds? Enclosing(IEnumerable<GeoPoint> points)
    {
        bool any = false;
        double minLat = 90, maxLat = -90, minLon = 180, maxLon = -180;
        foreach (var p in points)
        {
            any = true;
            minLat = Math.Min(minLat, p.Latitude); maxLat = Math.Max(maxLat, p.Latitude);
            minLon = Math.Min(minLon, p.Longitude); maxLon = Math.Max(maxLon, p.Longitude);
        }
        return any ? new GeoBounds(minLat, minLon, maxLat, maxLon) : null;
    }

    /// <summary>A small box around a point, clamped at the poles and at Â±180Â° (it never wraps).</summary>
    public static GeoBounds Around(GeoPoint p, double padding) => new(
        Math.Max(-90, p.Latitude - padding), Math.Max(-180, p.Longitude - padding),
        Math.Min(90, p.Latitude + padding), Math.Min(180, p.Longitude + padding));

    /// <summary>Smallest box holding both (non-wrapping boxes only).</summary>
    public GeoBounds Union(GeoBounds other) => new(
        Math.Min(MinLatitude, other.MinLatitude), Math.Min(MinLongitude, other.MinLongitude),
        Math.Max(MaxLatitude, other.MaxLatitude), Math.Max(MaxLongitude, other.MaxLongitude));

    [JsonIgnore]
    public bool CrossesAntimeridian => MinLongitude > MaxLongitude;

    public bool Contains(GeoPoint p) =>
        p.Latitude >= MinLatitude && p.Latitude <= MaxLatitude
        && (CrossesAntimeridian
            ? p.Longitude >= MinLongitude || p.Longitude <= MaxLongitude
            : p.Longitude >= MinLongitude && p.Longitude <= MaxLongitude);

    /// <summary>Whether <paramref name="inner"/> lies entirely inside this box (non-wrapping boxes only).</summary>
    public bool Contains(GeoBounds inner) =>
        !CrossesAntimeridian && !inner.CrossesAntimeridian
        && inner.MinLatitude >= MinLatitude && inner.MaxLatitude <= MaxLatitude
        && inner.MinLongitude >= MinLongitude && inner.MaxLongitude <= MaxLongitude;
}
