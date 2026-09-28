namespace photo.Domain.Features.Critiques;

/// <summary>The optional free text of a Critique.</summary>
public record CritiqueText(string Value)
{
    public const int MaxLength = 4000;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"Critique text must be between 1 and {MaxLength} non-whitespace characters.", nameof(Value));

    /// <summary>Blank input means "scores only".</summary>
    public static CritiqueText? FromOptional(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : new CritiqueText(text);
}
