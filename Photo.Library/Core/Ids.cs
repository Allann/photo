using System.Text.Json;
using System.Text.Json.Serialization;

namespace Photo.Library.Core;

/// <summary>
/// A SQLite row id for one kind of entity. Each kind is its own type, so passing a folder id
/// where a file id is expected no longer compiles. Row ids are always positive; "no entity"
/// is expressed with a nullable id, never with 0.
/// </summary>
/// <remarks>
/// <c>ToString()</c> returns the bare number because ids are interpolated into SQL
/// <c>IN (...)</c> lists and cache keys. <c>default(TId)</c> skips validation (a struct
/// limitation); never use it as a value.
/// </remarks>
public interface IEntityId
{
    long Value { get; }
}

/// <inheritdoc cref="IEntityId"/>
public interface IEntityId<TSelf> : IEntityId where TSelf : struct, IEntityId<TSelf>
{
    static abstract TSelf From(long value);
}

static class EntityId
{
    public static long Validate(long value, string kind) =>
        value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, $"{kind} must be a positive row id.");
}

/// <summary>Writes an id as its bare number, matching the JSON the long-typed properties produced.</summary>
public sealed class EntityIdJsonConverter<TId> : JsonConverter<TId> where TId : struct, IEntityId<TId>
{
    public override TId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        TId.From(reader.TokenType == JsonTokenType.String ? long.Parse(reader.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : reader.GetInt64());
    public override void Write(Utf8JsonWriter writer, TId value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);
    public override TId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        TId.From(long.Parse(reader.GetString()!, System.Globalization.CultureInfo.InvariantCulture));
    public override void WriteAsPropertyName(Utf8JsonWriter writer, TId value, JsonSerializerOptions options) =>
        writer.WritePropertyName(value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

[JsonConverter(typeof(EntityIdJsonConverter<FileId>))]
public readonly record struct FileId : IEntityId<FileId>, IComparable<FileId>
{
    public long Value { get; }
    public FileId(long value) => Value = EntityId.Validate(value, nameof(FileId));
    public static FileId From(long value) => new(value);
    public int CompareTo(FileId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

[JsonConverter(typeof(EntityIdJsonConverter<FolderId>))]
public readonly record struct FolderId : IEntityId<FolderId>, IComparable<FolderId>
{
    public long Value { get; }
    public FolderId(long value) => Value = EntityId.Validate(value, nameof(FolderId));
    public static FolderId From(long value) => new(value);
    public int CompareTo(FolderId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

[JsonConverter(typeof(EntityIdJsonConverter<AlbumId>))]
public readonly record struct AlbumId : IEntityId<AlbumId>, IComparable<AlbumId>
{
    public long Value { get; }
    public AlbumId(long value) => Value = EntityId.Validate(value, nameof(AlbumId));
    public static AlbumId From(long value) => new(value);
    public int CompareTo(AlbumId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

[JsonConverter(typeof(EntityIdJsonConverter<CollectionId>))]
public readonly record struct CollectionId : IEntityId<CollectionId>, IComparable<CollectionId>
{
    public long Value { get; }
    public CollectionId(long value) => Value = EntityId.Validate(value, nameof(CollectionId));
    public static CollectionId From(long value) => new(value);
    public int CompareTo(CollectionId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

[JsonConverter(typeof(EntityIdJsonConverter<PersonId>))]
public readonly record struct PersonId : IEntityId<PersonId>, IComparable<PersonId>
{
    public long Value { get; }
    public PersonId(long value) => Value = EntityId.Validate(value, nameof(PersonId));
    public static PersonId From(long value) => new(value);
    public int CompareTo(PersonId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

[JsonConverter(typeof(EntityIdJsonConverter<FaceId>))]
public readonly record struct FaceId : IEntityId<FaceId>, IComparable<FaceId>
{
    public long Value { get; }
    public FaceId(long value) => Value = EntityId.Validate(value, nameof(FaceId));
    public static FaceId From(long value) => new(value);
    public int CompareTo(FaceId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

[JsonConverter(typeof(EntityIdJsonConverter<TagId>))]
public readonly record struct TagId : IEntityId<TagId>, IComparable<TagId>
{
    public long Value { get; }
    public TagId(long value) => Value = EntityId.Validate(value, nameof(TagId));
    public static TagId From(long value) => new(value);
    public int CompareTo(TagId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

[JsonConverter(typeof(EntityIdJsonConverter<TagGroupId>))]
public readonly record struct TagGroupId : IEntityId<TagGroupId>, IComparable<TagGroupId>
{
    public long Value { get; }
    public TagGroupId(long value) => Value = EntityId.Validate(value, nameof(TagGroupId));
    public static TagGroupId From(long value) => new(value);
    public int CompareTo(TagGroupId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// For persisted settings: reads a stored id leniently, treating null, 0 or a negative number
/// (the old "none" values) as no id, so configs written before typed ids still load.
/// </summary>
public sealed class LenientEntityIdJsonConverter<TId> : JsonConverter<TId?> where TId : struct, IEntityId<TId>
{
    public override bool HandleNull => true;

    public override TId? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var v) && v > 0 ? TId.From(v) : null;

    public override void Write(Utf8JsonWriter writer, TId? value, JsonSerializerOptions options)
    {
        if (value is { } id) writer.WriteNumberValue(id.Value);
        else writer.WriteNullValue();
    }
}

/// <summary>Lenient list form of <see cref="LenientEntityIdJsonConverter{TId}"/>: invalid entries are dropped.</summary>
public sealed class LenientEntityIdListJsonConverter<TId> : JsonConverter<List<TId>> where TId : struct, IEntityId<TId>
{
    public override List<TId> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var list = new List<TId>();
        if (reader.TokenType != JsonTokenType.StartArray) { reader.Skip(); return list; }
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var v) && v > 0) list.Add(TId.From(v));
            else reader.Skip();
        }
        return list;
    }

    public override void Write(Utf8JsonWriter writer, List<TId> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var id in value) writer.WriteNumberValue(id.Value);
        writer.WriteEndArray();
    }
}
