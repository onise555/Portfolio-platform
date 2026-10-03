using System.Net.Http.Json;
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

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BotToken);
}

/// <summary>
/// Telegram delivery. SPEC 5 picks it over SMS because it is free, instant, and can carry the
/// approve/reject buttons that let feedback be moderated from a phone.
///
/// <para>The failure this is written around: a sender that swallows its own errors is worse than
/// no sender at all, because the outbox marks the message delivered and nobody ever learns the
/// notification did not arrive. So every failure path here returns a failed <see cref="Result"/>
/// and the handler above turns that into a retry.</para>
/// </summary>
public sealed class TelegramSender : INotificationSender, IOptionalSender
{
    private readonly HttpClient _http;
    private readonly IOptions<TelegramOptions> _options;
    private readonly ILogger<TelegramSender> _logger;

    public TelegramSender(
        HttpClient http, IOptions<TelegramOptions> options, ILogger<TelegramSender> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public Channel Channel => Channel.Telegram;

    public bool IsConfigured => _options.Value.IsConfigured;

    public async Task<Result> Send(string address, string subject, string body, CancellationToken ct)
    {
        var options = _options.Value;

        if (!options.IsConfigured)
        {
            // Not an exception: the owner has not finished setting this up, and retrying will
            // not change that. Logged once at warning so it is visible without being noise.
            _logger.LogWarning("Telegram is not configured; {Subject} was not sent.", subject);
            return Result.Fail(new Error("telegram.not_configured", "No Telegram bot token is set."));
        }

        if (string.IsNullOrWhiteSpace(address))
            return Result.Fail(new Error("telegram.no_chat", "No Telegram chat id for this portfolio."));

        var url = $"{options.ApiBase.TrimEnd('/')}/bot{options.BotToken}/sendMessage";

        try
        {
            var response = await _http.PostAsJsonAsync(url, new
            {
                chat_id = address,
                text = string.IsNullOrWhiteSpace(subject) ? body : $"*{subject}*\n\n{body}",
                parse_mode = "Markdown",
            }, ct);

            if (!response.IsSuccessStatusCode)
                return Result.Fail(new Error("telegram.send_failed",
                    $"Telegram answered {(int)response.StatusCode}."));

            return Result.Ok();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Returned rather than thrown, so the outbox decides whether to retry - which is
            // the component that knows how many times it has already tried.
            _logger.LogWarning(ex, "Telegram send failed for {Subject}.", subject);
            return Result.Fail(new Error("telegram.unreachable", "Telegram could not be reached."));
        }
    }
}
