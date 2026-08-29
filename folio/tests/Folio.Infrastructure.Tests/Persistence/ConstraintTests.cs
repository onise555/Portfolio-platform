using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

public static class ConstraintTests
{
    public static async Task Run(SqliteHarness harness)
    {
        Check.Section("Constraints");

        await using var db = harness.NewContext();

        var duplicate = Portfolio.Create(UserId.New(), Slug.Create("onise").Value,
            Profile.Create("Impostor", "Dev").Value,
            ContactInfo.Create(EmailAddress.Create("other@example.com").Value).Value).Value;
        db.Portfolios.Add(duplicate);

        var threw = false;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { threw = true; }
        Check.True(threw, "unique slug index rejected a duplicate portfolio slug");
    }
}
