using Folio.Domain.Presentation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class PresentationProfileConfiguration : IEntityTypeConfiguration<PresentationProfile>
{
    public void Configure(EntityTypeBuilder<PresentationProfile> b)
    {
        b.ToTable("PresentationProfiles");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.PortfolioId);
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Light).HasConversion(Persist.Palette).HasColumnName("LightJson");
        b.Property(x => x.Dark).HasConversion(Persist.PaletteOptional).HasColumnName("DarkJson");
        b.Property(x => x.Heading).HasConversion(Persist.Font).HasColumnName("HeadingJson");
        b.Property(x => x.Body).HasConversion(Persist.Font).HasColumnName("BodyJson");
        b.Property(x => x.TypeScale).HasConversion(Persist.TypeScaleConv).HasColumnName("TypeScaleJson");
        b.Property(x => x.Spacing).HasConversion(Persist.SpacingConv).HasColumnName("SpacingJson");
        b.Property(x => x.Radius).HasConversion(Persist.RadiusConv).HasColumnName("RadiusJson");
        b.Property(x => x.Motion).HasConversion(Persist.Motion).HasColumnName("MotionJson");
        // Names, not numbers, like every other enum column. The migration fills the rows that were
        // there before with Light and Ink: a theme from before them opens light with the ink button,
        // which is what it did.
        b.Property(x => x.DefaultScheme).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.PrimaryFill).HasConversion<string>().HasMaxLength(16);
        b.Ignore(x => x.DomainEvents);
    }
}
