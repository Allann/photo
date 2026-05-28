namespace photo.Domain.Features.Identity;

public record Alias(string Value)
{
    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= 50
            ? Value.Trim()
            : throw new ArgumentException("Alias must be between 1 and 50 non-whitespace characters.", nameof(Value));
}
