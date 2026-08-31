using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>Orchestrates the persistence suites; each stage hands ids to the next.</summary>
public static class PersistenceTests
{
    public static async Task Run()
    {
        using var harness = new SqliteHarness();
        var clock = new FixedClock();

        FacetRoundTripTests.Run();
        await SchemaTests.Run(harness);

        var portfolioId = await PortfolioPersistenceTests.Run(harness, clock);
        var projectId = await WorkItemPersistenceTests.Run(harness, clock, portfolioId);

        await ProjectionTests.Run(harness, clock, portfolioId);
        await OutboxTests.Run(harness, portfolioId);
        await OutboxResilienceTests.Run(harness, clock);
        await EngagementPersistenceTests.Run(harness, clock, portfolioId, projectId);
        await ReferenceGuardTests.Run(harness, clock);
        await ContentSnapshotTests.Run(harness, clock, portfolioId);
        await ContentSnapshotTests.Portfolio(harness, clock, portfolioId);
        await ConstraintTests.Run(harness);
        await ConcurrencyTests.Run(harness, clock);
        await SlugRedirectTests.Run(harness, clock);
    }
}
