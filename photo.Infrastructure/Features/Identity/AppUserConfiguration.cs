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

        builder.Property(u => u.CreatedAt)
            .HasColumnName("created_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.HasIndex(u => u.Email).IsUnique();
    }
}
