using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Identity;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.ToTable("app_user");

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new MemberId(raw));

        builder.Property(u => u.Email)
            .HasColumnName("email")
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(u => u.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(50)
            .HasConversion(a => a.Value, raw => new Alias(raw))
            .IsRequired();

        builder.Property(u => u.EditingSoftwarePreference)
            .HasColumnName("editing_software")
            .HasMaxLength(100);

        builder.Property(u => u.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Ignore(u => u.Tier);
        builder.Ignore(u => u.IsPaidTier);

        builder.Property<DateTime?>("_paidTierSince")
            .HasColumnName("paid_tier_since");

        builder.Property<DateTime?>("_paidTierEndedAt")
            .HasColumnName("paid_tier_ended_at");

        builder.HasDiscriminator<string>("account_status")
            .HasValue<ActiveMember>("Active")
            .HasValue<MemberPendingDeletion>("PendingDeletion");

        builder.Property<string>("account_status")
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(u => u.Email).IsUnique();
        builder.HasIndex(u => u.DisplayName)
            .IsUnique()
            .HasDatabaseName("ix_app_user_display_name");
    }
}
