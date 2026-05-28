using System.Text.RegularExpressions;

namespace photo.Domain.Features.Taxonomy;

public record Slug(string Value)
{
    private static readonly Regex Pattern =
        new(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled);

    public string Value { get; init; } =
        Pattern.IsMatch(Value)
            ? Value
            : throw new ArgumentException(
                "Slug must be lowercase alphanumeric with hyphens, no leading or trailing hyphens.",
                nameof(Value));
}
