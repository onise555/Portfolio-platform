using System.Text;
using System.Xml.Linq;
using Folio.Api.Common;
using Folio.Application.Abstractions;
using Folio.Application.Architecture;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Seo;
using Folio.Application.Taxonomy;

namespace Folio.Api.Endpoints;

public static class SeoEndpoints
{
    /// <summary>
    /// Indented so a person can read the graph in a browser, and null-free so a crawler is never
    /// handed a property whose value is the word "null".
    /// </summary>
    private static readonly System.Text.Json.JsonSerializerOptions JsonLdOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static IEndpointRouteBuilder MapSeoEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/public/portfolios/{slug}").WithTags("SEO & CV").WithFolioProblems(ownerOnly: false)
            .CacheOutput("published-content");

        group.MapGet("/sitemap.xml", async (string slug, HttpContext http,
            IQueryHandler<GetSiteMapQuery, SiteMapDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new GetSiteMapQuery(slug), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            var origin = $"{http.Request.Scheme}://{http.Request.Host}";
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            XNamespace xhtml = "http://www.w3.org/1999/xhtml";

            var doc = new XDocument(new XElement(ns + "urlset",
                new XAttribute(XNamespace.Xmlns + "xhtml", xhtml.NamespaceName),
                result.Value.Entries.Select(e => new XElement(ns + "url",
                    new XElement(ns + "loc", origin + e.Path),
                    e.LastModified is null ? null
                        : new XElement(ns + "lastmod", e.LastModified.Value.ToString("yyyy-MM-dd")),
                    new XElement(ns + "changefreq", e.ChangeFrequency),
                    new XElement(ns + "priority", e.Priority),

                    // SPEC 19's hreflang. Each alternate names every language including itself,
                    // which is what the specification requires and what search engines check for.
                    e.Languages?.Select(lang => new XElement(xhtml + "link",
                        new XAttribute("rel", "alternate"),
                        new XAttribute("hreflang", lang),
                        new XAttribute("href",
                            $"{origin}{e.Path}{(lang == e.PrimaryLanguage ? string.Empty : $"?lang={lang}")}")))))));

            return Results.Text(doc.ToString(), "application/xml", Encoding.UTF8);
        }).WithName("SiteMap")
            .Produces<string>(StatusCodes.Status200OK, "application/xml");

        // SPEC 10.2. Served as application/ld+json so the page can embed it verbatim in a
        // <script type="application/ld+json"> block without re-deciding anything.
        group.MapGet("/structured-data.json", async (string slug, HttpContext http,
            IQueryHandler<GetStructuredDataQuery, StructuredDataDto> h, CancellationToken ct) =>
        {
            var origin = $"{http.Request.Scheme}://{http.Request.Host}";
            var result = await h.Handle(new GetStructuredDataQuery(slug, origin), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            // One @graph rather than a list of separate documents: it lets the nodes reference
            // each other by @id, which is how the work items claim the same author.
            var graph = new Dictionary<string, object?>
            {
                ["@context"] = "https://schema.org",
                ["@graph"] = result.Value.Nodes.Select(n => n.Properties).ToArray(),
            };

            return Results.Text(
                System.Text.Json.JsonSerializer.Serialize(graph, JsonLdOptions),
                "application/ld+json", Encoding.UTF8);
        })
            .WithName("StructuredData")
            .Produces<string>(StatusCodes.Status200OK, "application/ld+json")
            .WithSummary("schema.org: Person, ProfilePage, WebSite, one node per work item, breadcrumbs.");

        group.MapGet("/video-sitemap.xml", async (string slug, HttpContext http,
            IQueryHandler<GetVideoSiteMapQuery, VideoSiteMapDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new GetVideoSiteMapQuery(slug), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            var origin = $"{http.Request.Scheme}://{http.Request.Host}";
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            XNamespace video = "http://www.google.com/schemas/sitemap-video/1.1";

            var doc = new XDocument(new XElement(ns + "urlset",
                new XAttribute(XNamespace.Xmlns + "video", video.NamespaceName),
                result.Value.Entries.Select(e => new XElement(ns + "url",
                    new XElement(ns + "loc", origin + e.Path),
                    new XElement(video + "video",
                        new XElement(video + "title", e.Title),
                        new XElement(video + "description", e.Description),
                        e.ThumbnailMediaId is null ? null
                            : new XElement(video + "thumbnail_loc", $"{origin}/api/public/media/{e.ThumbnailMediaId}"),
                        e.ContentUrl is null ? null
                            : new XElement(video + "player_loc", e.ContentUrl),
                        e.DurationSeconds is null ? null
                            : new XElement(video + "duration", e.DurationSeconds),
                        e.PublishedAt is null ? null
                            : new XElement(video + "publication_date", e.PublishedAt.Value.ToString("yyyy-MM-dd")))))));

            return Results.Text(doc.ToString(), "application/xml", Encoding.UTF8);
        })
            .WithName("VideoSiteMap")
            .Produces<string>(StatusCodes.Status200OK, "application/xml")
            .WithSummary("A separate channel: Google Video indexes from this, not the main sitemap.");

        group.MapGet("/llms.txt", async (string slug,
            IQueryHandler<GetLlmsTxtQuery, LlmsTxtDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new GetLlmsTxtQuery(slug), ct);
            return result.IsFailure
                ? ApiResults.Problem(result.Error)
                : Results.Text(result.Value.Content, "text/plain", Encoding.UTF8);
        })
            .WithName("LlmsTxt")
            .Produces<string>(StatusCodes.Status200OK, "text/plain")
            .WithSummary("A quotable plain-text digest for AI crawlers and research agents.");

        // SPEC 22's second file: the whole corpus rather than the digest. Cached like llms.txt and
        // evicted by the same events, so an agent reads what a visitor would.
        group.MapGet("/llms-full.txt", async (string slug,
            IQueryHandler<GetLlmsFullTxtQuery, LlmsTxtDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new GetLlmsFullTxtQuery(slug), ct);
            return result.IsFailure
                ? ApiResults.Problem(result.Error)
                : Results.Text(result.Value.Content, "text/plain", Encoding.UTF8);
        })
            .WithName("LlmsFullTxt")
            .Produces<string>(StatusCodes.Status200OK, "text/plain")
            .WithSummary("Every published piece with its blocks as Markdown, the pages and the "
                         + "threads, under headings with stable anchors. One document, the whole site.");

        group.MapGet("/cv", async (string slug, string? lens, Guid? focus, string? lang, string? face,
            IQueryHandler<GetCvQuery, CvDto> h, CancellationToken ct) =>
            ApiResults.Ok(await h.Handle(new GetCvQuery(slug, lens ?? "Recruiter", focus, lang, face), ct)))
            .WithName("GetCv")
            .Produces<CvDto>(StatusCodes.Status200OK)
            .WithSummary("lens=Recruiter|Engineer|Client - one dataset, three depths. "
                         + "focus=<disciplineId> leans the order toward one practice and never "
                         + "empties another: the cut keeps at least one piece from each. "
                         + "face=<profession slug> speaks as that face, as About does: its headline "
                         + "and bio, and the history narrowed by its disciplines.");

        // ARCHITECTURE 13.1. Public and cached: it is a portfolio page, and the thing it
        // describes changes on a deploy rather than on a request.
        app.MapGet("/api/v1/public/architecture", async (
                IQueryHandler<GetArchitectureQuery, ArchitectureDto> h, EndpointDataSource routes,
                HttpContext http, CancellationToken ct) =>
            {
                // The endpoint count is the process's own map, read where the map lives: every
                // route under /api/ that answers an HTTP method.
                var report = await h.Handle(new GetArchitectureQuery(), ct);
                var endpoints = routes.Endpoints.OfType<RouteEndpoint>()
                    .Count(e => e.Metadata.GetMetadata<HttpMethodMetadata>() is not null
                                && (e.RoutePattern.RawText ?? string.Empty).StartsWith("/api/", StringComparison.Ordinal));
                return CachedResults.Public(http, report.IsSuccess
                    ? Folio.Domain.Common.Result<ArchitectureDto>.Ok(report.Value with { Endpoints = endpoints })
                    : report);
            })
            .WithTags("SEO & CV")
            .WithFolioProblems(ownerOnly: false)
            .WithName("GetArchitecture")
            .Produces<ArchitectureDto>(StatusCodes.Status200OK)
            .WithSummary("The dependency graph read from the running assemblies, and what the "
                         + "suite last verified. The difference between a claim and evidence.");

        // Public for the same reason the architecture is: names are the contract. Every public DTO
        // refers to its taxonomy by id, and until this route the lists that resolve an id were
        // owner-only - a visitor could be sent a work item and never be told what it was built in.
        app.MapGet("/api/v1/public/vocabulary", async (
                IQueryHandler<GetVocabularyQuery, VocabularyDto> h, HttpContext http,
                CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetVocabularyQuery(), ct)))
            .WithTags("Public")
            .WithFolioProblems(ownerOnly: false)
            .WithName("GetVocabulary")
            .Produces<VocabularyDto>(StatusCodes.Status200OK)
            .WithSummary("Disciplines, technologies, tools and tags, by id, so a visitor can read "
                         + "the names behind every disciplineIds, technologyIds, toolIds and tagIds "
                         + "the public routes return.");

        // Public for the same reason the vocabulary is: an enum's values are part of the contract,
        // and the only place they were written down was the domain.
        app.MapGet("/api/v1/public/enums", async (
                IQueryHandler<GetEnumsQuery, EnumsDto> h, HttpContext http, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetEnumsQuery(), ct)))
            .WithTags("Public")
            .WithFolioProblems(ownerOnly: false)
            .WithName("GetEnums")
            .Produces<EnumsDto>(StatusCodes.Status200OK)
            .WithSummary("Every enum the domain declares, values in declaration order, and the supported languages.");

        app.MapGet("/robots.txt", (HttpContext http) =>
        {
            var origin = $"{http.Request.Scheme}://{http.Request.Host}";
            var body = new StringBuilder()
                .AppendLine("User-agent: *")
                .AppendLine("Allow: /")
                .AppendLine("Disallow: /s/")     // targeted share links carry attribution
                .AppendLine("Disallow: /admin")
                .AppendLine()
                // A portfolio wants to be found, including by the assistants recruiters now use.
                .AppendLine("User-agent: GPTBot")
                .AppendLine("Allow: /")
                .AppendLine()
                .AppendLine("User-agent: ClaudeBot")
                .AppendLine("Allow: /")
                .AppendLine()
                .AppendLine("User-agent: PerplexityBot")
                .AppendLine("Allow: /")
                .AppendLine()
                .AppendLine($"Sitemap: {origin}/sitemap.xml")
                .ToString();

            return Results.Text(body, "text/plain", Encoding.UTF8);
        })
            .WithTags("SEO & CV")
            .WithName("Robots")
            .Produces<string>(StatusCodes.Status200OK, "text/plain")
            .ExcludeFromDescription();

        return app;
    }
}
