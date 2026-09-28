namespace photo.Domain.Features.Works;

/// <summary>Optional short text on a Version describing what changed from the previous Version.</summary>
public record VersionNote(string Value)
{
    public const int MaxLength = 500;

    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= MaxLength
            ? Value.Trim()
            : throw new ArgumentException($"Version Note must be between 1 and {MaxLength} non-whitespace characters.", nameof(Value));

    /// <summary>Blank input means "no Version Note".</summary>
    public static VersionNote? FromOptional(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : new VersionNote(text);
}
