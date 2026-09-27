namespace photo.Domain.Features.Works;

/// <summary>Optional free text on a Work: conditions, intent, or equipment notes not captured by EXIF.</summary>
public record ShootingContext(string Value)
{
    public const int MaxLength = 2000;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"Shooting Context must be between 1 and {MaxLength} non-whitespace characters.", nameof(Value));

    /// <summary>Blank input means "no Shooting Context".</summary>
    public static ShootingContext? FromOptional(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : new ShootingContext(text);
}
