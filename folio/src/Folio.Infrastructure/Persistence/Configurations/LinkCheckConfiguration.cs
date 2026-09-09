using Folio.Infrastructure.Seo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class LinkCheckConfiguration : IEntityTypeConfiguration<LinkCheck>
{
    public void Configure(EntityTypeBuilder<LinkCheck> b)
    {
        b.ToTable("LinkChecks");
        b.HasKey(x => x.Id);

        // One row per address per portfolio, enforced by the database. Two rows for the same link
        // would each count failures separately, so neither would reach the threshold and the
        // owner would never be told about a link that has been dead for a month.
        //
        // Keyed on the hash rather than the address: SQL Server refuses a non-clustered index key
        // wider than 900 bytes, and a uniqueidentifier plus nvarchar(2048) is four thousand. The
        // first version of this indexed the URL itself, applied cleanly on SQLite, and would have
        // failed on the provider that actually deploys - which no test here could have seen.
        b.HasIndex(x => new { x.PortfolioId, x.UrlHash }).IsUnique();

        // No foreign key to Portfolios: ARCHITECTURE 05 keeps references across aggregate
        // boundaries out of the schema. The checker removes rows for links a portfolio no longer
        // cites, and a deleted portfolio's rows go with it in the same delete path as everything
        // else it owns.
        b.Property(x => x.PortfolioId).IsRequired();

        // Long enough for the addresses people actually cite. WebUrl already refuses anything
        // longer, so this agrees with the domain rather than inventing a second limit.
        b.Property(x => x.Url).HasMaxLength(2048).IsRequired();

        // SHA-256 as hex: always 64 characters, so the index key is 16 + 128 bytes and stays well
        // inside every provider's limit. Fixed-length because it always is.
        b.Property(x => x.UrlHash).HasMaxLength(64).IsFixedLength().IsRequired();

        b.Property(x => x.Where).HasMaxLength(200).IsRequired();
    }
}
