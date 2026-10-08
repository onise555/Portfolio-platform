using Folio.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class MediaUploadConfiguration : IEntityTypeConfiguration<MediaUpload>
{
    public void Configure(EntityTypeBuilder<MediaUpload> b)
    {
        b.ToTable("MediaUploads");
        b.HasKey(x => x.Id);

        b.Property(x => x.FileName).HasMaxLength(MediaUpload.MaxFileName);
        b.HasIndex(x => x.OwnerId);
        // The sweeper's one question: what was begun before the cutoff.
        b.HasIndex(x => x.StartedAt);

        // The parts received, a short list of small numbers, read and written with the receipt.
        b.Property<List<int>>("_received")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("ReceivedJson")
            .HasConversion(Persist.Ints, Persist.ListComparer<int>());
        b.Ignore(x => x.Received);
        b.Ignore(x => x.IsComplete);
        b.Ignore(x => x.DomainEvents);
    }
}
