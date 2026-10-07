using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

/// <summary>
/// The owner answered a private note or a question, privately, by email. Carries everything the
/// mail needs, so delivery does not depend on the feedback still existing when the outbox gets
/// to it: an author who asks for erasure a minute later has still been answered.
/// </summary>
public sealed record FeedbackAnswered(
    FeedbackId FeedbackId, PortfolioId PortfolioId, string To, string AuthorName, string Body,
    DateTimeOffset OccurredAt) : IDomainEvent;
