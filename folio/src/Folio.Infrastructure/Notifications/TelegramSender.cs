using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Notifications;

public sealed class TelegramOptions
{
    /// <summary>
    /// The bot token from BotFather. Empty until somebody sets it, and every send checks rather
    /// than assumes - an unconfigured integration should say so once, not fail five times and park.
    /// </summary>
    public string BotToken { get; set; } = string.Empty;

    public string ApiBase { get; set; } = "https://api.telegram.org";

    /// <summary>
    /// The secret handed to <c>setWebhook</c> as <c>secret_token</c>, which Telegram then echoes in
    /// <c>X-Telegram-Bot-Api-Secret-Token</c> on every update. It is the only thing that tells an
    /// update from Telegram apart from a POST by anybody who found the route; without it the
    /// route stays closed (ADR-25), because a webhook that accepts unsigned updates is a way for
    /// a stranger to approve feedback.
    /// </summary>
    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>
    /// The bot's @username, which a t.me link names. Optional: when it is empty the client asks
    /// Telegram (getMe), which knows; setting it saves that round trip.
    /// </summary>
    public string BotUsername { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BotToken);

    public bool AcceptsWebhooks => !string.IsNullOrWhiteSpace(WebhookSecret);
}

/// <summary>What getWebhookInfo answers: where updates go, how many wait, and the last thing that went wrong.</summary>
public sealed record TelegramWebhookInfo(string? Url, int PendingUpdateCount, string? LastErrorMessage, DateTimeOffset? LastErrorDate);

/// <summary>One button under a message. <see cref="CallbackData"/> comes back verbatim when it is pressed.</summary>
/// <summary>A button: it either answers back with <paramref name="CallbackData"/> or opens <paramref name="Url"/>.</summary>
public sealed record TelegramButton(string Text, string CallbackData, string? Url = null);

/// <summary>
/// What a message asks the reader to do next: buttons under it, or a reply to it.
///
/// <para>Two shapes rather than Telegram's full keyboard model, because these are the two SPEC 5
/// needs - approve, reject and reply under a feedback notice, and a forced reply to collect the
/// reply's text - and a type that models what nothing sends is a type nobody tests.</para>
/// </summary>
public sealed record TelegramReplyMarkup(
    IReadOnlyList<TelegramButton>? Buttons = null, bool ForceReply = false, string? Placeholder = null)
{
    public static TelegramReplyMarkup Inline(IEnumerable<TelegramButton> buttons) => new(buttons.ToList());

    public static TelegramReplyMarkup Reply(string placeholder) => new(null, true, placeholder);
}

/// <summary>
/// The Bot API calls this system makes, behind a port so a test can watch them.
///
/// <para>Separated from <see cref="TelegramSender"/> when the webhook arrived: the sender is one
/// channel out, and answering a button press or editing the message it was on are not
/// notifications. Both halves need the same token, the same base address and the same failure
/// shape, so there is one client and two callers. The three setup calls - who the bot is, and
/// where its webhook points - joined when the owner stopped copying chat ids by hand.</para>
/// </summary>
public interface ITelegramClient
{
    bool IsConfigured { get; }

    /// <summary><paramref name="html"/> is already escaped - see <see cref="TelegramText"/>.</summary>
    Task<Result> SendMessage(string chatId, string html, TelegramReplyMarkup? markup, CancellationToken ct);

    /// <summary>Dismisses the spinner on a pressed button, with a short toast when there is something to say.</summary>
    Task<Result> AnswerCallbackQuery(string callbackQueryId, string? text, CancellationToken ct);

    Task<Result> EditMessageText(string chatId, long messageId, string html, CancellationToken ct);

    /// <summary>getMe: the bot's @username.</summary>
    Task<Result<string>> GetMe(CancellationToken ct);

    /// <summary>setWebhook, with the secret Telegram will echo in every update's header.</summary>
    Task<Result> SetWebhook(string url, string secretToken, CancellationToken ct);

    /// <summary>getWebhookInfo: Telegram's own account of where updates go.</summary>
    Task<Result<TelegramWebhookInfo>> GetWebhookInfo(CancellationToken ct);
}

/// <summary>
/// Telegram's HTML flavour, which is the safe one.
///
/// <para>The sender used Markdown and wrapped the body in nothing, so a visitor whose feedback
/// contained an underscore or an asterisk produced a message Telegram refused as "can't parse
/// entities" - a 400 on the one channel chosen for being reliable, caused by punctuation. HTML has
/// three characters to escape and nothing else to get wrong.</para>
/// </summary>
public static class TelegramText
{
    public static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);

    /// <summary>
    /// The body without its closing "Label: https://..." line, and that line as a button - when the
    /// address is https on a host Telegram will open (not localhost, not an IP on the machine).
    /// </summary>
    public static (string Body, (string Label, string Url)? Open) SplitOpenLink(string body)
    {
        // Only a closing paragraph of one line: a sentence that ends in an address stays a sentence.
        var text = (body ?? string.Empty).TrimEnd();
        var cut = text.LastIndexOf("\n\n", StringComparison.Ordinal);
        if (cut < 0) return (body ?? string.Empty, null);
        var last = text[(cut + 2)..];
        var colon = last.IndexOf(": https://", StringComparison.Ordinal);
        if (colon <= 0 || colon > 48 || last.Contains('\n', StringComparison.Ordinal)) return (body ?? string.Empty, null);

        var url = last[(colon + 2)..].Trim();
        if (url.Contains(' ', StringComparison.Ordinal)
            || !Uri.TryCreate(url, UriKind.Absolute, out var u)
            || u.IsLoopback || u.HostNameType != UriHostNameType.Dns || !u.Host.Contains('.', StringComparison.Ordinal))
            return (body ?? string.Empty, null);

        return (text[..cut].TrimEnd(), (last[..colon].Trim(), url));
    }

    /// <summary>A bold subject over a plain body, or the body alone when there is no subject.</summary>
    public static string Compose(string subject, string body) =>
        string.IsNullOrWhiteSpace(subject) ? Escape(body) : $"<b>{Escape(subject)}</b>\n\n{Escape(body)}";
}

/// <summary>
/// The Bot API over a typed <see cref="HttpClient"/>, with the resilience pipeline every outbound
/// call here gets.
///
/// <para>The failure this is written around: a client that swallows its own errors is worse than
/// none at all, because the outbox marks the message delivered and nobody ever learns the
/// notification did not arrive. So every failure path returns a failed <see cref="Result"/> and
/// the caller decides whether that means a retry.</para>
/// </summary>
public sealed class TelegramClient : ITelegramClient
{
    // Omitted rather than null, so a message without buttons does not send `reply_markup: null`
    // and leave Telegram to decide what that means.
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;
    private readonly IOptions<TelegramOptions> _options;
    private readonly ILogger<TelegramClient> _logger;

    public TelegramClient(
        HttpClient http, IOptions<TelegramOptions> options, ILogger<TelegramClient> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public bool IsConfigured => _options.Value.IsConfigured;

    public Task<Result> SendMessage(
        string chatId, string html, TelegramReplyMarkup? markup, CancellationToken ct) =>
        Call("sendMessage", new
        {
            chat_id = chatId,
            text = html,
            parse_mode = "HTML",
            reply_markup = Markup(markup),
        }, ct);

    public Task<Result> AnswerCallbackQuery(string callbackQueryId, string? text, CancellationToken ct) =>
        Call("answerCallbackQuery", new { callback_query_id = callbackQueryId, text }, ct);

    public Task<Result> EditMessageText(string chatId, long messageId, string html, CancellationToken ct) =>
        Call("editMessageText", new
        {
            chat_id = chatId,
            message_id = messageId,
            text = html,
            parse_mode = "HTML",
        }, ct);

    public async Task<Result<string>> GetMe(CancellationToken ct)
    {
        var configured = _options.Value.BotUsername.Trim().TrimStart('@');
        if (configured.Length > 0) return Result<string>.Ok(configured);

        var answer = await Read("getMe", new { }, ct);
        if (answer.IsFailure) return Result<string>.Fail(answer.Error);

        return answer.Value.ValueKind == JsonValueKind.Object
               && answer.Value.TryGetProperty("username", out var name)
               && name.ValueKind == JsonValueKind.String && name.GetString() is { Length: > 0 } username
            ? Result<string>.Ok(username)
            : Result<string>.Fail(new Error("telegram.send_failed", "Telegram answered without the bot's username."));
    }

    /// <summary>What the processor reads, and nothing else: a message and a button press.</summary>
    private static readonly string[] AllowedUpdates = ["message", "callback_query"];

    public Task<Result> SetWebhook(string url, string secretToken, CancellationToken ct) =>
        Call("setWebhook", new
        {
            url,
            secret_token = secretToken,
            allowed_updates = AllowedUpdates,
        }, ct);

    public async Task<Result<TelegramWebhookInfo>> GetWebhookInfo(CancellationToken ct)
    {
        var answer = await Read("getWebhookInfo", new { }, ct);
        if (answer.IsFailure) return Result<TelegramWebhookInfo>.Fail(answer.Error);

        var info = answer.Value;
        if (info.ValueKind != JsonValueKind.Object)
            return Result<TelegramWebhookInfo>.Fail(new Error("telegram.send_failed", "Telegram answered without the webhook's details."));

        var url = info.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
        var pending = info.TryGetProperty("pending_update_count", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) ? n : 0;
        var error = info.TryGetProperty("last_error_message", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        DateTimeOffset? at = info.TryGetProperty("last_error_date", out var d) && d.ValueKind == JsonValueKind.Number && d.TryGetInt64(out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

        return Result<TelegramWebhookInfo>.Ok(new TelegramWebhookInfo(
            string.IsNullOrWhiteSpace(url) ? null : url, pending, error, at));
    }

    private static object? Markup(TelegramReplyMarkup? markup) => markup switch
    {
        null => null,
        { ForceReply: true } => new { force_reply = true, input_field_placeholder = markup.Placeholder },
        // The answers in one row, a link out on its own row under them: the two do different things.
        { Buttons: { Count: > 0 } buttons } => new
        {
            inline_keyboard = new[]
            {
                buttons.Where(b => b.Url is null).Select(b => (object)new { text = b.Text, callback_data = b.CallbackData }).ToArray(),
                buttons.Where(b => b.Url is not null).Select(b => (object)new { text = b.Text, url = b.Url }).ToArray(),
            }.Where(row => row.Length > 0).ToArray(),
        },
        _ => null,
    };

    private async Task<Result> Call(string method, object payload, CancellationToken ct)
    {
        var answered = await Read(method, payload, ct);
        return answered.IsFailure ? Result.Fail(answered.Error) : Result.Ok();
    }

    /// <summary>One call, and the <c>result</c> member of what Telegram answered.</summary>
    private async Task<Result<JsonElement>> Read(string method, object payload, CancellationToken ct)
    {
        var options = _options.Value;

        if (!options.IsConfigured)
        {
            // Not an exception: the owner has not finished setting this up, and retrying will
            // not change that. Logged at warning so it is visible without being noise.
            _logger.LogWarning("Telegram is not configured; {Method} was not called.", method);
            return Result<JsonElement>.Fail(new Error("telegram.not_configured", "No Telegram bot token is set."));
        }

        var url = $"{options.ApiBase.TrimEnd('/')}/bot{options.BotToken}/{method}";

        try
        {
            var response = await _http.PostAsJsonAsync(url, payload, Json, ct);

            if (!response.IsSuccessStatusCode)
                return Result<JsonElement>.Fail(new Error("telegram.send_failed",
                    $"Telegram answered {(int)response.StatusCode}."));

            // A body is not required of a send - the status says it went - and an empty or
            // unreadable one reads as no result rather than as a failure.
            var text = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(text)) return Result<JsonElement>.Ok(default);

            try
            {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.TryGetProperty("result", out var result)
                    ? Result<JsonElement>.Ok(result.Clone())
                    : Result<JsonElement>.Ok(default);
            }
            catch (JsonException)
            {
                return Result<JsonElement>.Ok(default);
            }
        }
        // Polly's own refusals too (ExecutionRejectedException: the circuit open after repeated
        // failures, the timeout): the request never went, which is "unreachable" all the same.
        // Missed here, an open circuit made the admin's webhook status answer 500 (API sweep).
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException)
        {
            // Returned rather than thrown, so the outbox decides whether to retry - which is
            // the component that knows how many times it has already tried.
            _logger.LogWarning(ex, "Telegram {Method} failed.", method);
            return Result<JsonElement>.Fail(new Error("telegram.unreachable", "Telegram could not be reached."));
        }
    }
}

/// <summary>
/// Telegram delivery. SPEC 5 picks it over SMS because it is free, instant, and can carry the
/// approve/reject buttons that let feedback be moderated from a phone - which it now does: a
/// notice that names actions goes out with a button per action, and the webhook answers them.
/// </summary>
public sealed class TelegramSender : IActionableNotificationSender, IOptionalSender
{
    private readonly ITelegramClient _client;
    private readonly ILogger<TelegramSender> _logger;

    public TelegramSender(ITelegramClient client, ILogger<TelegramSender> logger)
    {
        _client = client;
        _logger = logger;
    }

    public Channel Channel => Channel.Telegram;

    public bool IsConfigured => _client.IsConfigured;

    public Task<Result> Send(string address, string subject, string body, CancellationToken ct) =>
        Send(address, subject, body, Array.Empty<NotificationAction>(), ct);

    public Task<Result> Send(
        string address, string subject, string body,
        IReadOnlyList<NotificationAction> actions, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            _logger.LogWarning("Telegram is not configured; {Subject} was not sent.", subject);
            return Task.FromResult(Result.Fail(
                new Error("telegram.not_configured", "No Telegram bot token is set.")));
        }

        if (string.IsNullOrWhiteSpace(address))
            return Task.FromResult(Result.Fail(
                new Error("telegram.no_chat", "No Telegram chat id for this portfolio.")));

        // A closing "Label: https://..." line is where to act on the notice: a button under it
        // rather than an address in it. Telegram refuses a button to a local address, so one that
        // is not https on a public host stays in the text, where it is still a working link.
        var (text, open) = TelegramText.SplitOpenLink(body);
        var buttons = actions.Select(a => new TelegramButton(a.Label, a.Data)).ToList();
        if (open is { } o) buttons.Add(new TelegramButton(o.Label, string.Empty, o.Url));

        var markup = buttons.Count == 0 ? null : TelegramReplyMarkup.Inline(buttons);

        return _client.SendMessage(address, TelegramText.Compose(subject, text), markup, ct);
    }
}
