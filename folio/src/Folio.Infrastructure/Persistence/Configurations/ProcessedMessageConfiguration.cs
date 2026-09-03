using Folio.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class ProcessedMessageConfiguration : IEntityTypeConfiguration<ProcessedMessage>
{
    public void Configure(EntityTypeBuilder<ProcessedMessage> b)
    {
        b.ToTable("ProcessedMessages");

        // The pair is the identity: each handler is done with a message independently.
        b.HasKey(x => new { x.MessageId, x.Handler });

        b.Property(x => x.Handler).HasMaxLength(200).IsRequired();
        b.Property(x => x.ProcessedAt).IsRequired();
    }
}
