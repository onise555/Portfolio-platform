using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Api.Infrastructure;

/// <summary>
/// What <c>/healthz/ready</c> actually asks the database.
///
/// <para>A named method rather than a lambda in the composition root, so it can be run against a
/// database that has never been migrated. That is the case it exists for, and it is not a case the
/// application can reach on its own: the guardrail suite runs against a migrated schema, and so
/// does every developer.</para>
///
/// <para><b>What it replaced.</b> <c>AddDbContextCheck</c>'s default is <c>CanConnectAsync</c>,
/// which on SQLite opens the file - and creates it when it is missing. So readiness answered 200
/// against a database with no tables in it at all. Found on the first Production start this
/// repository has ever had: the process came up, the endpoint said healthy, and every background
/// service was in a crash loop on <c>no such table: Outbox</c>.</para>
///
/// <para>DEPLOYMENT.md §1 names this endpoint as the thing a deploy waits on before sending
/// traffic, precisely because "a startup cannot tell a missing schema from a healthy one". It
/// could not tell either, so the gate would have opened on an unmigrated database and the first
/// real request would have been the thing that found out.</para>
///
/// <para>Pending migrations rather than a probe query, because it answers the harder question as
/// well: a database one migration behind the code is not ready either, and that is exactly the
/// state a deploy is in between the new image starting and the migration finishing.</para>
/// </summary>
public static class ReadinessProbe
{
    public static async Task<bool> SchemaIsCurrent(FolioDbContext db, CancellationToken ct) =>
        !(await db.Database.GetPendingMigrationsAsync(ct)).Any();
}
