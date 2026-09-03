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

                var arguments = iface.GetGenericArguments();

                if (isQuery)
                {
                    var logging = typeof(LoggingQueryHandler<,>).MakeGenericType(arguments);

                    services.AddScoped(iface, sp =>
                        ActivatorUtilities.CreateInstance(sp, logging, sp.GetRequiredService(type)));

                    continue;
                }

                // The chain the architecture asks for, applied outermost-first so a rejected
                // command is logged with its reason, a malformed one never opens a transaction,
                // and the handler runs inside one:
                //
                //   Logging  →  Validating  →  Transactional  →  handler
                //
                // Built here rather than declared per handler, which is what makes it
                // opt-out-proof: a new use case cannot forget to be wrapped.
                var validating = typeof(ValidatingCommandHandler<,>).MakeGenericType(arguments);
                var transactional = typeof(TransactionalCommandHandler<,>).MakeGenericType(arguments);
                var loggingCommand = typeof(LoggingCommandHandler<,>).MakeGenericType(arguments);

                services.AddScoped(iface, sp =>
                {
                    var handler = sp.GetRequiredService(type);
                    var withTransaction = ActivatorUtilities.CreateInstance(sp, transactional, handler);
                    var withValidation = ActivatorUtilities.CreateInstance(sp, validating, withTransaction);

                    return ActivatorUtilities.CreateInstance(sp, loggingCommand, withValidation);
                });
            }
        }

        return services;
    }
}
