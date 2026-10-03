using System.Text.Json;
using Folio.Api.Common;
using Folio.Application.Contracts;
using Folio.Infrastructure.Notifications;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Folio.Api.Endpoints;

/// <summary>
/// Where the pipeline says a build broke.
///
/// <para>Anonymous by necessity - a GitHub Actions runner holds no session here - and guarded by
/// an HMAC of the body under a secret both sides hold, which is how GitHub signs its own
/// deliveries: point the repository's webhook at this route with the same secret and nothing
/// else is needed. A wrong or missing signature is 401; no secret configured means the route is
/// not open and answers 404 (ADR-25). The body is read whole before anything else, because the
/// signature is over the bytes and a bound record would have thrown them away.</para>
/// </summary>
public static class OpsEndpoints
{
    private static int _unconfiguredReported;

    public static IEndpointRouteBuilder MapOpsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/ops/build-failed", async (
            HttpContext http, IOptions<OpsOptions> options, BuildFailureReporter reporter,
            ILogger<BuildFailureReporter> logger, CancellationToken ct) =>
        {
            string body;

            using (var reader = new StreamReader(http.Request.Body))
                body = await reader.ReadToEndAsync(ct);

            var signature = http.Request.Headers[OpsWebhookGate.GitHubHeader].ToString();
            if (signature.Length == 0) signature = http.Request.Headers[OpsWebhookGate.HeaderName].ToString();

            switch (OpsWebhookGate.Check(options.Value, signature, body))
            {
                case OpsWebhookAdmission.NotConfigured:
                    // Once per process: a pipeline retries a delivery it got no 2xx for.
                    if (Interlocked.Exchange(ref _unconfiguredReported, 1) == 0)
                        logger.LogWarning(
                            "A build-failed delivery arrived and Ops:WebhookSecret is not set; the "
                            + "route answers 404 until it is.");

                    return ApiResults.Problem(OpsWebhookGate.NotConfigured);

                case OpsWebhookAdmission.Refused:
                    logger.LogWarning("A build-failed delivery was refused: the signature was missing or wrong.");
                    return ApiResults.Problem(OpsWebhookGate.Refused);
            }

            JsonDocument delivery;

            try
            {
                delivery = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                return ApiResults.Problem(OpsWebhookGate.Malformed);
            }

            using (delivery)
            {
                var outcome = await reporter.Report(delivery.RootElement, ct);

                return outcome == BuildFailureOutcome.Malformed
                    ? ApiResults.Problem(OpsWebhookGate.Malformed)
                    : Results.Accepted(value: new OpsWebhookReceiptDto(outcome.ToString()));
            }
        })
            .WithTags("Admin")
            .WithFolioProblems(ownerOnly: false)
            .WithName("ReportBuildFailure")
            .Produces<OpsWebhookReceiptDto>(StatusCodes.Status202Accepted)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .WithSummary("A GitHub workflow_run delivery, or { workflow, runUrl }, signed with "
                         + "HMAC-SHA256 under Ops:WebhookSecret. A failed run raises BuildFailed "
                         + "for every portfolio owner; anything else is accepted and ignored.");

        return app;
    }
}
