using Folio.Domain.Assistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> b)
    {
        b.ToTable("Conversations");
        b.HasKey(x => x.Id);

        b.Property(x => x.SessionKey).HasMaxLength(Conversation.MaxSessionKeyLength).IsRequired();
        b.Property(x => x.Face).HasConversion<string>().HasMaxLength(20);

        b.Property<List<ConversationTurn>>("_turns")
            .HasColumnName("TurnsJson")
            .HasConversion(Persist.Turns, Persist.ListComparer<ConversationTurn>());

        b.Property(x => x.Pending).HasConversion(Persist.Pending).HasColumnName("PendingJson");

        // The lookup a live session does on every message.
        b.HasIndex(x => new { x.PortfolioId, x.SessionKey });

        // Swept by expiry, so the sweep reads an index rather than the table. A conversation
        // outliving its own expiry is the privacy rule failing quietly.
        b.HasIndex(x => x.ExpiresAt);

        b.Ignore(x => x.Turns);
        b.Ignore(x => x.DomainEvents);
    }
}
