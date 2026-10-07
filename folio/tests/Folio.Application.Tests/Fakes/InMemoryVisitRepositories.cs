using System.Runtime.CompilerServices;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Application.Tests;

public sealed class FakeVisitSessionRepository : IVisitSessionRepository
{
    public readonly List<VisitSession> Items = new();

    public Task<VisitSession?> GetBySession(PortfolioId portfolioId, string sessionId, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(s => s.PortfolioId == portfolioId && s.SessionId == sessionId));

    public Task<IReadOnlyList<VisitSession>> ListRecent(
        PortfolioId portfolioId, int take, CancellationToken ct, DateTimeOffset? before = null) =>
        Task.FromResult<IReadOnlyList<VisitSession>>(Items
            .Where(s => s.PortfolioId == portfolioId && (before == null || s.LastSeenAt < before))
            .OrderByDescending(s => s.LastSeenAt)
            .Take(take)
            .ToList());

    public void Add(VisitSession session) => Items.Add(session);
}

public sealed class FakeVisitRollupRepository : IVisitRollupRepository
{
    public readonly List<VisitDailyRollup> Items = new();

    public Task<IReadOnlyList<VisitDailyRollup>> ListBetween(
        PortfolioId portfolioId, DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VisitDailyRollup>>(Items
            .Where(r => r.PortfolioId == portfolioId && r.Date >= from && r.Date <= to)
            .OrderBy(r => r.Date)
            .ToList());
}

/// <summary>The defaults, settable so a test can lower the bar.</summary>
public sealed class FakeEngagementPolicy : IEngagementPolicy
{
    public EngagementWeights Weights { get; set; } = EngagementWeights.Default;

    public double HighIntentThreshold { get; set; } = EngagementWeights.DefaultHighIntentThreshold;
}

/// <summary>Records every pulse, so a test can see what a dashboard would have seen.</summary>
public sealed class FakeVisitStream : IVisitStream
{
    public readonly List<VisitPulse> Published = new();

    public void Publish(VisitPulse pulse) => Published.Add(pulse);

    public async IAsyncEnumerable<VisitPulse> Subscribe(
        Guid portfolioId, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var pulse in Published.Where(p => p.PortfolioId == portfolioId).ToList())
        {
            await Task.Yield();
            yield return pulse;
        }
    }
}
