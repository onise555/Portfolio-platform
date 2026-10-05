using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Notifications;

namespace Folio.Api.Endpoints;

/// <summary>
/// The setup around the notification channels, which the admin needs and the channels themselves
/// do not: what the server is configured for, Telegram's webhook, connecting a chat by link
/// rather than by a pasted id, and the key a browser subscribes to web push with.
///
/// <para>None of them hands out a secret. The integrations read says whether each one is set; the
/// webhook read says where Telegram delivers and whether it has had trouble; the push key is the
/// public half of a key pair, which is public by design.</para>
/// </summary>
public static class IntegrationEndpoints
{
    public static IEndpointRouteBuilder MapIntegrationEndpoints(this IEndpointRouteBuilder app)
    {
        var integrations = app.MapGroup("/api/v1/integrations").WithTags("Notifications").WithFolioProblems();

        integrations.MapGet("/", (ICurrentUser user,
                IQueryHandler<GetIntegrationsQuery, IntegrationsDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetIntegrationsQuery(actor), ct)))
            .WithName("GetIntegrations")
            .Produces<IntegrationsDto>(StatusCodes.Status200OK)
            .WithSummary("Which channels this server can send on, whether the two webhooks have their "
                         + "secrets, and the web push public key. Never a secret.");

        integrations.MapGet("/telegram/webhook", (ICurrentUser user,
                IQueryHandler<GetTelegramWebhookQuery, TelegramWebhookDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetTelegramWebhookQuery(actor), ct)))
            .WithName("GetTelegramWebhook")
            .Produces<TelegramWebhookDto>(StatusCodes.Status200OK)
            .WithSummary("Telegram's getWebhookInfo beside the address it should have. Administrators only: "
                         + "the bot is the instance's.");

        integrations.MapPut("/telegram/webhook", (ICurrentUser user,
                ICommandHandler<RegisterTelegramWebhookCommand, TelegramWebhookDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new RegisterTelegramWebhookCommand(actor), ct)))
            .WithName("RegisterTelegramWebhook")
            .Produces<TelegramWebhookDto>(StatusCodes.Status200OK)
            .WithSummary("setWebhook to https://{canonical host}/api/v1/telegram/webhook with Telegram:WebhookSecret, "
                         + "then getWebhookInfo. Needs the canonical host set under the site settings.");

        app.MapPost("/api/v1/portfolios/{portfolioId:guid}/notifications/telegram/link", (Guid portfolioId,
                ICurrentUser user, ICommandHandler<StartTelegramLinkCommand, TelegramLinkDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new StartTelegramLinkCommand(actor, portfolioId), ct)))
            .WithTags("Notifications")
            .WithFolioProblems()
            .WithName("StartTelegramLink")
            .Produces<TelegramLinkDto>(StatusCodes.Status200OK)
            .WithSummary("A t.me link with a one-time code, good for ten minutes. Starting the bot from it "
                         + "connects that chat; poll the notification settings to see it arrive.");

        // Public: a browser needs the key before it can subscribe, and it is the public half of a
        // pair. Cached like the other public reads; it changes when the deployment does.
        app.MapGet("/api/v1/public/push/key", async (HttpContext http,
                IQueryHandler<GetPushKeyQuery, PushKeyDto> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetPushKeyQuery(), ct)))
            .WithTags("Notifications")
            .WithFolioProblems(ownerOnly: false)
            .WithName("GetPushKey")
            .Produces<PushKeyDto>(StatusCodes.Status200OK)
            .WithSummary("The VAPID public key (RFC 8292), base64url, for PushManager.subscribe. "
                         + "404 webpush.key_not_found when no key pair is configured.");

        return app;
    }
}
