namespace Folio.Api.Infrastructure;

/// <summary>
/// SPEC 9's Sentry row, under ADR-25: registered when <c>Sentry:Dsn</c> names somewhere to send
/// to, and absent from the container otherwise.
///
/// <para>Absent, not merely idle. The SDK is content to run with no DSN and drop everything,
/// but that leaves a hub, a middleware and a logging provider in every request's path doing
/// nothing - and a container that holds a service nobody configured is how "is Sentry on?"
/// becomes a question with two answers. The gate is one line so the decision is readable from
/// one place and testable without booting anything.</para>
///
/// <para>What is sent is bounded the same way the logs are: no personal data by default. The
/// request logging keeps the client's address out, the audit log records names and never values,
/// and an error tracker that attached the user's address to every event would undo both.</para>
/// </summary>
public static class SentryGate
{
    public static bool IsEnabled(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["Sentry:Dsn"]);

    public static WebApplicationBuilder AddFolioSentry(this WebApplicationBuilder builder)
    {
        if (!IsEnabled(builder.Configuration)) return builder;

        builder.WebHost.UseSentry(options =>
        {
            // The rest of the section - Environment, Release, TracesSampleRate - binds from
            // configuration through the SDK's own binding; these two are decisions, not settings.
            options.SendDefaultPii = false;
            options.MinimumEventLevel = LogLevel.Error;
        });

        return builder;
    }
}
