using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// What every notification handler does, so each one only has to say what it is about.
///
/// <para>Extracted when the second handler was written rather than before it: the first one had
/// no shape to share and inventing one would have been a guess. Now there are two, and the sixty
/// lines they have in common - ask the settings which channels apply, resolve the site's local
/// time for quiet hours, find a sender per channel, throw so the outbox retries - are the same
/// sixty lines in both. Copying them would have been two places for quiet hours to be
/// slightly different.</para>
///
/// <para>The subclass supplies the kind, the urgency and the words. Everything about routing stays
/// in <see cref="NotificationSettings"/>, which is the only place that decides who hears what.</para>
/// </summary>
public abstract class NotificationHandler : IOutboxMessageHandler
{
    protected NotificationHandler(
        FolioDbContext db, IEnumerable<INotificationSender> senders, ILogger logger)
    {
        Db = db;
        Senders = senders;
        Logger = logger;
    }

    protected FolioDbContext Db { get; }
    private IEnumerable<INotificationSender> Senders { get; }
    private ILogger Logger { get; }

    public abstract string EventType { get; }

    /// <summary>What this handler is about, and what it has to say. Null means say nothing.</summary>
    protected abstract Task<Notice?> Read(OutboxMessage message, CancellationToken ct);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var notice = await Read(message, ct);
        if (notice is null) return;

        var settings = await Db.NotificationSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.PortfolioId == notice.PortfolioId, ct);

        if (settings is null) return;   // nothing configured is not a failure

        var channels = settings.Route(
            notice.Kind, notice.Urgency, await LocalTime(notice.PortfolioId, message, ct));

        if (channels.Count == 0) return;

        foreach (var channel in channels)
        {
            var sender = Senders.FirstOrDefault(s => s.Channel == channel);

            if (sender is null)
            {
                // A configured channel with no sender behind it. Logged rather than thrown:
                // failing the whole message would also stop the channels that do work.
                Logger.LogWarning("No sender is registered for {Channel}.", channel);
                continue;
            }

            var address = channel == Channel.Telegram ? settings.TelegramChatId ?? string.Empty : string.Empty;
            var sent = await sender.Send(address, notice.Subject, notice.Body, ct);

            // Thrown so the outbox retries with backoff and eventually parks. Swallowing it here
            // would mark the message delivered and nobody would learn it never arrived.
            if (sent.IsFailure)
                throw new InvalidOperationException(
                    $"{channel} delivery failed: {sent.Error.Code} - {sent.Error.Message}");
        }
    }

    /// <summary>
    /// The time of day at the site's own time zone. Falls back to UTC when the zone is unset or
    /// unknown to this machine, rather than throwing: a notification arriving at a slightly wrong
    /// hour is better than one that never arrives.
    /// </summary>
    private async Task<TimeOnly> LocalTime(
        PortfolioId portfolioId, OutboxMessage message, CancellationToken ct)
    {
        var zone = await Db.SiteSettings.AsNoTracking()
            .Where(s => s.PortfolioId == portfolioId)
            .Select(s => s.TimeZone)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrWhiteSpace(zone)) return TimeOnly.FromDateTime(message.OccurredAt.UtcDateTime);

        try
        {
            var info = TimeZoneInfo.FindSystemTimeZoneById(zone);
            return TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(message.OccurredAt, info).DateTime);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            Logger.LogWarning("Unknown time zone {Zone}; quiet hours were judged in UTC.", zone);
            return TimeOnly.FromDateTime(message.OccurredAt.UtcDateTime);
        }
    }

    /// <summary>One thing worth telling somebody, and who it concerns.</summary>
    protected sealed record Notice(
        PortfolioId PortfolioId, NotificationKind Kind, Urgency Urgency, string Subject, string Body);
}
