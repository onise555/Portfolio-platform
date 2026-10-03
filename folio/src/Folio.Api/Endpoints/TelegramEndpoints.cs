using System.Text.Json;
using Folio.Api.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Infrastructure.Notifications;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Folio.Api.Endpoints;

/// <summary>
/// Where Telegram delivers what the owner pressed.
///
/// <para>Anonymous by necessity - Telegram holds no session here - and guarded by the one thing
/// that makes it Telegram: the secret token handed to <c>setWebhook</c>, which comes back in a
/// header on every update. A wrong or missing token is refused with 401; no token configured at
/// all means the route is not open, and it answers 404 so a stranger cannot tell it from a route
/// that does not exist. Both decisions are made by <see cref="TelegramWebhookGate"/>, which is
/// pure and proved on its own.</para>
///
/// <para>The body is read as a JSON document rather than bound to a record. The API refuses an
/// unknown member on every request body it binds, which is right for its own contract and wrong
/// for a document Telegram writes and extends with every Bot API release.</para>
/// </summary>
public static class TelegramEndpoints
{
    private static int _unconfiguredReported;

    public static IEndpointRouteBuilder MapTelegramEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/telegram/webhook", async (
            HttpContext http, IOptions<TelegramOptions> options, TelegramWebhookProcessor processor,
            ILogger<TelegramWebhookProcessor> logger, CancellationToken ct) =>
        {
            var presented = http.Request.Headers[TelegramWebhookGate.HeaderName].ToString();

            switch (TelegramWebhookGate.Check(options.Value, presented))
            {
                case TelegramWebhookAdmission.NotConfigured:
                    // Once per process, not once per update: Telegram retries an update it did
                    // not get a 200 for, and a log that repeats one sentence every few seconds
                    // is a log nobody reads.
                    if (Interlocked.Exchange(ref _unconfiguredReported, 1) == 0)
                        logger.LogWarning(
                            "A Telegram update arrived and Telegram:WebhookSecret is not set; the "
                            + "webhook answers 404 until it is.");

                    return ApiResults.Problem(TelegramWebhookGate.NotConfigured);

                case TelegramWebhookAdmission.Refused:
                    logger.LogWarning("A Telegram update was refused: the secret token was missing or wrong.");
                    return ApiResults.Problem(TelegramWebhookGate.Refused);
            }

            JsonDocument update;

            try
            {
                update = await JsonDocument.ParseAsync(http.Request.Body, cancellationToken: ct);
            }
            catch (JsonException)
            {
                return ApiResults.Problem(new Error("telegram.update_malformed", "The update is not JSON."));
            }

            using (update)
            {
                var outcome = await processor.Handle(update.RootElement, ct);
                return Results.Ok(new TelegramWebhookReceiptDto(outcome.ToString()));
            }
        })
            .WithTags("Notifications")
            .WithFolioProblems(ownerOnly: false)
            .WithName("TelegramWebhook")
            .Produces<TelegramWebhookReceiptDto>(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .WithSummary("Telegram's updates: a pressed [Approve] [Reject] [Reply] runs the same "
                         + "use case the admin runs, as the owner. Only the connected chat is "
                         + "honoured; everything else is ignored with 200.");

        return app;
    }
}
