using System.Net;
using System.Net.Mail;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Notifications;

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

            // Two versions of one message: the plain text every handler wrote, and the same words
            // laid out as the site's own page (MailLayout). A client shows the one it can; neither
            // says anything the other does not.
            using var message = new MailMessage
            {
                From = new MailAddress(options.From, options.FromName),
                Subject = subject,
                SubjectEncoding = System.Text.Encoding.UTF8,
                Body = body,
                BodyEncoding = System.Text.Encoding.UTF8,
                IsBodyHtml = false,
            };

            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                MailLayout.Html(subject, body, options.FromName, normalised),
                System.Text.Encoding.UTF8, System.Net.Mime.MediaTypeNames.Text.Html));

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
/// is cut to one message - two only when the link would leave no room for the words
/// (<see cref="SmsText"/>) - rather than split into four that arrive out of order.</para>
/// </summary>
public sealed class SmsSender : INotificationSender, IOptionalSender
{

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

        var text = SmsText.Compose(subject, body);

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
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException)
        {
            _logger.LogWarning(ex, "SMS send failed for {Subject}.", subject);
            return Result.Fail(new Error("sms.unreachable", "The SMS gateway could not be reached."));
        }
    }
}

public sealed class WebPushOptions
{
    /// <summary>
    /// The VAPID key pair that identifies this application to a push service (RFC 8292): the
    /// public key a browser subscribes with, base64url (a 65-byte uncompressed P-256 point), and
    /// the private scalar that signs every request, base64url (32 bytes). Without them a push
    /// service refuses the request outright, which is why every send checks first.
    /// <c>node folio/scripts/vapid-keys.mjs</c> prints a fresh pair.
    /// </summary>
    public string PublicKey { get; set; } = string.Empty;

    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>
    /// A contact the push service can use if this application starts misbehaving - a mailto: or an
    /// https: address. Sent as the token's subject; left out when empty.
    /// </summary>
    public string Subject { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);
}

/// <summary>
/// Web push, the last of SPEC 5's four channels: signed (RFC 8292) and encrypted (RFC 8291).
///
/// <para>The address is the browser's push endpoint. The subscription's two keys never leave the
/// server, so they are looked up here by that endpoint; the notice is sealed to them and the
/// request signed with the VAPID key, which is what a push service requires before it will carry
/// a payload at all. The service worker then shows the subject and the body, and opens the admin
/// when the notification is clicked.</para>
///
/// <para>Earlier this posted an empty, unsigned request and said so: a wake-up with no content.
/// The push services refuse that from an application that subscribed with a VAPID key, so in
/// practice nothing arrived. Now a notice arrives as itself.</para>
///
/// <para>A push service answering 404 or 410 means the subscription is dead - the browser was
/// uninstalled or the permission revoked - and that is reported as success, because retrying a
/// subscription that no longer exists can never work. A subscription the settings no longer hold
/// is the same case, seen from this side.</para>
/// </summary>
public sealed class WebPushSender : INotificationSender, IOptionalSender
{
    /// <summary>Where a click lands when the notice names nowhere: the admin, which says what it was about.</summary>
    public const string OpenUrl = "/admin";

    private readonly HttpClient _http;
    private readonly IOptions<WebPushOptions> _options;
    private readonly FolioDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<WebPushSender> _logger;

    public WebPushSender(
        HttpClient http, IOptions<WebPushOptions> options, FolioDbContext db,
        IDateTimeProvider clock, ILogger<WebPushSender> logger)
    {
        _http = http;
        _options = options;
        _db = db;
        _clock = clock;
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

        if (Endpoint(address) is not { } endpoint)
            return Result.Fail(new Error("webpush.no_subscription", "No push subscription to send to."));

        using var vapid = VapidKeys.TryLoad(options.PublicKey, options.PrivateKey);
        if (vapid is null)
        {
            _logger.LogError("WebPush:PublicKey and WebPush:PrivateKey are not a P-256 key pair; {Subject} was not sent.", subject);
            return Result.Fail(new Error("webpush.keys_invalid",
                "The VAPID keys are not a P-256 key pair in base64url; generate a pair with folio/scripts/vapid-keys.mjs."));
        }

        var subscription = await Find(address, ct);
        if (subscription is null)
        {
            _logger.LogInformation("Push subscription is no longer held; {Subject} was dropped.", subject);
            return Result.Ok();
        }

        var sealedBody = WebPushCrypto.Encrypt(Payload(subject, body), subscription.P256dh, subscription.Auth);
        if (sealedBody is null)
        {
            // Keys a browser could never decrypt with. Nothing a retry can fix; dropped, loudly.
            _logger.LogWarning("Push subscription {SubscriptionId} has unusable keys; {Subject} was dropped.", subscription.Id.Value, subject);
            return Result.Ok();
        }

        try
        {
            using var request = Request(endpoint, sealedBody, vapid.Authorization(endpoint, options.Subject, _clock.UtcNow));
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
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException)
        {
            _logger.LogWarning(ex, "Web push failed for {Subject}.", subject);
            return Result.Fail(new Error("webpush.unreachable", "The push service could not be reached."));
        }
    }

    /// <summary>A push endpoint is an absolute http(s) address; anything else, blank included, is no subscription.</summary>
    private static Uri? Endpoint(string? address) =>
        !string.IsNullOrWhiteSpace(address) && Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
            ? uri
            : null;

    /// <summary>RFC 8030: the sealed body, how long the service may hold it, and who is asking.</summary>
    private static HttpRequestMessage Request(Uri endpoint, byte[] sealedBody, string authorization)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(sealedBody) };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("TTL", "3600");
        request.Headers.TryAddWithoutValidation("Urgency", "normal");
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        return request;
    }

    /// <summary>
    /// What the service worker reads: a title, a body and where a click goes. The notice's closing
    /// "Label: address" line is where a click goes - the feedback it is about, not the admin's
    /// front page - and the rest is said on one line, since a notification draws two. The body is
    /// cut to fit one record rather than refused - a long notice is still worth its first lines.
    /// </summary>
    public static byte[] Payload(string subject, string body)
    {
        var (words, link) = NoticeText.SplitOpenLink(body ?? string.Empty);
        var url = link ?? OpenUrl;
        var text = NoticeText.OneLine(words);
        while (true)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { title = subject, body = text, url });
            if (bytes.Length <= WebPushCrypto.MaxPlaintext || text.Length == 0) return bytes;
            text = text[..Math.Max(0, text.Length - Math.Max(64, text.Length / 4))].TrimEnd() + (text.Length > 1 ? "…" : string.Empty);
        }
    }

    /// <summary>
    /// The subscription behind an endpoint. The browsers live in the settings' document column,
    /// one row per portfolio, so the rows are read and searched here rather than queried.
    /// </summary>
    private async Task<PushSubscription?> Find(string endpoint, CancellationToken ct)
    {
        var rows = await _db.NotificationSettings.AsNoTracking().ToListAsync(ct);
        return rows.SelectMany(r => r.PushSubscriptions)
            .FirstOrDefault(p => string.Equals(p.Endpoint, endpoint, StringComparison.Ordinal));
    }
}
