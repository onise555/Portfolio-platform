using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Visits;
using Folio.Infrastructure.Visits;
using Microsoft.Extensions.Options;

namespace Folio.Api.Endpoints;

/// <summary>
/// SPEC 4: visitor intelligence. One public write and three owner reads.
///
/// <para>The ingestion endpoint reads two headers the edge sets and nothing about the caller's
/// connection: the country is <c>CF-IPCountry</c> as two letters, the referrer is reduced to its
/// host by the domain, and the request carries no cookie in and sets none going out. The
/// guardrail suite reads this file and refuses it if an address is ever consulted here.</para>
/// </summary>
public static class VisitEndpoints
{
    public static IEndpointRouteBuilder MapVisitEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/public/portfolios/{slug}/visits", (
                string slug, VisitBatchRequest r, HttpContext http,
                ICommandHandler<RecordVisitBatchCommand, bool> h, CancellationToken ct) =>
            h.SendNoContent(new RecordVisitBatchCommand(
                slug, r.SessionId, r.StartedAt, r.Device, r.ViewportWidth, r.Connection,
                http.Request.Headers.Referer.ToString(),
                http.Request.Headers["CF-IPCountry"].ToString(),
                r.UtmSource, r.UtmMedium, r.UtmCampaign, r.Returning, r.Pages, r.Events), ct))
            .WithTags("Visits (public)")
            .WithFolioProblems(ownerOnly: false)
            .WithName("RecordVisits")
            .WithMetadata(new CookielessAttribute())
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("A batch of page visits and events for one browser session. No cookie is "
                         + "set and no address is stored: the country comes from CF-IPCountry, the "
                         + "referrer is kept as a host, and a body naming an address is refused.")
            .RequireRateLimiting(RateLimitPolicies.Visits);

        var owner = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/visits")
            .WithTags("Visits").WithFolioProblems();

        owner.MapGet("/summary", (Guid portfolioId, int? days, ICurrentUser user,
                IQueryHandler<GetVisitSummaryQuery, VisitSummaryDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetVisitSummaryQuery(actor, portfolioId, days), ct)))
            .WithName("GetVisitSummary")
            .Produces<VisitSummaryDto>(StatusCodes.Status200OK)
            .WithSummary("Totals and top lists for the last ?days= days (default 30), from the daily "
                         + "rollups - so it answers the same after the raw sessions have been forgotten.");

        owner.MapGet("/sessions", (Guid portfolioId, int? take, DateTimeOffset? before, ICurrentUser user,
                IQueryHandler<ListRecentVisitSessionsQuery, IReadOnlyList<VisitSessionDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListRecentVisitSessionsQuery(actor, portfolioId, take, before), ct)))
            .WithName("ListVisitSessions")
            .Produces<IReadOnlyList<VisitSessionDto>>(StatusCodes.Status200OK)
            .WithSummary("The most recent sessions (?take=, default 50; ?before=<lastSeenAt of the last row> for the page "
                         + "after): buckets, counts and paths. Nothing a person could be recognised by.");

        owner.MapGet("/stream", async (Guid portfolioId, ICurrentUser user,
            IQueryHandler<OpenVisitStreamQuery, bool> h, IVisitStream stream,
            IOptions<VisitOptions> options, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var allowed = await h.Handle(new OpenVisitStreamQuery(actor, portfolioId), ct);
            if (allowed.IsFailure) return ApiResults.Problem(allowed.Error);

            return new EventStreamResult<VisitPulse>(
                stream.Subscribe(portfolioId, ct), "visit", options.Value.HeartbeatInterval);
        })
            .WithName("StreamVisits")
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream")
            .WithSummary("SPEC 4.3's live feed: one `visit` event per ingested batch (path, country, "
                         + "device, score), a comment heartbeat every fifteen seconds, closed when the "
                         + "client goes away.");

        return app;
    }
}
