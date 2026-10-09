using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Site;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the owner that a build broke, and which one.
///
/// <para>High urgency, and the only handler that is: this is the example SPEC 5's own urgency
/// rule was written around - a build that broke the site at two in the morning is exactly the
/// thing worth being woken for, and a quiet-hours rule that silenced it would make the whole
/// mechanism untrustworthy. The owner can still choose not to route the kind at all; what they
/// cannot do is route it and sleep through it.</para>
///
/// <para>The run URL is the message. "A build failed" with no link is a notice that makes the
/// owner find the run; with it, the phone opens the log.</para>
/// </summary>
public sealed class BuildFailedNotificationHandler : NotificationHandler
{
    public BuildFailedNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<BuildFailedNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(BuildFailed);

    public override NotificationKind Produces => NotificationKind.BuildFailed;

    protected override Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<BuildFailed>(message.Payload);

        return Task.FromResult<Notice?>(new Notice(
            payload.PortfolioId,
            NotificationKind.BuildFailed,
            Urgency.High,
            new Text("A build failed", "აწყობა ჩავარდა"),
            new Text(
                $"The \"{payload.Workflow}\" workflow failed.\n{payload.RunUrl}",
                $"„{payload.Workflow}“ სამუშაო ნაკადი ჩავარდა.\n{payload.RunUrl}"),
            Open: "/admin/system/outbox",
            OpenLabel: new Text("Open the delivery log", "მიწოდების ჟურნალის გახსნა")));
    }
}
