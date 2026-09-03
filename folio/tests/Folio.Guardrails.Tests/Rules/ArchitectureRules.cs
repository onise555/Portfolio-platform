using System.Reflection;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// Rules that hold today and must keep holding. Written against reflection rather than text,
/// so they cannot be fooled by formatting and cannot drift out of date with the code.
/// </summary>
public static class ArchitectureRules
{
    private static readonly Assembly Domain = typeof(AggregateRoot<>).Assembly;
    private static readonly Assembly Application = typeof(ICommandHandler<,>).Assembly;
    private static readonly Assembly Infrastructure = typeof(Folio.Infrastructure.Persistence.FolioDbContext).Assembly;

    public static void Run()
    {
        Check.Section("Architecture / dependency direction");

        var domainRefs = Domain.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Check.True(domainRefs.All(n => n is null || !n.StartsWith("Folio.", StringComparison.Ordinal)),
            $"Domain references no other Folio assembly (found: {string.Join(", ", domainRefs.Where(n => n?.StartsWith("Folio.", StringComparison.Ordinal) == true))})");
        Check.True(domainRefs.All(n => n is null || !n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)),
            "Domain does not know EF Core exists");

        var appRefs = Application.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Check.True(appRefs.All(n => n is null || !n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)),
            "Application does not reference EF Core — its tests can run without a database");
        Check.True(appRefs.All(n => n != "Folio.Infrastructure" && n != "Folio.Api"),
            "Application does not reference outward");

        Check.Section("Architecture / aggregate shape");

        var aggregates = Domain.GetTypes()
            .Where(t => t.BaseType is { IsGenericType: true }
                        && t.BaseType.GetGenericTypeDefinition() == typeof(AggregateRoot<>))
            .ToList();
        Check.True(aggregates.Count >= 9, $"found {aggregates.Count} aggregate roots");

        foreach (var aggregate in aggregates)
        {
            // EF materializes through a parameterless constructor; without it the whole
            // hierarchy fails at model build, and only at runtime.
            var ctor = aggregate.GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                binder: null, Type.EmptyTypes, modifiers: null);
            Check.True(ctor is not null, $"{aggregate.Name} has a parameterless constructor for EF");

            var publicSetters = aggregate.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.SetMethod is { IsPublic: true })
                .Select(p => p.Name)
                .ToList();
            Check.True(publicSetters.Count == 0,
                $"{aggregate.Name} exposes no public setter — state changes go through methods"
                + (publicSetters.Count == 0 ? "" : $" (found {string.Join(", ", publicSetters)})"));

            var mutableCollections = aggregate.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.PropertyType.IsGenericType
                            && p.PropertyType.GetGenericTypeDefinition() == typeof(List<>))
                .Select(p => p.Name)
                .ToList();
            Check.True(mutableCollections.Count == 0,
                $"{aggregate.Name} exposes no mutable collection"
                + (mutableCollections.Count == 0 ? "" : $" (found {string.Join(", ", mutableCollections)})"));
        }

        Check.Section("Architecture / use cases");

        var commands = Application.GetTypes()
            .Where(t => t.GetInterfaces().Any(i => i.IsGenericType
                                                   && i.GetGenericTypeDefinition() == typeof(ICommand<>)))
            .ToList();
        var queries = Application.GetTypes()
            .Where(t => t.GetInterfaces().Any(i => i.IsGenericType
                                                   && i.GetGenericTypeDefinition() == typeof(IQuery<>)))
            .ToList();

        var handlerTargets = Application.GetTypes()
            .Where(t => t is { IsAbstract: false, IsGenericTypeDefinition: false })
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType
                        && (i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)
                            || i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)))
            .Select(i => i.GetGenericArguments()[0])
            .ToHashSet();

        var orphans = commands.Concat(queries).Where(c => !handlerTargets.Contains(c)).Select(c => c.Name).ToList();
        Check.True(orphans.Count == 0,
            $"every command and query has a handler ({commands.Count + queries.Count} use cases)"
            + (orphans.Count == 0 ? "" : $" — orphaned: {string.Join(", ", orphans)}"));

        var unsealed = Application.GetTypes()
            .Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal) && t is { IsAbstract: false, IsSealed: false })
            .Select(t => t.Name).ToList();
        Check.True(unsealed.Count == 0,
            "every concrete handler is sealed"
            + (unsealed.Count == 0 ? "" : $" — open: {string.Join(", ", unsealed)}"));

        // A use case nothing dispatches is dead weight that still has to be read, understood
        // and kept compiling. This caught GetPortfolioBySlugQuery the day it was superseded.
        //
        // Minimal-API handlers are parameters of lambdas, not of the MapXEndpoints methods, and
        // the compiler lowers each lambda into a generated nested type. So the search has to
        // cover every type and every method in the assembly — the first version of this rule
        // looked only at the public methods, found nothing, and declared all 96 use cases dead.
        const BindingFlags everything =
            BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        var dispatchedTypes = typeof(Api.ApiAssemblyMarker).Assembly
            .GetTypes()
            .SelectMany(t => t.GetMethods(everything))
            .SelectMany(m => m.GetParameters())
            .Select(p => p.ParameterType)
            .Where(t => t.IsGenericType
                        && (t.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)
                            || t.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)))
            .Select(t => t.GetGenericArguments()[0])
            .ToHashSet();

        var useCases = commands.Concat(queries).ToList();
        var orphanedUseCases = useCases.Where(c => !dispatchedTypes.Contains(c)).Select(c => c.Name).ToList();

        Check.True(dispatchedTypes.Count > 0,
            $"the endpoint scan found dispatched handlers ({dispatchedTypes.Count})");
        Check.True(orphanedUseCases.Count == 0,
            $"every use case is reachable over HTTP ({useCases.Count} in total)"
            + (orphanedUseCases.Count == 0 ? "" : $" — orphaned: {string.Join(", ", orphanedUseCases)}"));

        Check.Section("Architecture / infrastructure");

        var configurations = Infrastructure.GetTypes()
            .Where(t => t.GetInterfaces().Any(i => i.IsGenericType
                                                   && i.Name.StartsWith("IEntityTypeConfiguration", StringComparison.Ordinal)))
            .Count();
        Check.True(configurations >= 13, $"{configurations} EF configurations discovered");
    }
}
