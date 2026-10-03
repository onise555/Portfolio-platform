using System.Net;
using System.Net.Mail;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// A sender that can be switched off by configuration, and says so.
///
/// <para>ADR-25 has every integration disable itself when its section is absent, and the email
/// sender does that by answering success - a notification routed to unconfigured SMTP is not a
/// failure the outbox should retry. That answer is right for a routed channel and wrong for a
/// fallback: when Telegram is down and the message is handed to email instead, "sent" has to
/// mean somebody will read it. This is how the handler tells the two apart without asking the
/// options of a sender it is not supposed to know the type of.</para>
/// </summary>
public interface IOptionalSender
{
    bool IsConfigured { get; }
}

public sealed class EmailOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// SPEC 20 sends from a subdomain - <c>mail.{domain}</c> - so that a reputation problem with
    /// transactional mail cannot take the main domain down with it.
    /// </summary>
    public string From { get; set; } = string.Empty;

    public string FromName { get; set; } = "Folio";
    public bool UseStartTls { get; set; } = true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
}

/// <summary>
/// Email, over SMTP, and refusing to write to an address the suppression list already knows about.
///
/// <para>The suppression check is the part that matters. SPEC 20 opens with "<c>send_cv</c> is
/// dead if the mail lands in spam", and mailbox providers score a sender on exactly this: writing
/// again to an address that already hard-bounced makes every later message less likely to
/// arrive, including the ones somebody asked for.</para>
/// </summary>
public sealed class EmailSender : INotificationSender, IOptionalSender
{
    private readonly FolioDbContext _db;
    private readonly IOptions<EmailOptions> _options;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(
        FolioDbContext db, IOptions<EmailOptions> options,
        IDateTimeProvider clock, ILogger<EmailSender> logger)
    {
        _db = db;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    public Channel Channel => Channel.Email;

    public bool IsConfigured => _options.Value.IsConfigured;

    public async Task<Result> Send(string address, string subject, string body, CancellationToken ct)
    {
        var options = _options.Value;

        // Not a failure the outbox should retry, for the same reason a suppressed address is not:
        // nothing that happens between attempts will set an SMTP host. It refused, the refusal was
        // thrown, and every notification on a deployment whose Email:* settings were not filled in
        // yet retried five times and parked - permanently, because parking is terminal, so
        // configuring SMTP afterwards did not release a single one of them.
        if (!options.IsConfigured)
        {
            _logger.LogWarning("Email is not configured; {Subject} was not sent.", subject);
            return Result.Ok();
        }

        if (string.IsNullOrWhiteSpace(address))
            return Result.Fail(new Error("email.no_address", "No email address to send to."));

        var normalised = address.Trim().ToLowerInvariant();

        var suppression = await _db.EmailSuppressions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Address == normalised, ct);

        // Not a failure the outbox should retry: the address is suppressed on purpose, and
        // retrying would be the exact behaviour the list exists to stop.
        if (suppression is not null && suppression.IsActive(_clock))
        {
            _logger.LogInformation(
                "{Address} is suppressed ({Reason}); {Subject} was not sent.",
                normalised, suppression.Reason, subject);

            return Result.Ok();
        }

        try
        {
            using var client = new SmtpClient(options.Host, options.Port)
            {
                EnableSsl = options.UseStartTls,
                Credentials = string.IsNullOrWhiteSpace(options.User)
                    ? null
                    : new NetworkCredential(options.User, options.Password),
            };

            using var message = new MailMessage
            {
                From = new MailAddress(options.From, options.FromName),
                Subject = subject,
                Body = body,
                IsBodyHtml = false,
            };

            message.To.Add(normalised);

            await client.SendMailAsync(message, ct);
            return Result.Ok();
        }
        catch (SmtpException ex)
        {
            // A permanent rejection is recorded rather than retried: the address is gone, and
            // five more attempts would be five more marks against the sending reputation.
            if (ex.StatusCode is SmtpStatusCode.MailboxNameNotAllowed
                or SmtpStatusCode.MailboxUnavailable)
            {
                await Suppress(normalised, SuppressionReason.HardBounce, ex.Message, ct);
                return Result.Ok();
            }

            _logger.LogWarning(ex, "SMTP send failed for {Subject}.", subject);
            return Result.Fail(new Error("email.send_failed", "The mail server refused the message."));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            _logger.LogWarning(ex, "SMTP send failed for {Subject}.", subject);
            return Result.Fail(new Error("email.unreachable", "The mail server could not be reached."));
        }
    }

    private async Task Suppress(string address, SuppressionReason reason, string? detail, CancellationToken ct)
    {
        var existing = await _db.EmailSuppressions.FirstOrDefaultAsync(s => s.Address == address, ct);

        if (existing is not null)
        {
            existing.Escalate(reason, detail, _clock);
        }
        else
        {
            var created = EmailSuppression.Create(address, reason, detail, _clock);
            if (created.IsSuccess) _db.EmailSuppressions.Add(created.Value);
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed class SmsOptions
{
    /// <summary>Twilio, as SPEC 5 names it - kept as the fallback behind the same interface.</summary>
    public string AccountSid { get; set; } = string.Empty;

    public string AuthToken { get; set; } = string.Empty;
    public string FromNumber { get; set; } = string.Empty;
    public string ApiBase { get; set; } = "https://api.twilio.com";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AccountSid) && !string.IsNullOrWhiteSpace(FromNumber);
}

/// <summary>
/// SMS, as the fallback SPEC 5 keeps behind the same interface as Telegram.
///
/// <para>Deliberately terse: an SMS is charged per segment and read on a lock screen, so the body
/// is truncated to one message rather than split into four that arrive out of order.</para>
/// </summary>
public sealed class SmsSender : INotificationSender, IOptionalSender
{
    private const int SingleMessageLength = 160;

    private readonly HttpClient _http;
    private readonly IOptions<SmsOptions> _options;
    private readonly ILogger<SmsSender> _logger;

    public SmsSender(HttpClient http, IOptions<SmsOptions> options, ILogger<SmsSender> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public Channel Channel => Channel.Sms;

    public bool IsConfigured => _options.Value.IsConfigured;

    public async Task<Result> Send(string address, string subject, string body, CancellationToken ct)
    {
        var options = _options.Value;

        if (!options.IsConfigured)
        {
            _logger.LogWarning("SMS is not configured; {Subject} was not sent.", subject);
            return Result.Fail(new Error("sms.not_configured", "No SMS account is set."));
        }

        if (string.IsNullOrWhiteSpace(address))
            return Result.Fail(new Error("sms.no_number", "No phone number to send to."));

        var text = string.IsNullOrWhiteSpace(subject) ? body : $"{subject}: {body}";
        if (text.Length > SingleMessageLength) text = text[..(SingleMessageLength - 1)] + "…";

        var url = $"{options.ApiBase.TrimEnd('/')}/2010-04-01/Accounts/{options.AccountSid}/Messages.json";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["To"] = address,
                    ["From"] = options.FromNumber,
                    ["Body"] = text,
                }),
            };

            var basic = Convert.ToBase64String(
                System.Text.Encoding.ASCII.GetBytes($"{options.AccountSid}:{options.AuthToken}"));

            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", basic);

            var response = await _http.SendAsync(request, ct);

            return response.IsSuccessStatusCode
                ? Result.Ok()
                : Result.Fail(new Error("sms.send_failed", $"The SMS gateway answered {(int)response.StatusCode}."));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "SMS send failed for {Subject}.", subject);
            return Result.Fail(new Error("sms.unreachable", "The SMS gateway could not be reached."));
        }
    }
}

public sealed class WebPushOptions
{
    /// <summary>
    /// The VAPID key pair that identifies this application to a push service. Without it a push
    /// service refuses the request outright, which is why every send checks first.
    /// </summary>
    public string PublicKey { get; set; } = string.Empty;

    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>A contact the push service can use if this application starts misbehaving.</summary>
    public string Subject { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);
}

/// <summary>
/// Web push, the last of SPEC 5's four channels.
///
/// <para>The address here is the browser's push subscription endpoint. This sender posts to it
/// and reports what happened; it does not encrypt a payload, which means the notification arrives
/// as a wake-up rather than as content. That is a deliberate limit and it is stated rather than
/// hidden: a half-implemented encryption would be worse than none, and a wake-up that makes the
/// owner open the admin is enough for every kind SPEC 5 lists.</para>
///
/// <para>A push service answering 404 or 410 means the subscription is dead - the browser was
/// uninstalled or the permission revoked - and that is reported as success, because retrying a
/// subscription that no longer exists can never work.</para>
/// </summary>
public sealed class WebPushSender : INotificationSender, IOptionalSender
{
    private readonly HttpClient _http;
    private readonly IOptions<WebPushOptions> _options;
    private readonly ILogger<WebPushSender> _logger;

    public WebPushSender(HttpClient http, IOptions<WebPushOptions> options, ILogger<WebPushSender> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public Channel Channel => Channel.WebPush;

    public bool IsConfigured => _options.Value.IsConfigured;

    public async Task<Result> Send(string address, string subject, string body, CancellationToken ct)
    {
        var options = _options.Value;

        if (!options.IsConfigured)
        {
            _logger.LogWarning("Web push is not configured; {Subject} was not sent.", subject);
            return Result.Fail(new Error("webpush.not_configured", "No VAPID key pair is set."));
        }

        if (string.IsNullOrWhiteSpace(address))
            return Result.Fail(new Error("webpush.no_subscription", "No push subscription to send to."));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, address);
            request.Headers.TryAddWithoutValidation("TTL", "3600");
            request.Headers.TryAddWithoutValidation("Urgency", "normal");

            var response = await _http.SendAsync(request, ct);

            // The subscription is gone. Reported as success because no number of retries brings
            // back a browser that was uninstalled.
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                _logger.LogInformation("Push subscription is gone; {Subject} was dropped.", subject);
                return Result.Ok();
            }

            return response.IsSuccessStatusCode
                ? Result.Ok()
                : Result.Fail(new Error("webpush.send_failed",
                    $"The push service answered {(int)response.StatusCode}."));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Web push failed for {Subject}.", subject);
            return Result.Fail(new Error("webpush.unreachable", "The push service could not be reached."));
        }
    }
}
