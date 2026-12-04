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
        MessageLayoutTests.Run();
        await SchemaTests.Run(harness);

        var portfolioId = await PortfolioPersistenceTests.Run(harness, clock);
        var projectId = await WorkItemPersistenceTests.Run(harness, clock, portfolioId);

        await ProjectionTests.Run(harness, clock, portfolioId);
        await OutboxTests.Run(harness, portfolioId);
        await OutboxResilienceTests.Run(harness, clock);
        await OutboxResilienceTests.Inbox(harness, clock);
        await OutboxResilienceTests.ClearedOnlyOnCommit(harness, clock);
        await OutboxResilienceTests.Leases(harness, clock);
        await OutboxResilienceTests.Drains(harness, clock);
        await IdempotencySweepTests.Run(harness, clock);
        await IdempotencySweepTests.Outbox(harness, clock);

        await EngagementPersistenceTests.Run(harness, clock, portfolioId, projectId);
        await ReferenceGuardTests.Run(harness, clock);
        await ReferenceGuardTests.Budget(harness);
        await ReferenceGuardTests.WorkItemSites(harness, clock);
        await TaxonomyMergeTests.Run(harness, clock);
        await CoverVariantTests.Run(harness, clock, portfolioId);
        await MediaReconcileTests.Run(harness, portfolioId);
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
        await SemanticSearchTests.Run(harness, clock, portfolioId);
        await NotificationLanguageTests.Run(harness, clock);
        NotificationLanguageTests.NoticeDetails();
        await CvRequestedNotificationTests.Run(harness, clock);
        await VisitPersistenceTests.Run(harness, clock, portfolioId);
        await VisitTokenTests.Run(harness);
        await HighIntentVisitorNotificationTests.Run(harness, clock);
        await TelegramFallbackTests.Run(harness, clock);
        await TelegramButtonsTests.Run(harness, clock);
        await SmsAndPushDeliveryTests.Run(harness, clock);
        await RaisedKindsTests.Run(harness, clock);
        await SenderErrorTests.Run(harness, clock);
        await WebPushTests.Run(harness, clock);
        await TelegramLinkTests.Run(harness, clock);
        await PasskeyCeremonyTests.Run(harness);
        await SnapshotErrorTests.Run(harness, clock);
        await FeedbackScreeningTests.Run(harness, clock);
        await WeeklyDigestTests.Run(harness, clock);
        await PasswordResetEmailTests.Run(harness, clock);
        await WelcomeEmailTests.Run(harness, clock);
        await NewDeviceSignInTests.Run(harness, clock);
        await SessionActivityTests.Run(harness, clock);
        await EmailConfirmationEmailTests.Run(harness, clock);
        await FeedbackAnswerEmailTests.Run(harness, clock, portfolioId);
        await OutboxResilienceTests.Redaction(harness, clock);
        await OutboxResilienceTests.Retry(harness, clock);
        await LinkRotTests.Run(harness, clock, portfolioId);
        await LinkRotTests.Rotates(harness, clock);
        await ReferenceCleanupTests.Run(harness, clock);
        await MediaStatusTests.Run(harness);
        await OpenGraphCardTests.Run(harness, clock);

        // Genuinely last, because "every work item agrees with its own JSON" is only worth
        // asserting once every stage has finished writing work items. It used to run thirteen
        // stages earlier, which meant it checked two of them and never saw the items that
        // SearchTests, AuditContentTests or SlugRedirectTests create - including the ones whose
        // facets and disciplines the search change depends on.
        await ProjectionParityTests.Run(harness);
    }
}
