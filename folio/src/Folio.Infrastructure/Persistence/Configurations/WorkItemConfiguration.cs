using Folio.Domain.Common;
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

        b.HasDiscriminator(x => x.Kind)
            .HasValue<SoftwareProject>(WorkKind.Software)
            .HasValue<MediaProduction>(WorkKind.Media)
            .HasValue<DesignWork>(WorkKind.Design);

        b.Property(x => x.Title).HasMaxLength(120);
        b.Property(x => x.Summary).HasMaxLength(500);
        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(80);
        b.HasIndex("PortfolioId", "Slug").IsUnique();

        // Covers the list query exactly: filter by portfolio and state, order by publication date.
        b.HasIndex(x => new { x.PortfolioId, x.State, x.PublishedAt });
        b.HasIndex(x => new { x.PortfolioId, x.Kind });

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
        b.Ignore(x => x.Tags);
        b.Ignore(x => x.DomainEvents);
    }
}

public sealed class SoftwareProjectConfiguration : IEntityTypeConfiguration<SoftwareProject>
{
    public void Configure(EntityTypeBuilder<SoftwareProject> b)
    {
        b.Property(x => x.RepositoryUrl).HasConversion(PersistExtra.UrlOptional);
        b.Property(x => x.LiveUrl).HasConversion(PersistExtra.UrlOptional);

        b.Property<List<TechnologyId>>("_tech")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("TechJson")
            .HasConversion(Persist.TechIds, Persist.ListComparer<TechnologyId>());

        b.Ignore(x => x.TechStack);
    }
}

public sealed class MediaProductionConfiguration : IEntityTypeConfiguration<MediaProduction>
{
    public void Configure(EntityTypeBuilder<MediaProduction> b)
    {
        b.Property(x => x.Client).HasConversion(PersistExtra.ClientOptional)
            .HasColumnName("MediaClient").HasMaxLength(120);

        b.Property<List<ToolId>>("_tools")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("ToolsJson")
            .HasConversion(Persist.ToolIds, Persist.ListComparer<ToolId>());

        b.Ignore(x => x.Tools);
    }
}

public sealed class DesignWorkConfiguration : IEntityTypeConfiguration<DesignWork>
{
    public void Configure(EntityTypeBuilder<DesignWork> b)
    {
        b.Property(x => x.Client).HasConversion(PersistExtra.ClientOptional)
            .HasColumnName("DesignClient").HasMaxLength(120);

        b.Property<List<MediaId>>("_gallery")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("GalleryJson")
            .HasConversion(Persist.MediaIds, Persist.ListComparer<MediaId>());

        b.Property<List<ToolId>>("_tools")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("DesignToolsJson")
            .HasConversion(Persist.ToolIds, Persist.ListComparer<ToolId>());

        b.Ignore(x => x.Gallery);
        b.Ignore(x => x.Tools);
    }
}
