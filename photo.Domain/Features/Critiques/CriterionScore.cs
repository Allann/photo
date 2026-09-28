using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Critiques;

/// <summary>A Critique's 0–10 score on one Critique Criterion.</summary>
public sealed record CriterionScore(string CriterionCode, CritiqueScore Score);
