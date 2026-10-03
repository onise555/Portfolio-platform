using Folio.Domain.Common;

namespace Folio.Domain.Notifications;

/// <summary>
/// SPEC 16.3: the week is over and the owner is owed its summary. Written to the outbox by the
/// digest job once per portfolio per week, with an id derived from both, so a job that runs
/// twice writes once. The handler that hears it reads the numbers; this carries only the week.
/// </summary>
public sealed record WeeklyDigestDue(PortfolioId PortfolioId, DateOnly WeekStart, DateTimeOffset OccurredAt) : IDomainEvent;
