using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Seo;

/// <summary>
/// schema.org structured data, as SPEC 10.2 specifies it.
///
/// <para>Built here rather than in the renderer because the mapping is a fact about the domain -
/// a Film facet is a <c>VideoObject</c>, a Code facet is <c>SoftwareSourceCode</c> - and a fact
/// about the domain that lives in a template is a fact that drifts the first time somebody adds
/// a facet. The API hands out the graph; the page only has to embed it.</para>
/// </summary>
public sealed record GetStructuredDataQuery(string PortfolioSlug, string Origin) : IQuery<StructuredDataDto>;

public sealed class GetStructuredDataHandler : IQueryHandler<GetStructuredDataQuery, StructuredDataDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IFolioCache _cache;

    public GetStructuredDataHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, IFolioCache cache)
    {
        _portfolios = portfolios;
        _work = work;
        _cache = cache;
    }

    public async Task<Result<StructuredDataDto>> Handle(GetStructuredDataQuery q, CancellationToken ct)
    {
        // Cached because it walks every published work item and its facets to build one document,
        // and because a crawler asks for it far more often than the content changes. Keyed by
        // origin as well as slug: the same graph served under two hosts carries different URLs.
        // Build answers null for an unpublished portfolio, and the cache keeps no null - so a
        // portfolio published a minute later is found then, not an hour later.
        var cached = await _cache.GetOrCreate<StructuredDataDto>(
            $"jsonld:{q.PortfolioSlug}:{q.Origin}", token => Build(q, token)!, ct);

        return cached is null
            ? Result<StructuredDataDto>.Fail(ApplicationErrors.PortfolioNotFound)
            : Result<StructuredDataDto>.Ok(cached);
    }

    /// <summary>
    /// Null rather than a failed Result when the portfolio is not published, because the cache
    /// stores values and not outcomes - and caching "not found" here would keep a portfolio
    /// invisible for an hour after it was published.
    /// </summary>
    private async Task<StructuredDataDto?> Build(GetStructuredDataQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != Domain.Work.PublicationState.Published)
            return null;

        var items = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);

        var origin = q.Origin.TrimEnd('/');
        var home = PublicPaths.Absolute(origin, PublicPaths.Home);
        var nodes = new List<StructuredDataNodeDto>();

        // The person, and the page that is about them. ProfilePage is what tells a search engine
        // that this page IS the profile rather than merely mentioning one.
        var person = new Dictionary<string, object?>
        {
            ["@type"] = "Person",
            ["@id"] = $"{home}#person",
            ["name"] = portfolio.Profile.FullName,
            ["jobTitle"] = portfolio.Profile.Headline,
            ["url"] = home,
        };

        nodes.Add(new StructuredDataNodeDto("Person", person));

        nodes.Add(new StructuredDataNodeDto("ProfilePage", new Dictionary<string, object?>
        {
            ["@type"] = "ProfilePage",
            ["@id"] = $"{home}#page",
            ["url"] = home,
            ["name"] = portfolio.Profile.FullName,
            ["mainEntity"] = new Dictionary<string, object?> { ["@id"] = $"{home}#person" },
            // Same fact the sitemap's hreflang carries, said in the vocabulary a search engine
            // reads on the page itself. Two places asserting the language is the point: a crawler
            // that never fetched the sitemap still learns it, and the two must not disagree.
            ["inLanguage"] = portfolio.DefaultLocale,
        }));

        nodes.Add(new StructuredDataNodeDto("WebSite", new Dictionary<string, object?>
        {
            ["@type"] = "WebSite",
            ["@id"] = $"{home}#website",
            ["url"] = home,
            ["name"] = portfolio.Profile.FullName,
            ["inLanguage"] = portfolio.DefaultLocale,
        }));

        foreach (var item in items)
        {
            var url = PublicPaths.Absolute(origin, PublicPaths.Work(item.Slug.Value));

            nodes.Add(new StructuredDataNodeDto(
                NodeTypeOf(item), Describe(item, url, home)));

            // Breadcrumbs are per work item: home, then the item. A single list for the whole
            // site would describe a path no visitor ever takes.
            nodes.Add(new StructuredDataNodeDto("BreadcrumbList", new Dictionary<string, object?>
            {
                ["@type"] = "BreadcrumbList",
                ["@id"] = $"{url}#breadcrumb",
                ["itemListElement"] = new object[]
                {
                    new Dictionary<string, object?>
                    {
                        ["@type"] = "ListItem",
                        ["position"] = 1,
                        ["name"] = portfolio.Profile.FullName,
                        ["item"] = home,
                    },
                    new Dictionary<string, object?>
                    {
                        ["@type"] = "ListItem",
                        ["position"] = 2,
                        ["name"] = item.Title,
                        ["item"] = url,
                    },
                },
            }));
        }

        return new StructuredDataDto(nodes);
    }

    /// <summary>
    /// The schema.org type this work item is, decided by its facet. SPEC 10.2 gives the mapping;
    /// an item with several facets is named by the first that carries a distinct schema type,
    /// because a node can only be one type and a film with source code is still a film.
    /// </summary>
    private static string NodeTypeOf(WorkItem item)
    {
        if (item.Facet<FilmFacet>() is not null) return "VideoObject";
        if (item.Facet<GameFacet>() is not null) return "VideoGame";
        if (item.Facet<CodeFacet>() is not null) return "SoftwareSourceCode";
        if (item.Facet<DesignFacet>() is not null) return "CreativeWork";
        if (item.Facet<GalleryFacet>() is not null) return "ImageGallery";
        return "CreativeWork";
    }

    private static Dictionary<string, object?> Describe(WorkItem item, string url, string home)
    {
        var node = new Dictionary<string, object?>
        {
            ["@type"] = NodeTypeOf(item),
            ["@id"] = url,
            ["name"] = item.Title,
            ["description"] = item.Summary,
            ["url"] = url,
            ["author"] = new Dictionary<string, object?> { ["@id"] = $"{home}#person" },
            // schema.org reads inLanguage as the language of the content. For a case study that
            // is the language it was written in, which the item now knows. It was declared only
            // for films, and only their spoken language, so a Georgian case study told a crawler
            // nothing about its language at exactly the moment the crawler was reading it.
            ["inLanguage"] = item.PrimaryLanguage,
        };

        if (item.PublishedAt is { } published)
            node["datePublished"] = published.ToString("yyyy-MM-dd");

        if (item.Facet<FilmFacet>() is { } film)
        {
            // The four properties Google requires of a VideoObject before it will show a rich
            // result. Omitted rather than faked when absent: an invalid node is worse than none.
            if (film.Duration is { } duration) node["duration"] = Iso8601(duration);
            if (film.ExternalUrl is { } external) node["contentUrl"] = external.Value;
            if (film.Poster is { } poster) node["thumbnailUrl"] = $"{home}/media/{poster.Value}";
            // Overwrites the item's written language on purpose. This node is the video, and the
            // language of a video is the one spoken in it - a Georgian write-up of an
            // English-language film is still an English-language film.
            if (film.SpokenLanguage is { } language) node["inLanguage"] = language;

            node["uploadDate"] = item.PublishedAt?.ToString("yyyy-MM-dd");
        }

        if (item.Facet<CodeFacet>() is { } code)
        {
            if (code.Repository is { } repository) node["codeRepository"] = repository.Value;
            if (code.Live is { } live) node["installUrl"] = live.Value;
        }

        if (item.Facet<GameFacet>() is { } game && game.Platforms.Count > 0)
            node["gamePlatform"] = game.Platforms.Select(p => p.ToString()).ToArray();

        return node;
    }

    /// <summary>
    /// A duration as schema.org wants it: an ISO 8601 period such as <c>PT4M12S</c>. Written out
    /// rather than taken from <c>TimeSpan.ToString</c>, whose format is not the same thing.
    /// </summary>
    private static string Iso8601(TimeSpan duration)
    {
        var hours = (int)duration.TotalHours;
        var text = "PT";

        if (hours > 0) text += $"{hours}H";
        if (duration.Minutes > 0) text += $"{duration.Minutes}M";
        if (duration.Seconds > 0 || text == "PT") text += $"{duration.Seconds}S";

        return text;
    }
}

/// <summary>
/// The video sitemap SPEC 10.2 asks for as a separate channel: Google Video indexes from this,
/// not from the main sitemap, and the AI production work is the section it matters most for.
/// </summary>
public sealed record GetVideoSiteMapQuery(string PortfolioSlug) : IQuery<VideoSiteMapDto>;

public sealed class GetVideoSiteMapHandler : IQueryHandler<GetVideoSiteMapQuery, VideoSiteMapDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public GetVideoSiteMapHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<VideoSiteMapDto>> Handle(GetVideoSiteMapQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != Domain.Work.PublicationState.Published)
            return Result<VideoSiteMapDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var items = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);

        // Only items that actually carry a film. A video sitemap listing pages with no video is
        // the fastest way to have the whole feed distrusted.
        var entries = items
            .Select(w => (Item: w, Film: w.Facet<FilmFacet>()))
            .Where(x => x.Film is not null)
            .Select(x => new VideoSiteMapEntryDto(
                PublicPaths.Work(x.Item.Slug.Value),
                x.Item.Title,
                x.Item.Summary,
                x.Film!.Poster?.Value,
                x.Film.ExternalUrl?.Value,
                x.Film.Duration is { } d ? (int)d.TotalSeconds : null,
                x.Item.PublishedAt))
            .ToList();

        return Result<VideoSiteMapDto>.Ok(new VideoSiteMapDto(entries));
    }
}
