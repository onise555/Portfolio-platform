using System.Globalization;
using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Visitors;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// SPEC 4.2's one sentence, delivered the moment the threshold is crossed.
///
/// <para>The specification writes the message out: "High intent - Berlin, from LinkedIn, 8 min,
/// 3 case studies, downloaded the CV, now on Subtitle Translator." Every clause is a field on the
/// event and every field can be missing - a visitor with no referrer came directly, one who has
/// not downloaded the CV has not - so the sentence is assembled from the clauses that apply
/// rather than printed with holes.</para>
///
/// <para>This is the handler's half of a seam. The visitor module computes the score and raises
/// the event; nothing here reads a visitor table, so the module can keep whatever shape it
/// ends up with. Normal urgency: worth knowing now, never worth being woken for, which is what
/// the owner's quiet hours are for deciding.</para>
/// </summary>
public sealed class HighIntentVisitorNotificationHandler : NotificationHandler
{
    public HighIntentVisitorNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<HighIntentVisitorNotificationHandler> logger)
        : base(db, senders, logger) { }

    public override string EventType => nameof(HighIntentVisitorDetected);

    public override NotificationKind Produces => NotificationKind.HighIntentVisitor;

    protected override Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<HighIntentVisitorDetected>(message.Payload);

        return Task.FromResult<Notice?>(new Notice(
            payload.PortfolioId,
            NotificationKind.HighIntentVisitor,
            Urgency.Normal,
            new Text("High intent", "მაღალი ინტერესი"),
            new Text(Sentence(payload, english: true), Sentence(payload, english: false))));
    }

    /// <summary>The clauses that apply, in SPEC 4.2's order, as one sentence.</summary>
    public static string Sentence(HighIntentVisitorDetected visitor, bool english)
    {
        var clauses = new List<string>();

        if (!string.IsNullOrWhiteSpace(visitor.SessionCountry))
            clauses.Add(visitor.SessionCountry.Trim());

        clauses.Add(string.IsNullOrWhiteSpace(visitor.ReferrerHost)
            ? english ? "arrived directly" : "პირდაპირ მოვიდა"
            : english ? $"from {visitor.ReferrerHost.Trim()}" : $"{visitor.ReferrerHost.Trim()}-იდან");

        var minutes = visitor.Minutes.ToString(CultureInfo.InvariantCulture);
        clauses.Add(english ? $"{minutes} min" : $"{minutes} წთ");

        var read = visitor.CaseStudiesRead.ToString(CultureInfo.InvariantCulture);
        clauses.Add(english
            ? visitor.CaseStudiesRead == 1 ? "1 case study" : $"{read} case studies"
            : $"{read} case study");

        if (visitor.CvDownloaded)
            clauses.Add(english ? "downloaded the CV" : "CV ჩამოტვირთა");

        if (!string.IsNullOrWhiteSpace(visitor.CurrentPath))
            clauses.Add(english
                ? $"now on {visitor.CurrentPath.Trim()}"
                : $"ახლა {visitor.CurrentPath.Trim()}-ზეა");

        var lead = english ? "High intent" : "მაღალი ინტერესი";

        return $"{lead} — {string.Join(", ", clauses)}.";
    }
}
