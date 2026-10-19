using System.Text.Json.Serialization;
using Folio.Api.Caching;
using Folio.Api.Common;
using Folio.Api.Endpoints;
using Folio.Api.Infrastructure;
using Folio.Application;
using Folio.Application.Abstractions;
using Folio.Infrastructure;
using Folio.Infrastructure.Content;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Serilog;

// A bootstrap logger captures failures that happen before configuration is read —
// without it, a bad connection string dies silently.
Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    const string PublishedContentPolicy = "published-content";

    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    // SPEC 9: error tracking, only when a DSN says where to send it.
    builder.AddFolioSentry();

    // ---- Composition root ---------------------------------------------------
    builder.Services.AddFolioApplication();

    var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
    var connectionString = builder.Configuration.GetConnectionString("Folio") ?? "Data Source=folio.db";

    builder.Services.AddFolioInfrastructure(options =>
    {
        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            options.UseSqlServer(connectionString,
                o => o.MigrationsAssembly(FolioDbContextFactory.SqlServerMigrations));
        else
            options.UseSqlite(connectionString,
                o => o.MigrationsAssembly(FolioDbContextFactory.SqliteMigrations));
    }, builder.Configuration);

    // Cookie authentication over the existing User aggregate. No second identity store: the
    // cookie holds a user id, and role and status are re-read per request so a suspension takes
    // effect at once. SameSite=Strict is also the current CSRF defence for state-changing calls.
    // The header the double-submit token travels in. Named for the convention Angular's own
    // HttpClient already implements, so the SPA needs no interceptor of its own.
    // The keys that sign the sign-in and antiforgery cookies, on the volume when the host names
    // one. Without it they live in the container's home and every redeploy signs everybody out;
    // the preflight says so outside Development.
    if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
        builder.Services.AddDataProtection()
            .SetApplicationName("Folio")
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath));

    builder.Services.AddAntiforgery(options =>
    {
        options.HeaderName = AntiforgeryMiddleware.HeaderName;
        options.Cookie.Name = ".Folio.Antiforgery";
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.HttpOnly = true;
    });

    builder.Services
        .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
            options.Cookie.Name = "folio.auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            // Always in production. In Development the cookie must also survive http, or the
            // only way to exercise an authenticated route locally is a header that bypasses
            // authentication entirely — which is how the guardrail suite ended up testing a
            // path production never takes.
            options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            // The session row's own lifetime, so a session the account screen lists is one whose
            // cookie can still be presented, and one it does not list cannot.
            options.ExpireTimeSpan = Folio.Domain.Users.SignInSession.Lifetime;
            options.SlidingExpiration = true;

            // An API answers with a status code. Redirecting to a login page would turn every
            // unauthenticated fetch into a confusing 200 containing HTML.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };

            // And the half that makes "changing your password signs out the other sessions" true.
            SecurityStampValidation.Wire(options);
        });

    builder.Services.AddAuthorization();

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
    builder.Services.AddScoped<IRequestPreconditions, HttpRequestPreconditions>();

    builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;

        // A member this API does not know is a mistake, and silence is the worst answer to it.
        // The case that made this a rule: CreateShareLinkRequest called its filter Disciplines
        // while every other request and DTO called it DisciplineIds, so a client that had learned
        // the convention sent disciplineIds, the member was dropped, and the API answered 201 with
        // an unfiltered link. On the endpoint whose whole job is narrowing what a stranger sees,
        // the failure was silent and in the direction of showing more.
        //
        // Refusing is worth the strictness here because nothing is deployed against this contract
        // yet, and because the alternative is a class of bug with no symptom: the request looks
        // accepted, the field is simply gone, and the wrongness shows up in what somebody else
        // sees. A typo answers 400 now, on the first call, naming the member.
        options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    });

    // A body or parameter the framework cannot read is thrown, in every environment, so it reaches
    // GlobalExceptionHandler and goes out as request.malformed naming the member. The framework
    // throws only in Development by default; elsewhere it answered a bare 400 with no code and no
    // word about what was wrong - so the refusal of an unknown member, the rule above, said
    // nothing in production while every test, all of which run in Development, saw it work.
    builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);

    // A JSON API has no reason to accept megabytes: cap the body before model binding runs.
    builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 25 * 1024 * 1024);

    // Debugging lever: every ProblemDetails the API returns is logged once, with the stable
    // error code and the route that produced it. Without this, a client reporting "it says
    // 400" leaves nothing in the log to search for.
    builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    {
        var problem = context.ProblemDetails;
        problem.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier);

        // A problem the framework wrote by itself - the challenge on an owner route, an address
        // no route matches, a method the address does not take - carries no code, and the client
        // branches on nothing else. It is given the one its status means, with the catalogue's
        // title and sentence, so it reads like every refusal a handler makes.
        if (!problem.Extensions.ContainsKey("code") && HttpErrors.ForStatus(problem.Status) is { } framework)
        {
            problem.Extensions["code"] = framework.Code;
            problem.Title = ApiResults.Describe(framework.Code).Title;
            problem.Detail ??= framework.Message;
        }

        var code = problem.Extensions.TryGetValue("code", out var value) ? value?.ToString() : "unknown";
        var logger = context.HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Folio.Api.Problems");

        logger.Log(
            problem.Status >= 500 ? LogLevel.Error : LogLevel.Information,
            "{Status} {Code} on {Method} {Path} (trace {TraceId})",
            problem.Status, code, context.HttpContext.Request.Method,
            context.HttpContext.Request.Path, context.HttpContext.TraceIdentifier);
    });
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
    builder.Services.AddFolioTelemetry(builder.Configuration);
    builder.Services.AddFolioRateLimiting(builder.Configuration);

    // Computed public responses are cached server-side and evicted by domain events rather
    // than by a timer, so they are both fast and never stale.
    builder.Services.AddOutputCache(options =>
    {
        options.AddPolicy(PublishedContentPolicy, policy => policy
            .Expire(TimeSpan.FromMinutes(10))
            // Every query key any cached route reads. SetVaryByQuery REPLACES the default "*",
            // so a key missing here is a key absent from the cache key: /cv also takes ?focus=,
            // and with only "lens" listed two readers asking for different disciplines shared one
            // body for ten minutes - the focus feature was invisible over HTTP while passing
            // every handler-level test. ?face= is the same lesson again: the CV speaks as a face.
            .SetVaryByQuery("lens", "focus", "lang", "face")
            .Tag(PublishedContentCacheEviction.PublicContentTag)
            // And the miss, last, so its word on a 404 is the last word. An endpoint carries one
            // policy - the middleware reads one - so the two are composed here, not stacked there.
            .AddPolicy<NegativeCachePolicy>());

        // SPEC 6.2: public 404s for a minute, against scanners. For every public group that caches
        // nothing else; the default policy is excluded so a 200 is left to its ETag. Zero switches
        // it off.
        options.AddPolicy(NegativeCachePolicy.PolicyName,
            policy => policy.AddPolicy<NegativeCachePolicy>(), excludeDefaultPolicy: true);
    });

    // The policy above is activated by type, so its length reaches it as bound options.
    builder.Services.Configure<NegativeCacheOptions>(builder.Configuration.GetSection("OutputCache"));

    builder.Services.AddScoped<IOutboxMessageHandler, WorkItemSnapshotWriter>();
    builder.Services.AddScoped<IOutboxMessageHandler, PortfolioSnapshotWriter>();
    builder.Services.AddScoped<IOutboxMessageHandler, ThemeSnapshotWriter>();
    builder.Services.AddScoped<IOutboxMessageHandler, WorkItemPublishedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, PortfolioPublishedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, PortfolioSlugChangedCacheEviction>();

    // The other half of SPEC 6.1's table. Each of these events was already raised and had
    // nothing listening, so a published testimonial, a new theme or an edited profile left every
    // cached surface showing what it said before.
    builder.Services.AddScoped<IOutboxMessageHandler, FeedbackPublishedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, ThemeChangedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, PresentationChangedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, ProfileUpdatedCacheEviction>();

    // The withdrawal half: taking content down has to reach the caches at least as promptly as
    // putting it up, and until these existed it did not reach them at all.
    builder.Services.AddScoped<IOutboxMessageHandler, PortfolioUnpublishedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, WorkItemUnpublishedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, WorkItemArchivedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, PortfolioContentChangedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, Folio.Infrastructure.Content.WorkItemDeletedReferenceCleanup>();

    // BUILD-PLAN U6. A sitemap says what exists; this says what just changed.
    builder.Services.AddScoped<IOutboxMessageHandler, Folio.Infrastructure.Seo.PublishedContentAnnouncer>();

    // Tagged so liveness and readiness can be answered separately: a database outage means the
    // instance is not ready to serve, not that the process is broken. Without the split an
    // orchestrator restarts a healthy process because something behind it is down.
    // The custom query is the whole check. AddDbContextCheck's default is CanConnectAsync, which
    // on SQLite opens the file - and creates it when it is missing - so it answered healthy
    // against a database with no tables in it at all. Found on the first Production start this
    // repository has ever had: the process came up, /healthz/ready said 200, and every background
    // service was in a crash loop on "no such table: Outbox".
    //
    // That is the exact failure DEPLOYMENT.md §1 says this endpoint exists to prevent - it is
    // what the deploy waits on before sending traffic, on the grounds that a startup "cannot tell
    // a missing schema from a healthy one". It could not tell either.
    //
    // Pending migrations rather than a probe query, because it answers the harder question too: a
    // database one migration behind the code is not ready, and that is the state a deploy is in
    // between the image starting and the migration bundle finishing.
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<FolioDbContext>("database", tags: new[] { "ready" },
            customTestQuery: ReadinessProbe.SchemaIsCurrent);

    // Behind a reverse proxy every request would otherwise carry the proxy's address, which
    // silently turns the per-IP rate limits into one global bucket — five password attempts per
    // five minutes for the whole internet rather than per caller. KnownProxies is configured
    // rather than assumed: an empty list means the headers are ignored, which fails closed.
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownProxies.Clear();
        options.KnownNetworks.Clear();

        foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
            if (System.Net.IPAddress.TryParse(proxy, out var address)) options.KnownProxies.Add(address);
    });

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Folio API",
            Version = "v1",
            Description = "Portfolio platform. Errors are ProblemDetails carrying a stable `code` field."
        });

        // The contract is generated so a client can be generated from it, and a client is only as
        // good as what the contract says. Without these two lines every property came out
        // optional and nullable - `fullName?: string | null` for a value the server never omits -
        // and the C# records, which state the distinction exactly, were the only place it lived.
        options.SupportNonNullableReferenceTypes();
        options.SchemaFilter<NonNullableIsRequiredFilter>();
    });
    builder.Services.AddSingleton<CompositionSchema>();

    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                     ?? new[] { "http://localhost:4200" })
        .AllowAnyHeader()
        .AllowAnyMethod()));

    var app = builder.Build();

    // Before anything is served. Configuration binds silently by design, and several defaults
    // here are correct on a laptop and wrong on a server without producing an error - so the
    // process refuses to start rather than serving a site whose sign-in cannot work.
    StartupPreflight.Verify(app);

    // ---- Pipeline -----------------------------------------------------------
    // First, and it has to be: everything after this reads the client address or scheme, and
    // reading them before the forwarded headers are applied reads the proxy instead of the caller.
    app.UseForwardedHeaders();

    // Outside the exception handler, so each request is logged once with the status the caller
    // really got. Inside it, every request the framework could not read - a body with a member this
    // API does not take, now thrown in every environment - and every request the client abandoned
    // went into the log at Error as "responded 500" with a stack trace, while the caller got a 400
    // or had already gone (499): over a thousand false errors on the verify instance in one
    // afternoon, burying the real ones. GlobalExceptionHandler logs a real fault itself.
    app.UseSerilogRequestLogging(options =>
        options.EnrichDiagnosticContext = (diagnostic, http) =>
        {
            // One correlation id per request, echoed to the client so a user can quote it.
            diagnostic.Set("TraceId", http.TraceIdentifier);

            // The client's IP address is deliberately not here. ARCHITECTURE 19 T12 states the
            // property plainly - "no IP is stored; country comes from a header, aggregated" - and
            // a request log is storage: it is written to a file, usually shipped onward, and kept
            // for as long as whoever runs the aggregator decided. It was worse than a general
            // privacy slip in this system's shape, because /s/{token} is a link sent to one named
            // person: a log line pairing that token with an address is the deanonymisation the
            // same section says does not happen.
            //
            // The same rule is already kept in two other places - the audit log records property
            // names and never values, and the EF tracing sets SetDbStatementForText = false so a
            // form's contents stay out of a trace. This was the third and it was inverted.
            //
            // The rate limiter still partitions on the address, which is fine and necessary: it
            // holds it in memory for a window and writes it nowhere.
        });

    app.UseExceptionHandler();
    app.UseStatusCodePages();
    // Before everything it measures. Enabled by configuration only: the count is an
    // implementation detail, and the guardrail suite is what turns it on.
    app.UseFolioQueryBudget(builder.Configuration.GetValue<bool>("Diagnostics:ExposeQueryCount"));
    app.UseFolioServerTiming();
    app.UseFolioSecurityHeaders();
    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();

    // After authorization, because it only applies to a request that carries a session - and
    // before the endpoints, because a refused one must never reach a handler.
    app.UseFolioAntiforgery();
    app.UseRateLimiter();
    app.UseOutputCache();

    // After authentication: a key is scoped to the actor, so there has to be one to scope it to.
    app.UseFolioIdempotency();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();

        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<FolioDbContext>().Database;

        // A SQLite file can name a folder that is not there yet - a fresh clone, a new verify
        // instance - and SQLite makes the file but never the folder: the API died at its first
        // query with "unable to open database file". The folder is made first.
        if (database.ProviderName?.Contains("Sqlite", StringComparison.Ordinal) == true)
        {
            var source = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = database.GetConnectionString() };
            if (source.TryGetValue("Data Source", out var file) && file is string path && path.Length > 0 && !path.StartsWith(':'))
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        }

        // Migrate when migrations exist; fall back to creating the schema when they do not, and
        // say so out loud. EnsureCreated cannot evolve a schema, so a silent fallback would
        // quietly become the reason a future model change destroys data.
        if (database.GetMigrations().Any())
        {
            // A development database left over from a migration lineage that no longer exists.
            // Regenerating the migration set - squashing it, or rebuilding it against a changed
            // model - gives every migration a new id, so EF sees none of the current set as
            // applied and tries to create the schema from scratch against tables that are already
            // there. What it says is 'table "AuditLog" already exists', which names neither the
            // cause nor the fix, and it is thrown before anything is served: the API does not
            // start at all, so Swagger is not missing, it was never reached.
            //
            // Caught here because the answer is easy and the message is not. In Development the
            // database holds nothing worth keeping; moving it aside is the whole fix.
            var applied = (await database.GetAppliedMigrationsAsync()).ToList();
            var orphaned = applied.Except(database.GetMigrations(), StringComparer.Ordinal).ToList();

            if (orphaned.Count > 0)
            {
                Log.Fatal(
                    "This database was built by {Count} migration(s) that no longer exist "
                    + "({Orphaned}). The migration set has been regenerated since, so EF cannot "
                    + "tell what is applied and will try to create tables that already exist. "
                    + "Move the development database aside; the next run rebuilds it.",
                    orphaned.Count, string.Join(", ", orphaned));

                throw new InvalidOperationException(
                    "The database was built by migrations that no longer exist: "
                    + string.Join(", ", orphaned)
                    + ". Move it aside and let the next run rebuild it.");
            }

            await database.MigrateAsync();
            Log.Information("Database schema is up to date ({Count} migrations applied).",
                (await database.GetAppliedMigrationsAsync()).Count());
        }
        else
        {
            await database.EnsureCreatedAsync();
            Log.Warning("No EF migrations found — the schema was created from the model. "
                        + "Run 'dotnet ef migrations add Initial' before deploying: "
                        + "EnsureCreated cannot update an existing database.");
        }

        app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
    }

    // Liveness answers "is this process running" and must not depend on anything external —
    // a database outage restarts nothing. Readiness answers "can it serve", and does.
    app.MapHealthChecks("/healthz/live", new HealthCheckOptions { Predicate = _ => false })
        .AllowAnonymous();

    app.MapHealthChecks("/healthz/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") })
        .AllowAnonymous();

    // Kept so existing probes and the guardrail suite do not break; /healthz/ready is the one to use.
    app.MapHealthChecks("/health").AllowAnonymous();

    app.MapUserEndpoints();
    app.MapPortfolioEndpoints();
    app.MapSchemaEndpoints();
    app.MapWorkEndpoints();
    app.MapFeedbackEndpoints();
    app.MapShareLinkEndpoints();
    app.MapMediaEndpoints();
    app.MapMediaUploadEndpoints();
    app.MapTaxonomyEndpoints();
    app.MapThreadEndpoints();
    app.MapContentSnapshotEndpoints();
    app.MapSiteEndpoints();
    app.MapAssistantEndpoints();
    app.MapCopilotEndpoints();
    app.MapCvRequestEndpoints();
    app.MapThemeEndpoints();
    app.MapTagEndpoints();
    app.MapSeoEndpoints();
    app.MapAuditEndpoints();
    app.MapOutboxEndpoints();
    app.MapAuthEndpoints();
    app.MapMediaFiles();
    app.MapErrorCatalogue();
    app.MapSearchEndpoints();
    app.MapVisitEndpoints();
    app.MapTelegramEndpoints();
    app.MapIntegrationEndpoints();
    app.MapOpsEndpoints();

    Log.Information("Folio API starting with the {Provider} provider.", provider);
    await app.RunAsync();
}
catch (IOException ex) when (ex.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
                             || ex.Message.Contains("Failed to bind", StringComparison.OrdinalIgnoreCase))
{
    // Almost always a second instance rather than a fault. Say so, instead of printing a
    // twenty-frame Kestrel stack trace that buries the one useful sentence.
    Log.Fatal("The address is already in use — Folio is most likely running already. "
              + "Stop the other instance, or set a different port with "
              + "'dotnet run --project src/Folio.Api --urls https://localhost:7200'.");
    return 1;
}
catch (Exception ex)
{
    Log.Fatal(ex, "Folio API terminated unexpectedly during startup.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// The entry point returns int because the bind-failure path exits with 1; the normal path
// only gets here after the host has stopped, which is a clean shutdown.
return 0;
