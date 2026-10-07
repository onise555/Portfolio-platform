namespace Folio.Application.Contracts;

/// <summary>
/// A one-time address that connects a Telegram chat to a portfolio: the owner opens it on the
/// phone, presses Start, and the bot's webhook receives <c>/start</c> with the code and links the
/// chat that pressed it. Nobody copies a chat id from anywhere. Single use and short-lived.
/// </summary>
public sealed record TelegramLinkDto(string Url, string Bot, DateTimeOffset ExpiresAt);

/// <summary>
/// Where Telegram delivers updates, as Telegram itself reports it, beside where it should.
///
/// <para><c>ExpectedUrl</c> is this site's webhook on its canonical host - null when no canonical
/// host is set, because Telegram delivers only to a public https address and guessing one is how
/// a webhook ends up pointed at localhost. <c>SecretSet</c> says whether Telegram:WebhookSecret is
/// configured; the secret itself never leaves the server.</para>
/// </summary>
public sealed record TelegramWebhookDto(
    string? ExpectedUrl, string? RegisteredUrl, bool SecretSet,
    int PendingUpdates, string? LastError, DateTimeOffset? LastErrorAt);

/// <summary>One delivery channel, and whether this server holds what it needs to send on it.</summary>
public sealed record ChannelStatusDto(string Channel, bool Configured);

/// <summary>
/// What the server can do, and nothing it knows: each channel configured or not, whether the two
/// webhooks the browser never calls have their secrets, and the web push key a browser subscribes
/// with - which is public by design. No token, password or secret is in here.
/// </summary>
public sealed record IntegrationsDto(
    IReadOnlyList<ChannelStatusDto> Channels,
    bool TelegramWebhookSecretSet,
    bool OpsWebhookSecretSet,
    string? WebPushPublicKey);

/// <summary>The VAPID public key (RFC 8292), base64url, which a browser's PushManager subscribes with.</summary>
public sealed record PushKeyDto(string PublicKey);

/// <summary>A test sent through one channel: which, and to how many addresses (one, or every subscribed browser).</summary>
public sealed record TestNotificationDto(string Channel, int Delivered);
