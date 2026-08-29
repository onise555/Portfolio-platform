using System.Reflection;
using Folio.Application.Abstractions;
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
        Check.True(sample.GetType().Name.StartsWith("LoggingCommandHandler"),
            $"handlers are wrapped in the logging decorator (got {sample.GetType().Name})");
    }

    private static string Trim(string message)
    {
        var line = message.Split('\n')[0];
        return line.Length <= 140 ? line : line[..137] + "...";
    }
}
