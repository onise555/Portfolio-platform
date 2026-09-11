using Folio.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Folio.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// Resolves every handler from the real container. A use case whose repository was never
/// registered compiles perfectly and fails on the first request that reaches it — usually in
/// production, usually on the least-used endpoint. Here it fails on line one of the test run.
/// </summary>
public static class ContainerRules
{
    public static void Run(FolioAppFactory app)
    {
        Check.Section("Composition root");

        var assembly = typeof(ICommandHandler<,>).Assembly;
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;

        var closed = new List<Type>();
        foreach (var type in assembly.GetTypes().Where(t => t is { IsAbstract: false, IsGenericTypeDefinition: false }))
        {
            foreach (var iface in type.GetInterfaces().Where(i => i.IsGenericType))
            {
                var definition = iface.GetGenericTypeDefinition();
                if (definition == typeof(ICommandHandler<,>) || definition == typeof(IQueryHandler<,>))
                    closed.Add(iface);
            }
        }

        var failures = new List<string>();
        foreach (var iface in closed.Distinct())
        {
            try
            {
                var resolved = services.GetRequiredService(iface);
                if (resolved is null) failures.Add($"{iface.Name}: resolved to null");
            }
            catch (Exception ex)
            {
                failures.Add($"{iface.GetGenericArguments()[0].Name}: {ex.GetType().Name} — {Trim(ex.Message)}");
            }
        }

        Check.True(failures.Count == 0,
            $"all {closed.Distinct().Count()} handlers resolve from the container"
            + (failures.Count == 0 ? "" : ":\n      " + string.Join("\n      ", failures.Take(8))));

        // The decorator is opt-out-proof only if it is actually in the chain.
        var sample = services.GetRequiredService<ICommandHandler<Folio.Application.Portfolios.CreatePortfolioCommand, Guid>>();
        Check.True(sample.GetType().Name.StartsWith("LoggingCommandHandler", StringComparison.Ordinal),
            $"handlers are wrapped in the logging decorator (got {sample.GetType().Name})");

        EveryEventIsHeard(services);
        EveryNotificationKindCanHappen(services);
        NoMailLeavesTheTestRun(services);
        ReadinessRefusesAnUnmigratedDatabase();
    }

    /// <summary>
    /// Domain events that are deliberately raised with nothing listening, and why. The reason is
    /// required for the same purpose it is required in <see cref="ReachabilityRules"/>: a bare
    /// list of names is somewhere to put a gap and stop thinking about it.
    /// </summary>
    private static readonly Dictionary<string, string> Unheard = new(StringComparer.Ordinal)
    {
        ["UserRegistered"] =
            "There is a sender - the password reset goes out by mail - so what is missing is not "
            + "the means but the message: no specification says what a welcome note should say, "
            + "and inventing one is not this file's decision. Raised now so the history is "
            + "complete rather than starting on the day someone writes the handler.",
    };

    /// <summary>
    /// Every domain event either has a subscriber or is on the list above.
    ///
    /// <para>The failure this exists for is not hypothetical and not rare: six of eleven events
    /// were raised with nothing listening, including three rows of SPEC 6.1's own cache table. It
    /// is invisible by construction - the event is defined, raised, serialised and written to the
    /// outbox exactly as a working one would be, and the only difference is that the dispatcher
    /// finds no handler and moves on. Nothing throws. Nothing logs. The feature simply does not
    /// happen.</para>
    ///
    /// <para>The worse half is the one this was written after: an aggregate method that raises no
    /// event at all. Unpublish and Archive both took content off the public web and announced
    /// nothing, so every cache went on serving it. A check on raised-but-unheard events would not
    /// have caught that - but it is the same blind spot, and this is the half a test can see.</para>
    /// </summary>
    /// <summary>
    /// Notification kinds nothing can raise yet, and why. Same contract as <see cref="Unheard"/>:
    /// the gap is allowed, the silence about it is not.
    /// </summary>
    private static readonly Dictionary<string, string> Unraisable = new(StringComparer.Ordinal)
    {
        ["HighIntentVisitor"] =
            "Needs a definition of intent - repeat visits, time on a case study, a CV download - "
            + "and there is no analytics pipeline to compute one from. The kind is kept because "
            + "SPEC 5 names it and the routing already works; nothing raises it.",
        ["ChatHandoff"] =
            "The assistant can record a pending action, but nothing yet decides that a "
            + "conversation should reach a person.",
        ["BuildFailed"] =
            "About the deployment pipeline rather than the portfolio, and this application is not "
            + "the thing that knows a build failed.",
    };

    /// <summary>
    /// Every notification kind either has a handler that can produce it, or a stated reason it
    /// cannot happen yet.
    ///
    /// <para>Five of the seven kinds could never be raised by anything in this system, and the
    /// owner could still set channels, quiet hours and an urgency floor for all seven. Those are
    /// preferences over an event that does not exist: configured carefully, saved correctly, and
    /// permanently inert. Nothing failed, nothing logged, and the settings page looked complete -
    /// which is the same shape as a field nothing reads, wearing different clothes.</para>
    ///
    /// <para>The allowance list is the deliverable here as much as the check. Five entries with
    /// reasons is a decision somebody signed; five switches that do nothing is an accident.</para>
    /// </summary>
    private static void EveryNotificationKindCanHappen(IServiceProvider services)
    {
        Check.Section("Composition root / every notification kind can actually happen");

        var kinds = Enum.GetNames<Folio.Domain.Notifications.NotificationKind>().ToHashSet(StringComparer.Ordinal);

        Check.True(kinds.Count > 0, $"the domain declares {kinds.Count} notification kind(s)");

        var produced = services.GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
            .OfType<Folio.Infrastructure.Notifications.NotificationHandler>()
            .Select(h => h.Produces.ToString())
            .ToHashSet(StringComparer.Ordinal);

        Check.True(produced.Count > 0,
            $"the container reports {produced.Count} kind(s) something can raise");

        var inert = kinds.Where(k => !produced.Contains(k) && !Unraisable.ContainsKey(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        Check.True(inert.Count == 0,
            inert.Count == 0
                ? "every notification kind is either raised by a handler or says why it cannot be"
                : "the owner can configure these kinds and nothing will ever raise one - "
                  + string.Join(", ", inert));

        var stale = Unraisable.Keys.Where(k => produced.Contains(k) || !kinds.Contains(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        Check.True(stale.Count == 0,
            stale.Count == 0
                ? $"and the {Unraisable.Count} allowance(s) still describe kinds nothing raises"
                : "these allowances no longer describe the system - " + string.Join(", ", stale));
    }

    private static void EveryEventIsHeard(IServiceProvider services)
    {
        Check.Section("Composition root / every event is heard");

        var events = typeof(Folio.Domain.Common.IDomainEvent).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false }
                        && typeof(Folio.Domain.Common.IDomainEvent).IsAssignableFrom(t))
            .Select(t => t.Name)
            .ToHashSet(StringComparer.Ordinal);

        Check.True(events.Count > 10, $"the domain was walked and reports {events.Count} events");

        var heard = services.GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
            .Select(h => h.EventType)
            .ToHashSet(StringComparer.Ordinal);

        Check.True(heard.Count > 0, $"the container reports {heard.Count} subscribed event types");

        var silent = events.Where(e => !heard.Contains(e) && !Unheard.ContainsKey(e))
            .OrderBy(e => e, StringComparer.Ordinal)
            .ToList();

        Check.True(silent.Count == 0,
            silent.Count == 0
                ? "every domain event either has a subscriber or a stated reason for having none"
                : "these events are raised and nothing listens, so the work they were meant to "
                  + "trigger silently does not happen - " + string.Join(", ", silent));

        // A handler subscribed to a name no event carries never fires, and reads as coverage.
        var orphans = heard.Where(h => !events.Contains(h))
            .OrderBy(h => h, StringComparer.Ordinal)
            .ToList();

        Check.True(orphans.Count == 0,
            orphans.Count == 0
                ? "no handler waits on an event type the domain does not raise"
                : "these handlers subscribe to events that do not exist - " + string.Join(", ", orphans));

        var stale = Unheard.Keys.Where(e => heard.Contains(e) || !events.Contains(e))
            .OrderBy(e => e, StringComparer.Ordinal)
            .ToList();

        Check.True(stale.Count == 0,
            stale.Count == 0
                ? "no allowance is kept for an event that now has a subscriber or no longer exists"
                : $"these allowances are out of date - {string.Join(", ", stale)}");
    }

    private static string Trim(string message)
    {
        var line = message.Split('\n')[0];
        return line.Length <= 140 ? line : line[..137] + "...";
    }

    /// <summary>
    /// A test run sends no mail, whatever the machine it runs on has configured.
    ///
    /// <para>The harness boots the real Program in Development, so it reads user-secrets. Setting
    /// an SMTP host there to try the notifications by hand was enough to make every subsequent run
    /// of this suite send real messages: the CV rate-limit section posts three requests, each of
    /// which mints a link and mails it, so twenty-one messages went through a live relay addressed
    /// to flood0@example.com and friends before anybody noticed. With production credentials in
    /// those secrets that is quota spent and a sending reputation spent on addresses that hard
    /// bounce - which is the precise failure <c>DnsEmailDeliverability</c> exists to prevent.</para>
    ///
    /// <para>The factory blanks the settings; this is the check that it still does. A default that
    /// depends on nobody having configured anything is not a default.</para>
    /// </summary>
    private static void NoMailLeavesTheTestRun(IServiceProvider services)
    {
        Check.Section("Composition root / a test run sends no mail");

        var email = services
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<
                Folio.Infrastructure.Notifications.EmailOptions>>().Value;

        Check.True(!email.IsConfigured,
            !email.IsConfigured
                ? "the harness reports email as unconfigured, so the sender returns without "
                  + "opening a connection"
                : $"this run would send mail through {email.Host} - a suite that posts to the CV "
                  + "endpoint mails a link for every request it makes");
    }


    /// <summary>
    /// Readiness refuses a database that has not been migrated.
    ///
    /// <para>The first Production start this repository ever had came up healthy against a
    /// database with no tables in it. AddDbContextCheck's default is CanConnectAsync, which on
    /// SQLite opens the file and creates it when it is missing - so the endpoint a deploy waits on
    /// before sending traffic would have opened the gate, and the first real request would have
    /// been what found out.</para>
    ///
    /// <para>Run against a database of its own rather than through HTTP, because the harness and
    /// every developer machine have a migrated schema. The unmigrated case is the one this is
    /// about, and it cannot be reached by asking the running application.</para>
    /// </summary>
    private static void ReadinessRefusesAnUnmigratedDatabase()
    {
        Check.Section("Composition root / readiness can tell a missing schema from a healthy one");

        var file = Path.Combine(Path.GetTempPath(), $"folio-readiness-{Guid.NewGuid():N}.db");

        try
        {
            // The migrations assembly, named the way Program.cs names it. Without it EF looks for
            // migrations beside the DbContext, finds none, and reports nothing pending - which is
            // "ready" for the same wrong reason the old check was ready. The first version of this
            // test did exactly that and passed an unmigrated database.
            var options = new DbContextOptionsBuilder<
                    Folio.Infrastructure.Persistence.FolioDbContext>()
                .UseSqlite($"Data Source={file}",
                    o => o.MigrationsAssembly(
                        Folio.Infrastructure.Persistence.FolioDbContextFactory.SqliteMigrations))
                .Options;

            // The file has to exist and be empty, which is the state Production was actually in:
            // something had already opened a connection, so SQLite created it. With no file at all
            // even CanConnectAsync says no, and a test in that state passes whichever check is
            // wired - which is what the first version of this did.
            using (var made = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file}"))
            {
                made.Open();
            }

            using (var empty = new Folio.Infrastructure.Persistence.FolioDbContext(options))
            {
                var ready = Folio.Api.Infrastructure.ReadinessProbe
                    .SchemaIsCurrent(empty, CancellationToken.None).GetAwaiter().GetResult();

                Check.True(!ready,
                    !ready
                        ? "a database that has never been migrated is not ready"
                        : "an unmigrated database reports ready - the deploy gate opens on a "
                          + "schema that does not exist, and the first request is what finds out");
            }

            using (var migrated = new Folio.Infrastructure.Persistence.FolioDbContext(options))
            {
                migrated.Database.Migrate();

                var ready = Folio.Api.Infrastructure.ReadinessProbe
                    .SchemaIsCurrent(migrated, CancellationToken.None).GetAwaiter().GetResult();

                // The other half. A check that refused everything would pass the assertion above
                // for entirely the wrong reason, and no deploy would ever be allowed to proceed.
                Check.True(ready, "and the same database is ready once the migrations are applied");
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var leftover in Directory.EnumerateFiles(
                         Path.GetDirectoryName(file)!, Path.GetFileName(file) + "*"))
                try { File.Delete(leftover); } catch (IOException) { /* a temp file is not a finding */ }
        }
    }

}
