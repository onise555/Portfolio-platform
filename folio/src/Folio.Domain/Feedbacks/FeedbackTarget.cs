using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed record FeedbackTarget(TargetKind Kind, WorkItemId? WorkItemId)
{
    /// <summary>
    /// Which of the owner's faces a note about the portfolio concerns, by the face's slug - the
    /// Contact form's "What is it about?". Null for "something else" and for a note about a piece,
    /// which names its piece instead.
    /// </summary>
    public string? Face { get; init; }

    public static FeedbackTarget ForPortfolio(string? face = null) => new(TargetKind.Portfolio, null) { Face = face };
    public static FeedbackTarget ForWorkItem(WorkItemId id) => new(TargetKind.WorkItem, id);
}
