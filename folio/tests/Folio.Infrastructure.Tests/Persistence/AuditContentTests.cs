using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// What the audit log actually records, rather than that it records.
///
/// <para>The security registry marks the audit log present and correct — "records what changed,
/// not the values, which is right". Nothing checked what the list of changed property names
/// contains, and it is a list assembled after four other interceptors have already written to the
/// same entity: the concurrency stamp and the updated-at timestamp are set on every single write,
/// by design, and both land in <c>ChangedProperties</c> alongside the one field somebody actually
/// edited.</para>
///
/// <para>That is not a correctness bug — the audit is still true. It is a legibility one, and an
/// audit log is read by a person under time pressure. Two mechanical names on every row, forever,
/// is the difference between "Seo" and "ConcurrencyStamp, SeoJson, UpdatedAtUtc".</para>
/// </summary>
public static class AuditContentTests
{
    public static async Task Run(SqliteHarness harness)
    {
        Check.Section("Audit / what a row actually says");

        var clock = new FixedClock();

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync();
            portfolio.UpdateSeo(SeoMetadata.Create("Audited title", "Audited description.").Value, clock);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var entry = await db.Set<Folio.Infrastructure.Audit.AuditEntry>()
                .Where(a => a.EntityType == nameof(Portfolio) && a.Action == "Modified")
                .OrderByDescending(a => a.Sequence)
                .FirstAsync();

            Check.True(entry.ChangedProperties is not null,
                "a modification records which properties moved");

            var names = (entry.ChangedProperties ?? string.Empty)
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .ToList();

            Check.True(names.Contains("Seo"),
                $"including the one that was edited (recorded: {entry.ChangedProperties})");

            // The two every write sets, which say nothing about what the write was for.
            Check.True(!names.Contains("ConcurrencyStamp"),
                "and not the concurrency stamp, which changes on every write by construction");
            Check.True(!names.Contains("UpdatedAtUtc"),
                "and not the timestamp, for the same reason - the row already carries when it happened");

            Check.True(!string.IsNullOrWhiteSpace(entry.EntityId), "the row identifies what was changed");
            Check.True(entry.At != default, "and when");
            Check.True(entry.ActorId == HarnessUser.Id, "and who did it");

            // The registry's own words: it records what changed, not the values. That is the
            // property that lets an audit log be kept for years and read by people who are not
            // entitled to the contents, and it is one careless `CurrentValue` away from being
            // false. Asserted by looking for the text that was actually written.
            var row = $"{entry.EntityType} {entry.Action} {entry.ChangedProperties} {entry.EntityId}";
            Check.True(!row.Contains("Audited title", StringComparison.Ordinal)
                       && !row.Contains("Audited description", StringComparison.Ordinal),
                "and none of the values that were written appear anywhere in the row");
        }
    }
}
