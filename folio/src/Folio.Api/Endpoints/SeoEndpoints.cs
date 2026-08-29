using System.Text;
using System.Xml.Linq;
using Folio.Api.Common;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Seo;

namespace Folio.Api.Endpoints;

public static class SeoEndpoints
{
    public static IEndpointRouteBuilder MapSeoEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public/portfolios/{slug}").WithTags("SEO & CV").WithFolioProblems(ownerOnly: false).CacheOutput("published-content");

        group.MapGet("/sitemap.xml", async (string slug, HttpContext http,
            IQueryHandler<GetSiteMapQuery, SiteMapDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new GetSiteMapQuery(slug), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            var origin = $"{http.Request.Scheme}://{http.Request.Host}";
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

            var doc = new XDocument(new XElement(ns + "urlset",
                result.Value.Entries.Select(e => new XElement(ns + "url",
                    new XElement(ns + "loc", origin + e.Path),
                    e.LastModified is null ? null
                        : new XElement(ns + "lastmod", e.LastModified.Value.ToString("yyyy-MM-dd")),
                    new XElement(ns + "changefreq", e.ChangeFrequency),
                    new XElement(ns + "priority", e.Priority)))));

            return Results.Text(doc.ToString(), "application/xml", Encoding.UTF8);
        }).WithName("SiteMap");

        group.MapGet("/llms.txt", async (string slug,
            IQueryHandler<GetLlmsTxtQuery, LlmsTxtDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new GetLlmsTxtQuery(slug), ct);
            return result.IsFailure
                ? ApiResults.Problem(result.Error)
                : Results.Text(result.Value.Content, "text/plain", Encoding.UTF8);
        })
            .WithName("LlmsTxt")
            .WithSummary("A quotable plain-text digest for AI crawlers and research agents.");

        group.MapGet("/cv", async (string slug, string? lens,
            IQueryHandler<GetCvQuery, CvDto> h, CancellationToken ct) =>
            ApiResults.Ok(await h.Handle(new GetCvQuery(slug, lens ?? "Recruiter"), ct)))
            .WithName("GetCv")
            .WithSummary("lens=Recruiter|Engineer|Client — one dataset, three depths.");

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
            .ExcludeFromDescription();

        return app;
    }
}
