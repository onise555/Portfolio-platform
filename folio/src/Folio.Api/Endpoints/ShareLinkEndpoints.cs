using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Sharing;

namespace Folio.Api.Endpoints;

public static class ShareLinkEndpoints
{
    public static IEndpointRouteBuilder MapShareLinkEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/share-links").WithTags("Sharing").WithFolioProblems();

        group.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListShareLinksQuery, IReadOnlyList<ShareLinkDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListShareLinksQuery(actor, portfolioId), ct)))
            .WithName("ListShareLinks")
            .Produces<IReadOnlyList<ShareLinkDto>>(StatusCodes.Status200OK);

        group.MapPost("/", async (Guid portfolioId, CreateShareLinkRequest r, ICurrentUser user,
            ICommandHandler<CreateShareLinkCommand, ShareLinkCreatedDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateShareLinkCommand(actor, portfolioId, r.Label, r.ExpiresAt,
                r.HighlightedWorkItems ?? Array.Empty<Guid>(), r.IntroMessage, r.Lens,
                r.IncludesDrafts, r.ScopedTo, r.Focus, r.PrivateNote,
                r.DisciplineIds, r.Facets, r.TagIds, r.Headline, r.Bio), ct);
            return ApiResults.Created(result, dto => dto.Url);
        })
            .WithName("CreateShareLink")
            .Produces<ShareLinkCreatedDto>(StatusCodes.Status201Created)
            .WithSummary("Disciplines/Facets/Tags choose which practices the link is about - empty "
                         + "means all of them, and unlike the public page a link may leave one out "
                         + "entirely. Focus then leans the order within what is left. "
                         + "IncludesDrafts turns this into a preview link; ScopedTo narrows it to one "
                         + "item; Focus names the discipline the listing leans toward, while still "
                         + "keeping one piece from each of the others. Headline/Bio re-say who "
                         + "the owner is for this reader; omit either and the portfolio's own "
                         + "words stand.");

        var single = app.MapGroup("/api/v1/share-links/{shareLinkId:guid}").WithTags("Sharing").WithFolioProblems();

        single.MapGet("/", (Guid shareLinkId, ICurrentUser user,
                IQueryHandler<GetShareLinkQuery, ShareLinkDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetShareLinkQuery(actor, shareLinkId), ct)))
            .WithName("GetShareLink")
            .Produces<ShareLinkDto>(StatusCodes.Status200OK);

        single.MapPut("/", (Guid shareLinkId, UpdateShareLinkRequest r, ICurrentUser user,
                ICommandHandler<UpdateShareLinkCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateShareLinkCommand(
                actor, shareLinkId, r.Label, r.ExpiresAt,
                r.HighlightedWorkItems ?? Array.Empty<Guid>(), r.IntroMessage, r.Lens,
                r.Headline, r.Bio, r.PrivateNote), ct)))
            .WithName("UpdateShareLink")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Keeps the token, so a URL already sent keeps working.");

        single.MapPost("/revoke", (Guid shareLinkId, ICurrentUser user,
                ICommandHandler<RevokeShareLinkCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RevokeShareLinkCommand(actor, shareLinkId), ct)))
            .WithName("RevokeShareLink")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Keeps the row and its view history; the link simply stops working.");

        single.MapDelete("/", (Guid shareLinkId, ICurrentUser user,
                ICommandHandler<DeleteShareLinkCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteShareLinkCommand(actor, shareLinkId), ct)))
            .WithName("DeleteShareLink")
            .Produces(StatusCodes.Status204NoContent);

        single.MapGet("/views", (Guid shareLinkId, int? take, ICurrentUser user,
                IQueryHandler<ListShareLinkViewsQuery, IReadOnlyList<ShareLinkViewDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListShareLinkViewsQuery(actor, shareLinkId, take ?? 200), ct)))
            .WithName("ListShareLinkViews")
            .Produces<IReadOnlyList<ShareLinkViewDto>>(StatusCodes.Status200OK)
            .WithSummary("Every opening, newest first: when, the country code the edge reported, "
                         + "the lens, the referring host, and which piece was read. No address "
                         + "is kept, so none is shown.");

        // The visitor's side, twice: at /s/{token}, which is the address the owner sends and the
        // page the frontend owns, and at /api/v1/public/share/{token}, which is where the JSON
        // belongs. The first stays because sent URLs do not expire with a refactor; the second
        // exists so the browser reaches the API without an edge rewrite (UI-PLAN §6.5).
        MapVisitorRoutes(app, "/s", "");
        MapVisitorRoutes(app, "/api/v1/public/share", "Api");

        // Only under /api: /s/{token} is the page itself, and this is what the server rendering
        // that page asks first. Never cached - a revoke has to show at once - and never a view.
        app.MapGet("/api/v1/public/share/{token}/status", async (string token, HttpContext http,
            IQueryHandler<GetShareLinkStatusQuery, ShareLinkStatusDto> h, CancellationToken ct) =>
        {
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers.CacheControl = "no-store";
            return ApiResults.Ok(await h.Handle(new GetShareLinkStatusQuery(token), ct));
        })
            .WithTags("Sharing")
            .WithFolioProblems(ownerOnly: false)
            .ProducesProblem(StatusCodes.Status410Gone)
            .WithName("GetShareLinkStatus")
            .Produces<ShareLinkStatusDto>(StatusCodes.Status200OK)
            .WithSummary("200 {active: true}, 404 never existed, 410 expired or revoked. Records no view.");
        return app;
    }

    /// <summary>The edge's country header and the browser's referrer, raw; the domain reduces both.</summary>
    private static (string? Country, string? Referrer) Origin(HttpContext http) =>
        (http.Request.Headers["CF-IPCountry"].FirstOrDefault(),
         http.Request.Headers.Referer.FirstOrDefault());

    private static IEndpointRouteBuilder MapVisitorRoutes(IEndpointRouteBuilder app, string prefix, string nameSuffix)
    {
        app.MapGet(prefix + "/{token}", async (string token,
            ICommandHandler<OpenShareLinkCommand, ShareLinkOpenedDto> h, HttpContext http, CancellationToken ct) =>
        {
            // Targeted links carry attribution, not public content — they must never be indexed.
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            var (country, referrer) = Origin(http);
            return ApiResults.Ok(await h.Handle(new OpenShareLinkCommand(token, country, referrer), ct));
        })
            .WithTags("Sharing")
            .WithName("OpenShareLink" + nameSuffix)
            .Produces<ShareLinkOpenedDto>(StatusCodes.Status200OK)
            .WithSummary("Records a view. 410 Gone when expired or revoked.");

        // Preview. Never cached and never indexed: the content behind these is unpublished, and
        // a cached copy would outlive the link's own expiry - which is the point of the expiry.
        // ?lang= on all three, as on the public routes: the translation when there is one.
        app.MapGet(prefix + "/{token}/work", async (string token, string? lang, HttpContext http,
            IQueryHandler<PreviewPortfolioQuery, IReadOnlyList<WorkItemSummaryDto>> h,
            CancellationToken ct) =>
        {
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers.CacheControl = "no-store";
            return ApiResults.Ok(await h.Handle(new PreviewPortfolioQuery(token, lang), ct));
        })
            .WithTags("Sharing")
            .WithName("PreviewWork" + nameSuffix)
            .Produces<IReadOnlyList<WorkItemSummaryDto>>(StatusCodes.Status200OK)
            .WithSummary("What this link may reach - drafts included only when it says so.");

        app.MapGet(prefix + "/{token}/portfolio", async (string token, string? lang, HttpContext http,
            IQueryHandler<PreviewProfileQuery, PortfolioPublicDto> h, CancellationToken ct) =>
        {
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers.CacheControl = "no-store";
            return ApiResults.Ok(await h.Handle(new PreviewProfileQuery(token, lang), ct));
        })
            .WithTags("Sharing")
            .WithName("PreviewProfile" + nameSuffix)
            .Produces<PortfolioPublicDto>(StatusCodes.Status200OK)
            .WithSummary("The page this link presents: sections its lens admits, skills and "
                         + "showcase narrowed to the practices it is about. The public portfolio "
                         + "route answers the same person with none of that applied, which is "
                         + "where a recipient landed before this existed.");

        app.MapGet(prefix + "/{token}/work/{workSlug}", async (string token, string workSlug, string? lang, HttpContext http,
            IQueryHandler<PreviewWorkItemQuery, WorkItemDto> h,
            ICommandHandler<RecordShareLinkPieceViewCommand, bool> log, CancellationToken ct) =>
        {
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers.CacheControl = "no-store";
            var item = await h.Handle(new PreviewWorkItemQuery(token, workSlug, lang), ct);

            // Logged after the read succeeds, and its own failure never turns a page into an
            // error: the recipient came to read, and the owner's log is the owner's concern.
            if (item.IsSuccess)
            {
                var (country, referrer) = Origin(http);
                await log.Handle(new RecordShareLinkPieceViewCommand(token, workSlug, country, referrer), ct);
            }

            return ApiResults.Ok(item);
        })
            .WithTags("Sharing")
            .WithName("PreviewWorkItem" + nameSuffix)
            .Produces<WorkItemDto>(StatusCodes.Status200OK)
            .WithSummary("Reads an unpublished case study, which is what a draft state is for; "
                         + "the read is logged against the link as which piece was opened.");

        return app;
    }
}
