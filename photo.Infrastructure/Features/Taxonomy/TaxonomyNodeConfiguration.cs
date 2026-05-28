using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;

namespace photo.Infrastructure.Features.Taxonomy;

internal sealed class TaxonomyNodeConfiguration : IEntityTypeConfiguration<TaxonomyNode>
{
    public void Configure(EntityTypeBuilder<TaxonomyNode> builder)
    {
        builder.ToTable("taxonomy_node");

        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new TaxonomyNodeId(raw));

        builder.Property(n => n.ParentId)
            .HasColumnName("parent_id")
            .HasConversion(id => id == null ? (Guid?)null : id.Id, raw => raw == null ? null : new TaxonomyNodeId(raw.Value));

        builder.Property(n => n.Name)
            .HasColumnName("name")
            .IsRequired();

        builder.Property(n => n.Slug)
            .HasColumnName("slug")
            .HasConversion(s => s.Value, raw => new Slug(raw))
            .IsRequired();

        builder.HasIndex(n => n.Slug).IsUnique();

        builder.Property(n => n.Path)
            .HasColumnName("path")
            .HasConversion(p => p.Value, raw => new TaxonomyPath(raw))
            .IsRequired();

        builder.HasIndex(n => n.Path);

        builder.Property(n => n.SortOrder)
            .HasColumnName("sort_order")
            .HasDefaultValue(0);

        builder.Property(n => n.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Property(n => n.CreatedBy)
            .HasColumnName("created_by")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.HasOne(n => n.Parent)
            .WithMany(n => n.Children)
            .HasForeignKey(n => n.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(n => n.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(n => n.ParentId);
    }
}
