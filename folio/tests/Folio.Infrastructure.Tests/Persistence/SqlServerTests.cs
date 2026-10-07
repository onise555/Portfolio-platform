using Folio.Domain.Common;
using Folio.Domain.Pages;
using Folio.Domain.Portfolios;
using Folio.Domain.Site;
using Folio.Domain.Taxonomy;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The provider the system actually deploys on.
///
/// <para>Everything else in this suite runs on SQLite, which is forgiving in ways SQL Server is
/// not: it will store a string in an integer column, it ignores most length limits, and it
/// compares strings case-sensitively where SQL Server does not. It also never runs a migration,
/// because the SQLite harness builds its schema with <c>EnsureCreated</c>.</para>
///
/// <para>So the first assertion here is the important one: the migrations apply. Everything
/// after it is what only a real server can answer.</para>
/// </summary>
public static class SqlServerTests
{
    public static async Task Run(FixedClock clock, CancellationToken ct = default)
    {
        Check.Section("SQL Server / the two migration sets stay in step");

        // The failure this guards against: somebody adds a migration for the provider they run
        // locally, the other set stays behind, and the gap only shows up on a deploy. Counted
        // and named, because the counts could match while the sets described different changes.
        var sqlite = MigrationNames(LoadSet("Folio.Migrations.Sqlite"));
        var sqlServer = MigrationNames(LoadSet("Folio.Migrations.SqlServer"));

        Check.True(sqlite.Count > 0 && sqlServer.Count > 0,
            $"both migration sets were found (SQLite {sqlite.Count}, SQL Server {sqlServer.Count})");

        var onlySqlite = sqlite.Except(sqlServer, StringComparer.Ordinal).ToList();
        var onlySqlServer = sqlServer.Except(sqlite, StringComparer.Ordinal).ToList();

        Check.True(onlySqlite.Count == 0,
            onlySqlite.Count == 0
                ? "every SQLite migration has a SQL Server counterpart"
                : "these migrations exist only for SQLite, so a SQL Server deploy would miss them - "
                  + string.Join(", ", onlySqlite));

        Check.True(onlySqlServer.Count == 0,
            onlySqlServer.Count == 0
                ? "and every SQL Server migration has a SQLite counterpart"
                : "these migrations exist only for SQL Server - " + string.Join(", ", onlySqlServer));

        Check.Section("SQL Server / the provider production uses");

        await using var harness = await SqlServerHarness.TryCreate("FolioVerification");

        if (harness is null)
        {
            // Reported, not silently skipped. A run that says nothing here would read as
            // "SQL Server is verified" to anyone scanning the output.
            Check.True(true, "SKIPPED: no SQL Server reachable at (localdb)\\MSSQLLocalDB");
            return;
        }

        // The whole schema, applied the way a deploy applies it. Until this ran, every migration
        // in the repository was unexecuted SQL that only a production deploy would have tried.
        await using (var db = harness.NewContext())
        {
            await db.Database.MigrateAsync(ct);

            var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
            var all = db.Database.GetMigrations().ToList();

            Check.True(applied.Count == all.Count && all.Count > 0,
                $"every migration applies to a real SQL Server ({applied.Count} of {all.Count})");

            Check.True(!(await db.Database.GetPendingMigrationsAsync(ct)).Any(),
                "and none is left pending afterwards");
        }

        PortfolioId portfolioId;

        await using (var db = harness.NewContext())
        {
            var portfolio = Portfolio.Create(
                UserId.New(), Slug.Create("sql-server-probe").Value,
                Profile.Create("Onise", "Developer").Value,
                ContactInfo.Create(EmailAddress.Create("sqlserver@example.com").Value).Value).Value;

            db.Portfolios.Add(portfolio);
            await db.SaveChangesAsync(ct);
            portfolioId = portfolio.Id;
        }

        // A Guid stored through a value converter. SQLite keeps it as text and would agree with
        // almost anything; SQL Server has a real uniqueidentifier column to disagree with.
        await using (var db = harness.NewContext())
        {
            var read = await db.Portfolios.AsNoTracking().FirstAsync(p => p.Id == portfolioId, ct);
            Check.True(read.Slug.Value == "sql-server-probe",
                "a strongly typed id and its slug converter work on SQL Server");
        }

        Check.Section("SQL Server / types SQLite does not really have");

        await using (var db = harness.NewContext())
        {
            var settings = SiteSettings.Create(portfolioId, "Onise Tsotskhalashvili").Value;
            settings.UpdateIndexing(RobotsPolicy.Deny, false, "folio.ge");
            settings.SetTimeZone("Asia/Tbilisi");

            db.SiteSettings.Add(settings);
            await db.SaveChangesAsync(ct);
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.SiteSettings.AsNoTracking().FirstAsync(s => s.PortfolioId == portfolioId, ct);

            // SQLite has no bool: it stores 0 and 1 in an integer and is happy either way. SQL
            // Server has a bit column, which is where a mis-mapped flag would actually surface.
            Check.True(!read.IndexingEnabled, "a bool round-trips through a real bit column");
            Check.True(read.Robots == RobotsPolicy.Deny, "an enum round-trips through a real int column");
        }

        var storedType = await harness.ScalarAsync(
            "SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS "
            + "WHERE TABLE_NAME = 'SiteSettings' AND COLUMN_NAME = 'IndexingEnabled'");

        Check.True(storedType as string == "bit",
            $"and the column really is a bit, not something SQLite would have tolerated (got {storedType})");

        var hostLength = await harness.ScalarAsync(
            "SELECT CHARACTER_MAXIMUM_LENGTH FROM INFORMATION_SCHEMA.COLUMNS "
            + "WHERE TABLE_NAME = 'SiteSettings' AND COLUMN_NAME = 'CanonicalHost'");

        Check.True(hostLength is 253,
            $"the max length in the configuration reached the actual column (got {hostLength})");

        Check.Section("SQL Server / timestamps and JSON");

        await using (var db = harness.NewContext())
        {
            var redirect = Redirect.Create(portfolioId, "/old", "/new", 301, clock).Value;
            db.Redirects.Add(redirect);
            await db.SaveChangesAsync(ct);
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.Redirects.AsNoTracking().FirstAsync(r => r.PortfolioId == portfolioId, ct);

            // datetimeoffset(7) on SQL Server against SQLite's text. An offset lost here is a
            // timestamp that silently shifts by the server's timezone.
            Check.True(read.CreatedAt.Offset == clock.UtcNow.Offset,
                "a DateTimeOffset keeps its offset through datetimeoffset");
            Check.True(read.CreatedAt == clock.UtcNow,
                "and its exact instant, with no precision lost in the round trip");
        }

        await using (var db = harness.NewContext())
        {
            var page = Page.Create(
                portfolioId, PageKind.Privacy, Slug.Create("privacy").Value, "Privacy").Value;

            var body = Markdown.Create("Stored as JSON in an nvarchar(max) column.").Value;
            page.ReplaceBlocks(new ContentBlock[] { RichTextBlock.Create(0, body).Value });

            db.Pages.Add(page);
            await db.SaveChangesAsync(ct);
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.Pages.AsNoTracking().FirstAsync(p => p.PortfolioId == portfolioId, ct);

            Check.True(read.Blocks.Count == 1 && read.Blocks[0] is RichTextBlock,
                "a JSON block column rehydrates through the domain factory on SQL Server too");
        }

        Check.Section("SQL Server / constraints that SQLite lets through");

        // The unique index is the one that matters here: SQLite compares strings case-sensitively
        // by default and SQL Server does not, so a duplicate slug can be caught in one and not
        // the other. This asserts the index exists and is unique on the provider that deploys.
        var uniqueSlug = await harness.ScalarAsync(
            "SELECT COUNT(*) FROM sys.indexes i "
            + "JOIN sys.objects o ON o.object_id = i.object_id "
            + "WHERE o.name = 'Portfolios' AND i.is_unique = 1 AND i.name LIKE '%Slug%'");

        Check.True(uniqueSlug is int and > 0,
            $"the portfolio slug carries a unique index on SQL Server (found {uniqueSlug})");

        await using (var db = harness.NewContext())
        {
            var duplicate = Portfolio.Create(
                UserId.New(), Slug.Create("sql-server-probe").Value,
                Profile.Create("Someone Else", "Developer").Value,
                ContactInfo.Create(EmailAddress.Create("other@example.com").Value).Value).Value;

            db.Portfolios.Add(duplicate);

            var refused = false;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                refused = true;
            }

            Check.True(refused, "and a second portfolio on the same slug is refused by the database");
        }

        Check.Section("SQL Server / the query SQLite cannot vouch for");

        // Search is the one read whose SQL got materially harder, and every test of it runs on
        // SQLite. Three correlated EXISTS subqueries, each comparing two strongly typed ids that
        // reach the database through value converters, and each calling LIKE with an ESCAPE - if
        // any part of that does not translate, EF Core throws at runtime on the provider that
        // deploys and on no other. ADR-19 exists because exactly this gap once shipped.
        await using (var db = harness.NewContext())
        {
            var csharp = Technology.Create("C#", "csharp", TechCategory.Language).Value;
            db.Technologies.Add(csharp);

            var item = WorkItem.Create(portfolioId, "Ability Forge",
                "A twin-stick prototype with a shared ability registry.",
                Slug.Create("ability-forge-sqlserver").Value,
                DateRange.Create(new DateOnly(2026, 1, 1), null).Value,
                new[] { DisciplineId.New() }).Value;

            item.SetCover(MediaId.New());
            item.ReplaceBlocks(new ContentBlock[]
            {
                RichTextBlock.Create(0, Markdown.Create("## A page with words on it.").Value).Value
            });
            item.SetFacet(CodeFacet.Create(new[] { csharp.Id }).Value);
            Check.Ok(item.Publish(clock), "a work item publishes on SQL Server");

            db.WorkItems.Add(item);
            await db.SaveChangesAsync(ct);
        }

        await using (var db = harness.NewContext())
        {
            var index = new Folio.Infrastructure.Search.SqlSearchIndex(db);

            // "C#" appears in no title and no summary here. If this returns the item, all three
            // EXISTS clauses translated and ran as SQL on a real server.
            var byTechnology = await index.Search(
                portfolioId, "C#", Folio.Application.Common.PageRequest.Default, ct);

            Check.True(byTechnology.Items.Any(h => h.Title == "Ability Forge"),
                "the widened search predicate translates and runs on SQL Server, not only on SQLite");

            // The provider difference that matters: on SQL Server "[" opens a character class and
            // on SQLite it does not. Asserting it here is the only place the deployed behaviour is
            // actually observed rather than assumed from the SQLite result.
            var bracket = await index.Search(
                portfolioId, "[A-Z]bility", Folio.Application.Common.PageRequest.Default, ct);

            Check.True(bracket.TotalCount == 0,
                $"and a bracket is escaped into a character on the provider where it is not one ({bracket.TotalCount} hits)");

            var wildcards = await index.Search(
                portfolioId, "%%", Folio.Application.Common.PageRequest.Default, ct);

            Check.True(wildcards.TotalCount == 0,
                $"and a wildcard term cannot list the whole corpus ({wildcards.TotalCount} hits)");
        }

        Check.Section("SQL Server / migrations roll back as well as forward");

        // BUILD-PLAN P8. Last in the file on purpose: it empties the database, and every
        // section above reads data this would destroy.
        //
        // BUILD-PLAN P8. A migration nobody has ever reversed is a deploy with no way out: the
        // rollback plan in DEPLOYMENT.md says "run the previous image", and that is only true if
        // the schema can go back to what the previous image expects.
        //
        // Down to zero and up again, on the same database, in the same run. Anything the Down
        // methods forgot to drop makes the second Up fail on an object that already exists -
        // which is exactly the failure a real rollback would hit at the worst possible moment.
        await using (var db = harness.NewContext())
        {
            var all = db.Database.GetMigrations().ToList();

            var migrator = db.Database.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("0", ct);

            var afterDown = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
            Check.True(afterDown.Count == 0,
                $"every migration reverses cleanly ({afterDown.Count} left applied)");

            var tablesLeft = await harness.ScalarAsync(
                "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES "
                + "WHERE TABLE_TYPE = 'BASE TABLE' AND TABLE_NAME <> '__EFMigrationsHistory'");

            Check.True(tablesLeft is 0,
                $"and leaves no table behind (found {tablesLeft})");

            await migrator.MigrateAsync(null, ct);

            var afterUp = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
            Check.True(afterUp.Count == all.Count,
                $"and the whole set applies again onto the emptied database ({afterUp.Count} of {all.Count})");
        }
    }

    /// <summary>
    /// The migration type names in one set, without their timestamps: the two providers scaffold
    /// at different moments, so the timestamps differ and the names are what must agree.
    /// </summary>
    private static List<string> MigrationNames(System.Reflection.Assembly? assembly) =>
        assembly is null
            ? new List<string>()
            : assembly.GetTypes()
                .Where(t => t is { IsAbstract: false }
                            && typeof(Microsoft.EntityFrameworkCore.Migrations.Migration).IsAssignableFrom(t))
                .Select(t => t.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();

    private static System.Reflection.Assembly? LoadSet(string name)
    {
        try
        {
            return System.Reflection.Assembly.Load(name);
        }
        catch (Exception ex) when (ex is System.IO.FileNotFoundException or BadImageFormatException)
        {
            return null;
        }
    }
}
