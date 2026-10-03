using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Site;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

public sealed class OpsOptions
{
    /// <summary>
    /// The HMAC key the pipeline signs its calls with. Empty means the route is not open
    /// (ADR-25): a build-failure hook anybody can post to is a way for a stranger to wake the
    /// owner at two in the morning, which is precisely what the kind's urgency is for.
    /// </summary>
    public string WebhookSecret { get; set; } = string.Empty;

    public bool AcceptsWebhooks => !string.IsNullOrWhiteSpace(WebhookSecret);
}

public enum OpsWebhookAdmission
{
    NotConfigured,
    Refused,
    Accepted,
}

/// <summary>
/// The door in front of the ops webhook: an HMAC-SHA256 of the body, the way GitHub signs its
/// deliveries, so a GitHub Actions webhook can be pointed at the route unchanged and anything
/// else can sign the same way.
///
/// <para>Pure, for the same reason the Telegram gate is: this comparison is the whole
/// authorization of a route with no session on it, and it is worth proving without a host.</para>
/// </summary>
public static class OpsWebhookGate
{
    /// <summary>GitHub's header. The value is <c>sha256=</c> and the lower-case hex digest.</summary>
    public const string GitHubHeader = "X-Hub-Signature-256";

    /// <summary>The same thing under this system's own name, for a pipeline that is not GitHub.</summary>
    public const string HeaderName = "X-Folio-Signature";

    public static readonly Error NotConfigured = new("ops.webhook_not_found",
        "No ops webhook secret is configured, so this route is not open.");

    public static readonly Error Refused = new("ops.webhook_refused",
        "The signature is missing or does not match the body.");

    public static readonly Error Malformed = new("ops.payload_malformed",
        "The delivery is not JSON, or names neither a GitHub workflow_run nor a workflow and runUrl.");

    public static OpsWebhookAdmission Check(OpsOptions options, string? signature, string body)
    {
        if (!options.AcceptsWebhooks) return OpsWebhookAdmission.NotConfigured;

        if (string.IsNullOrWhiteSpace(signature)) return OpsWebhookAdmission.Refused;

        var presented = signature.Trim();
        if (presented.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)) presented = presented[7..];

        var expected = Sign(options.WebhookSecret, body);

        // Constant time, because a digest compared byte by byte leaks how much of it was right.
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(presented.ToLowerInvariant()))
            ? OpsWebhookAdmission.Accepted
            : OpsWebhookAdmission.Refused;
    }

    /// <summary>The lower-case hex HMAC-SHA256 of <paramref name="body"/>, which is what a caller sends.</summary>
    public static string Sign(string secret, string body) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)))
            .ToLowerInvariant();
}

public enum BuildFailureOutcome
{
    /// <summary>A delivery about something other than a failed run: a run that passed, a ping.</summary>
    Ignored,

    /// <summary>Neither GitHub's shape nor this system's own.</summary>
    Malformed,

    Raised,
}

/// <summary>
/// Turns a pipeline's "this run failed" into SPEC 5's <c>BuildFailed</c>, once per portfolio.
///
/// <para>Two shapes are read. GitHub's <c>workflow_run</c> event, so the repository's own
/// webhook can be pointed here with no glue in between - and only its <c>completed</c> deliveries
/// whose conclusion is <c>failure</c> raise anything, because a webhook that notifies on every
/// green run is one the owner mutes. And a plain <c>{ workflow, runUrl }</c> for a pipeline that
/// is not GitHub, or a step that wants to say it failed in its own words.</para>
///
/// <para>Written to the outbox rather than sent, so the notice has the guarantee every other one
/// has: the row is committed, the dispatcher delivers it, a Telegram outage is retried and falls
/// back to mail. No aggregate raises this event because no aggregate knows a build happened;
/// the outbox is the system's one way of promising delivery, and this is a promise worth
/// making.</para>
/// </summary>
public sealed class BuildFailureReporter
{
    private readonly FolioDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<BuildFailureReporter> _logger;

    public BuildFailureReporter(FolioDbContext db, IDateTimeProvider clock, ILogger<BuildFailureReporter> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    public async Task<BuildFailureOutcome> Report(JsonElement delivery, CancellationToken ct)
    {
        if (delivery.ValueKind != JsonValueKind.Object) return BuildFailureOutcome.Malformed;

        string? workflow;
        string? runUrl;

        if (delivery.TryGetProperty("workflow_run", out var run) && run.ValueKind == JsonValueKind.Object)
        {
            // GitHub sends requested, in_progress and completed; and completed with success,
            // cancelled, skipped and failure. One of those twelve is a broken build.
            if (Text(delivery, "action") != "completed" || Text(run, "conclusion") != "failure")
                return BuildFailureOutcome.Ignored;

            workflow = Text(run, "name");
            runUrl = Text(run, "html_url");
        }
        else
        {
            workflow = Text(delivery, "workflow");
            runUrl = Text(delivery, "runUrl");
        }

        if (string.IsNullOrWhiteSpace(workflow) || string.IsNullOrWhiteSpace(runUrl))
            return BuildFailureOutcome.Malformed;

        // Every portfolio, because the build is the site and the site is all of them. There is
        // one today; a second owner would want to know their site is down as much as the first.
        var portfolios = await _db.Portfolios.AsNoTracking().Select(p => p.Id).ToListAsync(ct);
        var now = _clock.UtcNow;

        foreach (var portfolioId in portfolios)
        {
            var raised = new BuildFailed(portfolioId, workflow.Trim(), runUrl.Trim(), now);

            _db.Outbox.Add(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(BuildFailed),
                Payload = JsonStore.WriteObject(raised),
                OccurredAt = now,
            });
        }

        await _db.SaveChangesAsync(ct);

        _logger.LogWarning(
            "The {Workflow} workflow failed ({RunUrl}); {Count} portfolio owner(s) will be told.",
            workflow, runUrl, portfolios.Count);

        return BuildFailureOutcome.Raised;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
