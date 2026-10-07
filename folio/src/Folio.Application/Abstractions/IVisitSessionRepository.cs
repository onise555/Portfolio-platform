using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Application.Abstractions;

public interface IVisitSessionRepository
{
    /// <summary>The open session for this browser tab, if a batch has arrived from it before.</summary>
    Task<VisitSession?> GetBySession(PortfolioId portfolioId, string sessionId, CancellationToken ct);

    /// <summary>The most recently seen sessions, newest first, untracked.</summary>
    /// <summary>
    /// Newest first. <paramref name="before"/> pages back: the sessions last seen earlier than the
    /// oldest one the previous page showed.
    /// </summary>
    Task<IReadOnlyList<VisitSession>> ListRecent(PortfolioId portfolioId, int take, CancellationToken ct, DateTimeOffset? before = null);

    void Add(VisitSession session);
}

public interface IVisitRollupRepository
{
    /// <summary>The days in the window that have a rollup, oldest first. Days with no traffic have no row.</summary>
    Task<IReadOnlyList<VisitDailyRollup>> ListBetween(
        PortfolioId portfolioId, DateOnly from, DateOnly to, CancellationToken ct);
}

/// <summary>
/// SPEC 4.2's weights and threshold. A port rather than a value, because the numbers come from
/// configuration (<c>Visits:Weights</c>, <c>Visits:HighIntentThreshold</c>) and the application
/// layer does not read configuration - the same reason the clock is a port.
/// </summary>
public interface IEngagementPolicy
{
    EngagementWeights Weights { get; }
    double HighIntentThreshold { get; }
}

/// <summary>
/// The live feed SPEC 4.3 describes. In-process: every ingested batch is published here and
/// every open dashboard stream reads from here. Nothing is stored; a subscriber that was not
/// listening when a pulse went by never sees it, which is the correct behaviour for a feed
/// whose whole value is "now".
/// </summary>
public interface IVisitStream
{
    void Publish(Contracts.VisitPulse pulse);

    IAsyncEnumerable<Contracts.VisitPulse> Subscribe(Guid portfolioId, CancellationToken ct);
}
