using Folio.Domain.Feedbacks;

namespace Folio.Application.Abstractions;

/// <summary>
/// Drafts the owner's reply to a piece of feedback (SPEC 16.3). Null when it cannot - no model,
/// a failed call - and the template drafts instead; a draft is a starting point either way and
/// nothing posts it.
/// </summary>
public interface IReplyDrafter
{
    bool IsAvailable { get; }

    Task<string?> Draft(Feedback feedback, string ownerName, CancellationToken ct);
}
