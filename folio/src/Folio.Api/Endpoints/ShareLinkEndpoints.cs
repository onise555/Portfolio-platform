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
                r.Headline, r.Bio), ct)))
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

        app.MapGet("/s/{token}", async (string token,
            ICommandHandler<OpenShareLinkCommand, ShareLinkOpenedDto> h, HttpContext http, CancellationToken ct) =>
        {
            // Targeted links carry attribution, not public content — they must never be indexed.
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            return ApiResults.Ok(await h.Handle(new OpenShareLinkCommand(token), ct));
        })
            .WithTags("Sharing")
            .WithName("OpenShareLink")
            .Produces<ShareLinkOpenedDto>(StatusCodes.Status200OK)
            .WithSummary("Records a view. 410 Gone when expired or revoked.");

        // Preview. Never cached and never indexed: the content behind these is unpublished, and
        // a cached copy would outlive the link's own expiry - which is the point of the expiry.
        app.MapGet("/s/{token}/work", async (string token, HttpContext http,
            IQueryHandler<PreviewPortfolioQuery, IReadOnlyList<WorkItemSummaryDto>> h,
            CancellationToken ct) =>
        {
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers.CacheControl = "no-store";
            return ApiResults.Ok(await h.Handle(new PreviewPortfolioQuery(token), ct));
        })
            .WithTags("Sharing")
            .WithName("PreviewWork")
            .Produces<IReadOnlyList<WorkItemSummaryDto>>(StatusCodes.Status200OK)
            .WithSummary("What this link may reach - drafts included only when it says so.");

        app.MapGet("/s/{token}/portfolio", async (string token, HttpContext http,
            IQueryHandler<PreviewProfileQuery, PortfolioPublicDto> h, CancellationToken ct) =>
        {
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers.CacheControl = "no-store";
            return ApiResults.Ok(await h.Handle(new PreviewProfileQuery(token), ct));
        })
            .WithTags("Sharing")
            .WithName("PreviewProfile")
            .Produces<PortfolioPublicDto>(StatusCodes.Status200OK)
            .WithSummary("The page this link presents: sections its lens admits, skills and "
                         + "showcase narrowed to the practices it is about. The public portfolio "
                         + "route answers the same person with none of that applied, which is "
                         + "where a recipient landed before this existed.");

        app.MapGet("/s/{token}/work/{workSlug}", async (string token, string workSlug, HttpContext http,
            IQueryHandler<PreviewWorkItemQuery, WorkItemDto> h, CancellationToken ct) =>
        {
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers.CacheControl = "no-store";
            return ApiResults.Ok(await h.Handle(new PreviewWorkItemQuery(token, workSlug), ct));
        })
            .WithTags("Sharing")
            .WithName("PreviewWorkItem")
            .Produces<WorkItemDto>(StatusCodes.Status200OK)
            .WithSummary("Reads an unpublished case study, which is what a draft state is for.");

        return app;
    }
}
