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

        // Where the entry is used, and folding it into the entry it duplicates. The same two
        // routes on every kind of vocabulary, written out per kind so each keeps its own id name.
        // The whole list in one call, as the practices have: a move is one request, never a
        // pass through a state where two entries share a number.
        tech.MapPut("/order", (TaxonomyOrderRequest r, ICurrentUser user,
                ICommandHandler<ReorderTechnologiesCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReorderTechnologiesCommand(actor, r.Ids ?? Array.Empty<Guid>()), ct)))
            .WithName("ReorderTechnologies")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Every technology exactly once, in the order they should appear.");

        tech.MapGet("/usage-counts", (ICurrentUser user,
                IQueryHandler<CountTaxonomyUsagesQuery, IReadOnlyList<UsageCountDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new CountTaxonomyUsagesQuery(actor, ReferencedResource.Technology), ct)))
            .WithName("CountTechnologyUsages")
            .Produces<IReadOnlyList<UsageCountDto>>(StatusCodes.Status200OK)
            .WithSummary("How many places hold each technology, every one once: [{id, places}], the bin included. "
                         + "Each number is the length of that entry's /usages list.");

        tech.MapGet("/{technologyId:guid}/usages", (Guid technologyId, ICurrentUser user,
                IQueryHandler<ListTaxonomyUsagesQuery, IReadOnlyList<UsageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListTaxonomyUsagesQuery(actor, ReferencedResource.Technology, technologyId), ct)))
            .WithName("ListTechnologyUsages")
            .Produces<IReadOnlyList<UsageDto>>(StatusCodes.Status200OK)
            .WithSummary("Where the entry is used: [{kind, id, title, field}], the bin included.");

        tech.MapPost("/{technologyId:guid}/merge", (Guid technologyId, MergeTaxonomyRequest r, ICurrentUser user,
                ICommandHandler<MergeTaxonomyCommand, TaxonomyMergeDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new MergeTaxonomyCommand(actor, ReferencedResource.Technology, technologyId, r.IntoId), ct)))
            .WithName("MergeTechnology")
            .Produces<TaxonomyMergeDto>(StatusCodes.Status200OK)
            .WithSummary("Repoints every holder to intoId (order kept, duplicates dropped), then deletes this "
                         + "entry, in one transaction. Same kind only; never into itself.");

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
                actor, technologyId, r.WebsiteUrl, r.Icon, r.MarkId), ct)))
            .WithName("SetTechnologyPresentation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The site and icon are facts about the technology, so they live here "
                         + "rather than on every work item that uses it.");

        tech.MapPut("/{technologyId:guid}", (Guid technologyId, TaxonomyRequest r, ICurrentUser user,
                ICommandHandler<UpdateTechnologyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateTechnologyCommand(actor, technologyId, r.Name, r.Slug, r.Category, r.Order), ct)))
            .WithName("UpdateTechnology")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Renaming here fixes the name everywhere it is referenced.");

        tech.MapDelete("/{technologyId:guid}", (Guid technologyId, ICurrentUser user,
                ICommandHandler<DeleteTechnologyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteTechnologyCommand(actor, technologyId), ct)))
            .WithName("DeleteTechnology")
            .Produces(StatusCodes.Status204NoContent);

        var disciplines = app.MapGroup("/api/v1/disciplines").WithTags("Taxonomy").WithFolioProblems();

        // Where the entry is used, and folding it into the entry it duplicates. The same two
        // routes on every kind of vocabulary, written out per kind so each keeps its own id name.
        disciplines.MapGet("/usage-counts", (ICurrentUser user,
                IQueryHandler<CountTaxonomyUsagesQuery, IReadOnlyList<UsageCountDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new CountTaxonomyUsagesQuery(actor, ReferencedResource.Discipline), ct)))
            .WithName("CountDisciplineUsages")
            .Produces<IReadOnlyList<UsageCountDto>>(StatusCodes.Status200OK)
            .WithSummary("How many places hold each practice, every one once: [{id, places}], the bin included. "
                         + "Each number is the length of that entry's /usages list.");

        disciplines.MapGet("/{disciplineId:guid}/usages", (Guid disciplineId, ICurrentUser user,
                IQueryHandler<ListTaxonomyUsagesQuery, IReadOnlyList<UsageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListTaxonomyUsagesQuery(actor, ReferencedResource.Discipline, disciplineId), ct)))
            .WithName("ListDisciplineUsages")
            .Produces<IReadOnlyList<UsageDto>>(StatusCodes.Status200OK)
            .WithSummary("Where the entry is used: [{kind, id, title, field}], the bin included.");

        disciplines.MapPost("/{disciplineId:guid}/merge", (Guid disciplineId, MergeTaxonomyRequest r, ICurrentUser user,
                ICommandHandler<MergeTaxonomyCommand, TaxonomyMergeDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new MergeTaxonomyCommand(actor, ReferencedResource.Discipline, disciplineId, r.IntoId), ct)))
            .WithName("MergeDiscipline")
            .Produces<TaxonomyMergeDto>(StatusCodes.Status200OK)
            .WithSummary("Repoints every holder to intoId (order kept, duplicates dropped), then deletes this "
                         + "entry, in one transaction. Same kind only; never into itself.");

        // The practices in one call, first to last, instead of one update per practice - each of
        // which would pass through a state where two practices share an order.
        disciplines.MapPut("/order", (DisciplineOrderRequest r, ICurrentUser user,
                ICommandHandler<ReorderDisciplinesCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReorderDisciplinesCommand(actor, r.Ids ?? Array.Empty<Guid>()), ct)))
            .WithName("ReorderDisciplines")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Every discipline id exactly once; orders become 0, 1, 2… in the order given.");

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

        // Where the entry is used, and folding it into the entry it duplicates. The same two
        // routes on every kind of vocabulary, written out per kind so each keeps its own id name.
        tools.MapPut("/order", (TaxonomyOrderRequest r, ICurrentUser user,
                ICommandHandler<ReorderToolsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReorderToolsCommand(actor, r.Ids ?? Array.Empty<Guid>()), ct)))
            .WithName("ReorderTools")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Every tool exactly once, in the order they should appear.");

        tools.MapGet("/usage-counts", (ICurrentUser user,
                IQueryHandler<CountTaxonomyUsagesQuery, IReadOnlyList<UsageCountDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new CountTaxonomyUsagesQuery(actor, ReferencedResource.Tool), ct)))
            .WithName("CountToolUsages")
            .Produces<IReadOnlyList<UsageCountDto>>(StatusCodes.Status200OK)
            .WithSummary("How many places hold each tool, every one once: [{id, places}], the bin included. "
                         + "Each number is the length of that entry's /usages list.");

        tools.MapGet("/{toolId:guid}/usages", (Guid toolId, ICurrentUser user,
                IQueryHandler<ListTaxonomyUsagesQuery, IReadOnlyList<UsageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListTaxonomyUsagesQuery(actor, ReferencedResource.Tool, toolId), ct)))
            .WithName("ListToolUsages")
            .Produces<IReadOnlyList<UsageDto>>(StatusCodes.Status200OK)
            .WithSummary("Where the entry is used: [{kind, id, title, field}], the bin included.");

        tools.MapPost("/{toolId:guid}/merge", (Guid toolId, MergeTaxonomyRequest r, ICurrentUser user,
                ICommandHandler<MergeTaxonomyCommand, TaxonomyMergeDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new MergeTaxonomyCommand(actor, ReferencedResource.Tool, toolId, r.IntoId), ct)))
            .WithName("MergeTool")
            .Produces<TaxonomyMergeDto>(StatusCodes.Status200OK)
            .WithSummary("Repoints every holder to intoId (order kept, duplicates dropped), then deletes this "
                         + "entry, in one transaction. Same kind only; never into itself.");

        tools.MapPut("/{toolId:guid}/presentation", (Guid toolId, PresentationRequest r,
                ICurrentUser user,
                ICommandHandler<SetToolPresentationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetToolPresentationCommand(
                actor, toolId, r.WebsiteUrl, r.Icon, r.MarkId), ct)))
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
            user.Guarded(actor => h.SendNoContent(new UpdateToolCommand(actor, toolId, r.Name, r.Slug, r.Category, r.Order), ct)))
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
