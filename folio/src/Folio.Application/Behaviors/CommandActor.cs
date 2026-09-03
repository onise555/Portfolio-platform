using System.Collections.Concurrent;
using System.Reflection;

namespace Folio.Application.Behaviors;

/// <summary>
/// The actor a command names, for the log line.
///
/// <para>Read by reflection rather than through a marker interface, because the alternative was
/// adding one to every command record in the application - a hundred edits to make a log field
/// appear. The property name is a convention this codebase already keeps without exception, and
/// the lookup is cached per type, so the cost is one reflection call per command type per
/// process rather than one per request.</para>
///
/// <para>A command with no actor - a public read, an anonymous submission - logs nothing rather
/// than a zero. "Anonymous" and "actor 00000000" read very differently in an incident.</para>
/// </summary>
internal static class CommandActor
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo?> Properties = new();

    public static string? Of(object command)
    {
        var property = Properties.GetOrAdd(command.GetType(), type =>
            type.GetProperty("ActorId", BindingFlags.Public | BindingFlags.Instance));

        if (property is null) return null;

        return property.GetValue(command) switch
        {
            Guid id when id != Guid.Empty => id.ToString(),
            Guid => null,
            null => null,
            var other => other.ToString(),
        };
    }
}
