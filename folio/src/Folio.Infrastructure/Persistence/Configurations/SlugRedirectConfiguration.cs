using Folio.Infrastructure.Seo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class SlugRedirectConfiguration : IEntityTypeConfiguration<SlugRedirect>
{
    public void Configure(EntityTypeBuilder<SlugRedirect> b)
    {
        b.ToTable("SlugRedirects");
        b.HasKey(x => x.Sequence);
        b.Property(x => x.Sequence).ValueGeneratedOnAdd();
        b.Property(x => x.Kind).HasMaxLength(20);
        b.Property(x => x.Scope).HasMaxLength(80);
        b.Property(x => x.OldSlug).HasMaxLength(80);
        b.Property(x => x.NewSlug).HasMaxLength(80);
        b.HasIndex(x => new { x.Kind, x.Scope, x.OldSlug }).IsUnique();
    }
}
