using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Critiques;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Moderation;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Moderation;

internal sealed class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        builder.ToTable("report");

        builder.HasDiscriminator<string>("target_type")
            .HasValue<PostReport>("post")
            .HasValue<CritiqueReport>("critique");

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").HasConversion(id => id.Id, raw => new ReportId(raw));
        builder.Property(r => r.GroupId).HasColumnName("group_id").HasConversion(id => id.Id, raw => new GroupId(raw)).IsRequired();
        builder.Property(r => r.ReporterId).HasColumnName("reporter_id").HasConversion(id => id.Id, raw => new MemberId(raw)).IsRequired();
        builder.Property(r => r.Reason)
            .HasColumnName("reason")
            .HasMaxLength(ReportReason.MaxLength)
            .HasConversion(r => r.Value, raw => new ReportReason(raw))
            .IsRequired();
        builder.Property(r => r.ReportedAt)
            .HasColumnName("reported_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.OwnsOne(r => r.Resolution, resolution =>
        {
            resolution.Property(x => x.ResolvedBy).HasColumnName("resolved_by").HasConversion(id => id.Id, raw => new MemberId(raw));
            resolution.Property(x => x.ResolvedAt).HasColumnName("resolved_at").HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw));
            resolution.Property(x => x.Note).HasColumnName("resolution_note").HasMaxLength(1000);
        });
        builder.Navigation(r => r.Resolution).IsRequired(false);

        builder.HasOne<Group>().WithMany().HasForeignKey(r => r.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => r.GroupId);
    }
}

internal sealed class PostReportConfiguration : IEntityTypeConfiguration<PostReport>
{
    public void Configure(EntityTypeBuilder<PostReport> builder)
    {
        builder.Property(r => r.PostId).HasColumnName("post_id").HasConversion(id => id.Id, raw => new PostId(raw));
        // Removing the Post settles its Reports.
        builder.HasOne<Post>().WithMany().HasForeignKey(r => r.PostId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CritiqueReportConfiguration : IEntityTypeConfiguration<CritiqueReport>
{
    public void Configure(EntityTypeBuilder<CritiqueReport> builder)
    {
        builder.Property(r => r.CritiqueId).HasColumnName("critique_id").HasConversion(id => id.Id, raw => new CritiqueId(raw));
        builder.Property(r => r.PostId).HasColumnName("post_id").HasConversion(id => id.Id, raw => new PostId(raw));
        builder.HasOne<Critique>().WithMany().HasForeignKey(r => r.CritiqueId).OnDelete(DeleteBehavior.Cascade);
    }
}
