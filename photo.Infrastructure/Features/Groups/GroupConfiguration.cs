using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Groups;

internal sealed class GroupConfiguration : IEntityTypeConfiguration<Group>
{
    public void Configure(EntityTypeBuilder<Group> builder)
    {
        builder.ToTable("photo_group");

        builder.HasDiscriminator<string>("status_code")
            .HasValue<ActiveGroup>("active")
            .HasValue<DormantGroup>("dormant")
            .HasValue<ArchivedGroup>("archived");

        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new GroupId(raw));

        builder.Property(g => g.Name)
            .HasColumnName("name")
            .HasConversion(n => n.Value, raw => new GroupName(raw))
            .IsRequired();

        builder.Property(g => g.MemberThreshold)
            .HasColumnName("member_threshold")
            .HasConversion(mt => mt.Value, raw => new MemberThreshold(raw))
            .HasDefaultValueSql("15")
            .IsRequired();

        builder.Property(g => g.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Property(g => g.CreatedBy)
            .HasColumnName("created_by")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(g => g.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex("status_code");
    }
}

internal sealed class ActiveGroupConfiguration : IEntityTypeConfiguration<ActiveGroup>
{
    public void Configure(EntityTypeBuilder<ActiveGroup> builder) =>
        builder.Property(g => g.BelowThresholdSince).HasColumnName("below_threshold_since");
}

internal sealed class DormantGroupConfiguration : IEntityTypeConfiguration<DormantGroup>
{
    public void Configure(EntityTypeBuilder<DormantGroup> builder)
    {
        builder.Property(g => g.DormantSince)
            .HasColumnName("dormant_since");
    }
}

internal sealed class ArchivedGroupConfiguration : IEntityTypeConfiguration<ArchivedGroup>
{
    public void Configure(EntityTypeBuilder<ArchivedGroup> builder)
    {
        builder.Property(g => g.DormantSince)
            .HasColumnName("dormant_since");

        builder.Property(g => g.ArchivedAt)
            .HasColumnName("archived_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Property(g => g.ArchivedBy)
            .HasColumnName("archived_by")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(g => g.ArchivedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
