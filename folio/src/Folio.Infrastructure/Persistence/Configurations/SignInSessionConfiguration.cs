using Folio.Domain.Users;
using Folio.Domain.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

/// <summary>
/// Where accounts are signed in. Read the columns as the promise they make: a digest of a random
/// cookie, three coarse words about the device, a city and a country the edge named, and times.
/// No address, no agent string - nothing a stranger with the table could use to find the person.
/// </summary>
public sealed class SignInSessionConfiguration : IEntityTypeConfiguration<SignInSession>
{
    public void Configure(EntityTypeBuilder<SignInSession> b)
    {
        b.ToTable("SignInSessions");
        b.HasKey(x => x.Id);

        b.Property(x => x.DeviceDigest).HasMaxLength(SignInSession.DigestLength).IsFixedLength().IsRequired();
        b.Property(x => x.Class).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Device).HasMaxLength(SignInDevice.MaxDeviceLength).IsRequired();
        b.Property(x => x.Browser).HasMaxLength(SignInDevice.MaxBrowserLength);
        b.Property(x => x.City).HasMaxLength(SignInSession.MaxCityLength);
        b.Property(x => x.Country).HasMaxLength(CountryCode.Length).IsFixedLength();

        // The account screen's list and the pruning at sign-in both read an account's sessions by
        // when they were last used; "is this browser known" reads them by device. No foreign key
        // to Users, as ARCHITECTURE 05 keeps them out of the schema - erasing an account forgets
        // its sessions in the same unit of work.
        b.HasIndex(x => new { x.UserId, x.LastSeenAt });
        b.HasIndex(x => new { x.UserId, x.DeviceDigest });

        b.Ignore(x => x.DomainEvents);
    }
}
