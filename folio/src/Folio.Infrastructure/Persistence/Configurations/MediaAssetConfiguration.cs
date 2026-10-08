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

        // Still VariantsJson in the table: the document that was the ladder is now the ladder
        // plus the status of the run that made it, and the column did not change shape - only
        // what the JSON inside it says, which the converter absorbs on read. No migration: the
        // model's property follows the field's name, and the snapshot records the rename against
        // the same column.
        b.Property<MediaRendition>("_rendition")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("VariantsJson")
            .HasConversion(Persist.MediaRendition, Persist.MediaRenditionComparer);

        b.Ignore(x => x.Variants);

        // The subtitle tracks: a handful of small records per video, read with the asset.
        b.Property<List<CaptionTrack>>("_captions")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("CaptionsJson")
            .HasConversion(Persist.Captions, Persist.ListComparer<CaptionTrack>());
        b.Ignore(x => x.Captions);
        b.Ignore(x => x.Status);
        b.Ignore(x => x.StatusReason);
        b.Ignore(x => x.DomainEvents);
    }
}
