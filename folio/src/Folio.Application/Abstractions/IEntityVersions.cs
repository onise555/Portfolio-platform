namespace Folio.Application.Abstractions;

/// <summary>
/// The current version of one aggregate, as an opaque string a client can echo back.
///
/// <para>Every aggregate root already carries a shadow <c>ConcurrencyStamp</c> that EF checks on
/// write - so optimistic concurrency has always worked <em>inside</em> the system. What was
/// missing is the outside half: a client had no way to say "update this, but only if it is still
/// what I read". Without that, two admin tabs silently overwrite each other and the loser never
/// learns.</para>
/// </summary>
public interface IEntityVersions
{
    /// <summary>Null when the aggregate does not exist. The caller decides whether that is a 404.</summary>
    Task<string?> Current(EntityKind kind, Guid id, CancellationToken ct);
}

/// <summary>
/// The aggregates that support conditional writes.
///
/// <para>A closed list rather than an open type parameter: this decides which routes demand an
/// <c>If-Match</c>, and that has to be a decision somebody made rather than whatever type the
/// caller happened to name.</para>
/// </summary>
public enum EntityKind
{
    WorkItem,
    Portfolio,
    Page,
    PresentationProfile,
}
