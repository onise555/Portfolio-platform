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
            var result = await h.Handle(new RequestCvCommand(slug, r.Email, r.Name, r.Context), ct);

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

        return app;
    }
}
