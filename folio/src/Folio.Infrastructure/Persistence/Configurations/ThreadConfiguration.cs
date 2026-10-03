using Folio.Domain.Common;
using Folio.Domain.Threads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
// Aliased because ImplicitUsings brings System.Threading into every file, and the domain term
// for this is Thread. Renaming the aggregate to avoid a collision with a type nobody here uses
// would let the framework choose the vocabulary of the model.
using Thread = Folio.Domain.Threads.Thread;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class ThreadConfiguration : IEntityTypeConfiguration<Thread>
{
    public void Configure(EntityTypeBuilder<Thread> b)
    {
        b.ToTable("Threads");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(Thread.MaxTitleLength);
        b.Property(x => x.Claim).HasMaxLength(Thread.MaxClaimLength);

        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(Slug.MaxLength);

        // Threads are read as a portfolio's ordered set, and now also one at a time by slug, so
        // there are two indexes rather than one. The slug index is unique per portfolio for the
        // same reason a work item's is: two threads answering to one address is not a display
        // problem, it is a question the database cannot answer.
        b.HasIndex(x => new { x.PortfolioId, x.Order });
        b.HasIndex(x => new { x.PortfolioId, x.Slug }).IsUnique();

        b.Property<List<ThreadEvidence>>("_evidence")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("EvidenceJson")
            .HasConversion(Persist.ThreadEvidence, Persist.ListComparer<ThreadEvidence>());

        b.Property<List<ThreadTranslation>>("_translations")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("TranslationsJson")
            .HasConversion(Persist.ThreadTranslations, Persist.ListComparer<ThreadTranslation>());

        b.Ignore(x => x.Evidence);
        b.Ignore(x => x.Translations);
        b.Ignore(x => x.DomainEvents);
    }
}
