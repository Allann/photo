using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;

namespace photo.Infrastructure.Features.Groups;

internal sealed class GroupTaxonomyConfiguration : IEntityTypeConfiguration<GroupTaxonomy>
{
    public void Configure(EntityTypeBuilder<GroupTaxonomy> builder)
    {
        builder.ToTable("group_taxonomy");

        builder.HasKey(gt => gt.Id);
        builder.Property(gt => gt.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new GroupTaxonomyId(raw));

        builder.Property(gt => gt.GroupId)
            .HasColumnName("group_id")
            .HasConversion(id => id.Id, raw => new GroupId(raw))
            .IsRequired();

        builder.Property(gt => gt.TaxonomyNodeId)
            .HasColumnName("taxonomy_node_id")
            .HasConversion(id => id.Id, raw => new TaxonomyNodeId(raw))
            .IsRequired();

        builder.Property(gt => gt.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Property(gt => gt.CreatedBy)
            .HasColumnName("created_by")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.HasOne(gt => gt.Group)
            .WithMany(g => g.TaxonomyLinks)
            .HasForeignKey(gt => gt.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(gt => gt.TaxonomyNode)
            .WithMany()
            .HasForeignKey(gt => gt.TaxonomyNodeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(gt => gt.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(gt => new { gt.GroupId, gt.TaxonomyNodeId }).IsUnique();
        builder.HasIndex(gt => gt.TaxonomyNodeId);
        builder.HasIndex(gt => gt.GroupId);
    }
}
