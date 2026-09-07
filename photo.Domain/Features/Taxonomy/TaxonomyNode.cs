using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Taxonomy;

public class TaxonomyNode
{
    public TaxonomyNodeId Id { get; private set; } = null!;
    public TaxonomyNodeId? ParentId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public Slug Slug { get; private set; } = null!;
    public TaxonomyPath Path { get; private set; } = null!;
    public int SortOrder { get; private set; }
    public UtcTimestamp CreatedAt { get; private set; } = null!;
    public MemberId CreatedBy { get; private set; } = null!;

    public TaxonomyNode? Parent { get; private set; }
    public IReadOnlyCollection<TaxonomyNode> Children => _children;
    private readonly List<TaxonomyNode> _children = [];

    private TaxonomyNode() { }

    public static TaxonomyNode CreateRoot(string name, Slug slug, TaxonomyPath path, MemberId createdBy, UtcTimestamp createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new TaxonomyNode
        {
            Id = new TaxonomyNodeId(Guid.NewGuid()),
            Name = name,
            Slug = slug,
            Path = path,
            SortOrder = 0,
            CreatedBy = createdBy,
            CreatedAt = createdAt,
        };
    }

    public static TaxonomyNode CreateChild(string name, Slug slug, TaxonomyPath path, TaxonomyNodeId parentId, MemberId createdBy, UtcTimestamp createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new TaxonomyNode
        {
            Id = new TaxonomyNodeId(Guid.NewGuid()),
            ParentId = parentId,
            Name = name,
            Slug = slug,
            Path = path,
            SortOrder = 0,
            CreatedBy = createdBy,
            CreatedAt = createdAt,
        };
    }

    public void Reparent(TaxonomyNodeId newParentId, TaxonomyPath newPath, IReadOnlyCollection<TaxonomyNode>? descendants = null)
    {
        var oldPath = Path;
        ParentId = newParentId;
        Path = newPath;

        foreach (var descendant in descendants ?? [])
        {
            descendant.Path = descendant.Path.WithAncestorRenamed(oldPath, newPath);
        }
    }
}
