using Folio.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Folio.Guardrails;

/// <summary>
/// Boots the real API in-memory: the real composition root, the real EF model, the real
/// endpoint table. Every startup failure this project has hit — an unmapped id, a duplicate
/// TPH property, a missing registration — surfaces here on the first line of the run rather
/// than in production.
/// </summary>
public sealed class FolioAppFactory : WebApplicationFactory<ApiAssemblyMarker>
{
    private readonly string _database = $"Data Source=folio-guardrails-{Guid.NewGuid():N}.db";
    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly Action<IServiceCollection>? _services;

    /// <summary>
    /// The harness every rule shares.
    /// </summary>
    public FolioAppFactory() : this(null, null) { }

    /// <summary>
    /// A harness of its own, for a rule that needs the application configured differently from
    /// the shared one - a rate limit set low enough to hit, a storage that can be held open, a
    /// database that can be taken away. Each such rule boots its own copy rather than bending the
    /// shared one, because a setting that one section lowers is a setting every later section
    /// then trips over.
    /// </summary>
    /// <param name="settings">Configuration keys applied after the defaults below, so they win.</param>
    /// <param name="services">Registrations applied after the application's own, so they win too.</param>
    public FolioAppFactory(
        IReadOnlyDictionary<string, string>? settings, Action<IServiceCollection>? services = null)
    {
        _settings = settings ?? new Dictionary<string, string>();
        _services = services;
    }

    /// <summary>The secret the webhook section presents; the one in the host's configuration.</summary>
    public const string TelegramWebhookSecret = "guardrails-telegram-secret";

    /// <summary>The HMAC key the ops section signs its deliveries with.</summary>
    public const string OpsWebhookSecret = "guardrails-ops-secret";

    /// <summary>Everything the application asked Telegram to do, so the section can read it back.</summary>
    public RecordingTelegramClient Telegram { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // WebApplicationFactory guesses the content root as <solution>/<assembly name>, which is
        // wrong for any repository that keeps projects under src/. Resolving it explicitly is
        // both correct and immune to how the tests happen to be launched.
        builder.UseContentRoot(ApiContentRoot());

        // Wrapped from outside so the application is unaware of it. What this measures is not an
        // assertion but the ground the assertions stand on.
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter, EndpointRecorder>();

            // The real sender, the real processor, the real use cases; only the wire is a notebook.
            services.RemoveAll<Folio.Infrastructure.Notifications.ITelegramClient>();
            services.AddSingleton<Folio.Infrastructure.Notifications.ITelegramClient>(Telegram);

            // The screening use case and endpoint are real; the model's judgement is a script.
            services.RemoveAll<Folio.Application.Abstractions.IFeedbackModerator>();
            services.AddSingleton<Folio.Application.Abstractions.IFeedbackModerator, ScriptedFeedbackModerator>();
            services.RemoveAll<Folio.Application.Abstractions.IRepositoryReader>();
            services.AddSingleton<Folio.Application.Abstractions.IRepositoryReader, ScriptedRepositoryReader>();
        });

        // Open, so the webhook can be driven. The gate's other two answers are proved without a
        // host, because a second application for one configuration value is not worth booting.
        builder.UseSetting("Telegram:WebhookSecret", TelegramWebhookSecret);
        builder.UseSetting("Ops:WebhookSecret", OpsWebhookSecret);

        // Development, because the actor header stands in for authentication until stage 3.
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Folio", _database);
        builder.UseSetting("Database:Provider", "Sqlite");

        // No mail leaves this machine, whatever the developer running it has configured.
        //
        // The harness boots the real Program in Development, which means it reads user-secrets -
        // so the moment an SMTP host was set for local testing, every run of this suite began
        // sending real mail. The CV rate-limit section alone posts three requests, each of which
        // mints a link and mails it, so seven runs put twenty-one messages through a live relay
        // addressed to flood0@example.com and friends. With production credentials in those
        // secrets that is quota, and it is a sending reputation spent on addresses that hard
        // bounce.
        //
        // Blanked rather than trusted to be absent: EmailSender treats an unset host as "not
        // configured" and returns without sending, which is exactly the behaviour a test run
        // wants and is asserted below in its own right.
        builder.UseSetting("Email:Host", string.Empty);
        builder.UseSetting("Email:From", string.Empty);
        builder.UseSetting("Email:User", string.Empty);
        builder.UseSetting("Email:Password", string.Empty);

        // The dispatcher would race the assertions; the outbox itself is covered elsewhere.
        builder.UseSetting("Outbox:Enabled", "false");

        // Raised, not disabled. The suite signs in a dozen times across its sections, and the
        // production five-per-five-minutes would have every later assertion pass on a 429 - which
        // is the same answer a working system and a broken one both give. The limiter itself is
        // proved at its configured value in its own section.
        builder.UseSetting("RateLimits:Credentials:PermitLimit", "200");

        // The same reasoning for the feedback window. The walkthrough posts to the form more than
        // five times - a testimonial, a question, and the bot checks that refuse before the handler
        // and still spend a permit - and the sliding window is proved at a small limit on its own
        // harness, in RateLimitShapeTests.
        builder.UseSetting("RateLimits:Feedback:PermitLimit", "200");

        // And the assistant's bucket: the walkthrough talks to it from several sections - the
        // tools, the stream, the handoff, the owner's copilot, Telegram - well past twenty
        // messages a minute from one address. The bucket is proved at its real size on its own
        // harness in RateLimitShapeTests.
        builder.UseSetting("RateLimits:Assistant:TokenLimit", "500");
        builder.UseSetting("RateLimits:Assistant:TokensPerPeriod", "500");

        // Public 404s are cached for a minute in production and the eviction that clears them
        // rides the outbox, which is switched off here - so a draft read once before it was
        // published would stay a 404 for every later section. Off in the shared harness; proved
        // on its own in NegativeCacheTests.
        builder.UseSetting("OutputCache:NegativeSeconds", "0");

        // Quiet, and no log files left behind by a test run.
        // ARCHITECTURE 06's budgets are only budgets when something counts. Enabled here and
        // nowhere else: the count is an implementation detail, not something to publish.
        builder.UseSetting("Diagnostics:ExposeQueryCount", "true");

        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("Serilog:WriteTo:1:Name", "Console");

        foreach (var (key, value) in _settings) builder.UseSetting(key, value);
        if (_services is not null) builder.ConfigureServices(_services);
    }

    private static string ApiContentRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        if (directory is null)
            throw new InvalidOperationException(
                $"Could not locate Folio.sln above '{AppContext.BaseDirectory}'. " +
                "The guardrails suite resolves the API content root relative to the solution.");

        var api = Path.Combine(directory.FullName, "src", "Folio.Api");

        if (!Directory.Exists(api))
            throw new InvalidOperationException($"Expected the API project at '{api}'.");

        return api;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing) return;

        // Without this the delete below always fails: the pool keeps a handle on the file, the
        // catch swallows the exception, and the run leaves its database behind. Eighty-two of
        // them had collected before anybody counted.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var file = _database.Replace("Data Source=", string.Empty);
        var path = Path.Combine(ApiContentRoot(), file);

        foreach (var candidate in new[] { file, path })
        {
            try { if (File.Exists(candidate)) File.Delete(candidate); }
            catch { /* a locked temp file is not worth failing a green run over */ }
        }
    }
}
