using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;

namespace photo.Infrastructure.Features.Taxonomy;

internal sealed class ReparentProposalConfiguration : IEntityTypeConfiguration<ReparentProposal>
{
    public void Configure(EntityTypeBuilder<ReparentProposal> builder)
    {
        builder.ToTable("taxonomy_reparent_proposal");

        builder.HasDiscriminator<string>("status_code")
            .HasValue<PendingReparentProposal>("pending")
            .HasValue<ApprovedReparentProposal>("approved")
            .HasValue<RejectedReparentProposal>("rejected");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new ProposalId(raw));

        builder.Property(p => p.NodeId)
            .HasColumnName("node_id")
            .HasConversion(id => id.Id, raw => new TaxonomyNodeId(raw))
            .IsRequired();

        builder.Property(p => p.CurrentParentId)
            .HasColumnName("current_parent_id")
            .HasConversion(
                id => id == null ? (Guid?)null : id.Id,
                raw => raw == null ? null : new TaxonomyNodeId(raw.Value));

        builder.Property(p => p.ProposedParentId)
            .HasColumnName("proposed_parent_id")
            .HasConversion(id => id.Id, raw => new TaxonomyNodeId(raw))
            .IsRequired();

        builder.Property(p => p.Reason).HasColumnName("reason");

        builder.Property(p => p.ProposedBy)
            .HasColumnName("proposed_by")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.Property(p => p.ProposedAt)
            .HasColumnName("proposed_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<TaxonomyNode>()
            .WithMany()
            .HasForeignKey(p => p.NodeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TaxonomyNode>()
            .WithMany()
            .HasForeignKey(p => p.CurrentParentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TaxonomyNode>()
            .WithMany()
            .HasForeignKey(p => p.ProposedParentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(p => p.ProposedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ApprovedReparentProposalConfiguration : IEntityTypeConfiguration<ApprovedReparentProposal>
{
    public void Configure(EntityTypeBuilder<ApprovedReparentProposal> builder)
    {
        builder.Property(p => p.ReviewedBy)
            .HasColumnName("reviewed_by")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.Property(p => p.ReviewedAt)
            .HasColumnName("reviewed_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Property(p => p.ReviewNotes).HasColumnName("review_notes");

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(p => p.ReviewedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RejectedReparentProposalConfiguration : IEntityTypeConfiguration<RejectedReparentProposal>
{
    public void Configure(EntityTypeBuilder<RejectedReparentProposal> builder)
    {
        builder.Property(p => p.ReviewedBy)
            .HasColumnName("reviewed_by")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.Property(p => p.ReviewedAt)
            .HasColumnName("reviewed_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Property(p => p.ReviewNotes).HasColumnName("review_notes");

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(p => p.ReviewedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
