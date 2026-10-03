using Folio.Api.Common;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Search;

namespace Folio.Api.Endpoints;

public static class SearchEndpoints
{
    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/public/portfolios/{slug}/search", async (
                string slug, string q, int? page, int? size, HttpContext http,
                IQueryHandler<SearchPortfolioQuery, Page<SearchHitDto>> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new SearchPortfolioQuery(slug, q, page, size), ct), 30))
            .WithTags("SEO & CV")
            .CacheOutput(Folio.Api.Caching.NegativeCachePolicy.PolicyName)
            .WithName("SearchPortfolio")
            .Produces<Page<SearchHitDto>>(StatusCodes.Status200OK)
            .WithSummary("Full-text search over published work. Title matches outrank summary matches.");

        return app;
    }
}
