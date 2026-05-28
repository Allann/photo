namespace photo.Domain.Primitives;

public record UtcTimestamp(DateTime Value)
{
    public DateTime Value { get; init; } =
        Value.Kind == DateTimeKind.Utc
            ? Value
            : throw new ArgumentException("UtcTimestamp must have DateTimeKind.Utc.", nameof(Value));
}
