using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

/// <summary>The caller's own account only: nobody signs somebody else out of everywhere.</summary>
public sealed record SignOutEverywhereCommand(Guid ActorId) : ICommand<bool>;

/// <summary>
/// Turns the account's security stamp, which is what every cookie and every session row is
/// validated against. No row needs writing: a session issued under the old stamp is over by that
/// fact alone, and it reaches every device on its next request. The endpoint also drops the
/// caller's own cookie, so the answer is honest at once rather than on the next click.
/// </summary>
public sealed class SignOutEverywhereHandler : ICommandHandler<SignOutEverywhereCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public SignOutEverywhereHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SignOutEverywhereCommand c, CancellationToken ct)
    {
        // The actor is the account: only an active account can end its own sessions, and a
        // suspended one has none to end that this would not already have ended.
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var turned = actor.Value.SignOutEverywhere();
        if (turned.IsFailure) return Result<bool>.Fail(turned.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
