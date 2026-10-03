using Folio.Application.Abstractions;
using Folio.Domain.Feedbacks;

namespace Folio.Guardrails;

/// <summary>
/// Stands in for the model behind feedback screening: the real use case, the real aggregate, the
/// real endpoint; only the judgement is scripted, by what the body says.
/// </summary>
public sealed class ScriptedFeedbackModerator : IFeedbackModerator
{
    public bool IsAvailable => true;

    public Task<ModerationVerdict?> Screen(Feedback feedback, CancellationToken ct)
    {
        var body = feedback.Body.Value;
        ModerationVerdict verdict = body.Contains("buy", StringComparison.OrdinalIgnoreCase)
            ? new(ScreeningVerdict.Reject, "Advertising, not feedback.")
            : body.Contains("lawyer", StringComparison.OrdinalIgnoreCase)
                ? new(ScreeningVerdict.Escalate, "Mentions legal action; a person should read it.")
                : new(ScreeningVerdict.Publish, "An ordinary note from a visitor.");
        return Task.FromResult<ModerationVerdict?>(verdict);
    }
}
