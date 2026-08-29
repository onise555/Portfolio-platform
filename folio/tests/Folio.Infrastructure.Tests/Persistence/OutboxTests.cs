using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

public static class OutboxTests
{
    public static async Task Run(SqliteHarness harness, PortfolioId portfolioId)
    {
        Check.Section("Outbox");

        await using var db = harness.NewContext();

        var messages = await db.Outbox.OrderBy(m => m.Sequence).ToListAsync();

        Check.True(messages.Any(m => m.Type == nameof(PortfolioPublished)),
            "PortfolioPublished landed in the outbox");
        Check.True(messages.Any(m => m.Type == nameof(WorkItemPublished)),
            "WorkItemPublished landed in the outbox");
        Check.True(messages.All(m => m.IsPending && m.Attempts == 0 && m.LastError is null),
            "rows start pending with no attempts recorded");
        Check.True(messages.All(m => m.Payload.Contains("OccurredAt")),
            "each row carries a serialized payload");

        Check.True(messages.Select(m => m.Sequence).Distinct().Count() == messages.Count
                   && messages.Zip(messages.Skip(1)).All(pair => pair.First.Sequence < pair.Second.Sequence),
            "sequence numbers are unique and strictly increasing");
        Check.True(messages.Select(m => m.MessageId).Distinct().Count() == messages.Count,
            "message ids are unique");

        // The dispatcher's exact query — proves it translates to SQL on this provider.
        var pending = await db.Outbox
            .Where(m => m.ProcessedAt == null && m.Attempts < 5)
            .OrderBy(m => m.Sequence)
            .Take(20)
            .ToListAsync();
        Check.True(pending.Count == messages.Count, "the dispatcher query runs in SQL and returns the pending set");

        var loaded = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
        Check.True(loaded.DomainEvents.Count == 0, "events cleared from the aggregate after dispatch");
    }
}
