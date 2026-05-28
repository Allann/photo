using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Taxonomy;

namespace photo.Infrastructure.Data;

public class PhotoDbContext(DbContextOptions<PhotoDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<TaxonomyNode> TaxonomyNodes => Set<TaxonomyNode>();
    public DbSet<ReparentProposal> ReparentProposals => Set<ReparentProposal>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupTaxonomy> GroupTaxonomies => Set<GroupTaxonomy>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PhotoDbContext).Assembly);
    }
}
