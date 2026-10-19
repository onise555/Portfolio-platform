using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Common;

/// <summary>
/// Instance-level authority: managing accounts, shared taxonomy, the outbox and the audit trail.
///
/// <para>This is deliberately narrower than "is signed in" and narrower than "owns a portfolio".
/// Whoever passes this check can grant themselves ownership of everything, so it asks for an
/// <see cref="UserRole.Administrator"/> who is still active — a suspended admin is not one.</para>
/// </summary>
public static class UserAccess
{
    public static async Task<Result<User>> RequireActiveAdministrator(
        IUserRepository users, Guid? actorId, CancellationToken ct)
    {
        if (actorId is not { } id) return Result<User>.Fail(ApplicationErrors.AuthRequired);

        var actor = await users.GetById(new UserId(id), ct);
        if (actor is null) return Result<User>.Fail(ApplicationErrors.UserForbidden);
        // Erased since it signed in: the row stays (its id still resolves in the audit trail), the
        // person does not. Said as gone, not as suspended - 401, so the admin goes to sign-in.
        if (actor.Status == UserStatus.Deleted) return Result<User>.Fail(ApplicationErrors.AccountGone);
        if (actor.Status != UserStatus.Active) return Result<User>.Fail(ApplicationErrors.UserSuspended);
        if (actor.Role != UserRole.Administrator) return Result<User>.Fail(ApplicationErrors.UserForbidden);

        return Result<User>.Ok(actor);
    }

    /// <summary>
    /// The instance's one rule about administrators: there is always at least one who can sign
    /// in. Demoting, suspending or deleting the last would leave accounts nobody can manage,
    /// shared taxonomy nobody can edit and a parked outbox nobody can release - with no route
    /// back, because making an administrator takes one.
    /// </summary>
    public static readonly Error LastAdministrator = new("user.last_administrator",
        "This is the last active administrator; make another account an administrator first.");

    /// <summary>
    /// Whether taking <paramref name="target"/> out of the active administrators would leave none.
    /// Counted over the others, so a target that is not an active administrator never is.
    /// </summary>
    public static async Task<bool> IsLastActiveAdministrator(
        IUserRepository users, User target, CancellationToken ct)
    {
        if (target.Role != UserRole.Administrator || target.Status != UserStatus.Active) return false;

        var everyone = await users.List(ct);
        return !everyone.Any(u => u.Id != target.Id
                                  && u.Role == UserRole.Administrator && u.Status == UserStatus.Active);
    }

    /// <summary>
    /// The caller's own account - their password, sessions, passkeys, two-factor, address and
    /// preferences - which a Collaborator has as much as anyone (docs/ROLES.md: "their own account
    /// is theirs"). Named apart from <see cref="RequireActiveUser"/> so that one stays a door the
    /// role rules can see: a handler that lets any active account in lets a Collaborator in.
    /// </summary>
    public static Task<Result<User>> RequireSelf(IUserRepository users, Guid? actorId, CancellationToken ct) =>
        RequireActiveUser(users, actorId, ct);

    /// <summary>
    /// An account that owns: an Owner or an Administrator, never a Collaborator. For what belongs to
    /// the owner of a library or a site rather than to one portfolio - collections, the
    /// integrations the notices go out on, the addresses the site no longer writes to.
    /// </summary>
    public static async Task<Result<User>> RequireActiveOwner(
        IUserRepository users, Guid? actorId, CancellationToken ct)
    {
        var actor = await RequireActiveUser(users, actorId, ct);
        if (actor.IsFailure) return actor;

        return actor.Value.Role == UserRole.Collaborator
            ? Result<User>.Fail(ApplicationErrors.CollaboratorForbidden)
            : actor;
    }

    /// <summary>Any active account — enough to own portfolios and upload media, nothing more.</summary>
    public static async Task<Result<User>> RequireActiveUser(
        IUserRepository users, Guid? actorId, CancellationToken ct)
    {
        if (actorId is not { } id) return Result<User>.Fail(ApplicationErrors.AuthRequired);

        var actor = await users.GetById(new UserId(id), ct);
        if (actor is null) return Result<User>.Fail(ApplicationErrors.UserForbidden);
        // Erased since it signed in: the row stays (its id still resolves in the audit trail), the
        // person does not. Said as gone, not as suspended - 401, so the admin goes to sign-in.
        if (actor.Status == UserStatus.Deleted) return Result<User>.Fail(ApplicationErrors.AccountGone);
        if (actor.Status != UserStatus.Active) return Result<User>.Fail(ApplicationErrors.UserSuspended);

        return Result<User>.Ok(actor);
    }
}
