using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Posts;

internal sealed class AppreciationConfiguration : IEntityTypeConfiguration<Appreciation>
{
    public void Configure(EntityTypeBuilder<Appreciation> builder)
    {
        builder.ToTable("appreciation");

        builder.HasKey(a => new { a.PostId, a.MemberId });

        builder.Property(a => a.PostId)
            .HasColumnName("post_id")
            .HasConversion(id => id.Id, raw => new PostId(raw));

        builder.Property(a => a.MemberId)
            .HasColumnName("member_id")
            .HasConversion(id => id.Id, raw => new MemberId(raw));

        builder.Property(a => a.GivenAt)
            .HasColumnName("given_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<Post>().WithMany().HasForeignKey(a => a.PostId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(a => a.MemberId);
    }
}
