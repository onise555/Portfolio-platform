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
        // Fixed length and unique: it holds a SHA-256 hex digest and every open is a lookup on it.
        b.Property(x => x.Token).HasConversion(Persist.Token).HasMaxLength(ShareToken.HashLength);
        b.HasIndex(x => x.Token).IsUnique();
        b.HasIndex(x => x.PortfolioId);
        b.Property(x => x.Label).HasMaxLength(80);
        b.Property(x => x.IntroMessage).HasMaxLength(500);

        b.Property<List<WorkItemId>>("_highlighted")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("HighlightedJson")
            .HasConversion(Persist.WorkIds, Persist.ListComparer<WorkItemId>());

        b.Ignore(x => x.Highlighted);
        b.Property(x => x.PrivateNote).HasMaxLength(500);

        // Which practices the link is about. A JSON column like a section's, because it is the
        // same value: a filter is read whole and never queried into.
        b.Property(x => x.Filter).HasConversion(Persist.Filter).HasColumnName("FilterJson");
        b.Property(x => x.Pitch).HasConversion(Persist.Pitch).HasColumnName("PitchJson");

        b.Ignore(x => x.DomainEvents);
    }
}
