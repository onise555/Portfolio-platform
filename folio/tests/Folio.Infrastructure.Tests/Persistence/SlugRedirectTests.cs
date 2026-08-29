using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Infrastructure.Seo;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The one flow that crosses every layer: a domain event raised by an aggregate, persisted by
/// the outbox interceptor inside the same transaction, consumed by a handler, and read back as
/// a redirect. If this works, the event pipeline is real rather than decorative.
/// </summary>
public static class SlugRedirectTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Slug history through the outbox");

        PortfolioId id;

        await using (var db = harness.NewContext())
        {
            var portfolio = Portfolio.Create(
                UserId.New(), Slug.Create("old-name").Value,
                Profile.Create("Onise", "Developer").Value,
                ContactInfo.Create(EmailAddress.Create("redirect@example.com").Value).Value).Value;

            portfolio.Publish(clock);
            db.Portfolios.Add(portfolio);
            await db.SaveChangesAsync();
            id = portfolio.Id;
        }

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == id);
            portfolio.ChangeSlug(Slug.Create("new-name").Value, clock);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var message = await db.Outbox
                .Where(m => m.Type == nameof(PortfolioSlugChanged) && m.ProcessedAt == null)
                .OrderBy(m => m.Sequence)
                .FirstOrDefaultAsync();

            Check.True(message is not null, "renaming a published portfolio raised a slug-changed event");

            var handler = new PortfolioSlugChangedHandler(db);
            await handler.Handle(message!, default);
            message!.ProcessedAt = clock.UtcNow;
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var store = new SlugRedirectStore(db);
            var resolved = await store.ResolvePortfolio("old-name", default);
            Check.True(resolved == "new-name", "the old address resolves to the new one");
            Check.True(await store.ResolvePortfolio("never-existed", default) is null,
                "an unknown slug resolves to nothing rather than guessing");
        }

        // Rename a second time: the first redirect must be rewritten, not chained.
        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == id);
            portfolio.ChangeSlug(Slug.Create("final-name").Value, clock);
            await db.SaveChangesAsync();

            var message = await db.Outbox
                .Where(m => m.Type == nameof(PortfolioSlugChanged) && m.ProcessedAt == null)
                .OrderBy(m => m.Sequence)
                .FirstAsync();

            await new PortfolioSlugChangedHandler(db).Handle(message, default);
            message.ProcessedAt = clock.UtcNow;
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var store = new SlugRedirectStore(db);
            Check.True(await store.ResolvePortfolio("old-name", default) == "final-name",
                "a chain of renames still resolves in one hop");
            Check.True(await store.ResolvePortfolio("new-name", default) == "final-name",
                "the intermediate name resolves too");

            var rows = await db.SlugRedirects.CountAsync();
            Check.True(rows == 2, $"one row per historical address, no duplicates (found {rows})");
        }
    }
}
