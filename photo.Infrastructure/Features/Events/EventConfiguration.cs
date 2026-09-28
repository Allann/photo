using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Events;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Events;

internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("event");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").HasConversion(id => id.Id, raw => new EventId(raw));
        builder.Property(e => e.GroupId).HasColumnName("group_id").HasConversion(id => id.Id, raw => new GroupId(raw)).IsRequired();
        builder.Property(e => e.Location)
            .HasColumnName("location")
            .HasMaxLength(EventLocation.MaxLength)
            .HasConversion(l => l.Value, raw => new EventLocation(raw))
            .IsRequired();
        builder.Property(e => e.StartsAt)
            .HasColumnName("starts_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();
        builder.Property(e => e.Description)
            .HasColumnName("description")
            .HasMaxLength(EventDescription.MaxLength)
            .HasConversion(d => d.Value, raw => new EventDescription(raw))
            .IsRequired();
        builder.Property(e => e.CreatedBy).HasColumnName("created_by").HasConversion(id => id.Id, raw => new MemberId(raw)).IsRequired();
        builder.Property(e => e.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.OwnsOne(e => e.Cancellation, c =>
        {
            c.Property(x => x.CancelledBy).HasColumnName("cancelled_by").HasConversion(id => id.Id, raw => new MemberId(raw));
            c.Property(x => x.CancelledAt).HasColumnName("cancelled_at").HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw));
        });
        builder.Navigation(e => e.Cancellation).IsRequired(false);

        builder.HasOne<Group>().WithMany().HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(e => e.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.GroupId, e.StartsAt });
    }
}

internal sealed class EventRsvpConfiguration : IEntityTypeConfiguration<EventRsvp>
{
    public void Configure(EntityTypeBuilder<EventRsvp> builder)
    {
        builder.ToTable("event_rsvp");

        builder.HasKey(r => new { r.EventId, r.MemberId });
        builder.Property(r => r.EventId).HasColumnName("event_id").HasConversion(id => id.Id, raw => new EventId(raw));
        builder.Property(r => r.MemberId).HasColumnName("member_id").HasConversion(id => id.Id, raw => new MemberId(raw));
        builder.Property(r => r.Answer)
            .HasColumnName("answer")
            .HasMaxLength(16)
            .HasConversion(a => a.Code, raw => RsvpAnswer.FromCode(raw))
            .IsRequired();
        builder.Property(r => r.RespondedAt)
            .HasColumnName("responded_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<Event>().WithMany().HasForeignKey(r => r.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(r => r.MemberId).OnDelete(DeleteBehavior.Cascade);
    }
}
