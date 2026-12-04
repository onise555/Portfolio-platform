using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Visits;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the owner that somebody is reading closely, right now.
///
/// <para>SPEC 4.2 gives the sentence and this writes it: <em>"High interest — Berlin, from
/// LinkedIn, 8 min, 3 case studies, CV downloaded, now on Subtitle Translator."</em> Every part of
/// it travels on the event, so the handler reads nothing back - the session it describes may
/// already have passed the retention window by the time a parked message is retried.</para>
///
/// <para><see cref="NotificationKind.HighIntentVisitor"/> was in the enum from the day the
/// settings were written, with an allowance in <c>ContainerRules</c> saying nothing could raise it.
/// The aggregate raises it now, once per session, and the allowance is gone.</para>
///
/// <para>Normal urgency. The whole point is that the person is on the site <em>now</em>, so it
/// should not wait for a digest - but it is a visitor, not an outage, and an owner who set quiet
/// hours set them for exactly this.</para>
/// </summary>
public sealed class HighIntentVisitorNotificationHandler : NotificationHandler
{
    public HighIntentVisitorNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<HighIntentVisitorNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(HighIntentVisitor);

    public override NotificationKind Produces => NotificationKind.HighIntentVisitor;

    protected override Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<HighIntentVisitor>(message.Payload);

        return Task.FromResult<Notice?>(new Notice(
            payload.PortfolioId,
            NotificationKind.HighIntentVisitor,
            Urgency.Normal,
            new Text("A visitor is showing high interest", "ვიზიტორი მაღალ ინტერესს იჩენს"),
            new Text(English(payload), Georgian(payload)),
            Open: "/admin/visits",
            OpenLabel: new Text("See today's visits", "დღევანდელი ვიზიტების ნახვა")));
    }

    /// <summary>SPEC 4.2's sentence, with the parts that do not apply left out rather than written as "none".</summary>
    internal static string English(HighIntentVisitor e)
    {
        var parts = new List<string> { $"High interest — {e.Country ?? "unknown country"}" };

        if (e.ReferrerHost is not null) parts.Add($"from {e.ReferrerHost}");
        parts.Add($"{e.Minutes} min");
        parts.Add(e.CaseStudiesRead == 1 ? "1 case study" : $"{e.CaseStudiesRead} case studies");
        if (e.CvDownloaded) parts.Add("CV downloaded");
        if (e.CurrentPath is not null) parts.Add($"now on {e.CurrentPath}");

        return string.Join(", ", parts);
    }

    /// <summary>
    /// The same in Georgian: "case study" said in Georgian (ქეისი, as the site says it), the unit
    /// and "CV" in Latin as the site writes them, and the page after a colon so no case ending is
    /// hung on a path ("/work/lantern-run-ზეა").
    /// </summary>
    internal static string Georgian(HighIntentVisitor e)
    {
        var parts = new List<string> { $"მაღალი ინტერესი — {e.Country ?? "უცნობი ქვეყანა"}" };

        if (e.ReferrerHost is not null) parts.Add($"{e.ReferrerHost}-იდან");
        parts.Add($"{e.Minutes} min");
        parts.Add($"{e.CaseStudiesRead} ქეისი");
        if (e.CvDownloaded) parts.Add("CV ჩამოტვირთა");
        if (e.CurrentPath is not null) parts.Add($"ახლა კითხულობს: {e.CurrentPath}");

        return string.Join(", ", parts);
    }
}
