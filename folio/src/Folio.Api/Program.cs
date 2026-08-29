using System.Text.Json.Serialization;
using Folio.Api.Caching;
using Folio.Api.Common;
using Microsoft.AspNetCore.Authentication.Cookies;
using Folio.Application.Abstractions;
using Folio.Api.Endpoints;
using Folio.Api.Infrastructure;
using Folio.Application;
using Folio.Infrastructure;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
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

    // ---- Composition root ---------------------------------------------------
    builder.Services.AddFolioApplication();

    var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
    var connectionString = builder.Configuration.GetConnectionString("Folio") ?? "Data Source=folio.db";

    builder.Services.AddFolioInfrastructure(options =>
    {
        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            options.UseSqlServer(connectionString);
        else
            options.UseSqlite(connectionString);
    }, builder.Configuration);

    // Cookie authentication over the existing User aggregate. No second identity store: the
    // cookie holds a user id, and role and status are re-read per request so a suspension takes
    // effect at once. SameSite=Strict is also the current CSRF defence for state-changing calls.
    builder.Services
        .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
            options.Cookie.Name = "folio.auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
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
        });

    builder.Services.AddAuthorization();

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

    builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

    // A JSON API has no reason to accept megabytes: cap the body before model binding runs.
    builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 25 * 1024 * 1024);

    // Debugging lever: every ProblemDetails the API returns is logged once, with the stable
    // error code and the route that produced it. Without this, a client reporting "it says
    // 400" leaves nothing in the log to search for.
    builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    {
        var problem = context.ProblemDetails;
        problem.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier);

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
    builder.Services.AddFolioRateLimiting();

    // Computed public responses are cached server-side and evicted by domain events rather
    // than by a timer, so they are both fast and never stale.
    builder.Services.AddOutputCache(options =>
        options.AddPolicy(PublishedContentPolicy, policy => policy
            .Expire(TimeSpan.FromMinutes(10))
            .SetVaryByQuery("lens")
            .Tag(PublishedContentCacheEviction.PublicContentTag)));

    builder.Services.AddScoped<IOutboxMessageHandler, WorkItemPublishedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, PortfolioPublishedCacheEviction>();
    builder.Services.AddScoped<IOutboxMessageHandler, PortfolioSlugChangedCacheEviction>();

    builder.Services.AddHealthChecks()
        .AddDbContextCheck<FolioDbContext>("database");

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Folio API",
            Version = "v1",
            Description = "Portfolio platform. Errors are ProblemDetails carrying a stable `code` field."
        });

        if (builder.Environment.IsDevelopment())
            options.OperationFilter<DevelopmentActorHeaderFilter>();
    });

    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                     ?? new[] { "http://localhost:4200" })
        .AllowAnyHeader()
        .AllowAnyMethod()));

    var app = builder.Build();

    // ---- Pipeline -----------------------------------------------------------
    app.UseExceptionHandler();
    app.UseStatusCodePages();
    app.UseFolioSecurityHeaders();
    app.UseSerilogRequestLogging(options =>
        options.EnrichDiagnosticContext = (diagnostic, http) =>
        {
            // One correlation id per request, echoed to the client so a user can quote it.
            diagnostic.Set("TraceId", http.TraceIdentifier);
            diagnostic.Set("ClientIp", http.Connection.RemoteIpAddress?.ToString());
        });
    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();
    app.UseOutputCache();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();

        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<FolioDbContext>().Database;

        // Migrate when migrations exist; fall back to creating the schema when they do not, and
        // say so out loud. EnsureCreated cannot evolve a schema, so a silent fallback would
        // quietly become the reason a future model change destroys data.
        if (database.GetMigrations().Any())
        {
            database.Migrate();
            Log.Information("Database schema is up to date ({Count} migrations applied).",
                database.GetAppliedMigrations().Count());
        }
        else
        {
            database.EnsureCreated();
            Log.Warning("No EF migrations found — the schema was created from the model. "
                        + "Run 'dotnet ef migrations add Initial' before deploying: "
                        + "EnsureCreated cannot update an existing database.");
        }

        app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
    }

    app.MapHealthChecks("/health");

    app.MapUserEndpoints();
    app.MapPortfolioEndpoints();
    app.MapWorkEndpoints();
    app.MapFeedbackEndpoints();
    app.MapShareLinkEndpoints();
    app.MapMediaEndpoints();
    app.MapTaxonomyEndpoints();
    app.MapThemeEndpoints();
    app.MapTagEndpoints();
    app.MapSeoEndpoints();
    app.MapAuditEndpoints();
    app.MapOutboxEndpoints();
    app.MapAuthEndpoints();
    app.MapMediaFiles();
    app.MapSearchEndpoints();

    Log.Information("Folio API starting with the {Provider} provider.", provider);
    app.Run();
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
    Log.CloseAndFlush();
}

// The entry point returns int because the bind-failure path exits with 1; the normal path
// only gets here after the host has stopped, which is a clean shutdown.
return 0;
