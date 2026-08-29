
namespace Folio.Domain.Feedbacks;

public sealed record FeedbackPolicy(bool AcceptsFeedback, bool RequiresApproval, bool AllowsAnonymous, bool RequiresRating)
{
    public static readonly FeedbackPolicy Default = new(true, true, true, false);
}
