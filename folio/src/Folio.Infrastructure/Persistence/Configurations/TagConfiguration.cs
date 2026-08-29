using Folio.Domain.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> b)
    {
        b.ToTable("Tags");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(40);
        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(80);
        b.HasIndex(x => x.Slug).IsUnique();
        b.Ignore(x => x.DomainEvents);
    }
}
