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

        builder.Property<DateTime?>("_paidTierRequestedAt")
            .HasColumnName("paid_tier_requested_at");

        builder.HasDiscriminator<string>("account_status")
            .HasValue<ActiveMember>("Active")
            .HasValue<MemberPendingDeletion>("PendingDeletion")
            .HasValue<DeletedMember>("Deleted");

        builder.Property<string>("account_status")
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(u => u.Email).IsUnique();
        // Every deleted Member is shown by the same alias, so uniqueness applies to everyone else.
        builder.HasIndex(u => u.DisplayName)
            .IsUnique()
            .HasFilter("account_status <> 'Deleted'")
            .HasDatabaseName("ix_app_user_display_name");
    }
}

internal sealed class DataExportConfiguration : IEntityTypeConfiguration<DataExport>
{
    public void Configure(EntityTypeBuilder<DataExport> builder)
    {
        builder.ToTable("data_export");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").HasConversion(id => id.Id, raw => new DataExportId(raw));
        builder.Property(e => e.MemberId).HasColumnName("member_id").HasConversion(id => id.Id, raw => new MemberId(raw)).IsRequired();
        builder.Property(e => e.RequestedAt)
            .HasColumnName("requested_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.OwnsOne(e => e.File, file =>
        {
            file.Property(f => f.BlobId).HasColumnName("blob_id").HasMaxLength(512).HasConversion(b => b.Value, raw => new BlobId(raw));
            file.Property(f => f.CompletedAt).HasColumnName("completed_at").HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw));
        });
        builder.Navigation(e => e.File).IsRequired(false);

        builder.HasOne<AppUser>().WithMany().HasForeignKey(e => e.MemberId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => e.MemberId);
    }
}
