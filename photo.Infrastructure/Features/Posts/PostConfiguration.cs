using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;

namespace photo.Infrastructure.Features.Posts;

internal sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        builder.ToTable("post");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new PostId(raw));

        builder.Property(p => p.GroupId)
            .HasColumnName("group_id")
            .HasConversion(id => id.Id, raw => new GroupId(raw))
            .IsRequired();

        builder.Property(p => p.WorkId)
            .HasColumnName("work_id")
            .HasConversion(id => id.Id, raw => new WorkId(raw))
            .IsRequired();

        builder.Property(p => p.VersionId)
            .HasColumnName("version_id")
            .HasConversion(id => id.Id, raw => new VersionId(raw))
            .IsRequired();

        builder.Property(p => p.AuthorId)
            .HasColumnName("author_id")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.Property(p => p.OwnerApproved).HasColumnName("owner_approved").IsRequired();
        builder.Property(p => p.CritiqueRequested).HasColumnName("critique_requested").IsRequired();

        builder.Property(p => p.PostedAt)
            .HasColumnName("posted_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Property(p => p.FollowsVersionNumber).HasColumnName("follows_version_number");

        builder.Property(p => p.PinnedAt)
            .HasColumnName("pinned_at")
            .HasConversion(ts => ts!.Value, raw => new UtcTimestamp(raw));

        builder.HasOne<Group>().WithMany().HasForeignKey(p => p.GroupId).OnDelete(DeleteBehavior.Cascade);
        // Deleting a Work (later slice) takes its Posts with it.
        builder.HasOne<Work>().WithMany().HasForeignKey(p => p.WorkId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WorkVersion>().WithMany().HasForeignKey(p => p.VersionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(p => p.AuthorId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.GroupId, p.PostedAt });
        builder.HasIndex(p => new { p.WorkId, p.GroupId });
        builder.HasIndex(p => p.VersionId);
        // The same Version cannot be Posted to the same Group twice.
        builder.HasIndex(p => new { p.GroupId, p.VersionId }).IsUnique();
    }
}
