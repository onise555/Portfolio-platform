using Folio.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class EmailSuppressionConfiguration : IEntityTypeConfiguration<EmailSuppression>
{
    public void Configure(EntityTypeBuilder<EmailSuppression> b)
    {
        b.ToTable("EmailSuppressions");
        b.HasKey(x => x.Id);

        // One row per address, enforced by the database: a second row for the same address would
        // let a lifted suppression be shadowed by a forgotten one.
        b.HasIndex(x => x.Address).IsUnique();

        b.Property(x => x.Address).HasMaxLength(320).IsRequired();
        b.Property(x => x.Reason).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Detail).HasMaxLength(EmailSuppression.MaxDetailLength);

        b.Ignore(x => x.DomainEvents);
    }
}
