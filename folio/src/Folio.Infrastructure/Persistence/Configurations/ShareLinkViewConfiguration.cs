using Folio.Domain.Sharing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class ShareLinkViewConfiguration : IEntityTypeConfiguration<ShareLinkView>
{
    public void Configure(EntityTypeBuilder<ShareLinkView> b)
    {
        b.ToTable("ShareLinkViews");
        b.HasKey(x => x.Id);

        // Read one way only: "the openings of this link, newest first". No foreign key to the
        // link, as ARCHITECTURE 05 keeps cross-aggregate references out of the schema; the delete
        // path that removes a link removes its views in the same unit of work.
        b.HasIndex(x => new { x.ShareLinkId, x.OpenedAt });
        b.HasIndex(x => x.PortfolioId);

        b.Property(x => x.Country).HasMaxLength(2).IsFixedLength();
        b.Property(x => x.ReferrerHost).HasMaxLength(ShareLinkView.MaxReferrerHost);
        b.Property(x => x.WorkSlug).HasMaxLength(ShareLinkView.MaxWorkSlug);
    }
}
