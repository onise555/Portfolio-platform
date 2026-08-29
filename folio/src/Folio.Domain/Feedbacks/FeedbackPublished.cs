using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed record FeedbackPublished(FeedbackId FeedbackId, PortfolioId PortfolioId, DateTimeOffset OccurredAt) : IDomainEvent;
