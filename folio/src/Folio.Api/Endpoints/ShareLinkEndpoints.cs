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
        var group = app.MapGroup("/api/portfolios/{portfolioId:guid}/share-links").WithTags("Sharing").WithFolioProblems();

        group.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListShareLinksQuery, IReadOnlyList<ShareLinkDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListShareLinksQuery(actor, portfolioId), ct)))
            .WithName("ListShareLinks");

        group.MapPost("/", async (Guid portfolioId, CreateShareLinkRequest r, ICurrentUser user,
            ICommandHandler<CreateShareLinkCommand, ShareLinkCreatedDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateShareLinkCommand(actor, portfolioId, r.Label, r.ExpiresAt,
                r.HighlightedWorkItems ?? Array.Empty<Guid>(), r.IntroMessage, r.Lens), ct);
            return ApiResults.Created(result, dto => dto.Url);
        }).WithName("CreateShareLink");

        var single = app.MapGroup("/api/share-links/{shareLinkId:guid}").WithTags("Sharing").WithFolioProblems();

        single.MapGet("/", (Guid shareLinkId, ICurrentUser user,
                IQueryHandler<GetShareLinkQuery, ShareLinkDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetShareLinkQuery(actor, shareLinkId), ct)))
            .WithName("GetShareLink");

        single.MapPut("/", (Guid shareLinkId, UpdateShareLinkRequest r, ICurrentUser user,
                ICommandHandler<UpdateShareLinkCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateShareLinkCommand(
                actor, shareLinkId, r.Label, r.ExpiresAt,
                r.HighlightedWorkItems ?? Array.Empty<Guid>(), r.IntroMessage, r.Lens), ct)))
            .WithName("UpdateShareLink")
            .WithSummary("Keeps the token, so a URL already sent keeps working.");

        single.MapPost("/revoke", (Guid shareLinkId, ICurrentUser user,
                ICommandHandler<RevokeShareLinkCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RevokeShareLinkCommand(actor, shareLinkId), ct)))
            .WithName("RevokeShareLink")
            .WithSummary("Keeps the row and its view history; the link simply stops working.");

        single.MapDelete("/", (Guid shareLinkId, ICurrentUser user,
                ICommandHandler<DeleteShareLinkCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteShareLinkCommand(actor, shareLinkId), ct)))
            .WithName("DeleteShareLink");

        app.MapGet("/s/{token}", async (string token,
            ICommandHandler<OpenShareLinkCommand, ShareLinkOpenedDto> h, HttpContext http, CancellationToken ct) =>
        {
            // Targeted links carry attribution, not public content — they must never be indexed.
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            return ApiResults.Ok(await h.Handle(new OpenShareLinkCommand(token), ct));
        })
            .WithTags("Sharing")
            .WithName("OpenShareLink")
            .WithSummary("Records a view. 410 Gone when expired or revoked.");

        return app;
    }
}
