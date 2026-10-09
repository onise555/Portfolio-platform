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
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");
    private static readonly CultureInfo Georgian = CultureInfo.GetCultureInfo("ka-GE");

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
            // Each language in its own culture, not the server's: on a machine set to Georgian the
            // English subject read "20 ივლ to 26 ივლ", and on an English one the Georgian read "Jul".
            new Text(
                string.Create(English, $"Your week, {weekStart:d MMM} to {weekStart.AddDays(6):d MMM}"),
                string.Create(Georgian, $"თქვენი კვირა, {weekStart:d MMM} – {weekStart.AddDays(6):d MMM}")),
            new Text(digest.Sentence, Digests.Georgian(digest)),
            Open: "/admin/visits",
            OpenLabel: new Text("See the week", "კვირის ნახვა"));
    }
}
