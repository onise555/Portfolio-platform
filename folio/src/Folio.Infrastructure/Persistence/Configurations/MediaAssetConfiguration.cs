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
        b.Property(x => x.Placeholder).HasMaxLength(200);
        b.Property(x => x.ContentType).HasMaxLength(100);

        // Focal point as two decimals rather than one packed value: they are queried as numbers
        // by the cropper and a packed string would have to be parsed at every render.
        b.Property(x => x.FocalX).HasPrecision(4, 3);
        b.Property(x => x.FocalY).HasPrecision(4, 3);

        b.Property<List<MediaVariant>>("_variants")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("VariantsJson")
            .HasConversion(Persist.MediaVariants, Persist.ListComparer<MediaVariant>());

        b.Ignore(x => x.Variants);
        b.Ignore(x => x.DomainEvents);
    }
}
