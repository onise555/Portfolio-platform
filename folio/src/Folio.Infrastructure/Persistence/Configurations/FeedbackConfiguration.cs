using Folio.Domain.Feedbacks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class FeedbackConfiguration : IEntityTypeConfiguration<Feedback>
{
    public void Configure(EntityTypeBuilder<Feedback> b)
    {
        b.ToTable("Feedbacks");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.PortfolioId, x.Status, x.SubmittedAt });
        b.Property(x => x.Author).HasConversion(Persist.Author).HasColumnName("AuthorJson");
        b.Property(x => x.Target).HasConversion(Persist.Target).HasColumnName("TargetJson");
        b.Property(x => x.Origin).HasConversion(Persist.Origin).HasColumnName("OriginJson").HasMaxLength(400);
        b.Property(x => x.Body).HasConversion(Persist.Body).HasMaxLength(2000);
        b.Property(x => x.Rating).HasConversion(Persist.Rating);
        b.Property(x => x.Reply).HasConversion(Persist.Reply).HasColumnName("ReplyJson");
        b.Property(x => x.RejectionReason).HasMaxLength(2000);
        b.Property(x => x.ConsentText).HasMaxLength(Feedback.MaxConsentText);
        b.Property(x => x.Screening).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ScreeningNote).HasMaxLength(Feedback.MaxScreeningNote);
        b.Property(x => x.Answer).HasMaxLength(Feedback.MaxAnswerLength);

        b.Ignore(x => x.DomainEvents);
    }
}
