using Folio.Domain.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Folio.Infrastructure.Persistence.Projections;

/// <summary>
/// Each projection is a composite-key table with a cascading foreign key back to its work item.
///
/// <para>The cascade is the point of using a real foreign key rather than a loose id column:
/// deleting a work item must take its derived rows with it, and leaving that to application code
/// means one forgotten call leaves rows pointing at nothing. The database does it or nobody does.
/// </para>
///
/// <para>The second column is indexed on its own as well, because these tables are read from both
/// ends: "which facets does this item have" walks the composite key, while "which items have a
/// game facet" and "what still uses this tool" walk the second column alone.</para>
/// </summary>
public sealed class WorkItemFacetRowConfiguration : IEntityTypeConfiguration<WorkItemFacetRow>
{
    public void Configure(EntityTypeBuilder<WorkItemFacetRow> b)
    {
        b.ToTable("WorkItemFacets");
        b.HasKey(x => new { x.WorkItemId, x.Kind });
        b.HasIndex(x => x.Kind);
        b.HasOne<WorkItem>().WithMany()
            .HasForeignKey(x => x.WorkItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WorkItemDisciplineRowConfiguration : IEntityTypeConfiguration<WorkItemDisciplineRow>
{
    public void Configure(EntityTypeBuilder<WorkItemDisciplineRow> b)
    {
        b.ToTable("WorkItemDisciplines");
        b.HasKey(x => new { x.WorkItemId, x.DisciplineId });
        b.HasIndex(x => x.DisciplineId);
        b.HasOne<WorkItem>().WithMany()
            .HasForeignKey(x => x.WorkItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WorkItemBlockRowConfiguration : IEntityTypeConfiguration<WorkItemBlockRow>
{
    public void Configure(EntityTypeBuilder<WorkItemBlockRow> b)
    {
        b.ToTable("WorkItemBlocks");
        b.HasKey(x => new { x.WorkItemId, x.Order });
        b.HasOne<WorkItem>().WithMany()
            .HasForeignKey(x => x.WorkItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WorkItemTagRowConfiguration : IEntityTypeConfiguration<WorkItemTagRow>
{
    public void Configure(EntityTypeBuilder<WorkItemTagRow> b)
    {
        b.ToTable("WorkItemTags");
        b.HasKey(x => new { x.WorkItemId, x.TagId });
        b.HasIndex(x => x.TagId);
        b.HasOne<WorkItem>().WithMany()
            .HasForeignKey(x => x.WorkItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WorkItemTechnologyRowConfiguration : IEntityTypeConfiguration<WorkItemTechnologyRow>
{
    public void Configure(EntityTypeBuilder<WorkItemTechnologyRow> b)
    {
        b.ToTable("WorkItemTechnologies");
        b.HasKey(x => new { x.WorkItemId, x.TechnologyId });
        b.HasIndex(x => x.TechnologyId);
        b.HasOne<WorkItem>().WithMany()
            .HasForeignKey(x => x.WorkItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WorkItemToolRowConfiguration : IEntityTypeConfiguration<WorkItemToolRow>
{
    public void Configure(EntityTypeBuilder<WorkItemToolRow> b)
    {
        b.ToTable("WorkItemTools");
        b.HasKey(x => new { x.WorkItemId, x.ToolId });
        b.HasIndex(x => x.ToolId);
        b.HasOne<WorkItem>().WithMany()
            .HasForeignKey(x => x.WorkItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MediaReferenceRowConfiguration : IEntityTypeConfiguration<MediaReferenceRow>
{
    public void Configure(EntityTypeBuilder<MediaReferenceRow> b)
    {
        b.ToTable("MediaReferences");
        b.HasKey(x => new { x.OwnerKind, x.OwnerId, x.MediaId });

        b.Property(x => x.OwnerKind).HasConversion<string>().HasMaxLength(20);

        // The question this table exists to answer: "who still uses this image".
        b.HasIndex(x => x.MediaId);

        // No foreign key to the owner: the owners are five different tables, and a reference
        // that spans aggregates is exactly the kind the database is deliberately not enforcing.
        // The interceptor removes the rows when the owner goes.
    }
}
