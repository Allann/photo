using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using photo.Domain.Features.Critiques;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.Critiques;

internal sealed class CritiqueCriterionConfiguration : IEntityTypeConfiguration<CritiqueCriterion>
{
    public void Configure(EntityTypeBuilder<CritiqueCriterion> builder)
    {
        builder.ToTable("critique_criterion");

        builder.HasKey(c => c.Code);
        builder.Property(c => c.Code).HasColumnName("code").HasMaxLength(CritiqueCriterion.MaxCodeLength);
        builder.Property(c => c.Label).HasColumnName("label").HasMaxLength(CritiqueCriterion.MaxLabelLength).IsRequired();
        builder.Property(c => c.Type)
            .HasColumnName("type")
            .HasMaxLength(16)
            .HasConversion(t => t.Code, raw => CriterionType.FromCode(raw))
            .IsRequired();
        builder.Property(c => c.SortOrder).HasColumnName("sort_order").IsRequired();

        // The default criteria from the glossary; the Site Admin can change them afterwards.
        builder.HasData(
            CritiqueCriterion.Create("exposure", "Exposure", CriterionType.Technical, 1),
            CritiqueCriterion.Create("focus_sharpness", "Focus & Sharpness", CriterionType.Technical, 2),
            CritiqueCriterion.Create("depth_of_field", "Depth of Field", CriterionType.Technical, 3),
            CritiqueCriterion.Create("post_processing", "Post-processing", CriterionType.Technical, 4),
            CritiqueCriterion.Create("composition", "Composition", CriterionType.Subjective, 5),
            CritiqueCriterion.Create("impact", "Impact", CriterionType.Subjective, 6),
            CritiqueCriterion.Create("light", "Light", CriterionType.Subjective, 7),
            CritiqueCriterion.Create("storytelling_subject", "Storytelling / Subject", CriterionType.Subjective, 8));
    }
}

internal sealed class CritiqueConfiguration : IEntityTypeConfiguration<Critique>
{
    public void Configure(EntityTypeBuilder<Critique> builder)
    {
        builder.ToTable("critique");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id)
            .HasColumnName("id")
            .HasConversion(id => id.Id, raw => new CritiqueId(raw));

        builder.Property(c => c.PostId)
            .HasColumnName("post_id")
            .HasConversion(id => id.Id, raw => new PostId(raw))
            .IsRequired();

        builder.Property(c => c.CriticId)
            .HasColumnName("critic_id")
            .HasConversion(id => id.Id, raw => new MemberId(raw))
            .IsRequired();

        builder.Property(c => c.Text)
            .HasColumnName("text")
            .HasMaxLength(CritiqueText.MaxLength)
            .HasConversion(t => t!.Value, raw => new CritiqueText(raw));

        builder.Property(c => c.SubmittedAt)
            .HasColumnName("submitted_at")
            .HasConversion(ts => ts.Value, raw => new UtcTimestamp(raw))
            .IsRequired();

        builder.Ignore(c => c.Scores);
        builder.OwnsMany<CriterionScore>("_scores", score =>
        {
            score.ToTable("critique_score");
            score.WithOwner().HasForeignKey("critique_id");
            score.Property<CritiqueId>("critique_id").HasConversion(id => id.Id, raw => new CritiqueId(raw));
            score.Property(s => s.CriterionCode).HasColumnName("criterion_code").HasMaxLength(CritiqueCriterion.MaxCodeLength);
            score.Property(s => s.Score)
                .HasColumnName("score")
                .HasConversion(v => v.Value, raw => new CritiqueScore(raw))
                .IsRequired();
            score.HasKey("critique_id", nameof(CriterionScore.CriterionCode));
            // A criterion with recorded scores cannot be deleted.
            score.HasOne<CritiqueCriterion>().WithMany().HasForeignKey(s => s.CriterionCode).OnDelete(DeleteBehavior.Restrict);
            score.ToTable(t => t.HasCheckConstraint("ck_critique_score_range", "score BETWEEN 0 AND 10"));
        });
        builder.Navigation("_scores").AutoInclude();

        builder.HasOne<Post>().WithMany().HasForeignKey(c => c.PostId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(c => c.CriticId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(c => new { c.PostId, c.CriticId }).IsUnique();
        builder.HasIndex(c => c.CriticId);
    }
}
