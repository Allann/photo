using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Taxonomy;
using photo.Domain.Features.Works;

namespace photo.Infrastructure.Data;

public class PhotoDbContext(DbContextOptions<PhotoDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<TaxonomyNode> TaxonomyNodes => Set<TaxonomyNode>();
    public DbSet<ReparentProposal> ReparentProposals => Set<ReparentProposal>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupTaxonomy> GroupTaxonomies => Set<GroupTaxonomy>();
    public DbSet<GroupMembership> GroupMemberships => Set<GroupMembership>();
    public DbSet<Work> Works => Set<Work>();
    public DbSet<WorkVersion> WorkVersions => Set<WorkVersion>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Appreciation> Appreciations => Set<Appreciation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PhotoDbContext).Assembly);
    }
}
