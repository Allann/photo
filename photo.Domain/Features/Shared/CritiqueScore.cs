namespace photo.Domain.Features.Shared;

public record CritiqueScore(int Value)
{
    public int Value { get; init; } =
        Value is >= 0 and <= 10
            ? Value
            : throw new ArgumentException("CritiqueScore must be between 0 and 10 inclusive.", nameof(Value));
}
