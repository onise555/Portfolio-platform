using Folio.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class OutboxConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("Outbox");

        // A provider-generated integer key doubles as the dispatch order: bigint IDENTITY on
        // SQL Server, INTEGER PRIMARY KEY on SQLite. Both are monotonic and tie-free.
        b.HasKey(x => x.Sequence);
        b.Property(x => x.Sequence).ValueGeneratedOnAdd();

        b.HasIndex(x => x.MessageId).IsUnique();
        b.Property(x => x.Type).HasMaxLength(200);
        b.Property(x => x.LastError).HasMaxLength(1000);

        // Covers the dispatcher's only query: pending rows, in sequence order.
        b.HasIndex(x => new { x.ProcessedAt, x.Sequence });

        b.Ignore(x => x.IsPending);
    }
}
