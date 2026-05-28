namespace photo.Api.Features.Taxonomy;

public record CreateTaxonomyNodeRequest(string Name, string Slug, Guid? ParentId);
