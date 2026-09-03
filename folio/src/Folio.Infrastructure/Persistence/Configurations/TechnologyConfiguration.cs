using Folio.Domain.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class TechnologyConfiguration : IEntityTypeConfiguration<Technology>
{
    public void Configure(EntityTypeBuilder<Technology> b)
    {
        b.ToTable("Technologies");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(80);
        b.Property(x => x.WebsiteUrl).HasConversion(Persist.OptionalUrl).HasMaxLength(500);
        b.Property(x => x.Icon).HasMaxLength(40);

        // Unique for the same reason Discipline's is: a slug addresses a filter and a URL,
        // and the database is the only place that can hold that against a concurrent insert.
        b.HasIndex(x => x.Slug).IsUnique();
        b.Ignore(x => x.DomainEvents);
    }
}
