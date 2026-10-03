using Folio.Api.Infrastructure;
using Folio.TestKit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// SPEC 9's Sentry row under ADR-25: present with a DSN, absent without one.
///
/// <para>Absent is the half worth a rule. The SDK runs happily with no DSN and drops everything,
/// so a container that registered it regardless would look configured, log nothing, and send
/// nothing - which is indistinguishable from working until the day somebody needs the error it
/// swallowed. The harness has no DSN, so the real container is asked for the SDK's hub and must
/// not have one; the gate's decision is then checked both ways on configuration alone.</para>
/// </summary>
public static class SentryRules
{
    public static void Run(FolioAppFactory app)
    {
        Check.Section("Composition root / Sentry is registered only with a DSN");

        var configuration = app.Services.GetRequiredService<IConfiguration>();

        Check.True(!SentryGate.IsEnabled(configuration),
            "the harness configures no DSN, so the gate reports Sentry off");

        Check.True(app.Services.GetService<Sentry.IHub>() is null,
            app.Services.GetService<Sentry.IHub>() is null
                ? "and no Sentry hub is in the container - not idle, absent"
                : "a Sentry hub is registered with nowhere to send to: the SDK sits in every "
                  + "request's path dropping what it collects");

        var withDsn = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sentry:Dsn"] = "https://examplePublicKey@o0.ingest.sentry.io/0",
            })
            .Build();

        Check.True(SentryGate.IsEnabled(withDsn), "with a DSN the gate reports Sentry on");

        var blank = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Sentry:Dsn"] = "   " })
            .Build();

        Check.True(!SentryGate.IsEnabled(blank), "and a blank DSN counts as none, not as somewhere");
    }
}
