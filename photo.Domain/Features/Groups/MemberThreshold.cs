namespace photo.Domain.Features.Groups;

public record MemberThreshold(int Value)
{
    public int Value { get; init; } =
        Value >= 1
            ? Value
            : throw new ArgumentException("MemberThreshold must be a positive integer (≥ 1).", nameof(Value));
}
