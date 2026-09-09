namespace Folio.Application.Abstractions;

/// <summary>
/// What the caller said about the version they were editing, if anything.
///
/// <para>The same shape as <see cref="ICurrentUser"/> and for the same reason: a fact about this
/// request that most handlers do not care about and that would otherwise have to be threaded
/// through every command record to reach the one place that does. Fourteen commands write to a
/// portfolio; adding a version field to all fourteen to serve one check in their shared base
/// class would be fourteen chances to forget it.</para>
///
/// <para>Why the check is not an endpoint filter, which is where it started. A filter runs before
/// the handler, so it has to fetch the current version itself - one more query on every write.
/// That took the portfolio write from five queries to six against ARCHITECTURE 06's budget of
/// five, and this project had already refused to raise that same budget rather than accept an
/// extra read. The handler loads the aggregate anyway, so by the time it can compare, the version
/// is in memory and the comparison is free.</para>
/// </summary>
public interface IRequestPreconditions
{
    /// <summary>
    /// The version the caller claims to have read, from <c>If-Match</c>. Null when the request
    /// named none - which is a client that has not been told to, rather than a client that meant
    /// "any version". <c>"*"</c> is the deliberate opt-out and means exactly that.
    /// </summary>
    string? ExpectedVersion { get; }
}
