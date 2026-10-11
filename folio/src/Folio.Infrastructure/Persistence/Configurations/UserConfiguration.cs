using Folio.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Email).HasConversion(Persist.Email).HasMaxLength(254);
        b.HasIndex(x => x.Email).IsUnique();
        b.Property(x => x.DisplayName).HasMaxLength(80);
        b.Property(x => x.PasswordHash).HasConversion(Persist.PasswordHash).HasMaxLength(400);
        b.Property(x => x.PasswordResetDigest).HasMaxLength(64);
        b.HasIndex(x => x.PasswordResetDigest);

        // A confirmation link is found by its digest alone, so the digest is indexed like the
        // reset link's. The address waiting for it is an address, stored like Email.
        // The non-generic overload: the converter is for EmailAddress, the property is nullable,
        // and EF never hands a converter a null.
        b.Property(x => x.PendingEmail).HasConversion((ValueConverter)Persist.Email).HasMaxLength(254);
        b.Property(x => x.EmailConfirmationDigest).HasMaxLength(64);
        b.HasIndex(x => x.EmailConfirmationDigest);
        b.Ignore(x => x.CanSignIn);
        b.Property(x => x.TotpSecret).HasMaxLength(128);

        // Indexed because every authenticated request compares the cookie's stamp against this
        // one: session revocation is only instant if checking it is.
        b.HasIndex(x => x.SecurityStamp);

        b.Property<List<Passkey>>("_passkeys")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("PasskeysJson")
            .HasConversion(Persist.Passkeys, Persist.ListComparer<Passkey>());

        // Digests only, space separated: ten SHA-256 hex strings and the nine spaces between them.
        b.Property<string?>("_recoveryCodes")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("RecoveryCodes")
            .HasMaxLength(700);

        b.Ignore(x => x.Passkeys);
        b.Ignore(x => x.DomainEvents);
    }
}
