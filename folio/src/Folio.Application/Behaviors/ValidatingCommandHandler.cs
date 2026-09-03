using System.Collections.Concurrent;
using System.Reflection;
using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Application.Behaviors;

/// <summary>
/// Refuses a command that is malformed as a <em>message</em>, before it reaches a handler.
///
/// <para>The architecture asks for form validation "without duplicating domain invariants", and
/// that constraint is the whole design problem. It is easy to write a validator that re-checks
/// every length and every required string - and the result is two definitions of the same rule
/// that drift, with the copy in the decorator winning and the domain's own error message never
/// being seen. A blank site name must still fail as <c>site.name</c>, not as a generic
/// <c>validation.required</c>.</para>
///
/// <para>So this checks exactly one thing the domain cannot: that an identifier the caller was
/// required to supply is not the all-zero <see cref="Guid"/>. That value can only come from a
/// client bug or an uninitialised field, it is never what anybody meant, and without this check
/// every handler answers "not found" - which sends whoever is debugging it looking for a deleted
/// row that never existed.</para>
///
/// <para>Nullable ids are left alone. A <c>Guid?</c> that is null is an absence the handler is
/// expected to interpret, and one that is explicitly empty is the same client bug, so both are
/// treated the way the handler chose to treat them.</para>
/// </summary>
public sealed class ValidatingCommandHandler<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Identifiers = new();

    private readonly ICommandHandler<TCommand, TResult> _inner;

    public ValidatingCommandHandler(ICommandHandler<TCommand, TResult> inner) => _inner = inner;

    public Task<Result<TResult>> Handle(TCommand command, CancellationToken ct)
    {
        var properties = Identifiers.GetOrAdd(typeof(TCommand), type => type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(Guid) && p.Name.EndsWith("Id", StringComparison.Ordinal))
            .ToArray());

        foreach (var property in properties)
        {
            if (property.GetValue(command) is Guid id && id == Guid.Empty)
                return Task.FromResult(Result<TResult>.Fail(new Error(
                    "validation.empty_id",
                    $"{property.Name} is required and cannot be an empty identifier.")));
        }

        return _inner.Handle(command, ct);
    }
}
