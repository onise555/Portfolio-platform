using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Abstractions;

/// <summary>Where an account is signed in. See <see cref="SignInSession"/>.</summary>
public interface ISignInSessionRepository
{
    /// <summary>Tracked: the caller may end it or follow the stamp, and the unit of work saves it.</summary>
    Task<SignInSession?> GetById(SignInSessionId id, CancellationToken ct);

    /// <summary>
    /// The account's sessions that are not signed out and were seen since <paramref name="since"/>,
    /// most recently used first. Untracked. Whether each is still open under the account's stamp
    /// is the caller's question: the stamp lives on the user.
    /// </summary>
    Task<IReadOnlyList<SignInSession>> ListRecent(UserId userId, DateTimeOffset since, CancellationToken ct);

    /// <summary>Whether the account has any session seen since <paramref name="since"/> - a history to compare a new one with.</summary>
    Task<bool> AnySince(UserId userId, DateTimeOffset since, CancellationToken ct);

    /// <summary>Whether a browser carrying this device digest was used by the account since <paramref name="since"/>.</summary>
    Task<bool> KnowsDevice(UserId userId, string deviceDigest, DateTimeOffset since, CancellationToken ct);

    /// <summary>
    /// The session and the account it belongs to, in one read, both tracked: every authenticated
    /// request needs the two together, and the account is then free to the handler that runs next.
    /// </summary>
    Task<(SignInSession Session, User Account)?> GetWithAccount(SignInSessionId id, CancellationToken ct);

    /// <summary>
    /// Moves "last seen" forward to <paramref name="now"/>, never back. One statement, untracked,
    /// outside any unit of work - written by <see cref="ISessionActivity"/>'s background pass, not
    /// by the request that used the session.
    /// </summary>
    Task Touch(SignInSessionId id, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Signs out every open session of the account on this device. One statement; returns how
    /// many it ended. A browser holds one session cookie, so when it signs in again whatever it
    /// held before is gone from it - lost when a window closed, or about to be replaced.
    /// </summary>
    Task<int> EndOnDevice(UserId userId, string deviceDigest, DateTimeOffset at, CancellationToken ct);

    /// <summary>
    /// Deletes the account's sessions last seen before <paramref name="before"/>, or every one of
    /// them when it is null. One statement; returns how many went.
    /// </summary>
    Task<int> Forget(UserId userId, DateTimeOffset? before, CancellationToken ct);

    void Add(SignInSession session);
}
