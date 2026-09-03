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

        b.Property<List<NotificationPreference>>("_preferences")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("PreferencesJson")
            .HasConversion(Persist.Preferences, Persist.ListComparer<NotificationPreference>());

        b.Ignore(x => x.Preferences);
        b.Ignore(x => x.DomainEvents);
    }
}
