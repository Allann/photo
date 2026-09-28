using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;

namespace photo.Infrastructure.Features.Works;

internal sealed class SeriesConfiguration : IEntityTypeConfiguration<Series>
{
    public void Configure(EntityTypeBuilder<Series> builder)
    {
        builder.ToTable("series");

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new SeriesId(raw));

        builder.Property(s => s.OwnerId)
            .HasColumnName("owner_id")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.Property(s => s.Name)
            .HasColumnName("name")
            .HasMaxLength(SeriesName.MaxLength)
            .HasConversion(n => n.Value, raw => new SeriesName(raw))
            .IsRequired();

        builder.Property(s => s.Description)
            .HasColumnName("description")
            .HasMaxLength(SeriesDescription.MaxLength)
            .HasConversion(d => d!.Value, raw => new SeriesDescription(raw));

        builder.Property(s => s.Position).HasColumnName("position").IsRequired();

        builder.Property(s => s.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Ignore(s => s.Entries);
        builder.OwnsMany<SeriesEntry>("_entries", entry =>
        {
            entry.ToTable("series_work");
            entry.WithOwner().HasForeignKey("series_id");
            entry.Property<SeriesId>("series_id").HasConversion(id => id.Id, raw => new SeriesId(raw));
            entry.Property(e => e.WorkId)
                .HasColumnName("work_id")
                .HasConversion(id => id.Id, raw => new WorkId(raw));
            entry.Property(e => e.Position).HasColumnName("position").IsRequired();
            entry.HasKey("series_id", nameof(SeriesEntry.WorkId));
            // Deleting a Work takes it out of every Series.
            entry.HasOne<Work>().WithMany().HasForeignKey(e => e.WorkId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Navigation("_entries").AutoInclude();

        builder.HasOne<AppUser>().WithMany().HasForeignKey(s => s.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => s.OwnerId);
    }
}
