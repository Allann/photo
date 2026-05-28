namespace photo.Api.Features.Taxonomy;

public record TaxonomyNodeResponse(
    Guid Id,
    string Name,
    string Slug,
    string Path,
    Guid? ParentId,
    IReadOnlyList<TaxonomyNodeResponse> Children);
