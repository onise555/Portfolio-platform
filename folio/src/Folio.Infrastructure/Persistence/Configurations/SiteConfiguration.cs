using Folio.Domain.Media;
using Folio.Domain.Pages;
using Folio.Domain.Site;
using Folio.Domain.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class SiteSettingsConfiguration : IEntityTypeConfiguration<SiteSettings>
{
    public void Configure(EntityTypeBuilder<SiteSettings> b)
    {
        b.ToTable("SiteSettings");
        b.HasKey(x => x.Id);

        // One per portfolio, enforced here rather than in a handler: two rows would mean two
        // answers to "what is this site called", and the loser would be whichever the query
        // happened to order first.
        b.HasIndex(x => x.PortfolioId).IsUnique();

        b.Property(x => x.SiteName).HasMaxLength(SiteSettings.MaxSiteName);
        b.Property(x => x.DefaultMetaTitle).HasMaxLength(SiteSettings.MaxMetaTitle);
        b.Property(x => x.DefaultMetaDescription).HasMaxLength(SiteSettings.MaxMetaDescription);
        b.Property(x => x.CanonicalHost).HasMaxLength(253);
        b.Property(x => x.TimeZone).HasMaxLength(60);

        b.Ignore(x => x.DomainEvents);
    }
}

public sealed class PageConfiguration : IEntityTypeConfiguration<Page>
{
    public void Configure(EntityTypeBuilder<Page> b)
    {
        b.ToTable("Pages");
        b.HasKey(x => x.Id);

        b.Property(x => x.Title).HasMaxLength(Page.MaxTitle);
        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(80);
        b.Property(x => x.Seo).HasConversion(Persist.Seo).HasColumnName("SeoJson");

        // Unique per portfolio, not globally: two people may each want /privacy.
        b.HasIndex("PortfolioId", "Slug").IsUnique();
        b.HasIndex(x => new { x.PortfolioId, x.ShowInFooter, x.Order });
        b.HasIndex(x => new { x.PortfolioId, x.ShowInHeader, x.Order });

        b.Property<List<ContentBlock>>("_blocks")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("BlocksJson")
            .HasConversion(Persist.Blocks, Persist.ListComparer<ContentBlock>());

        b.Property<List<PageTranslation>>("_translations")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("TranslationsJson")
            .HasConversion(Persist.PageTranslations, Persist.ListComparer<PageTranslation>());
        b.Ignore(x => x.Translations);

        b.Ignore(x => x.Blocks);
        b.Ignore(x => x.DomainEvents);
    }
}

public sealed class RedirectConfiguration : IEntityTypeConfiguration<Redirect>
{
    public void Configure(EntityTypeBuilder<Redirect> b)
    {
        b.ToTable("Redirects");
        b.HasKey(x => x.Id);

        b.Property(x => x.FromPath).HasMaxLength(Redirect.MaxPath);
        b.Property(x => x.ToPath).HasMaxLength(Redirect.MaxPath);

        // The source path is what every miss is looked up by, and two rows for one path would
        // make which one answers a matter of ordering.
        b.HasIndex("PortfolioId", "FromPath").IsUnique();

        b.Ignore(x => x.DomainEvents);
    }
}

public sealed class SpecPresetConfiguration : IEntityTypeConfiguration<SpecPreset>
{
    public void Configure(EntityTypeBuilder<SpecPreset> b)
    {
        b.ToTable("SpecPresets");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(SpecPreset.MaxName);
        b.Property(x => x.Spec).HasMaxLength(SpecPreset.MaxSpecLength);
        b.HasIndex(x => new { x.PortfolioId, x.Kind });

        b.Ignore(x => x.DomainEvents);
    }
}

public sealed class MediaCollectionConfiguration : IEntityTypeConfiguration<MediaCollection>
{
    public void Configure(EntityTypeBuilder<MediaCollection> b)
    {
        b.ToTable("MediaCollections");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(MediaCollection.MaxName);
        b.HasIndex(x => new { x.OwnerId, x.Kind });
        b.HasIndex(x => x.WorkItem);

        // The items are the collection, read and written whole, so they travel with it rather
        // than in a table of their own: a board is never half-loaded.
        b.Property<List<MediaCollectionItem>>("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("ItemsJson")
            .HasConversion(Persist.CollectionItems, Persist.ListComparer<MediaCollectionItem>());

        b.Ignore(x => x.Items);
        b.Ignore(x => x.DomainEvents);
    }
}
