using System.Text.RegularExpressions;

namespace Photo.Library.Media;

/// <summary>Best-effort lens make inference used when EXIF LensMake is missing.</summary>
public static partial class Lens
{
    enum RuleKind { StartsWith, Contains }

    // Keep more specific rules first.
    static readonly (string Needle, string Make, RuleKind Kind)[] Rules =
    [
        ("CANON", "Canon", RuleKind.StartsWith),
        ("CN-E", "Canon", RuleKind.StartsWith),
        ("TS-E", "Canon", RuleKind.StartsWith),
        ("MP-E", "Canon", RuleKind.StartsWith),
        ("RF-S", "Canon", RuleKind.StartsWith),
        ("RF", "Canon", RuleKind.StartsWith),
        ("EF-S", "Canon", RuleKind.StartsWith),
        ("EF-M", "Canon", RuleKind.StartsWith),
        ("EF", "Canon", RuleKind.StartsWith),
        ("NIKKOR", "Nikon", RuleKind.Contains),
        ("SONY", "Sony", RuleKind.StartsWith),
        ("SEL", "Sony", RuleKind.StartsWith),
        ("FE ", "Sony", RuleKind.StartsWith),
        ("E ", "Sony", RuleKind.StartsWith),
        ("E PZ ", "Sony", RuleKind.StartsWith),
        ("FUJINON", "Fujifilm", RuleKind.StartsWith),
        ("XF", "Fujifilm", RuleKind.StartsWith),
        ("XC", "Fujifilm", RuleKind.StartsWith),
        ("GF", "Fujifilm", RuleKind.StartsWith),
        ("LUMIX", "Panasonic", RuleKind.StartsWith),
        ("LEICA DG", "Panasonic", RuleKind.StartsWith),
        ("LEICA D", "Panasonic", RuleKind.StartsWith),
        ("LEICA", "Leica", RuleKind.StartsWith),
        ("TAMRON", "Tamron", RuleKind.StartsWith),
        (" DI III-A", "Tamron", RuleKind.Contains),
        (" DI III", "Tamron", RuleKind.Contains),
        (" DI II", "Tamron", RuleKind.Contains),
        (" DI ", "Tamron", RuleKind.Contains),
        ("SIGMA", "Sigma", RuleKind.StartsWith),
        ("TOKINA", "Tokina", RuleKind.StartsWith),
        ("AT-X", "Tokina", RuleKind.StartsWith),
        ("SAMYANG", "Samyang", RuleKind.StartsWith),
        ("ROKINON", "Samyang", RuleKind.StartsWith),
        ("VOIGTLANDER", "Voigtlander", RuleKind.StartsWith),
        ("TTARTISAN", "TTArtisan", RuleKind.StartsWith),
        ("7ARTISANS", "7Artisans", RuleKind.StartsWith),
        ("VILTROX", "Viltrox", RuleKind.StartsWith),
    ];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    static string NormalizeModel(string input) =>
        Whitespace().Split(input.Trim().ToUpperInvariant()).Where(s => s.Length > 0) is var parts ? string.Join(" ", parts) : "";

    /// <summary>Infer lens make from lens model naming patterns.</summary>
    public static string? InferLensMake(string lensModel)
    {
        var normalized = NormalizeModel(lensModel);
        if (normalized.Length == 0) return null;
        foreach (var (needle, make, kind) in Rules)
        {
            bool match = kind == RuleKind.StartsWith
                ? normalized.StartsWith(needle, StringComparison.Ordinal)
                : normalized.Contains(needle, StringComparison.Ordinal);
            if (match) return make;
        }
        return null;
    }
}
