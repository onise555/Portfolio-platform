using Folio.Domain.Common;
using Folio.Infrastructure.Notifications;

namespace Folio.Guardrails;

/// <summary>
/// Telegram, reduced to a notebook: everything the application asks it to send, answer or edit
/// is written down and nothing leaves the machine.
///
/// <para>Registered in place of the real client, so the webhook section drives the real sender,
/// the real processor and the real use cases, and the only thing stubbed is the wire. Reports
/// itself configured, which is what lets the Telegram channel route at all - the real client
/// says no without a bot token, and this suite has none.</para>
/// </summary>
public sealed class RecordingTelegramClient : ITelegramClient
{
    private readonly object _gate = new();

    public List<(string ChatId, string Html, TelegramReplyMarkup? Markup)> Sent { get; } = new();

    public List<(string CallbackId, string? Text)> Answered { get; } = new();

    public List<(string ChatId, long MessageId, string Html)> Edited { get; } = new();

    /// <summary>Every setWebhook, in order; getWebhookInfo answers the last one.</summary>
    public List<(string Url, string Secret)> Webhooks { get; } = new();

    /// <summary>The name getMe answers, which the t.me link names.</summary>
    public const string Username = "folio_guardrails_bot";

    public bool IsConfigured => true;

    public Task<Result> SendMessage(string chatId, string html, TelegramReplyMarkup? markup, CancellationToken ct)
    {
        lock (_gate) Sent.Add((chatId, html, markup));
        return Task.FromResult(Result.Ok());
    }

    public Task<Result> AnswerCallbackQuery(string callbackQueryId, string? text, CancellationToken ct)
    {
        lock (_gate) Answered.Add((callbackQueryId, text));
        return Task.FromResult(Result.Ok());
    }

    public Task<Result> EditMessageText(string chatId, long messageId, string html, CancellationToken ct)
    {
        lock (_gate) Edited.Add((chatId, messageId, html));
        return Task.FromResult(Result.Ok());
    }

    public Task<Result<string>> GetMe(CancellationToken ct) => Task.FromResult(Result<string>.Ok(Username));

    public Task<Result> SetWebhook(string url, string secretToken, CancellationToken ct)
    {
        lock (_gate) Webhooks.Add((url, secretToken));
        return Task.FromResult(Result.Ok());
    }

    public Task<Result<TelegramWebhookInfo>> GetWebhookInfo(CancellationToken ct)
    {
        lock (_gate)
            return Task.FromResult(Result<TelegramWebhookInfo>.Ok(
                new TelegramWebhookInfo(Webhooks.Count == 0 ? null : Webhooks[^1].Url, 0, null, null)));
    }
}
