using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Application.Tests;

public sealed class FakeVisitSessionRepository : IVisitSessionRepository
{
    public readonly List<VisitSession> Items = new();

    public Task<VisitSession?> GetBySession(PortfolioId portfolioId, string sessionId, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(s => s.PortfolioId == portfolioId && s.SessionId == sessionId));

    public Task<IReadOnlyList<VisitSession>> ListRecent(PortfolioId portfolioId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VisitSession>>(Items
            .Where(s => s.PortfolioId == portfolioId)
            .OrderByDescending(s => s.LastSeenAt)
            .Take(take)
            .ToList());

    public void Add(VisitSession session) => Items.Add(session);
}

/// <summary>The defaults, settable so a test can lower the bar.</summary>
public sealed class FakeEngagementPolicy : IEngagementPolicy
{
    public EngagementWeights Weights { get; set; } = EngagementWeights.Default;

    public double HighIntentThreshold { get; set; } = EngagementWeights.DefaultHighIntentThreshold;
}
