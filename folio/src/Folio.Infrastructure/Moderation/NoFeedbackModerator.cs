using Folio.Application.Abstractions;
using Folio.Domain.Feedbacks;

namespace Folio.Infrastructure.Moderation;

/// <summary>The moderator a deployment without a model has: it says so, and the queue is read by a person.</summary>
public sealed class NoFeedbackModerator : IFeedbackModerator
{
    public bool IsAvailable => false;

    public Task<ModerationVerdict?> Screen(Feedback feedback, CancellationToken ct) =>
        Task.FromResult<ModerationVerdict?>(null);
}
