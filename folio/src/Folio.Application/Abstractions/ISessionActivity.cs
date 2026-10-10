using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// Where "a session was just used" is noted, so the request that used it does not pay for the
/// write.
///
/// <para>Every authenticated request checks its session row, and the account screen says when each
/// session was last seen. Writing that on the request would make every fifth minute of browsing a
/// write the reader waits for, against a query budget this project has refused to raise for less.
/// So the request only remembers it, in memory, and a background pass writes the latest moment
/// for each session a minute or so later. What is lost if the process stops in between is up to a
/// minute of "last seen" - a figure the screen shows as "now" anyway.</para>
/// </summary>
public interface ISessionActivity
{
    /// <summary>Remembers that the session was used at <paramref name="at"/>. Never blocks, never throws.</summary>
    void Seen(SignInSessionId sessionId, DateTimeOffset at);
}
