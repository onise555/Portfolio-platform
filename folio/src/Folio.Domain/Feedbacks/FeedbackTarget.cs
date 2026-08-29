using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed record FeedbackTarget(TargetKind Kind, WorkItemId? WorkItemId)
{
    public static FeedbackTarget ForPortfolio() => new(TargetKind.Portfolio, null);
    public static FeedbackTarget ForWorkItem(WorkItemId id) => new(TargetKind.WorkItem, id);
}
