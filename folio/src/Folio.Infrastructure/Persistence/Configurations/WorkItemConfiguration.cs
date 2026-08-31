using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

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
        b.HasIndex("PortfolioId", "Slug").IsUnique();

        // Covers the list query exactly: filter by portfolio and state, order by publication date.
        b.HasIndex(x => new { x.PortfolioId, x.State, x.PublishedAt });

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

        b.Property<List<TagId>>("_tags")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("TagsJson")
            .HasConversion(Persist.Tags, Persist.ListComparer<TagId>());

        b.Ignore(x => x.Blocks);
        b.Ignore(x => x.Facets);
        b.Ignore(x => x.Disciplines);
        b.Ignore(x => x.Awards);
        b.Ignore(x => x.Tags);
        b.Ignore(x => x.DomainEvents);
    }
}
