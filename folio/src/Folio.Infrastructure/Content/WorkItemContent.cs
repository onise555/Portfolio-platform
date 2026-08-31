using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence.Json;

namespace Folio.Infrastructure.Content;

/// <summary>
/// What a snapshot of a work item actually contains: the parts an edit can change and a rollback
/// should put back.
///
/// <para>Deliberately not the whole aggregate. The id, the portfolio and the slug are identity -
/// restoring a slug would silently move a published URL, which is a redirect's job and not an
/// undo's. Publication state is not here either: rolling back the text of a published item must
/// not unpublish it, and rolling back a draft must not publish it.</para>
///
/// <para>It reuses the persistence snapshot records rather than defining a second shape for the
/// same data. Those already rehydrate through the domain factories, so a payload that no longer
/// satisfies an invariant throws on restore instead of being written back as a valid-looking
/// object - which is ADR-4 applied to time travel.</para>
/// </summary>
public sealed record WorkItemContent(
    string Title,
    string Summary,
    DateRangeSnap Period,
    Guid? CoverImage,
    SeoSnap Seo,
    LayoutSnap? CustomLayout,
    IReadOnlyList<BlockSnap> Blocks,
    IReadOnlyList<FacetSnap> Facets,
    IReadOnlyList<Guid> Tags,
    IReadOnlyList<Guid> Disciplines)
{
    public static WorkItemContent From(WorkItem item) =>
        new(item.Title,
            item.Summary,
            ContentMap.From(item.Period),
            item.CoverImage?.Value,
            ContentMap.From(item.Seo),
            CompositionMap.From(item.CustomLayout),
            item.Blocks.Select(ContentMap.From).ToList(),
            item.Facets.Select(FacetMap.From).ToList(),
            item.Tags.Select(t => t.Value).ToList(),
            item.Disciplines.Select(d => d.Value).ToList());

    /// <summary>
    /// Puts the content back, through the domain's own mutators so every invariant is re-checked.
    /// A rollback is an edit like any other: if the stored version would no longer be legal, it
    /// is refused rather than forced in behind the rules.
    /// </summary>
    public Result RestoreOnto(WorkItem item)
    {
        var basics = item.UpdateBasics(Title, Summary);
        if (basics.IsFailure) return basics;

        var period = item.UpdatePeriod(ContentMap.To(Period));
        if (period.IsFailure) return period;

        var seo = item.UpdateSeo(ContentMap.To(Seo));
        if (seo.IsFailure) return seo;

        var layout = item.SetCustomLayout(CompositionMap.To(CustomLayout));
        if (layout.IsFailure) return layout;

        var blocks = item.ReplaceBlocks(Blocks.Select(ContentMap.To).ToList());
        if (blocks.IsFailure) return blocks;

        var facets = item.ReplaceFacets(Facets.Select(FacetMap.To).ToList());
        if (facets.IsFailure) return facets;

        var tags = item.ReplaceTags(Tags.Select(t => new TagId(t)).ToList());
        if (tags.IsFailure) return tags;

        var disciplines = item.ReplaceDisciplines(Disciplines.Select(d => new DisciplineId(d)).ToList());
        if (disciplines.IsFailure) return disciplines;

        if (CoverImage is { } cover) item.SetCover(new MediaId(cover));

        return Result.Ok();
    }
}
