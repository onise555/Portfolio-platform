using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Taxonomy;

namespace Folio.Api.Endpoints;

public static class TaxonomyEndpoints
{
    public static IEndpointRouteBuilder MapTaxonomyEndpoints(this IEndpointRouteBuilder app)
    {
        var tech = app.MapGroup("/api/v1/technologies").WithTags("Taxonomy").WithFolioProblems();

        tech.MapGet("/", (IQueryHandler<ListTechnologiesQuery, IReadOnlyList<TechnologyDto>> h,
                CancellationToken ct) => h.Ask(new ListTechnologiesQuery(), ct))
            .WithName("ListTechnologies")
            .Produces<IReadOnlyList<TechnologyDto>>(StatusCodes.Status200OK)
            .WithSummary("Owner: the section editor picks from this list. A visitor reads names from /public/vocabulary.");

        tech.MapGet("/{technologyId:guid}", (Guid technologyId,
                IQueryHandler<GetTechnologyQuery, TechnologyDto> h, CancellationToken ct) =>
                h.Ask(new GetTechnologyQuery(technologyId), ct))
            .WithName("GetTechnology")
            .Produces<TechnologyDto>(StatusCodes.Status200OK);

        tech.MapPost("/", async (TaxonomyRequest r, ICurrentUser user,
            ICommandHandler<CreateTechnologyCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(await h.Handle(new CreateTechnologyCommand(actor, r.Name, r.Slug, r.Category), ct),
                id => $"/api/v1/technologies/{id}");
        }).WithName("CreateTechnology")
        .Produces<Guid>(StatusCodes.Status201Created);

        tech.MapPut("/{technologyId:guid}/presentation", (Guid technologyId,
                PresentationRequest r, ICurrentUser user,
                ICommandHandler<SetTechnologyPresentationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetTechnologyPresentationCommand(
                actor, technologyId, r.WebsiteUrl, r.Icon), ct)))
            .WithName("SetTechnologyPresentation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The site and icon are facts about the technology, so they live here "
                         + "rather than on every work item that uses it.");

        tech.MapPut("/{technologyId:guid}", (Guid technologyId, TaxonomyRequest r, ICurrentUser user,
                ICommandHandler<UpdateTechnologyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateTechnologyCommand(actor, technologyId, r.Name, r.Slug, r.Category), ct)))
            .WithName("UpdateTechnology")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Renaming here fixes the name everywhere it is referenced.");

        tech.MapDelete("/{technologyId:guid}", (Guid technologyId, ICurrentUser user,
                ICommandHandler<DeleteTechnologyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteTechnologyCommand(actor, technologyId), ct)))
            .WithName("DeleteTechnology")
            .Produces(StatusCodes.Status204NoContent);

        var disciplines = app.MapGroup("/api/v1/disciplines").WithTags("Taxonomy").WithFolioProblems();

        disciplines.MapGet("/", (IQueryHandler<ListDisciplinesQuery, IReadOnlyList<DisciplineDto>> h,
                CancellationToken ct) => h.Ask(new ListDisciplinesQuery(), ct))
            .WithName("ListDisciplines")
            .Produces<IReadOnlyList<DisciplineDto>>(StatusCodes.Status200OK)
            .WithSummary("Owner: the section editor reads the vocabulary from here. A visitor reads it from /public/vocabulary.");

        disciplines.MapGet("/{disciplineId:guid}", (Guid disciplineId,
                IQueryHandler<GetDisciplineQuery, DisciplineDto> h, CancellationToken ct) =>
                h.Ask(new GetDisciplineQuery(disciplineId), ct))
            .WithName("GetDiscipline")
            .Produces<DisciplineDto>(StatusCodes.Status200OK);

        disciplines.MapPost("/", async (DisciplineRequest r, ICurrentUser user,
            ICommandHandler<CreateDisciplineCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(
                await h.Handle(new CreateDisciplineCommand(actor, r.Name, r.Slug, r.Order), ct),
                id => $"/api/v1/disciplines/{id}");
        })
            .WithName("CreateDiscipline")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("A fifth field of practice is a row here, not a deploy.");

        disciplines.MapPut("/{disciplineId:guid}", (Guid disciplineId, DisciplineRequest r, ICurrentUser user,
                ICommandHandler<UpdateDisciplineCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new UpdateDisciplineCommand(actor, disciplineId, r.Name, r.Slug, r.Order), ct)))
            .WithName("UpdateDiscipline")
            .Produces(StatusCodes.Status204NoContent);

        disciplines.MapDelete("/{disciplineId:guid}", (Guid disciplineId, ICurrentUser user,
                ICommandHandler<DeleteDisciplineCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteDisciplineCommand(actor, disciplineId), ct)))
            .WithName("DeleteDiscipline")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Refused with a count while any work, facet or section still names it.");

        var tools = app.MapGroup("/api/v1/tools").WithTags("Taxonomy").WithFolioProblems();

        tools.MapPut("/{toolId:guid}/presentation", (Guid toolId, PresentationRequest r,
                ICurrentUser user,
                ICommandHandler<SetToolPresentationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetToolPresentationCommand(
                actor, toolId, r.WebsiteUrl, r.Icon), ct)))
            .WithName("SetToolPresentation")
            .Produces(StatusCodes.Status204NoContent);

        tools.MapGet("/", (IQueryHandler<ListToolsQuery, IReadOnlyList<ToolDto>> h, CancellationToken ct) =>
                h.Ask(new ListToolsQuery(), ct))
            .WithName("ListTools")
            .Produces<IReadOnlyList<ToolDto>>(StatusCodes.Status200OK);

        tools.MapGet("/{toolId:guid}", (Guid toolId,
                IQueryHandler<GetToolQuery, ToolDto> h, CancellationToken ct) =>
                h.Ask(new GetToolQuery(toolId), ct))
            .WithName("GetTool")
            .Produces<ToolDto>(StatusCodes.Status200OK);

        tools.MapPost("/", async (TaxonomyRequest r, ICurrentUser user,
            ICommandHandler<CreateToolCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(await h.Handle(new CreateToolCommand(actor, r.Name, r.Slug, r.Category), ct),
                id => $"/api/v1/tools/{id}");
        }).WithName("CreateTool")
        .Produces<Guid>(StatusCodes.Status201Created);

        tools.MapPut("/{toolId:guid}", (Guid toolId, TaxonomyRequest r, ICurrentUser user,
                ICommandHandler<UpdateToolCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateToolCommand(actor, toolId, r.Name, r.Slug, r.Category), ct)))
            .WithName("UpdateTool")
            .Produces(StatusCodes.Status204NoContent);

        tools.MapDelete("/{toolId:guid}", (Guid toolId, ICurrentUser user,
                ICommandHandler<DeleteToolCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteToolCommand(actor, toolId), ct)))
            .WithName("DeleteTool")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
