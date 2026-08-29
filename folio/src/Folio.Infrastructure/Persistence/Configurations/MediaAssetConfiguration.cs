using Folio.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    public void Configure(EntityTypeBuilder<MediaAsset> b)
    {
        b.ToTable("MediaAssets");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.OwnerId, x.Kind });
        b.Property(x => x.StorageKey).HasMaxLength(500);
        b.Property(x => x.AltText).HasMaxLength(300);
        b.Ignore(x => x.DomainEvents);
    }
}
