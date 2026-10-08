using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class WorkItemConfiguration : IEntityTypeConfiguration<WorkItem>
{
    public void Configure(EntityTypeBuilder<WorkItem> b)
    {
        b.ToTable("WorkItems");
        b.HasKey(x => x.Id);

        b.Property(x => x.Title).HasMaxLength(120);
        b.Property(x => x.Summary).HasMaxLength(500);
        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(80);
        b.Property(x => x.PrimaryLanguage).HasMaxLength(8);

        // A binned item disappears from every read at once, rather than from each read that
        // remembered to ask. The places that must still see one - the bin itself, the restore, the
        // purge, and the projection parity check - say IgnoreQueryFilters, and each of those is a
        // decision written down rather than a query that happened not to be updated.
        b.HasQueryFilter(x => x.DeletedAt == null);
        b.HasIndex(x => x.DeletedAt);
        b.HasIndex("PortfolioId", "Slug").IsUnique();

        // Covers the list query exactly: filter by portfolio and state, order by publication date.
        b.HasIndex(x => new { x.PortfolioId, x.State, x.PublishedAt });

        // The scheduler asks one question every tick - what is due - and asks it of the whole
        // table rather than one portfolio. Without this it is a scan on a timer.
        b.HasIndex(x => x.ScheduledPublishAt);

        b.Property(x => x.Period).HasConversion(Persist.Period).HasColumnName("PeriodJson");
        b.Property(x => x.Seo).HasConversion(Persist.Seo).HasColumnName("SeoJson");
        b.Property(x => x.CustomLayout).HasConversion(Persist.Layout).HasColumnName("CustomLayoutJson");

        b.Property<List<ContentBlock>>("_blocks")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("BlocksJson")
            .HasConversion(Persist.Blocks, Persist.ListComparer<ContentBlock>());

        b.Property<List<WorkFacet>>("_facets")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("FacetsJson")
            .HasConversion(Persist.Facets, Persist.ListComparer<WorkFacet>());

        b.Property<List<AwardEntry>>("_awards")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("AwardsJson")
            .HasConversion(Persist.Awards, Persist.ListComparer<AwardEntry>());

        b.Property<List<DisciplineId>>("_disciplines")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("DisciplinesJson")
            .HasConversion(Persist.Disciplines, Persist.ListComparer<DisciplineId>());

        b.Property<List<Translation>>("_translations")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("TranslationsJson")
            .HasConversion(Persist.Translations, Persist.ListComparer<Translation>());

        b.Property<List<TagId>>("_tags")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("TagsJson")
            .HasConversion(Persist.Tags, Persist.ListComparer<TagId>());

        b.Ignore(x => x.Blocks);
        b.Ignore(x => x.Facets);
        b.Ignore(x => x.Disciplines);
        b.Ignore(x => x.Translations);

        // Its own column, not part of TranslationsJson: the work list reads that one with every
        // card, and a case study in every language is not what a card needs.
        b.Property<List<BlockTranslation>>("_blockTranslations")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("BlockTranslationsJson")
            .HasConversion(Persist.BlockTranslations, Persist.ListComparer<BlockTranslation>());
        b.Ignore(x => x.BlockTranslations);
        b.Ignore(x => x.Awards);
        b.Ignore(x => x.Tags);
        b.Ignore(x => x.DomainEvents);
    }
}
