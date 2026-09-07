using System.Text.RegularExpressions;

namespace photo.Domain.Features.Taxonomy;

public record TaxonomyPath(string Value)
{
    private static readonly Regex Pattern =
        new(@"^(/[a-z0-9]+(?:-[a-z0-9]+)*)+$", RegexOptions.Compiled);

    public string Value { get; init; } =
        Pattern.IsMatch(Value)
            ? Value
            : throw new ArgumentException(
                "TaxonomyPath must be non-empty, start with '/', be lowercase, and use '/' to separate alphanumeric segments.",
                nameof(Value));

    public TaxonomyPath WithAncestorRenamed(TaxonomyPath oldAncestorPath, TaxonomyPath newAncestorPath) =>
        Value.StartsWith(oldAncestorPath.Value + "/", StringComparison.Ordinal)
            ? new TaxonomyPath(newAncestorPath.Value + Value[oldAncestorPath.Value.Length..])
            : throw new ArgumentException(
                $"'{Value}' is not a descendant of '{oldAncestorPath.Value}'.", nameof(oldAncestorPath));
}
