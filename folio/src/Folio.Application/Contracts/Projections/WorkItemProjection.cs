using Folio.Application.Abstractions;
using Folio.Domain.Work;

namespace Folio.Application.Contracts;

public static class WorkItemProjection
{
    /// <summary>From the light list row — no content blocks are loaded for a list view.</summary>
    public static WorkItemSummaryDto ToSummary(WorkItemListRow r) =>
        new(r.Id, r.Kind.ToString(), r.Title, r.Summary, r.Slug,
            r.CoverImageId, r.State.ToString(), r.PublishedAt, r.Start, r.End);

    public static WorkItemSummaryDto ToSummary(WorkItem w) =>
        new(w.Id.Value, w.Kind.ToString(), w.Title, w.Summary, w.Slug.Value,
            w.CoverImage?.Value, w.State.ToString(), w.PublishedAt, w.Period.Start, w.Period.End);

    public static WorkItemDto ToDto(WorkItem w)
    {
        var dto = new WorkItemDto(
            w.Id.Value, w.PortfolioId.Value, w.Kind.ToString(), w.Title, w.Summary, w.Slug.Value,
            w.CoverImage?.Value, w.State.ToString(), w.PublishedAt, w.Period.Start, w.Period.End,
            new SeoDto(w.Seo.MetaTitle, w.Seo.MetaDescription),
            CompositionMapper.FromDomain(w.CustomLayout),
            w.Blocks.Select(BlockMapper.FromDomain).ToList(),
            w.Tags.Select(t => t.Value).ToList());

        return w switch
        {
            SoftwareProject s => dto with
            {
                RepositoryUrl = s.RepositoryUrl?.Value,
                LiveUrl = s.LiveUrl?.Value,
                TechnologyIds = s.TechStack.Select(t => t.Value).ToList()
            },
            MediaProduction m => dto with
            {
                VideoId = m.Video.Value,
                Duration = m.Duration.ToString("c"),
                Role = m.Role.ToString(),
                Client = m.Client?.Name,
                ToolIds = m.Tools.Select(t => t.Value).ToList()
            },
            DesignWork d => dto with
            {
                Discipline = d.Discipline.ToString(),
                GalleryIds = d.Gallery.Select(g => g.Value).ToList(),
                Client = d.Client?.Name,
                ToolIds = d.Tools.Select(t => t.Value).ToList()
            },
            _ => dto
        };
    }
}
