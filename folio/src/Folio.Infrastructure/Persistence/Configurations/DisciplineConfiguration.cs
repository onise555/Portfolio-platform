using Folio.Domain.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class DisciplineConfiguration : IEntityTypeConfiguration<Discipline>
{
    public void Configure(EntityTypeBuilder<Discipline> b)
    {
        b.ToTable("Disciplines");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(Discipline.MaxNameLength);
        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(80);

        // A slug is what a URL and a filter both address, so two disciplines sharing one would
        // make a route ambiguous. Unique here rather than checked in a handler: the database is
        // the only place that can enforce it against a concurrent insert.
        b.HasIndex(x => x.Slug).IsUnique();

        b.Ignore(x => x.DomainEvents);
    }
}
