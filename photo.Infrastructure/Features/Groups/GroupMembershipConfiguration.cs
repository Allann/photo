using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Groups;

internal sealed class GroupMembershipConfiguration : IEntityTypeConfiguration<GroupMembership>
{
    public void Configure(EntityTypeBuilder<GroupMembership> builder)
    {
        builder.ToTable("group_membership");

        builder.HasKey(m => new { m.GroupId, m.MemberId });

        builder.Property(m => m.GroupId)
            .HasColumnName("group_id")
            .HasConversion(id => id.Id, raw => new GroupId(raw));

        builder.Property(m => m.MemberId)
            .HasColumnName("member_id")
            .HasConversion(id => id.Id, raw => new MemberId(raw));

        builder.Property(m => m.JoinedAt)
            .HasColumnName("joined_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(m => m.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(m => m.MemberId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(m => m.MemberId);
    }
}
