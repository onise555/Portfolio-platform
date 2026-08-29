using Folio.Domain.Common;
using Folio.Domain.Sharing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class ShareLinkConfiguration : IEntityTypeConfiguration<ShareLink>
{
    public void Configure(EntityTypeBuilder<ShareLink> b)
    {
        b.ToTable("ShareLinks");
        b.HasKey(x => x.Id);
        b.Property(x => x.Token).HasConversion(Persist.Token).HasMaxLength(64);
        b.HasIndex(x => x.Token).IsUnique();
        b.HasIndex(x => x.PortfolioId);
        b.Property(x => x.Label).HasMaxLength(80);
        b.Property(x => x.IntroMessage).HasMaxLength(500);

        b.Property<List<WorkItemId>>("_highlighted")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("HighlightedJson")
            .HasConversion(Persist.WorkIds, Persist.ListComparer<WorkItemId>());

        b.Ignore(x => x.Highlighted);
        b.Ignore(x => x.DomainEvents);
    }
}
