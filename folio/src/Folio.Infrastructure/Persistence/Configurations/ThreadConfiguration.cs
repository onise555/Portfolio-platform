using Folio.Domain.Threads;
using Microsoft.EntityFrameworkCore;

// Aliased because ImplicitUsings brings System.Threading into every file, and the domain term
// for this is Thread. Renaming the aggregate to avoid a collision with a type nobody here uses
// would let the framework choose the vocabulary of the model.
using Thread = Folio.Domain.Threads.Thread;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class ThreadConfiguration : IEntityTypeConfiguration<Thread>
{
    public void Configure(EntityTypeBuilder<Thread> b)
    {
        b.ToTable("Threads");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(Thread.MaxTitleLength);
        b.Property(x => x.Claim).HasMaxLength(Thread.MaxClaimLength);

        // Threads are always read as a portfolio's ordered set, never one at a time by id, so
        // that is the index the one query actually needs.
        b.HasIndex(x => new { x.PortfolioId, x.Order });

        b.Property<List<ThreadEvidence>>("_evidence")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("EvidenceJson")
            .HasConversion(Persist.ThreadEvidence, Persist.ListComparer<ThreadEvidence>());

        b.Ignore(x => x.Evidence);
        b.Ignore(x => x.DomainEvents);
    }
}
