using System.Security.Cryptography;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Passkeys;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// The Telegram bot's setup: its name, and the webhook that delivers what the owner presses.
///
/// <para>The webhook address is this site's canonical host - the same host the password-reset
/// link is written against, read from the same settings row - and nothing else. Telegram delivers
/// only to a public https address; a request's own host is localhost in development and a proxy's
/// in production, and registering either is how a bot goes deaf without anybody noticing.</para>
/// </summary>
public sealed class TelegramBot : ITelegramBot
{
    public const string WebhookPath = "/api/v1/telegram/webhook";

    private readonly ITelegramClient _client;
    private readonly IOptions<TelegramOptions> _options;
    private readonly FolioDbContext _db;

    public TelegramBot(ITelegramClient client, IOptions<TelegramOptions> options, FolioDbContext db)
    {
        _client = client;
        _options = options;
        _db = db;
    }

    public bool IsConfigured => _client.IsConfigured;

    public bool AcceptsWebhooks => _options.Value.AcceptsWebhooks;

    public Task<Result<string>> Username(CancellationToken ct) => _client.GetMe(ct);

    public async Task<Result<TelegramWebhookDto>> Webhook(CancellationToken ct)
    {
        var expected = await ExpectedUrl(ct);
        var info = await _client.GetWebhookInfo(ct);
        if (info.IsFailure) return Result<TelegramWebhookDto>.Fail(info.Error);

        return Result<TelegramWebhookDto>.Ok(new TelegramWebhookDto(
            expected, info.Value.Url, AcceptsWebhooks,
            info.Value.PendingUpdateCount, info.Value.LastErrorMessage, info.Value.LastErrorDate));
    }

    public async Task<Result<TelegramWebhookDto>> RegisterWebhook(CancellationToken ct)
    {
        var expected = await ExpectedUrl(ct);
        if (expected is null)
            return Result<TelegramWebhookDto>.Fail(new Error("telegram.webhook_host",
                "Telegram delivers only to a public https address; set the canonical host under Site & SEO first."));

        var set = await _client.SetWebhook(expected, _options.Value.WebhookSecret, ct);
        if (set.IsFailure) return Result<TelegramWebhookDto>.Fail(set.Error);

        return await Webhook(ct);
    }

    private async Task<string?> ExpectedUrl(CancellationToken ct)
    {
        // One site per deployment in practice; the first that names a host, in a stable order.
        var host = await _db.SiteSettings.AsNoTracking()
            .Where(s => s.CanonicalHost != null)
            .OrderBy(s => s.Id)
            .Select(s => s.CanonicalHost)
            .FirstOrDefaultAsync(ct);

        return string.IsNullOrWhiteSpace(host) ? null : $"https://{host.Trim().TrimEnd('/')}{WebhookPath}";
    }
}

/// <summary>
/// One-time link codes, kept in the short-lived challenge table the passkey ceremonies use.
///
/// <para>The same shape of thing: a value issued to a signed-in person, answered once from
/// somewhere else, swept by expiry. The purpose column keeps the two ceremonies apart - a passkey
/// handle presented as a link code finds nothing, and is not consumed by trying - so one table
/// serves both rather than a second table with the same five columns.</para>
///
/// <para>The code is the row's handle in hex: sixteen random bytes, which fits a t.me start
/// parameter (64 characters of [A-Za-z0-9_-]) with room to spare and cannot be guessed in ten
/// minutes. The purpose is checked before anything is deleted.</para>
/// </summary>
public sealed class TelegramLinkCodes : ITelegramLinkCodes
{
    public const string Purpose = "telegram-link";

    private readonly FolioDbContext _db;
    private readonly IDateTimeProvider _clock;

    public TelegramLinkCodes(FolioDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<string> Issue(Guid ownerId, Guid portfolioId, DateTimeOffset expiresAt, CancellationToken ct)
    {
        var handle = new Guid(RandomNumberGenerator.GetBytes(16));
        var payload = JsonSerializer.Serialize(new LinkPayload(portfolioId));

        _db.WebAuthnChallenges.Add(new WebAuthnChallenge(handle, ownerId, Purpose, payload, expiresAt));
        await _db.SaveChangesAsync(ct);

        return handle.ToString("N");
    }

    public async Task<TelegramLinkClaim?> Redeem(string code, CancellationToken ct)
    {
        if (!Guid.TryParseExact(code, "N", out var handle)) return null;

        var row = await _db.WebAuthnChallenges
            .FirstOrDefaultAsync(c => c.Handle == handle && c.Purpose == Purpose, ct);
        if (row is null || row.UserId is not { } owner) return null;

        // Spent whatever happens next, expired or not: a code is tried once.
        _db.WebAuthnChallenges.Remove(row);
        await _db.SaveChangesAsync(ct);

        LinkPayload? payload;
        try { payload = JsonSerializer.Deserialize<LinkPayload>(row.OptionsJson); }
        catch (JsonException) { return null; }
        if (payload is null) return null;

        return new TelegramLinkClaim(owner, payload.PortfolioId, row.ExpiresAt <= _clock.UtcNow);
    }

    private sealed record LinkPayload(Guid PortfolioId);
}

/// <summary>
/// What the server is configured for, read from the senders and the options it already has. The
/// one value it hands out is the VAPID public key, which is public by design: a browser cannot
/// subscribe without it.
/// </summary>
public sealed class IntegrationStatus : IIntegrationStatus
{
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly IOptions<TelegramOptions> _telegram;
    private readonly IOptions<OpsOptions> _ops;
    private readonly IOptions<WebPushOptions> _push;

    public IntegrationStatus(
        IEnumerable<INotificationSender> senders, IOptions<TelegramOptions> telegram,
        IOptions<OpsOptions> ops, IOptions<WebPushOptions> push)
    {
        _senders = senders;
        _telegram = telegram;
        _ops = ops;
        _push = push;
    }

    public IntegrationsDto Read()
    {
        var senders = _senders.ToList();

        var channels = Enum.GetValues<Channel>()
            .Select(c => new ChannelStatusDto(c.ToString(), senders.Any(s => s.Channel == c
                && (s is not IOptionalSender optional || optional.IsConfigured))))
            .ToList();

        var push = _push.Value;

        return new IntegrationsDto(
            channels,
            _telegram.Value.AcceptsWebhooks,
            _ops.Value.AcceptsWebhooks,
            push.IsConfigured ? push.PublicKey.Trim() : null);
    }
}
