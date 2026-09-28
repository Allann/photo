using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Critiques;
using photo.Domain.Features.Events;
using photo.Domain.Features.Moderation;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Taxonomy;
using photo.Domain.Features.Works;

namespace photo.Infrastructure.Data;

public class PhotoDbContext(DbContextOptions<PhotoDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<DataExport> DataExports => Set<DataExport>();
    public DbSet<TaxonomyNode> TaxonomyNodes => Set<TaxonomyNode>();
    public DbSet<ReparentProposal> ReparentProposals => Set<ReparentProposal>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupTaxonomy> GroupTaxonomies => Set<GroupTaxonomy>();
    public DbSet<GroupMembership> GroupMemberships => Set<GroupMembership>();
    public DbSet<GroupAdmin> GroupAdmins => Set<GroupAdmin>();
    public DbSet<LapsedGroupAdmin> LapsedGroupAdmins => Set<LapsedGroupAdmin>();
    public DbSet<Work> Works => Set<Work>();
    public DbSet<WorkVersion> WorkVersions => Set<WorkVersion>();
    public DbSet<Series> Series => Set<Series>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Appreciation> Appreciations => Set<Appreciation>();
    public DbSet<Critique> Critiques => Set<Critique>();
    public DbSet<CritiqueCriterion> CritiqueCriteria => Set<CritiqueCriterion>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<EventRsvp> EventRsvps => Set<EventRsvp>();
    public DbSet<ShootInvite> ShootInvites => Set<ShootInvite>();
    public DbSet<ShootInviteAnswer> ShootInviteAnswers => Set<ShootInviteAnswer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PhotoDbContext).Assembly);
    }
}
