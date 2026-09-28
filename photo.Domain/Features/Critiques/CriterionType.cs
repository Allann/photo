namespace photo.Domain.Features.Critiques;

/// <summary>Whether a Critique Criterion measures craft (Technical Score) or creative vision (Subjective Score).</summary>
public sealed record CriterionType
{
    public static readonly CriterionType Technical = new("technical");
    public static readonly CriterionType Subjective = new("subjective");

    public string Code { get; }

    private CriterionType(string code) => Code = code;

    public static CriterionType FromCode(string code) => code switch
    {
        "technical" => Technical,
        "subjective" => Subjective,
        _ => throw new ArgumentException($"Unknown criterion type '{code}'. Use 'technical' or 'subjective'.", nameof(code)),
    };

    public override string ToString() => Code;
}
