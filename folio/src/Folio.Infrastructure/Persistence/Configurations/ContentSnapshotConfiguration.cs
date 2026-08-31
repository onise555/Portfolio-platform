using Folio.Domain.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class ContentSnapshotConfiguration : IEntityTypeConfiguration<ContentSnapshot>
{
    public void Configure(EntityTypeBuilder<ContentSnapshot> b)
    {
        b.ToTable("ContentSnapshots");
        b.HasKey(x => x.Id);
        b.Property(x => x.Label).HasMaxLength(80);

        // 64 hex characters, fixed: SHA-256 is the only thing that writes this column, and a
        // fixed-length column is what lets the "is this identical to the last one" comparison
        // be an index seek rather than a scan of two-megabyte payloads.
        b.Property(x => x.PayloadHash).HasMaxLength(64);

        // Two indexes rather than one over both targets, because a snapshot belongs to exactly
        // one of them and a combined index would be half null on every row.
        b.HasIndex(x => new { x.WorkItem, x.Revision });
        b.HasIndex(x => new { x.Portfolio, x.Revision });

        b.Ignore(x => x.DomainEvents);
    }
}
