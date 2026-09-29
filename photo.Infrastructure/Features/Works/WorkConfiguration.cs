using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;

namespace photo.Infrastructure.Features.Works;

internal sealed class WorkConfiguration : IEntityTypeConfiguration<Work>
{
    public void Configure(EntityTypeBuilder<Work> builder)
    {
        builder.ToTable("work");

        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new WorkId(raw));

        builder.Property(w => w.OwnerId)
            .HasColumnName("owner_id")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.Property(w => w.ShootingContext)
            .HasColumnName("shooting_context")
            .HasMaxLength(ShootingContext.MaxLength)
            .HasConversion(sc => sc!.Value, raw => new ShootingContext(raw));

        builder.Property(w => w.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.OwnsOne(w => w.Exhibit, exhibit =>
        {
            exhibit.Property(e => e.Position).HasColumnName("gallery_position");
            exhibit.Property(e => e.Since)
                .HasColumnName("exhibited_at")
                .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw));
        });
        builder.Navigation(w => w.Exhibit).IsRequired(false);

        builder.OwnsOne(w => w.SuspendedExhibit, exhibit =>
        {
            exhibit.Property(e => e.Position).HasColumnName("suspended_gallery_position");
            exhibit.Property(e => e.Since)
                .HasColumnName("suspended_exhibited_at")
                .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw));
        });
        builder.Navigation(w => w.SuspendedExhibit).IsRequired(false);

        builder.Property(w => w.ShareKey).HasColumnName("share_key");
        builder.HasIndex(w => new { w.OwnerId, w.ShareKey })
            .IsUnique()
            .HasFilter("share_key IS NOT NULL");

        builder.Property(w => w.KeepAfterLapse).HasColumnName("keep_after_lapse").IsRequired();

        builder.Property<int>("_lastVersionNumber").HasColumnName("last_version_number").IsRequired();

        builder.Ignore(w => w.Versions);
        builder.Ignore(w => w.CurrentVersion);

        builder.HasMany<WorkVersion>("_versions")
            .WithOne()
            .HasForeignKey(v => v.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation("_versions").AutoInclude();

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(w => w.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(w => w.OwnerId);
    }
}

internal sealed class WorkVersionConfiguration : IEntityTypeConfiguration<WorkVersion>
{
    public void Configure(EntityTypeBuilder<WorkVersion> builder)
    {
        builder.ToTable("work_version");

        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new VersionId(raw));

        builder.Property(v => v.WorkId)
            .HasColumnName("work_id")
            .HasConversion(id => id.Id, raw => new WorkId(raw))
            .IsRequired();

        builder.Property(v => v.Number).HasColumnName("number").IsRequired();

        builder.Property(v => v.MasterId)
            .HasColumnName("master_blob_id")
            .HasMaxLength(512)
            .HasConversion(b => b.Value, raw => new BlobId(raw))
            .IsRequired();

        builder.Property(v => v.ThumbnailId)
            .HasColumnName("thumbnail_blob_id")
            .HasMaxLength(512)
            .HasConversion(b => b.Value, raw => new BlobId(raw))
            .IsRequired();

        builder.Property(v => v.Note)
            .HasColumnName("version_note")
            .HasMaxLength(VersionNote.MaxLength)
            .HasConversion(n => n!.Value, raw => new VersionNote(raw));

        builder.Property(v => v.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.ComplexProperty(v => v.Exif, exif =>
        {
            exif.Property(e => e.ShutterSpeed).HasColumnName("exif_shutter_speed").HasMaxLength(32);
            exif.Property(e => e.Aperture).HasColumnName("exif_aperture").HasMaxLength(32);
            exif.Property(e => e.Iso).HasColumnName("exif_iso");
            exif.Property(e => e.FocalLength).HasColumnName("exif_focal_length").HasMaxLength(32);
            exif.Property(e => e.Make).HasColumnName("exif_make").HasMaxLength(128);
            exif.Property(e => e.Model).HasColumnName("exif_model").HasMaxLength(128);
            exif.Property(e => e.DateShot).HasColumnName("exif_date_shot");
        });

        builder.Property(v => v.ShareKey).HasColumnName("share_key");
        builder.HasIndex(v => new { v.WorkId, v.ShareKey })
            .IsUnique()
            .HasFilter("share_key IS NOT NULL");

        builder.HasIndex(v => new { v.WorkId, v.Number }).IsUnique();
        builder.HasIndex(v => v.MasterId).IsUnique();
        builder.HasIndex(v => v.ThumbnailId).IsUnique();
    }
}
