using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Events;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Events;

internal sealed class ShootInviteConfiguration : IEntityTypeConfiguration<ShootInvite>
{
    public void Configure(EntityTypeBuilder<ShootInvite> builder)
    {
        builder.ToTable("shoot_invite");

        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).HasColumnName("id").HasConversion(id => id.Id, raw => new ShootInviteId(raw));
        builder.Property(i => i.GroupId).HasColumnName("group_id").HasConversion(id => id.Id, raw => new GroupId(raw)).IsRequired();
        builder.Property(i => i.HostId).HasColumnName("host_id").HasConversion(id => id.Id, raw => new MemberId(raw)).IsRequired();
        builder.Property(i => i.Where)
            .HasColumnName("location")
            .HasMaxLength(ShootSpot.MaxLength)
            .HasConversion(w => w.Value, raw => new ShootSpot(raw))
            .IsRequired();
        builder.Property(i => i.On).HasColumnName("shoot_date").IsRequired();
        builder.Property(i => i.Note)
            .HasColumnName("note")
            .HasMaxLength(ShootNote.MaxLength)
            .HasConversion(n => n!.Value, raw => new ShootNote(raw));
        builder.Property(i => i.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<Group>().WithMany().HasForeignKey(i => i.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(i => i.HostId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(i => new { i.GroupId, i.On });
    }
}

internal sealed class ShootInviteAnswerConfiguration : IEntityTypeConfiguration<ShootInviteAnswer>
{
    public void Configure(EntityTypeBuilder<ShootInviteAnswer> builder)
    {
        builder.ToTable("shoot_invite_response");

        builder.HasKey(a => new { a.InviteId, a.MemberId });
        builder.Property(a => a.InviteId).HasColumnName("shoot_invite_id").HasConversion(id => id.Id, raw => new ShootInviteId(raw));
        builder.Property(a => a.MemberId).HasColumnName("member_id").HasConversion(id => id.Id, raw => new MemberId(raw));
        builder.Property(a => a.Coming).HasColumnName("coming").IsRequired();
        builder.Property(a => a.AnsweredAt)
            .HasColumnName("answered_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasOne<ShootInvite>().WithMany().HasForeignKey(a => a.InviteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.Cascade);
    }
}
