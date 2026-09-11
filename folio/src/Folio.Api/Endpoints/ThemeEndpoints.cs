using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Presentation;

namespace Folio.Api.Endpoints;

public static class ThemeEndpoints
{
    public static IEndpointRouteBuilder MapThemeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/themes").WithTags("Themes").WithFolioProblems();

        group.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListThemesQuery, IReadOnlyList<ThemeDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListThemesQuery(actor, portfolioId), ct)))
            .WithName("ListThemes")
            .Produces<IReadOnlyList<ThemeDto>>(StatusCodes.Status200OK);

        group.MapPost("/", async (Guid portfolioId, CreateThemeRequest r, ICurrentUser user,
            ICommandHandler<CreateThemeCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateThemeCommand(actor, portfolioId, r.Name, r.Theme), ct);
            return ApiResults.Created(result, id => $"/api/v1/themes/{id}");
        })
            .WithName("CreateTheme")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("Rejected unless every palette clears WCAG AA on both background and surface.");

        var single = app.MapGroup("/api/v1/themes/{themeId:guid}").WithTags("Themes").WithFolioProblems();

        // The read is mapped apart from the group that edits and deletes, and only the read.
        // Opening the group instead would have taken PUT and DELETE with it - which is exactly
        // what happened on the first attempt, and what the contract snapshot caught: three
        // operations lost their 401 in one line, and the route rule stayed quiet because its
        // exception list names paths rather than methods.
        var read = app.MapGroup("/api/v1/themes/{themeId:guid}")
            .WithTags("Themes").WithFolioProblems(ownerOnly: false);

        read.MapGet("/", (Guid themeId, ICurrentUser user,
                IQueryHandler<GetThemeQuery, ThemeDto> h, CancellationToken ct) =>
            h.Ask(new GetThemeQuery(user.UserId, themeId), ct))
            .WithName("GetTheme")
            .Produces<ThemeDto>(StatusCodes.Status200OK)
            .WithSummary("A published portfolio's theme is public, because the page it draws is. "
                         + "A draft's belongs to its owner and answers not-found to anyone else.");

        single.MapPut("/", (Guid themeId, UpdateThemeRequest r, ICurrentUser user,
                ICommandHandler<UpdateThemeCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateThemeCommand(actor, themeId, r.Name, r.Theme), ct)))
            .WithName("UpdateTheme")
            .Produces(StatusCodes.Status204NoContent);

        single.MapDelete("/", (Guid themeId, ICurrentUser user,
                ICommandHandler<DeleteThemeCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteThemeCommand(actor, themeId), ct)))
            .WithName("DeleteTheme")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Detaches itself from the portfolio first, so nothing points at a missing theme.");

        return app;
    }
}
