using Folio.Application.Abstractions;
using Folio.Domain.Work;

namespace Folio.Application.Contracts;

public static class WorkItemProjection
{
    /// <summary>From the light list row - no content blocks are loaded for a list view.</summary>
    public static WorkItemSummaryDto ToSummary(WorkItemListRow r) =>
        new(r.Id, r.Facets.Select(f => f.ToString()).ToList(), r.Disciplines,
            r.Title, r.Summary, r.Slug,
            r.CoverImageId, r.State.ToString(), r.PublishedAt, r.Start, r.End);

    public static WorkItemSummaryDto ToSummary(WorkItem w) =>
        new(w.Id.Value, w.Facets.Select(f => f.Kind.ToString()).ToList(),
            w.Disciplines.Select(d => d.Value).ToList(),
            w.Title, w.Summary, w.Slug.Value,
            w.CoverImage?.Value, w.State.ToString(), w.PublishedAt, w.Period.Start, w.Period.End);

    /// <summary>
    /// The whole item. What used to be a switch over three subtypes, grafting a different set of
    /// fields onto the same DTO for each, is now one projection: the facets carry their own shape,
    /// so adding an eighth changes nothing here.
    /// </summary>
    public static WorkItemDto ToDto(WorkItem w) =>
        new(w.Id.Value, w.PortfolioId.Value, w.Title, w.Summary, w.Slug.Value,
            w.CoverImage?.Value, w.State.ToString(), w.PublishedAt, w.Period.Start, w.Period.End,
            new SeoDto(w.Seo.MetaTitle, w.Seo.MetaDescription),
            CompositionMapper.FromDomain(w.CustomLayout),
            w.Blocks.Select(BlockMapper.FromDomain).ToList(),
            w.Tags.Select(t => t.Value).ToList(),
            w.Disciplines.Select(d => d.Value).ToList(),
            w.Facets.Select(FacetMapper.FromDomain).ToList(),
            w.Awards.Select(a => new AwardDto(a.Title, a.Issuer, a.ReceivedOn, a.Note, a.Url?.Value)).ToList());
}
