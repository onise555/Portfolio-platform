using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed record FeedbackSubmitted(FeedbackId FeedbackId, PortfolioId PortfolioId, DateTimeOffset OccurredAt) : IDomainEvent;
