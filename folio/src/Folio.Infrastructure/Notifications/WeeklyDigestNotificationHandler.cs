using Folio.Application.Abstractions;
using Folio.Application.Copilot;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// SPEC 16.3: "340 visits, +40% on the week before; top source LinkedIn; top page Subtitle
/// Translator." Read from the rollups the visit job keeps, in the channel the notices use, at
/// low urgency: the week can wait for the morning.
/// </summary>
public sealed class WeeklyDigestNotificationHandler : NotificationHandler
{
    private static readonly CultureInfo Dates = CultureInfo.InvariantCulture;

    private static string Day(DateOnly date) => date.ToString("d MMM", Dates);

    public WeeklyDigestNotificationHandler(
        FolioDbContext db, IEnumerable<INotificationSender> senders, ILogger<WeeklyDigestNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(WeeklyDigestDue);

    public override NotificationKind Produces => NotificationKind.WeeklyDigest;

    protected override async Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var due = JsonStore.Read<WeeklyDigestDue>(message.Payload);
        var weekStart = due.WeekStart;

        var thisWeek = await Db.VisitDailyRollups.AsNoTracking()
            .Where(r => r.PortfolioId == due.PortfolioId && r.Date >= weekStart && r.Date <= weekStart.AddDays(6))
            .ToListAsync(ct);
        var lastWeek = await Db.VisitDailyRollups.AsNoTracking()
            .Where(r => r.PortfolioId == due.PortfolioId && r.Date >= weekStart.AddDays(-7) && r.Date < weekStart)
            .ToListAsync(ct);
        var pending = await Db.Feedbacks.AsNoTracking()
            .CountAsync(f => f.PortfolioId == due.PortfolioId && f.Status == ModerationStatus.Pending, ct);

        var digest = Digests.Build(weekStart, thisWeek, lastWeek, pending);

        return new Notice(
            due.PortfolioId,
            NotificationKind.WeeklyDigest,
            Urgency.Low,
            // In a fixed culture, not the server's: on a machine set to Georgian the subject read
            // "20 ივლ to 26 ივლ". And Latin in both languages, because dates stay Latin on the
            // Georgian site and a message is the site speaking ("20 Jul – 26 Jul").
            new Text(
                $"Your week, {Day(weekStart)} to {Day(weekStart.AddDays(6))}",
                $"თქვენი კვირა, {Day(weekStart)} – {Day(weekStart.AddDays(6))}"),
            new Text(digest.Sentence, Digests.Georgian(digest)),
            Open: "/admin/visits",
            OpenLabel: new Text("See the week", "კვირის ნახვა"));
    }
}
