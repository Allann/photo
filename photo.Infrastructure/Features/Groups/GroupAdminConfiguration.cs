using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Groups;

internal sealed class GroupAdminConfiguration : IEntityTypeConfiguration<GroupAdmin>
{
    public void Configure(EntityTypeBuilder<GroupAdmin> builder)
    {
        builder.ToTable("group_admin");

        builder.HasKey(a => new { a.GroupId, a.MemberId });
        builder.Property(a => a.GroupId).HasColumnName("group_id").HasConversion(id => id.Id, raw => new GroupId(raw));
        builder.Property(a => a.MemberId).HasColumnName("member_id").HasConversion(id => id.Id, raw => new MemberId(raw));
        builder.Property(a => a.AppointedAt)
            .HasColumnName("appointed_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<Group>().WithMany().HasForeignKey(a => a.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.MemberId);
    }
}

internal sealed class LapsedGroupAdminConfiguration : IEntityTypeConfiguration<LapsedGroupAdmin>
{
    public void Configure(EntityTypeBuilder<LapsedGroupAdmin> builder)
    {
        builder.ToTable("group_admin_lapse");

        builder.HasKey(a => new { a.GroupId, a.MemberId });
        builder.Property(a => a.GroupId).HasColumnName("group_id").HasConversion(id => id.Id, raw => new GroupId(raw));
        builder.Property(a => a.MemberId).HasColumnName("member_id").HasConversion(id => id.Id, raw => new MemberId(raw));
        builder.Property(a => a.LapsedAt)
            .HasColumnName("lapsed_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<Group>().WithMany().HasForeignKey(a => a.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.Cascade);
    }
}
