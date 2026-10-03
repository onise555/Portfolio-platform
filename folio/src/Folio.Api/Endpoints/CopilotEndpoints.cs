using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Copilot;

namespace Folio.Api.Endpoints;

/// <summary>
/// SPEC 16.3, the owner's copilot on demand: the week in numbers and what is worth attention,
/// and SPEC 12.3's interview prep. The weekly digest itself goes by the notice channel; the
/// reply drafts sit under feedback; the natural-language commands are the assistant's owner face.
/// </summary>
public static class CopilotEndpoints
{
    public static IEndpointRouteBuilder MapCopilotEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/copilot")
            .WithTags("Copilot")
            .WithFolioProblems();

        group.MapGet("/insights", (Guid portfolioId, int? days, ICurrentUser user,
                IQueryHandler<GetInsightsQuery, CopilotInsightsDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetInsightsQuery(actor, portfolioId, days), ct)))
            .WithName("GetCopilotInsights")
            .Produces<CopilotInsightsDto>(StatusCodes.Status200OK)
            .WithSummary("This week against last, and what is worth attention: a jump in traffic, "
                         + "a page that draws and does not convert, a queue that is waiting.");

        group.MapPost("/interview-prep", (Guid portfolioId, InterviewPrepRequest r, ICurrentUser user,
                ICommandHandler<PrepareInterviewCommand, InterviewPrepDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new PrepareInterviewCommand(
                actor, portfolioId, r.JobText, r.Label, r.Create, r.Days ?? 30), ct)))
            .WithName("PrepareInterview")
            .Produces<InterviewPrepDto>(StatusCodes.Status200OK)
            .WithSummary("The vacancy's text against the work: the pieces that answer it, and a share "
                         + "link with them first. create=false previews the matches without minting.");

        return app;
    }
}
