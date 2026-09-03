using Folio.Infrastructure.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class IdempotencyConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> b)
    {
        b.ToTable("IdempotencyRecords");

        // The key alone is not unique: two owners may both send "1". The pair is what a client
        // can actually promise to keep distinct, and it is also the lookup.
        b.HasKey(x => new { x.ActorId, x.Key });

        b.Property(x => x.Key).HasMaxLength(200).IsRequired();
        b.Property(x => x.Endpoint).HasMaxLength(400).IsRequired();

        // A SHA-256 hex digest, so exactly 64 characters.
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();

        b.Property(x => x.Location).HasMaxLength(400);
        b.Property(x => x.Body).IsRequired();
        b.Property(x => x.CreatedAt).IsRequired();

        // Swept by age, so the sweep reads an index rather than the table.
        b.HasIndex(x => x.CreatedAt);
    }
}
