using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

/// <summary>
/// BUILD-PLAN L3. Asks a draft to publish itself later.
///
/// <para>Nothing is checked here that the aggregate does not check: a time in the past, an item
/// already published, an item archived. The handler's whole job is ownership and the clock.</para>
/// </summary>
public sealed record SchedulePublicationCommand(Guid ActorId, Guid WorkItemId, DateTimeOffset At)
    : ICommand<bool>;

public sealed class SchedulePublicationHandler : WorkItemCommandHandler<SchedulePublicationCommand>
{
    private readonly IDateTimeProvider _clock;

    public SchedulePublicationHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(work, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(SchedulePublicationCommand c) => c.ActorId;
    protected override Guid WorkItemOf(SchedulePublicationCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, SchedulePublicationCommand c) =>
        item.SchedulePublish(c.At, _clock);
}

public sealed record CancelScheduledPublicationCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class CancelScheduledPublicationHandler
    : WorkItemCommandHandler<CancelScheduledPublicationCommand>
{
    public CancelScheduledPublicationHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    protected override Guid ActorOf(CancelScheduledPublicationCommand c) => c.ActorId;
    protected override Guid WorkItemOf(CancelScheduledPublicationCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, CancelScheduledPublicationCommand c) =>
        item.CancelScheduledPublish();
}
