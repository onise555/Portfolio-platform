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
        var group = app.MapGroup("/api/portfolios/{portfolioId:guid}/themes").WithTags("Themes").WithFolioProblems();

        group.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListThemesQuery, IReadOnlyList<ThemeDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListThemesQuery(actor, portfolioId), ct)))
            .WithName("ListThemes");

        group.MapPost("/", async (Guid portfolioId, CreateThemeRequest r, ICurrentUser user,
            ICommandHandler<CreateThemeCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateThemeCommand(actor, portfolioId, r.Name, r.Theme), ct);
            return ApiResults.Created(result, id => $"/api/themes/{id}");
        })
            .WithName("CreateTheme")
            .WithSummary("Rejected unless every palette clears WCAG AA on both background and surface.");

        var single = app.MapGroup("/api/themes/{themeId:guid}").WithTags("Themes").WithFolioProblems();

        single.MapGet("/", (Guid themeId, IQueryHandler<GetThemeQuery, ThemeDto> h, CancellationToken ct) =>
                h.Ask(new GetThemeQuery(themeId), ct))
            .WithName("GetTheme")
            .WithSummary("Public: the front end needs the tokens to render a published portfolio.");

        single.MapPut("/", (Guid themeId, UpdateThemeRequest r, ICurrentUser user,
                ICommandHandler<UpdateThemeCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateThemeCommand(actor, themeId, r.Name, r.Theme), ct)))
            .WithName("UpdateTheme");

        single.MapDelete("/", (Guid themeId, ICurrentUser user,
                ICommandHandler<DeleteThemeCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteThemeCommand(actor, themeId), ct)))
            .WithName("DeleteTheme")
            .WithSummary("Detaches itself from the portfolio first, so nothing points at a missing theme.");

        return app;
    }
}
