using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

/// <summary>
/// A session for an account that has just signed in, with what the request said about where it
/// came from. Issued by the sign-in endpoints after the credential is accepted and before the
/// cookie is written, because the cookie carries the id this answers with.
/// </summary>
/// <param name="DeviceToken">The browser's device cookie: the one it already had, or one minted
/// for this sign-in. Only its digest is kept.</param>
/// <param name="City">Cloudflare's <c>CF-IPCity</c>, when the zone sends it.</param>
/// <param name="Country">Cloudflare's <c>CF-IPCountry</c>.</param>
public sealed record StartSignInSessionCommand(
    Guid UserId, string DeviceToken, string? UserAgent, string? City, string? Country, bool Persistent)
    : ICommand<Guid>;

/// <summary>
/// Records the session and decides whether the device is new.
///
/// <para>New means: the account has signed in before, within the remembered window, and never from
/// a browser carrying this device cookie. The first sign-in an account ever makes is not news -
/// there is nothing to compare it with, and telling the owner "somebody signed in" the moment they
/// set the site up would teach them to ignore the notice. Neither is the first sign-in after this
/// was deployed, for the same reason.</para>
///
/// <para>A browser that signs in again closes what it held before, so one browser is one row in the
/// account's list however many times it signs in.</para>
///
/// <para>Sessions the account has not used for longer than the window are forgotten here, as the
/// account signs in, rather than by a job: the table only grows when somebody signs in, so that is
/// when it is pruned, and a device unseen for three months counts as new again.</para>
/// </summary>
public sealed class StartSignInSessionHandler : ICommandHandler<StartSignInSessionCommand, Guid>
{
    private readonly IUserRepository _users;
    private readonly ISignInSessionRepository _sessions;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public StartSignInSessionHandler(
        IUserRepository users, ISignInSessionRepository sessions, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _sessions = sessions;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(StartSignInSessionCommand c, CancellationToken ct)
    {
        var user = await UserAccess.RequireActiveUser(_users, c.UserId, ct);
        if (user.IsFailure) return Result<Guid>.Fail(user.Error);

        if (string.IsNullOrWhiteSpace(c.DeviceToken))
            return Result<Guid>.Fail(new Error("session.device_token",
                "A sign-in names the browser it came from; the device cookie was missing."));

        var digest = SignInSession.DigestOf(c.DeviceToken);
        var remembered = _clock.UtcNow - SignInSession.Remembered;

        await _sessions.Forget(user.Value.Id, remembered, ct);

        var history = await _sessions.AnySince(user.Value.Id, remembered, ct);
        var known = history && await _sessions.KnowsDevice(user.Value.Id, digest, remembered, ct);

        // The browser is signing in, so any session it held is no longer in it: a window closed on
        // a cookie that did not outlive it, or this sign-in is about to replace the cookie. Left
        // open, each would sit in the list as a second "Windows PC · Chrome" nobody can use.
        if (known) await _sessions.EndOnDevice(user.Value.Id, digest, _clock.UtcNow, ct);

        var started = SignInSession.Start(
            user.Value.Id, digest, SignInDevice.FromUserAgent(c.UserAgent), c.City, c.Country,
            c.Persistent, user.Value.SecurityStamp, newDevice: history && !known, _clock);

        if (started.IsFailure) return Result<Guid>.Fail(started.Error);

        _sessions.Add(started.Value);
        await _uow.SaveChangesAsync(ct);

        return Result<Guid>.Ok(started.Value.Id.Value);
    }
}

/// <summary>Signs one of the caller's own sessions out: "Sign out" on a row, or "this was not me" on a notice.</summary>
public sealed record EndSignInSessionCommand(Guid ActorId, Guid SessionId) : ICommand<bool>;

/// <summary>
/// Ends exactly one session. The browser holding it is refused on its next request; every other
/// session of the account carries on, which is what "Sign out everywhere" could not do.
///
/// <para>Another account's session answers not-found, the same as one that never existed, so the
/// route cannot be used to learn which ids are real. One that is already over - signed out, past
/// its lifetime, left behind by a password change - is ended again without complaint: the person
/// asked for it to be gone, and it is.</para>
/// </summary>
public sealed class EndSignInSessionHandler : ICommandHandler<EndSignInSessionCommand, bool>
{
    private static readonly Error NotFound =
        new("session.not_found", "There is no session with that id on this account.");

    private readonly IUserRepository _users;
    private readonly ISignInSessionRepository _sessions;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public EndSignInSessionHandler(
        IUserRepository users, ISignInSessionRepository sessions, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _sessions = sessions;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(EndSignInSessionCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var session = await _sessions.GetById(new SignInSessionId(c.SessionId), ct);
        if (session is null || session.UserId != actor.Value.Id) return Result<bool>.Fail(NotFound);

        var ended = session.End(_clock);
        if (ended.IsFailure) return Result<bool>.Fail(ended.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// The account's stamp has just turned in the request this session made - a password changed
/// here, a second factor added here - and its cookie is being issued again: this one session
/// follows the new stamp. Every other session stays under the old one and is over.
/// </summary>
public sealed record FollowStampCommand(Guid ActorId, Guid SessionId) : ICommand<bool>;

public sealed class FollowStampHandler : ICommandHandler<FollowStampCommand, bool>
{
    private static readonly Error NotFound =
        new("session.not_found", "There is no session with that id on this account.");

    private readonly IUserRepository _users;
    private readonly ISignInSessionRepository _sessions;
    private readonly IUnitOfWork _uow;

    public FollowStampHandler(IUserRepository users, ISignInSessionRepository sessions, IUnitOfWork uow)
    {
        _users = users;
        _sessions = sessions;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(FollowStampCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var session = await _sessions.GetById(new SignInSessionId(c.SessionId), ct);
        if (session is null || session.UserId != actor.Value.Id) return Result<bool>.Fail(NotFound);

        var followed = session.Restamp(actor.Value.SecurityStamp);
        if (followed.IsFailure) return Result<bool>.Fail(followed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
