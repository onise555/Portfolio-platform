using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The "two admin tabs" scenario. Without a concurrency token the second save silently wins and
/// the first editor's work disappears with no error anywhere — the kind of bug that is only
/// discovered by the person who lost the work.
/// </summary>
public static class ConcurrencyTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Optimistic concurrency");

        PortfolioId id;

        await using (var db = harness.NewContext())
        {
            var portfolio = Portfolio.Create(
                UserId.New(), Slug.Create("concurrency-probe").Value,
                Profile.Create("Probe", "Tester").Value,
                ContactInfo.Create(EmailAddress.Create("probe@example.com").Value).Value).Value;

            db.Portfolios.Add(portfolio);
            await db.SaveChangesAsync();
            id = portfolio.Id;
        }

        await using var first = harness.NewContext();
        await using var second = harness.NewContext();

        var a = await first.Portfolios.FirstAsync(p => p.Id == id);
        var b = await second.Portfolios.FirstAsync(p => p.Id == id);

        a.UpdateProfile(Profile.Create("Probe", "Edited in tab one").Value, clock);
        await first.SaveChangesAsync();
        Check.True(true, "the first writer saves normally");

        b.UpdateProfile(Profile.Create("Probe", "Edited in tab two").Value, clock);

        var conflicted = false;
        try { await second.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { conflicted = true; }

        Check.True(conflicted, "the second writer is told about the conflict instead of overwriting silently");

        await using (var db = harness.NewContext())
        {
            var winner = await db.Portfolios.FirstAsync(p => p.Id == id);
            Check.True(winner.Profile.Headline == "Edited in tab one",
                "the first write survives — nothing was lost");
        }
    }
}
