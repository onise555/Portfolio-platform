using Folio.Infrastructure.Passkeys;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class WebAuthnChallengeConfiguration : IEntityTypeConfiguration<WebAuthnChallenge>
{
    public void Configure(EntityTypeBuilder<WebAuthnChallenge> b)
    {
        b.ToTable("WebAuthnChallenges");
        b.HasKey(x => x.Handle);

        b.Property(x => x.Purpose).HasMaxLength(20).IsRequired();
        b.Property(x => x.OptionsJson).IsRequired();

        // Swept by expiry, so the sweep reads an index rather than the table.
        b.HasIndex(x => x.ExpiresAt);
    }
}
