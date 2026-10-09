using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Notifications;

namespace Folio.Api.Endpoints;

/// <summary>
/// Asking for the CV, and the owner's suppression list.
///
/// <para>SPEC 20: the CV goes out as a signed, expiring ShareLink rather than as an attachment -
/// better delivery, free attribution, and revocable. The protections it lists are all applied:
/// an MX check, a rate limit per address and per IP, and a daily cap.</para>
/// </summary>
public static class CvRequestEndpoints
{
    public static IEndpointRouteBuilder MapCvRequestEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/public/portfolios/{slug}/cv/request", async (
            string slug, CvRequestRequest r, HttpContext http,
            ICommandHandler<RequestCvCommand, bool> h, CancellationToken ct) =>
        {
            // Where the reader will open the link, when Site settings names no canonical host: the
            // frontend's configured origin (server configuration, checked at startup), and only
            // then the host this request came in on - behind a proxy that rewrites Host, that is
            // the API's own address and not one a reader can open.
            var configured = http.RequestServices.GetService<Folio.Infrastructure.Notifications.PublicOrigin>()?.Configured;
            var result = await h.Handle(new RequestCvCommand(
                slug, r.Email, r.Name, r.Context, configured ?? (http.Request.Host.HasValue ? http.Request.Host.Value : null)), ct);

            // Answered the same whether or not the address was already on the suppression list,
            // so the form cannot be used to discover who has unsubscribed.
            return result.IsFailure ? ApiResults.Problem(result.Error) : Results.Accepted();
        })
            .WithTags("SEO & CV")
            .WithFolioProblems(ownerOnly: false)
            .WithName("RequestCv")
            .Produces(StatusCodes.Status202Accepted)
            .WithSummary("Sends a signed, expiring link - not an attachment. MX checked, capped daily.")
            .RequireRateLimiting(RateLimitPolicies.CvRequest)
            .GuardedAgainstBots();

        var suppressions = app.MapGroup("/api/v1/suppressions")
            .WithTags("Notifications").WithFolioProblems();

        suppressions.MapGet("/", (ICurrentUser user,
                IQueryHandler<ListSuppressionsQuery, IReadOnlyList<SuppressionDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListSuppressionsQuery(actor), ct)))
            .WithName("ListSuppressions")
            .Produces<IReadOnlyList<SuppressionDto>>(StatusCodes.Status200OK)
            .WithSummary("Who this system has stopped writing to, and why.");

        suppressions.MapPost("/", (SuppressionRequest r, ICurrentUser user,
                ICommandHandler<SuppressAddressCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SuppressAddressCommand(actor, r.Address, r.Reason ?? "Manual", r.Detail), ct)))
            .WithName("SuppressAddress")
            .Produces(StatusCodes.Status204NoContent);

        suppressions.MapDelete("/{address}", (string address, ICurrentUser user,
                ICommandHandler<LiftSuppressionCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new LiftSuppressionCommand(actor, Uri.UnescapeDataString(address)), ct)))
            .WithName("LiftSuppression")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("A complaint cannot be lifted - that signal is the one that must stick.");

        // SPEC 3.5: the owner's CV in, a draft of the profile out, and their yes writes it. The
        // upload is a form post for the same reason media is: a browser sends a file that way.
        var import = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/cv/import")
            .WithTags("SEO & CV")
            .WithFolioProblems();

        import.MapPost("/", async (Guid portfolioId, Microsoft.AspNetCore.Http.IFormFile file, ICurrentUser user,
            ICommandHandler<ImportCvCommand, CvImportDraftDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            await using var stream = file.OpenReadStream();
            return ApiResults.Ok(await h.Handle(new ImportCvCommand(actor, portfolioId, stream), ct));
        })
            .WithName("ImportCv")
            .Produces<CvImportDraftDto>(StatusCodes.Status200OK)
            .WithSummary("Reads a PDF CV into a draft: profile, experience, education, skills. "
                         + "Nothing is written until the draft is confirmed.")
            .DisableAntiforgery();

        import.MapPost("/confirm", (Guid portfolioId, ConfirmCvImportRequest r, ICurrentUser user,
                ICommandHandler<ConfirmCvImportCommand, CvImportResultDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new ConfirmCvImportCommand(
                actor, portfolioId, r.Draft, r.Profile, r.Experience, r.Education, r.Skills), ct)))
            .WithName("ConfirmCvImport")
            .Produces<CvImportResultDto>(StatusCodes.Status200OK)
            .WithSummary("Writes the draft, corrected or not, through the profile's own commands; "
                         + "skills become technologies, created where the taxonomy lacks them.");

        return app;
    }
}
