using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Users;

// BUILD-PLAN M18: the account's own preferences. Separate from the portfolio profile, because a
// person operating the admin is not the same thing as the person a portfolio is about - and one
// account may run more than one portfolio.

public sealed record SetUserPreferencesCommand(
    Guid ActorId, string TimeZone, string? Locale, Guid? AvatarId) : ICommand<bool>;

public sealed class SetUserPreferencesHandler : ICommandHandler<SetUserPreferencesCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public SetUserPreferencesHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetUserPreferencesCommand c, CancellationToken ct)
    {
        // Only ever your own. There is no path here for an administrator to set somebody else's
        // time zone: it is a preference, not a permission.
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var set = actor.Value.SetPreferences(
            c.TimeZone, c.Locale, c.AvatarId is { } id ? new MediaId(id) : null);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
