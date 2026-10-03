using Folio.Infrastructure.Caching;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.MsSql;
using Testcontainers.Redis;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SPEC 21's fault injection: SPEC 9's degradation matrix proved by stopping the thing, not by
/// faking it.
///
/// <para><c>CacheTests</c> proves the Redis row against a second layer that throws, which is the
/// shape of the failure and not the failure. This starts a real Redis and a real SQL Server in
/// containers, uses them, stops them, and asserts what the matrix promises: the cache keeps
/// serving from memory and still builds what it does not hold, and the database answers with an
/// exception the API maps to 503 and Retry-After - the same function the exception handler
/// asks, so the two cannot disagree.</para>
///
/// <para>Skipped, and said so, where there is no Docker: a laptop without it and the sandbox
/// this was written in both. The skip is on the presence of a daemon endpoint rather than on an
/// exception, so a Docker that is there and broken fails the run instead of hiding behind it.</para>
/// </summary>
public static class FaultInjectionTests
{
    public static async Task Run()
    {
        Check.Section("Faults / Redis stops and the site still serves");

        if (!DockerIsAvailable())
        {
            Check.True(true, "SKIPPED: no Docker daemon endpoint; the fault injection runs where there is one");
            Check.Section("Faults / the database stops and the API would answer 503");
            Check.True(true, "SKIPPED: no Docker daemon endpoint; the fault injection runs where there is one");
            return;
        }

        await RedisGoesAway();

        Check.Section("Faults / the database stops and the API would answer 503");
        await DatabaseGoesAway();
    }

    /// <summary>
    /// A daemon endpoint Testcontainers would use: the socket on Unix, the named pipe on Windows,
    /// or an address in DOCKER_HOST.
    /// </summary>
    private static bool DockerIsAvailable()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_HOST"))) return true;
        if (OperatingSystem.IsWindows()) return File.Exists(@"\\.\pipe\docker_engine");
        return File.Exists("/var/run/docker.sock");
    }

    private static async Task RedisGoesAway()
    {
        await using var redis = new RedisBuilder().Build();
        await redis.StartAsync();

        // Short timeouts, or an outage costs every read two seconds of waiting before the local
        // layer answers; abortConnect=false so a multiplexer survives the server going away.
        var connection = $"{redis.GetConnectionString()},abortConnect=false,connectTimeout=2000,syncTimeout=2000";

        using var distributed = new RedisCache(Options.Create(new RedisCacheOptions { Configuration = connection }));

        var cache = new TwoLayerCache(
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new CacheOptions { Ttl = TimeSpan.FromMinutes(10), LocalTtl = TimeSpan.FromMinutes(5), RedisConnection = connection }),
            NullLogger<TwoLayerCache>.Instance,
            distributed);

        var built = 0;
        Task<Payload> Build(CancellationToken _)
        {
            built++;
            return Task.FromResult(new Payload("from the database"));
        }

        var warm = await cache.GetOrCreate("hot", Build, default);
        Check.True(warm?.Value == "from the database" && built == 1, "with Redis up, a read builds once");

        var viaRedis = await distributed.GetAsync("hot");
        Check.True(viaRedis is not null, "and the value really went through Redis");

        await redis.StopAsync();

        var fromLocal = await cache.GetOrCreate<Payload>("hot",
            _ => throw new InvalidOperationException("the factory must not run - the value is in L1"), default);
        Check.True(fromLocal?.Value == "from the database",
            "with Redis stopped, the key it held is still served from the local layer");

        var fresh = await cache.GetOrCreate("cold", _ => Task.FromResult(new Payload("built during the outage")), default);
        Check.True(fresh?.Value == "built during the outage",
            "and a key nobody held is built and served - the site works, as the matrix says");

        await cache.Evict("hot", default);
        var rebuilt = await cache.GetOrCreate("hot", _ => Task.FromResult(new Payload("rebuilt")), default);
        Check.True(rebuilt?.Value == "rebuilt", "evicting during the outage does not throw, and the next read rebuilds");
    }

    private static async Task DatabaseGoesAway()
    {
        await using var server = new MsSqlBuilder().Build();
        await server.StartAsync();

        var options = new DbContextOptionsBuilder<FolioDbContext>()
            .UseSqlServer(server.GetConnectionString(),
                o => o.MigrationsAssembly(FolioDbContextFactory.SqlServerMigrations))
            .Options;

        await using (var db = new FolioDbContext(options))
        {
            await db.Database.MigrateAsync();
            Check.True(await db.Portfolios.CountAsync() == 0, "with the server up, the schema applies and a query answers");
        }

        await server.StopAsync();
        SqlConnection.ClearAllPools();

        Exception? caught = null;

        await using (var db = new FolioDbContext(options))
        {
            try
            {
                await db.Portfolios.CountAsync();
            }
            catch (Exception ex)
            {
                caught = ex;
            }
        }

        Check.True(caught is not null, "with the server stopped, the same query fails");
        Check.True(caught is not null && DatabaseUnavailable.Matches(caught),
            caught is null
                ? "nothing was thrown, so there is nothing to map"
                : DatabaseUnavailable.Matches(caught)
                    ? "with an exception the API maps to 503 and Retry-After, by the same function the handler asks"
                    : $"with {caught.GetType().Name}, which the handler would answer 500 to: {caught.Message}");
    }

    private sealed record Payload(string Value);
}
