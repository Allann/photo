namespace photo.Api.Features.Critique;

public sealed record ScoreRequest(string Criterion, int Score);

/// <summary>One score per current Critique Criterion, plus optional free text.</summary>
public sealed record SubmitCritiqueRequest(IReadOnlyList<ScoreRequest> Scores, string? Text);

public sealed record CriterionResponse(string Code, string Label, string Type, int SortOrder);

public sealed record ScoreResponse(string Criterion, string Label, string Type, int Score);

public sealed record CritiqueResponse(
    Guid Id,
    Guid PostId,
    Guid CriticId,
    string CriticAlias,
    string? Text,
    IReadOnlyList<ScoreResponse> Scores,
    DateTime SubmittedAt);

public sealed record CriterionAggregateResponse(string Criterion, string Label, string Type, double Mean, int Count);

/// <summary>The mean score per criterion across a Post's Critiques.</summary>
public sealed record CritiqueAggregateResponse(Guid PostId, int CritiqueCount, IReadOnlyList<CriterionAggregateResponse> Criteria);
