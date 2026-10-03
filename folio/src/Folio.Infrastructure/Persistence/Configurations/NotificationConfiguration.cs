using Folio.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class NotificationSettingsConfiguration : IEntityTypeConfiguration<NotificationSettings>
{
    public void Configure(EntityTypeBuilder<NotificationSettings> b)
    {
        b.ToTable("NotificationSettings");
        b.HasKey(x => x.Id);

        // One row per portfolio, enforced by the database rather than by whoever writes next.
        b.HasIndex(x => x.PortfolioId).IsUnique();

        b.Property(x => x.TelegramChatId).HasMaxLength(NotificationSettings.MaxTelegramChatIdLength);

        // One column for the rules, the phone and the browsers. It was the preferences alone
        // and kept its name when the two addresses joined it: renaming a column is a migration,
        // and the point of putting them in the document was that there is one row and it did
        // not need one. The aggregate exposes the three parts; this is the only place that
        // knows they travel together.
        b.Property<NotificationDocument>("Stored")
            .UsePropertyAccessMode(PropertyAccessMode.Property)
            .HasColumnName("PreferencesJson")
            .HasConversion(Persist.NotificationDocument, Persist.NotificationDocumentComparer);

        b.Ignore(x => x.Preferences);
        b.Ignore(x => x.PhoneNumber);
        b.Ignore(x => x.PushSubscriptions);
        b.Ignore(x => x.DomainEvents);
    }
}
