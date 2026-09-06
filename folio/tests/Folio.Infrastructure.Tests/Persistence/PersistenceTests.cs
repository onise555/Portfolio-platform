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
        await OutboxResilienceTests.Inbox(harness, clock);
        await OutboxResilienceTests.ClearedOnlyOnCommit(harness, clock);
        await IdempotencySweepTests.Run(harness, clock);
        await IdempotencySweepTests.Outbox(harness, clock);

        // Last of the SQLite stages: every work item every earlier stage created is now in
        // the database, so this is the point where "all of them agree" means something.
        await ProjectionParityTests.Run(harness);
        await EngagementPersistenceTests.Run(harness, clock, portfolioId, projectId);
        await ReferenceGuardTests.Run(harness, clock);
        await ReferenceGuardTests.Budget(harness);
        await ContentSnapshotTests.Run(harness, clock, portfolioId);
        await ContentSnapshotTests.Portfolio(harness, clock, portfolioId);
        await ContentSnapshotTests.ThemeRollback(harness, clock, portfolioId);
        await ContentSnapshotTests.PayloadIsCompressed(harness, clock);
        await ConstraintTests.Run(harness);
        await ConcurrencyTests.Run(harness, clock);
        await SlugRedirectTests.Run(harness, clock);
        await ManagementPersistenceTests.Run(harness, clock, portfolioId);
        await AuditContentTests.Run(harness);
        await SearchTests.Run(harness, clock, portfolioId);
        await NotificationLanguageTests.Run(harness, clock);
    }
}
