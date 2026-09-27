using System.Text.Json;
using System.Text.Json.Serialization;

namespace Photo.Library.Core;

/// <summary>
/// Clock and storage conventions for points in time.
/// </summary>
/// <remarks>
/// In memory a point in time is a <see cref="DateTimeOffset"/>; the unit it is stored in is a
/// database/JSON detail. SQLite columns hold whole Unix seconds (<see cref="Sql"/> converts
/// on bind and read), except scan stamps, which are milliseconds (<see cref="ScanStamp"/>).
/// A <see cref="TimeSpan"/> is a length of time (video duration, "last N days"), never a point.
/// </remarks>
public static class Time
{
    /// <summary>Now, truncated to the whole second a timestamp column stores, so it round-trips unchanged.</summary>
    public static DateTimeOffset Now() => DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    /// <summary>A stored Unix-seconds value; 0 and out-of-range values are "unknown".</summary>
    public static DateTimeOffset? FromUnixSeconds(long? seconds) =>
        seconds is { } s and not 0 and >= -62_135_596_800 and <= 253_402_300_799 ? DateTimeOffset.FromUnixTimeSeconds(s) : null;
}

/// <summary>
/// The mark-and-sweep generation of a library scan: files not re-stamped by the current scan
/// are removed. Stored as Unix milliseconds so two scans within one second stay distinct.
/// </summary>
public readonly record struct ScanStamp(DateTimeOffset At) : IComparable<ScanStamp>
{
    /// <summary>Older than every scan, so a row carrying it is swept by the next scan unless re-stamped.</summary>
    public static readonly ScanStamp Never = FromUnixMilliseconds(0);

    public static ScanStamp Now() => FromUnixMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    public static ScanStamp FromUnixMilliseconds(long ms) => new(DateTimeOffset.FromUnixTimeMilliseconds(ms));

    /// <summary>A stored stamp; 0 means "never scanned".</summary>
    public static ScanStamp? FromStored(long? ms) => ms is { } v and > 0 ? FromUnixMilliseconds(v) : null;

    public long UnixMilliseconds => At.ToUnixTimeMilliseconds();
    public int CompareTo(ScanStamp other) => At.CompareTo(other.At);
}

/// <summary>Keeps a <see cref="DateTimeOffset"/> persisted as Unix seconds, as the long-typed property was.</summary>
public sealed class UnixSecondsJsonConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64());
    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.ToUnixTimeSeconds());
}
