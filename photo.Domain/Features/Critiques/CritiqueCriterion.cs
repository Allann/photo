namespace photo.Domain.Features.Critiques;

/// <summary>
/// One dimension a Critique is scored on (glossary: Critique Criteria). Configured by the Site Admin.
/// The code is immutable because recorded scores refer to it.
/// </summary>
public sealed class CritiqueCriterion
{
    public const int MaxCodeLength = 64;
    public const int MaxLabelLength = 100;

    public string Code { get; private set; } = null!;
    public string Label { get; private set; } = null!;
    public CriterionType Type { get; private set; } = null!;
    public int SortOrder { get; private set; }

    private CritiqueCriterion() { }

    public static CritiqueCriterion Create(string code, string label, CriterionType type, int sortOrder) =>
        new() { Code = ValidCode(code), Label = ValidLabel(label), Type = type, SortOrder = sortOrder };

    public void Relabel(string label) => Label = ValidLabel(label);

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;

    private static string ValidCode(string code) =>
        !string.IsNullOrWhiteSpace(code)
        && code.Length <= MaxCodeLength
        && code.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')
            ? code
            : throw new ArgumentException($"A criterion code is 1–{MaxCodeLength} lowercase letters, digits or underscores.", nameof(code));

    private static string ValidLabel(string label) =>
        !string.IsNullOrWhiteSpace(label) && label.Trim().Length <= MaxLabelLength
            ? label.Trim()
            : throw new ArgumentException($"A criterion label is 1–{MaxLabelLength} characters.", nameof(label));
}
