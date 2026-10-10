using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

/// <summary>
/// Where the caller is signed in. <paramref name="CurrentSessionId"/> is the session the request
/// itself rides on, so the list can say which row is "this one".
/// </summary>
public sealed record ListSignInSessionsQuery(Guid ActorId, Guid? CurrentSessionId)
    : IQuery<IReadOnlyList<SignInSessionDto>>;

/// <summary>
/// Every session of the account that could still be used - not signed out, issued under the
/// account's current stamp, seen within the cookie's lifetime - this one first, then the most
/// recently used. A session left behind by a password change is not listed: it is already over,
/// and listing it would offer to sign out something that cannot sign in.
/// </summary>
public sealed class ListSignInSessionsHandler
    : IQueryHandler<ListSignInSessionsQuery, IReadOnlyList<SignInSessionDto>>
{
    private readonly IUserRepository _users;
    private readonly ISignInSessionRepository _sessions;
    private readonly IDateTimeProvider _clock;

    public ListSignInSessionsHandler(
        IUserRepository users, ISignInSessionRepository sessions, IDateTimeProvider clock)
    {
        _users = users;
        _sessions = sessions;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<SignInSessionDto>>> Handle(
        ListSignInSessionsQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<IReadOnlyList<SignInSessionDto>>.Fail(actor.Error);

        var now = _clock.UtcNow;
        var stamp = actor.Value.SecurityStamp;

        var recent = await _sessions.ListRecent(actor.Value.Id, now - SignInSession.Lifetime, ct);

        var open = recent
            .Where(s => s.IsOpen(stamp, now))
            .Select(s => new SignInSessionDto(
                s.Id.Value, s.Class.ToString(), s.Device, s.Browser, s.City, s.Country,
                s.StartedAt, s.LastSeenAt, s.Persistent, s.Id.Value == q.CurrentSessionId))
            .OrderByDescending(s => s.Current)
            .ThenByDescending(s => s.LastSeenAt)
            .ToList();

        return Result<IReadOnlyList<SignInSessionDto>>.Ok(open);
    }
}
