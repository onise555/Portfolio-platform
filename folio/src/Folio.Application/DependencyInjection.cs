using Folio.Application.Abstractions;
using Folio.Application.Behaviors;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Discovers every handler and registers it behind a logging decorator. The concrete handler
    /// is registered as itself so the decorator can resolve it; consumers only ever see the
    /// interface, which is what keeps the behaviour opt-out-proof: a new use case cannot forget
    /// to be instrumented.
    /// </summary>
    public static IServiceCollection AddFolioApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        foreach (var type in assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false }))
        {
            foreach (var iface in type.GetInterfaces())
            {
                if (!iface.IsGenericType) continue;

                var definition = iface.GetGenericTypeDefinition();
                var isCommand = definition == typeof(ICommandHandler<,>);
                var isQuery = definition == typeof(IQueryHandler<,>);
                if (!isCommand && !isQuery) continue;

                services.AddScoped(type);

                var decorator = (isCommand ? typeof(LoggingCommandHandler<,>) : typeof(LoggingQueryHandler<,>))
                    .MakeGenericType(iface.GetGenericArguments());

                services.AddScoped(iface, sp =>
                    ActivatorUtilities.CreateInstance(sp, decorator, sp.GetRequiredService(type)));
            }
        }

        return services;
    }
}
