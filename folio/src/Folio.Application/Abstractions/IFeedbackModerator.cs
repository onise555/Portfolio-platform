using Folio.Domain.Feedbacks;

namespace Folio.Application.Abstractions;

/// <summary>A screening's answer: what to do and, in one sentence, why.</summary>
public sealed record ModerationVerdict(ScreeningVerdict Verdict, string Reason);

/// <summary>
/// Reads a new piece of feedback and says whether it is spam or abuse, plainly fine, or a
/// question for a person (SPEC §3.5). Null means it could not say - the model is down, the
/// budget is spent, the answer did not parse - and the feedback stays pending, which is SPEC §9's
/// rule for every AI dependency.
/// </summary>
public interface IFeedbackModerator
{
    bool IsAvailable { get; }

    Task<ModerationVerdict?> Screen(Feedback feedback, CancellationToken ct);
}
